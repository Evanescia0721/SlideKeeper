// 封装后台课件收集服务宿主：负责配置加载、D盘缺失60秒重试、临时文件清理及各监听组件生命周期管理（不直接依赖 WinForms）
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent
{
    internal sealed class AgentServiceHost : IDisposable
    {
        private const int StartupRetryIntervalMs = 60000;

        internal sealed class HostTestOverrides
        {
            public IEnumerable<UserFolderSweeper.ScanRootEntry> UserFolderRootsOverride { get; set; }
            public Func<string, bool> UserFolderEnqueueOverride { get; set; }
            public Func<string, bool> UserFolderChatEnqueueOverride { get; set; }
            public Func<string, bool> QqWatcherEnqueueOverride { get; set; }
            public Func<Environment.SpecialFolder, string> UserFolderProviderOverride { get; set; }
            public IEnumerable<string> DriveSweepRootsOverride { get; set; }
            public Func<string, bool> DriveSweepEnqueueOverride { get; set; }
            public string DocumentsPathOverride { get; set; }
            public bool UseExplicitDiscoveryOverrides { get; set; }
            public string WeChatIniPathOverride { get; set; }
            public string QqUserDataIniPathOverride { get; set; }
            public IEnumerable<string> FixedDriveRootsOverride { get; set; }
            public string RecentDirOverride { get; set; }
            public Func<IEnumerable<char>> RemovableDriveScannerOverride { get; set; }
            public Func<string, LibraryDateRepairSummary> LibraryDateRepairRunnerOverride { get; set; }
            public IEnumerable<string> DesktopDirectoriesOverride { get; set; }
            public Func<string, bool> DesktopEnqueueOverride { get; set; }
            public Func<DateTime> NowProviderOverride { get; set; }
            public Func<IEnumerable<string>> DriveSweepChatExcludedRootsOverride { get; set; }
            public Func<string, bool> AutoArchiveEnqueueOverride { get; set; }
        }

        private readonly string _libraryRootOverride;
        private readonly Action<AppConfig, string> _onInitialized;
        private readonly Func<Action, IDisposable> _deviceWindowFactory;
        private readonly Action<Action> _marshalToUi;
        private readonly HostTestOverrides _testOverrides;
        private readonly object _desktopNotifyLock = new object();

        private Timer _startupRetryTimer;
        private QqFolderWatcher _qqWatcher;
        private DownloadFolderWatcher _downloads;
        private CollectionScheduler _scheduler;
        private DesktopSweeper _desktopSweeper;
        private UserFolderSweeper _userFolderSweeper;
        private AutoArchiveFolderWatcher _autoArchiveWatcher;
        private DriveSweeper _driveSweeper;
        private UsbRecentCapturer _usbCapturer;
        private IDisposable _deviceWindow;

        private string _libraryRoot;
        private AppConfig _appConfig;
        private string _realConfigDir;
        private string _initialConfigDir;
        private bool _started;
        private bool _initialized;
        private volatile bool _exiting;

        public event Action<string, string> BalloonNotificationRequested;

        public event Action<int> DriveSweepPreviewGenerated;

        public AgentServiceHost()
            : this(null, null, null, null)
        {
        }

        public AgentServiceHost(
            string libraryRootOverride,
            Action<AppConfig, string> onInitialized,
            Func<Action, IDisposable> deviceWindowFactory = null,
            Action<Action> marshalToUi = null)
            : this(libraryRootOverride, onInitialized, deviceWindowFactory, marshalToUi, null)
        {
        }

        internal AgentServiceHost(
            string libraryRootOverride,
            Action<AppConfig, string> onInitialized,
            Func<Action, IDisposable> deviceWindowFactory,
            Action<Action> marshalToUi,
            IEnumerable<UserFolderSweeper.ScanRootEntry> userFolderRootsOverride,
            Func<string, bool> userFolderEnqueueOverride = null)
            : this(
                libraryRootOverride,
                onInitialized,
                deviceWindowFactory,
                marshalToUi,
                new HostTestOverrides
                {
                    UserFolderRootsOverride = userFolderRootsOverride,
                    UserFolderEnqueueOverride = userFolderEnqueueOverride,
                    DriveSweepRootsOverride = new string[0]
                })
        {
        }

        internal AgentServiceHost(
            string libraryRootOverride,
            Action<AppConfig, string> onInitialized,
            Func<Action, IDisposable> deviceWindowFactory,
            Action<Action> marshalToUi,
            HostTestOverrides testOverrides)
        {
            _libraryRootOverride = string.IsNullOrWhiteSpace(libraryRootOverride)
                ? null
                : libraryRootOverride.Trim();
            _onInitialized = onInitialized;
            _deviceWindowFactory = deviceWindowFactory;
            _marshalToUi = marshalToUi;
            _testOverrides = testOverrides;
        }

        public bool IsInitialized
        {
            get { return _initialized; }
        }

        public string EffectiveLibraryRoot
        {
            get { return _libraryRoot; }
        }

        public bool Paused
        {
            get { return SerialMoveQueue.Instance.Paused; }
            set
            {
                bool wasPaused = SerialMoveQueue.Instance.Paused;
                SerialMoveQueue.Instance.Paused = value;
                if (wasPaused && !value && _initialized && !_exiting)
                {
                    _downloads?.RequestCatchup();
                    SweepUserFoldersNow();
                }
            }
        }

        public void Start()
        {
            if (_started || _exiting)
            {
                return;
            }

            _started = true;
            TryInitializeOrScheduleRetry();
        }

        public bool OpenLibraryDirectory()
        {
            try
            {
                string targetDir = !string.IsNullOrWhiteSpace(_libraryRoot)
                    ? _libraryRoot
                    : DetermineInitialLibraryRoot(_libraryRootOverride);

                string drive = Path.GetPathRoot(targetDir);
                if (string.IsNullOrEmpty(drive) || !Directory.Exists(drive) || !Directory.Exists(targetDir))
                {
                    AgentLog.Warn("课件库目录尚不可用，无法打开: " + targetDir);
                    return false;
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = targetDir,
                    UseShellExecute = true
                });
                return true;
            }
            catch (Exception ex)
            {
                AgentLog.Error("打开课件库目录失败", ex);
                return false;
            }
        }

        public bool SweepDesktopNow()
        {
            try
            {
                if (!_initialized || _desktopSweeper == null)
                {
                    AgentLog.Warn("服务尚未就绪，忽略手动整理桌面请求");
                    return false;
                }

                DesktopSweeper sweeper = _desktopSweeper;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        sweeper.SweepNow();
                    }
                    catch (Exception ex)
                    {
                        AgentLog.Error("手动整理桌面执行异常", ex);
                    }
                });
                return true;
            }
            catch (Exception ex)
            {
                AgentLog.Error("触发立即整理桌面异常", ex);
                return false;
            }
        }

        public bool SweepUserFoldersNow()
        {
            try
            {
                if (_exiting || !_initialized || _userFolderSweeper == null)
                {
                    if (!_exiting)
                    {
                        AgentLog.Warn("服务尚未就绪，忽略用户目录补扫请求");
                    }

                    return false;
                }

                return _scheduler?.Request(ScanScope.User) ?? _userFolderSweeper.StartBackgroundSweep();
            }
            catch (Exception ex)
            {
                AgentLog.Error("触发用户目录补扫异常", ex);
                return false;
            }
        }

        public bool SweepDrivesNow()
        {
            try
            {
                if (_exiting || !_initialized || _driveSweeper == null)
                {
                    if (!_exiting)
                    {
                        AgentLog.Warn("服务尚未就绪，忽略全盘补扫请求");
                    }

                    return false;
                }

                return _scheduler?.Request(ScanScope.Drives) ?? _driveSweeper.StartBackgroundSweep();
            }
            catch (Exception ex)
            {
                AgentLog.Error("触发全盘补扫异常", ex);
                return false;
            }
        }

        public void Stop()
        {
            if (_exiting)
            {
                return;
            }

            _exiting = true;
            StopStartupRetryTimer();
            CleanupPartialStartup();

            try
            {
                SerialMoveQueue.Instance.Stop(3000);
            }
            catch
            {
                // 队列停止异常忽略
            }
        }

        public void Dispose()
        {
            Stop();
        }

        internal static string DetermineInitialLibraryRoot(string libraryRootOverride = null)
        {
            if (!string.IsNullOrWhiteSpace(libraryRootOverride))
            {
                return libraryRootOverride.Trim();
            }

            // 阶段4起默认路径统一为 D:\班级课件库（历史上阶段1-3曾用 D:\课件库，已移除旧双路径探测）；
            // 已存在 config.json 时，TryInitializeServices 仍以配置文件中的 LibraryRoot 为准。
            return AppConfig.DefaultLibraryRoot;
        }

        private void TryInitializeOrScheduleRetry()
        {
            if (TryInitializeServices())
            {
                StopStartupRetryTimer();
                return;
            }

            if (_startupRetryTimer == null && !_exiting)
            {
                _startupRetryTimer = new Timer(
                    OnStartupRetryTimerCallback,
                    null,
                    StartupRetryIntervalMs,
                    StartupRetryIntervalMs);
            }
        }

        private void OnStartupRetryTimerCallback(object state)
        {
            if (_exiting || _initialized)
            {
                return;
            }

            try
            {
                if (_marshalToUi != null)
                {
                    _marshalToUi(RetryInitializeOnTargetThread);
                }
                else
                {
                    RetryInitializeOnTargetThread();
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("启动重试调度异常", ex);
            }
        }

        private void RetryInitializeOnTargetThread()
        {
            try
            {
                if (_exiting || _initialized)
                {
                    StopStartupRetryTimer();
                    return;
                }

                if (TryInitializeServices())
                {
                    StopStartupRetryTimer();
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("启动重试检查异常", ex);
            }
        }

        private bool TryInitializeServices()
        {
            if (_initialized || _exiting)
            {
                return true;
            }

            try
            {
                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                string initialLibraryRoot = DetermineInitialLibraryRoot(_libraryRootOverride);
                string initialDrive = Path.GetPathRoot(initialLibraryRoot);

                AgentLog.Configure(Path.Combine(initialLibraryRoot, "_Config", "agent.log"));

                if (string.IsNullOrEmpty(initialDrive) || !Directory.Exists(initialDrive))
                {
                    AgentLog.Warn("默认课件库所在盘符不存在，60秒后重试: " + initialLibraryRoot);
                    return false;
                }

                string initialConfigDir = Path.Combine(initialLibraryRoot, "_Config");
                var loaded = ConfigManager.LoadOrCreateDefaults(initialConfigDir);
                AppConfig appConfig = loaded.Config;
                RulesConfig rules = loaded.Rules;
                List<ScheduleSlot> schedule = loaded.Schedule;

                string realLibraryRoot = !string.IsNullOrWhiteSpace(_libraryRootOverride)
                    ? _libraryRootOverride
                    : (string.IsNullOrWhiteSpace(appConfig.LibraryRoot)
                        ? initialLibraryRoot
                        : appConfig.LibraryRoot.Trim());
                appConfig.LibraryRoot = realLibraryRoot;

                string realDrive = Path.GetPathRoot(realLibraryRoot);
                if (string.IsNullOrEmpty(realDrive) || !Directory.Exists(realDrive))
                {
                    AgentLog.Warn("配置的 LibraryRoot 盘符不存在，60秒后重试: " + realLibraryRoot);
                    return false;
                }

                string realConfigDir = Path.Combine(realLibraryRoot, "_Config");
                if (!Directory.Exists(realLibraryRoot))
                {
                    Directory.CreateDirectory(realLibraryRoot);
                }

                if (!Directory.Exists(realConfigDir))
                {
                    Directory.CreateDirectory(realConfigDir);
                }

                AgentLog.Configure(Path.Combine(realConfigDir, "agent.log"));
                AgentLog.Info("SlideKeeper 后台服务初始化启动: ExeDir=" + exeDir + ", LibraryRoot=" + realLibraryRoot);

                CleanupLibraryStaleParts(realLibraryRoot);
                DateTime startupNow = _testOverrides != null && _testOverrides.NowProviderOverride != null
                    ? _testOverrides.NowProviderOverride()
                    : DateTime.Now;
                CleanupExpiredDedupeRecycle(realLibraryRoot, startupNow);

                _appConfig = appConfig;
                _realConfigDir = realConfigDir;
                _initialConfigDir = initialConfigDir;

                RunOneTimeLibraryDateRepairIfNeeded(appConfig, realLibraryRoot, realConfigDir, initialConfigDir);

                SerialMoveQueue.Instance.Configure(appConfig, rules, schedule);
                SerialMoveQueue.Instance.Start();

                Func<string, bool> qqEnqueue = (_testOverrides != null && _testOverrides.QqWatcherEnqueueOverride != null)
                    ? _testOverrides.QqWatcherEnqueueOverride
                    : SerialMoveQueue.Instance.CopyToLibrary;
                _qqWatcher = _testOverrides != null && _testOverrides.UseExplicitDiscoveryOverrides
                    ? new QqFolderWatcher(
                        appConfig,
                        qqEnqueue,
                        _testOverrides.DocumentsPathOverride,
                        null,
                        true,
                        _testOverrides.WeChatIniPathOverride,
                        _testOverrides.QqUserDataIniPathOverride,
                        _testOverrides.FixedDriveRootsOverride)
                    : new QqFolderWatcher(appConfig, qqEnqueue);
                _qqWatcher.Start();

                Func<string, bool> desktopEnqueue = (_testOverrides != null && _testOverrides.DesktopEnqueueOverride != null)
                    ? _testOverrides.DesktopEnqueueOverride
                    : path => !Paused && SerialMoveQueue.Instance.CollectFolder(path, "桌面");
                _desktopSweeper = (_testOverrides != null && (_testOverrides.DesktopDirectoriesOverride != null || _testOverrides.NowProviderOverride != null))
                    ? new DesktopSweeper(
                        appConfig,
                        desktopEnqueue,
                        _testOverrides.NowProviderOverride,
                        _testOverrides.DesktopDirectoriesOverride,
                        NotifyDesktopAutoSweptFirstTime)
                    : new DesktopSweeper(appConfig, desktopEnqueue, NotifyDesktopAutoSweptFirstTime);
                // 定时桌面检查由统一巡检线程负责，此处仅保留手动立即整理。

                Func<string, bool> userFolderEnqueue = (_testOverrides != null && _testOverrides.UserFolderEnqueueOverride != null)
                    ? _testOverrides.UserFolderEnqueueOverride
                    : SerialMoveQueue.Instance.MoveToLibrary;
                Func<string, bool> userFolderChatEnqueue = (_testOverrides != null && _testOverrides.UserFolderChatEnqueueOverride != null)
                    ? _testOverrides.UserFolderChatEnqueueOverride
                    : SerialMoveQueue.Instance.CopyToLibrary;
                Func<string, bool> autoArchiveEnqueue = (_testOverrides != null && _testOverrides.AutoArchiveEnqueueOverride != null)
                    ? _testOverrides.AutoArchiveEnqueueOverride
                    : (_testOverrides != null ? userFolderEnqueue
                        : new Func<string, bool>(path => SerialMoveQueue.Instance.CollectFolder(path, "投递目录")));
                Func<IEnumerable<string>> driveChatExclusionsProvider = (_testOverrides != null && _testOverrides.DriveSweepChatExcludedRootsOverride != null)
                    ? _testOverrides.DriveSweepChatExcludedRootsOverride
                    : (() => BuildDriveSweepExcludedChatRoots(_qqWatcher, _testOverrides));

                _userFolderSweeper = new UserFolderSweeper(
                    appConfig,
                    userFolderEnqueue,
                    _testOverrides != null ? _testOverrides.UserFolderRootsOverride : null,
                    exeDir,
                    _testOverrides != null ? _testOverrides.UserFolderProviderOverride : null,
                    () => BuildChatScanRootsFromWatcher(_qqWatcher),
                    UserFolderSweeper.MaxDepth,
                    UserFolderSweeper.MaxVisitedEntries,
                    UserFolderSweeper.MaxEnqueuedCandidates,
                    _testOverrides != null ? _testOverrides.NowProviderOverride : null,
                    NotifyDesktopAutoSweptFirstTime,
                    userFolderChatEnqueue,
                    () => SerialMoveQueue.Instance.GetClassifierSnapshot(),
                    driveChatExclusionsProvider,
                    () => Paused,
                    autoArchiveEnqueue);
                if (_testOverrides == null) _userFolderSweeper.HasVerifiedCopy = SerialMoveQueue.Instance.HasVerifiedCopy;

                _autoArchiveWatcher = new AutoArchiveFolderWatcher(
                    appConfig,
                    autoArchiveEnqueue,
                    () => Paused,
                    () => SerialMoveQueue.Instance.GetClassifierSnapshot(),
                    driveChatExclusionsProvider,
                    () => SweepUserFoldersNow(),
                    exeDir);
                _autoArchiveWatcher.Start();

                _driveSweeper = new DriveSweeper(
                    appConfig,
                    (_testOverrides != null && _testOverrides.DriveSweepEnqueueOverride != null)
                        ? _testOverrides.DriveSweepEnqueueOverride
                        : SerialMoveQueue.Instance.MoveToLibrary,
                    _testOverrides != null ? _testOverrides.DriveSweepRootsOverride : null,
                    exeDir,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    DriveSweeper.MaxDepth,
                    DriveSweeper.MaxVisitedEntries,
                    DriveSweeper.MaxEnqueuedCandidates,
                    () => SerialMoveQueue.Instance.GetClassifierSnapshot(),
                    driveChatExclusionsProvider);
                _driveSweeper.PreviewGenerated += OnDriveSweepPreviewGenerated;

                _usbCapturer = _testOverrides != null && (_testOverrides.RecentDirOverride != null || _testOverrides.RemovableDriveScannerOverride != null)
                    ? new UsbRecentCapturer(
                        appConfig,
                        path => SerialMoveQueue.Instance.CopyToLibrary(path, UsbRecentCapturer.UsbMaxFileSizeMB),
                        _testOverrides.RecentDirOverride,
                        _testOverrides.RemovableDriveScannerOverride)
                    : new UsbRecentCapturer(
                        appConfig,
                        path => SerialMoveQueue.Instance.CopyToLibrary(path, UsbRecentCapturer.UsbMaxFileSizeMB));
                SerialMoveQueue.Instance.CopySkippedLocked += _usbCapturer.NotifyCopySkippedLocked;
                _usbCapturer.Start();

                if (_deviceWindowFactory != null)
                {
                    _deviceWindow = _deviceWindowFactory(OnDeviceChangedFromWndProc);
                }

                _libraryRoot = realLibraryRoot;
                if (_testOverrides == null)
                {
                    try
                    {
                        _downloads = new DownloadFolderWatcher(appConfig,
                            path => SerialMoveQueue.Instance.CollectDownload(path, true),
                            () => Paused, null, path => SerialMoveQueue.Instance.CollectDownload(path, false));
                        _downloads.Start();
                    }
                    catch (Exception ex)
                    {
                        AgentLog.Error("下载目录监听启动失败，保留常规巡检", ex);
                    }
                    _scheduler = new CollectionScheduler(realConfigDir, () => Paused || _exiting,
                        () => appConfig.EnableDriveSweep, RunScheduledScan);
                }
                _initialized = true;
                AgentLog.Info("SlideKeeper 后台所有监听服务已就绪");
                LogStartupMountedPaths(appConfig);

                if (_onInitialized != null)
                {
                    try
                    {
                        _onInitialized(appConfig, realConfigDir);
                    }
                    catch (Exception cbEx)
                    {
                        AgentLog.Warn("后台就绪回调执行异常: " + cbEx.Message);
                    }
                }

                // 首次巡检由调度器错开启动，全盘预览只在空闲时进行。
                if (_scheduler != null) _scheduler.Start();
                else
                {
                    SweepUserFoldersNow();
                    SweepDrivesNow();
                }

                return true;
            }
            catch (Exception ex)
            {
                AgentLog.Error("初始化服务失败，等待下次重试", ex);
                CleanupPartialStartup();
                return false;
            }
        }

        public void UpdateAutoArchiveFolders(IEnumerable<string> folders)
        {
            List<string> normalized = AppConfig.NormalizeAutoArchiveFolders(folders);
            if (_appConfig != null)
            {
                _appConfig.AutoArchiveFolders = normalized;
            }

            if (_autoArchiveWatcher != null)
            {
                _autoArchiveWatcher.UpdateFolders(normalized);
            }

            if (!Paused && !_exiting && _initialized && normalized.Count > 0)
            {
                SweepUserFoldersNow();
            }
        }

        internal int SweepDesktopScheduledNowForTest()
        {
            return _desktopSweeper != null ? _desktopSweeper.SweepScheduled() : 0;
        }

        private void OnDriveSweepPreviewGenerated(int candidateCount)
        {
            if (_exiting)
            {
                return;
            }

            Action<int> handler = DriveSweepPreviewGenerated;
            if (handler != null)
            {
                try
                {
                    handler(candidateCount);
                }
                catch (Exception ex)
                {
                    AgentLog.Warn("通知全盘首扫预览事件失败: " + ex.Message);
                }
            }
        }

        private void NotifyDesktopAutoSweptFirstTime()
        {
            if (_exiting)
            {
                return;
            }

            AppConfig configSnapshot;
            string realConfigDir;
            string initialConfigDir;
            lock (_desktopNotifyLock)
            {
                configSnapshot = _appConfig;
                realConfigDir = _realConfigDir;
                initialConfigDir = _initialConfigDir;
                if (configSnapshot == null || configSnapshot.DesktopSweepNotified)
                {
                    return;
                }

                configSnapshot.DesktopSweepNotified = true;
                ConfigManager.SaveAppConfig(realConfigDir, configSnapshot);
                if (!string.IsNullOrWhiteSpace(initialConfigDir)
                    && !string.Equals(initialConfigDir, realConfigDir, StringComparison.OrdinalIgnoreCase)
                    && File.Exists(Path.Combine(initialConfigDir, "config.json")))
                {
                    ConfigManager.SaveAppConfig(initialConfigDir, configSnapshot);
                }

                AgentLog.Info("首次因24小时规则收走桌面课件，发送托盘气泡提示");
            }

            Action<string, string> handler = BalloonNotificationRequested;
            if (handler != null)
            {
                try
                {
                    handler(DesktopSweeper.DesktopSweepBalloonTitle, DesktopSweeper.DesktopSweepBalloonMessage);
                }
                catch (Exception ex)
                {
                    AgentLog.Warn("发送托盘气泡通知失败: " + ex.Message);
                }
            }
        }

        private void RunOneTimeLibraryDateRepairIfNeeded(
            AppConfig appConfig,
            string realLibraryRoot,
            string realConfigDir,
            string initialConfigDir)
        {
            if (appConfig == null || appConfig.LibraryDateRepairDone)
            {
                return;
            }

            try
            {
                LibraryDateRepairSummary result = _testOverrides != null && _testOverrides.LibraryDateRepairRunnerOverride != null
                    ? _testOverrides.LibraryDateRepairRunnerOverride(realLibraryRoot)
                    : LibraryDateRepairer.RepairLibrary(realLibraryRoot);

                if (result == null || !result.Completed)
                {
                    return;
                }

                appConfig.LibraryDateRepairDone = true;
                bool savedReal = ConfigManager.SaveAppConfig(realConfigDir, appConfig);
                bool savedInitial = true;
                if (!string.Equals(initialConfigDir, realConfigDir, StringComparison.OrdinalIgnoreCase)
                    && File.Exists(Path.Combine(initialConfigDir, "config.json")))
                {
                    savedInitial = ConfigManager.SaveAppConfig(initialConfigDir, appConfig);
                }

                if (!savedReal || !savedInitial)
                {
                    appConfig.LibraryDateRepairDone = false;
                    AgentLog.Warn("库日期修复完成，但保存 LibraryDateRepairDone 配置失败，下次启动将重试");
                }
            }
            catch (Exception ex)
            {
                appConfig.LibraryDateRepairDone = false;
                AgentLog.Warn("库日期一次性修复执行异常，保留未完成标志以便下次重试: " + ex.Message);
            }
        }

        private static void CleanupLibraryStaleParts(string libraryRoot)
        {
            int totalCleaned = 0;
            try
            {
                totalCleaned += FileSafetyHelper.CleanupStaleParts(libraryRoot);

                if (!Directory.Exists(libraryRoot))
                {
                    return;
                }

                foreach (string subjectDir in Directory.EnumerateDirectories(libraryRoot, "*", SearchOption.TopDirectoryOnly))
                {
                    string dirName = Path.GetFileName(subjectDir);
                    if (string.Equals(dirName, "_Config", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    totalCleaned += FileSafetyHelper.CleanupStaleParts(subjectDir);

                    try
                    {
                        foreach (string monthDir in Directory.EnumerateDirectories(subjectDir, "*", SearchOption.TopDirectoryOnly))
                        {
                            totalCleaned += FileSafetyHelper.CleanupStaleParts(monthDir);
                        }
                    }
                    catch
                    {
                        // 单个学科子目录异常跳过
                    }
                }

                if (totalCleaned > 0)
                {
                    AgentLog.Info("启动清理残留临时文件(.part)数量: " + totalCleaned);
                }
            }
            catch (Exception ex)
            {
                AgentLog.Warn("启动清理残留 .part 失败: " + ex.Message);
            }
        }

        private static void CleanupExpiredDedupeRecycle(string libraryRoot, DateTime now)
        {
            try
            {
                DedupeRecyclePurgeResult purgeResult = DedupeRecycleManager.PurgeExpired(
                    libraryRoot,
                    now,
                    DedupeRecycleManager.DefaultRetentionDays,
                    msg => AgentLog.Warn(msg),
                    syncLogWithoutFolders: true);
                if (purgeResult.DeletedFiles > 0 || purgeResult.MarkedExpiredRecords > 0)
                {
                    AgentLog.Info(string.Format(
                        CultureInfo.InvariantCulture,
                        "启动清理过期判重回收项: 删除文件 {0} 个，删除空目录 {1} 个，标记日志过期 {2} 条",
                        purgeResult.DeletedFiles,
                        purgeResult.DeletedDirs,
                        purgeResult.MarkedExpiredRecords));
                }
            }
            catch (Exception ex)
            {
                AgentLog.Warn("启动清理过期判重回收项异常: " + ex.Message);
            }
        }

        private void OnDeviceChangedFromWndProc()
        {
            try
            {
                if (_usbCapturer != null && !_exiting)
                {
                    _usbCapturer.RefreshRemovableDrives();
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("刷新可移动磁盘列表异常", ex);
            }
        }

        private bool RunScheduledScan(ScanScope scope, Func<bool> stop)
        {
            if (_exiting || stop()) return false;
            if (scope == ScanScope.Drives)
                return _driveSweeper.SweepWithSummary(stop).Completed;
            if ((scope & ScanScope.Chat) != 0) _qqWatcher?.RefreshTargets();
            return !stop() && _userFolderSweeper.SweepWithSummary(scope, stop).Completed;
        }

        private void CleanupPartialStartup()
        {
            _scheduler?.Dispose();
            _scheduler = null;
            _downloads?.Dispose();
            _downloads = null;
            if (_deviceWindow != null)
            {
                try
                {
                    _deviceWindow.Dispose();
                }
                catch
                {
                    // 忽略
                }

                _deviceWindow = null;
            }

            if (_usbCapturer != null)
            {
                try
                {
                    SerialMoveQueue.Instance.CopySkippedLocked -= _usbCapturer.NotifyCopySkippedLocked;
                    _usbCapturer.Dispose();
                }
                catch
                {
                    // 忽略
                }

                _usbCapturer = null;
            }

            if (_driveSweeper != null)
            {
                try
                {
                    _driveSweeper.PreviewGenerated -= OnDriveSweepPreviewGenerated;
                    _driveSweeper.Dispose();
                }
                catch
                {
                    // 忽略
                }

                _driveSweeper = null;
            }

            if (_autoArchiveWatcher != null)
            {
                try
                {
                    _autoArchiveWatcher.Dispose();
                }
                catch
                {
                    // 忽略
                }

                _autoArchiveWatcher = null;
            }

            if (_userFolderSweeper != null)
            {
                try
                {
                    _userFolderSweeper.Dispose();
                }
                catch
                {
                    // 忽略
                }

                _userFolderSweeper = null;
            }

            if (_desktopSweeper != null)
            {
                try
                {
                    _desktopSweeper.Dispose();
                }
                catch
                {
                    // 忽略
                }

                _desktopSweeper = null;
            }

            if (_qqWatcher != null)
            {
                try
                {
                    _qqWatcher.Dispose();
                }
                catch
                {
                    // 忽略
                }

                _qqWatcher = null;
            }
        }

        private static List<string> BuildDriveSweepExcludedChatRoots(
            QqFolderWatcher qqWatcher,
            HostTestOverrides testOverrides)
        {
            var candidates = new List<string>();

            try
            {
                bool useExplicit = testOverrides != null && testOverrides.UseExplicitDiscoveryOverrides;
                string documentsPath = useExplicit
                    ? testOverrides.DocumentsPathOverride
                    : SafeGetMyDocumentsPath();

                List<string> qqStorageRoots = useExplicit
                    ? QqPathDiscovery.DiscoverQqStorageRoots(
                        documentsPath,
                        testOverrides.QqUserDataIniPathOverride,
                        testOverrides.FixedDriveRootsOverride)
                    : QqPathDiscovery.DiscoverQqStorageRoots(documentsPath);
                AddNonDriveRootCandidates(candidates, qqStorageRoots, false);

                List<string> weChatStorageRoots = useExplicit
                    ? WeChatPathDiscovery.DiscoverWeChatStorageRoots(
                        documentsPath,
                        testOverrides.WeChatIniPathOverride)
                    : WeChatPathDiscovery.DiscoverWeChatStorageRoots(documentsPath);
                AddNonDriveRootCandidates(candidates, weChatStorageRoots, false);
            }
            catch
            {
                // 聊天存储根探测失败时静默忽略，绝不阻断全盘扫描
            }

            try
            {
                if (qqWatcher != null)
                {
                    List<UserFolderSweeper.ScanRootEntry> watcherRoots = BuildChatScanRootsFromWatcher(qqWatcher);
                    var watcherPaths = new List<string>(watcherRoots.Count);
                    for (int i = 0; i < watcherRoots.Count; i++)
                    {
                        if (watcherRoots[i] != null)
                        {
                            watcherPaths.Add(watcherRoots[i].Path);
                        }
                    }

                    // 若所属聊天存储根已纳入排除名单，无需重复列出子接收目录
                    AddNonDriveRootCandidates(candidates, watcherPaths, true);
                }
            }
            catch
            {
                // 读取 Watcher 监听目录异常时静默忽略
            }

            return SweepPathHelper.NormalizeExclusionList(candidates);
        }

        private static void AddNonDriveRootCandidates(
            List<string> candidates,
            IEnumerable<string> rawPaths,
            bool skipIfAlreadyCovered)
        {
            if (candidates == null || rawPaths == null)
            {
                return;
            }

            foreach (string rawPath in rawPaths)
            {
                if (string.IsNullOrWhiteSpace(rawPath))
                {
                    continue;
                }

                string normalized = SweepPathHelper.NormalizeDirectoryPath(rawPath);
                if (string.IsNullOrEmpty(normalized)
                    || SweepPathHelper.IsWindowsDriveRootOnly(normalized)
                    || string.Equals(normalized, "/", StringComparison.Ordinal))
                {
                    continue;
                }

                if (skipIfAlreadyCovered && SweepPathHelper.IsExcludedDirectory(normalized, candidates))
                {
                    continue;
                }

                candidates.Add(normalized);
            }
        }

        private static string SafeGetMyDocumentsPath()
        {
            try
            {
                return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static List<UserFolderSweeper.ScanRootEntry> BuildChatScanRootsFromWatcher(QqFolderWatcher watcher)
        {
            var list = new List<UserFolderSweeper.ScanRootEntry>();
            if (watcher == null)
            {
                return list;
            }

            List<QqFolderWatcher.WatchTarget> targets = watcher.GetActiveWatchTargetsSnapshot(true);
            for (int i = 0; i < targets.Count; i++)
            {
                QqFolderWatcher.WatchTarget target = targets[i];
                if (target != null && !string.IsNullOrWhiteSpace(target.Path))
                {
                    list.Add(new UserFolderSweeper.ScanRootEntry
                    {
                        Label = string.IsNullOrWhiteSpace(target.Source) ? "监听目录" : target.Source,
                        Path = target.Path
                    });
                }
            }

            return list;
        }

        private void LogStartupMountedPaths(AppConfig appConfig)
        {
            try
            {
                List<UserFolderSweeper.ScanRootEntry> userRoots = _userFolderSweeper != null
                    ? _userFolderSweeper.GetEffectiveScanRoots()
                    : new List<UserFolderSweeper.ScanRootEntry>();
                List<QqFolderWatcher.WatchTarget> watcherTargets = _qqWatcher != null
                    ? _qqWatcher.GetActiveWatchTargetsSnapshot()
                    : new List<QqFolderWatcher.WatchTarget>();
                bool enableDriveSweep = appConfig == null || appConfig.EnableDriveSweep;
                List<UserFolderSweeper.ScanRootEntry> driveRoots = enableDriveSweep && _driveSweeper != null
                    ? _driveSweeper.GetEffectiveScanRoots()
                    : new List<UserFolderSweeper.ScanRootEntry>();
                List<string> driveExcludedSubtrees = _driveSweeper != null
                    ? _driveSweeper.GetExcludedSubtrees()
                    : new List<string>();
                List<string> usbDrives = _usbCapturer != null
                    ? _usbCapturer.GetMountedRemovableDrivesSnapshot()
                    : new List<string>();
                string existingRecentDir = _usbCapturer != null
                    ? _usbCapturer.GetExistingRecentDirectory()
                    : string.Empty;
                bool isRecentActive = _usbCapturer != null && _usbCapturer.IsRecentWatcherActive;

                List<string> lines = BuildStartupMountLogLines(
                    userRoots,
                    watcherTargets,
                    enableDriveSweep,
                    driveRoots,
                    driveExcludedSubtrees,
                    usbDrives,
                    existingRecentDir,
                    isRecentActive);

                for (int i = 0; i < lines.Count; i++)
                {
                    AgentLog.Info(lines[i]);
                }

                List<UserFolderSweeper.ScanRootEntry> autoArchiveRoots = _userFolderSweeper != null
                    ? _userFolderSweeper.GetEffectiveAutoArchiveRoots()
                    : new List<UserFolderSweeper.ScanRootEntry>();
                for (int i = 0; i < autoArchiveRoots.Count; i++)
                {
                    AgentLog.Info("[投递目录] " + autoArchiveRoots[i].Path);
                }
            }
            catch (Exception ex)
            {
                AgentLog.Warn("输出启动挂载路径汇总日志失败: " + ex.Message);
            }
        }

        internal static List<string> BuildStartupMountLogLines(
            IReadOnlyList<UserFolderSweeper.ScanRootEntry> userRoots,
            IReadOnlyList<QqFolderWatcher.WatchTarget> watcherTargets,
            bool enableDriveSweep,
            IReadOnlyList<UserFolderSweeper.ScanRootEntry> driveRoots,
            IReadOnlyList<string> driveExcludedSubtrees,
            IReadOnlyList<string> usbDrives,
            string existingRecentDir,
            bool isRecentWatcherActive)
        {
            var lines = new List<string>();
            lines.Add("=== 本次启动挂载的监控/扫描路径 ===");

            int userCount = 0;
            if (userRoots != null && userRoots.Count > 0)
            {
                for (int i = 0; i < userRoots.Count; i++)
                {
                    UserFolderSweeper.ScanRootEntry r = userRoots[i];
                    if (r == null || string.IsNullOrWhiteSpace(r.Path))
                    {
                        continue;
                    }

                    lines.Add("[桌面/下载/文档] " + (string.IsNullOrWhiteSpace(r.Label) ? "目录" : r.Label) + ": " + r.Path);
                    userCount++;
                }
            }

            if (userCount == 0)
            {
                lines.Add("[桌面/下载/文档] (无已挂载目录)");
            }

            var qqTargets = new List<QqFolderWatcher.WatchTarget>();
            var weChatTargets = new List<QqFolderWatcher.WatchTarget>();
            var customTargets = new List<QqFolderWatcher.WatchTarget>();
            if (watcherTargets != null)
            {
                for (int i = 0; i < watcherTargets.Count; i++)
                {
                    QqFolderWatcher.WatchTarget t = watcherTargets[i];
                    if (t == null || string.IsNullOrWhiteSpace(t.Path))
                    {
                        continue;
                    }

                    if (string.Equals(t.Source, "QQ", StringComparison.OrdinalIgnoreCase))
                    {
                        qqTargets.Add(t);
                    }
                    else if (string.Equals(t.Source, "微信", StringComparison.OrdinalIgnoreCase))
                    {
                        weChatTargets.Add(t);
                    }
                    else
                    {
                        customTargets.Add(t);
                    }
                }
            }

            if (qqTargets.Count > 0)
            {
                for (int i = 0; i < qqTargets.Count; i++)
                {
                    lines.Add("[QQ] " + qqTargets[i].Path + " (IncludeSubdirectories=" + qqTargets[i].IncludeSubdirectories + ")");
                }
            }
            else
            {
                lines.Add("[QQ] (无已挂载目录)");
            }

            if (weChatTargets.Count > 0)
            {
                for (int i = 0; i < weChatTargets.Count; i++)
                {
                    lines.Add("[微信] " + weChatTargets[i].Path + " (IncludeSubdirectories=" + weChatTargets[i].IncludeSubdirectories + ")");
                }
            }
            else
            {
                lines.Add("[微信] (无已挂载目录)");
            }

            for (int i = 0; i < customTargets.Count; i++)
            {
                lines.Add("[自定义监听] " + customTargets[i].Path + " (IncludeSubdirectories=" + customTargets[i].IncludeSubdirectories + ")");
            }

            int driveCount = 0;
            if (!enableDriveSweep)
            {
                lines.Add("[全盘扫描] 已禁用 (EnableDriveSweep=false)");
            }
            else
            {
                if (driveRoots != null && driveRoots.Count > 0)
                {
                    for (int i = 0; i < driveRoots.Count; i++)
                    {
                        UserFolderSweeper.ScanRootEntry dr = driveRoots[i];
                        if (dr == null || string.IsNullOrWhiteSpace(dr.Path))
                        {
                            continue;
                        }

                        lines.Add("[全盘扫描-盘根] " + dr.Path);
                        driveCount++;
                    }
                }

                if (driveCount == 0)
                {
                    lines.Add("[全盘扫描-盘根] (无可用非系统固定盘)");
                }

                if (driveExcludedSubtrees != null && driveExcludedSubtrees.Count > 0)
                {
                    lines.Add("[全盘扫描-排除子树] " + string.Join(" ; ", driveExcludedSubtrees));
                }

                lines.Add("[全盘扫描-黑名单] " + DriveSweeper.GetBlacklistedDirectoryNamesSummary() + ", .* ; 属性=Hidden|System|ReparsePoint ; 最大深度=" + DriveSweeper.MaxDepth.ToString(CultureInfo.InvariantCulture));
            }

            int usbDriveCount = 0;
            if (usbDrives != null && usbDrives.Count > 0)
            {
                for (int i = 0; i < usbDrives.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(usbDrives[i]))
                    {
                        lines.Add("[USB监听-可移动盘] " + usbDrives[i]);
                        usbDriveCount++;
                    }
                }
            }
            else
            {
                lines.Add("[USB监听-可移动盘] (当前无已就绪可移动盘)");
            }

            int usbRecentCount = 0;
            if (!string.IsNullOrWhiteSpace(existingRecentDir))
            {
                lines.Add("[USB监听-Recent] " + existingRecentDir + " (Active=" + isRecentWatcherActive + ")");
                if (isRecentWatcherActive)
                {
                    usbRecentCount = 1;
                }
            }
            else
            {
                lines.Add("[USB监听-Recent] (Recent目录不存在已跳过)");
            }

            int usbMountedCount = usbDriveCount + usbRecentCount;
            int totalCount = userCount + qqTargets.Count + weChatTargets.Count + customTargets.Count + driveCount + usbMountedCount;
            lines.Add(string.Format(
                CultureInfo.InvariantCulture,
                "=== 本次启动挂载路径总数: {0} (桌面/下载/文档={1}, QQ={2}, 微信={3}, 自定义={4}, 全盘盘根={5}, USB={6}) ===",
                totalCount,
                userCount,
                qqTargets.Count,
                weChatTargets.Count,
                customTargets.Count,
                driveCount,
                usbMountedCount));

            return lines;
        }

        private void StopStartupRetryTimer()
        {
            if (_startupRetryTimer != null)
            {
                try
                {
                    _startupRetryTimer.Dispose();
                }
                catch
                {
                    // 忽略
                }

                _startupRetryTimer = null;
            }
        }
    }
}
