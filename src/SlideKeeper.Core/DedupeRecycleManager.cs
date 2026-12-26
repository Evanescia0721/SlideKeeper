// 管理判重回收区（<LibraryRoot>/_Config/recycle/<yyyy-MM-dd>/<唯一名>_<原文件名>）、归档前源状态复查与 30 天过期清理
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace SlideKeeper.Core
{
    public sealed class SourceFileSnapshot
    {
        public long SizeBytes { get; set; }

        public DateTime LastWriteTimeUtc { get; set; }
    }

    public enum DedupeRecycleOutcome
    {
        Recycled = 0,
        SourceMissing = 1,
        SourceChanged = 2,
        MoveFailed = 3,
        LogWriteFailed = 4,
        InvalidArguments = 5
    }

    public sealed class DedupeRecycleResult
    {
        public bool Success
        {
            get { return Outcome == DedupeRecycleOutcome.Recycled; }
        }

        public DedupeRecycleOutcome Outcome { get; set; }

        public string RecyclePath { get; set; }

        public string Message { get; set; }
    }

    public sealed class DedupeRecyclePurgeResult
    {
        public int ScannedDateDirs { get; set; }

        public int DeletedFiles { get; set; }

        public int DeletedDirs { get; set; }

        public int MarkedExpiredRecords { get; set; }

        public int FailedDeletes { get; set; }
    }

    /// <summary>
    /// 判重删源回收区管理器：将判重命中待删的源文件安全移入 _Config/recycle/ 并写入可撤销操作日志。
    /// </summary>
    public static class DedupeRecycleManager
    {
        public const string RecycleFolderName = "recycle";
        public const int DefaultRetentionDays = 30;
        private const int MaxRecycleTargetPathLength = 238;
        private static readonly char[] PathSeparators = { '\\', '/' };

        public static string GetRecycleRoot(string libraryRoot)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return string.Empty;
            }

            return Path.Combine(libraryRoot.Trim(), LibraryIndexManager.ConfigFolderName, RecycleFolderName);
        }

        public static bool TryCaptureSourceSnapshot(string sourcePath, out SourceFileSnapshot snapshot)
        {
            snapshot = null;
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                return false;
            }

            try
            {
                var info = new FileInfo(sourcePath);
                if (!info.Exists)
                {
                    return false;
                }

                snapshot = new SourceFileSnapshot
                {
                    SizeBytes = info.Length,
                    LastWriteTimeUtc = info.LastWriteTimeUtc
                };
                return true;
            }
            catch
            {
                snapshot = null;
                return false;
            }
        }

        public static bool IsSourceUnchanged(string sourcePath, SourceFileSnapshot expectedSnapshot, out string changeReason)
        {
            changeReason = string.Empty;
            if (string.IsNullOrWhiteSpace(sourcePath) || expectedSnapshot == null)
            {
                changeReason = "源文件状态快照无效";
                return false;
            }

            try
            {
                var currentInfo = new FileInfo(sourcePath);
                if (!currentInfo.Exists)
                {
                    changeReason = "源文件已消失";
                    return false;
                }

                if (currentInfo.Length != expectedSnapshot.SizeBytes)
                {
                    changeReason = string.Format(
                        CultureInfo.InvariantCulture,
                        "文件大小变更 ({0} -> {1})",
                        expectedSnapshot.SizeBytes,
                        currentInfo.Length);
                    return false;
                }

                if (currentInfo.LastWriteTimeUtc.Ticks != expectedSnapshot.LastWriteTimeUtc.Ticks)
                {
                    changeReason = "文件修改时间变更";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                changeReason = "读取源文件属性失败: " + ex.Message;
                return false;
            }
        }

        public static string ExtractSubjectFromLibraryPath(string libraryRoot, string libraryFilePath)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) || string.IsNullOrWhiteSpace(libraryFilePath))
            {
                return string.Empty;
            }

            try
            {
                string fullRoot = Path.GetFullPath(libraryRoot.Trim()).TrimEnd(PathSeparators);
                string fullPath = Path.GetFullPath(libraryFilePath.Trim());
                string prefix = fullRoot + Path.DirectorySeparatorChar;
                if (!fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return string.Empty;
                }

                string rel = fullPath.Substring(prefix.Length);
                int sepIndex = rel.IndexOfAny(PathSeparators);
                string firstSeg = sepIndex > 0 ? rel.Substring(0, sepIndex) : string.Empty;
                if (string.IsNullOrWhiteSpace(firstSeg) ||
                    string.Equals(firstSeg, LibraryIndexManager.ConfigFolderName, StringComparison.OrdinalIgnoreCase))
                {
                    return string.Empty;
                }

                return firstSeg;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static bool TryParseRecycleDateFolder(string folderName, out DateTime folderDate)
        {
            folderDate = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(folderName) || folderName.Length != 10)
            {
                return false;
            }

            return DateTime.TryParseExact(
                folderName.Trim(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out folderDate);
        }

        public static DedupeRecycleResult MoveDuplicateToRecycle(
            string libraryRoot,
            string sourcePath,
            string duplicateLibraryPath,
            string subject,
            SourceFileSnapshot expectedSnapshot,
            DateTime now,
            Action<string> warnLogger = null)
        {
            return MoveDuplicateToRecycleCore(
                libraryRoot,
                sourcePath,
                duplicateLibraryPath,
                subject,
                expectedSnapshot,
                now,
                warnLogger,
                null,
                null);
        }

        internal static DedupeRecycleResult MoveDuplicateToRecycleCore(
            string libraryRoot,
            string sourcePath,
            string duplicateLibraryPath,
            string subject,
            SourceFileSnapshot expectedSnapshot,
            DateTime now,
            Action<string> warnLogger,
            Func<string, string, bool> moveFileFunc,
            Func<string, string, string, string, DateTime, long, string, bool> appendLogFunc)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) ||
                string.IsNullOrWhiteSpace(sourcePath) ||
                expectedSnapshot == null)
            {
                return new DedupeRecycleResult
                {
                    Outcome = DedupeRecycleOutcome.InvalidArguments,
                    Message = "判重回收参数无效，保留原件"
                };
            }

            string trimmedRoot = libraryRoot.Trim();
            string trimmedSrc = sourcePath.Trim();
            string recycleRoot = GetRecycleRoot(trimmedRoot);
            if (IsPathUnderDirectory(trimmedSrc, recycleRoot))
            {
                return new DedupeRecycleResult
                {
                    Outcome = DedupeRecycleOutcome.InvalidArguments,
                    Message = "源文件已在回收区目录内，跳过重复回收: " + trimmedSrc
                };
            }

            // 归档/回收前复查源状态：若大小或修改时间变化或文件已消失，中止并保留现场
            if (!File.Exists(trimmedSrc))
            {
                string missingMsg = "判重后源文件已消失，中止本次判重处理: " + trimmedSrc;
                LogWarning(warnLogger, missingMsg);
                return new DedupeRecycleResult
                {
                    Outcome = DedupeRecycleOutcome.SourceMissing,
                    Message = missingMsg
                };
            }

            string changeReason;
            if (!IsSourceUnchanged(trimmedSrc, expectedSnapshot, out changeReason))
            {
                string changedMsg = "判重后源文件状态已变更（" + changeReason + "），中止本次判重并保留原件: " + trimmedSrc;
                LogWarning(warnLogger, changedMsg);
                return new DedupeRecycleResult
                {
                    Outcome = DedupeRecycleOutcome.SourceChanged,
                    Message = changedMsg
                };
            }

            string recycleTargetPath = BuildRecycleTargetPath(trimmedRoot, trimmedSrc, now);
            if (string.IsNullOrEmpty(recycleTargetPath))
            {
                string pathMsg = "无法构建回收区目标路径，原件保留在原地: " + trimmedSrc;
                LogWarning(warnLogger, pathMsg);
                return new DedupeRecycleResult
                {
                    Outcome = DedupeRecycleOutcome.MoveFailed,
                    Message = pathMsg
                };
            }

            string dateDir = Path.GetDirectoryName(recycleTargetPath);
            bool dateDirPreexisted = !string.IsNullOrEmpty(dateDir) && Directory.Exists(dateDir);
            try
            {
                if (!string.IsNullOrEmpty(dateDir) && !dateDirPreexisted)
                {
                    Directory.CreateDirectory(dateDir);
                }
            }
            catch (Exception ex)
            {
                string dirMsg = "创建判重回收区目录失败，原件保留在原地 (" + dateDir + "): " + ex.Message;
                LogWarning(warnLogger, dirMsg);
                return new DedupeRecycleResult
                {
                    Outcome = DedupeRecycleOutcome.MoveFailed,
                    Message = dirMsg
                };
            }

            Func<string, string, bool> effectiveMove = moveFileFunc ?? FileSafetyHelper.SafeMove;
            bool moved;
            try
            {
                moved = effectiveMove(trimmedSrc, recycleTargetPath);
            }
            catch (Exception ex)
            {
                moved = false;
                LogWarning(warnLogger, "判重移动至回收区异常，原件保留在原地 (" + trimmedSrc + "): " + ex.Message);
            }

            if (!moved)
            {
                if (!dateDirPreexisted)
                {
                    TryDeleteDirectoryIfEmpty(dateDir);
                }

                string moveFailMsg = "判重移动至回收区失败，原件已保留在原地: " + trimmedSrc;
                LogWarning(warnLogger, moveFailMsg);
                return new DedupeRecycleResult
                {
                    Outcome = DedupeRecycleOutcome.MoveFailed,
                    Message = moveFailMsg
                };
            }

            string resolvedSubject = !string.IsNullOrWhiteSpace(subject)
                ? subject.Trim()
                : ExtractSubjectFromLibraryPath(trimmedRoot, duplicateLibraryPath);

            Func<string, string, string, string, DateTime, long, string, bool> effectiveAppendLog =
                appendLogFunc ?? OperationLogManager.AppendDedupeRecycleRecord;

            bool logged;
            try
            {
                logged = effectiveAppendLog(
                    trimmedRoot,
                    trimmedSrc,
                    recycleTargetPath,
                    duplicateLibraryPath,
                    now,
                    expectedSnapshot.SizeBytes,
                    resolvedSubject);
            }
            catch (Exception ex)
            {
                logged = false;
                LogWarning(warnLogger, "写入判重回收撤销记录异常 (" + trimmedSrc + "): " + ex.Message);
            }

            if (!logged)
            {
                bool rolledBack = true;
                if (File.Exists(recycleTargetPath) && !File.Exists(trimmedSrc))
                {
                    rolledBack = FileSafetyHelper.SafeMove(recycleTargetPath, trimmedSrc);
                    if (!dateDirPreexisted)
                    {
                        TryDeleteDirectoryIfEmpty(dateDir);
                    }
                }

                string logFailMsg = rolledBack
                    ? "判重回收撤销记录写入失败，已将原件完整回滚保留至原路径: " + trimmedSrc
                    : "判重回收撤销记录写入失败且回滚失败，请检查回收区: " + recycleTargetPath;
                LogWarning(warnLogger, logFailMsg);
                return new DedupeRecycleResult
                {
                    Outcome = DedupeRecycleOutcome.LogWriteFailed,
                    Message = logFailMsg
                };
            }

            return new DedupeRecycleResult
            {
                Outcome = DedupeRecycleOutcome.Recycled,
                RecyclePath = recycleTargetPath,
                Message = "已将重复源文件移入回收区: " + recycleTargetPath
            };
        }

        /// <summary>
        /// 清理超过保留期的回收区目录（仅扫描回收目录一层日期夹），并同步将操作日志中对应记录标记为过期。
        /// </summary>
        public static DedupeRecyclePurgeResult PurgeExpired(
            string libraryRoot,
            DateTime now,
            int retentionDays = DefaultRetentionDays,
            Action<string> warnLogger = null,
            bool syncLogWithoutFolders = false)
        {
            var result = new DedupeRecyclePurgeResult();
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return result;
            }

            if (retentionDays < 0)
            {
                retentionDays = DefaultRetentionDays;
            }

            string trimmedRoot = libraryRoot.Trim();
            string recycleRoot = GetRecycleRoot(trimmedRoot);
            DateTime localNow = now.Kind == DateTimeKind.Utc ? now.ToLocalTime() : now;
            DateTime cutoffDate = localNow.Date.AddDays(-retentionDays);

            var deletedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hasExpiredFolder = false;

            try
            {
                if (Directory.Exists(recycleRoot))
                {
                    // 低配机友好：只扫描回收根目录下一层 yyyy-MM-dd 日期夹
                    foreach (string dirPath in Directory.EnumerateDirectories(recycleRoot, "*", SearchOption.TopDirectoryOnly))
                    {
                        result.ScannedDateDirs++;
                        string dirName = Path.GetFileName(dirPath);
                        DateTime folderDate;
                        if (!TryParseRecycleDateFolder(dirName, out folderDate))
                        {
                            continue;
                        }

                        if (folderDate.Date >= cutoffDate)
                        {
                            continue;
                        }

                        hasExpiredFolder = true;
                        bool anyRemaining = false;
                        try
                        {
                            foreach (string filePath in Directory.EnumerateFiles(dirPath, "*", SearchOption.TopDirectoryOnly))
                            {
                                try
                                {
                                    FileSafetyHelper.DeleteFileClearingReadOnly(filePath);
                                    deletedPaths.Add(NormalizePathForComparison(filePath));
                                    result.DeletedFiles++;
                                }
                                catch (Exception ex)
                                {
                                    anyRemaining = true;
                                    result.FailedDeletes++;
                                    LogWarning(warnLogger, "清理过期判重回收文件失败 (" + filePath + "): " + ex.Message);
                                }
                            }

                            if (!anyRemaining && IsDirectoryEmpty(dirPath))
                            {
                                Directory.Delete(dirPath, false);
                                result.DeletedDirs++;
                            }
                        }
                        catch (Exception ex)
                        {
                            LogWarning(warnLogger, "清理过期判重回收日期夹失败 (" + dirPath + "): " + ex.Message);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogWarning(warnLogger, "扫描判重回收区过期目录失败 (" + recycleRoot + "): " + ex.Message);
            }

            if (hasExpiredFolder || deletedPaths.Count > 0 || syncLogWithoutFolders)
            {
                result.MarkedExpiredRecords = OperationLogManager.MarkExpiredDedupeRecycleRecords(
                    trimmedRoot,
                    deletedPaths,
                    cutoffDate,
                    localNow);
            }

            return result;
        }

        internal static string BuildRecycleTargetPath(string libraryRoot, string sourcePath, DateTime now)
        {
            string recycleRoot = GetRecycleRoot(libraryRoot);
            if (string.IsNullOrEmpty(recycleRoot) || string.IsNullOrWhiteSpace(sourcePath))
            {
                return string.Empty;
            }

            DateTime localNow = now.Kind == DateTimeKind.Utc ? now.ToLocalTime() : now;
            string dateFolder = localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string dateDir = Path.Combine(recycleRoot, dateFolder);

            string originalName = Path.GetFileName(sourcePath.Trim());
            if (string.IsNullOrEmpty(originalName))
            {
                return string.Empty;
            }

            string stem = Path.GetFileNameWithoutExtension(originalName);
            string ext = Path.GetExtension(originalName);

            for (int attempt = 0; attempt < 8; attempt++)
            {
                string uniquePrefix = Guid.NewGuid().ToString("N").Substring(0, 12) + "_";
                string candidate = BuildLengthSafeRecyclePath(dateDir, uniquePrefix, stem, ext);
                if (!File.Exists(candidate) && !Directory.Exists(candidate))
                {
                    return candidate;
                }
            }

            return Path.Combine(dateDir, Guid.NewGuid().ToString("N") + "_" + originalName);
        }

        private static string BuildLengthSafeRecyclePath(string dateDir, string uniquePrefix, string stem, string ext)
        {
            string candidate = Path.Combine(dateDir, uniquePrefix + stem + ext);
            if (candidate.Length <= MaxRecycleTargetPathLength)
            {
                return candidate;
            }

            int dirPrefixLen = Path.Combine(dateDir, "x").Length - 1;
            int maxStemLen = MaxRecycleTargetPathLength - dirPrefixLen - uniquePrefix.Length - ext.Length;
            if (maxStemLen <= 0)
            {
                return Path.Combine(dateDir, uniquePrefix.TrimEnd('_') + ext);
            }

            string trimmedStem = stem.Length > maxStemLen ? stem.Substring(0, maxStemLen) : stem;
            if (trimmedStem.Length > 0 && char.IsHighSurrogate(trimmedStem[trimmedStem.Length - 1]))
            {
                trimmedStem = trimmedStem.Substring(0, trimmedStem.Length - 1);
            }

            return Path.Combine(dateDir, uniquePrefix + trimmedStem + ext);
        }

        private static bool IsPathUnderDirectory(string path, string dirPath)
        {
            if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(dirPath))
            {
                return false;
            }

            try
            {
                string normalizedPath = Path.GetFullPath(path.Trim()).TrimEnd(PathSeparators);
                string normalizedDir = Path.GetFullPath(dirPath.Trim()).TrimEnd(PathSeparators);
                return string.Equals(normalizedPath, normalizedDir, StringComparison.OrdinalIgnoreCase) ||
                    normalizedPath.StartsWith(normalizedDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsDirectoryEmpty(string dirPath)
        {
            try
            {
                using (var enumerator = Directory.EnumerateFileSystemEntries(dirPath).GetEnumerator())
                {
                    return !enumerator.MoveNext();
                }
            }
            catch
            {
                return false;
            }
        }

        private static void TryDeleteDirectoryIfEmpty(string dirPath)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(dirPath) && Directory.Exists(dirPath) && IsDirectoryEmpty(dirPath))
                {
                    Directory.Delete(dirPath, false);
                }
            }
            catch
            {
            }
        }

        internal static string NormalizePathForComparison(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            string trimmed = path.Trim();
            try
            {
                string full = Path.GetFullPath(trimmed);
                string withoutTrailing = full.TrimEnd(PathSeparators);
                return withoutTrailing.Length > 0 ? withoutTrailing : full;
            }
            catch
            {
                string withoutTrailing = trimmed.TrimEnd(PathSeparators);
                return withoutTrailing.Length > 0 ? withoutTrailing : trimmed;
            }
        }

        private static void LogWarning(Action<string> warnLogger, string message)
        {
            Trace.TraceWarning(message);
            if (warnLogger != null)
            {
                try
                {
                    warnLogger(message);
                }
                catch
                {
                }
            }
        }
    }
}
