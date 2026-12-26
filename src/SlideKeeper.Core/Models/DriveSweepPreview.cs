using System.Collections.Generic;
using System.Runtime.Serialization;

namespace SlideKeeper.Core.Models
{
    [DataContract]
    public sealed class DriveSweepPreviewDocument
    {
        public const int CurrentVersion = 1;

        [DataMember(Order = 1)]
        public int Version { get; set; }

        [DataMember(Order = 2)]
        public string GeneratedAt { get; set; }

        [DataMember(Order = 3)]
        public bool Dismissed { get; set; }

        [DataMember(Order = 4)]
        public List<DriveSweepPreviewEntry> Items { get; set; }

        // 批次身份：每次 SavePreview 生成新值。确认/忽略必须绑定用户实际看到的那一批，
        // 扫描在此期间写入的新批次不得被误搬或误清（旧文件无此字段时按内容比对兜底）。
        [DataMember(Order = 5)]
        public string BatchId { get; set; }
    }

    [DataContract]
    public sealed class DriveSweepPreviewEntry
    {
        [DataMember(Order = 1)]
        public string SourcePath { get; set; }

        [DataMember(Order = 2)]
        public string Subject { get; set; }

        [DataMember(Order = 3)]
        public long SizeBytes { get; set; }

        [DataMember(Order = 4)]
        public string ModifiedAt { get; set; }
    }

    public sealed class DriveSweepSubjectGroup
    {
        public string Subject { get; set; }

        public int FileCount { get; set; }

        public long TotalBytes { get; set; }
    }

    public sealed class DriveSweepConfirmResult
    {
        public bool Completed { get; set; }

        public int TotalCount { get; set; }

        public int MovedCount { get; set; }

        public int DeduplicatedCount { get; set; }

        public int SkippedMissingCount { get; set; }

        public int SkippedChangedCount { get; set; }

        public int SkippedProtectedCount { get; set; }

        public int FailedCount { get; set; }

        public List<string> MovedDestPaths { get; set; } = new List<string>();

        public string SummaryMessage { get; set; }
    }
}
