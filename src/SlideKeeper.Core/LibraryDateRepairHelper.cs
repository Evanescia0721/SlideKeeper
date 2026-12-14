// 提供已归档课件库目录结构（学科/yyyy-MM/MMdd_原名）的编码日期解析与修复判定纯逻辑
using System;

namespace SlideKeeper.Core
{
    public static class LibraryDateRepairHelper
    {
        private const string ConfigFolderName = "_Config";
        private static readonly char[] PathSeparators = { '\\', '/' };

        /// <summary>
        /// 判断库根下第一层目录名是否应跳过（_Config、以 _ 或 . 开头等非学科目录）。
        /// </summary>
        public static bool ShouldSkipSubjectDirectory(string directoryName)
        {
            if (string.IsNullOrWhiteSpace(directoryName))
            {
                return true;
            }

            if (string.Equals(directoryName, ConfigFolderName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(directoryName, "System Volume Information", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return directoryName.StartsWith("_", StringComparison.Ordinal)
                || directoryName.StartsWith(".", StringComparison.Ordinal)
                || directoryName.StartsWith("$", StringComparison.Ordinal);
        }

        /// <summary>
        /// 严格校验并解析月份目录名（必须为 yyyy-MM 四位 ASCII 年份与两位 ASCII 月份，且月份在 1~12）。
        /// </summary>
        public static bool TryParseMonthFolder(string monthFolderName, out int year, out int month)
        {
            year = 0;
            month = 0;

            if (string.IsNullOrEmpty(monthFolderName) || monthFolderName.Length != 7 || monthFolderName[4] != '-')
            {
                return false;
            }

            if (!IsAsciiDigit(monthFolderName[0])
                || !IsAsciiDigit(monthFolderName[1])
                || !IsAsciiDigit(monthFolderName[2])
                || !IsAsciiDigit(monthFolderName[3])
                || !IsAsciiDigit(monthFolderName[5])
                || !IsAsciiDigit(monthFolderName[6]))
            {
                return false;
            }

            int parsedYear =
                (monthFolderName[0] - '0') * 1000
                + (monthFolderName[1] - '0') * 100
                + (monthFolderName[2] - '0') * 10
                + (monthFolderName[3] - '0');
            int parsedMonth = (monthFolderName[5] - '0') * 10 + (monthFolderName[6] - '0');

            if (parsedYear < 1 || parsedYear > 9999 || parsedMonth < 1 || parsedMonth > 12)
            {
                return false;
            }

            year = parsedYear;
            month = parsedMonth;
            return true;
        }

        /// <summary>
        /// 判断目录名是否为合法的 yyyy-MM 月份目录名。
        /// </summary>
        public static bool IsValidMonthFolderName(string monthFolderName)
        {
            int unusedYear;
            int unusedMonth;
            return TryParseMonthFolder(monthFolderName, out unusedYear, out unusedMonth);
        }

        /// <summary>
        /// 从月份目录名（yyyy-MM）与文件名（MMdd_原名）严格解析编码日期（本地时间 00:00:00）。
        /// 文件夹月份与文件名前缀月份必须一致，且年/月/日必须构成合法公历日期；任一不符返回 false。
        /// </summary>
        public static bool TryParseEncodedDate(string monthFolderName, string fileName, out DateTime encodedDate)
        {
            encodedDate = DateTime.MinValue;

            int folderYear;
            int folderMonth;
            if (!TryParseMonthFolder(monthFolderName, out folderYear, out folderMonth))
            {
                return false;
            }

            if (string.IsNullOrEmpty(fileName) || fileName.Length <= 5)
            {
                return false;
            }

            if (fileName.IndexOfAny(PathSeparators) >= 0)
            {
                return false;
            }

            if (fileName[4] != '_'
                || !IsAsciiDigit(fileName[0])
                || !IsAsciiDigit(fileName[1])
                || !IsAsciiDigit(fileName[2])
                || !IsAsciiDigit(fileName[3]))
            {
                return false;
            }

            int prefixMonth = (fileName[0] - '0') * 10 + (fileName[1] - '0');
            int prefixDay = (fileName[2] - '0') * 10 + (fileName[3] - '0');

            if (prefixMonth != folderMonth)
            {
                return false;
            }

            int daysInMonth = DateTime.DaysInMonth(folderYear, folderMonth);
            if (prefixDay < 1 || prefixDay > daysInMonth)
            {
                return false;
            }

            encodedDate = new DateTime(folderYear, folderMonth, prefixDay, 0, 0, 0, DateTimeKind.Local);
            return true;
        }

        /// <summary>
        /// 从相对路径段（严格 3 段：{学科}\{yyyy-MM}\{MMdd_原名}）解析编码日期。
        /// </summary>
        public static bool TryParseEncodedDate(string[] relativeSegments, out DateTime encodedDate)
        {
            encodedDate = DateTime.MinValue;
            if (relativeSegments == null || relativeSegments.Length != 3)
            {
                return false;
            }

            if (ShouldSkipSubjectDirectory(relativeSegments[0]))
            {
                return false;
            }

            return TryParseEncodedDate(relativeSegments[1], relativeSegments[2], out encodedDate);
        }

        /// <summary>
        /// 从相对于库根的路径字符串（严格 3 段：{学科}/{yyyy-MM}/{MMdd_原名}）解析编码日期。
        /// </summary>
        public static bool TryParseEncodedDateFromRelativePath(string relativePath, out DateTime encodedDate)
        {
            encodedDate = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                return false;
            }

            if (relativePath.EndsWith("\\", StringComparison.Ordinal) || relativePath.EndsWith("/", StringComparison.Ordinal))
            {
                return false;
            }

            string trimmed = relativePath.TrimStart(PathSeparators);
            if (string.IsNullOrEmpty(trimmed))
            {
                return false;
            }

            string[] segments = trimmed.Split(PathSeparators, StringSplitOptions.None);
            return TryParseEncodedDate(segments, out encodedDate);
        }

        /// <summary>
        /// 判断文件当前 LastWriteTime 的日期部分是否与编码日期不同；仅不同才需要修复（相同则跳过以保证幂等）。
        /// </summary>
        public static bool NeedsRepair(DateTime currentLastWriteTime, DateTime encodedDate)
        {
            return currentLastWriteTime.Date != encodedDate.Date;
        }

        /// <summary>
        /// 构造编码日期当天本地时间 00:00:00 的时间戳。
        /// </summary>
        public static DateTime BuildLocalMidnight(DateTime encodedDate)
        {
            return new DateTime(encodedDate.Year, encodedDate.Month, encodedDate.Day, 0, 0, 0, DateTimeKind.Local);
        }

        private static bool IsAsciiDigit(char ch)
        {
            return ch >= '0' && ch <= '9';
        }
    }
}
