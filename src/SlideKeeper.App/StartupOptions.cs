// 解析合并版启动参数（支持 --autostart 静默进托盘与 --root / 目录覆盖参数）
using System;
using System.IO;

namespace SlideKeeper.App
{
    internal sealed class StartupOptions
    {
        public bool IsAutoStart { get; set; }
        public string LibraryRootOverride { get; set; }
    }

    internal static class StartupOptionsParser
    {
        public const string AutoStartFlag = "--autostart";
        public const string RootFlag = "--root";

        public static StartupOptions Parse(string[] args)
        {
            var options = new StartupOptions();
            if (args == null || args.Length == 0)
            {
                return options;
            }

            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string raw = args[i];
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        continue;
                    }

                    string arg = raw.Trim();
                    if (string.Equals(arg, AutoStartFlag, StringComparison.OrdinalIgnoreCase))
                    {
                        options.IsAutoStart = true;
                        continue;
                    }

                    if (string.Equals(arg, RootFlag, StringComparison.OrdinalIgnoreCase))
                    {
                        if (i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1]))
                        {
                            options.LibraryRootOverride = args[i + 1].Trim();
                            i++;
                        }

                        continue;
                    }

                    if (string.IsNullOrEmpty(options.LibraryRootOverride)
                        && !arg.StartsWith("-", StringComparison.Ordinal)
                        && Directory.Exists(arg))
                    {
                        options.LibraryRootOverride = arg;
                    }
                }
            }
            catch
            {
                // 启动参数解析异常静默忽略，确保不阻塞启动
            }

            return options;
        }
    }
}
