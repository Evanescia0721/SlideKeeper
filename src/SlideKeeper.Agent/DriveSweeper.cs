// 非系统固定盘全盘安全扫描器：BFS 迭代遍历（最大深度 5、黑名单目录/点目录/属性跳过、单目录异常隔离、BelowNormal 后台串行入队，入队前经 ClassifierEngine 按文件名预判护栏）
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent
{
    public sealed class DriveSweeper : IDisposable
    {
        public const int MaxDepth = 5;
        public const int MaxVisitedEntries = 20000;
        public const int MaxEnqueuedCandidates = 5000;

        private static readonly string[] BlacklistedDirectoryNameList =
        {
            "$RECYCLE.BIN",
            "System Volume Information",
            "Windows",
            "Program Files",
            "Program Files (x86)",
            "ProgramData",
            "Recovery",
            "WeChat Files",
            "xwechat_files",
            "Tencent Files"
        };

        private static readonly HashSet<string> BlacklistedDirectoryNames = new HashSet<string>(
            BlacklistedDirectoryNameList,
            StringComparer.OrdinalIgnoreCase);

        internal sealed class DriveProbeInfo
        {
            public string RootPath { get; set; }
            public DriveType DriveType { get; set; }
            public bool IsReady { get; set; }
        }

        private static readonly Lazy<ClassifierEngine> DefaultClassifier = new Lazy<ClassifierEngine>(
            () => new ClassifierEngine(ConfigManager.LoadOrCreateDefaults(null).Rules, null));

        private readonly AppConfig _config;
        private readonly Func<string, bool> _enqueueMoveFunc;
        private readonly IEnumerable<string> _rootsOverride;
        private readonly string _appDirectoryOverride;
        private readonly Func<IEnumerable<DriveProbeInfo>> _drivesProvider;
        private readonly string _systemDriveRootOverride;
        private readonly Func<string, IEnumerable<string>> _enumerateFiles;
        private readonly Func<string, IEnumerable<string>> _enumerateDirectories;
        private readonly Func<string, FileAttributes> _getAttributes;
        private readonly Func<string, long?> _getFileSize;
        private readonly Func<string, bool> _directoryExists;
        private readonly int _maxDepth;
        private readonly int _maxVisitedEntries;
        private readonly int _maxEnqueuedCandidates;
        private readonly Func<ClassifierEngine> _classifierProvider;
        private readonly Func<IEnumerable<string>> _extraExcludedDirsProvider;
        private readonly object _threadLock = new object();

        private Thread _activeThread;
        private int _isSweeping;
        private volatile bool _disposed;
        private volatile bool _driveSweepConfirmedOverride;

        public event Action<int> PreviewGenerated;

        public DriveSweeper(AppConfig config, Func<string, bool> enqueueMoveFunc)
            : this(config, enqueueMoveFunc, null, null, null, null, null, null, null, null, null, MaxDepth, MaxVisitedEntries, MaxEnqueuedCandidates, null)
        {
        }

        public DriveSweeper(AppConfig config, ClassifierEngine classifier, Func<string, bool> enqueueMoveFunc)
            : this(
                config,
                enqueueMoveFunc,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                MaxDepth,
                MaxVisitedEntries,
                MaxEnqueuedCandidates,
                classifier != null ? (() => classifier) : (Func<ClassifierEngine>)null)
        {
        }

        internal DriveSweeper(
            AppConfig config,
            Func<string, bool> enqueueMoveFunc,
            IEnumerable<string> rootsOverride,
            string appDirectoryOverride,
            Func<IEnumerable<DriveProbeInfo>> drivesProvider,
            string systemDriveRootOverride,
            Func<string, IEnumerable<string>> enumerateFiles,
            Func<string, IEnumerable<string>> enumerateDirectories,
            Func<string, FileAttributes> getAttributes,
            Func<string, long?> getFileSize,
            Func<string, bool> directoryExists,
            int maxDepth,
            int maxVisitedEntries,
            int maxEnqueuedCandidates)
            : this(
                config,
                enqueueMoveFunc,
                rootsOverride,
                appDirectoryOverride,
                drivesProvider,
                systemDriveRootOverride,
                enumerateFiles,
                enumerateDirectories,
                getAttributes,
                getFileSize,
                directoryExists,
                maxDepth,
                maxVisitedEntries,
                maxEnqueuedCandidates,
                null)
        {
        }

        internal DriveSweeper(
            AppConfig config,
            Func<string, bool> enqueueMoveFunc,
            IEnumerable<string> rootsOverride,
            string appDirectoryOverride,
            Func<IEnumerable<DriveProbeInfo>> drivesProvider,
            string systemDriveRootOverride,
            Func<string, IEnumerable<string>> enumerateFiles,
            Func<string, IEnumerable<string>> enumerateDirectories,
            Func<string, FileAttributes> getAttributes,
            Func<string, long?> getFileSize,
            Func<string, bool> directoryExists,
            int maxDepth,
            int maxVisitedEntries,
            int maxEnqueuedCandidates,
            Func<ClassifierEngine> classifierProvider,
            Func<IEnumerable<string>> extraExcludedDirsProvider = null)
        {
            _config = config ?? new AppConfig();
            _enqueueMoveFunc = enqueueMoveFunc ?? (_ => false);
            _rootsOverride = rootsOverride;
            _appDirectoryOverride = appDirectoryOverride;
            _drivesProvider = drivesProvider ?? EnumerateSystemDrives;
            _systemDriveRootOverride = systemDriveRootOverride;
            _enumerateFiles = enumerateFiles;
            _enumerateDirectories = enumerateDirectories;
            _getAttributes = getAttributes;
            _getFileSize = getFileSize;
            _directoryExists = directoryExists ?? Directory.Exists;
            _maxDepth = Math.Max(0, maxDepth);
            _maxVisitedEntries = Math.Max(1, maxVisitedEntries);
            _maxEnqueuedCandidates = Math.Max(1, maxEnqueuedCandidates);
            _classifierProvider = classifierProvider;
            _extraExcludedDirsProvider = extraExcludedDirsProvider;
        }

        internal bool IsSweeping
        {
            get { return Volatile.Read(ref _isSweeping) != 0; }
        }

        public bool StartBackgroundSweep()
        {
            if (_disposed || !_config.EnableDriveSweep)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _isSweeping, 1, 0) != 0)
            {
                AgentLog.Info("DriveSweeper 正在扫描中，跳过重复触发");
                return false;
            }

            try
            {
                var thread = new Thread(BackgroundSweepWorker)
                {
                    Name = "SlideKeeper.DriveSweeper",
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
                AgentLog.Error("启动 DriveSweeper 后台线程失败", ex);
                return false;
            }
        }

        public int SweepNow()
        {
            UserFolderSweeper.SweepSummary summary = SweepWithSummary();
            return summary != null ? summary.TotalEnqueuedFiles : 0;
        }

        internal UserFolderSweeper.SweepSummary SweepWithSummary()
        {
            if (_disposed || !_config.EnableDriveSweep)
            {
                return SweepPathHelper.CreateEmptySummary(false);
            }

            if (Interlocked.CompareExchange(ref _isSweeping, 1, 0) != 0)
            {
                AgentLog.Info("DriveSweeper 正在扫描中，跳过重复触发");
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

        internal List<UserFolderSweeper.ScanRootEntry> GetEffectiveScanRoots()
        {
            List<string> excludedDirs = BuildExcludedSubtrees();
            return ResolveEffectiveRoots(excludedDirs);
        }

        internal List<string> GetExcludedSubtrees()
        {
            return BuildExcludedSubtrees();
        }

        internal static string GetBlacklistedDirectoryNamesSummary()
        {
            return string.Join(", ", BlacklistedDirectoryNameList);
        }

        private List<string> BuildExcludedSubtrees()
        {
            string appDir = !string.IsNullOrWhiteSpace(_appDirectoryOverride)
                ? _appDirectoryOverride
                : AppDomain.CurrentDomain.BaseDirectory;

            var rawExclusions = new List<string>();
            if (_config != null && !string.IsNullOrWhiteSpace(_config.LibraryRoot))
            {
                rawExclusions.Add(_config.LibraryRoot);
            }

            if (!string.IsNullOrWhiteSpace(appDir))
            {
                rawExclusions.Add(appDir);
            }

            if (_extraExcludedDirsProvider != null)
            {
                try
                {
                    IEnumerable<string> extra = _extraExcludedDirsProvider();
                    if (extra != null)
                    {
                        foreach (string path in extra)
                        {
                            if (!string.IsNullOrWhiteSpace(path))
                            {
                                rawExclusions.Add(path);
                            }
                        }
                    }
                }
                catch
                {
                    // 聊天存储根发现异常时保留基础排除名单，不报错、不阻断全盘扫描
                }
            }

            return SweepPathHelper.NormalizeExclusionList(rawExclusions);
        }

        internal static bool IsBlacklistedDirectoryName(string dirPath)
        {
            string dirName = SweepPathHelper.ExtractDirectoryName(dirPath);
            if (string.IsNullOrEmpty(dirName))
            {
                return false;
            }

            if (dirName.StartsWith(".", StringComparison.Ordinal))
            {
                return true;
            }

            return BlacklistedDirectoryNames.Contains(dirName);
        }

        internal static string ResolveSystemDriveRoot(string systemDirectoryOverride = null)
        {
            string candidate = systemDirectoryOverride;
            if (string.IsNullOrWhiteSpace(candidate))
            {
                try
                {
                    candidate = Environment.SystemDirectory;
                }
                catch
                {
                    candidate = string.Empty;
                }
            }

            if (string.IsNullOrWhiteSpace(candidate))
            {
                try
                {
                    candidate = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                }
                catch
                {
                    candidate = string.Empty;
                }
            }

            if (string.IsNullOrWhiteSpace(candidate))
            {
                try
                {
                    candidate = Environment.GetEnvironmentVariable("SystemDrive");
                }
                catch
                {
                    candidate = string.Empty;
                }
            }

            return ExtractDriveRoot(candidate);
        }

        internal static List<UserFolderSweeper.ScanRootEntry> ResolveNonSystemFixedDriveRoots(
            Func<IEnumerable<DriveProbeInfo>> drivesProvider,
            string systemDriveRoot,
            Func<string, bool> directoryExists,
            IReadOnlyList<string> excludedDirs)
        {
            var candidates = new List<UserFolderSweeper.ScanRootEntry>();
            string normalizedSystemRoot = ExtractDriveRoot(systemDriveRoot);

            if (drivesProvider != null)
            {
                IEnumerable<DriveProbeInfo> drives;
                try
                {
                    drives = drivesProvider();
                }
                catch
                {
                    drives = null;
                }

                if (drives != null)
                {
                    foreach (DriveProbeInfo drive in drives)
                    {
                        if (drive == null || drive.DriveType != DriveType.Fixed || !drive.IsReady || string.IsNullOrWhiteSpace(drive.RootPath))
                        {
                            continue;
                        }

                        string normalizedRoot = SweepPathHelper.NormalizeDirectoryPath(drive.RootPath);
                        if (string.IsNullOrEmpty(normalizedRoot))
                        {
                            continue;
                        }

                        if (!string.IsNullOrEmpty(normalizedSystemRoot)
                            && string.Equals(normalizedRoot, normalizedSystemRoot, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        candidates.Add(new UserFolderSweeper.ScanRootEntry
                        {
                            Label = normalizedRoot,
                            Path = normalizedRoot
                        });
                    }
                }
            }

            return SweepPathHelper.FilterAndDeduplicateRoots(candidates, directoryExists, excludedDirs);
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
                AgentLog.Error("DriveSweeper 后台扫描异常", ex);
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

        internal static string FormatSkippedUnclassifiedLogLine(int skippedCount)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "DriveSweeper 本次全盘扫描跳过未分类文件 {0} 个",
                Math.Max(0, skippedCount));
        }

        public void SetDriveSweepConfirmed(bool confirmed)
        {
            _driveSweepConfirmedOverride = confirmed;
            if (_config != null)
            {
                _config.DriveSweepConfirmed = confirmed;
            }
        }

        private bool IsDriveSweepConfirmed()
        {
            if (_driveSweepConfirmedOverride || (_config != null && _config.DriveSweepConfirmed))
            {
                return true;
            }

            string libRoot = _config != null ? _config.LibraryRoot : null;
            if (!string.IsNullOrWhiteSpace(libRoot))
            {
                try
                {
                    string cfgPath = Path.Combine(libRoot.Trim(), "_Config", ConfigManager.ConfigFileName);
                    if (File.Exists(cfgPath) &&
                        JsonFileHelper.TryReadJson(cfgPath, out AppConfig diskCfg) &&
                        diskCfg != null &&
                        diskCfg.DriveSweepConfirmed)
                    {
                        if (_config != null)
                        {
                            _config.DriveSweepConfirmed = true;
                        }

                        return true;
                    }
                }
                catch
                {
                    // 读取失败保守按未确认处理，绝不静默跨盘搬移
                }
            }

            return false;
        }

        private UserFolderSweeper.SweepSummary ExecuteSweepCore()
        {
            UserFolderSweeper.SweepSummary summary = SweepPathHelper.CreateEmptySummary(false);

            try
            {
                List<string> excludedDirs = BuildExcludedSubtrees();
                List<UserFolderSweeper.ScanRootEntry> roots = ResolveEffectiveRoots(excludedDirs);
                ClassifierEngine classifier = ResolveClassifier();

                bool confirmed = IsDriveSweepConfirmed();
                List<DriveSweepPreviewEntry> previewEntries = confirmed ? null : new List<DriveSweepPreviewEntry>();

                summary = SweepPathHelper.ExecuteSweep(new SweepPathHelper.TraversalOptions
                {
                    SweeperName = "DriveSweeper",
                    Config = _config,
                    EnqueueMoveFunc = confirmed ? _enqueueMoveFunc : null,
                    PreviewCollector = confirmed
                        ? (Func<string, long, string, bool>)null
                        : (filePath, sizeBytes, predictedSubject) =>
                        {
                            previewEntries.Add(new DriveSweepPreviewEntry
                            {
                                SourcePath = filePath,
                                Subject = predictedSubject,
                                SizeBytes = sizeBytes,
                                ModifiedAt = LibraryIndexManager.FormatTimestamp(TryReadLastWriteTime(filePath))
                            });
                            return true;
                        },
                    ClassificationGuardrail = classifier,
                    Roots = roots,
                    ExcludedDirs = excludedDirs,
                    ShouldSkipDirectoryName = IsBlacklistedDirectoryName,
                    EnumerateFiles = _enumerateFiles,
                    EnumerateDirectories = _enumerateDirectories,
                    GetAttributes = _getAttributes,
                    GetFileSize = _getFileSize,
                    IsDisposed = () => _disposed,
                    MaxDepth = _maxDepth,
                    MaxVisitedEntries = _maxVisitedEntries,
                    MaxEnqueuedCandidates = _maxEnqueuedCandidates
                });

                if (!confirmed && previewEntries != null)
                {
                    summary.TotalPreviewCandidates = previewEntries.Count;
                    summary.TotalEnqueuedFiles = 0;

                    if (previewEntries.Count > 0)
                    {
                        DriveSweepPreviewManager.SavePreview(_config.LibraryRoot, previewEntries, DateTime.Now);
                        AgentLog.Info(string.Format(
                            CultureInfo.InvariantCulture,
                            "DriveSweeper 首次扫描未确认，已生成待确认预览 {0} 份（未触发搬运队列）",
                            previewEntries.Count));
                        RaisePreviewGenerated(previewEntries.Count);
                    }
                    else
                    {
                        DriveSweepPreviewManager.ClearPreview(_config.LibraryRoot);
                    }
                }

                AgentLog.Info(SweepPathHelper.FormatSummaryLogLine("DriveSweeper", summary));
                if (summary.TotalSkippedUnclassifiedFiles > 0)
                {
                    AgentLog.Info(FormatSkippedUnclassifiedLogLine(summary.TotalSkippedUnclassifiedFiles));
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("DriveSweeper 执行全盘扫描失败", ex);
            }

            return summary;
        }

        private static DateTime TryReadLastWriteTime(string filePath)
        {
            try
            {
                if (File.Exists(filePath))
                {
                    return File.GetLastWriteTime(filePath);
                }
            }
            catch
            {
            }

            return DateTime.Now;
        }

        private void RaisePreviewGenerated(int candidateCount)
        {
            Action<int> handler = PreviewGenerated;
            if (handler != null)
            {
                try
                {
                    handler(candidateCount);
                }
                catch
                {
                    // 回调异常不影响后台扫描线程
                }
            }
        }

        internal ClassifierEngine ResolveClassifier()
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
                    // 外部提供器异常时回落默认分类器，确保护栏始终生效
                }
            }

            return DefaultClassifier.Value;
        }

        private List<UserFolderSweeper.ScanRootEntry> ResolveEffectiveRoots(IReadOnlyList<string> excludedDirs)
        {
            if (_rootsOverride != null)
            {
                var overrideEntries = new List<UserFolderSweeper.ScanRootEntry>();
                foreach (string rawRoot in _rootsOverride)
                {
                    if (!string.IsNullOrWhiteSpace(rawRoot))
                    {
                        overrideEntries.Add(new UserFolderSweeper.ScanRootEntry
                        {
                            Label = rawRoot.Trim(),
                            Path = rawRoot.Trim()
                        });
                    }
                }

                List<UserFolderSweeper.ScanRootEntry> filteredOverrides =
                    SweepPathHelper.FilterAndDeduplicateRoots(overrideEntries, _directoryExists, excludedDirs);
                filteredOverrides.RemoveAll(r => r != null && IsBlacklistedDirectoryName(r.Path));
                return filteredOverrides;
            }

            string systemDriveRoot = ResolveSystemDriveRoot(_systemDriveRootOverride);
            return ResolveNonSystemFixedDriveRoots(_drivesProvider, systemDriveRoot, _directoryExists, excludedDirs);
        }

        private static IEnumerable<DriveProbeInfo> EnumerateSystemDrives()
        {
            var list = new List<DriveProbeInfo>();
            DriveInfo[] drives;
            try
            {
                drives = DriveInfo.GetDrives();
            }
            catch
            {
                return list;
            }

            for (int i = 0; i < drives.Length; i++)
            {
                try
                {
                    DriveInfo drive = drives[i];
                    if (drive == null)
                    {
                        continue;
                    }

                    DriveType driveType = drive.DriveType;
                    bool isReady = drive.IsReady;
                    string rootPath = drive.RootDirectory != null ? drive.RootDirectory.FullName : drive.Name;
                    list.Add(new DriveProbeInfo
                    {
                        RootPath = rootPath,
                        DriveType = driveType,
                        IsReady = isReady
                    });
                }
                catch
                {
                    // 个别未就绪或无权限驱动器静默跳过
                }
            }

            return list;
        }

        private static string ExtractDriveRoot(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return string.Empty;
            }

            string trimmed = rawPath.Trim();
            if (trimmed.Length >= 2
                && SweepPathHelper.IsAsciiLetter(trimmed[0])
                && trimmed[1] == ':')
            {
                return char.ToUpperInvariant(trimmed[0]) + @":\";
            }

            try
            {
                return Path.GetPathRoot(trimmed) ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
