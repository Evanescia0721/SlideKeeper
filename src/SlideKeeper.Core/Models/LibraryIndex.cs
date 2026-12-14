// 定义课件库索引（_Config/library-index.json）的 DataContract 模型
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace SlideKeeper.Core.Models
{
    [DataContract]
    public sealed class LibraryIndexDocument
    {
        public const int CurrentVersion = 1;

        [DataMember(Order = 1, Name = "version")]
        public int Version { get; set; }

        [DataMember(Order = 2, Name = "entries")]
        public List<LibraryIndexEntry> Entries { get; set; }

        public LibraryIndexDocument()
        {
            Version = CurrentVersion;
            Entries = new List<LibraryIndexEntry>();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            Version = 0;
            Entries = new List<LibraryIndexEntry>();
        }
    }

    [DataContract]
    public sealed class LibraryIndexEntry
    {
        [DataMember(Order = 1, Name = "relativePath")]
        public string RelativePath { get; set; }

        [DataMember(Order = 2, Name = "subject")]
        public string Subject { get; set; }

        [DataMember(Order = 3, Name = "month")]
        public string Month { get; set; }

        [DataMember(Order = 4, Name = "sizeBytes")]
        public long SizeBytes { get; set; }

        [DataMember(Order = 5, Name = "fileModifiedAt")]
        public string FileModifiedAt { get; set; }

        [DataMember(Order = 6, Name = "archivedAt")]
        public string ArchivedAt { get; set; }

        [DataMember(Order = 7, Name = "isAnswer")]
        public bool IsAnswer { get; set; }

        public LibraryIndexEntry()
        {
            RelativePath = string.Empty;
            Subject = string.Empty;
            Month = string.Empty;
            FileModifiedAt = string.Empty;
            ArchivedAt = string.Empty;
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            RelativePath = string.Empty;
            Subject = string.Empty;
            Month = string.Empty;
            FileModifiedAt = string.Empty;
            ArchivedAt = string.Empty;
        }
    }
}
