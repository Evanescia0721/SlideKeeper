// 实现课件文件名预处理、三级分类匹配（显式科目锁定 / 关键词最优匹配 / 兜底未归类）、答案识别及目标路径生成
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core
{
    public class ClassifierEngine
    {
        public const string UnclassifiedSubject = "其他-未归类";
        public const int MaxDestinationPathLength = 240;

        private static readonly DateTime MinValidFileTime = new DateTime(2000, 1, 1, 0, 0, 0);
        private static readonly string[] ExplicitSubjectNames = new[]
        {
            "语文", "数学", "英语", "物理", "化学", "生物", "历史", "地理", "政治"
        };
        private static readonly Regex LeadingDateRegex = new Regex(
            @"^(\d{4}-\d{2}-\d{2}[_-]?|\d{4}_|\d{8}[_-]?|\d{4}-)",
            RegexOptions.CultureInvariant);

        private struct IndexedKeyword
        {
            public IndexedKeyword(int subjectIndex, string lowerKeyword, int originalLength)
            {
                SubjectIndex = subjectIndex;
                LowerKeyword = lowerKeyword;
                OriginalLength = originalLength;
            }

            public int SubjectIndex { get; private set; }
            public string LowerKeyword { get; private set; }
            public int OriginalLength { get; private set; }
        }

        private readonly RulesConfig _rules;
        private readonly List<string> _indexedSubjectNames;
        private readonly Dictionary<char, List<IndexedKeyword>> _keywordsByFirstChar;

        public ClassifierEngine(RulesConfig rules, List<ScheduleSlot> schedule)
        {
            _rules = rules ?? new RulesConfig();
            BuildKeywordIndex(_rules, out _indexedSubjectNames, out _keywordsByFirstChar);
        }

        internal int IndexedFirstCharBucketCount
        {
            get { return _keywordsByFirstChar.Count; }
        }

        public string Classify(string fileName, DateTime fileTime, DateTime now)
        {
            return ClassifyFileName(fileName);
        }

        public string Classify(string fileName, DateTime creationTime, DateTime lastWriteTime, DateTime now)
        {
            return ClassifyFileName(fileName);
        }

        /// <summary>
        /// 仅基于文件名进行三级分类预判（显式学科锁定 / 关键词匹配 / 兜底未归类），不使用时间或课表上下文。
        /// </summary>
        public string ClassifyByFileName(string fileName)
        {
            return ClassifyFileName(fileName);
        }

        /// <summary>
        /// 对入队归档的文件进行分类：优先执行文件名显式前缀与关键词匹配；
        /// 仅当文件名命中“其他”时才安全提取前 256KB 正文片段作为关键词兜底。
        /// </summary>
        public string ClassifyWithContentFallback(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return UnclassifiedSubject;
            }

            string fileName = Path.GetFileName(filePath);
            string byName = ClassifyFileName(fileName);
            if (!string.Equals(byName, UnclassifiedSubject, StringComparison.Ordinal))
            {
                return byName;
            }

            string previewText = SlideContentExtractor.ExtractPreviewText(filePath);
            if (string.IsNullOrWhiteSpace(previewText))
            {
                return UnclassifiedSubject;
            }

            string keywordSubject = ClassifyByKeywords(previewText);
            return keywordSubject ?? UnclassifiedSubject;
        }

        /// <summary>
        /// 判断分类结果是否属于真实学科/类目（非空且非兜底「其他-未归类」）。
        /// </summary>
        public static bool IsClassifiedSubject(string subject)
        {
            return !string.IsNullOrWhiteSpace(subject)
                && !string.Equals(subject.Trim(), UnclassifiedSubject, StringComparison.Ordinal);
        }

        private string ClassifyFileName(string fileName)
        {
            string matchText = PreprocessFileName(fileName);
            if (string.IsNullOrEmpty(matchText))
            {
                return UnclassifiedSubject;
            }

            // 第一优先级：显式科目锁定（九大学科全称出现即锁定，多个时取最靠前者）
            string explicitSubject = TryMatchExplicitSubject(matchText);
            if (explicitSubject != null)
            {
                return explicitSubject;
            }

            // 第二优先级：关键词匹配（最长命中长度优先，其次命中词数，再按类目顺序取先）
            string keywordSubject = ClassifyByKeywords(matchText);
            if (keywordSubject != null)
            {
                return keywordSubject;
            }

            // 第三优先级：兜底未归类（阶段8移除课表猜科目）
            return UnclassifiedSubject;
        }

        // 时间基准统一为 LastWriteTime；仅当 LastWriteTime 早于 2000-01-01 无效时回退有效 CreationTime；晚于 now 钳制为 now
        public static DateTime ResolveEffectiveFileTime(DateTime creationTime, DateTime lastWriteTime, DateTime now)
        {
            DateTime chosen;
            if (lastWriteTime >= MinValidFileTime)
            {
                chosen = lastWriteTime;
            }
            else if (creationTime >= MinValidFileTime)
            {
                chosen = creationTime;
            }
            else
            {
                return DateTime.MinValue;
            }

            return chosen > now ? now : chosen;
        }

        public bool IsAnswerFile(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName) || _rules.AnswerKeywords == null)
            {
                return false;
            }

            string lowerName = Path.GetFileName(fileName).ToLowerInvariant();
            for (int i = 0; i < _rules.AnswerKeywords.Count; i++)
            {
                string kw = _rules.AnswerKeywords[i];
                if (string.IsNullOrWhiteSpace(kw))
                {
                    continue;
                }

                if (lowerName.Contains(kw.Trim().ToLowerInvariant()))
                {
                    return true;
                }
            }

            return false;
        }

        public string BuildDestinationPath(string libraryRoot, string subject, string fileName, DateTime fileTime)
        {
            string safeRoot = libraryRoot ?? string.Empty;
            string safeSubject = string.IsNullOrWhiteSpace(subject) ? UnclassifiedSubject : subject.Trim();
            string cleanFileName = Path.GetFileName(fileName ?? string.Empty);
            DateTime effectiveTime = fileTime >= MinValidFileTime ? fileTime : DateTime.Now;

            string monthDir = effectiveTime.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            string destDir = Path.Combine(safeRoot, safeSubject, monthDir);

            Match leadingMatch = LeadingDateRegex.Match(cleanFileName);
            string datePrefix;
            string targetFileName;

            if (leadingMatch.Success)
            {
                targetFileName = cleanFileName;
                datePrefix = leadingMatch.Value;
            }
            else
            {
                datePrefix = effectiveTime.ToString("MMdd", CultureInfo.InvariantCulture) + "_";
                targetFileName = datePrefix + cleanFileName;
            }

            string fullPath = Path.Combine(destDir, targetFileName);
            if (fullPath.Length <= MaxDestinationPathLength)
            {
                return fullPath;
            }

            return TruncateDestinationPath(destDir, targetFileName, datePrefix, fullPath.Length);
        }

        internal static string PreprocessFileName(string fileName)
        {
            string stem = ExtractStem(fileName);
            if (string.IsNullOrEmpty(stem))
            {
                return string.Empty;
            }

            // 1. 剥除所有圆括号片段：半角 (...) 与全角 （...），括号不嵌套
            var withoutParens = new StringBuilder(stem.Length);
            for (int i = 0; i < stem.Length; i++)
            {
                char ch = stem[i];
                if (ch == '(')
                {
                    int closeIdx = stem.IndexOf(')', i + 1);
                    if (closeIdx >= 0)
                    {
                        i = closeIdx;
                        continue;
                    }
                }
                else if (ch == '（')
                {
                    int closeIdx = stem.IndexOf('）', i + 1);
                    if (closeIdx >= 0)
                    {
                        i = closeIdx;
                        continue;
                    }
                }

                withoutParens.Append(ch);
            }

            string strippedParens = withoutParens.ToString();

            // 2. 剥除开头连续的非字母、非数字、非汉字字符（乱码/符号前缀）
            int startIdx = 0;
            while (startIdx < strippedParens.Length && !char.IsLetterOrDigit(strippedParens[startIdx]))
            {
                startIdx++;
            }

            if (startIdx >= strippedParens.Length)
            {
                return string.Empty;
            }

            // 3. 去除多余空白（合并连续空白为单个空格并裁剪首尾）
            var normalized = new StringBuilder(strippedParens.Length - startIdx);
            bool lastWasWhitespace = false;
            for (int i = startIdx; i < strippedParens.Length; i++)
            {
                char ch = strippedParens[i];
                if (char.IsWhiteSpace(ch))
                {
                    if (!lastWasWhitespace && normalized.Length > 0)
                    {
                        normalized.Append(' ');
                        lastWasWhitespace = true;
                    }
                }
                else
                {
                    normalized.Append(ch);
                    lastWasWhitespace = false;
                }
            }

            if (normalized.Length > 0 && normalized[normalized.Length - 1] == ' ')
            {
                normalized.Length--;
            }

            return normalized.ToString();
        }

        private static string ExtractStem(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return string.Empty;
            }

            string clean = fileName.Trim();
            int sepIndex = clean.LastIndexOfAny(new[] { '\\', '/' });
            if (sepIndex >= 0)
            {
                clean = clean.Substring(sepIndex + 1);
            }

            int dotIndex = clean.LastIndexOf('.');
            if (dotIndex >= 0)
            {
                string extCandidate = clean.Substring(dotIndex + 1);
                if (IsExtensionSegment(extCandidate))
                {
                    return clean.Substring(0, dotIndex);
                }
            }

            return clean;
        }

        private static bool IsExtensionSegment(string segment)
        {
            if (string.IsNullOrEmpty(segment) || segment.Length > 12)
            {
                return false;
            }

            for (int i = 0; i < segment.Length; i++)
            {
                char ch = segment[i];
                bool isAsciiAlnum = (ch >= 'a' && ch <= 'z')
                    || (ch >= 'A' && ch <= 'Z')
                    || (ch >= '0' && ch <= '9');
                if (!isAsciiAlnum)
                {
                    return false;
                }
            }

            return true;
        }

        private static string TryMatchExplicitSubject(string matchText)
        {
            if (string.IsNullOrEmpty(matchText))
            {
                return null;
            }

            string bestSubject = null;
            int earliestIndex = int.MaxValue;

            for (int i = 0; i < ExplicitSubjectNames.Length; i++)
            {
                string subject = ExplicitSubjectNames[i];
                int idx = matchText.IndexOf(subject, StringComparison.Ordinal);
                if (idx >= 0 && idx < earliestIndex)
                {
                    earliestIndex = idx;
                    bestSubject = subject;
                }
            }

            return bestSubject;
        }

        private static void BuildKeywordIndex(
            RulesConfig rules,
            out List<string> subjectNames,
            out Dictionary<char, List<IndexedKeyword>> keywordsByFirstChar)
        {
            subjectNames = new List<string>();
            keywordsByFirstChar = new Dictionary<char, List<IndexedKeyword>>();

            if (rules == null || rules.Subjects == null)
            {
                return;
            }

            for (int i = 0; i < rules.Subjects.Count; i++)
            {
                SubjectRule rule = rules.Subjects[i];
                if (rule == null || string.IsNullOrWhiteSpace(rule.Name) || rule.Keywords == null)
                {
                    continue;
                }

                int subjectIndex = subjectNames.Count;
                subjectNames.Add(rule.Name.Trim());
                var seenKeywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int j = 0; j < rule.Keywords.Count; j++)
                {
                    string rawKeyword = rule.Keywords[j];
                    if (string.IsNullOrWhiteSpace(rawKeyword))
                    {
                        continue;
                    }

                    string trimmedKeyword = rawKeyword.Trim();
                    if (!seenKeywords.Add(trimmedKeyword))
                    {
                        continue;
                    }

                    string lowerKeyword = trimmedKeyword.ToLowerInvariant();
                    if (lowerKeyword.Length == 0)
                    {
                        continue;
                    }

                    char firstChar = lowerKeyword[0];
                    List<IndexedKeyword> bucket;
                    if (!keywordsByFirstChar.TryGetValue(firstChar, out bucket))
                    {
                        bucket = new List<IndexedKeyword>();
                        keywordsByFirstChar[firstChar] = bucket;
                    }

                    bucket.Add(new IndexedKeyword(subjectIndex, lowerKeyword, trimmedKeyword.Length));
                }
            }
        }

        internal string ClassifyByKeywords(string matchText)
        {
            if (string.IsNullOrEmpty(matchText)
                || _indexedSubjectNames.Count == 0
                || _keywordsByFirstChar.Count == 0)
            {
                return null;
            }

            string lowerMatchText = matchText.ToLowerInvariant();
            int subjectCount = _indexedSubjectNames.Count;
            int[] subjectMaxLen = new int[subjectCount];
            int[] subjectHitCount = new int[subjectCount];
            bool anyHit = false;

            HashSet<char> seenLongChars = lowerMatchText.Length > 64 ? new HashSet<char>() : null;

            for (int pos = 0; pos < lowerMatchText.Length; pos++)
            {
                char ch = lowerMatchText[pos];
                if (IsCharAlreadyChecked(lowerMatchText, pos, ch, seenLongChars))
                {
                    continue;
                }

                List<IndexedKeyword> bucket;
                if (!_keywordsByFirstChar.TryGetValue(ch, out bucket))
                {
                    continue;
                }

                for (int j = 0; j < bucket.Count; j++)
                {
                    IndexedKeyword entry = bucket[j];
                    if (pos + entry.LowerKeyword.Length > lowerMatchText.Length)
                    {
                        continue;
                    }

                    bool matched = entry.LowerKeyword.Length == 1
                        || lowerMatchText.IndexOf(entry.LowerKeyword, pos, StringComparison.Ordinal) >= 0;
                    if (matched)
                    {
                        anyHit = true;
                        int subjectIdx = entry.SubjectIndex;
                        subjectHitCount[subjectIdx]++;
                        if (entry.OriginalLength > subjectMaxLen[subjectIdx])
                        {
                            subjectMaxLen[subjectIdx] = entry.OriginalLength;
                        }
                    }
                }
            }

            if (!anyHit)
            {
                return null;
            }

            string bestSubject = null;
            int bestMaxLen = 0;
            int bestHitCount = 0;

            for (int s = 0; s < subjectCount; s++)
            {
                int categoryHitCount = subjectHitCount[s];
                if (categoryHitCount == 0)
                {
                    continue;
                }

                int categoryMaxLen = subjectMaxLen[s];
                if (bestSubject == null
                    || categoryMaxLen > bestMaxLen
                    || (categoryMaxLen == bestMaxLen && categoryHitCount > bestHitCount))
                {
                    bestMaxLen = categoryMaxLen;
                    bestHitCount = categoryHitCount;
                    bestSubject = _indexedSubjectNames[s];
                }
            }

            return bestSubject;
        }

        private static bool IsCharAlreadyChecked(string text, int currentPos, char ch, HashSet<char> seenSet)
        {
            if (seenSet != null)
            {
                return !seenSet.Add(ch);
            }

            for (int k = 0; k < currentPos; k++)
            {
                if (text[k] == ch)
                {
                    return true;
                }
            }

            return false;
        }

        private static string TruncateDestinationPath(string destDir, string targetFileName, string datePrefix, int originalLength)
        {
            string ext = Path.GetExtension(targetFileName);
            string nameWithoutExt = Path.GetFileNameWithoutExtension(targetFileName);
            string preservedPrefix = datePrefix.Length <= nameWithoutExt.Length
                ? nameWithoutExt.Substring(0, datePrefix.Length)
                : nameWithoutExt;
            string body = nameWithoutExt.Substring(preservedPrefix.Length);

            // 直接基于 Path.Combine(destDir, ...) 的实际长度计算预算，避免不同运行时对空文件名拼接分隔符的差异
            string minFileName = preservedPrefix + ext;
            int fixedPathLen = string.IsNullOrEmpty(minFileName)
                ? Path.Combine(destDir, "x").Length - 1
                : Path.Combine(destDir, minFileName).Length;
            int maxBodyLen = MaxDestinationPathLength - fixedPathLen;

            string trimmedPrefix = preservedPrefix;
            string trimmedBody = string.Empty;
            string finalFileName;

            if (maxBodyLen >= 0)
            {
                trimmedBody = TrimStringSafely(body, maxBodyLen);
                finalFileName = trimmedPrefix + trimmedBody + ext;
            }
            else
            {
                // 目录本身过长时，尽力保留扩展名并裁剪前缀
                int extPathLen = string.IsNullOrEmpty(ext)
                    ? Path.Combine(destDir, "x").Length - 1
                    : Path.Combine(destDir, ext).Length;
                int allowedPrefixLen = Math.Max(0, MaxDestinationPathLength - extPathLen);
                trimmedPrefix = TrimStringSafely(preservedPrefix, allowedPrefixLen);
                finalFileName = trimmedPrefix + ext;
            }

            string result = Path.Combine(destDir, finalFileName);

            // 校验最终拼接后的实际路径长度，若仍超出上限则按实际差值补裁
            while (result.Length > MaxDestinationPathLength && trimmedBody.Length > 0)
            {
                int excess = result.Length - MaxDestinationPathLength;
                trimmedBody = TrimStringSafely(trimmedBody, Math.Max(0, trimmedBody.Length - excess));
                finalFileName = trimmedPrefix + trimmedBody + ext;
                result = Path.Combine(destDir, finalFileName);
            }

            while (result.Length > MaxDestinationPathLength && trimmedPrefix.Length > 0)
            {
                int excess = result.Length - MaxDestinationPathLength;
                trimmedPrefix = TrimStringSafely(trimmedPrefix, Math.Max(0, trimmedPrefix.Length - excess));
                finalFileName = trimmedPrefix + ext;
                result = Path.Combine(destDir, finalFileName);
            }

            Trace.TraceWarning(string.Format(
                CultureInfo.InvariantCulture,
                "ClassifierEngine 目标路径超长({0} > {1})，已截断文件名主体: {2}",
                originalLength,
                MaxDestinationPathLength,
                result));
            return result;
        }

        private static string TrimStringSafely(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text) || maxLength <= 0)
            {
                return string.Empty;
            }

            if (text.Length <= maxLength)
            {
                return text;
            }

            int cut = maxLength;
            if (cut > 0 && char.IsHighSurrogate(text[cut - 1]))
            {
                cut--;
            }

            return cut > 0 ? text.Substring(0, cut) : string.Empty;
        }
    }
}
