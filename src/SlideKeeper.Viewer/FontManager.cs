// 管理外置 fonts 目录阿里巴巴普惠体 3.0 三档字重的 PrivateFontCollection.AddFontFile 加载及 Microsoft YaHei UI 回退创建
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    internal static class FontManager
    {
        public const string FallbackFontFamily = FontFamilyResolver.FallbackFontFamily;
        private const uint FrPrivate = 0x10;

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern int AddFontResourceEx(string name, uint fl, IntPtr res);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern bool RemoveFontResourceEx(string name, uint fl, IntPtr res);

        private static readonly object SyncRoot = new object();

        private static volatile string _uiScaleName = AppConfig.FontScaleStandard;
        private static volatile float _uiScaleFactor = FontFamilyResolver.StandardUiScaleFactor;

        private static bool _initialized;
        private static PrivateFontCollection _privateFonts;
        private static readonly Dictionary<string, FontFamily> _loadedFamilies =
            new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
        private static FontMappingResult _mapping = FontMappingResult.CreateFallback("尚未初始化");
        private static string _resolvedSerifFamilyName;

        public static bool IsUsingFallback
        {
            get
            {
                EnsureInitialized(null);
                lock (SyncRoot)
                {
                    return _mapping.IsFallback;
                }
            }
        }

        public static string CurrentUiScaleName
        {
            get { return _uiScaleName; }
        }

        public static string ResolvedSerifFamilyName
        {
            get
            {
                EnsureInitialized(null);
                lock (SyncRoot)
                {
                    return _resolvedSerifFamilyName;
                }
            }
        }

        public static float UiScaleFactor
        {
            get { return _uiScaleFactor; }
        }

        public static float ResolveScaleFactor(string viewerFontScale)
        {
            return FontFamilyResolver.ResolveUiScaleFactor(viewerFontScale);
        }

        public static void SetUiScale(string viewerFontScale)
        {
            string normalized = AppConfig.NormalizeViewerFontScale(viewerFontScale);
            float factor = FontFamilyResolver.ResolveUiScaleFactor(normalized);
            lock (SyncRoot)
            {
                _uiScaleName = normalized;
                _uiScaleFactor = factor;
            }
        }

        public static float ScalePointSize(float basePointSize)
        {
            return FontFamilyResolver.ScalePointSize(basePointSize, _uiScaleFactor);
        }

        public static int ScaleLogical(int baseLogicalPx)
        {
            return FontFamilyResolver.ScaleLogicalPx(baseLogicalPx, _uiScaleFactor);
        }

        public static void Initialize(string libraryRootOverride = null)
        {
            EnsureInitialized(libraryRootOverride);
        }

        public static Font CreateFont(float pointSize, FontStyle style = FontStyle.Regular)
        {
            UiFontWeight weight = (style & FontStyle.Bold) != 0 ? UiFontWeight.Bold : UiFontWeight.Regular;
            return CreateFont(pointSize, weight, style);
        }

        public static Font CreateFont(float pointSize, UiFontWeight weight, FontStyle style = FontStyle.Regular)
        {
            EnsureInitialized(null);

            float effectivePointSize = ScalePointSize(pointSize);
            FontMappingResult mapping;
            FontFamily privateFamily = null;

            lock (SyncRoot)
            {
                mapping = _mapping;
                FontTierSelection tier = mapping.GetTier(weight);
                if (!mapping.IsFallback && tier != null)
                {
                    _loadedFamilies.TryGetValue(tier.FamilyName, out privateFamily);
                }
            }

            if (!mapping.IsFallback && privateFamily != null)
            {
                FontTierSelection tier = mapping.GetTier(weight);
                FontStyle targetStyle = tier.UseBoldStyle ? (style | FontStyle.Bold) : (style & ~FontStyle.Bold);
                FontStyle safeStyle = ResolveAvailableStyle(privateFamily, targetStyle, tier.UseBoldStyle);

                try
                {
                    return new Font(privateFamily, effectivePointSize, safeStyle, GraphicsUnit.Point);
                }
                catch
                {
                    // 私有字体构造异常时静默回退微软雅黑
                }
            }

            return CreateFallbackFont(effectivePointSize, weight, style);
        }

        /// <summary>
        /// 按当前皮肤创建标题字体：蓝绿主题统一使用无衬线思源字体，暖纸课堂使用衬线字体。
        /// </summary>
        public static Font CreateHeadingFont(float pointSize, FontStyle style = FontStyle.Regular)
        {
            return ThemeManager.Current.UseSerifForHeadings
                ? CreateSerifFont(pointSize, style)
                : CreateFont(pointSize, style);
        }

        public static Font CreateSerifFont(float pointSize, FontStyle style = FontStyle.Regular)
        {
            EnsureInitialized(null);

            float effectivePointSize = ScalePointSize(pointSize);
            string serifFamilyName;
            lock (SyncRoot)
            {
                serifFamilyName = _resolvedSerifFamilyName;
            }

            if (!string.IsNullOrEmpty(serifFamilyName))
            {
                try
                {
                    using (var fam = new FontFamily(serifFamilyName))
                    {
                        FontStyle safeStyle = ResolveAvailableStyle(fam, style, (style & FontStyle.Bold) != 0);
                        return new Font(serifFamilyName, effectivePointSize, safeStyle, GraphicsUnit.Point);
                    }
                }
                catch
                {
                    // 指定衬线族创建失败时静默回退系统默认 serif
                }
            }

            try
            {
                FontFamily genericSerif = FontFamily.GenericSerif;
                FontStyle safeStyle = ResolveAvailableStyle(genericSerif, style, (style & FontStyle.Bold) != 0);
                return new Font(genericSerif, effectivePointSize, safeStyle, GraphicsUnit.Point);
            }
            catch
            {
                try
                {
                    return new Font(FontFamily.GenericSerif, effectivePointSize, FontStyle.Regular, GraphicsUnit.Point);
                }
                catch
                {
                    UiFontWeight weight = (style & FontStyle.Bold) != 0 ? UiFontWeight.Bold : UiFontWeight.Regular;
                    return CreateFallbackFont(effectivePointSize, weight, style);
                }
            }
        }

        private static void EnsureInitialized(string libraryRootOverride)
        {
            lock (SyncRoot)
            {
                if (_initialized)
                {
                    return;
                }

                _initialized = true;
                _resolvedSerifFamilyName = ResolveInstalledSerifFamilyName();
                LoadExternalFontsInternal(libraryRootOverride);
            }
        }

        private static string ResolveInstalledSerifFamilyName()
        {
            try
            {
                using (var installed = new InstalledFontCollection())
                {
                    FontFamily[] families = installed.Families;
                    var names = new List<string>(families.Length);
                    for (int i = 0; i < families.Length; i++)
                    {
                        if (families[i] != null && !string.IsNullOrWhiteSpace(families[i].Name))
                        {
                            names.Add(families[i].Name);
                        }
                    }

                    return FontFamilyResolver.ResolveSerifFamilyName(names);
                }
            }
            catch
            {
                return null;
            }
        }

        private static void LoadExternalFontsInternal(string libraryRootOverride)
        {
            PrivateFontCollection collection = null;

            try
            {
                string[] fontPaths = FontFamilyResolver.ResolveFontFilePaths(AppDomain.CurrentDomain.BaseDirectory);
                if (fontPaths.Length == 0)
                {
                    _mapping = FontMappingResult.CreateFallback("程序基目录无效");
                    LogFallbackToExistingConfigDir(libraryRootOverride, _mapping.FailureReason);
                    return;
                }

                collection = new PrivateFontCollection();
                var gdiRegisteredPaths = new List<string>();
                int loadedCount = 0;

                for (int i = 0; i < fontPaths.Length; i++)
                {
                    string fontPath = fontPaths[i];
                    if (string.IsNullOrWhiteSpace(fontPath) || !File.Exists(fontPath))
                    {
                        continue;
                    }

                    try
                    {
                        collection.AddFontFile(fontPath);
                        if (TryRegisterGdiPrivateFont(fontPath))
                        {
                            gdiRegisteredPaths.Add(fontPath);
                        }
                        loadedCount++;
                    }
                    catch
                    {
                        // 单个字体文件加载失败时跳过，保留其余已加载字重
                    }
                }

                if (loadedCount == 0)
                {
                    RemoveGdiPrivateFontsQuietly(gdiRegisteredPaths);
                    DisposeFontCollectionQuietly(collection);
                    _mapping = FontMappingResult.CreateFallback("fonts 目录下未找到可用的普惠体 TTF 文件");
                    LogFallbackToExistingConfigDir(libraryRootOverride, _mapping.FailureReason);
                    return;
                }

                FontFamily[] families = collection.Families;
                var descriptors = new List<FontFamilyDescriptor>(families.Length);
                var familyLookup = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < families.Length; i++)
                {
                    FontFamily family = families[i];
                    if (family == null || string.IsNullOrWhiteSpace(family.Name))
                    {
                        continue;
                    }

                    bool hasRegular = SafeIsStyleAvailable(family, FontStyle.Regular);
                    bool hasBold = SafeIsStyleAvailable(family, FontStyle.Bold);
                    descriptors.Add(new FontFamilyDescriptor(family.Name, hasRegular, hasBold));

                    if (!familyLookup.ContainsKey(family.Name))
                    {
                        familyLookup[family.Name] = family;
                    }
                }

                FontMappingResult mapping = FontFamilyResolver.ResolveExternalFamilyMapping(descriptors);
                if (mapping.IsFallback)
                {
                    RemoveGdiPrivateFontsQuietly(gdiRegisteredPaths);
                    DisposeFontCollectionQuietly(collection);
                    _mapping = mapping;
                    LogFallbackToExistingConfigDir(libraryRootOverride, mapping.FailureReason);
                    return;
                }

                _privateFonts = collection;
                _loadedFamilies.Clear();
                foreach (KeyValuePair<string, FontFamily> pair in familyLookup)
                {
                    _loadedFamilies[pair.Key] = pair.Value;
                }

                _mapping = mapping;
            }
            catch (Exception ex)
            {
                DisposeFontCollectionQuietly(collection);
                _mapping = FontMappingResult.CreateFallback(ex.Message);
                LogFallbackToExistingConfigDir(libraryRootOverride, ex.Message);
            }
        }

        private static bool TryRegisterGdiPrivateFont(string fontPath)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return false;
            }

            try
            {
                return AddFontResourceEx(fontPath, FrPrivate, IntPtr.Zero) > 0;
            }
            catch
            {
                return false;
            }
        }

        private static void RemoveGdiPrivateFontsQuietly(List<string> fontPaths)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || fontPaths == null)
            {
                return;
            }

            for (int i = 0; i < fontPaths.Count; i++)
            {
                try
                {
                    RemoveFontResourceEx(fontPaths[i], FrPrivate, IntPtr.Zero);
                }
                catch
                {
                    // 忽略清理异常
                }
            }
        }

        private static bool SafeIsStyleAvailable(FontFamily family, FontStyle style)
        {
            try
            {
                return family.IsStyleAvailable(style);
            }
            catch
            {
                return false;
            }
        }

        private static FontStyle ResolveAvailableStyle(FontFamily family, FontStyle preferred, bool preferBold)
        {
            if (SafeIsStyleAvailable(family, preferred))
            {
                return preferred;
            }

            if (preferBold && SafeIsStyleAvailable(family, FontStyle.Bold))
            {
                return FontStyle.Bold;
            }

            if (SafeIsStyleAvailable(family, FontStyle.Regular))
            {
                return FontStyle.Regular;
            }

            if (SafeIsStyleAvailable(family, FontStyle.Bold))
            {
                return FontStyle.Bold;
            }

            return preferred;
        }

        private static Font CreateFallbackFont(float pointSize, UiFontWeight weight, FontStyle requestedStyle)
        {
            FontStyle fallbackStyle = weight == UiFontWeight.Bold
                ? (requestedStyle | FontStyle.Bold)
                : requestedStyle;

            try
            {
                return new Font(FallbackFontFamily, pointSize, fallbackStyle, GraphicsUnit.Point);
            }
            catch
            {
                try
                {
                    return new Font(FallbackFontFamily, pointSize, FontStyle.Regular, GraphicsUnit.Point);
                }
                catch
                {
                    return (Font)SystemFonts.DefaultFont.Clone();
                }
            }
        }

        private static void DisposeFontCollectionQuietly(PrivateFontCollection collection)
        {
            if (collection != null)
            {
                try
                {
                    collection.Dispose();
                }
                catch
                {
                    // 忽略清理异常
                }
            }
        }

        private static void LogFallbackToExistingConfigDir(string libraryRootOverride, string reason)
        {
            try
            {
                string root = !string.IsNullOrWhiteSpace(libraryRootOverride)
                    ? libraryRootOverride.Trim()
                    : ViewerConfigLoader.DetermineInitialLibraryRoot();
                if (string.IsNullOrWhiteSpace(root))
                {
                    return;
                }

                FontFamilyResolver.TryAppendFallbackLog(Path.Combine(root, "_Config"), reason);
            }
            catch
            {
                // 日志记录失败绝不影响启动
            }
        }
    }
}
