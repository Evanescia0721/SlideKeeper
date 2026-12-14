using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core
{
    /// <summary>
    /// 管理 &lt;LibraryRoot&gt;/_Config/undo-exemptions.json 撤销豁免记录（上限 50 条，带时间戳/大小缓存），防止撤销后的文件被收集器立刻回吸。
    /// </summary>
    public static class UndoExemptionManager
    {
        public const string ExemptionFileName = "undo-exemptions.json";
        private const int MaxCachedRoots = 16;

        private sealed class CachedState
        {
            public bool FileExists { get; set; }
            public DateTime FileLastWriteTimeUtc { get; set; }
            public long FileLength { get; set; }
            public List<UndoExemptionEntry> OrderedEntries { get; set; }
            public Dictionary<string, UndoExemptionEntry> EntriesByPath { get; set; }
        }

        private static readonly object SyncRoot = new object();
        private static readonly Dictionary<string, CachedState> CacheByFilePath =
            new Dictionary<string, CachedState>(StringComparer.OrdinalIgnoreCase);

        internal static int DiskReadCountForTest { get; private set; }

        public static string GetExemptionPath(string libraryRoot)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return string.Empty;
            }

            return Path.Combine(libraryRoot.Trim(), "_Config", ExemptionFileName);
        }

        internal static void ResetCacheForTest()
        {
            lock (SyncRoot)
            {
                CacheByFilePath.Clear();
                DiskReadCountForTest = 0;
            }
        }

        public static List<UndoExemptionEntry> LoadEntries(string libraryRoot)
        {
            string exemptionPath = GetExemptionPath(libraryRoot);
            if (string.IsNullOrEmpty(exemptionPath))
            {
                return new List<UndoExemptionEntry>();
            }

            try
            {
                lock (SyncRoot)
                {
                    CachedState state = GetOrLoadStateLocked(exemptionPath);
                    return CloneEntries(state.OrderedEntries);
                }
            }
            catch
            {
                return new List<UndoExemptionEntry>();
            }
        }

        public static bool AddExemption(string libraryRoot, string sourcePath, long sizeBytes, DateTime lastWriteTimeUtc)
        {
            string exemptionPath = GetExemptionPath(libraryRoot);
            string normalizedSource = NormalizePath(sourcePath);
            if (string.IsNullOrEmpty(exemptionPath) || string.IsNullOrEmpty(normalizedSource))
            {
                return false;
            }

            try
            {
                lock (SyncRoot)
                {
                    CachedState state = GetOrLoadStateLocked(exemptionPath);
                    var nextEntries = CloneEntries(state.OrderedEntries);
                    nextEntries.RemoveAll(e =>
                        e != null && string.Equals(NormalizePath(e.SourcePath), normalizedSource, StringComparison.OrdinalIgnoreCase));

                    nextEntries.Add(new UndoExemptionEntry
                    {
                        SourcePath = normalizedSource,
                        Size = sizeBytes < 0 ? 0 : sizeBytes,
                        LastWriteTimeUtc = FormatUtcTimestamp(lastWriteTimeUtc)
                    });

                    int excess = nextEntries.Count - UndoExemptionDocument.MaxEntries;
                    if (excess > 0)
                    {
                        nextEntries.RemoveRange(0, excess);
                    }

                    return SaveAndCacheLocked(exemptionPath, nextEntries);
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 判断候选文件是否命中撤销豁免：路径、大小与 LastWriteTimeUtc 完全一致时返回 true（保持豁免）；
        /// 若文件已改动（大小或修改时间变化）则顺手清除该条豁免并返回 false，允许正常收集。
        /// </summary>
        public static bool ShouldExemptAndPruneIfChanged(
            string libraryRoot,
            string sourcePath,
            long currentSizeBytes,
            DateTime currentLastWriteTimeUtc)
        {
            string exemptionPath = GetExemptionPath(libraryRoot);
            string normalizedSource = NormalizePath(sourcePath);
            if (string.IsNullOrEmpty(exemptionPath) || string.IsNullOrEmpty(normalizedSource))
            {
                return false;
            }

            try
            {
                lock (SyncRoot)
                {
                    CachedState state = GetOrLoadStateLocked(exemptionPath);
                    if (state.EntriesByPath.Count == 0)
                    {
                        return false;
                    }

                    UndoExemptionEntry entry;
                    if (!state.EntriesByPath.TryGetValue(normalizedSource, out entry) || entry == null)
                    {
                        return false;
                    }

                    DateTime entryUtc;
                    DateTime currentUtc = ToUtc(currentLastWriteTimeUtc);
                    if (entry.Size == currentSizeBytes
                        && TryParseUtcTimestamp(entry.LastWriteTimeUtc, out entryUtc)
                        && entryUtc.Ticks == currentUtc.Ticks)
                    {
                        return true;
                    }

                    var nextEntries = CloneEntries(state.OrderedEntries);
                    nextEntries.RemoveAll(e =>
                        e != null && string.Equals(NormalizePath(e.SourcePath), normalizedSource, StringComparison.OrdinalIgnoreCase));
                    SaveAndCacheLocked(exemptionPath, nextEntries);
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        private static CachedState GetOrLoadStateLocked(string exemptionPath)
        {
            string cacheKey = NormalizePath(exemptionPath);
            bool exists = false;
            DateTime fileMtimeUtc = DateTime.MinValue;
            long fileLength = -1L;

            try
            {
                var fi = new FileInfo(exemptionPath);
                exists = fi.Exists;
                if (exists)
                {
                    fileMtimeUtc = fi.LastWriteTimeUtc;
                    fileLength = fi.Length;
                }
            }
            catch
            {
                exists = false;
                fileMtimeUtc = DateTime.MinValue;
                fileLength = -1L;
            }

            CachedState cached;
            if (CacheByFilePath.TryGetValue(cacheKey, out cached)
                && cached.FileExists == exists
                && cached.FileLastWriteTimeUtc == fileMtimeUtc
                && cached.FileLength == fileLength)
            {
                return cached;
            }

            var loadedEntries = new List<UndoExemptionEntry>();
            if (exists)
            {
                DiskReadCountForTest++;
                UndoExemptionDocument doc;
                if (JsonFileHelper.TryReadJson(exemptionPath, out doc)
                    && doc != null
                    && doc.Version == UndoExemptionDocument.CurrentVersion
                    && doc.Entries != null)
                {
                    for (int i = 0; i < doc.Entries.Count; i++)
                    {
                        UndoExemptionEntry raw = doc.Entries[i];
                        if (raw == null)
                        {
                            continue;
                        }

                        string normPath = NormalizePath(raw.SourcePath);
                        if (string.IsNullOrEmpty(normPath))
                        {
                            continue;
                        }

                        loadedEntries.Add(new UndoExemptionEntry
                        {
                            SourcePath = normPath,
                            Size = raw.Size < 0 ? 0 : raw.Size,
                            LastWriteTimeUtc = raw.LastWriteTimeUtc ?? string.Empty
                        });
                    }
                }
            }

            CachedState nextState = BuildCachedState(exists, fileMtimeUtc, fileLength, loadedEntries);
            StoreCacheEntryLocked(cacheKey, nextState);
            return nextState;
        }

        private static bool SaveAndCacheLocked(string exemptionPath, List<UndoExemptionEntry> entries)
        {
            string cacheKey = NormalizePath(exemptionPath);
            var doc = new UndoExemptionDocument
            {
                Version = UndoExemptionDocument.CurrentVersion,
                Entries = entries ?? new List<UndoExemptionEntry>()
            };

            bool saved = false;
            try
            {
                string dir = Path.GetDirectoryName(exemptionPath);
                if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                saved = JsonFileHelper.TrySaveJsonAtomic(exemptionPath, doc);
            }
            catch
            {
                saved = false;
            }

            bool exists = false;
            DateTime fileMtimeUtc = DateTime.MinValue;
            long fileLength = -1L;
            try
            {
                var fi = new FileInfo(exemptionPath);
                exists = fi.Exists;
                if (exists)
                {
                    fileMtimeUtc = fi.LastWriteTimeUtc;
                    fileLength = fi.Length;
                }
            }
            catch
            {
            }

            StoreCacheEntryLocked(cacheKey, BuildCachedState(exists, fileMtimeUtc, fileLength, doc.Entries));
            return saved;
        }

        private static CachedState BuildCachedState(
            bool exists,
            DateTime fileMtimeUtc,
            long fileLength,
            List<UndoExemptionEntry> entries)
        {
            var ordered = new List<UndoExemptionEntry>();
            var map = new Dictionary<string, UndoExemptionEntry>(StringComparer.OrdinalIgnoreCase);

            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    UndoExemptionEntry item = entries[i];
                    if (item == null || string.IsNullOrWhiteSpace(item.SourcePath))
                    {
                        continue;
                    }

                    string norm = NormalizePath(item.SourcePath);
                    if (string.IsNullOrEmpty(norm))
                    {
                        continue;
                    }

                    var copy = new UndoExemptionEntry
                    {
                        SourcePath = norm,
                        Size = item.Size < 0 ? 0 : item.Size,
                        LastWriteTimeUtc = item.LastWriteTimeUtc ?? string.Empty
                    };

                    if (map.ContainsKey(norm))
                    {
                        ordered.RemoveAll(e => string.Equals(e.SourcePath, norm, StringComparison.OrdinalIgnoreCase));
                    }

                    map[norm] = copy;
                    ordered.Add(copy);
                }
            }

            return new CachedState
            {
                FileExists = exists,
                FileLastWriteTimeUtc = fileMtimeUtc,
                FileLength = fileLength,
                OrderedEntries = ordered,
                EntriesByPath = map
            };
        }

        private static void StoreCacheEntryLocked(string cacheKey, CachedState state)
        {
            if (CacheByFilePath.Count >= MaxCachedRoots && !CacheByFilePath.ContainsKey(cacheKey))
            {
                CacheByFilePath.Clear();
            }

            CacheByFilePath[cacheKey] = state;
        }

        private static List<UndoExemptionEntry> CloneEntries(IList<UndoExemptionEntry> source)
        {
            var result = new List<UndoExemptionEntry>(source != null ? source.Count : 0);
            if (source == null)
            {
                return result;
            }

            for (int i = 0; i < source.Count; i++)
            {
                UndoExemptionEntry entry = source[i];
                if (entry == null)
                {
                    continue;
                }

                result.Add(new UndoExemptionEntry
                {
                    SourcePath = entry.SourcePath,
                    Size = entry.Size,
                    LastWriteTimeUtc = entry.LastWriteTimeUtc
                });
            }

            return result;
        }

        private static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            string trimmed = path.Trim();
            try
            {
                return Path.GetFullPath(trimmed);
            }
            catch
            {
                return trimmed;
            }
        }

        private static DateTime ToUtc(DateTime dt)
        {
            if (dt == DateTime.MinValue)
            {
                return DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);
            }

            return dt.Kind == DateTimeKind.Utc
                ? dt
                : DateTime.SpecifyKind(dt, dt.Kind == DateTimeKind.Unspecified ? DateTimeKind.Local : dt.Kind).ToUniversalTime();
        }

        private static string FormatUtcTimestamp(DateTime dt)
        {
            return ToUtc(dt).ToString("o", CultureInfo.InvariantCulture);
        }

        private static bool TryParseUtcTimestamp(string raw, out DateTime parsedUtc)
        {
            parsedUtc = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            DateTime dt;
            if (!DateTime.TryParse(
                raw.Trim(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out dt))
            {
                return false;
            }

            parsedUtc = ToUtc(dt);
            return true;
        }
    }
}
