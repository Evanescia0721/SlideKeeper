using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core
{
    /// <summary>
    /// 管理 &lt;LibraryRoot&gt;/_Config/operation-log.json 滚动归档操作日志（上限 200 条）与最近归档撤销。
    /// </summary>
    public static class OperationLogManager
    {
        public const string LogFileName = "operation-log.json";
        private static readonly object SyncRoot = new object();
        private static readonly char[] PathSeparators = { '\\', '/' };

        public static string GetLogPath(string libraryRoot)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return string.Empty;
            }

            return Path.Combine(libraryRoot.Trim(), "_Config", LogFileName);
        }

        public static List<OperationLogEntry> LoadEntries(string libraryRoot)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return new List<OperationLogEntry>();
            }

            lock (SyncRoot)
            {
                OperationLogDocument doc = LoadValidOrEmptyLocked(libraryRoot.Trim());
                return new List<OperationLogEntry>(doc.Entries);
            }
        }

        public static int GetEntryCount(string libraryRoot)
        {
            return LoadEntries(libraryRoot).Count;
        }

        public static OperationLogEntry TryPeekLatest(string libraryRoot)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return null;
            }

            lock (SyncRoot)
            {
                OperationLogDocument doc = LoadValidOrEmptyLocked(libraryRoot.Trim());
                for (int i = doc.Entries.Count - 1; i >= 0; i--)
                {
                    OperationLogEntry entry = doc.Entries[i];
                    if (IsValidPeekableEntry(entry))
                    {
                        return entry;
                    }
                }

                return null;
            }
        }

        public static bool AppendMoveRecord(
            string libraryRoot,
            string sourcePath,
            string destPath,
            DateTime timestampUtc,
            long sizeBytes,
            string subject = null)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) ||
                string.IsNullOrWhiteSpace(sourcePath) ||
                string.IsNullOrWhiteSpace(destPath))
            {
                return false;
            }

            string trimmedRoot = libraryRoot.Trim();
            lock (SyncRoot)
            {
                OperationLogDocument doc = LoadValidOrEmptyLocked(trimmedRoot);
                doc.Version = OperationLogDocument.CurrentVersion;
                doc.Entries.Add(new OperationLogEntry
                {
                    OperationId = Guid.NewGuid().ToString("N"),
                    Timestamp = LibraryIndexManager.FormatTimestamp(timestampUtc),
                    Action = OperationLogEntry.ActionMove,
                    SourcePath = sourcePath.Trim(),
                    DestPath = destPath.Trim(),
                    SizeBytes = sizeBytes < 0 ? 0 : sizeBytes,
                    Subject = subject ?? string.Empty
                });

                TrimOverflowEntriesLocked(doc);
                return SaveDocumentLocked(trimmedRoot, doc);
            }
        }

        public static bool AppendDedupeRecycleRecord(
            string libraryRoot,
            string sourcePath,
            string recyclePath,
            string duplicateLibraryPath,
            DateTime timestampUtc,
            long sizeBytes,
            string subject = null)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) ||
                string.IsNullOrWhiteSpace(sourcePath) ||
                string.IsNullOrWhiteSpace(recyclePath))
            {
                return false;
            }

            string trimmedRoot = libraryRoot.Trim();
            string trimmedRecycle = recyclePath.Trim();
            lock (SyncRoot)
            {
                OperationLogDocument doc = LoadValidOrEmptyLocked(trimmedRoot);
                doc.Version = OperationLogDocument.CurrentVersion;
                doc.Entries.Add(new OperationLogEntry
                {
                    OperationId = Guid.NewGuid().ToString("N"),
                    Timestamp = LibraryIndexManager.FormatTimestamp(timestampUtc),
                    Action = OperationLogEntry.ActionDedupeRecycle,
                    SourcePath = sourcePath.Trim(),
                    DestPath = trimmedRecycle,
                    RecyclePath = trimmedRecycle,
                    DuplicateLibraryPath = duplicateLibraryPath != null ? duplicateLibraryPath.Trim() : string.Empty,
                    SizeBytes = sizeBytes < 0 ? 0 : sizeBytes,
                    Subject = subject ?? string.Empty,
                    IsExpired = false
                });

                TrimOverflowEntriesLocked(doc);
                return SaveDocumentLocked(trimmedRoot, doc);
            }
        }

        /// <summary>
        /// 将已被过期清理或超过保留期且回收件已不在磁盘上的判重回收记录标记为已过期。
        /// </summary>
        public static int MarkExpiredDedupeRecycleRecords(
            string libraryRoot,
            ICollection<string> deletedRecyclePaths,
            DateTime cutoffDateLocal,
            DateTime now)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return 0;
            }

            string trimmedRoot = libraryRoot.Trim();
            HashSet<string> deletedSet = null;
            if (deletedRecyclePaths != null && deletedRecyclePaths.Count > 0)
            {
                deletedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string path in deletedRecyclePaths)
                {
                    string norm = NormalizePathForComparison(path);
                    if (!string.IsNullOrEmpty(norm))
                    {
                        deletedSet.Add(norm);
                    }
                }
            }

            lock (SyncRoot)
            {
                if (!File.Exists(GetLogPath(trimmedRoot)))
                {
                    return 0;
                }

                OperationLogDocument doc = LoadValidOrEmptyLocked(trimmedRoot);
                if (doc.Entries.Count == 0)
                {
                    return 0;
                }

                int marked = 0;
                string expiredAtText = LibraryIndexManager.FormatTimestamp(now);
                for (int i = 0; i < doc.Entries.Count; i++)
                {
                    OperationLogEntry entry = doc.Entries[i];
                    if (entry == null ||
                        !string.Equals(entry.Action, OperationLogEntry.ActionDedupeRecycle, StringComparison.OrdinalIgnoreCase) ||
                        entry.IsExpired)
                    {
                        continue;
                    }

                    string recyclePath = ResolveRecyclePath(entry);
                    string normRecycle = NormalizePathForComparison(recyclePath);
                    bool matchedDeleted = deletedSet != null && !string.IsNullOrEmpty(normRecycle) && deletedSet.Contains(normRecycle);
                    bool missingAndOlderThanCutoff = false;
                    if (!matchedDeleted && !string.IsNullOrWhiteSpace(recyclePath) && !File.Exists(recyclePath))
                    {
                        missingAndOlderThanCutoff =
                            IsRecyclePathDateExpired(recyclePath, cutoffDateLocal) ||
                            IsEntryTimestampExpired(entry.Timestamp, cutoffDateLocal);
                    }

                    if (matchedDeleted || missingAndOlderThanCutoff)
                    {
                        entry.IsExpired = true;
                        entry.ExpiredAt = expiredAtText;
                        marked++;
                    }
                }

                if (marked > 0)
                {
                    SaveDocumentLocked(trimmedRoot, doc);
                }

                return marked;
            }
        }

        /// <summary>
        /// 同步更新操作日志中所有匹配旧目标路径的 Move 记录为新目标路径并落盘。
        /// </summary>
        public static bool UpdateDestPath(string libraryRoot, string oldDestPath, string newDestPath)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) ||
                string.IsNullOrWhiteSpace(oldDestPath) ||
                string.IsNullOrWhiteSpace(newDestPath))
            {
                return false;
            }

            try
            {
                string trimmedRoot = libraryRoot.Trim();
                string normalizedOldDest = NormalizePathForComparison(oldDestPath);
                string trimmedNewDest = newDestPath.Trim();
                if (string.IsNullOrEmpty(normalizedOldDest) || string.IsNullOrEmpty(trimmedNewDest))
                {
                    return false;
                }

                lock (SyncRoot)
                {
                    OperationLogDocument doc = LoadValidOrEmptyLocked(trimmedRoot);
                    bool matched = false;
                    bool modified = false;
                    for (int i = 0; i < doc.Entries.Count; i++)
                    {
                        OperationLogEntry entry = doc.Entries[i];
                        if (entry == null ||
                            !string.Equals(entry.Action, "Move", StringComparison.OrdinalIgnoreCase) ||
                            string.IsNullOrWhiteSpace(entry.DestPath))
                        {
                            continue;
                        }

                        if (string.Equals(NormalizePathForComparison(entry.DestPath), normalizedOldDest, StringComparison.OrdinalIgnoreCase))
                        {
                            matched = true;
                            if (!string.Equals(entry.DestPath, trimmedNewDest, StringComparison.Ordinal))
                            {
                                entry.DestPath = trimmedNewDest;
                                modified = true;
                            }
                        }
                    }

                    if (!matched)
                    {
                        return false;
                    }

                    if (!modified)
                    {
                        return true;
                    }

                    if (!SaveDocumentLocked(trimmedRoot, doc))
                    {
                        Trace.TraceWarning("OperationLogManager 更新操作日志目标路径失败，无法写入磁盘: " + trimmedRoot);
                        return false;
                    }

                    return true;
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("OperationLogManager 更新操作日志目标路径异常: " + ex.Message);
                return false;
            }
        }

        public static UndoArchiveResult UndoLatestArchive(string libraryRoot)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return new UndoArchiveResult
                {
                    Success = false,
                    ErrorCode = "InvalidLibraryRoot",
                    Message = "课件库目录无效，无法撤销归档。"
                };
            }

            string trimmedRoot = libraryRoot.Trim();
            lock (SyncRoot)
            {
                OperationLogDocument doc = LoadValidOrEmptyLocked(trimmedRoot);
                int skippedDead = 0;

                for (int i = doc.Entries.Count - 1; i >= 0; i--)
                {
                    OperationLogEntry candidate = doc.Entries[i];
                    if (candidate == null || string.IsNullOrWhiteSpace(candidate.SourcePath))
                    {
                        continue;
                    }

                    bool isMove = string.Equals(candidate.Action, OperationLogEntry.ActionMove, StringComparison.OrdinalIgnoreCase);
                    bool isDedupeRecycle = string.Equals(candidate.Action, OperationLogEntry.ActionDedupeRecycle, StringComparison.OrdinalIgnoreCase);
                    if (!isMove && !isDedupeRecycle)
                    {
                        continue;
                    }

                    if (isMove)
                    {
                        if (string.IsNullOrWhiteSpace(candidate.DestPath))
                        {
                            continue;
                        }

                        if (!File.Exists(candidate.DestPath))
                        {
                            doc.Entries.RemoveAt(i);
                            skippedDead++;
                            continue;
                        }

                        return UndoMoveEntryLocked(trimmedRoot, doc, i, candidate, skippedDead);
                    }

                    if (candidate.IsExpired)
                    {
                        PersistSkippedDeadLocked(trimmedRoot, doc, skippedDead);
                        return new UndoArchiveResult
                        {
                            Success = false,
                            Action = OperationLogEntry.ActionDedupeRecycle,
                            ErrorCode = "RecycleExpired",
                            Message = "该判重回收件已过期（超过 30 天保留期并被清理），无法撤销恢复。" + FormatSkippedSuffix(skippedDead),
                            RestoredSourcePath = candidate.SourcePath,
                            OriginalDestPath = ResolveRecyclePath(candidate),
                            RemainingCount = doc.Entries.Count
                        };
                    }

                    string recyclePath = ResolveRecyclePath(candidate);
                    if (string.IsNullOrWhiteSpace(recyclePath) || !File.Exists(recyclePath))
                    {
                        doc.Entries.RemoveAt(i);
                        skippedDead++;
                        continue;
                    }

                    return UndoDedupeRecycleEntryLocked(trimmedRoot, doc, i, candidate, recyclePath, skippedDead);
                }

                PersistSkippedDeadLocked(trimmedRoot, doc, skippedDead);
                string emptyMessage = skippedDead > 0
                    ? string.Format(CultureInfo.InvariantCulture, "已清理 {0} 条失效记录，暂无可撤销的最近归档记录。", skippedDead)
                    : "暂无可撤销的最近归档记录。";

                return new UndoArchiveResult
                {
                    Success = false,
                    ErrorCode = "EmptyLog",
                    Message = emptyMessage,
                    RemainingCount = doc.Entries.Count
                };
            }
        }

        private static UndoArchiveResult UndoMoveEntryLocked(
            string trimmedRoot,
            OperationLogDocument doc,
            int entryIndex,
            OperationLogEntry candidate,
            int skippedDead)
        {
            string srcPath = candidate.SourcePath;
            string destPath = candidate.DestPath;
            string skippedSuffix = FormatSkippedSuffix(skippedDead);

            if (File.Exists(srcPath) || Directory.Exists(srcPath))
            {
                PersistSkippedDeadLocked(trimmedRoot, doc, skippedDead);
                return new UndoArchiveResult
                {
                    Success = false,
                    Action = OperationLogEntry.ActionMove,
                    ErrorCode = "SourceOccupied",
                    Message = "原路径已被其他文件占用，已拒绝覆盖：" + srcPath + skippedSuffix,
                    RestoredSourcePath = srcPath,
                    OriginalDestPath = destPath,
                    RemainingCount = doc.Entries.Count
                };
            }

            string dirError;
            if (!TryEnsureParentDirectory(srcPath, out dirError))
            {
                PersistSkippedDeadLocked(trimmedRoot, doc, skippedDead);
                return new UndoArchiveResult
                {
                    Success = false,
                    Action = OperationLogEntry.ActionMove,
                    ErrorCode = "SourceDirError",
                    Message = "无法恢复原目录：" + dirError + skippedSuffix,
                    RestoredSourcePath = srcPath,
                    OriginalDestPath = destPath,
                    RemainingCount = doc.Entries.Count
                };
            }

            if (!FileSafetyHelper.SafeMove(destPath, srcPath))
            {
                PersistSkippedDeadLocked(trimmedRoot, doc, skippedDead);
                return new UndoArchiveResult
                {
                    Success = false,
                    Action = OperationLogEntry.ActionMove,
                    ErrorCode = "MoveFailed",
                    Message = "文件可能正在被其他程序占用，暂时无法撤销移动。" + skippedSuffix,
                    RestoredSourcePath = srcPath,
                    OriginalDestPath = destPath,
                    RemainingCount = doc.Entries.Count
                };
            }

            LibraryIndexManager.RemoveFile(trimmedRoot, destPath);
            doc.Entries.RemoveAt(entryIndex);
            SaveDocumentLocked(trimmedRoot, doc);

            long restoredSize;
            DateTime restoredLastWriteUtc;
            DateTime unusedLocal;
            ReadRestoredFileAttributes(srcPath, candidate.SizeBytes, out restoredSize, out restoredLastWriteUtc, out unusedLocal);
            UndoExemptionManager.AddExemption(trimmedRoot, srcPath, restoredSize, restoredLastWriteUtc);

            return new UndoArchiveResult
            {
                Success = true,
                Action = OperationLogEntry.ActionMove,
                Message = "已撤销最近归档并还原至：" + srcPath + skippedSuffix,
                RestoredSourcePath = srcPath,
                OriginalDestPath = destPath,
                RemainingCount = doc.Entries.Count
            };
        }

        private static UndoArchiveResult UndoDedupeRecycleEntryLocked(
            string trimmedRoot,
            OperationLogDocument doc,
            int entryIndex,
            OperationLogEntry candidate,
            string recyclePath,
            int skippedDead)
        {
            string srcPath = candidate.SourcePath;
            string skippedSuffix = FormatSkippedSuffix(skippedDead);

            string actualRestorePath;
            bool restoredWithRename;
            if (!ResolveDedupeRestorePath(srcPath, out actualRestorePath, out restoredWithRename))
            {
                PersistSkippedDeadLocked(trimmedRoot, doc, skippedDead);
                return new UndoArchiveResult
                {
                    Success = false,
                    Action = OperationLogEntry.ActionDedupeRecycle,
                    ErrorCode = "SourceDirError",
                    Message = "无法恢复原目录：" + srcPath + skippedSuffix,
                    RestoredSourcePath = srcPath,
                    OriginalDestPath = recyclePath,
                    RemainingCount = doc.Entries.Count
                };
            }

            string dirError;
            if (!TryEnsureParentDirectory(actualRestorePath, out dirError))
            {
                PersistSkippedDeadLocked(trimmedRoot, doc, skippedDead);
                return new UndoArchiveResult
                {
                    Success = false,
                    Action = OperationLogEntry.ActionDedupeRecycle,
                    ErrorCode = "SourceDirError",
                    Message = "无法恢复原目录：" + dirError + skippedSuffix,
                    RestoredSourcePath = actualRestorePath,
                    OriginalDestPath = recyclePath,
                    RemainingCount = doc.Entries.Count
                };
            }

            if (!FileSafetyHelper.SafeMove(recyclePath, actualRestorePath))
            {
                PersistSkippedDeadLocked(trimmedRoot, doc, skippedDead);
                return new UndoArchiveResult
                {
                    Success = false,
                    Action = OperationLogEntry.ActionDedupeRecycle,
                    ErrorCode = "MoveFailed",
                    Message = "文件可能正在被其他程序占用，暂时无法从回收区恢复。" + skippedSuffix,
                    RestoredSourcePath = actualRestorePath,
                    OriginalDestPath = recyclePath,
                    RemainingCount = doc.Entries.Count
                };
            }

            TryDeleteEmptyRecycleDateDir(trimmedRoot, recyclePath);

            doc.Entries.RemoveAt(entryIndex);
            SaveDocumentLocked(trimmedRoot, doc);

            long restoredSize;
            DateTime restoredLastWriteUtc;
            DateTime restoredLastWriteLocal;
            ReadRestoredFileAttributes(
                actualRestorePath,
                candidate.SizeBytes,
                out restoredSize,
                out restoredLastWriteUtc,
                out restoredLastWriteLocal);

            TryUpsertRestoredLibraryFileIfInside(trimmedRoot, actualRestorePath, restoredSize, restoredLastWriteLocal);
            UndoExemptionManager.AddExemption(trimmedRoot, actualRestorePath, restoredSize, restoredLastWriteUtc);

            string msg = restoredWithRename
                ? "原路径已被占用，已安全恢复至：" + actualRestorePath + skippedSuffix
                : "已撤销判重回收并还原至：" + actualRestorePath + skippedSuffix;

            return new UndoArchiveResult
            {
                Success = true,
                Action = OperationLogEntry.ActionDedupeRecycle,
                RestoredWithRename = restoredWithRename,
                Message = msg,
                RestoredSourcePath = actualRestorePath,
                OriginalDestPath = recyclePath,
                RemainingCount = doc.Entries.Count
            };
        }

        internal static bool ResolveDedupeRestorePath(string originalSourcePath, out string actualRestorePath, out bool restoredWithRename)
        {
            actualRestorePath = string.Empty;
            restoredWithRename = false;
            if (string.IsNullOrWhiteSpace(originalSourcePath))
            {
                return false;
            }

            string trimmed = originalSourcePath.Trim();
            if (!File.Exists(trimmed) && !Directory.Exists(trimmed))
            {
                actualRestorePath = trimmed;
                return true;
            }

            string dir = Path.GetDirectoryName(trimmed);
            string fileName = Path.GetFileName(trimmed);
            if (string.IsNullOrWhiteSpace(dir) || string.IsNullOrWhiteSpace(fileName))
            {
                return false;
            }

            string stem = Path.GetFileNameWithoutExtension(fileName);
            string ext = Path.GetExtension(fileName);

            string firstCandidate = BuildUniqueRestoreCandidate(dir, stem, " (已恢复)", ext);
            if (!File.Exists(firstCandidate) && !Directory.Exists(firstCandidate))
            {
                actualRestorePath = firstCandidate;
                restoredWithRename = true;
                return true;
            }

            for (int index = 2; index < int.MaxValue; index++)
            {
                string suffix = " (已恢复 " + index.ToString(CultureInfo.InvariantCulture) + ")";
                string candidate = BuildUniqueRestoreCandidate(dir, stem, suffix, ext);
                if (!File.Exists(candidate) && !Directory.Exists(candidate))
                {
                    actualRestorePath = candidate;
                    restoredWithRename = true;
                    return true;
                }
            }

            return false;
        }

        private static string BuildUniqueRestoreCandidate(string dir, string stem, string suffix, string ext)
        {
            const int maxRestorePathLength = 240;
            string candidate = Path.Combine(dir, stem + suffix + ext);
            if (candidate.Length <= maxRestorePathLength)
            {
                return candidate;
            }

            int dirPrefixLen = Path.Combine(dir, "x").Length - 1;
            int maxStemLen = maxRestorePathLength - dirPrefixLen - suffix.Length - ext.Length;
            if (maxStemLen <= 0)
            {
                return candidate;
            }

            string trimmedStem = stem.Length > maxStemLen ? stem.Substring(0, maxStemLen) : stem;
            if (trimmedStem.Length > 0 && char.IsHighSurrogate(trimmedStem[trimmedStem.Length - 1]))
            {
                trimmedStem = trimmedStem.Substring(0, trimmedStem.Length - 1);
            }

            return Path.Combine(dir, trimmedStem + suffix + ext);
        }

        private static bool TryEnsureParentDirectory(string filePath, out string errorMessage)
        {
            errorMessage = string.Empty;
            try
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        private static void ReadRestoredFileAttributes(
            string filePath,
            long fallbackSize,
            out long restoredSize,
            out DateTime restoredLastWriteUtc,
            out DateTime restoredLastWriteLocal)
        {
            restoredSize = fallbackSize;
            restoredLastWriteUtc = DateTime.UtcNow;
            restoredLastWriteLocal = DateTime.Now;
            try
            {
                var info = new FileInfo(filePath);
                if (info.Exists)
                {
                    restoredSize = info.Length;
                    restoredLastWriteUtc = info.LastWriteTimeUtc;
                    restoredLastWriteLocal = info.LastWriteTime;
                }
            }
            catch
            {
            }
        }

        private static void TryUpsertRestoredLibraryFileIfInside(
            string libraryRoot,
            string restoredPath,
            long restoredSize,
            DateTime restoredLastWriteLocal)
        {
            try
            {
                string subject = DedupeRecycleManager.ExtractSubjectFromLibraryPath(libraryRoot, restoredPath);
                if (string.IsNullOrEmpty(subject))
                {
                    return;
                }

                if (!File.Exists(LibraryIndexManager.GetIndexPath(libraryRoot)))
                {
                    return;
                }

                LibraryIndexManager.UpsertFile(
                    libraryRoot,
                    restoredPath,
                    subject,
                    restoredSize,
                    restoredLastWriteLocal,
                    restoredLastWriteLocal,
                    false);
            }
            catch
            {
            }
        }

        private static void TryDeleteEmptyRecycleDateDir(string libraryRoot, string recyclePath)
        {
            try
            {
                string recycleRoot = NormalizePathForComparison(DedupeRecycleManager.GetRecycleRoot(libraryRoot));
                string dateDir = Path.GetDirectoryName(recyclePath);
                if (string.IsNullOrEmpty(recycleRoot) || string.IsNullOrWhiteSpace(dateDir))
                {
                    return;
                }

                string parentOfDateDir = NormalizePathForComparison(Path.GetDirectoryName(dateDir));
                if (!string.Equals(parentOfDateDir, recycleRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                if (Directory.Exists(dateDir))
                {
                    using (var enumerator = Directory.EnumerateFileSystemEntries(dateDir).GetEnumerator())
                    {
                        if (!enumerator.MoveNext())
                        {
                            Directory.Delete(dateDir, false);
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static bool IsValidPeekableEntry(OperationLogEntry entry)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.SourcePath))
            {
                return false;
            }

            if (string.Equals(entry.Action, OperationLogEntry.ActionDedupeRecycle, StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(entry.RecyclePath) || !string.IsNullOrWhiteSpace(entry.DestPath);
            }

            return !string.IsNullOrWhiteSpace(entry.DestPath);
        }

        private static string ResolveRecyclePath(OperationLogEntry entry)
        {
            if (entry == null)
            {
                return string.Empty;
            }

            return !string.IsNullOrWhiteSpace(entry.RecyclePath)
                ? entry.RecyclePath
                : (entry.DestPath ?? string.Empty);
        }

        private static void TrimOverflowEntriesLocked(OperationLogDocument doc)
        {
            int excess = doc.Entries.Count - OperationLogDocument.MaxEntries;
            if (excess > 0)
            {
                doc.Entries.RemoveRange(0, excess);
            }
        }

        private static bool IsRecyclePathDateExpired(string recyclePath, DateTime cutoffDateLocal)
        {
            try
            {
                string dateDir = Path.GetDirectoryName(recyclePath);
                string folderName = string.IsNullOrEmpty(dateDir) ? string.Empty : Path.GetFileName(dateDir);
                DateTime folderDate;
                return DedupeRecycleManager.TryParseRecycleDateFolder(folderName, out folderDate)
                    && folderDate.Date < cutoffDateLocal.Date;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsEntryTimestampExpired(string rawTimestamp, DateTime cutoffDateLocal)
        {
            DateTime parsed;
            if (!LibraryIndexManager.TryParseTimestamp(rawTimestamp, out parsed))
            {
                return false;
            }

            return parsed.Date < cutoffDateLocal.Date;
        }

        private static string FormatSkippedSuffix(int skippedDead)
        {
            return skippedDead > 0
                ? string.Format(CultureInfo.InvariantCulture, "（已跳过 {0} 条失效记录）", skippedDead)
                : string.Empty;
        }

        private static void PersistSkippedDeadLocked(string libraryRoot, OperationLogDocument doc, int skippedDead)
        {
            if (skippedDead > 0)
            {
                SaveDocumentLocked(libraryRoot, doc);
            }
        }

        private static string NormalizePathForComparison(string path)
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

        private static OperationLogDocument LoadValidOrEmptyLocked(string libraryRoot)
        {
            string logPath = GetLogPath(libraryRoot);
            if (!File.Exists(logPath))
            {
                return CreateEmptyDocument();
            }

            if (!JsonFileHelper.TryReadJson(logPath, out OperationLogDocument doc) ||
                doc == null ||
                doc.Version != OperationLogDocument.CurrentVersion ||
                doc.Entries == null)
            {
                return CreateEmptyDocument();
            }

            return doc;
        }

        private static bool SaveDocumentLocked(string libraryRoot, OperationLogDocument doc)
        {
            try
            {
                string logPath = GetLogPath(libraryRoot);
                string dir = Path.GetDirectoryName(logPath);
                if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                return JsonFileHelper.TrySaveJsonAtomic(logPath, doc);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("OperationLogManager 保存操作日志失败 (" + libraryRoot + "): " + ex.Message);
                return false;
            }
        }

        private static OperationLogDocument CreateEmptyDocument()
        {
            return new OperationLogDocument
            {
                Version = OperationLogDocument.CurrentVersion,
                Entries = new List<OperationLogEntry>()
            };
        }
    }
}
