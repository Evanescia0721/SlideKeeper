// 定义单节课程时间槽模型（DayOfWeek 采用 1=周一..7=周日）
using System;
using System.Runtime.Serialization;

namespace SlideKeeper.Core.Models
{
    [DataContract]
    public class ScheduleSlot
    {
        [DataMember(Order = 1)]
        public int DayOfWeek { get; set; }

        [DataMember(Order = 2)]
        public TimeSpan StartTime { get; set; }

        [DataMember(Order = 3)]
        public TimeSpan EndTime { get; set; }

        [DataMember(Order = 4)]
        public string Subject { get; set; }

        public ScheduleSlot()
        {
            Subject = string.Empty;
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            Subject = string.Empty;
        }

        [OnDeserialized]
        private void OnDeserialized(StreamingContext context)
        {
            if (Subject == null)
            {
                Subject = string.Empty;
            }
        }
    }
}
