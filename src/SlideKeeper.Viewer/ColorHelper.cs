// 提供 v1.5.3 暖纸课堂皮肤配色表（Claude 客户端暖纸面/墨黑/陶土橙）、安全 Hex 解析与圆角矩形绘制辅助
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace SlideKeeper.Viewer
{
    internal static class ColorHelper
    {
        public static Color PageBackground { get; private set; }
        public static Color SidebarBackground { get; private set; }
        public static Color SurfaceBackground { get; private set; }
        public static Color HeaderBackground { get; private set; }
        public static Color BorderColor { get; private set; }
        public static Color SidebarDivider { get; private set; }
        public static Color TopStripDivider { get; private set; }

        public static Color InkBlack { get; private set; }
        public static Color InkBlackHover { get; private set; }
        public static Color InkBlackPressed { get; private set; }

        public static Color AccentClay { get; private set; }
        public static Color AccentClayDark { get; private set; }
        public static Color AccentClayLight { get; private set; }
        public static Color AccentClayLightHover { get; private set; }

        public static Color PrimaryText { get; private set; }
        public static Color BrandTitleColor { get; private set; }
        public static Color SidebarBrandSubText { get; private set; }
        public static Color SidebarNavText { get; private set; }
        public static Color SidebarNavHoverBackground { get; private set; }
        public static Color SecondaryText { get; private set; }
        public static Color MutedGrayText { get; private set; }
        public static Color MutedText { get; private set; }

        public static Color ClockBoxBackground { get; private set; }
        public static Color ClockBoxBorder { get; private set; }
        public static Color SwitchOffTrack { get; private set; }

        public static Color CardBackground { get; private set; }
        public static Color CardHoverBackground { get; private set; }
        public static Color CardPressedBackground { get; private set; }
        public static Color CardBorder { get; private set; }
        public static Color CardHoverBorder { get; private set; }

        public static Color SearchPillBackground { get; private set; }
        public static Color SearchBoxBackground { get; private set; }
        public static Color SearchBoxBorder { get; private set; }
        public static Color SearchBoxFocusBorder { get; private set; }

        public static Color SubjectBadgeBackground { get; private set; }
        public static Color SubjectBadgeText { get; private set; }
        public static Color SubjectBadgeBorder { get; private set; }
        public static Color AnswerBadgeBackground { get; private set; }
        public static Color AnswerBadgeText { get; private set; }

        public static Color SuccessColor { get; private set; }
        public static Color SuccessBackground { get; private set; }
        public static Color ErrorColor { get; private set; }
        public static Color ErrorBackground { get; private set; }

        public static Color HintBarBackground { get; private set; }
        public static Color HintBarBorder { get; private set; }
        public static Color HintBarText { get; private set; }

        public static Color FormatTagPptColor { get; private set; }
        public static Color FormatTagPptBackground { get; private set; }
        public static Color FormatTagPdfColor { get; private set; }
        public static Color FormatTagPdfBackground { get; private set; }
        public static Color FormatTagOtherColor { get; private set; }
        public static Color FormatTagOtherBackground { get; private set; }

        public static Color OverlayBackdrop { get; private set; }
        public static Color UnclassifiedColor { get; private set; }

        static ColorHelper()
        {
            ApplyTheme(AppTheme.Teal);
        }

        public static void ApplyTheme(AppTheme theme)
        {
            AppTheme src = theme ?? AppTheme.Teal;
            PageBackground = src.PageBackground;
            SidebarBackground = src.SidebarBackground;
            SurfaceBackground = src.SurfaceBackground;
            HeaderBackground = src.HeaderBackground;
            BorderColor = src.BorderColor;
            SidebarDivider = src.SidebarDivider;
            TopStripDivider = src.TopStripDivider;

            InkBlack = src.InkBlack;
            InkBlackHover = src.InkBlackHover;
            InkBlackPressed = src.InkBlackPressed;

            AccentClay = src.AccentClay;
            AccentClayDark = src.AccentClayDark;
            AccentClayLight = src.AccentClayLight;
            AccentClayLightHover = src.AccentClayLightHover;

            PrimaryText = src.PrimaryText;
            BrandTitleColor = src.BrandTitleColor;
            SidebarBrandSubText = src.SidebarBrandSubText;
            SidebarNavText = src.SidebarNavText;
            SidebarNavHoverBackground = src.SidebarNavHoverBackground;
            SecondaryText = src.SecondaryText;
            MutedGrayText = src.MutedGrayText;
            MutedText = src.MutedText;

            ClockBoxBackground = src.ClockBoxBackground;
            ClockBoxBorder = src.ClockBoxBorder;
            SwitchOffTrack = src.SwitchOffTrack;

            CardBackground = src.CardBackground;
            CardHoverBackground = src.CardHoverBackground;
            CardPressedBackground = src.CardPressedBackground;
            CardBorder = src.CardBorder;
            CardHoverBorder = src.CardHoverBorder;

            SearchPillBackground = src.SearchPillBackground;
            SearchBoxBackground = src.SearchBoxBackground;
            SearchBoxBorder = src.SearchBoxBorder;
            SearchBoxFocusBorder = src.SearchBoxFocusBorder;

            SubjectBadgeBackground = src.SubjectBadgeBackground;
            SubjectBadgeText = src.SubjectBadgeText;
            SubjectBadgeBorder = src.SubjectBadgeBorder;
            AnswerBadgeBackground = src.AnswerBadgeBackground;
            AnswerBadgeText = src.AnswerBadgeText;

            SuccessColor = src.SuccessColor;
            SuccessBackground = src.SuccessBackground;
            ErrorColor = src.ErrorColor;
            ErrorBackground = src.ErrorBackground;

            HintBarBackground = src.HintBarBackground;
            HintBarBorder = src.HintBarBorder;
            HintBarText = src.HintBarText;

            FormatTagPptColor = src.FormatTagPptColor;
            FormatTagPptBackground = src.FormatTagPptBackground;
            FormatTagPdfColor = src.FormatTagPdfColor;
            FormatTagPdfBackground = src.FormatTagPdfBackground;
            FormatTagOtherColor = src.FormatTagOtherColor;
            FormatTagOtherBackground = src.FormatTagOtherBackground;

            OverlayBackdrop = src.OverlayBackdrop;
            UnclassifiedColor = src.UnclassifiedColor;
        }

        public static Color ResolveSubjectColor(string subjectName, string ruleColorHex)
        {
            string resolvedHex = SubjectColorPalette.ResolveColorHex(subjectName, ruleColorHex);
            return ParseHexOrDefault(resolvedHex, AccentClay);
        }

        public static Color ParseHexOrDefault(string colorHex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(colorHex))
            {
                return fallback;
            }

            try
            {
                string trimmed = colorHex.Trim();
                if (trimmed.StartsWith("#", StringComparison.Ordinal))
                {
                    trimmed = trimmed.Substring(1);
                }

                if (trimmed.Length == 6)
                {
                    int rgb = int.Parse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    return Color.FromArgb(
                        0xFF,
                        (rgb >> 16) & 0xFF,
                        (rgb >> 8) & 0xFF,
                        rgb & 0xFF);
                }

                if (trimmed.Length == 8)
                {
                    uint argb = uint.Parse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    return Color.FromArgb(unchecked((int)argb));
                }

                return ColorTranslator.FromHtml(colorHex.Trim());
            }
            catch
            {
                return fallback;
            }
        }

        public static Color GetContrastTextColor(Color background)
        {
            return GetRelativeLuminance(background) > 0.80 ? PrimaryText : Color.White;
        }

        public static Color AdjustBrightness(Color color, float factor)
        {
            int r = ClampByte((int)Math.Round(color.R * factor));
            int g = ClampByte((int)Math.Round(color.G * factor));
            int b = ClampByte((int)Math.Round(color.B * factor));
            return Color.FromArgb(color.A, r, g, b);
        }

        public static Color Blend(Color baseColor, Color targetColor, float amount)
        {
            float t = Math.Max(0.0f, Math.Min(1.0f, amount));
            int r = ClampByte((int)Math.Round(baseColor.R + (targetColor.R - baseColor.R) * t));
            int g = ClampByte((int)Math.Round(baseColor.G + (targetColor.G - baseColor.G) * t));
            int b = ClampByte((int)Math.Round(baseColor.B + (targetColor.B - baseColor.B) * t));
            return Color.FromArgb(baseColor.A, r, g, b);
        }

        public static GraphicsPath CreateRoundedRectPath(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }

            int maxRadius = Math.Min(bounds.Width, bounds.Height) / 2;
            int r = Math.Max(1, Math.Min(radius, maxRadius));
            int diameter = r * 2;

            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static double GetRelativeLuminance(Color color)
        {
            return (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255.0;
        }

        private static int ClampByte(int value)
        {
            if (value < 0)
            {
                return 0;
            }

            return value > 255 ? 255 : value;
        }
    }
}
