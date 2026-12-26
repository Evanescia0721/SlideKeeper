// 监听用户配置的专用投递目录（AutoArchiveFolders），遵循与全盘扫描一致的目录排除、分类护栏、大小/深度上限及暂停控制
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent
{
    internal sealed class AutoArchiveFolderWatcher : IDisposable
    {
        private sealed class WatcherSlot
        {
            public string RootPath { get; set; }
            public FileSystemWatcher Watcher { get; set; }
            public Timer ReconnectTimer { get; set; }
            public bool ReconnectPending { get; set; }
        }

        private const int WatcherBufferSize = 32768;
        private const int DebounceScanIntervalMs = 5000;
        private const int ReconnectDelayMs = 10000;

        private static readonly Lazy<ClassifierEngine> DefaultClassifier = new Lazy<ClassifierEngine>(
            () => new ClassifierEngine(ConfigManager.LoadOrCreateDefaults(null).Rules, null));

        private readonly AppConfig _config;
        private readonly Func<string, bool> _enqueueMoveFunc;
        private readonly Func<bool> _isPausedProvider;
        private readonly Func<ClassifierEngine> _classifierProvider;
        private readonly Func<IEnumerable<string>> _excludedDirsProvider;
        private readonly Action _onCatchupRequested;
        private readonly string _appDirectoryOverride;
        private readonly Func<DateTime> _nowProvider;
        private readonly int _maxDepth;

        private readonly object _slotsLock = new object();
        private readonly object _debounceLock = new object();
        private readonly List<WatcherSlot> _slots = new List<WatcherSlot>();
        private readonly Dictionary<string, DateTime> _debounceDueTimes =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private Timer _debounceTimer;
        private bool _started;
        private bool _disposed;

        public AutoArchiveFolderWatcher(
            AppConfig config,
            Func<string, bool> enqueueMoveFunc,
            Func<bool> isPausedProvider = null,
            Func<ClassifierEngine> classifierProvider = null,
            Func<IEnumerable<string>> excludedDirsProvider = null,
            Action onCatchupRequested = null,
            string appDirectoryOverride = null,
            int maxDepth = UserFolderSweeper.MaxDepth,
            Func<DateTime> nowProvider = null)
        {
            _config = config ?? new AppConfig();
            _enqueueMoveFunc = enqueueMoveFunc ?? (_ => false);
            _isPausedProvider = isPausedProvider ?? (() => SerialMoveQueue.Instance.Paused);
            _classifierProvider = classifierProvider;
            _excludedDirsProvider = excludedDirsProvider;
            _onCatchupRequested = onCatchupRequested;
            _appDirectoryOverride = appDirectoryOverride;
            _maxDepth = Math.Max(0, maxDepth);
            _nowProvider = nowProvider ?? (() => DateTime.Now);
        }

        internal int ActiveWatcherCount
        {
            get
            {
                lock (_slotsLock)
                {
                    int count = 0;
                    for (int i = 0; i < _slots.Count; i++)
                    {
                        if (_slots[i].Watcher != null)
                        {
                            count++;
                        }
                    }

                    return count;
                }
            }
        }

        internal List<string> GetActiveWatchPathsSnapshot()
        {
            var list = new List<string>();
            lock (_slotsLock)
            {
                for (int i = 0; i < _slots.Count; i++)
                {
                    WatcherSlot slot = _slots[i];
                    if (slot != null && slot.Watcher != null && !string.IsNullOrWhiteSpace(slot.RootPath))
                    {
                        list.Add(slot.RootPath);
                    }
                }
            }

            return list;
        }

        public void Start()
        {
            lock (_slotsLock)
            {
                if (_disposed || _started)
                {
                    return;
                }

                _started = true;
                RebuildSlotsLocked();
            }
        }

        public void UpdateFolders(IEnumerable<string> folders)
        {
            lock (_slotsLock)
            {
                if (_disposed)
                {
                    return;
                }

                _config.AutoArchiveFolders = AppConfig.NormalizeAutoArchiveFolders(folders);
                if (_started)
                {
                    RebuildSlotsLocked();
                }
            }
        }

        internal bool RecordCandidateForDebounce(string fullPath, string oldFullPath, DateTime now)
        {
            if (_disposed || string.IsNullOrWhiteSpace(fullPath) || IsPaused())
            {
                return false;
            }

            string normalizedNew;
            try
            {
                normalizedNew = Path.GetFullPath(fullPath.Trim());
            }
            catch
            {
                return false;
            }

            if (!IsFileAllowedForAutoArchive(normalizedNew, false))
            {
                return false;
            }

            int debounceSeconds = _config.DebounceSeconds > 0 ? _config.DebounceSeconds : 5;
            DateTime dueTime = now.AddSeconds(debounceSeconds);

            lock (_debounceLock)
            {
                if (!string.IsNullOrWhiteSpace(oldFullPath))
                {
                    try
                    {
                        string normalizedOld = Path.GetFullPath(oldFullPath.Trim());
                        if (!string.Equals(normalizedOld, normalizedNew, StringComparison.OrdinalIgnoreCase))
                        {
                            _debounceDueTimes.Remove(normalizedOld);
                        }
                    }
                    catch
                    {
                    }
                }

                _debounceDueTimes[normalizedNew] = dueTime;
                return true;
            }
        }

        internal int FlushExpiredDebounceEntries(DateTime now)
        {
            if (_disposed || IsPaused())
            {
                return 0;
            }

            List<string> expired = null;
            lock (_debounceLock)
            {
                if (_debounceDueTimes.Count == 0)
                {
                    return 0;
                }

                foreach (KeyValuePair<string, DateTime> kvp in _debounceDueTimes)
                {
                    if (kvp.Value <= now)
                    {
                        if (expired == null)
                        {
                            expired = new List<string>();
                        }

                        expired.Add(kvp.Key);
                    }
                }

                if (expired == null)
                {
                    return 0;
                }

                for (int i = 0; i < expired.Count; i++)
                {
                    _debounceDueTimes.Remove(expired[i]);
                }
            }

            int enqueued = 0;
            for (int i = 0; i < expired.Count; i++)
            {
                if (_disposed || IsPaused())
                {
                    break;
                }

                string candidatePath = expired[i];
                if (!IsFileAllowedForAutoArchive(candidatePath, true))
                {
                    continue;
                }

                try
                {
                    if (_enqueueMoveFunc(candidatePath))
                    {
                        enqueued++;
                    }
                }
                catch (Exception ex)
                {
                    AgentLog.Error("AutoArchiveFolderWatcher 防抖到期入队失败 (" + candidatePath + ")", ex);
                }
            }

            return enqueued;
        }

        private void RebuildSlotsLocked()
        {
            ClearAllSlotsLocked();

            List<string> validRoots = ResolveValidAutoArchiveRoots();
            for (int i = 0; i < validRoots.Count; i++)
            {
                var slot = new WatcherSlot { RootPath = validRoots[i] };
                _slots.Add(slot);
                TryCreateWatcherForSlotLocked(slot);
            }

            if (_slots.Count > 0)
            {
                if (_debounceTimer == null)
                {
                    _debounceTimer = new Timer(
                        OnDebounceTimerTick,
                        null,
                        DebounceScanIntervalMs,
                        DebounceScanIntervalMs);
                }
            }
            else
            {
                DisposeTimerQuietly(_debounceTimer);
                _debounceTimer = null;
                lock (_debounceLock)
                {
                    _debounceDueTimes.Clear();
                }
            }

            if (validRoots.Count > 0)
            {
                AgentLog.Info("AutoArchiveFolderWatcher 启动/刷新完成，有效监听投递目录数: " + validRoots.Count);
            }
        }

        private List<string> ResolveValidAutoArchiveRoots()
        {
            var results = new List<string>();
            if (_config == null || _config.AutoArchiveFolders == null || _config.AutoArchiveFolders.Count == 0)
            {
                return results;
            }

            List<string> excludedDirs = BuildExcludedSubtrees();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < _config.AutoArchiveFolders.Count; i++)
            {
                string raw = _config.AutoArchiveFolders[i];
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                string normalized = AutoArchiveExclusionHelper.NormalizeDirectoryPath(raw);
                if (string.IsNullOrEmpty(normalized) || !Directory.Exists(normalized))
                {
                    continue;
                }

                string reason;
                if (AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(normalized, excludedDirs, out reason))
                {
                    continue;
                }

                if (seen.Add(normalized))
                {
                    results.Add(normalized);
                }
            }

            return results;
        }

        private List<string> BuildExcludedSubtrees()
        {
            string appDir = !string.IsNullOrWhiteSpace(_appDirectoryOverride)
                ? _appDirectoryOverride
                : AppDomain.CurrentDomain.BaseDirectory;

            if (_excludedDirsProvider == null)
            {
                return AutoArchiveExclusionHelper.BuildAutoArchiveExcludedSubtrees(
                    _config != null ? _config.LibraryRoot : null,
                    appDir,
                    null,
                    _config != null ? _config.WatchPaths : null);
            }

            var raw = new List<string>();
            if (_config != null && !string.IsNullOrWhiteSpace(_config.LibraryRoot))
            {
                raw.Add(_config.LibraryRoot);
            }

            if (!string.IsNullOrWhiteSpace(appDir))
            {
                raw.Add(appDir);
            }

            if (_config != null && _config.WatchPaths != null)
            {
                for (int i = 0; i < _config.WatchPaths.Count; i++)
                {
                    WatchPathEntry entry = _config.WatchPaths[i];
                    if (entry != null
                        && !string.IsNullOrWhiteSpace(entry.Path)
                        && !string.Equals(entry.Path.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
                    {
                        string normalizedWatch = AutoArchiveExclusionHelper.NormalizeDirectoryPath(entry.Path);
                        if (!string.IsNullOrEmpty(normalizedWatch)
                            && !AutoArchiveExclusionHelper.IsWindowsDriveRootOnly(normalizedWatch)
                            && !string.Equals(normalizedWatch, "/", StringComparison.Ordinal))
                        {
                            raw.Add(normalizedWatch);
                        }
                    }
                }
            }

            try
            {
                IEnumerable<string> extra = _excludedDirsProvider();
                if (extra != null)
                {
                    foreach (string path in extra)
                    {
                        if (!string.IsNullOrWhiteSpace(path))
                        {
                            raw.Add(path);
                        }
                    }
                }
            }
            catch
            {
                // 排除目录发现异常时保留基础排除清单
            }

            return AutoArchiveExclusionHelper.NormalizeExclusionList(raw);
        }

        private bool IsFileAllowedForAutoArchive(string normalizedFilePath, bool checkFileSize)
        {
            if (string.IsNullOrWhiteSpace(normalizedFilePath))
            {
                return false;
            }

            try
            {
                if (Directory.Exists(normalizedFilePath))
                {
                    return false;
                }
            }
            catch
            {
                return false;
            }

            if (!FileFilterHelper.IsCandidateFileName(normalizedFilePath, _config))
            {
                return false;
            }

            List<string> excludedDirs = BuildExcludedSubtrees();
            if (AutoArchiveExclusionHelper.IsExcludedDirectory(normalizedFilePath, excludedDirs))
            {
                return false;
            }

            List<string> validRoots = ResolveValidAutoArchiveRoots();
            bool matchedValidRoot = false;
            for (int i = 0; i < validRoots.Count; i++)
            {
                if (AutoArchiveExclusionHelper.IsFilePathAllowedUnderAutoArchiveRoot(
                    validRoots[i],
                    normalizedFilePath,
                    _maxDepth,
                    excludedDirs))
                {
                    matchedValidRoot = true;
                    break;
                }
            }

            if (!matchedValidRoot)
            {
                return false;
            }

            ClassifierEngine classifier = ResolveClassifier();
            string fileName = FileFilterHelper.ExtractFileName(normalizedFilePath);
            string predictedSubject = classifier.ClassifyByFileName(fileName);
            if (!ClassifierEngine.IsClassifiedSubject(predictedSubject))
            {
                return false;
            }

            if (checkFileSize)
            {
                try
                {
                    var info = new FileInfo(normalizedFilePath);
                    if (!info.Exists)
                    {
                        return false;
                    }

                    long maxBytes;
                    if (!FileFilterHelper.IsWithinSizeLimit(info.Length, _config.MaxFileSizeMB, out maxBytes))
                    {
                        return false;
                    }
                }
                catch
                {
                    return false;
                }
            }

            return true;
        }

        private ClassifierEngine ResolveClassifier()
        {
            if (_classifierProvider != null)
            {
                try
                {
                    ClassifierEngine provided = _classifierProvider();
                    if (provided != null)
                    {
                        return provided;
                    }
                }
                catch
                {
                }
            }

            return DefaultClassifier.Value;
        }

        private bool IsPaused()
        {
            try
            {
                return _isPausedProvider != null && _isPausedProvider();
            }
            catch
            {
                return false;
            }
        }

        private void OnDebounceTimerTick(object state)
        {
            try
            {
                FlushExpiredDebounceEntries(_nowProvider());
            }
            catch (Exception ex)
            {
                AgentLog.Error("AutoArchiveFolderWatcher 防抖扫描异常", ex);
            }
        }

        private void TryCreateWatcherForSlotLocked(WatcherSlot slot)
        {
            if (_disposed || slot == null || string.IsNullOrWhiteSpace(slot.RootPath))
            {
                return;
            }

            DisposeSlotWatcherOnly(slot);

            try
            {
                if (!Directory.Exists(slot.RootPath))
                {
                    return;
                }

                var watcher = new FileSystemWatcher(slot.RootPath)
                {
                    IncludeSubdirectories = true,
                    InternalBufferSize = WatcherBufferSize,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime
                };

                watcher.Created += (sender, e) => OnFileCreated(e);
                watcher.Renamed += (sender, e) => OnFileRenamed(e);
                watcher.Error += (sender, e) => OnWatcherError(slot, e);
                watcher.EnableRaisingEvents = true;

                slot.Watcher = watcher;
            }
            catch (Exception ex)
            {
                AgentLog.Error("创建投递目录 FileSystemWatcher 失败 (" + slot.RootPath + ")", ex);
            }
        }

        private void OnFileCreated(FileSystemEventArgs e)
        {
            try
            {
                if (e != null && !string.IsNullOrWhiteSpace(e.FullPath))
                {
                    RecordCandidateForDebounce(e.FullPath, null, _nowProvider());
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("处理投递目录 Created 事件异常", ex);
            }
        }

        private void OnFileRenamed(RenamedEventArgs e)
        {
            try
            {
                if (e != null && !string.IsNullOrWhiteSpace(e.FullPath))
                {
                    RecordCandidateForDebounce(e.FullPath, e.OldFullPath, _nowProvider());
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("处理投递目录 Renamed 事件异常", ex);
            }
        }

        private void OnWatcherError(WatcherSlot slot, ErrorEventArgs e)
        {
            try
            {
                Exception err = e != null ? e.GetException() : null;
                string path = slot != null ? slot.RootPath : string.Empty;
                AgentLog.Error("投递目录 FileSystemWatcher 发生异常，10秒后重建并补扫 (" + path + ")", err);

                lock (_slotsLock)
                {
                    if (_disposed || slot == null)
                    {
                        return;
                    }

                    DisposeSlotWatcherOnly(slot);

                    if (!slot.ReconnectPending)
                    {
                        slot.ReconnectPending = true;
                        DisposeTimerQuietly(slot.ReconnectTimer);
                        slot.ReconnectTimer = new Timer(OnReconnectTimerTick, slot, ReconnectDelayMs, Timeout.Infinite);
                    }
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("处理投递目录 Watcher.Error 回调异常", ex);
            }
        }

        private void OnReconnectTimerTick(object state)
        {
            var slot = state as WatcherSlot;
            if (slot == null)
            {
                return;
            }

            try
            {
                bool shouldReschedule = false;
                lock (_slotsLock)
                {
                    if (_disposed || !_slots.Contains(slot))
                    {
                        slot.ReconnectPending = false;
                        return;
                    }

                    slot.ReconnectPending = false;
                    DisposeTimerQuietly(slot.ReconnectTimer);
                    slot.ReconnectTimer = null;

                    TryCreateWatcherForSlotLocked(slot);
                    if (slot.Watcher == null && Directory.Exists(slot.RootPath))
                    {
                        slot.ReconnectPending = true;
                        slot.ReconnectTimer = new Timer(OnReconnectTimerTick, slot, ReconnectDelayMs, Timeout.Infinite);
                        shouldReschedule = true;
                    }
                }

                if (!shouldReschedule && !_disposed && !IsPaused())
                {
                    _onCatchupRequested?.Invoke();
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("投递目录 Watcher 重建流程异常", ex);
            }
        }

        private void ClearAllSlotsLocked()
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                WatcherSlot slot = _slots[i];
                slot.ReconnectPending = false;
                DisposeTimerQuietly(slot.ReconnectTimer);
                slot.ReconnectTimer = null;
                DisposeSlotWatcherOnly(slot);
            }

            _slots.Clear();
        }

        private static void DisposeSlotWatcherOnly(WatcherSlot slot)
        {
            if (slot == null || slot.Watcher == null)
            {
                return;
            }

            try
            {
                slot.Watcher.EnableRaisingEvents = false;
                slot.Watcher.Dispose();
            }
            catch
            {
            }
            finally
            {
                slot.Watcher = null;
            }
        }

        private static void DisposeTimerQuietly(Timer timer)
        {
            if (timer == null)
            {
                return;
            }

            try
            {
                timer.Dispose();
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            lock (_slotsLock)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                DisposeTimerQuietly(_debounceTimer);
                _debounceTimer = null;
                ClearAllSlotsLocked();
            }

            lock (_debounceLock)
            {
                _debounceDueTimes.Clear();
            }
        }
    }
}
