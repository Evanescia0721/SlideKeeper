// 管理 {configDir}\thumb-cache\ 缩略图目录、thumb-index.json 原子索引、LRU 淘汰、损坏自愈与无锁位图读取
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using SlideKeeper.Core;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 缩略图磁盘缓存管理器：按文件指纹分目录存放 p{页:D4}.jpg，维护 thumb-index.json，
    /// 执行 100MB/200 份上限与 80MB 低水位 LRU 淘汰（豁免活跃指纹）、损坏重建与无锁位图加载。
    /// </summary>
    public sealed class AiThumbnailCacheManager
    {
        public const string CacheFolderName = "thumb-cache";
        public const string IndexFileName = "thumb-index.json";
        public const long DefaultMaxTotalBytes = 100L * 1024L * 1024L;
        public const long DefaultLowWatermarkBytes = 80L * 1024L * 1024L;
        public const int DefaultMaxDeckCount = 200;

        private const int MaxBitmapFileBytes = 64 * 1024 * 1024;
        private static readonly object SharedSyncRoot = new object();
        private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();
        private static readonly Regex PageFileRegex = new Regex(
            @"^p(\d{4,})\.jpg$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private sealed class DeckScanResult
        {
            public List<int> Pages { get; set; }
            public long TotalBytes { get; set; }
            public DateTime MaxLastWriteUtc { get; set; }
        }

        private sealed class EvictionCandidate
        {
            public int ListIndex { get; set; }
            public DateTime LastAccessUtc { get; set; }
            public AiThumbnailCacheEntry Entry { get; set; }
        }

        private readonly string _configDir;
        private readonly string _cacheRoot;
        private readonly string _indexPath;
        private readonly long _maxTotalBytes;
        private readonly long _lowWatermarkBytes;
        private readonly int _maxDeckCount;
        private readonly Func<DateTime> _utcNowProvider;

        public AiThumbnailCacheManager(string configDir)
            : this(configDir, DefaultMaxTotalBytes, DefaultLowWatermarkBytes, DefaultMaxDeckCount, null)
        {
        }

        internal AiThumbnailCacheManager(
            string configDir,
            long maxTotalBytes,
            long lowWatermarkBytes,
            int maxDeckCount,
            Func<DateTime> utcNowProvider = null)
        {
            _configDir = string.IsNullOrWhiteSpace(configDir) ? string.Empty : configDir.Trim();
            _cacheRoot = BuildCacheRoot(_configDir);
            _indexPath = BuildIndexPath(_configDir);
            _maxTotalBytes = maxTotalBytes > 0 ? maxTotalBytes : DefaultMaxTotalBytes;
            _lowWatermarkBytes = lowWatermarkBytes >= 0 && lowWatermarkBytes <= _maxTotalBytes
                ? lowWatermarkBytes
                : _maxTotalBytes;
            _maxDeckCount = maxDeckCount > 0 ? maxDeckCount : DefaultMaxDeckCount;
            _utcNowProvider = utcNowProvider;
        }

        public string ConfigDir
        {
            get { return _configDir; }
        }

        public string CacheRoot
        {
            get { return _cacheRoot; }
        }

        public string IndexPath
        {
            get { return _indexPath; }
        }

        public long MaxTotalBytes
        {
            get { return _maxTotalBytes; }
        }

        public long LowWatermarkBytes
        {
            get { return _lowWatermarkBytes; }
        }

        public int MaxDeckCount
        {
            get { return _maxDeckCount; }
        }

        public static string BuildCacheRoot(string configDir)
        {
            if (string.IsNullOrWhiteSpace(configDir))
            {
                return string.Empty;
            }

            return Path.Combine(configDir.Trim(), CacheFolderName);
        }

        public static string BuildIndexPath(string configDir)
        {
            string cacheRoot = BuildCacheRoot(configDir);
            if (string.IsNullOrEmpty(cacheRoot))
            {
                return string.Empty;
            }

            return Path.Combine(cacheRoot, IndexFileName);
        }

        public static string BuildPageFileName(int pageNumber)
        {
            if (pageNumber < 1)
            {
                return string.Empty;
            }

            return string.Format(CultureInfo.InvariantCulture, "p{0:D4}.jpg", pageNumber);
        }

        public static string BuildDeckDirectory(string configDir, string fingerprint)
        {
            string cacheRoot = BuildCacheRoot(configDir);
            if (string.IsNullOrEmpty(cacheRoot) || !IsValidFingerprint(fingerprint))
            {
                return string.Empty;
            }

            return Path.Combine(cacheRoot, fingerprint.Trim());
        }

        public static string BuildPageImagePath(string configDir, string fingerprint, int pageNumber)
        {
            string deckDir = BuildDeckDirectory(configDir, fingerprint);
            string fileName = BuildPageFileName(pageNumber);
            if (string.IsNullOrEmpty(deckDir) || string.IsNullOrEmpty(fileName))
            {
                return string.Empty;
            }

            return Path.Combine(deckDir, fileName);
        }

        public static string BuildPageTempPath(
            string configDir,
            string fingerprint,
            int pageNumber,
            string tempExtension = ".tmp")
        {
            string deckDir = BuildDeckDirectory(configDir, fingerprint);
            if (string.IsNullOrEmpty(deckDir) || pageNumber < 1)
            {
                return string.Empty;
            }

            string ext = string.IsNullOrWhiteSpace(tempExtension) ? ".tmp" : tempExtension.Trim();
            if (!ext.StartsWith(".", StringComparison.Ordinal))
            {
                ext = "." + ext;
            }

            if (string.Equals(ext, ".raw", StringComparison.OrdinalIgnoreCase))
            {
                string rawName = string.Format(CultureInfo.InvariantCulture, "p{0:D4}.raw", pageNumber);
                return Path.Combine(deckDir, rawName);
            }

            string imageName = BuildPageFileName(pageNumber);
            return string.IsNullOrEmpty(imageName) ? string.Empty : Path.Combine(deckDir, imageName + ext);
        }

        public static bool IsValidFingerprint(string fingerprint)
        {
            if (string.IsNullOrWhiteSpace(fingerprint))
            {
                return false;
            }

            string trimmed = fingerprint.Trim();
            if (string.Equals(trimmed, ".", StringComparison.Ordinal)
                || string.Equals(trimmed, "..", StringComparison.Ordinal)
                || trimmed.Contains("..")
                || trimmed.IndexOf('/') >= 0
                || trimmed.IndexOf('\\') >= 0
                || trimmed.IndexOf(':') >= 0)
            {
                return false;
            }

            return trimmed.IndexOfAny(InvalidFileNameChars) < 0;
        }

        public static bool TryComputeFileFingerprint(string filePath, out string fingerprint)
        {
            return FileFingerprintHelper.TryComputeFingerprint(filePath, out fingerprint);
        }

        /// <summary>
        /// 无文件锁读取图片：先将磁盘字节读入内存再关闭句柄，最后经 MemoryStream 生成独立 Bitmap 副本。
        /// 任意路径无效、文件缺失或图像损坏均返回 null，不抛异常。
        /// </summary>
        public static Bitmap LoadBitmapUnlocked(string imagePath)
        {
            if (string.IsNullOrWhiteSpace(imagePath))
            {
                return null;
            }

            try
            {
                if (!File.Exists(imagePath))
                {
                    return null;
                }

                byte[] bytes = ReadAllBytesUnlocked(imagePath);
                if (bytes == null || bytes.Length == 0)
                {
                    return null;
                }

                using (var ms = new MemoryStream(bytes, writable: false))
                using (Image decoded = Image.FromStream(ms))
                {
                    return new Bitmap(decoded);
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("AiThumbnailCacheManager 加载位图失败 (" + imagePath + "): " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// 启动清理缓存根目录及其子目录下残留的 .tmp 与 .raw 临时文件，并移除空目录。
        /// </summary>
        public int CleanupStaleTempFiles()
        {
            if (string.IsNullOrEmpty(_cacheRoot))
            {
                return 0;
            }

            lock (SharedSyncRoot)
            {
                return CleanupStaleTempFilesLocked();
            }
        }

        public AiThumbnailCacheIndex LoadIndex()
        {
            if (string.IsNullOrEmpty(_indexPath))
            {
                return new AiThumbnailCacheIndex();
            }

            lock (SharedSyncRoot)
            {
                return LoadOrRebuildIndexLocked().Clone();
            }
        }

        public AiThumbnailCacheIndex RebuildIndex()
        {
            if (string.IsNullOrEmpty(_indexPath))
            {
                return new AiThumbnailCacheIndex();
            }

            lock (SharedSyncRoot)
            {
                return RebuildIndexFromDiskLocked(persistIfNeeded: true).Clone();
            }
        }

        public string TryGetPageImagePath(string fingerprint, int pageNumber, bool touchDeck = false)
        {
            string imagePath = BuildPageImagePath(_configDir, fingerprint, pageNumber);
            if (string.IsNullOrEmpty(imagePath))
            {
                return null;
            }

            try
            {
                var info = new FileInfo(imagePath);
                if (!info.Exists || info.Length <= 0)
                {
                    return null;
                }
            }
            catch
            {
                return null;
            }

            if (touchDeck)
            {
                TouchDeck(fingerprint);
            }

            return imagePath;
        }

        public Bitmap LoadPageBitmapUnlocked(string fingerprint, int pageNumber, bool touchDeck = false)
        {
            string imagePath = TryGetPageImagePath(fingerprint, pageNumber, touchDeck);
            return string.IsNullOrEmpty(imagePath) ? null : LoadBitmapUnlocked(imagePath);
        }

        public List<int> GetCachedPages(string fingerprint, bool touchDeck = false)
        {
            string deckDir = BuildDeckDirectory(_configDir, fingerprint);
            if (string.IsNullOrEmpty(deckDir))
            {
                return new List<int>();
            }

            DeckScanResult scan = ScanDeckDirectory(deckDir);
            if (touchDeck && scan.Pages.Count > 0)
            {
                TouchDeck(fingerprint);
            }

            return scan.Pages;
        }

        public bool TrySavePageImage(
            string fingerprint,
            int pageNumber,
            byte[] imageBytes,
            int pageCount = 0,
            string activeFingerprint = null)
        {
            if (imageBytes == null || imageBytes.Length == 0)
            {
                return false;
            }

            string targetPath = BuildPageImagePath(_configDir, fingerprint, pageNumber);
            string tmpPath = BuildPageTempPath(_configDir, fingerprint, pageNumber, ".tmp");
            if (string.IsNullOrEmpty(targetPath) || string.IsNullOrEmpty(tmpPath))
            {
                return false;
            }

            lock (SharedSyncRoot)
            {
                try
                {
                    string deckDir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(deckDir) && !Directory.Exists(deckDir))
                    {
                        Directory.CreateDirectory(deckDir);
                    }

                    using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        fs.Write(imageBytes, 0, imageBytes.Length);
                        fs.Flush(true);
                    }

                    JsonFileHelper.ReplaceOrMoveTempFile(tmpPath, targetPath);
                    UpdateIndexAfterPageCommitLocked(fingerprint.Trim(), pageCount, activeFingerprint);
                    return true;
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("AiThumbnailCacheManager 原子写入缩略图失败 (" + targetPath + "): " + ex.Message);
                    JsonFileHelper.TryDeleteQuietly(tmpPath);
                    return false;
                }
            }
        }

        public bool TryCommitTempPageImage(
            string fingerprint,
            int pageNumber,
            string tempSourcePath,
            int pageCount = 0,
            string activeFingerprint = null)
        {
            if (string.IsNullOrWhiteSpace(tempSourcePath))
            {
                return false;
            }

            string targetPath = BuildPageImagePath(_configDir, fingerprint, pageNumber);
            string tmpPath = BuildPageTempPath(_configDir, fingerprint, pageNumber, ".tmp");
            if (string.IsNullOrEmpty(targetPath) || string.IsNullOrEmpty(tmpPath))
            {
                return false;
            }

            lock (SharedSyncRoot)
            {
                try
                {
                    var srcInfo = new FileInfo(tempSourcePath);
                    if (!srcInfo.Exists || srcInfo.Length <= 0)
                    {
                        return false;
                    }

                    string deckDir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(deckDir) && !Directory.Exists(deckDir))
                    {
                        Directory.CreateDirectory(deckDir);
                    }

                    if (PathsEqual(tempSourcePath, targetPath))
                    {
                        UpdateIndexAfterPageCommitLocked(fingerprint.Trim(), pageCount, activeFingerprint);
                        return true;
                    }

                    string srcDir = Path.GetDirectoryName(Path.GetFullPath(tempSourcePath));
                    string normalizedDeckDir = Path.GetFullPath(deckDir);
                    if (string.Equals(srcDir, normalizedDeckDir, StringComparison.OrdinalIgnoreCase))
                    {
                        JsonFileHelper.ReplaceOrMoveTempFile(tempSourcePath, targetPath);
                    }
                    else
                    {
                        CopyToTempAndFlush(tempSourcePath, tmpPath);
                        JsonFileHelper.ReplaceOrMoveTempFile(tmpPath, targetPath);
                        DeleteFileQuietly(tempSourcePath);
                    }

                    UpdateIndexAfterPageCommitLocked(fingerprint.Trim(), pageCount, activeFingerprint);
                    return true;
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("AiThumbnailCacheManager 提交临时缩略图失败 (" + targetPath + "): " + ex.Message);
                    JsonFileHelper.TryDeleteQuietly(tmpPath);
                    return false;
                }
            }
        }

        public bool TouchDeck(string fingerprint, int pageCount = 0, string activeFingerprint = null)
        {
            if (string.IsNullOrEmpty(_indexPath) || !IsValidFingerprint(fingerprint))
            {
                return false;
            }

            string normalizedFp = fingerprint.Trim();
            string deckDir = BuildDeckDirectory(_configDir, normalizedFp);
            if (string.IsNullOrEmpty(deckDir))
            {
                return false;
            }

            lock (SharedSyncRoot)
            {
                try
                {
                    AiThumbnailCacheIndex index = LoadOrRebuildIndexLocked();
                    int existingIdx = FindEntryIndex(index.Entries, normalizedFp);
                    DeckScanResult scan = ScanDeckDirectory(deckDir);
                    if (existingIdx < 0 && scan.Pages.Count == 0)
                    {
                        return false;
                    }

                    AiThumbnailCacheEntry entry = existingIdx >= 0
                        ? index.Entries[existingIdx]
                        : new AiThumbnailCacheEntry { Fingerprint = normalizedFp };

                    if (scan.Pages.Count > 0)
                    {
                        entry.CachedPages = scan.Pages;
                        entry.TotalBytes = scan.TotalBytes;
                    }

                    if (pageCount > 0)
                    {
                        entry.PageCount = pageCount;
                    }

                    entry.LastAccessUtc = FormatUtc(GetUtcNow());
                    MoveEntryToMruTail(index.Entries, existingIdx, entry);

                    EvictIfNeededLocked(index, activeFingerprint);
                    index.Version = AiThumbnailCacheIndex.CurrentVersion;
                    return JsonFileHelper.TrySaveJsonAtomic(_indexPath, index);
                }
                catch
                {
                    return false;
                }
            }
        }

        public int EvictIfNeeded(string activeFingerprint = null)
        {
            if (string.IsNullOrEmpty(_indexPath))
            {
                return 0;
            }

            lock (SharedSyncRoot)
            {
                AiThumbnailCacheIndex index = LoadOrRebuildIndexLocked();
                int evicted = EvictIfNeededLocked(index, activeFingerprint);
                if (evicted > 0)
                {
                    index.Version = AiThumbnailCacheIndex.CurrentVersion;
                    JsonFileHelper.TrySaveJsonAtomic(_indexPath, index);
                }

                return evicted;
            }
        }

        public bool RemoveDeck(string fingerprint)
        {
            if (string.IsNullOrEmpty(_indexPath) || !IsValidFingerprint(fingerprint))
            {
                return false;
            }

            string normalizedFp = fingerprint.Trim();
            lock (SharedSyncRoot)
            {
                try
                {
                    AiThumbnailCacheIndex index = LoadOrRebuildIndexLocked();
                    int removedCount = index.Entries.RemoveAll(e => IsSameFingerprint(e != null ? e.Fingerprint : null, normalizedFp));
                    string deckDir = BuildDeckDirectory(_configDir, normalizedFp);
                    bool dirExisted = !string.IsNullOrEmpty(deckDir) && Directory.Exists(deckDir);
                    DeleteDirectoryQuietly(deckDir);

                    if (removedCount > 0 || File.Exists(_indexPath))
                    {
                        index.Version = AiThumbnailCacheIndex.CurrentVersion;
                        JsonFileHelper.TrySaveJsonAtomic(_indexPath, index);
                    }

                    return removedCount > 0 || dirExisted;
                }
                catch
                {
                    return false;
                }
            }
        }

        private void UpdateIndexAfterPageCommitLocked(string normalizedFingerprint, int pageCount, string activeFingerprint)
        {
            AiThumbnailCacheIndex index = LoadOrRebuildIndexLocked();
            string deckDir = BuildDeckDirectory(_configDir, normalizedFingerprint);
            DeckScanResult scan = ScanDeckDirectory(deckDir);

            int existingIdx = FindEntryIndex(index.Entries, normalizedFingerprint);
            AiThumbnailCacheEntry entry = existingIdx >= 0
                ? index.Entries[existingIdx]
                : new AiThumbnailCacheEntry { Fingerprint = normalizedFingerprint };

            if (pageCount > 0)
            {
                entry.PageCount = pageCount;
            }

            entry.CachedPages = scan.Pages;
            entry.TotalBytes = scan.TotalBytes;
            entry.LastAccessUtc = FormatUtc(GetUtcNow());
            MoveEntryToMruTail(index.Entries, existingIdx, entry);

            EvictIfNeededLocked(index, activeFingerprint);
            index.Version = AiThumbnailCacheIndex.CurrentVersion;
            JsonFileHelper.TrySaveJsonAtomic(_indexPath, index);
        }

        private int EvictIfNeededLocked(AiThumbnailCacheIndex index, string activeFingerprint)
        {
            if (index == null || index.Entries == null || index.Entries.Count == 0)
            {
                return 0;
            }

            string safeActive = IsValidFingerprint(activeFingerprint) ? activeFingerprint.Trim() : string.Empty;
            long totalBytes = ComputeTotalBytes(index.Entries);
            int totalDecks = index.Entries.Count;

            bool overBytes = totalBytes > _maxTotalBytes;
            bool overCount = totalDecks > _maxDeckCount;
            if (!overBytes && !overCount)
            {
                return 0;
            }

            long byteGoal = overBytes ? _lowWatermarkBytes : _maxTotalBytes;
            var candidates = new List<EvictionCandidate>(index.Entries.Count);
            for (int i = 0; i < index.Entries.Count; i++)
            {
                AiThumbnailCacheEntry entry = index.Entries[i];
                if (entry == null || !IsValidFingerprint(entry.Fingerprint))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(safeActive) && IsSameFingerprint(entry.Fingerprint, safeActive))
                {
                    continue;
                }

                candidates.Add(new EvictionCandidate
                {
                    ListIndex = i,
                    LastAccessUtc = ParseUtcSafe(entry.LastAccessUtc),
                    Entry = entry
                });
            }

            if (candidates.Count == 0)
            {
                return 0;
            }

            candidates.Sort(CompareEvictionCandidate);

            var evictedFlags = new bool[index.Entries.Count];
            int evictedCount = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (totalBytes <= byteGoal && totalDecks <= _maxDeckCount)
                {
                    break;
                }

                EvictionCandidate candidate = candidates[i];
                evictedFlags[candidate.ListIndex] = true;
                totalBytes = Math.Max(0L, totalBytes - Math.Max(0L, candidate.Entry.TotalBytes));
                totalDecks = Math.Max(0, totalDecks - 1);
                evictedCount++;

                string deckDir = BuildDeckDirectory(_configDir, candidate.Entry.Fingerprint);
                DeleteDirectoryQuietly(deckDir);
            }

            if (evictedCount > 0)
            {
                var remaining = new List<AiThumbnailCacheEntry>(index.Entries.Count - evictedCount);
                for (int i = 0; i < index.Entries.Count; i++)
                {
                    if (!evictedFlags[i])
                    {
                        remaining.Add(index.Entries[i]);
                    }
                }

                index.Entries = remaining;
            }

            return evictedCount;
        }

        private AiThumbnailCacheIndex LoadOrRebuildIndexLocked()
        {
            if (File.Exists(_indexPath))
            {
                AiThumbnailCacheIndex loaded;
                if (JsonFileHelper.TryReadJson(_indexPath, out loaded)
                    && loaded != null
                    && loaded.Version == AiThumbnailCacheIndex.CurrentVersion
                    && loaded.Entries != null)
                {
                    loaded.Entries = DeduplicateEntries(loaded.Entries);
                    return loaded;
                }

                // 索引文件存在但内容损坏或版本不合法：立即扫盘自愈并覆盖写回
                return RebuildIndexFromDiskLocked(persistIfNeeded: true);
            }

            if (HasAnySubdirectory(_cacheRoot))
            {
                return RebuildIndexFromDiskLocked(persistIfNeeded: true);
            }

            return new AiThumbnailCacheIndex();
        }

        private AiThumbnailCacheIndex RebuildIndexFromDiskLocked(bool persistIfNeeded)
        {
            var rebuilt = new AiThumbnailCacheIndex();
            bool hadCorruptIndexFile = File.Exists(_indexPath);

            try
            {
                if (Directory.Exists(_cacheRoot))
                {
                    string[] subDirs = Directory.GetDirectories(_cacheRoot);
                    for (int i = 0; i < subDirs.Length; i++)
                    {
                        string dirPath = subDirs[i];
                        string folderName = Path.GetFileName(dirPath);
                        if (!IsValidFingerprint(folderName) || folderName.StartsWith(".", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        DeckScanResult scan = ScanDeckDirectory(dirPath);
                        if (scan.Pages.Count == 0)
                        {
                            continue;
                        }

                        DateTime accessUtc = scan.MaxLastWriteUtc > DateTime.MinValue
                            ? scan.MaxLastWriteUtc
                            : GetUtcNow();

                        rebuilt.Entries.Add(new AiThumbnailCacheEntry
                        {
                            Fingerprint = folderName.Trim(),
                            PageCount = 0,
                            TotalBytes = scan.TotalBytes,
                            LastAccessUtc = FormatUtc(accessUtc),
                            CachedPages = scan.Pages
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("AiThumbnailCacheManager 重建缩略图索引失败: " + ex.Message);
            }

            if (persistIfNeeded && (rebuilt.Entries.Count > 0 || hadCorruptIndexFile))
            {
                JsonFileHelper.TrySaveJsonAtomic(_indexPath, rebuilt);
            }

            return rebuilt;
        }

        private int CleanupStaleTempFilesLocked()
        {
            int cleaned = 0;
            try
            {
                if (!Directory.Exists(_cacheRoot))
                {
                    return 0;
                }

                cleaned += DeleteTempFilesInDirectory(_cacheRoot);

                string[] subDirs;
                try
                {
                    subDirs = Directory.GetDirectories(_cacheRoot);
                }
                catch
                {
                    subDirs = new string[0];
                }

                for (int i = 0; i < subDirs.Length; i++)
                {
                    string subDir = subDirs[i];
                    cleaned += DeleteTempFilesInDirectory(subDir);
                    TryDeleteEmptyDirectoryQuietly(subDir);
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("AiThumbnailCacheManager 清理残留临时文件失败: " + ex.Message);
            }

            return cleaned;
        }

        private static int DeleteTempFilesInDirectory(string dirPath)
        {
            int deleted = 0;
            string[] files;
            try
            {
                files = Directory.GetFiles(dirPath);
            }
            catch
            {
                return 0;
            }

            for (int i = 0; i < files.Length; i++)
            {
                string filePath = files[i];
                if (!IsResidualTempFile(filePath))
                {
                    continue;
                }

                try
                {
                    FileSafetyHelper.DeleteFileClearingReadOnly(filePath);
                    deleted++;
                }
                catch
                {
                    // 临时文件被占用或无权限时跳过，不影响其余清理
                }
            }

            return deleted;
        }

        private static bool IsResidualTempFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            string ext = Path.GetExtension(filePath);
            return string.Equals(ext, ".tmp", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".raw", StringComparison.OrdinalIgnoreCase);
        }

        private static DeckScanResult ScanDeckDirectory(string deckDir)
        {
            var result = new DeckScanResult
            {
                Pages = new List<int>(),
                TotalBytes = 0,
                MaxLastWriteUtc = DateTime.MinValue
            };

            if (string.IsNullOrWhiteSpace(deckDir) || !Directory.Exists(deckDir))
            {
                return result;
            }

            try
            {
                string[] files = Directory.GetFiles(deckDir, "*.jpg", SearchOption.TopDirectoryOnly);
                var pages = new List<int>(files.Length);
                for (int i = 0; i < files.Length; i++)
                {
                    string filePath = files[i];
                    string fileName = Path.GetFileName(filePath);
                    if (string.IsNullOrEmpty(fileName))
                    {
                        continue;
                    }

                    Match match = PageFileRegex.Match(fileName);
                    if (!match.Success)
                    {
                        continue;
                    }

                    int pageNumber;
                    if (!int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out pageNumber)
                        || pageNumber < 1)
                    {
                        continue;
                    }

                    try
                    {
                        var info = new FileInfo(filePath);
                        if (!info.Exists || info.Length <= 0)
                        {
                            continue;
                        }

                        pages.Add(pageNumber);
                        result.TotalBytes += info.Length;
                        if (info.LastWriteTimeUtc > result.MaxLastWriteUtc)
                        {
                            result.MaxLastWriteUtc = info.LastWriteTimeUtc;
                        }
                    }
                    catch
                    {
                        // 单文件访问异常跳过
                    }
                }

                result.Pages = AiThumbnailCacheEntry.NormalizePages(pages);
            }
            catch
            {
                // 目录遍历异常返回已有部分结果
            }

            return result;
        }

        private static List<AiThumbnailCacheEntry> DeduplicateEntries(List<AiThumbnailCacheEntry> entries)
        {
            var deduped = new List<AiThumbnailCacheEntry>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                AiThumbnailCacheEntry item = entries[i];
                if (item == null || !IsValidFingerprint(item.Fingerprint))
                {
                    continue;
                }

                item.Fingerprint = item.Fingerprint.Trim();
                item.CachedPages = AiThumbnailCacheEntry.NormalizePages(item.CachedPages);
                item.TotalBytes = Math.Max(0L, item.TotalBytes);
                item.PageCount = Math.Max(0, item.PageCount);

                int existingIdx = FindEntryIndex(deduped, item.Fingerprint);
                if (existingIdx < 0)
                {
                    deduped.Add(item);
                }
                else
                {
                    deduped[existingIdx] = item;
                }
            }

            return deduped;
        }

        private static int FindEntryIndex(List<AiThumbnailCacheEntry> entries, string fingerprint)
        {
            if (entries == null || string.IsNullOrEmpty(fingerprint))
            {
                return -1;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null && IsSameFingerprint(entries[i].Fingerprint, fingerprint))
                {
                    return i;
                }
            }

            return -1;
        }

        private static void MoveEntryToMruTail(
            List<AiThumbnailCacheEntry> entries,
            int existingIndex,
            AiThumbnailCacheEntry entry)
        {
            if (existingIndex >= 0 && existingIndex < entries.Count)
            {
                entries.RemoveAt(existingIndex);
            }

            entries.Add(entry);
        }

        private static long ComputeTotalBytes(List<AiThumbnailCacheEntry> entries)
        {
            long sum = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null && entries[i].TotalBytes > 0)
                {
                    sum += entries[i].TotalBytes;
                }
            }

            return sum;
        }

        private static int CompareEvictionCandidate(EvictionCandidate a, EvictionCandidate b)
        {
            int timeCmp = a.LastAccessUtc.CompareTo(b.LastAccessUtc);
            if (timeCmp != 0)
            {
                return timeCmp;
            }

            int idxCmp = a.ListIndex.CompareTo(b.ListIndex);
            if (idxCmp != 0)
            {
                return idxCmp;
            }

            return string.Compare(a.Entry.Fingerprint, b.Entry.Fingerprint, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSameFingerprint(string a, string b)
        {
            return !string.IsNullOrEmpty(a)
                && !string.IsNullOrEmpty(b)
                && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private DateTime GetUtcNow()
        {
            if (_utcNowProvider != null)
            {
                try
                {
                    DateTime supplied = _utcNowProvider();
                    return supplied.Kind == DateTimeKind.Utc ? supplied : supplied.ToUniversalTime();
                }
                catch
                {
                    // 时钟委托异常回落系统 UTC 时间
                }
            }

            return DateTime.UtcNow;
        }

        private static string FormatUtc(DateTime utcTime)
        {
            DateTime normalized = utcTime.Kind == DateTimeKind.Utc
                ? utcTime
                : utcTime.ToUniversalTime();
            return normalized.ToString("o", CultureInfo.InvariantCulture);
        }

        private static DateTime ParseUtcSafe(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return DateTime.MinValue;
            }

            try
            {
                DateTime parsed;
                if (DateTime.TryParse(
                    raw.Trim(),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out parsed))
                {
                    if (parsed.Kind == DateTimeKind.Local)
                    {
                        return parsed.ToUniversalTime();
                    }

                    return parsed.Kind == DateTimeKind.Utc
                        ? parsed
                        : DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
                }
            }
            catch
            {
                // 忽略格式异常的时间戳，按最老条目处理
            }

            return DateTime.MinValue;
        }

        private static byte[] ReadAllBytesUnlocked(string filePath)
        {
            using (var fs = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete))
            {
                long length = fs.Length;
                if (length <= 0 || length > MaxBitmapFileBytes)
                {
                    return null;
                }

                int total = (int)length;
                byte[] buffer = new byte[total];
                int offset = 0;
                while (offset < total)
                {
                    int read = fs.Read(buffer, offset, total - offset);
                    if (read <= 0)
                    {
                        break;
                    }

                    offset += read;
                }

                return offset == total ? buffer : null;
            }
        }

        private static void CopyToTempAndFlush(string sourcePath, string tmpPath)
        {
            byte[] buffer = new byte[65536];
            using (var src = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var dst = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                int read;
                while ((read = src.Read(buffer, 0, buffer.Length)) > 0)
                {
                    dst.Write(buffer, 0, read);
                }

                dst.Flush(true);
            }
        }

        private static bool PathsEqual(string pathA, string pathB)
        {
            try
            {
                string fullA = Path.GetFullPath(pathA);
                string fullB = Path.GetFullPath(pathB);
                return string.Equals(fullA, fullB, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static bool HasAnySubdirectory(string dirPath)
        {
            try
            {
                if (string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath))
                {
                    return false;
                }

                return Directory.GetDirectories(dirPath).Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static void DeleteDirectoryQuietly(string dirPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath))
                {
                    return;
                }

                foreach (string filePath in Directory.GetFiles(dirPath, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        FileSafetyHelper.DeleteFileClearingReadOnly(filePath);
                    }
                    catch
                    {
                        // 单文件删除失败忽略
                    }
                }

                Directory.Delete(dirPath, true);
            }
            catch
            {
                // 目录删除失败静默忽略
            }
        }

        private static void TryDeleteEmptyDirectoryQuietly(string dirPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath))
                {
                    return;
                }

                if (Directory.GetFiles(dirPath).Length == 0 && Directory.GetDirectories(dirPath).Length == 0)
                {
                    Directory.Delete(dirPath, false);
                }
            }
            catch
            {
                // 忽略空目录清理异常
            }
        }

        private static void DeleteFileQuietly(string filePath)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
                {
                    FileSafetyHelper.DeleteFileClearingReadOnly(filePath);
                }
            }
            catch
            {
                // 静默忽略
            }
        }
    }
}
