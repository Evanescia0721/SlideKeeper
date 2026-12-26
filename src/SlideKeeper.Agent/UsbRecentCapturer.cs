// 监控可移动磁盘挂载与 Windows Recent 快捷方式，通过 ShellLinkParser 解析目标后触发 U 盘只拷不删备份
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent
{
    public sealed class UsbRecentCapturer : IDisposable
    {
        public const int UsbMaxFileSizeMB = 150;
        private const int WatcherBufferSize = 32768;
        private const int LockedRetryIntervalMs = 60000;
        private const int MaxLockedRetries = 30;

        private sealed class LockedRetryEntry
        {
            public string TargetPath { get; set; }
            public char DriveLetter { get; set; }
            public int RemainingRetries { get; set; }
            public DateTime NextRetryUtc { get; set; }
        }

        private readonly AppConfig _config;
        private readonly Func<string, bool> _enqueueCopyFunc;
        private readonly string _recentDirOverride;
        private readonly Func<IEnumerable<char>> _removableDriveScanner;

        private readonly object _sync = new object();
        private readonly HashSet<char> _removableDrives = new HashSet<char>();
        private readonly Dictionary<string, LockedRetryEntry> _lockedRetries =
            new Dictionary<string, LockedRetryEntry>(StringComparer.OrdinalIgnoreCase);

        private FileSystemWatcher _recentWatcher;
        private Timer _retryTimer;
        private Timer _recentReconnect;
        private bool _disposed;

        public UsbRecentCapturer(AppConfig config, Func<string, bool> enqueueCopyFunc)
            : this(config, enqueueCopyFunc, null, null)
        {
        }

        internal UsbRecentCapturer(
            AppConfig config,
            Func<string, bool> enqueueCopyFunc,
            string recentDirOverride,
            Func<IEnumerable<char>> removableDriveScanner)
        {
            _config = config ?? new AppConfig();
            _enqueueCopyFunc = enqueueCopyFunc ?? (_ => false);
            _recentDirOverride = recentDirOverride;
            _removableDriveScanner = removableDriveScanner ?? ScanSystemRemovableDrives;
        }

        internal int RemovableDriveCount
        {
            get
            {
                lock (_sync)
                {
                    return _removableDrives.Count;
                }
            }
        }

        internal bool IsRecentWatcherActive
        {
            get
            {
                lock (_sync)
                {
                    return _recentWatcher != null && _recentWatcher.EnableRaisingEvents;
                }
            }
        }

        internal List<string> GetMountedRemovableDrivesSnapshot()
        {
            var result = new List<string>();
            lock (_sync)
            {
                foreach (char drive in _removableDrives)
                {
                    result.Add(drive + @":\");
                }
            }

            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        internal string GetExistingRecentDirectory()
        {
            string dir = GetRecentDirectory();
            if (string.IsNullOrWhiteSpace(dir))
            {
                return string.Empty;
            }

            try
            {
                return Directory.Exists(dir) ? dir : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        public void Start()
        {
            if (_disposed)
            {
                return;
            }

            RefreshRemovableDrives();
        }

        public void RefreshRemovableDrives()
        {
            if (_disposed)
            {
                return;
            }

            IEnumerable<char> scanned;
            try
            {
                scanned = _removableDriveScanner();
            }
            catch (Exception ex)
            {
                AgentLog.Warn("扫描可移动盘符失败: " + ex.Message);
                scanned = new char[0];
            }

            RefreshRemovableDrives(scanned);
        }

        internal void RefreshRemovableDrives(IEnumerable<char> driveLetters)
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                _removableDrives.Clear();
                if (driveLetters != null)
                {
                    foreach (char ch in driveLetters)
                    {
                        char upper = char.ToUpperInvariant(ch);
                        if (upper >= 'A' && upper <= 'Z')
                        {
                            _removableDrives.Add(upper);
                        }
                    }
                }

                PruneLockedRetriesForMissingDrivesLocked();

                if (_removableDrives.Count > 0)
                {
                    EnsureRecentWatcherEnabledLocked();
                }
                else
                {
                    DisableRecentWatcherLocked();
                }
            }
        }

        public void NotifyCopySkippedLocked(string targetPath)
        {
            if (_disposed || string.IsNullOrWhiteSpace(targetPath))
            {
                return;
            }

            char driveLetter;
            if (!TryGetWindowsDriveLetter(targetPath, out driveLetter))
            {
                return;
            }

            lock (_sync)
            {
                if (_disposed || !_removableDrives.Contains(driveLetter))
                {
                    return;
                }

                if (!_lockedRetries.ContainsKey(targetPath))
                {
                    _lockedRetries[targetPath] = new LockedRetryEntry
                    {
                        TargetPath = targetPath,
                        DriveLetter = driveLetter,
                        RemainingRetries = MaxLockedRetries,
                        NextRetryUtc = DateTime.UtcNow.AddMilliseconds(LockedRetryIntervalMs)
                    };
                }

                if (_retryTimer == null)
                {
                    _retryTimer = new Timer(OnRetryTimerTick, null, LockedRetryIntervalMs, LockedRetryIntervalMs);
                }
            }
        }

        internal bool ProcessRecentShortcut(string lnkPath)
        {
            if (_disposed || string.IsNullOrWhiteSpace(lnkPath))
            {
                return false;
            }

            if (!string.Equals(Path.GetExtension(lnkPath), ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string targetPath;
            if (!TryParseShortcutWithBriefRetry(lnkPath, out targetPath))
            {
                AgentLog.Info("Recent 快捷方式解析未命中目标，忽略: " + lnkPath);
                return false;
            }

            return TryEnqueueTargetIfEligible(targetPath);
        }

        internal bool TryEnqueueTargetIfEligible(string targetPath)
        {
            if (!IsEligibleTargetPath(targetPath))
            {
                return false;
            }

            try
            {
                var info = new FileInfo(targetPath);
                if (!info.Exists || info.Length <= 0)
                {
                    return false;
                }

                long maxBytes = (long)UsbMaxFileSizeMB * 1024L * 1024L;
                if (info.Length > maxBytes)
                {
                    AgentLog.Info("U盘课件超过 150MB 上限，跳过备份: " + targetPath);
                    return false;
                }

                return _enqueueCopyFunc(targetPath);
            }
            catch (Exception ex)
            {
                AgentLog.Warn("检查 U 盘目标文件失败 (" + targetPath + "): " + ex.Message);
                return false;
            }
        }

        internal bool IsEligibleTargetPath(string targetPath)
        {
            char driveLetter;
            if (!TryGetWindowsDriveLetter(targetPath, out driveLetter))
            {
                return false;
            }

            lock (_sync)
            {
                if (!_removableDrives.Contains(driveLetter))
                {
                    return false;
                }
            }

            return FileFilterHelper.IsCandidateFileName(targetPath, _config);
        }

        internal static bool TryGetWindowsDriveLetter(string path, out char driveLetter)
        {
            driveLetter = '\0';
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            string trimmed = path.Trim();
            if (trimmed.Length < 3)
            {
                return false;
            }

            char first = char.ToUpperInvariant(trimmed[0]);
            if (first < 'A' || first > 'Z' || trimmed[1] != ':' || (trimmed[2] != '\\' && trimmed[2] != '/'))
            {
                return false;
            }

            driveLetter = first;
            return true;
        }

        private static IEnumerable<char> ScanSystemRemovableDrives()
        {
            var letters = new List<char>();
            DriveInfo[] drives = DriveInfo.GetDrives();
            for (int i = 0; i < drives.Length; i++)
            {
                try
                {
                    DriveInfo drive = drives[i];
                    if (drive.DriveType == DriveType.Removable && drive.IsReady)
                    {
                        string name = drive.Name;
                        if (!string.IsNullOrEmpty(name))
                        {
                            char letter = char.ToUpperInvariant(name[0]);
                            if (letter >= 'A' && letter <= 'Z')
                            {
                                letters.Add(letter);
                            }
                        }
                    }
                }
                catch
                {
                    // 个别读卡器或未就绪设备访问异常时跳过
                }
            }

            return letters;
        }

        private bool TryParseShortcutWithBriefRetry(string lnkPath, out string targetPath)
        {
            if (ShellLinkParser.TryParseTarget(lnkPath, out targetPath))
            {
                return true;
            }

            try
            {
                // Explorer 刚创建 .lnk 时可能尚未写完，仅做一次极轻量短暂等待后重读
                if (File.Exists(lnkPath) && !_disposed)
                {
                    Thread.Sleep(100);
                    return ShellLinkParser.TryParseTarget(lnkPath, out targetPath);
                }
            }
            catch
            {
                // 静默忽略
            }

            targetPath = null;
            return false;
        }

        private string GetRecentDirectory()
        {
            if (!string.IsNullOrWhiteSpace(_recentDirOverride))
            {
                return _recentDirOverride;
            }

            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (string.IsNullOrWhiteSpace(appData))
                {
                    return string.Empty;
                }

                return Path.Combine(appData, "Microsoft", "Windows", "Recent");
            }
            catch
            {
                return string.Empty;
            }
        }

        private void EnsureRecentWatcherEnabledLocked()
        {
            if (_recentWatcher != null)
            {
                try
                {
                    if (!_recentWatcher.EnableRaisingEvents)
                    {
                        _recentWatcher.EnableRaisingEvents = true;
                        AgentLog.Info("检测到可移动磁盘，已启用 Recent 快捷方式监听");
                    }

                    return;
                }
                catch (Exception ex)
                {
                    AgentLog.Warn("重新启用 Recent Watcher 失败，尝试重建: " + ex.Message);
                    DisableRecentWatcherLocked();
                }
            }

            string recentDir = GetRecentDirectory();
            if (string.IsNullOrWhiteSpace(recentDir) || !Directory.Exists(recentDir))
            {
                AgentLog.Warn("Windows Recent 目录不存在，无法监听 U 盘记录: " + recentDir);
                return;
            }

            try
            {
                var watcher = new FileSystemWatcher(recentDir, "*.lnk")
                {
                    IncludeSubdirectories = false,
                    InternalBufferSize = WatcherBufferSize,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.CreationTime | NotifyFilters.LastWrite
                };
                watcher.Created += OnRecentCreated;
                watcher.Error += OnRecentWatcherError;
                _recentWatcher = watcher;
                watcher.EnableRaisingEvents = true;
                AgentLog.Info("检测到可移动磁盘，已开始监听 Recent 目录: " + recentDir);
            }
            catch (Exception ex)
            {
                DisableRecentWatcherLocked();
                AgentLog.Error("创建 Recent FileSystemWatcher 失败", ex);
            }
        }

        private void DisableRecentWatcherLocked()
        {
            if (_recentWatcher == null)
            {
                return;
            }

            try
            {
                _recentWatcher.EnableRaisingEvents = false;
                _recentWatcher.Dispose();
                AgentLog.Info("可移动磁盘已全部移除，已停用 Recent 目录监听");
            }
            catch
            {
                // 静默忽略
            }
            finally
            {
                _recentWatcher = null;
            }
        }

        private void OnRecentCreated(object sender, FileSystemEventArgs e)
        {
            try
            {
                if (e != null && !string.IsNullOrWhiteSpace(e.FullPath))
                {
                    ProcessRecentShortcut(e.FullPath);
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("处理 Recent .lnk 创建事件异常", ex);
            }
        }

        private void OnRecentWatcherError(object sender, ErrorEventArgs e)
        {
            lock (_sync)
            {
                if (_disposed || !ReferenceEquals(sender, _recentWatcher) || _recentReconnect != null) return;
                // 启用监听本身也可能同步触发 Error，延迟重连避免递归重建导致栈溢出。
                AgentLog.Error("Recent 目录监听异常，10 秒后重试", e?.GetException());
                _recentReconnect = new Timer(_ =>
                {
                    lock (_sync)
                    {
                        _recentReconnect?.Dispose();
                        _recentReconnect = null;
                        if (_disposed || !ReferenceEquals(sender, _recentWatcher)) return;
                        DisableRecentWatcherLocked();
                        if (_removableDrives.Count > 0) EnsureRecentWatcherEnabledLocked();
                    }
                }, null, 10000, Timeout.Infinite);
            }
        }

        private void OnRetryTimerTick(object state)
        {
            List<string> duePaths = null;
            DateTime utcNow = DateTime.UtcNow;

            lock (_sync)
            {
                if (_disposed || _lockedRetries.Count == 0)
                {
                    return;
                }

                PruneLockedRetriesForMissingDrivesLocked();

                var expiredKeys = new List<string>();
                foreach (KeyValuePair<string, LockedRetryEntry> kvp in _lockedRetries)
                {
                    LockedRetryEntry entry = kvp.Value;
                    if (entry.NextRetryUtc <= utcNow)
                    {
                        if (duePaths == null)
                        {
                            duePaths = new List<string>();
                        }

                        duePaths.Add(entry.TargetPath);
                        entry.RemainingRetries--;
                        if (entry.RemainingRetries <= 0)
                        {
                            expiredKeys.Add(kvp.Key);
                        }
                        else
                        {
                            entry.NextRetryUtc = utcNow.AddMilliseconds(LockedRetryIntervalMs);
                        }
                    }
                }

                for (int i = 0; i < expiredKeys.Count; i++)
                {
                    _lockedRetries.Remove(expiredKeys[i]);
                }

                if (_lockedRetries.Count == 0 && _retryTimer != null)
                {
                    try
                    {
                        _retryTimer.Dispose();
                    }
                    catch
                    {
                        // 忽略
                    }

                    _retryTimer = null;
                }
            }

            if (duePaths != null)
            {
                for (int i = 0; i < duePaths.Count; i++)
                {
                    if (_disposed)
                    {
                        break;
                    }

                    try
                    {
                        TryEnqueueTargetIfEligible(duePaths[i]);
                    }
                    catch (Exception ex)
                    {
                        AgentLog.Warn("U盘锁定文件重入队失败 (" + duePaths[i] + "): " + ex.Message);
                    }
                }
            }
        }

        private void PruneLockedRetriesForMissingDrivesLocked()
        {
            if (_lockedRetries.Count == 0)
            {
                return;
            }

            var toRemove = new List<string>();
            foreach (KeyValuePair<string, LockedRetryEntry> kvp in _lockedRetries)
            {
                if (!_removableDrives.Contains(kvp.Value.DriveLetter))
                {
                    toRemove.Add(kvp.Key);
                }
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                _lockedRetries.Remove(toRemove[i]);
            }

            if (_lockedRetries.Count == 0 && _retryTimer != null)
            {
                try
                {
                    _retryTimer.Dispose();
                }
                catch
                {
                    // 忽略
                }

                _retryTimer = null;
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _recentReconnect?.Dispose();
                _recentReconnect = null;
                DisableRecentWatcherLocked();
                _lockedRetries.Clear();
                _removableDrives.Clear();

                if (_retryTimer != null)
                {
                    try
                    {
                        _retryTimer.Dispose();
                    }
                    catch
                    {
                        // 忽略
                    }

                    _retryTimer = null;
                }
            }
        }
    }
}
