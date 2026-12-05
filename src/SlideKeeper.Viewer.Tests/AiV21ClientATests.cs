using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer.Tests
{
    internal static class AiV21ClientATests
    {
        public static void RunAll()
        {
            TestContractExtensionsAndRequestBuilder();
            TestParserFreeAskAndSuggestedFollowUpsTolerance();
            TestPayloadNewFieldsAndHistoryTrimming();
            TestCachingFreeAskFirstTurnCacheAndFakeProvider();
            TestFreeAskCacheNormalizationHistoryAndTurnBypass();
            TestLogicInputBarValidationTurnAndSessionSuspension();
            TestInputBarControlLayoutKeysAndPanelIntegration();
            TestMainFormOutsideClickDefocusVsDismiss();
        }

        private static void TestContractExtensionsAndRequestBuilder()
        {
            TestAssert.Equal(4, (int)AiActionKind.FreeAsk, "AiActionKind.FreeAsk 枚举值为 4");

            var defaultReq = new AiAnswerRequest();
            TestAssert.Equal(string.Empty, defaultReq.Question, "AiAnswerRequest.Question 默认空串");
            TestAssert.Equal(string.Empty, defaultReq.FollowUpSource, "AiAnswerRequest.FollowUpSource 默认空串");
            TestAssert.Equal(1, defaultReq.TurnIndex, "AiAnswerRequest.TurnIndex 默认为 1");
            TestAssert.Equal(null, defaultReq.History, "AiAnswerRequest.History 默认为 null");
            TestAssert.True(defaultReq.WantSuggestions, "AiAnswerRequest.WantSuggestions 默认为 true");

            var freeReq = new AiAnswerRequest { Action = AiActionKind.FreeAsk };
            TestAssert.Equal("freeask", freeReq.ActionKey, "FreeAsk ActionKey 为 freeask");
            TestAssert.Equal("explain", new AiAnswerRequest { Action = AiActionKind.Explain }.ActionKey, "Explain ActionKey 保持不变");
            TestAssert.Equal("hint", new AiAnswerRequest { Action = AiActionKind.Hint }.ActionKey, "Hint ActionKey 保持不变");
            TestAssert.Equal("quiz", new AiAnswerRequest { Action = AiActionKind.Quiz }.ActionKey, "Quiz ActionKey 保持不变");
            TestAssert.Equal("keypoints", new AiAnswerRequest { Action = AiActionKind.KeyPoints }.ActionKey, "KeyPoints ActionKey 保持不变");

            var turn = new AiHistoryTurn("问1", "答1");
            TestAssert.Equal("问1", turn.Q, "AiHistoryTurn.Q 正确");
            TestAssert.Equal("答1", turn.A, "AiHistoryTurn.A 正确");

            AiActionKind parsedKind;
            TestAssert.True(AiPanelLogic.TryParseActionKey("freeask", out parsedKind) && parsedKind == AiActionKind.FreeAsk, "TryParseActionKey 识别 freeask");

            AiPanelLogic logic = CreateLoadedPage14Logic();
            TestAssert.True(logic.TryBeginFreeAsk("为什么 2 不影响周期？"), "TryBeginFreeAsk 成功进入加载");
            AiAnswerRequest builtFree = AiAnswerRequestBuilder.Build(logic, "", "");
            TestAssert.True(builtFree != null, "FreeAsk RequestBuilder 构建成功");
            TestAssert.Equal("freeask", builtFree.ActionKey, "FreeAsk 请求 ActionKey=freeask");
            TestAssert.Equal("page", builtFree.ScopeType, "选页 FreeAsk ScopeType=page");
            TestAssert.Equal(14, builtFree.PageNumber, "选页 FreeAsk PageNumber=14");
            TestAssert.Equal("为什么 2 不影响周期？", builtFree.Question, "FreeAsk 请求携带 Question");
            TestAssert.Equal("typed", builtFree.FollowUpSource, "FreeAsk 请求 FollowUpSource=typed");
            TestAssert.Equal(1, builtFree.TurnIndex, "首轮 TurnIndex=1");
            TestAssert.True(builtFree.History != null && builtFree.History.Count == 0, "单A FreeAsk History 传空列表占位");
            TestAssert.True(builtFree.WantSuggestions, "FreeAsk WantSuggestions=true");
        }

        private static void TestParserFreeAskAndSuggestedFollowUpsTolerance()
        {
            // 1. freeask 正常解析（含 paragraphs + takeaway + suggestedFollowUps）
            string validFreeAskJson =
                "{\"type\":\"freeask\"," +
                "\"paragraphs\":[\"第一段讲解振幅。\",\"第二段讲解周期。\"]," +
                "\"takeaway\":\"记住：A 管高低，ω 管周期。\"," +
                "\"suggestedFollowUps\":[\"如果ω是负数？\",\"怎么左移π/6？\",\"出道类似题\"]}";
            AiAnswerParsedResult freeParsed = AiAnswerResultParser.Parse(validFreeAskJson);
            TestAssert.True(freeParsed.IsSuccess, "freeask 正常解析成功");
            TestAssert.Equal(AiParsedResultKind.FreeAsk, freeParsed.Kind, "freeask Kind 为 FreeAsk");
            TestAssert.Equal(2, freeParsed.Paragraphs.Count, "freeask 解析出 2 段正文");
            TestAssert.Equal("记住：A 管高低，ω 管周期。", freeParsed.Takeaway, "freeask 正确解析 takeaway");
            TestAssert.Equal(3, freeParsed.SuggestedFollowUps.Count, "freeask 正确解析 3 条 suggestedFollowUps");
            TestAssert.Equal("如果ω是负数？", freeParsed.SuggestedFollowUps[0], "第 1 条 suggestedFollowUps 一致");

            // 2. freeask 省略 takeaway / takeaway=null / 含空段落但至少 1 条非空
            AiAnswerParsedResult noTakeaway = AiAnswerResultParser.Parse("{\"type\":\"freeask\",\"paragraphs\":[\"只有一段\",\"  \"]}");
            TestAssert.True(noTakeaway.IsSuccess && noTakeaway.Kind == AiParsedResultKind.FreeAsk, "省略 takeaway 且含 1 条有效段落时 freeask 成功");
            TestAssert.Equal(1, noTakeaway.Paragraphs.Count, "空段落被过滤后剩 1 段");
            TestAssert.Equal(string.Empty, noTakeaway.Takeaway, "省略 takeaway 时默认空串");
            TestAssert.Equal(0, noTakeaway.SuggestedFollowUps.Count, "缺失 suggestedFollowUps 时为空列表");

            AiAnswerParsedResult badTakeawayType = AiAnswerResultParser.Parse("{\"type\":\"freeask\",\"paragraphs\":[\"一段\"],\"takeaway\":123}");
            TestAssert.True(badTakeawayType.IsSuccess && badTakeawayType.Takeaway == string.Empty, "takeaway 类型异常容错为空串不连带判失败");

            // 3. freeask 无效 paragraphs 判定失败
            string[] badFreeAsks = new[]
            {
                "{\"type\":\"freeask\"}",
                "{\"type\":\"freeask\",\"paragraphs\":[]}",
                "{\"type\":\"freeask\",\"paragraphs\":[\"\",\"   \"]}",
                "{\"type\":\"freeask\",\"paragraphs\":[123]}",
                "{\"type\":\"freeask\",\"paragraphs\":\"not_array\"}"
            };
            for (int i = 0; i < badFreeAsks.Length; i++)
            {
                AiAnswerParsedResult bad = AiAnswerResultParser.Parse(badFreeAsks[i]);
                TestAssert.False(bad.IsSuccess, "无效 freeask #" + i + " 判失败");
            }

            // 4. 全部类型容错解析 suggestedFollowUps（缺失 / null / 非数组 / 坏元素 / 超长 / 去重截断）
            string[] baseJsons = new[]
            {
                "{\"type\":\"explain\",\"paragraphs\":[\"讲解\"],\"suggestedFollowUps\":null}",
                "{\"type\":\"hint\",\"step1\":\"一\",\"step2\":\"二\",\"conclusion\":\"三\",\"suggestedFollowUps\":\"bad_type\"}",
                "{\"type\":\"quiz\",\"questions\":[{\"stem\":\"题\",\"options\":[\"A\",\"B\"],\"answerIndex\":0,\"explain\":\"解\"}],\"suggestedFollowUps\":[null,123,{},\"   \",\"追问A\",\"追问A\"]}",
                "{\"type\":\"keypoints\",\"points\":[\"重点1\"],\"suggestedFollowUps\":[\"这是一条肯定超过十五个字的追问问题测试\",\"短追问2\",\"短追问3\",\"第4条应被截断\"]}",
                "{\"type\":\"freeask\",\"paragraphs\":[\"自由答\"],\"suggestedFollowUps\":[123,false,\"\",\"这个超长字符串一共有二十五个字左右用来验证截断容错机制\"]}"
            };

            AiAnswerParsedResult rNull = AiAnswerResultParser.Parse(baseJsons[0]);
            TestAssert.True(rNull.IsSuccess && rNull.SuggestedFollowUps.Count == 0, "explain suggestedFollowUps=null 不失败且得空列表");

            AiAnswerParsedResult rBadType = AiAnswerResultParser.Parse(baseJsons[1]);
            TestAssert.True(rBadType.IsSuccess && rBadType.SuggestedFollowUps.Count == 0, "hint suggestedFollowUps 非数组不失败且得空列表");

            AiAnswerParsedResult rMixed = AiAnswerResultParser.Parse(baseJsons[2]);
            TestAssert.True(rMixed.IsSuccess && rMixed.SuggestedFollowUps.Count == 1 && rMixed.SuggestedFollowUps[0] == "追问A", "quiz 过滤坏元素/空串/重复后保留合法追问");

            AiAnswerParsedResult rOverlong = AiAnswerResultParser.Parse(baseJsons[3]);
            TestAssert.True(
                rOverlong.IsSuccess
                && rOverlong.SuggestedFollowUps.Count == 3
                && rOverlong.SuggestedFollowUps[0].Length <= AiAnswerResultParser.MaxSuggestedFollowUpLength,
                "keypoints 超长追问安全截断且最多保留 3 条");

            AiAnswerParsedResult rFreeBadAndLong = AiAnswerResultParser.Parse(baseJsons[4]);
            TestAssert.True(
                rFreeBadAndLong.IsSuccess
                && rFreeBadAndLong.SuggestedFollowUps.Count == 1
                && rFreeBadAndLong.SuggestedFollowUps[0].Length <= AiAnswerResultParser.MaxSuggestedFollowUpLength,
                "freeask 混入坏元素与超长串不连带判主结果失败");

            string summary = AiAnswerResultParser.BuildFollowUpContextSummary(freeParsed, 2000);
            TestAssert.True(summary.Contains("第一段讲解振幅") && summary.Contains("记住：A 管高低"), "FreeAsk 追问上下文摘要包含正文与结论条");
        }

        private static void TestPayloadNewFieldsAndHistoryTrimming()
        {
            // 1. 老动作默认新字段语义
            var oldReq = new AiAnswerRequest
            {
                FileName = "三角函数.pptx",
                EntryMode = AiScopeEntryMode.Whole,
                Action = AiActionKind.Explain
            };
            AiTutorRequestPayload oldPayload = AiTutorPayloadBuilder.BuildPayload(oldReq, "dev1");
            TestAssert.Equal(string.Empty, oldPayload.Question, "老动作 payload question 空串");
            TestAssert.Equal(string.Empty, oldPayload.FollowUpSource, "老动作 payload followUpSource 空串");
            TestAssert.Equal(1, oldPayload.TurnIndex, "老动作 payload turnIndex=1");
            TestAssert.Equal(null, oldPayload.History, "老动作 payload history=null");
            TestAssert.True(oldPayload.WantSuggestions, "老动作 payload wantSuggestions=true");

            // 2. FreeAsk 新字段组装 + question 截 300 + history 最多 3 条 / q<=150 / a<=400
            var longHistory = new List<AiHistoryTurn>
            {
                new AiHistoryTurn("最旧1", "最旧答1"),
                new AiHistoryTurn("最旧2", "最旧答2"),
                new AiHistoryTurn("  " + new string('Q', 200), new string('A', 500)),
                null,
                new AiHistoryTurn("   ", "  "),
                new AiHistoryTurn("倒数第二问", "倒数第二答"),
                new AiHistoryTurn("最近一问", "最近一答")
            };

            var freeReq = new AiAnswerRequest
            {
                FileName = "三角函数.pptx",
                Subject = "数学",
                EntryMode = AiScopeEntryMode.Page,
                PageNumber = 5,
                Pages = new List<CoursePage> { new CoursePage { PageNumber = 5, Text = "第5页公式" } },
                Action = AiActionKind.FreeAsk,
                Question = "  " + new string('问', 350) + "  ",
                FollowUpSource = "TYPED",
                TurnIndex = 0,
                History = longHistory,
                WantSuggestions = false
            };

            AiTutorRequestPayload freePayload = AiTutorPayloadBuilder.BuildPayload(freeReq, "dev1");
            TestAssert.Equal("freeask", freePayload.Action, "FreeAsk payload action=freeask");
            TestAssert.Equal(300, freePayload.Question.Length, "question Trim 后超 300 截断至 300");
            TestAssert.Equal("typed", freePayload.FollowUpSource, "followUpSource 规范化为 typed");
            TestAssert.Equal(1, freePayload.TurnIndex, "turnIndex<=0 时钳制回 1");
            TestAssert.False(freePayload.WantSuggestions, "wantSuggestions=false 透传");
            TestAssert.True(freePayload.History != null && freePayload.History.Count == 3, "history 最多取最近 3 条有效轮次");
            TestAssert.Equal(150, freePayload.History[0].Q.Length, "history q 超 150 截断至 150");
            TestAssert.Equal(400, freePayload.History[0].A.Length, "history a 超 400 截断至 400");
            TestAssert.Equal("最近一问", freePayload.History[2].Q, "history 保留最新一条在末尾");

            // 验证 DataContractJsonSerializer 序列化字段名与 Order
            string serialized = AiTutorPayloadBuilder.SerializePayloadJson(freePayload);
            TestAssert.True(
                serialized.Contains("\"question\":")
                && serialized.Contains("\"followUpSource\":\"typed\"")
                && serialized.Contains("\"turnIndex\":1")
                && serialized.Contains("\"history\":[{\"q\":")
                && serialized.Contains("\"wantSuggestions\":false"),
                "DataContractJsonSerializer 正确序列化 Order 11~15 新字段");

            // 验证非法的 followUpSource 容错为空串
            AiTutorRequestPayload badSourcePayload = AiTutorPayloadBuilder.BuildPayload(
                new AiAnswerRequest { Action = AiActionKind.FreeAsk, Question = "测试问题", FollowUpSource = "hacked", TurnIndex = 4 },
                "dev1");
            TestAssert.Equal(string.Empty, badSourcePayload.FollowUpSource, "非法 followUpSource 降级为空串");
            TestAssert.Equal(4, badSourcePayload.TurnIndex, "合法 turnIndex=4 保留");

            // 3. 总长超阈值从最旧丢（验证 1800 逻辑，并验证空列表占位）
            var emptyHistoryPlaceholder = new AiAnswerRequest
            {
                Action = AiActionKind.FreeAsk,
                Question = "为什么？",
                History = new List<AiHistoryTurn>()
            };
            TestAssert.Equal(null, AiTutorPayloadBuilder.BuildPayload(emptyHistoryPlaceholder, "dev1").History, "空 history 列表占位序列化为 null");

            var overTotalHistory = new List<AiHistoryTurn>
            {
                new AiHistoryTurn(new string('甲', 150), new string('乙', 400)), // 550
                new AiHistoryTurn(new string('丙', 150), new string('丁', 400)), // 550 -> 1100
                new AiHistoryTurn(new string('戊', 150), new string('己', 400))  // 550 -> 1650
            };
            List<AiTutorHistoryTurnPayload> dropped = AiTutorPayloadBuilder.BuildHistoryPayload(overTotalHistory, 3, 200, 600, 1200);
            TestAssert.True(dropped != null && dropped.Count == 2 && dropped[0].Q.StartsWith("丙", StringComparison.Ordinal), "总长超限时从最旧条开始丢弃");

            List<AiTutorHistoryTurnPayload> underDefault = AiTutorPayloadBuilder.BuildHistoryPayload(overTotalHistory);
            TestAssert.True(underDefault != null && underDefault.Count == 3, "默认 1800 阈值下 3x(150+400)=1650 完整保留 3 条");
        }

        private static void TestCachingFreeAskFirstTurnCacheAndFakeProvider()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "SlideKeeperV21_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string cfgDir = Path.Combine(tempDir, "_Config");
                Directory.CreateDirectory(cfgDir);
                string slidePath = Path.Combine(tempDir, "1202_三角函数.pptx");
                File.WriteAllBytes(slidePath, Encoding.UTF8.GetBytes("fake-slide-bytes"));

                int innerCalls = 0;
                var fake = new FakeAiAnswerProvider();
                var countingInner = new DelegateProvider(r =>
                {
                    innerCalls++;
                    return fake.Ask(r);
                });
                var caching = new CachingAiAnswerProvider(countingInner, cfgDir);

                var req = new AiAnswerRequest
                {
                    FilePath = slidePath,
                    FileName = Path.GetFileName(slidePath),
                    EntryMode = AiScopeEntryMode.Page,
                    PageNumber = 14,
                    Action = AiActionKind.FreeAsk,
                    Question = "为什么 2 不改变周期？",
                    FollowUpSource = "typed",
                    TurnIndex = 1,
                    History = new List<AiHistoryTurn>()
                };

                AiAnswerProviderResult res1 = caching.Ask(req);
                AiAnswerProviderResult res2 = caching.Ask(req);

                TestAssert.Equal(AiAnswerOutcomeKind.Ok, res1.Kind, "Fake FreeAsk 第 1 次返回 Ok");
                TestAssert.Equal(AiAnswerOutcomeKind.Ok, res2.Kind, "Fake FreeAsk 第 2 次返回 Ok");
                TestAssert.False(res1.FromCache, "FreeAsk 首轮首次询问不来自缓存");
                TestAssert.True(res2.FromCache, "FreeAsk 首轮同问题第二次命中缓存（单C）");
                TestAssert.Equal(1, innerCalls, "FreeAsk 首轮同问题第二次不重复调 inner（单C）");
                TestAssert.True(AiHistoryCacheHelper.HasAnyForFile(cfgDir, slidePath), "FreeAsk 首轮问答写入磁盘缓存（单C）");

                AiAnswerParsedResult parsed = AiAnswerResultParser.Parse(res1.ResponseJson);
                TestAssert.True(
                    parsed.IsSuccess
                    && parsed.Kind == AiParsedResultKind.FreeAsk
                    && parsed.Paragraphs.Count >= 1
                    && !string.IsNullOrEmpty(parsed.Takeaway)
                    && parsed.SuggestedFollowUps.Count == 3,
                    "FakeAiAnswerProvider 返回合法 freeask JSON（paragraphs + takeaway + 3 条 suggestedFollowUps）");
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, true);
                    }
                }
                catch
                {
                }
            }
        }

        private static void TestFreeAskCacheNormalizationHistoryAndTurnBypass()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "SlideKeeperV21C_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string cfgDir = Path.Combine(tempDir, "_Config");
                Directory.CreateDirectory(cfgDir);
                string slidePath = Path.Combine(tempDir, "1202_三角函数.pptx");
                File.WriteAllBytes(slidePath, Encoding.UTF8.GetBytes("fake-slide-bytes-c"));

                int innerCalls = 0;
                var fake = new FakeAiAnswerProvider();
                var countingInner = new DelegateProvider(r =>
                {
                    innerCalls++;
                    return fake.Ask(r);
                });
                var caching = new CachingAiAnswerProvider(countingInner, cfgDir);

                Func<string, int, List<AiHistoryTurn>, AiAnswerRequest> makeReq = (q, turn, hist) => new AiAnswerRequest
                {
                    FilePath = slidePath,
                    FileName = Path.GetFileName(slidePath),
                    EntryMode = AiScopeEntryMode.Page,
                    PageNumber = 14,
                    Action = AiActionKind.FreeAsk,
                    Question = q,
                    FollowUpSource = "typed",
                    TurnIndex = turn,
                    History = hist
                };

                // 1. 首轮新问题：调 inner、不来自缓存
                AiAnswerProviderResult r1 = caching.Ask(makeReq("What   is   THIS?", 1, null));
                TestAssert.Equal(AiAnswerOutcomeKind.Ok, r1.Kind, "单C：首轮新问题返回 Ok");
                TestAssert.False(r1.FromCache, "单C：首轮新问题不来自缓存");
                TestAssert.Equal(1, innerCalls, "单C：首轮新问题调 inner 1 次");

                // 2. 仅空白差异的同问题：命中缓存
                AiAnswerProviderResult r2 = caching.Ask(makeReq("  What is THIS?  ", 1, new List<AiHistoryTurn>()));
                TestAssert.True(r2.FromCache, "单C：仅空白差异仍命中同一缓存");
                TestAssert.Equal(1, innerCalls, "单C：空白规范化命中不重复调 inner");

                // 2b. 大小写不同视为不同问题（v2.1.1 修复：CO 与 Co 不能撞键）
                AiAnswerProviderResult r2b = caching.Ask(makeReq("what is this?", 1, null));
                TestAssert.False(r2b.FromCache, "单C：大小写不同不命中缓存（CO/Co 语义不同）");
                TestAssert.Equal(2, innerCalls, "单C：大小写不同调 inner");

                // 3. 不同问题：不命中
                AiAnswerProviderResult r3 = caching.Ask(makeReq("另一个问题？", 1, null));
                TestAssert.False(r3.FromCache, "单C：不同问题不命中缓存");
                TestAssert.Equal(3, innerCalls, "单C：不同问题调 inner");

                // 4. 带 History 的追问：每次都透传，永不进缓存
                var history = new List<AiHistoryTurn> { new AiHistoryTurn("What is this?", "答复略") };
                AiAnswerProviderResult r4 = caching.Ask(makeReq("What is this?", 2, history));
                AiAnswerProviderResult r5 = caching.Ask(makeReq("What is this?", 2, history));
                TestAssert.False(r4.FromCache || r5.FromCache, "单C：带 History 的追问不读缓存");
                TestAssert.Equal(5, innerCalls, "单C：带 History 的追问每次都调 inner");

                // 5. TurnIndex>1（即使 History 为空）同样透传
                AiAnswerProviderResult r6 = caching.Ask(makeReq("What is this?", 2, null));
                TestAssert.False(r6.FromCache, "单C：TurnIndex>1 不读缓存");
                TestAssert.Equal(6, innerCalls, "单C：TurnIndex>1 调 inner");
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, true);
                    }
                }
                catch
                {
                }
            }
        }

        private static void TestLogicInputBarValidationTurnAndSessionSuspension()
        {
            var logic = new AiPanelLogic();
            string pathA = @"D:\课件\数学\1202_三角函数.pptx";
            string pathB = @"D:\课件\物理\1202_动量守恒.pdf";
            var pagesA = new List<CoursePage>
            {
                new CoursePage { PageNumber = 1, Text = "p1", FirstLine = "第一页" },
                new CoursePage { PageNumber = 14, Text = "例题 y=2sin(2x+π/3)", FirstLine = "例题页" }
            };

            // 1. 各状态输入条显隐、禁用与占位文案
            TestAssert.False(logic.ShowInputBar, "Closed 态隐藏输入条");
            logic.BeginOpen(pathA, "数学");
            TestAssert.False(logic.ShowInputBar, "页面提取 Loading 态隐藏输入条");
            logic.CompletePageLoad(pathA, pagesA);
            TestAssert.False(logic.ShowInputBar, "PickPage 态不显示输入条");

            logic.SelectWhole();
            TestAssert.True(logic.ShowInputBar && logic.IsInputBarEnabled, "Actions 整份态显示并启用输入条");
            TestAssert.Equal("关于整份课件，输入你想问的问题…", logic.InputPlaceholderText, "Actions 整份态占位文案正确");

            logic.ChangePage();
            logic.SelectPage(14);
            TestAssert.True(logic.ShowInputBar && logic.IsInputBarEnabled, "Actions 选页态显示并启用输入条");
            TestAssert.Equal("关于第 14 页，输入你想问的问题…", logic.InputPlaceholderText, "Actions 第 14 页占位文案正确");

            // 2. < 2 字校验失败，不发请求且保留草稿
            logic.DraftText = "a";
            TestAssert.False(logic.TryBeginFreeAsk("  a  "), "Trim 后不足 2 字符阻止提交");
            TestAssert.Equal(AiPanelLogic.FreeAskTooShortHint, logic.InputValidationMessage, "给出友好提示文案：再多写两个字让我看明白哦");
            TestAssert.Equal(AiPanelState.Actions, logic.State, "校验失败保持在 Actions 态");
            TestAssert.Equal("a", logic.DraftText, "校验失败不清空草稿");

            // 3. 合法提交 -> Result Loading 态（输入条可见但禁用）
            TestAssert.True(logic.TryBeginFreeAsk("  为什么振幅不改周期？  "), "合法自由提问提交成功");
            TestAssert.Equal(AiPanelState.Result, logic.State, "提交后进入 Result 态");
            TestAssert.Equal(AiResultPhase.Loading, logic.ResultPhase, "Result 阶段为 Loading");
            TestAssert.True(logic.ShowInputBar, "Result Loading 态输入条可见");
            TestAssert.False(logic.IsInputBarEnabled, "Result Loading 态输入条禁用防连点");
            TestAssert.Equal("继续追问，或输入你的新疑问…", logic.InputPlaceholderText, "Result 态占位文案正确");
            TestAssert.Equal(string.Empty, logic.DraftText, "成功提交后清空草稿");
            TestAssert.Equal(1, logic.TurnIndex, "第 1 轮 TurnIndex=1");
            TestAssert.Equal("为什么振幅不改周期？", logic.CurrentFreeAskQuestion, "记录规范化后的问题");
            TestAssert.False(logic.TryBeginFreeAsk("重复点击"), "Loading 期间拒绝二次提交");

            string freeJson1 = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.FreeAsk, "");
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(freeJson1), false), "完成第 1 轮 FreeAsk 加载");
            TestAssert.True(logic.IsInputBarEnabled, "Result Ready 态恢复启用输入条");

            // 4. 第 2 轮自由追问递增 TurnIndex 且携带上轮 Context
            TestAssert.True(logic.TryBeginFreeAsk("如果 ω 是负数怎么算？"), "Result Ready 态继续发起第 2 轮自由追问");
            TestAssert.Equal(2, logic.TurnIndex, "第 2 轮 TurnIndex=2");
            TestAssert.True(!string.IsNullOrEmpty(logic.ActiveContext), "第 2 轮携带上轮回答摘要作兜底上下文");
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(freeJson1), false);

            // 5. Result 态 Collapse 挂起 -> 同文件 BeginOpen 直接恢复（含轮次、结果、草稿、范围、动作）
            logic.DraftText = "未发出的草稿问题";
            logic.Collapse();
            TestAssert.Equal(AiPanelState.Closed, logic.State, "Collapse 后进入 Closed 态");
            TestAssert.Equal("未发出的草稿问题", logic.DraftText, "Collapse 后草稿保留在 Logic 中");

            bool needReloadSame = logic.BeginOpen(pathA, "数学");
            TestAssert.False(needReloadSame, "同文件重开直接复用不重新提取分页");
            TestAssert.Equal(AiPanelState.Result, logic.State, "同文件有挂起会话时直接恢复 Result 态");
            TestAssert.Equal(AiResultPhase.Ready, logic.ResultPhase, "恢复后 ResultPhase=Ready");
            TestAssert.Equal(AiActionKind.FreeAsk, logic.SelectedAction.Value, "恢复原动作 FreeAsk");
            TestAssert.Equal(14, logic.SelectedPageNumber, "恢复原选页 14");
            TestAssert.Equal(2, logic.TurnIndex, "恢复原轮次 TurnIndex=2");
            TestAssert.Equal("未发出的草稿问题", logic.DraftText, "恢复原输入草稿");
            TestAssert.True(logic.ParsedResult != null && logic.ParsedResult.IsSuccess, "恢复原解析结果");

            // 6. 挂起会话快照往返（切皮肤/字号）保留全部会话状态
            AiPanelViewSnapshot snap = logic.ExportSnapshot();
            var restoredFromSnap = new AiPanelLogic();
            restoredFromSnap.RestoreSnapshot(snap);
            TestAssert.Equal(AiPanelState.Result, restoredFromSnap.State, "快照恢复 Result 态");
            TestAssert.Equal(2, restoredFromSnap.TurnIndex, "快照保留 TurnIndex=2");
            TestAssert.Equal("未发出的草稿问题", restoredFromSnap.DraftText, "快照保留 DraftText");
            TestAssert.Equal("如果 ω 是负数怎么算？", restoredFromSnap.CurrentFreeAskQuestion, "快照保留 CurrentFreeAskQuestion");

            // 7. 显式点 ‹ 返回 -> 清除挂起结果与草稿、重置轮次，再收起重开不再恢复 Result
            TestAssert.True(logic.BackToActions(), "Result 态显式点 ‹ 返回成功");
            TestAssert.Equal(AiPanelState.Actions, logic.State, "回到 Actions 态");
            TestAssert.Equal(string.Empty, logic.DraftText, "显式返回清空 Result 草稿");
            TestAssert.Equal(1, logic.TurnIndex, "显式返回重置 TurnIndex=1");

            logic.DraftText = "动作页草稿";
            logic.Collapse();
            logic.BeginOpen(pathA);
            TestAssert.Equal(AiPanelState.Actions, logic.State, "返回后收起重开恢复 Actions 态而非旧 Result");
            TestAssert.Equal("动作页草稿", logic.DraftText, "Actions 态草稿在同文件收起重开后保留");

            // 8. 显式点 换一页 -> 清除结果与草稿
            TestAssert.True(logic.ChangePage(), "换一页成功");
            TestAssert.Equal(AiPanelState.PickPage, logic.State, "进入 PickPage 态");
            TestAssert.Equal(string.Empty, logic.DraftText, "换一页清空草稿");

            // 9. 打开不同文件 -> 按现有逻辑全量重置（含挂起中的 Result）
            logic.SelectPage(14);
            logic.SelectAction(AiActionKind.Hint);
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Hint, "")), false);
            logic.ToggleHintStep2();
            logic.DraftText = "A 文件草稿";
            logic.Collapse();
            TestAssert.True(logic.BeginOpen(pathB, "物理"), "打开不同文件触发重新加载");
            TestAssert.Equal(AiPanelState.Loading, logic.State, "异文件进入 Loading 态");
            TestAssert.Equal(string.Empty, logic.DraftText, "异文件清空旧草稿");
            TestAssert.Equal(null, logic.SelectedAction, "异文件清除旧挂起动作");
            logic.CompletePageLoad(pathB, new List<CoursePage>());
            TestAssert.Equal("关于整份课件，输入你想问的问题…", logic.InputPlaceholderText, "不可分页课件输入条占位文案为整份课件");
        }

        private static void TestInputBarControlLayoutKeysAndPanelIntegration()
        {
            // 1. 布局边界（1440 / 1.0x 与 840 / 1.25x 大字号无重叠）
            AiInputBarLayoutMetrics m1440 = AiInputBarLayoutHelper.ComputeLayoutMetrics(1440, 1.0f, 1.0f, 124, 56, 30);
            TestAssert.True(m1440.InputBoxRect.Height >= 60, "标准档输入框逻辑高度 >= 60px");
            TestAssert.True(m1440.SubmitButtonRect.Width >= 124 && m1440.SubmitButtonRect.Height >= 56, "标准档提问按钮 >= 124x56px");
            TestAssert.True(m1440.ClearHitRect.Width >= 40 && m1440.ClearHitRect.Height >= 40, "标准档清空 × 热区 >= 40x40px");
            TestAssert.True(m1440.InputBoxRect.Right < m1440.SubmitButtonRect.Left, "标准档输入框与提问按钮互不重叠");
            TestAssert.True(m1440.TextBoxRect.Right < m1440.ClearHitRect.Left, "标准档文本框与清空热区互不重叠");

            AiInputBarLayoutMetrics m840Large = AiInputBarLayoutHelper.ComputeLayoutMetrics(840, 1.0f, 1.25f, 155, 70, 38);
            TestAssert.True(
                m840Large.InputBoxRect.Height >= 75
                && m840Large.SubmitButtonRect.Width >= 155
                && m840Large.SubmitButtonRect.Height >= 70
                && m840Large.InputBoxRect.Right < m840Large.SubmitButtonRect.Left
                && m840Large.SubmitButtonRect.Right <= 840
                && m840Large.TextBoxRect.Right < m840Large.ClearHitRect.Left,
                "840px + 1.25x 大字号下输入条等比缩放且不重叠不越界");

            // 2. 纯逻辑常量与控件反射契约校验（无头环境不创建 WinForms 句柄，真实控件交互在 --xvfb-ai-smoke 验证）
            TestAssert.Equal(300, AiInputBarLayoutHelper.MaxInputLength, "AiInputBarLayoutHelper.MaxInputLength=300");
            TestAssert.Equal(60, AiInputBarLayoutHelper.InputMinHeightLogical, "输入框最小逻辑高 60px");
            TestAssert.Equal(124, AiInputBarLayoutHelper.ButtonMinWidthLogical, "提问按钮最小逻辑宽 124px");
            TestAssert.Equal(56, AiInputBarLayoutHelper.ButtonMinHeightLogical, "提问按钮最小逻辑高 56px");
            TestAssert.Equal(40, AiInputBarLayoutHelper.ClearHitSizeLogical, "清空热区逻辑尺寸 40x40px");
            TestAssert.Equal(20F, AiInputBarLayoutHelper.InputFontSizePt, "输入框字号基准 20pt");
            TestAssert.Equal(20F, AiInputBarLayoutHelper.ButtonFontSizePt, "提问按钮字号基准 20pt");

            Type inputBarType = typeof(AiInputBarControl);
            TestAssert.True(inputBarType.GetEvent("SubmitRequested", BindingFlags.Instance | BindingFlags.Public) != null, "AiInputBarControl 暴露 SubmitRequested 事件");
            TestAssert.True(inputBarType.GetProperty("DraftText", BindingFlags.Instance | BindingFlags.Public) != null, "AiInputBarControl 暴露 DraftText 属性");
            TestAssert.True(inputBarType.GetProperty("InputHasFocus", BindingFlags.Instance | BindingFlags.Public) != null, "AiInputBarControl 暴露 InputHasFocus 属性");
            TestAssert.True(inputBarType.GetMethod("SetPlaceholder", BindingFlags.Instance | BindingFlags.Public) != null, "AiInputBarControl 暴露 SetPlaceholder 方法");
            TestAssert.True(inputBarType.GetMethod("SetEnabled", BindingFlags.Instance | BindingFlags.Public) != null, "AiInputBarControl 暴露 SetEnabled 方法");
            TestAssert.True(inputBarType.GetMethod("DefocusInput", BindingFlags.Instance | BindingFlags.Public) != null, "AiInputBarControl 暴露 DefocusInput 方法");

            FieldInfo inputBarField = typeof(AiAnswerPanel).GetField("_inputBar", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo noticeBarField = typeof(AiAnswerPanel).GetField("_inputNoticeBar", BindingFlags.Instance | BindingFlags.NonPublic);
            TestAssert.True(
                inputBarField != null && inputBarField.FieldType == typeof(AiInputBarControl)
                && noticeBarField != null,
                "AiAnswerPanel 已接入 AiInputBarControl 与行内提示条");
        }

        private static void TestMainFormOutsideClickDefocusVsDismiss()
        {
            TestAssert.Equal(
                MainForm.AiOutsideClickOutcome.DefocusInput,
                MainForm.DecideOutsideClickOutcome(true, true),
                "输入条有焦点时，第一下外部点击只触发 DefocusInput 而不收面板");
            TestAssert.Equal(
                MainForm.AiOutsideClickOutcome.DismissPanel,
                MainForm.DecideOutsideClickOutcome(true, false),
                "输入条无焦点时，外部点击维持现有 DismissPanel 收起行为");
            TestAssert.Equal(
                MainForm.AiOutsideClickOutcome.Ignore,
                MainForm.DecideOutsideClickOutcome(false, true),
                "点击面板内部控件一律 Ignore 不失焦不收起");
            TestAssert.Equal(
                MainForm.AiOutsideClickOutcome.Ignore,
                MainForm.DecideOutsideClickOutcome(false, false),
                "面板内无焦点点击也返回 Ignore");

            MethodInfo resolveMethod = typeof(MainForm).GetMethod(
                "ResolveOutsideMouseDownAction",
                BindingFlags.Static | BindingFlags.NonPublic);
            TestAssert.True(resolveMethod != null, "MainForm 具备 ResolveOutsideMouseDownAction 判定方法");
        }

        private static AiPanelLogic CreateLoadedPage14Logic()
        {
            var logic = new AiPanelLogic();
            string path = @"D:\班级课件库\数学\2026-12\三角函数复习.pptx";
            logic.BeginOpen(path, "数学");
            logic.CompletePageLoad(path, new List<CoursePage>
            {
                new CoursePage { PageNumber = 14, Text = "求 y=2sin(2x+π/3) 周期", FirstLine = "例题：求周期" }
            });
            logic.SelectPage(14);
            return logic;
        }

        private sealed class DelegateProvider : IAiAnswerProvider
        {
            private readonly Func<AiAnswerRequest, AiAnswerProviderResult> _handler;

            public DelegateProvider(Func<AiAnswerRequest, AiAnswerProviderResult> handler)
            {
                _handler = handler;
            }

            public AiAnswerProviderResult Ask(AiAnswerRequest request)
            {
                return _handler(request);
            }
        }
    }
}
