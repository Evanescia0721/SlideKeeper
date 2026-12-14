// 基于 NativeWindow 创建隐藏顶层窗口以接收 Windows WM_DEVICECHANGE 设备插拔广播消息
using System;
using System.Windows.Forms;

namespace SlideKeeper.Agent
{
    internal sealed class DeviceChangeWindow : NativeWindow, IDisposable
    {
        private const int WmDeviceChange = 0x0219;
        private const long DbtDeviceArrival = 0x8000;
        private const long DbtDeviceRemoveComplete = 0x8004;
        private const int WsPopup = unchecked((int)0x80000000);
        private const int WsExToolWindow = 0x00000080;

        private bool _disposed;

        public event Action DeviceChanged;

        public DeviceChangeWindow()
        {
            // 必须是顶层隐藏窗口(Parent=0)而非 HWND_MESSAGE，Windows 才会投递 WM_DEVICECHANGE 广播
            var cp = new CreateParams
            {
                Caption = "SlideKeeperDeviceChangeWatcher",
                Style = WsPopup,
                ExStyle = WsExToolWindow,
                Parent = IntPtr.Zero,
                X = 0,
                Y = 0,
                Width = 0,
                Height = 0
            };

            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            try
            {
                if (m.Msg == WmDeviceChange)
                {
                    long wparam = m.WParam.ToInt64();
                    if (wparam == DbtDeviceArrival || wparam == DbtDeviceRemoveComplete)
                    {
                        Action handler = DeviceChanged;
                        if (handler != null)
                        {
                            handler();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("DeviceChangeWindow 处理 WM_DEVICECHANGE 异常", ex);
            }

            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try
            {
                if (Handle != IntPtr.Zero)
                {
                    DestroyHandle();
                }
            }
            catch
            {
                // 句柄销毁异常静默忽略
            }
        }
    }
}
