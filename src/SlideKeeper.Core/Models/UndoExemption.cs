using System.Collections.Generic;
using System.Runtime.Serialization;

namespace SlideKeeper.Core.Models
{
    [DataContract]
    public sealed class UndoExemptionDocument
    {
        public const int CurrentVersion = 1;
        public const int MaxEntries = 50;

        [DataMember(Order = 1)]
        public int Version { get; set; }

        [DataMember(Order = 2)]
        public List<UndoExemptionEntry> Entries { get; set; }
    }

    [DataContract]
    public sealed class UndoExemptionEntry
    {
        [DataMember(Order = 1)]
        public string SourcePath { get; set; }

        [DataMember(Order = 2)]
        public long Size { get; set; }

        [DataMember(Order = 3)]
        public string LastWriteTimeUtc { get; set; }
    }
}
