// 监听 QQ/QQNT 接收目录的 Created/Renamed 事件，支持 32KB 缓冲、5 秒周期防抖扫描与 Error 断线重连轻量补扫
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent
{
    public sealed class QqFolderWatcher : IDisposable
    {
        internal sealed class WatchTarget
        {
            public string Path { get; set; }
            public bool IncludeSubdirectories { get; set; }
            public string Source { get; set; }
        }

        private sealed class WatcherSlot
        {
            public WatchTarget Target { get; set; }
            public FileSystemWatcher Watcher { get; set; }
            public Timer ReconnectTimer { get; set; }
            public bool ReconnectPending { get; set; }
        }

        private const int WatcherBufferSize = 32768;
        private const int DebounceScanIntervalMs = 5000;
        private const int ReconnectDelayMs = 10000;
        private const int CatchupWindowHours = 24;

        private readonly AppConfig _config;
        private readonly Func<string, bool> _enqueueMoveFunc;
        private readonly string _documentsPathOverride;
        private readonly Func<DateTime> _nowProvider;
        private readonly string _weChatIniPathOverride;
        private readonly string _qqUserDataIniPathOverride;
        private readonly IEnumerable<string> _fixedDriveRootsOverride;
        private readonly bool _useExplicitDiscoveryOverrides;

        private readonly object _slotsLock = new object();
        private readonly object _debounceLock = new object();
        private readonly List<WatcherSlot> _slots = new List<WatcherSlot>();
        private readonly Dictionary<string, DateTime> _debounceDueTimes =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private Timer _debounceTimer;
        private bool _started;
        private volatile bool _disposed;
        private int _refreshInProgress;

        public QqFolderWatcher(AppConfig config, Func<string, bool> enqueueMoveFunc)
            : this(config, enqueueMoveFunc, null, null, false, null, null, null)
        {
        }

        internal QqFolderWatcher(
            AppConfig config,
            Func<string, bool> enqueueMoveFunc,
            string documentsPathOverride,
            Func<DateTime> nowProvider)
            : this(config, enqueueMoveFunc, documentsPathOverride, nowProvider, false, null, null, null)
        {
        }

        internal QqFolderWatcher(
            AppConfig config,
            Func<string, bool> enqueueMoveFunc,
            string documentsPathOverride,
            Func<DateTime> nowProvider,
            bool useExplicitDiscoveryOverrides,
            string weChatIniPathOverride,
            string qqUserDataIniPathOverride,
            IEnumerable<string> fixedDriveRootsOverride)
        {
            _config = config ?? new AppConfig();
            _enqueueMoveFunc = enqueueMoveFunc ?? (_ => false);
            _documentsPathOverride = documentsPathOverride;
            _nowProvider = nowProvider ?? (() => DateTime.Now);
            _useExplicitDiscoveryOverrides = useExplicitDiscoveryOverrides;
            _weChatIniPathOverride = weChatIniPathOverride;
            _qqUserDataIniPathOverride = qqUserDataIniPathOverride;
            _fixedDriveRootsOverride = fixedDriveRootsOverride;
        }

        internal List<WatchTarget> GetActiveWatchTargetsSnapshot(bool includeDisconnected = false)
        {
            var snapshot = new List<WatchTarget>();
            lock (_slotsLock)
            {
                for (int i = 0; i < _slots.Count; i++)
                {
                    WatcherSlot slot = _slots[i];
                    if (slot != null && (includeDisconnected || slot.Watcher != null) && slot.Target != null)
                    {
                        snapshot.Add(new WatchTarget
                        {
                            Path = slot.Target.Path,
                            IncludeSubdirectories = slot.Target.IncludeSubdirectories,
                            Source = slot.Target.Source
                        });
                    }
                }
            }

            return snapshot;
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

        internal int PendingDebounceCount
        {
            get
            {
                lock (_debounceLock)
                {
                    return _debounceDueTimes.Count;
                }
            }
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
                List<WatchTarget> targets = ResolveConfiguredWatchTargets();
                for (int i = 0; i < targets.Count; i++)
                {
                    var slot = new WatcherSlot { Target = targets[i] };
                    _slots.Add(slot);
                    TryCreateWatcherForSlotLocked(slot);
                }

                _debounceTimer = new Timer(
                    OnDebounceTimerTick,
                    null,
                    DebounceScanIntervalMs,
                    DebounceScanIntervalMs);

                AgentLog.Info("QqFolderWatcher 启动完成，监听目录数: " + targets.Count);
            }
        }

        // 由后台周期任务调用，发现新登录账号并修复此前创建失败的监听。
        // 路径探测与补扫不占用监听槽锁，同一时刻只执行一次刷新。
        public void RefreshTargets()
        {
            if (_disposed || Interlocked.Exchange(ref _refreshInProgress, 1) != 0)
            {
                return;
            }

            try
            {
                lock (_slotsLock)
                {
                    if (_disposed || !_started)
                    {
                        return;
                    }
                }

                List<WatchTarget> targets = ResolveConfiguredWatchTargets();
                var catchupTargets = new List<WatchTarget>();
                lock (_slotsLock)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    var slotsByPath = new Dictionary<string, WatcherSlot>(StringComparer.OrdinalIgnoreCase);
                    foreach (WatcherSlot slot in _slots)
                    {
                        slotsByPath[slot.Target.Path] = slot;
                        if (slot.Watcher != null && !Directory.Exists(slot.Target.Path))
                        {
                            DisposeSlotWatcherOnly(slot);
                        }
                    }

                    foreach (WatchTarget target in targets)
                    {
                        if (!slotsByPath.TryGetValue(target.Path, out WatcherSlot slot))
                        {
                            slot = new WatcherSlot { Target = target };
                            _slots.Add(slot);
                            slotsByPath.Add(target.Path, slot);
                        }
                        else if (target.IncludeSubdirectories && !slot.Target.IncludeSubdirectories)
                        {
                            slot.Target.IncludeSubdirectories = true;
                            DisposeSlotWatcherOnly(slot);
                        }

                        // Error 回调已安排的重连会自行补扫，避免与其同时重建监听。
                        if (slot.Watcher != null || slot.ReconnectPending)
                        {
                            continue;
                        }

                        TryCreateWatcherForSlotLocked(slot);
                        if (slot.Watcher != null)
                        {
                            catchupTargets.Add(slot.Target);
                        }
                    }
                }

                foreach (WatchTarget target in catchupTargets)
                {
                    if (_disposed)
                    {
                        break;
                    }

                    AgentLog.Info("QQ/微信新建或恢复监听，开始轻量补扫: " + target.Path);
                    RunLightweightCatchupScan(target);
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("QQ/微信监听目录刷新异常", ex);
            }
            finally
            {
                Interlocked.Exchange(ref _refreshInProgress, 0);
            }
        }

        private List<WatchTarget> ResolveConfiguredWatchTargets()
        {
            string documentsPath = _documentsPathOverride ?? SafeGetMyDocumentsPath();
            return _useExplicitDiscoveryOverrides
                ? ResolveWatchTargets(_config, documentsPath, _weChatIniPathOverride, _qqUserDataIniPathOverride, _fixedDriveRootsOverride)
                : ResolveWatchTargets(_config, documentsPath);
        }

        internal static List<WatchTarget> ResolveWatchTargets(AppConfig config, string documentsPath)
        {
            return ResolveWatchTargetsCore(config, documentsPath, false, null, null, null);
        }

        internal static List<WatchTarget> ResolveWatchTargets(
            AppConfig config,
            string documentsPath,
            string weChatIniPath,
            string qqUserDataIniPath,
            IEnumerable<string> fixedDriveRoots)
        {
            return ResolveWatchTargetsCore(config, documentsPath, true, weChatIniPath, qqUserDataIniPath, fixedDriveRoots);
        }

        private static List<WatchTarget> ResolveWatchTargetsCore(
            AppConfig config,
            string documentsPath,
            bool useExplicitOverrides,
            string weChatIniPath,
            string qqUserDataIniPath,
            IEnumerable<string> fixedDriveRoots)
        {
            var targets = new List<WatchTarget>();
            var indexByPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            if (config == null || config.WatchPaths == null)
            {
                return targets;
            }

            for (int i = 0; i < config.WatchPaths.Count; i++)
            {
                WatchPathEntry entry = config.WatchPaths[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.Path))
                {
                    continue;
                }

                string trimmed = entry.Path.Trim();
                if (string.Equals(trimmed, "auto", StringComparison.OrdinalIgnoreCase))
                {
                    List<string> discoveredQq = useExplicitOverrides
                        ? QqPathDiscovery.DiscoverQqWatchPaths(documentsPath, null, qqUserDataIniPath, fixedDriveRoots)
                        : QqPathDiscovery.DiscoverQqWatchPaths(documentsPath, null);
                    for (int j = 0; j < discoveredQq.Count; j++)
                    {
                        // QQ Recv / FileRecv 均开启子目录监听以覆盖按月子目录
                        AddTargetIfExists(targets, indexByPath, discoveredQq[j], true, "QQ");
                    }

                    List<string> discoveredWeChat = useExplicitOverrides
                        ? WeChatPathDiscovery.DiscoverWeChatWatchPaths(documentsPath, weChatIniPath, null)
                        : WeChatPathDiscovery.DiscoverWeChatWatchPaths(documentsPath, null);
                    for (int j = 0; j < discoveredWeChat.Count; j++)
                    {
                        AddTargetIfExists(targets, indexByPath, discoveredWeChat[j], true, "微信");
                    }
                }
                else
                {
                    bool includeSubdirs = entry.IncludeSubdirectories || IsQqRecvPath(trimmed);
                    AddTargetIfExists(targets, indexByPath, trimmed, includeSubdirs, "自定义");
                }
            }

            return targets;
        }

        private static bool IsQqRecvPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            string[] segments = path.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < segments.Length; i++)
            {
                if (string.Equals(segments[i], "nt_qq", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(segments[i], "FileRecv", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(segments[i], "Recv", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static void AddTargetIfExists(
            List<WatchTarget> targets,
            Dictionary<string, int> indexByPath,
            string rawPath,
            bool includeSubdirectories,
            string source)
        {
            try
            {
                string fullPath = Path.GetFullPath(rawPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.IsNullOrWhiteSpace(fullPath) || !Directory.Exists(fullPath))
                {
                    return;
                }

                int existingIndex;
                if (indexByPath.TryGetValue(fullPath, out existingIndex))
                {
                    if (includeSubdirectories)
                    {
                        targets[existingIndex].IncludeSubdirectories = true;
                    }

                    if (string.IsNullOrWhiteSpace(targets[existingIndex].Source) && !string.IsNullOrWhiteSpace(source))
                    {
                        targets[existingIndex].Source = source;
                    }

                    return;
                }

                indexByPath[fullPath] = targets.Count;
                targets.Add(new WatchTarget
                {
                    Path = fullPath,
                    IncludeSubdirectories = includeSubdirectories,
                    Source = source
                });
            }
            catch
            {
                // 非法或无权限目录忽略
            }
        }

        internal bool RecordCandidateForDebounce(string fullPath, DateTime now)
        {
            return RecordCandidateForDebounce(fullPath, null, now);
        }

        internal bool RecordCandidateForDebounce(string fullPath, string oldFullPath, DateTime now)
        {
            if (_disposed || string.IsNullOrWhiteSpace(fullPath))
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

            try
            {
                if (Directory.Exists(normalizedNew))
                {
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(_config.LibraryRoot)
                    && SweepPathHelper.IsPathEqualOrSubtree(normalizedNew, _config.LibraryRoot))
                {
                    return false;
                }
            }
            catch
            {
                // 忽略目录判定异常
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
                        // 忽略旧路径清理异常
                    }
                }

                if (!FileFilterHelper.IsCandidateFileName(normalizedNew, _config))
                {
                    return false;
                }

                // 改名连环事件或重复写入会覆盖更新到期时间，实现防抖重置
                _debounceDueTimes[normalizedNew] = dueTime;
                return true;
            }
        }

        internal int FlushExpiredDebounceEntries(DateTime now)
        {
            if (_disposed)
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
                if (_disposed)
                {
                    break;
                }

                try
                {
                    if (_enqueueMoveFunc(expired[i]))
                    {
                        enqueued++;
                    }
                }
                catch (Exception ex)
                {
                    AgentLog.Error("QqFolderWatcher 防抖到期入队失败 (" + expired[i] + ")", ex);
                }
            }

            return enqueued;
        }

        private void OnDebounceTimerTick(object state)
        {
            try
            {
                FlushExpiredDebounceEntries(_nowProvider());
            }
            catch (Exception ex)
            {
                AgentLog.Error("QqFolderWatcher 防抖扫描异常", ex);
            }
        }

        private void TryCreateWatcherForSlotLocked(WatcherSlot slot)
        {
            if (_disposed || slot == null || slot.Target == null)
            {
                return;
            }

            DisposeSlotWatcherOnly(slot);

            try
            {
                if (!Directory.Exists(slot.Target.Path))
                {
                    AgentLog.Warn("QQ 监听目录暂不存在，跳过创建 Watcher: " + slot.Target.Path);
                    return;
                }

                var watcher = new FileSystemWatcher(slot.Target.Path)
                {
                    IncludeSubdirectories = slot.Target.IncludeSubdirectories,
                    InternalBufferSize = WatcherBufferSize,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime
                };

                watcher.Created += (sender, e) => OnFileCreated(e);
                watcher.Renamed += (sender, e) => OnFileRenamed(e);
                slot.Watcher = watcher;
                watcher.Error += (sender, e) => OnWatcherError(slot, watcher, e);
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex)
            {
                DisposeSlotWatcherOnly(slot);
                AgentLog.Error("创建 QQ FileSystemWatcher 失败 (" + slot.Target.Path + ")", ex);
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
                AgentLog.Error("处理 QQ Created 事件异常", ex);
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
                AgentLog.Error("处理 QQ Renamed 事件异常", ex);
            }
        }

        private void OnWatcherError(WatcherSlot slot, FileSystemWatcher watcher, ErrorEventArgs e)
        {
            try
            {
                Exception err = e != null ? e.GetException() : null;
                string path = slot != null && slot.Target != null ? slot.Target.Path : string.Empty;
                AgentLog.Error("QQ FileSystemWatcher 发生异常，10秒后重建并补扫 (" + path + ")", err);

                lock (_slotsLock)
                {
                    if (_disposed || slot == null || !ReferenceEquals(slot.Watcher, watcher))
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
                AgentLog.Error("处理 Watcher.Error 回调异常", ex);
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
                bool restored = false;
                lock (_slotsLock)
                {
                    if (_disposed)
                    {
                        slot.ReconnectPending = false;
                        return;
                    }

                    slot.ReconnectPending = false;
                    DisposeTimerQuietly(slot.ReconnectTimer);
                    slot.ReconnectTimer = null;

                    TryCreateWatcherForSlotLocked(slot);
                    restored = slot.Watcher != null;
                    if (slot.Watcher == null && Directory.Exists(slot.Target.Path))
                    {
                        slot.ReconnectPending = true;
                        slot.ReconnectTimer = new Timer(OnReconnectTimerTick, slot, ReconnectDelayMs, Timeout.Infinite);
                    }
                }

                if (restored && !_disposed)
                {
                    AgentLog.Info("QQ FileSystemWatcher 重建成功，开始轻量补扫: " + slot.Target.Path);
                    RunLightweightCatchupScan(slot.Target);
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("QQ Watcher 重建流程异常", ex);
            }
        }

        internal int RunLightweightCatchupScan(WatchTarget target)
        {
            if (_disposed || target == null || string.IsNullOrWhiteSpace(target.Path))
            {
                return 0;
            }

            int enqueued = 0;
            DateTime cutoff = _nowProvider().AddHours(-CatchupWindowHours);

            enqueued += ScanSingleDirectoryTopLevel(target.Path, cutoff);

            // 仅在配置开启 IncludeSubdirectories 时补扫一级子目录（如 QQNT 按月目录 Recv\yyyy-MM\），禁止全盘/深层递归
            if (target.IncludeSubdirectories)
            {
                try
                {
                    if (Directory.Exists(target.Path))
                    {
                        foreach (string subDir in Directory.EnumerateDirectories(target.Path, "*", SearchOption.TopDirectoryOnly))
                        {
                            if (_disposed)
                            {
                                break;
                            }

                            enqueued += ScanSingleDirectoryTopLevel(subDir, cutoff);
                        }
                    }
                }
                catch (Exception ex)
                {
                    AgentLog.Warn("QQ 补扫枚举一级子目录失败 (" + target.Path + "): " + ex.Message);
                }
            }

            return enqueued;
        }

        private int ScanSingleDirectoryTopLevel(string dirPath, DateTime cutoff)
        {
            int count = 0;
            try
            {
                if (!Directory.Exists(dirPath))
                {
                    return 0;
                }

                foreach (string filePath in Directory.EnumerateFiles(dirPath, "*", SearchOption.TopDirectoryOnly))
                {
                    if (_disposed)
                    {
                        break;
                    }

                    if (!FileFilterHelper.IsCandidateFileName(filePath, _config))
                    {
                        continue;
                    }

                    try
                    {
                        var info = new FileInfo(filePath);
                        if (info.Exists && info.LastWriteTime >= cutoff)
                        {
                            if (_enqueueMoveFunc(filePath))
                            {
                                count++;
                            }
                        }
                    }
                    catch
                    {
                        // 单个文件异常跳过，不影响其余补扫
                    }
                }
            }
            catch (Exception ex)
            {
                AgentLog.Warn("QQ 轻量补扫目录失败 (" + dirPath + "): " + ex.Message);
            }

            return count;
        }

        private static string SafeGetMyDocumentsPath()
        {
            try
            {
                return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            }
            catch
            {
                return string.Empty;
            }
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
                // 销毁旧 Watcher 失败静默忽略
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
                // 定时器释放异常忽略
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

            lock (_debounceLock)
            {
                _debounceDueTimes.Clear();
            }
        }
    }
}
