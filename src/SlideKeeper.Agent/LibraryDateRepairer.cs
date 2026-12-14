// 提供后台启动时的课件库历史归档日期一次性修复执行器：手工逐层遍历 {库根}/{学科}/{yyyy-MM}/{MMdd_原名} 并写回本地 00:00 时间戳
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SlideKeeper.Core;

namespace SlideKeeper.Agent
{
    public sealed class LibraryDateRepairSummary
    {
        public bool Completed { get; set; }
        public int CheckedFiles { get; set; }
        public int RepairedFiles { get; set; }
        public int SkippedFiles { get; set; }
        public int FailedFiles { get; set; }
    }

    public static class LibraryDateRepairer
    {
        public static LibraryDateRepairSummary RepairLibrary(string libraryRoot)
        {
            return RepairLibrary(
                libraryRoot,
                Directory.Exists,
                DefaultEnumerateDirectories,
                DefaultEnumerateFiles,
                File.GetAttributes,
                File.GetLastWriteTime,
                File.SetLastWriteTime,
                File.SetCreationTime);
        }

        internal static LibraryDateRepairSummary RepairLibrary(
            string libraryRoot,
            Func<string, bool> directoryExists,
            Func<string, IEnumerable<string>> enumerateDirectories,
            Func<string, IEnumerable<string>> enumerateFiles,
            Func<string, FileAttributes> getAttributes,
            Func<string, DateTime> getLastWriteTime,
            Action<string, DateTime> setLastWriteTime,
            Action<string, DateTime> setCreationTime)
        {
            var summary = new LibraryDateRepairSummary();
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                AgentLog.Warn("库日期一次性修复跳过：LibraryRoot 为空，保留未完成标志以便下次重试");
                return summary;
            }

            Func<string, bool> effectiveDirExists = directoryExists ?? Directory.Exists;
            Func<string, IEnumerable<string>> effectiveEnumDirs = enumerateDirectories ?? DefaultEnumerateDirectories;
            Func<string, IEnumerable<string>> effectiveEnumFiles = enumerateFiles ?? DefaultEnumerateFiles;
            Func<string, FileAttributes> effectiveGetAttrs = getAttributes ?? File.GetAttributes;
            Func<string, DateTime> effectiveGetLastWrite = getLastWriteTime ?? File.GetLastWriteTime;
            Action<string, DateTime> effectiveSetLastWrite = setLastWriteTime ?? File.SetLastWriteTime;
            Action<string, DateTime> effectiveSetCreation = setCreationTime ?? File.SetCreationTime;

            string trimmedRoot = libraryRoot.Trim();
            try
            {
                if (!effectiveDirExists(trimmedRoot))
                {
                    AgentLog.Warn("库日期一次性修复跳过：课件库根目录不存在 (" + trimmedRoot + ")，保留未完成标志以便下次重试");
                    return summary;
                }

                // 严格按库结构逐层手工遍历，禁用 SearchOption.AllDirectories
                foreach (string subjectDir in effectiveEnumDirs(trimmedRoot))
                {
                    string subjectName = ExtractEntryName(subjectDir);
                    if (LibraryDateRepairHelper.ShouldSkipSubjectDirectory(subjectName))
                    {
                        continue;
                    }

                    if (ShouldSkipDirectoryByAttributes(subjectDir, effectiveGetAttrs))
                    {
                        continue;
                    }

                    foreach (string monthDir in effectiveEnumDirs(subjectDir))
                    {
                        string monthName = ExtractEntryName(monthDir);
                        if (!LibraryDateRepairHelper.IsValidMonthFolderName(monthName))
                        {
                            continue;
                        }

                        if (ShouldSkipDirectoryByAttributes(monthDir, effectiveGetAttrs))
                        {
                            continue;
                        }

                        foreach (string filePath in effectiveEnumFiles(monthDir))
                        {
                            ProcessMonthFile(
                                filePath,
                                monthName,
                                summary,
                                effectiveGetAttrs,
                                effectiveGetLastWrite,
                                effectiveSetLastWrite,
                                effectiveSetCreation);
                        }
                    }
                }

                summary.Completed = true;
                AgentLog.Info(string.Format(
                    CultureInfo.InvariantCulture,
                    "库日期一次性修复完成: 检查 {0} 个文件，修复 {1} 个，失败 {2} 个",
                    summary.CheckedFiles,
                    summary.RepairedFiles,
                    summary.FailedFiles));
            }
            catch (Exception ex)
            {
                summary.Completed = false;
                AgentLog.Warn(string.Format(
                    CultureInfo.InvariantCulture,
                    "库日期一次性修复中途异常，保留未完成标志以便下次启动重试 (已检查 {0} 个，已修复 {1} 个，失败 {2} 个): {3}",
                    summary.CheckedFiles,
                    summary.RepairedFiles,
                    summary.FailedFiles,
                    ex.Message));
            }

            return summary;
        }

        private static void ProcessMonthFile(
            string filePath,
            string monthName,
            LibraryDateRepairSummary summary,
            Func<string, FileAttributes> getAttributes,
            Func<string, DateTime> getLastWriteTime,
            Action<string, DateTime> setLastWriteTime,
            Action<string, DateTime> setCreationTime)
        {
            string fileName = ExtractEntryName(filePath);
            if (string.IsNullOrEmpty(fileName))
            {
                return;
            }

            summary.CheckedFiles++;

            DateTime encodedDate;
            if (!LibraryDateRepairHelper.TryParseEncodedDate(monthName, fileName, out encodedDate))
            {
                summary.SkippedFiles++;
                return;
            }

            try
            {
                FileAttributes fileAttrs = getAttributes(filePath);
                if ((fileAttrs & FileAttributes.ReparsePoint) != 0)
                {
                    summary.SkippedFiles++;
                    return;
                }

                DateTime currentLastWriteTime = getLastWriteTime(filePath);
                if (!LibraryDateRepairHelper.NeedsRepair(currentLastWriteTime, encodedDate))
                {
                    summary.SkippedFiles++;
                    return;
                }

                DateTime targetLocalMidnight = LibraryDateRepairHelper.BuildLocalMidnight(encodedDate);
                setLastWriteTime(filePath, targetLocalMidnight);
                setCreationTime(filePath, targetLocalMidnight);
                summary.RepairedFiles++;
            }
            catch (Exception ex)
            {
                summary.FailedFiles++;
                AgentLog.Warn("库日期修复单文件失败 (" + filePath + "): " + ex.Message);
            }
        }

        private static bool ShouldSkipDirectoryByAttributes(
            string dirPath,
            Func<string, FileAttributes> getAttributes)
        {
            try
            {
                FileAttributes attrs = getAttributes(dirPath);
                const FileAttributes blockedAttributes = FileAttributes.ReparsePoint | FileAttributes.System;
                return (attrs & blockedAttributes) != 0;
            }
            catch (Exception ex)
            {
                AgentLog.Warn("库日期修复读取目录属性跳过 (" + dirPath + "): " + ex.Message);
                return true;
            }
        }

        private static IEnumerable<string> DefaultEnumerateDirectories(string dirPath)
        {
            return Directory.EnumerateDirectories(dirPath, "*", SearchOption.TopDirectoryOnly);
        }

        private static IEnumerable<string> DefaultEnumerateFiles(string dirPath)
        {
            return Directory.EnumerateFiles(dirPath, "*", SearchOption.TopDirectoryOnly);
        }

        private static string ExtractEntryName(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            string trimmed = path.TrimEnd('\\', '/');
            if (trimmed.Length == 0)
            {
                return string.Empty;
            }

            return Path.GetFileName(trimmed);
        }
    }
}
