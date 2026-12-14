// 管理课件库内 _Config/library-index.json 的读取、磁盘增量核对、静默重建与单条增删改同步
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core
{
    public static class LibraryIndexManager
    {
        public const string ConfigFolderName = "_Config";
        public const string IndexFileName = "library-index.json";

        private sealed class SizeCacheEntry
        {
            public DateTime FileLastWriteTimeUtc { get; set; }
            public long FileLength { get; set; }
            public Dictionary<long, List<string>> PathsBySize { get; set; }
        }

        private const int MaxSizeCacheRoots = 8;
        private static readonly object SyncRoot = new object();
        private static readonly char[] PathSeparators = { '\\', '/' };
        private static readonly Dictionary<string, SizeCacheEntry> SizeCacheByIndexPath =
            new Dictionary<string, SizeCacheEntry>(StringComparer.OrdinalIgnoreCase);

        public static string GetIndexPath(string libraryRoot)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return string.Empty;
            }

            return Path.Combine(libraryRoot.Trim(), ConfigFolderName, IndexFileName);
        }

        public static bool IsWhitelistedSlideFile(string fileName, AppConfig config)
        {
            if (string.IsNullOrWhiteSpace(fileName) || config == null)
            {
                return false;
            }

            if (config.IgnorePrefixes != null)
            {
                for (int i = 0; i < config.IgnorePrefixes.Count; i++)
                {
                    string prefix = config.IgnorePrefixes[i];
                    if (!string.IsNullOrEmpty(prefix)
                        && fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
            }

            string ext = Path.GetExtension(fileName);
            if (string.IsNullOrEmpty(ext) || config.AllowedExtensions == null)
            {
                return false;
            }

            for (int i = 0; i < config.AllowedExtensions.Count; i++)
            {
                string allowed = config.AllowedExtensions[i];
                if (string.IsNullOrWhiteSpace(allowed))
                {
                    continue;
                }

                string normalized = allowed.Trim();
                if (!normalized.StartsWith(".", StringComparison.Ordinal))
                {
                    normalized = "." + normalized;
                }

                if (string.Equals(ext, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 从有效索引中按文件大小查找候选绝对路径；若索引缺失或损坏则返回 null 以触发磁盘降级扫描。
        /// </summary>
        public static List<string> FindCandidatePathsBySize(string libraryRoot, long sizeBytes)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) || sizeBytes < 0)
            {
                return null;
            }

            string trimmedRoot = libraryRoot.Trim();
            string indexPath = GetIndexPath(trimmedRoot);
            lock (SyncRoot)
            {
                Dictionary<long, List<string>> buckets = GetOrLoadSizeBucketsLocked(trimmedRoot, indexPath);
                if (buckets == null)
                {
                    return null;
                }

                List<string> matches;
                return buckets.TryGetValue(sizeBytes, out matches)
                    ? new List<string>(matches)
                    : new List<string>();
            }
        }

        private static Dictionary<long, List<string>> GetOrLoadSizeBucketsLocked(string trimmedRoot, string indexPath)
        {
            try
            {
                var fi = new FileInfo(indexPath);
                if (!fi.Exists)
                {
                    SizeCacheByIndexPath.Remove(indexPath);
                    return null;
                }

                SizeCacheEntry cached;
                if (SizeCacheByIndexPath.TryGetValue(indexPath, out cached)
                    && cached.FileLastWriteTimeUtc == fi.LastWriteTimeUtc
                    && cached.FileLength == fi.Length)
                {
                    return cached.PathsBySize;
                }

                LibraryIndexDocument doc = TryLoadValidDocumentLocked(trimmedRoot);
                if (doc == null || doc.Entries == null)
                {
                    SizeCacheByIndexPath.Remove(indexPath);
                    return null;
                }

                var buckets = new Dictionary<long, List<string>>();
                for (int i = 0; i < doc.Entries.Count; i++)
                {
                    LibraryIndexEntry entry = doc.Entries[i];
                    if (entry == null || entry.SizeBytes < 0 || string.IsNullOrWhiteSpace(entry.RelativePath))
                    {
                        continue;
                    }

                    string relPath = NormalizeRelativePath(entry.RelativePath);
                    if (string.IsNullOrEmpty(relPath))
                    {
                        continue;
                    }

                    string fullPath = ResolveFullPath(trimmedRoot, relPath);
                    if (string.IsNullOrEmpty(fullPath))
                    {
                        continue;
                    }

                    List<string> list;
                    if (!buckets.TryGetValue(entry.SizeBytes, out list))
                    {
                        list = new List<string>();
                        buckets[entry.SizeBytes] = list;
                    }

                    list.Add(fullPath);
                }

                if (SizeCacheByIndexPath.Count >= MaxSizeCacheRoots && !SizeCacheByIndexPath.ContainsKey(indexPath))
                {
                    SizeCacheByIndexPath.Clear();
                }

                SizeCacheByIndexPath[indexPath] = new SizeCacheEntry
                {
                    FileLastWriteTimeUtc = fi.LastWriteTimeUtc,
                    FileLength = fi.Length,
                    PathsBySize = buckets
                };
                return buckets;
            }
            catch
            {
                SizeCacheByIndexPath.Remove(indexPath);
                return null;
            }
        }

        public static List<SlideItem> TryLoadSlideItems(string libraryRoot, AppConfig appConfig)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return null;
            }

            string trimmedRoot = libraryRoot.Trim();
            LibraryIndexDocument doc;
            lock (SyncRoot)
            {
                doc = TryLoadValidDocumentLocked(trimmedRoot);
            }

            if (doc == null)
            {
                return null;
            }

            AppConfig effectiveConfig = appConfig ?? new AppConfig();
            var items = new List<SlideItem>(doc.Entries.Count);
            var seenRelPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < doc.Entries.Count; i++)
            {
                LibraryIndexEntry entry = doc.Entries[i];
                if (entry == null)
                {
                    return null;
                }

                string relPath = NormalizeRelativePath(entry.RelativePath);
                if (string.IsNullOrEmpty(relPath) || !seenRelPaths.Add(relPath))
                {
                    return null;
                }

                DateTime modifiedAt;
                if (!TryParseTimestamp(entry.FileModifiedAt, out modifiedAt) || entry.SizeBytes < 0)
                {
                    return null;
                }

                string fullPath = ResolveFullPath(trimmedRoot, relPath);
                if (string.IsNullOrEmpty(fullPath))
                {
                    return null;
                }

                string fileName = Path.GetFileName(fullPath);
                if (!IsWhitelistedSlideFile(fileName, effectiveConfig))
                {
                    continue;
                }

                DateTime archivedAt;
                if (!TryParseTimestamp(entry.ArchivedAt, out archivedAt))
                {
                    archivedAt = DateTime.MinValue;
                }

                string subject = string.IsNullOrWhiteSpace(entry.Subject)
                    ? ExtractSubjectFromRelativePath(relPath)
                    : entry.Subject.Trim();

                items.Add(new SlideItem
                {
                    FullPath = fullPath,
                    FileName = fileName,
                    Subject = subject,
                    SizeBytes = entry.SizeBytes,
                    FileTime = modifiedAt,
                    ArchivedAt = archivedAt,
                    IsAnswer = entry.IsAnswer
                });
            }

            items.Sort(CompareSlideItemsDesc);
            return items;
        }

        public static List<SlideItem> ReconcileAndSave(
            string libraryRoot,
            IList<SlideItem> diskItems,
            out bool indexUpdated)
        {
            indexUpdated = false;
            var resultItems = new List<SlideItem>();
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return resultItems;
            }

            string trimmedRoot = libraryRoot.Trim();
            IList<SlideItem> safeDiskItems = diskItems ?? new List<SlideItem>();

            lock (SyncRoot)
            {
                LibraryIndexDocument existingDoc = TryLoadValidDocumentLocked(trimmedRoot);
                var existingMap = BuildEntryMap(existingDoc);
                var nextEntries = new List<LibraryIndexEntry>(safeDiskItems.Count);
                var seenRelPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < safeDiskItems.Count; i++)
                {
                    SlideItem diskItem = safeDiskItems[i];
                    if (diskItem == null || string.IsNullOrWhiteSpace(diskItem.FullPath))
                    {
                        continue;
                    }

                    string relPath = BuildRelativePath(trimmedRoot, diskItem.FullPath);
                    if (string.IsNullOrEmpty(relPath) || !seenRelPaths.Add(relPath))
                    {
                        continue;
                    }

                    LibraryIndexEntry existingEntry;
                    existingMap.TryGetValue(relPath, out existingEntry);

                    DateTime archivedAt = ResolveArchivedAt(diskItem, existingEntry);
                    string subject = string.IsNullOrWhiteSpace(diskItem.Subject)
                        ? ExtractSubjectFromRelativePath(relPath)
                        : diskItem.Subject.Trim();
                    string month = ExtractMonthFromRelativePath(relPath, diskItem.FileTime);

                    var mergedItem = new SlideItem
                    {
                        FullPath = diskItem.FullPath,
                        FileName = string.IsNullOrWhiteSpace(diskItem.FileName)
                            ? Path.GetFileName(diskItem.FullPath)
                            : diskItem.FileName,
                        Subject = subject,
                        SizeBytes = diskItem.SizeBytes,
                        FileTime = diskItem.FileTime,
                        ArchivedAt = archivedAt,
                        IsAnswer = diskItem.IsAnswer
                    };
                    resultItems.Add(mergedItem);

                    nextEntries.Add(new LibraryIndexEntry
                    {
                        RelativePath = relPath,
                        Subject = subject,
                        Month = month,
                        SizeBytes = diskItem.SizeBytes,
                        FileModifiedAt = FormatTimestamp(diskItem.FileTime),
                        ArchivedAt = FormatTimestamp(archivedAt),
                        IsAnswer = diskItem.IsAnswer
                    });
                }

                resultItems.Sort(CompareSlideItemsDesc);

                if (CanPersistToLibrary(trimmedRoot))
                {
                    bool changed = existingDoc == null || !AreEntryListsEquivalent(existingDoc.Entries, nextEntries);
                    if (changed)
                    {
                        var nextDoc = new LibraryIndexDocument
                        {
                            Version = LibraryIndexDocument.CurrentVersion,
                            Entries = nextEntries
                        };
                        indexUpdated = SaveIndexDocumentLocked(trimmedRoot, nextDoc);
                    }
                }
            }

            return resultItems;
        }

        public static bool UpsertFile(
            string libraryRoot,
            string fullPath,
            string subject,
            long sizeBytes,
            DateTime fileModifiedAt,
            DateTime archivedAt,
            bool isAnswer)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) || string.IsNullOrWhiteSpace(fullPath))
            {
                return false;
            }

            string trimmedRoot = libraryRoot.Trim();
            string relPath = BuildRelativePath(trimmedRoot, fullPath);
            if (string.IsNullOrEmpty(relPath))
            {
                return false;
            }

            lock (SyncRoot)
            {
                if (!CanPersistToLibrary(trimmedRoot))
                {
                    return false;
                }

                LibraryIndexDocument doc = TryLoadValidDocumentLocked(trimmedRoot) ?? new LibraryIndexDocument();
                var map = BuildEntryMap(doc);

                DateTime effectiveArchivedAt = archivedAt > DateTime.MinValue ? archivedAt : DateTime.Now;
                string normalizedSubject = string.IsNullOrWhiteSpace(subject)
                    ? ExtractSubjectFromRelativePath(relPath)
                    : subject.Trim();
                string month = ExtractMonthFromRelativePath(relPath, fileModifiedAt);

                var nextEntry = new LibraryIndexEntry
                {
                    RelativePath = relPath,
                    Subject = normalizedSubject,
                    Month = month,
                    SizeBytes = Math.Max(0L, sizeBytes),
                    FileModifiedAt = FormatTimestamp(fileModifiedAt),
                    ArchivedAt = FormatTimestamp(effectiveArchivedAt),
                    IsAnswer = isAnswer
                };

                map[relPath] = nextEntry;
                doc.Version = LibraryIndexDocument.CurrentVersion;
                doc.Entries = new List<LibraryIndexEntry>(map.Values);
                return SaveIndexDocumentLocked(trimmedRoot, doc);
            }
        }

        public static bool MoveOrMergeFile(
            string libraryRoot,
            string oldFullPath,
            string newFullPath,
            string newSubject,
            long sizeBytes,
            DateTime fileModifiedAt,
            bool isAnswer,
            bool mergedIntoExisting)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) || string.IsNullOrWhiteSpace(oldFullPath))
            {
                return false;
            }

            string trimmedRoot = libraryRoot.Trim();
            string oldRelPath = BuildRelativePath(trimmedRoot, oldFullPath);
            string newRelPath = BuildRelativePath(trimmedRoot, newFullPath);
            if (string.IsNullOrEmpty(oldRelPath))
            {
                return false;
            }

            lock (SyncRoot)
            {
                if (!CanPersistToLibrary(trimmedRoot))
                {
                    return false;
                }

                LibraryIndexDocument doc = TryLoadValidDocumentLocked(trimmedRoot);
                if (doc == null)
                {
                    return false;
                }

                var map = BuildEntryMap(doc);
                LibraryIndexEntry oldEntry;
                map.TryGetValue(oldRelPath, out oldEntry);
                map.Remove(oldRelPath);

                if (!string.IsNullOrEmpty(newRelPath))
                {
                    if (!mergedIntoExisting || !map.ContainsKey(newRelPath))
                    {
                        DateTime preservedArchivedAt = fileModifiedAt;
                        DateTime parsedOldArchived;
                        if (oldEntry != null && TryParseTimestamp(oldEntry.ArchivedAt, out parsedOldArchived) && parsedOldArchived > DateTime.MinValue)
                        {
                            preservedArchivedAt = parsedOldArchived;
                        }

                        string normalizedSubject = string.IsNullOrWhiteSpace(newSubject)
                            ? ExtractSubjectFromRelativePath(newRelPath)
                            : newSubject.Trim();
                        string month = ExtractMonthFromRelativePath(newRelPath, fileModifiedAt);

                        map[newRelPath] = new LibraryIndexEntry
                        {
                            RelativePath = newRelPath,
                            Subject = normalizedSubject,
                            Month = month,
                            SizeBytes = Math.Max(0L, sizeBytes),
                            FileModifiedAt = FormatTimestamp(fileModifiedAt),
                            ArchivedAt = FormatTimestamp(preservedArchivedAt),
                            IsAnswer = isAnswer
                        };
                    }
                }

                doc.Version = LibraryIndexDocument.CurrentVersion;
                doc.Entries = new List<LibraryIndexEntry>(map.Values);
                return SaveIndexDocumentLocked(trimmedRoot, doc);
            }
        }

        public static bool RemoveFile(string libraryRoot, string fullPath)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) || string.IsNullOrWhiteSpace(fullPath))
            {
                return false;
            }

            string trimmedRoot = libraryRoot.Trim();
            string relPath = BuildRelativePath(trimmedRoot, fullPath);
            if (string.IsNullOrEmpty(relPath))
            {
                return false;
            }

            lock (SyncRoot)
            {
                LibraryIndexDocument doc = TryLoadValidDocumentLocked(trimmedRoot);
                if (doc == null)
                {
                    return false;
                }

                int removed = doc.Entries.RemoveAll(e =>
                    e != null && string.Equals(NormalizeRelativePath(e.RelativePath), relPath, StringComparison.OrdinalIgnoreCase));
                if (removed <= 0)
                {
                    return false;
                }

                doc.Version = LibraryIndexDocument.CurrentVersion;
                return SaveIndexDocumentLocked(trimmedRoot, doc);
            }
        }

        private static bool SaveIndexDocumentLocked(string trimmedRoot, LibraryIndexDocument doc)
        {
            string indexPath = GetIndexPath(trimmedRoot);
            SizeCacheByIndexPath.Remove(indexPath);
            return JsonFileHelper.TrySaveJsonAtomic(indexPath, doc);
        }

        public static int CompareSlideItemsDesc(SlideItem a, SlideItem b)
        {
            if (ReferenceEquals(a, b))
            {
                return 0;
            }

            if (a == null)
            {
                return 1;
            }

            if (b == null)
            {
                return -1;
            }

            int timeCmp = b.FileTime.CompareTo(a.FileTime);
            if (timeCmp != 0)
            {
                return timeCmp;
            }

            int nameCmp = string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase);
            if (nameCmp != 0)
            {
                return nameCmp;
            }

            return string.Compare(a.FullPath, b.FullPath, StringComparison.OrdinalIgnoreCase);
        }

        internal static string BuildRelativePath(string libraryRoot, string fullPath)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) || string.IsNullOrWhiteSpace(fullPath))
            {
                return string.Empty;
            }

            try
            {
                string rootFull = Path.GetFullPath(libraryRoot.Trim()).TrimEnd(PathSeparators);
                string fileFull = Path.GetFullPath(fullPath.Trim());
                string rootPrefix = rootFull + Path.DirectorySeparatorChar;
                string altPrefix = rootFull + Path.AltDirectorySeparatorChar;

                string rawRel;
                if (fileFull.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    rawRel = fileFull.Substring(rootPrefix.Length);
                }
                else if (fileFull.StartsWith(altPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    rawRel = fileFull.Substring(altPrefix.Length);
                }
                else
                {
                    return string.Empty;
                }

                return NormalizeRelativePath(rawRel);
            }
            catch
            {
                return string.Empty;
            }
        }

        internal static string NormalizeRelativePath(string rawRelativePath)
        {
            if (string.IsNullOrWhiteSpace(rawRelativePath))
            {
                return string.Empty;
            }

            string normalized = rawRelativePath.Trim().Replace('\\', '/').TrimStart('/');
            if (normalized.Length == 0 || Path.IsPathRooted(normalized))
            {
                return string.Empty;
            }

            string[] parts = normalized.Split('/');
            for (int i = 0; i < parts.Length; i++)
            {
                string seg = parts[i];
                if (string.IsNullOrWhiteSpace(seg) || seg == "." || seg == "..")
                {
                    return string.Empty;
                }
            }

            return string.Join("/", parts);
        }

        public static string FormatTimestamp(DateTime dt)
        {
            if (dt == DateTime.MinValue)
            {
                return string.Empty;
            }

            DateTime local = dt.Kind == DateTimeKind.Utc
                ? dt.ToLocalTime()
                : DateTime.SpecifyKind(dt, DateTimeKind.Local);
            return local.ToString("o", CultureInfo.InvariantCulture);
        }

        internal static bool TryParseTimestamp(string raw, out DateTime parsed)
        {
            parsed = DateTime.MinValue;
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

            parsed = dt.Kind == DateTimeKind.Utc
                ? dt.ToLocalTime()
                : DateTime.SpecifyKind(dt, DateTimeKind.Local);
            return true;
        }

        private static LibraryIndexDocument TryLoadValidDocumentLocked(string libraryRoot)
        {
            string indexPath = GetIndexPath(libraryRoot);
            LibraryIndexDocument doc;
            if (!JsonFileHelper.TryReadJson(indexPath, out doc))
            {
                return null;
            }

            if (doc == null || doc.Version != LibraryIndexDocument.CurrentVersion || doc.Entries == null)
            {
                return null;
            }

            return doc;
        }

        private static bool CanPersistToLibrary(string libraryRoot)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(libraryRoot) && Directory.Exists(libraryRoot);
            }
            catch
            {
                return false;
            }
        }

        private static Dictionary<string, LibraryIndexEntry> BuildEntryMap(LibraryIndexDocument doc)
        {
            var map = new Dictionary<string, LibraryIndexEntry>(StringComparer.OrdinalIgnoreCase);
            if (doc == null || doc.Entries == null)
            {
                return map;
            }

            for (int i = 0; i < doc.Entries.Count; i++)
            {
                LibraryIndexEntry entry = doc.Entries[i];
                if (entry == null)
                {
                    continue;
                }

                string rel = NormalizeRelativePath(entry.RelativePath);
                if (!string.IsNullOrEmpty(rel))
                {
                    entry.RelativePath = rel;
                    map[rel] = entry;
                }
            }

            return map;
        }

        private static DateTime ResolveArchivedAt(SlideItem diskItem, LibraryIndexEntry existingEntry)
        {
            if (diskItem.ArchivedAt > DateTime.MinValue)
            {
                return diskItem.ArchivedAt;
            }

            DateTime existingArchived;
            if (existingEntry != null && TryParseTimestamp(existingEntry.ArchivedAt, out existingArchived) && existingArchived > DateTime.MinValue)
            {
                return existingArchived;
            }

            return diskItem.FileTime;
        }

        private static string ResolveFullPath(string libraryRoot, string normalizedRelPath)
        {
            try
            {
                string osRel = normalizedRelPath.Replace('/', Path.DirectorySeparatorChar);
                string combined = Path.GetFullPath(Path.Combine(libraryRoot, osRel));
                string rootFull = Path.GetFullPath(libraryRoot).TrimEnd(PathSeparators);
                string prefix = rootFull + Path.DirectorySeparatorChar;
                return combined.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? combined : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string ExtractSubjectFromRelativePath(string relPath)
        {
            if (string.IsNullOrEmpty(relPath))
            {
                return ClassifierEngine.UnclassifiedSubject;
            }

            int slash = relPath.IndexOf('/');
            return slash > 0 ? relPath.Substring(0, slash) : ClassifierEngine.UnclassifiedSubject;
        }

        private static string ExtractMonthFromRelativePath(string relPath, DateTime fallbackTime)
        {
            if (!string.IsNullOrEmpty(relPath))
            {
                string[] segs = relPath.Split('/');
                if (segs.Length >= 2 && segs[1].Length == 7 && segs[1][4] == '-')
                {
                    return segs[1];
                }
            }

            DateTime effective = fallbackTime > DateTime.MinValue ? fallbackTime : DateTime.Now;
            return effective.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        }

        private static bool AreEntryListsEquivalent(IList<LibraryIndexEntry> a, IList<LibraryIndexEntry> b)
        {
            if (a == null || b == null || a.Count != b.Count)
            {
                return false;
            }

            var mapA = new Dictionary<string, LibraryIndexEntry>(a.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < a.Count; i++)
            {
                LibraryIndexEntry entry = a[i];
                if (entry == null)
                {
                    return false;
                }

                string rel = NormalizeRelativePath(entry.RelativePath);
                if (string.IsNullOrEmpty(rel))
                {
                    return false;
                }

                mapA[rel] = entry;
            }

            for (int i = 0; i < b.Count; i++)
            {
                LibraryIndexEntry eb = b[i];
                if (eb == null)
                {
                    return false;
                }

                LibraryIndexEntry ea;
                if (!mapA.TryGetValue(eb.RelativePath, out ea))
                {
                    return false;
                }

                if (!string.Equals(ea.Subject, eb.Subject, StringComparison.Ordinal)
                    || !string.Equals(ea.Month, eb.Month, StringComparison.Ordinal)
                    || ea.SizeBytes != eb.SizeBytes
                    || !string.Equals(ea.FileModifiedAt, eb.FileModifiedAt, StringComparison.Ordinal)
                    || !string.Equals(ea.ArchivedAt, eb.ArchivedAt, StringComparison.Ordinal)
                    || ea.IsAnswer != eb.IsAnswer)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
