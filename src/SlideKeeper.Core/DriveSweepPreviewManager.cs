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
                    Items = new List<DriveSweepPreviewEntry>(items),
                    BatchId = Guid.NewGuid().ToString("N")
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
                return TryLoadPreviewLocked(libraryRoot.Trim());
            }
        }

        private static DriveSweepPreviewDocument TryLoadPreviewLocked(string trimmedRoot)
        {
            string previewPath = GetPreviewPath(trimmedRoot);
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
            return DismissPreview(libraryRoot, null);
        }

        // 忽略只作用于用户实际看到的那一批：磁盘上已是新批次时不碰它，返回 false 表示未忽略当前预览。
        public static bool DismissPreview(string libraryRoot, DriveSweepPreviewDocument displayedDoc)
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

                if (displayedDoc != null && !IsSameBatch(doc, displayedDoc))
                {
                    return false;
                }

                doc.Dismissed = true;
                return SaveDocumentLocked(trimmedRoot, doc);
            }
        }

        internal static bool IsSameBatch(DriveSweepPreviewDocument a, DriveSweepPreviewDocument b)
        {
            if (a == null || b == null)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(a.BatchId) && !string.IsNullOrWhiteSpace(b.BatchId))
            {
                return string.Equals(a.BatchId.Trim(), b.BatchId.Trim(), StringComparison.Ordinal);
            }

            // 旧版预览文件无 BatchId：按生成时间 + 条目序列（路径/大小/学科）严格比对兜底
            if (!string.Equals(a.GeneratedAt ?? string.Empty, b.GeneratedAt ?? string.Empty, StringComparison.Ordinal))
            {
                return false;
            }

            List<DriveSweepPreviewEntry> itemsA = a.Items ?? new List<DriveSweepPreviewEntry>();
            List<DriveSweepPreviewEntry> itemsB = b.Items ?? new List<DriveSweepPreviewEntry>();
            if (itemsA.Count != itemsB.Count)
            {
                return false;
            }

            for (int i = 0; i < itemsA.Count; i++)
            {
                DriveSweepPreviewEntry ea = itemsA[i];
                DriveSweepPreviewEntry eb = itemsB[i];
                if (ea == null || eb == null)
                {
                    if (ea != eb)
                    {
                        return false;
                    }

                    continue;
                }

                if (!string.Equals(ea.SourcePath ?? string.Empty, eb.SourcePath ?? string.Empty, StringComparison.OrdinalIgnoreCase)
                    || ea.SizeBytes != eb.SizeBytes
                    || !string.Equals(ea.Subject ?? string.Empty, eb.Subject ?? string.Empty, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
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
            return ExecuteConfirmedPreview(libraryRoot, appConfig, rulesConfig, now, null, log);
        }

        // 绑定用户实际确认的那一批：confirmedDoc 为展示给用户的快照时，只处理快照内的文件；
        // 磁盘上若已被扫描写入新批次，新批次原样保留待下次确认，绝不误搬、误清。
        // confirmedDoc 为 null（旧调用）时在同一临界区内认领当前批次：先清预览文件再执行，
        // 执行期间扫描写入的新批次同样保留。
        public static DriveSweepConfirmResult ExecuteConfirmedPreview(
            string libraryRoot,
            AppConfig appConfig,
            RulesConfig rulesConfig,
            DateTime now,
            DriveSweepPreviewDocument confirmedDoc,
            Action<string> log = null)
        {
            var result = new DriveSweepConfirmResult();
            if (string.IsNullOrWhiteSpace(libraryRoot) || appConfig == null)
            {
                result.SummaryMessage = "课件库配置无效，无法执行确认搬运。";
                return result;
            }

            string trimmedRoot = libraryRoot.Trim();
            DriveSweepPreviewDocument doc;
            lock (SyncRoot)
            {
                DriveSweepPreviewDocument current = TryLoadPreviewLocked(trimmedRoot);
                if (confirmedDoc != null)
                {
                    doc = confirmedDoc;
                    if (current != null && IsSameBatch(current, confirmedDoc))
                    {
                        ClearPreviewLocked(trimmedRoot);
                    }
                }
                else
                {
                    doc = current;
                    if (doc != null && doc.Items != null && doc.Items.Count > 0)
                    {
                        ClearPreviewLocked(trimmedRoot);
                    }
                }
            }

            if (doc == null || doc.Items == null || doc.Items.Count == 0)
            {
                if (confirmedDoc == null)
                {
                    ClearPreview(trimmedRoot);
                }

                result.Completed = true;
                result.SummaryMessage = "待确认列表为空，本次无需整理。";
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
                if (SkipProtectedChatSource(srcPath, appConfig, result, log))
                {
                    continue;
                }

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

                if (FileFingerprintHelper.FindDuplicateInLibrary(trimmedRoot, srcPath, out string duplicateDest, out SourceFileSnapshot dupSnapshot))
                {
                    if (SkipProtectedChatSource(srcPath, appConfig, result, log))
                    {
                        continue;
                    }

                    string dupSubject = string.IsNullOrWhiteSpace(entry.Subject)
                        ? DedupeRecycleManager.ExtractSubjectFromLibraryPath(trimmedRoot, duplicateDest)
                        : entry.Subject.Trim();
                    HandleDeduplicateToRecycle(
                        trimmedRoot,
                        srcPath,
                        duplicateDest,
                        dupSubject,
                        dupSnapshot,
                        now,
                        "预览确认发现指纹重复",
                        result,
                        log);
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

                string uniqueDestPath = FileSafetyHelper.ResolveUniqueDestination(
                    destDir,
                    plannedFileName,
                    srcInfo.Length,
                    srcPath,
                    out string matchedDupPath,
                    out SourceFileSnapshot samePathSnapshot);
                if (SkipProtectedChatSource(srcPath, appConfig, result, log))
                {
                    continue;
                }

                if (uniqueDestPath == null)
                {
                    HandleDeduplicateToRecycle(
                        trimmedRoot,
                        srcPath,
                        matchedDupPath ?? plannedDestPath,
                        subject,
                        samePathSnapshot,
                        now,
                        "预览确认同路径指纹重复",
                        result,
                        log);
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

            // 不在此清预览：认领时已清掉确认批次；执行期间扫描写入的新批次必须保留待确认。

            result.Completed = true;
            result.SummaryMessage = string.Format(
                "已归档 {0} 份课件（重复清理 {1}，失效/变更跳过 {2}，聊天原件保护跳过 {3}，失败 {4}）。",
                result.MovedCount,
                result.DeduplicatedCount,
                result.SkippedMissingCount + result.SkippedChangedCount,
                result.SkippedProtectedCount,
                result.FailedCount);
            return result;
        }

        private static bool SkipProtectedChatSource(string srcPath, AppConfig appConfig, DriveSweepConfirmResult result, Action<string> log)
        {
            if (!ChatSourceGuard.IsProtected(srcPath, appConfig))
            {
                return false;
            }

            result.SkippedProtectedCount++;
            log?.Invoke("预览确认跳过（QQ/微信原件保护）: " + srcPath);
            return true;
        }

        private static void HandleDeduplicateToRecycle(
            string libraryRoot,
            string srcPath,
            string duplicateLibraryPath,
            string subject,
            SourceFileSnapshot snapshotAtHash,
            DateTime now,
            string successTag,
            DriveSweepConfirmResult result,
            Action<string> log)
        {
            DedupeRecycleManager.PurgeExpired(libraryRoot, now, DedupeRecycleManager.DefaultRetentionDays, log);
            DedupeRecycleResult recycleRes = DedupeRecycleManager.MoveDuplicateToRecycle(
                libraryRoot,
                srcPath,
                duplicateLibraryPath,
                subject,
                snapshotAtHash,
                now,
                log);

            if (recycleRes.Outcome == DedupeRecycleOutcome.Recycled)
            {
                result.DeduplicatedCount++;
                log?.Invoke(successTag + "，已将重复源文件移入回收区: " + srcPath + " -> " + recycleRes.RecyclePath + " (库中已有: " + duplicateLibraryPath + ")");
                return;
            }

            if (recycleRes.Outcome == DedupeRecycleOutcome.SourceMissing)
            {
                result.SkippedMissingCount++;
                log?.Invoke("预览确认判重前源文件已消失，跳过: " + srcPath);
                return;
            }

            if (recycleRes.Outcome == DedupeRecycleOutcome.SourceChanged)
            {
                result.SkippedChangedCount++;
                log?.Invoke("预览确认判重后源文件状态已变更，原件保留: " + srcPath + " (" + recycleRes.Message + ")");
                return;
            }

            result.FailedCount++;
            log?.Invoke("预览确认判重移入回收区失败，原件已保留: " + srcPath + " -> " + recycleRes.Message);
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
