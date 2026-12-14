using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core
{
    /// <summary>
    /// 管理 {configDir}/ai-answer-cache.json 的单文件 AI 解答缓存（双池上限：核心动作 250 条 + freeask 150 条，读写异常静默降级）。
    /// </summary>
    public static class AiAnswerCacheManager
    {
        public const string CacheFileName = "ai-answer-cache.json";
        // 兼容旧引用保留；实际裁剪走双池上限（CoreMaxEntries / FreeMaxEntries）
        public const int MaxEntries = 300;
        public const int CoreMaxEntries = 250;
        public const int FreeMaxEntries = 150;
        private const string FreeAskAction = "freeask";
        private static readonly object SyncRoot = new object();

        private sealed class EvictionCandidate
        {
            public int Index { get; set; }
            public DateTime ParsedCreatedAt { get; set; }
            public string RawCreatedAt { get; set; }
        }

        public static string GetCachePath(string configDir)
        {
            if (string.IsNullOrWhiteSpace(configDir))
            {
                return string.Empty;
            }

            return Path.Combine(configDir.Trim(), CacheFileName);
        }

        public static AiAnswerRecord TryGet(
            string configDir,
            string fingerprint,
            int pageNumber,
            string action,
            string variant)
        {
            return TryGet(configDir, fingerprint, pageNumber, action, variant, null);
        }

        public static AiAnswerRecord TryGet(
            string configDir,
            string fingerprint,
            int pageNumber,
            string action,
            string variant,
            string providerTag)
        {
            if (string.IsNullOrWhiteSpace(configDir) ||
                string.IsNullOrWhiteSpace(fingerprint) ||
                string.IsNullOrWhiteSpace(action))
            {
                return null;
            }

            string normalizedVariant = variant ?? string.Empty;
            try
            {
                string cachePath = GetCachePath(configDir);
                if (string.IsNullOrEmpty(cachePath))
                {
                    return null;
                }

                lock (SyncRoot)
                {
                    List<AiAnswerRecord> records = LoadValidRecordsLocked(cachePath);
                    for (int i = records.Count - 1; i >= 0; i--)
                    {
                        AiAnswerRecord item = records[i];
                        if (IsKeyMatch(item, fingerprint, pageNumber, action, normalizedVariant)
                            && IsProviderTagMatch(item, providerTag))
                        {
                            return CloneRecord(item);
                        }
                    }

                    return null;
                }
            }
            catch
            {
                return null;
            }
        }

        public static void Put(string configDir, AiAnswerRecord record)
        {
            if (string.IsNullOrWhiteSpace(configDir) ||
                record == null ||
                string.IsNullOrWhiteSpace(record.FileFingerprint) ||
                string.IsNullOrWhiteSpace(record.Action))
            {
                return;
            }

            try
            {
                string cachePath = GetCachePath(configDir);
                if (string.IsNullOrEmpty(cachePath))
                {
                    return;
                }

                AiAnswerRecord nextRecord = CloneRecord(record);
                lock (SyncRoot)
                {
                    List<AiAnswerRecord> records = LoadValidRecordsLocked(cachePath);
                    records.RemoveAll(existing => IsKeyMatch(
                        existing,
                        nextRecord.FileFingerprint,
                        nextRecord.PageNumber,
                        nextRecord.Action,
                        nextRecord.Variant)
                        && IsProviderTagMatch(existing, NormalizeTag(nextRecord.ProviderTag)));
                    records.Add(nextRecord);

                    records = TrimPoolsOldest(records, CoreMaxEntries, FreeMaxEntries);

                    JsonFileHelper.TrySaveJsonAtomic(cachePath, records);
                }
            }
            catch
            {
                // 缓存写入失败静默忽略，不拖垮主功能
            }
        }

        public static bool HasAnyForFile(string configDir, string fingerprint)
        {
            if (string.IsNullOrWhiteSpace(configDir) || string.IsNullOrWhiteSpace(fingerprint))
            {
                return false;
            }

            try
            {
                string cachePath = GetCachePath(configDir);
                if (string.IsNullOrEmpty(cachePath))
                {
                    return false;
                }

                lock (SyncRoot)
                {
                    List<AiAnswerRecord> records = LoadValidRecordsLocked(cachePath);
                    for (int i = 0; i < records.Count; i++)
                    {
                        if (string.Equals(records[i].FileFingerprint, fingerprint, StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }

                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        private static List<AiAnswerRecord> LoadValidRecordsLocked(string cachePath)
        {
            var result = new List<AiAnswerRecord>();
            if (!File.Exists(cachePath))
            {
                return result;
            }

            if (!JsonFileHelper.TryReadJson(cachePath, out List<AiAnswerRecord> loaded) || loaded == null)
            {
                return result;
            }

            for (int i = 0; i < loaded.Count; i++)
            {
                AiAnswerRecord item = loaded[i];
                if (item == null ||
                    string.IsNullOrWhiteSpace(item.FileFingerprint) ||
                    string.IsNullOrWhiteSpace(item.Action))
                {
                    continue;
                }

                result.Add(CloneRecord(item));
            }

            return result;
        }

        private static bool IsKeyMatch(
            AiAnswerRecord item,
            string fingerprint,
            int pageNumber,
            string action,
            string normalizedVariant)
        {
            return item != null
                && item.PageNumber == pageNumber
                && string.Equals(item.FileFingerprint, fingerprint, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.Action, action, StringComparison.Ordinal)
                && string.Equals(item.Variant ?? string.Empty, normalizedVariant, StringComparison.Ordinal);
        }

        // providerTag 为 null 表示不按来源过滤（历史浏览用）；非空时要求记录来源一致，
        // 旧记录没有标签的一律视为内置中转（relay），避免换了自定义模型还命中旧答案。
        private static bool IsProviderTagMatch(AiAnswerRecord item, string providerTag)
        {
            if (providerTag == null)
            {
                return true;
            }

            return string.Equals(NormalizeTag(item.ProviderTag), NormalizeTag(providerTag), StringComparison.Ordinal);
        }

        private static string NormalizeTag(string tag)
        {
            return string.IsNullOrWhiteSpace(tag) ? "relay" : tag.Trim();
        }

        private static AiAnswerRecord CloneRecord(AiAnswerRecord source)
        {
            return new AiAnswerRecord
            {
                FileFingerprint = source.FileFingerprint,
                PageNumber = source.PageNumber,
                Action = source.Action,
                Variant = source.Variant ?? string.Empty,
                ResponseJson = source.ResponseJson ?? string.Empty,
                CreatedAt = source.CreatedAt ?? string.Empty,
                ModelUsed = source.ModelUsed,
                ProviderTag = source.ProviderTag
            };
        }

        // 按 Action 分池（核心池 / freeask 池）各自裁剪，裁剪后按原相对顺序合并返回，两池互不影响。
        private static List<AiAnswerRecord> TrimPoolsOldest(
            List<AiAnswerRecord> records,
            int coreMaxEntries,
            int freeMaxEntries)
        {
            var corePool = new List<AiAnswerRecord>();
            var freePool = new List<AiAnswerRecord>();
            foreach (AiAnswerRecord record in records)
            {
                if (IsFreeAskRecord(record))
                {
                    freePool.Add(record);
                }
                else
                {
                    corePool.Add(record);
                }
            }

            if (corePool.Count > coreMaxEntries)
            {
                corePool = TrimOldest(corePool, coreMaxEntries);
            }

            if (freePool.Count > freeMaxEntries)
            {
                freePool = TrimOldest(freePool, freeMaxEntries);
            }

            var kept = new HashSet<AiAnswerRecord>(corePool);
            kept.UnionWith(freePool);

            var result = new List<AiAnswerRecord>(records.Count);
            foreach (AiAnswerRecord record in records)
            {
                if (kept.Contains(record))
                {
                    result.Add(record);
                }
            }

            return result;
        }

        private static bool IsFreeAskRecord(AiAnswerRecord record)
        {
            return record != null
                && string.Equals(record.Action, FreeAskAction, StringComparison.OrdinalIgnoreCase);
        }

        private static List<AiAnswerRecord> TrimOldest(List<AiAnswerRecord> records, int maxEntries)
        {
            int excess = records.Count - maxEntries;
            if (excess <= 0)
            {
                return records;
            }

            var candidates = new List<EvictionCandidate>(records.Count);
            for (int i = 0; i < records.Count; i++)
            {
                string rawCreatedAt = records[i].CreatedAt ?? string.Empty;
                DateTime parsedCreatedAt;
                if (!TryParseCreatedAt(rawCreatedAt, out parsedCreatedAt))
                {
                    parsedCreatedAt = DateTime.MinValue;
                }

                candidates.Add(new EvictionCandidate
                {
                    Index = i,
                    ParsedCreatedAt = parsedCreatedAt,
                    RawCreatedAt = rawCreatedAt
                });
            }

            candidates.Sort(CompareEvictionCandidate);

            var removed = new bool[records.Count];
            for (int i = 0; i < excess; i++)
            {
                removed[candidates[i].Index] = true;
            }

            var kept = new List<AiAnswerRecord>(maxEntries);
            for (int i = 0; i < records.Count; i++)
            {
                if (!removed[i])
                {
                    kept.Add(records[i]);
                }
            }

            return kept;
        }

        private static int CompareEvictionCandidate(EvictionCandidate a, EvictionCandidate b)
        {
            int dateCmp = a.ParsedCreatedAt.CompareTo(b.ParsedCreatedAt);
            if (dateCmp != 0)
            {
                return dateCmp;
            }

            int rawCmp = string.Compare(a.RawCreatedAt, b.RawCreatedAt, StringComparison.Ordinal);
            if (rawCmp != 0)
            {
                return rawCmp;
            }

            return a.Index.CompareTo(b.Index);
        }

        private static bool TryParseCreatedAt(string raw, out DateTime parsed)
        {
            parsed = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            string trimmed = raw.Trim();
            if (DateTime.TryParseExact(
                trimmed,
                "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out parsed))
            {
                return true;
            }

            return DateTime.TryParse(
                trimmed,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces,
                out parsed);
        }
    }
}
