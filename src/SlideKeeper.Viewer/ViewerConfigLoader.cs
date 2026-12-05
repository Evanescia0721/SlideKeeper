// 负责解析课件库根目录并只读加载 AppConfig 与 RulesConfig
using System;
using System.IO;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 封装配置加载结果，包含主配置、规则配置以及生效的课件库根目录。
    /// </summary>
    internal sealed class ViewerConfiguration
    {
        public AppConfig AppConfig { get; set; }
        public RulesConfig RulesConfig { get; set; }
        public string EffectiveLibraryRoot { get; set; }
    }

    internal static class ViewerConfigLoader
    {
        public static ViewerConfiguration Load(string libraryRootOverride = null)
        {
            try
            {
                string initialRoot = !string.IsNullOrWhiteSpace(libraryRootOverride)
                    ? libraryRootOverride.Trim()
                    : DetermineInitialLibraryRoot();

                string initialConfigDir = Path.Combine(initialRoot, "_Config");
                var loaded = ConfigManager.LoadOrCreateDefaults(initialConfigDir);
                AppConfig appConfig = loaded.Config ?? new AppConfig();
                RulesConfig rulesConfig = loaded.Rules ?? new RulesConfig();

                string effectiveRoot = !string.IsNullOrWhiteSpace(libraryRootOverride)
                    ? initialRoot
                    : (!string.IsNullOrWhiteSpace(appConfig.LibraryRoot)
                        ? appConfig.LibraryRoot.Trim()
                        : initialRoot);

                if (!string.Equals(effectiveRoot, initialRoot, StringComparison.OrdinalIgnoreCase))
                {
                    string effectiveConfigDir = Path.Combine(effectiveRoot, "_Config");
                    string effectiveRulesPath = Path.Combine(effectiveConfigDir, "rules.json");
                    if (File.Exists(effectiveRulesPath))
                    {
                        var reloaded = ConfigManager.LoadOrCreateDefaults(effectiveConfigDir);
                        if (reloaded.Config != null)
                        {
                            appConfig = reloaded.Config;
                        }

                        if (reloaded.Rules != null)
                        {
                            rulesConfig = reloaded.Rules;
                        }

                        if (string.IsNullOrWhiteSpace(appConfig.LibraryRoot))
                        {
                            appConfig.LibraryRoot = effectiveRoot;
                        }
                    }
                }
                else if (string.IsNullOrWhiteSpace(appConfig.LibraryRoot))
                {
                    appConfig.LibraryRoot = effectiveRoot;
                }

                return new ViewerConfiguration
                {
                    AppConfig = appConfig,
                    RulesConfig = rulesConfig,
                    EffectiveLibraryRoot = effectiveRoot
                };
            }
            catch
            {
                var fallbackApp = new AppConfig();
                return new ViewerConfiguration
                {
                    AppConfig = fallbackApp,
                    RulesConfig = new RulesConfig(),
                    EffectiveLibraryRoot = fallbackApp.LibraryRoot
                };
            }
        }

        internal static string DetermineInitialLibraryRoot()
        {
            // 阶段4起默认路径统一为 D:\班级课件库（历史上阶段1-3曾用 D:\课件库，已移除旧双路径探测）；
            // 已存在 config.json 时，Load() 仍以配置文件中的 LibraryRoot 为准。
            return AppConfig.DefaultLibraryRoot;
        }

        internal static string ResolveConfigDir(string libraryRoot)
        {
            return string.IsNullOrWhiteSpace(libraryRoot)
                ? string.Empty
                : Path.Combine(libraryRoot.Trim(), "_Config");
        }

        public static bool TrySaveConfigIfDirectoryExists(string libraryRoot, AppConfig config)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) || config == null)
            {
                return false;
            }

            try
            {
                string trimmedRoot = libraryRoot.Trim();
                string drive = Path.GetPathRoot(trimmedRoot);
                if (string.IsNullOrEmpty(drive) || !Directory.Exists(drive))
                {
                    return false;
                }

                string configDir = Path.Combine(trimmedRoot, "_Config");
                if (!Directory.Exists(configDir))
                {
                    return false;
                }

                return ConfigManager.SaveAppConfig(configDir, config);
            }
            catch
            {
                return false;
            }
        }
    }
}
