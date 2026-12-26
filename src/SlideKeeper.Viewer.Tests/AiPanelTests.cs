using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer.Tests
{
    internal static class AiPanelTests
    {
        public static void RunAll()
        {
            TestActionButtonSpecsAcrossThreePaths();
            TestStateMachineTransitionsAndCollapseMemory();
            TestPageRowAndSelectionBarFormatting();
            TestLayoutMetricsAndFontScaleBounds();
            TestDualSkinThemeTokens();
            TestBackgroundPageLoadRunner();
            TestViewStateSnapshotAndReflectionWiring();
        }

        private static void TestActionButtonSpecsAcrossThreePaths()
        {
            // 1. 选页路径：讲解/划重点=整份，点拨/出题=第 N 页，四钮全开
            IReadOnlyList<AiActionButtonSpec> pageSpecs = AiPanelLogic.ComputeActionButtons(true, AiScopeEntryMode.Page, 14);
            TestAssert.Equal(4, pageSpecs.Count, "选页路径返回 4 个动作按钮");
            TestAssert.Equal(AiActionKind.Explain, pageSpecs[0].Kind, "第1钮为 Explain");
            TestAssert.Equal("讲讲这份课件", pageSpecs[0].Title, "Explain 标题正确");
            TestAssert.Equal("从头说一遍，像老师带读", pageSpecs[0].Subtitle, "Explain 副说明正确");
            TestAssert.Equal("讲", pageSpecs[0].IconChar, "Explain 占位图标单字为 讲");
            TestAssert.True(pageSpecs[0].Enabled, "选页路径 Explain 可用");
            TestAssert.Equal("整份", pageSpecs[0].BadgeText, "选页路径 Explain 角标为 整份");

            TestAssert.Equal(AiActionKind.Hint, pageSpecs[1].Kind, "第2钮为 Hint");
            TestAssert.Equal("题目点拨", pageSpecs[1].Title, "Hint 标题正确");
            TestAssert.Equal("卡住的题，一步步给思路", pageSpecs[1].Subtitle, "Hint 副说明正确");
            TestAssert.Equal("拨", pageSpecs[1].IconChar, "Hint 占位图标单字为 拨");
            TestAssert.True(pageSpecs[1].Enabled, "选页路径 Hint 可用");
            TestAssert.Equal("第 14 页", pageSpecs[1].BadgeText, "选页路径 Hint 角标为 第 14 页");

            TestAssert.Equal(AiActionKind.Quiz, pageSpecs[2].Kind, "第3钮为 Quiz");
            TestAssert.Equal("出题考考我", pageSpecs[2].Title, "Quiz 标题正确");
            TestAssert.Equal("两道题，当场检验", pageSpecs[2].Subtitle, "Quiz 副说明正确");
            TestAssert.Equal("题", pageSpecs[2].IconChar, "Quiz 占位图标单字为 题");
            TestAssert.True(pageSpecs[2].Enabled, "选页路径 Quiz 可用");
            TestAssert.Equal("第 14 页", pageSpecs[2].BadgeText, "选页路径 Quiz 角标为 第 14 页");

            TestAssert.Equal(AiActionKind.KeyPoints, pageSpecs[3].Kind, "第4钮为 KeyPoints");
            TestAssert.Equal("划重点", pageSpecs[3].Title, "KeyPoints 标题正确");
            TestAssert.Equal("挑出最该记的那几条", pageSpecs[3].Subtitle, "KeyPoints 副说明正确");
            TestAssert.Equal("重", pageSpecs[3].IconChar, "KeyPoints 占位图标单字为 重");
            TestAssert.True(pageSpecs[3].Enabled, "选页路径 KeyPoints 可用");
            TestAssert.Equal("整份", pageSpecs[3].BadgeText, "选页路径 KeyPoints 角标为 整份");

            // 2. 整份路径：讲解/划重点可用且角标=整份；点拨/出题禁用且角标=先选一页
            IReadOnlyList<AiActionButtonSpec> wholeSpecs = AiPanelLogic.ComputeActionButtons(true, AiScopeEntryMode.Whole, 0);
            TestAssert.True(wholeSpecs[0].Enabled && wholeSpecs[0].BadgeText == "整份", "整份路径 Explain 可用且角标为 整份");
            TestAssert.False(wholeSpecs[1].Enabled, "整份路径 Hint 禁用");
            TestAssert.Equal("先选一页", wholeSpecs[1].BadgeText, "整份路径 Hint 角标为 先选一页");
            TestAssert.False(wholeSpecs[2].Enabled, "整份路径 Quiz 禁用");
            TestAssert.Equal("先选一页", wholeSpecs[2].BadgeText, "整份路径 Quiz 角标为 先选一页");
            TestAssert.True(wholeSpecs[3].Enabled && wholeSpecs[3].BadgeText == "整份", "整份路径 KeyPoints 可用且角标为 整份");

            // 3. 不可分页课件：四钮全开，角标全为 整份
            IReadOnlyList<AiActionButtonSpec> unpagSpecs = AiPanelLogic.ComputeActionButtons(false, AiScopeEntryMode.Unpaginatable, 0);
            TestAssert.True(
                unpagSpecs[0].Enabled && unpagSpecs[1].Enabled && unpagSpecs[2].Enabled && unpagSpecs[3].Enabled,
                "不可分页课件四按钮全部启用");
            TestAssert.True(
                unpagSpecs[0].BadgeText == "整份"
                && unpagSpecs[1].BadgeText == "整份"
                && unpagSpecs[2].BadgeText == "整份"
                && unpagSpecs[3].BadgeText == "整份",
                "不可分页课件四按钮角标全部为 整份");
        }

        private static void TestStateMachineTransitionsAndCollapseMemory()
        {
            var logic = new AiPanelLogic();
            TestAssert.Equal(AiPanelState.Closed, logic.State, "初始状态为 Closed");
            TestAssert.False(logic.IsOpen, "初始 IsOpen 为 false");
            TestAssert.False(logic.ShowFollowUpBar, "Closed 态不显示追问条");

            // 1. 打开可分页课件：Closed -> Loading -> PickPage -> Actions -> Result -> Actions -> PickPage
            string pptxPath = @"D:\班级课件库\数学\2026-12\三角函数复习.pptx";
            bool needLoad1 = logic.BeginOpen(pptxPath);
            TestAssert.True(needLoad1, "首次打开课件需要后台提取分页");
            TestAssert.Equal(AiPanelState.Loading, logic.State, "加载期间进入 Loading 态");
            TestAssert.False(logic.ShowFollowUpBar, "Loading 态不显示追问条");
            TestAssert.False(logic.ShowScopeRow, "Loading 态不显示范围行");

            var samplePages = new List<CoursePage>
            {
                new CoursePage { PageNumber = 1, Text = "第一页正文", FirstLine = "三角函数概念" },
                new CoursePage { PageNumber = 14, Text = "例题正文", FirstLine = "例题：求 y=2sin(2x+π/3) 的周期" },
                new CoursePage { PageNumber = 16, Text = "", FirstLine = "" }
            };
            bool completed = logic.CompletePageLoad(pptxPath, samplePages);
            TestAssert.True(completed, "CompletePageLoad 匹配当前课件成功");
            TestAssert.Equal(AiPanelState.PickPage, logic.State, "有分页返回进入 PickPage 态");
            TestAssert.True(logic.HasPages, "HasPages 为 true");
            TestAssert.True(logic.ShowScopeRow, "PickPage 态显示范围行");
            TestAssert.Equal("问哪一页？先点一下", logic.ScopeRowText, "PickPage 范围行左文案正确");
            TestAssert.True(logic.ShowWholeDocumentButton, "PickPage 态显示「整份 →」胶囊按钮");
            TestAssert.False(logic.ShowFollowUpBar, "PickPage 态不显示追问条");

            // 非法页码被拒绝
            TestAssert.False(logic.SelectPage(99), "不存在的页码 SelectPage 返回 false");
            TestAssert.Equal(AiPanelState.PickPage, logic.State, "非法页码不改变 PickPage 状态");

            // PickPage -> Actions (选第 14 页)
            TestAssert.True(logic.SelectPage(14), "选中第 14 页成功");
            TestAssert.Equal(AiPanelState.Actions, logic.State, "选页后进入 Actions 态");
            TestAssert.Equal(AiScopeEntryMode.Page, logic.EntryMode, "EntryMode 为 Page");
            TestAssert.Equal(14, logic.SelectedPageNumber, "SelectedPageNumber 为 14");
            TestAssert.Equal("正在问第 14 页", logic.ScopeRowText, "Actions 态范围行显示 正在问第 14 页");
            TestAssert.True(logic.ShowChangePageButton, "可分页课件 Actions 态显示「换一页」按钮");
            TestAssert.False(logic.ShowFollowUpBar, "Actions 态隐藏追问条");

            // Actions -> Result (点击 题目点拨)
            TestAssert.True(logic.SelectAction(AiActionKind.Hint), "点击可用动作 题目点拨 成功");
            TestAssert.Equal(AiPanelState.Result, logic.State, "点击动作后进入 Result 态");
            TestAssert.Equal(AiResultPhase.Loading, logic.ResultPhase, "进入 Result 态初始阶段为 Loading");
            TestAssert.False(logic.ShowFollowUpBar, "结果加载期间暂不显示追问条");
            TestAssert.False(logic.ShowScopeRow, "Result 态隐藏范围行");
            TestAssert.Equal("题目点拨 · 第 14 页", logic.ResultHeaderTitle, "Result 头部小标符合格式");
            string hintJson = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Hint, "");
            TestAssert.True(logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(hintJson), false), "完成 Hint 结果加载");
            TestAssert.Equal(AiResultPhase.Ready, logic.ResultPhase, "加载完成后进入 Ready 阶段");
            TestAssert.True(logic.ShowFollowUpBar, "Result Ready 态显示追问条");

            // Result -> Actions (点击 ‹ 返回)
            TestAssert.True(logic.BackToActions(), "Result 态点击返回回到 Actions 态");
            TestAssert.Equal(AiPanelState.Actions, logic.State, "返回后恢复 Actions 态");
            TestAssert.False(logic.ShowFollowUpBar, "返回 Actions 态后隐藏追问条");

            // Actions -> PickPage (点击 换一页，保留第 14 页高亮)
            TestAssert.True(logic.ChangePage(), "点击 换一页 返回 PickPage 态");
            TestAssert.Equal(AiPanelState.PickPage, logic.State, "换一页后回到 PickPage 态");
            TestAssert.Equal(14, logic.HighlightedPageNumber, "换一页保留上次选中第 14 页高亮记忆");
            IReadOnlyList<AiPageRowDisplay> pageRows = logic.GetPageRows();
            TestAssert.True(pageRows[1].IsSelected && !pageRows[0].IsSelected && !pageRows[2].IsSelected, "仅第 14 页行标记为选中高亮");

            // PickPage -> Actions (点击 整份 →)
            TestAssert.True(logic.SelectWhole(), "点击 整份 → 进入 Actions 态");
            TestAssert.Equal(AiPanelState.Actions, logic.State, "整份路径进入 Actions 态");
            TestAssert.Equal(AiScopeEntryMode.Whole, logic.EntryMode, "EntryMode 为 Whole");
            TestAssert.Equal("正在问整份", logic.ScopeRowText, "整份路径范围行显示 正在问整份");
            TestAssert.True(logic.ShowChangePageButton, "可分页课件整份路径仍显示「换一页」");
            TestAssert.False(logic.SelectAction(AiActionKind.Hint), "整份路径禁用 题目点拨，点击不跳转");
            TestAssert.False(logic.SelectAction(AiActionKind.Quiz), "整份路径禁用 出题考考我，点击不跳转");
            TestAssert.Equal(AiPanelState.Actions, logic.State, "点击禁用动作仍留在 Actions 态");
            TestAssert.True(logic.SelectAction(AiActionKind.Explain), "整份路径允许 讲讲这份课件");
            TestAssert.Equal("讲讲这份课件 · 整份", logic.ResultHeaderTitle, "整份路径 Result 小标正确");

            // 2. 收起保留与同课件/跨课件重开语义
            logic.Collapse();
            TestAssert.Equal(AiPanelState.Closed, logic.State, "收起后进入 Closed 态");
            bool reloadSame = logic.BeginOpen(pptxPath);
            TestAssert.False(reloadSame, "再次打开同一课件直接复用状态，不重新提取分页");
            TestAssert.Equal(AiPanelState.Actions, logic.State, "再次打开同一课件直接恢复到 Actions 态");
            TestAssert.Equal(AiScopeEntryMode.Whole, logic.EntryMode, "恢复原范围（整份）");

            // 再切回第 14 页，收起后重开同一课件（大小写不同）应恢复第 14 页
            logic.ChangePage();
            logic.SelectPage(14);
            logic.Collapse();
            bool reloadSameUpper = logic.BeginOpen(pptxPath.ToUpperInvariant());
            TestAssert.False(reloadSameUpper, "同路径大小写变化仍视为同一课件");
            TestAssert.Equal(AiPanelState.Actions, logic.State, "恢复到 Actions 态");
            TestAssert.Equal(14, logic.SelectedPageNumber, "恢复原范围第 14 页");

            // 3. 换了课件重新走打开流程，且不可分页课件直达 Actions 态
            string pdfPath = @"D:\班级课件库\物理\2026-12\动量守恒.pdf";
            bool needLoadPdf = logic.BeginOpen(pdfPath);
            TestAssert.True(needLoadPdf, "换了课件后需要重新提取分页");
            TestAssert.Equal(AiPanelState.Loading, logic.State, "换课件先进入 Loading 态");

            logic.CompletePageLoad(pdfPath, new List<CoursePage>());
            TestAssert.Equal(AiPanelState.Actions, logic.State, "不可分页课件返回空列表后直达 Actions 态");
            TestAssert.Equal(AiScopeEntryMode.Unpaginatable, logic.EntryMode, "不可分页 EntryMode 为 Unpaginatable");
            TestAssert.Equal("正在问整份", logic.ScopeRowText, "不可分页范围行显示 正在问整份");
            TestAssert.False(logic.ShowChangePageButton, "不可分页课件无「换一页」按钮");
            TestAssert.False(logic.ChangePage(), "不可分页课件调用 ChangePage 返回 false");
            TestAssert.True(logic.SelectAction(AiActionKind.Quiz), "不可分页课件 出题考考我 可正常点击");
            TestAssert.Equal("出题考考我 · 整份", logic.ResultHeaderTitle, "不可分页课件 Result 小标正确");

            // 4. Loading 期间收起会作废旧加载结果并下次重开重提
            string docxPath = @"D:\班级课件库\语文\2026-12\文言文.docx";
            TestAssert.True(logic.BeginOpen(docxPath), "打开新 docx 进入 Loading");
            logic.Collapse();
            TestAssert.Equal(AiPanelState.Closed, logic.State, "Loading 期间收起回到 Closed");
            TestAssert.False(logic.CompletePageLoad(docxPath, samplePages), "收起后到达的旧分页回调被忽略");
            TestAssert.Equal(AiPanelState.Closed, logic.State, "忽略过期回调后保持 Closed");
            TestAssert.True(logic.BeginOpen(docxPath), "Loading 中断后再打开同文件重新走加载流程");
        }

        private static void TestPageRowAndSelectionBarFormatting()
        {
            var emptyTextPage = new CoursePage { PageNumber = 3, Text = "   ", FirstLine = "" };
            AiPageRowDisplay emptyRow = AiPanelLogic.FormatPageRow(emptyTextPage, 3);
            TestAssert.True(emptyRow.IsEmptyText, "空白 Text 页标记 IsEmptyText=true");
            TestAssert.Equal("（这页没有文字，点进去只能讲个大概）", emptyRow.DisplayText, "无文字页展示诚实提示文案");
            TestAssert.True(emptyRow.IsSelected, "命中高亮页码时 IsSelected=true");

            var normalPage = new CoursePage { PageNumber = 5, Text = "第二行\n内容", FirstLine = "三角函数定义" };
            AiPageRowDisplay normalRow = AiPanelLogic.FormatPageRow(normalPage, 3);
            TestAssert.False(normalRow.IsEmptyText, "有文字页 IsEmptyText=false");
            TestAssert.Equal("三角函数定义", normalRow.DisplayText, "有文字页展示 FirstLine");
            TestAssert.False(normalRow.IsSelected, "未命中高亮页码时 IsSelected=false");

            TestAssert.Equal(
                "已选：《三角函数复习》",
                AiPanelLogic.FormatSelectedBarText("1201_三角函数复习.pptx"),
                "底部常驻条文案去日期前缀与扩展名格式正确");
        }

        private static void TestLayoutMetricsAndFontScaleBounds()
        {
            // 1. 底部常驻条布局与字号下限
            TestAssert.True(AiSelectionBarLayoutHelper.ButtonFontSizePt >= 22F, "底部常驻条「AI 解答」按钮字号 >= 22pt");
            AiSelectionBarLayoutMetrics barStd = AiSelectionBarLayoutHelper.ComputeLayoutMetrics(1600, 1.0f, 1.0f, 220, 56, 32);
            TestAssert.True(barStd.TotalHeight >= 72, "标准档底部常驻条高度 >= 72px");
            TestAssert.True(barStd.ButtonRect.Height >= 56, "标准档底部大按钮高度 >= 56px");
            TestAssert.True(barStd.LabelRect.Right < barStd.ButtonRect.Left, "标准档左侧已选文案与右侧按钮不重叠");

            AiSelectionBarLayoutMetrics barLarge = AiSelectionBarLayoutHelper.ComputeLayoutMetrics(580, 1.0f, 1.25f, 275, 70, 40);
            TestAssert.True(barLarge.ButtonRect.Height >= 70, "大屏 1.25x 下底部大按钮等比放大 >= 70px");
            TestAssert.True(barLarge.LabelRect.Right < barLarge.ButtonRect.Left, "840px 窄窗 + 大屏 1.25x 下底部常驻条左右不重叠");

            foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
            {
                foreach (int width in new[] { 580, 840, 1440 })
                {
                    var bar = AiSelectionBarLayoutHelper.ComputeLayoutMetrics(width, scale, 1.25f,
                        (int)(220 * scale), 56, 32, (int)(170 * scale));
                    TestAssert.True(bar.PickerRect.Left >= 0 && bar.PickerRect.Right < bar.ButtonRect.Left
                        && bar.ButtonRect.Right <= width, "选页与解答按钮同时可达");
                    TestAssert.True(bar.LabelRect.Width == 0 || bar.LabelRect.Right < bar.PickerRect.Left, "文件名不覆盖选页");
                }
            }
            var restored = new AiPanelViewSnapshot { HeightRatio = .71, IsExpanded = true }.Clone();
            TestAssert.True(restored.HeightRatio == .71 && restored.IsExpanded, "切换主题保留放大状态和原始高度");
            var compact = AiPanelLayoutHelper.ComputePanelBounds(840, 600, .2, 355);
            TestAssert.Equal(355, compact.Height, "拖动不能挤掉输入框与正文");
            TestAssert.Equal(600, compact.Bottom, "调整高度保持底部对齐");
            var full = AiPanelLayoutHelper.ComputePanelBounds(840, 600, .71, 355, true);
            TestAssert.True(full.Top == 0 && full.Height == 600 && full.Width == 840, "放大充满客户区");
            TestAssert.Equal(426, AiPanelLayoutHelper.ComputePanelBounds(840, 600, .71, 355).Height, "还原保留自定义高度");
            TestAssert.Equal(230, AiPanelLayoutHelper.ComputePanelBounds(320, 230, .4, 355).Height, "小窗口不越界");
            TestAssert.Equal(270, AiPanelLayoutHelper.PageStep(300), "键盘翻页保留 10% 上下文");

            // 2. 面板 52% 高度、选页行 >=72px、动作卡 >=88px 及字号下限
            AiLayoutRect panel1080 = AiPanelLayoutHelper.ComputePanelBounds(1920, 1080);
            TestAssert.True(panel1080.Height >= 540 && panel1080.Height <= 580, "1080p 下面板高度约为 52%（实际 " + panel1080.Height + "px）");
            TestAssert.Equal(1080, panel1080.Bottom, "面板贴紧窗体底部");

            TestAssert.True(AiPanelLayoutHelper.PageNumberFontSizePt >= 22F, "选页页码字号 >= 22pt");
            TestAssert.True(AiPanelLayoutHelper.PageLineFontSizePt >= 20F, "选页首行字号 >= 20pt");
            TestAssert.True(AiPanelLayoutHelper.ActionTitleFontSizePt >= 22F, "动作卡主标题字号 >= 22pt");
            TestAssert.True(AiPanelLayoutHelper.ActionSubtitleFontSizePt >= 17F, "动作卡副说明字号 >= 17pt");

            int rowHStd = AiPanelLayoutHelper.ComputePageRowHeight(1.0f, 1.0f);
            int rowHLarge = AiPanelLayoutHelper.ComputePageRowHeight(1.0f, 1.25f);
            TestAssert.True(rowHStd >= 72, "标准档选页行高 >= 72px");
            TestAssert.True(rowHLarge >= 90, "大屏 1.25x 选页行高 >= 90px");

            AiLayoutRect[] gridStd = AiPanelLayoutHelper.ComputeActionGridRects(1920, 360, 1.0f, 1.0f);
            TestAssert.Equal(4, gridStd.Length, "动作网格返回 4 个矩形");
            TestAssert.True(
                gridStd[0].Height >= 88 && gridStd[1].Height >= 88 && gridStd[2].Height >= 88 && gridStd[3].Height >= 88,
                "标准档 2x2 动作按钮每个高度 >= 88px");
            TestAssert.True(
                gridStd[0].Right < gridStd[1].Left && gridStd[0].Bottom < gridStd[2].Top,
                "2x2 动作按钮行列互不重叠");

            AiLayoutRect[] gridLarge = AiPanelLayoutHelper.ComputeActionGridRects(840, 260, 1.0f, 1.25f);
            TestAssert.True(gridLarge[0].Height >= 110, "大屏 1.25x 动作按钮等比放大 >= 110px");
        }

        private static void TestDualSkinThemeTokens()
        {
            AppTheme[] themes = new[] { AppTheme.Teal, AppTheme.WarmPaper };
            for (int i = 0; i < themes.Length; i++)
            {
                AppTheme t = themes[i];
                TestAssert.True(
                    t.AiRowButtonBorder != Color.Empty
                    && t.AiRowButtonFill != t.AiRowButtonBorder
                    && t.AiRowButtonText == t.AiRowButtonBorder,
                    t.Name + " 行内 AI 按钮使用当前皮肤强调色描边");
                TestAssert.True(
                    t.AiPrimaryButtonFill != Color.Empty
                    && t.AiPrimaryButtonText != Color.Empty
                    && t.AiPrimaryButtonFill != t.AiPrimaryButtonText,
                    t.Name + " 底部常驻大按钮填充与文字对比明确");
                TestAssert.True(
                    t.AiPanelBackground != Color.Empty
                    && t.AiAttitudeBarBackground != Color.Empty
                    && t.AiScopeRowBackground != Color.Empty
                    && t.AiDividerColor != Color.Empty
                    && t.AiActionDisabledBackground != Color.Empty
                    && t.AiActionDisabledText != t.PrimaryText,
                    t.Name + " AI 面板全部语义色与禁用色齐全");
            }

            TestAssert.True(
                AppTheme.Teal.AiPanelBackground != AppTheme.WarmPaper.AiPanelBackground
                && AppTheme.Teal.AiPrimaryButtonFill != AppTheme.WarmPaper.AiPrimaryButtonFill,
                "Teal 与 WarmPaper 双皮肤 AI 面板底色与强调色各自独立");
        }

        private static void TestBackgroundPageLoadRunner()
        {
            int callerThread = Thread.CurrentThread.ManagedThreadId;
            var uiQueue = new Queue<Action>();
            using (var uiQueued = new ManualResetEventSlim(false))
            using (var bgDone = new ManualResetEventSlim(false))
            {
                var runner = new AiPageLoadRunner(null, action =>
                {
                    lock (uiQueue)
                    {
                        uiQueue.Enqueue(action);
                    }
                    uiQueued.Set();
                });

                int workerThread = -1;
                string callbackPath = null;
                List<CoursePage> callbackPages = null;

                bool started = runner.StartLoad(
                    @"D:\test.pptx",
                    p =>
                    {
                        workerThread = Thread.CurrentThread.ManagedThreadId;
                        bgDone.Set();
                        return new List<CoursePage> { new CoursePage { PageNumber = 1, FirstLine = "第一页" } };
                    },
                    (p, pages) =>
                    {
                        callbackPath = p;
                        callbackPages = pages;
                    });

                TestAssert.True(started, "AiPageLoadRunner.StartLoad 提交后台任务成功");
                TestAssert.True(bgDone.Wait(5000), "后台分页提取在线程池完成");
                TestAssert.True(uiQueued.Wait(5000), "提取完成后通过封送器投递 UI 回调");
                TestAssert.True(workerThread != callerThread, "分页提取实际在后台线程执行而非卡 UI 线程");
                Action queuedAction;
                lock (uiQueue)
                {
                    TestAssert.Equal(1, uiQueue.Count, "提取完成后通过封送器投递 1 次 UI 回调");
                    queuedAction = uiQueue.Dequeue();
                }

                queuedAction();
                TestAssert.Equal(@"D:\test.pptx", callbackPath, "UI 回调收到正确文件路径");
                TestAssert.True(callbackPages != null && callbackPages.Count == 1, "UI 回调收到提取分页");
            }

            // 过期 generation 回调被拦截
            var immediateQueue = new Queue<Action>();
            var syncRunner = new AiPageLoadRunner(work => { work(); return true; }, a => immediateQueue.Enqueue(a));
            int staleHits = 0;
            syncRunner.StartLoad(
                @"D:\old.pptx",
                p => new List<CoursePage> { new CoursePage { PageNumber = 1 } },
                (p, pages) => staleHits++);
            syncRunner.CancelPending();
            while (immediateQueue.Count > 0)
            {
                immediateQueue.Dequeue()();
            }

            TestAssert.Equal(0, staleHits, "CancelPending 后旧加载结果的 UI 回调被安全忽略");
        }

        private static void TestViewStateSnapshotAndReflectionWiring()
        {
            var snapshot = new MainFormViewState
            {
                ActiveSlidePath = @"D:\库\数学\2026-12\三角.pptx",
                AiPanelSnapshot = new AiPanelViewSnapshot
                {
                    State = AiPanelState.Actions,
                    ResumeState = AiPanelState.Actions,
                    CurrentFilePath = @"D:\库\数学\2026-12\三角.pptx",
                    LoadedForCurrentFile = true,
                    EntryMode = AiScopeEntryMode.Page,
                    SelectedPageNumber = 14,
                    HighlightedPageNumber = 14,
                    Pages = new List<CoursePage> { new CoursePage { PageNumber = 14, FirstLine = "周期" } }
                }
            };
            MainFormViewState cloned = snapshot.Clone();
            TestAssert.Equal(snapshot.ActiveSlidePath, cloned.ActiveSlidePath, "MainFormViewState.Clone 保留 ActiveSlidePath");
            TestAssert.True(
                cloned.AiPanelSnapshot != null
                && cloned.AiPanelSnapshot.State == AiPanelState.Actions
                && cloned.AiPanelSnapshot.SelectedPageNumber == 14
                && cloned.AiPanelSnapshot.Pages.Count == 1,
                "MainFormViewState.Clone 保留 AI 面板状态与选中页范围");

            FieldInfo editBtn = typeof(SlideRow).GetField("_editButton", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo reclassifyBtn = typeof(SlideRow).GetField("_reclassifyButton", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo playBtn = typeof(SlideRow).GetField("_playButton", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo aiBtn = typeof(SlideRow).GetField("_aiButton", BindingFlags.Instance | BindingFlags.NonPublic);
            EventInfo aiEvent = typeof(SlideRow).GetEvent("AiAnswerClicked", BindingFlags.Instance | BindingFlags.Public);
            TestAssert.True(
                editBtn != null && reclassifyBtn != null && playBtn != null && aiBtn != null && aiEvent != null,
                "SlideRow 保留原有三按钮并新增第 4 个 _aiButton 与 AiAnswerClicked 事件");

            FieldInfo selBarField = typeof(MainForm).GetField("_aiSelectionBar", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo panelField = typeof(MainForm).GetField("_aiAnswerPanel", BindingFlags.Instance | BindingFlags.NonPublic);
            TestAssert.True(
                selBarField != null && selBarField.FieldType == typeof(AiSelectionBarPanel)
                && panelField != null && panelField.FieldType == typeof(AiAnswerPanel),
                "MainForm 接入 AiSelectionBarPanel 与 AiAnswerPanel");
        }

        internal static int RunXvfbAiSmoke(string screenshotDir)
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "SlideKeeperAiSmoke_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string prevTheme = ThemeManager.Current.Name;
            string prevScale = FontManager.CurrentUiScaleName;
            try
            {
                if (!string.IsNullOrWhiteSpace(screenshotDir))
                {
                    Directory.CreateDirectory(screenshotDir);
                }

                string libRoot = Path.Combine(tempDir, "Lib");
                string cfgDir = Path.Combine(libRoot, "_Config");
                string mathDir = Path.Combine(libRoot, "数学", "2026-12");
                string physDir = Path.Combine(libRoot, "物理", "2026-12");
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(mathDir);
                Directory.CreateDirectory(physDir);

                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(cfgDir);
                loaded.Config.LibraryRoot = libRoot;
                loaded.Config.DriveSweepConfirmed = true;
                loaded.Config.SkinTheme = AppConfig.SkinThemeWarmPaper;
                ConfigManager.SaveAppConfig(cfgDir, loaded.Config);

                string pptxPath = Path.Combine(mathDir, "1201_三角函数复习.pptx");
                string pdfPath = Path.Combine(physDir, "1201_动量守恒专题.pdf");
                WriteSamplePptx(pptxPath, 16);
                File.WriteAllBytes(pdfPath, Encoding.UTF8.GetBytes("%PDF-1.4\n%sample\n"));

                var pptxItem = new SlideItem
                {
                    FullPath = pptxPath,
                    FileName = Path.GetFileName(pptxPath),
                    Subject = "数学",
                    FileTime = DateTime.Now
                };
                var pdfItem = new SlideItem
                {
                    FullPath = pdfPath,
                    FileName = Path.GetFileName(pdfPath),
                    Subject = "物理",
                    FileTime = DateTime.Now
                };

                using (var form = new MainForm(libRoot))
                {
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(20, 20);
                    form.WindowState = FormWindowState.Normal;
                    form.Size = new Size(1440, 820);
                    form.Show();
                    PumpEvents(10);

                    Point bottomPosBefore = form.BottomActionBarForTest.Location;
                    Size bottomSizeBefore = form.BottomActionBarForTest.Size;
                    if (form.AiSelectionBarForTest.Visible || form.AiAnswerPanelForTest.Visible)
                    {
                        Console.WriteLine("XVFB_AI_FAIL: initial bar or panel unexpectedly visible");
                        return 2;
                    }

                    form.SetActiveSlideForTest(pptxItem);
                    PumpEvents(5);

                    Point bottomPosAfter = form.BottomActionBarForTest.Location;
                    Size bottomSizeAfter = form.BottomActionBarForTest.Size;
                    if (!form.AiSelectionBarForTest.Visible
                        || form.AiSelectionBarForTest.SelectedLabelText != "已选：《三角函数复习》"
                        || bottomPosBefore != bottomPosAfter
                        || bottomSizeBefore != bottomSizeAfter)
                    {
                        Console.WriteLine(
                            "XVFB_AI_FAIL: bar mismatch visible=" + form.AiSelectionBarForTest.Visible
                            + " label=" + form.AiSelectionBarForTest.SelectedLabelText
                            + " before=" + bottomPosBefore + "/" + bottomSizeBefore
                            + " after=" + bottomPosAfter + "/" + bottomSizeAfter);
                        return 3;
                    }

                    SaveFormScreenshot(form, screenshotDir, "warm_bar.png");

                    // 单5b：验证 MainForm 默认提供者为 CachingAiAnswerProvider(HttpAiAnswerProvider) 且构造不报错
                    var defaultCaching = form.AiAnswerPanelForTest.AnswerProviderForTest as CachingAiAnswerProvider;
                    if (defaultCaching == null || !(defaultCaching.InnerProvider is HttpAiAnswerProvider))
                    {
                        Console.WriteLine("XVFB_AI_FAIL: default provider is not CachingAiAnswerProvider(HttpAiAnswerProvider)");
                        return 31;
                    }

                    // 底栏直达选页，取消后保留首次选页列表。
                    int pickerCalls = 0;
                    form.AiAnswerPanelForTest.SetOpenPickerFuncForTest(req => { pickerCalls++; return null; });
                    form.AiSelectionBarForTest.PickerButtonForTest.PerformClick();
                    DateTime deadline = DateTime.UtcNow.AddSeconds(10);
                    while (DateTime.UtcNow < deadline && form.AiAnswerPanelForTest.Logic.State == AiPanelState.Loading)
                    {
                        Application.DoEvents();
                        Thread.Sleep(20);
                    }
                    PumpEvents(5);

                    if (form.AiAnswerPanelForTest.Logic.State != AiPanelState.PickPage
                        || form.AiAnswerPanelForTest.Logic.Pages.Count != 16)
                    {
                        Console.WriteLine(
                            "XVFB_AI_FAIL: expected PickPage with 16 pages, got state="
                            + form.AiAnswerPanelForTest.Logic.State
                            + " count=" + form.AiAnswerPanelForTest.Logic.Pages.Count);
                        return 4;
                    }

                    var answer = form.AiAnswerPanelForTest;
                    TestAssert.Equal(1, pickerCalls, "底栏直达只弹出一次选页器");
                    answer.PickerButtonForTest.PerformClick();
                    TestAssert.Equal(2, pickerCalls, "首屏顶部入口可直接选页");
                    answer.SetOpenPickerFuncForTest(null);
                    int previousHeight = answer.Height;
                    answer.ExpandButtonForTest.PerformClick();
                    TestAssert.Equal(form.ClientSize.Height, answer.Height, "放大铺满窗口");
                    answer.ExpandButtonForTest.PerformClick();
                    TestAssert.Equal(previousHeight, answer.Height, "还原高度");
                    // 直接派发上边缘拖动，验证使用屏幕坐标而不会在面板移动后反复跳动。
                    var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                    var down = typeof(AiAnswerPanel).GetMethod("OnMouseDown", flags);
                    var move = typeof(AiAnswerPanel).GetMethod("OnMouseMove", flags);
                    var up = typeof(AiAnswerPanel).GetMethod("OnMouseUp", flags);
                    down.Invoke(answer, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 80, 5, 0) });
                    move.Invoke(answer, new object[] { new MouseEventArgs(MouseButtons.Left, 0, 80, -35, 0) });
                    move.Invoke(answer, new object[] { new MouseEventArgs(MouseButtons.Left, 0, 80, -15, 0) });
                    up.Invoke(answer, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 80, 5, 0) });
                    TestAssert.Equal(previousHeight + 60, answer.Height, "连续拖动两次累计增加 60px");
                    answer.ExpandButtonForTest.PerformClick();
                    answer.ExpandButtonForTest.PerformClick();
                    TestAssert.Equal(previousHeight + 60, answer.Height, "放大再还原回到拖动后的高度");
                    TestAssert.False(answer.TryPageResult(Keys.PageDown), "选页时不拦截翻页");
                    SaveFormScreenshot(form, screenshotDir, "warm_pickpage.png");

                    form.AiAnswerPanelForTest.PageListForTest.EnsurePageVisible(16);
                    PumpEvents(3);
                    SaveFormScreenshot(form, screenshotDir, "warm_pickpage_empty.png");

                    // 选第 14 页 -> Actions
                    form.AiAnswerPanelForTest.SelectPageFromUi(14);
                    PumpEvents(5);
                    if (form.AiAnswerPanelForTest.Logic.State != AiPanelState.Actions
                        || form.AiAnswerPanelForTest.ScopeBarForTest.ScopeText != "正在问第 14 页"
                        || !form.AiAnswerPanelForTest.PickerButtonForTest.Visible)
                    {
                        Console.WriteLine("XVFB_AI_FAIL: page 14 actions state mismatch");
                        return 5;
                    }

                    SaveFormScreenshot(form, screenshotDir, "warm_actions_page.png");

                        // 单4：在 WarmPaper 皮肤下实测四种结果卡、点拨三层展开、出题对错交互、追问条与状态视图
                    int warmCheck = VerifyStage4ResultCardsInSmoke(form, screenshotDir, "warm");
                    if (warmCheck != 0)
                    {
                        return warmCheck;
                    }

                    // v2.1 单A：在 WarmPaper 皮肤下实测底部输入条、不足2字提示、FreeAsk、会话挂起恢复与外部点击失焦
                    int warmV21Check = VerifyV21ClientAInSmoke(form, pptxItem, screenshotDir, "warm");
                    if (warmV21Check != 0)
                    {
                        return warmV21Check;
                    }

                    // v2.1 单B：在 WarmPaper 皮肤下实测多轮卡片流、问条、猜你想问、回退罐头、6轮上限与挂起恢复
                    int warmV21BCheck = VerifyV21ClientBInSmoke(form, pptxItem, screenshotDir, "warm");
                    if (warmV21BCheck != 0)
                    {
                        return warmV21BCheck;
                    }

                    // 返回 Actions -> 换一页 -> PickPage 高亮第 14 页
                    form.AiAnswerPanelForTest.BackToActionsFromUi();
                    form.AiAnswerPanelForTest.ChangePageFromUi();
                    PumpEvents(5);
                    if (form.AiAnswerPanelForTest.Logic.State != AiPanelState.PickPage
                        || form.AiAnswerPanelForTest.Logic.HighlightedPageNumber != 14)
                    {
                        Console.WriteLine("XVFB_AI_FAIL: change page highlight lost");
                        return 7;
                    }

                    SaveFormScreenshot(form, screenshotDir, "warm_pickpage_highlighted.png");

                    // 整份路径 -> 禁用 点拨/出题
                    form.AiAnswerPanelForTest.SelectWholeFromUi();
                    PumpEvents(5);
                    IReadOnlyList<AiActionButtonSpec> wholeSpecs = form.AiAnswerPanelForTest.Logic.GetActionButtons();
                    if (form.AiAnswerPanelForTest.Logic.EntryMode != AiScopeEntryMode.Whole
                        || wholeSpecs[1].Enabled
                        || wholeSpecs[2].Enabled
                        || wholeSpecs[1].BadgeText != "先选一页")
                    {
                        Console.WriteLine("XVFB_AI_FAIL: whole scope disable mismatch");
                        return 8;
                    }

                    SaveFormScreenshot(form, screenshotDir, "warm_actions_whole.png");

                    // 点面板外列表区判定
                    bool outsideList = MainForm.ShouldDismissPanelOnOutsideMouseDown(form.VirtualListForTest, form.AiAnswerPanelForTest, form);
                    bool insidePanel = MainForm.ShouldDismissPanelOnOutsideMouseDown(form.AiAnswerPanelForTest.ScopeBarForTest, form.AiAnswerPanelForTest, form);
                    if (!outsideList || insidePanel)
                    {
                        Console.WriteLine("XVFB_AI_FAIL: outside click hit test mismatch");
                        return 9;
                    }

                    // 切至第 14 页并收起再重开验证记忆 + 切 Teal 皮肤保留面板状态
                    form.AiAnswerPanelForTest.ChangePageFromUi();
                    form.AiAnswerPanelForTest.SelectPageFromUi(14);
                    form.AiAnswerPanelForTest.Collapse();
                    form.AiAnswerPanelForTest.OpenForSlide(pptxItem);
                    PumpEvents(4);
                    if (form.AiAnswerPanelForTest.Logic.State != AiPanelState.Actions
                        || form.AiAnswerPanelForTest.Logic.SelectedPageNumber != 14)
                    {
                        Console.WriteLine("XVFB_AI_FAIL: collapse/reopen same slide memory failed");
                        return 10;
                    }

                    MainFormViewState snapshot = form.ExportViewStateSnapshot();
                    loaded.Config.SkinTheme = AppConfig.SkinThemeTeal;
                    ConfigManager.SaveAppConfig(cfgDir, loaded.Config);
                    ThemeManager.ApplyTheme(AppConfig.SkinThemeTeal);
                    using (var tealForm = new MainForm(libRoot))
                    {
                        tealForm.StartPosition = FormStartPosition.Manual;
                        tealForm.Location = new Point(20, 20);
                        tealForm.WindowState = FormWindowState.Normal;
                        tealForm.Size = new Size(1440, 820);
                        tealForm.RestoreViewStateSnapshot(snapshot);
                        tealForm.Show();
                        PumpEvents(10);

                        if (!tealForm.AiAnswerPanelForTest.IsOpen
                            || tealForm.AiAnswerPanelForTest.Logic.State != AiPanelState.Actions
                            || tealForm.AiAnswerPanelForTest.Logic.SelectedPageNumber != 14)
                        {
                            Console.WriteLine("XVFB_AI_FAIL: Teal theme switch did not preserve open AI panel");
                            return 11;
                        }

                        SaveFormScreenshot(tealForm, screenshotDir, "teal_actions_page.png");

                        int tealCheck = VerifyStage4ResultCardsInSmoke(tealForm, screenshotDir, "teal");
                        if (tealCheck != 0)
                        {
                            return 20 + tealCheck;
                        }

                        // 单5b：实测真实缓存写入后的「看看以前的回答」联动（优先当前键/跨动作兜底渲染 + 缓存角标）
                        int stage5bCacheCheck = VerifyStage5bRealCacheHistoryInSmoke(tealForm, cfgDir, pptxPath);
                        if (stage5bCacheCheck != 0)
                        {
                            return stage5bCacheCheck;
                        }

                        // v2.1 单A：在 Teal 皮肤下实测输入条、FreeAsk 与渲染不挤压底部栏
                        int tealV21Check = VerifyV21ClientAInSmoke(tealForm, pptxItem, screenshotDir, "teal");
                        if (tealV21Check != 0)
                        {
                            return tealV21Check;
                        }

                        // v2.1 单B：在 Teal 皮肤下实测多轮卡片流、猜你想问与 6 轮上限封顶
                        int tealV21BCheck = VerifyV21ClientBInSmoke(tealForm, pptxItem, screenshotDir, "teal");
                        if (tealV21BCheck != 0)
                        {
                            return tealV21BCheck;
                        }

                        // 测试不可分页 PDF 直达 Actions（四钮全开，无 换一页 按钮）
                        tealForm.SetActiveSlideForTest(pdfItem);
                        tealForm.AiAnswerPanelForTest.OpenForSlide(pdfItem);
                        DateTime pdfDeadline = DateTime.UtcNow.AddSeconds(10);
                        while (DateTime.UtcNow < pdfDeadline && tealForm.AiAnswerPanelForTest.Logic.State == AiPanelState.Loading)
                        {
                            Application.DoEvents();
                            Thread.Sleep(20);
                        }
                        PumpEvents(5);

                        if (tealForm.AiAnswerPanelForTest.Logic.State != AiPanelState.Actions
                            || tealForm.AiAnswerPanelForTest.Logic.EntryMode != AiScopeEntryMode.Unpaginatable
                            || tealForm.AiAnswerPanelForTest.ScopeBarForTest.ScopeButtonForTest.Visible)
                        {
                            Console.WriteLine("XVFB_AI_FAIL: unpaginatable PDF state mismatch");
                            return 12;
                        }

                        SaveFormScreenshot(tealForm, screenshotDir, "teal_actions_unpaginatable.png");

                        tealForm.AiAnswerPanelForTest.Collapse();
                        PumpEvents(5);
                        SaveFormScreenshot(tealForm, screenshotDir, "teal_bar.png");
                    }
                }

                int clientBControlCheck = AiV21ClientBTests.RunXvfbControlChecks();
                if (clientBControlCheck != 0)
                {
                    return clientBControlCheck;
                }

                if (TestAssert.FailedCount > 0)
                {
                    Console.WriteLine("XVFB_AI_FAIL: failed assertions=" + TestAssert.FailedCount);
                    return 99;
                }
                Console.WriteLine("XVFB_AI_SMOKE_OK");
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("XVFB_AI_EXCEPTION: " + ex);
                return 99;
            }
            finally
            {
                ThemeManager.ApplyTheme(prevTheme);
                FontManager.SetUiScale(prevScale);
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

        private static int VerifyStage4ResultCardsInSmoke(MainForm form, string screenshotDir, string skinPrefix)
        {
            AiAnswerPanel panel = form.AiAnswerPanelForTest;
            panel.SetAnswerProviderForTest(new FakeAiAnswerProvider());
            panel.SetHasCachedHistoryForTest(false);

            // 1. 讲解卡
            panel.SelectActionFromUi(AiActionKind.Explain);
            if (!WaitForResultReady(panel))
            {
                Console.WriteLine("XVFB_AI_FAIL: explain did not reach Ready on " + skinPrefix);
                return 60;
            }
            PumpEvents(4);
            if (!panel.FollowUpBarForTest.Visible
                || panel.ResultViewForTest.HeaderTitleText != "讲讲这份课件 · 整份"
                || panel.FollowUpBarForTest.PillButtonsForTest.Length != 3
                || panel.FollowUpBarForTest.PillButtonsForTest[0].Height < 48)
            {
                Console.WriteLine("XVFB_AI_FAIL: explain header or follow-up bar invalid on " + skinPrefix);
                return 61;
            }
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_result_explain.png");

            if (panel.Logic.HasPages)
            {
                TestAssert.True(panel.PickerButtonForTest.Visible, "回答中顶部选页按钮可见");
                panel.ResultViewForTest.ScrollBodyToBottomForTest();
                int savedY = panel.ResultViewForTest.BodyScrollOffsetForTest;
                panel.InputBarForTest.DraftText = "保留草稿";
                panel.SetOpenPickerFuncForTest(req => req.CurrentPageNumber);
                panel.PickerButtonForTest.PerformClick();
                panel.SetOpenPickerFuncForTest(req => 1);
                panel.ConfirmPageChangeForTest = page => false;
                panel.PickerButtonForTest.PerformClick();
                panel.ConfirmPageChangeForTest = null;
                panel.SetOpenPickerFuncForTest(null);
                panel.ExpandButtonForTest.PerformClick();
                SaveFormScreenshot(form, screenshotDir, skinPrefix + "_expanded.png");
                panel.ExpandButtonForTest.PerformClick();
                TestAssert.Equal(savedY, panel.ResultViewForTest.BodyScrollOffsetForTest, "取消切页和放大还原后阅读位置不变");
                TestAssert.Equal("保留草稿", panel.InputBarForTest.DraftText, "切页取消和放大还原后保留问题");
                TestAssert.Equal(1, panel.Logic.CompletedTurnCount, "原对话未被清除");
                panel.InputBarForTest.FocusInputForTest();
                TestAssert.False(panel.TryPageResult(Keys.PageUp), "输入焦点下不抢快捷键");
                panel.DefocusInput();
                panel.InputBarForTest.DraftText = "";
                TestAssert.True(panel.TryPageResult(Keys.PageUp), "回答中可以上翻");
                TestAssert.True(panel.TryPageResult(Keys.PageDown), "回答中可以下翻");
            }

            // 追问：举个例子
            panel.RequestFollowUpFromUi(AiFollowUpVariants.Example);
            if (!WaitForResultReady(panel) || panel.Logic.ActiveVariant != AiFollowUpVariants.Example)
            {
                Console.WriteLine("XVFB_AI_FAIL: follow-up failed on " + skinPrefix);
                return 62;
            }
            PumpEvents(4);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_result_followup.png");

            // 返回动作页
            panel.BackToActionsFromUi();
            PumpEvents(3);

            // 2. 点拨卡：先折叠态，再展开第 2、3 层
            panel.SelectActionFromUi(AiActionKind.Hint);
            if (!WaitForResultReady(panel))
            {
                Console.WriteLine("XVFB_AI_FAIL: hint did not reach Ready on " + skinPrefix);
                return 63;
            }
            PumpEvents(4);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_result_hint_collapsed.png");

            panel.ToggleHintStep2FromUi();
            PumpEvents(3);
            panel.ResultViewForTest.ScrollBodyToOffsetForTest(130);
            PumpEvents(3);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_result_hint_l2.png");

            panel.ToggleHintStep3FromUi();
            PumpEvents(4);
            if (!panel.Logic.HintStep2Expanded || !panel.Logic.HintStep3Expanded)
            {
                Console.WriteLine("XVFB_AI_FAIL: hint layer 3 expand failed on " + skinPrefix);
                return 64;
            }
            panel.ResultViewForTest.ScrollBodyToBottomForTest();
            PumpEvents(3);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_result_hint_expanded.png");
            panel.BackToActionsFromUi();
            PumpEvents(3);

            // 3. 出题卡：未作答 -> 第1题答错 -> 下一题 -> 第2题答对（小结）
            panel.SelectActionFromUi(AiActionKind.Quiz);
            if (!WaitForResultReady(panel))
            {
                Console.WriteLine("XVFB_AI_FAIL: quiz did not reach Ready on " + skinPrefix);
                return 65;
            }
            PumpEvents(4);
            Rectangle opt0Rect = panel.ResultViewForTest.GetBodyHitRectForTest("quiz_option", 0);
            Rectangle opt1Rect = panel.ResultViewForTest.GetBodyHitRectForTest("quiz_option", 1);
            if (opt0Rect.Height < 64 || opt0Rect.Bottom >= opt1Rect.Top)
            {
                Console.WriteLine("XVFB_AI_FAIL: quiz option geometry invalid on " + skinPrefix + " h=" + opt0Rect.Height);
                return 66;
            }
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_result_quiz_q1.png");

            // 第1题答错（选 0，正确为 1）
            panel.SelectQuizOptionFromUi(0);
            PumpEvents(4);
            panel.ResultViewForTest.ScrollBodyToOffsetForTest(opt0Rect.Top - 6);
            PumpEvents(3);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_result_quiz_q1_wrong_opts.png");
            panel.ResultViewForTest.ScrollBodyToBottomForTest();
            PumpEvents(3);
            if (panel.Logic.QuizCorrectCount != 0 || panel.ResultViewForTest.GetBodyHitRectForTest("quiz_next", 0).IsEmpty)
            {
                Console.WriteLine("XVFB_AI_FAIL: quiz q1 wrong feedback/next invalid on " + skinPrefix);
                return 67;
            }
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_result_quiz_q1_wrong.png");

            // 下一题 -> 第2题答对（正确为 2）
            panel.AdvanceQuizNextFromUi();
            PumpEvents(3);
            Rectangle q2Opt1Rect = panel.ResultViewForTest.GetBodyHitRectForTest("quiz_option", 1);
            panel.SelectQuizOptionFromUi(2);
            PumpEvents(4);
            panel.ResultViewForTest.ScrollBodyToOffsetForTest(q2Opt1Rect.Top - 6);
            PumpEvents(3);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_result_quiz_q2_right_opts.png");
            panel.ResultViewForTest.ScrollBodyToBottomForTest();
            PumpEvents(3);
            if (panel.Logic.QuizCorrectCount != 1 || panel.Logic.QuizSummaryText != "这一组 2 题，答对 1 题")
            {
                Console.WriteLine("XVFB_AI_FAIL: quiz q2 summary invalid on " + skinPrefix);
                return 68;
            }
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_result_quiz_q2_right.png");
            panel.BackToActionsFromUi();
            PumpEvents(3);

            // 4. 划重点卡（并验证缓存角标显隐）
            panel.SetNextAnswerFromCacheForTest(true);
            panel.SelectActionFromUi(AiActionKind.KeyPoints);
            if (!WaitForResultReady(panel) || !panel.ResultViewForTest.IsCacheBadgeVisible)
            {
                Console.WriteLine("XVFB_AI_FAIL: keypoints or cache badge failed on " + skinPrefix);
                return 69;
            }
            PumpEvents(4);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_result_keypoints_top.png");
            panel.ResultViewForTest.ScrollBodyToBottomForTest();
            PumpEvents(3);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_result_keypoints_cached.png");
            panel.BackToActionsFromUi();
            PumpEvents(3);

            // 5. 五状态：Offline（默认无缓存不显示入口 -> 注入有缓存后显示入口）、Quota（带缓存入口）、Failed
            panel.SetHasCachedHistoryForTest(null);
            panel.SetAnswerProviderForTest(new StaticOutcomeProvider(AiAnswerOutcomeKind.Offline));
            panel.SelectActionFromUi(AiActionKind.Explain);
            if (!WaitForResultPhase(panel, AiResultPhase.Offline)
                || panel.FollowUpBarForTest.Visible
                || panel.ResultViewForTest.GetBodyHitRectForTest("retry", 0).IsEmpty
                || !panel.ResultViewForTest.GetBodyHitRectForTest("view_cache", 0).IsEmpty)
            {
                Console.WriteLine("XVFB_AI_FAIL: offline default cache hidden invalid on " + skinPrefix);
                return 70;
            }
            panel.SetHasCachedHistoryForTest(true);
            if (panel.ResultViewForTest.GetBodyHitRectForTest("view_cache", 0).IsEmpty)
            {
                Console.WriteLine("XVFB_AI_FAIL: offline with cache entry missing on " + skinPrefix);
                return 70;
            }
            PumpEvents(4);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_status_offline.png");
            panel.ViewCachedHistoryFromUi();
            if (panel.Logic.State != AiPanelState.Actions)
            {
                Console.WriteLine("XVFB_AI_FAIL: view_cache click did not return to Actions on " + skinPrefix);
                return 70;
            }

            panel.SetAnswerProviderForTest(new StaticOutcomeProvider(AiAnswerOutcomeKind.Quota));
            panel.SelectActionFromUi(AiActionKind.Explain);
            if (!WaitForResultPhase(panel, AiResultPhase.Quota)
                || panel.ResultViewForTest.GetBodyHitRectForTest("view_cache", 0).IsEmpty)
            {
                Console.WriteLine("XVFB_AI_FAIL: quota state invalid on " + skinPrefix);
                return 71;
            }
            PumpEvents(4);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_status_quota.png");
            panel.BackToActionsFromUi();

            panel.SetHasCachedHistoryForTest(false);
            panel.SetAnswerProviderForTest(new StaticOutcomeProvider(AiAnswerOutcomeKind.Failed));
            panel.SelectActionFromUi(AiActionKind.Explain);
            if (!WaitForResultPhase(panel, AiResultPhase.Failed)
                || panel.ResultViewForTest.GetBodyHitRectForTest("retry", 0).IsEmpty)
            {
                Console.WriteLine("XVFB_AI_FAIL: failed state invalid on " + skinPrefix);
                return 72;
            }
            PumpEvents(4);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_status_failed.png");
            panel.BackToActionsFromUi();

            // 网慢态：超过阈值追加「有点慢，再等等」与「换个方式再试」，点击取消等待回动作页
            int prevSlowMs = panel.SlowThresholdMsForTest;
            panel.SlowThresholdMsForTest = 50;
            panel.SetAnswerProviderForTest(new DelayedOutcomeProvider(1500));
            panel.SelectActionFromUi(AiActionKind.Explain);
            if (!WaitForResultPhaseDirect(panel, AiResultPhase.Slow)
                || panel.ResultViewForTest.GetBodyHitRectForTest("switch_method", 0).IsEmpty)
            {
                panel.SlowThresholdMsForTest = prevSlowMs;
                Console.WriteLine("XVFB_AI_FAIL: slow state invalid on " + skinPrefix);
                return 73;
            }
            PumpEvents(3);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_status_slow.png");
            panel.SwitchMethodFromSlowUi();
            panel.SlowThresholdMsForTest = prevSlowMs;
            if (panel.Logic.State != AiPanelState.Actions)
            {
                Console.WriteLine("XVFB_AI_FAIL: switch method did not return to Actions on " + skinPrefix);
                return 74;
            }

            panel.SetAnswerProviderForTest(new FakeAiAnswerProvider());
            PumpEvents(3);
            return 0;
        }

        private static int VerifyStage5bRealCacheHistoryInSmoke(MainForm form, string cfgDir, string pptxPath)
        {
            AiAnswerPanel panel = form.AiAnswerPanelForTest;
            panel.SetHasCachedHistoryForTest(null);

            if (!FileFingerprintHelper.TryComputeFingerprint(pptxPath, out string fp))
            {
                Console.WriteLine("XVFB_AI_FAIL: stage5b failed to fingerprint pptx");
                return 80;
            }

            AiAnswerCacheManager.Put(cfgDir, new AiAnswerRecord
            {
                FileFingerprint = fp,
                PageNumber = 5,
                Action = "hint",
                Variant = "",
                ResponseJson = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Hint, ""),
                CreatedAt = "2026-12-02 01:15:00"
            });

            panel.SetAnswerProviderForTest(new StaticOutcomeProvider(AiAnswerOutcomeKind.Offline));
            panel.SelectActionFromUi(AiActionKind.Explain);
            if (!WaitForResultPhase(panel, AiResultPhase.Offline)
                || panel.ResultViewForTest.GetBodyHitRectForTest("view_cache", 0).IsEmpty)
            {
                Console.WriteLine("XVFB_AI_FAIL: stage5b real cache view_cache button missing in Offline state");
                return 81;
            }

            panel.ViewCachedHistoryFromUi();
            PumpEvents(4);
            if (panel.Logic.State != AiPanelState.Result
                || panel.Logic.ResultPhase != AiResultPhase.Ready
                || panel.Logic.SelectedAction != AiActionKind.Hint
                || panel.ResultViewForTest.HeaderTitleText != "题目点拨 · 第 5 页"
                || !panel.ResultViewForTest.IsCacheBadgeVisible)
            {
                Console.WriteLine("XVFB_AI_FAIL: stage5b ViewCachedHistoryFromUi did not render cached Hint card properly");
                return 82;
            }

            panel.BackToActionsFromUi();
            panel.ChangePageFromUi();
            panel.SelectPageFromUi(14);
            panel.SetAnswerProviderForTest(new FakeAiAnswerProvider());
            try
            {
                string cachePath = AiAnswerCacheManager.GetCachePath(cfgDir);
                if (!string.IsNullOrEmpty(cachePath) && File.Exists(cachePath))
                {
                    File.Delete(cachePath);
                }
            }
            catch
            {
            }
            PumpEvents(3);
            return 0;
        }

        private static int VerifyV21ClientAInSmoke(MainForm form, SlideItem pptxItem, string screenshotDir, string skinPrefix)
        {
            AiAnswerPanel panel = form.AiAnswerPanelForTest;
            panel.SetAnswerProviderForTest(new FakeAiAnswerProvider());
            Point bottomPosBefore = form.BottomActionBarForTest.Location;
            Size bottomSizeBefore = form.BottomActionBarForTest.Size;

            if (!panel.InputBarForTest.Visible
                || !panel.InputBarForTest.IsInputEnabled
                || panel.InputBarForTest.MaxInputLengthForTest != 300
                || panel.InputBarForTest.SubmitButtonForTest.Width < 124
                || panel.InputBarForTest.SubmitButtonForTest.Height < 56
                || panel.InputBarForTest.InputBoxRectForTest.Height < 60
                || panel.InputBarForTest.ClearHitRectForTest.Width < 40
                || panel.InputBarForTest.ClearHitRectForTest.Height < 40)
            {
                Console.WriteLine("XVFB_AI_FAIL: v2.1 input bar geometry or visibility invalid on " + skinPrefix);
                return 90;
            }

            // 1. 不足 2 字符校验提示 + 继续打字自动收起提示
            panel.SubmitFreeAskFromUi("问");
            PumpEvents(3);
            if (!panel.IsInputValidationVisibleForTest
                || panel.InputValidationTextForTest != AiPanelLogic.FreeAskTooShortHint
                || panel.Logic.State != AiPanelState.Actions)
            {
                Console.WriteLine("XVFB_AI_FAIL: v2.1 short input validation failed on " + skinPrefix);
                return 91;
            }
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_v21_validation.png");

            panel.InputBarForTest.DraftText = "再多写点";
            PumpEvents(2);
            if (panel.IsInputValidationVisibleForTest)
            {
                Console.WriteLine("XVFB_AI_FAIL: v2.1 validation notice did not clear on typing on " + skinPrefix);
                return 91;
            }

            // 2. Loading 态输入条可见但禁用（防连点）
            panel.SetAnswerProviderForTest(new DelayedOutcomeProvider(250));
            panel.SubmitFreeAskFromUi("为什么振幅 2 不改变周期？");
            if (!panel.InputBarForTest.Visible || panel.InputBarForTest.IsInputEnabled)
            {
                Console.WriteLine("XVFB_AI_FAIL: v2.1 input bar should be visible & disabled during Loading on " + skinPrefix);
                return 92;
            }

            if (!WaitForResultReady(panel)
                || panel.Logic.SelectedAction != AiActionKind.FreeAsk
                || panel.Logic.TurnIndex != 1
                || !panel.InputBarForTest.IsInputEnabled
                || panel.ResultViewForTest.BodyContentHeightForTest <= 0)
            {
                Console.WriteLine("XVFB_AI_FAIL: v2.1 freeask result failed on " + skinPrefix);
                return 92;
            }
            PumpEvents(4);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_v21_freeask.png");
            panel.ResultViewForTest.ScrollBodyToBottomForTest();
            PumpEvents(3);
            SaveFormScreenshot(form, screenshotDir, skinPrefix + "_v21_freeask_bottom.png");
            panel.SetAnswerProviderForTest(new FakeAiAnswerProvider());

            // 3. 焦点、Enter/Esc 按键、外部点击失焦不收面板、挂起恢复与不挤动底部栏验证
            using (var standaloneBar = new AiInputBarControl())
            {
                standaloneBar.Width = 840;
                standaloneBar.UpdateMetrics();
                int enterSubmits = 0;
                string enterText = null;
                standaloneBar.SubmitRequested += (_, t) =>
                {
                    enterSubmits++;
                    enterText = t;
                };
                standaloneBar.DraftText = "正弦周期怎么看";
                if (!standaloneBar.HandleInputKeyForTest(Keys.Enter)
                    || enterSubmits != 1
                    || enterText != "正弦周期怎么看")
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1 standalone input bar Enter handling failed on " + skinPrefix);
                    return 93;
                }

                standaloneBar.SetEnabled(false);
                standaloneBar.HandleInputKeyForTest(Keys.Enter);
                if (enterSubmits != 1)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1 disabled input bar should not submit on Enter on " + skinPrefix);
                    return 93;
                }

                standaloneBar.SetEnabled(true);
                string savedScale = FontManager.CurrentUiScaleName;
                try
                {
                    FontManager.SetUiScale(AppConfig.FontScaleLarge);
                    standaloneBar.RebuildFonts();
                    if (standaloneBar.SubmitButtonForTest.Width < 155 || standaloneBar.InputBoxRectForTest.Height < 75)
                    {
                        Console.WriteLine("XVFB_AI_FAIL: v2.1 large font scale bounds invalid on " + skinPrefix);
                        return 93;
                    }
                }
                finally
                {
                    FontManager.SetUiScale(savedScale);
                }
            }

            panel.InputBarForTest.FocusInputForTest();
            PumpEvents(2);
            panel.InputBarForTest.DraftText = "未提交草稿";
            if (!panel.InputBarForTest.HandleInputKeyForTest(Keys.Escape)
                || panel.InputBarForTest.DraftText != string.Empty
                || !panel.IsOpen)
            {
                Console.WriteLine("XVFB_AI_FAIL: v2.1 esc clear draft failed on " + skinPrefix);
                return 93;
            }

            panel.InputBarForTest.DraftText = "挂起后恢复的草稿";
            MainForm.AiOutsideClickOutcome insideOutcome = MainForm.ResolveOutsideMouseDownAction(
                panel.InputBarForTest,
                panel,
                form,
                panel.InputHasFocus);
            if (insideOutcome != MainForm.AiOutsideClickOutcome.Ignore)
            {
                Console.WriteLine("XVFB_AI_FAIL: v2.1 inside click should be ignored on " + skinPrefix);
                return 94;
            }

            if (panel.InputHasFocus)
            {
                MainForm.AiOutsideClickOutcome firstClick = MainForm.ResolveOutsideMouseDownAction(
                    form.VirtualListForTest,
                    panel,
                    form,
                    panel.InputHasFocus);
                if (firstClick != MainForm.AiOutsideClickOutcome.DefocusInput)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1 first outside click should defocus only on " + skinPrefix);
                    return 94;
                }

                panel.DefocusInput();
                PumpEvents(2);
                if (panel.InputHasFocus || !panel.IsOpen)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1 defocus failed or collapsed panel on " + skinPrefix);
                    return 95;
                }
            }

            MainForm.AiOutsideClickOutcome secondClick = MainForm.ResolveOutsideMouseDownAction(
                form.VirtualListForTest,
                panel,
                form,
                panel.InputHasFocus);
            if (secondClick != MainForm.AiOutsideClickOutcome.DismissPanel)
            {
                Console.WriteLine("XVFB_AI_FAIL: v2.1 outside click without focus should dismiss on " + skinPrefix);
                return 95;
            }

            panel.Collapse();
            PumpEvents(2);
            panel.OpenForSlide(pptxItem);
            PumpEvents(4);
            if (panel.Logic.State != AiPanelState.Result
                || panel.Logic.SelectedAction != AiActionKind.FreeAsk
                || panel.InputBarForTest.DraftText != "挂起后恢复的草稿")
            {
                Console.WriteLine("XVFB_AI_FAIL: v2.1 session suspend/resume failed on " + skinPrefix);
                return 96;
            }

            if (form.BottomActionBarForTest.Location != bottomPosBefore
                || form.BottomActionBarForTest.Size != bottomSizeBefore)
            {
                Console.WriteLine("XVFB_AI_FAIL: v2.1 AI panel pushed MainForm bottom bar on " + skinPrefix);
                return 97;
            }

            panel.BackToActionsFromUi();
            PumpEvents(3);
            return 0;
        }

        private sealed class ClientBSmokeProvider : IAiAnswerProvider
        {
            public readonly List<AiAnswerRequest> Requests = new List<AiAnswerRequest>();
            public bool EmitSuggestionsForFreeAsk = true;

            public AiAnswerProviderResult Ask(AiAnswerRequest request)
            {
                Requests.Add(request);
                if (request.Action == AiActionKind.Hint && string.IsNullOrEmpty(request.Variant))
                {
                    return AiAnswerProviderResult.Ok(
                        "{\"type\":\"hint\",\"step1\":\"第一步：先把例题变形为标准正弦型 y=Asin(ωx+φ)。\",\"step2\":\"第二步：识别出系数 ω=2，套用周期公式 T=2π/|ω|。\",\"conclusion\":\"最终结论：周期 T=π，与振幅 A=2 无关。\"}");
                }

                if (request.Action == AiActionKind.FreeAsk)
                {
                    if (EmitSuggestionsForFreeAsk)
                    {
                        return AiAnswerProviderResult.Ok(
                            "{\"type\":\"freeask\",\"paragraphs\":[\"第" + request.TurnIndex + "轮解答：正弦型函数 y=A·sin(ωx+φ) 中，A 只决定振幅大小，不改变横向重复周期 T=2π/|ω|。\",\"把括号里的 ω 提出来，就能直接读出图像横向伸缩比例。\"],\"takeaway\":\"改周期看 ω，改高低看 A。\",\"suggestedFollowUps\":[\"如果 ω 是负数怎么算？\",\"φ 相位平移会影响周期吗？\",\"图像五个关键点怎么取？\"]}");
                    }

                    return AiAnswerProviderResult.Ok(
                        "{\"type\":\"freeask\",\"paragraphs\":[\"第" + request.TurnIndex + "轮解答：无猜测追问返回时，底部自动回退为老三罐头。\"],\"takeaway\":\"已展开层可引用，未展开层不泄题。\"}");
                }

                return AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(request.Action, request.Variant));
            }
        }

        private static int VerifyV21ClientBInSmoke(MainForm form, SlideItem pptxItem, string screenshotDir, string skinPrefix)
        {
            AiAnswerPanel panel = form.AiAnswerPanelForTest;
            var smokeProvider = new ClientBSmokeProvider();
            panel.SetAnswerProviderForTest(smokeProvider);
            Point bottomPosBefore = form.BottomActionBarForTest.Location;
            Size bottomSizeBefore = form.BottomActionBarForTest.Size;

            try
            {
                // 1. 第 1 轮：点 Hint 四动作按钮（无问条，且响应无 suggestedFollowUps -> 回退老三罐头）
                panel.SelectActionFromUi(AiActionKind.Hint);
                if (!WaitForResultReady(panel)
                    || panel.Logic.CompletedTurnCount != 1
                    || panel.ResultViewForTest.GetAskStripTopYForTest(1) != -1
                    || panel.ResultViewForTest.GetCardTopYForTest(1) < 0)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 1 hint stream setup failed on " + skinPrefix);
                    return 100;
                }

                if (panel.FollowUpBarForTest.ModeForTest != AiFollowUpRowMode.PresetFallback
                    || panel.FollowUpBarForTest.PrefixLabelTextForTest != AiFollowUpVariants.PrefixLabel
                    || panel.FollowUpBarForTest.PillButtonsForTest.Length != 3
                    || panel.FollowUpBarForTest.PillButtonsForTest[0].Height < 48)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 1 fallback follow-up bar invalid on " + skinPrefix);
                    return 101;
                }

                // 2. 第 2 轮：自由提问，触发问条 + 滚到第 2 轮问条顶部 + 猜你想问胶囊
                smokeProvider.EmitSuggestionsForFreeAsk = true;
                panel.SubmitFreeAskFromUi("为什么振幅 2 不改变正弦函数的周期，而 ω 的系数会改变周期呢？");
                if (!WaitForResultReady(panel) || panel.Logic.CompletedTurnCount != 2)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 2 freeask failed on " + skinPrefix);
                    return 102;
                }

                PumpEvents(3);
                int t1CardTop = panel.ResultViewForTest.GetCardTopYForTest(1);
                int t2AskTop = panel.ResultViewForTest.GetAskStripTopYForTest(2);
                int t2CardTop = panel.ResultViewForTest.GetCardTopYForTest(2);
                if (t2AskTop <= t1CardTop
                    || t2CardTop <= t2AskTop
                    || panel.ResultViewForTest.BodyScrollOffsetForTest <= 0
                    || panel.ResultViewForTest.BodyScrollOffsetForTest > t2AskTop)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 2 ask strip ordering or scroll failed on " + skinPrefix);
                    return 102;
                }

                if (panel.FollowUpBarForTest.ModeForTest != AiFollowUpRowMode.Suggested
                    || panel.FollowUpBarForTest.PrefixLabelTextForTest != AiFollowUpVariants.SuggestedPrefixLabel
                    || panel.FollowUpBarForTest.PillButtonsForTest.Length != 3
                    || panel.FollowUpBarForTest.PillButtonsForTest[0].Height < 48)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 2 suggested follow-up bar invalid on " + skinPrefix);
                    return 103;
                }

                for (int i = 0; i < panel.FollowUpBarForTest.PillButtonsForTest.Length; i++)
                {
                    CapsuleButton pill = panel.FollowUpBarForTest.PillButtonsForTest[i];
                    if (pill.Right > panel.FollowUpBarForTest.Width)
                    {
                        Console.WriteLine("XVFB_AI_FAIL: v2.1b suggested pill overflows FollowUpBar width on " + skinPrefix);
                        return 103;
                    }
                }

                if (smokeProvider.Requests.Count < 2
                    || smokeProvider.Requests[1].TurnIndex != 2
                    || smokeProvider.Requests[1].FollowUpSource != "typed"
                    || smokeProvider.Requests[1].History == null
                    || smokeProvider.Requests[1].History.Count != 1)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 2 request history/source invalid on " + skinPrefix);
                    return 103;
                }

                SaveFormScreenshot(form, screenshotDir, skinPrefix + "_v21b_stream.png");
                panel.ResultViewForTest.ScrollBodyToOffsetForTest(t2CardTop - 16);
                PumpEvents(3);
                SaveFormScreenshot(form, screenshotDir, skinPrefix + "_v21b_card.png");

                // 3. 展开第 1 轮 Hint 第 2 层（保留第 3 层折叠）后点击「猜你想问」第 1 个胶囊 -> 第 3 轮
                panel.ToggleHintStep2FromUi(1);
                PumpEvents(2);
                form.Invalidate(true);
                form.Update();
                PumpEvents(2);
                if (panel.ResultViewForTest.BodyPaintMeasureCallCountForTest != 0)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b live OnPaint triggered text measurement on " + skinPrefix);
                    return 104;
                }

                smokeProvider.EmitSuggestionsForFreeAsk = false;
                panel.FollowUpBarForTest.PillButtonsForTest[0].PerformClick();
                if (!WaitForResultReady(panel) || panel.Logic.CompletedTurnCount != 3)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 3 suggested pill click failed on " + skinPrefix);
                    return 104;
                }

                AiAnswerRequest req3 = smokeProvider.Requests[smokeProvider.Requests.Count - 1];
                if (req3.TurnIndex != 3
                    || req3.FollowUpSource != "suggested"
                    || req3.History == null
                    || req3.History.Count != 2
                    || !req3.History[0].A.Contains("第二步")
                    || req3.History[0].A.Contains("最终结论")
                    || !panel.Logic.CompletedTurns[0].CardState.HintStep2Expanded)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 3 history anti-spoiler or turn state invalid on " + skinPrefix);
                    return 104;
                }

                // 4. 第 3 轮无猜测追问 -> 自动回退罐头；点「举个例子」追加第 4 轮（preset，不替换第 3 轮）
                if (panel.FollowUpBarForTest.ModeForTest != AiFollowUpRowMode.PresetFallback
                    || panel.FollowUpBarForTest.PillButtonsForTest.Length != 3)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 3 fallback to canned pills failed on " + skinPrefix);
                    return 105;
                }

                panel.FollowUpBarForTest.PillButtonsForTest[1].PerformClick();
                if (!WaitForResultReady(panel)
                    || panel.Logic.CompletedTurnCount != 4
                    || panel.Logic.CompletedTurns[3].FollowUpSource != "preset"
                    || panel.Logic.CompletedTurns[3].QuestionText != AiFollowUpVariants.ExampleLabel)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 4 preset follow-up did not append turn on " + skinPrefix);
                    return 105;
                }

                // 5. 继续第 5、6 轮直到触及 6 轮上限：输入条禁用、追问条隐藏、底部提示出现、第 7 轮拦截
                smokeProvider.EmitSuggestionsForFreeAsk = true;
                panel.SubmitFreeAskFromUi("第5轮再问一次例题变形");
                if (!WaitForResultReady(panel) || panel.Logic.CompletedTurnCount != 5)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 5 failed on " + skinPrefix);
                    return 106;
                }

                AiAnswerRequest req5 = smokeProvider.Requests[smokeProvider.Requests.Count - 1];
                if (req5.History == null || req5.History.Count != 3)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 5 history should cap at 3 turns on " + skinPrefix);
                    return 106;
                }

                panel.SubmitFreeAskFromUi("第6轮最后确认步骤");
                if (!WaitForResultReady(panel) || panel.Logic.CompletedTurnCount != 6)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 6 failed on " + skinPrefix);
                    return 106;
                }

                PumpEvents(3);
                if (!panel.Logic.IsTurnLimitReached
                    || panel.InputBarForTest.IsInputEnabled
                    || panel.FollowUpBarForTest.Visible
                    || !panel.IsInputValidationVisibleForTest
                    || panel.InputValidationTextForTest != AiPanelLogic.TurnLimitReachedMessage
                    || panel.ResultViewForTest.BodyPaintMeasureCallCountForTest != 0)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b 6-turn limit UI state invalid on " + skinPrefix);
                    return 107;
                }

                SaveFormScreenshot(form, screenshotDir, skinPrefix + "_v21b_limit6.png");

                panel.SubmitFreeAskFromUi("第7轮应被拦截");
                PumpEvents(2);
                if (panel.Logic.CompletedTurnCount != 6 || smokeProvider.Requests.Count != 6)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b round 7 should be blocked at 6-turn limit on " + skinPrefix);
                    return 107;
                }

                // 6. 收起再打开同一课件：仍保留原 6 轮与禁用态，不算新的一轮
                panel.Collapse();
                PumpEvents(2);
                panel.OpenForSlide(pptxItem);
                PumpEvents(4);
                if (panel.Logic.CompletedTurnCount != 6
                    || !panel.Logic.IsTurnLimitReached
                    || panel.InputBarForTest.IsInputEnabled
                    || panel.FollowUpBarForTest.Visible
                    || !panel.IsInputValidationVisibleForTest
                    || panel.InputValidationTextForTest != AiPanelLogic.TurnLimitReachedMessage)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b suspend/resume did not preserve 6-turn session on " + skinPrefix);
                    return 108;
                }

                // 7. 1.25x 大号字体模式：检验猜测胶囊条与多轮限次态下无溢出与重绘测算
                string savedScale = FontManager.CurrentUiScaleName;
                try
                {
                    FontManager.SetUiScale(AppConfig.FontScaleLarge);
                    panel.RebuildFonts();
                    PumpEvents(3);
                    form.Invalidate(true);
                    form.Update();
                    PumpEvents(2);
                    if (panel.ResultViewForTest.BodyPaintMeasureCallCountForTest != 0
                        || panel.InputBarForTest.IsInputEnabled
                        || !panel.IsInputValidationVisibleForTest)
                    {
                        Console.WriteLine("XVFB_AI_FAIL: v2.1b 1.25x font scale live panel state invalid on " + skinPrefix);
                        return 109;
                    }

                    using (var largeFollowBar = new AiFollowUpBarControl())
                    {
                        largeFollowBar.Width = 840;
                        largeFollowBar.RebuildFonts();
                        largeFollowBar.BindSpec(new AiFollowUpRowSpec(
                            AiFollowUpRowMode.Suggested,
                            AiFollowUpVariants.SuggestedPrefixLabel,
                            new[]
                            {
                                new AiFollowUpBarOption("如果ω变成负数周期怎么求才不容易错？", string.Empty, true),
                                new AiFollowUpBarOption("相位φ平移对零点和最值有什么影响？", string.Empty, true),
                                new AiFollowUpBarOption("五点作图法顺序怎么列最稳？", string.Empty, true)
                            }));
                        if (largeFollowBar.PillButtonsForTest.Length != 3
                            || largeFollowBar.PillButtonsForTest[0].Height < 48
                            || largeFollowBar.PillButtonsForTest[2].Right > largeFollowBar.Width)
                        {
                            Console.WriteLine("XVFB_AI_FAIL: v2.1b 1.25x follow-up pills layout overflow on " + skinPrefix);
                            return 109;
                        }
                    }
                }
                finally
                {
                    FontManager.SetUiScale(savedScale);
                    panel.RebuildFonts();
                    PumpEvents(2);
                }

                // 8. 返回功能菜单重置会话 & 校验底栏未偏移
                panel.BackToActionsFromUi();
                PumpEvents(3);
                if (panel.Logic.CompletedTurnCount != 0
                    || panel.Logic.IsTurnLimitReached
                    || !panel.InputBarForTest.IsInputEnabled
                    || form.BottomActionBarForTest.Location != bottomPosBefore
                    || form.BottomActionBarForTest.Size != bottomSizeBefore)
                {
                    Console.WriteLine("XVFB_AI_FAIL: v2.1b reset or bottom bar geometry failed on " + skinPrefix);
                    return 109;
                }

                return 0;
            }
            finally
            {
                panel.SetAnswerProviderForTest(new FakeAiAnswerProvider());
            }
        }

        private static bool WaitForResultPhaseDirect(AiAnswerPanel panel, AiResultPhase target)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline && panel.Logic.ResultPhase != target)
            {
                Application.DoEvents();
                Thread.Sleep(15);
            }

            return panel.Logic.State == AiPanelState.Result && panel.Logic.ResultPhase == target;
        }

        private sealed class DelayedOutcomeProvider : IAiAnswerProvider
        {
            private readonly int _delayMs;

            public DelayedOutcomeProvider(int delayMs)
            {
                _delayMs = delayMs;
            }

            public AiAnswerProviderResult Ask(AiAnswerRequest request)
            {
                Thread.Sleep(_delayMs);
                return AiAnswerProviderResult.Ok(FakeAiAnswerProvider.BuildResponseJson(request.Action, request.Variant));
            }
        }

        private static bool WaitForResultReady(AiAnswerPanel panel)
        {
            return WaitForResultPhase(panel, AiResultPhase.Ready);
        }

        private static bool WaitForResultPhase(AiAnswerPanel panel, AiResultPhase target)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline
                && (panel.Logic.ResultPhase == AiResultPhase.Loading || panel.Logic.ResultPhase == AiResultPhase.Slow))
            {
                Application.DoEvents();
                Thread.Sleep(20);
            }

            return panel.Logic.State == AiPanelState.Result && panel.Logic.ResultPhase == target;
        }

        private sealed class StaticOutcomeProvider : IAiAnswerProvider
        {
            private readonly AiAnswerOutcomeKind _kind;

            public StaticOutcomeProvider(AiAnswerOutcomeKind kind)
            {
                _kind = kind;
            }

            public AiAnswerProviderResult Ask(AiAnswerRequest request)
            {
                switch (_kind)
                {
                    case AiAnswerOutcomeKind.Offline:
                        return AiAnswerProviderResult.Offline();
                    case AiAnswerOutcomeKind.Quota:
                        return AiAnswerProviderResult.Quota();
                    default:
                        return AiAnswerProviderResult.Failed();
                }
            }
        }

        private static void PumpEvents(int rounds)
        {
            for (int i = 0; i < rounds; i++)
            {
                Application.DoEvents();
                Thread.Sleep(15);
            }
        }

        private static void SaveFormScreenshot(Form form, string dir, string fileName)
        {
            if (form == null || form.IsDisposed || string.IsNullOrWhiteSpace(dir))
            {
                return;
            }

            form.Invalidate(true);
            form.Update();
            PumpEvents(4);

            int w = Math.Max(1, form.ClientSize.Width);
            int h = Math.Max(1, form.ClientSize.Height);
            using (var bmp = new Bitmap(w, h))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    RenderControlTree(form, g, Point.Empty);
                }

                bmp.Save(Path.Combine(dir, fileName), ImageFormat.Png);
            }
        }

        private static void RenderControlTree(Control control, Graphics target, Point origin)
        {
            if (control == null || control.IsDisposed || !control.Visible || control.Width <= 0 || control.Height <= 0)
            {
                return;
            }

            GraphicsState saved = target.Save();
            try
            {
                target.SetClip(new Rectangle(origin.X, origin.Y, control.Width, control.Height), CombineMode.Intersect);
                GraphicsState selfSaved = target.Save();
                try
                {
                    target.TranslateTransform(origin.X, origin.Y);

                    using (var bgBrush = new SolidBrush(control.BackColor))
                    {
                        target.FillRectangle(bgBrush, 0, 0, control.Width, control.Height);
                    }

                    MethodInfo onPaint = typeof(Control).GetMethod(
                        "OnPaint",
                        BindingFlags.Instance | BindingFlags.NonPublic,
                        null,
                        new[] { typeof(PaintEventArgs) },
                        null);
                    if (onPaint != null)
                    {
                        using (var pe = new PaintEventArgs(target, new Rectangle(0, 0, control.Width, control.Height)))
                        {
                            onPaint.Invoke(control, new object[] { pe });
                        }
                    }
                }
                catch
                {
                }
                finally
                {
                    target.Restore(selfSaved);
                }

                // WinForms 子控件 Z-order：索引越大越靠后（底层），索引 0 最顶层
                for (int i = control.Controls.Count - 1; i >= 0; i--)
                {
                    Control child = control.Controls[i];
                    if (child != null && child.Visible)
                    {
                        RenderControlTree(
                            child,
                            target,
                            new Point(origin.X + child.Left, origin.Y + child.Top));
                    }
                }
            }
            finally
            {
                target.Restore(saved);
            }
        }

        private static void WriteSamplePptx(string outputPath, int slideCount)
        {
            var entries = new List<KeyValuePair<string, byte[]>>();
            var presSb = new StringBuilder();
            presSb.Append("<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><p:sldIdLst>");
            var relsSb = new StringBuilder();
            relsSb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");

            for (int i = 1; i <= slideCount; i++)
            {
                string rId = "rId" + i.ToString(CultureInfo.InvariantCulture);
                presSb.AppendFormat(CultureInfo.InvariantCulture, "<p:sldId id=\"{0}\" r:id=\"{1}\"/>", 255 + i, rId);
                relsSb.AppendFormat(CultureInfo.InvariantCulture, "<Relationship Id=\"{0}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide{1}.xml\"/>", rId, i);

                string slideText = i == slideCount
                    ? ""
                    : (i == 14
                        ? "例题：求 y=2sin(2x+π/3) 的周期"
                        : string.Format(CultureInfo.InvariantCulture, "第 {0} 页：三角函数图像变换与性质", i));
                string slideXml = i == slideCount
                    ? "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><p:cSld><p:spTree/></p:cSld></p:sld>"
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><p:cSld><p:spTree><p:sp><p:txBody><a:p><a:r><a:t>{0}</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld></p:sld>",
                        slideText);

                entries.Add(new KeyValuePair<string, byte[]>(
                    string.Format(CultureInfo.InvariantCulture, "ppt/slides/slide{0}.xml", i),
                    Encoding.UTF8.GetBytes(slideXml)));
            }

            presSb.Append("</p:sldIdLst></p:presentation>");
            relsSb.Append("</Relationships>");
            entries.Add(new KeyValuePair<string, byte[]>("ppt/presentation.xml", Encoding.UTF8.GetBytes(presSb.ToString())));
            entries.Add(new KeyValuePair<string, byte[]>("ppt/_rels/presentation.xml.rels", Encoding.UTF8.GetBytes(relsSb.ToString())));

            WriteStoredZip(outputPath, entries);
        }

        private static void WriteStoredZip(string path, IList<KeyValuePair<string, byte[]>> entries)
        {
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var bw = new BinaryWriter(fs))
            {
                var centralRecords = new List<byte[]>();
                for (int i = 0; i < entries.Count; i++)
                {
                    byte[] nameBytes = Encoding.UTF8.GetBytes(entries[i].Key);
                    byte[] data = entries[i].Value ?? new byte[0];
                    uint crc = ComputeCrc32(data);
                    uint localOffset = (uint)fs.Position;

                    bw.Write((uint)0x04034B50);
                    bw.Write((ushort)20);
                    bw.Write((ushort)0x0800);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write(crc);
                    bw.Write((uint)data.Length);
                    bw.Write((uint)data.Length);
                    bw.Write((ushort)nameBytes.Length);
                    bw.Write((ushort)0);
                    bw.Write(nameBytes);
                    bw.Write(data);

                    using (var cdMs = new MemoryStream())
                    using (var cdBw = new BinaryWriter(cdMs))
                    {
                        cdBw.Write((uint)0x02014B50);
                        cdBw.Write((ushort)20);
                        cdBw.Write((ushort)20);
                        cdBw.Write((ushort)0x0800);
                        cdBw.Write((ushort)0);
                        cdBw.Write((ushort)0);
                        cdBw.Write((ushort)0);
                        cdBw.Write(crc);
                        cdBw.Write((uint)data.Length);
                        cdBw.Write((uint)data.Length);
                        cdBw.Write((ushort)nameBytes.Length);
                        cdBw.Write((ushort)0);
                        cdBw.Write((ushort)0);
                        cdBw.Write((ushort)0);
                        cdBw.Write((ushort)0);
                        cdBw.Write((uint)0);
                        cdBw.Write(localOffset);
                        cdBw.Write(nameBytes);
                        centralRecords.Add(cdMs.ToArray());
                    }
                }

                uint cdOffset = (uint)fs.Position;
                int cdSize = 0;
                for (int i = 0; i < centralRecords.Count; i++)
                {
                    bw.Write(centralRecords[i]);
                    cdSize += centralRecords[i].Length;
                }

                bw.Write((uint)0x06054B50);
                bw.Write((ushort)0);
                bw.Write((ushort)0);
                bw.Write((ushort)centralRecords.Count);
                bw.Write((ushort)centralRecords.Count);
                bw.Write((uint)cdSize);
                bw.Write(cdOffset);
                bw.Write((ushort)0);
            }
        }

        private static uint ComputeCrc32(byte[] data)
        {
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < data.Length; i++)
            {
                crc ^= data[i];
                for (int b = 0; b < 8; b++)
                {
                    crc = (crc & 1u) != 0 ? (crc >> 1) ^ 0xEDB88320u : (crc >> 1);
                }
            }

            return crc ^ 0xFFFFFFFFu;
        }
    }
}
