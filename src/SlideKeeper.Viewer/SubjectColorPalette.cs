// 提供 v1.5.3 暖纸课堂统一学科配色纯映射（不依赖 System.Drawing / WinForms），供界面与单元测试共同调用
using System;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 学科显示色纯映射逻辑：支持「蓝绿（Teal）」与「暖纸课堂（WarmPaper）」双皮肤实时切换。
    /// </summary>
    public static class SubjectColorPalette
    {
        public const string UnifiedPrimaryHex = "#C96442";
        public const string UnifiedBadgeBackgroundHex = "#DCEAE8";
        public const string UnifiedBadgeTextHex = "#2F6F6A";
        public const string UnifiedBadgeBorderHex = "#9DBEBA";

        public const string TealPrimaryHex = "#0EA5A3";
        public const string TealBadgeBackgroundHex = "#E3FBF9";
        public const string TealBadgeTextHex = "#0B8683";
        public const string TealBadgeBorderHex = "Transparent";

        public const string DefaultUnclassifiedHex = UnifiedPrimaryHex;

        private static string _activeSkinTheme = AppConfig.DefaultSkinTheme;

        public static string ActiveSkinTheme => _activeSkinTheme;

        public static void SetSkinTheme(string skinTheme)
        {
            _activeSkinTheme = AppConfig.NormalizeSkinTheme(skinTheme);
        }

        public static string ResolveColorHex(string subjectName, string ruleColorHex)
        {
            return ResolveColorHexForTheme(subjectName, ruleColorHex, _activeSkinTheme);
        }

        public static string ResolveColorHexForTheme(string subjectName, string ruleColorHex, string skinTheme)
        {
            return string.Equals(AppConfig.NormalizeSkinTheme(skinTheme), AppConfig.SkinThemeWarmPaper, StringComparison.Ordinal)
                ? UnifiedPrimaryHex
                : TealPrimaryHex;
        }

        public static string ResolveBadgeBackgroundHex(string subjectName)
        {
            return ResolveBadgeBackgroundHexForTheme(subjectName, _activeSkinTheme);
        }

        public static string ResolveBadgeBackgroundHexForTheme(string subjectName, string skinTheme)
        {
            return string.Equals(AppConfig.NormalizeSkinTheme(skinTheme), AppConfig.SkinThemeWarmPaper, StringComparison.Ordinal)
                ? UnifiedBadgeBackgroundHex
                : TealBadgeBackgroundHex;
        }

        public static string ResolveBadgeTextHex(string subjectName)
        {
            return ResolveBadgeTextHexForTheme(subjectName, _activeSkinTheme);
        }

        public static string ResolveBadgeTextHexForTheme(string subjectName, string skinTheme)
        {
            return string.Equals(AppConfig.NormalizeSkinTheme(skinTheme), AppConfig.SkinThemeWarmPaper, StringComparison.Ordinal)
                ? UnifiedBadgeTextHex
                : TealBadgeTextHex;
        }

        public static string ResolveBadgeBorderHex(string subjectName)
        {
            return ResolveBadgeBorderHexForTheme(subjectName, _activeSkinTheme);
        }

        public static string ResolveBadgeBorderHexForTheme(string subjectName, string skinTheme)
        {
            return string.Equals(AppConfig.NormalizeSkinTheme(skinTheme), AppConfig.SkinThemeWarmPaper, StringComparison.Ordinal)
                ? UnifiedBadgeBorderHex
                : TealBadgeBorderHex;
        }
    }
}
