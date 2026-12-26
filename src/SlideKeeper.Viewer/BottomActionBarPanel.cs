// 底部操作栏控件（v1.5.3 暖纸课堂，高约 116，纸面底 #F7F4EC，上 1px 分隔线 #E3DDCC）：全宽圆角矩形搜索框 + 右侧「今日新增 N 份」点击提示
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    internal struct BottomBarRect
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;

        public BottomBarRect(int x, int y, int width, int height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public int Left { get { return X; } }
        public int Top { get { return Y; } }
        public int Right { get { return X + Width; } }
        public int Bottom { get { return Y + Height; } }
    }

    internal struct BottomBarLayoutMetrics
    {
        public int DividerHeight;
        public int ContentHeight;
        public int TotalHeight;
        public BottomBarRect SearchBoxRect;
        public BottomBarRect TodayLinkRect;
    }

    internal static class BottomBarLayoutHelper
    {
        public const int HeightLogical = 116;
        public const int PadXLogical = 36;
        public const int GapLogical = 22;
        public const int DividerHeightLogical = 1;
        public const int TodayLinkCornerRadiusLogical = 12;
        public const float TodayLinkFontSizePt = 20F;

        public static int ScalePx(float scale, float uiScaleFactor, int logicalPx)
        {
            int scaledByUi = FontFamilyResolver.ScaleLogicalPx(logicalPx, uiScaleFactor);
            return (int)Math.Round(scaledByUi * Math.Max(1.0f, scale));
        }

        public static BottomBarLayoutMetrics ComputeLayoutMetrics(
            int clientWidth,
            float scale,
            float uiScaleFactor,
            int searchHeight,
            int todayLinkWidth,
            int todayLinkHeight)
        {
            float safeScale = Math.Max(1.0f, scale);
            float safeUiScale = Math.Max(1.0f, uiScaleFactor);

            int dividerH = Math.Max(1, DpiHelper.Scale(safeScale, DividerHeightLogical));
            int padX = ScalePx(safeScale, safeUiScale, PadXLogical);
            int gap = ScalePx(safeScale, safeUiScale, GapLogical);
            int padY = ScalePx(safeScale, safeUiScale, 16);
            int minContentH = ScalePx(safeScale, safeUiScale, HeightLogical) - dividerH;

            int safeSearchH = Math.Max(ScalePx(safeScale, safeUiScale, SearchBoxControl.MinHeightLogical), searchHeight);
            int safeTodayW = Math.Max(1, todayLinkWidth);
            int safeTodayH = Math.Max(1, todayLinkHeight);

            int minSearchW = ScalePx(safeScale, safeUiScale, 120);
            if (clientWidth > 0 && clientWidth - padX * 2 < safeTodayW + gap + minSearchW)
            {
                padX = Math.Max(DpiHelper.Scale(safeScale, 14), (clientWidth - safeTodayW - gap - minSearchW) / 2);
                padX = Math.Min(ScalePx(safeScale, safeUiScale, PadXLogical), padX);
                if (clientWidth - padX * 2 < safeTodayW + gap + minSearchW)
                {
                    gap = DpiHelper.Scale(safeScale, 12);
                }
            }

            int contentH = Math.Max(minContentH, Math.Max(safeSearchH, safeTodayH) + padY * 2);
            int totalH = dividerH + contentH;

            int todayX = clientWidth > 0
                ? Math.Max(padX + DpiHelper.Scale(safeScale, 60), clientWidth - padX - safeTodayW)
                : padX + ScalePx(safeScale, safeUiScale, 400) + gap;
            int todayY = dividerH + Math.Max(1, (contentH - safeTodayH) / 2);
            var todayRect = new BottomBarRect(todayX, todayY, safeTodayW, safeTodayH);

            int searchRight = Math.Max(padX + DpiHelper.Scale(safeScale, 48), todayX - gap);
            int searchW = Math.Max(DpiHelper.Scale(safeScale, 48), searchRight - padX);
            int searchY = dividerH + Math.Max(1, (contentH - safeSearchH) / 2);
            var searchRect = new BottomBarRect(padX, searchY, searchW, safeSearchH);

            return new BottomBarLayoutMetrics
            {
                DividerHeight = dividerH,
                ContentHeight = contentH,
                TotalHeight = totalH,
                SearchBoxRect = searchRect,
                TodayLinkRect = todayRect
            };
        }
    }

    internal sealed class BottomActionBarPanel : Panel
    {
        private readonly SearchBoxControl _searchBox;
        private readonly TodayNewLinkControl _todayLink;
        private readonly LinkLabel _collectionStatusLink;
        private Font _collectionStatusFont;

        private BottomBarLayoutMetrics _lastMetrics;

        public event EventHandler SearchTextChanged;
        public event EventHandler TodayNewClicked;
        public event EventHandler CollectionRecordsClicked;

        public BottomActionBarPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            Dock = DockStyle.Bottom;
            BackColor = ColorHelper.PageBackground;
            ContextMenuStrip = null;

            _searchBox = new SearchBoxControl();
            _searchBox.SearchTextChanged += OnSearchBoxTextChanged;

            _todayLink = new TodayNewLinkControl();
            _todayLink.LinkClicked += OnTodayLinkClicked;

            _collectionStatusFont = FontManager.CreateFont(12F, UiFontWeight.Medium);
            _collectionStatusLink = new LinkLabel
            {
                AutoSize = false,
                AutoEllipsis = true,
                UseMnemonic = false,
                BackColor = ColorHelper.PageBackground,
                Font = _collectionStatusFont,
                LinkColor = ColorHelper.SecondaryText,
                ActiveLinkColor = ColorHelper.AccentClay,
                VisitedLinkColor = ColorHelper.SecondaryText,
                LinkBehavior = LinkBehavior.HoverUnderline,
                TextAlign = ContentAlignment.MiddleCenter,
                Text = "自动收集",
                AccessibleDescription = "查看本次运行的收集记录"
            };
            _collectionStatusLink.LinkClicked += OnCollectionRecordsClicked;

            Controls.Add(_searchBox);
            Controls.Add(_todayLink);
            Controls.Add(_collectionStatusLink);

            ApplyLayoutMetrics();
        }

        public string SearchText
        {
            get { return _searchBox.SearchText; }
            set { _searchBox.SearchText = value; }
        }

        public int TodayNewCount
        {
            get { return _todayLink.TodayNewCount; }
            set
            {
                if (_todayLink.TodayNewCount != value)
                {
                    _todayLink.TodayNewCount = value;
                    ApplyLayoutMetrics();
                }
            }
        }

        public void ClearSearch()
        {
            _searchBox.ClearSearch();
        }

        public void SetCollectionStatus(string text)
        {
            if (!string.Equals(_collectionStatusLink.Text, text, StringComparison.Ordinal))
            {
                _collectionStatusLink.Text = text;
            }
        }

        public void RebuildFonts()
        {
            _searchBox.RebuildFonts();
            _todayLink.RebuildFonts();
            Font oldStatusFont = _collectionStatusFont;
            _collectionStatusFont = FontManager.CreateFont(12F, UiFontWeight.Medium);
            _collectionStatusLink.Font = _collectionStatusFont;
            oldStatusFont.Dispose();
            ApplyLayoutMetrics();
        }

        public void ApplyLayoutMetrics()
        {
            _searchBox.UpdateMetrics();
            _todayLink.UpdateAutoMetrics();

            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;
            int statusHeight = TextRenderer.MeasureText("自动收集", _collectionStatusFont).Height + DpiHelper.Scale(scale, 2);
            int todayHeight = _todayLink.Height;
            BottomBarLayoutMetrics metrics = BottomBarLayoutHelper.ComputeLayoutMetrics(
                ClientSize.Width,
                scale,
                uiScale,
                _searchBox.Height,
                _todayLink.Width,
                todayHeight + statusHeight);
            _lastMetrics = metrics;

            if (Height != metrics.TotalHeight)
            {
                Height = metrics.TotalHeight;
            }

            if (ClientSize.Width > 0)
            {
                _searchBox.SetBounds(
                    metrics.SearchBoxRect.X,
                    metrics.SearchBoxRect.Y,
                    metrics.SearchBoxRect.Width,
                    metrics.SearchBoxRect.Height);
                _todayLink.SetBounds(
                    metrics.TodayLinkRect.X,
                    metrics.TodayLinkRect.Y,
                    metrics.TodayLinkRect.Width,
                    todayHeight);
                _collectionStatusLink.SetBounds(
                    metrics.TodayLinkRect.X,
                    metrics.TodayLinkRect.Y + todayHeight,
                    metrics.TodayLinkRect.Width,
                    statusHeight);
            }

            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            ApplyLayoutMetrics();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.Clear(ColorHelper.PageBackground);

            int divH = Math.Max(1, _lastMetrics.DividerHeight);
            using (var divBrush = new SolidBrush(ColorHelper.SidebarDivider))
            {
                g.FillRectangle(divBrush, 0, 0, Width, divH);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _searchBox.SearchTextChanged -= OnSearchBoxTextChanged;
                _searchBox.Dispose();
                _todayLink.LinkClicked -= OnTodayLinkClicked;
                _todayLink.Dispose();
                _collectionStatusLink.LinkClicked -= OnCollectionRecordsClicked;
                _collectionStatusLink.Dispose();
                _collectionStatusFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private void OnSearchBoxTextChanged(object sender, EventArgs e)
        {
            EventHandler handler = SearchTextChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnTodayLinkClicked(object sender, EventArgs e)
        {
            EventHandler handler = TodayNewClicked;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnCollectionRecordsClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            CollectionRecordsClicked?.Invoke(this, EventArgs.Empty);
        }

        private sealed class TodayNewLinkControl : Control
        {
            private Font _normalFont;
            private Font _countFont;
            private int _todayNewCount;
            private bool _isHovered;

            public event EventHandler LinkClicked;

            public TodayNewLinkControl()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);
                SetStyle(ControlStyles.StandardDoubleClick, false);

                BackColor = ColorHelper.PageBackground;
                Cursor = Cursors.Hand;
                TabStop = true;

                _normalFont = FontManager.CreateFont(BottomBarLayoutHelper.TodayLinkFontSizePt, FontStyle.Regular);
                _countFont = FontManager.CreateFont(BottomBarLayoutHelper.TodayLinkFontSizePt, FontStyle.Bold);
                UpdateAutoMetrics();
            }

            public int TodayNewCount
            {
                get { return _todayNewCount; }
                set
                {
                    int normalized = Math.Max(0, value);
                    if (_todayNewCount != normalized)
                    {
                        _todayNewCount = normalized;
                        UpdateAutoMetrics();
                        Invalidate();
                    }
                }
            }

            public void RebuildFonts()
            {
                Font oldNormal = _normalFont;
                Font oldCount = _countFont;
                Font nextNormal = FontManager.CreateFont(BottomBarLayoutHelper.TodayLinkFontSizePt, FontStyle.Regular);
                Font nextCount = FontManager.CreateFont(BottomBarLayoutHelper.TodayLinkFontSizePt, FontStyle.Bold);

                _normalFont = nextNormal;
                _countFont = nextCount;

                if (oldNormal != null && !ReferenceEquals(oldNormal, nextNormal)) oldNormal.Dispose();
                if (oldCount != null && !ReferenceEquals(oldCount, nextCount)) oldCount.Dispose();

                UpdateAutoMetrics();
            }

            public void UpdateAutoMetrics()
            {
                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;

                string prefix = "今日新增 ";
                string countText = _todayNewCount.ToString(CultureInfo.InvariantCulture);
                string suffix = " 份";

                Size pSize = MeasureText(prefix, _normalFont);
                Size cSize = MeasureText(countText, _countFont);
                Size sSize = MeasureText(suffix, _normalFont);

                int padX = BottomBarLayoutHelper.ScalePx(scale, uiScale, 8);
                int dotSize = BottomBarLayoutHelper.ScalePx(scale, uiScale, 10);
                int dotGap = BottomBarLayoutHelper.ScalePx(scale, uiScale, 9);

                int width = padX * 2 + dotSize + dotGap + pSize.Width + cSize.Width + sSize.Width + DpiHelper.Scale(scale, 4);
                int height = Math.Max(
                    BottomBarLayoutHelper.ScalePx(scale, uiScale, 46),
                    Math.Max(pSize.Height, cSize.Height) + BottomBarLayoutHelper.ScalePx(scale, uiScale, 12));

                if (Width != width || Height != height)
                {
                    Size = new Size(width, height);
                }
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _isHovered = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _isHovered = false;
                Invalidate();
            }

            protected override void OnClick(EventArgs e)
            {
                base.OnClick(e);
                EventHandler handler = LinkClicked;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if (e != null && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
                {
                    EventHandler handler = LinkClicked;
                    if (handler != null)
                    {
                        handler(this, EventArgs.Empty);
                    }

                    e.Handled = true;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(ColorHelper.PageBackground);

                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;

                if (_isHovered)
                {
                    var hoverRect = new Rectangle(1, 1, Math.Max(4, Width - 3), Math.Max(4, Height - 3));
                    int radius = DpiHelper.Scale(scale, BottomBarLayoutHelper.TodayLinkCornerRadiusLogical);
                    using (GraphicsPath hoverPath = ColorHelper.CreateRoundedRectPath(hoverRect, radius))
                    using (var hoverBrush = new SolidBrush(ColorHelper.AccentClayLight))
                    using (var hoverPen = new Pen(ColorHelper.AccentClay, Math.Max(1.0f, 1.5f * scale)))
                    {
                        g.FillPath(hoverBrush, hoverPath);
                        g.DrawPath(hoverPen, hoverPath);
                    }
                }

                int padX = BottomBarLayoutHelper.ScalePx(scale, uiScale, 8);
                int dotSize = BottomBarLayoutHelper.ScalePx(scale, uiScale, 10);
                int dotGap = BottomBarLayoutHelper.ScalePx(scale, uiScale, 9);
                int dotY = (Height - dotSize) / 2;

                using (var dotBrush = new SolidBrush(ColorHelper.AccentClay))
                {
                    g.FillEllipse(dotBrush, padX, dotY, dotSize, dotSize);
                }

                TextFormatFlags flags = TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding;

                string prefix = "今日新增 ";
                string countText = _todayNewCount.ToString(CultureInfo.InvariantCulture);
                string suffix = " 份";

                Size pSize = TextRenderer.MeasureText(g, prefix, _normalFont, new Size(int.MaxValue, Height), flags);
                Size cSize = TextRenderer.MeasureText(g, countText, _countFont, new Size(int.MaxValue, Height), flags);
                Size sSize = TextRenderer.MeasureText(g, suffix, _normalFont, new Size(int.MaxValue, Height), flags);

                Color textColor = _isHovered ? ColorHelper.AccentClay : ColorHelper.InkBlack;
                int x = padX + dotSize + dotGap;

                TextRenderer.DrawText(g, prefix, _normalFont, new Rectangle(x, 0, pSize.Width + 2, Height), textColor, flags);
                x += pSize.Width;

                TextRenderer.DrawText(g, countText, _countFont, new Rectangle(x, 0, cSize.Width + 2, Height), ColorHelper.AccentClay, flags);
                x += cSize.Width;

                TextRenderer.DrawText(g, suffix, _normalFont, new Rectangle(x, 0, sSize.Width + 2, Height), textColor, flags);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _normalFont.Dispose();
                    _countFont.Dispose();
                }

                base.Dispose(disposing);
            }

            private static Size MeasureText(string text, Font font)
            {
                return TextRenderer.MeasureText(
                    string.IsNullOrEmpty(text) ? " " : text,
                    font,
                    new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
        }
    }
}
