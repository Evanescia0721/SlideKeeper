// 主区顶条控件（v1.5.3 暖纸课堂，高约 92）：左侧衬线当前视图标题 + 暖灰小字「· 共找到 N 个课件」；右侧只读圆角矩形时钟框（#EFEBE0 浅底 + 细描边 + 衬线大字时间 + 无衬线晚自习提示）
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    internal struct TopStripRect
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;

        public TopStripRect(int x, int y, int width, int height)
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

    internal struct TopStripLayoutMetrics
    {
        public int DividerHeight;
        public int ContentHeight;
        public int TotalHeight;
        public TopStripRect TitleRect;
        public TopStripRect SummaryRect;
        public TopStripRect ClockPillRect;
    }

    internal static class TopStripLayoutHelper
    {
        public const int HeightLogical = 92;
        public const int PadXLogical = 36;
        public const int DividerHeightLogical = 1;

        public static int ScalePx(float scale, float uiScaleFactor, int logicalPx)
        {
            int scaledByUi = FontFamilyResolver.ScaleLogicalPx(logicalPx, uiScaleFactor);
            return (int)Math.Round(scaledByUi * Math.Max(1.0f, scale));
        }

        public static TopStripLayoutMetrics ComputeLayoutMetrics(
            int clientWidth,
            float scale,
            float uiScaleFactor,
            int titleWidth,
            int titleHeight,
            int summaryWidth,
            int summaryHeight,
            int clockWidth,
            int clockHeight)
        {
            float safeScale = Math.Max(1.0f, scale);
            float safeUiScale = Math.Max(1.0f, uiScaleFactor);
            int dividerH = Math.Max(1, DpiHelper.Scale(safeScale, DividerHeightLogical));
            int padX = ScalePx(safeScale, safeUiScale, PadXLogical);
            int padY = ScalePx(safeScale, safeUiScale, 10);
            int minContentH = ScalePx(safeScale, safeUiScale, HeightLogical) - dividerH;

            int safeClockW = Math.Max(1, clockWidth);
            int safeClockH = Math.Max(1, clockHeight);
            int safeTitleH = Math.Max(1, titleHeight);
            int safeSummaryH = Math.Max(1, summaryHeight);
            int textGap = ScalePx(safeScale, safeUiScale, 16);
            int minLeftClusterW = ScalePx(safeScale, safeUiScale, 140);

            if (clientWidth > 0 && clientWidth - padX * 2 < safeClockW + textGap + minLeftClusterW)
            {
                padX = Math.Max(DpiHelper.Scale(safeScale, 14), (clientWidth - safeClockW - textGap - minLeftClusterW) / 2);
                padX = Math.Min(ScalePx(safeScale, safeUiScale, PadXLogical), padX);
                if (clientWidth - padX * 2 < safeClockW + textGap + minLeftClusterW)
                {
                    textGap = DpiHelper.Scale(safeScale, 10);
                }
            }

            int innerMaxH = Math.Max(safeClockH, Math.Max(safeTitleH, safeSummaryH));
            int contentH = Math.Max(minContentH, innerMaxH + padY * 2);
            int totalH = contentH + dividerH;

            int clockX = clientWidth > 0
                ? Math.Max(padX + DpiHelper.Scale(safeScale, 80), clientWidth - padX - safeClockW)
                : padX + Math.Max(1, titleWidth) + Math.Max(1, summaryWidth) + padX;
            int clockY = Math.Max(1, (contentH - safeClockH) / 2);
            var clockPillRect = new TopStripRect(clockX, clockY, safeClockW, safeClockH);

            int maxLeftAreaRight = Math.Max(padX + DpiHelper.Scale(safeScale, 60), clockX - textGap);
            int availLeftW = Math.Max(40, maxLeftAreaRight - padX);

            int desiredTitleW = Math.Max(1, titleWidth) + ScalePx(safeScale, safeUiScale, 4);
            int desiredSummaryW = Math.Max(1, summaryWidth) + ScalePx(safeScale, safeUiScale, 4);
            int gapBetween = ScalePx(safeScale, safeUiScale, 4);

            int actualTitleW;
            int actualSummaryW;
            if (desiredTitleW + gapBetween + desiredSummaryW <= availLeftW)
            {
                actualTitleW = desiredTitleW;
                actualSummaryW = desiredSummaryW;
            }
            else
            {
                int minTitleW = Math.Min(desiredTitleW, Math.Max(ScalePx(safeScale, safeUiScale, 72), availLeftW / 3));
                actualTitleW = Math.Min(desiredTitleW, Math.Max(20, Math.Max(minTitleW, availLeftW - desiredSummaryW - gapBetween)));
                actualSummaryW = Math.Max(0, availLeftW - actualTitleW - gapBetween);
            }

            int titleY = Math.Max(1, (contentH - safeTitleH) / 2);
            var titleRect = new TopStripRect(padX, titleY, actualTitleW, safeTitleH);

            int summaryX = titleRect.Right + gapBetween;
            int summaryY = Math.Max(1, (contentH - safeSummaryH) / 2);
            var summaryRect = new TopStripRect(summaryX, summaryY, actualSummaryW, safeSummaryH);

            return new TopStripLayoutMetrics
            {
                DividerHeight = dividerH,
                ContentHeight = contentH,
                TotalHeight = totalH,
                TitleRect = titleRect,
                SummaryRect = summaryRect,
                ClockPillRect = clockPillRect
            };
        }
    }

    internal sealed class MainTopStripPanel : Panel
    {
        public const int ClockCornerRadiusLogical = 14;
        private const int ClockRefreshIntervalMs = 30000;

        private readonly Timer _clockTimer;

        private Font _titleFont;
        private Font _summaryFont;
        private Font _clockTimeFont;
        private Font _clockSubFont;

        private string _viewTitle = SlideQueryHelper.AllSubjectsLabel;
        private int _resultCount;
        private string _clockTimeText;
        private TopStripLayoutMetrics _lastMetrics;

        public MainTopStripPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            Dock = DockStyle.Top;
            BackColor = ColorHelper.HeaderBackground;
            ContextMenuStrip = null;

            _titleFont = FontManager.CreateHeadingFont(22F, FontStyle.Bold);
            _summaryFont = FontManager.CreateFont(16F, FontStyle.Regular);
            _clockTimeFont = FontManager.CreateHeadingFont(18F, FontStyle.Bold);
            _clockSubFont = FontManager.CreateFont(11F, UiFontWeight.Medium);

            _clockTimeText = SlideDisplayHelper.FormatClockTime(DateTime.Now);
            _clockTimer = new Timer
            {
                Interval = ClockRefreshIntervalMs
            };
            _clockTimer.Tick += OnClockTimerTick;
            _clockTimer.Start();

            ApplyLayoutMetrics();
        }

        public string ViewTitle
        {
            get { return _viewTitle; }
            set
            {
                string normalized = string.IsNullOrWhiteSpace(value)
                    ? SlideQueryHelper.AllSubjectsLabel
                    : value.Trim();
                if (!string.Equals(_viewTitle, normalized, StringComparison.Ordinal))
                {
                    _viewTitle = normalized;
                    ApplyLayoutMetrics();
                }
            }
        }

        public int ResultCount
        {
            get { return _resultCount; }
            set
            {
                int normalized = Math.Max(0, value);
                if (_resultCount != normalized)
                {
                    _resultCount = normalized;
                    ApplyLayoutMetrics();
                }
            }
        }

        public void UpdateClock(DateTime now)
        {
            string nextTime = SlideDisplayHelper.FormatClockTime(now);
            if (!string.Equals(_clockTimeText, nextTime, StringComparison.Ordinal))
            {
                _clockTimeText = nextTime;
                ApplyLayoutMetrics();
            }
        }

        public void RebuildFonts()
        {
            Font oldTitle = _titleFont;
            Font oldSummary = _summaryFont;
            Font oldClockTime = _clockTimeFont;
            Font oldClockSub = _clockSubFont;

            Font nextTitle = FontManager.CreateHeadingFont(22F, FontStyle.Bold);
            Font nextSummary = FontManager.CreateFont(16F, FontStyle.Regular);
            Font nextClockTime = FontManager.CreateHeadingFont(18F, FontStyle.Bold);
            Font nextClockSub = FontManager.CreateFont(11F, UiFontWeight.Medium);

            _titleFont = nextTitle;
            _summaryFont = nextSummary;
            _clockTimeFont = nextClockTime;
            _clockSubFont = nextClockSub;

            DisposeFontIfDifferent(oldTitle, nextTitle);
            DisposeFontIfDifferent(oldSummary, nextSummary);
            DisposeFontIfDifferent(oldClockTime, nextClockTime);
            DisposeFontIfDifferent(oldClockSub, nextClockSub);

            ApplyLayoutMetrics();
        }

        public void ApplyLayoutMetrics()
        {
            TopStripLayoutMetrics metrics = MeasureAndComputeLayout();
            _lastMetrics = metrics;

            if (Height != metrics.TotalHeight)
            {
                Height = metrics.TotalHeight;
            }

            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            _lastMetrics = MeasureAndComputeLayout();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(ColorHelper.HeaderBackground);

            float scale = DpiHelper.GetScale(this);
            TopStripLayoutMetrics metrics = MeasureAndComputeLayout();
            _lastMetrics = metrics;

            TextFormatFlags textFlags = TextFormatFlags.Left
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.NoPrefix
                | TextFormatFlags.NoPadding;

            var titleRect = new Rectangle(
                metrics.TitleRect.X,
                metrics.TitleRect.Y,
                metrics.TitleRect.Width,
                metrics.TitleRect.Height);
            TextRenderer.DrawText(
                g,
                _viewTitle,
                _titleFont,
                titleRect,
                ColorHelper.InkBlack,
                textFlags);

            if (metrics.SummaryRect.Width > 8)
            {
                var summaryRect = new Rectangle(
                    metrics.SummaryRect.X,
                    metrics.SummaryRect.Y,
                    metrics.SummaryRect.Width,
                    metrics.SummaryRect.Height);
                TextRenderer.DrawText(
                    g,
                    SlideDisplayHelper.FormatTopStripCountText(_resultCount),
                    _summaryFont,
                    summaryRect,
                    ColorHelper.SecondaryText,
                    textFlags);
            }

            var clockRect = new Rectangle(
                metrics.ClockPillRect.X,
                metrics.ClockPillRect.Y,
                metrics.ClockPillRect.Width,
                metrics.ClockPillRect.Height);
            DrawClockPill(g, clockRect, scale);

            using (var dividerBrush = new SolidBrush(ColorHelper.TopStripDivider))
            {
                g.FillRectangle(dividerBrush, 0, Height - metrics.DividerHeight, Width, metrics.DividerHeight);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _clockTimer.Stop();
                _clockTimer.Tick -= OnClockTimerTick;
                _clockTimer.Dispose();

                _titleFont.Dispose();
                _summaryFont.Dispose();
                _clockTimeFont.Dispose();
                _clockSubFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private TopStripLayoutMetrics MeasureAndComputeLayout()
        {
            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;

            Size titleSize = MeasureLineSize(_viewTitle, _titleFont);
            string summaryText = SlideDisplayHelper.FormatTopStripCountText(_resultCount);
            Size summarySize = MeasureLineSize(summaryText, _summaryFont);
            Size clockSize = MeasureClockPillSize(scale);

            return TopStripLayoutHelper.ComputeLayoutMetrics(
                ClientSize.Width,
                scale,
                uiScale,
                titleSize.Width,
                titleSize.Height,
                summarySize.Width,
                summarySize.Height,
                clockSize.Width,
                clockSize.Height);
        }

        private void DrawClockPill(Graphics g, Rectangle clockPillRect, float scale)
        {
            if (clockPillRect.Width <= 0 || clockPillRect.Height <= 0)
            {
                return;
            }

            var drawRect = new Rectangle(
                clockPillRect.X,
                clockPillRect.Y,
                Math.Max(4, clockPillRect.Width - 1),
                Math.Max(4, clockPillRect.Height - 1));
            AppTheme theme = ThemeManager.Current;
            int radius = DpiHelper.Scale(scale, theme.ClockCornerRadiusLogical);
            float borderW = Math.Max(1.2f, 1.5f * scale);
            using (GraphicsPath pillPath = ColorHelper.CreateRoundedRectPath(drawRect, radius))
            using (var fillBrush = new SolidBrush(ColorHelper.ClockBoxBackground))
            {
                g.FillPath(fillBrush, pillPath);
                if (ColorHelper.ClockBoxBorder.A > 0)
                {
                    using (var borderPen = new Pen(ColorHelper.ClockBoxBorder, borderW))
                    {
                        g.DrawPath(borderPen, pillPath);
                    }
                }
            }

            int timeH = MeasureLineSize(_clockTimeText, _clockTimeFont).Height;
            int subH = MeasureLineSize(SlideDisplayHelper.ClockSubtitleText, _clockSubFont).Height;
            int lineGap = DpiHelper.Scale(scale, 2);
            int totalTextH = timeH + lineGap + subH;
            int topY = drawRect.Y + Math.Max(2, (drawRect.Height - totalTextH) / 2);

            var timeRect = new Rectangle(drawRect.X, topY, drawRect.Width, timeH);
            var subRect = new Rectangle(drawRect.X, topY + timeH + lineGap, drawRect.Width, subH);

            TextRenderer.DrawText(
                g,
                _clockTimeText,
                _clockTimeFont,
                timeRect,
                theme.ClockTimeTextColor,
                TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.NoPrefix
                | TextFormatFlags.NoPadding);

            TextRenderer.DrawText(
                g,
                SlideDisplayHelper.ClockSubtitleText,
                _clockSubFont,
                subRect,
                ColorHelper.SecondaryText,
                TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.NoPrefix
                | TextFormatFlags.NoPadding);
        }

        private Size MeasureClockPillSize(float scale)
        {
            Size timeSize = MeasureLineSize("23:59", _clockTimeFont);
            Size subSize = MeasureLineSize(SlideDisplayHelper.ClockSubtitleText, _clockSubFont);

            int padX = DpiHelper.Scale(scale, 20);
            int padY = DpiHelper.Scale(scale, 10);
            int lineGap = DpiHelper.Scale(scale, 2);

            int w = Math.Max(DpiHelper.Scale(scale, FontManager.ScaleLogical(148)), Math.Max(timeSize.Width, subSize.Width) + padX * 2);
            int h = Math.Max(DpiHelper.Scale(scale, FontManager.ScaleLogical(66)), timeSize.Height + lineGap + subSize.Height + padY * 2);
            return new Size(w, h);
        }

        private void OnClockTimerTick(object sender, EventArgs e)
        {
            UpdateClock(DateTime.Now);
        }

        private static Size MeasureLineSize(string text, Font font)
        {
            return TextRenderer.MeasureText(
                string.IsNullOrEmpty(text) ? " " : text,
                font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        private static void DisposeFontIfDifferent(Font oldFont, Font newFont)
        {
            if (oldFont != null && !ReferenceEquals(oldFont, newFont))
            {
                oldFont.Dispose();
            }
        }
    }
}
