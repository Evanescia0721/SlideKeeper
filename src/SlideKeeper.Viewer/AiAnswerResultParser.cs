using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SlideKeeper.Viewer
{
    public enum AiParsedResultKind
    {
        Failed = 0,
        Explain = 1,
        Hint = 2,
        Quiz = 3,
        KeyPoints = 4,
        FreeAsk = 5
    }

    public sealed class AiQuizQuestion
    {
        public AiQuizQuestion(string stem, IReadOnlyList<string> options, int answerIndex, string explain)
        {
            Stem = stem ?? string.Empty;
            Options = options ?? new List<string>().AsReadOnly();
            AnswerIndex = answerIndex;
            Explain = explain ?? string.Empty;
        }

        public string Stem { get; private set; }
        public IReadOnlyList<string> Options { get; private set; }
        public int AnswerIndex { get; private set; }
        public string Explain { get; private set; }
    }

    public sealed class AiAnswerParsedResult
    {
        private static readonly IReadOnlyList<string> EmptyStrings = new List<string>().AsReadOnly();
        private static readonly IReadOnlyList<AiQuizQuestion> EmptyQuestions = new List<AiQuizQuestion>().AsReadOnly();

        private AiAnswerParsedResult()
        {
            Paragraphs = EmptyStrings;
            Takeaway = string.Empty;
            SuggestedFollowUps = EmptyStrings;
            HintStep1 = string.Empty;
            HintStep2 = string.Empty;
            HintConclusion = string.Empty;
            Questions = EmptyQuestions;
            KeyPoints = EmptyStrings;
            Pitfalls = EmptyStrings;
            FailureReason = string.Empty;
        }

        public AiParsedResultKind Kind { get; private set; }
        public bool IsSuccess
        {
            get { return Kind != AiParsedResultKind.Failed; }
        }

        public string FailureReason { get; private set; }
        public IReadOnlyList<string> Paragraphs { get; private set; }
        public string Takeaway { get; private set; }
        public IReadOnlyList<string> SuggestedFollowUps { get; private set; }
        public string HintStep1 { get; private set; }
        public string HintStep2 { get; private set; }
        public string HintConclusion { get; private set; }
        public IReadOnlyList<AiQuizQuestion> Questions { get; private set; }
        public IReadOnlyList<string> KeyPoints { get; private set; }
        public IReadOnlyList<string> Pitfalls { get; private set; }

        public static AiAnswerParsedResult Explain(IList<string> paragraphs)
        {
            return new AiAnswerParsedResult
            {
                Kind = AiParsedResultKind.Explain,
                Paragraphs = new List<string>(paragraphs).AsReadOnly()
            };
        }

        public static AiAnswerParsedResult FreeAsk(IList<string> paragraphs, string takeaway = null)
        {
            return new AiAnswerParsedResult
            {
                Kind = AiParsedResultKind.FreeAsk,
                Paragraphs = new List<string>(paragraphs).AsReadOnly(),
                Takeaway = string.IsNullOrWhiteSpace(takeaway) ? string.Empty : takeaway.Trim()
            };
        }

        public static AiAnswerParsedResult Hint(string step1, string step2, string conclusion)
        {
            return new AiAnswerParsedResult
            {
                Kind = AiParsedResultKind.Hint,
                HintStep1 = step1,
                HintStep2 = step2,
                HintConclusion = conclusion
            };
        }

        public static AiAnswerParsedResult Quiz(IList<AiQuizQuestion> questions)
        {
            return new AiAnswerParsedResult
            {
                Kind = AiParsedResultKind.Quiz,
                Questions = new List<AiQuizQuestion>(questions).AsReadOnly()
            };
        }

        public static AiAnswerParsedResult KeyPointsResult(IList<string> points, IList<string> pitfalls)
        {
            return new AiAnswerParsedResult
            {
                Kind = AiParsedResultKind.KeyPoints,
                KeyPoints = new List<string>(points).AsReadOnly(),
                Pitfalls = pitfalls != null ? new List<string>(pitfalls).AsReadOnly() : EmptyStrings
            };
        }

        public static AiAnswerParsedResult Failed(string reason)
        {
            return new AiAnswerParsedResult
            {
                Kind = AiParsedResultKind.Failed,
                FailureReason = reason ?? string.Empty
            };
        }

        internal AiAnswerParsedResult WithSuggestedFollowUps(IList<string> suggestedFollowUps)
        {
            SuggestedFollowUps = suggestedFollowUps != null && suggestedFollowUps.Count > 0
                ? new List<string>(suggestedFollowUps).AsReadOnly()
                : EmptyStrings;
            return this;
        }
    }

    /// <summary>
    /// 纯逻辑 JSON 解析层：将单5 契约 ResponseJson 解析为强类型结果，任何损坏、缺字段或未知 type 一律降级返回 Failed 而不抛异常。
    /// </summary>
    public static class AiAnswerResultParser
    {
        public const int MaxSuggestedFollowUpCount = 3;
        public const int MaxSuggestedFollowUpLength = 15;

        public static AiAnswerParsedResult Parse(string responseJson)
        {
            if (string.IsNullOrWhiteSpace(responseJson))
            {
                return AiAnswerParsedResult.Failed("响应内容为空");
            }

            try
            {
                JsonNode root;
                if (!MiniJsonParser.TryParseObject(responseJson, out root) || root == null || root.ObjectValue == null)
                {
                    return AiAnswerParsedResult.Failed("JSON 格式无效");
                }

                string typeName;
                if (!TryGetNonEmptyString(root.ObjectValue, "type", out typeName))
                {
                    return AiAnswerParsedResult.Failed("缺少有效的 type 字段");
                }

                AiAnswerParsedResult parsed;
                switch (typeName)
                {
                    case "explain":
                        parsed = ParseExplain(root.ObjectValue);
                        break;
                    case "hint":
                        parsed = ParseHint(root.ObjectValue);
                        break;
                    case "quiz":
                        parsed = ParseQuiz(root.ObjectValue);
                        break;
                    case "keypoints":
                        parsed = ParseKeyPoints(root.ObjectValue);
                        break;
                    case "freeask":
                        parsed = ParseFreeAsk(root.ObjectValue);
                        break;
                    default:
                        return AiAnswerParsedResult.Failed("未知响应 type: " + typeName);
                }

                if (parsed.IsSuccess)
                {
                    parsed.WithSuggestedFollowUps(ParseSuggestedFollowUpsSafely(root.ObjectValue));
                }

                return parsed;
            }
            catch
            {
                return AiAnswerParsedResult.Failed("解析过程发生意外错误");
            }
        }

        public static string BuildFollowUpContextSummary(AiAnswerParsedResult parsed, int maxLength = 2000)
        {
            if (parsed == null || !parsed.IsSuccess || maxLength <= 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder();
            switch (parsed.Kind)
            {
                case AiParsedResultKind.Explain:
                    for (int i = 0; i < parsed.Paragraphs.Count; i++)
                    {
                        AppendLine(sb, parsed.Paragraphs[i]);
                    }
                    break;
                case AiParsedResultKind.FreeAsk:
                    for (int i = 0; i < parsed.Paragraphs.Count; i++)
                    {
                        AppendLine(sb, parsed.Paragraphs[i]);
                    }
                    AppendLine(sb, parsed.Takeaway);
                    break;
                case AiParsedResultKind.Hint:
                    AppendLine(sb, parsed.HintStep1);
                    AppendLine(sb, parsed.HintStep2);
                    AppendLine(sb, parsed.HintConclusion);
                    break;
                case AiParsedResultKind.Quiz:
                    for (int i = 0; i < parsed.Questions.Count; i++)
                    {
                        AiQuizQuestion q = parsed.Questions[i];
                        AppendLine(sb, q.Stem);
                        AppendLine(sb, q.Explain);
                    }
                    break;
                case AiParsedResultKind.KeyPoints:
                    for (int i = 0; i < parsed.KeyPoints.Count; i++)
                    {
                        AppendLine(sb, parsed.KeyPoints[i]);
                    }
                    for (int i = 0; i < parsed.Pitfalls.Count; i++)
                    {
                        AppendLine(sb, parsed.Pitfalls[i]);
                    }
                    break;
            }

            string text = sb.ToString().Trim();
            if (text.Length <= maxLength)
            {
                return text;
            }

            return text.Substring(0, maxLength);
        }

        private static void AppendLine(StringBuilder sb, string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            if (sb.Length > 0)
            {
                sb.Append('\n');
            }

            sb.Append(line.Trim());
        }

        private static AiAnswerParsedResult ParseExplain(Dictionary<string, JsonNode> obj)
        {
            List<string> paragraphs;
            if (!TryGetRequiredStringList(obj, "paragraphs", false, out paragraphs) || paragraphs.Count == 0)
            {
                return AiAnswerParsedResult.Failed("explain 缺少有效 paragraphs");
            }

            return AiAnswerParsedResult.Explain(paragraphs);
        }

        private static AiAnswerParsedResult ParseFreeAsk(Dictionary<string, JsonNode> obj)
        {
            List<string> paragraphs;
            if (!TryGetRequiredStringList(obj, "paragraphs", true, out paragraphs) || paragraphs.Count == 0)
            {
                return AiAnswerParsedResult.Failed("freeask 缺少有效 paragraphs");
            }

            string takeaway = TryGetOptionalString(obj, "takeaway");
            return AiAnswerParsedResult.FreeAsk(paragraphs, takeaway);
        }

        private static List<string> ParseSuggestedFollowUpsSafely(Dictionary<string, JsonNode> obj)
        {
            var result = new List<string>();
            if (obj == null)
            {
                return result;
            }

            try
            {
                JsonNode node;
                if (!obj.TryGetValue("suggestedFollowUps", out node)
                    || node == null
                    || node.Kind != JsonNodeKind.Array
                    || node.ArrayValue == null)
                {
                    return result;
                }

                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < node.ArrayValue.Count && result.Count < MaxSuggestedFollowUpCount; i++)
                {
                    JsonNode item = node.ArrayValue[i];
                    if (item == null || item.Kind != JsonNodeKind.String || string.IsNullOrWhiteSpace(item.StringValue))
                    {
                        continue;
                    }

                    string text = item.StringValue.Trim();
                    if (text.Length > MaxSuggestedFollowUpLength)
                    {
                        text = text.Substring(0, MaxSuggestedFollowUpLength).Trim();
                    }

                    if (string.IsNullOrEmpty(text) || !seen.Add(text))
                    {
                        continue;
                    }

                    result.Add(text);
                }

                return result;
            }
            catch
            {
                return new List<string>();
            }
        }

        private static string TryGetOptionalString(Dictionary<string, JsonNode> obj, string key)
        {
            JsonNode node;
            if (obj == null || !obj.TryGetValue(key, out node) || node == null || node.Kind != JsonNodeKind.String)
            {
                return string.Empty;
            }

            return string.IsNullOrWhiteSpace(node.StringValue) ? string.Empty : node.StringValue.Trim();
        }

        private static AiAnswerParsedResult ParseHint(Dictionary<string, JsonNode> obj)
        {
            string step1;
            string step2;
            string conclusion;
            if (!TryGetNonEmptyString(obj, "step1", out step1)
                || !TryGetNonEmptyString(obj, "step2", out step2)
                || !TryGetNonEmptyString(obj, "conclusion", out conclusion))
            {
                return AiAnswerParsedResult.Failed("hint 缺少 step1 / step2 / conclusion 字段");
            }

            return AiAnswerParsedResult.Hint(step1, step2, conclusion);
        }

        private static AiAnswerParsedResult ParseQuiz(Dictionary<string, JsonNode> obj)
        {
            JsonNode questionsNode;
            if (!obj.TryGetValue("questions", out questionsNode)
                || questionsNode == null
                || questionsNode.Kind != JsonNodeKind.Array
                || questionsNode.ArrayValue == null
                || questionsNode.ArrayValue.Count == 0)
            {
                return AiAnswerParsedResult.Failed("quiz 缺少有效 questions 数组");
            }

            var questions = new List<AiQuizQuestion>(questionsNode.ArrayValue.Count);
            for (int i = 0; i < questionsNode.ArrayValue.Count; i++)
            {
                JsonNode qNode = questionsNode.ArrayValue[i];
                if (qNode == null || qNode.Kind != JsonNodeKind.Object || qNode.ObjectValue == null)
                {
                    return AiAnswerParsedResult.Failed("quiz 题目元素不是对象");
                }

                Dictionary<string, JsonNode> qObj = qNode.ObjectValue;
                string stem;
                string explain;
                List<string> options;
                int answerIndex;

                if (!TryGetNonEmptyString(qObj, "stem", out stem))
                {
                    return AiAnswerParsedResult.Failed("quiz 题目缺少 stem");
                }

                if (!TryGetRequiredStringList(qObj, "options", false, out options)
                    || options.Count < 2
                    || options.Count > 26)
                {
                    return AiAnswerParsedResult.Failed("quiz 题目缺少有效 options");
                }

                if (!TryGetStrictInt(qObj, "answerIndex", out answerIndex)
                    || answerIndex < 0
                    || answerIndex >= options.Count)
                {
                    return AiAnswerParsedResult.Failed("quiz 题目 answerIndex 无效或越界");
                }

                if (!TryGetNonEmptyString(qObj, "explain", out explain))
                {
                    return AiAnswerParsedResult.Failed("quiz 题目缺少 explain");
                }

                questions.Add(new AiQuizQuestion(stem, options.AsReadOnly(), answerIndex, explain));
            }

            return AiAnswerParsedResult.Quiz(questions);
        }

        private static AiAnswerParsedResult ParseKeyPoints(Dictionary<string, JsonNode> obj)
        {
            List<string> points;
            if (!TryGetRequiredStringList(obj, "points", false, out points) || points.Count == 0)
            {
                return AiAnswerParsedResult.Failed("keypoints 缺少有效 points");
            }

            List<string> pitfalls = new List<string>();
            JsonNode pitfallsNode;
            if (obj.TryGetValue("pitfalls", out pitfallsNode) && pitfallsNode != null && pitfallsNode.Kind != JsonNodeKind.Null)
            {
                if (!TryReadStringArray(pitfallsNode, true, out pitfalls))
                {
                    return AiAnswerParsedResult.Failed("keypoints pitfalls 格式无效");
                }
            }

            return AiAnswerParsedResult.KeyPointsResult(points, pitfalls);
        }

        private static bool TryGetNonEmptyString(Dictionary<string, JsonNode> obj, string key, out string value)
        {
            value = string.Empty;
            JsonNode node;
            if (obj == null || !obj.TryGetValue(key, out node) || node == null || node.Kind != JsonNodeKind.String)
            {
                return false;
            }

            string raw = node.StringValue;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            value = raw.Trim();
            return true;
        }

        private static bool TryGetRequiredStringList(
            Dictionary<string, JsonNode> obj,
            string key,
            bool ignoreBlankItems,
            out List<string> values)
        {
            values = null;
            JsonNode node;
            if (obj == null || !obj.TryGetValue(key, out node) || node == null)
            {
                return false;
            }

            return TryReadStringArray(node, ignoreBlankItems, out values);
        }

        private static bool TryReadStringArray(JsonNode node, bool ignoreBlankItems, out List<string> values)
        {
            values = null;
            if (node == null || node.Kind != JsonNodeKind.Array || node.ArrayValue == null)
            {
                return false;
            }

            var list = new List<string>(node.ArrayValue.Count);
            for (int i = 0; i < node.ArrayValue.Count; i++)
            {
                JsonNode item = node.ArrayValue[i];
                if (item == null || item.Kind != JsonNodeKind.String)
                {
                    return false;
                }

                string str = item.StringValue;
                if (string.IsNullOrWhiteSpace(str))
                {
                    if (ignoreBlankItems)
                    {
                        continue;
                    }

                    return false;
                }

                list.Add(str.Trim());
            }

            values = list;
            return true;
        }

        private static bool TryGetStrictInt(Dictionary<string, JsonNode> obj, string key, out int value)
        {
            value = 0;
            JsonNode node;
            if (obj == null || !obj.TryGetValue(key, out node) || node == null || node.Kind != JsonNodeKind.Number)
            {
                return false;
            }

            return int.TryParse(node.NumberLexeme, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        }

        private enum JsonNodeKind
        {
            Null = 0,
            Bool = 1,
            Number = 2,
            String = 3,
            Array = 4,
            Object = 5
        }

        private sealed class JsonNode
        {
            public JsonNodeKind Kind;
            public string StringValue;
            public string NumberLexeme;
            public List<JsonNode> ArrayValue;
            public Dictionary<string, JsonNode> ObjectValue;
        }

        private sealed class MiniJsonParser
        {
            private const int MaxNestingDepth = 64;

            private readonly string _text;
            private int _pos;

            private MiniJsonParser(string text)
            {
                _text = text;
                _pos = 0;
            }

            public static bool TryParseObject(string json, out JsonNode root)
            {
                root = null;
                if (string.IsNullOrEmpty(json))
                {
                    return false;
                }

                var parser = new MiniJsonParser(json);
                if (parser._text.Length > 0 && parser._text[0] == '\uFEFF')
                {
                    parser._pos = 1;
                }

                parser.SkipWhitespace();
                if (!parser.TryParseValue(0, out root))
                {
                    return false;
                }

                parser.SkipWhitespace();
                if (parser._pos != parser._text.Length)
                {
                    root = null;
                    return false;
                }

                return root != null && root.Kind == JsonNodeKind.Object;
            }

            private bool TryParseValue(int depth, out JsonNode node)
            {
                node = null;
                if (depth > MaxNestingDepth)
                {
                    return false;
                }

                SkipWhitespace();
                if (_pos >= _text.Length)
                {
                    return false;
                }

                char ch = _text[_pos];
                switch (ch)
                {
                    case '{':
                        return TryParseObjectNode(depth, out node);
                    case '[':
                        return TryParseArrayNode(depth, out node);
                    case '"':
                        string str;
                        if (!TryParseString(out str))
                        {
                            return false;
                        }
                        node = new JsonNode { Kind = JsonNodeKind.String, StringValue = str };
                        return true;
                    case 't':
                        return TryMatchLiteral("true", JsonNodeKind.Bool, out node);
                    case 'f':
                        return TryMatchLiteral("false", JsonNodeKind.Bool, out node);
                    case 'n':
                        return TryMatchLiteral("null", JsonNodeKind.Null, out node);
                    default:
                        if (ch == '-' || (ch >= '0' && ch <= '9'))
                        {
                            return TryParseNumberNode(out node);
                        }
                        return false;
                }
            }

            private bool TryParseObjectNode(int depth, out JsonNode node)
            {
                node = null;
                if (!ConsumeChar('{'))
                {
                    return false;
                }

                var map = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
                SkipWhitespace();
                if (PeekChar('}'))
                {
                    _pos++;
                    node = new JsonNode { Kind = JsonNodeKind.Object, ObjectValue = map };
                    return true;
                }

                while (true)
                {
                    SkipWhitespace();
                    string key;
                    if (!TryParseString(out key))
                    {
                        return false;
                    }

                    SkipWhitespace();
                    if (!ConsumeChar(':'))
                    {
                        return false;
                    }

                    JsonNode val;
                    if (!TryParseValue(depth + 1, out val))
                    {
                        return false;
                    }

                    map[key] = val;

                    SkipWhitespace();
                    if (ConsumeChar(','))
                    {
                        continue;
                    }

                    if (ConsumeChar('}'))
                    {
                        node = new JsonNode { Kind = JsonNodeKind.Object, ObjectValue = map };
                        return true;
                    }

                    return false;
                }
            }

            private bool TryParseArrayNode(int depth, out JsonNode node)
            {
                node = null;
                if (!ConsumeChar('['))
                {
                    return false;
                }

                var items = new List<JsonNode>();
                SkipWhitespace();
                if (PeekChar(']'))
                {
                    _pos++;
                    node = new JsonNode { Kind = JsonNodeKind.Array, ArrayValue = items };
                    return true;
                }

                while (true)
                {
                    JsonNode item;
                    if (!TryParseValue(depth + 1, out item))
                    {
                        return false;
                    }

                    items.Add(item);

                    SkipWhitespace();
                    if (ConsumeChar(','))
                    {
                        continue;
                    }

                    if (ConsumeChar(']'))
                    {
                        node = new JsonNode { Kind = JsonNodeKind.Array, ArrayValue = items };
                        return true;
                    }

                    return false;
                }
            }

            private bool TryParseString(out string value)
            {
                value = null;
                if (!ConsumeChar('"'))
                {
                    return false;
                }

                var sb = new StringBuilder();
                while (_pos < _text.Length)
                {
                    char ch = _text[_pos++];
                    if (ch == '"')
                    {
                        value = sb.ToString();
                        return true;
                    }

                    if (ch < ' ')
                    {
                        return false;
                    }

                    if (ch == '\\')
                    {
                        if (_pos >= _text.Length)
                        {
                            return false;
                        }

                        char esc = _text[_pos++];
                        switch (esc)
                        {
                            case '"':
                                sb.Append('"');
                                break;
                            case '\\':
                                sb.Append('\\');
                                break;
                            case '/':
                                sb.Append('/');
                                break;
                            case 'b':
                                sb.Append('\b');
                                break;
                            case 'f':
                                sb.Append('\f');
                                break;
                            case 'n':
                                sb.Append('\n');
                                break;
                            case 'r':
                                sb.Append('\r');
                                break;
                            case 't':
                                sb.Append('\t');
                                break;
                            case 'u':
                                if (_pos + 4 > _text.Length)
                                {
                                    return false;
                                }

                                int codeUnit;
                                if (!int.TryParse(_text.Substring(_pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out codeUnit))
                                {
                                    return false;
                                }

                                _pos += 4;
                                sb.Append((char)codeUnit);
                                break;
                            default:
                                return false;
                        }
                    }
                    else
                    {
                        sb.Append(ch);
                    }
                }

                return false;
            }

            private bool TryParseNumberNode(out JsonNode node)
            {
                node = null;
                int start = _pos;

                if (_pos < _text.Length && _text[_pos] == '-')
                {
                    _pos++;
                }

                if (_pos >= _text.Length)
                {
                    return false;
                }

                if (_text[_pos] == '0')
                {
                    _pos++;
                    if (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                    {
                        return false;
                    }
                }
                else if (_text[_pos] >= '1' && _text[_pos] <= '9')
                {
                    while (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                    {
                        _pos++;
                    }
                }
                else
                {
                    return false;
                }

                if (_pos < _text.Length && _text[_pos] == '.')
                {
                    _pos++;
                    if (_pos >= _text.Length || _text[_pos] < '0' || _text[_pos] > '9')
                    {
                        return false;
                    }

                    while (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                if (_pos < _text.Length && (_text[_pos] == 'e' || _text[_pos] == 'E'))
                {
                    _pos++;
                    if (_pos < _text.Length && (_text[_pos] == '+' || _text[_pos] == '-'))
                    {
                        _pos++;
                    }

                    if (_pos >= _text.Length || _text[_pos] < '0' || _text[_pos] > '9')
                    {
                        return false;
                    }

                    while (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                node = new JsonNode
                {
                    Kind = JsonNodeKind.Number,
                    NumberLexeme = _text.Substring(start, _pos - start)
                };
                return true;
            }

            private bool TryMatchLiteral(string literal, JsonNodeKind kind, out JsonNode node)
            {
                node = null;
                if (_pos + literal.Length > _text.Length)
                {
                    return false;
                }

                if (!string.Equals(_text.Substring(_pos, literal.Length), literal, StringComparison.Ordinal))
                {
                    return false;
                }

                _pos += literal.Length;
                node = new JsonNode { Kind = kind };
                return true;
            }

            private void SkipWhitespace()
            {
                while (_pos < _text.Length)
                {
                    char ch = _text[_pos];
                    if (ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n')
                    {
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
            }

            private bool ConsumeChar(char expected)
            {
                if (_pos < _text.Length && _text[_pos] == expected)
                {
                    _pos++;
                    return true;
                }

                return false;
            }

            private bool PeekChar(char expected)
            {
                return _pos < _text.Length && _text[_pos] == expected;
            }
        }
    }
}
