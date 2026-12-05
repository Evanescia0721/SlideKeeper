// 定义学科分类规则与答案识别关键词集合模型
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace SlideKeeper.Core.Models
{
    [DataContract]
    public class RulesConfig
    {
        public const int LatestVersion = 3;

        [DataMember(Order = 1)]
        public List<SubjectRule> Subjects { get; set; }

        [DataMember(Order = 2)]
        public List<string> AnswerKeywords { get; set; }

        [DataMember(Order = 3)]
        public int Version { get; set; }

        public RulesConfig()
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
            if (Subjects == null)
            {
                Subjects = new List<SubjectRule>();
            }
            else
            {
                Subjects.RemoveAll(s => s == null);
            }

            if (AnswerKeywords == null)
            {
                AnswerKeywords = new List<string>();
            }
        }

        private void InitDefaults()
        {
            Subjects = new List<SubjectRule>();
            AnswerKeywords = new List<string>();
            Version = 0;
        }
    }
}
