using System.Runtime.Serialization;

namespace SlideKeeper.Core.Models
{
    /// <summary>
    /// AI 解答缓存单条记录模型（纯数据，List 友好，禁止使用 Dictionary）。
    /// </summary>
    [DataContract]
    public class AiAnswerRecord
    {
        [DataMember(Order = 1)]
        public string FileFingerprint { get; set; }

        [DataMember(Order = 2)]
        public int PageNumber { get; set; }

        [DataMember(Order = 3)]
        public string Action { get; set; }

        [DataMember(Order = 4)]
        public string Variant { get; set; }

        [DataMember(Order = 5)]
        public string ResponseJson { get; set; }

        [DataMember(Order = 6)]
        public string CreatedAt { get; set; }

        [DataMember(Order = 7)]
        public string ModelUsed { get; set; }

        [DataMember(Order = 8)]
        public string ProviderTag { get; set; }

        public AiAnswerRecord()
        {
            InitializeDefaults();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            InitializeDefaults();
        }

        private void InitializeDefaults()
        {
            FileFingerprint = string.Empty;
            PageNumber = 0;
            Action = string.Empty;
            Variant = string.Empty;
            ResponseJson = string.Empty;
            CreatedAt = string.Empty;
            ModelUsed = null;
            ProviderTag = null;
        }
    }
}
