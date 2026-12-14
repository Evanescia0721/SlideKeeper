// 共享补扫路径规范化、子树排除、属性校验与安全 BFS 遍历核心逻辑（供 UserFolderSweeper 与 DriveSweeper 复用）
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent
{
    internal static class SweepPathHelper
    {
        private static readonly char[] PathSeparators = { '\\', '/' };

        private sealed class DirQueueNode
        {
            public string Path { get; set; }
            public int Depth { get; set; }
        }

        private enum CandidateEnqueueOutcome
        {
            Enqueued = 0,
            SkippedFilterOrSize = 1,
            SkippedUnclassified = 2,
            EnqueuedLimitExceeded = 3
        }

        internal sealed class TraversalOptions
        {
            public string SweeperName { get; set; }
            public AppConfig Config { get; set; }
            public Func<string, bool> EnqueueMoveFunc { get; set; }
            public Func<string, bool> EnqueueChatCopyFunc { get; set; }
            public Func<UserFolderSweeper.ScanRootEntry, Func<string, bool>> PreEnqueuePredicateSelector { get; set; }
            public Func<UserFolderSweeper.ScanRootEntry, IReadOnlyList<string>> RootExcludedDirsSelector { get; set; }
            public ClassifierEngine ClassificationGuardrail { get; set; }
            public IReadOnlyList<UserFolderSweeper.ScanRootEntry> Roots { get; set; }
            public IReadOnlyList<string> ExcludedDirs { get; set; }
            public Func<string, bool> ShouldSkipDirectoryName { get; set; }
            public Func<string, IEnumerable<string>> EnumerateFiles { get; set; }
            public Func<string, IEnumerable<string>> EnumerateDirectories { get; set; }
            public Func<string, FileAttributes> GetAttributes { get; set; }
            public Func<string, long?> GetFileSize { get; set; }
            public Func<bool> IsDisposed { get; set; }
            public Action<string, string> OnFileEnqueued { get; set; }
            public Func<string, long, string, bool> PreviewCollector { get; set; }
            public int MaxDepth { get; set; }
            public int MaxVisitedEntries { get; set; }
            public int MaxEnqueuedCandidates { get; set; }
        }

        public static List<string> BuildExcludedDirectories(string libraryRoot, string appDirectory)
        {
            return NormalizeExclusionList(new[] { libraryRoot, appDirectory });
        }

        public static List<string> NormalizeExclusionList(IEnumerable<string> rawExclusions)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (rawExclusions == null)
            {
                return list;
            }

            foreach (string raw in rawExclusions)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                string normalized = NormalizeDirectoryPath(raw);
                if (!string.IsNullOrEmpty(normalized) && seen.Add(normalized))
                {
                    list.Add(normalized);
                }
            }

            return list;
        }

        public static bool ShouldEnterDirectoryAttributes(FileAttributes attributes)
        {
            const FileAttributes blockedAttributes =
                FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System;
            return (attributes & blockedAttributes) == 0;
        }

        public static bool IsExcludedDirectory(string candidateDir, IReadOnlyList<string> excludedDirs)
        {
            if (string.IsNullOrWhiteSpace(candidateDir) || excludedDirs == null || excludedDirs.Count == 0)
            {
                return false;
            }

            string normalizedCandidate = NormalizeDirectoryPath(candidateDir);
            if (string.IsNullOrEmpty(normalizedCandidate))
            {
                return false;
            }

            for (int i = 0; i < excludedDirs.Count; i++)
            {
                if (IsPathEqualOrSubtree(normalizedCandidate, excludedDirs[i]))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsPathEqualOrSubtree(string candidateDir, string excludedRoot)
        {
            string normCandidate = NormalizeDirectoryPath(candidateDir);
            string normExcluded = NormalizeDirectoryPath(excludedRoot);
            if (string.IsNullOrEmpty(normCandidate) || string.IsNullOrEmpty(normExcluded))
            {
                return false;
            }

            string cmpCandidate = normCandidate.Replace('/', '\\');
            string cmpExcluded = normExcluded.Replace('/', '\\');

            if (string.Equals(cmpCandidate, cmpExcluded, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string prefix = cmpExcluded.EndsWith("\\", StringComparison.Ordinal)
                ? cmpExcluded
                : cmpExcluded + "\\";
            return cmpCandidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        public static string ExtractDirectoryName(string dirPath)
        {
            string normalized = NormalizeDirectoryPath(dirPath);
            if (string.IsNullOrEmpty(normalized) || IsWindowsDriveRootOnly(normalized) || normalized == "/")
            {
                return string.Empty;
            }

            int lastSep = normalized.LastIndexOfAny(PathSeparators);
            return lastSep >= 0 ? normalized.Substring(lastSep + 1) : normalized;
        }

        public static string NormalizeDirectoryPath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return string.Empty;
            }

            string trimmed = rawPath.Trim();
            if (IsWindowsDriveOrUncPath(trimmed))
            {
                return NormalizeWindowsStylePath(trimmed);
            }

            try
            {
                string fullPath = Path.GetFullPath(trimmed);
                if (fullPath.Length > 1 && !IsWindowsDriveRootOnly(fullPath))
                {
                    fullPath = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                }

                return fullPath;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static char DetectPreferredSeparator(string path)
        {
            if (IsWindowsDriveOrUncPath(path) || path.IndexOf('\\') >= 0)
            {
                return '\\';
            }

            if (path.IndexOf('/') >= 0)
            {
                return '/';
            }

            return Path.DirectorySeparatorChar;
        }

        public static bool IsWindowsDriveOrUncPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            if (path.Length >= 3 && IsAsciiLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/'))
            {
                return true;
            }

            return path.Length >= 2 && path[0] == '\\' && path[1] == '\\';
        }

        public static bool IsWindowsDriveRootOnly(string path)
        {
            return !string.IsNullOrEmpty(path)
                && path.Length == 3
                && IsAsciiLetter(path[0])
                && path[1] == ':'
                && (path[2] == '\\' || path[2] == '/');
        }

        public static bool IsAsciiLetter(char ch)
        {
            return (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z');
        }

        public static List<UserFolderSweeper.ScanRootEntry> FilterAndDeduplicateRoots(
            IEnumerable<UserFolderSweeper.ScanRootEntry> candidates,
            Func<string, bool> directoryExists,
            IReadOnlyList<string> excludedDirs)
        {
            var results = new List<UserFolderSweeper.ScanRootEntry>();
            var indexByPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Func<string, bool> effectiveExists = directoryExists ?? Directory.Exists;

            if (candidates == null)
            {
                return results;
            }

            foreach (UserFolderSweeper.ScanRootEntry item in candidates)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Path))
                {
                    continue;
                }

                string normalized = NormalizeDirectoryPath(item.Path);
                if (string.IsNullOrEmpty(normalized))
                {
                    continue;
                }

                bool exists;
                try
                {
                    exists = effectiveExists(normalized);
                }
                catch
                {
                    exists = false;
                }

                if (!exists || IsExcludedDirectory(normalized, excludedDirs))
                {
                    continue;
                }

                int existingIdx;
                if (!indexByPath.TryGetValue(normalized, out existingIdx))
                {
                    indexByPath[normalized] = results.Count;
                    results.Add(new UserFolderSweeper.ScanRootEntry
                    {
                        Label = string.IsNullOrWhiteSpace(item.Label) ? normalized : item.Label.Trim(),
                        Path = normalized,
                        IsDesktopRoot = item.IsDesktopRoot,
                        IsChatRoot = item.IsChatRoot
                    });
                }
                else if (item.IsChatRoot && !results[existingIdx].IsChatRoot)
                {
                    results[existingIdx].IsChatRoot = true;
                    results[existingIdx].IsDesktopRoot = false;
                }
            }

            return results;
        }

        public static UserFolderSweeper.SweepSummary CreateEmptySummary(bool skippedBecauseReentrant)
        {
            return new UserFolderSweeper.SweepSummary
            {
                Roots = new List<UserFolderSweeper.RootSweepStats>(),
                SkippedBecauseReentrant = skippedBecauseReentrant
            };
        }

        public static UserFolderSweeper.SweepSummary ExecuteSweep(TraversalOptions options)
        {
            var summary = CreateEmptySummary(false);
            if (options == null || options.Roots == null)
            {
                return summary;
            }

            summary.HasClassificationGuardrail = options.ClassificationGuardrail != null;
            string sweeperName = string.IsNullOrWhiteSpace(options.SweeperName) ? "Sweeper" : options.SweeperName;
            Func<bool> isDisposed = options.IsDisposed ?? (() => false);
            int totalVisited = 0;
            int totalEnqueued = 0;

            for (int i = 0; i < options.Roots.Count; i++)
            {
                if (isDisposed() || summary.VisitedLimitReached || summary.EnqueuedLimitReached)
                {
                    break;
                }

                UserFolderSweeper.ScanRootEntry root = options.Roots[i];
                if (root == null || string.IsNullOrWhiteSpace(root.Path))
                {
                    continue;
                }

                var stats = new UserFolderSweeper.RootSweepStats
                {
                    Label = string.IsNullOrWhiteSpace(root.Label) ? root.Path : root.Label,
                    RootPath = root.Path
                };
                summary.Roots.Add(stats);

                SweepSingleRoot(root, options, sweeperName, isDisposed, stats, summary, ref totalVisited, ref totalEnqueued);
            }

            summary.TotalVisitedEntries = totalVisited;
            for (int i = 0; i < summary.Roots.Count; i++)
            {
                UserFolderSweeper.RootSweepStats r = summary.Roots[i];
                summary.TotalScannedFiles += r.ScannedFiles;
                summary.TotalEnqueuedFiles += r.EnqueuedFiles;
                summary.TotalSkippedEntries += r.SkippedEntries;
                summary.TotalSkippedUnclassifiedFiles += r.SkippedUnclassifiedFiles;
            }

            return summary;
        }

        public static string FormatSummaryLogLine(string sweeperName, UserFolderSweeper.SweepSummary summary)
        {
            string limitStatus;
            if (summary.VisitedLimitReached && summary.EnqueuedLimitReached)
            {
                limitStatus = "访问与入队上限";
            }
            else if (summary.VisitedLimitReached)
            {
                limitStatus = "访问上限";
            }
            else if (summary.EnqueuedLimitReached)
            {
                limitStatus = "入队上限";
            }
            else
            {
                limitStatus = "无";
            }

            var sb = new StringBuilder();
            sb.Append(sweeperName);
            sb.Append(" 补扫汇总: 根目录=");
            sb.Append(summary.Roots.Count.ToString(CultureInfo.InvariantCulture));
            sb.Append(", 访问条目=");
            sb.Append(summary.TotalVisitedEntries.ToString(CultureInfo.InvariantCulture));
            sb.Append(", 扫描文件=");
            sb.Append(summary.TotalScannedFiles.ToString(CultureInfo.InvariantCulture));
            sb.Append(", 入队=");
            sb.Append(summary.TotalEnqueuedFiles.ToString(CultureInfo.InvariantCulture));
            sb.Append(", 跳过=");
            sb.Append(summary.TotalSkippedEntries.ToString(CultureInfo.InvariantCulture));
            if (summary.HasClassificationGuardrail)
            {
                sb.Append(", 未分类跳过=");
                sb.Append(summary.TotalSkippedUnclassifiedFiles.ToString(CultureInfo.InvariantCulture));
            }

            sb.Append(", 截断=");
            sb.Append(limitStatus);
            sb.Append(" | 各根: ");

            if (summary.Roots.Count == 0)
            {
                sb.Append("无可用根目录");
            }
            else
            {
                for (int i = 0; i < summary.Roots.Count; i++)
                {
                    if (i > 0)
                    {
                        sb.Append("; ");
                    }

                    UserFolderSweeper.RootSweepStats r = summary.Roots[i];
                    sb.Append(r.Label);
                    sb.Append("(扫描=");
                    sb.Append(r.ScannedFiles.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",入队=");
                    sb.Append(r.EnqueuedFiles.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",跳过=");
                    sb.Append(r.SkippedEntries.ToString(CultureInfo.InvariantCulture));
                    sb.Append(")");
                }
            }

            return sb.ToString();
        }

        private static void SweepSingleRoot(
            UserFolderSweeper.ScanRootEntry root,
            TraversalOptions options,
            string sweeperName,
            Func<bool> isDisposed,
            UserFolderSweeper.RootSweepStats stats,
            UserFolderSweeper.SweepSummary summary,
            ref int totalVisited,
            ref int totalEnqueued)
        {
            string rootPath = root.Path;
            Func<string, IEnumerable<string>> enumerateFiles = options.EnumerateFiles ?? DefaultEnumerateFiles;
            Func<string, IEnumerable<string>> enumerateDirectories = options.EnumerateDirectories ?? DefaultEnumerateDirectories;
            Func<string, FileAttributes> getAttributes = options.GetAttributes ?? File.GetAttributes;
            Func<string, long?> getFileSize = options.GetFileSize ?? DefaultGetFileSize;
            Func<string, bool> enqueueForRoot = (root.IsChatRoot && options.EnqueueChatCopyFunc != null)
                ? options.EnqueueChatCopyFunc
                : options.EnqueueMoveFunc;
            Func<string, bool> preEnqueuePredicate = options.PreEnqueuePredicateSelector != null
                ? options.PreEnqueuePredicateSelector(root)
                : null;
            IReadOnlyList<string> effectiveExcludedDirs = options.RootExcludedDirsSelector != null
                ? options.RootExcludedDirsSelector(root)
                : options.ExcludedDirs;

            var queue = new Queue<DirQueueNode>();
            queue.Enqueue(new DirQueueNode { Path = rootPath, Depth = 0 });

            while (queue.Count > 0)
            {
                if (isDisposed() || summary.VisitedLimitReached || summary.EnqueuedLimitReached)
                {
                    break;
                }

                DirQueueNode current = queue.Dequeue();

                try
                {
                    IEnumerable<string> files = enumerateFiles(current.Path);
                    if (files != null)
                    {
                        foreach (string filePath in files)
                        {
                            if (isDisposed())
                            {
                                break;
                            }

                            if (totalVisited >= options.MaxVisitedEntries)
                            {
                                summary.VisitedLimitReached = true;
                                AgentLog.Warn(sweeperName + " 达到单次访问条目上限(" + options.MaxVisitedEntries.ToString(CultureInfo.InvariantCulture) + ")，停止本次补扫");
                                break;
                            }

                            totalVisited++;
                            stats.ScannedFiles++;

                            CandidateEnqueueOutcome outcome = TryEnqueueCandidateFile(
                                filePath,
                                options.Config,
                                enqueueForRoot,
                                options.PreviewCollector,
                                options.ClassificationGuardrail,
                                getFileSize,
                                totalEnqueued,
                                options.MaxEnqueuedCandidates,
                                preEnqueuePredicate);

                            if (outcome == CandidateEnqueueOutcome.Enqueued)
                            {
                                stats.EnqueuedFiles++;
                                totalEnqueued++;
                                if (options.OnFileEnqueued != null)
                                {
                                    try
                                    {
                                        options.OnFileEnqueued(stats.Label, filePath);
                                    }
                                    catch
                                    {
                                        // 入队通知回调异常不影响补扫主循环
                                    }
                                }
                            }
                            else if (outcome == CandidateEnqueueOutcome.EnqueuedLimitExceeded)
                            {
                                stats.SkippedEntries++;
                                summary.EnqueuedLimitReached = true;
                                AgentLog.Warn(sweeperName + " 达到单次入队候选上限(" + options.MaxEnqueuedCandidates.ToString(CultureInfo.InvariantCulture) + ")，停止本次补扫");
                                break;
                            }
                            else if (outcome == CandidateEnqueueOutcome.SkippedUnclassified)
                            {
                                stats.SkippedEntries++;
                                stats.SkippedUnclassifiedFiles++;
                            }
                            else
                            {
                                stats.SkippedEntries++;
                            }
                        }
                    }
                }
                catch (UnauthorizedAccessException ex)
                {
                    stats.SkippedEntries++;
                    AgentLog.Warn(sweeperName + " 无权枚举目录文件 (" + current.Path + "): " + ex.Message);
                }
                catch (PathTooLongException ex)
                {
                    stats.SkippedEntries++;
                    AgentLog.Warn(sweeperName + " 枚举目录文件路径过长 (" + current.Path + "): " + ex.Message);
                }
                catch (IOException ex)
                {
                    stats.SkippedEntries++;
                    AgentLog.Warn(sweeperName + " 枚举目录文件IO异常 (" + current.Path + "): " + ex.Message);
                }
                catch (Exception ex)
                {
                    stats.SkippedEntries++;
                    AgentLog.Warn(sweeperName + " 枚举目录文件失败 (" + current.Path + "): " + ex.Message);
                }

                if (isDisposed() || summary.VisitedLimitReached || summary.EnqueuedLimitReached)
                {
                    break;
                }

                if (current.Depth >= options.MaxDepth)
                {
                    continue;
                }

                try
                {
                    IEnumerable<string> subDirs = enumerateDirectories(current.Path);
                    if (subDirs != null)
                    {
                        foreach (string subDir in subDirs)
                        {
                            if (isDisposed())
                            {
                                break;
                            }

                            if (totalVisited >= options.MaxVisitedEntries)
                            {
                                summary.VisitedLimitReached = true;
                                AgentLog.Warn(sweeperName + " 达到单次访问条目上限(" + options.MaxVisitedEntries.ToString(CultureInfo.InvariantCulture) + ")，停止本次补扫");
                                break;
                            }

                            totalVisited++;

                            string normalizedSubDir = NormalizeDirectoryPath(subDir);
                            if (string.IsNullOrEmpty(normalizedSubDir)
                                || IsExcludedDirectory(normalizedSubDir, effectiveExcludedDirs)
                                || (options.ShouldSkipDirectoryName != null && options.ShouldSkipDirectoryName(normalizedSubDir))
                                || !CanEnterSubdirectory(normalizedSubDir, getAttributes, sweeperName))
                            {
                                stats.SkippedEntries++;
                                continue;
                            }

                            queue.Enqueue(new DirQueueNode
                            {
                                Path = normalizedSubDir,
                                Depth = current.Depth + 1
                            });
                        }
                    }
                }
                catch (UnauthorizedAccessException ex)
                {
                    stats.SkippedEntries++;
                    AgentLog.Warn(sweeperName + " 无权枚举子目录 (" + current.Path + "): " + ex.Message);
                }
                catch (PathTooLongException ex)
                {
                    stats.SkippedEntries++;
                    AgentLog.Warn(sweeperName + " 枚举子目录路径过长 (" + current.Path + "): " + ex.Message);
                }
                catch (IOException ex)
                {
                    stats.SkippedEntries++;
                    AgentLog.Warn(sweeperName + " 枚举子目录IO异常 (" + current.Path + "): " + ex.Message);
                }
                catch (Exception ex)
                {
                    stats.SkippedEntries++;
                    AgentLog.Warn(sweeperName + " 枚举子目录失败 (" + current.Path + "): " + ex.Message);
                }
            }
        }

        private static CandidateEnqueueOutcome TryEnqueueCandidateFile(
            string filePath,
            AppConfig config,
            Func<string, bool> enqueueMoveFunc,
            Func<string, long, string, bool> previewCollector,
            ClassifierEngine classificationGuardrail,
            Func<string, long?> getFileSize,
            int currentEnqueuedTotal,
            int maxEnqueuedCandidates,
            Func<string, bool> preEnqueuePredicate = null)
        {
            if (!FileFilterHelper.IsCandidateFileName(filePath, config))
            {
                return CandidateEnqueueOutcome.SkippedFilterOrSize;
            }

            try
            {
                long? length = getFileSize(filePath);
                if (!length.HasValue)
                {
                    return CandidateEnqueueOutcome.SkippedFilterOrSize;
                }

                long maxBytes;
                if (!FileFilterHelper.IsWithinSizeLimit(length.Value, config.MaxFileSizeMB, out maxBytes))
                {
                    return CandidateEnqueueOutcome.SkippedFilterOrSize;
                }

                string predictedSubject = ClassifierEngine.UnclassifiedSubject;
                if (classificationGuardrail != null)
                {
                    string fileName = FileFilterHelper.ExtractFileName(filePath);
                    predictedSubject = classificationGuardrail.ClassifyByFileName(fileName);
                    if (!ClassifierEngine.IsClassifiedSubject(predictedSubject))
                    {
                        return CandidateEnqueueOutcome.SkippedUnclassified;
                    }
                }

                if (preEnqueuePredicate != null && !preEnqueuePredicate(filePath))
                {
                    return CandidateEnqueueOutcome.SkippedFilterOrSize;
                }

                if (currentEnqueuedTotal >= maxEnqueuedCandidates)
                {
                    return CandidateEnqueueOutcome.EnqueuedLimitExceeded;
                }

                if (previewCollector != null)
                {
                    return previewCollector(filePath, length.Value, predictedSubject)
                        ? CandidateEnqueueOutcome.Enqueued
                        : CandidateEnqueueOutcome.SkippedFilterOrSize;
                }

                return enqueueMoveFunc != null && enqueueMoveFunc(filePath)
                    ? CandidateEnqueueOutcome.Enqueued
                    : CandidateEnqueueOutcome.SkippedFilterOrSize;
            }
            catch
            {
                return CandidateEnqueueOutcome.SkippedFilterOrSize;
            }
        }

        private static bool CanEnterSubdirectory(
            string dirPath,
            Func<string, FileAttributes> getAttributes,
            string sweeperName)
        {
            try
            {
                FileAttributes attributes = getAttributes(dirPath);
                return ShouldEnterDirectoryAttributes(attributes);
            }
            catch (Exception ex)
            {
                AgentLog.Warn(sweeperName + " 读取目录属性失败 (" + dirPath + "): " + ex.Message);
                return false;
            }
        }

        private static IEnumerable<string> DefaultEnumerateFiles(string dirPath)
        {
            return Directory.EnumerateFiles(dirPath, "*", SearchOption.TopDirectoryOnly);
        }

        private static IEnumerable<string> DefaultEnumerateDirectories(string dirPath)
        {
            return Directory.EnumerateDirectories(dirPath, "*", SearchOption.TopDirectoryOnly);
        }

        private static long? DefaultGetFileSize(string filePath)
        {
            var info = new FileInfo(filePath);
            return info.Exists ? (long?)info.Length : null;
        }

        private static string NormalizeWindowsStylePath(string path)
        {
            if (Path.DirectorySeparatorChar == '\\')
            {
                try
                {
                    string fullPath = Path.GetFullPath(path);
                    if (!IsWindowsDriveRootOnly(fullPath))
                    {
                        fullPath = fullPath.TrimEnd('\\', '/');
                    }

                    return fullPath;
                }
                catch
                {
                    return string.Empty;
                }
            }

            string replaced = path.Replace('/', '\\');
            bool isUnc = replaced.StartsWith("\\\\", StringComparison.Ordinal);
            var sb = new StringBuilder(replaced.Length);
            bool prevSlash = false;

            for (int i = 0; i < replaced.Length; i++)
            {
                char ch = replaced[i];
                if (ch == '\\')
                {
                    if (i < 2 && isUnc)
                    {
                        sb.Append(ch);
                    }
                    else if (!prevSlash)
                    {
                        sb.Append(ch);
                    }

                    prevSlash = true;
                }
                else
                {
                    sb.Append(ch);
                    prevSlash = false;
                }
            }

            string normalized = sb.ToString();
            if (!IsWindowsDriveRootOnly(normalized) && !(isUnc && normalized.Length <= 2))
            {
                normalized = normalized.TrimEnd('\\');
            }

            return normalized;
        }
    }
}
