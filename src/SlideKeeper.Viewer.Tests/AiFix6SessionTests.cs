using System.Collections.Generic;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer.Tests
{
    // v2.1.1 修复6 回归对：满轮重开开新一轮（单B用例已覆盖），未满轮挂起恢复必须原样保留（防误触）。
    internal static class AiFix6SessionTests
    {
        public static void RunAll()
        {
            TestUnderLimitSuspendResumeKeepsTurns();
        }

        private static void TestUnderLimitSuspendResumeKeepsTurns()
        {
            var logic = new AiPanelLogic();
            string path = @"D:\课件\数学\1202_三角函数复习.pptx";
            var pages = new List<CoursePage>
            {
                new CoursePage { PageNumber = 14, Text = "求 y=2sin(2x+π/3) 周期", FirstLine = "例题：求周期" }
            };

            logic.BeginOpen(path, "数学");
            logic.CompletePageLoad(path, pages);
            logic.SelectPage(14);

            string freeJson = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.FreeAsk, "");
            TestAssert.True(logic.TryBeginFreeAsk("第一问"), "修复6回归：第 1 问发起");
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(freeJson), false), "修复6回归：第 1 问完成");
            TestAssert.True(logic.TryBeginFreeAsk("第二问"), "修复6回归：第 2 问发起");
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(freeJson), false), "修复6回归：第 2 问完成");
            TestAssert.Equal(2, logic.CompletedTurnCount, "修复6回归：挂起前 2 轮");

            logic.Collapse();
            TestAssert.False(logic.BeginOpen(path, "数学"), "修复6回归：未满轮重开命中挂起会话");
            TestAssert.Equal(AiPanelState.Result, logic.State, "修复6回归：未满轮恢复 Result 态");
            TestAssert.Equal(2, logic.CompletedTurnCount, "修复6回归：未满轮恢复保留 2 轮");
            TestAssert.False(logic.IsTurnLimitReached, "修复6回归：未满轮恢复未达上限");
            TestAssert.True(logic.IsInputBarEnabled, "修复6回归：未满轮恢复后输入条可用");
        }
    }
}
