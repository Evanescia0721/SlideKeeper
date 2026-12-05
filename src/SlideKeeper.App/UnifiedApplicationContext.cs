// 合并版应用上下文：统一协调后台收集服务、系统托盘、单实例唤醒显示主窗体、首次运行自动化与彻底退出
using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using SlideKeeper.Agent;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;
using SlideKeeper.Viewer;

namespace SlideKeeper.App
{
    internal sealed class UnifiedApplicationContext : ApplicationContext
    {
        private readonly StartupOptions _options;
        private readonly EventWaitHandle _showWindowEvent;
        private readonly ManualResetEvent _shutdownEvent;
        private readonly Control _uiMarshalControl;
        private readonly Icon _trayIcon;
        private readonly Icon _windowIcon;
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _showWindowMenuItem;
        private readonly ToolStripMenuItem _openLibraryMenuItem;
        private readonly ToolStripMenuItem _sweepNowMenuItem;
        private readonly ToolStripMenuItem _togglePauseMenuItem;
        private readonly ToolStripMenuItem _exitMenuItem;
        private readonly AgentServiceHost _agentHost;
        private readonly Thread _wakeListenerThread;

        private MainForm _mainForm;
        private bool _firstRunAttempted;
        private bool _exiting;

        public UnifiedApplicationContext(StartupOptions options, EventWaitHandle showWindowEvent)
        {
            _options = options ?? new StartupOptions();
            _showWindowEvent = showWindowEvent;
            _shutdownEvent = new ManualResetEvent(false);

            // 确保在 --autostart 不弹窗模式下，UI 线程依然拥有已创建句柄用于跨线程 BeginInvoke
            _uiMarshalControl = new Control();
            IntPtr unusedHandle = _uiMarshalControl.Handle;

            _trayIcon = AppIconHelper.LoadTrayIcon();
            _windowIcon = AppIconHelper.LoadWindowIcon();

            _showWindowMenuItem = new ToolStripMenuItem("打开界面", null, OnShowWindowMenuClicked);
            try
            {
                _showWindowMenuItem.Font = new Font(_showWindowMenuItem.Font, FontStyle.Bold);
            }
            catch
            {
                // 忽略加粗菜单字体失败
            }

            _openLibraryMenuItem = new ToolStripMenuItem("打开课件库", null, OnOpenLibraryClicked);
            _sweepNowMenuItem = new ToolStripMenuItem("立即整理桌面", null, OnSweepNowClicked);
            _togglePauseMenuItem = new ToolStripMenuItem("暂停收集", null, OnTogglePauseClicked);
            _exitMenuItem = new ToolStripMenuItem("彻底退出", null, OnExitClicked);

            _menu = new ContextMenuStrip();
            _menu.Items.Add(_showWindowMenuItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_openLibraryMenuItem);
            _menu.Items.Add(_sweepNowMenuItem);
            _menu.Items.Add(_togglePauseMenuItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_exitMenuItem);

            _notifyIcon = new NotifyIcon
            {
                Icon = _trayIcon,
                Text = "SlideKeeper 课件助手",
                ContextMenuStrip = _menu,
                Visible = true
            };
            _notifyIcon.MouseDoubleClick += OnNotifyIconMouseDoubleClick;

            _agentHost = new AgentServiceHost(
                _options.LibraryRootOverride,
                OnAgentServicesInitialized,
                CreateDeviceChangeWindow,
                MarshalToUiThread);
            _agentHost.BalloonNotificationRequested += OnBalloonNotificationRequested;
            _agentHost.DriveSweepPreviewGenerated += OnDriveSweepPreviewGenerated;
            SyncPauseUiState();
            _agentHost.Start();

            if (_showWindowEvent != null)
            {
                _wakeListenerThread = new Thread(WakeSignalLoop)
                {
                    Name = "SlideKeeper.ShowWindowListener",
                    IsBackground = true
                };
                _wakeListenerThread.Start();
            }

            if (!_options.IsAutoStart)
            {
                ShowMainWindow(false);
            }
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
                // 退出阶段忽略跨线程调度异常
            }
        }

        private void OnDriveSweepPreviewGenerated(int candidateCount)
        {
            MarshalToUiThread(() =>
            {
                if (_exiting || _mainForm == null || _mainForm.IsDisposed)
                {
                    return;
                }

                _mainForm.RefreshDriveSweepPreviewBanner();
            });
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

        private void OnAgentServicesInitialized(AppConfig appConfig, string configDir)
        {
            if (_firstRunAttempted || _exiting)
            {
                return;
            }

            _firstRunAttempted = true;
            string exePath = ShortcutHelper.GetCurrentExecutablePath();
            ShortcutHelper.RunFirstRunAutomationIfNeeded(
                appConfig,
                configDir,
                exePath,
                AgentLog.Info,
                AgentLog.Warn);
            ShortcutHelper.HealShortcutsOnStartup(
                appConfig,
                exePath,
                AgentLog.Info,
                AgentLog.Warn);
        }

        private void WakeSignalLoop()
        {
            WaitHandle[] handles = new WaitHandle[] { _shutdownEvent, _showWindowEvent };
            while (!_exiting)
            {
                try
                {
                    int signaled = WaitHandle.WaitAny(handles);
                    if (signaled == 0 || _exiting)
                    {
                        break;
                    }

                    if (signaled == 1 && _uiMarshalControl.IsHandleCreated && !_uiMarshalControl.IsDisposed)
                    {
                        _uiMarshalControl.BeginInvoke((MethodInvoker)(() => ShowMainWindow(true)));
                    }
                }
                catch
                {
                    if (_exiting)
                    {
                        break;
                    }
                }
            }
        }

        private void ShowMainWindow(bool triggerUserFolderSweep)
        {
            if (_exiting)
            {
                return;
            }

            try
            {
                FontManager.Initialize(_options.LibraryRootOverride);

                if (triggerUserFolderSweep)
                {
                    _agentHost.SweepUserFoldersNow();
                    _agentHost.SweepDrivesNow();
                }

                if (_mainForm == null || _mainForm.IsDisposed)
                {
                    CreateAndAttachMainForm();
                    _mainForm.Show();
                }
                else
                {
                    if (!_mainForm.Visible)
                    {
                        _mainForm.Show();
                    }

                    if (_mainForm.WindowState == FormWindowState.Minimized)
                    {
                        _mainForm.WindowState = FormWindowState.Maximized;
                    }

                    _mainForm.RefreshLibraryAndSettings();
                }

                BringWindowToFront(_mainForm);
            }
            catch (Exception ex)
            {
                AgentLog.Error("显示主界面异常", ex);
            }
        }

        private void CreateAndAttachMainForm()
        {
            _mainForm = string.IsNullOrEmpty(_options.LibraryRootOverride)
                ? new MainForm()
                : new MainForm(_options.LibraryRootOverride);
            _mainForm.HideOnUserClose = true;
            _mainForm.Icon = _windowIcon;
            _mainForm.AutoCollectGetter = () => !_agentHost.Paused;
            _mainForm.AutoCollectSetter = SetAutoCollectFromMainForm;
            _mainForm.OpenLibraryFolderRequested = () => _agentHost.OpenLibraryDirectory();
            _mainForm.DriveSweepConfirmedCallback = () => _agentHost.MarkDriveSweepConfirmed();
            _mainForm.ThemeSwitchRequested += OnMainFormThemeSwitchRequested;
            _mainForm.RefreshRequested = () =>
            {
                _agentHost.SweepUserFoldersNow();
                _agentHost.SweepDrivesNow();
            };
        }

        private void OnMainFormThemeSwitchRequested(string nextSkinTheme)
        {
            MarshalToUiThread(() => RebuildMainFormForThemeSwitch(nextSkinTheme));
        }

        private void RebuildMainFormForThemeSwitch(string nextSkinTheme)
        {
            if (_exiting)
            {
                return;
            }

            MainFormViewState snapshot = null;
            if (_mainForm != null && !_mainForm.IsDisposed)
            {
                snapshot = _mainForm.ExportViewStateSnapshot();
                _mainForm.ThemeSwitchRequested -= OnMainFormThemeSwitchRequested;
                try
                {
                    _mainForm.ForceClose();
                    _mainForm.Dispose();
                }
                catch
                {
                }

                _mainForm = null;
            }

            ThemeManager.ApplyTheme(nextSkinTheme);
            FontManager.Initialize(_options.LibraryRootOverride);
            CreateAndAttachMainForm();
            if (snapshot != null)
            {
                _mainForm.RestoreViewStateSnapshot(snapshot);
            }

            _mainForm.Show();
            BringWindowToFront(_mainForm);
        }

        private static void BringWindowToFront(Form form)
        {
            if (form == null || form.IsDisposed)
            {
                return;
            }

            try
            {
                form.BringToFront();
                form.Activate();
                bool prevTopMost = form.TopMost;
                form.TopMost = true;
                form.TopMost = prevTopMost;
            }
            catch
            {
                // 置顶焦点恢复异常静默忽略
            }
        }

        private void OnShowWindowMenuClicked(object sender, EventArgs e)
        {
            ShowMainWindow(true);
        }

        private void OnNotifyIconMouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (e == null || e.Button == MouseButtons.Left)
            {
                ShowMainWindow(true);
            }
        }

        private void OnOpenLibraryClicked(object sender, EventArgs e)
        {
            _agentHost.OpenLibraryDirectory();
        }

        private void OnSweepNowClicked(object sender, EventArgs e)
        {
            _agentHost.SweepDesktopNow();
            _agentHost.SweepUserFoldersNow();
            _agentHost.SweepDrivesNow();
        }

        private bool SetAutoCollectFromMainForm(bool enabled)
        {
            try
            {
                _agentHost.Paused = !enabled;
                SyncPauseUiState();
                return true;
            }
            catch (Exception ex)
            {
                AgentLog.Error("设置页切换自动收集状态异常", ex);
                return false;
            }
        }

        private void OnTogglePauseClicked(object sender, EventArgs e)
        {
            try
            {
                _agentHost.Paused = !_agentHost.Paused;
                SyncPauseUiState();
            }
            catch (Exception ex)
            {
                AgentLog.Error("切换暂停状态异常", ex);
            }
        }

        private void SyncPauseUiState()
        {
            bool paused = _agentHost.Paused;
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
            SignalShutdownAndJoinListener();

            if (_mainForm != null && !_mainForm.IsDisposed)
            {
                try
                {
                    _mainForm.ThemeSwitchRequested -= OnMainFormThemeSwitchRequested;
                    _mainForm.ForceClose();
                    _mainForm.Dispose();
                }
                catch
                {
                    // 主窗体关闭释放异常忽略
                }

                _mainForm = null;
            }

            _agentHost.BalloonNotificationRequested -= OnBalloonNotificationRequested;
            _agentHost.DriveSweepPreviewGenerated -= OnDriveSweepPreviewGenerated;
            _agentHost.Stop();
            AgentLog.Info("SlideKeeper 合并版正常彻底退出");
            DisposeTrayResources();

            ExitThread();
            Application.Exit();
        }

        private void SignalShutdownAndJoinListener()
        {
            try
            {
                _shutdownEvent.Set();
            }
            catch
            {
                // 忽略
            }

            if (_wakeListenerThread != null && _wakeListenerThread.IsAlive)
            {
                try
                {
                    _wakeListenerThread.Join(500);
                }
                catch
                {
                    // 忽略
                }
            }
        }

        private void DisposeTrayResources()
        {
            try
            {
                _notifyIcon.MouseDoubleClick -= OnNotifyIconMouseDoubleClick;
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
            catch
            {
                // 忽略
            }

            try
            {
                _menu.Dispose();
            }
            catch
            {
                // 忽略
            }

            try
            {
                _trayIcon.Dispose();
                _windowIcon.Dispose();
            }
            catch
            {
                // 忽略
            }

            try
            {
                _uiMarshalControl.Dispose();
                _shutdownEvent.Dispose();
            }
            catch
            {
                // 忽略
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_exiting)
            {
                _exiting = true;
                SignalShutdownAndJoinListener();

                if (_mainForm != null && !_mainForm.IsDisposed)
                {
                    try
                    {
                        _mainForm.ThemeSwitchRequested -= OnMainFormThemeSwitchRequested;
                        _mainForm.ForceClose();
                        _mainForm.Dispose();
                    }
                    catch
                    {
                        // 忽略
                    }

                    _mainForm = null;
                }

                _agentHost.BalloonNotificationRequested -= OnBalloonNotificationRequested;
                _agentHost.DriveSweepPreviewGenerated -= OnDriveSweepPreviewGenerated;
                _agentHost.Dispose();
                DisposeTrayResources();
            }

            base.Dispose(disposing);
        }
    }
}
