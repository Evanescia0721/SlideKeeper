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
    /// 自定义 AI 直连提供者（v1.6.4）：不经过任何中转，客户端自己拼提示词，
    /// 直接调用用户在设置里选的服务商（OpenAI 兼容 chat/completions）。
    /// 提示词、JSON 形状与结构校验与中转版服务端保持一致，返回的 ResponseJson
    /// 走同一份契约，面板与缓存层无感知差异。
    /// 未填 Key 时直接 Failed（不发请求、不谎报网络错误），去设置里补填即可。
    /// </summary>
    public sealed class DirectAiAnswerProvider : IAiAnswerProvider
    {
        public const int DefaultTimeoutMs = 90000;

        private const int MaxPageTextLength = 9000;
        private const int MaxQuestionLength = 300;
        private const int MaxContextLength = 2000;
        private const int MaxTurnIndex = 10;

        private readonly Func<string> _configDirProvider;
        private readonly IAiHttpTransport _transport;
        private readonly Func<AiCustomSettings> _settingsLoader;
        private readonly int _timeoutMs;

        public DirectAiAnswerProvider(string configDir)
            : this(() => configDir ?? string.Empty, null, null, DefaultTimeoutMs)
        {
        }

        public DirectAiAnswerProvider(Func<string> configDirProvider)
            : this(configDirProvider, null, null, DefaultTimeoutMs)
        {
        }

        public DirectAiAnswerProvider(
            Func<string> configDirProvider,
            IAiHttpTransport transport,
            Func<AiCustomSettings> settingsLoader,
            int timeoutMs = DefaultTimeoutMs)
        {
            _configDirProvider = configDirProvider ?? (() => string.Empty);
            _transport = transport ?? new WebRequestAiHttpTransport();
            _settingsLoader = settingsLoader;
            _timeoutMs = timeoutMs > 0 ? timeoutMs : DefaultTimeoutMs;
        }

        public AiAnswerProviderResult Ask(AiAnswerRequest request)
        {
            if (request == null)
            {
                return AiAnswerProviderResult.Failed();
            }

            if (string.IsNullOrWhiteSpace(request.ActionKey))
            {
                // 与中转版一致：动作不明直接失败，不发付费请求（v1.6.4 复查修复）
                return AiAnswerProviderResult.Failed();
            }

            if (!IsKnownActionKey(request.ActionKey))
            {
                // 服务端只认五个动作；非法动作不发付费请求（Neon 复审修复）
                return AiAnswerProviderResult.Failed();
            }

            if (request.Action == AiActionKind.FreeAsk
                && (request.Question ?? string.Empty).Trim().Length < 2)
            {
                // 与服务端 MIN_QUESTION 对齐：问题太短直接失败
                return AiAnswerProviderResult.Failed();
            }

            try
            {
                AiCustomSettings settings = LoadSettings();
                if (settings == null || !settings.IsConfigured)
                {
                    return AiAnswerProviderResult.Failed();
                }

                string prompt = BuildPrompt(request);
                if (string.IsNullOrWhiteSpace(prompt))
                {
                    return AiAnswerProviderResult.Failed();
                }

                AiHttpTransportResponse response = CallChat(settings, prompt, true);
                if (response != null
                    && (response.StatusCode == 400 || response.StatusCode == 422))
                {
                    // 个别服务商不认 response_format，退掉 JSON 模式再试一次（与中转版策略一致）
                    response = CallChat(settings, prompt, false);
                }

                return MapResponse(response, request);
            }
            catch (Exception ex)
            {
                // 与中转版一致走统一异常映射，别把网络错误一律吞成普通失败（Neon 复审修复）
                return AiProviderErrorMapping.MapException(ex);
            }
        }

        private static bool IsKnownActionKey(string actionKey)
        {
            return string.Equals(actionKey, "explain", StringComparison.Ordinal)
                || string.Equals(actionKey, "hint", StringComparison.Ordinal)
                || string.Equals(actionKey, "quiz", StringComparison.Ordinal)
                || string.Equals(actionKey, "keypoints", StringComparison.Ordinal)
                || string.Equals(actionKey, "freeask", StringComparison.Ordinal);
        }

        private AiCustomSettings LoadSettings()
        {
            if (_settingsLoader != null)
            {
                return _settingsLoader();
            }

            string configDir;
            try
            {
                configDir = _configDirProvider() ?? string.Empty;
            }
            catch
            {
                configDir = string.Empty;
            }

            return AiCustomSettingsStore.Load(configDir);
        }

        private AiHttpTransportResponse CallChat(AiCustomSettings settings, string prompt, bool withJsonMode)
        {
            string url = (settings.BaseUrl ?? string.Empty).Trim().TrimEnd('/') + "/chat/completions";
            string body = SerializeChatRequest(settings.Model.Trim(), prompt, withJsonMode);
            var headers = new Dictionary<string, string>
            {
                { "Authorization", "Bearer " + settings.ApiKey.Trim() }
            };
            return _transport.PostJson(url, body, _timeoutMs, headers);
        }

        internal static AiAnswerProviderResult MapResponse(AiHttpTransportResponse response)
        {
            return MapResponse(response, null);
        }

        internal static AiAnswerProviderResult MapResponse(AiHttpTransportResponse response, AiAnswerRequest request)
        {
            if (response == null)
            {
                return AiAnswerProviderResult.Failed();
            }

            if (response.IsTimeout)
            {
                return AiAnswerProviderResult.Failed();
            }

            if (response.IsNetworkFailure)
            {
                return AiAnswerProviderResult.Offline();
            }

            if (response.Error != null && response.StatusCode == 0)
            {
                return AiProviderErrorMapping.MapException(response.Error);
            }

            if (response.StatusCode >= 300 && response.StatusCode < 400)
            {
                return AiAnswerProviderResult.Offline();
            }

            if (response.StatusCode == 429)
            {
                return AiAnswerProviderResult.Quota();
            }

            if (response.StatusCode != 200)
            {
                return AiAnswerProviderResult.Failed();
            }

            string content = ExtractMessageContent(response.Body);
            if (string.IsNullOrWhiteSpace(content))
            {
                return AiAnswerProviderResult.Failed();
            }

            string json = ExtractJson(content);
            if (string.IsNullOrWhiteSpace(json))
            {
                return AiAnswerProviderResult.Failed();
            }

            if (request != null)
            {
                // 与中转版服务端 sanitizeResponse 对齐：强制 type、清洗文本与追问，
                // 不合契约判失败，绝不把脏 JSON 写进缓存（Neon 复审修复）
                json = AiResponseSanitizer.Sanitize(json, request.ActionKey, request.WantSuggestions);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return AiAnswerProviderResult.Failed();
                }
            }

            return AiAnswerResultParser.Parse(json).IsSuccess
                ? AiAnswerProviderResult.Ok(json)
                : AiAnswerProviderResult.Failed();
        }

        /// <summary>
        /// 设置页「测试连接」：发一条最小请求，按状态码翻成人话。
        /// 返回 null 表示连接成功，否则是给用户看的失败原因。
        /// </summary>
        public static string TestConnection(AiCustomSettings settings, IAiHttpTransport transport = null, int timeoutMs = 20000)
        {
            if (settings == null || !settings.IsConfigured)
            {
                return "先把服务商、API Key 和模型名填完整。";
            }

            try
            {
                IAiHttpTransport effectiveTransport = transport ?? new WebRequestAiHttpTransport();
                string url = settings.BaseUrl.Trim().TrimEnd('/') + "/chat/completions";
                string body = SerializeChatRequest(settings.Model.Trim(), "请只回复两个字：收到", false, 64);
                var headers = new Dictionary<string, string>
                {
                    { "Authorization", "Bearer " + settings.ApiKey.Trim() }
                };
                AiHttpTransportResponse response = effectiveTransport.PostJson(
                    url, body, timeoutMs > 0 ? timeoutMs : 20000, headers);
                if (response == null)
                {
                    return "没有收到回应，请再试一次。";
                }

                if (response.IsTimeout)
                {
                    return "连接超时，服务商响应太慢或网络不通。";
                }

                if (response.IsNetworkFailure)
                {
                    return "网络连不上，请检查这台电脑的网络。";
                }

                if (response.StatusCode == 0)
                {
                    // 请求根本没发出去（地址格式、证书握手等客户端侧失败），别误报成服务商错误
                    string baseUrl = (settings.BaseUrl ?? string.Empty).Trim();
                    bool urlOk = baseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                        || baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
                    if (!urlOk || response.Error is UriFormatException)
                    {
                        return "接口地址格式不对，请检查设置（要以 https:// 开头）。";
                    }

                    return "连接失败，请检查接口地址和网络。";
                }

                if (response.StatusCode == 200)
                {
                    // 200 也要验响应体：填错地址（官网首页、校园网登录页）或服务商用
                    // 200 包业务错误时，不能误报成功（Neon 复审修复）
                    return IsValidChatResponseBody(response.Body)
                        ? null
                        : "接口返回的不是有效的对话格式，请检查接口地址和模型名。";
                }

                if (response.StatusCode == 401 || response.StatusCode == 403)
                {
                    return "API Key 无效或没有权限，请检查 Key 是否填对。";
                }

                if (response.StatusCode == 404)
                {
                    return "找不到这个模型，请检查接口地址和模型名。";
                }

                if (response.StatusCode == 429)
                {
                    return "被限流或余额不足，请稍后再试或检查账户余额。";
                }

                if (response.StatusCode >= 300 && response.StatusCode < 400)
                {
                    return "请求被跳转拦截，多半是网络在拦，请换个网络再试。";
                }

                return "服务商返回了错误（状态 " + response.StatusCode + "），请检查设置。";
            }
            catch
            {
                return "测试时出了问题，请再试一次。";
            }
        }

        // ---------- 提示词（与中转版服务端 buildPrompt 逐项对齐） ----------

        internal static string BuildPrompt(AiAnswerRequest request)
        {
            if (request == null)
            {
                return string.Empty;
            }

            string action = request.ActionKey ?? string.Empty;
            var lines = new List<string>
            {
                CommonRules,
                string.Empty,
                ActionInstruction(action)
            };

            string variant = AiFollowUpVariants.NormalizeVariant(request.Variant);
            string variantInstruction = VariantInstruction(variant);
            if (!string.IsNullOrEmpty(variantInstruction))
            {
                lines.Add(variantInstruction);
            }

            string followUpHint = FollowUpSourceHint(request.FollowUpSource);
            if (!string.IsNullOrEmpty(followUpHint))
            {
                lines.Add(followUpHint);
            }

            int turnIndex = request.TurnIndex > MaxTurnIndex ? MaxTurnIndex : request.TurnIndex;
            if (turnIndex > 1)
            {
                lines.Add("当前是第 " + turnIndex + " 轮问答，请承接前面内容，简洁作答，避免重复。");
            }

            lines.Add(string.Empty);
            string fileName = !string.IsNullOrWhiteSpace(request.FileName)
                ? request.FileName.Trim()
                : "未命名";
            lines.Add("课件：" + fileName
                + (!string.IsNullOrWhiteSpace(request.Subject) ? "（" + request.Subject.Trim() + "）" : string.Empty));

            bool isPage = string.Equals(request.ScopeType, "page", StringComparison.Ordinal);
            lines.Add(isPage ? "范围：只讲第 " + request.PageNumber + " 页。" : "范围：整份课件。");

            List<AiHistoryTurn> history = SanitizeHistory(request.History);
            if (history.Count > 0)
            {
                lines.Add(string.Empty);
                lines.Add("最近几轮对话：");
                foreach (AiHistoryTurn turn in history)
                {
                    lines.Add("问：" + turn.Q);
                    lines.Add("答：" + turn.A);
                }
            }
            else if (!string.IsNullOrWhiteSpace(request.Context))
            {
                lines.Add(string.Empty);
                lines.Add("上一轮的回答摘要：");
                lines.Add(Truncate(request.Context.Trim(), MaxContextLength));
            }

            lines.Add(string.Empty);
            string pageText = Truncate(AiTutorPayloadBuilder.BuildPageText(request) ?? string.Empty, MaxPageTextLength);
            if (!string.IsNullOrWhiteSpace(pageText))
            {
                lines.Add(isPage ? "这一页的文字内容：" : "这份课件各页的全文：");
                lines.Add(pageText);
            }
            else
            {
                lines.Add("注意：这次没有拿到课件的文字内容，你只能凭课件标题讲个大概，要在开头老实告诉学生这一点，不要装作看过内容编细节。");
            }

            if (string.Equals(action, "freeask", StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(request.Question))
            {
                lines.Add(string.Empty);
                lines.Add("学生的问题：");
                lines.Add(Truncate(request.Question.Trim(), MaxQuestionLength));
            }

            if (request.WantSuggestions)
            {
                lines.Add(string.Empty);
                lines.Add(SuggestionsPrompt);
            }

            lines.Add(string.Empty);
            lines.Add("输出格式：" + JsonShape(action));
            if (!request.WantSuggestions)
            {
                lines.Add("（suggestedFollowUps 给空数组即可。）");
            }

            return string.Join("\n", lines);
        }

        private const string CommonRules =
            "你是一位耐心的中学老师，正在晚自习给学生讲一份课件，说话口语、具体，像面对面讲题。\n"
            + "公式和符号只用普通文本和 Unicode（如 π、²、√、×、÷、≈），绝不要用 LaTeX 源码，绝不要用美元符号包公式。\n"
            + "主要依据给你的课件内容讲；内容里没有的背景知识可以少量补充，但要让学生听得出那是补充。\n"
            + "不要提你是 AI，不要说“作为模型”之类的话。";

        private const string SuggestionsPrompt =
            "猜测追问要求（suggestedFollowUps 字段）：\n"
            + "- 顺带生成 2 到 3 个学生看完这轮回答最可能接着问的问题，每条尽量不超过 12 个汉字、硬上限 15 字，口吻像学生自己问的。\n"
            + "- 可回答边界：每个问题必须只靠本次给的课件内容（文字/图片）和这轮回答就能答上来；不许建议去看没给你的页、不许编内容里没有的题；整份大纲模式下只许生成章节或结构类追问，不许猜某一页的具体小题。\n"
            + "- 本轮若明显没什么可追问的，允许只给 1 条或空数组，不许硬凑不相关的问题。";

        private static string ActionInstruction(string action)
        {
            switch (action)
            {
                case "explain":
                    return "任务：把这份内容从头讲一遍，像老师带读。先说这节讲什么、为什么要学，再按顺序讲清每个要点，难的地方放慢、多打比方。输出 2 到 4 段，每段 80 到 200 字。";
                case "hint":
                    return "任务：学生卡在一道题上，给他三层点拨，必须分开写：step1 只给思路（往哪个方向想、用哪个知识点，绝不出现具体计算和答案）；step2 点出最关键的一步怎么做（但不算出最终结果）；conclusion 给最终结论，并用一句话说清为什么。";
                case "quiz":
                    return "任务：围绕这份内容出恰好 2 道四选一选择题，考理解、不考死记硬背。每题 4 个选项、只有一个正确；干扰项要像学生真会犯的错。explain 用“来看看为什么——”开头，讲清为什么对、其他错在哪。两题的正确答案位置不要相同。";
                case "keypoints":
                    return "任务：提炼恰好 3 条最该记住的重点，每条一句话说清是什么、为什么重要；再给 1 到 3 条学生最容易踩的坑（pitfalls），每条一句话。";
                case "freeask":
                    return "任务：回答学生的问题，围绕课件内容讲，像老师当面答疑。输出 2 到 3 段（paragraphs，1 到 4 段均可），总长控制在约 280 字内；takeaway 给一句话结论（≤60 字，没有可不给）。";
                default:
                    return "任务：围绕课件内容给学生讲清楚。";
            }
        }

        private static string VariantInstruction(string variant)
        {
            switch (variant)
            {
                case AiFollowUpVariants.Rephrase:
                    return "这是追问：学生没听懂上一轮的回答，请换一种说法再讲一遍，避开上一轮用过的表述和例子。";
                case AiFollowUpVariants.Example:
                    return "这是追问：请针对上一轮的内容举一个具体的例子（生活里的或题目里的），把道理落到这个例子上讲。";
                case AiFollowUpVariants.Detail:
                    return "这是追问：学生想听得更细，请把上一轮讲得最粗的那部分展开，一步一步讲透。";
                default:
                    return string.Empty;
            }
        }

        private static string FollowUpSourceHint(string followUpSource)
        {
            switch ((followUpSource ?? string.Empty).Trim())
            {
                case "preset":
                    return "追问来源：学生点击了预设追问按钮，请紧接上一轮内容换个角度讲，避免重复。";
                case "suggested":
                    return "追问来源：学生点选了推荐的猜想追问，请承接上一轮内容直接切入回答这个问题。";
                case "typed":
                    return "追问来源：这是学生自己打字提出的问题，请直接、准确地针对问题核心作答。";
                default:
                    return string.Empty;
            }
        }

        // 与中转服务端 parseHistory 对齐：跳过空轮次、单条截断、只留最近 3 轮、总长上限，
        // 避免空元素崩溃与长历史把请求撑爆（v1.6.4 复查修复）。
        private static List<AiHistoryTurn> SanitizeHistory(List<AiHistoryTurn> raw)
        {
            var valid = new List<AiHistoryTurn>();
            if (raw != null)
            {
                foreach (AiHistoryTurn turn in raw)
                {
                    if (turn == null)
                    {
                        continue;
                    }

                    string q = (turn.Q ?? string.Empty).Trim();
                    string a = (turn.A ?? string.Empty).Trim();
                    if (q.Length == 0 || a.Length == 0)
                    {
                        continue;
                    }

                    valid.Add(new AiHistoryTurn(Truncate(q, 150), Truncate(a, 400)));
                }
            }

            if (valid.Count > 3)
            {
                valid.RemoveRange(0, valid.Count - 3);
            }

            int total = 0;
            foreach (AiHistoryTurn turn in valid)
            {
                total += turn.Q.Length + turn.A.Length;
            }

            while (total > 1800 && valid.Count > 0)
            {
                total -= valid[0].Q.Length + valid[0].A.Length;
                valid.RemoveAt(0);
            }

            return valid;
        }

        private static string JsonShape(string action)
        {
            switch (action)
            {
                case "explain":
                    return "只输出一个 JSON 对象，不要输出任何其他文字：{\"type\":\"explain\",\"paragraphs\":[\"第一段\",\"第二段\"],\"suggestedFollowUps\":[\"追问一\",\"追问二\"]}";
                case "hint":
                    return "只输出一个 JSON 对象，不要输出任何其他文字：{\"type\":\"hint\",\"step1\":\"第一层点拨\",\"step2\":\"第二层点拨\",\"conclusion\":\"结论\",\"suggestedFollowUps\":[\"追问一\",\"追问二\"]}";
                case "quiz":
                    return "只输出一个 JSON 对象，不要输出任何其他文字：{\"type\":\"quiz\",\"questions\":[{\"stem\":\"题干\",\"options\":[\"A选项\",\"B选项\",\"C选项\",\"D选项\"],\"answerIndex\":0,\"explain\":\"来看看为什么——……\"}],\"suggestedFollowUps\":[\"追问一\",\"追问二\"]}。answerIndex 是正确选项的序号（0 到 3），questions 恰好 2 题。";
                case "keypoints":
                    return "只输出一个 JSON 对象，不要输出任何其他文字：{\"type\":\"keypoints\",\"points\":[\"重点一\",\"重点二\",\"重点三\"],\"pitfalls\":[\"易错点一\"],\"suggestedFollowUps\":[\"追问一\",\"追问二\"]}";
                case "freeask":
                    return "只输出一个 JSON 对象，不要输出任何其他文字：{\"type\":\"freeask\",\"paragraphs\":[\"第一段\"],\"takeaway\":\"一句话结论\",\"suggestedFollowUps\":[\"追问一\",\"追问二\"]}";
                default:
                    return "只输出一个 JSON 对象，不要输出任何其他文字。";
            }
        }

        private static string Truncate(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxLength)
            {
                return text ?? string.Empty;
            }

            return text.Substring(0, maxLength);
        }

        // ---------- chat/completions 协议 ----------

        internal static string SerializeChatRequest(string model, string prompt, bool withJsonMode)
        {
            return SerializeChatRequest(model, prompt, withJsonMode, 4096);
        }

        internal static string SerializeChatRequest(string model, string prompt, bool withJsonMode, int maxTokens)
        {
            var request = new ChatRequestDto
            {
                Model = model ?? string.Empty,
                Messages = new List<ChatMessageDto>
                {
                    new ChatMessageDto { Role = "user", Content = prompt ?? string.Empty }
                },
                Temperature = 0.6,
                MaxTokens = maxTokens,
                ResponseFormat = withJsonMode ? new ChatResponseFormatDto { Type = "json_object" } : null
            };

            using (var ms = new MemoryStream())
            {
                var serializer = new DataContractJsonSerializer(typeof(ChatRequestDto));
                serializer.WriteObject(ms, request);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        internal static string ExtractMessageContent(string responseBody)
        {
            if (string.IsNullOrWhiteSpace(responseBody))
            {
                return string.Empty;
            }

            try
            {
                using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(responseBody)))
                {
                    var serializer = new DataContractJsonSerializer(typeof(ChatResponseShell));
                    var shell = serializer.ReadObject(ms) as ChatResponseShell;
                    if (shell == null || shell.Choices == null || shell.Choices.Count == 0)
                    {
                        return string.Empty;
                    }

                    ChatChoiceDto choice = shell.Choices[0];
                    return choice != null && choice.Message != null
                        ? (choice.Message.Content ?? string.Empty).Trim()
                        : string.Empty;
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        /// <summary>200 响应体必须是有效的对话补全结构（至少一条带 message 的 choice）。</summary>
        internal static bool IsValidChatResponseBody(string responseBody)
        {
            if (string.IsNullOrWhiteSpace(responseBody))
            {
                return false;
            }

            try
            {
                using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(responseBody)))
                {
                    var serializer = new DataContractJsonSerializer(typeof(ChatResponseShell));
                    var shell = serializer.ReadObject(ms) as ChatResponseShell;
                    return shell != null
                        && shell.Choices != null
                        && shell.Choices.Count > 0
                        && shell.Choices[0] != null
                        && shell.Choices[0].Message != null;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 从模型回复里抠出 JSON：剥掉思考标签与代码围栏，再不行就取首个 { 到末个 }。
        /// 与中转版服务端的 extractJson 同规则。
        /// </summary>
        internal static string ExtractJson(string content)
        {
            if (string.IsNullOrWhiteSpace(content))
            {
                return string.Empty;
            }

            string text = Regex.Replace(content, "<think>[\\s\\S]*?</think>", string.Empty, RegexOptions.IgnoreCase).Trim();

            // 围栏不一定在开头（前面可能有说明文字），也不保证独占一行：
            // 围栏在首个 { 之前时，取围栏内的内容（到下一个围栏为止）；
            // Neon 复审修复了多围栏/前导文字/同行闭合
            int fence = text.IndexOf("```", StringComparison.Ordinal);
            int firstBrace = text.IndexOf('{');
            if (fence >= 0 && (firstBrace < 0 || fence < firstBrace))
            {
                int lineEnd = text.IndexOf('\n', fence);
                if (lineEnd >= 0)
                {
                    string inner = text.Substring(lineEnd + 1);
                    int close = inner.IndexOf("```", StringComparison.Ordinal);
                    if (close >= 0)
                    {
                        inner = inner.Substring(0, close);
                    }

                    string fromFence = SliceBraces(inner.Trim());
                    if (fromFence.Length > 0)
                    {
                        return fromFence;
                    }
                }
            }

            return SliceBraces(text);
        }

        private static string SliceBraces(string text)
        {
            if (text.StartsWith("{", StringComparison.Ordinal) && text.EndsWith("}", StringComparison.Ordinal))
            {
                return text;
            }

            int start = text.IndexOf('{');
            int end = text.LastIndexOf('}');
            return start >= 0 && end > start ? text.Substring(start, end - start + 1) : string.Empty;
        }

        [DataContract]
        private sealed class ChatRequestDto
        {
            [DataMember(Name = "model", Order = 1)]
            public string Model { get; set; }

            [DataMember(Name = "messages", Order = 2)]
            public List<ChatMessageDto> Messages { get; set; }

            [DataMember(Name = "temperature", Order = 3)]
            public double Temperature { get; set; }

            [DataMember(Name = "max_tokens", Order = 4)]
            public int MaxTokens { get; set; }

            [DataMember(Name = "response_format", Order = 5, EmitDefaultValue = false)]
            public ChatResponseFormatDto ResponseFormat { get; set; }
        }

        [DataContract]
        private sealed class ChatMessageDto
        {
            [DataMember(Name = "role", Order = 1)]
            public string Role { get; set; }

            [DataMember(Name = "content", Order = 2)]
            public string Content { get; set; }
        }

        [DataContract]
        private sealed class ChatResponseFormatDto
        {
            [DataMember(Name = "type", Order = 1)]
            public string Type { get; set; }
        }

        [DataContract]
        private sealed class ChatResponseShell
        {
            [DataMember(Name = "choices")]
            public List<ChatChoiceDto> Choices { get; set; }
        }

        [DataContract]
        private sealed class ChatChoiceDto
        {
            [DataMember(Name = "message")]
            public ChatMessageDto Message { get; set; }
        }
    }
}
