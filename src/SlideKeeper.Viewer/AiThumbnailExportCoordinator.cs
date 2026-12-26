// 缩略图后台导出协调器：单任务严格串行、generation 防串台、STA BelowNormal 专用线程、优先窗口/>100页窗口限流与外部看门狗
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using SlideKeeper.Core;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 缩略图后台导出协调器：负责将当前打开的课件按优先页窗口在专用 STA 低优先级线程上串行导出缩略图并写入缓存。
    /// </summary>
    public sealed class AiThumbnailExportCoordinator : IDisposable
    {
        public const int DefaultOpenTimeoutMs = 15000;
        public const int DefaultPageTimeoutMs = 8000;
        public const int DefaultInterPageSleepMs = 15;
        public const int LargeDeckThreshold = 100;
        public const int LargeDeckWindowRadius = 12;
        public const int PriorityWindowBefore = 2;
        public const int PriorityWindowAfter = 6;

        private sealed class ExportJob
        {
            public long Generation;
            public string FilePath;
            public string Fingerprint;
            public int PageCount;
            public int PriorityPage;
            public bool IsCompleted;
            public bool HasFatalFailure;
            public bool TimedOut;
            public bool IsComUnavailable;
            public readonly HashSet<int> ReadyPages = new HashSet<int>();
            public readonly HashSet<int> NotifiedReadyPages = new HashSet<int>();
            public readonly HashSet<int> FailedPages = new HashSet<int>();
        }

        private readonly AiThumbnailCacheManager _cacheManager;
        private readonly Func<IAiThumbnailExporter> _exporterFactory;
        private readonly IAiThumbnailExporter _sharedExporter;
        private readonly bool _ownsSharedExporter;
        private readonly Action<Action> _uiDispatcher;
        private readonly int _openTimeoutMs;
        private readonly int _pageTimeoutMs;
        private readonly int _interPageSleepMs;
        private readonly object _sync = new object();
        private readonly HashSet<string> _timedOutFingerprints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private Thread _workerThread;
        private long _generationCounter;
        private ExportJob _currentJob;
        private ExportJob _pendingJob;
        private ExportJob _activeJob;
        private AiThumbnailExportStatus _statusSnapshot = new AiThumbnailExportStatus();
        private bool _disposed;

        public AiThumbnailExportCoordinator(
            AiThumbnailCacheManager cacheManager,
            SynchronizationContext uiSyncContext = null)
            : this(
                cacheManager,
                () => new ComAiThumbnailExporter(),
                CreateSyncContextDispatcher(uiSyncContext),
                DefaultOpenTimeoutMs,
                DefaultPageTimeoutMs,
                DefaultInterPageSleepMs)
        {
        }

        public AiThumbnailExportCoordinator(
            AiThumbnailCacheManager cacheManager,
            IAiThumbnailExporter exporter,
            SynchronizationContext uiSyncContext = null)
            : this(
                cacheManager,
                exporter,
                CreateSyncContextDispatcher(uiSyncContext),
                DefaultOpenTimeoutMs,
                DefaultPageTimeoutMs,
                DefaultInterPageSleepMs)
        {
        }

        public AiThumbnailExportCoordinator(
            AiThumbnailCacheManager cacheManager,
            Action<Action> uiDispatcher,
            IAiThumbnailExporter exporter = null)
            : this(
                cacheManager,
                exporter,
                uiDispatcher,
                DefaultOpenTimeoutMs,
                DefaultPageTimeoutMs,
                DefaultInterPageSleepMs)
        {
        }

        internal AiThumbnailExportCoordinator(
            AiThumbnailCacheManager cacheManager,
            IAiThumbnailExporter sharedExporter,
            Action<Action> uiDispatcher,
            int openTimeoutMs,
            int pageTimeoutMs,
            int interPageSleepMs)
        {
            if (cacheManager == null)
            {
                throw new ArgumentNullException("cacheManager");
            }

            _cacheManager = cacheManager;
            _sharedExporter = sharedExporter;
            _ownsSharedExporter = sharedExporter == null;
            _exporterFactory = sharedExporter != null
                ? (Func<IAiThumbnailExporter>)(() => sharedExporter)
                : (() => new ComAiThumbnailExporter());
            _uiDispatcher = uiDispatcher ?? (action => { if (action != null) { action(); } });
            _openTimeoutMs = openTimeoutMs > 0 ? openTimeoutMs : DefaultOpenTimeoutMs;
            _pageTimeoutMs = pageTimeoutMs > 0 ? pageTimeoutMs : DefaultPageTimeoutMs;
            _interPageSleepMs = interPageSleepMs >= 0 ? interPageSleepMs : DefaultInterPageSleepMs;
        }

        internal AiThumbnailExportCoordinator(
            AiThumbnailCacheManager cacheManager,
            Func<IAiThumbnailExporter> exporterFactory,
            Action<Action> uiDispatcher,
            int openTimeoutMs,
            int pageTimeoutMs,
            int interPageSleepMs)
        {
            if (cacheManager == null)
            {
                throw new ArgumentNullException("cacheManager");
            }

            _cacheManager = cacheManager;
            _exporterFactory = exporterFactory ?? (() => new ComAiThumbnailExporter());
            _sharedExporter = null;
            _ownsSharedExporter = false;
            _uiDispatcher = uiDispatcher ?? (action => { if (action != null) { action(); } });
            _openTimeoutMs = openTimeoutMs > 0 ? openTimeoutMs : DefaultOpenTimeoutMs;
            _pageTimeoutMs = pageTimeoutMs > 0 ? pageTimeoutMs : DefaultPageTimeoutMs;
            _interPageSleepMs = interPageSleepMs >= 0 ? interPageSleepMs : DefaultInterPageSleepMs;
        }

        public event Action<int> PageReady;

        public event Action<AiThumbnailExportStatus> ExportCompleted;

        public event Action<AiThumbnailExportStatus> ExportFailed;

        public event Action<AiThumbnailExportStatus> StatusChanged;

        public long CurrentGeneration
        {
            get { return Interlocked.Read(ref _generationCounter); }
        }

        public AiThumbnailExportStatus GetStatusSnapshot()
        {
            lock (_sync)
            {
                return _statusSnapshot.Clone();
            }
        }

        public bool IsFingerprintTimedOut(string fingerprint)
        {
            if (!AiThumbnailCacheManager.IsValidFingerprint(fingerprint))
            {
                return false;
            }

            string normalizedFp = fingerprint.Trim();
            lock (_sync)
            {
                return _timedOutFingerprints.Contains(normalizedFp);
            }
        }

        public long EnsureStarted(string filePath, string fingerprint, int pageCount, int priorityPage)
        {
            if (string.IsNullOrWhiteSpace(filePath)
                || !AiThumbnailCacheManager.IsValidFingerprint(fingerprint)
                || pageCount <= 0)
            {
                return 0;
            }

            string normalizedPath = filePath.Trim();
            string normalizedFp = fingerprint.Trim();
            int clampedPriority = ClampPage(priorityPage, pageCount);

            AiThumbnailExportStatus immediateStatus = null;
            long activeGeneration = 0;
            bool shouldDispatchTimedOut = false;

            lock (_sync)
            {
                if (_disposed)
                {
                    return 0;
                }

                if (_timedOutFingerprints.Contains(normalizedFp))
                {
                    long blockedGeneration = ++_generationCounter;
                    _currentJob = null;
                    _pendingJob = null;

                    immediateStatus = new AiThumbnailExportStatus
                    {
                        Generation = blockedGeneration,
                        Fingerprint = normalizedFp,
                        TotalPages = pageCount,
                        ReadyCount = 0,
                        FailedCount = 1,
                        IsExporting = false,
                        IsCompleted = false,
                        ShouldFallbackToTextList = true,
                        IsComUnavailable = false,
                        IsTimedOut = true,
                        StatusText = "缩略图导出已超时，已切换为文字列表"
                    };
                    _statusSnapshot = immediateStatus.Clone();
                    Monitor.PulseAll(_sync);
                    activeGeneration = blockedGeneration;
                    shouldDispatchTimedOut = true;
                }
                else if (_currentJob != null
                    && !_currentJob.HasFatalFailure
                    && IsSameDeck(_currentJob, normalizedPath, normalizedFp, pageCount))
                {
                    bool inFlight = _activeJob == _currentJob || _pendingJob == _currentJob;
                    if (inFlight)
                    {
                        _currentJob.PriorityPage = clampedPriority;
                        return _currentJob.Generation;
                    }

                    if (_currentJob.IsCompleted)
                    {
                        if (pageCount > LargeDeckThreshold)
                        {
                            SetPriorityPageLocked(clampedPriority);
                            return _currentJob.Generation;
                        }

                        if (!HasMissingPagesOnDisk(_currentJob))
                        {
                            return _currentJob.Generation;
                        }
                    }
                }

                if (!shouldDispatchTimedOut)
                {
                    long newGeneration = ++_generationCounter;
                    var newJob = new ExportJob
                    {
                        Generation = newGeneration,
                        FilePath = normalizedPath,
                        Fingerprint = normalizedFp,
                        PageCount = pageCount,
                        PriorityPage = clampedPriority
                    };

                    _currentJob = newJob;
                    _pendingJob = newJob;

                    immediateStatus = BuildStatusSnapshotLocked(
                        newJob,
                        isExporting: true,
                        isCompleted: false,
                        shouldFallback: false,
                        isComUnavailable: false,
                        statusText: FormatProgressText(0, pageCount));
                    _statusSnapshot = immediateStatus.Clone();

                    EnsureWorkerThreadStartedLocked();
                    Monitor.PulseAll(_sync);
                    activeGeneration = newGeneration;
                }
            }

            DispatchStatusChanged(activeGeneration, immediateStatus);
            if (shouldDispatchTimedOut)
            {
                DispatchExportFailed(activeGeneration, immediateStatus);
            }

            return activeGeneration;
        }

        public void PrioritizePage(int page)
        {
            SetPriorityPage(page);
        }

        public void SetPriorityPage(int page)
        {
            AiThumbnailExportStatus resumeStatus = null;
            long generation = 0;

            lock (_sync)
            {
                if (_disposed || _currentJob == null || _currentJob.HasFatalFailure)
                {
                    return;
                }

                generation = _currentJob.Generation;
                resumeStatus = SetPriorityPageLocked(page);
            }

            if (resumeStatus != null)
            {
                DispatchStatusChanged(generation, resumeStatus);
            }
        }

        public void Cancel()
        {
            AiThumbnailExportStatus cancelledStatus;
            long nextGeneration;

            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                nextGeneration = ++_generationCounter;
                _currentJob = null;
                _pendingJob = null;

                cancelledStatus = new AiThumbnailExportStatus
                {
                    Generation = nextGeneration,
                    Fingerprint = string.Empty,
                    TotalPages = 0,
                    ReadyCount = 0,
                    FailedCount = 0,
                    IsExporting = false,
                    IsCompleted = false,
                    ShouldFallbackToTextList = false,
                    IsComUnavailable = false,
                    StatusText = string.Empty
                };
                _statusSnapshot = cancelledStatus.Clone();
                Monitor.PulseAll(_sync);
            }

            DispatchStatusChanged(nextGeneration, cancelledStatus);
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
                ++_generationCounter;
                _currentJob = null;
                _pendingJob = null;
                Monitor.PulseAll(_sync);
            }
        }

        internal bool WaitForIdleForTest(int timeoutMs)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(0, timeoutMs));
            lock (_sync)
            {
                while (_activeJob != null || _pendingJob != null)
                {
                    int remaining = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                    if (remaining <= 0)
                    {
                        return false;
                    }

                    Monitor.Wait(_sync, remaining);
                }

                return true;
            }
        }

        public static List<int> BuildExportQueue(
            int pageCount,
            int priorityPage,
            ICollection<int> excludedPages = null)
        {
            var queue = new List<int>();
            if (pageCount <= 0)
            {
                return queue;
            }

            int clampedPriority = ClampPage(priorityPage, pageCount);
            int minPage;
            int maxPage;
            ResolveTargetBounds(pageCount, clampedPriority, out minPage, out maxPage);

            int priStart = Math.Max(minPage, clampedPriority - PriorityWindowBefore);
            int priEnd = Math.Min(maxPage, clampedPriority + PriorityWindowAfter);

            // 1. 优先页窗口（前 2 页到后 6 页）：优先页自身最先，随后就近向外扩展
            TryAddQueuePage(queue, clampedPriority, minPage, maxPage, excludedPages);
            int maxPriOffset = Math.Max(clampedPriority - priStart, priEnd - clampedPriority);
            for (int offset = 1; offset <= maxPriOffset; offset++)
            {
                int left = clampedPriority - offset;
                if (left >= priStart)
                {
                    TryAddQueuePage(queue, left, minPage, maxPage, excludedPages);
                }

                int right = clampedPriority + offset;
                if (right <= priEnd)
                {
                    TryAddQueuePage(queue, right, minPage, maxPage, excludedPages);
                }
            }

            // 2. 其余未缓存页：先顺延向后，再补前面页
            for (int p = priEnd + 1; p <= maxPage; p++)
            {
                TryAddQueuePage(queue, p, minPage, maxPage, excludedPages);
            }

            for (int p = priStart - 1; p >= minPage; p--)
            {
                TryAddQueuePage(queue, p, minPage, maxPage, excludedPages);
            }

            return queue;
        }

        internal static int ClampPage(int page, int pageCount)
        {
            if (pageCount <= 0)
            {
                return 1;
            }

            if (page < 1)
            {
                return 1;
            }

            return page > pageCount ? pageCount : page;
        }

        private AiThumbnailExportStatus SetPriorityPageLocked(int page)
        {
            if (_currentJob == null)
            {
                return null;
            }

            int clamped = ClampPage(page, _currentJob.PageCount);
            _currentJob.PriorityPage = clamped;

            bool workerBusyWithCurrent = _activeJob == _currentJob || _pendingJob == _currentJob;
            if (workerBusyWithCurrent)
            {
                return null;
            }

            if (_currentJob.PageCount > LargeDeckThreshold && HasPendingPagesInWindowLocked(_currentJob))
            {
                _currentJob.IsCompleted = false;
                _pendingJob = _currentJob;
                AiThumbnailExportStatus status = BuildStatusSnapshotLocked(
                    _currentJob,
                    isExporting: true,
                    isCompleted: false,
                    shouldFallback: false,
                    isComUnavailable: false,
                    statusText: FormatProgressText(_currentJob.ReadyPages.Count, _currentJob.PageCount));
                _statusSnapshot = status.Clone();
                EnsureWorkerThreadStartedLocked();
                Monitor.PulseAll(_sync);
                return status;
            }

            return null;
        }

        private void EnsureWorkerThreadStartedLocked()
        {
            if (_workerThread != null && _workerThread.IsAlive)
            {
                return;
            }

            var thread = new Thread(WorkerLoop)
            {
                Name = "SlideKeeper.AiThumbnailExporter",
                IsBackground = true,
                Priority = ThreadPriority.BelowNormal
            };
            try
            {
                thread.SetApartmentState(ApartmentState.STA);
            }
            catch
            {
                // 非 Windows 或不支持切换 STA 的运行环境保持默认公寓模式
            }

            _workerThread = thread;
            thread.Start();
        }

        private void WorkerLoop()
        {
            using (OleComMessageFilter.RegisterOnCurrentStaThread())
            {
                try
                {
                    while (true)
                    {
                        ExportJob job;
                        lock (_sync)
                        {
                            while (!_disposed && _pendingJob == null)
                            {
                                Monitor.Wait(_sync);
                            }

                            if (_disposed)
                            {
                                return;
                            }

                            job = _pendingJob;
                            _pendingJob = null;
                            _activeJob = job;
                        }

                        try
                        {
                            RunJob(job);
                        }
                        catch (Exception ex)
                        {
                            Trace.TraceWarning("AiThumbnailExportCoordinator 后台任务未预期异常: " + ex.Message);
                        }
                        finally
                        {
                            lock (_sync)
                            {
                                _activeJob = null;
                                Monitor.PulseAll(_sync);
                            }
                        }
                    }
                }
                finally
                {
                    var disposableShared = _sharedExporter as IDisposable;
                    if (_ownsSharedExporter && disposableShared != null)
                    {
                        try
                        {
                            disposableShared.Dispose();
                        }
                        catch
                        {
                        }
                    }
                }
            }
        }

        private void RunJob(ExportJob job)
        {
            if (job == null || !IsJobActive(job.Generation))
            {
                return;
            }

            // 1. 导出前先查询缓存并刷新活跃时间
            List<int> cachedPages = _cacheManager.GetCachedPages(job.Fingerprint, touchDeck: true);
            if (cachedPages.Count > 0)
            {
                _cacheManager.TouchDeck(job.Fingerprint, job.PageCount, activeFingerprint: job.Fingerprint);
            }

            List<int> newlyReadyCached = new List<int>();
            lock (_sync)
            {
                if (!IsJobActiveLocked(job.Generation))
                {
                    return;
                }

                for (int i = 0; i < cachedPages.Count; i++)
                {
                    int p = cachedPages[i];
                    if (p >= 1 && p <= job.PageCount)
                    {
                        job.ReadyPages.Add(p);
                        if (job.NotifiedReadyPages.Add(p))
                        {
                            newlyReadyCached.Add(p);
                        }
                    }
                }
            }

            // 按当前优先窗口顺序通知已落盘页面 Ready，跳过导出
            if (newlyReadyCached.Count > 0)
            {
                OrderPagesForNotification(newlyReadyCached, job.PageCount, job.PriorityPage);
                for (int i = 0; i < newlyReadyCached.Count; i++)
                {
                    if (!IsJobActive(job.Generation))
                    {
                        return;
                    }

                    DispatchPageReady(job.Generation, newlyReadyCached[i]);
                }
            }

            // 2. 若目标集合均已落盘则无需启动 COM，直接标记完成
            int firstUncached = PickNextPageToExport(job);
            if (firstUncached <= 0)
            {
                FinishJobSuccess(job);
                return;
            }

            // 3. 获取或创建导出器（每次任务在 finally 严格释放会话与 RCW）
            IAiThumbnailExporter exporter = null;
            bool createdPerJobExporter = false;
            try
            {
                exporter = _exporterFactory();
                createdPerJobExporter = _sharedExporter == null && exporter != null;
            }
            catch
            {
                exporter = null;
            }

            if (exporter == null)
            {
                FinishJobFailure(job, isComUnavailable: true, statusText: "缩略图导出组件初始化失败");
                return;
            }

            IAiThumbnailSessionExporter sessionExporter = exporter as IAiThumbnailSessionExporter;

            try
            {
                // 4. 若实现了会话接口，使用 15s 外部看门狗执行 OpenPresentation
                if (sessionExporter != null)
                {
                    AiThumbnailPageExportResult openResult = ExecuteWithWatchdog(
                        job.Generation,
                        _openTimeoutMs,
                        () => sessionExporter.OpenPresentation(job.FilePath),
                        "Open");

                    if (!IsJobActive(job.Generation))
                    {
                        return;
                    }

                    if (openResult.FailureReason == AiThumbnailExportFailureReason.Timeout)
                    {
                        HandleWatchdogTimeout(job.Generation, "Open");
                        return;
                    }

                    if (!openResult.Success)
                    {
                        string text = openResult.IsComUnavailable
                            ? "未检测到可用的演示软件，已切换为文字列表"
                            : "无法打开课件预览，已切换为文字列表";
                        FinishJobFailure(job, openResult.IsComUnavailable, text);
                        return;
                    }
                }

                // 5. 按动态优先级逐页导出
                while (IsJobActive(job.Generation))
                {
                    int nextPage = PickNextPageToExport(job);
                    if (nextPage <= 0)
                    {
                        break;
                    }

                    // 二次确认磁盘是否已存在，防止重复导出
                    if (!string.IsNullOrEmpty(_cacheManager.TryGetPageImagePath(job.Fingerprint, nextPage)))
                    {
                        bool shouldNotify = false;
                        lock (_sync)
                        {
                            job.ReadyPages.Add(nextPage);
                            shouldNotify = job.NotifiedReadyPages.Add(nextPage);
                        }

                        if (shouldNotify)
                        {
                            DispatchPageReady(job.Generation, nextPage);
                        }

                        continue;
                    }

                    string rawTempPath = AiThumbnailCacheManager.BuildPageTempPath(
                        _cacheManager.ConfigDir,
                        job.Fingerprint,
                        nextPage,
                        ".raw");
                    if (string.IsNullOrEmpty(rawTempPath))
                    {
                        RecordPageFailed(job, nextPage);
                        continue;
                    }

                    AiThumbnailPageExportResult pageResult;
                    try
                    {
                        pageResult = ExecuteWithWatchdog(
                            job.Generation,
                            _pageTimeoutMs,
                            () => exporter.ExportPage(job.FilePath, nextPage, rawTempPath),
                            "ExportPage");
                    }
                    catch (Exception ex)
                    {
                        pageResult = AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.ExportFailed, ex.Message);
                    }

                    if (!IsJobActive(job.Generation))
                    {
                        JsonFileHelper.TryDeleteQuietly(rawTempPath);
                        return;
                    }

                    if (pageResult.FailureReason == AiThumbnailExportFailureReason.Timeout)
                    {
                        JsonFileHelper.TryDeleteQuietly(rawTempPath);
                        HandleWatchdogTimeout(job.Generation, "ExportPage");
                        return;
                    }

                    if (pageResult.IsComUnavailable || pageResult.FailureReason == AiThumbnailExportFailureReason.OpenFailed)
                    {
                        JsonFileHelper.TryDeleteQuietly(rawTempPath);
                        string text = pageResult.IsComUnavailable
                            ? "未检测到可用的演示软件，已切换为文字列表"
                            : "无法打开课件预览，已切换为文字列表";
                        FinishJobFailure(job, pageResult.IsComUnavailable, text);
                        return;
                    }

                    if (pageResult.Success
                        && IsJobActive(job.Generation)
                        && _cacheManager.TryCommitTempPageImage(
                            job.Fingerprint,
                            nextPage,
                            rawTempPath,
                            job.PageCount,
                            activeFingerprint: job.Fingerprint))
                    {
                        AiThumbnailExportStatus progressStatus;
                        bool notifyPage = false;
                        lock (_sync)
                        {
                            if (!IsJobActiveLocked(job.Generation))
                            {
                                return;
                            }

                            job.ReadyPages.Add(nextPage);
                            notifyPage = job.NotifiedReadyPages.Add(nextPage);
                            progressStatus = BuildStatusSnapshotLocked(
                                job,
                                isExporting: true,
                                isCompleted: false,
                                shouldFallback: false,
                                isComUnavailable: false,
                                statusText: FormatProgressText(job.ReadyPages.Count, job.PageCount));
                            _statusSnapshot = progressStatus.Clone();
                        }

                        if (notifyPage)
                        {
                            DispatchPageReady(job.Generation, nextPage);
                        }

                        DispatchStatusChanged(job.Generation, progressStatus);
                    }
                    else
                    {
                        JsonFileHelper.TryDeleteQuietly(rawTempPath);
                        AiThumbnailExportStatus failPageStatus = RecordPageFailed(job, nextPage);
                        if (failPageStatus != null)
                        {
                            DispatchStatusChanged(job.Generation, failPageStatus);
                        }
                    }

                    if (_interPageSleepMs > 0 && IsJobActive(job.Generation) && PickNextPageToExport(job) > 0)
                    {
                        Thread.Sleep(_interPageSleepMs);
                    }
                }

                if (!IsJobActive(job.Generation))
                {
                    return;
                }

                bool allFailed;
                lock (_sync)
                {
                    allFailed = job.ReadyPages.Count == 0 && job.FailedPages.Count > 0;
                }

                if (allFailed)
                {
                    FinishJobFailure(job, isComUnavailable: false, statusText: "缩略图生成失败，已切换为文字列表");
                }
                else
                {
                    FinishJobSuccess(job);
                }
            }
            finally
            {
                if (sessionExporter != null)
                {
                    try
                    {
                        sessionExporter.CloseSession();
                    }
                    catch
                    {
                    }
                }

                if (createdPerJobExporter)
                {
                    var disposable = exporter as IDisposable;
                    if (disposable != null)
                    {
                        try
                        {
                            disposable.Dispose();
                        }
                        catch
                        {
                        }
                    }
                }
            }
        }

        private AiThumbnailPageExportResult ExecuteWithWatchdog(
            long generation,
            int timeoutMs,
            Func<AiThumbnailPageExportResult> operation,
            string operationName)
        {
            int state = 0; // 0: 运行中, 1: 正常结束, 2: 外部看门狗已超时
            Timer timer = null;
            try
            {
                timer = new Timer(_ =>
                {
                    if (Interlocked.CompareExchange(ref state, 2, 0) != 0)
                    {
                        return;
                    }

                    HandleWatchdogTimeout(generation, operationName);
                }, null, timeoutMs, Timeout.Infinite);

                AiThumbnailPageExportResult result = operation()
                    ?? AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.ExportFailed, "导出返回空结果");

                if (Interlocked.CompareExchange(ref state, 1, 0) != 0)
                {
                    return AiThumbnailPageExportResult.Fail(
                        AiThumbnailExportFailureReason.Timeout,
                        operationName + " 超时");
                }

                return result;
            }
            catch (Exception ex)
            {
                if (Interlocked.CompareExchange(ref state, 1, 0) != 0)
                {
                    return AiThumbnailPageExportResult.Fail(
                        AiThumbnailExportFailureReason.Timeout,
                        operationName + " 超时");
                }

                return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.ExportFailed, ex.Message);
            }
            finally
            {
                if (timer != null)
                {
                    try
                    {
                        timer.Dispose();
                    }
                    catch
                    {
                    }
                }
            }
        }

        private void HandleWatchdogTimeout(long generation, string operationName)
        {
            AiThumbnailExportStatus timeoutStatus = null;
            lock (_sync)
            {
                if (_disposed || _currentJob == null || _currentJob.Generation != generation || _generationCounter != generation)
                {
                    return;
                }

                if (_currentJob.TimedOut || _currentJob.HasFatalFailure)
                {
                    return;
                }

                _currentJob.TimedOut = true;
                _currentJob.HasFatalFailure = true;
                if (AiThumbnailCacheManager.IsValidFingerprint(_currentJob.Fingerprint))
                {
                    _timedOutFingerprints.Add(_currentJob.Fingerprint.Trim());
                }

                timeoutStatus = BuildStatusSnapshotLocked(
                    _currentJob,
                    isExporting: false,
                    isCompleted: false,
                    shouldFallback: true,
                    isComUnavailable: false,
                    statusText: string.Equals(operationName, "Open", StringComparison.Ordinal)
                        ? "打开课件超时，已停止生成缩略图"
                        : "单页缩略图导出超时，已停止生成",
                    isTimedOut: true);
                if (timeoutStatus.FailedCount == 0)
                {
                    timeoutStatus.FailedCount = 1;
                }

                _statusSnapshot = timeoutStatus.Clone();
            }

            DispatchStatusChanged(generation, timeoutStatus);
            DispatchExportFailed(generation, timeoutStatus);
        }

        private void FinishJobSuccess(ExportJob job)
        {
            if (!IsJobActive(job.Generation))
            {
                return;
            }

            _cacheManager.TouchDeck(job.Fingerprint, job.PageCount, activeFingerprint: job.Fingerprint);

            AiThumbnailExportStatus completedStatus = null;
            lock (_sync)
            {
                if (!IsJobActiveLocked(job.Generation))
                {
                    return;
                }

                job.IsCompleted = true;
                completedStatus = BuildStatusSnapshotLocked(
                    job,
                    isExporting: false,
                    isCompleted: true,
                    shouldFallback: false,
                    isComUnavailable: false,
                    statusText: FormatCompletedText(job.ReadyPages.Count, job.PageCount));
                _statusSnapshot = completedStatus.Clone();
            }

            DispatchStatusChanged(job.Generation, completedStatus);
            DispatchExportCompleted(job.Generation, completedStatus);
        }

        private void FinishJobFailure(ExportJob job, bool isComUnavailable, string statusText)
        {
            AiThumbnailExportStatus failedStatus = null;
            lock (_sync)
            {
                if (!IsJobActiveLocked(job.Generation) || job.TimedOut)
                {
                    return;
                }

                job.HasFatalFailure = true;
                job.IsComUnavailable = isComUnavailable;
                job.IsCompleted = false;

                bool shouldFallback = job.ReadyPages.Count == 0;
                failedStatus = BuildStatusSnapshotLocked(
                    job,
                    isExporting: false,
                    isCompleted: false,
                    shouldFallback: shouldFallback,
                    isComUnavailable: isComUnavailable,
                    statusText: statusText);
                _statusSnapshot = failedStatus.Clone();
            }

            DispatchStatusChanged(job.Generation, failedStatus);
            DispatchExportFailed(job.Generation, failedStatus);
        }

        private AiThumbnailExportStatus RecordPageFailed(ExportJob job, int pageNumber)
        {
            lock (_sync)
            {
                if (!IsJobActiveLocked(job.Generation))
                {
                    return null;
                }

                job.FailedPages.Add(pageNumber);
                AiThumbnailExportStatus status = BuildStatusSnapshotLocked(
                    job,
                    isExporting: true,
                    isCompleted: false,
                    shouldFallback: false,
                    isComUnavailable: false,
                    statusText: FormatProgressText(job.ReadyPages.Count, job.PageCount));
                _statusSnapshot = status.Clone();
                return status;
            }
        }

        private int PickNextPageToExport(ExportJob job)
        {
            lock (_sync)
            {
                if (!IsJobActiveLocked(job.Generation))
                {
                    return 0;
                }

                var excluded = new HashSet<int>(job.ReadyPages);
                foreach (int failed in job.FailedPages)
                {
                    excluded.Add(failed);
                }

                List<int> queue = BuildExportQueue(job.PageCount, job.PriorityPage, excluded);
                return queue.Count > 0 ? queue[0] : 0;
            }
        }

        private bool HasPendingPagesInWindowLocked(ExportJob job)
        {
            int minPage;
            int maxPage;
            ResolveTargetBounds(job.PageCount, job.PriorityPage, out minPage, out maxPage);
            for (int p = minPage; p <= maxPage; p++)
            {
                if (!job.ReadyPages.Contains(p) && !job.FailedPages.Contains(p))
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasMissingPagesOnDisk(ExportJob job)
        {
            List<int> onDisk = _cacheManager.GetCachedPages(job.Fingerprint, touchDeck: false);
            var diskSet = new HashSet<int>(onDisk);
            for (int p = 1; p <= job.PageCount; p++)
            {
                if (!diskSet.Contains(p) && !job.FailedPages.Contains(p))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsJobActive(long generation)
        {
            lock (_sync)
            {
                return IsJobActiveLocked(generation);
            }
        }

        private bool IsJobActiveLocked(long generation)
        {
            return !_disposed
                && _generationCounter == generation
                && _currentJob != null
                && _currentJob.Generation == generation
                && !_currentJob.HasFatalFailure
                && !_currentJob.TimedOut;
        }

        private void DispatchPageReady(long generation, int pageNumber)
        {
            DispatchToUi(generation, () =>
            {
                Action<int> handler = PageReady;
                if (handler != null)
                {
                    handler(pageNumber);
                }
            }, requireActiveJob: true);
        }

        private void DispatchStatusChanged(long generation, AiThumbnailExportStatus status)
        {
            if (status == null)
            {
                return;
            }

            AiThumbnailExportStatus copy = status.Clone();
            bool requireActiveJob = copy.IsExporting || copy.IsCompleted;
            DispatchToUi(generation, () =>
            {
                Action<AiThumbnailExportStatus> handler = StatusChanged;
                if (handler != null)
                {
                    handler(copy);
                }
            }, requireActiveJob: requireActiveJob);
        }

        private void DispatchExportCompleted(long generation, AiThumbnailExportStatus status)
        {
            if (status == null)
            {
                return;
            }

            AiThumbnailExportStatus copy = status.Clone();
            DispatchToUi(generation, () =>
            {
                Action<AiThumbnailExportStatus> handler = ExportCompleted;
                if (handler != null)
                {
                    handler(copy);
                }
            }, requireActiveJob: true);
        }

        private void DispatchExportFailed(long generation, AiThumbnailExportStatus status)
        {
            if (status == null)
            {
                return;
            }

            AiThumbnailExportStatus copy = status.Clone();
            DispatchToUi(generation, () =>
            {
                Action<AiThumbnailExportStatus> handler = ExportFailed;
                if (handler != null)
                {
                    handler(copy);
                }
            }, requireActiveJob: false);
        }

        private void DispatchToUi(long generation, Action callback, bool requireActiveJob)
        {
            if (callback == null || !CanDispatchForGeneration(generation, requireActiveJob))
            {
                return;
            }

            try
            {
                _uiDispatcher(() =>
                {
                    if (!CanDispatchForGeneration(generation, requireActiveJob))
                    {
                        return;
                    }

                    callback();
                });
            }
            catch
            {
                // 窗体销毁阶段忽略跨线程投递异常
            }
        }

        private bool CanDispatchForGeneration(long generation, bool requireActiveJob)
        {
            return requireActiveJob ? IsJobActive(generation) : IsCurrentGeneration(generation);
        }

        private bool IsCurrentGeneration(long generation)
        {
            lock (_sync)
            {
                return !_disposed && _generationCounter == generation;
            }
        }

        private static AiThumbnailExportStatus BuildStatusSnapshotLocked(
            ExportJob job,
            bool isExporting,
            bool isCompleted,
            bool shouldFallback,
            bool isComUnavailable,
            string statusText,
            bool isTimedOut = false)
        {
            return new AiThumbnailExportStatus
            {
                Generation = job.Generation,
                Fingerprint = job.Fingerprint,
                TotalPages = job.PageCount,
                ReadyCount = job.ReadyPages.Count,
                FailedCount = job.FailedPages.Count,
                IsExporting = isExporting,
                IsCompleted = isCompleted,
                ShouldFallbackToTextList = shouldFallback,
                IsComUnavailable = isComUnavailable,
                IsTimedOut = isTimedOut,
                StatusText = statusText ?? string.Empty
            };
        }

        private static bool IsSameDeck(ExportJob job, string filePath, string fingerprint, int pageCount)
        {
            return job != null
                && job.PageCount == pageCount
                && string.Equals(job.Fingerprint, fingerprint, StringComparison.OrdinalIgnoreCase)
                && string.Equals(job.FilePath, filePath, StringComparison.OrdinalIgnoreCase);
        }

        private static void ResolveTargetBounds(int pageCount, int priorityPage, out int minPage, out int maxPage)
        {
            if (pageCount > LargeDeckThreshold)
            {
                minPage = Math.Max(1, priorityPage - LargeDeckWindowRadius);
                maxPage = Math.Min(pageCount, priorityPage + LargeDeckWindowRadius);
            }
            else
            {
                minPage = 1;
                maxPage = pageCount;
            }
        }

        private static void TryAddQueuePage(
            List<int> queue,
            int page,
            int minPage,
            int maxPage,
            ICollection<int> excludedPages)
        {
            if (page < minPage || page > maxPage)
            {
                return;
            }

            if (excludedPages != null && excludedPages.Contains(page))
            {
                return;
            }

            queue.Add(page);
        }

        private static void OrderPagesForNotification(List<int> pages, int pageCount, int priorityPage)
        {
            if (pages == null || pages.Count <= 1)
            {
                return;
            }

            int clamped = ClampPage(priorityPage, pageCount);
            pages.Sort((a, b) =>
            {
                int da = Math.Abs(a - clamped);
                int db = Math.Abs(b - clamped);
                int cmp = da.CompareTo(db);
                return cmp != 0 ? cmp : a.CompareTo(b);
            });
        }

        private static string FormatProgressText(int readyCount, int totalPages)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "正在生成缩略图 {0} / {1}",
                readyCount,
                totalPages);
        }

        private static string FormatCompletedText(int readyCount, int totalPages)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "缩略图已就绪 {0} / {1}",
                readyCount,
                totalPages);
        }

        private static Action<Action> CreateSyncContextDispatcher(SynchronizationContext syncContext)
        {
            if (syncContext == null)
            {
                return null;
            }

            return action =>
            {
                if (action != null)
                {
                    syncContext.Post(_ => action(), null);
                }
            };
        }
    }
}
