// 定义单门学科的分类关键词与展示配色规则模型
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace SlideKeeper.Core.Models
{
    [DataContract]
    public class SubjectRule
    {
        [DataMember(Order = 1)]
        public string Name { get; set; }

        [DataMember(Order = 2)]
        public string ColorHex { get; set; }

        [DataMember(Order = 3)]
        public List<string> Keywords { get; set; }

        public SubjectRule()
        {
            InitDefaults();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            InitDefaults();
        }

        [OnDeserialized]
        private void OnDeserialized(StreamingContext context)
        {
            if (Name == null)
            {
                Name = string.Empty;
            }

            if (ColorHex == null)
            {
                ColorHex = "#607D8B";
            }

            if (Keywords == null)
            {
                Keywords = new List<string>();
            }
        }

        private void InitDefaults()
        {
            Name = string.Empty;
            ColorHex = "#607D8B";
            Keywords = new List<string>();
        }
    }
}
