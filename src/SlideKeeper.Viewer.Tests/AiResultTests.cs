using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer.Tests
{
    internal static class AiResultTests
    {
        public static void RunAll()
        {
            TestResultParserNormalFourTypes();
            TestResultParserMalformedAndBoundaryDegradation();
            TestFakeAiAnswerProviderCoverageAndVariants();
            TestResultPhaseStateMachineAndFiveStatuses();
            TestHintFoldingAndQuizInteraction();
            TestFollowUpChainingAndRetrySemantics();
            TestBackgroundAnswerRunnerAndCancellation();
            TestLayoutMetricsFontBoundsAndDualSkinTokens();
            TestRequestBuilderContextTruncationAndReflectionWiring();
        }

        private static void TestResultParserNormalFourTypes()
        {
            // 1. explain 正常解析（含 Unicode 转义与换行）
            string explainJson = "{\"type\":\"explain\",\"paragraphs\":[\"第一段：\\u4e09\\u89d2函数概念\",\"第二段\\n换行\"]}";
            AiAnswerParsedResult explain = AiAnswerResultParser.Parse(explainJson);
            TestAssert.True(explain.IsSuccess, "explain 正常解析成功");
            TestAssert.Equal(AiParsedResultKind.Explain, explain.Kind, "explain 类型正确");
            TestAssert.Equal(2, explain.Paragraphs.Count, "explain 解析出 2 段");
            TestAssert.Equal("第一段：三角函数概念", explain.Paragraphs[0], "explain 正确解码 \\u4e09\\u89d2 Unicode");
            TestAssert.Equal("第二段\n换行", explain.Paragraphs[1], "explain 正确解码 \\n 换行");

            // 2. hint 正常解析
            string hintJson = "{\"type\":\"hint\",\"step1\":\"先看系数\",\"step2\":\"代入公式\",\"conclusion\":\"答案是π\"}";
            AiAnswerParsedResult hint = AiAnswerResultParser.Parse(hintJson);
            TestAssert.True(hint.IsSuccess, "hint 正常解析成功");
            TestAssert.Equal(AiParsedResultKind.Hint, hint.Kind, "hint 类型正确");
            TestAssert.Equal("先看系数", hint.HintStep1, "hint step1 正确");
            TestAssert.Equal("代入公式", hint.HintStep2, "hint step2 正确");
            TestAssert.Equal("答案是π", hint.HintConclusion, "hint conclusion 正确");

            // 3. quiz 正常解析（2 题、4 选项、不同 answerIndex）
            string quizJson =
                "{\"type\":\"quiz\",\"questions\":[" +
                "{\"stem\":\"题1\",\"options\":[\"A1\",\"B1\",\"C1\",\"D1\"],\"answerIndex\":0,\"explain\":\"来看看为什么——选A\"}," +
                "{\"stem\":\"题2\",\"options\":[\"A2\",\"B2\",\"C2\",\"D2\"],\"answerIndex\":3,\"explain\":\"来看看为什么——选D\"}" +
                "]}";
            AiAnswerParsedResult quiz = AiAnswerResultParser.Parse(quizJson);
            TestAssert.True(quiz.IsSuccess, "quiz 正常解析成功");
            TestAssert.Equal(AiParsedResultKind.Quiz, quiz.Kind, "quiz 类型正确");
            TestAssert.Equal(2, quiz.Questions.Count, "quiz 解析出 2 题");
            TestAssert.Equal(4, quiz.Questions[0].Options.Count, "quiz 第 1 题 4 个选项");
            TestAssert.Equal(0, quiz.Questions[0].AnswerIndex, "quiz 第 1 题 answerIndex=0");
            TestAssert.Equal(3, quiz.Questions[1].AnswerIndex, "quiz 第 2 题 answerIndex=3");
            TestAssert.Equal("来看看为什么——选D", quiz.Questions[1].Explain, "quiz 第 2 题解析原文保留");

            // 4. keypoints 正常解析（含 pitfalls 非空、空数组、缺失/null 四种情况）
            string kpWithPitfalls = "{\"type\":\"keypoints\",\"points\":[\"点1\",\"点2\",\"点3\"],\"pitfalls\":[\"坑1\",\"坑2\"]}";
            AiAnswerParsedResult kp1 = AiAnswerResultParser.Parse(kpWithPitfalls);
            TestAssert.True(kp1.IsSuccess && kp1.Kind == AiParsedResultKind.KeyPoints, "keypoints 带易错点解析成功");
            TestAssert.Equal(3, kp1.KeyPoints.Count, "keypoints 3 条重点");
            TestAssert.Equal(2, kp1.Pitfalls.Count, "keypoints 2 条易错点");

            AiAnswerParsedResult kpEmptyPitfalls = AiAnswerResultParser.Parse("{\"type\":\"keypoints\",\"points\":[\"点1\"],\"pitfalls\":[]}");
            TestAssert.True(kpEmptyPitfalls.IsSuccess && kpEmptyPitfalls.Pitfalls.Count == 0, "keypoints 空 pitfalls 正常返回空列表");

            AiAnswerParsedResult kpNoPitfalls = AiAnswerResultParser.Parse("{\"type\":\"keypoints\",\"points\":[\"点1\"]}");
            TestAssert.True(kpNoPitfalls.IsSuccess && kpNoPitfalls.Pitfalls.Count == 0, "keypoints 省略 pitfalls 正常返回空列表");

            AiAnswerParsedResult kpNullPitfalls = AiAnswerResultParser.Parse("{\"type\":\"keypoints\",\"points\":[\"点1\"],\"pitfalls\":null}");
            TestAssert.True(kpNullPitfalls.IsSuccess && kpNullPitfalls.Pitfalls.Count == 0, "keypoints pitfalls=null 正常返回空列表");
        }

        private static void TestResultParserMalformedAndBoundaryDegradation()
        {
            string deepNested = new string('[', 90) + "1" + new string(']', 90);
            string[] invalidInputs = new[]
            {
                null,
                "",
                "   ",
                "{",
                "[]",
                "123",
                "\"hello\"",
                "{\"type\":\"explain\",\"paragraphs\":[\"ok\"]} trailing",
                "{\"type\":\"unknown\",\"paragraphs\":[\"ok\"]}",
                "{\"paragraphs\":[\"missing type\"]}",
                "{\"type\":123,\"paragraphs\":[\"ok\"]}",
                "{\"type\":\"explain\"}",
                "{\"type\":\"explain\",\"paragraphs\":[]}",
                "{\"type\":\"explain\",\"paragraphs\":[\"\"]}",
                "{\"type\":\"explain\",\"paragraphs\":[123]}",
                "{\"type\":\"hint\",\"step1\":\"a\",\"step2\":\"b\"}",
                "{\"type\":\"hint\",\"step1\":\"a\",\"step2\":\"\",\"conclusion\":\"c\"}",
                "{\"type\":\"hint\",\"step1\":1,\"step2\":\"b\",\"conclusion\":\"c\"}",
                "{\"type\":\"quiz\"}",
                "{\"type\":\"quiz\",\"questions\":[]}",
                "{\"type\":\"quiz\",\"questions\":[{\"stem\":\"q\",\"options\":[\"only1\"],\"answerIndex\":0,\"explain\":\"e\"}]}",
                "{\"type\":\"quiz\",\"questions\":[{\"stem\":\"q\",\"options\":[\"a\",\"b\",\"c\",\"d\"],\"explain\":\"e\"}]}",
                "{\"type\":\"quiz\",\"questions\":[{\"stem\":\"q\",\"options\":[\"a\",\"b\",\"c\",\"d\"],\"answerIndex\":1.5,\"explain\":\"e\"}]}",
                "{\"type\":\"quiz\",\"questions\":[{\"stem\":\"q\",\"options\":[\"a\",\"b\",\"c\",\"d\"],\"answerIndex\":\"1\",\"explain\":\"e\"}]}",
                "{\"type\":\"quiz\",\"questions\":[{\"stem\":\"q\",\"options\":[\"a\",\"b\",\"c\",\"d\"],\"answerIndex\":-1,\"explain\":\"e\"}]}",
                "{\"type\":\"quiz\",\"questions\":[{\"stem\":\"q\",\"options\":[\"a\",\"b\",\"c\",\"d\"],\"answerIndex\":4,\"explain\":\"e\"}]}",
                "{\"type\":\"quiz\",\"questions\":[{\"stem\":\"q\",\"options\":[\"a\",\"b\",\"c\",\"d\"],\"answerIndex\":1,\"explain\":\"\"}]}",
                "{\"type\":\"keypoints\",\"points\":[]}",
                "{\"type\":\"keypoints\",\"points\":[\"ok\"],\"pitfalls\":\"not_array\"}",
                "{\"type\":\"keypoints\",\"points\":[\"ok\"],\"pitfalls\":[42]}",
                deepNested
            };

            for (int i = 0; i < invalidInputs.Length; i++)
            {
                AiAnswerParsedResult res = AiAnswerResultParser.Parse(invalidInputs[i]);
                TestAssert.False(res.IsSuccess, "坏输入 #" + i + " 不抛异常且返回解析失败");
                TestAssert.Equal(AiParsedResultKind.Failed, res.Kind, "坏输入 #" + i + " Kind=Failed");
            }
        }

        private static void TestFakeAiAnswerProviderCoverageAndVariants()
        {
            var provider = new FakeAiAnswerProvider();
            AiActionKind[] actions = new[]
            {
                AiActionKind.Explain,
                AiActionKind.Hint,
                AiActionKind.Quiz,
                AiActionKind.KeyPoints
            };
            string[] variants = new[]
            {
                "",
                AiFollowUpVariants.Rephrase,
                AiFollowUpVariants.Example,
                AiFollowUpVariants.Detail
            };

            for (int a = 0; a < actions.Length; a++)
            {
                var payloads = new HashSet<string>(StringComparer.Ordinal);
                for (int v = 0; v < variants.Length; v++)
                {
                    var req = new AiAnswerRequest
                    {
                        FileName = "三角函数复习.pptx",
                        EntryMode = AiScopeEntryMode.Page,
                        PageNumber = 14,
                        Action = actions[a],
                        Variant = variants[v]
                    };

                    AiAnswerProviderResult raw = provider.Ask(req);
                    TestAssert.Equal(AiAnswerOutcomeKind.Ok, raw.Kind, actions[a] + "/" + variants[v] + " Fake 返回 Ok");
                    payloads.Add(raw.ResponseJson);

                    AiAnswerParsedResult parsed = AiAnswerResultParser.Parse(raw.ResponseJson);
                    TestAssert.True(parsed.IsSuccess, actions[a] + "/" + variants[v] + " Fake JSON 可被解析层正确解析");

                    if (actions[a] == AiActionKind.Explain)
                    {
                        TestAssert.Equal(AiParsedResultKind.Explain, parsed.Kind, "Explain 变体仍为 Explain 类型");
                        TestAssert.Equal(3, parsed.Paragraphs.Count, "Fake 讲解固定 3 段 (" + variants[v] + ")");
                    }
                    else if (actions[a] == AiActionKind.Hint)
                    {
                        TestAssert.Equal(AiParsedResultKind.Hint, parsed.Kind, "Hint 变体仍为 Hint 类型");
                        TestAssert.True(
                            !string.IsNullOrEmpty(parsed.HintStep1)
                            && !string.IsNullOrEmpty(parsed.HintStep2)
                            && !string.IsNullOrEmpty(parsed.HintConclusion),
                            "Fake 点拨包含完整三层 (" + variants[v] + ")");
                    }
                    else if (actions[a] == AiActionKind.Quiz)
                    {
                        TestAssert.Equal(AiParsedResultKind.Quiz, parsed.Kind, "Quiz 变体仍为 Quiz 类型");
                        TestAssert.Equal(2, parsed.Questions.Count, "Fake 出题固定 2 题 (" + variants[v] + ")");
                        TestAssert.True(
                            parsed.Questions[0].Options.Count == 4
                            && parsed.Questions[1].Options.Count == 4
                            && parsed.Questions[0].Explain.StartsWith("来看看为什么——", StringComparison.Ordinal)
                            && parsed.Questions[1].Explain.StartsWith("来看看为什么——", StringComparison.Ordinal),
                            "Fake 出题 4 选项且解析带「来看看为什么——」(" + variants[v] + ")");
                    }
                    else if (actions[a] == AiActionKind.KeyPoints)
                    {
                        TestAssert.Equal(AiParsedResultKind.KeyPoints, parsed.Kind, "KeyPoints 变体仍为 KeyPoints 类型");
                        TestAssert.Equal(3, parsed.KeyPoints.Count, "Fake 划重点固定 3 条 (" + variants[v] + ")");
                        TestAssert.Equal(2, parsed.Pitfalls.Count, "Fake 易错点固定 2 条 (" + variants[v] + ")");
                    }
                }

                TestAssert.Equal(4, payloads.Count, actions[a] + " 原始问答与 3 个追问变体文案互不相同");
            }
        }

        private static void TestResultPhaseStateMachineAndFiveStatuses()
        {
            AiPanelLogic logic = CreateLoadedPage14Logic();

            // 1. Loading -> Slow -> Ready（含独立缓存角标参数）
            TestAssert.True(logic.SelectAction(AiActionKind.Explain), "选中 Explain 进入 Result Loading");
            TestAssert.Equal(AiResultPhase.Loading, logic.ResultPhase, "初始 ResultPhase 为 Loading");
            TestAssert.False(logic.ShowFollowUpBar, "Loading 阶段隐藏追问条");
            TestAssert.True(logic.MarkAnswerSlow(), "7 秒未返回切至 Slow 阶段");
            TestAssert.Equal(AiResultPhase.Slow, logic.ResultPhase, "ResultPhase 变为 Slow");

            string explainJson = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Explain, "");
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(explainJson), true), "Slow 阶段仍可正常完成返回");
            TestAssert.Equal(AiResultPhase.Ready, logic.ResultPhase, "完成后进入 Ready");
            TestAssert.True(logic.ShowFollowUpBar, "Ready 阶段显示追问条");
            TestAssert.True(logic.IsResultFromCache, "独立参数控制缓存角标显示");
            TestAssert.True(logic.SetResultFromCache(false), "可独立切换隐藏缓存角标");
            TestAssert.False(logic.IsResultFromCache, "缓存角标已隐藏");

            // 2. 坏 JSON -> Failed 兜底态
            TestAssert.True(logic.BackToActions(), "返回动作页");
            logic.SelectAction(AiActionKind.Explain);
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok("{broken json"), false), "坏 JSON 被 CompleteAnswerLoad 接住");
            TestAssert.Equal(AiResultPhase.Failed, logic.ResultPhase, "坏 JSON 进入兜底 Failed 态");
            TestAssert.False(logic.ShowFollowUpBar, "Failed 态隐藏追问条");

            // 3. Offline / Quota 状态
            TestAssert.True(logic.RetryCurrentAsk(), "Failed 态可重试");
            TestAssert.Equal(AiResultPhase.Loading, logic.ResultPhase, "重试回到 Loading");
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Offline(), false);
            TestAssert.Equal(AiResultPhase.Offline, logic.ResultPhase, "进入 Offline 态");
            TestAssert.True(logic.RetryCurrentAsk(), "Offline 态可重试");
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Quota(), false);
            TestAssert.Equal(AiResultPhase.Quota, logic.ResultPhase, "进入 Quota 态");
            TestAssert.False(logic.RetryCurrentAsk(), "Quota 态不允许直接重发");

            // 4. Snapshot 保留与恢复
            logic.BackToActions();
            logic.SelectAction(AiActionKind.Quiz);
            string quizJson = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Quiz, "");
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(quizJson), true);
            logic.SelectQuizOption(1); // Q1 答对
            AiPanelViewSnapshot snap = logic.ExportSnapshot();

            var restored = new AiPanelLogic();
            restored.RestoreSnapshot(snap);
            TestAssert.Equal(AiPanelState.Result, restored.State, "快照恢复 Result 态");
            TestAssert.Equal(AiResultPhase.Ready, restored.ResultPhase, "快照恢复 Ready 阶段");
            TestAssert.True(restored.IsResultFromCache, "快照保留缓存角标标记");
            TestAssert.Equal(1, restored.QuizCorrectCount, "快照保留出题答对计数");

            // 进行中状态快照恢复时安全退回 Actions
            restored.BackToActions();
            restored.SelectAction(AiActionKind.Explain);
            AiPanelViewSnapshot loadingSnap = restored.ExportSnapshot();
            var restoredFromLoading = new AiPanelLogic();
            restoredFromLoading.RestoreSnapshot(loadingSnap);
            TestAssert.Equal(AiPanelState.Actions, restoredFromLoading.State, "Loading 快照恢复安全退回 Actions 态");
        }

        private static void TestHintFoldingAndQuizInteraction()
        {
            AiPanelLogic logic = CreateLoadedPage14Logic();

            // 点拨三层折叠
            logic.SelectAction(AiActionKind.Hint);
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Hint, "")), false);
            TestAssert.False(logic.HintStep2Expanded, "点拨第 2 层默认收起");
            TestAssert.False(logic.HintStep3Expanded, "点拨第 3 层默认收起");
            TestAssert.True(logic.ToggleHintStep2() && logic.HintStep2Expanded, "点击「看看关键一步」展开第 2 层");
            TestAssert.True(logic.ToggleHintStep3() && logic.HintStep3Expanded, "点击「实在想不出？看结论」展开第 3 层");
            TestAssert.True(logic.ToggleHintStep2() && !logic.HintStep2Expanded, "第 2 层点击「收起」可折叠回去");
            TestAssert.True(logic.ToggleHintStep3() && !logic.HintStep3Expanded, "第 3 层点击「收起」可折叠回去");

            // 出题作答（第1题答错 + 锁定，第2题答对 + 小结）
            logic.BackToActions();
            logic.SelectAction(AiActionKind.Quiz);
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Quiz, "")), false);
            TestAssert.Equal("第 1 题 / 共 2 题", logic.QuizProgressText, "第 1 题进度正确");
            TestAssert.Equal("", logic.QuizSummaryText, "未完成第 2 题时不显示小结");
            TestAssert.False(logic.AdvanceQuizNextQuestion(), "第 1 题未作答前不能跳下一题");

            TestAssert.True(logic.SelectQuizOption(2), "第 1 题选错项 C 成功");
            TestAssert.False(logic.SelectQuizOption(1), "第 1 题已锁定不可重复改选");
            TestAssert.Equal(0, logic.QuizCorrectCount, "第 1 题答错计数仍为 0");
            TestAssert.True(logic.AdvanceQuizNextQuestion(), "作答后点击下一题成功");
            TestAssert.Equal("第 2 题 / 共 2 题", logic.QuizProgressText, "第 2 题进度正确");

            TestAssert.True(logic.SelectQuizOption(2), "第 2 题选对项 C 成功");
            TestAssert.Equal(1, logic.QuizCorrectCount, "第 2 题答对后总对数为 1");
            TestAssert.Equal("这一组 2 题，答对 1 题", logic.QuizSummaryText, "第 2 题答完显示「这一组 2 题，答对 1 题」");
            TestAssert.False(logic.AdvanceQuizNextQuestion(), "第 2 题之后无下一题");
        }

        private static void TestFollowUpChainingAndRetrySemantics()
        {
            AiPanelLogic logic = CreateLoadedPage14Logic();
            logic.SelectAction(AiActionKind.KeyPoints);
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.KeyPoints, "")), false);

            // 第一次追问
            TestAssert.True(logic.BeginFollowUp(AiFollowUpVariants.Rephrase), "发起第 1 轮追问成功");
            TestAssert.Equal(AiActionKind.KeyPoints, logic.SelectedAction.Value, "追问保持动作类型不变");
            TestAssert.Equal(AiFollowUpVariants.Rephrase, logic.ActiveVariant, "记录追问 variant");
            TestAssert.True(!string.IsNullOrEmpty(logic.ActiveContext) && logic.ActiveContext.Length <= 2000, "追问携带截断 <=2000 的上轮摘要");

            // 追问遇到 Offline 后点重新试试，应重发同一个 variant 而不是清掉 variant
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Offline(), false);
            TestAssert.True(logic.RetryCurrentAsk(), "追问 Offline 重试成功");
            TestAssert.Equal(AiFollowUpVariants.Rephrase, logic.ActiveVariant, "重试保持当前 variant 不丢失");

            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.KeyPoints, AiFollowUpVariants.Rephrase)), false);
            TestAssert.Equal(AiResultPhase.Ready, logic.ResultPhase, "第 1 轮追问加载完成");

            // 追问结果仍可继续追问
            TestAssert.True(logic.BeginFollowUp(AiFollowUpVariants.Detail), "追问结果可继续发起第 2 轮追问");
            TestAssert.Equal(AiFollowUpVariants.Detail, logic.ActiveVariant, "第 2 轮追问更新 variant");
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.KeyPoints, AiFollowUpVariants.Detail)), false);
            TestAssert.Equal(AiResultPhase.Ready, logic.ResultPhase, "第 2 轮追问完成");

            // 返回始终回动作页
            TestAssert.True(logic.BackToActions(), "连续追问后返回仍回到 Actions 页");
            TestAssert.Equal(AiPanelState.Actions, logic.State, "状态为 Actions");
        }

        private static void TestBackgroundAnswerRunnerAndCancellation()
        {
            int callerThread = Thread.CurrentThread.ManagedThreadId;
            var uiQueue = new Queue<Action>();
            using (var bgDone = new ManualResetEventSlim(false))
            using (var uiDone = new ManualResetEventSlim(false))
            {
                var runner = new AiAnswerLoadRunner(null, act =>
                {
                    lock (uiQueue)
                    {
                        uiQueue.Enqueue(act);
                    }
                    uiDone.Set();
                });

                int workerThread = -1;
                AiAnswerProviderResult received = null;
                var req = new AiAnswerRequest { Action = AiActionKind.Explain, FileName = "三角函数复习.pptx" };
                bool started = runner.StartAsk(req, new FakeAiAnswerProvider(), res =>
                {
                    workerThread = Thread.CurrentThread.ManagedThreadId;
                    received = res;
                });

                // 在后台委托内部检查线程更准确，再验证收到结果
                TestAssert.True(started, "AiAnswerLoadRunner 提交后台询问成功");
                TestAssert.True(uiDone.Wait(5000), "后台询问完成并封送至 UI 队列");

                Action uiAct;
                lock (uiQueue)
                {
                    TestAssert.Equal(1, uiQueue.Count, "UI 队列恰好收到 1 次回调");
                    uiAct = uiQueue.Dequeue();
                }

                uiAct();
                TestAssert.True(received != null && received.Kind == AiAnswerOutcomeKind.Ok, "UI 回调收到 Ok 结果");
                TestAssert.Equal(callerThread, workerThread, "封送回调在调用方 UI 队列执行");

                // 再验证实际工作线程确为线程池（非调用线程）
                int askThread = -1;
                var bgCheckDone = new ManualResetEventSlim(false);
                var uiDone2 = new ManualResetEventSlim(false);
                runner.StartAsk(
                    req,
                    new ThreadCaptureProvider(tid => { askThread = tid; bgCheckDone.Set(); }),
                    _ => uiDone2.Set());
                TestAssert.True(bgCheckDone.Wait(5000), "后台线程实际执行 Provider.Ask");
                TestAssert.True(askThread != callerThread, "Provider.Ask 不在 UI 线程同步阻塞");
                uiDone2.Dispose();
                bgCheckDone.Dispose();
            }

            // CancelPending 丢弃过期回调 + 异常提供者安全降级为 Failed
            var staleQueue = new Queue<Action>();
            var syncRunner = new AiAnswerLoadRunner(w => { w(); return true; }, a => staleQueue.Enqueue(a));
            int staleHits = 0;
            syncRunner.StartAsk(new AiAnswerRequest { Action = AiActionKind.Explain }, new FakeAiAnswerProvider(), _ => staleHits++);
            syncRunner.CancelPending();
            while (staleQueue.Count > 0)
            {
                staleQueue.Dequeue()();
            }
            TestAssert.Equal(0, staleHits, "CancelPending 后旧请求结果被丢弃");

            AiAnswerProviderResult exResult = null;
            syncRunner.StartAsk(new AiAnswerRequest { Action = AiActionKind.Explain }, new ThrowingProvider(), r => exResult = r);
            while (staleQueue.Count > 0)
            {
                staleQueue.Dequeue()();
            }
            TestAssert.True(exResult != null && exResult.Kind == AiAnswerOutcomeKind.Failed, "异常 Provider 安全降级为 Failed");
        }

        private static void TestLayoutMetricsFontBoundsAndDualSkinTokens()
        {
            TestAssert.True(AiPanelLayoutHelper.ResultBodyFontSizePt >= 20F, "结果正文字号 >= 20pt");
            TestAssert.True(AiPanelLayoutHelper.QuizStemFontSizePt >= 20F, "出题题干字号 >= 20pt");
            TestAssert.True(AiPanelLayoutHelper.QuizOptionFontSizePt >= 20F, "出题选项字号 >= 20pt");
            TestAssert.True(AiPanelLayoutHelper.FollowUpPillFontSizePt >= 20F, "追问胶囊字号 >= 20pt");

            TestAssert.True(AiPanelLayoutHelper.ComputeQuizOptionMinHeight(1.0f, 1.0f) >= 64, "标准档出题选项高度 >= 64px");
            TestAssert.True(AiPanelLayoutHelper.ComputeQuizOptionMinHeight(1.0f, 1.25f) >= 80, "大屏 1.25x 出题选项等比 >= 80px");
            TestAssert.True(AiPanelLayoutHelper.ComputeFollowUpPillMinHeight(1.0f, 1.0f) >= 48, "标准档追问胶囊高度 >= 48px");
            TestAssert.True(AiPanelLayoutHelper.ComputeFollowUpPillMinHeight(1.0f, 1.25f) >= 60, "大屏 1.25x 追问胶囊等比 >= 60px");

            AiFollowUpBarLayoutMetrics bar1440 = AiPanelLayoutHelper.ComputeFollowUpBarLayout(
                1440, 1.0f, 1.0f, 52, 22, new[] { 188, 132, 188 }, new[] { 48, 48, 48 });
            TestAssert.True(
                bar1440.ShowPrefixLabel
                && bar1440.PillRects.Length == 3
                && bar1440.PrefixRect.Right < bar1440.PillRects[0].Left
                && bar1440.PillRects[0].Right < bar1440.PillRects[1].Left
                && bar1440.PillRects[1].Right < bar1440.PillRects[2].Left,
                "1440px 追问标签条前缀与三枚胶囊互不重叠");

            AiFollowUpBarLayoutMetrics bar840Large = AiPanelLayoutHelper.ComputeFollowUpBarLayout(
                840, 1.0f, 1.25f, 65, 28, new[] { 225, 160, 225 }, new[] { 60, 60, 60 });
            TestAssert.True(
                bar840Large.PillRects[0].Right < bar840Large.PillRects[1].Left
                && bar840Large.PillRects[1].Right < bar840Large.PillRects[2].Left
                && bar840Large.PillRects[2].Right <= 840,
                "840px + 1.25x 大字号下三枚追问胶囊不重叠且不越界");

            AppTheme[] themes = new[] { AppTheme.Teal, AppTheme.WarmPaper };
            for (int i = 0; i < themes.Length; i++)
            {
                AppTheme t = themes[i];
                TestAssert.True(
                    t.AiHintLayer1Background != Color.Empty
                    && t.AiHintLayer2Background != Color.Empty
                    && t.AiHintLayer3Background != Color.Empty
                    && t.AiHintLayer1Background != t.AiHintLayer2Background
                    && t.AiHintLayer2Background != t.AiHintLayer3Background,
                    t.Name + " 点拨三层底色各不相同且均来自主题");
                TestAssert.True(
                    t.AiQuizWrongBackground != Color.Red
                    && t.AiQuizWrongBackground.G > 80
                    && t.AiQuizCorrectBorder != t.AiQuizWrongBackground,
                    t.Name + " 出题答错不使用纯红而是柔和暖色");
                TestAssert.True(
                    t.AiWarnBoxBackground.R > t.AiWarnBoxBackground.B
                    && t.AiWarnBoxTitleText != Color.Empty
                    && t.AiCacheBadgeBackground != Color.Empty,
                    t.Name + " 易错暖黄区与缓存角标色板齐全");
            }
        }

        private static void TestRequestBuilderContextTruncationAndReflectionWiring()
        {
            AiPanelLogic logic = CreateLoadedPage14Logic();
            logic.SelectAction(AiActionKind.Hint);
            string longSummary = new string('题', 2500);
            string json = "{\"type\":\"hint\",\"step1\":\"" + longSummary + "\",\"step2\":\"关键\",\"conclusion\":\"结论\"}";
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(json), false);
            logic.BeginFollowUp(AiFollowUpVariants.Detail);

            AiAnswerRequest req = AiAnswerRequestBuilder.Build(logic, logic.ActiveVariant, logic.ActiveContext);
            TestAssert.True(req != null, "AiAnswerRequestBuilder 构建请求成功");
            TestAssert.Equal("hint", req.ActionKey, "请求 ActionKey 为 hint");
            TestAssert.Equal("page", req.ScopeType, "请求 ScopeType 为 page");
            TestAssert.Equal(14, req.PageNumber, "请求 PageNumber 为 14");
            TestAssert.Equal(AiFollowUpVariants.Detail, req.Variant, "请求携带追问 variant");
            TestAssert.Equal(2000, req.Context.Length, "追问上下文摘要上限严格截断为 2000 字符");

            System.Reflection.FieldInfo providerField = typeof(AiAnswerPanel).GetField(
                "_answerProvider",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo resultField = typeof(AiAnswerPanel).GetField(
                "_resultView",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo followUpField = typeof(AiAnswerPanel).GetField(
                "_followUpBar",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo slowTimerField = typeof(AiAnswerPanel).GetField(
                "_slowTimer",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            TestAssert.True(
                providerField != null && providerField.FieldType == typeof(IAiAnswerProvider)
                && resultField != null && resultField.FieldType == typeof(AiResultViewControl)
                && followUpField != null && followUpField.FieldType == typeof(AiFollowUpBarControl)
                && slowTimerField != null && slowTimerField.FieldType == typeof(System.Windows.Forms.Timer),
                "AiAnswerPanel 已接入 IAiAnswerProvider / AiResultViewControl / AiFollowUpBarControl / 7s Timer");
        }

        private static AiPanelLogic CreateLoadedPage14Logic()
        {
            var logic = new AiPanelLogic();
            string path = @"D:\班级课件库\数学\2026-12\三角函数复习.pptx";
            logic.BeginOpen(path);
            logic.CompletePageLoad(path, new List<CoursePage>
            {
                new CoursePage { PageNumber = 14, Text = "求 y=2sin(2x+π/3) 周期", FirstLine = "例题：求周期" }
            });
            logic.SelectPage(14);
            return logic;
        }

        private sealed class ThreadCaptureProvider : IAiAnswerProvider
        {
            private readonly Action<int> _onRun;

            public ThreadCaptureProvider(Action<int> onRun)
            {
                _onRun = onRun;
            }

            public AiAnswerProviderResult Ask(AiAnswerRequest request)
            {
                _onRun?.Invoke(Thread.CurrentThread.ManagedThreadId);
                return AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Explain, ""));
            }
        }

        private sealed class ThrowingProvider : IAiAnswerProvider
        {
            public AiAnswerProviderResult Ask(AiAnswerRequest request)
            {
                throw new InvalidOperationException("simulated network crash");
            }
        }
    }
}
