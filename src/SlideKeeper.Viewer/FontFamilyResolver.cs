// 提供不依赖 System.Drawing / WinForms 的普惠体三档字重族名映射、缺失回退判定及 viewer.log 安全写入辅助
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    public enum UiFontWeight
    {
        Regular = 0,
        Medium = 1,
        Bold = 2
    }

    internal sealed class FontFamilyDescriptor
    {
        public FontFamilyDescriptor(string name, bool supportsRegular, bool supportsBold)
        {
            Name = name ?? string.Empty;
            SupportsRegular = supportsRegular;
            SupportsBold = supportsBold;
        }

        public string Name { get; private set; }
        public bool SupportsRegular { get; private set; }
        public bool SupportsBold { get; private set; }
    }

    internal sealed class FontTierSelection
    {
        public FontTierSelection(string familyName, bool useBoldStyle)
        {
            FamilyName = familyName ?? string.Empty;
            UseBoldStyle = useBoldStyle;
        }

        public string FamilyName { get; private set; }
        public bool UseBoldStyle { get; private set; }
    }

    internal sealed class FontMappingResult
    {
        public FontMappingResult(
            bool isFallback,
            FontTierSelection regular,
            FontTierSelection medium,
            FontTierSelection bold,
            string failureReason)
        {
            IsFallback = isFallback;
            Regular = regular;
            Medium = medium;
            Bold = bold;
            FailureReason = failureReason ?? string.Empty;
        }

        public bool IsFallback { get; private set; }
        public FontTierSelection Regular { get; private set; }
        public FontTierSelection Medium { get; private set; }
        public FontTierSelection Bold { get; private set; }
        public string FailureReason { get; private set; }

        public FontTierSelection GetTier(UiFontWeight weight)
        {
            switch (weight)
            {
                case UiFontWeight.Medium:
                    return Medium;
                case UiFontWeight.Bold:
                    return Bold;
                case UiFontWeight.Regular:
                default:
                    return Regular;
            }
        }

        public static FontMappingResult CreateFallback(string reason)
        {
            return new FontMappingResult(
                true,
                new FontTierSelection(FontFamilyResolver.FallbackFontFamily, false),
                new FontTierSelection(FontFamilyResolver.FallbackFontFamily, false),
                new FontTierSelection(FontFamilyResolver.FallbackFontFamily, true),
                reason);
        }
    }

    internal static class FontFamilyResolver
    {
        public const string FallbackFontFamily = "Microsoft YaHei UI";
        public const string FontsDirectoryName = "fonts";
        public const float StandardUiScaleFactor = 1.0f;
        public const float LargeUiScaleFactor = 1.25f;

        internal static readonly string[] FontFileNames = new[]
        {
            "AlibabaPuHuiTi-3-55-Regular.ttf",
            "AlibabaPuHuiTi-3-65-Medium.ttf",
            "AlibabaPuHuiTi-3-85-Bold.ttf"
        };

        internal static readonly string[] SerifFontStack = new[]
        {
            "Georgia",
            "Times New Roman",
            "SimSun",
            "宋体"
        };

        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        /// <summary>
        /// 纯函数：从系统已安装字体族中按暖纸课堂 serif 字栈优先级（Georgia / Times New Roman / SimSun / 宋体）选择衬线字体，缺失时返回 null 以回退系统默认 serif。
        /// </summary>
        public static string ResolveSerifFamilyName(IEnumerable<string> availableFamilies)
        {
            if (availableFamilies == null)
            {
                return null;
            }

            var lookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string family in availableFamilies)
            {
                if (!string.IsNullOrWhiteSpace(family))
                {
                    string trimmed = family.Trim();
                    if (!lookup.ContainsKey(trimmed))
                    {
                        lookup[trimmed] = trimmed;
                    }
                }
            }

            for (int i = 0; i < SerifFontStack.Length; i++)
            {
                string matched;
                if (lookup.TryGetValue(SerifFontStack[i], out matched))
                {
                    return matched;
                }
            }

            return null;
        }

        /// <summary>
        /// 纯函数：将配置中的 ViewerFontScale 映射为界面集中缩放系数（Standard=1.0、Large=1.25）。
        /// </summary>
        public static float ResolveUiScaleFactor(string viewerFontScale)
        {
            return AppConfig.IsLargeFontScale(viewerFontScale)
                ? LargeUiScaleFactor
                : StandardUiScaleFactor;
        }

        /// <summary>
        /// 纯函数：在 Standard 与 Large 字号档位间切换。
        /// </summary>
        public static string ToggleViewerFontScale(string currentScale)
        {
            return AppConfig.IsLargeFontScale(currentScale)
                ? AppConfig.FontScaleStandard
                : AppConfig.FontScaleLarge;
        }

        /// <summary>
        /// 纯函数：生成顶栏字号切换按钮文案。
        /// </summary>
        public static string FormatFontScaleToggleText(string viewerFontScale)
        {
            return AppConfig.IsLargeFontScale(viewerFontScale)
                ? "字号：大屏"
                : "字号：标准";
        }

        /// <summary>
        /// 纯函数：按缩放系数缩放字号（1.0 档位保持原值不变，零精度损耗）。
        /// </summary>
        public static float ScalePointSize(float basePointSize, float uiScaleFactor)
        {
            return uiScaleFactor <= 1.0001f ? basePointSize : basePointSize * uiScaleFactor;
        }

        /// <summary>
        /// 纯函数：按缩放系数缩放逻辑像素尺寸（1.0 档位保持原值不变，一像素不动）。
        /// </summary>
        public static int ScaleLogicalPx(int baseLogicalPx, float uiScaleFactor)
        {
            return uiScaleFactor <= 1.0001f
                ? baseLogicalPx
                : (int)Math.Round(baseLogicalPx * uiScaleFactor);
        }

        /// <summary>
        /// 纯函数：根据程序基目录拼接外置 fonts 子目录路径。
        /// </summary>
        public static string ResolveFontsDirectory(string baseDirectory)
        {
            if (string.IsNullOrWhiteSpace(baseDirectory))
            {
                return string.Empty;
            }

            return CombinePathPreservingSeparator(baseDirectory, FontsDirectoryName);
        }

        /// <summary>
        /// 纯函数：根据程序基目录拼接三个外置普惠体 TTF 的完整路径（顺序：55 Regular / 65 Medium / 85 Bold）。
        /// </summary>
        public static string[] ResolveFontFilePaths(string baseDirectory)
        {
            string fontsDir = ResolveFontsDirectory(baseDirectory);
            if (string.IsNullOrEmpty(fontsDir))
            {
                return new string[0];
            }

            var paths = new string[FontFileNames.Length];
            for (int i = 0; i < FontFileNames.Length; i++)
            {
                paths[i] = CombinePathPreservingSeparator(fontsDir, FontFileNames[i]);
            }

            return paths;
        }

        /// <summary>
        /// 纯函数：针对外置按需加载场景映射可用字重；缺部分字重时由已加载字体补位，全部缺失时回退系统字体。
        /// </summary>
        public static FontMappingResult ResolveExternalFamilyMapping(IEnumerable<FontFamilyDescriptor> descriptors)
        {
            if (descriptors == null)
            {
                return FontMappingResult.CreateFallback("未发现任何可用外部字体族");
            }

            var valid = new List<FontFamilyDescriptor>();
            foreach (FontFamilyDescriptor item in descriptors)
            {
                if (item != null
                    && !string.IsNullOrWhiteSpace(item.Name)
                    && (item.SupportsRegular || item.SupportsBold))
                {
                    valid.Add(new FontFamilyDescriptor(item.Name.Trim(), item.SupportsRegular, item.SupportsBold));
                }
            }

            if (valid.Count == 0)
            {
                return FontMappingResult.CreateFallback("未发现任何可用外部字体族");
            }

            FontFamilyDescriptor regular = FindRegularCandidate(valid);
            FontFamilyDescriptor medium = FindMediumCandidate(valid);
            FontFamilyDescriptor explicitBold = FindExplicitBoldCandidate(valid);
            FontFamilyDescriptor anyAvailable = regular ?? medium ?? explicitBold ?? valid[0];

            FontTierSelection regularTier = regular != null
                ? new FontTierSelection(regular.Name, false)
                : new FontTierSelection(anyAvailable.Name, !anyAvailable.SupportsRegular && anyAvailable.SupportsBold);

            FontTierSelection mediumTier;
            if (medium != null)
            {
                mediumTier = new FontTierSelection(medium.Name, false);
            }
            else if (regular != null)
            {
                mediumTier = new FontTierSelection(regular.Name, false);
            }
            else
            {
                mediumTier = new FontTierSelection(anyAvailable.Name, !anyAvailable.SupportsRegular && anyAvailable.SupportsBold);
            }

            FontTierSelection boldTier;
            if (explicitBold != null)
            {
                boldTier = new FontTierSelection(explicitBold.Name, explicitBold.SupportsBold || !explicitBold.SupportsRegular);
            }
            else if (regular != null && regular.SupportsBold)
            {
                // 阿里巴巴普惠体 3.0 的 85 Bold 在 Windows NameID 1 下与 55 Regular 同族（NameID 2 = Bold）
                boldTier = new FontTierSelection(regular.Name, true);
            }
            else if (medium != null)
            {
                boldTier = new FontTierSelection(medium.Name, true);
            }
            else
            {
                boldTier = new FontTierSelection(anyAvailable.Name, true);
            }

            return new FontMappingResult(false, regularTier, mediumTier, boldTier, string.Empty);
        }

        /// <summary>
        /// 纯函数：根据已发现的字体族名列表按语义映射 Regular(55)/Medium(65)/Bold(85) 三档，缺项或未全加载时判定回退。
        /// </summary>
        public static FontMappingResult ResolveFamilyMapping(
            IEnumerable<string> familyNames,
            bool allResourcesLoaded = true)
        {
            if (familyNames == null)
            {
                return FontMappingResult.CreateFallback("字体族列表为空");
            }

            var descriptors = new List<FontFamilyDescriptor>();
            foreach (string name in familyNames)
            {
                if (!string.IsNullOrWhiteSpace(name))
                {
                    descriptors.Add(new FontFamilyDescriptor(name.Trim(), true, false));
                }
            }

            return ResolveFamilyMapping(descriptors, allResourcesLoaded);
        }

        /// <summary>
        /// 纯函数：支持样式可用性描述的字体族语义映射（兼容 85 Bold 与 55 Regular 共用 GDI 族名的情况）。
        /// </summary>
        public static FontMappingResult ResolveFamilyMapping(
            IEnumerable<FontFamilyDescriptor> descriptors,
            bool allResourcesLoaded = true)
        {
            if (!allResourcesLoaded)
            {
                return FontMappingResult.CreateFallback("嵌入字体资源未全部加载成功");
            }

            if (descriptors == null)
            {
                return FontMappingResult.CreateFallback("字体族描述列表为空");
            }

            var valid = new List<FontFamilyDescriptor>();
            foreach (FontFamilyDescriptor item in descriptors)
            {
                if (item != null && !string.IsNullOrWhiteSpace(item.Name))
                {
                    valid.Add(new FontFamilyDescriptor(item.Name.Trim(), item.SupportsRegular, item.SupportsBold));
                }
            }

            if (valid.Count == 0)
            {
                return FontMappingResult.CreateFallback("未发现任何可用字体族");
            }

            FontFamilyDescriptor regular = FindRegularCandidate(valid);
            FontFamilyDescriptor medium = FindMediumCandidate(valid);
            FontFamilyDescriptor explicitBold = FindExplicitBoldCandidate(valid);

            if (regular == null || !regular.SupportsRegular)
            {
                return FontMappingResult.CreateFallback("缺少 55 Regular 常规字重");
            }

            if (medium == null || !medium.SupportsRegular)
            {
                return FontMappingResult.CreateFallback("缺少 65 Medium 中粗字重");
            }

            FontTierSelection regularTier = new FontTierSelection(regular.Name, false);
            FontTierSelection mediumTier = new FontTierSelection(medium.Name, false);
            FontTierSelection boldTier;

            if (explicitBold != null)
            {
                boldTier = new FontTierSelection(explicitBold.Name, explicitBold.SupportsBold);
            }
            else if (regular.SupportsBold)
            {
                // 阿里巴巴普惠体 3.0 的 85 Bold 在 Windows NameID 1 下与 55 Regular 同族（NameID 2 = Bold）
                boldTier = new FontTierSelection(regular.Name, true);
            }
            else
            {
                return FontMappingResult.CreateFallback("缺少 85 Bold 粗体字重");
            }

            return new FontMappingResult(false, regularTier, mediumTier, boldTier, string.Empty);
        }

        public static void TryAppendFallbackLog(string configDir, string reason)
        {
            if (string.IsNullOrWhiteSpace(configDir))
            {
                return;
            }

            try
            {
                string root = Path.GetPathRoot(configDir);
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    return;
                }

                // 仅在 agent.log 所在的 _Config 目录已存在时写入，绝不主动建目录
                if (!Directory.Exists(configDir))
                {
                    return;
                }

                string logPath = Path.Combine(configDir, "viewer.log");
                string safeReason = string.IsNullOrWhiteSpace(reason)
                    ? "未知原因"
                    : reason.Replace("\r", " ").Replace("\n", " ").Trim();
                string line = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:yyyy-MM-dd HH:mm:ss} [WARN] 普惠体加载失败，已回退 {1}: {2}{3}",
                    DateTime.Now,
                    FallbackFontFamily,
                    safeReason,
                    Environment.NewLine);

                byte[] bytes = Utf8NoBom.GetBytes(line);
                using (var fs = new FileStream(logPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
                {
                    fs.Seek(0, SeekOrigin.End);
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
            }
            catch
            {
                // 日志写入失败静默忽略
            }
        }

        private static FontFamilyDescriptor FindRegularCandidate(List<FontFamilyDescriptor> candidates)
        {
            return PickBestCandidate(
                candidates,
                item => item != null && item.SupportsRegular
                    ? ScoreCandidate(item.Name, "55", "regular", "常规", "65", "medium", "中粗", "85", "bold", "粗体")
                    : 0);
        }

        private static FontFamilyDescriptor FindMediumCandidate(List<FontFamilyDescriptor> candidates)
        {
            return PickBestCandidate(
                candidates,
                item => item != null && item.SupportsRegular
                    ? ScoreCandidate(item.Name, "65", "medium", "中粗", "55", "regular", "常规", "85", "bold", "粗体")
                    : 0);
        }

        private static FontFamilyDescriptor FindExplicitBoldCandidate(List<FontFamilyDescriptor> candidates)
        {
            return PickBestCandidate(
                candidates,
                item => item != null
                    ? ScoreCandidate(item.Name, "85", "bold", "粗体", "55", "regular", "常规", "65", "medium", "中粗")
                    : 0);
        }

        private static FontFamilyDescriptor PickBestCandidate(
            List<FontFamilyDescriptor> candidates,
            Func<FontFamilyDescriptor, int> scorer)
        {
            FontFamilyDescriptor best = null;
            int bestScore = 0;

            for (int i = 0; i < candidates.Count; i++)
            {
                FontFamilyDescriptor item = candidates[i];
                int score = scorer(item);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = item;
                }
            }

            return bestScore > 0 ? best : null;
        }

        private static int ScoreCandidate(
            string name,
            string numberToken,
            string primaryWord,
            string localizedWord,
            params string[] excludedTokens)
        {
            bool hasNumber = ContainsToken(name, numberToken);
            bool hasWord = ContainsToken(name, primaryWord) || ContainsToken(name, localizedWord);
            bool hasOtherWeight = false;

            for (int i = 0; i < excludedTokens.Length; i++)
            {
                if (ContainsToken(name, excludedTokens[i]))
                {
                    hasOtherWeight = true;
                    break;
                }
            }

            if (hasNumber && hasWord)
            {
                return 100;
            }

            if (hasNumber && !hasOtherWeight)
            {
                return 80;
            }

            if (hasWord && !hasOtherWeight)
            {
                return 60;
            }

            return 0;
        }

        private static bool ContainsToken(string text, string token)
        {
            return !string.IsNullOrEmpty(text)
                && text.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static string CombinePathPreservingSeparator(string directory, string child)
        {
            string trimmed = directory.Trim();
            char separator = DetectDirectorySeparator(trimmed);
            string withoutTrailing = trimmed.TrimEnd('\\', '/');
            if (withoutTrailing.Length == 0)
            {
                return separator + child;
            }

            return withoutTrailing + separator + child;
        }

        private static char DetectDirectorySeparator(string path)
        {
            if (path.IndexOf('\\') >= 0)
            {
                return '\\';
            }

            if (path.IndexOf('/') >= 0)
            {
                return '/';
            }

            return Path.DirectorySeparatorChar;
        }
    }
}
