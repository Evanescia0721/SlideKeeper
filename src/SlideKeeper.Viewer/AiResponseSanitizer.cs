using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 直连版响应清洗（v1.6.4 Neon 复审修复）：与中转版服务端 sanitizeResponse
    /// 逐项对齐。模型返回的 JSON 先在这里过一遍——强制 type 等于本次请求的动作、
    /// 清掉 Markdown/LaTeX 残留、追问按 wantSuggestions 清洗裁剪、quiz 的
    /// answerIndex 允许字符串数字——清洗后仍不合契约就返回 null（调用方判失败），
    /// 绝不把原始脏 JSON 灌进面板和缓存。
    /// </summary>
    internal static class AiResponseSanitizer
    {
        private const int MaxSuggestionLength = 15;
        private const int MaxSuggestions = 3;

        private static readonly Regex BoldRegex = new Regex(@"\*\*", RegexOptions.Compiled);
        private static readonly Regex HeadingRegex = new Regex(@"^[ \t]*#+\s*", RegexOptions.Compiled | RegexOptions.Multiline);
        private static readonly Regex FracRegex = new Regex(@"\\frac\s*\{([^{}]*)\}\s*\{([^{}]*)\}", RegexOptions.Compiled);
        private static readonly Regex LatexRegex = new Regex(
            @"\\(pi|omega|times|div|sqrt|leq|geq|approx|alpha|beta|theta|Delta)(?![a-zA-Z])",
            RegexOptions.Compiled);
        private static readonly Regex IntegerRegex = new Regex(@"^-?\d+$", RegexOptions.Compiled);

        private static readonly Dictionary<string, string> LatexMap = new Dictionary<string, string>
        {
            { "pi", "π" },
            { "omega", "ω" },
            { "times", "×" },
            { "div", "÷" },
            { "sqrt", "√" },
            { "leq", "≤" },
            { "geq", "≥" },
            { "approx", "≈" },
            { "alpha", "α" },
            { "beta", "β" },
            { "theta", "θ" },
            { "Delta", "△" }
        };

        // 追问首尾要剥掉的标点（与服务端 EDGE_PUNCT_RE 同集合）
        private static readonly char[] EdgePunctChars =
            " \t\"'“”‘’「」『』《》〈〉、，,。.；;：:！!？?·•-—–…~～*#`".ToCharArray();

        /// <summary>清洗成功返回规范 JSON；任何契约不合返回 null。</summary>
        public static string Sanitize(string json, string actionKey, bool wantSuggestions)
        {
            if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(actionKey))
            {
                return null;
            }

            RawResponseDto raw;
            try
            {
                using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    var serializer = new DataContractJsonSerializer(typeof(RawResponseDto));
                    raw = serializer.ReadObject(ms) as RawResponseDto;
                }
            }
            catch
            {
                return null;
            }

            if (raw == null)
            {
                return null;
            }

            var clean = new CleanResponseDto { Type = actionKey };
            try
            {
                switch (actionKey)
                {
                    case "explain":
                        clean.Paragraphs = RequireCleanList(raw.Paragraphs);
                        if (clean.Paragraphs == null)
                        {
                            return null;
                        }

                        break;
                    case "hint":
                        clean.Step1 = CleanNonBlank(raw.Step1);
                        clean.Step2 = CleanNonBlank(raw.Step2);
                        clean.Conclusion = CleanNonBlank(raw.Conclusion);
                        if (clean.Step1 == null || clean.Step2 == null || clean.Conclusion == null)
                        {
                            return null;
                        }

                        break;
                    case "quiz":
                        clean.Questions = CleanQuestions(raw.Questions);
                        if (clean.Questions == null)
                        {
                            return null;
                        }

                        break;
                    case "keypoints":
                        clean.Points = RequireCleanList(raw.Points);
                        if (clean.Points == null)
                        {
                            return null;
                        }

                        if (raw.Pitfalls != null)
                        {
                            clean.Pitfalls = CleanPitfalls(raw.Pitfalls);
                            if (clean.Pitfalls == null)
                            {
                                return null;
                            }
                        }

                        break;
                    case "freeask":
                        clean.Paragraphs = CleanFreeAskParagraphs(raw.Paragraphs);
                        if (clean.Paragraphs == null)
                        {
                            return null;
                        }

                        string takeaway = CleanNonBlank(raw.Takeaway);
                        if (takeaway != null)
                        {
                            clean.Takeaway = takeaway;
                        }

                        break;
                    default:
                        return null;
                }
            }
            catch
            {
                return null;
            }

            clean.SuggestedFollowUps = CleanSuggestions(raw.SuggestedFollowUps, wantSuggestions);

            try
            {
                using (var ms = new MemoryStream())
                {
                    var serializer = new DataContractJsonSerializer(typeof(CleanResponseDto));
                    serializer.WriteObject(ms, clean);
                    return Encoding.UTF8.GetString(ms.ToArray());
                }
            }
            catch
            {
                return null;
            }
        }

        internal static string SanitizeText(string value)
        {
            if (value == null)
            {
                return null;
            }

            try
            {
                string text = BoldRegex.Replace(value, string.Empty);
                text = text.Replace("`", string.Empty);
                text = HeadingRegex.Replace(text, string.Empty);
                text = text.Replace("$", string.Empty);
                text = FracRegex.Replace(text, "($1)/($2)");
                text = LatexRegex.Replace(text, match =>
                {
                    string replacement;
                    return LatexMap.TryGetValue(match.Groups[1].Value, out replacement)
                        ? replacement
                        : match.Value;
                });
                return text;
            }
            catch
            {
                return value;
            }
        }

        private static string CleanNonBlank(object value)
        {
            string text = value as string;
            if (text == null)
            {
                return null;
            }

            string cleaned = SanitizeText(text).Trim();
            return cleaned.Length > 0 ? cleaned : null;
        }

        private static List<string> RequireCleanList(List<object> items)
        {
            if (items == null || items.Count == 0)
            {
                return null;
            }

            var result = new List<string>();
            foreach (object item in items)
            {
                string cleaned = CleanNonBlank(item);
                if (cleaned == null)
                {
                    return null;
                }

                result.Add(cleaned);
            }

            return result;
        }

        private static List<string> CleanFreeAskParagraphs(List<object> items)
        {
            if (items == null)
            {
                return null;
            }

            var result = new List<string>();
            foreach (object item in items)
            {
                string text = item as string;
                if (text == null)
                {
                    continue;
                }

                string cleaned = SanitizeText(text).Trim();
                if (cleaned.Length > 0)
                {
                    result.Add(cleaned);
                }
            }

            return result.Count > 0 ? result : null;
        }

        private static List<string> CleanPitfalls(List<object> items)
        {
            var result = new List<string>();
            foreach (object item in items)
            {
                if (!(item is string))
                {
                    return null;
                }

                string cleaned = SanitizeText((string)item).Trim();
                if (cleaned.Length > 0)
                {
                    result.Add(cleaned);
                }
            }

            return result;
        }

        private static List<CleanQuizQuestionDto> CleanQuestions(List<RawQuizQuestionDto> questions)
        {
            if (questions == null || questions.Count == 0)
            {
                return null;
            }

            var result = new List<CleanQuizQuestionDto>();
            foreach (RawQuizQuestionDto question in questions)
            {
                if (question == null)
                {
                    return null;
                }

                string stem = CleanNonBlank(question.Stem);
                if (stem == null)
                {
                    return null;
                }

                List<string> options = RequireCleanList(question.Options);
                if (options == null || options.Count < 2 || options.Count > 26)
                {
                    return null;
                }

                int answerIndex;
                if (!TryCoerceAnswerIndex(question.AnswerIndex, out answerIndex)
                    || answerIndex < 0
                    || answerIndex >= options.Count)
                {
                    return null;
                }

                string explain = CleanNonBlank(question.Explain);
                if (explain == null)
                {
                    return null;
                }

                result.Add(new CleanQuizQuestionDto
                {
                    Stem = stem,
                    Options = options,
                    AnswerIndex = answerIndex,
                    Explain = explain
                });
            }

            return result;
        }

        private static bool TryCoerceAnswerIndex(object value, out int answerIndex)
        {
            answerIndex = 0;
            if (value is int)
            {
                answerIndex = (int)value;
                return true;
            }

            if (value is long)
            {
                long l = (long)value;
                if (l < int.MinValue || l > int.MaxValue)
                {
                    return false;
                }

                answerIndex = (int)l;
                return true;
            }

            if (value is double)
            {
                double d = (double)value;
                if (d != Math.Floor(d) || d < int.MinValue || d > int.MaxValue)
                {
                    return false;
                }

                answerIndex = (int)d;
                return true;
            }

            string text = value as string;
            if (text != null && IntegerRegex.IsMatch(text.Trim()))
            {
                return int.TryParse(text.Trim(), out answerIndex);
            }

            return false;
        }

        private static List<string> CleanSuggestions(List<object> items, bool wantSuggestions)
        {
            var result = new List<string>();
            if (!wantSuggestions || items == null)
            {
                return result;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (object item in items)
            {
                string text = item as string;
                if (text == null)
                {
                    continue;
                }

                string cleaned = SanitizeText(text).Trim().Trim(EdgePunctChars);
                if (cleaned.Length == 0)
                {
                    continue;
                }

                if (cleaned.Length > MaxSuggestionLength)
                {
                    cleaned = cleaned.Substring(0, MaxSuggestionLength).Trim(EdgePunctChars);
                }

                if (cleaned.Length == 0 || !seen.Add(cleaned))
                {
                    continue;
                }

                result.Add(cleaned);
                if (result.Count >= MaxSuggestions)
                {
                    break;
                }
            }

            return result;
        }

        [DataContract]
        private sealed class RawResponseDto
        {
            [DataMember(Name = "type")]
            public string Type { get; set; }

            [DataMember(Name = "paragraphs")]
            public List<object> Paragraphs { get; set; }

            [DataMember(Name = "step1")]
            public string Step1 { get; set; }

            [DataMember(Name = "step2")]
            public string Step2 { get; set; }

            [DataMember(Name = "conclusion")]
            public string Conclusion { get; set; }

            [DataMember(Name = "questions")]
            public List<RawQuizQuestionDto> Questions { get; set; }

            [DataMember(Name = "points")]
            public List<object> Points { get; set; }

            [DataMember(Name = "pitfalls")]
            public List<object> Pitfalls { get; set; }

            [DataMember(Name = "takeaway")]
            public string Takeaway { get; set; }

            [DataMember(Name = "suggestedFollowUps")]
            public List<object> SuggestedFollowUps { get; set; }
        }

        [DataContract]
        private sealed class RawQuizQuestionDto
        {
            [DataMember(Name = "stem")]
            public string Stem { get; set; }

            [DataMember(Name = "options")]
            public List<object> Options { get; set; }

            [DataMember(Name = "answerIndex")]
            public object AnswerIndex { get; set; }

            [DataMember(Name = "explain")]
            public string Explain { get; set; }
        }

        [DataContract]
        private sealed class CleanResponseDto
        {
            [DataMember(Name = "type", Order = 1, EmitDefaultValue = false)]
            public string Type { get; set; }

            [DataMember(Name = "paragraphs", Order = 2, EmitDefaultValue = false)]
            public List<string> Paragraphs { get; set; }

            [DataMember(Name = "step1", Order = 3, EmitDefaultValue = false)]
            public string Step1 { get; set; }

            [DataMember(Name = "step2", Order = 4, EmitDefaultValue = false)]
            public string Step2 { get; set; }

            [DataMember(Name = "conclusion", Order = 5, EmitDefaultValue = false)]
            public string Conclusion { get; set; }

            [DataMember(Name = "questions", Order = 6, EmitDefaultValue = false)]
            public List<CleanQuizQuestionDto> Questions { get; set; }

            [DataMember(Name = "points", Order = 7, EmitDefaultValue = false)]
            public List<string> Points { get; set; }

            [DataMember(Name = "pitfalls", Order = 8, EmitDefaultValue = false)]
            public List<string> Pitfalls { get; set; }

            [DataMember(Name = "takeaway", Order = 9, EmitDefaultValue = false)]
            public string Takeaway { get; set; }

            [DataMember(Name = "suggestedFollowUps", Order = 10, EmitDefaultValue = false)]
            public List<string> SuggestedFollowUps { get; set; }
        }

        [DataContract]
        private sealed class CleanQuizQuestionDto
        {
            [DataMember(Name = "stem", Order = 1, EmitDefaultValue = false)]
            public string Stem { get; set; }

            [DataMember(Name = "options", Order = 2, EmitDefaultValue = false)]
            public List<string> Options { get; set; }

            [DataMember(Name = "answerIndex", Order = 3)]
            public int AnswerIndex { get; set; }

            [DataMember(Name = "explain", Order = 4, EmitDefaultValue = false)]
            public string Explain { get; set; }
        }
    }
}
