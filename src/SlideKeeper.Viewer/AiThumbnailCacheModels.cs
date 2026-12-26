// 定义缩略图缓存索引模型（DataContract 纯 List<T>）与选页槽位/导出状态模型
using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// {configDir}\thumb-cache\thumb-index.json 的根索引模型（纯 List，不使用 Dictionary）。
    /// </summary>
    [DataContract]
    public sealed class AiThumbnailCacheIndex
    {
        public const int CurrentVersion = 1;

        [DataMember(Order = 1, Name = "version")]
        public int Version { get; set; }

        [DataMember(Order = 2, Name = "entries")]
        public List<AiThumbnailCacheEntry> Entries { get; set; }

        public AiThumbnailCacheIndex()
        {
            Version = CurrentVersion;
            Entries = new List<AiThumbnailCacheEntry>();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            // DataContract 反序列化不走构造函数；版本置 0、Entries 置 null，
            // 以便识别缺 version 或缺 entries 字段的损坏索引并触发自愈重建
            Version = 0;
            Entries = null;
        }

        [OnDeserialized]
        private void OnDeserialized(StreamingContext context)
        {
            if (Entries != null)
            {
                Entries.RemoveAll(e => e == null || string.IsNullOrWhiteSpace(e.Fingerprint));
            }
        }

        public AiThumbnailCacheIndex Clone()
        {
            var copy = new AiThumbnailCacheIndex
            {
                Version = Version,
                Entries = new List<AiThumbnailCacheEntry>(Entries != null ? Entries.Count : 0)
            };

            if (Entries != null)
            {
                for (int i = 0; i < Entries.Count; i++)
                {
                    if (Entries[i] != null)
                    {
                        copy.Entries.Add(Entries[i].Clone());
                    }
                }
            }

            return copy;
        }
    }

    /// <summary>
    /// 单个课件（按文件指纹分目录）的缩略图缓存条目。
    /// </summary>
    [DataContract]
    public sealed class AiThumbnailCacheEntry
    {
        [DataMember(Order = 1, Name = "fingerprint")]
        public string Fingerprint { get; set; }

        [DataMember(Order = 2, Name = "pageCount")]
        public int PageCount { get; set; }

        [DataMember(Order = 3, Name = "totalBytes")]
        public long TotalBytes { get; set; }

        [DataMember(Order = 4, Name = "lastAccessUtc")]
        public string LastAccessUtc { get; set; }

        [DataMember(Order = 5, Name = "cachedPages")]
        public List<int> CachedPages { get; set; }

        public AiThumbnailCacheEntry()
        {
            InitializeDefaults();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            InitializeDefaults();
        }

        [OnDeserialized]
        private void OnDeserialized(StreamingContext context)
        {
            Fingerprint = Fingerprint == null ? string.Empty : Fingerprint.Trim();
            PageCount = PageCount < 0 ? 0 : PageCount;
            TotalBytes = TotalBytes < 0 ? 0 : TotalBytes;
            LastAccessUtc = LastAccessUtc ?? string.Empty;
            CachedPages = NormalizePages(CachedPages);
        }

        private void InitializeDefaults()
        {
            Fingerprint = string.Empty;
            PageCount = 0;
            TotalBytes = 0;
            LastAccessUtc = string.Empty;
            CachedPages = new List<int>();
        }

        public AiThumbnailCacheEntry Clone()
        {
            return new AiThumbnailCacheEntry
            {
                Fingerprint = Fingerprint ?? string.Empty,
                PageCount = PageCount < 0 ? 0 : PageCount,
                TotalBytes = TotalBytes < 0 ? 0 : TotalBytes,
                LastAccessUtc = LastAccessUtc ?? string.Empty,
                CachedPages = NormalizePages(CachedPages)
            };
        }

        internal static List<int> NormalizePages(List<int> pages)
        {
            if (pages == null || pages.Count == 0)
            {
                return new List<int>();
            }

            var sorted = new List<int>(pages.Count);
            for (int i = 0; i < pages.Count; i++)
            {
                if (pages[i] >= 1)
                {
                    sorted.Add(pages[i]);
                }
            }

            if (sorted.Count == 0)
            {
                return sorted;
            }

            sorted.Sort();
            var deduped = new List<int>(sorted.Count);
            int prev = -1;
            for (int i = 0; i < sorted.Count; i++)
            {
                int page = sorted[i];
                if (page != prev)
                {
                    deduped.Add(page);
                    prev = page;
                }
            }

            return deduped;
        }
    }

    /// <summary>
    /// 单个页面槽位的缩略图就绪状态。
    /// </summary>
    public enum AiThumbnailSlotState
    {
        Pending = 0,
        Exporting = 1,
        Ready = 2,
        Failed = 3
    }

    /// <summary>
    /// 缩略图选页墙单页槽位状态模型。
    /// </summary>
    public sealed class AiThumbnailPageSlot
    {
        public int PageNumber { get; set; }

        public string FirstLine { get; set; }

        public string Text { get; set; }

        public AiThumbnailSlotState State { get; set; }

        public string ImagePath { get; set; }

        public string ErrorMessage { get; set; }

        public AiThumbnailPageSlot()
        {
            FirstLine = string.Empty;
            Text = string.Empty;
            State = AiThumbnailSlotState.Pending;
            ImagePath = string.Empty;
            ErrorMessage = string.Empty;
        }

        public AiThumbnailPageSlot Clone()
        {
            return new AiThumbnailPageSlot
            {
                PageNumber = PageNumber,
                FirstLine = FirstLine ?? string.Empty,
                Text = Text ?? string.Empty,
                State = State,
                ImagePath = ImagePath ?? string.Empty,
                ErrorMessage = ErrorMessage ?? string.Empty
            };
        }
    }

    /// <summary>
    /// 当前课件缩略图后台导出会话的状态快照。
    /// </summary>
    public sealed class AiThumbnailExportStatus
    {
        public long Generation { get; set; }

        public string Fingerprint { get; set; }

        public int TotalPages { get; set; }

        public int ReadyCount { get; set; }

        public int FailedCount { get; set; }

        public bool IsExporting { get; set; }

        public bool IsCompleted { get; set; }

        public bool ShouldFallbackToTextList { get; set; }

        public bool IsComUnavailable { get; set; }

        public bool IsTimedOut { get; set; }

        public string StatusText { get; set; }

        public AiThumbnailExportStatus()
        {
            Fingerprint = string.Empty;
            StatusText = string.Empty;
        }

        public AiThumbnailExportStatus Clone()
        {
            return new AiThumbnailExportStatus
            {
                Generation = Generation,
                Fingerprint = Fingerprint ?? string.Empty,
                TotalPages = TotalPages,
                ReadyCount = ReadyCount,
                FailedCount = FailedCount,
                IsExporting = IsExporting,
                IsCompleted = IsCompleted,
                ShouldFallbackToTextList = ShouldFallbackToTextList,
                IsComUnavailable = IsComUnavailable,
                IsTimedOut = IsTimedOut,
                StatusText = StatusText ?? string.Empty
            };
        }
    }
}
