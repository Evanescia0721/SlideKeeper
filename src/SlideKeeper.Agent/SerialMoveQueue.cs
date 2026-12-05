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
            public QueueOperation Operation { get; set; }
            public int MaxFileSizeMbOverride { get; set; }
        }

        private static readonly Lazy<SerialMoveQueue> LazyInstance =
            new Lazy<SerialMoveQueue>(() => new SerialMoveQueue());

        public static SerialMoveQueue Instance
        {
            get { return LazyInstance.Value; }
        }

        private readonly object _sync = new object();
        private readonly Queue<QueueItem> _queue = new Queue<QueueItem>();
        private readonly HashSet<string> _activeOrQueuedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly Func<string, bool> _waitStableFunc;
        private readonly Func<string, bool> _isFileLockedFunc;
        private readonly Func<DateTime> _nowProvider;
        private readonly Func<string, string, QueueOperation, bool> _customTransferHandler;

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
                    return _queue.Count;
                }
            }
        }

        public void Configure(AppConfig config, RulesConfig rules, List<ScheduleSlot> schedule)
        {
            lock (_sync)
            {
                _config = config ?? new AppConfig();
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
                while (_queue.Count > 0 || _isProcessing)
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

        private bool Enqueue(string srcPath, QueueOperation operation, int maxFileSizeMbOverride)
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

            if (!FileFilterHelper.IsCandidateFileName(normalizedPath, configSnapshot))
            {
                return false;
            }

            try
            {
                var info = new FileInfo(normalizedPath);
                if (!info.Exists)
                {
                    return false;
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
                    AgentLog.Info("文件大小超过限制(" + (maxBytes / (1024L * 1024L)) + "MB)，跳过: " + normalizedPath);
                    return false;
                }

                // Copy 路径入队前做低成本指纹查重：内容已在库中则干净跳过（返回 true 表示已处理，不等待、不拷贝、不刷日志）
                if (operation == QueueOperation.Copy
                    && info.Length > 0
                    && !string.IsNullOrWhiteSpace(configSnapshot.LibraryRoot)
                    && FileFingerprintHelper.FindDuplicateInLibrary(configSnapshot.LibraryRoot, normalizedPath, out _))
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

                if (!_activeOrQueuedPaths.Add(normalizedPath))
                {
                    return false;
                }

                _queue.Enqueue(new QueueItem
                {
                    SourcePath = normalizedPath,
                    NormalizedPath = normalizedPath,
                    Operation = operation,
                    MaxFileSizeMbOverride = maxFileSizeMbOverride
                });
                Monitor.PulseAll(_sync);
                return true;
            }
        }

        private void WorkerLoop()
        {
            while (true)
            {
                QueueItem item;
                lock (_sync)
                {
                    while (!_stopping && (_paused || _queue.Count == 0))
                    {
                        Monitor.Wait(_sync);
                    }

                    if (_stopping)
                    {
                        return;
                    }

                    item = _queue.Dequeue();
                    _isProcessing = true;
                }

                try
                {
                    ProcessItem(item);
                }
                catch (Exception ex)
                {
                    AgentLog.Error("SerialMoveQueue 执行任务未预期异常 (" + item.SourcePath + ")", ex);
                }
                finally
                {
                    lock (_sync)
                    {
                        _activeOrQueuedPaths.Remove(item.NormalizedPath);
                        _isProcessing = false;
                        Monitor.PulseAll(_sync);
                    }
                }
            }
        }

        private void ProcessItem(QueueItem item)
        {
            if (IsStopping() || !File.Exists(item.SourcePath))
            {
                return;
            }

            if (!_waitStableFunc(item.SourcePath))
            {
                AgentLog.Info("文件尚未稳定或已消失，跳过: " + item.SourcePath);
                return;
            }

            if (IsStopping())
            {
                return;
            }

            if (_isFileLockedFunc(item.SourcePath))
            {
                AgentLog.Info("文件正被占用，跳过: " + item.SourcePath);
                if (item.Operation == QueueOperation.Copy)
                {
                    RaiseCopySkippedLocked(item.SourcePath);
                }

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
            if (!srcInfo.Exists)
            {
                return;
            }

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
                AgentLog.Warn("LibraryRoot 所在盘符暂不可用，跳过: " + configSnapshot.LibraryRoot);
                return;
            }

            DateTime now = _nowProvider();
            string fileName = Path.GetFileName(item.SourcePath);
            DateTime effectiveTime = ClassifierEngine.ResolveEffectiveFileTime(
                srcInfo.CreationTime,
                srcInfo.LastWriteTime,
                now);

            // 指纹库内查重（同大小再比对 head 64KB + tail 64KB + size 指纹）：命中则按 Move/Copy 去重策略处理
            if (FileFingerprintHelper.FindDuplicateInLibrary(configSnapshot.LibraryRoot, item.SourcePath, out string libraryDupPath))
            {
                HandleDuplicateDestination(item, libraryDupPath);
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
                item.SourcePath);
            if (uniqueDestPath == null)
            {
                HandleDuplicateDestination(item, plannedDestPath);
                return;
            }

            if (IsStopping())
            {
                return;
            }

            bool transferred = _customTransferHandler != null
                ? _customTransferHandler(item.SourcePath, uniqueDestPath, item.Operation)
                : ExecuteTransfer(item.SourcePath, uniqueDestPath, item.Operation);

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

                if (item.Operation == QueueOperation.Move)
                {
                    OperationLogManager.AppendMoveRecord(
                        configSnapshot.LibraryRoot,
                        item.SourcePath,
                        uniqueDestPath,
                        now,
                        recordedSize,
                        subject);
                }

                string verb = item.Operation == QueueOperation.Move ? "归档移动完成" : "备份复制完成";
                AgentLog.Info(verb + ": " + item.SourcePath + " -> " + uniqueDestPath);
            }
            else
            {
                string verb = item.Operation == QueueOperation.Move ? "归档移动失败" : "备份复制失败";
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

        private static void HandleDuplicateDestination(QueueItem item, string plannedDestPath)
        {
            if (item.Operation == QueueOperation.Move)
            {
                try
                {
                    if (File.Exists(item.SourcePath))
                    {
                        FileSafetyHelper.DeleteFileClearingReadOnly(item.SourcePath);
                    }

                    AgentLog.Info("目标已存在同名同大小文件，已去重删除源: " + item.SourcePath + " (库内: " + plannedDestPath + ")");
                }
                catch (Exception ex)
                {
                    AgentLog.Warn("去重删除源文件失败 (" + item.SourcePath + "): " + ex.Message);
                }
            }
        }

        private bool IsStopping()
        {
            lock (_sync)
            {
                return _stopping;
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
