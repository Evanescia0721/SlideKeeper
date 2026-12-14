// 提供课件展示文件名去日期前缀、相对时间、文件大小、顶栏时钟及列表标签格式化纯函数
using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 课件列表展示文本格式化辅助类。
    /// </summary>
    public static class SlideDisplayHelper
    {
        public const string HeaderBrandTitle = "SlideKeeper 课件管家";
        public const string ClockSubtitleText = "晚自习 19:00–22:00";
        public const string SearchPlaceholderText = "输入课件名搜索，例如：二次函数、细胞结构…";
        public const string BottomHintText = "点击任意一行课件即可全屏放映，放映中按 Esc 可退出返回列表";

        private static readonly Regex LeadingDatePrefixRegex = new Regex(
            @"^(?:\d{4}(?:0[1-9]|1[0-2])(?:0[1-9]|[12]\d|3[01])[_-]?|(?:0[1-9]|1[0-2])(?:0[1-9]|[12]\d|3[01])_)",
            RegexOptions.CultureInvariant);

        public static string FormatDisplayName(string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
            {
                return string.Empty;
            }

            string cleanName = Path.GetFileName(fileName);
            if (string.IsNullOrEmpty(cleanName))
            {
                return fileName;
            }

            Match match = LeadingDatePrefixRegex.Match(cleanName);
            if (!match.Success)
            {
                return cleanName;
            }

            string stripped = cleanName.Substring(match.Length);
            if (string.IsNullOrWhiteSpace(stripped))
            {
                return cleanName;
            }

            // 若去掉前缀后主体名只剩扩展名（如 20261128.pptx），则保留原名
            string strippedStem = Path.GetFileNameWithoutExtension(stripped);
            if (string.IsNullOrWhiteSpace(strippedStem))
            {
                return cleanName;
            }

            return stripped;
        }

        public static string FormatRelativeTime(DateTime fileTime, DateTime now)
        {
            if (fileTime.Date == now.Date)
            {
                return "今天 " + fileTime.ToString("HH:mm", CultureInfo.InvariantCulture);
            }

            if (fileTime.Date == now.Date.AddDays(-1))
            {
                return "昨天 " + fileTime.ToString("HH:mm", CultureInfo.InvariantCulture);
            }

            return fileTime.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        public static string FormatFileSize(long sizeBytes)
        {
            if (sizeBytes <= 0)
            {
                return "0 B";
            }

            const double kb = 1024.0;
            const double mb = kb * 1024.0;
            const double gb = mb * 1024.0;

            if (sizeBytes < kb)
            {
                return sizeBytes.ToString(CultureInfo.InvariantCulture) + " B";
            }

            if (sizeBytes < mb)
            {
                return (sizeBytes / kb).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
            }

            if (sizeBytes < gb)
            {
                return (sizeBytes / mb).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            }

            return (sizeBytes / gb).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
        }

        public static string FormatClockTime(DateTime dateTime)
        {
            return dateTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        public static string FormatResultSummary(int count)
        {
            int safeCount = Math.Max(0, count);
            return string.Format(CultureInfo.InvariantCulture, "共找到 {0} 个课件", safeCount);
        }

        public static string FormatTopStripCountText(int count)
        {
            return " · " + FormatResultSummary(count);
        }

        public static string FormatTodayNewCountText(int count)
        {
            int safeCount = Math.Max(0, count);
            return string.Format(CultureInfo.InvariantCulture, "今日新增 {0} 份", safeCount);
        }

        public static string FormatBatchSelectedCountText(int count)
        {
            int safeCount = Math.Max(0, count);
            return string.Format(CultureInfo.InvariantCulture, "已选 {0} 份", safeCount);
        }

        public static string ResolveAnswerBadgeLabel(SlideItem item)
        {
            if (item == null || !item.IsAnswer)
            {
                return null;
            }

            string name = item.FileName ?? string.Empty;
            if (name.IndexOf("讲评", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "含讲评";
            }

            return "含答案";
        }

        public static string FormatHeaderDate(DateTime dateTime)
        {
            string weekday;
            switch (dateTime.DayOfWeek)
            {
                case DayOfWeek.Monday:
                    weekday = "一";
                    break;
                case DayOfWeek.Tuesday:
                    weekday = "二";
                    break;
                case DayOfWeek.Wednesday:
                    weekday = "三";
                    break;
                case DayOfWeek.Thursday:
                    weekday = "四";
                    break;
                case DayOfWeek.Friday:
                    weekday = "五";
                    break;
                case DayOfWeek.Saturday:
                    weekday = "六";
                    break;
                case DayOfWeek.Sunday:
                default:
                    weekday = "日";
                    break;
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}月{1}日 星期{2}",
                dateTime.Month,
                dateTime.Day,
                weekday);
        }

        public static string FormatRangeSummary(TimeRangeFilter range, int count)
        {
            int safeCount = Math.Max(0, count);
            string rangePrefix;
            switch (range)
            {
                case TimeRangeFilter.Last3Days:
                    rangePrefix = "近3天";
                    break;
                case TimeRangeFilter.Last7Days:
                    rangePrefix = "近7天";
                    break;
                case TimeRangeFilter.ThisMonth:
                    rangePrefix = "本月";
                    break;
                case TimeRangeFilter.All:
                default:
                    rangePrefix = "全部";
                    break;
            }

            return string.Format(CultureInfo.InvariantCulture, "{0}共 {1} 个课件", rangePrefix, safeCount);
        }

        public static string ResolveFileTypeLabel(string fileName)
        {
            string ext = GetNormalizedExtension(fileName);
            switch (ext)
            {
                case ".ppt":
                case ".pptx":
                case ".pps":
                case ".ppsx":
                    return "PPT";
                case ".pdf":
                    return "PDF";
                case ".doc":
                case ".docx":
                    return "DOC";
                case ".xls":
                case ".xlsx":
                    return "XLS";
                case ".hht":
                case ".hhtx":
                    return "鸿合";
                case ".enb":
                case ".enbx":
                    return "希沃";
                case ".dps":
                    return "WPS演示";
                case ".wps":
                    return "WPS文字";
                case ".iwb":
                case ".notebook":
                case ".flipchart":
                case ".flp":
                    return "白板";
                default:
                    if (ext.Length <= 1)
                    {
                        return "FILE";
                    }

                    string raw = ext.Substring(1).ToUpperInvariant();
                    return raw.Length > 4 ? raw.Substring(0, 4) : raw;
            }
        }

        private static string _activeSkinTheme = AppConfig.DefaultSkinTheme;

        public static void SetSkinTheme(string skinTheme)
        {
            _activeSkinTheme = AppConfig.NormalizeSkinTheme(skinTheme);
        }

        public static string ResolveFileTypeColorHex(string fileName)
        {
            return ResolveFileTypeColorHexForTheme(fileName, _activeSkinTheme);
        }

        public static string ResolveFileTypeColorHexForTheme(string fileName, string skinTheme)
        {
            if (string.Equals(AppConfig.NormalizeSkinTheme(skinTheme), AppConfig.SkinThemeWarmPaper, StringComparison.Ordinal))
            {
                return "#FFFFFF";
            }

            string label = ResolveFileTypeLabel(fileName);
            if (string.Equals(label, "PPT", StringComparison.Ordinal))
            {
                return "#F2994A";
            }

            if (string.Equals(label, "PDF", StringComparison.Ordinal))
            {
                return "#EB5757";
            }

            return "#5B6B6B";
        }

        public static string ResolveFileTypeBackgroundHex(string fileName)
        {
            return ResolveFileTypeBackgroundHexForTheme(fileName, _activeSkinTheme);
        }

        public static string ResolveFileTypeBackgroundHexForTheme(string fileName, string skinTheme)
        {
            string label = ResolveFileTypeLabel(fileName);
            bool warmPaper = string.Equals(AppConfig.NormalizeSkinTheme(skinTheme), AppConfig.SkinThemeWarmPaper, StringComparison.Ordinal);

            if (string.Equals(label, "PPT", StringComparison.Ordinal))
            {
                return warmPaper ? "#D97B4F" : "#FFF2E2";
            }

            if (string.Equals(label, "PDF", StringComparison.Ordinal))
            {
                return warmPaper ? "#5B6B7A" : "#FDE8E8";
            }

            return warmPaper ? "#736C60" : "#EDF2F4";
        }

        private static string GetNormalizedExtension(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return string.Empty;
            }

            try
            {
                return (Path.GetExtension(fileName.Trim()) ?? string.Empty).ToLowerInvariant();
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
