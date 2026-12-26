// 缩略图选页器大图预览控件：宽屏左 58% 大图 / 右 42% 完整文字只读可滚动，窄屏按宽度阈值自动切换上下分栏，支持就绪刷新与无锁位图加载
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 大图预览分栏布局计算快照（纯几何结构，不依赖 WinForms 句柄，可直接单元测试）。
    /// </summary>
    public struct AiThumbnailPreviewLayoutMetrics
    {
        public int ViewportWidth;
        public int ViewportHeight;
        public int NarrowThresholdPx;
        public bool IsStacked;
        public Rectangle ImagePaneRect;
        public Rectangle DividerRect;
        public Rectangle TextPaneRect;
        public Rectangle ImageFrameRect;
    }

    /// <summary>
    /// 大图预览分栏布局纯函数计算器：根据宽度阈值在「左 58% / 右 42%」与「上下分栏」间切换，并保持 16:9 居中预览框。
    /// </summary>
    public static class AiThumbnailPreviewLayoutHelper
    {
        public const int NarrowWidthThresholdLogical = 760;
        public const float LeftPaneWidthRatio = 0.58f;
        public const float StackedTopPaneHeightRatio = 0.54f;

        public const float HeadingFontSizePt = 19F;
        public const float BodyFontSizePt = 16F;
        public const float PlaceholderTitleFontSizePt = 20F;
        public const float PlaceholderSubFontSizePt = 14F;

        public static bool ShouldUseStackedLayout(int viewportWidth, float scale)
        {
            float safeScale = Math.Max(1.0f, scale);
            int thresholdPx = DpiHelper.Scale(safeScale, NarrowWidthThresholdLogical);
            return viewportWidth < thresholdPx;
        }

        public static AiThumbnailPreviewLayoutMetrics ComputeLayout(
            int viewportWidth,
            int viewportHeight,
            float scale,
            float uiScaleFactor)
        {
            float safeScale = Math.Max(1.0f, scale);
            float safeUiScale = Math.Max(1.0f, uiScaleFactor);
            int safeW = Math.Max(200, viewportWidth);
            int safeH = Math.Max(200, viewportHeight);
            int thresholdPx = DpiHelper.Scale(safeScale, NarrowWidthThresholdLogical);
            bool isStacked = safeW < thresholdPx;

            int dividerSize = Math.Max(1, DpiHelper.Scale(safeScale, 1));
            Rectangle imagePane;
            Rectangle dividerRect;
            Rectangle textPane;

            if (!isStacked)
            {
                int leftW = Math.Max(120, Math.Min(safeW - 120, (int)Math.Round(safeW * LeftPaneWidthRatio)));
                int rightW = Math.Max(80, safeW - leftW - dividerSize);
                imagePane = new Rectangle(0, 0, leftW, safeH);
                dividerRect = new Rectangle(leftW, 0, dividerSize, safeH);
                textPane = new Rectangle(leftW + dividerSize, 0, rightW, safeH);
            }
            else
            {
                int minBottomH = Math.Min(safeH / 2, AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, 150));
                int topH = Math.Max(120, Math.Min(safeH - minBottomH - dividerSize, (int)Math.Round(safeH * StackedTopPaneHeightRatio)));
                int bottomH = Math.Max(80, safeH - topH - dividerSize);
                imagePane = new Rectangle(0, 0, safeW, topH);
                dividerRect = new Rectangle(0, topH, safeW, dividerSize);
                textPane = new Rectangle(0, topH + dividerSize, safeW, bottomH);
            }

            int outerPadX = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, isStacked ? 20 : 26);
            int outerPadY = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, isStacked ? 16 : 22);
            int innerGap = isStacked ? 0 : AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, 10);

            int availX = imagePane.X + outerPadX;
            int availY = imagePane.Y + outerPadY;
            int availW = Math.Max(64, imagePane.Width - outerPadX * 2 + innerGap / 2);
            if (!isStacked)
            {
                availW = Math.Max(64, imagePane.Width - outerPadX - AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, 14));
            }
            int availH = Math.Max(36, imagePane.Height - outerPadY * 2);

            int frameW;
            int frameH;
            if ((long)availW * 9 <= (long)availH * 16)
            {
                frameW = availW;
                frameH = Math.Max(18, (int)Math.Round(frameW * 9.0 / 16.0));
            }
            else
            {
                frameH = availH;
                frameW = Math.Max(32, (int)Math.Round(frameH * 16.0 / 9.0));
            }

            int frameX = availX + Math.Max(0, (availW - frameW) / 2);
            int frameY = availY + Math.Max(0, (availH - frameH) / 2);
            var imageFrame = new Rectangle(frameX, frameY, frameW, frameH);

            return new AiThumbnailPreviewLayoutMetrics
            {
                ViewportWidth = safeW,
                ViewportHeight = safeH,
                NarrowThresholdPx = thresholdPx,
                IsStacked = isStacked,
                ImagePaneRect = imagePane,
                DividerRect = dividerRect,
                TextPaneRect = textPane,
                ImageFrameRect = imageFrame
            };
        }
    }

    /// <summary>
    /// 单页大图预览控件：左侧 58%（窄屏上方）展示 16:9 缩略图或占位框，右侧 42%（窄屏下方）展示该页完整只读可滚动文字。
    /// </summary>
    public sealed class AiThumbnailPreviewControl : Panel
    {
        private const string TextPaneHeading = "这一页的文字";
        private const string EmptyPageBodyFallback = "（这页没有文字内容）";

        private readonly ReadOnlyPageTextPane _textPane;

        private CoursePage _page;
        private string _fingerprint = string.Empty;
        private AiThumbnailCacheManager _cacheManager;
        private Bitmap _currentBitmap;
        private bool _isFailed;
        private AiThumbnailPreviewLayoutMetrics _lastMetrics;

        private Font _placeholderTitleFont;
        private Font _placeholderSubFont;

        public AiThumbnailPreviewControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            ContextMenuStrip = null;
            _placeholderTitleFont = FontManager.CreateFont(AiThumbnailPreviewLayoutHelper.PlaceholderTitleFontSizePt, FontStyle.Bold);
            _placeholderSubFont = FontManager.CreateFont(AiThumbnailPreviewLayoutHelper.PlaceholderSubFontSizePt, FontStyle.Regular);

            _textPane = new ReadOnlyPageTextPane();
            Controls.Add(_textPane);

            RefreshTheme();
            UpdateChildBounds();
        }

        public CoursePage CurrentPage
        {
            get { return _page; }
        }

        public int CurrentPageNumber
        {
            get { return _page != null ? _page.PageNumber : 0; }
        }

        public bool HasLoadedBitmap
        {
            get { return _currentBitmap != null; }
        }

        public bool IsPlaceholderDisplayed
        {
            get { return _currentBitmap == null; }
        }

        internal AiThumbnailPreviewLayoutMetrics ComputeCurrentLayoutForTest()
        {
            return ComputeCurrentLayout();
        }

        internal string PreviewTextForTest
        {
            get { return _textPane.BodyText; }
        }

        public void SetPage(
            CoursePage page,
            string fingerprint,
            AiThumbnailCacheManager cacheManager,
            bool isFailed = false)
        {
            _page = page;
            _fingerprint = string.IsNullOrWhiteSpace(fingerprint) ? string.Empty : fingerprint.Trim();
            _cacheManager = cacheManager;
            _isFailed = isFailed;

            DisposeCurrentBitmap();
            TryLoadBitmapForCurrentPage();

            string bodyText = ResolveFullPageText(page);
            _textPane.SetContent(TextPaneHeading, bodyText);
            UpdateChildBounds();
            Invalidate();
        }

        public void RefreshPage(int pageNumber)
        {
            if (_page == null || _page.PageNumber != pageNumber)
            {
                return;
            }

            DisposeCurrentBitmap();
            if (TryLoadBitmapForCurrentPage())
            {
                _isFailed = false;
            }

            AiThumbnailPreviewLayoutMetrics metrics = ComputeCurrentLayout();
            _lastMetrics = metrics;
            if (IsHandleCreated && !metrics.ImagePaneRect.IsEmpty)
            {
                Invalidate(metrics.ImagePaneRect, false);
            }
            else
            {
                Invalidate();
            }
        }

        public void MarkPageFailed(int pageNumber)
        {
            if (_page == null || _page.PageNumber != pageNumber || _currentBitmap != null)
            {
                return;
            }

            _isFailed = true;
            AiThumbnailPreviewLayoutMetrics metrics = ComputeCurrentLayout();
            if (IsHandleCreated && !metrics.ImagePaneRect.IsEmpty)
            {
                Invalidate(metrics.ImagePaneRect, false);
            }
            else
            {
                Invalidate();
            }
        }

        public void RefreshTheme()
        {
            AppTheme theme = ThemeManager.Current;
            BackColor = theme.AiThumbPickerBackground;
            _textPane.RefreshTheme();
            Invalidate();
        }

        public void RebuildFonts()
        {
            Font oldTitle = _placeholderTitleFont;
            Font oldSub = _placeholderSubFont;

            _placeholderTitleFont = FontManager.CreateFont(AiThumbnailPreviewLayoutHelper.PlaceholderTitleFontSizePt, FontStyle.Bold);
            _placeholderSubFont = FontManager.CreateFont(AiThumbnailPreviewLayoutHelper.PlaceholderSubFontSizePt, FontStyle.Regular);

            if (oldTitle != null && !ReferenceEquals(oldTitle, _placeholderTitleFont)) oldTitle.Dispose();
            if (oldSub != null && !ReferenceEquals(oldSub, _placeholderSubFont)) oldSub.Dispose();

            _textPane.RebuildFonts();
            UpdateChildBounds();
            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            UpdateChildBounds();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            AppTheme theme = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(theme.AiThumbPickerBackground);

            AiThumbnailPreviewLayoutMetrics metrics = ComputeCurrentLayout();
            _lastMetrics = metrics;

            if (!metrics.DividerRect.IsEmpty)
            {
                using (var divBrush = new SolidBrush(theme.AiThumbPickerDivider))
                {
                    g.FillRectangle(divBrush, metrics.DividerRect);
                }
            }

            if (_page == null || metrics.ImageFrameRect.IsEmpty)
            {
                return;
            }

            float scale = DpiHelper.GetScale(this);
            int radius = DpiHelper.Scale(scale, 10);
            Rectangle frameRect = metrics.ImageFrameRect;

            if (_currentBitmap != null)
            {
                DrawPreviewBitmap(g, _currentBitmap, frameRect, radius, theme, scale);
            }
            else
            {
                DrawPreviewPlaceholder(g, _page, _isFailed, frameRect, radius, theme, scale);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeCurrentBitmap();
                _textPane.Dispose();
                if (_placeholderTitleFont != null) _placeholderTitleFont.Dispose();
                if (_placeholderSubFont != null) _placeholderSubFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private bool TryLoadBitmapForCurrentPage()
        {
            if (_page == null || _cacheManager == null || !AiThumbnailCacheManager.IsValidFingerprint(_fingerprint))
            {
                return false;
            }

            int pageNo = Math.Max(1, _page.PageNumber);
            Bitmap bmp = _cacheManager.LoadPageBitmapUnlocked(_fingerprint, pageNo, touchDeck: false);
            if (bmp == null)
            {
                return false;
            }

            _currentBitmap = bmp;
            return true;
        }

        private void DisposeCurrentBitmap()
        {
            if (_currentBitmap != null)
            {
                try
                {
                    _currentBitmap.Dispose();
                }
                catch
                {
                }

                _currentBitmap = null;
            }
        }

        private void DrawPreviewBitmap(
            Graphics g,
            Bitmap bitmap,
            Rectangle frameRect,
            int radius,
            AppTheme theme,
            float scale)
        {
            using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(frameRect, radius))
            using (var bgBrush = new SolidBrush(theme.AiThumbImageBackground))
            {
                g.FillPath(bgBrush, path);

                Region prevClip = g.Clip;
                InterpolationMode prevInterp = g.InterpolationMode;
                try
                {
                    g.SetClip(path, CombineMode.Intersect);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    Rectangle drawRect = AiThumbnailGridLayoutHelper.ComputeAspectFitRect(bitmap.Size, frameRect);
                    g.DrawImage(bitmap, drawRect);
                }
                finally
                {
                    g.InterpolationMode = prevInterp;
                    g.Clip = prevClip;
                }

                using (var borderPen = new Pen(theme.AiThumbPreviewBorder, Math.Max(1.2f, 1.5f * scale)))
                {
                    g.DrawPath(borderPen, path);
                }
            }
        }

        private void DrawPreviewPlaceholder(
            Graphics g,
            CoursePage page,
            bool isFailed,
            Rectangle frameRect,
            int radius,
            AppTheme theme,
            float scale)
        {
            using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(frameRect, radius))
            using (var bgBrush = new SolidBrush(theme.AiThumbPlaceholderBackground))
            using (var borderPen = new Pen(theme.AiThumbPlaceholderBorder, Math.Max(1.5f, 1.8f * scale)))
            {
                borderPen.DashStyle = DashStyle.Dash;
                g.FillPath(bgBrush, path);
                g.DrawPath(borderPen, path);
            }

            AiPageRowDisplay row = AiPanelLogic.FormatPageRow(page, 0);
            string pageText = string.Format(CultureInfo.InvariantCulture, "第 {0} 页", Math.Max(1, page.PageNumber));
            string titleText = row.IsEmptyText ? "（无文字）" : row.DisplayText;
            string statusText = isFailed ? "暂无法生成预览" : "预览生成中";

            int innerW = Math.Max(40, frameRect.Width - DpiHelper.Scale(scale, 36));
            TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            int h1 = TextRenderer.MeasureText(g, pageText, _placeholderTitleFont, new Size(innerW, frameRect.Height), measureFlags).Height;
            int h2 = TextRenderer.MeasureText(g, titleText, _placeholderSubFont, new Size(innerW, frameRect.Height), measureFlags).Height;
            int h3 = TextRenderer.MeasureText(g, statusText, _placeholderSubFont, new Size(innerW, frameRect.Height), measureFlags).Height;

            int gap = DpiHelper.Scale(scale, 10);
            int totalH = h1 + gap + h2 + gap + h3;
            int startY = frameRect.Y + Math.Max(8, (frameRect.Height - totalH) / 2);
            int textX = frameRect.X + DpiHelper.Scale(scale, 18);

            TextRenderer.DrawText(
                g,
                pageText,
                _placeholderTitleFont,
                new Rectangle(textX, startY, innerW, h1),
                theme.AiThumbPlaceholderTitleText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            TextRenderer.DrawText(
                g,
                titleText,
                _placeholderSubFont,
                new Rectangle(textX, startY + h1 + gap, innerW, h2),
                theme.AiThumbPlaceholderSubText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            TextRenderer.DrawText(
                g,
                statusText,
                _placeholderSubFont,
                new Rectangle(textX, startY + h1 + gap + h2 + gap, innerW, h3),
                theme.AiThumbPlaceholderSubText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        private AiThumbnailPreviewLayoutMetrics ComputeCurrentLayout()
        {
            return AiThumbnailPreviewLayoutHelper.ComputeLayout(
                ClientSize.Width,
                ClientSize.Height,
                DpiHelper.GetScale(this),
                FontManager.UiScaleFactor);
        }

        private void UpdateChildBounds()
        {
            if (IsDisposed || ClientSize.Width <= 0 || ClientSize.Height <= 0)
            {
                return;
            }

            AiThumbnailPreviewLayoutMetrics metrics = ComputeCurrentLayout();
            _lastMetrics = metrics;
            _textPane.SetBounds(
                metrics.TextPaneRect.X,
                metrics.TextPaneRect.Y,
                metrics.TextPaneRect.Width,
                metrics.TextPaneRect.Height);
        }

        private static string ResolveFullPageText(CoursePage page)
        {
            if (page == null || string.IsNullOrWhiteSpace(page.Text))
            {
                return EmptyPageBodyFallback;
            }

            return page.Text.Trim();
        }

        /// <summary>
        /// 右栏只读可滚动文字面板：支持滚轮、触屏拖拽与滚动条，无编辑光标与键盘截获。
        /// </summary>
        private sealed class ReadOnlyPageTextPane : Panel
        {
            private readonly VScrollBar _scrollBar;
            private readonly List<string> _paragraphs = new List<string>();
            private Font _headingFont;
            private Font _bodyFont;
            private string _heading = TextPaneHeading;
            private string _bodyText = string.Empty;
            private int _scrollOffsetY;
            private int _totalContentHeight;
            private bool _syncingScroll;
            private bool _mouseDown;
            private bool _isDragging;
            private int _dragStartY;
            private int _lastDragY;

            public ReadOnlyPageTextPane()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);

                ContextMenuStrip = null;
                _headingFont = FontManager.CreateHeadingFont(AiThumbnailPreviewLayoutHelper.HeadingFontSizePt, FontStyle.Bold);
                _bodyFont = FontManager.CreateFont(AiThumbnailPreviewLayoutHelper.BodyFontSizePt, FontStyle.Regular);

                _scrollBar = new VScrollBar
                {
                    Dock = DockStyle.Right,
                    Visible = false,
                    TabStop = false
                };
                _scrollBar.ValueChanged += OnScrollBarValueChanged;
                Controls.Add(_scrollBar);

                RefreshTheme();
            }

            public string BodyText
            {
                get { return _bodyText; }
            }

            public void SetContent(string heading, string bodyText)
            {
                _heading = heading ?? TextPaneHeading;
                _bodyText = bodyText ?? string.Empty;
                _paragraphs.Clear();

                string normalized = _bodyText.Replace("\r\n", "\n").Replace('\r', '\n');
                string[] rawLines = normalized.Split('\n');
                for (int i = 0; i < rawLines.Length; i++)
                {
                    string trimmed = rawLines[i].Trim();
                    if (!string.IsNullOrEmpty(trimmed))
                    {
                        _paragraphs.Add(trimmed);
                    }
                }

                if (_paragraphs.Count == 0)
                {
                    _paragraphs.Add(EmptyPageBodyFallback);
                }

                _scrollOffsetY = 0;
                RecalculateScrollMetrics();
                Invalidate();
            }

            public void RefreshTheme()
            {
                BackColor = ThemeManager.Current.AiThumbPreviewTextPaneBackground;
                Invalidate();
            }

            public void RebuildFonts()
            {
                Font oldHead = _headingFont;
                Font oldBody = _bodyFont;

                _headingFont = FontManager.CreateHeadingFont(AiThumbnailPreviewLayoutHelper.HeadingFontSizePt, FontStyle.Bold);
                _bodyFont = FontManager.CreateFont(AiThumbnailPreviewLayoutHelper.BodyFontSizePt, FontStyle.Regular);

                if (oldHead != null && !ReferenceEquals(oldHead, _headingFont)) oldHead.Dispose();
                if (oldBody != null && !ReferenceEquals(oldBody, _bodyFont)) oldBody.Dispose();

                RecalculateScrollMetrics();
                Invalidate();
            }

            protected override void OnResize(EventArgs eventargs)
            {
                base.OnResize(eventargs);
                RecalculateScrollMetrics();
                Invalidate();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                if (e == null || e.Delta == 0 || !_scrollBar.Visible)
                {
                    return;
                }

                float scale = DpiHelper.GetScale(this);
                int step = AiPanelLayoutHelper.ScalePx(scale, FontManager.UiScaleFactor, 48);
                int delta = (int)Math.Round((-e.Delta / 120.0) * step);
                if (delta == 0)
                {
                    delta = e.Delta > 0 ? -step : step;
                }

                ScrollBy(delta);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e != null && e.Button == MouseButtons.Left)
                {
                    _mouseDown = true;
                    _isDragging = false;
                    _dragStartY = Control.MousePosition.Y;
                    _lastDragY = _dragStartY;
                }
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (!_mouseDown)
                {
                    return;
                }

                int screenY = Control.MousePosition.Y;
                int threshold = DpiHelper.Scale(this, 10);
                if (!_isDragging && Math.Abs(screenY - _dragStartY) > threshold)
                {
                    _isDragging = true;
                }

                if (_isDragging)
                {
                    int deltaY = screenY - _lastDragY;
                    _lastDragY = screenY;
                    if (deltaY != 0)
                    {
                        ScrollBy(-deltaY);
                    }
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                _mouseDown = false;
                _isDragging = false;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                AppTheme theme = ThemeManager.Current;
                Graphics g = e.Graphics;
                g.Clear(theme.AiThumbPreviewTextPaneBackground);

                if (ClientSize.Width <= 0 || ClientSize.Height <= 0)
                {
                    return;
                }

                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 24);
                int padY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 22);
                int headingGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
                int paraGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 10);
                int viewportW = _scrollBar.Visible ? Math.Max(60, ClientSize.Width - _scrollBar.Width) : ClientSize.Width;
                int textW = Math.Max(40, viewportW - padX * 2);

                int y = padY - _scrollOffsetY;
                TextFormatFlags headFlags = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                int headH = TextRenderer.MeasureText(g, _heading, _headingFont, new Size(textW, int.MaxValue), headFlags).Height;
                if (y + headH >= 0 && y <= ClientSize.Height)
                {
                    TextRenderer.DrawText(
                        g,
                        _heading,
                        _headingFont,
                        new Rectangle(padX, y, textW, headH + 2),
                        theme.PrimaryText,
                        headFlags);
                }

                y += headH + headingGap;
                TextFormatFlags bodyFlags = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                Color bodyColor = string.Equals(_bodyText, EmptyPageBodyFallback, StringComparison.Ordinal)
                    ? theme.MutedText
                    : theme.AiBodyText;

                for (int i = 0; i < _paragraphs.Count; i++)
                {
                    string para = _paragraphs[i];
                    int paraH = TextRenderer.MeasureText(g, para, _bodyFont, new Size(textW, int.MaxValue), bodyFlags).Height;
                    if (y + paraH >= 0 && y <= ClientSize.Height)
                    {
                        TextRenderer.DrawText(
                            g,
                            para,
                            _bodyFont,
                            new Rectangle(padX, y, textW, paraH + 4),
                            bodyColor,
                            bodyFlags);
                    }

                    y += paraH + paraGap;
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _scrollBar.ValueChanged -= OnScrollBarValueChanged;
                    _scrollBar.Dispose();
                    if (_headingFont != null) _headingFont.Dispose();
                    if (_bodyFont != null) _bodyFont.Dispose();
                }

                base.Dispose(disposing);
            }

            private void RecalculateScrollMetrics()
            {
                if (IsDisposed || ClientSize.Width <= 0 || ClientSize.Height <= 0)
                {
                    return;
                }

                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 24);
                int padY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 22);
                int headingGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
                int paraGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 10);

                int sbW = _scrollBar.Width > 0 ? _scrollBar.Width : SystemInformation.VerticalScrollBarWidth;
                int totalH = MeasureContentHeight(Math.Max(40, ClientSize.Width - padX * 2), padY, headingGap, paraGap);
                if (totalH > ClientSize.Height)
                {
                    totalH = MeasureContentHeight(Math.Max(40, ClientSize.Width - sbW - padX * 2), padY, headingGap, paraGap);
                }

                _totalContentHeight = totalH;
                SyncScrollBar();
            }

            private int MeasureContentHeight(int textW, int padY, int headingGap, int paraGap)
            {
                int headH = TextRenderer.MeasureText(
                    _heading,
                    _headingFont,
                    new Size(textW, int.MaxValue),
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height;

                int total = padY + headH + headingGap;
                TextFormatFlags bodyFlags = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                for (int i = 0; i < _paragraphs.Count; i++)
                {
                    int paraH = TextRenderer.MeasureText(_paragraphs[i], _bodyFont, new Size(textW, int.MaxValue), bodyFlags).Height;
                    total += paraH + paraGap;
                }

                total += padY;
                return total;
            }

            private void ScrollBy(int deltaY)
            {
                if (deltaY == 0 || !_scrollBar.Visible)
                {
                    return;
                }

                int viewportH = Math.Max(1, ClientSize.Height);
                VirtualScrollBarMetrics sb = VirtualListLayoutHelper.ComputeScrollBarMetrics(
                    _totalContentHeight,
                    viewportH,
                    _scrollOffsetY + deltaY,
                    48);

                if (_scrollOffsetY != sb.ClampedOffsetY)
                {
                    _scrollOffsetY = sb.ClampedOffsetY;
                    SyncScrollBar();
                    Invalidate();
                }
            }

            private void SyncScrollBar()
            {
                int viewportH = Math.Max(1, ClientSize.Height);
                VirtualScrollBarMetrics sb = VirtualListLayoutHelper.ComputeScrollBarMetrics(
                    _totalContentHeight,
                    viewportH,
                    _scrollOffsetY,
                    48);

                if (_scrollBar.Visible != sb.ShowScrollBar)
                {
                    _scrollBar.Visible = sb.ShowScrollBar;
                }

                _scrollOffsetY = sb.ClampedOffsetY;
                _syncingScroll = true;
                try
                {
                    _scrollBar.Minimum = sb.Minimum;
                    _scrollBar.Maximum = sb.Maximum;
                    _scrollBar.LargeChange = sb.LargeChange;
                    _scrollBar.SmallChange = sb.SmallChange;
                    int safeVal = Math.Max(sb.Minimum, Math.Min(sb.Maximum, sb.ClampedOffsetY));
                    if (_scrollBar.Value != safeVal)
                    {
                        _scrollBar.Value = safeVal;
                    }
                }
                finally
                {
                    _syncingScroll = false;
                }
            }

            private void OnScrollBarValueChanged(object sender, EventArgs e)
            {
                if (_syncingScroll)
                {
                    return;
                }

                if (_scrollOffsetY != _scrollBar.Value)
                {
                    _scrollOffsetY = _scrollBar.Value;
                    Invalidate();
                }
            }
        }
    }
}
