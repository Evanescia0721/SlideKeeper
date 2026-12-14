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
                    if (entry != null && !string.IsNullOrWhiteSpace(entry.SourcePath) && !string.IsNullOrWhiteSpace(entry.DestPath))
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
                    Action = "Move",
                    SourcePath = sourcePath.Trim(),
                    DestPath = destPath.Trim(),
                    SizeBytes = sizeBytes < 0 ? 0 : sizeBytes,
                    Subject = subject ?? string.Empty
                });

                int excess = doc.Entries.Count - OperationLogDocument.MaxEntries;
                if (excess > 0)
                {
                    doc.Entries.RemoveRange(0, excess);
                }

                return SaveDocumentLocked(trimmedRoot, doc);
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
                    if (candidate == null ||
                        !string.Equals(candidate.Action, "Move", StringComparison.OrdinalIgnoreCase) ||
                        string.IsNullOrWhiteSpace(candidate.SourcePath) ||
                        string.IsNullOrWhiteSpace(candidate.DestPath))
                    {
                        continue;
                    }

                    string srcPath = candidate.SourcePath;
                    string destPath = candidate.DestPath;

                    if (!File.Exists(destPath))
                    {
                        doc.Entries.RemoveAt(i);
                        skippedDead++;
                        continue;
                    }

                    string skippedSuffix = FormatSkippedSuffix(skippedDead);

                    if (File.Exists(srcPath) || Directory.Exists(srcPath))
                    {
                        PersistSkippedDeadLocked(trimmedRoot, doc, skippedDead);
                        return new UndoArchiveResult
                        {
                            Success = false,
                            ErrorCode = "SourceOccupied",
                            Message = "原路径已被其他文件占用，已拒绝覆盖：" + srcPath + skippedSuffix,
                            RestoredSourcePath = srcPath,
                            OriginalDestPath = destPath,
                            RemainingCount = doc.Entries.Count
                        };
                    }

                    try
                    {
                        string srcDir = Path.GetDirectoryName(srcPath);
                        if (!string.IsNullOrWhiteSpace(srcDir) && !Directory.Exists(srcDir))
                        {
                            Directory.CreateDirectory(srcDir);
                        }
                    }
                    catch (Exception ex)
                    {
                        PersistSkippedDeadLocked(trimmedRoot, doc, skippedDead);
                        return new UndoArchiveResult
                        {
                            Success = false,
                            ErrorCode = "SourceDirError",
                            Message = "无法恢复原目录：" + ex.Message + skippedSuffix,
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
                            ErrorCode = "MoveFailed",
                            Message = "文件可能正在被其他程序占用，暂时无法撤销移动。" + skippedSuffix,
                            RestoredSourcePath = srcPath,
                            OriginalDestPath = destPath,
                            RemainingCount = doc.Entries.Count
                        };
                    }

                    LibraryIndexManager.RemoveFile(trimmedRoot, destPath);
                    doc.Entries.RemoveAt(i);
                    SaveDocumentLocked(trimmedRoot, doc);

                    long restoredSize = candidate.SizeBytes;
                    DateTime restoredLastWriteUtc = DateTime.UtcNow;
                    try
                    {
                        var restoredInfo = new FileInfo(srcPath);
                        if (restoredInfo.Exists)
                        {
                            restoredSize = restoredInfo.Length;
                            restoredLastWriteUtc = restoredInfo.LastWriteTimeUtc;
                        }
                    }
                    catch
                    {
                        // 读取还原文件属性失败时回退记录值，不影响撤销结果
                    }

                    UndoExemptionManager.AddExemption(trimmedRoot, srcPath, restoredSize, restoredLastWriteUtc);

                    return new UndoArchiveResult
                    {
                        Success = true,
                        Message = "已撤销最近归档并还原至：" + srcPath + skippedSuffix,
                        RestoredSourcePath = srcPath,
                        OriginalDestPath = destPath,
                        RemainingCount = doc.Entries.Count
                    };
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
