// SlideKeeper.Viewer 入口：建窗体前设置 PerMonitorV2 DPI 感知，全局兜底异常并在关窗后彻底退出
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    internal static class Program
    {
        private static readonly IntPtr DpiAwarenessContextPerMonitorAwareV2 = new IntPtr(-4);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [STAThread]
        private static void Main(string[] args)
        {
            TryEnablePerMonitorV2DpiAwareness();

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += OnApplicationThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                string overrideRoot = ParseLibraryRootArg(args);
                FontManager.Initialize(overrideRoot);
                using (MainForm form = string.IsNullOrEmpty(overrideRoot) ? new MainForm() : new MainForm(overrideRoot))
                {
                    Application.Run(form);
                }
            }
            catch
            {
                // 最外层兜底保证绝不因未捕获异常崩溃弹窗
            }
        }

        private static void TryEnablePerMonitorV2DpiAwareness()
        {
            try
            {
                SetProcessDpiAwarenessContext(DpiAwarenessContextPerMonitorAwareV2);
            }
            catch
            {
                // Win7/Win8 或不支持该 API 的旧版系统静默忽略
            }
        }

        private static string ParseLibraryRootArg(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return null;
            }

            try
            {
                if (args.Length >= 2
                    && string.Equals(args[0], "--root", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(args[1]))
                {
                    return args[1].Trim();
                }

                if (args.Length == 1 && !string.IsNullOrWhiteSpace(args[0]) && Directory.Exists(args[0]))
                {
                    return args[0].Trim();
                }
            }
            catch
            {
                // 命令行解析异常忽略
            }

            return null;
        }

        private static void OnApplicationThreadException(object sender, ThreadExceptionEventArgs e)
        {
            // UI 线程未捕获异常静默拦截，防止进程崩溃退出或弹出 .NET 异常框
        }

        private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            // AppDomain 未捕获异常兜底
        }
    }
}
