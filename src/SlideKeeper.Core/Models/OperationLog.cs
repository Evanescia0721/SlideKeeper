using System.Collections.Generic;
using System.Runtime.Serialization;

namespace SlideKeeper.Core.Models
{
    [DataContract]
    public sealed class OperationLogDocument
    {
        public const int CurrentVersion = 1;
        public const int MaxEntries = 200;

        [DataMember(Order = 1)]
        public int Version { get; set; }

        [DataMember(Order = 2)]
        public List<OperationLogEntry> Entries { get; set; }
    }

    [DataContract]
    public sealed class OperationLogEntry
    {
        [DataMember(Order = 1)]
        public string OperationId { get; set; }

        [DataMember(Order = 2)]
        public string Timestamp { get; set; }

        [DataMember(Order = 3)]
        public string Action { get; set; }

        [DataMember(Order = 4)]
        public string SourcePath { get; set; }

        [DataMember(Order = 5)]
        public string DestPath { get; set; }

        [DataMember(Order = 6)]
        public long SizeBytes { get; set; }

        [DataMember(Order = 7)]
        public string Subject { get; set; }
    }

    public sealed class UndoArchiveResult
    {
        public bool Success { get; set; }

        public string ErrorCode { get; set; }

        public string Message { get; set; }

        public string RestoredSourcePath { get; set; }

        public string OriginalDestPath { get; set; }

        public int RemainingCount { get; set; }
    }
}
