// 递归补扫用户桌面、公共桌面、下载与文档目录中的课件文件并串行低优先级入队（带深度/属性/路径排除与条目上限边界）
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent
{
    public sealed class UserFolderSweeper : IDisposable
    {
        public const int MaxDepth = 6;
        public const int MaxVisitedEntries = 20000;
        public const int MaxEnqueuedCandidates = 5000;

        internal sealed class ScanRootEntry
        {
            public string Label { get; set; }
            public string Path { get; set; }
            public bool IsDesktopRoot { get; set; }
            public bool IsChatRoot { get; set; }
        }

        internal sealed class RootSweepStats
        {
            public string Label { get; set; }
            public string RootPath { get; set; }
            public int ScannedFiles { get; set; }
            public int EnqueuedFiles { get; set; }
            public int SkippedEntries { get; set; }
            public int SkippedUnclassifiedFiles { get; set; }
        }

        internal sealed class SweepSummary
        {
            public List<RootSweepStats> Roots { get; set; }
            public int TotalVisitedEntries { get; set; }
            public int TotalScannedFiles { get; set; }
            public int TotalEnqueuedFiles { get; set; }
            public int TotalPreviewCandidates { get; set; }
            public int TotalSkippedEntries { get; set; }
            public int TotalSkippedUnclassifiedFiles { get; set; }
            public bool HasClassificationGuardrail { get; set; }
            public bool VisitedLimitReached { get; set; }
            public bool EnqueuedLimitReached { get; set; }
            public bool SkippedBecauseReentrant { get; set; }
        }

        private readonly AppConfig _config;
        private readonly Func<string, bool> _enqueueMoveFunc;
        private readonly Func<string, bool> _enqueueChatCopyFunc;
        private readonly IEnumerable<ScanRootEntry> _rootsOverride;
        private readonly string _appDirectoryOverride;
        private readonly Func<Environment.SpecialFolder, string> _folderProvider;
        private readonly Func<IEnumerable<ScanRootEntry>> _extraRootsProvider;
        private readonly Func<DateTime> _nowProvider;
        private readonly Action _onDesktop24HourFileEnqueued;
        private readonly int _maxDepth;
        private readonly int _maxVisitedEntries;
        private readonly int _maxEnqueuedCandidates;
        private readonly object _threadLock = new object();

        private Thread _activeThread;
        private int _isSweeping;
        private volatile bool _disposed;

        public UserFolderSweeper(AppConfig config, Func<string, bool> enqueueMoveFunc)
            : this(config, enqueueMoveFunc, null, null, null, null, MaxDepth, MaxVisitedEntries, MaxEnqueuedCandidates)
        {
        }

        public UserFolderSweeper(AppConfig config, Func<string, bool> enqueueMoveFunc, Func<string, bool> enqueueChatCopyFunc)
            : this(config, enqueueMoveFunc, null, null, null, null, MaxDepth, MaxVisitedEntries, MaxEnqueuedCandidates, null, null, enqueueChatCopyFunc)
        {
        }

        internal UserFolderSweeper(
            AppConfig config,
            Func<string, bool> enqueueMoveFunc,
            IEnumerable<ScanRootEntry> rootsOverride,
            string appDirectoryOverride,
            Func<Environment.SpecialFolder, string> folderProvider,
            int maxDepth,
            int maxVisitedEntries,
            int maxEnqueuedCandidates)
            : this(config, enqueueMoveFunc, rootsOverride, appDirectoryOverride, folderProvider, null, maxDepth, maxVisitedEntries, maxEnqueuedCandidates)
        {
        }

        internal UserFolderSweeper(
            AppConfig config,
            Func<string, bool> enqueueMoveFunc,
            IEnumerable<ScanRootEntry> rootsOverride,
            string appDirectoryOverride,
            Func<Environment.SpecialFolder, string> folderProvider,
            Func<IEnumerable<ScanRootEntry>> extraRootsProvider,
            int maxDepth,
            int maxVisitedEntries,
            int maxEnqueuedCandidates)
            : this(
                config,
                enqueueMoveFunc,
                rootsOverride,
                appDirectoryOverride,
                folderProvider,
                extraRootsProvider,
                maxDepth,
                maxVisitedEntries,
                maxEnqueuedCandidates,
                null,
                null,
                null)
        {
        }

        internal UserFolderSweeper(
            AppConfig config,
            Func<string, bool> enqueueMoveFunc,
            IEnumerable<ScanRootEntry> rootsOverride,
            string appDirectoryOverride,
            Func<Environment.SpecialFolder, string> folderProvider,
            Func<IEnumerable<ScanRootEntry>> extraRootsProvider,
            int maxDepth,
            int maxVisitedEntries,
            int maxEnqueuedCandidates,
            Func<DateTime> nowProvider,
            Action onDesktop24HourFileEnqueued,
            Func<string, bool> enqueueChatCopyFunc = null)
        {
            _config = config ?? new AppConfig();
            _enqueueMoveFunc = enqueueMoveFunc ?? (_ => false);
            _enqueueChatCopyFunc = enqueueChatCopyFunc;
            _rootsOverride = rootsOverride;
            _appDirectoryOverride = appDirectoryOverride;
            _folderProvider = folderProvider ?? SafeGetSpecialFolder;
            _extraRootsProvider = extraRootsProvider;
            _nowProvider = nowProvider ?? (() => DateTime.Now);
            _onDesktop24HourFileEnqueued = onDesktop24HourFileEnqueued;
            _maxDepth = Math.Max(0, maxDepth);
            _maxVisitedEntries = Math.Max(1, maxVisitedEntries);
            _maxEnqueuedCandidates = Math.Max(1, maxEnqueuedCandidates);
        }

        internal bool IsSweeping
        {
            get { return Volatile.Read(ref _isSweeping) != 0; }
        }

        public bool StartBackgroundSweep()
        {
            if (_disposed)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _isSweeping, 1, 0) != 0)
            {
                AgentLog.Info("UserFolderSweeper 正在补扫中，跳过重复触发");
                return false;
            }

            try
            {
                var thread = new Thread(BackgroundSweepWorker)
                {
                    Name = "SlideKeeper.UserFolderSweeper",
                    IsBackground = true,
                    Priority = ThreadPriority.BelowNormal
                };

                lock (_threadLock)
                {
                    if (_disposed)
                    {
                        Interlocked.Exchange(ref _isSweeping, 0);
                        return false;
                    }

                    _activeThread = thread;
                }

                thread.Start();
                return true;
            }
            catch (Exception ex)
            {
                lock (_threadLock)
                {
                    _activeThread = null;
                }

                Interlocked.Exchange(ref _isSweeping, 0);
                AgentLog.Error("启动 UserFolderSweeper 后台线程失败", ex);
                return false;
            }
        }

        public int SweepNow()
        {
            SweepSummary summary = SweepWithSummary();
            return summary != null ? summary.TotalEnqueuedFiles : 0;
        }

        internal SweepSummary SweepWithSummary()
        {
            if (_disposed)
            {
                return SweepPathHelper.CreateEmptySummary(false);
            }

            if (Interlocked.CompareExchange(ref _isSweeping, 1, 0) != 0)
            {
                AgentLog.Info("UserFolderSweeper 正在补扫中，跳过重复触发");
                return SweepPathHelper.CreateEmptySummary(true);
            }

            try
            {
                return ExecuteSweepCore();
            }
            finally
            {
                Interlocked.Exchange(ref _isSweeping, 0);
            }
        }

        internal List<ScanRootEntry> GetEffectiveScanRoots()
        {
            string appDir = !string.IsNullOrWhiteSpace(_appDirectoryOverride)
                ? _appDirectoryOverride
                : AppDomain.CurrentDomain.BaseDirectory;
            List<string> excludedDirs = BuildExcludedDirectories(_config.LibraryRoot, appDir);

            return _rootsOverride != null
                ? SweepPathHelper.FilterAndDeduplicateRoots(_rootsOverride, Directory.Exists, excludedDirs)
                : ResolveScanRoots(_folderProvider, Directory.Exists, excludedDirs);
        }

        private List<ScanRootEntry> ResolveSweepExecutionRoots(IReadOnlyList<string> excludedDirs)
        {
            if (_rootsOverride != null)
            {
                return SweepPathHelper.FilterAndDeduplicateRoots(_rootsOverride, Directory.Exists, excludedDirs);
            }

            List<ScanRootEntry> userRoots = ResolveScanRoots(_folderProvider, Directory.Exists, excludedDirs);
            if (_extraRootsProvider == null)
            {
                return userRoots;
            }

            IEnumerable<ScanRootEntry> extraRaw = null;
            try
            {
                extraRaw = _extraRootsProvider();
            }
            catch
            {
                extraRaw = null;
            }

            if (extraRaw == null)
            {
                return userRoots;
            }

            // 将 QQ/微信探测目录置于「文档」之前（优先于大文档树被条目上限截断，且以 depth=0 扫清按月深层子目录）
            var combined = new List<ScanRootEntry>();
            ScanRootEntry docsEntry = null;
            for (int i = 0; i < userRoots.Count; i++)
            {
                if (string.Equals(userRoots[i].Label, "文档", StringComparison.Ordinal))
                {
                    docsEntry = userRoots[i];
                }
                else
                {
                    combined.Add(userRoots[i]);
                }
            }

            foreach (ScanRootEntry extra in extraRaw)
            {
                if (extra != null)
                {
                    combined.Add(new ScanRootEntry
                    {
                        Label = extra.Label,
                        Path = extra.Path,
                        IsDesktopRoot = false,
                        IsChatRoot = true
                    });
                }
            }

            if (docsEntry != null)
            {
                combined.Add(docsEntry);
            }

            return SweepPathHelper.FilterAndDeduplicateRoots(combined, Directory.Exists, excludedDirs);
        }

        internal static List<ScanRootEntry> ResolveDefaultScanRoots(IEnumerable<string> excludedPaths = null)
        {
            return ResolveScanRoots(SafeGetSpecialFolder, Directory.Exists, excludedPaths);
        }

        internal static List<ScanRootEntry> ResolveScanRoots(
            Func<Environment.SpecialFolder, string> folderProvider,
            Func<string, bool> directoryExists,
            IEnumerable<string> excludedPaths = null)
        {
            Func<Environment.SpecialFolder, string> effectiveProvider = folderProvider ?? SafeGetSpecialFolder;
            Func<string, bool> effectiveExists = directoryExists ?? Directory.Exists;
            List<string> normalizedExclusions = SweepPathHelper.NormalizeExclusionList(excludedPaths);

            var candidates = new List<ScanRootEntry>
            {
                new ScanRootEntry
                {
                    Label = "桌面",
                    Path = TryGetFolderPath(effectiveProvider, Environment.SpecialFolder.Desktop),
                    IsDesktopRoot = true
                },
                new ScanRootEntry
                {
                    Label = "公共桌面",
                    Path = TryGetFolderPath(effectiveProvider, Environment.SpecialFolder.CommonDesktopDirectory),
                    IsDesktopRoot = true
                },
                new ScanRootEntry
                {
                    Label = "下载",
                    Path = BuildDownloadsPath(TryGetFolderPath(effectiveProvider, Environment.SpecialFolder.UserProfile))
                },
                new ScanRootEntry
                {
                    Label = "文档",
                    Path = TryGetFolderPath(effectiveProvider, Environment.SpecialFolder.MyDocuments)
                }
            };

            return SweepPathHelper.FilterAndDeduplicateRoots(candidates, effectiveExists, normalizedExclusions);
        }

        internal static string BuildDownloadsPath(string userProfilePath)
        {
            if (string.IsNullOrWhiteSpace(userProfilePath))
            {
                return string.Empty;
            }

            string normalizedProfile = NormalizeDirectoryPath(userProfilePath);
            if (string.IsNullOrWhiteSpace(normalizedProfile))
            {
                return string.Empty;
            }

            char sep = SweepPathHelper.DetectPreferredSeparator(normalizedProfile);
            if (normalizedProfile[normalizedProfile.Length - 1] == '\\'
                || normalizedProfile[normalizedProfile.Length - 1] == '/')
            {
                return normalizedProfile + "Downloads";
            }

            return normalizedProfile + sep + "Downloads";
        }

        internal static List<string> BuildExcludedDirectories(string libraryRoot, string appDirectory)
        {
            return SweepPathHelper.BuildExcludedDirectories(libraryRoot, appDirectory);
        }

        internal static bool ShouldEnterDirectoryAttributes(FileAttributes attributes)
        {
            return SweepPathHelper.ShouldEnterDirectoryAttributes(attributes);
        }

        internal static bool IsExcludedDirectory(string candidateDir, IReadOnlyList<string> excludedDirs)
        {
            return SweepPathHelper.IsExcludedDirectory(candidateDir, excludedDirs);
        }

        internal static bool IsPathEqualOrSubtree(string candidateDir, string excludedRoot)
        {
            return SweepPathHelper.IsPathEqualOrSubtree(candidateDir, excludedRoot);
        }

        internal static string NormalizeDirectoryPath(string rawPath)
        {
            return SweepPathHelper.NormalizeDirectoryPath(rawPath);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            Thread threadToJoin;
            lock (_threadLock)
            {
                threadToJoin = _activeThread;
            }

            if (threadToJoin != null && threadToJoin.IsAlive && Thread.CurrentThread != threadToJoin)
            {
                try
                {
                    threadToJoin.Join(1000);
                }
                catch
                {
                    // 释放阶段等待后台线程结束异常忽略
                }
            }
        }

        private void BackgroundSweepWorker()
        {
            try
            {
                ExecuteSweepCore();
            }
            catch (Exception ex)
            {
                AgentLog.Error("UserFolderSweeper 后台补扫异常", ex);
            }
            finally
            {
                lock (_threadLock)
                {
                    _activeThread = null;
                }

                Interlocked.Exchange(ref _isSweeping, 0);
            }
        }

        private SweepSummary ExecuteSweepCore()
        {
            SweepSummary summary = SweepPathHelper.CreateEmptySummary(false);

            try
            {
                string appDir = !string.IsNullOrWhiteSpace(_appDirectoryOverride)
                    ? _appDirectoryOverride
                    : AppDomain.CurrentDomain.BaseDirectory;
                List<string> excludedDirs = BuildExcludedDirectories(_config.LibraryRoot, appDir);

                List<ScanRootEntry> roots = ResolveSweepExecutionRoots(excludedDirs);
                List<string> nonChatExcludedDirs = BuildNonChatExcludedDirectories(excludedDirs, roots);

                summary = SweepPathHelper.ExecuteSweep(new SweepPathHelper.TraversalOptions
                {
                    SweeperName = "UserFolderSweeper",
                    Config = _config,
                    EnqueueMoveFunc = _enqueueMoveFunc,
                    EnqueueChatCopyFunc = _enqueueChatCopyFunc ?? _enqueueMoveFunc,
                    PreEnqueuePredicateSelector = SelectPreEnqueuePredicate,
                    RootExcludedDirsSelector = root => (root != null && root.IsChatRoot) ? excludedDirs : nonChatExcludedDirs,
                    Roots = roots,
                    ExcludedDirs = excludedDirs,
                    ShouldSkipDirectoryName = null,
                    IsDisposed = () => _disposed,
                    OnFileEnqueued = OnSweepFileEnqueued,
                    MaxDepth = _maxDepth,
                    MaxVisitedEntries = _maxVisitedEntries,
                    MaxEnqueuedCandidates = _maxEnqueuedCandidates
                });

                AgentLog.Info(SweepPathHelper.FormatSummaryLogLine("UserFolderSweeper", summary));
            }
            catch (Exception ex)
            {
                AgentLog.Error("UserFolderSweeper 执行补扫失败", ex);
            }

            return summary;
        }

        private static List<string> BuildNonChatExcludedDirectories(
            IReadOnlyList<string> baseExcludedDirs,
            IReadOnlyList<ScanRootEntry> roots)
        {
            var combined = new List<string>();
            if (baseExcludedDirs != null)
            {
                combined.AddRange(baseExcludedDirs);
            }

            bool hasChatRoot = false;
            if (roots != null)
            {
                for (int i = 0; i < roots.Count; i++)
                {
                    ScanRootEntry root = roots[i];
                    if (root != null && root.IsChatRoot && !string.IsNullOrWhiteSpace(root.Path))
                    {
                        combined.Add(root.Path);
                        hasChatRoot = true;
                    }
                }
            }

            return hasChatRoot
                ? SweepPathHelper.NormalizeExclusionList(combined)
                : new List<string>(baseExcludedDirs ?? (IReadOnlyList<string>)new string[0]);
        }

        private Func<string, bool> SelectPreEnqueuePredicate(ScanRootEntry root)
        {
            if (IsDesktopRootEntry(root))
            {
                return ShouldEnqueueDesktopCandidate;
            }

            return null;
        }

        internal static bool IsDesktopRootEntry(ScanRootEntry root)
        {
            if (root == null)
            {
                return false;
            }

            return root.IsDesktopRoot
                || string.Equals(root.Label, "桌面", StringComparison.Ordinal)
                || string.Equals(root.Label, "公共桌面", StringComparison.Ordinal);
        }

        private bool ShouldEnqueueDesktopCandidate(string filePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                {
                    return false;
                }

                DateTime lastWrite = File.GetLastWriteTime(filePath);
                DateTime now = _nowProvider();
                TimeSpan sweepTime = DesktopSweeper.ParseSweepTime(_config.DesktopDailySweepTime);
                return DesktopSweeper.ShouldSweep(lastWrite, now, _config.DesktopDelayHours, sweepTime);
            }
            catch
            {
                return false;
            }
        }

        private void OnSweepFileEnqueued(string rootLabel, string filePath)
        {
            if (_onDesktop24HourFileEnqueued == null || string.IsNullOrWhiteSpace(filePath))
            {
                return;
            }

            if (!string.Equals(rootLabel, "桌面", StringComparison.Ordinal)
                && !string.Equals(rootLabel, "公共桌面", StringComparison.Ordinal))
            {
                return;
            }

            try
            {
                if (!File.Exists(filePath))
                {
                    return;
                }

                DateTime lastWrite = File.GetLastWriteTime(filePath);
                if (DesktopSweeper.IsOverdueByDelayHours(lastWrite, _nowProvider(), _config.DesktopDelayHours))
                {
                    _onDesktop24HourFileEnqueued();
                }
            }
            catch
            {
                // 单文件提示检测失败不影响主流程
            }
        }

        private static string TryGetFolderPath(Func<Environment.SpecialFolder, string> provider, Environment.SpecialFolder folder)
        {
            try
            {
                string path = provider(folder);
                return string.IsNullOrWhiteSpace(path) ? string.Empty : path.Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string SafeGetSpecialFolder(Environment.SpecialFolder folder)
        {
            try
            {
                return Environment.GetFolderPath(folder);
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
