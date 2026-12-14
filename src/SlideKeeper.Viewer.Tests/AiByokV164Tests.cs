using System;
using System.Collections.Generic;
using System.IO;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer.Tests
{
    /// <summary>
    /// v1.6.4 自定义 AI（BYOK）：预设、设置存取、直连提供者（拼提示词/协议/解析/错误映射）、
    /// 测试连接人话映射、缓存来源隔离与工厂装配。
    /// </summary>
    public static class AiByokV164Tests
    {
        public static void RunAll()
        {
            TestPresets();
            TestSettingsStoreRoundtrip();
            TestSerializeChatRequest();
            TestExtractors();
            TestBuildPrompt();
            TestDirectProviderAsk();
            TestTestConnectionMapping();
            TestCacheProviderTagIsolation();
            TestFactorySelection();
            TestReviewFixes();
            TestNeonReviewFixes();
        }

        private static AiCustomSettings ConfiguredSettings()
        {
            return new AiCustomSettings
            {
                UseCustom = true,
                PresetId = AiProviderPresets.DeepSeekId,
                BaseUrl = "https://api.deepseek.com/v1",
                ApiKey = "sk-test-123",
                Model = "deepseek-chat"
            };
        }

        private static AiAnswerRequest ExplainRequest(string filePath)
        {
            return new AiAnswerRequest
            {
                FilePath = filePath,
                FileName = "三角函数复习.pptx",
                Subject = "数学",
                EntryMode = AiScopeEntryMode.Whole,
                Pages = new List<CoursePage>
                {
                    new CoursePage { PageNumber = 1, Text = "正弦函数的图像与性质", FirstLine = "正弦函数" },
                    new CoursePage { PageNumber = 2, Text = "周期 T = 2π/ω", FirstLine = "周期" }
                },
                Action = AiActionKind.Explain,
                WantSuggestions = true
            };
        }

        private static void TestPresets()
        {
            TestAssert.Equal("https://api.deepseek.com/v1", AiProviderPresets.DeepSeek.BaseUrl, "DeepSeek 预设地址");
            TestAssert.Equal("deepseek-chat", AiProviderPresets.DeepSeek.DefaultModel, "DeepSeek 预设模型");
            TestAssert.Equal("https://api.minimaxi.com/v1", AiProviderPresets.MiniMax.BaseUrl, "MiniMax 预设地址");
            TestAssert.Equal("MiniMax-M2", AiProviderPresets.MiniMax.DefaultModel, "MiniMax 预设模型");
            TestAssert.Equal("https://api.xiaomimimo.com/v1", AiProviderPresets.MiMo.BaseUrl, "MiMo 预设地址");
            TestAssert.Equal("https://open.bigmodel.cn/api/paas/v4", AiProviderPresets.Glm.BaseUrl, "GLM 预设地址");
            TestAssert.Equal("glm-4.6", AiProviderPresets.Glm.DefaultModel, "GLM 预设模型");
            TestAssert.Equal(5, AiProviderPresets.All.Count, "预设共 5 项（四家+自定义）");
            TestAssert.Equal(AiProviderPresets.GlmId, AiProviderPresets.Find("glm").Id, "Find 按 id 命中");
            TestAssert.Equal(AiProviderPresets.DeepSeekId, AiProviderPresets.Find("不存在").Id, "Find 未知 id 回退 DeepSeek");
            TestAssert.Equal(AiProviderPresets.DeepSeekId, AiProviderPresets.Find(null).Id, "Find 空 id 回退 DeepSeek");
        }

        private static void TestSettingsStoreRoundtrip()
        {
            string dir = Path.Combine(Path.GetTempPath(), "sk-byok-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                AiCustomSettings empty = AiCustomSettingsStore.Load(dir);
                TestAssert.True(!empty.IsConfigured, "无文件时设置未配置");
                TestAssert.Equal("custom:none", empty.ProviderTag, "未配置时标签为 custom:none");

                AiCustomSettings settings = ConfiguredSettings();
                TestAssert.True(settings.IsConfigured, "填满三项视为已配置");
                TestAssert.True(settings.ProviderTag.StartsWith("custom:deepseek:deepseek-chat:", StringComparison.Ordinal), "标签含预设、模型与地址哈希");
                TestAssert.True(AiCustomSettingsStore.Save(dir, settings), "保存成功");
                TestAssert.True(File.Exists(Path.Combine(dir, "ai-settings.json")), "设置文件落盘");

                AiCustomSettings loaded = AiCustomSettingsStore.Load(dir);
                TestAssert.Equal("sk-test-123", loaded.ApiKey, "Key 往返一致");
                TestAssert.Equal("https://api.deepseek.com/v1", loaded.BaseUrl, "地址往返一致");
                TestAssert.Equal("deepseek-chat", loaded.Model, "模型往返一致");
                TestAssert.True(loaded.UseCustom, "UseCustom 往返一致");

                AiCustomSettings otherModel = ConfiguredSettings();
                otherModel.Model = "deepseek-reasoner";
                TestAssert.True(otherModel.ProviderTag != settings.ProviderTag, "换模型标签随之变化");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        private static void TestSerializeChatRequest()
        {
            string withMode = DirectAiAnswerProvider.SerializeChatRequest("deepseek-chat", "讲讲\"周期\"", true);
            TestAssert.True(withMode.Contains("\"model\":\"deepseek-chat\"") || withMode.Contains("\"model\": \"deepseek-chat\"") || withMode.Contains("deepseek-chat"), "请求体含模型名");
            TestAssert.True(withMode.Contains("response_format"), "JSON 模式带 response_format");
            TestAssert.True(withMode.Contains("user"), "消息角色 user");

            string withoutMode = DirectAiAnswerProvider.SerializeChatRequest("m", "p", false);
            TestAssert.True(!withoutMode.Contains("response_format"), "无 JSON 模式时不带 response_format");
        }

        private static void TestExtractors()
        {
            string shell = "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"{\\\"type\\\":\\\"explain\\\"}\"}}]}";
            TestAssert.Equal("{\"type\":\"explain\"}", DirectAiAnswerProvider.ExtractMessageContent(shell), "标准 shell 取 content");
            TestAssert.Equal(string.Empty, DirectAiAnswerProvider.ExtractMessageContent("{\"choices\":[]}"), "空 choices 返回空");
            TestAssert.Equal(string.Empty, DirectAiAnswerProvider.ExtractMessageContent("不是json"), "坏 shell 返回空");
            TestAssert.Equal(string.Empty, DirectAiAnswerProvider.ExtractMessageContent(null), "空 body 返回空");

            TestAssert.Equal("{\"a\":1}", DirectAiAnswerProvider.ExtractJson("{\"a\":1}"), "纯 JSON 原样");
            TestAssert.Equal("{\"a\":1}", DirectAiAnswerProvider.ExtractJson("```json\n{\"a\":1}\n```"), "围栏剥除");
            TestAssert.Equal("{\"a\":1}", DirectAiAnswerProvider.ExtractJson("<think>想一想</think>{\"a\":1}"), "思考标签剥除");
            TestAssert.Equal("{\"a\":1}", DirectAiAnswerProvider.ExtractJson("好的，答案如下：{\"a\":1} 就这样"), "散文包裹取首尾括号");
            TestAssert.Equal(string.Empty, DirectAiAnswerProvider.ExtractJson("没有任何 json"), "无 JSON 返回空");
        }

        private static void TestBuildPrompt()
        {
            string prompt = DirectAiAnswerProvider.BuildPrompt(ExplainRequest("x.pptx"));
            TestAssert.True(prompt.Contains("耐心的中学老师"), "提示词含共同规则");
            TestAssert.True(prompt.Contains("把这份内容从头讲一遍"), "explain 任务说明在");
            TestAssert.True(prompt.Contains("三角函数复习.pptx"), "提示词含课件名");
            TestAssert.True(prompt.Contains("范围：整份课件"), "整份范围标注");
            TestAssert.True(prompt.Contains("正弦函数的图像与性质"), "课件正文进入提示词");
            TestAssert.True(prompt.Contains("\"type\":\"explain\""), "输出格式含 explain 形状");
            TestAssert.True(prompt.Contains("suggestedFollowUps"), "要猜测追问时含追问要求");

            var freeAsk = ExplainRequest("x.pptx");
            freeAsk.Action = AiActionKind.FreeAsk;
            freeAsk.Question = "为什么周期是 2π 除以 ω";
            freeAsk.WantSuggestions = false;
            string freePrompt = DirectAiAnswerProvider.BuildPrompt(freeAsk);
            TestAssert.True(freePrompt.Contains("学生的问题"), "freeask 含问题段");
            TestAssert.True(freePrompt.Contains("为什么周期是 2π 除以 ω"), "freeask 问题原文在");
            TestAssert.True(freePrompt.Contains("给空数组"), "不要追问时明确给空数组");

            var emptyPages = ExplainRequest("x.pptx");
            emptyPages.Pages = new List<CoursePage>();
            string emptyPrompt = DirectAiAnswerProvider.BuildPrompt(emptyPages);
            TestAssert.True(emptyPrompt.Contains("没有拿到课件的文字内容"), "无正文时有老实交代句");
        }

        private sealed class StubTransport : IAiHttpTransport
        {
            private readonly Queue<AiHttpTransportResponse> _responses = new Queue<AiHttpTransportResponse>();
            public string LastUrl;
            public string LastBody;
            public IReadOnlyDictionary<string, string> LastHeaders;
            public int CallCount;

            public void Enqueue(AiHttpTransportResponse response)
            {
                _responses.Enqueue(response);
            }

            public AiHttpTransportResponse PostJson(string endpointUrl, string jsonBody, int timeoutMs)
            {
                return PostJson(endpointUrl, jsonBody, timeoutMs, null);
            }

            public AiHttpTransportResponse PostJson(string endpointUrl, string jsonBody, int timeoutMs, IReadOnlyDictionary<string, string> headers)
            {
                CallCount++;
                LastUrl = endpointUrl;
                LastBody = jsonBody;
                LastHeaders = headers;
                return _responses.Count > 0
                    ? _responses.Dequeue()
                    : new AiHttpTransportResponse { StatusCode = 500, Body = string.Empty };
            }
        }

        private static AiHttpTransportResponse ChatOk(string content)
        {
            string escaped = content.Replace("\\", "\\\\").Replace("\"", "\\\"");
            return new AiHttpTransportResponse
            {
                StatusCode = 200,
                Body = "{\"choices\":[{\"message\":{\"content\":\"" + escaped + "\"}}]}"
            };
        }

        private const string ExplainJson =
            "{\"type\":\"explain\",\"paragraphs\":[\"第一段讲解。\",\"第二段讲解。\"],\"suggestedFollowUps\":[\"周期怎么求\"]}";

        private static void TestDirectProviderAsk()
        {
            // 未配置：不发请求，直接 Failed
            var noKeyTransport = new StubTransport();
            var noKeyProvider = new DirectAiAnswerProvider(
                () => string.Empty, noKeyTransport, () => new AiCustomSettings());
            AiAnswerProviderResult noKey = noKeyProvider.Ask(ExplainRequest("x.pptx"));
            TestAssert.Equal(AiAnswerOutcomeKind.Failed, noKey.Kind, "未填 Key 返回 Failed");
            TestAssert.Equal(0, noKeyTransport.CallCount, "未填 Key 不发请求");

            // 正常 200
            var transport = new StubTransport();
            transport.Enqueue(ChatOk(ExplainJson));
            var provider = new DirectAiAnswerProvider(() => string.Empty, transport, ConfiguredSettings);
            AiAnswerProviderResult ok = provider.Ask(ExplainRequest("x.pptx"));
            TestAssert.Equal(AiAnswerOutcomeKind.Ok, ok.Kind, "200 合法 JSON 返回 Ok");
            TestAssert.Equal(ExplainJson, ok.ResponseJson, "Ok 透传模型 JSON");
            TestAssert.Equal("https://api.deepseek.com/v1/chat/completions", transport.LastUrl, "请求地址拼 completions");
            TestAssert.True(transport.LastHeaders != null
                && transport.LastHeaders.ContainsKey("Authorization")
                && transport.LastHeaders["Authorization"] == "Bearer sk-test-123", "带 Bearer Key 头");
            TestAssert.True(transport.LastBody.Contains("response_format"), "首发带 JSON 模式");

            // 思考标签包裹也能解析
            var thinkTransport = new StubTransport();
            thinkTransport.Enqueue(ChatOk("<think>推理中</think>" + ExplainJson));
            var thinkProvider = new DirectAiAnswerProvider(() => string.Empty, thinkTransport, ConfiguredSettings);
            TestAssert.Equal(AiAnswerOutcomeKind.Ok, thinkProvider.Ask(ExplainRequest("x.pptx")).Kind, "思考标签包裹仍 Ok");

            // 400 → 去掉 JSON 模式重试一次
            var retryTransport = new StubTransport();
            retryTransport.Enqueue(new AiHttpTransportResponse { StatusCode = 400, Body = "{}" });
            retryTransport.Enqueue(ChatOk(ExplainJson));
            var retryProvider = new DirectAiAnswerProvider(() => string.Empty, retryTransport, ConfiguredSettings);
            AiAnswerProviderResult retried = retryProvider.Ask(ExplainRequest("x.pptx"));
            TestAssert.Equal(AiAnswerOutcomeKind.Ok, retried.Kind, "400 后无 JSON 模式重试成功");
            TestAssert.Equal(2, retryTransport.CallCount, "重试恰好一次");
            TestAssert.True(!retryTransport.LastBody.Contains("response_format"), "重试请求不带 response_format");

            // 状态映射
            AssertMapping(new AiHttpTransportResponse { StatusCode = 401, Body = "{}" }, AiAnswerOutcomeKind.Failed, "401 → Failed");
            AssertMapping(new AiHttpTransportResponse { StatusCode = 429, Body = "{}" }, AiAnswerOutcomeKind.Quota, "429 → Quota");
            AssertMapping(new AiHttpTransportResponse { StatusCode = 302, Body = string.Empty }, AiAnswerOutcomeKind.Offline, "302 → Offline");
            AssertMapping(new AiHttpTransportResponse { IsNetworkFailure = true }, AiAnswerOutcomeKind.Offline, "网络失败 → Offline");
            AssertMapping(new AiHttpTransportResponse { IsTimeout = true }, AiAnswerOutcomeKind.Failed, "超时 → Failed");
            AssertMapping(ChatOk("这不是 JSON"), AiAnswerOutcomeKind.Failed, "200 坏内容 → Failed");
        }

        private static void AssertMapping(AiHttpTransportResponse response, AiAnswerOutcomeKind expected, string name)
        {
            var transport = new StubTransport();
            transport.Enqueue(response);
            var provider = new DirectAiAnswerProvider(() => string.Empty, transport, ConfiguredSettings);
            TestAssert.Equal(expected, provider.Ask(ExplainRequest("x.pptx")).Kind, name);
        }

        private static void TestTestConnectionMapping()
        {
            var okTransport = new StubTransport();
            okTransport.Enqueue(ChatOk("收到"));
            TestAssert.True(DirectAiAnswerProvider.TestConnection(ConfiguredSettings(), okTransport) == null, "200 视为连接成功");

            var authTransport = new StubTransport();
            authTransport.Enqueue(new AiHttpTransportResponse { StatusCode = 401, Body = "{}" });
            string authError = DirectAiAnswerProvider.TestConnection(ConfiguredSettings(), authTransport);
            TestAssert.True(authError != null && authError.Contains("Key"), "401 提示 Key 问题");

            var notFoundTransport = new StubTransport();
            notFoundTransport.Enqueue(new AiHttpTransportResponse { StatusCode = 404, Body = "{}" });
            string nfError = DirectAiAnswerProvider.TestConnection(ConfiguredSettings(), notFoundTransport);
            TestAssert.True(nfError != null && nfError.Contains("模型"), "404 提示检查模型");

            var netTransport = new StubTransport();
            netTransport.Enqueue(new AiHttpTransportResponse { IsNetworkFailure = true });
            string netError = DirectAiAnswerProvider.TestConnection(ConfiguredSettings(), netTransport);
            TestAssert.True(netError != null && netError.Contains("网络"), "网络失败提示网络");

            string incomplete = DirectAiAnswerProvider.TestConnection(new AiCustomSettings(), okTransport);
            TestAssert.True(incomplete != null && incomplete.Contains("填完整"), "未填完整先提示补填");
        }

        private sealed class CountingProvider : IAiAnswerProvider
        {
            public int Calls;
            public AiAnswerProviderResult Ask(AiAnswerRequest request)
            {
                Calls++;
                return AiAnswerProviderResult.Ok(ExplainJson);
            }
        }

        private static void TestCacheProviderTagIsolation()
        {
            string dir = Path.Combine(Path.GetTempPath(), "sk-byok-cache-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string filePath = Path.Combine(dir, "课件.pptx");
            File.WriteAllText(filePath, "fake-pptx-content");
            try
            {
                var inner = new CountingProvider();
                var tagA = new CachingAiAnswerProvider(inner, () => dir, null, "custom:deepseek:deepseek-chat");
                tagA.Ask(ExplainRequest(filePath));
                tagA.Ask(ExplainRequest(filePath));
                TestAssert.Equal(1, inner.Calls, "同标签第二次命中缓存");

                var tagB = new CachingAiAnswerProvider(inner, () => dir, null, "custom:glm:glm-4.6");
                tagB.Ask(ExplainRequest(filePath));
                TestAssert.Equal(2, inner.Calls, "换标签不命中旧缓存");

                var relay = new CachingAiAnswerProvider(inner, () => dir, null, "relay");
                relay.Ask(ExplainRequest(filePath));
                TestAssert.Equal(3, inner.Calls, "relay 标签也不命中 custom 缓存");
                relay.Ask(ExplainRequest(filePath));
                TestAssert.Equal(3, inner.Calls, "relay 第二次命中自己的缓存");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        // v1.6.4 复查（Hydrogen 审查）六项修复的回归测试
        private static void TestReviewFixes()
        {
            // 1) 动态标签：同一实例在标签变化后按新标签读写，不串旧缓存
            string dir = Path.Combine(Path.GetTempPath(), "sk-byok-dyntag-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string filePath = Path.Combine(dir, "课件.pptx");
            File.WriteAllText(filePath, "fake-pptx-content");
            try
            {
                string liveTag = "custom:deepseek:deepseek-chat";
                var inner = new CountingProvider();
                var provider = new CachingAiAnswerProvider(inner, () => dir, null, liveTag, () => liveTag);
                provider.Ask(ExplainRequest(filePath));
                provider.Ask(ExplainRequest(filePath));
                TestAssert.Equal(1, inner.Calls, "动态标签：同标签第二次命中");
                liveTag = "custom:glm:glm-4.6";
                provider.Ask(ExplainRequest(filePath));
                TestAssert.Equal(2, inner.Calls, "动态标签：换标签后不命中旧缓存");
                liveTag = "custom:deepseek:deepseek-chat";
                provider.Ask(ExplainRequest(filePath));
                TestAssert.Equal(2, inner.Calls, "动态标签：切回来命中原缓存");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }

            // 2) 标签归一化对称：空标签记录与 relay 互通，读写口径一致
            string dir2 = Path.Combine(Path.GetTempPath(), "sk-byok-normtag-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir2);
            try
            {
                var record = new AiAnswerRecord
                {
                    FileFingerprint = "fp-norm",
                    PageNumber = 0,
                    Action = "explain",
                    Variant = string.Empty,
                    ResponseJson = "{\"type\":\"explain\"}",
                    ProviderTag = string.Empty
                };
                AiAnswerCacheManager.Put(dir2, record);
                TestAssert.True(AiAnswerCacheManager.TryGet(dir2, "fp-norm", 0, "explain", string.Empty, string.Empty) != null,
                    "归一化：空标签 TryGet 命中空标签记录");
                TestAssert.True(AiAnswerCacheManager.TryGet(dir2, "fp-norm", 0, "explain", string.Empty, "relay") != null,
                    "归一化：relay 标签命中空标签记录");
                TestAssert.True(AiAnswerCacheManager.TryGet(dir2, "fp-norm", 0, "explain", string.Empty, "custom:x:y") == null,
                    "归一化：异标签不命中");
            }
            finally
            {
                try { Directory.Delete(dir2, true); } catch { }
            }

            // 3) 空 ActionKey 直接失败且不发请求
            var guardTransport = new StubTransport();
            var guardProvider = new DirectAiAnswerProvider(() => string.Empty, guardTransport, ConfiguredSettings);
            AiAnswerRequest badAction = ExplainRequest("x.pptx");
            badAction.Action = (AiActionKind)999;
            AiAnswerProviderResult guardResult = guardProvider.Ask(badAction);
            TestAssert.Equal(AiAnswerOutcomeKind.Failed, guardResult.Kind, "空 ActionKey 直接失败");
            TestAssert.Equal(0, guardTransport.CallCount, "空 ActionKey 不发请求");

            // 4) 历史含空轮次不崩、空问答被跳过
            AiAnswerRequest histRequest = ExplainRequest("x.pptx");
            histRequest.History = new List<AiHistoryTurn>
            {
                null,
                new AiHistoryTurn("   ", "有答没问"),
                new AiHistoryTurn("上一轮问了什么", "上一轮答了什么")
            };
            string histPrompt = DirectAiAnswerProvider.BuildPrompt(histRequest);
            TestAssert.True(histPrompt.Contains("上一轮问了什么"), "历史清洗保留有效轮次");
            TestAssert.True(!histPrompt.Contains("有答没问"), "历史清洗跳过空问轮次");

            // 5) 围栏后带 } 的说明文字不破坏 JSON 提取
            string fenced = DirectAiAnswerProvider.ExtractJson(
                "```json\n{\"type\":\"explain\",\"paragraphs\":[\"甲\"]}\n```\n备注：集合符号 } 到此结束");
            TestAssert.Equal("{\"type\":\"explain\",\"paragraphs\":[\"甲\"]}", fenced, "围栏后带花括号说明时仍提取出 JSON");
        }

        private static void TestFactorySelection()
        {
            string dir = Path.Combine(Path.GetTempPath(), "sk-byok-factory-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                CachingAiAnswerProvider relayProvider = AiProviderFactory.CreateCachingProvider(() => dir);
                TestAssert.True(relayProvider.InnerProvider is HttpAiAnswerProvider, "无自定义设置时工厂给中转提供者");
                TestAssert.Equal("relay", relayProvider.ProviderTag, "中转标签为 relay");

                AiCustomSettingsStore.Save(dir, ConfiguredSettings());
                CachingAiAnswerProvider customProvider = AiProviderFactory.CreateCachingProvider(() => dir);
                TestAssert.True(customProvider.InnerProvider is DirectAiAnswerProvider, "切自定义且已配置时工厂给直连提供者");
                TestAssert.Equal(ConfiguredSettings().ProviderTag, customProvider.ProviderTag, "自定义标签随设置");

                AiCustomSettings off = ConfiguredSettings();
                off.UseCustom = false;
                AiCustomSettingsStore.Save(dir, off);
                CachingAiAnswerProvider backToRelay = AiProviderFactory.CreateCachingProvider(() => dir);
                TestAssert.True(backToRelay.InnerProvider is HttpAiAnswerProvider, "关掉自定义开关回到中转");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        // Neon 复审（2026-12-05）12 项的回归：响应清洗、标签构成、测试连接验体、
        // 围栏提取、设置反序列化默认值
        private static void TestNeonReviewFixes()
        {
            // 1) 清洗：Markdown/LaTeX 残留清掉，type 强制为请求动作
            string dirty = "{\"type\":\"quiz\",\"paragraphs\":[\"**重点** 是 $\\\\frac{1}{2}$ 与 $\\\\pi$。\"],\"suggestedFollowUps\":[\"追问一\"]}";
            string cleaned = AiResponseSanitizer.Sanitize(dirty, "explain", true);
            TestAssert.True(cleaned != null, "清洗：explain 脏响应可清洗");
            TestAssert.True(cleaned.Contains("\"type\":\"explain\""), "清洗：type 强制为请求动作");
            TestAssert.True(!cleaned.Contains("**") && !cleaned.Contains("$"), "清洗：Markdown 与 $ 残留清掉");
            TestAssert.True(cleaned.Replace("\\/", "/").Contains("(1)/(2)") && cleaned.Contains("π"), "清洗：frac 与 LaTeX 符号转成可读文本");

            // 2) 追问清洗：不要追问时清空；要时去标点、去重、截 15 字、最多 3 条
            string noSug = AiResponseSanitizer.Sanitize(ExplainJson, "explain", false);
            TestAssert.True(noSug != null && noSug.Contains("\"suggestedFollowUps\":[]"), "清洗：wantSuggestions=false 时追问清空");
            string sug = "{\"type\":\"explain\",\"paragraphs\":[\"正文\"],\"suggestedFollowUps\":[\"「追问一」\",\"追问一\",\"这是一个超过十五个字的很长很长的追问\",\"追问二\",\"追问三\",\"追问四\"]}";
            string sugCleaned = AiResponseSanitizer.Sanitize(sug, "explain", true);
            AiAnswerParsedResult sugParsed = AiAnswerResultParser.Parse(sugCleaned);
            TestAssert.True(sugParsed.IsSuccess, "清洗：追问清洗后仍可解析");
            TestAssert.Equal(3, sugParsed.SuggestedFollowUps.Count, "清洗：追问去重后最多 3 条");
            TestAssert.Equal("追问一", sugParsed.SuggestedFollowUps[0], "清洗：追问首尾标点剥掉且去重");

            // 3) quiz：answerIndex 字符串数字可转；结构不对（拿 explain 的身子答 quiz）判失败
            string quizStr = "{\"type\":\"quiz\",\"questions\":[{\"stem\":\"题干\",\"options\":[\"甲\",\"乙\"],\"answerIndex\":\"1\",\"explain\":\"因为乙\"}],\"suggestedFollowUps\":[]}";
            string quizCleaned = AiResponseSanitizer.Sanitize(quizStr, "quiz", true);
            TestAssert.True(quizCleaned != null && quizCleaned.Contains("\"answerIndex\":1"), "清洗：answerIndex 字符串转整数");
            TestAssert.True(AiResponseSanitizer.Sanitize(ExplainJson, "quiz", true) == null, "清洗：动作结构不符判失败");

            // 4) freeask：非字符串段落丢弃，全丢判失败；keypoints 易错点混入数字判失败
            string fa = "{\"type\":\"freeask\",\"paragraphs\":[123,\"正文内容\"],\"suggestedFollowUps\":[]}";
            TestAssert.True(AiResponseSanitizer.Sanitize(fa, "freeask", true) != null, "清洗：freeask 丢弃非字符串段落");
            string faBad = "{\"type\":\"freeask\",\"paragraphs\":[123],\"suggestedFollowUps\":[]}";
            TestAssert.True(AiResponseSanitizer.Sanitize(faBad, "freeask", true) == null, "清洗：freeask 段落全无效判失败");
            string kpBad = "{\"type\":\"keypoints\",\"points\":[\"要点\"],\"pitfalls\":[123],\"suggestedFollowUps\":[]}";
            TestAssert.True(AiResponseSanitizer.Sanitize(kpBad, "keypoints", true) == null, "清洗：pitfalls 混入非字符串判失败");

            // 5) 缺 type 也能过（服务端同样是强制补齐）
            string noType = "{\"paragraphs\":[\"只有正文\"]}";
            string noTypeCleaned = AiResponseSanitizer.Sanitize(noType, "explain", true);
            TestAssert.True(noTypeCleaned != null && noTypeCleaned.Contains("\"type\":\"explain\""), "清洗：缺 type 时按请求动作补齐");

            // 6) MapResponse 带请求时走清洗：脏响应进来、干净 JSON 出去；动作不符判失败
            var explainRequest = new AiAnswerRequest { Action = AiActionKind.Explain, Variant = string.Empty };
            AiAnswerProviderResult mapped = DirectAiAnswerProvider.MapResponse(ChatOk(dirty.Replace("\"type\":\"quiz\"", "\"type\":\"explain\"")), explainRequest);
            TestAssert.Equal(AiAnswerOutcomeKind.Ok, mapped.Kind, "MapResponse：清洗后判成功");
            TestAssert.True(!mapped.ResponseJson.Contains("**"), "MapResponse：出去的 JSON 已清洗");
            var quizRequest = new AiAnswerRequest { Action = AiActionKind.Quiz, Variant = string.Empty };
            AiAnswerProviderResult mismatched = DirectAiAnswerProvider.MapResponse(ChatOk(ExplainJson), quizRequest);
            TestAssert.Equal(AiAnswerOutcomeKind.Failed, mismatched.Kind, "MapResponse：拿 explain 答 quiz 判失败不入缓存");

            // 7) 测试连接：200 也要验响应体
            var htmlTransport = new StubTransport();
            htmlTransport.Enqueue(new AiHttpTransportResponse { StatusCode = 200, Body = "<html><body>login</body></html>" });
            string htmlError = DirectAiAnswerProvider.TestConnection(ConfiguredSettings(), htmlTransport);
            TestAssert.True(htmlError != null && htmlError.Contains("对话格式"), "测试连接：200 的 HTML 页面不算成功");
            var nullChoicesTransport = new StubTransport();
            nullChoicesTransport.Enqueue(new AiHttpTransportResponse { StatusCode = 200, Body = "{\"choices\":null,\"base_resp\":{\"status_code\":1004}}" });
            string nullChoicesError = DirectAiAnswerProvider.TestConnection(ConfiguredSettings(), nullChoicesTransport);
            TestAssert.True(nullChoicesError != null && nullChoicesError.Contains("对话格式"), "测试连接：200 包业务错误不算成功");

            // 8) 围栏提取：前导文字、说明里带第二个代码块、闭合围栏与 } 同行
            TestAssert.Equal("{\"a\":1}", DirectAiAnswerProvider.ExtractJson("好的，如下：\n```json\n{\"a\":1}\n```\n注：{x}"), "提取：前导文字加围栏后说明");
            TestAssert.Equal("{\"a\":1}", DirectAiAnswerProvider.ExtractJson("```json\n{\"a\":1}\n```\n说明\n```\n{\"b\":2}\n```"), "提取：说明里带第二个代码块时截在第一个闭合围栏");
            TestAssert.Equal("{\"a\":1}", DirectAiAnswerProvider.ExtractJson("```json\n{\"a\":1}```\n说明{x}"), "提取：闭合围栏与 } 同行");

            // 9) 标签构成：地址尾斜杠不影响、换地址必变、预设大小写归一
            AiCustomSettings slash = ConfiguredSettings();
            slash.BaseUrl = "https://api.deepseek.com/v1/";
            TestAssert.Equal(ConfiguredSettings().ProviderTag, slash.ProviderTag, "标签：地址尾斜杠归一化");
            AiCustomSettings otherHost = ConfiguredSettings();
            otherHost.BaseUrl = "https://other.example.com/v1";
            TestAssert.True(otherHost.ProviderTag != ConfiguredSettings().ProviderTag, "标签：换地址标签必变");
            AiCustomSettings casePreset = ConfiguredSettings();
            casePreset.PresetId = "DeepSeek";
            TestAssert.True(casePreset.ProviderTag.StartsWith("custom:deepseek:", StringComparison.Ordinal), "标签：预设 ID 归一小写");

            // 10) 设置文件缺 PresetId 字段：反序列化默认值生效，标签不畸形
            string dir = Path.Combine(Path.GetTempPath(), "sk-byok-neon-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(
                    Path.Combine(dir, "ai-settings.json"),
                    "{\"UseCustom\":true,\"BaseUrl\":\"https://x.example.com/v1\",\"ApiKey\":\"k\",\"Model\":\"m\"}");
                AiCustomSettings loaded = AiCustomSettingsStore.Load(dir);
                TestAssert.Equal(AiProviderPresets.DeepSeekId, loaded.PresetId, "设置：缺字段时 PresetId 回默认");
                TestAssert.True(loaded.ProviderTag.StartsWith("custom:deepseek:m:", StringComparison.Ordinal), "设置：缺字段时标签不畸形");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }
    }
}
