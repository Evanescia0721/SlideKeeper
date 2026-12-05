// 定义已入库课件文件的核心元数据模型
using System;
using System.Runtime.Serialization;

namespace SlideKeeper.Core.Models
{
    [DataContract]
    public class SlideItem
    {
        [DataMember(Order = 1)]
        public string FullPath { get; set; }

        [DataMember(Order = 2)]
        public string FileName { get; set; }

        [DataMember(Order = 3)]
        public string Subject { get; set; }

        [DataMember(Order = 4)]
        public long SizeBytes { get; set; }

        [DataMember(Order = 5)]
        public DateTime FileTime { get; set; }

        [DataMember(Order = 6)]
        public bool IsAnswer { get; set; }

        [DataMember(Order = 7)]
        public DateTime ArchivedAt { get; set; }

        public SlideItem()
        {
            FullPath = string.Empty;
            FileName = string.Empty;
            Subject = string.Empty;
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            FullPath = string.Empty;
            FileName = string.Empty;
            Subject = string.Empty;
            ArchivedAt = DateTime.MinValue;
        }
    }
}
