// 提供改科目标路径计算纯函数及基于 FileSafetyHelper 的安全移动与去重回收合并逻辑
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 改科文件移动执行结果。
    /// </summary>
    public sealed class ReclassifyResult
    {
        public bool Success { get; set; }
        public bool Merged { get; set; }
        public bool Unchanged { get; set; }
        public string DestinationPath { get; set; }
        public string StatusMessage { get; set; }

        public ReclassifyResult()
        {
            DestinationPath = string.Empty;
            StatusMessage = string.Empty;
        }
    }

    /// <summary>
    /// 批量改科逐份移动汇总结果。
    /// </summary>
    public sealed class BatchReclassifyResult
    {
        public string TargetSubject { get; set; }
        public int TotalCount { get; set; }
        public int SucceededCount { get; set; }
        public int UnchangedCount { get; set; }
        public int MergedCount { get; set; }
        public int FailedCount { get; set; }
        public List<string> SucceededOriginalPaths { get; set; }
        public List<string> FailedOriginalPaths { get; set; }
        public List<string> FailureMessages { get; set; }
        public string StatusMessage { get; set; }

        public BatchReclassifyResult()
        {
            TargetSubject = string.Empty;
            SucceededOriginalPaths = new List<string>();
            FailedOriginalPaths = new List<string>();
            FailureMessages = new List<string>();
            StatusMessage = string.Empty;
        }
    }

    /// <summary>
    /// 改科纯路径计算与磁盘文件移动静态辅助类。
    /// </summary>
    public static class ReclassifyHelper
    {
        private static readonly char[] PathSeparators = { '\\', '/' };
        private static readonly DateTime MinValidTime = new DateTime(2000, 1, 1, 0, 0, 0);

        public static string ExtractMonthFolderName(string sourceFilePath, DateTime fallbackFileTime)
        {
            if (!string.IsNullOrWhiteSpace(sourceFilePath))
            {
                string[] segments = sourceFilePath.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
                if (segments.Length >= 2)
                {
                    string parentFolder = segments[segments.Length - 2];
                    if (LibraryScanner.IsValidMonthDirectoryName(parentFolder))
                    {
                        return parentFolder;
                    }
                }
            }

            DateTime effective = fallbackFileTime >= MinValidTime ? fallbackFileTime : DateTime.Now;
            return effective.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        }

        public static string ComputeTargetDirectory(
            string libraryRoot,
            string sourceFilePath,
            string newSubject,
            DateTime fallbackFileTime)
        {
            string safeRoot = (libraryRoot ?? string.Empty).Trim();
            string safeSubject = string.IsNullOrWhiteSpace(newSubject)
                ? ClassifierEngine.UnclassifiedSubject
                : newSubject.Trim();
            string monthFolder = ExtractMonthFolderName(sourceFilePath, fallbackFileTime);
            return Path.Combine(safeRoot, safeSubject, monthFolder);
        }

        public static BatchReclassifyResult MoveSlidesToSubject(
            IList<SlideItem> items,
            string libraryRoot,
            string newSubject)
        {
            string targetSubject = string.IsNullOrWhiteSpace(newSubject)
                ? ClassifierEngine.UnclassifiedSubject
                : newSubject.Trim();
            var summary = new BatchReclassifyResult
            {
                TargetSubject = targetSubject
            };

            if (items == null || items.Count == 0)
            {
                summary.StatusMessage = "未选择任何课件";
                return summary;
            }

            for (int i = 0; i < items.Count; i++)
            {
                SlideItem item = items[i];
                if (item == null)
                {
                    continue;
                }

                summary.TotalCount++;
                ReclassifyResult single = MoveSlideToSubject(item, libraryRoot, targetSubject);
                if (single != null && single.Success)
                {
                    summary.SucceededCount++;
                    if (single.Unchanged)
                    {
                        summary.UnchangedCount++;
                    }

                    if (single.Merged)
                    {
                        summary.MergedCount++;
                    }

                    if (!string.IsNullOrWhiteSpace(item.FullPath))
                    {
                        summary.SucceededOriginalPaths.Add(item.FullPath);
                    }
                }
                else
                {
                    summary.FailedCount++;
                    if (!string.IsNullOrWhiteSpace(item.FullPath))
                    {
                        summary.FailedOriginalPaths.Add(item.FullPath);
                    }

                    string err = single != null && !string.IsNullOrWhiteSpace(single.StatusMessage)
                        ? single.StatusMessage
                        : "改科失败";
                    summary.FailureMessages.Add(err);
                }
            }

            if (summary.FailedCount == 0)
            {
                summary.StatusMessage = string.Format(
                    CultureInfo.InvariantCulture,
                    "已将 {0} 份课件移至「{1}」",
                    summary.SucceededCount,
                    targetSubject);
            }
            else
            {
                string firstErr = summary.FailureMessages.Count > 0 ? summary.FailureMessages[0] : "部分文件移动失败";
                summary.StatusMessage = string.Format(
                    CultureInfo.InvariantCulture,
                    "批量改科：成功 {0} 份，失败 {1} 份（{2}）",
                    summary.SucceededCount,
                    summary.FailedCount,
                    firstErr);
            }

            return summary;
        }

        public static ReclassifyResult MoveSlideToSubject(SlideItem item, string libraryRoot, string newSubject)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.FullPath) || string.IsNullOrWhiteSpace(libraryRoot))
            {
                return Failed("改科失败：课件参数无效");
            }

            string targetSubject = string.IsNullOrWhiteSpace(newSubject)
                ? ClassifierEngine.UnclassifiedSubject
                : newSubject.Trim();

            try
            {
                if (!File.Exists(item.FullPath))
                {
                    return Failed("改科失败：原文件不存在或已被移动");
                }

                string targetDir = ComputeTargetDirectory(libraryRoot, item.FullPath, targetSubject, item.FileTime);
                string fileName = !string.IsNullOrWhiteSpace(item.FileName)
                    ? Path.GetFileName(item.FileName)
                    : Path.GetFileName(item.FullPath);

                string currentDir = Path.GetDirectoryName(Path.GetFullPath(item.FullPath));
                string normalizedTargetDir = Path.GetFullPath(targetDir);
                if (!string.IsNullOrEmpty(currentDir)
                    && string.Equals(
                        currentDir.TrimEnd(PathSeparators),
                        normalizedTargetDir.TrimEnd(PathSeparators),
                        StringComparison.OrdinalIgnoreCase))
                {
                    return new ReclassifyResult
                    {
                        Success = true,
                        Unchanged = true,
                        DestinationPath = item.FullPath,
                        StatusMessage = "当前已在「" + targetSubject + "」"
                    };
                }

                if (!Directory.Exists(targetDir))
                {
                    Directory.CreateDirectory(targetDir);
                }

                var srcInfo = new FileInfo(item.FullPath);
                long srcSize = srcInfo.Length;
                string matchedDupPath;
                SourceFileSnapshot snapshotAtHash;
                string destPath = FileSafetyHelper.ResolveUniqueDestination(
                    targetDir,
                    fileName,
                    srcSize,
                    item.FullPath,
                    out matchedDupPath,
                    out snapshotAtHash);

                if (destPath == null)
                {
                    string mergedTargetPath = !string.IsNullOrWhiteSpace(matchedDupPath)
                        ? matchedDupPath
                        : Path.Combine(targetDir, fileName);
                    if (PathsEqual(item.FullPath, mergedTargetPath))
                    {
                        return new ReclassifyResult
                        {
                            Success = true,
                            Unchanged = true,
                            DestinationPath = item.FullPath,
                            StatusMessage = "当前已在「" + targetSubject + "」"
                        };
                    }

                    if (!File.Exists(mergedTargetPath))
                    {
                        return Failed("改科失败：无法确定目标路径");
                    }

                    DateTime now = DateTime.Now;
                    DedupeRecycleManager.PurgeExpired(
                        libraryRoot,
                        now,
                        DedupeRecycleManager.DefaultRetentionDays,
                        warnMsg => Trace.TraceWarning(warnMsg));

                    DedupeRecycleResult recycleRes = DedupeRecycleManager.MoveDuplicateToRecycle(
                        libraryRoot,
                        item.FullPath,
                        mergedTargetPath,
                        targetSubject,
                        snapshotAtHash,
                        now,
                        warnMsg => Trace.TraceWarning(warnMsg));
                    if (!recycleRes.Success)
                    {
                        return Failed("改科合并失败（原件已保留）：" + recycleRes.Message);
                    }

                    long primarySize;
                    DateTime primaryTime;
                    TryReadSizeAndTime(mergedTargetPath, srcSize, item.FileTime, out primarySize, out primaryTime);

                    LibraryIndexManager.MoveOrMergeFile(
                        libraryRoot,
                        item.FullPath,
                        mergedTargetPath,
                        targetSubject,
                        primarySize,
                        primaryTime,
                        item.IsAnswer,
                        true);

                    return new ReclassifyResult
                    {
                        Success = true,
                        Merged = true,
                        DestinationPath = mergedTargetPath,
                        StatusMessage = "已移至「" + targetSubject + "」（同名同大小文件已合并，原件已入回收区）"
                    };
                }

                if (!FileSafetyHelper.SafeMove(item.FullPath, destPath))
                {
                    return Failed("改科失败：文件可能正被占用或无写入权限");
                }

                long movedSize;
                DateTime movedTime;
                TryReadSizeAndTime(destPath, srcSize, item.FileTime, out movedSize, out movedTime);

                LibraryIndexManager.MoveOrMergeFile(
                    libraryRoot,
                    item.FullPath,
                    destPath,
                    targetSubject,
                    movedSize,
                    movedTime,
                    item.IsAnswer,
                    false);
                OperationLogManager.UpdateDestPath(libraryRoot, item.FullPath, destPath);

                string destFileName = Path.GetFileName(destPath);
                string msg = string.Equals(destFileName, fileName, StringComparison.OrdinalIgnoreCase)
                    ? "已移至「" + targetSubject + "」"
                    : "已移至「" + targetSubject + "」（重名已存为 " + destFileName + "）";

                return new ReclassifyResult
                {
                    Success = true,
                    Merged = false,
                    DestinationPath = destPath,
                    StatusMessage = msg
                };
            }
            catch (Exception ex)
            {
                return Failed("改科失败：" + ex.Message);
            }
        }

        private static bool PathsEqual(string pathA, string pathB)
        {
            try
            {
                return string.Equals(
                    Path.GetFullPath(pathA),
                    Path.GetFullPath(pathB),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static void TryReadSizeAndTime(
            string path,
            long fallbackSize,
            DateTime fallbackTime,
            out long size,
            out DateTime time)
        {
            size = fallbackSize;
            time = fallbackTime;
            try
            {
                var info = new FileInfo(path);
                if (info.Exists)
                {
                    size = info.Length;
                    time = info.LastWriteTime;
                }
            }
            catch
            {
                // 读取新文件属性失败时回退原值
            }
        }

        private static ReclassifyResult Failed(string message)
        {
            return new ReclassifyResult
            {
                Success = false,
                StatusMessage = message
            };
        }
    }
}
