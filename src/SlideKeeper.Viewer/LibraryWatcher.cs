// 课件库目录监听器：使用 FileSystemWatcher 监听库内文件变更并防抖合并（约 1 秒），自动忽略 _Config/临时文件/自身触发路径，支持 Error 重连补刷
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    internal sealed class LibraryWatcher : IDisposable
    {
        public const int DefaultDebounceMs = 1000;
        public const int MaxCoalesceDelayMs = 3000;
        public const int SelfSuppressionWindowMs = 2500;
        private const int WatcherBufferSize = 32768;
        private const int ReconnectDelayMs = 5000;

        private readonly object _sync = new object();
        private readonly Dictionary<string, DateTime> _selfSuppressedUntilUtc =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private string _libraryRoot = string.Empty;
        private AppConfig _appConfig = new AppConfig();
        private FileSystemWatcher _watcher;
        private Timer _debounceTimer;
        private Timer _reconnectTimer;
        private DateTime _firstPendingEventUtc;
        private DateTime _lastPendingEventUtc;
        private bool _hasPendingChange;
        private bool _disposed;

        public event EventHandler ChangesDetected;

        public void ConfigureAndStart(string libraryRoot, AppConfig appConfig)
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                string nextRoot = string.IsNullOrWhiteSpace(libraryRoot) ? string.Empty : libraryRoot.Trim();
                _appConfig = appConfig ?? new AppConfig();

                if (string.Equals(_libraryRoot, nextRoot, StringComparison.OrdinalIgnoreCase) && _watcher != null)
                {
                    return;
                }

                _libraryRoot = nextRoot;
                _hasPendingChange = false;
                DisposeWatcherOnlyLocked();
                DisposeTimerQuietly(ref _debounceTimer);
                DisposeTimerQuietly(ref _reconnectTimer);

                if (string.IsNullOrEmpty(_libraryRoot))
                {
                    return;
                }

                TryCreateWatcherLocked();
            }
        }

        public void MarkSelfPaths(params string[] paths)
        {
            if (paths == null || paths.Length == 0)
            {
                return;
            }

            DateTime expiryUtc = DateTime.UtcNow.AddMilliseconds(SelfSuppressionWindowMs);
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                PruneExpiredSelfSuppressionsLocked(DateTime.UtcNow);
                for (int i = 0; i < paths.Length; i++)
                {
                    string normalized = NormalizePathSafe(paths[i]);
                    if (!string.IsNullOrEmpty(normalized))
                    {
                        _selfSuppressedUntilUtc[normalized] = expiryUtc;
                    }
                }
            }
        }

        internal static bool ShouldIgnorePath(string libraryRoot, string candidatePath, AppConfig appConfig)
        {
            if (string.IsNullOrWhiteSpace(candidatePath))
            {
                return true;
            }

            string normalizedPath = NormalizePathSafe(candidatePath);
            if (string.IsNullOrEmpty(normalizedPath))
            {
                return true;
            }

            string normalizedRoot = NormalizePathSafe(libraryRoot);
            if (!string.IsNullOrEmpty(normalizedRoot))
            {
                string configDir = NormalizePathSafe(Path.Combine(normalizedRoot, LibraryIndexManager.ConfigFolderName));
                if (!string.IsNullOrEmpty(configDir) && IsSameOrUnderDirectory(normalizedPath, configDir))
                {
                    return true;
                }
            }

            string fileName = Path.GetFileName(normalizedPath);
            if (string.IsNullOrEmpty(fileName))
            {
                return true;
            }

            if (fileName.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (fileName.StartsWith("~$", StringComparison.OrdinalIgnoreCase)
                || fileName.StartsWith(".", StringComparison.OrdinalIgnoreCase)
                || fileName.StartsWith("~", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string ext = Path.GetExtension(fileName);
            if (!string.IsNullOrEmpty(ext))
            {
                return !LibraryIndexManager.IsWhitelistedSlideFile(fileName, appConfig ?? new AppConfig());
            }

            return false;
        }

        internal bool RecordIncomingEvent(string candidatePath, string oldPath, DateTime utcNow)
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return false;
                }

                PruneExpiredSelfSuppressionsLocked(utcNow);

                bool newRelevant = !ShouldIgnorePath(_libraryRoot, candidatePath, _appConfig)
                    && !IsSelfSuppressedLocked(candidatePath, utcNow);
                bool oldRelevant = !string.IsNullOrWhiteSpace(oldPath)
                    && !ShouldIgnorePath(_libraryRoot, oldPath, _appConfig)
                    && !IsSelfSuppressedLocked(oldPath, utcNow);

                if (!newRelevant && !oldRelevant)
                {
                    return false;
                }

                if (!_hasPendingChange)
                {
                    _hasPendingChange = true;
                    _firstPendingEventUtc = utcNow;
                }

                _lastPendingEventUtc = utcNow;
                ScheduleDebounceCheckLocked(utcNow);
                return true;
            }
        }

        internal bool FlushIfDue(DateTime utcNow)
        {
            bool shouldNotify = false;
            lock (_sync)
            {
                if (_disposed || !_hasPendingChange)
                {
                    return false;
                }

                double idleMs = (utcNow - _lastPendingEventUtc).TotalMilliseconds;
                double totalMs = (utcNow - _firstPendingEventUtc).TotalMilliseconds;
                if (idleMs >= DefaultDebounceMs || totalMs >= MaxCoalesceDelayMs)
                {
                    _hasPendingChange = false;
                    shouldNotify = true;
                }
                else
                {
                    ScheduleDebounceCheckLocked(utcNow);
                }
            }

            if (shouldNotify)
            {
                RaiseChangesDetected();
            }

            return shouldNotify;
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
                _hasPendingChange = false;
                _selfSuppressedUntilUtc.Clear();
                DisposeTimerQuietly(ref _debounceTimer);
                DisposeTimerQuietly(ref _reconnectTimer);
                DisposeWatcherOnlyLocked();
            }
        }

        private void ScheduleDebounceCheckLocked(DateTime utcNow)
        {
            if (_disposed)
            {
                return;
            }

            int remainingIdle = Math.Max(50, DefaultDebounceMs - (int)Math.Max(0, (utcNow - _lastPendingEventUtc).TotalMilliseconds));
            int remainingMax = Math.Max(50, MaxCoalesceDelayMs - (int)Math.Max(0, (utcNow - _firstPendingEventUtc).TotalMilliseconds));
            int dueMs = Math.Min(remainingIdle, remainingMax);

            if (_debounceTimer == null)
            {
                _debounceTimer = new Timer(OnDebounceTimerTick, null, dueMs, Timeout.Infinite);
            }
            else
            {
                _debounceTimer.Change(dueMs, Timeout.Infinite);
            }
        }

        private void OnDebounceTimerTick(object state)
        {
            FlushIfDue(DateTime.UtcNow);
        }

        private void TryCreateWatcherLocked()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(_libraryRoot) || !Directory.Exists(_libraryRoot))
                {
                    return;
                }

                var watcher = new FileSystemWatcher(_libraryRoot)
                {
                    IncludeSubdirectories = true,
                    InternalBufferSize = WatcherBufferSize,
                    NotifyFilter = NotifyFilters.FileName
                        | NotifyFilters.DirectoryName
                        | NotifyFilters.LastWrite
                        | NotifyFilters.Size
                };

                watcher.Created += OnWatcherEvent;
                watcher.Changed += OnWatcherEvent;
                watcher.Deleted += OnWatcherEvent;
                watcher.Renamed += OnWatcherRenamed;
                watcher.Error += OnWatcherError;
                watcher.EnableRaisingEvents = true;

                _watcher = watcher;
            }
            catch
            {
                DisposeWatcherOnlyLocked();
            }
        }

        private void OnWatcherEvent(object sender, FileSystemEventArgs e)
        {
            if (e != null)
            {
                RecordIncomingEvent(e.FullPath, null, DateTime.UtcNow);
            }
        }

        private void OnWatcherRenamed(object sender, RenamedEventArgs e)
        {
            if (e != null)
            {
                RecordIncomingEvent(e.FullPath, e.OldFullPath, DateTime.UtcNow);
            }
        }

        private void OnWatcherError(object sender, ErrorEventArgs e)
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                DisposeWatcherOnlyLocked();
                if (_reconnectTimer == null)
                {
                    _reconnectTimer = new Timer(OnReconnectTimerTick, null, ReconnectDelayMs, Timeout.Infinite);
                }
                else
                {
                    _reconnectTimer.Change(ReconnectDelayMs, Timeout.Infinite);
                }
            }
        }

        private void OnReconnectTimerTick(object state)
        {
            bool recreated = false;
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                TryCreateWatcherLocked();
                recreated = _watcher != null;
                if (!recreated && !string.IsNullOrWhiteSpace(_libraryRoot) && Directory.Exists(_libraryRoot))
                {
                    _reconnectTimer?.Change(ReconnectDelayMs, Timeout.Infinite);
                }
            }

            if (recreated)
            {
                RaiseChangesDetected();
            }
        }

        private void RaiseChangesDetected()
        {
            EventHandler handler = ChangesDetected;
            if (handler != null)
            {
                try
                {
                    handler(this, EventArgs.Empty);
                }
                catch
                {
                    // 外部刷新回调异常不抛出到后台线程
                }
            }
        }

        private bool IsSelfSuppressedLocked(string candidatePath, DateTime utcNow)
        {
            string normalized = NormalizePathSafe(candidatePath);
            if (string.IsNullOrEmpty(normalized))
            {
                return false;
            }

            DateTime expiry;
            return _selfSuppressedUntilUtc.TryGetValue(normalized, out expiry) && expiry > utcNow;
        }

        private void PruneExpiredSelfSuppressionsLocked(DateTime utcNow)
        {
            if (_selfSuppressedUntilUtc.Count == 0)
            {
                return;
            }

            List<string> expired = null;
            foreach (KeyValuePair<string, DateTime> kvp in _selfSuppressedUntilUtc)
            {
                if (kvp.Value <= utcNow)
                {
                    if (expired == null)
                    {
                        expired = new List<string>();
                    }

                    expired.Add(kvp.Key);
                }
            }

            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++)
                {
                    _selfSuppressedUntilUtc.Remove(expired[i]);
                }
            }
        }

        private void DisposeWatcherOnlyLocked()
        {
            if (_watcher == null)
            {
                return;
            }

            try
            {
                _watcher.EnableRaisingEvents = false;
                _watcher.Created -= OnWatcherEvent;
                _watcher.Changed -= OnWatcherEvent;
                _watcher.Deleted -= OnWatcherEvent;
                _watcher.Renamed -= OnWatcherRenamed;
                _watcher.Error -= OnWatcherError;
                _watcher.Dispose();
            }
            catch
            {
                // 销毁监听句柄异常忽略
            }
            finally
            {
                _watcher = null;
            }
        }

        private static void DisposeTimerQuietly(ref Timer timer)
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
            finally
            {
                timer = null;
            }
        }

        private static string NormalizePathSafe(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return string.Empty;
            }

            try
            {
                return Path.GetFullPath(rawPath.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static bool IsSameOrUnderDirectory(string candidatePath, string dirPath)
        {
            if (string.Equals(candidatePath, dirPath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string prefix1 = dirPath + Path.DirectorySeparatorChar;
            string prefix2 = dirPath + Path.AltDirectorySeparatorChar;
            return candidatePath.StartsWith(prefix1, StringComparison.OrdinalIgnoreCase)
                || candidatePath.StartsWith(prefix2, StringComparison.OrdinalIgnoreCase);
        }
    }
}
