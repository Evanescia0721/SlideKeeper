// 托盘后台应用上下文：管理 NotifyIcon、四项右键菜单并委托 AgentServiceHost 生命周期
using System;
using System.Drawing;
using System.Windows.Forms;

namespace SlideKeeper.Agent
{
    internal sealed class TrayApplicationContext : ApplicationContext
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _openLibraryMenuItem;
        private readonly ToolStripMenuItem _sweepNowMenuItem;
        private readonly ToolStripMenuItem _togglePauseMenuItem;
        private readonly ToolStripMenuItem _exitMenuItem;
        private readonly Control _uiMarshalControl;
        private readonly AgentServiceHost _serviceHost;

        private bool _exiting;

        public TrayApplicationContext()
        {
            _uiMarshalControl = new Control();
            IntPtr unusedHandle = _uiMarshalControl.Handle;

            _serviceHost = new AgentServiceHost(
                null,
                null,
                CreateDeviceChangeWindow,
                MarshalToUiThread);

            _openLibraryMenuItem = new ToolStripMenuItem("打开课件库", null, OnOpenLibraryClicked);
            _sweepNowMenuItem = new ToolStripMenuItem("立即整理桌面", null, OnSweepNowClicked);
            _togglePauseMenuItem = new ToolStripMenuItem("暂停收集", null, OnTogglePauseClicked);
            _exitMenuItem = new ToolStripMenuItem("退出", null, OnExitClicked);

            _menu = new ContextMenuStrip();
            _menu.Items.Add(_openLibraryMenuItem);
            _menu.Items.Add(_sweepNowMenuItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_togglePauseMenuItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_exitMenuItem);

            _notifyIcon = new NotifyIcon
            {
                Icon = SystemIcons.Application,
                Text = "SlideKeeper 课件助手",
                ContextMenuStrip = _menu,
                Visible = true
            };

            _serviceHost.BalloonNotificationRequested += OnBalloonNotificationRequested;
            SyncPauseUiState();
            _serviceHost.Start();
        }

        private void OnBalloonNotificationRequested(string title, string message)
        {
            MarshalToUiThread(() =>
            {
                if (_exiting || _notifyIcon == null)
                {
                    return;
                }

                try
                {
                    _notifyIcon.ShowBalloonTip(
                        5000,
                        string.IsNullOrWhiteSpace(title) ? "SlideKeeper 课件管家" : title,
                        message ?? string.Empty,
                        ToolTipIcon.Info);
                }
                catch
                {
                    // 托盘气泡显示异常静默忽略
                }
            });
        }

        private void OnOpenLibraryClicked(object sender, EventArgs e)
        {
            _serviceHost.OpenLibraryDirectory();
        }

        private void OnSweepNowClicked(object sender, EventArgs e)
        {
            _serviceHost.SweepDesktopNow();
            _serviceHost.SweepUserFoldersNow();
            _serviceHost.SweepDrivesNow();
        }

        private void OnTogglePauseClicked(object sender, EventArgs e)
        {
            try
            {
                _serviceHost.Paused = !_serviceHost.Paused;
                SyncPauseUiState();
            }
            catch (Exception ex)
            {
                AgentLog.Error("切换暂停状态异常", ex);
            }
        }

        private void SyncPauseUiState()
        {
            bool paused = _serviceHost.Paused;
            _togglePauseMenuItem.Text = paused ? "恢复收集" : "暂停收集";
            _notifyIcon.Text = paused ? "SlideKeeper 课件助手 (已暂停)" : "SlideKeeper 课件助手";
        }

        private void OnExitClicked(object sender, EventArgs e)
        {
            ExitApplication();
        }

        private void ExitApplication()
        {
            if (_exiting)
            {
                return;
            }

            _exiting = true;
            _serviceHost.BalloonNotificationRequested -= OnBalloonNotificationRequested;
            _serviceHost.Stop();
            AgentLog.Info("SlideKeeper.Agent 正常退出");

            try
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
                _menu.Dispose();
                _uiMarshalControl.Dispose();
            }
            catch
            {
                // 托盘释放异常忽略
            }

            ExitThread();
            Application.Exit();
        }

        private IDisposable CreateDeviceChangeWindow(Action onChanged)
        {
            var window = new DeviceChangeWindow();
            if (onChanged != null)
            {
                window.DeviceChanged += onChanged;
            }

            return window;
        }

        private void MarshalToUiThread(Action action)
        {
            if (action == null || _exiting || _uiMarshalControl.IsDisposed || !_uiMarshalControl.IsHandleCreated)
            {
                return;
            }

            try
            {
                _uiMarshalControl.BeginInvoke(action);
            }
            catch
            {
                // 窗体句柄销毁阶段忽略跨线程投递异常
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_exiting)
            {
                _exiting = true;
                _serviceHost.BalloonNotificationRequested -= OnBalloonNotificationRequested;
                _serviceHost.Dispose();

                try
                {
                    _notifyIcon.Visible = false;
                    _notifyIcon.Dispose();
                    _menu.Dispose();
                    _uiMarshalControl.Dispose();
                }
                catch
                {
                    // 忽略
                }
            }

            base.Dispose(disposing);
        }
    }
}
