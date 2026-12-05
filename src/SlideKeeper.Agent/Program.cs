// SlideKeeper.Agent WinForms 托盘守护进程入口，提供命名 Mutex 单实例与全局零弹窗异常兜底
using System;
using System.Threading;
using System.Windows.Forms;

namespace SlideKeeper.Agent
{
    internal static class Program
    {
        private const string SingleInstanceMutexName = @"Local\SlideKeeper.Agent.SingleInstance";

        [STAThread]
        private static void Main()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += OnApplicationThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

            bool createdNew = false;
            Mutex instanceMutex = null;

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
                    // 已有实例运行，第二个实例静默退出
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                using (var context = new TrayApplicationContext())
                {
                    Application.Run(context);
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("Program.Main 未预期异常", ex);
            }
            finally
            {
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
