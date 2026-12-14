// SlideKeeper 合并单程序入口：设置 PerMonitorV2 DPI、命名 Mutex 单实例、命名 EventWaitHandle 唤醒已有窗口及全局零弹窗兜底
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using SlideKeeper.Agent;

namespace SlideKeeper.App
{
    internal static class Program
    {
        private const string SingleInstanceMutexName = @"Local\SlideKeeper.App.SingleInstance";
        private const string ShowWindowEventName = @"Local\SlideKeeper.App.ShowWindow";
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

            StartupOptions options = StartupOptionsParser.Parse(args);
            string initialRoot = AgentServiceHost.DetermineInitialLibraryRoot(options.LibraryRootOverride);
            AgentLog.Configure(Path.Combine(initialRoot, "_Config", "agent.log"));

            bool createdNew = false;
            Mutex instanceMutex = null;
            EventWaitHandle showWindowEvent = null;

            try
            {
                try
                {
                    instanceMutex = new Mutex(true, SingleInstanceMutexName, out createdNew);
                }
                catch (AbandonedMutexException)
                {
                    createdNew = true;
                }

                if (!createdNew)
                {
                    if (!options.IsAutoStart)
                    {
                        SignalExistingInstanceToShowWindow();
                    }

                    return;
                }

                showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                using (var context = new UnifiedApplicationContext(options, showWindowEvent))
                {
                    Application.Run(context);
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("SlideKeeper.App Program.Main 未预期异常", ex);
            }
            finally
            {
                if (showWindowEvent != null)
                {
                    try
                    {
                        showWindowEvent.Dispose();
                    }
                    catch
                    {
                        // 忽略
                    }
                }

                if (instanceMutex != null)
                {
                    try
                    {
                        if (createdNew)
                        {
                            instanceMutex.ReleaseMutex();
                        }
                    }
                    catch
                    {
                        // 释放互斥锁异常静默忽略
                    }

                    try
                    {
                        instanceMutex.Dispose();
                    }
                    catch
                    {
                        // 销毁互斥锁异常静默忽略
                    }
                }
            }
        }

        private static void SignalExistingInstanceToShowWindow()
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    using (EventWaitHandle existingEvent = EventWaitHandle.OpenExisting(ShowWindowEventName))
                    {
                        existingEvent.Set();
                        return;
                    }
                }
                catch (WaitHandleCannotBeOpenedException)
                {
                    Thread.Sleep(50);
                }
                catch
                {
                    return;
                }
            }
        }

        private static void TryEnablePerMonitorV2DpiAwareness()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return;
            }

            try
            {
                SetProcessDpiAwarenessContext(DpiAwarenessContextPerMonitorAwareV2);
            }
            catch
            {
                // Win7/Win8 或不支持该 API 的旧版系统静默忽略
            }
        }

        private static void OnApplicationThreadException(object sender, ThreadExceptionEventArgs e)
        {
            AgentLog.Error("UI 线程未捕获异常", e != null ? e.Exception : null);
        }

        private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception ex = e != null ? e.ExceptionObject as Exception : null;
            if (ex != null)
            {
                AgentLog.Error("AppDomain 未捕获异常", ex);
            }
            else
            {
                AgentLog.Error("AppDomain 未捕获异常: " + (e != null && e.ExceptionObject != null ? e.ExceptionObject.ToString() : "unknown"));
            }
        }
    }
}
