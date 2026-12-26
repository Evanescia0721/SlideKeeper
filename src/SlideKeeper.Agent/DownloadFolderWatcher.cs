// 监听系统下载目录的新课件，短时防抖并交由串行归档队列处理。
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent
{
    internal sealed class DownloadFolderWatcher : IDisposable
    {
        private const int TickIntervalMs = 250;
        private const int DebounceMs = 750;
        private const int CatchupIntervalMs = 180000;
        private const int MaxPending = 20000;
        private const int MaxCatchupVisited = 20000;
        private const uint KnownFolderDontVerify = 0x4000;

        private static readonly Guid DownloadsFolderId = new Guid("374DE290-123F-4565-9164-39C4925E467B");
        private static readonly Lazy<List<string>> KnownDownloadRoots = new Lazy<List<string>>(
            () => new List<string>(DiscoverDownloadRoots()).FindAll(root => IsSafeDownloadRoot(root, null)));
        private static readonly string[] PartialSuffixes =
        {
            ".crdownload", ".part", ".partial", ".download", ".tmp", ".temp",
            ".opdownload", ".filepart", ".!ut", ".aria2"
        };

        private sealed class WatchSlot
        {
            public string Root;
            public DateTime ScannedThroughUtc;
            public FileSystemWatcher Watcher;
            public volatile bool NeedsReconnect;
        }

        private sealed class PendingCandidate
        {
            public WatchSlot Slot;
            public string Path;
            public DateTime DueUtc;
            public DateTime RetryUntilUtc;
            public bool Urgent;
        }

        private readonly AppConfig _config;
        private readonly Func<string, bool> _enqueueUrgent;
        private readonly Func<string, bool> _enqueueCatchup;
        private readonly Func<bool> _isPaused;
        private readonly IEnumerable<string> _rootsOverride;
        private readonly object _workLock = new object();
        private readonly object _pendingLock = new object();
        private readonly List<WatchSlot> _slots = new List<WatchSlot>();
        private readonly Dictionary<string, PendingCandidate> _pending =
            new Dictionary<string, PendingCandidate>(StringComparer.OrdinalIgnoreCase);

        private Timer _timer;
        private bool _started;
        private volatile bool _disposed;
        private int _catchupRequested;
        private DateTime _nextCatchupUtc;
        private DateTime _nextPendingUtc = DateTime.MaxValue;

        public DownloadFolderWatcher(
            AppConfig config,
            Func<string, bool> enqueueUrgent,
            Func<bool> isPaused,
            IEnumerable<string> rootsOverride = null,
            Func<string, bool> enqueueCatchup = null)
        {
            _config = config ?? new AppConfig();
            _enqueueUrgent = enqueueUrgent ?? (_ => false);
            _enqueueCatchup = enqueueCatchup ?? _enqueueUrgent;
            _isPaused = isPaused ?? (() => SerialMoveQueue.Instance.Paused);
            _rootsOverride = rootsOverride;
        }

        public void Start()
        {
            lock (_workLock)
            {
                if (_disposed || _started)
                {
                    return;
                }

                _started = true;
                DateTime now = DateTime.UtcNow;
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string rawRoot in _rootsOverride ?? DiscoverDownloadRoots())
                {
                    if (!IsSafeDownloadRoot(rawRoot, _config))
                    {
                        continue;
                    }

                    string root = AutoArchiveExclusionHelper.NormalizeDirectoryPath(rawRoot);
                    if (!seen.Add(root))
                    {
                        continue;
                    }

                    var slot = new WatchSlot { Root = root, ScannedThroughUtc = now };
                    _slots.Add(slot);
                    TryMount(slot);
                }

                _nextCatchupUtc = now;
                _timer = new Timer(OnTick, null, TickIntervalMs, TickIntervalMs);
            }
        }

        public void RequestCatchup()
        {
            Interlocked.Exchange(ref _catchupRequested, 1);
        }

        public void Dispose()
        {
            _disposed = true;
            lock (_workLock)
            {
                if (_timer != null)
                {
                    _timer.Dispose();
                    _timer = null;
                }

                foreach (WatchSlot slot in _slots)
                {
                    Unmount(slot);
                }

                _slots.Clear();
                lock (_pendingLock)
                {
                    _pending.Clear();
                }
            }
        }

        internal static IEnumerable<string> DiscoverDownloadRoots()
        {
            var roots = new List<string>();
            string knownRoot = TryGetKnownDownloadsPath();
            if (!string.IsNullOrWhiteSpace(knownRoot))
            {
                roots.Add(knownRoot);
            }

            string defaultRoot = UserFolderSweeper.BuildDownloadsPath(
                GetSpecialFolder(Environment.SpecialFolder.UserProfile));
            if (!string.IsNullOrWhiteSpace(defaultRoot))
            {
                roots.Add(defaultRoot);
            }

            return AutoArchiveExclusionHelper.NormalizeExclusionList(roots);
        }

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern int SHGetKnownFolderPath(
            [In] ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

        private static string TryGetKnownDownloadsPath()
        {
            IntPtr path = IntPtr.Zero;
            try
            {
                Guid id = DownloadsFolderId;
                int result = SHGetKnownFolderPath(ref id, KnownFolderDontVerify, IntPtr.Zero, out path);
                return result == 0 && path != IntPtr.Zero ? Marshal.PtrToStringUni(path) : null;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (path != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(path);
                }
            }
        }

        internal static bool IsSafeDownloadRoot(string root, AppConfig config)
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                return false;
            }

            try
            {
                if (!Path.IsPathRooted(root))
                {
                    return false;
                }

                string normalized = AutoArchiveExclusionHelper.NormalizeDirectoryPath(root);
                string volumeRoot = AutoArchiveExclusionHelper.NormalizeDirectoryPath(Path.GetPathRoot(normalized));
                if (string.IsNullOrEmpty(normalized) || string.Equals(normalized, volumeRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                // 拒绝指向桌面、整个用户目录、整个文档目录等宽泛位置的重定向。
                var broadFolders = new[]
                {
                    GetSpecialFolder(Environment.SpecialFolder.UserProfile),
                    GetSpecialFolder(Environment.SpecialFolder.MyDocuments),
                    GetSpecialFolder(Environment.SpecialFolder.DesktopDirectory),
                    GetSpecialFolder(Environment.SpecialFolder.CommonDesktopDirectory)
                };

                foreach (string folder in broadFolders)
                {
                    if (!string.IsNullOrWhiteSpace(folder)
                        && AutoArchiveExclusionHelper.IsPathEqualOrSubtree(folder, normalized))
                    {
                        return false;
                    }
                }

                var exclusions = GetExcludedDirectories(config);
                if (AutoArchiveExclusionHelper.IsExcludedDirectory(normalized, exclusions)
                    || AutoArchiveExclusionHelper.HasBlacklistedDirectorySegment(normalized))
                {
                    return false;
                }

                // 检查至盘符根，避免下载目录自身或上级 junction 将归档源引向他处。
                string current = normalized;
                bool isRoot = true;
                while (!string.IsNullOrEmpty(current)
                    && !string.Equals(current, volumeRoot, StringComparison.OrdinalIgnoreCase))
                {
                    if (Directory.Exists(current))
                    {
                        FileAttributes attrs = File.GetAttributes(current);
                        if ((attrs & FileAttributes.ReparsePoint) != 0
                            || (isRoot && !AutoArchiveExclusionHelper.ShouldEnterDirectoryAttributes(attrs)))
                        {
                            return false;
                        }
                    }

                    current = Path.GetDirectoryName(current);
                    isRoot = false;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static List<string> GetExcludedDirectories(AppConfig config)
        {
            return AutoArchiveExclusionHelper.NormalizeExclusionList(new[]
            {
                config != null ? config.LibraryRoot : null,
                AppDomain.CurrentDomain.BaseDirectory,
                GetSpecialFolder(Environment.SpecialFolder.DesktopDirectory),
                GetSpecialFolder(Environment.SpecialFolder.CommonDesktopDirectory)
            });
        }

        private static string GetSpecialFolder(Environment.SpecialFolder folder)
        {
            try
            {
                return Environment.GetFolderPath(folder);
            }
            catch
            {
                return null;
            }
        }

        // Firefox 等浏览器可能先创建最终文件名的空壳，再以同名 .part 写入。
        // Firefox 也可能在最终文件名与 .part 后缀之间插入随机字段。
        internal static bool HasPartialCompanion(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            foreach (string suffix in PartialSuffixes)
            {
                if (File.Exists(path + suffix))
                {
                    return true;
                }
            }

            return Directory.Exists(path + ".download");
        }

        internal static bool IsPartialDownload(string filePath)
        {
            return IsPartialDownload(filePath, false);
        }

        internal static bool IsPartialDownload(string filePath, bool knownDownloadPath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || HasPartialSuffix(filePath) || HasPartialCompanion(filePath))
            {
                return true;
            }

            // 普通归档源仅做固定后缀检测，下载目录再检查 Firefox 随机字段的 .part 文件。
            if (!knownDownloadPath && !KnownDownloadRoots.Value.Exists(
                root => AutoArchiveExclusionHelper.IsPathEqualOrSubtree(filePath, root)))
            {
                return false;
            }

            try
            {
                string fullPath = Path.GetFullPath(filePath);
                string folder = Path.GetDirectoryName(fullPath);
                string prefix = Path.GetFileName(fullPath) + ".";
                foreach (string entry in Directory.EnumerateFiles(folder, prefix + "*.part"))
                {
                    string name = Path.GetFileName(entry);
                    if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                        && name.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                return false;
            }
            catch
            {
                // 安全起见，无法确认同名下载临时文件时留给后续补扫。
                return true;
            }
        }

        private static bool HasPartialSuffix(string path)
        {
            foreach (string suffix in PartialSuffixes)
            {
                if (path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private void TryMount(WatchSlot slot)
        {
            if (_disposed || !IsSafeDownloadRoot(slot.Root, _config) || !Directory.Exists(slot.Root))
            {
                return;
            }

            FileSystemWatcher watcher = null;
            try
            {
                watcher = new FileSystemWatcher(slot.Root)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite | NotifyFilters.CreationTime,
                    InternalBufferSize = 32768
                };

                watcher.Created += (sender, args) => RecordEvent(slot, args.FullPath);
                watcher.Changed += (sender, args) => RecordEvent(slot, args.FullPath);
                watcher.Renamed += (sender, args) =>
                {
                    RecordEvent(slot, args.FullPath);
                    RecordCompletedCompanion(slot, args.OldFullPath);
                };
                watcher.Deleted += (sender, args) => RecordCompletedCompanion(slot, args.FullPath);
                watcher.Error += (sender, args) =>
                {
                    slot.NeedsReconnect = true;
                    AgentLog.Warn("下载目录监听中断，将在补扫时重新连接: " + slot.Root);
                };

                slot.NeedsReconnect = false;
                watcher.EnableRaisingEvents = true;
                slot.Watcher = watcher;
                AgentLog.Info("已监听下载目录: " + slot.Root);
            }
            catch (Exception ex)
            {
                if (watcher != null)
                {
                    watcher.Dispose();
                }

                AgentLog.Warn("下载目录监听注册失败 (" + slot.Root + "): " + ex.Message);
            }
        }

        private static void Unmount(WatchSlot slot)
        {
            if (slot.Watcher != null)
            {
                slot.Watcher.Dispose();
                slot.Watcher = null;
            }
        }

        private void RecordEvent(WatchSlot slot, string path)
        {
            if (_disposed || !FileFilterHelper.IsCandidateFileName(path, _config) || HasPartialSuffix(path))
            {
                return;
            }

            RecordCandidate(slot, path, true, DateTime.UtcNow);
        }

        private void RecordCompletedCompanion(WatchSlot slot, string path)
        {
            if (_disposed || !HasPartialSuffix(path))
            {
                return;
            }

            // 同名临时文件消失也可能表示下载完毕，提前唤醒最终文件名的候选。
            string original = path;
            for (int i = 0; i < 2; i++)
            {
                string extension = Path.GetExtension(original);
                if (string.IsNullOrEmpty(extension))
                {
                    return;
                }

                original = original.Substring(0, original.Length - extension.Length);
                if (FileFilterHelper.IsCandidateFileName(original, _config) && File.Exists(original))
                {
                    RecordCandidate(slot, original, true, DateTime.UtcNow);
                    return;
                }
            }
        }

        private void RecordCandidate(WatchSlot slot, string path, bool urgent, DateTime now)
        {
            lock (_pendingLock)
            {
                if (_disposed)
                {
                    return;
                }

                PendingCandidate existing;
                if (_pending.TryGetValue(path, out existing))
                {
                    if (urgent)
                    {
                        existing.DueUtc = now.AddMilliseconds(DebounceMs);
                        if (existing.DueUtc < _nextPendingUtc) _nextPendingUtc = existing.DueUtc;
                        existing.Urgent = true;
                        existing.RetryUntilUtc = now.AddHours(24);
                    }

                    return;
                }

                if (_pending.Count >= MaxPending)
                {
                    if (!urgent)
                    {
                        return;
                    }

                    string replaceable = null;
                    foreach (PendingCandidate candidate in _pending.Values)
                    {
                        if (!candidate.Urgent)
                        {
                            replaceable = candidate.Path;
                            break;
                        }
                    }

                    if (replaceable == null)
                    {
                        return;
                    }

                    _pending.Remove(replaceable);
                }

                DateTime due = now.AddMilliseconds(DebounceMs);
                if (due < _nextPendingUtc) _nextPendingUtc = due;
                _pending[path] = new PendingCandidate
                {
                    Slot = slot,
                    Path = path,
                    DueUtc = due,
                    RetryUntilUtc = now.AddHours(24),
                    Urgent = urgent
                };
            }
        }

        private void OnTick(object state)
        {
            if (_disposed || !Monitor.TryEnter(_workLock))
            {
                return;
            }

            try
            {
                if (_disposed || _isPaused())
                {
                    return;
                }

                DateTime now = DateTime.UtcNow;
                FlushDueCandidates(now);
                if (!_disposed && !_isPaused() &&
                    (Interlocked.Exchange(ref _catchupRequested, 0) != 0 || now >= _nextCatchupUtc))
                {
                    _nextCatchupUtc = now.AddMilliseconds(CatchupIntervalMs);
                    foreach (WatchSlot slot in _slots)
                    {
                        if (_disposed || _isPaused())
                        {
                            return;
                        }

                        if (slot.NeedsReconnect || !Directory.Exists(slot.Root) || !IsSafeDownloadRoot(slot.Root, _config))
                        {
                            Unmount(slot);
                        }

                        if (slot.Watcher == null)
                        {
                            TryMount(slot);
                        }

                        ScanTopLevel(slot, now);
                    }
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("下载目录补扫/入队失败", ex);
            }
            finally
            {
                Monitor.Exit(_workLock);
            }
        }

        private void ScanTopLevel(WatchSlot slot, DateTime now)
        {
            if (!IsSafeDownloadRoot(slot.Root, _config) || !Directory.Exists(slot.Root))
            {
                return;
            }

            try
            {
                int visited = 0;
                foreach (string path in Directory.EnumerateFiles(slot.Root, "*", SearchOption.TopDirectoryOnly))
                {
                    if (_disposed || _isPaused())
                    {
                        return;
                    }

                    if (visited > 0 && visited % 128 == 0)
                    {
                        FlushDueCandidates(DateTime.UtcNow);
                        Thread.Sleep(10);
                    }
                    if (++visited > MaxCatchupVisited)
                    {
                        break;
                    }

                    if (!FileFilterHelper.IsCandidateFileName(path, _config) || HasPartialSuffix(path))
                    {
                        continue;
                    }

                    try
                    {
                        var info = new FileInfo(path);
                        if (IsRecentDownload(info.CreationTimeUtc, info.LastWriteTimeUtc, slot.ScannedThroughUtc))
                        {
                            RecordCandidate(slot, path, false, now);
                        }
                    }
                    catch (IOException)
                    {
                        // 文件可能刚刚被归档或浏览器重命名。
                    }
                }

                slot.ScannedThroughUtc = now;
            }
            catch (Exception ex)
            {
                AgentLog.Warn("下载目录轻量补扫失败 (" + slot.Root + "): " + ex.Message);
            }
        }

        internal static bool IsRecentDownload(DateTime createdUtc, DateTime changedUtc, DateTime sinceUtc)
        {
            return createdUtc >= sinceUtc || changedUtc >= sinceUtc;
        }

        private void FlushDueCandidates(DateTime now)
        {
            List<PendingCandidate> due;
            lock (_pendingLock)
            {
                if (_pending.Count == 0 || now < _nextPendingUtc) return;
                _nextPendingUtc = DateTime.MaxValue;
                due = new List<PendingCandidate>();
                foreach (PendingCandidate candidate in _pending.Values)
                {
                    if (candidate.DueUtc <= now)
                    {
                        due.Add(candidate);
                    }
                    else if (candidate.DueUtc < _nextPendingUtc) _nextPendingUtc = candidate.DueUtc;
                }
                // 若本批中途暂停或超过上限，下一次仍可立即接着处理。
                if (due.Count > 0) _nextPendingUtc = now;
            }

            // 事件优先；补扫结果交给队列低优先级入口。
            due.Sort((left, right) => left.Urgent == right.Urgent
                ? left.DueUtc.CompareTo(right.DueUtc) : right.Urgent.CompareTo(left.Urgent));
            int processedCatchup = 0;
            foreach (PendingCandidate candidate in due)
            {
                if (!candidate.Urgent && ++processedCatchup > 25)
                {
                    return;
                }

                if (_disposed || _isPaused())
                {
                    return;
                }

                lock (_pendingLock)
                {
                    PendingCandidate current;
                    if (!_pending.TryGetValue(candidate.Path, out current) || current != candidate || current.DueUtc > now)
                    {
                        continue;
                    }

                    _pending.Remove(candidate.Path);
                }

                if (!IsAllowedFile(candidate))
                {
                    continue;
                }

                if (IsPartialDownload(candidate.Path, true))
                {
                    // 最终名称可能已出现，但同名临时文件仍在。延后再检查。
                    ScheduleRetry(candidate, now);
                    continue;
                }

                if (_disposed || _isPaused())
                {
                    // 暂停发生在校验过程中，保留本次事件供恢复处理。
                    RecordCandidate(candidate.Slot, candidate.Path, candidate.Urgent, now);
                    return;
                }

                try
                {
                    bool accepted = (candidate.Urgent ? _enqueueUrgent : _enqueueCatchup)(candidate.Path);
                    if (!accepted || !ChatSourceGuard.IsProtected(candidate.Path, _config))
                    {
                        // 已入队但长期占用的文件仍可能在队列重试期满后存在，继续低优先级补偿。
                        ScheduleRetry(candidate, now);
                    }
                }
                catch (Exception ex)
                {
                    AgentLog.Error("新下载文件入队失败 (" + candidate.Path + ")", ex);
                    ScheduleRetry(candidate, now);
                }
            }
        }

        private void ScheduleRetry(PendingCandidate candidate, DateTime now)
        {
            lock (_pendingLock)
            {
                if (!_disposed && now < candidate.RetryUntilUtc &&
                    !_pending.ContainsKey(candidate.Path) && _pending.Count < MaxPending)
                {
                    candidate.DueUtc = now.AddMinutes(1);
                    if (candidate.DueUtc < _nextPendingUtc) _nextPendingUtc = candidate.DueUtc;
                    candidate.Urgent = false;
                    _pending[candidate.Path] = candidate;
                }
            }
        }

        private bool IsAllowedFile(PendingCandidate candidate)
        {
            if (!FileFilterHelper.IsCandidateFileName(candidate.Path, _config)
                || !IsSafeDownloadRoot(candidate.Slot.Root, _config)
                || !AutoArchiveExclusionHelper.IsFilePathAllowedUnderAutoArchiveRoot(
                    candidate.Slot.Root, candidate.Path, UserFolderSweeper.MaxDepth, GetExcludedDirectories(_config)))
            {
                return false;
            }

            try
            {
                var info = new FileInfo(candidate.Path);
                long unused;
                return info.Exists
                    && AutoArchiveExclusionHelper.ShouldEnterDirectoryAttributes(info.Attributes)
                    && info.Length > 0
                    && FileFilterHelper.IsWithinSizeLimit(info.Length, _config.MaxFileSizeMB, out unused)
                    && !UndoExemptionManager.ShouldExemptAndPruneIfChanged(
                        _config.LibraryRoot, candidate.Path, info.Length, info.LastWriteTimeUtc);
            }
            catch
            {
                return false;
            }
        }
    }
}
