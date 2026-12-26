// 单工作线程(BelowNormal)串行搬运/复制队列，负责去重、稳定性与锁检查、分类与安全入库
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent
{
    public enum QueueOperation
    {
        Move = 0,
        Copy = 1
    }

    public sealed class SerialMoveQueue : IDisposable
    {
        private sealed class QueueItem
        {
            public string SourcePath { get; set; }
            public string NormalizedPath { get; set; }
            public volatile QueueOperation Operation;
            public int MaxFileSizeMbOverride { get; set; }
            public bool Urgent;
            public string Source;
            public int RetryCount;
            public DateTime RetryAt;
            public string RetryReason;
            public bool Interrupted;
            public long OriginalWriteTicks;
        }

        // 仅用于加速重复的复制检查，永远不能据此移动或清理任何文件。
        private sealed class VerifiedCopy
        {
            public string Destination;
            public long Size;
            public DateTime SourceWrite;
            public DateTime DestinationWrite;
            public DateTime CheckedAt;
            public DateTime SourceCreated;
            public DateTime DestinationCreated;
        }

        private static readonly Lazy<SerialMoveQueue> LazyInstance =
            new Lazy<SerialMoveQueue>(() => new SerialMoveQueue());

        public static SerialMoveQueue Instance
        {
            get { return LazyInstance.Value; }
        }

        private readonly object _sync = new object();
        private readonly LinkedList<QueueItem> _queue = new LinkedList<QueueItem>();
        private readonly Queue<QueueItem> _urgent = new Queue<QueueItem>();
        private readonly Dictionary<string, QueueItem> _active = new Dictionary<string, QueueItem>(StringComparer.OrdinalIgnoreCase);
        private readonly SortedSet<QueueItem> _waiting = new SortedSet<QueueItem>(
            Comparer<QueueItem>.Create((a, b) => a.RetryAt != b.RetryAt
                ? a.RetryAt.CompareTo(b.RetryAt)
                : StringComparer.OrdinalIgnoreCase.Compare(a.NormalizedPath, b.NormalizedPath)));
        private readonly Dictionary<string, VerifiedCopy> _copies = new Dictionary<string, VerifiedCopy>(StringComparer.OrdinalIgnoreCase);
        private static readonly int[] RetrySeconds = { 15, 30, 60, 180 };
        internal Func<int, TimeSpan> RetryDelayForTest { get; set; }
        internal int WaitingCount { get { lock (_sync) return _waiting.Count; } }
        private int ReadyCount => _queue.Count + _urgent.Count;

        private void PublishLocked()
        {
            CollectionStatus.Update(_paused, ReadyCount + (_isProcessing ? 1 : 0), _waiting.Count);
        }

        private readonly Func<string, bool> _waitStableFunc;
        private readonly Func<string, bool> _isFileLockedFunc;
        private readonly Func<DateTime> _nowProvider;
        private readonly Func<string, string, QueueOperation, bool> _customTransferHandler;

        internal Action<string> BeforeDedupeRecycleHookForTest { get; set; }
        internal Func<string, string, string, string, SourceFileSnapshot, DateTime, Action<string>, DedupeRecycleResult> DedupeRecycleHandlerForTest { get; set; }

        private AppConfig _config;
        private ClassifierEngine _classifier;
        private Thread _workerThread;
        private bool _started;
        private bool _stopping;
        private bool _paused;
        private bool _isProcessing;

        public event Action<string> CopySkippedLocked;

        private SerialMoveQueue()
            : this(null, null, null, null)
        {
        }

        internal SerialMoveQueue(
            Func<string, bool> waitStableFunc,
            Func<string, bool> isFileLockedFunc,
            Func<DateTime> nowProvider,
            Func<string, string, QueueOperation, bool> customTransferHandler)
        {
            _waitStableFunc = waitStableFunc ?? (path => FileSafetyHelper.WaitStable(path, 2, 2000));
            _isFileLockedFunc = isFileLockedFunc ?? FileSafetyHelper.IsFileLocked;
            _nowProvider = nowProvider ?? (() => DateTime.Now);
            _customTransferHandler = customTransferHandler;

            _config = new AppConfig();
            _classifier = new ClassifierEngine(new RulesConfig(), new List<ScheduleSlot>());
        }

        public bool Paused
        {
            get
            {
                lock (_sync)
                {
                    return _paused;
                }
            }
            set
            {
                lock (_sync)
                {
                    if (_paused != value)
                    {
                        _paused = value;
                        PublishLocked();
                        AgentLog.Info(_paused ? "SerialMoveQueue 已暂停" : "SerialMoveQueue 已恢复");
                        Monitor.PulseAll(_sync);
                    }
                }
            }
        }

        internal int PendingCount
        {
            get
            {
                lock (_sync)
                {
                    return ReadyCount;
                }
            }
        }

        public void Configure(AppConfig config, RulesConfig rules, List<ScheduleSlot> schedule)
        {
            lock (_sync)
            {
                _config = config ?? new AppConfig();
                _copies.Clear();
                _classifier = new ClassifierEngine(
                    rules ?? new RulesConfig(),
                    schedule ?? new List<ScheduleSlot>());
            }
        }

        internal ClassifierEngine GetClassifierSnapshot()
        {
            lock (_sync)
            {
                return _classifier;
            }
        }

        public void Start()
        {
            lock (_sync)
            {
                StartLocked();
            }
        }

        public bool MoveToLibrary(string srcPath)
        {
            return Enqueue(srcPath, QueueOperation.Move, 0);
        }

        internal bool CollectDownload(string path, bool urgent)
        {
            return Enqueue(path, QueueOperation.Move, 0, urgent, "下载");
        }

        internal bool CollectFolder(string path, string source)
        {
            return Enqueue(path, QueueOperation.Move, 0, false, source);
        }

        public bool CopyToLibrary(string srcPath)
        {
            return Enqueue(srcPath, QueueOperation.Copy, 0);
        }

        internal bool CopyToLibrary(string srcPath, int maxFileSizeMbOverride)
        {
            return Enqueue(srcPath, QueueOperation.Copy, maxFileSizeMbOverride);
        }

        internal bool WaitForIdle(int timeoutMs)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(0, timeoutMs));
            lock (_sync)
            {
                while (ReadyCount > 0 || _isProcessing || _waiting.Count > 0)
                {
                    if (_stopping)
                    {
                        return false;
                    }

                    int remainingMs = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                    if (remainingMs <= 0)
                    {
                        return false;
                    }

                    Monitor.Wait(_sync, remainingMs);
                }

                return true;
            }
        }

        public void Stop(int waitTimeoutMs = 3000)
        {
            Thread threadToJoin;
            lock (_sync)
            {
                if (_stopping)
                {
                    return;
                }

                _stopping = true;
                _queue.Clear();
                _urgent.Clear();
                _waiting.Clear();
                _active.Clear();
                _copies.Clear();
                PublishLocked();
                Monitor.PulseAll(_sync);
                threadToJoin = _workerThread;
            }

            if (threadToJoin != null && threadToJoin.IsAlive && Thread.CurrentThread != threadToJoin)
            {
                try
                {
                    threadToJoin.Join(Math.Max(0, waitTimeoutMs));
                }
                catch
                {
                    // 线程等待结束失败时忽略
                }
            }
        }

        public void Dispose()
        {
            Stop(3000);
        }

        private void StartLocked()
        {
            if (_started || _stopping)
            {
                return;
            }

            _workerThread = new Thread(WorkerLoop)
            {
                Name = "SlideKeeper.SerialMoveQueue",
                IsBackground = true,
                Priority = ThreadPriority.BelowNormal
            };
            _started = true;
            _workerThread.Start();
        }

        private bool Enqueue(string srcPath, QueueOperation operation, int maxFileSizeMbOverride,
            bool urgent = false, string source = null)
        {
            if (string.IsNullOrWhiteSpace(srcPath))
            {
                return false;
            }

            string normalizedPath;
            try
            {
                normalizedPath = Path.GetFullPath(srcPath.Trim());
            }
            catch
            {
                return false;
            }

            AppConfig configSnapshot;
            lock (_sync)
            {
                if (_stopping)
                {
                    return false;
                }

                configSnapshot = _config;
            }

            bool chat = ChatSourceGuard.IsProtected(normalizedPath, configSnapshot);
            if (chat) operation = QueueOperation.Copy;
            if (!FileFilterHelper.IsCandidateFileName(normalizedPath, configSnapshot)
                || AutoArchiveExclusionHelper.IsPathEqualOrSubtree(normalizedPath, configSnapshot.LibraryRoot))
            {
                return false;
            }

            long writeTicks;
            try
            {
                var info = new FileInfo(normalizedPath);
                if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                writeTicks = info.LastWriteTimeUtc.Ticks;
                if (chat || operation == QueueOperation.Copy)
                {
                    source = maxFileSizeMbOverride > 0 ? "U 盘" : ChatLabel(normalizedPath);
                }
                if (source == null) source = FolderLabel(normalizedPath);
                lock (_sync)
                {
                    if (MergeExistingLocked(normalizedPath, operation, urgent)) return false;
                }
                if (UndoExemptionManager.ShouldExemptAndPruneIfChanged(
                    configSnapshot.LibraryRoot,
                    normalizedPath,
                    info.Length,
                    info.LastWriteTimeUtc))
                {
                    return false;
                }

                int effectiveMaxMb = maxFileSizeMbOverride > 0
                    ? (configSnapshot.MaxFileSizeMB > 0
                        ? Math.Min(configSnapshot.MaxFileSizeMB, maxFileSizeMbOverride)
                        : maxFileSizeMbOverride)
                    : configSnapshot.MaxFileSizeMB;

                long maxBytes;
                if (!FileFilterHelper.IsWithinSizeLimit(info.Length, effectiveMaxMb, out maxBytes))
                {
                    CollectionStatus.Record(normalizedPath, source, "超过大小限制");
                    AgentLog.Info("文件大小超过限制(" + (maxBytes / (1024L * 1024L)) + "MB)，跳过: " + normalizedPath);
                    return false;
                }

                // 大批量重复扫描时不为已核实的聊天副本探测每种下载临时文件。
                if (operation == QueueOperation.Move && DownloadFolderWatcher.HasPartialCompanion(normalizedPath))
                    return false;

                // Copy 路径入队前做低成本指纹查重：内容已在库中则干净跳过（返回 true 表示已处理，不等待、不拷贝、不刷日志）
                if (operation == QueueOperation.Copy
                    && info.Length > 0
                    && !string.IsNullOrWhiteSpace(configSnapshot.LibraryRoot)
                    && AlreadyCopied(info, configSnapshot.LibraryRoot))
                {
                    return true;
                }
            }
            catch (Exception ex)
            {
                AgentLog.Warn("入队前检查文件信息失败 (" + normalizedPath + "): " + ex.Message);
                return false;
            }

            lock (_sync)
            {
                if (_stopping)
                {
                    return false;
                }

                StartLocked();

                if (MergeExistingLocked(normalizedPath, operation, urgent)) return false;
                var item = new QueueItem
                {
                    SourcePath = normalizedPath,
                    NormalizedPath = normalizedPath,
                    Operation = operation,
                    MaxFileSizeMbOverride = maxFileSizeMbOverride,
                    Source = source,
                    Urgent = urgent,
                    OriginalWriteTicks = writeTicks
                };
                _active.Add(normalizedPath, item);
                ReadyLocked(item);
                return true;
            }
        }

        private static string ChatLabel(string path)
        {
            if (path.IndexOf("wechat", StringComparison.OrdinalIgnoreCase) >= 0) return "微信";
            if (path.IndexOf("Tencent Files", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("FileRecv", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("nt_qq", StringComparison.OrdinalIgnoreCase) >= 0) return "QQ";
            return "聊天接收";
        }

        private static string FolderLabel(string path)
        {
            var parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            foreach (string part in parts)
            {
                if (string.Equals(part, "Downloads", StringComparison.OrdinalIgnoreCase)) return "下载";
                if (string.Equals(part, "Desktop", StringComparison.OrdinalIgnoreCase)) return "桌面";
                if (string.Equals(part, "Documents", StringComparison.OrdinalIgnoreCase)) return "文档";
            }
            return "用户目录";
        }

        // 已核实副本仅用于跳过重复复制，绝不用于决定回收或移动。
        internal bool HasVerifiedCopy(string path)
        {
            try { return MatchesVerifiedCopy(new FileInfo(path)); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private bool MatchesVerifiedCopy(FileInfo file)
        {
            VerifiedCopy previous;
            lock (_sync) _copies.TryGetValue(file.FullName, out previous);
            if (previous != null && file.Exists && file.Length == previous.Size
                && file.LastWriteTimeUtc == previous.SourceWrite && file.CreationTimeUtc == previous.SourceCreated
                && DateTime.UtcNow - previous.CheckedAt < TimeSpan.FromHours(24))
            {
                var dest = new FileInfo(previous.Destination);
                if (dest.Exists && dest.Length == previous.Size && dest.LastWriteTimeUtc == previous.DestinationWrite
                    && dest.CreationTimeUtc == previous.DestinationCreated)
                    return true;
            }
            return false;
        }

        private bool AlreadyCopied(FileInfo file, string libraryRoot)
        {
            if (MatchesVerifiedCopy(file)) return true;
            if (!FileFingerprintHelper.FindDuplicateInLibrary(libraryRoot, file.FullName, out string matched)) return false;
            RememberCopy(file, matched);
            return true;
        }

        private void RememberCopy(FileInfo file, string destination)
        {
            try
            {
                var dest = new FileInfo(destination);
                if (!dest.Exists || dest.Length != file.Length) return;
                var stamp = new VerifiedCopy
                {
                    Destination = destination, Size = file.Length, SourceWrite = file.LastWriteTimeUtc,
                    SourceCreated = file.CreationTimeUtc, DestinationCreated = dest.CreationTimeUtc,
                    DestinationWrite = dest.LastWriteTimeUtc, CheckedAt = DateTime.UtcNow
                };
                lock (_sync)
                {
                    if (_copies.Count >= 20000 && !_copies.ContainsKey(file.FullName)) return;
                    _copies[file.FullName] = stamp;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private bool MergeExistingLocked(string path, QueueOperation operation, bool urgent)
        {
            if (!_active.TryGetValue(path, out QueueItem item)) return false;
            // 不同监听器同时命中时，复制优先于移动；下载事件可提升普通队列中已有的任务。
            if (operation == QueueOperation.Copy) item.Operation = QueueOperation.Copy;
            if (urgent && !item.Urgent)
            {
                item.Urgent = true;
                if (_queue.Remove(item)) _urgent.Enqueue(item);
            }
            return true;
        }

        private void ReadyLocked(QueueItem item)
        {
            if (item.Urgent) _urgent.Enqueue(item);
            else _queue.AddLast(item);
            PublishLocked();
            Monitor.PulseAll(_sync);
        }

        private QueueItem TakeLocked()
        {
            while (!_stopping)
            {
                if (_paused)
                {
                    Monitor.Wait(_sync);
                    continue;
                }
                DateTime now = DateTime.UtcNow;
                while (_waiting.Count > 0 && _waiting.Min.RetryAt <= now)
                {
                    QueueItem due = _waiting.Min;
                    _waiting.Remove(due);
                    ReadyLocked(due);
                }
                if (_urgent.Count > 0) return _urgent.Dequeue();
                if (_queue.Count > 0)
                {
                    QueueItem first = _queue.First.Value;
                    _queue.RemoveFirst();
                    return first;
                }
                int wait = _waiting.Count == 0 ? Timeout.Infinite
                    : (int)Math.Max(1, Math.Min(180000, (_waiting.Min.RetryAt - now).TotalMilliseconds));
                Monitor.Wait(_sync, wait);
            }
            return null;
        }

        private void WorkerLoop()
        {
            while (true)
            {
                QueueItem item;
                lock (_sync)
                {
                    item = TakeLocked();
                    if (item == null) return;
                    _isProcessing = true;
                    PublishLocked();
                }
                try
                {
                    ProcessItem(item);
                }
                catch (Exception ex)
                {
                    AgentLog.Error("SerialMoveQueue 执行任务异常 (" + item.SourcePath + ")", ex);
                    if (ex is IOException || ex is UnauthorizedAccessException) item.RetryReason = "读写失败";
                    else CollectionStatus.Record(item.SourcePath, item.Source, "归档失败");
                }
                finally
                {
                    lock (_sync)
                    {
                        _isProcessing = false;
                        if (!_stopping && item.Interrupted)
                        {
                            item.Interrupted = false;
                            ReadyLocked(item);
                        }
                        else if (!_stopping && item.RetryReason != null && item.RetryCount < RetrySeconds.Length)
                        {
                            int seconds = RetrySeconds[item.RetryCount++];
                            TimeSpan delay = RetryDelayForTest == null ? TimeSpan.FromSeconds(seconds) : RetryDelayForTest(seconds);
                            item.RetryAt = DateTime.UtcNow.Add(delay);
                            _waiting.Add(item);
                            CollectionStatus.Record(item.SourcePath, item.Source, item.RetryReason + "，" + seconds + "秒后重试");
                            item.RetryReason = null;
                        }
                        else
                        {
                            if (!_stopping && item.RetryReason != null)
                                CollectionStatus.Record(item.SourcePath, item.Source, item.RetryReason + "，待下轮检查");
                            _active.Remove(item.NormalizedPath);
                        }
                        PublishLocked();
                        Monitor.PulseAll(_sync);
                    }
                }
            }
        }

        private bool CanContinue(QueueItem item)
        {
            lock (_sync)
            {
                if (_stopping) return false;
                if (_paused)
                {
                    item.Interrupted = true;
                    return false;
                }
                if (ChatSourceGuard.IsProtected(item.SourcePath, _config))
                {
                    item.Operation = QueueOperation.Copy;
                    item.Source = ChatLabel(item.SourcePath);
                }
                return true;
            }
        }

        private void ProcessItem(QueueItem item)
        {
            if (!CanContinue(item)) return;
            var before = new FileInfo(item.SourcePath);
            if (!before.Exists)
            {
                if (item.RetryCount > 0) CollectionStatus.Record(item.SourcePath, item.Source, "文件已移除");
                return;
            }

            if (DownloadFolderWatcher.HasPartialCompanion(item.SourcePath) || !_waitStableFunc(item.SourcePath))
            {
                if (File.Exists(item.SourcePath)) item.RetryReason = "正在写入";
                return;
            }
            if (!CanContinue(item)) return;

            if (_isFileLockedFunc(item.SourcePath))
            {
                if (item.MaxFileSizeMbOverride > 0)
                {
                    // U 盘有独立的盘符拔出检查和重试，不再重复排队。
                    RaiseCopySkippedLocked(item.SourcePath);
                    CollectionStatus.Record(item.SourcePath, item.Source, "文件占用，等待重试");
                }
                else item.RetryReason = "文件占用";
                return;
            }

            AppConfig configSnapshot;
            ClassifierEngine classifierSnapshot;
            lock (_sync)
            {
                configSnapshot = _config;
                classifierSnapshot = _classifier;
            }

            var srcInfo = new FileInfo(item.SourcePath);
            if (!srcInfo.Exists || (srcInfo.Attributes & FileAttributes.ReparsePoint) != 0) return;
            if (before.Length != srcInfo.Length || before.LastWriteTimeUtc != srcInfo.LastWriteTimeUtc)
            {
                item.RetryReason = "正在写入";
                return;
            }
            if (UndoExemptionManager.ShouldExemptAndPruneIfChanged(configSnapshot.LibraryRoot,
                item.SourcePath, srcInfo.Length, srcInfo.LastWriteTimeUtc)) return;
            if (item.Operation == QueueOperation.Move && item.Source == "桌面"
                && item.OriginalWriteTicks != srcInfo.LastWriteTimeUtc.Ticks)
            {
                CollectionStatus.Record(item.SourcePath, item.Source, "文件已更新，待下轮检查");
                return;
            }
            if (item.Source == "投递目录" && (configSnapshot.AutoArchiveFolders == null
                || !configSnapshot.AutoArchiveFolders.Exists(root =>
                    AutoArchiveExclusionHelper.IsPathEqualOrSubtree(item.SourcePath, root)))) return;

            int effectiveMaxMb = item.MaxFileSizeMbOverride > 0
                ? (configSnapshot.MaxFileSizeMB > 0
                    ? Math.Min(configSnapshot.MaxFileSizeMB, item.MaxFileSizeMbOverride)
                    : item.MaxFileSizeMbOverride)
                : configSnapshot.MaxFileSizeMB;

            long maxBytes;
            if (!FileFilterHelper.IsWithinSizeLimit(srcInfo.Length, effectiveMaxMb, out maxBytes))
            {
                AgentLog.Info("稳定后文件大小超过限制，跳过: " + item.SourcePath);
                return;
            }

            if (string.IsNullOrWhiteSpace(configSnapshot.LibraryRoot))
            {
                AgentLog.Warn("LibraryRoot 未配置，跳过处理: " + item.SourcePath);
                return;
            }

            string libraryRootDrive = Path.GetPathRoot(configSnapshot.LibraryRoot);
            if (string.IsNullOrEmpty(libraryRootDrive) || !Directory.Exists(libraryRootDrive))
            {
                item.RetryReason = "课件库不可用";
                AgentLog.Warn("LibraryRoot 所在盘符暂不可用，跳过: " + configSnapshot.LibraryRoot);
                return;
            }

            DateTime now = _nowProvider();
            string fileName = Path.GetFileName(item.SourcePath);
            DateTime effectiveTime = ClassifierEngine.ResolveEffectiveFileTime(
                srcInfo.CreationTime,
                srcInfo.LastWriteTime,
                now);

            if (item.Operation == QueueOperation.Move)
            {
                DedupeRecycleManager.PurgeExpired(
                    configSnapshot.LibraryRoot,
                    now,
                    DedupeRecycleManager.DefaultRetentionDays,
                    msg => AgentLog.Warn(msg));
            }

            // 指纹库内查重（同大小再比对 head 64KB + tail 64KB + size 指纹）：命中则按 Move/Copy 去重策略处理
            if (FileFingerprintHelper.FindDuplicateInLibrary(
                configSnapshot.LibraryRoot,
                item.SourcePath,
                out string libraryDupPath,
                out SourceFileSnapshot dupSnapshot))
            {
                string dupSubject = DedupeRecycleManager.ExtractSubjectFromLibraryPath(
                    configSnapshot.LibraryRoot,
                    libraryDupPath);
                if (string.IsNullOrEmpty(dupSubject))
                {
                    dupSubject = classifierSnapshot.ClassifyByFileName(fileName);
                }

                HandleDuplicateDestination(
                    item,
                    configSnapshot,
                    libraryDupPath,
                    dupSubject,
                    dupSnapshot,
                    now);
                return;
            }

            string subject = classifierSnapshot.ClassifyWithContentFallback(item.SourcePath);

            DateTime destDate = effectiveTime >= new DateTime(2000, 1, 1, 0, 0, 0)
                ? effectiveTime
                : now;
            string plannedDestPath = classifierSnapshot.BuildDestinationPath(
                configSnapshot.LibraryRoot,
                subject,
                fileName,
                destDate);

            string destDir = Path.GetDirectoryName(plannedDestPath);
            string plannedFileName = Path.GetFileName(plannedDestPath);
            if (string.IsNullOrEmpty(destDir) || string.IsNullOrEmpty(plannedFileName))
            {
                AgentLog.Warn("无法构建目标路径，跳过: " + item.SourcePath);
                return;
            }

            if (!Directory.Exists(destDir))
            {
                Directory.CreateDirectory(destDir);
            }

            string uniqueDestPath = FileSafetyHelper.ResolveUniqueDestination(
                destDir,
                plannedFileName,
                srcInfo.Length,
                item.SourcePath,
                out string matchedDupPath,
                out SourceFileSnapshot samePathSnapshot);
            if (uniqueDestPath == null)
            {
                HandleDuplicateDestination(
                    item,
                    configSnapshot,
                    matchedDupPath ?? plannedDestPath,
                    subject,
                    samePathSnapshot,
                    now);
                return;
            }

            if (!CanContinue(item)) return;
            var latest = new FileInfo(item.SourcePath);
            if (!latest.Exists || (latest.Attributes & FileAttributes.ReparsePoint) != 0) return;
            if (latest.Length != srcInfo.Length || latest.LastWriteTimeUtc != srcInfo.LastWriteTimeUtc
                || DownloadFolderWatcher.IsPartialDownload(item.SourcePath, item.Source == "下载"))
            {
                item.RetryReason = "正在写入";
                return;
            }
            if (!CanContinue(item)) return;
            QueueOperation transfer = item.Operation;
            bool transferred = _customTransferHandler != null
                ? _customTransferHandler(item.SourcePath, uniqueDestPath, transfer)
                : ExecuteTransfer(item.SourcePath, uniqueDestPath, transfer);

            if (transferred)
            {
                long recordedSize = UpdateIndexAfterTransfer(
                    configSnapshot.LibraryRoot,
                    uniqueDestPath,
                    subject,
                    srcInfo.Length,
                    destDate,
                    now,
                    classifierSnapshot.IsAnswerFile(plannedFileName));

                CollectionStatus.Record(item.SourcePath, item.Source, transfer == QueueOperation.Move
                    ? "已归档" : "已复制，原件保留");
                if (transfer == QueueOperation.Copy) RememberCopy(srcInfo, uniqueDestPath);
                if (transfer == QueueOperation.Move)
                {
                    OperationLogManager.AppendMoveRecord(
                        configSnapshot.LibraryRoot,
                        item.SourcePath,
                        uniqueDestPath,
                        now,
                        recordedSize,
                        subject);
                }

                string verb = transfer == QueueOperation.Move ? "归档移动完成" : "备份复制完成";
                AgentLog.Info(verb + ": " + item.SourcePath + " -> " + uniqueDestPath);
            }
            else
            {
                string verb = transfer == QueueOperation.Move ? "归档移动失败" : "备份复制失败";
                if (File.Exists(item.SourcePath)) item.RetryReason = "归档失败";
                AgentLog.Warn(verb + ": " + item.SourcePath + " -> " + uniqueDestPath);
            }
        }

        private static bool ExecuteTransfer(string srcPath, string destPath, QueueOperation operation)
        {
            return operation == QueueOperation.Move
                ? FileSafetyHelper.SafeMove(srcPath, destPath)
                : FileCopyHelper.CopyToDestination(srcPath, destPath);
        }

        private static long UpdateIndexAfterTransfer(
            string libraryRoot,
            string destPath,
            string subject,
            long fallbackSize,
            DateTime fallbackModifiedAt,
            DateTime archivedAt,
            bool isAnswer)
        {
            long sizeBytes = fallbackSize;
            try
            {
                DateTime modifiedAt = fallbackModifiedAt;
                var destInfo = new FileInfo(destPath);
                if (destInfo.Exists)
                {
                    sizeBytes = destInfo.Length;
                    modifiedAt = destInfo.LastWriteTime;
                }

                LibraryIndexManager.UpsertFile(
                    libraryRoot,
                    destPath,
                    subject,
                    sizeBytes,
                    modifiedAt,
                    archivedAt,
                    isAnswer);
            }
            catch (Exception ex)
            {
                AgentLog.Warn("更新课件库索引失败 (" + destPath + "): " + ex.Message);
            }

            return sizeBytes;
        }

        private void HandleDuplicateDestination(
            QueueItem item,
            AppConfig configSnapshot,
            string duplicateLibraryPath,
            string subject,
            SourceFileSnapshot snapshotAtHash,
            DateTime now)
        {
            if (!CanContinue(item)) return;
            if (item.Operation != QueueOperation.Move)
            {
                CollectionStatus.Record(item.SourcePath, item.Source, "已在库中，原件保留");
                return;
            }

            try
            {
                if (BeforeDedupeRecycleHookForTest != null)
                {
                    BeforeDedupeRecycleHookForTest(item.SourcePath);
                }

                if (!CanContinue(item) || item.Operation != QueueOperation.Move
                    || DownloadFolderWatcher.IsPartialDownload(item.SourcePath, item.Source == "下载")
                    || !CanContinue(item) || item.Operation != QueueOperation.Move) return;
                Func<string, string, string, string, SourceFileSnapshot, DateTime, Action<string>, DedupeRecycleResult> recycleHandler =
                    DedupeRecycleHandlerForTest ?? DedupeRecycleManager.MoveDuplicateToRecycle;

                DedupeRecycleResult recycleRes = recycleHandler(
                    configSnapshot.LibraryRoot,
                    item.SourcePath,
                    duplicateLibraryPath,
                    subject,
                    snapshotAtHash,
                    now,
                    msg => AgentLog.Warn(msg));

                if (recycleRes == null)
                {
                    AgentLog.Warn("判重移入回收区返回空结果，原件保留在原地: " + item.SourcePath);
                    return;
                }

                if (recycleRes.Outcome == DedupeRecycleOutcome.Recycled)
                {
                    CollectionStatus.Record(item.SourcePath, item.Source, "重复，已入回收区");
                    AgentLog.Info(
                        "目标已存在相同内容课件，已将重复源文件移入回收区: " +
                        item.SourcePath +
                        " -> " +
                        recycleRes.RecyclePath +
                        " (库内: " +
                        duplicateLibraryPath +
                        ")");
                    return;
                }

                if (recycleRes.Outcome == DedupeRecycleOutcome.SourceMissing ||
                    recycleRes.Outcome == DedupeRecycleOutcome.SourceChanged)
                {
                    AgentLog.Warn(
                        "判重后源文件状态变化，中止本次判重回收并保留原件（留待下轮扫描重新判定）: " +
                        item.SourcePath +
                        " -> " +
                        recycleRes.Message);
                    return;
                }

                AgentLog.Warn(
                    "判重移入回收区失败，原件保留在原地: " +
                    item.SourcePath +
                    " -> " +
                    recycleRes.Message);
            }
            catch (Exception ex)
            {
                AgentLog.Warn("判重移入回收区异常，原件保留在原地 (" + item.SourcePath + "): " + ex.Message);
            }
        }

        private void RaiseCopySkippedLocked(string srcPath)
        {
            Action<string> handler = CopySkippedLocked;
            if (handler != null)
            {
                try
                {
                    handler(srcPath);
                }
                catch
                {
                    // 外部事件处理异常不影响队列线程
                }
            }
        }
    }
}
