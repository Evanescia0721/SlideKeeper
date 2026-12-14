using System;
using System.Collections.Generic;
using System.IO;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core
{
    /// <summary>
    /// 管理 &lt;LibraryRoot&gt;/_Config/drive-sweep-preview.json 全盘首扫预览与手工确认执行。
    /// </summary>
    public static class DriveSweepPreviewManager
    {
        public const string PreviewFileName = "drive-sweep-preview.json";
        private static readonly object SyncRoot = new object();

        private static readonly string[] PreferredSubjectOrder =
        {
            "语文", "数学", "英语", "物理", "化学", "生物", "历史", "地理", "政治", ClassifierEngine.UnclassifiedSubject
        };

        public static string GetPreviewPath(string libraryRoot)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return string.Empty;
            }

            return Path.Combine(libraryRoot.Trim(), "_Config", PreviewFileName);
        }

        public static bool SavePreview(string libraryRoot, List<DriveSweepPreviewEntry> items, DateTime now)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) || items == null)
            {
                return false;
            }

            string trimmedRoot = libraryRoot.Trim();
            lock (SyncRoot)
            {
                if (items.Count == 0)
                {
                    ClearPreviewLocked(trimmedRoot);
                    return true;
                }

                var doc = new DriveSweepPreviewDocument
                {
                    Version = DriveSweepPreviewDocument.CurrentVersion,
                    GeneratedAt = LibraryIndexManager.FormatTimestamp(now),
                    Dismissed = false,
                    Items = new List<DriveSweepPreviewEntry>(items)
                };

                return SaveDocumentLocked(trimmedRoot, doc);
            }
        }

        public static DriveSweepPreviewDocument TryLoadPreview(string libraryRoot)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return null;
            }

            lock (SyncRoot)
            {
                string previewPath = GetPreviewPath(libraryRoot.Trim());
                if (!File.Exists(previewPath))
                {
                    return null;
                }

                if (!JsonFileHelper.TryReadJson(previewPath, out DriveSweepPreviewDocument doc) ||
                    doc == null ||
                    doc.Version != DriveSweepPreviewDocument.CurrentVersion ||
                    doc.Items == null ||
                    doc.Items.Count == 0)
                {
                    return null;
                }

                return doc;
            }
        }

        public static bool ClearPreview(string libraryRoot)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return false;
            }

            lock (SyncRoot)
            {
                return ClearPreviewLocked(libraryRoot.Trim());
            }
        }

        public static bool DismissPreview(string libraryRoot)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return false;
            }

            string trimmedRoot = libraryRoot.Trim();
            lock (SyncRoot)
            {
                string previewPath = GetPreviewPath(trimmedRoot);
                if (!File.Exists(previewPath))
                {
                    return true;
                }

                if (!JsonFileHelper.TryReadJson(previewPath, out DriveSweepPreviewDocument doc) ||
                    doc == null ||
                    doc.Items == null ||
                    doc.Items.Count == 0)
                {
                    return ClearPreviewLocked(trimmedRoot);
                }

                doc.Dismissed = true;
                return SaveDocumentLocked(trimmedRoot, doc);
            }
        }

        public static List<DriveSweepSubjectGroup> SummarizeBySubject(DriveSweepPreviewDocument doc)
        {
            var groups = new List<DriveSweepSubjectGroup>();
            if (doc == null || doc.Items == null || doc.Items.Count == 0)
            {
                return groups;
            }

            var map = new Dictionary<string, DriveSweepSubjectGroup>(StringComparer.Ordinal);
            for (int i = 0; i < doc.Items.Count; i++)
            {
                DriveSweepPreviewEntry item = doc.Items[i];
                if (item == null)
                {
                    continue;
                }

                string subject = string.IsNullOrWhiteSpace(item.Subject)
                    ? ClassifierEngine.UnclassifiedSubject
                    : item.Subject.Trim();
                if (!map.TryGetValue(subject, out DriveSweepSubjectGroup group))
                {
                    group = new DriveSweepSubjectGroup
                    {
                        Subject = subject,
                        FileCount = 0,
                        TotalBytes = 0
                    };
                    map[subject] = group;
                }

                group.FileCount++;
                group.TotalBytes += Math.Max(0L, item.SizeBytes);
            }

            for (int i = 0; i < PreferredSubjectOrder.Length; i++)
            {
                if (map.TryGetValue(PreferredSubjectOrder[i], out DriveSweepSubjectGroup known))
                {
                    groups.Add(known);
                    map.Remove(PreferredSubjectOrder[i]);
                }
            }

            var extras = new List<DriveSweepSubjectGroup>(map.Values);
            extras.Sort((a, b) => string.Compare(a.Subject, b.Subject, StringComparison.Ordinal));
            groups.AddRange(extras);
            return groups;
        }

        public static DriveSweepConfirmResult ExecuteConfirmedPreview(
            string libraryRoot,
            AppConfig appConfig,
            RulesConfig rulesConfig,
            DateTime now,
            Action<string> log = null)
        {
            var result = new DriveSweepConfirmResult();
            if (string.IsNullOrWhiteSpace(libraryRoot) || appConfig == null)
            {
                result.SummaryMessage = "课件库配置无效，无法执行确认搬运。";
                return result;
            }

            string trimmedRoot = libraryRoot.Trim();
            DriveSweepPreviewDocument doc = TryLoadPreview(trimmedRoot);
            if (doc == null || doc.Items == null || doc.Items.Count == 0)
            {
                appConfig.DriveSweepConfirmed = true;
                SaveConfirmedConfig(trimmedRoot, appConfig);
                ClearPreview(trimmedRoot);
                result.Completed = true;
                result.SummaryMessage = "待确认列表为空，已开启后续全盘自动扫描。";
                return result;
            }

            var classifier = new ClassifierEngine(rulesConfig ?? ConfigManager.CreateDefaultRulesConfig(), null);
            result.TotalCount = doc.Items.Count;

            for (int i = 0; i < doc.Items.Count; i++)
            {
                DriveSweepPreviewEntry entry = doc.Items[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.SourcePath))
                {
                    result.SkippedMissingCount++;
                    continue;
                }

                string srcPath = entry.SourcePath.Trim();
                FileInfo srcInfo;
                try
                {
                    srcInfo = new FileInfo(srcPath);
                    if (!srcInfo.Exists)
                    {
                        result.SkippedMissingCount++;
                        log?.Invoke("预览确认跳过（文件已不存在）: " + srcPath);
                        continue;
                    }

                    if (srcInfo.Length != entry.SizeBytes)
                    {
                        result.SkippedChangedCount++;
                        log?.Invoke(string.Format(
                            "预览确认跳过（文件大小已变更: {0} -> {1}）: {2}",
                            entry.SizeBytes,
                            srcInfo.Length,
                            srcPath));
                        continue;
                    }
                }
                catch (Exception ex)
                {
                    result.FailedCount++;
                    log?.Invoke("预览确认读取源文件失败: " + srcPath + " -> " + ex.Message);
                    continue;
                }

                if (FileFingerprintHelper.FindDuplicateInLibrary(trimmedRoot, srcPath, out string duplicateDest))
                {
                    try
                    {
                        FileSafetyHelper.DeleteFileClearingReadOnly(srcPath);
                        result.DeduplicatedCount++;
                        log?.Invoke("预览确认发现指纹重复，已删除重复源文件: " + srcPath + " (库中已有: " + duplicateDest + ")");
                    }
                    catch (Exception ex)
                    {
                        result.FailedCount++;
                        log?.Invoke("预览确认删除重复源文件失败: " + srcPath + " -> " + ex.Message);
                    }

                    continue;
                }

                DateTime effectiveTime = ClassifierEngine.ResolveEffectiveFileTime(srcInfo.CreationTime, srcInfo.LastWriteTime, now);
                DateTime destDate = effectiveTime >= new DateTime(2000, 1, 1, 0, 0, 0) ? effectiveTime : now;
                string fileName = Path.GetFileName(srcPath);
                string subject = string.IsNullOrWhiteSpace(entry.Subject)
                    ? classifier.ClassifyWithContentFallback(srcPath)
                    : entry.Subject.Trim();

                string plannedDestPath = classifier.BuildDestinationPath(trimmedRoot, subject, fileName, destDate);
                string destDir = Path.GetDirectoryName(plannedDestPath);
                string plannedFileName = Path.GetFileName(plannedDestPath);
                if (string.IsNullOrEmpty(destDir) || string.IsNullOrEmpty(plannedFileName))
                {
                    result.FailedCount++;
                    log?.Invoke("预览确认无法构建目标路径: " + srcPath);
                    continue;
                }

                try
                {
                    if (!Directory.Exists(destDir))
                    {
                        Directory.CreateDirectory(destDir);
                    }
                }
                catch (Exception ex)
                {
                    result.FailedCount++;
                    log?.Invoke("预览确认创建目标目录失败: " + destDir + " -> " + ex.Message);
                    continue;
                }

                string uniqueDestPath = FileSafetyHelper.ResolveUniqueDestination(destDir, plannedFileName, srcInfo.Length, srcPath);
                if (uniqueDestPath == null)
                {
                    try
                    {
                        FileSafetyHelper.DeleteFileClearingReadOnly(srcPath);
                        result.DeduplicatedCount++;
                        log?.Invoke("预览确认同路径指纹重复，已删除重复源文件: " + srcPath);
                    }
                    catch (Exception ex)
                    {
                        result.FailedCount++;
                        log?.Invoke("预览确认删除重复文件失败: " + srcPath + " -> " + ex.Message);
                    }

                    continue;
                }

                if (!FileSafetyHelper.SafeMove(srcPath, uniqueDestPath))
                {
                    result.FailedCount++;
                    log?.Invoke("预览确认移动失败: " + srcPath + " -> " + uniqueDestPath);
                    continue;
                }

                long finalSize = srcInfo.Length;
                try
                {
                    var destInfo = new FileInfo(uniqueDestPath);
                    if (destInfo.Exists)
                    {
                        finalSize = destInfo.Length;
                    }
                }
                catch
                {
                }

                LibraryIndexManager.UpsertFile(
                    trimmedRoot,
                    uniqueDestPath,
                    subject,
                    finalSize,
                    destDate,
                    now,
                    classifier.IsAnswerFile(plannedFileName));

                OperationLogManager.AppendMoveRecord(
                    trimmedRoot,
                    srcPath,
                    uniqueDestPath,
                    now,
                    finalSize,
                    subject);

                result.MovedCount++;
                result.MovedDestPaths.Add(uniqueDestPath);
                log?.Invoke("预览确认归档成功: " + srcPath + " -> " + uniqueDestPath);
            }

            appConfig.DriveSweepConfirmed = true;
            SaveConfirmedConfig(trimmedRoot, appConfig);
            ClearPreview(trimmedRoot);

            result.Completed = true;
            result.SummaryMessage = string.Format(
                "已归档 {0} 份课件（重复清理 {1}，失效/变更跳过 {2}，失败 {3}）。",
                result.MovedCount,
                result.DeduplicatedCount,
                result.SkippedMissingCount + result.SkippedChangedCount,
                result.FailedCount);
            return result;
        }

        private static void SaveConfirmedConfig(string libraryRoot, AppConfig appConfig)
        {
            try
            {
                string cfgDir = Path.Combine(libraryRoot, "_Config");
                ConfigManager.SaveAppConfig(cfgDir, appConfig);
            }
            catch
            {
            }
        }

        private static bool SaveDocumentLocked(string libraryRoot, DriveSweepPreviewDocument doc)
        {
            try
            {
                string previewPath = GetPreviewPath(libraryRoot);
                string dir = Path.GetDirectoryName(previewPath);
                if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                return JsonFileHelper.TrySaveJsonAtomic(previewPath, doc);
            }
            catch
            {
                return false;
            }
        }

        private static bool ClearPreviewLocked(string libraryRoot)
        {
            try
            {
                string previewPath = GetPreviewPath(libraryRoot);
                JsonFileHelper.TryDeleteQuietly(previewPath);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
