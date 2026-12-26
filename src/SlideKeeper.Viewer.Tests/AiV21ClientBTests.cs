using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer.Tests
{
    internal static class AiV21ClientBTests
    {
        public static void RunAll()
        {
            TestMultiTurnSessionAndSixTurnLimit();
            TestHistoryAssemblerAndAntiSpoilerRedlines();
            TestSuggestedFollowUpsAndPresetFallback();
            TestDualSkinTokensLayoutHelpersAndControlContracts();
        }

        public static int RunXvfbControlChecks()
        {
            int failedBefore = TestAssert.FailedCount;
            TestStreamCanvasLayoutCacheCullingAndMultiTurnHitTest();
            TestFollowUpBarControlInteractive();
            return TestAssert.FailedCount > failedBefore ? 110 : 0;
        }

        private static void TestMultiTurnSessionAndSixTurnLimit()
        {
            var logic = new AiPanelLogic();
            string pathA = @"D:\课件\数学\1202_三角函数复习.pptx";
            string pathB = @"D:\课件\物理\1202_动量守恒.pdf";
            var pagesA = new List<CoursePage>
            {
                new CoursePage { PageNumber = 14, Text = "求 y=2sin(2x+π/3) 周期", FirstLine = "例题：求周期" }
            };

            logic.BeginOpen(pathA, "数学");
            logic.CompletePageLoad(pathA, pagesA);
            logic.SelectPage(14);

            string hintJson = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Hint, "");
            string freeJson = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.FreeAsk, "");
            string hintExampleJson = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Hint, AiFollowUpVariants.Example);
            string explainJson = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Explain, "");

            // 第 1 轮：四动作按钮发起，无问条
            TestAssert.True(logic.SelectAction(AiActionKind.Hint), "第 1 轮发起 Hint 成功");
            TestAssert.False(logic.PendingTurn.HasAskStrip, "四动作发起的第一轮无问条");
            TestAssert.Equal(1, logic.TurnIndex, "第 1 轮 TurnIndex=1");
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(hintJson), true), "第 1 轮完成");
            TestAssert.Equal(1, logic.CompletedTurnCount, "完成轮次为 1");
            TestAssert.True(logic.CompletedTurns[0].FromCache, "第 1 轮保留 FromCache=true");

            // 第 2 轮：自由打字提问，生成问条，来源 typed
            TestAssert.True(logic.TryBeginFreeAsk("为什么 2 不影响周期？"), "第 2 轮自由提问成功");
            TestAssert.True(logic.PendingTurn.HasAskStrip, "自由提问生成问条");
            TestAssert.Equal("typed", logic.PendingTurn.FollowUpSource, "自由提问来源为 typed");
            TestAssert.Equal(2, logic.PendingTurn.TurnIndex, "第 2 轮 TurnIndex=2");
            TestAssert.False(logic.ShowFollowUpBar, "第 2 轮加载中隐藏猜你想问条");
            TestAssert.False(logic.IsInputBarEnabled, "第 2 轮加载中禁用输入条");
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(freeJson), false), "第 2 轮完成");
            TestAssert.Equal(2, logic.CompletedTurnCount, "完成轮次为 2");

            // 第 3 轮：点击猜测胶囊，来源 suggested
            TestAssert.True(logic.TryBeginSuggestedFollowUp("如果ω是负数怎么算？"), "第 3 轮猜测追问成功");
            TestAssert.Equal(AiActionKind.FreeAsk, logic.PendingTurn.Action, "猜测追问 Action 为 FreeAsk");
            TestAssert.Equal("suggested", logic.PendingTurn.FollowUpSource, "猜测追问来源为 suggested");
            TestAssert.Equal("如果ω是负数怎么算？", logic.PendingTurn.QuestionText, "猜测追问问条文案为胶囊原文");
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(freeJson), false), "第 3 轮完成");
            TestAssert.Equal(3, logic.CompletedTurnCount, "完成轮次为 3");

            // 第 4 轮：点击罐头胶囊追问，同样追加为新一轮（不替换上一轮）
            TestAssert.True(logic.BeginFollowUp(AiFollowUpVariants.Example), "第 4 轮罐头追问成功");
            TestAssert.True(logic.PendingTurn.HasAskStrip, "罐头追问生成问条");
            TestAssert.Equal("preset", logic.PendingTurn.FollowUpSource, "罐头追问来源为 preset");
            TestAssert.Equal(AiFollowUpVariants.ExampleLabel, logic.PendingTurn.QuestionText, "罐头追问问条文案为罐头标签「举个例子」");
            TestAssert.Equal(AiFollowUpVariants.Example, logic.PendingTurn.Variant, "罐头追问保留 variant");
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(hintExampleJson), false), "第 4 轮完成");
            TestAssert.Equal(4, logic.CompletedTurnCount, "罐头追问追加为第 4 轮而不替换第 3 轮");

            // 模拟第 5 轮中途 Offline 后重试仍维持第 5 轮且不丢失前 4 轮
            TestAssert.True(logic.TryBeginFreeAsk("第 5 轮问题"), "第 5 轮提问发起");
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Offline(), false), "第 5 轮断网");
            TestAssert.Equal(4, logic.CompletedTurnCount, "断网不计入已完成轮次");
            TestAssert.True(logic.RetryCurrentAsk(), "第 5 轮断网重试成功");
            TestAssert.Equal(5, logic.PendingTurn.TurnIndex, "重试保持第 5 轮序号");
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(explainJson), false), "第 5 轮重试完成");
            TestAssert.Equal(5, logic.CompletedTurnCount, "完成轮次为 5");
            TestAssert.False(logic.IsTurnLimitReached, "5 轮未达 6 轮上限");
            TestAssert.True(logic.IsInputBarEnabled, "5 轮输入条仍启用");
            TestAssert.True(logic.ShowFollowUpBar, "5 轮追问条仍显示");

            // 第 6 轮达到上限
            TestAssert.True(logic.TryBeginSuggestedFollowUp("第 6 轮最后追问"), "第 6 轮提问发起");
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(freeJson), false), "第 6 轮完成");
            TestAssert.Equal(6, logic.CompletedTurnCount, "完成轮次达到 6");
            TestAssert.True(logic.IsTurnLimitReached, "6 轮上限触发");
            TestAssert.False(logic.IsInputBarEnabled, "达 6 轮上限后禁用输入条");
            TestAssert.False(logic.ShowFollowUpBar, "达 6 轮上限后隐藏追问胶囊排");
            TestAssert.True(logic.IsTurnLimitNoticeActive, "达 6 轮上限激活底部提示");
            TestAssert.Equal(AiPanelLogic.TurnLimitReachedMessage, logic.BottomNoticeMessage, "底部提示文案准确");
            TestAssert.False(logic.TryBeginFreeAsk("第 7 轮拦截"), "达 6 轮上限拦截自由提问");
            TestAssert.False(logic.TryBeginSuggestedFollowUp("第 7 轮猜测拦截"), "达 6 轮上限拦截猜测追问");
            TestAssert.False(logic.BeginFollowUp(AiFollowUpVariants.Rephrase), "达 6 轮上限拦截罐头追问");

            // v2.1.1 修复6：满 6 轮挂起后重开同一课件 = 新的一轮（未满轮挂起恢复不变，见单A用例）
            logic.Collapse();
            TestAssert.False(logic.BeginOpen(pathA, "数学"), "满轮同课件重开不走后台提取");
            TestAssert.Equal(0, logic.CompletedTurnCount, "满轮重开清空旧 6 轮");
            TestAssert.False(logic.IsTurnLimitReached, "满轮重开解除上限");
            TestAssert.Equal(AiPanelState.PickPage, logic.State, "满轮重开回到选页（新会话入口）");

            // 重建 6 轮会话供下方快照往返断言使用（首轮仍为点拨轮）
            logic.SelectPage(14);
            TestAssert.True(logic.SelectAction(AiActionKind.Hint), "重建第 1 轮点拨发起");
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(hintJson), true), "重建第 1 轮完成");
            for (int i = 2; i <= 6; i++)
            {
                TestAssert.True(logic.TryBeginFreeAsk("重建问题" + i), "重建第 " + i + " 轮提问发起");
                TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(freeJson), false), "重建第 " + i + " 轮完成");
            }
            TestAssert.Equal(6, logic.CompletedTurnCount, "重建完成 6 轮");
            TestAssert.True(logic.IsTurnLimitReached, "重建后再次达到上限");

            // 快照往返保留全部 6 轮与卡片独立状态
            logic.ToggleHintStep2(1);
            AiPanelViewSnapshot snap = logic.ExportSnapshot();
            var restored = new AiPanelLogic();
            restored.RestoreSnapshot(snap);
            TestAssert.Equal(6, restored.CompletedTurnCount, "快照恢复保留全部 6 轮");
            TestAssert.True(restored.CompletedTurns[0].CardState.HintStep2Expanded, "快照恢复保留第 1 轮点拨展开状态");
            TestAssert.True(restored.IsTurnLimitReached, "快照恢复保留 6 轮上限状态");

            // 显式 ‹ 返回重置轮次
            TestAssert.True(logic.BackToActions(), "显式返回 Actions 成功");
            TestAssert.Equal(0, logic.CompletedTurnCount, "显式返回清空轮次列表");
            TestAssert.False(logic.IsTurnLimitReached, "显式返回解除上限");
            TestAssert.True(logic.IsInputBarEnabled, "显式返回后输入条恢复启用");

            // 满 6 轮挂起后换不同文件也重置
            logic.SelectAction(AiActionKind.Explain);
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(explainJson), false);
            for (int i = 2; i <= 6; i++)
            {
                logic.TryBeginFreeAsk("问题" + i);
                logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(freeJson), false);
            }
            TestAssert.True(logic.IsTurnLimitReached, "再次达到 6 轮上限");
            logic.Collapse();
            TestAssert.True(logic.BeginOpen(pathB, "物理"), "打开不同文件重置");
            TestAssert.Equal(0, logic.CompletedTurnCount, "异文件清空旧 6 轮");
            TestAssert.False(logic.IsTurnLimitReached, "异文件解除上限");
        }

        private static void TestHistoryAssemblerAndAntiSpoilerRedlines()
        {
            // 1. q 文案规则
            var actionTurn = new AiSessionTurn
            {
                TurnIndex = 1,
                Kind = AiTurnKind.Action,
                Action = AiActionKind.Explain,
                FollowUpSource = string.Empty,
                QuestionText = string.Empty
            };
            TestAssert.Equal("讲讲这份课件", AiHistoryAssembler.GetTurnQuestionText(actionTurn), "四动作轮 q=动作名");

            var typedTurn = new AiSessionTurn
            {
                TurnIndex = 2,
                Kind = AiTurnKind.FreeAsk,
                Action = AiActionKind.FreeAsk,
                FollowUpSource = "typed",
                QuestionText = "为什么振幅不改周期？"
            };
            TestAssert.Equal("为什么振幅不改周期？", AiHistoryAssembler.GetTurnQuestionText(typedTurn), "自由追问轮 q=问条原文");

            var presetTurn = new AiSessionTurn
            {
                TurnIndex = 3,
                Kind = AiTurnKind.Action,
                Action = AiActionKind.Explain,
                FollowUpSource = "preset",
                QuestionText = "举个例子"
            };
            TestAssert.Equal("举个例子", AiHistoryAssembler.GetTurnQuestionText(presetTurn), "罐头追问轮 q=罐头标签");

            // 2. explain/freeask：段落拼接截断，有 takeaway 时以 takeaway 收尾且总长 <= 400
            string longPara = new string('讲', 460);
            AiAnswerParsedResult freeLong = AiAnswerParsedResult.FreeAsk(
                new[] { longPara, "第二段补充内容" },
                "记住：A 管高矮，ω 管周期");
            string freeSummary = AiHistoryAssembler.SummarizeParsedResult(freeLong, new AiCardInteractionState(), 400);
            TestAssert.True(freeSummary.Length <= 400, "FreeAsk 摘要总长 <= 400（实际 " + freeSummary.Length + "）");
            TestAssert.True(
                freeSummary.EndsWith("记住：A 管高矮，ω 管周期", StringComparison.Ordinal),
                "FreeAsk 超长截断时仍以 takeaway 收尾");

            AiAnswerParsedResult explainLong = AiAnswerParsedResult.Explain(new[] { new string('解', 500) });
            string explainSummary = AiHistoryAssembler.SummarizeParsedResult(explainLong, new AiCardInteractionState(), 400);
            TestAssert.Equal(400, explainSummary.Length, "超长 Explain 严格截断至 400 字");

            // 3. hint 防剧透红线：只拼已展开层并标注层名，未展开层一个字都不许进
            AiAnswerParsedResult hintParsed = AiAnswerParsedResult.Hint(
                "LAYER1_HINT_ALPHA",
                "LAYER2_SECRET_BETA",
                "LAYER3_SPOILER_GAMMA");
            var hintState = new AiCardInteractionState { HintStep2Expanded = false, HintStep3Expanded = false };
            string hintSum1 = AiHistoryAssembler.SummarizeParsedResult(hintParsed, hintState, 400);
            TestAssert.True(hintSum1.Contains("第一步：破题思路") && hintSum1.Contains("LAYER1_HINT_ALPHA"), "Hint 未展开2/3层时含第1层");
            TestAssert.False(hintSum1.Contains("LAYER2_SECRET_BETA") || hintSum1.Contains("第二步"), "Hint 第2层未展开时不泄漏第2层一个字");
            TestAssert.False(hintSum1.Contains("LAYER3_SPOILER_GAMMA") || hintSum1.Contains("最终结论"), "Hint 第3层未展开时不泄漏第3层一个字");

            hintState.HintStep2Expanded = true;
            string hintSum2 = AiHistoryAssembler.SummarizeParsedResult(hintParsed, hintState, 400);
            TestAssert.True(hintSum2.Contains("第一步：破题思路") && hintSum2.Contains("第二步：关键一步") && hintSum2.Contains("LAYER2_SECRET_BETA"), "Hint 展开第2层后拼入第2层并标注层名");
            TestAssert.False(hintSum2.Contains("LAYER3_SPOILER_GAMMA") || hintSum2.Contains("最终结论"), "Hint 第3层未展开时仍不泄漏第3层");

            hintState.HintStep2Expanded = false;
            hintState.HintStep3Expanded = true;
            string hintSum3 = AiHistoryAssembler.SummarizeParsedResult(hintParsed, hintState, 400);
            TestAssert.True(hintSum3.Contains("最终结论") && hintSum3.Contains("LAYER3_SPOILER_GAMMA"), "仅展开第3层时拼入第1+3层");
            TestAssert.False(hintSum3.Contains("LAYER2_SECRET_BETA") || hintSum3.Contains("第二步"), "未展开第2层时不泄漏第2层");

            // 4. keypoints：3 条重点拼接
            AiAnswerParsedResult kpParsed = AiAnswerParsedResult.KeyPointsResult(
                new[] { "重点甲", "重点乙", "重点丙" },
                new[] { "坑1" });
            string kpSummary = AiHistoryAssembler.SummarizeParsedResult(kpParsed, new AiCardInteractionState(), 400);
            TestAssert.True(kpSummary.Contains("重点甲") && kpSummary.Contains("重点乙") && kpSummary.Contains("重点丙"), "KeyPoints 拼接 3 条重点");

            // 5. quiz：只拼当前题（未作答只有题干；作答后含题干+学生选择+正确答案+解析）
            AiAnswerParsedResult quizParsed = AiAnswerParsedResult.Quiz(new[]
            {
                new AiQuizQuestion("Q1_STEM_TEXT", new[] { "OPT_A", "OPT_B", "OPT_C", "OPT_D" }, 1, "Q1_EXPLAIN_SECRET"),
                new AiQuizQuestion("Q2_STEM_TEXT", new[] { "2OPT_A", "2OPT_B" }, 0, "Q2_EXPLAIN_SECRET")
            });
            var quizState = new AiCardInteractionState { QuizQuestionIndex = 0, QuizSelectedOptionIndex = -1 };
            string quizUnanswered = AiHistoryAssembler.SummarizeParsedResult(quizParsed, quizState, 400);
            TestAssert.Equal("Q1_STEM_TEXT", quizUnanswered, "Quiz 未作答时只带当前题题干");
            TestAssert.False(quizUnanswered.Contains("Q1_EXPLAIN_SECRET") || quizUnanswered.Contains("OPT_B") || quizUnanswered.Contains("Q2_STEM_TEXT"), "Quiz 未作答不泄漏答案、解析与下一题");

            quizState.QuizSelectedOptionIndex = 0; // 学生错选 A，正确为 B
            string quizAnswered = AiHistoryAssembler.SummarizeParsedResult(quizParsed, quizState, 400);
            TestAssert.True(
                quizAnswered.Contains("Q1_STEM_TEXT")
                && quizAnswered.Contains("A．OPT_A")
                && quizAnswered.Contains("B．OPT_B")
                && quizAnswered.Contains("Q1_EXPLAIN_SECRET"),
                "Quiz 作答后拼入题干+学生选择+正确答案+解析");
            TestAssert.False(quizAnswered.Contains("Q2_STEM_TEXT"), "Quiz 只拼当前题不带其他题");

            quizState.QuizQuestionIndex = 1;
            quizState.QuizSelectedOptionIndex = -1;
            string quizQ2Unanswered = AiHistoryAssembler.SummarizeParsedResult(quizParsed, quizState, 400);
            TestAssert.Equal("Q2_STEM_TEXT", quizQ2Unanswered, "进入第 2 题未作答时仅带第 2 题题干");

            // 6. 最近 3 轮截取 + RequestBuilder 真实组装
            var logic = new AiPanelLogic();
            string path = @"D:\课件\数学\三角.pptx";
            logic.BeginOpen(path, "数学");
            logic.CompletePageLoad(path, new List<CoursePage> { new CoursePage { PageNumber = 14, Text = "正弦周期" } });
            logic.SelectPage(14);

            // 四动作第 1 轮：History 为空、TurnIndex=1
            logic.SelectAction(AiActionKind.Explain);
            AiAnswerRequest req1 = AiAnswerRequestBuilder.Build(logic, "", "");
            TestAssert.Equal(1, req1.TurnIndex, "四动作第 1 轮 TurnIndex=1");
            TestAssert.Equal(null, req1.History, "四动作第 1 轮 History 为空");
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Explain, "")), false);

            for (int t = 2; t <= 5; t++)
            {
                logic.TryBeginFreeAsk("追问第" + t + "轮");
                AiAnswerRequest reqT = AiAnswerRequestBuilder.Build(logic, "", "");
                TestAssert.Equal(t, reqT.TurnIndex, "第 " + t + " 轮 TurnIndex=" + t);
                TestAssert.Equal(Math.Min(3, t - 1), reqT.History.Count, "第 " + t + " 轮携带最近 min(3," + (t - 1) + ") 轮历史");
                logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.FreeAsk, "")), false);
            }

            // 第 6 轮由猜测胶囊发起，只取最近 3 轮（第 3/4/5 轮）
            logic.TryBeginSuggestedFollowUp("第6轮猜测问题");
            AiAnswerRequest req6 = AiAnswerRequestBuilder.Build(logic, "", "");
            TestAssert.Equal(6, req6.TurnIndex, "第 6 轮 TurnIndex=6");
            TestAssert.Equal("suggested", req6.FollowUpSource, "猜测胶囊请求 FollowUpSource=suggested");
            TestAssert.Equal("第6轮猜测问题", req6.Question, "猜测胶囊请求 Question=胶囊原文");
            TestAssert.Equal(3, req6.History.Count, "超过 3 轮时截取最近 3 轮");
            TestAssert.Equal("追问第3轮", req6.History[0].Q, "最近 3 轮第 1 条为第 3 轮");
            TestAssert.Equal("追问第4轮", req6.History[1].Q, "最近 3 轮第 2 条为第 4 轮");
            TestAssert.Equal("追问第5轮", req6.History[2].Q, "最近 3 轮第 3 条为第 5 轮");
        }

        private static void TestSuggestedFollowUpsAndPresetFallback()
        {
            var logic = new AiPanelLogic();
            string path = @"D:\课件\数学\三角.pptx";
            logic.BeginOpen(path);
            logic.CompletePageLoad(path, new List<CoursePage> { new CoursePage { PageNumber = 14, Text = "正弦周期" } });
            logic.SelectPage(14);

            // 1. 无猜测追问（如老缓存或无 suggestedFollowUps 字段）-> 回退老三罐头
            logic.SelectAction(AiActionKind.Explain);
            TestAssert.Equal(AiFollowUpRowMode.Hidden, logic.GetFollowUpRowSpec().Mode, "加载中整排隐藏");

            string oldExplainJson = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Explain, "");
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(oldExplainJson), true);
            AiFollowUpRowSpec fallbackSpec = logic.GetFollowUpRowSpec();
            TestAssert.True(fallbackSpec.IsVisible && fallbackSpec.Mode == AiFollowUpRowMode.PresetFallback, "无猜测追问时回退 PresetFallback");
            TestAssert.Equal(AiFollowUpVariants.PrefixLabel, fallbackSpec.PrefixLabel, "回退模式前缀文案保留「还可以」");
            TestAssert.Equal(3, fallbackSpec.Options.Count, "回退显示老三罐头");
            TestAssert.Equal(AiFollowUpVariants.RephraseLabel, fallbackSpec.Options[0].Text, "罐头1文案正确");
            TestAssert.Equal(AiFollowUpVariants.ExampleLabel, fallbackSpec.Options[1].Text, "罐头2文案正确");
            TestAssert.Equal(AiFollowUpVariants.DetailLabel, fallbackSpec.Options[2].Text, "罐头3文案正确");
            TestAssert.False(fallbackSpec.Options[0].IsSuggested, "罐头项标记 IsSuggested=false");

            // 2. 有猜测追问（2 条或 3 条）-> 显示「猜你想问」+ 猜测胶囊
            logic.TryBeginFreeAsk("什么叫周期？");
            string twoSuggestionsJson = "{\"type\":\"freeask\",\"paragraphs\":[\"周期是重复间隔。\"],\"suggestedFollowUps\":[\"怎么算最小正周期？\",\"余弦也一样吗？\"]}";
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(twoSuggestionsJson), false);
            AiFollowUpRowSpec suggestedSpec = logic.GetFollowUpRowSpec();
            TestAssert.True(suggestedSpec.IsVisible && suggestedSpec.Mode == AiFollowUpRowMode.Suggested, "有猜测追问时切换为 Suggested 模式");
            TestAssert.Equal("猜你想问", suggestedSpec.PrefixLabel, "猜测追问前缀标签为「猜你想问」");
            TestAssert.Equal(2, suggestedSpec.Options.Count, "按实际返回展示 2 个猜测胶囊");
            TestAssert.True(suggestedSpec.Options[0].IsSuggested && suggestedSpec.Options[1].IsSuggested, "猜测胶囊标记 IsSuggested=true");
            TestAssert.Equal("怎么算最小正周期？", suggestedSpec.Options[0].Text, "第 1 个猜测胶囊文案一致");

            // 3. 超过 3 条猜测追问由解析层截断到最多 3 个
            logic.TryBeginSuggestedFollowUp("怎么算最小正周期？");
            string fourSuggestionsJson = "{\"type\":\"freeask\",\"paragraphs\":[\"答。\"],\"suggestedFollowUps\":[\"问A\",\"问B\",\"问C\",\"问D\"]}";
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(fourSuggestionsJson), false);
            TestAssert.Equal(3, logic.GetFollowUpRowSpec().Options.Count, "猜测胶囊最多显示 3 个");
        }

        private static void TestStreamCanvasLayoutCacheCullingAndMultiTurnHitTest()
        {
            var logic = new AiPanelLogic();
            string path = @"D:\课件\数学\三角.pptx";
            logic.BeginOpen(path);
            logic.CompletePageLoad(path, new List<CoursePage> { new CoursePage { PageNumber = 14, Text = "三角函数周期" } });
            logic.SelectPage(14);

            // 构建 6 轮多类型卡片流（第1轮Hint带缓存、第2轮超长FreeAsk、第3轮Quiz、第4轮Explain、第5轮Hint、第6轮KeyPoints）
            logic.SelectAction(AiActionKind.Hint);
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Hint, "")), true);

            logic.TryBeginFreeAsk("这是一段非常长非常长的自由提问用来验证问条最多两行省略显示效果如果超过两行必须截断并显示省略号而且不能超出边界也不能遮挡右侧来源标记");
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.FreeAsk, "")), false);

            logic.TryBeginSuggestedFollowUp("出道类似题考考我");
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Quiz, "")), false);

            logic.TryBeginFreeAsk("总结一下周期求法");
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Explain, "")), false);

            logic.TryBeginFreeAsk("再给一个思路提示");
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Hint, AiFollowUpVariants.Detail)), false);

            logic.TryBeginSuggestedFollowUp("整理三条重点");
            logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.KeyPoints, "")), false);

            using (var resultView = new AiResultViewControl())
            {
                resultView.Size = new Size(1000, 300);

                // 测试当第 2 轮刚刚完成时，滚动定位到第 2 轮问条顶部
                var twoTurnLogic = new AiPanelLogic();
                twoTurnLogic.BeginOpen(path);
                twoTurnLogic.CompletePageLoad(path, new List<CoursePage> { new CoursePage { PageNumber = 14, Text = "三角函数周期" } });
                twoTurnLogic.SelectPage(14);
                twoTurnLogic.SelectAction(AiActionKind.Hint);
                twoTurnLogic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Hint, "")), true);
                twoTurnLogic.TryBeginFreeAsk("第 2 轮问题");
                twoTurnLogic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(AiActionKind.FreeAsk, "")), false);

                resultView.BindLogic(twoTurnLogic, false, true, AiResultScrollMode.LatestAskStripTop);
                int t2AskTop = resultView.GetAskStripTopYForTest(2);
                int t2CardTop = resultView.GetCardTopYForTest(2);
                int t1CardTop = resultView.GetCardTopYForTest(1);
                TestAssert.Equal(-1, resultView.GetAskStripTopYForTest(1), "第 1 轮四动作无问条");
                TestAssert.True(t1CardTop >= 0 && t2AskTop > t1CardTop && t2CardTop > t2AskTop, "问条与卡片自上而下交替堆叠");
                int expectedGap = AiPanelLayoutHelper.ComputeStreamBlockGap(1f, 1f);
                TestAssert.Equal(16, expectedGap, "块间距基准为 16px");
                TestAssert.True(
                    resultView.BodyScrollOffsetForTest > 0 && resultView.BodyScrollOffsetForTest <= t2AskTop,
                    "第 2 轮结果到达后滚动定位至本轮问条顶部附近");

                // 切到完整 6 轮流，验证块缓存、OnPaint 0 文本测算、视口裁剪（含一屏缓冲）
                resultView.BindLogic(logic, false, true, AiResultScrollMode.Top);
                TestAssert.Equal(11, resultView.BodyCachedBlockCountForTest, "6 轮（1 无问条 + 5 问条 + 6 卡）共缓存 11 个块");
                TestAssert.Equal(0, resultView.BodyScrollOffsetForTest, "Top 模式滚到 0");

                resultView.PageBody(true);
                TestAssert.Equal(AiPanelLayoutHelper.PageStep(resultView.BodyViewportHeight),
                    resultView.BodyScrollOffsetForTest, "下翻一屏保留约一成上下文");
                resultView.PageBody(false);
                TestAssert.Equal(0, resultView.BodyScrollOffsetForTest, "上翻返回原位");
                resultView.ScrollBodyToBottomForTest();
                int oldOffset = resultView.BodyScrollOffsetForTest;
                resultView.Height = 700;
                resultView.Height = 450;
                resultView.Height = 300;
                TestAssert.Equal(oldOffset, resultView.BodyScrollOffsetForTest, "连续缩放后恢复末尾阅读位置");
                resultView.ScrollBodyToOffsetForTest(0);

                int measuresAfterBind = resultView.BodyLayoutMeasurePassCountForTest;
                TestAssert.True(measuresAfterBind > 0, "绑定内容时完成块布局测高并缓存");

                // 连续两次 OnPaint，禁止在 OnPaint 里测算文本，且视口外块应跳过
                PaintControlForTest(resultView);
                PaintControlForTest(resultView);
                TestAssert.Equal(0, resultView.BodyPaintMeasureCallCountForTest, "性能红线：OnPaint 中文本/布局测算次数严格为 0");
                TestAssert.Equal(measuresAfterBind, resultView.BodyLayoutMeasurePassCountForTest, "重复绘制完全命中缓存，不重算布局");
                TestAssert.True(resultView.BodyLastPaintedBlockCountForTest > 0, "视口内块正常绘制");
                TestAssert.True(resultView.BodyLastSkippedBlockCountForTest > 0, "视口（含一屏缓冲）外下方块被跳过不绘制");

                // 滚到底部，上方视口外块也应被跳过
                resultView.ScrollBodyToBottomForTest();
                PaintControlForTest(resultView);
                TestAssert.Equal(measuresAfterBind, resultView.BodyLayoutMeasurePassCountForTest, "滚动不触发任何文本重算");
                TestAssert.True(resultView.BodyLastSkippedBlockCountForTest > 0, "滚到底部后视口外上方块被跳过不绘制");

                // 只修改第 1 轮 Hint 展开态 -> 增量只重算第 1 轮卡片块（+1 次测算，其余 10 块直接命中缓存）
                int beforeToggleMeasures = resultView.BodyLayoutMeasurePassCountForTest;
                TestAssert.True(logic.ToggleHintStep2(1), "第 1 轮 Hint 展开第 2 层成功");
                resultView.BindLogic(logic, false, true, AiResultScrollMode.Preserve);
                TestAssert.Equal(beforeToggleMeasures + 1, resultView.BodyLayoutMeasurePassCountForTest, "单轮状态变化仅重算该卡 1 块，其余块复用缓存");
                TestAssert.True(logic.CompletedTurns[0].CardState.HintStep2Expanded && !logic.CompletedTurns[4].CardState.HintStep2Expanded, "第 1 轮与第 5 轮 Hint 折叠状态完全独立");

                // 验证滚动偏移换算与多轮出题命中区点击
                Rectangle quizOpt1 = resultView.GetBodyHitRectForTest(3, "quiz_option", 1);
                TestAssert.False(quizOpt1.IsEmpty, "第 3 轮 Quiz 选项 1 命中区存在");
                resultView.ScrollBodyToOffsetForTest(Math.Max(0, quizOpt1.Top - 20));
                int scrollY = resultView.BodyScrollOffsetForTest;
                Point clientClickPt = new Point(quizOpt1.X + 24, quizOpt1.Y + 12 - scrollY);

                int clickedTurn = 0;
                int clickedOpt = -1;
                resultView.QuizOptionSelected += (s, args) =>
                {
                    clickedTurn = args.TurnIndex;
                    clickedOpt = args.OptionIndex;
                    logic.SelectQuizOption(args.TurnIndex, args.OptionIndex);
                };

                TestAssert.True(resultView.SimulateBodyClickAtClientPointForTest(clientClickPt), "带滚动偏移命中第 3 轮出题选项 1 成功");
                TestAssert.Equal(3, clickedTurn, "命中分发归属第 3 轮");
                TestAssert.Equal(1, clickedOpt, "命中分发归属选项 1");
                TestAssert.Equal(1, logic.CompletedTurns[2].CardState.QuizSelectedOptionIndex, "第 3 轮出题作答状态保留在轮次 CardState 中");

                // 验证滚到底再滚回第 1 轮后第 1 轮点拨与第 3 轮出题状态均不丢失
                resultView.BindLogic(logic, false, true, AiResultScrollMode.Preserve);
                resultView.ScrollBodyToBottomForTest();
                PaintControlForTest(resultView);
                resultView.ScrollBodyToOffsetForTest(0);
                PaintControlForTest(resultView);
                TestAssert.True(logic.CompletedTurns[0].CardState.HintStep2Expanded, "滚动往返后第 1 轮 Hint 展开状态不丢失");
                TestAssert.Equal(1, logic.CompletedTurns[2].CardState.QuizSelectedOptionIndex, "滚动往返后第 3 轮 Quiz 作答状态不丢失");
            }
        }

        private static void TestDualSkinTokensLayoutHelpersAndControlContracts()
        {
            TestAssert.Equal(16, AiPanelLayoutHelper.StreamBlockGapLogical, "块间距逻辑像素为 16px");
            TestAssert.Equal(26, AiPanelLayoutHelper.AskBadgeSizeLogical, "问条左侧「问」字徽标尺寸为 26x26");
            TestAssert.Equal(20F, AiPanelLayoutHelper.AskStripTextFontSizePt, "问条问题文本字号为 20pt");
            TestAssert.Equal(2, AiPanelLayoutHelper.AskStripMaxLines, "问条最多 2 行省略");
            TestAssert.Equal(20F, AiPanelLayoutHelper.FollowUpPillFontSizePt, "猜你想问胶囊字号为 20pt");
            TestAssert.Equal(48, AiPanelLayoutHelper.FollowUpPillMinHeightLogical, "猜你想问胶囊高度为 48px");
            TestAssert.Equal(16, AiPanelLayoutHelper.ComputeStreamBlockGap(1F, 1F), "逻辑缩放 1x 时流式块间距为 16px");
            TestAssert.True(
                AiPanelLayoutHelper.ComputeStreamBlockGap(1.25F, 1F) >= 16,
                "大字号缩放下流式块间距保持不小于 16px");

            AppTheme[] themes = new[] { AppTheme.Teal, AppTheme.WarmPaper };
            for (int i = 0; i < themes.Length; i++)
            {
                AppTheme t = themes[i];
                TestAssert.True(
                    t.AiAskStripBackground != Color.Empty
                    && t.AiAskStripBorder != Color.Empty
                    && t.AiAskBadgeBackground != Color.Empty
                    && t.AiAskBadgeText != Color.Empty
                    && t.AiAskBadgeBackground != t.AiAskBadgeText,
                    t.Name + " 双皮肤问条底色、边框与次色徽标色板齐全");
            }

            TestAssert.True(
                AppTheme.Teal.AiAskBadgeBackground != AppTheme.WarmPaper.AiAskBadgeBackground
                && AppTheme.Teal.AiAskStripBackground != AppTheme.WarmPaper.AiAskStripBackground,
                "Teal 与 WarmPaper 问条及次色徽标色值各自独立");

            // 纯结构反射契约校验（无头 Linux 环境不创建 WinForms 句柄，真实控件交互与 0 测算绘制在 --xvfb-ai-smoke 验证）
            Type resultViewType = typeof(AiResultViewControl);
            TestAssert.True(resultViewType.GetMethod("GetAskStripTopYForTest", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) != null, "AiResultViewControl 暴露 GetAskStripTopYForTest");
            TestAssert.True(resultViewType.GetMethod("GetCardTopYForTest", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) != null, "AiResultViewControl 暴露 GetCardTopYForTest");
            TestAssert.True(resultViewType.GetMethod("GetBodyHitRectForTest", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new[] { typeof(int), typeof(string), typeof(int) }, null) != null, "AiResultViewControl 暴露按轮次定位 GetBodyHitRectForTest");
            TestAssert.True(resultViewType.GetMethod("SimulateBodyClickAtClientPointForTest", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new[] { typeof(Point) }, null) != null, "AiResultViewControl 暴露带滚动偏移命中仿真方法");

            Type followBarType = typeof(AiFollowUpBarControl);
            TestAssert.True(followBarType.GetEvent("SuggestedFollowUpRequested", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) != null, "AiFollowUpBarControl 暴露 SuggestedFollowUpRequested 事件");
            TestAssert.True(followBarType.GetMethod("BindSpec", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) != null, "AiFollowUpBarControl 暴露 BindSpec 方法");
        }

        private static void TestFollowUpBarControlInteractive()
        {
            using (var bar = new AiFollowUpBarControl())
            {
                bar.Width = 1200;
                var suggestedSpec = new AiFollowUpRowSpec(
                    AiFollowUpRowMode.Suggested,
                    AiFollowUpVariants.SuggestedPrefixLabel,
                    new[]
                    {
                        new AiFollowUpBarOption("ω是负数怎么算？", string.Empty, true),
                        new AiFollowUpBarOption("怎么判断奇偶性？", string.Empty, true)
                    });
                bar.BindSpec(suggestedSpec);
                TestAssert.Equal("猜你想问", bar.PrefixLabelTextForTest, "猜你想问条前缀显示「猜你想问」");
                TestAssert.Equal(2, bar.PillButtonsForTest.Length, "动态绑定 2 个猜测胶囊");
                TestAssert.Equal("ω是负数怎么算？", bar.PillButtonsForTest[0].Text, "猜测胶囊文案正确");
                TestAssert.True(bar.PillButtonsForTest[0].Height >= 48, "猜测胶囊高度 >= 48px");

                string firedSuggested = null;
                string firedPreset = null;
                bar.SuggestedFollowUpRequested += (s, text) => firedSuggested = text;
                bar.FollowUpRequested += (s, variant) => firedPreset = variant;

                bar.PillButtonsForTest[0].PerformClick();
                TestAssert.Equal("ω是负数怎么算？", firedSuggested, "点击猜测胶囊触发 SuggestedFollowUpRequested 携带原文");
                TestAssert.Equal(null, firedPreset, "点击猜测胶囊不触发老罐头 FollowUpRequested");

                // 回退罐头
                var fallbackSpec = new AiFollowUpRowSpec(
                    AiFollowUpRowMode.PresetFallback,
                    AiFollowUpVariants.PrefixLabel,
                    new[]
                    {
                        new AiFollowUpBarOption(AiFollowUpVariants.RephraseLabel, AiFollowUpVariants.Rephrase, false),
                        new AiFollowUpBarOption(AiFollowUpVariants.ExampleLabel, AiFollowUpVariants.Example, false),
                        new AiFollowUpBarOption(AiFollowUpVariants.DetailLabel, AiFollowUpVariants.Detail, false)
                    });
                bar.BindSpec(fallbackSpec);
                TestAssert.Equal(3, bar.PillButtonsForTest.Length, "回退罐头显示 3 个胶囊");
                bar.PillButtonsForTest[1].PerformClick();
                TestAssert.Equal(AiFollowUpVariants.Example, firedPreset, "点击罐头胶囊触发 FollowUpRequested 携带 variant");
            }
        }

        private static void PaintControlForTest(Control control)
        {
            if (control == null || control.IsDisposed || control.Width <= 0 || control.Height <= 0)
            {
                return;
            }

            MethodInfo onPaint = typeof(Control).GetMethod(
                "OnPaint",
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { typeof(PaintEventArgs) },
                null);
            if (onPaint == null)
            {
                return;
            }

            using (var bmp = new Bitmap(control.Width, control.Height))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                using (var pe = new PaintEventArgs(g, new Rectangle(0, 0, control.Width, control.Height)))
                {
                    onPaint.Invoke(control, new object[] { pe });
                }

                for (int i = control.Controls.Count - 1; i >= 0; i--)
                {
                    Control child = control.Controls[i];
                    if (child != null && child.Visible && child.Width > 0 && child.Height > 0)
                    {
                        using (var childPe = new PaintEventArgs(g, new Rectangle(0, 0, child.Width, child.Height)))
                        {
                            onPaint.Invoke(child, new object[] { childPe });
                        }
                    }
                }
            }
        }
    }
}
