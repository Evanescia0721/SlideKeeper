// 底部暖纸提示条控件（v1.5.3 暖纸课堂）：圆角矩形暖米灰底 #EFEBE0 + 细边 #E3DDCC + 信息圆圈图标 + 「点击任意一行课件即可全屏放映，放映中按 Esc 可退出返回列表」
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    internal sealed class HintBarPanel : Panel
    {
        public const int CornerRadiusLogical = 12;

        private Font _hintFont;

        public HintBarPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            BackColor = ColorHelper.PageBackground;
            _hintFont = FontManager.CreateFont(13.5F, UiFontWeight.Medium);
            UpdateMetrics();
        }

        public void RebuildFonts()
        {
            Font oldFont = _hintFont;
            Font nextFont = FontManager.CreateFont(13.5F, UiFontWeight.Medium);
            _hintFont = nextFont;
            if (oldFont != null && !ReferenceEquals(oldFont, nextFont))
            {
                oldFont.Dispose();
            }

            UpdateMetrics();
        }

        public void UpdateMetrics()
        {
            float scale = DpiHelper.GetScale(this);
            int padY = DpiHelper.Scale(scale, FontManager.ScaleLogical(16));
            int iconSize = DpiHelper.Scale(scale, FontManager.ScaleLogical(22));
            int textH = TextRenderer.MeasureText(
                SlideDisplayHelper.BottomHintText,
                _hintFont,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height;

            int targetH = Math.Max(DpiHelper.Scale(scale, FontManager.ScaleLogical(58)), Math.Max(iconSize, textH) + padY * 2);
            if (Height != targetH)
            {
                Height = targetH;
            }

            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(ColorHelper.PageBackground);

            float scale = DpiHelper.GetScale(this);
            var barRect = new Rectangle(1, 1, Math.Max(4, Width - 3), Math.Max(4, Height - 3));
            int radius = DpiHelper.Scale(scale, ThemeManager.Current.HintBarCornerRadiusLogical);

            using (GraphicsPath barPath = ColorHelper.CreateRoundedRectPath(barRect, radius))
            using (var bgBrush = new SolidBrush(ColorHelper.HintBarBackground))
            using (var borderPen = new Pen(ColorHelper.HintBarBorder, Math.Max(1.0f, scale)))
            {
                g.FillPath(bgBrush, barPath);
                g.DrawPath(borderPen, barPath);
            }

            int padX = DpiHelper.Scale(scale, FontManager.ScaleLogical(24));
            int iconSize = DpiHelper.Scale(scale, FontManager.ScaleLogical(22));
            int iconY = barRect.Y + (barRect.Height - iconSize) / 2;
            var iconRect = new Rectangle(barRect.X + padX, iconY, iconSize, iconSize);
            DrawInfoIcon(g, iconRect, scale);

            int textX = iconRect.Right + DpiHelper.Scale(scale, FontManager.ScaleLogical(14));
            int textW = Math.Max(40, barRect.Right - padX - textX);
            var textRect = new Rectangle(textX, barRect.Y, textW, barRect.Height);

            TextRenderer.DrawText(
                g,
                SlideDisplayHelper.BottomHintText,
                _hintFont,
                textRect,
                ColorHelper.HintBarText,
                TextFormatFlags.Left
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.SingleLine
                | TextFormatFlags.NoPrefix
                | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _hintFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private static void DrawInfoIcon(Graphics g, Rectangle bounds, float scale)
        {
            float strokeW = Math.Max(1.8f, 2.0f * scale);
            using (var pen = new Pen(ColorHelper.HintBarText, strokeW))
            using (var dotBrush = new SolidBrush(ColorHelper.HintBarText))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawEllipse(pen, bounds);

                float cx = bounds.X + bounds.Width * 0.5f;
                float dotR = Math.Max(1.2f, bounds.Width * 0.065f);
                float dotY = bounds.Y + bounds.Height * 0.31f;
                g.FillEllipse(dotBrush, cx - dotR, dotY - dotR, dotR * 2f, dotR * 2f);

                float stemTop = bounds.Y + bounds.Height * 0.48f;
                float stemBottom = bounds.Y + bounds.Height * 0.72f;
                g.DrawLine(pen, cx, stemTop, cx, stemBottom);
            }
        }
    }
}
