// 提供课件按学科、时间范围、仅看答案与文件名关键字叠加过滤的纯函数逻辑
using System;
using System.Collections.Generic;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 课件时间筛选范围枚举。
    /// </summary>
    public enum TimeRangeFilter
    {
        Last3Days = 0,
        Last7Days = 1,
        ThisMonth = 2,
        All = 3
    }

    /// <summary>
    /// 提供不依赖 UI 的课件过滤纯函数。
    /// </summary>
    public static class SlideQueryHelper
    {
        public const string AllSubjectsLabel = "全部";
        public const string TodayNewLabel = "今日新增";

        public static DateTime GetEffectiveTodayNewTime(SlideItem item)
        {
            if (item == null)
            {
                return DateTime.MinValue;
            }

            return item.ArchivedAt > DateTime.MinValue ? item.ArchivedAt : item.FileTime;
        }

        public static bool IsTodayNew(SlideItem item, DateTime now)
        {
            return item != null && GetEffectiveTodayNewTime(item).Date == now.Date;
        }

        public static int CountTodayNew(IEnumerable<SlideItem> items, DateTime now)
        {
            if (items == null)
            {
                return 0;
            }

            int count = 0;
            foreach (SlideItem item in items)
            {
                if (IsTodayNew(item, now))
                {
                    count++;
                }
            }

            return count;
        }

        public static List<SlideItem> Filter(
            IEnumerable<SlideItem> items,
            string subject,
            TimeRangeFilter range,
            bool answerOnly,
            DateTime now)
        {
            return Filter(items, subject, range, answerOnly, now, null, false);
        }

        public static List<SlideItem> Filter(
            IEnumerable<SlideItem> items,
            string subject,
            TimeRangeFilter range,
            bool answerOnly,
            DateTime now,
            string searchKeyword)
        {
            return Filter(items, subject, range, answerOnly, now, searchKeyword, false);
        }

        public static List<SlideItem> Filter(
            IEnumerable<SlideItem> items,
            string subject,
            TimeRangeFilter range,
            bool answerOnly,
            DateTime now,
            string searchKeyword,
            bool todayNewOnly)
        {
            var filtered = new List<SlideItem>();
            if (items == null)
            {
                return filtered;
            }

            string trimmedSubject = string.IsNullOrWhiteSpace(subject) ? null : subject.Trim();
            bool filterBySubject = !todayNewOnly
                && trimmedSubject != null
                && !string.Equals(trimmedSubject, AllSubjectsLabel, StringComparison.OrdinalIgnoreCase);
            string trimmedKeyword = string.IsNullOrWhiteSpace(searchKeyword) ? null : searchKeyword.Trim();

            foreach (SlideItem item in items)
            {
                if (item == null)
                {
                    continue;
                }

                if (todayNewOnly && !IsTodayNew(item, now))
                {
                    continue;
                }

                if (filterBySubject
                    && !string.Equals(item.Subject, trimmedSubject, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (answerOnly && !item.IsAnswer)
                {
                    continue;
                }

                DateTime rangeTime = todayNewOnly ? GetEffectiveTodayNewTime(item) : item.FileTime;
                if (!MatchesTimeRange(rangeTime, range, now))
                {
                    continue;
                }

                if (trimmedKeyword != null && !MatchesSearchKeyword(item, trimmedKeyword))
                {
                    continue;
                }

                filtered.Add(item);
            }

            return filtered;
        }

        public static bool MatchesSearchKeyword(SlideItem item, string searchKeyword)
        {
            if (item == null)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(searchKeyword))
            {
                return true;
            }

            string keyword = searchKeyword.Trim();
            string displayName = SlideDisplayHelper.FormatDisplayName(item.FileName);
            string candidate = !string.IsNullOrEmpty(displayName)
                ? displayName
                : (item.FileName ?? string.Empty);

            return candidate.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool MatchesTimeRange(DateTime fileTime, TimeRangeFilter range, DateTime now)
        {
            switch (range)
            {
                case TimeRangeFilter.Last3Days:
                    return fileTime >= now.AddHours(-72);
                case TimeRangeFilter.Last7Days:
                    return fileTime >= now.AddDays(-7);
                case TimeRangeFilter.ThisMonth:
                    return fileTime.Year == now.Year && fileTime.Month == now.Month;
                case TimeRangeFilter.All:
                default:
                    return true;
            }
        }
    }
}
