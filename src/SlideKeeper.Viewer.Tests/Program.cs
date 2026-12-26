// SlideKeeper.Viewer 阶段3控制台单元测试入口，覆盖扫描、过滤、去前缀、相对时间、启动决策与改科路径计算
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using SlideKeeper.App;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer.Tests
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch
            {
                // 忽略重定向输出不支持设置编码
            }

            if (args != null && args.Length == 1 && string.Equals(args[0], "--xvfb-smoke", StringComparison.Ordinal))
            {
                return RunXvfbSmoke();
            }

            if (args != null && args.Length >= 1 && string.Equals(args[0], "--xvfb-ai-smoke", StringComparison.Ordinal))
            {
                string shotDir = args.Length >= 2 ? args[1] : null;
                return AiPanelTests.RunXvfbAiSmoke(shotDir);
            }

            Console.WriteLine("=== SlideKeeper.Viewer 阶段3单元测试开始 ===");

            RunGroup("1. LibraryScanner 两层扫描、白名单、答案判定与倒序排序", Test01_LibraryScanner);
            RunGroup("2. SlideQueryHelper.Filter 时间边界、答案、学科与组合过滤", Test02_FilterPureFunction);
            RunGroup("3. SlideDisplayHelper.FormatDisplayName 日期去前缀", Test03_DisplayNamePrefixStripping);
            RunGroup("4. SlideDisplayHelper.FormatRelativeTime 相对时间格式", Test04_RelativeTimeFormatting);
            RunGroup("5. SlideLauncher.DecideLaunch 放映与 ShellOpen 决策", Test05_DecideLaunch);
            RunGroup("6. ReclassifyHelper 改科目标路径计算与磁盘移动去重", Test06_ReclassifyPathAndMove);
            RunGroup("7. 学科显示色映射与标题栏/文件大小格式化", Test07_DisplayPaletteAndFormatting);
            RunGroup("8. FontManager 字体族名映射、嵌入资源与回退判定", Test08_FontFamilyMappingAndFallback);
            RunGroup("9. 阶段5 搜索过滤（关键字匹配、叠加筛选、清空恢复）", Test09_SearchFiltering);
            RunGroup("10. 阶段5 --autostart 参数判定与快捷方式/自启存在性逻辑", Test10_AutoStartArgsAndShortcutLogic);
            RunGroup("11. 阶段6 Opus 界面文案/时钟/徽章格式化与 app.ico 最大档提取", Test11_Stage6OpusUiAndIconExtraction);
            RunGroup("12. 阶段9A net46 WndProc WM_DPICHANGED 拦截与 DpiHelper 回退路径", Test12_Stage9aDpiWndProcAndFallback);
            RunGroup("13. 阶段9B Viewer 加载升级 v3 规则与英语「派生词」识别", Test13_Stage9bViewerConfigUpgradeAndDerivedWord);
            RunGroup("14. 阶段9C 软件探测、按格式路由与失败提示、字号开关及胶囊自动换行", Test14_Stage9cLauncherFontScaleAndFlowWrap);
            RunGroup("15. v1.5.2 侧边栏布局重排、药丸搜索框与「今日新增」纯函数全套测试", Test15_V152SidebarLayoutAndTodayNew);
            RunGroup("16. v1.5.3 暖纸课堂换皮：配色常量、圆角矩形、黑底白字与 serif 字栈选择", Test16_V153WarmPaperSkin);
            RunGroup("17. v1.6 Part A 速度项：Viewer 索引优先/损坏重建/增量核对、列表虚拟化计算与取消300行上限", Test17_V16PartAIndexCacheAndVirtualList);
            RunGroup("18. v1.6 Part B 易用项：自动刷新防抖/防循环、今日新增改用 archivedAt 及批量改科/批量放映/多选布局", Test18_V16PartBAutoRefreshTodayArchivedAtAndBatch);
            RunGroup("19. v1.6 Part C 全盘首扫确认横幅/对话框及设置弹窗撤销最近归档", Test19_V16PartCPreviewDialogBannerAndUndo);
            RunGroup("20. v1.6 Part D 可切换双皮肤（Teal 蓝绿默认 vs WarmPaper 暖纸课堂）与视图状态保持", Test20_V16PartDSwitchableDualThemes);
            RunGroup("21. v1.6 追加二 使用说明按钮（双皮肤/布局/路径拼装/缺文件分支）与快捷方式改名校验", Test21_V16Addendum2ManualButtonAndRenamedShortcut);
            RunGroup("22. v1.6.1 全盘扫描「确认搬运」后台异步执行器、重入拦截与异常恢复", Test22_V161AsyncDriveSweepConfirmRunner);
            RunGroup("23. V2 单3 AI 解答面板骨架：状态机/三路径角标禁用/布局字号/双皮肤色板/后台提取", AiPanelTests.RunAll);
            RunGroup("24. V2 单4 AI 四种结果卡、解析层、追问标签条与五状态视图", AiResultTests.RunAll);
            RunGroup("25. V2 单5b AI 真接口提供者、图片降级、缓存装饰者与历史回看接线", AiClientStage5bTests.RunAll);
            RunGroup("26. V2.1 单A FreeAsk 契约扩展、输入条控件、解析容错与会话挂起恢复", AiV21ClientATests.RunAll);
            RunGroup("27. V2.1 单B 多轮卡片流、问条、猜你想问、历史组装与低配缓存裁剪", AiV21ClientBTests.RunAll);
            RunGroup("28. v2.1.1 修复2：改科指纹感知判重（中间不同落 _2、真同内容仍合并）", Test28_V211Fix2ReclassifyFingerprintDedupe);
            RunGroup("29. v2.1.1 修复8：AI 整份范围拼全文（页码标记/首行回退/9000 上限）", AiWholeTextFix8Tests.RunAll);
            RunGroup("30. v2.1.1 修复6 回归：未满轮挂起恢复保留会话（防误触不被满轮新开误伤）", AiFix6SessionTests.RunAll);
            RunGroup("31. v2.1.1 修复9：放映回退默认打开的提示判定与批量汇总注明", LaunchFallbackFix9Tests.RunAll);
            RunGroup("32. v1.6.4 自定义 AI：预设/设置存取/直连提供者/测试连接/缓存来源隔离/工厂装配", AiByokV164Tests.RunAll);
            RunGroup("33. 缩略图选页墙 阶段1-3：缓存/COM导出/协调器与选页界面三件套布局/LRU/双皮肤可达性", AiThumbnailPickerTests.RunAll);
            RunGroup("34. v2.1.6 单2：确认只搬当批（预览后新增不动）与设置投递目录 UI/配置契约", Test34_V216Task2DriveSweepBatchConfirmAndAutoArchiveSettings);
            RunGroup("35. v2.1.6 单3：改科合并判重走回收区、连环撤销与设置撤销提示/过期反馈", DedupeRecycleViewerTests.RunAll);
            RunGroup("36. v2.1.6 单4：AI Key DPAPI 存放、旧明文迁移清备份、加密失败不落明文", AiCustomSettingsDpapiTests.RunAll);

            Console.WriteLine();
            Console.WriteLine(string.Format(
                CultureInfo.InvariantCulture,
                "=== 测试汇总: PASS={0}, FAIL={1} ===",
                TestAssert.PassedCount,
                TestAssert.FailedCount));

            return TestAssert.FailedCount == 0 ? 0 : 1;
        }

        private static void RunGroup(string title, Action testAction)
        {
            Console.WriteLine();
            Console.WriteLine("--- " + title + " ---");
            try
            {
                testAction();
            }
            catch (Exception ex)
            {
                TestAssert.Fail(title, "未预期异常: " + ex.Message);
            }
        }

        private static void Test01_LibraryScanner()
        {
            string tempDir = CreateTempSubDir("viewer_test01");
            try
            {
                string libRoot = Path.Combine(tempDir, "Library");
                Directory.CreateDirectory(libRoot);

                var loaded = ConfigManager.LoadOrCreateDefaults(Path.Combine(libRoot, "_Config"));

                // _Config 下即使有 pptx 也不应扫描
                WriteDummyFile(Path.Combine(libRoot, "_Config", "backup.pptx"), 128, 0x01);

                string mathNov = Path.Combine(libRoot, "数学", "2026-11");
                string mathOct = Path.Combine(libRoot, "数学", "2026-10");
                string unclassifiedNov = Path.Combine(libRoot, ClassifierEngine.UnclassifiedSubject, "2026-11");
                string deepDir = Path.Combine(mathNov, "nested");
                string nonMonthDir = Path.Combine(libRoot, "数学", "archive");
                Directory.CreateDirectory(deepDir);
                Directory.CreateDirectory(nonMonthDir);
                Directory.CreateDirectory(mathOct);
                Directory.CreateDirectory(unclassifiedNov);

                string mathSlide = Path.Combine(mathNov, "1128_函数专题.pptx");
                string mathAnswer = Path.Combine(mathOct, "1015_月考参考答案.pdf");
                string unclassifiedSlide = Path.Combine(unclassifiedNov, "未命名解析.docx");
                string tempIgnored = Path.Combine(mathNov, "~$1128_函数专题.pptx");
                string stalePartIgnored = Path.Combine(mathNov, "1128_函数专题.pptx.0123456789abcdef0123456789abcdef.part");
                string nonWhitelist = Path.Combine(mathNov, "说明.txt");
                string deepFile = Path.Combine(deepDir, "深层文件.pptx");
                string nonMonthFile = Path.Combine(nonMonthDir, "非月份子目录.pptx");

                WriteDummyFile(mathSlide, 1024, 0x11);
                WriteDummyFile(mathAnswer, 2048, 0x22);
                WriteDummyFile(unclassifiedSlide, 512, 0x33);
                WriteDummyFile(tempIgnored, 256, 0x44);
                WriteDummyFile(stalePartIgnored, 256, 0x45);
                WriteDummyFile(nonWhitelist, 128, 0x55);
                WriteDummyFile(deepFile, 256, 0x66);
                WriteDummyFile(nonMonthFile, 256, 0x77);

                var tNewest = new DateTime(2026, 11, 28, 19, 30, 0);
                var tMiddle = new DateTime(2026, 11, 20, 10, 0, 0);
                var tOldest = new DateTime(2026, 10, 15, 8, 15, 0);

                File.SetLastWriteTime(mathSlide, tNewest);
                File.SetLastWriteTime(unclassifiedSlide, tMiddle);
                File.SetLastWriteTime(mathAnswer, tOldest);

                List<SlideItem> items = LibraryScanner.Scan(libRoot, loaded.Config, loaded.Rules);

                TestAssert.Equal(3, items.Count, "仅扫出学科\\yyyy-MM 两层内的 3 个白名单文件");
                TestAssert.Equal("1128_函数专题.pptx", items[0].FileName, "按 FileTime 倒序第1条为最新课件");
                TestAssert.Equal("数学", items[0].Subject, "第1条学科判定为数学");
                TestAssert.Equal(1024L, items[0].SizeBytes, "第1条文件大小正确");
                TestAssert.False(items[0].IsAnswer, "普通课件 IsAnswer=false");

                TestAssert.Equal("未命名解析.docx", items[1].FileName, "按 FileTime 倒序第2条为未归类解析");
                TestAssert.Equal(ClassifierEngine.UnclassifiedSubject, items[1].Subject, "未归类目录归属正确");
                TestAssert.True(items[1].IsAnswer, "含答案关键词「解析」判定 IsAnswer=true");

                TestAssert.Equal("1015_月考参考答案.pdf", items[2].FileName, "按 FileTime 倒序第3条为上月答案 PDF");
                TestAssert.True(items[2].IsAnswer, "含「参考答案」判定 IsAnswer=true");

                // 不存在目录应静默返回空列表
                List<SlideItem> missing = LibraryScanner.Scan(Path.Combine(tempDir, "NotExists"), loaded.Config, loaded.Rules);
                TestAssert.Equal(0, missing.Count, "缺失 LibraryRoot 静默返回空列表");
                TestAssert.Equal(@"D:\班级课件库", ViewerConfigLoader.DetermineInitialLibraryRoot(), "Viewer 默认 LibraryRoot 为 D:\\班级课件库");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test02_FilterPureFunction()
        {
            var now = new DateTime(2026, 11, 28, 21, 0, 0);

            var items = new List<SlideItem>
            {
                new SlideItem
                {
                    FileName = "math_exact_72h.pptx",
                    Subject = "数学",
                    FileTime = now.AddHours(-72),
                    IsAnswer = true
                },
                new SlideItem
                {
                    FileName = "math_just_over_72h.pptx",
                    Subject = "数学",
                    FileTime = now.AddHours(-72).AddSeconds(-1),
                    IsAnswer = false
                },
                new SlideItem
                {
                    FileName = "physics_today.pptx",
                    Subject = "物理",
                    FileTime = now.AddHours(-3),
                    IsAnswer = true
                },
                new SlideItem
                {
                    FileName = "math_month_start.pptx",
                    Subject = "数学",
                    FileTime = new DateTime(2026, 11, 1, 0, 0, 0),
                    IsAnswer = false
                },
                new SlideItem
                {
                    FileName = "math_last_month.pptx",
                    Subject = "数学",
                    FileTime = new DateTime(2026, 10, 31, 23, 59, 59),
                    IsAnswer = true
                }
            };

            // 1. 近3天（72小时）边界
            List<SlideItem> last3Days = SlideQueryHelper.Filter(items, "全部", TimeRangeFilter.Last3Days, false, now);
            TestAssert.Equal(2, last3Days.Count, "近3天边界：恰好72小时入围，72小时+1秒排除");
            TestAssert.Equal("math_exact_72h.pptx", last3Days[0].FileName, "近3天边界包含恰好72小时前课件");

            // 2. 仅看答案
            List<SlideItem> answerOnly = SlideQueryHelper.Filter(items, "全部", TimeRangeFilter.All, true, now);
            TestAssert.Equal(3, answerOnly.Count, "仅看答案过滤出全部 3 份答案课件");

            // 3. 学科过滤
            List<SlideItem> mathOnly = SlideQueryHelper.Filter(items, "数学", TimeRangeFilter.All, false, now);
            TestAssert.Equal(4, mathOnly.Count, "学科过滤「数学」命中 4 份");

            // 4. 组合过滤：数学 × 近3天 × 仅看答案
            List<SlideItem> combined = SlideQueryHelper.Filter(items, "数学", TimeRangeFilter.Last3Days, true, now);
            TestAssert.Equal(1, combined.Count, "组合过滤(数学 × 近3天 × 仅看答案)命中 1 份");
            TestAssert.Equal("math_exact_72h.pptx", combined[0].FileName, "组合过滤命中正确文件");

            // 5. 本月自然月边界与近7天过滤
            List<SlideItem> thisMonth = SlideQueryHelper.Filter(items, "数学", TimeRangeFilter.ThisMonth, false, now);
            TestAssert.Equal(3, thisMonth.Count, "本月自然月过滤包含11月1日、排除10月31日");

            List<SlideItem> last7Days = SlideQueryHelper.Filter(items, "全部", TimeRangeFilter.Last7Days, false, now);
            TestAssert.Equal(3, last7Days.Count, "近7天过滤包含近7天内全部3份课件");
        }

        private static void Test03_DisplayNamePrefixStripping()
        {
            TestAssert.Equal("函数.pptx", SlideDisplayHelper.FormatDisplayName("1128_函数.pptx"), "去掉 MMdd_ 前缀");
            TestAssert.Equal("函数.pptx", SlideDisplayHelper.FormatDisplayName("20261128函数.pptx"), "去掉 yyyyMMdd 无分隔前缀");
            TestAssert.Equal("函数.pptx", SlideDisplayHelper.FormatDisplayName("20261128_函数.pptx"), "去掉 yyyyMMdd_ 前缀");
            TestAssert.Equal("函数.pptx", SlideDisplayHelper.FormatDisplayName("函数.pptx"), "无前缀文件名保持不变");
            TestAssert.Equal("2025_期末复习.pptx", SlideDisplayHelper.FormatDisplayName("2025_期末复习.pptx"), "年份数字不误识别为 MMdd_");
            TestAssert.Equal("20261128.pptx", SlideDisplayHelper.FormatDisplayName("20261128.pptx"), "纯日期主名不截成空名称");
        }

        private static void Test04_RelativeTimeFormatting()
        {
            var now = new DateTime(2026, 11, 28, 21, 15, 0);

            TestAssert.Equal(
                "今天 08:05",
                SlideDisplayHelper.FormatRelativeTime(new DateTime(2026, 11, 28, 8, 5, 0), now),
                "今天时间格式化为「今天 HH:mm」");

            TestAssert.Equal(
                "昨天 23:55",
                SlideDisplayHelper.FormatRelativeTime(new DateTime(2026, 11, 27, 23, 55, 0), now),
                "昨天时间格式化为「昨天 HH:mm」");

            TestAssert.Equal(
                "11-20 14:30",
                SlideDisplayHelper.FormatRelativeTime(new DateTime(2026, 11, 20, 14, 30, 0), now),
                "更早时间格式化为「MM-dd HH:mm」");
        }

        private static void Test05_DecideLaunch()
        {
            var allInstalled = new OfficeSuiteDetectionResult
            {
                WpsPresentationPath = @"D:\WPS\wpp.exe",
                PowerPointPath = @"C:\Office\POWERPNT.EXE",
                WpsWriterPath = @"D:\WPS\wps.exe",
                SeewoEasiNotePath = @"C:\Seewo\EasiNote.exe",
                HiteBoardPath = @"C:\HiteVision\HiteTouchPro.exe"
            };

            TestAssert.Equal(
                LaunchMethod.WpsSlideshow,
                SlideLauncher.DecideLaunch(@"D:\班级课件库\数学\2026-11\1128_函数.pptx", allInstalled),
                "新路由：WPS 与 PowerPoint 同在时 .pptx 优先走 WpsSlideshow");

            TestAssert.Equal(
                LaunchMethod.WpsSlideshow,
                SlideLauncher.DecideLaunch(@"D:\班级课件库\数学\2026-11\1128_函数.ppt", true, false, false, false, false),
                "无 PowerPoint 有 WPS 时 .ppt 走 WpsSlideshow");

            TestAssert.Equal(
                LaunchMethod.ShellOpen,
                SlideLauncher.DecideLaunch(@"D:\班级课件库\数学\2026-11\1128_函数.ppsx", false, false, false, false, false),
                "PowerPoint 与 WPS 均无时 .ppsx 降级 ShellOpen");

            TestAssert.Equal(
                LaunchMethod.ShellOpen,
                SlideLauncher.DecideLaunch(@"D:\班级课件库\数学\2026-11\1128_试卷.pdf", allInstalled),
                ".pdf 即使存在全部办公软件也直接走 ShellOpen");

            TestAssert.Equal(
                LaunchMethod.HiteBoard,
                SlideLauncher.DecideLaunch(@"D:\班级课件库\数学\2026-11\1128_白板.hhtx", allInstalled),
                "新路由：鸿合在场时 .hhtx 走 HiteBoard");

            TestAssert.Equal(
                LaunchMethod.SeewoEasiNote,
                SlideLauncher.DecideLaunch(@"D:\班级课件库\数学\2026-11\1128_课件.enbx", allInstalled),
                "新路由：希沃在场时 .enbx 走 SeewoEasiNote");

            TestAssert.Equal(
                LaunchMethod.WpsSlideshow,
                SlideLauncher.DecideLaunch(@"D:\班级课件库\数学\2026-11\1128_课件.dps", allInstalled),
                "新路由：WPS 演示在场时 .dps 走 WpsSlideshow");

            TestAssert.Equal(
                LaunchMethod.WpsWriter,
                SlideLauncher.DecideLaunch(@"D:\班级课件库\数学\2026-11\1128_课件.wps", allInstalled),
                "新路由：WPS 文字在场时 .wps 走 WpsWriter");

            string[] shellOpenExts = new[] { ".iwb", ".notebook", ".flipchart", ".flp" };
            for (int i = 0; i < shellOpenExts.Length; i++)
            {
                string ext = shellOpenExts[i];
                TestAssert.Equal(
                    LaunchMethod.ShellOpen,
                    SlideLauncher.DecideLaunch(@"D:\班级课件库\数学\2026-11\1128_课件" + ext, allInstalled),
                    ext + " 交由系统关联程序直接走 ShellOpen");
            }

            LaunchResult missingOpen = SlideLauncher.OpenSlideshow(Path.Combine(Path.GetTempPath(), "definitely_not_exists_" + Guid.NewGuid().ToString("N") + ".pptx"));
            TestAssert.False(missingOpen.Success, "缺失文件 OpenSlideshow 安全返回失败不崩溃");
            TestAssert.True(missingOpen.ErrorMessage.Contains("打开失败"), "缺失文件 OpenSlideshow 错误包含「打开失败」");

            LaunchResult missingEdit = SlideLauncher.OpenEdit(Path.Combine(Path.GetTempPath(), "definitely_not_exists_" + Guid.NewGuid().ToString("N") + ".pptx"));
            TestAssert.False(missingEdit.Success, "缺失文件 OpenEdit 安全返回失败不崩溃");
            TestAssert.True(missingEdit.ErrorMessage.Contains("打开失败"), "缺失文件 OpenEdit 错误包含「打开失败」");
        }

        private static void Test06_ReclassifyPathAndMove()
        {
            // 纯路径计算：保留原月份目录名
            string targetDir = ReclassifyHelper.ComputeTargetDirectory(
                @"D:\班级课件库",
                @"D:\班级课件库\" + ClassifierEngine.UnclassifiedSubject + @"\2026-10\1015_牛顿定律.pptx",
                "物理",
                new DateTime(2026, 11, 28, 20, 0, 0));

            TestAssert.Equal(
                Path.Combine(@"D:\班级课件库", "物理", "2026-10"),
                targetDir,
                "改科目标路径保留原所在月份 2026-10");

            // 原路径无 yyyy-MM 父目录时回落 FileTime 月份
            string fallbackDir = ReclassifyHelper.ComputeTargetDirectory(
                @"D:\班级课件库",
                @"D:\班级课件库\" + ClassifierEngine.UnclassifiedSubject + @"\1015_牛顿定律.pptx",
                "物理",
                new DateTime(2026, 9, 12, 10, 0, 0));

            TestAssert.Equal(
                Path.Combine(@"D:\班级课件库", "物理", "2026-09"),
                fallbackDir,
                "无原月份目录时回落 FileTime 月份 2026-09");

            // 磁盘端到端移动、重名不同大小编号及同大小合并测试
            string tempDir = CreateTempSubDir("viewer_test06");
            try
            {
                string libRoot = Path.Combine(tempDir, "Library");
                string srcMonthDir = Path.Combine(libRoot, ClassifierEngine.UnclassifiedSubject, "2026-10");
                Directory.CreateDirectory(srcMonthDir);

                string srcPath = Path.Combine(srcMonthDir, "1015_牛顿定律.pptx");
                WriteDummyFile(srcPath, 1024, 0x5A);

                var item = new SlideItem
                {
                    FullPath = srcPath,
                    FileName = "1015_牛顿定律.pptx",
                    Subject = ClassifierEngine.UnclassifiedSubject,
                    SizeBytes = 1024,
                    FileTime = new DateTime(2026, 11, 28, 20, 0, 0)
                };

                // 6a. 正常移动到 物理\2026-10
                ReclassifyResult moveRes = ReclassifyHelper.MoveSlideToSubject(item, libRoot, "物理");
                string expectedDest = Path.Combine(libRoot, "物理", "2026-10", "1015_牛顿定律.pptx");
                TestAssert.True(moveRes.Success, "改科移动成功");
                TestAssert.False(moveRes.Merged, "首次移动非合并");
                TestAssert.Equal(expectedDest, moveRes.DestinationPath, "物理文件落盘至 物理\\2026-10");
                TestAssert.False(File.Exists(srcPath), "移动后原路径文件已移除");
                TestAssert.True(File.Exists(expectedDest), "移动后目标路径文件存在");

                // 6b. 同名同大小再次从数学移入物理 -> 删源合并
                string dupSrcDir = Path.Combine(libRoot, "数学", "2026-10");
                Directory.CreateDirectory(dupSrcDir);
                string dupSrcPath = Path.Combine(dupSrcDir, "1015_牛顿定律.pptx");
                WriteDummyFile(dupSrcPath, 1024, 0x5A);

                var dupItem = new SlideItem
                {
                    FullPath = dupSrcPath,
                    FileName = "1015_牛顿定律.pptx",
                    Subject = "数学",
                    SizeBytes = 1024,
                    FileTime = new DateTime(2026, 11, 28, 20, 0, 0)
                };

                ReclassifyResult mergeRes = ReclassifyHelper.MoveSlideToSubject(dupItem, libRoot, "物理");
                TestAssert.True(mergeRes.Success, "同名同大小改科返回成功");
                TestAssert.True(mergeRes.Merged, "同名同大小触发合并语义");
                TestAssert.False(File.Exists(dupSrcPath), "合并后源文件已删除");
                TestAssert.True(File.Exists(expectedDest), "合并后目标文件仍保留");

                // 6c. 同名不同大小移入物理 -> 走 ResolveUniqueDestination 生成 _2
                string diffSrcDir = Path.Combine(libRoot, "英语", "2026-10");
                Directory.CreateDirectory(diffSrcDir);
                string diffSrcPath = Path.Combine(diffSrcDir, "1015_牛顿定律.pptx");
                WriteDummyFile(diffSrcPath, 2048, 0x7B);

                var diffItem = new SlideItem
                {
                    FullPath = diffSrcPath,
                    FileName = "1015_牛顿定律.pptx",
                    Subject = "英语",
                    SizeBytes = 2048,
                    FileTime = new DateTime(2026, 11, 28, 20, 0, 0)
                };

                ReclassifyResult renameRes = ReclassifyHelper.MoveSlideToSubject(diffItem, libRoot, "物理");
                string expectedRenamedDest = Path.Combine(libRoot, "物理", "2026-10", "1015_牛顿定律_2.pptx");
                TestAssert.True(renameRes.Success, "同名不同大小改科成功");
                TestAssert.False(renameRes.Merged, "同名不同大小不合并");
                TestAssert.Equal(expectedRenamedDest, renameRes.DestinationPath, "同名不同大小自动编号为 _2");
                TestAssert.False(File.Exists(diffSrcPath), "编号移动后源文件已移除");
                TestAssert.True(File.Exists(expectedRenamedDest), "编号移动后 _2 文件存在");

                // 6d. 移动到当前相同学科 -> Unchanged 且文件不删
                var sameSubjectItem = new SlideItem
                {
                    FullPath = expectedDest,
                    FileName = "1015_牛顿定律.pptx",
                    Subject = "物理",
                    SizeBytes = 1024,
                    FileTime = new DateTime(2026, 11, 28, 20, 0, 0)
                };
                ReclassifyResult sameRes = ReclassifyHelper.MoveSlideToSubject(sameSubjectItem, libRoot, "物理");
                TestAssert.True(sameRes.Success && sameRes.Unchanged, "移动到当前学科判定为 Unchanged");
                TestAssert.True(File.Exists(expectedDest), "当前学科原地操作不删除文件");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test07_DisplayPaletteAndFormatting()
        {
            string prevSkin = ThemeManager.Current.Name;
            try
            {
                ThemeManager.ApplyTheme(AppConfig.SkinThemeWarmPaper);

                // 1. v1.5.3 暖纸课堂统一陶土橙主色映射（同时对照验证 v1.5.2 蓝绿双皮肤映射）
                TestAssert.Equal("#C96442", SubjectColorPalette.ResolveColorHex("语文", "#FB8C00"), "暖纸课堂映射：语文 -> #C96442");
                TestAssert.Equal("#C96442", SubjectColorPalette.ResolveColorHex("数学", "#E53935"), "暖纸课堂映射：数学 -> #C96442");
                TestAssert.Equal("#C96442", SubjectColorPalette.ResolveColorHex("英语", "#1E88E5"), "暖纸课堂映射：英语 -> #C96442");
                TestAssert.Equal("#C96442", SubjectColorPalette.ResolveColorHex("物理", "#8E24AA"), "暖纸课堂映射：物理 -> #C96442");
                TestAssert.Equal("#C96442", SubjectColorPalette.ResolveColorHex("化学", "#00897B"), "暖纸课堂映射：化学 -> #C96442");
                TestAssert.Equal("#C96442", SubjectColorPalette.ResolveColorHex("地理", "#00ACC1"), "暖纸课堂映射：地理 -> #C96442");
                TestAssert.Equal("#C96442", SubjectColorPalette.ResolveColorHex(ClassifierEngine.UnclassifiedSubject, "#607D8B"), "暖纸课堂映射：其他-未归类 -> #C96442");
                TestAssert.Equal("#C96442", SubjectColorPalette.ResolveColorHex(" 数学 ", "#E53935"), "暖纸课堂映射：带空白学科 -> #C96442");

                // 2. 未知学科与列表学科小标签统一样式（暖纸 #DCEAE8/#2F6F6A；蓝绿 #E3FBF9/#0B8683）
                TestAssert.Equal("#C96442", SubjectColorPalette.ResolveColorHex("生物", "#43A047"), "暖纸未知学科同样统一为 #C96442");
                TestAssert.Equal("#C96442", SubjectColorPalette.ResolveColorHex("校本选修", null), "暖纸无 ColorHex 时统一为 #C96442");
                TestAssert.Equal("#DCEAE8", SubjectColorPalette.ResolveBadgeBackgroundHex("数学"), "暖纸列表学科小标签底色为 #DCEAE8");
                TestAssert.Equal("#2F6F6A", SubjectColorPalette.ResolveBadgeTextHex("数学"), "暖纸列表学科小标签文字色为 #2F6F6A");

                TestAssert.Equal("#0EA5A3", SubjectColorPalette.ResolveColorHexForTheme("数学", "#E53935", AppConfig.SkinThemeTeal), "蓝绿映射：主色为 #0EA5A3");
                TestAssert.Equal("#E3FBF9", SubjectColorPalette.ResolveBadgeBackgroundHexForTheme("数学", AppConfig.SkinThemeTeal), "蓝绿列表学科徽章底色为 #E3FBF9");
                TestAssert.Equal("#0B8683", SubjectColorPalette.ResolveBadgeTextHexForTheme("数学", AppConfig.SkinThemeTeal), "蓝绿列表学科徽章文字色为 #0B8683");

                // 3. 文件大小与顶部日期/计数格式化
                TestAssert.Equal("0 B", SlideDisplayHelper.FormatFileSize(0), "0 字节格式化为 0 B");
                TestAssert.Equal("512 B", SlideDisplayHelper.FormatFileSize(512), "小于 1KB 格式化为 B");
                TestAssert.Equal("12.5 KB", SlideDisplayHelper.FormatFileSize(12800), "KB 级别文件大小格式化");
                TestAssert.Equal("12.4 MB", SlideDisplayHelper.FormatFileSize(13002342L), "MB 级别文件大小保留 1 位小数");

                TestAssert.Equal("11月28日 星期六", SlideDisplayHelper.FormatHeaderDate(new DateTime(2026, 11, 28)), "标题栏日期格式化（星期六）");
                TestAssert.Equal("11月29日 星期日", SlideDisplayHelper.FormatHeaderDate(new DateTime(2026, 11, 29)), "标题栏日期格式化（星期日）");
                TestAssert.Equal("3月2日 星期一", SlideDisplayHelper.FormatHeaderDate(new DateTime(2026, 3, 2)), "标题栏日期无前导零格式化（星期一）");

                TestAssert.Equal("近3天共 12 个课件", SlideDisplayHelper.FormatRangeSummary(TimeRangeFilter.Last3Days, 12), "近3天计数文案格式");
                TestAssert.Equal("近7天共 5 个课件", SlideDisplayHelper.FormatRangeSummary(TimeRangeFilter.Last7Days, 5), "近7天计数文案格式");
                TestAssert.Equal("本月共 0 个课件", SlideDisplayHelper.FormatRangeSummary(TimeRangeFilter.ThisMonth, 0), "本月计数文案格式");
                TestAssert.Equal("全部共 42 个课件", SlideDisplayHelper.FormatRangeSummary(TimeRangeFilter.All, 42), "全部计数文案格式");

                // 4. 行内文件格式标签文案与双皮肤色块配色映射
                TestAssert.Equal("PPT", SlideDisplayHelper.ResolveFileTypeLabel("1128_函数专题.pptx"), ".pptx 格式标签为 PPT");
                TestAssert.Equal("#FFFFFF", SlideDisplayHelper.ResolveFileTypeColorHex("1128_函数专题.pptx"), "暖纸 PPT 色块前景色为白字 #FFFFFF");
                TestAssert.Equal("#D97B4F", SlideDisplayHelper.ResolveFileTypeBackgroundHex("1128_函数专题.pptx"), "暖纸 PPT 色块底色为暖赭橙 #D97B4F");
                TestAssert.Equal("#F2994A", SlideDisplayHelper.ResolveFileTypeColorHexForTheme("1128_函数专题.pptx", AppConfig.SkinThemeTeal), "蓝绿 PPT 标签前景色为 #F2994A");
                TestAssert.Equal("#FFF2E2", SlideDisplayHelper.ResolveFileTypeBackgroundHexForTheme("1128_函数专题.pptx", AppConfig.SkinThemeTeal), "蓝绿 PPT 标签浅底为 #FFF2E2");
                TestAssert.Equal("PPT", SlideDisplayHelper.ResolveFileTypeLabel("练习.ppsx"), ".ppsx 格式标签为 PPT");
                TestAssert.Equal("PDF", SlideDisplayHelper.ResolveFileTypeLabel("文言文阅读.pdf"), ".pdf 格式标签为 PDF");
                TestAssert.Equal("#FFFFFF", SlideDisplayHelper.ResolveFileTypeColorHex("文言文阅读.pdf"), "暖纸 PDF 色块前景色为白字 #FFFFFF");
                TestAssert.Equal("#5B6B7A", SlideDisplayHelper.ResolveFileTypeBackgroundHex("文言文阅读.pdf"), "暖纸 PDF 色块底色为暖岩灰蓝 #5B6B7A");
                TestAssert.Equal("#EB5757", SlideDisplayHelper.ResolveFileTypeColorHexForTheme("文言文阅读.pdf", AppConfig.SkinThemeTeal), "蓝绿 PDF 标签前景色为 #EB5757");
                TestAssert.Equal("#FDE8E8", SlideDisplayHelper.ResolveFileTypeBackgroundHexForTheme("文言文阅读.pdf", AppConfig.SkinThemeTeal), "蓝绿 PDF 标签浅底为 #FDE8E8");
                TestAssert.Equal("DOC", SlideDisplayHelper.ResolveFileTypeLabel("导学案.docx"), ".docx 格式标签为 DOC");
                TestAssert.Equal("#FFFFFF", SlideDisplayHelper.ResolveFileTypeColorHex("导学案.docx"), "暖纸其他格式色块前景色为白字 #FFFFFF");
                TestAssert.Equal("#736C60", SlideDisplayHelper.ResolveFileTypeBackgroundHex("导学案.docx"), "暖纸其他格式色块底色为降饱和暖灰褐 #736C60");
                TestAssert.Equal("XLS", SlideDisplayHelper.ResolveFileTypeLabel("成绩统计.xlsx"), ".xlsx 格式标签为 XLS");
                TestAssert.Equal("#FFFFFF", SlideDisplayHelper.ResolveFileTypeColorHex("成绩统计.xlsx"), "暖纸表格格式色块前景色为白字 #FFFFFF");
            }
            finally
            {
                ThemeManager.ApplyTheme(prevSkin);
            }

            // 5. 阶段8补丁新增白板与 WPS 格式标签映射
            TestAssert.Equal("希沃", SlideDisplayHelper.ResolveFileTypeLabel("1129_细胞呼吸.enbx"), ".enbx 格式标签为「希沃」");
            TestAssert.Equal("希沃", SlideDisplayHelper.ResolveFileTypeLabel("1129_旧版希沃.enb"), ".enb 格式标签为「希沃」");
            TestAssert.Equal("鸿合", SlideDisplayHelper.ResolveFileTypeLabel("1129_白板.hht"), ".hht 格式标签为「鸿合」");
            TestAssert.Equal("鸿合", SlideDisplayHelper.ResolveFileTypeLabel("1129_白板.hhtx"), ".hhtx 格式标签为「鸿合」");
            TestAssert.Equal("WPS演示", SlideDisplayHelper.ResolveFileTypeLabel("1129_物理力学.dps"), ".dps 格式标签为「WPS演示」");
            TestAssert.Equal("WPS文字", SlideDisplayHelper.ResolveFileTypeLabel("1129_古诗赏析.wps"), ".wps 格式标签为「WPS文字」");
            TestAssert.Equal("白板", SlideDisplayHelper.ResolveFileTypeLabel("1129_通用.iwb"), ".iwb 格式标签为「白板」");
            TestAssert.Equal("白板", SlideDisplayHelper.ResolveFileTypeLabel("1129_智能.notebook"), ".notebook 格式标签为「白板」");
            TestAssert.Equal("白板", SlideDisplayHelper.ResolveFileTypeLabel("1129_教学.flipchart"), ".flipchart 格式标签为「白板」");
            TestAssert.Equal("白板", SlideDisplayHelper.ResolveFileTypeLabel("1129_白板.flp"), ".flp 格式标签为「白板」");
        }

        private static void Test08_FontFamilyMappingAndFallback()
        {
            // 1. 英文三档独立族名（乱序输入）应各自精准匹配
            FontMappingResult enMapping = FontFamilyResolver.ResolveFamilyMapping(new[]
            {
                "Alibaba PuHuiTi 3.0 85 Bold",
                "Alibaba PuHuiTi 3.0 55 Regular",
                "Alibaba PuHuiTi 3.0 65 Medium"
            });
            TestAssert.False(enMapping.IsFallback, "英文三档族名齐全时不回退");
            TestAssert.Equal("Alibaba PuHuiTi 3.0 55 Regular", enMapping.Regular.FamilyName, "英文列表 Regular 映射到 55 Regular");
            TestAssert.False(enMapping.Regular.UseBoldStyle, "英文 Regular 不附加 Bold 样式");
            TestAssert.Equal("Alibaba PuHuiTi 3.0 65 Medium", enMapping.Medium.FamilyName, "英文列表 Medium 映射到 65 Medium");
            TestAssert.False(enMapping.Medium.UseBoldStyle, "英文 Medium 不附加 Bold 样式");
            TestAssert.Equal("Alibaba PuHuiTi 3.0 85 Bold", enMapping.Bold.FamilyName, "英文列表 Bold 映射到 85 Bold");

            // 2. 中文三档族名与文件名语义匹配
            FontMappingResult cnMapping = FontFamilyResolver.ResolveFamilyMapping(new[]
            {
                "阿里巴巴普惠体 3.0 55 Regular",
                "阿里巴巴普惠体 3.0 65 Medium",
                "阿里巴巴普惠体 3.0 85 Bold"
            });
            TestAssert.False(cnMapping.IsFallback, "中文三档族名齐全时不回退");
            TestAssert.Equal("阿里巴巴普惠体 3.0 55 Regular", cnMapping.Regular.FamilyName, "中文列表 Regular 命中 55 Regular");
            TestAssert.Equal("阿里巴巴普惠体 3.0 65 Medium", cnMapping.Medium.FamilyName, "中文列表 Medium 命中 65 Medium");
            TestAssert.Equal("阿里巴巴普惠体 3.0 85 Bold", cnMapping.Bold.FamilyName, "中文列表 Bold 命中 85 Bold");

            FontMappingResult fileLikeMapping = FontFamilyResolver.ResolveFamilyMapping(new[]
            {
                "AlibabaPuHuiTi-3-55-Regular",
                "AlibabaPuHuiTi-3-65-Medium",
                "AlibabaPuHuiTi-3-85-Bold"
            });
            TestAssert.False(fileLikeMapping.IsFallback, "文件名风格三档族名匹配成功");
            TestAssert.Equal("AlibabaPuHuiTi-3-65-Medium", fileLikeMapping.Medium.FamilyName, "文件名风格 Medium 命中 65-Medium");

            FontMappingResult semanticCnMapping = FontFamilyResolver.ResolveFamilyMapping(new[]
            {
                "普惠体 常规",
                "普惠体 中粗",
                "普惠体 粗体"
            });
            TestAssert.False(semanticCnMapping.IsFallback, "中文语义词（常规/中粗/粗体）匹配成功");
            TestAssert.Equal("普惠体 常规", semanticCnMapping.Regular.FamilyName, "中文语义 Regular 命中常规");
            TestAssert.Equal("普惠体 中粗", semanticCnMapping.Medium.FamilyName, "中文语义 Medium 命中中粗");
            TestAssert.Equal("普惠体 粗体", semanticCnMapping.Bold.FamilyName, "中文语义 Bold 命中粗体");

            // 3. Windows GDI+ 实机情形：85 Bold 与 55 Regular 共用 NameID 1 族名且支持 FontStyle.Bold
            FontMappingResult mergedWindowsMapping = FontFamilyResolver.ResolveFamilyMapping(new[]
            {
                new FontFamilyDescriptor("阿里巴巴普惠体 3.0 55 Regular", true, true),
                new FontFamilyDescriptor("阿里巴巴普惠体 3.0 65 Medium", true, false)
            });
            TestAssert.False(mergedWindowsMapping.IsFallback, "GDI+ 合并族名（55 Regular 含 Bold 样式 + 65 Medium）时不回退");
            TestAssert.Equal("阿里巴巴普惠体 3.0 55 Regular", mergedWindowsMapping.Regular.FamilyName, "合并模式 Regular 命中 55 Regular");
            TestAssert.False(mergedWindowsMapping.Regular.UseBoldStyle, "合并模式 Regular 使用 Regular 样式");
            TestAssert.Equal("阿里巴巴普惠体 3.0 65 Medium", mergedWindowsMapping.Medium.FamilyName, "合并模式 Medium 命中 65 Medium");
            TestAssert.Equal("阿里巴巴普惠体 3.0 55 Regular", mergedWindowsMapping.Bold.FamilyName, "合并模式 Bold 命中同族 55 Regular");
            TestAssert.True(mergedWindowsMapping.Bold.UseBoldStyle, "合并模式 Bold 启用 Bold 样式指向 85 Bold 字面");

            // 4. 缺字重或加载失败时的回退判定
            FontMappingResult emptyFallback = FontFamilyResolver.ResolveFamilyMapping(new string[0]);
            TestAssert.True(emptyFallback.IsFallback, "空族名列表触发回退");
            TestAssert.Equal(FontFamilyResolver.FallbackFontFamily, emptyFallback.Regular.FamilyName, "空列表 Regular 回退微软雅黑");
            TestAssert.Equal(FontFamilyResolver.FallbackFontFamily, emptyFallback.Bold.FamilyName, "空列表 Bold 回退微软雅黑");
            TestAssert.True(emptyFallback.Bold.UseBoldStyle, "回退微软雅黑时 Bold 保留 Bold 样式");

            FontMappingResult missingBoldFallback = FontFamilyResolver.ResolveFamilyMapping(new[]
            {
                "Alibaba PuHuiTi 3.0 55 Regular",
                "Alibaba PuHuiTi 3.0 65 Medium"
            });
            TestAssert.True(missingBoldFallback.IsFallback, "缺失 85 Bold 且无 Bold 样式时触发回退");
            TestAssert.Equal(FontFamilyResolver.FallbackFontFamily, missingBoldFallback.Medium.FamilyName, "缺 Bold 时 Medium 一并整体回退微软雅黑");

            FontMappingResult missingMediumFallback = FontFamilyResolver.ResolveFamilyMapping(new[]
            {
                "Alibaba PuHuiTi 3.0 55 Regular",
                "Alibaba PuHuiTi 3.0 85 Bold"
            });
            TestAssert.True(missingMediumFallback.IsFallback, "缺失 65 Medium 时触发整体回退");

            FontMappingResult missingRegularFallback = FontFamilyResolver.ResolveFamilyMapping(new[]
            {
                "Alibaba PuHuiTi 3.0 65 Medium",
                "Alibaba PuHuiTi 3.0 85 Bold"
            });
            TestAssert.True(missingRegularFallback.IsFallback, "缺失 55 Regular 时触发整体回退");

            FontMappingResult partialLoadFallback = FontFamilyResolver.ResolveFamilyMapping(
                new[]
                {
                    "Alibaba PuHuiTi 3.0 55 Regular",
                    "Alibaba PuHuiTi 3.0 65 Medium",
                    "Alibaba PuHuiTi 3.0 85 Bold"
                },
                allResourcesLoaded: false);
            TestAssert.True(partialLoadFallback.IsFallback, "任意资源加载失败标志触发整体回退微软雅黑");

            FontMappingResult unrelatedFallback = FontFamilyResolver.ResolveFamilyMapping(new[] { "Arial", "SimSun", "Consolas" });
            TestAssert.True(unrelatedFallback.IsFallback, "无关字体列表触发整体回退");

            // 5. 校验字库已外置（程序集内无 .ttf 嵌入资源）并验证外置字体路径与容错映射纯函数
            var viewerAsm = typeof(FontFamilyResolver).Assembly;
            var resourceNames = new HashSet<string>(viewerAsm.GetManifestResourceNames(), StringComparer.Ordinal);
            bool hasAnyEmbeddedTtf = false;
            foreach (string resName in resourceNames)
            {
                if (resName.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase))
                {
                    hasAnyEmbeddedTtf = true;
                    break;
                }
            }
            TestAssert.False(hasAnyEmbeddedTtf, "阶段8字库外置后程序集内不再嵌入任何 .ttf 字体资源");

            TestAssert.Equal(
                @"D:\SlideKeeper\fonts",
                FontFamilyResolver.ResolveFontsDirectory(@"D:\SlideKeeper\"),
                "ResolveFontsDirectory 正确拼接 Windows fonts 子目录并处理尾部分隔符");
            TestAssert.Equal(
                "/opt/slidekeeper/fonts",
                FontFamilyResolver.ResolveFontsDirectory("/opt/slidekeeper"),
                "ResolveFontsDirectory 正确拼接 Unix 风格 fonts 子目录");
            TestAssert.Equal(
                string.Empty,
                FontFamilyResolver.ResolveFontsDirectory("   "),
                "ResolveFontsDirectory 空基目录安全返回空串");

            string[] resolvedPaths = FontFamilyResolver.ResolveFontFilePaths(@"D:\SlideKeeper");
            TestAssert.Equal(3, resolvedPaths.Length, "ResolveFontFilePaths 返回 3 个外置普惠体 TTF 路径");
            TestAssert.Equal(@"D:\SlideKeeper\fonts\AlibabaPuHuiTi-3-55-Regular.ttf", resolvedPaths[0], "第1项为 55 Regular 外置路径");
            TestAssert.Equal(@"D:\SlideKeeper\fonts\AlibabaPuHuiTi-3-65-Medium.ttf", resolvedPaths[1], "第2项为 65 Medium 外置路径");
            TestAssert.Equal(@"D:\SlideKeeper\fonts\AlibabaPuHuiTi-3-85-Bold.ttf", resolvedPaths[2], "第3项为 85 Bold 外置路径");
            TestAssert.Equal(0, FontFamilyResolver.ResolveFontFilePaths(null).Length, "ResolveFontFilePaths 空基目录返回空数组");

            FontMappingResult extAll = FontFamilyResolver.ResolveExternalFamilyMapping(new[]
            {
                new FontFamilyDescriptor("阿里巴巴普惠体 3.0 55 Regular", true, true),
                new FontFamilyDescriptor("阿里巴巴普惠体 3.0 65 Medium", true, false)
            });
            TestAssert.False(extAll.IsFallback, "外置三档字重齐备时不回退系统字体");
            TestAssert.Equal("阿里巴巴普惠体 3.0 55 Regular", extAll.Regular.FamilyName, "外置齐备时 Regular 命中 55 Regular");
            TestAssert.Equal("阿里巴巴普惠体 3.0 65 Medium", extAll.Medium.FamilyName, "外置齐备时 Medium 命中 65 Medium");
            TestAssert.True(extAll.Bold.UseBoldStyle, "外置齐备时 Bold 使用同族 Bold 样式");

            FontMappingResult extOnlyRegular = FontFamilyResolver.ResolveExternalFamilyMapping(new[]
            {
                new FontFamilyDescriptor("Alibaba PuHuiTi 3.0 55 Regular", true, false)
            });
            TestAssert.False(extOnlyRegular.IsFallback, "仅存在 55 Regular 时仍使用外置普惠体不整体回退");
            TestAssert.Equal("Alibaba PuHuiTi 3.0 55 Regular", extOnlyRegular.Medium.FamilyName, "缺失 65 Medium 时 Medium 由 55 Regular 补位");
            TestAssert.Equal("Alibaba PuHuiTi 3.0 55 Regular", extOnlyRegular.Bold.FamilyName, "缺失 85 Bold 时 Bold 由 55 Regular 补位");

            FontMappingResult extOnlyMedium = FontFamilyResolver.ResolveExternalFamilyMapping(new[]
            {
                new FontFamilyDescriptor("Alibaba PuHuiTi 3.0 65 Medium", true, false)
            });
            TestAssert.False(extOnlyMedium.IsFallback, "仅存在 65 Medium 时仍使用外置普惠体补位");
            TestAssert.Equal("Alibaba PuHuiTi 3.0 65 Medium", extOnlyMedium.Regular.FamilyName, "仅 65 Medium 时 Regular 由 65 Medium 补位");

            FontMappingResult extNone = FontFamilyResolver.ResolveExternalFamilyMapping(new FontFamilyDescriptor[0]);
            TestAssert.True(extNone.IsFallback, "外置字体全部缺失时触发系统字体回退");
            TestAssert.Equal(FontFamilyResolver.FallbackFontFamily, extNone.Regular.FamilyName, "全部缺失时 Regular 回退 Microsoft YaHei UI");
            TestAssert.True(extNone.Bold.UseBoldStyle, "全部缺失时 Bold 回退 Microsoft YaHei UI 且保留粗体");

            // 6. 校验 viewer.log 回退日志仅在现有 _Config 目录存在时写入，不主动创建目录
            string tempDir = CreateTempSubDir("viewer_test08");
            try
            {
                string missingConfigDir = Path.Combine(tempDir, "NoSuchConfig");
                FontFamilyResolver.TryAppendFallbackLog(missingConfigDir, "测试不存在目录不写盘");
                TestAssert.False(Directory.Exists(missingConfigDir), "无 _Config 目录时不主动新建目录");

                string existingConfigDir = Path.Combine(tempDir, "_Config");
                Directory.CreateDirectory(existingConfigDir);
                FontFamilyResolver.TryAppendFallbackLog(existingConfigDir, "模拟缺失字重");
                string viewerLogPath = Path.Combine(existingConfigDir, "viewer.log");
                TestAssert.True(File.Exists(viewerLogPath), "存在 _Config 目录时写入 viewer.log");
                string logText = File.ReadAllText(viewerLogPath, Encoding.UTF8);
                TestAssert.True(logText.Contains(FontFamilyResolver.FallbackFontFamily), "viewer.log 记录回退微软雅黑信息");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test09_SearchFiltering()
        {
            var now = new DateTime(2026, 11, 29, 20, 0, 0);
            var items = new List<SlideItem>
            {
                new SlideItem
                {
                    FileName = "1128_二次函数专题.pptx",
                    Subject = "数学",
                    FileTime = now.AddHours(-5),
                    IsAnswer = false
                },
                new SlideItem
                {
                    FileName = "1128_二次函数参考答案.pdf",
                    Subject = "数学",
                    FileTime = now.AddHours(-4),
                    IsAnswer = true
                },
                new SlideItem
                {
                    FileName = "MATH函数复习.pptx",
                    Subject = "数学",
                    FileTime = now.AddDays(-5),
                    IsAnswer = true
                },
                new SlideItem
                {
                    FileName = "1129_牛顿定律专题.pptx",
                    Subject = "物理",
                    FileTime = now.AddHours(-1),
                    IsAnswer = false
                },
                new SlideItem
                {
                    FileName = "20261128.pptx",
                    Subject = ClassifierEngine.UnclassifiedSubject,
                    FileTime = now.AddHours(-2),
                    IsAnswer = false
                }
            };

            // 1. 中文显示名包含匹配
            List<SlideItem> quadratic = SlideQueryHelper.Filter(items, "全部", TimeRangeFilter.All, false, now, "二次函数");
            TestAssert.Equal(2, quadratic.Count, "关键字「二次函数」命中 2 份数学课件");

            // 2. 不区分大小写匹配
            List<SlideItem> mathUpper = SlideQueryHelper.Filter(items, "全部", TimeRangeFilter.All, false, now, "math");
            TestAssert.Equal(1, mathUpper.Count, "关键字「math」不区分大小写命中 MATH函数复习.pptx");
            TestAssert.Equal("MATH函数复习.pptx", mathUpper[0].FileName, "大小写不敏感命中正确文件");

            List<SlideItem> pptxMatches = SlideQueryHelper.Filter(items, "全部", TimeRangeFilter.All, false, now, "PPTX");
            TestAssert.Equal(4, pptxMatches.Count, "扩展名关键字「PPTX」不区分大小写命中 4 份 pptx");

            // 3. 去日期前缀后按显示名匹配（隐藏的 1128_ 不命中，纯日期名 20261128.pptx 保留并命中）
            List<SlideItem> prefixSearch = SlideQueryHelper.Filter(items, "全部", TimeRangeFilter.All, false, now, "1128");
            TestAssert.Equal(1, prefixSearch.Count, "搜索 1128 仅命中显示名保留 20261128.pptx，不误命中被去掉的 1128_ 前缀");
            TestAssert.Equal("20261128.pptx", prefixSearch[0].FileName, "纯日期文件名可被搜索命中");

            // 4. 与学科、时间范围、仅看答案叠加生效
            List<SlideItem> stacked = SlideQueryHelper.Filter(items, "数学", TimeRangeFilter.Last3Days, true, now, "  二次函数  ");
            TestAssert.Equal(1, stacked.Count, "搜索 + 数学 + 近3天 + 仅看答案 叠加命中 1 份");
            TestAssert.Equal("1128_二次函数参考答案.pdf", stacked[0].FileName, "叠加过滤命中唯一答案课件");

            List<SlideItem> physicsNoMatch = SlideQueryHelper.Filter(items, "物理", TimeRangeFilter.All, false, now, "二次函数");
            TestAssert.Equal(0, physicsNoMatch.Count, "学科「物理」叠加「二次函数」无结果");

            // 5. 清空搜索框恢复（保留其余筛选条件）
            List<SlideItem> cleared = SlideQueryHelper.Filter(items, "数学", TimeRangeFilter.Last3Days, true, now, string.Empty);
            TestAssert.Equal(1, cleared.Count, "清空关键字后仍保留数学+近3天+仅看答案筛选");

            List<SlideItem> whitespaceCleared = SlideQueryHelper.Filter(items, "数学", TimeRangeFilter.All, false, now, "   ");
            TestAssert.Equal(3, whitespaceCleared.Count, "空白关键字视作清空恢复全部 3 份数学课件");

            TestAssert.False(SlideQueryHelper.MatchesSearchKeyword(null, "函数"), "null 课件项匹配返回 false 不崩溃");
        }

        private static void Test10_AutoStartArgsAndShortcutLogic()
        {
            // 1. --autostart 参数判定
            StartupOptions emptyOpts = StartupOptionsParser.Parse(new string[0]);
            TestAssert.False(emptyOpts.IsAutoStart, "无参数启动 IsAutoStart=false");
            TestAssert.True(emptyOpts.LibraryRootOverride == null, "无参数启动无路径覆盖");

            StartupOptions nullOpts = StartupOptionsParser.Parse(null);
            TestAssert.False(nullOpts.IsAutoStart, "null 参数数组 IsAutoStart=false");

            StartupOptions autoOpts = StartupOptionsParser.Parse(new[] { "--autostart" });
            TestAssert.True(autoOpts.IsAutoStart, "传入 --autostart 判定 IsAutoStart=true");

            StartupOptions upperAutoOpts = StartupOptionsParser.Parse(new[] { "--AUTOSTART" });
            TestAssert.True(upperAutoOpts.IsAutoStart, "--autostart 参数大小写不敏感");

            string tempDir = CreateTempSubDir("viewer_test10");
            try
            {
                StartupOptions comboOpts = StartupOptionsParser.Parse(new[] { "--autostart", "--root", tempDir });
                TestAssert.True(comboOpts.IsAutoStart, "组合参数 --autostart --root 判定 IsAutoStart=true");
                TestAssert.Equal(tempDir, comboOpts.LibraryRootOverride, "组合参数正确提取 --root 路径");

                StartupOptions bareDirOpts = StartupOptionsParser.Parse(new[] { tempDir });
                TestAssert.False(bareDirOpts.IsAutoStart, "仅传入目录参数时不误判为 --autostart");
                TestAssert.Equal(tempDir, bareDirOpts.LibraryRootOverride, "单目录参数正确识别 LibraryRootOverride");

                // 2. 快捷方式路径、目标、参数拼装及临时目录替身存在性判定
                string fakeDesktop = Path.Combine(tempDir, "Desktop");
                string fakeStartup = Path.Combine(tempDir, "Startup");
                Directory.CreateDirectory(fakeDesktop);
                Directory.CreateDirectory(fakeStartup);

                string exePath = @"D:\SlideKeeper\SlideKeeper.exe";
                TestAssert.Equal(Path.Combine(fakeDesktop, "课件管家.lnk"), ShortcutHelper.BuildDesktopShortcutPath(fakeDesktop), "Viewer 侧桌面快捷方式路径拼装一致");
                TestAssert.Equal(Path.Combine(fakeStartup, "课件管家.lnk"), ShortcutHelper.BuildStartupShortcutPath(fakeStartup), "Viewer 侧启动目录快捷方式路径拼装一致");

                ShortcutSpec autoSpec = ShortcutHelper.BuildShortcutSpec(ShortcutKind.AutoStart, exePath);
                TestAssert.Equal(exePath, autoSpec.TargetPath, "自启快捷方式目标路径为当前 exe");
                TestAssert.Equal("--autostart", autoSpec.Arguments, "自启快捷方式参数为 --autostart");

                TestAssert.False(ShortcutHelper.IsAutoStartShortcutPresent(fakeStartup), "开关初始读取启动目录不存在时为 false");

                string err;
                bool created = ShortcutHelper.TrySetAutoStart(
                    fakeStartup,
                    true,
                    exePath,
                    (p, s) => WriteDummyFile(p, 16, 0x01),
                    out err);
                TestAssert.True(created, "打开自启开关创建快捷方式成功");
                TestAssert.True(ShortcutHelper.IsAutoStartShortcutPresent(fakeStartup), "创建后读取真实存在性返回 true");

                bool deleted = ShortcutHelper.TrySetAutoStart(
                    fakeStartup,
                    false,
                    exePath,
                    null,
                    out err);
                TestAssert.True(deleted, "关闭自启开关删除快捷方式成功");
                TestAssert.False(ShortcutHelper.IsAutoStartShortcutPresent(fakeStartup), "删除后读取真实存在性返回 false");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test11_Stage6OpusUiAndIconExtraction()
        {
            // 1. 顶栏与 Opus 文案常量校验（REV1 已撤掉顶栏副标题）
            TestAssert.Equal("SlideKeeper 课件管家", SlideDisplayHelper.HeaderBrandTitle, "顶栏主标题为 SlideKeeper 课件管家");
            TestAssert.Equal("晚自习 19:00–22:00", SlideDisplayHelper.ClockSubtitleText, "时钟副行严格为固定文字「晚自习 19:00–22:00」");
            TestAssert.Equal("输入课件名搜索，例如：二次函数、细胞结构…", SlideDisplayHelper.SearchPlaceholderText, "搜索框水印文案匹配 Opus 设计稿");
            TestAssert.Equal("点击任意一行课件即可全屏放映，放映中按 Esc 可退出返回列表", SlideDisplayHelper.BottomHintText, "底部浅绿提示条文案匹配 Opus 设计稿");

            // 2. 时钟 HH:mm、结果条统计与含答案/含讲评徽章判定
            TestAssert.Equal("08:05", SlideDisplayHelper.FormatClockTime(new DateTime(2026, 11, 29, 8, 5, 42)), "时钟格式化补零为 HH:mm");
            TestAssert.Equal("19:42", SlideDisplayHelper.FormatClockTime(new DateTime(2026, 11, 29, 19, 42, 0)), "时钟格式化晚自习时间 19:42");
            TestAssert.Equal("共找到 7 个课件", SlideDisplayHelper.FormatResultSummary(7), "结果条统计格式化为「共找到 7 个课件」");
            TestAssert.Equal("共找到 0 个课件", SlideDisplayHelper.FormatResultSummary(-3), "负数结果计数安全钳制为 0");

            TestAssert.True(SlideDisplayHelper.ResolveAnswerBadgeLabel(null) == null, "null 课件项不生成答案徽章");
            TestAssert.True(
                SlideDisplayHelper.ResolveAnswerBadgeLabel(new SlideItem { FileName = "二次函数.pptx", IsAnswer = false }) == null,
                "普通课件不显示答案徽章");
            TestAssert.Equal(
                "含答案",
                SlideDisplayHelper.ResolveAnswerBadgeLabel(new SlideItem { FileName = "牛顿定律练习答案.pdf", IsAnswer = true }),
                "IsAnswer=true 默认徽章文案为「含答案」");
            TestAssert.Equal(
                "含讲评",
                SlideDisplayHelper.ResolveAnswerBadgeLabel(new SlideItem { FileName = "文言文讲评与答案.pdf", IsAnswer = true }),
                "含讲评关键字且 IsAnswer=true 时徽章文案为「含讲评」");

            // 3. 内嵌 app.ico 资源存在性及最大分辨率（256x256 PNG）提取逻辑
            var viewerAsm = typeof(AppIconBitmapHelper).Assembly;
            var resNames = new HashSet<string>(viewerAsm.GetManifestResourceNames(), StringComparer.Ordinal);
            TestAssert.True(resNames.Contains(AppIconBitmapHelper.AppEmbeddedIconResourceName), "合并版程序集内嵌 SlideKeeper.App.app.ico 资源");

            byte[] icoBytes = AppIconBitmapHelper.ReadEmbeddedIconBytes();
            TestAssert.True(icoBytes != null && icoBytes.Length > 0, "成功读取内嵌 app.ico 字节流");

            int maxW;
            int maxH;
            bool isPng;
            byte[] largestFrame = AppIconBitmapHelper.ExtractLargestFrameBytes(icoBytes, out maxW, out maxH, out isPng);
            TestAssert.True(largestFrame != null && largestFrame.Length > 0, "成功从 app.ico 提取最大帧字节");
            TestAssert.Equal(256, maxW, "app.ico 最大档宽度为 256px");
            TestAssert.Equal(256, maxH, "app.ico 最大档高度为 256px");
            TestAssert.True(isPng, "app.ico 256x256 帧为无损 PNG 格式");

            int badW;
            int badH;
            bool badPng;
            TestAssert.True(AppIconBitmapHelper.ExtractLargestFrameBytes(new byte[] { 1, 2, 3 }, out badW, out badH, out badPng) == null, "损坏 ICO 字节安全返回 null");

            // 4. REV1 -> v1.5.2：确认顶栏无副标题常量/区域，主区顶条左视图标题+统计、右时钟胶囊垂直居中且多分辨率下无布局错位
            TestAssert.True(
                typeof(SlideDisplayHelper).GetField("HeaderBrandSubtitle", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static) == null,
                "REV1/v1.5.2 已移除 SlideDisplayHelper.HeaderBrandSubtitle 常量");
            TestAssert.True(
                typeof(TopStripLayoutMetrics).GetField("SubtitleRect") == null,
                "v1.5.2 主区顶条布局结构不包含副标题区域");

            TopStripLayoutMetrics wide100 = TopStripLayoutHelper.ComputeLayoutMetrics(
                1620,
                1.0f,
                1.0f,
                84,
                44,
                210,
                32,
                176,
                66);
            double contentMid100 = wide100.ContentHeight / 2.0;
            double titleMid100 = wide100.TitleRect.Y + wide100.TitleRect.Height / 2.0;
            double summaryMid100 = wide100.SummaryRect.Y + wide100.SummaryRect.Height / 2.0;
            double clockMid100 = wide100.ClockPillRect.Y + wide100.ClockPillRect.Height / 2.0;

            TestAssert.True(Math.Abs(titleMid100 - contentMid100) <= 1.0, "100% DPI 下顶条视图标题垂直居中于内容区");
            TestAssert.True(
                Math.Abs(titleMid100 - summaryMid100) <= 1.0
                && Math.Abs(titleMid100 - clockMid100) <= 1.0,
                "100% DPI 下顶条标题与结果统计、时钟胶囊水平中线一致");
            TestAssert.True(
                wide100.TitleRect.Top > 0 && wide100.TitleRect.Bottom < wide100.ContentHeight,
                "100% DPI 下顶条标题不越界且不触碰底部分隔线");
            TestAssert.True(
                wide100.TitleRect.Right < wide100.SummaryRect.Left
                && wide100.SummaryRect.Right < wide100.ClockPillRect.Left,
                "1920px 宽屏下顶条三要素水平顺序正确且无重叠");

            TopStripLayoutMetrics narrow100 = TopStripLayoutHelper.ComputeLayoutMetrics(
                540,
                1.0f,
                1.0f,
                84,
                44,
                210,
                32,
                176,
                66);
            TestAssert.True(
                narrow100.TitleRect.Right < narrow100.SummaryRect.Left
                && narrow100.SummaryRect.Right < narrow100.ClockPillRect.Left
                && narrow100.TitleRect.Width >= 72,
                "840px 最小窗宽下主区顶条各要素不重叠且保障视图标题可读宽度");

            TopStripLayoutMetrics wide200 = TopStripLayoutHelper.ComputeLayoutMetrics(
                1620,
                2.0f,
                1.0f,
                168,
                88,
                420,
                64,
                352,
                132);
            TestAssert.True(
                Math.Abs((wide200.TitleRect.Y + wide200.TitleRect.Height / 2.0) - (wide200.ContentHeight / 2.0)) <= 1.0,
                "200% DPI 下顶条标题仍垂直居中于内容区");
            TestAssert.True(
                wide200.TitleRect.Right < wide200.SummaryRect.Left
                && wide200.SummaryRect.Right < wide200.ClockPillRect.Left,
                "200% DPI 下顶条各要素水平排列无重叠");
        }

        private static void Test12_Stage9aDpiWndProcAndFallback()
        {
            // 1. MainForm 已移除 OnDpiChanged(DpiChangedEventArgs) 并改用 WndProc 拦截 WM_DPICHANGED (0x02E0)
            TestAssert.Equal(0x02E0, MainForm.WmDpiChanged, "MainForm.WmDpiChanged 常量为 0x02E0");

            MethodInfo onDpiChangedMethod = typeof(MainForm).GetMethod(
                "OnDpiChanged",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
            TestAssert.True(onDpiChangedMethod == null, "MainForm 不再声明 .NET 4.7+ 的 OnDpiChanged 重写");

            MethodInfo wndProcMethod = typeof(MainForm).GetMethod(
                "WndProc",
                BindingFlags.Instance | BindingFlags.NonPublic);
            TestAssert.True(
                wndProcMethod != null && wndProcMethod.DeclaringType == typeof(MainForm),
                "MainForm 已声明重写 WndProc(ref Message)");

            int relayoutTriggerCount = 0;
            bool handledDpiMsg = MainForm.DispatchDpiChangedMessage(MainForm.WmDpiChanged, () => relayoutTriggerCount++);
            TestAssert.True(handledDpiMsg, "WM_DPICHANGED (0x02E0) 被拦截并触发重排动作");
            TestAssert.Equal(1, relayoutTriggerCount, "WM_DPICHANGED 触发重排回调恰好执行 1 次");

            bool handledPaintMsg = MainForm.DispatchDpiChangedMessage(0x000F, () => relayoutTriggerCount++);
            TestAssert.False(handledPaintMsg, "非 DPI 消息 (WM_PAINT) 不触发 DPI 重排");
            TestAssert.Equal(1, relayoutTriggerCount, "非 DPI 消息不会额外触发重排回调");

            bool handledNullCallback = MainForm.DispatchDpiChangedMessage(MainForm.WmDpiChanged, null);
            TestAssert.True(handledNullCallback, "WM_DPICHANGED 回调为空时安全返回 true 不崩溃");

            // 2. DpiHelper.GetScale 核心路径与回退路径校验（GetDpiForWindow -> CreateGraphics -> Graphics.FromHwnd -> 1.0f）
            float normalWindowDpiScale = DpiHelper.GetScaleCore(
                true,
                null,
                _ => new IntPtr(0x1234),
                hwnd => 144u,
                _ => { throw new InvalidOperationException("不应走 CreateGraphics 回退"); },
                () => { throw new InvalidOperationException("不应走系统桌面 DC 回退"); });
            TestAssert.Equal(1.5f, normalWindowDpiScale, "GetDpiForWindow 返回 144 时计算缩放 1.5f");

            float entryPointFallbackScale = DpiHelper.GetScaleCore(
                true,
                null,
                _ => new IntPtr(0x1234),
                hwnd => { throw new EntryPointNotFoundException("GetDpiForWindow missing on 1507"); },
                _ => 120f,
                () => 96f);
            TestAssert.Equal(1.25f, entryPointFallbackScale, "GetDpiForWindow 抛出 EntryPointNotFoundException 时回退到 control.CreateGraphics().DpiX / 96");

            float dllNotFoundFallbackScale = DpiHelper.GetScaleCore(
                true,
                null,
                _ => new IntPtr(0x1234),
                hwnd => { throw new DllNotFoundException("user32.dll missing"); },
                _ => 192f,
                () => 96f);
            TestAssert.Equal(2.0f, dllNotFoundFallbackScale, "GetDpiForWindow 抛出 DllNotFoundException 时回退到 control.CreateGraphics().DpiX / 96");

            float systemFallbackScale = DpiHelper.GetScaleCore(
                true,
                null,
                _ => IntPtr.Zero,
                hwnd => 0u,
                _ => { throw new InvalidOperationException("CreateGraphics failed"); },
                () => 144f);
            TestAssert.Equal(1.5f, systemFallbackScale, "无句柄且 CreateGraphics 失败时回退系统桌面 DC DpiX / 96");

            float clampedSub100Scale = DpiHelper.GetScaleCore(
                true,
                null,
                _ => new IntPtr(0x1234),
                hwnd => 72u,
                _ => 96f,
                () => 96f);
            TestAssert.Equal(1.0f, clampedSub100Scale, "低于 96 DPI 时安全钳制为 1.0f");

            float totalFailureScale = DpiHelper.GetScaleCore(
                true,
                null,
                _ => new IntPtr(0x1234),
                hwnd => { throw new EntryPointNotFoundException("missing"); },
                _ => { throw new InvalidOperationException("CreateGraphics unavailable"); },
                () => { throw new InvalidOperationException("FromHwnd unavailable"); });
            TestAssert.Equal(1.0f, totalFailureScale, "所有 DPI 探测路径均失败时兜底返回 1.0f");

            float nullControlScale = DpiHelper.GetScale(null);
            TestAssert.True(nullControlScale >= 1.0f, "DpiHelper.GetScale(null) 安全执行并返回 >= 1.0f");
            TestAssert.Equal(150, DpiHelper.Scale(1.5f, 100), "DpiHelper.Scale(float, int) 重载逻辑保持不变");
        }

        private static void Test13_Stage9bViewerConfigUpgradeAndDerivedWord()
        {
            string tempDir = CreateTempSubDir("viewer_test13_stage9b");
            try
            {
                string libRoot = Path.Combine(tempDir, "Library");
                string cfgDir = Path.Combine(libRoot, "_Config");
                Directory.CreateDirectory(cfgDir);

                string oldConfigJson = "{\n  \"LibraryRoot\": \"" + libRoot.Replace("\\", "\\\\") + "\"\n}";
                string oldV2RulesJson = "{\n  \"Version\": 2,\n  \"Subjects\": [\n    {\n      \"Name\": \"英语\",\n      \"ColorHex\": \"#1E88E5\",\n      \"Keywords\": [\"阅读理解\"]\n    }\n  ],\n  \"AnswerKeywords\": [\"答案\"]\n}";
                File.WriteAllText(Path.Combine(cfgDir, "config.json"), oldConfigJson, new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(cfgDir, "rules.json"), oldV2RulesJson, new UTF8Encoding(false));

                ViewerConfiguration loaded = ViewerConfigLoader.Load(libRoot);
                TestAssert.True(loaded != null, "ViewerConfigLoader.Load 返回非空配置");
                TestAssert.True(loaded.AppConfig.EnableDriveSweep, "Viewer 加载旧 config.json 自动补齐 EnableDriveSweep=true");
                TestAssert.Equal(3, loaded.RulesConfig.Version, "Viewer 加载自动将 v2 rules.json 升级为 Version=3");
                TestAssert.True(File.Exists(Path.Combine(cfgDir, "rules.json.v2.bak")), "Viewer 加载触发生成 rules.json.v2.bak");

                var classifier = new ClassifierEngine(loaded.RulesConfig, null);
                var now = new DateTime(2026, 11, 30, 10, 0, 0);
                TestAssert.Equal("英语", classifier.Classify("高三英语派生词复习.pptx", now, now), "升级后分类器将含「派生词」的课件归入英语");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test14_Stage9cLauncherFontScaleAndFlowWrap()
        {
            string tempDir = CreateTempSubDir("viewer_test14_stage9c");
            try
            {
                // 1. 路由表端到端验证（注入启动器与 ShellOpen，全格式覆盖 + 失败明确中文提示）
                var allDetected = new OfficeSuiteDetectionResult
                {
                    WpsPresentationPath = @"D:\WPS\office6\wpp.exe",
                    PowerPointPath = @"C:\Office\POWERPNT.EXE",
                    WpsWriterPath = @"D:\WPS\office6\wps.exe",
                    SeewoEasiNotePath = @"C:\Program Files (x86)\Seewo\EasiNote5\Main\EasiNote.exe",
                    HiteBoardPath = @"C:\Program Files\HiteVision\HiteTouchPro\HiteTouchPro.exe"
                };

                var pptOnlyDetected = new OfficeSuiteDetectionResult
                {
                    PowerPointPath = @"C:\Office\POWERPNT.EXE"
                };

                var noneDetected = new OfficeSuiteDetectionResult();

                string launchedExe = null;
                string launchedArgs = null;
                string shellOpenedPath = null;

                Func<string, string, bool> captureStartOk = (exe, args) =>
                {
                    launchedExe = exe;
                    launchedArgs = args;
                    return true;
                };

                SlideLauncher.ShellOpenHandler captureShellOk = (string p, out string err) =>
                {
                    shellOpenedPath = p;
                    err = string.Empty;
                    return true;
                };

                SlideLauncher.ShellOpenHandler failShell = (string p, out string err) =>
                {
                    err = "No application is associated";
                    return false;
                };

                SlideLauncher.ShellOpenHandler throwShell = (string p, out string err) =>
                {
                    throw new InvalidOperationException("模拟 ShellExecute 无关联异常");
                };

                string samplePptx = @"D:\班级课件库\数学\2026-11\1130_函数.pptx";
                string samplePps = @"D:\班级课件库\数学\2026-11\1130_放映.pps";
                string sampleDps = @"D:\班级课件库\数学\2026-11\1130_演示.dps";
                string sampleDocx = @"D:\班级课件库\语文\2026-11\1130_教案.docx";
                string sampleEnbx = @"D:\班级课件库\生物\2026-11\1130_细胞.enbx";
                string sampleEnb = @"D:\班级课件库\生物\2026-11\1130_旧版.enb";
                string sampleHhtx = @"D:\班级课件库\物理\2026-11\1130_电磁.hhtx";
                string samplePdf = @"D:\班级课件库\化学\2026-11\1130_试题.pdf";

                // 1a. WPS 在场时 .pptx 走 WPS 演示放映 (/s)
                LaunchResult pptxWps = SlideLauncher.OpenSlideshowCore(samplePptx, allDetected, _ => true, captureStartOk, failShell);
                TestAssert.True(pptxWps.Success, "WPS 在场时 pptx 打开成功");
                TestAssert.Equal(LaunchMethod.WpsSlideshow, pptxWps.MethodUsed, "WPS 在场时 pptx 走 WpsSlideshow");
                TestAssert.Equal(allDetected.WpsPresentationPath, launchedExe, "pptx 优先启动 wpp.exe");
                TestAssert.Equal("/s \"" + samplePptx + "\"", launchedArgs, "pptx WPS 放映附带 /s 参数");

                // 1b. 仅 PowerPoint 在场时 .pptx/.pps 走 PowerPoint 放映 (/s)
                launchedExe = null;
                launchedArgs = null;
                LaunchResult pptxPpt = SlideLauncher.OpenSlideshowCore(samplePptx, pptOnlyDetected, _ => true, captureStartOk, failShell);
                TestAssert.True(pptxPpt.Success, "仅 PowerPoint 在场时 pptx 打开成功");
                TestAssert.Equal(LaunchMethod.PowerPointSlideshow, pptxPpt.MethodUsed, "仅 PowerPoint 时 pptx 走 PowerPointSlideshow");
                TestAssert.Equal(pptOnlyDetected.PowerPointPath, launchedExe, "仅 PowerPoint 时启动 POWERPNT.EXE");
                TestAssert.Equal("/s \"" + samplePptx + "\"", launchedArgs, "PowerPoint 放映附带 /s 参数");

                TestAssert.Equal(
                    LaunchMethod.PowerPointSlideshow,
                    SlideLauncher.DecideLaunch(samplePps, pptOnlyDetected),
                    ".pps 仅 PowerPoint 在场时走 PowerPointSlideshow");

                // 1c. WPS 启动失败时自动回落 PowerPoint 放映
                launchedExe = null;
                LaunchResult pptxFallbackPpt = SlideLauncher.OpenSlideshowCore(
                    samplePptx,
                    allDetected,
                    _ => true,
                    (exe, args) =>
                    {
                        if (exe.IndexOf("wpp.exe", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return false;
                        }

                        launchedExe = exe;
                        launchedArgs = args;
                        return true;
                    },
                    failShell);
                TestAssert.True(pptxFallbackPpt.Success, "wpp.exe 启动失败且有 PowerPoint 时回落 PowerPoint 成功");
                TestAssert.Equal(LaunchMethod.PowerPointSlideshow, pptxFallbackPpt.MethodUsed, "wpp.exe 失败后回落 PowerPointSlideshow");

                // 1d. .dps 仅走 WPS 演示，无 WPS 时不借道 PowerPoint 而走 ShellOpen
                shellOpenedPath = null;
                LaunchResult dpsNoWps = SlideLauncher.OpenSlideshowCore(sampleDps, pptOnlyDetected, _ => true, captureStartOk, captureShellOk);
                TestAssert.True(dpsNoWps.Success, "无 WPS 时 .dps 走 ShellOpen 兜底成功");
                TestAssert.Equal(LaunchMethod.ShellOpen, dpsNoWps.MethodUsed, "无 WPS 时 .dps 走 ShellOpen（不走 PowerPoint）");
                TestAssert.Equal(sampleDps, shellOpenedPath, ".dps ShellOpen 传入原文件路径");

                // 1e. .doc/.docx/.wps 走 WPS 文字
                launchedExe = null;
                launchedArgs = null;
                LaunchResult docxWps = SlideLauncher.OpenSlideshowCore(sampleDocx, allDetected, _ => true, captureStartOk, failShell);
                TestAssert.True(docxWps.Success && docxWps.MethodUsed == LaunchMethod.WpsWriter, ".docx 在 WPS 文字在场时走 WpsWriter");
                TestAssert.Equal(allDetected.WpsWriterPath, launchedExe, ".docx 启动 wps.exe");
                TestAssert.Equal("\"" + sampleDocx + "\"", launchedArgs, ".docx 启动参数为带引号文件路径");

                // 1f. .enbx / .enb + 希沃在场直开
                launchedExe = null;
                launchedArgs = null;
                LaunchResult enbxSeewo = SlideLauncher.OpenSlideshowCore(sampleEnbx, allDetected, _ => true, captureStartOk, failShell);
                TestAssert.True(enbxSeewo.Success, "希沃在场时 .enbx 打开成功");
                TestAssert.Equal(LaunchMethod.SeewoEasiNote, enbxSeewo.MethodUsed, "enbx + 希沃在场走 SeewoEasiNote");
                TestAssert.Equal(allDetected.SeewoEasiNotePath, launchedExe, "enbx 直开希沃 EasiNote 可执行文件");
                TestAssert.Equal("\"" + sampleEnbx + "\"", launchedArgs, "enbx 传入带引号课件路径参数");
                TestAssert.Equal(LaunchMethod.SeewoEasiNote, SlideLauncher.DecideLaunch(sampleEnb, allDetected), ".enb + 希沃在场走 SeewoEasiNote");

                // 1g. .hhtx + 鸿合缺席走 ShellOpen 兜底
                shellOpenedPath = null;
                LaunchResult hhtxFallback = SlideLauncher.OpenSlideshowCore(sampleHhtx, noneDetected, _ => true, captureStartOk, captureShellOk);
                TestAssert.True(hhtxFallback.Success, "鸿合缺席时 .hhtx 走 ShellOpen 兜底成功");
                TestAssert.Equal(LaunchMethod.ShellOpen, hhtxFallback.MethodUsed, "hhtx + 鸿合缺席走 ShellOpen");
                TestAssert.Equal(sampleHhtx, shellOpenedPath, "hhtx 兜底调用 ShellOpen 传入原路径");

                // 1h. 全缺席且 ShellOpen 失败（返回 false 或抛异常）时返回带软件中文名的明确失败结果
                LaunchResult enbxFail = SlideLauncher.OpenSlideshowCore(sampleEnbx, noneDetected, _ => true, captureStartOk, failShell);
                TestAssert.False(enbxFail.Success, "enbx 全缺席且 ShellOpen 失败时返回 Success=false");
                TestAssert.Equal("希沃白板", enbxFail.MissingSoftwareName, "enbx 失败标记缺失软件名为「希沃白板」");
                TestAssert.True(
                    enbxFail.ErrorMessage.Contains("希沃白板") && enbxFail.ErrorMessage.Contains("打不开"),
                    "enbx 失败文案包含「打不开」与「希沃白板」");

                LaunchResult hhtxThrowFail = SlideLauncher.OpenSlideshowCore(sampleHhtx, noneDetected, _ => true, captureStartOk, throwShell);
                TestAssert.False(hhtxThrowFail.Success, "hhtx 全缺席且 ShellOpen 抛异常时安全返回 Success=false");
                TestAssert.Equal("鸿合白板", hhtxThrowFail.MissingSoftwareName, "hhtx 失败标记缺失软件名为「鸿合白板」");
                TestAssert.True(hhtxThrowFail.ErrorMessage.Contains("鸿合白板"), "hhtx 失败文案包含「鸿合白板」");

                LaunchResult dpsFail = SlideLauncher.OpenSlideshowCore(sampleDps, noneDetected, _ => true, captureStartOk, failShell);
                TestAssert.False(dpsFail.Success, "dps 全缺席且 ShellOpen 失败返回 Success=false");
                TestAssert.True(dpsFail.ErrorMessage.Contains("WPS 演示"), "dps 失败文案包含「WPS 演示」");

                LaunchResult pptxFail = SlideLauncher.OpenSlideshowCore(samplePptx, noneDetected, _ => true, captureStartOk, failShell);
                TestAssert.False(pptxFail.Success, "pptx 全缺席且 ShellOpen 失败返回 Success=false");
                TestAssert.True(
                    pptxFail.ErrorMessage.Contains("WPS 演示") && pptxFail.ErrorMessage.Contains("PowerPoint"),
                    "pptx 失败文案包含「WPS 演示」与「PowerPoint」");

                LaunchResult pdfFail = SlideLauncher.OpenSlideshowCore(samplePdf, allDetected, _ => true, captureStartOk, failShell);
                TestAssert.False(pdfFail.Success, "pdf ShellOpen 失败返回 Success=false");
                TestAssert.True(pdfFail.ErrorMessage.Contains("PDF"), "pdf 失败文案包含「PDF」");

                // 1i. OpenEditCore 校验编辑模式不带 /s 参数
                launchedExe = null;
                launchedArgs = null;
                LaunchResult pptxEdit = SlideLauncher.OpenEditCore(samplePptx, allDetected, _ => true, captureStartOk, failShell);
                TestAssert.True(pptxEdit.Success && pptxEdit.MethodUsed == LaunchMethod.WpsPresentationEdit, "编辑模式 WPS 在场走 WpsPresentationEdit");
                TestAssert.Equal("\"" + samplePptx + "\"", launchedArgs, "编辑模式启动 wpp.exe 不带 /s 参数");

                // 2. OfficeSuiteDetector 假候选路径存在性探测（Viewer 侧复核）
                var fakeContext = new OfficeProbeContext
                {
                    ProgramFilesRoots = new List<string> { @"C:\Program Files (x86)" },
                    AppDataRoots = new List<string> { @"C:\Users\Class\AppData\Local" }
                };
                string fakeSeewo = @"C:\Program Files (x86)\Seewo\EasiNote5\Main\EasiNote.exe";
                var fakeExist = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { fakeSeewo };
                OfficeSuiteDetectionResult fakeProbe = OfficeSuiteDetector.DetectAll(fakeContext, fakeExist.Contains);
                TestAssert.Equal(fakeSeewo, fakeProbe.SeewoEasiNotePath, "Viewer 侧 OfficeSuiteDetector 仅命中假候选路径的希沃白板");
                TestAssert.False(fakeProbe.HasHiteBoard, "假候选路径不存在鸿合白板时返回 HasHiteBoard=false");

                // 3. ViewerConfigLoader 加载旧 config.json 自动补齐 Standard、Large 往返及缩放系数纯函数
                string libRoot = Path.Combine(tempDir, "Library");
                string cfgDir = Path.Combine(libRoot, "_Config");
                Directory.CreateDirectory(cfgDir);
                string oldConfigPath = Path.Combine(cfgDir, "config.json");
                string oldConfigJson = "{\n  \"LibraryRoot\": \"" + libRoot.Replace("\\", "\\\\") + "\",\n  \"EnableDriveSweep\": true\n}";
                File.WriteAllText(oldConfigPath, oldConfigJson, new UTF8Encoding(false));

                ViewerConfiguration viewerLoaded = ViewerConfigLoader.Load(libRoot);
                TestAssert.Equal(AppConfig.FontScaleStandard, viewerLoaded.AppConfig.ViewerFontScale, "Viewer 加载旧 config.json 自动补齐 ViewerFontScale=Standard");

                viewerLoaded.AppConfig.ViewerFontScale = AppConfig.FontScaleLarge;
                TestAssert.True(ViewerConfigLoader.TrySaveConfigIfDirectoryExists(libRoot, viewerLoaded.AppConfig), "Viewer 保存 ViewerFontScale=Large 成功");
                ViewerConfiguration viewerReloaded = ViewerConfigLoader.Load(libRoot);
                TestAssert.Equal(AppConfig.FontScaleLarge, viewerReloaded.AppConfig.ViewerFontScale, "Viewer 重载后 Large 设置持久化保留");

                TestAssert.Equal(1.0f, FontManager.ResolveScaleFactor(AppConfig.FontScaleStandard), "缩放系数纯函数 Standard == 1.0f");
                TestAssert.Equal(1.25f, FontManager.ResolveScaleFactor(AppConfig.FontScaleLarge), "缩放系数纯函数 Large == 1.25f");
                TestAssert.Equal(1.0f, FontManager.ResolveScaleFactor(null), "缩放系数纯函数 null 安全回落 1.0f");
                TestAssert.Equal(20F, FontFamilyResolver.ScalePointSize(20F, 1.0f), "Standard 档字号一像素不改保持 20F");
                TestAssert.Equal(25F, FontFamilyResolver.ScalePointSize(20F, 1.25f), "Large 档字号统一乘 1.25 (20F -> 25F)");
                TestAssert.Equal(104, FontFamilyResolver.ScaleLogicalPx(104, 1.0f), "Standard 档列表行高一像素不改保持 104px");
                TestAssert.Equal(130, FontFamilyResolver.ScaleLogicalPx(104, 1.25f), "Large 档列表行高统一乘 1.25 (104 -> 130px)");
                TestAssert.Equal(AppConfig.FontScaleLarge, FontFamilyResolver.ToggleViewerFontScale(AppConfig.FontScaleStandard), "ToggleViewerFontScale Standard -> Large");
                TestAssert.Equal(AppConfig.FontScaleStandard, FontFamilyResolver.ToggleViewerFontScale(AppConfig.FontScaleLarge), "ToggleViewerFontScale Large -> Standard");
                TestAssert.Equal("字号：标准", FontFamilyResolver.FormatFontScaleToggleText(AppConfig.FontScaleStandard), "Standard 按钮文案为「字号：标准」");
                TestAssert.Equal("字号：大屏", FontFamilyResolver.FormatFontScaleToggleText(AppConfig.FontScaleLarge), "Large 按钮文案为「字号：大屏」");

                string prevScale = FontManager.CurrentUiScaleName;
                try
                {
                    FontManager.SetUiScale(AppConfig.FontScaleStandard);
                    TestAssert.Equal(1.0f, FontManager.UiScaleFactor, "FontManager 集中缩放系数 Standard 为 1.0f");
                    TestAssert.Equal(20F, FontManager.ScalePointSize(20F), "FontManager Standard 档字号 20F 不变");
                    TestAssert.Equal(104, FontManager.ScaleLogical(104), "FontManager Standard 档逻辑像素 104 不变");

                    FontManager.SetUiScale(AppConfig.FontScaleLarge);
                    TestAssert.Equal(1.25f, FontManager.UiScaleFactor, "FontManager 集中缩放系数 Large 为 1.25f");
                    TestAssert.Equal(25F, FontManager.ScalePointSize(20F), "FontManager Large 档字号 20F -> 25F");
                    TestAssert.Equal(130, FontManager.ScaleLogical(104), "FontManager Large 档逻辑像素 104 -> 130");
                }
                finally
                {
                    FontManager.SetUiScale(prevScale);
                }

                // 4. v1.5.2 侧边栏与主区布局：顶条仍无副标题，侧边栏设置与字号两枚药丸不重叠，最小窗宽叠加 Large 档无重叠
                TestAssert.True(
                    typeof(SlideDisplayHelper).GetField("HeaderBrandSubtitle", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static) == null,
                    "v1.5.2 顶栏仍不加副标题常量");
                TestAssert.True(
                    typeof(TopStripLayoutMetrics).GetField("SubtitleRect") == null,
                    "v1.5.2 主区顶条布局结构仍不含副标题区域");

                SidebarLayoutMetrics sidebar1080 = SidebarLayoutHelper.ComputeLayoutMetrics(
                    1080,
                    1.0f,
                    1.0f,
                    13,
                    52,
                    24,
                    54);
                TestAssert.True(
                    sidebar1080.BrandRect.Bottom <= sidebar1080.NavViewportRect.Top
                    && sidebar1080.NavViewportRect.Bottom <= sidebar1080.FooterRect.Top
                    && sidebar1080.SettingsButtonRect.Bottom < sidebar1080.FontLabelRect.Top
                    && sidebar1080.FontLabelRect.Bottom < sidebar1080.FontStandardRect.Top
                    && sidebar1080.FontStandardRect.Right < sidebar1080.FontLargeRect.Left,
                    "1080px 高屏下侧边栏品牌、可滚动导航与底部设置/字号两枚药丸排列正确无重叠");

                SidebarLayoutMetrics sidebar600Large = SidebarLayoutHelper.ComputeLayoutMetrics(
                    600,
                    1.0f,
                    1.25f,
                    13,
                    65,
                    30,
                    68);
                TestAssert.True(
                    sidebar600Large.BrandRect.Bottom <= sidebar600Large.NavViewportRect.Top
                    && sidebar600Large.NavViewportRect.Bottom <= sidebar600Large.FooterRect.Top
                    && sidebar600Large.FontStandardRect.Right < sidebar600Large.FontLargeRect.Left
                    && sidebar600Large.NavNeedsScroll,
                    "600px 最小窗高叠加 Large 档时侧边栏各要素不重叠且导航区正确触发滚动");

                // 5. 学科导航已迁入 SidebarPanel 可滚动容器，时间胶囊仍为 FlowLayoutPanel、WrapContents=true、12px 间距与自动换行校验
                FieldInfo navScrollField = typeof(SidebarPanel).GetField("_navScrollPanel", BindingFlags.Instance | BindingFlags.NonPublic);
                TestAssert.True(
                    navScrollField != null && typeof(Panel).IsAssignableFrom(navScrollField.FieldType),
                    "SidebarPanel._navScrollPanel 字段为可滚动 Panel 容器");

                FieldInfo timeFlowField = typeof(FilterStripPanel).GetField("_timeFlow", BindingFlags.Instance | BindingFlags.NonPublic);
                TestAssert.True(
                    timeFlowField != null && timeFlowField.FieldType == typeof(FlowLayoutPanel),
                    "FilterStripPanel._timeFlow 字段类型为 FlowLayoutPanel");

                TestAssert.Equal(12, FilterFlowLayoutHelper.ChipGapLogical, "学科胶囊间距规范为 12px");
                TestAssert.True(FilterFlowLayoutHelper.MinChipHeightLogical >= 50, "学科胶囊最小高度不低于现行定稿 50px");
                TestAssert.True(FilterFlowLayoutHelper.ChipFontSizePt >= 18F, "学科胶囊字号不低于现行定稿 18pt");

                // 验证多宽度自动换行计算无横向溢出与尾项裁切
                int[] sampleChipWidths = new[] { 98, 98, 98, 98, 98, 98, 98, 98, 98, 98, 168, 180 };
                WrappedFlowMetrics wideWrap = FilterFlowLayoutHelper.ComputeWrappedFlowMetrics(sampleChipWidths, 50, 1300, 12, 12);
                WrappedFlowMetrics narrowWrap = FilterFlowLayoutHelper.ComputeWrappedFlowMetrics(sampleChipWidths, 50, 560, 12, 12);
                TestAssert.True(narrowWrap.Rows > wideWrap.Rows, "较窄宽度下学科胶囊自动折成更多行");
                TestAssert.True(narrowWrap.TotalHeight > wideWrap.TotalHeight, "自动折行后容器总高度同步增长不截断");
                bool allInsideNarrow = true;
                for (int i = 0; i < sampleChipWidths.Length; i++)
                {
                    if (narrowWrap.ItemX[i] + sampleChipWidths[i] > 560)
                    {
                        allInsideNarrow = false;
                        break;
                    }
                }
                TestAssert.True(allInsideNarrow, "窄屏自动换行后所有胶囊均在容器宽度内不横向溢出");

                // 校验 FlowLayoutPanel 配置选项与属性结构（不触发无头 Linux X11 初始化）
                SubjectFlowOptions flowOpts = FilterFlowLayoutHelper.CreateSubjectFlowOptions();
                TestAssert.True(flowOpts.WrapContents, "学科胶囊容器配置 WrapContents == true");
                TestAssert.Equal(FlowDirection.LeftToRight, flowOpts.FlowDirection, "学科胶囊容器流向为 LeftToRight");
                PropertyInfo wrapProp = typeof(FlowLayoutPanel).GetProperty("WrapContents", BindingFlags.Instance | BindingFlags.Public);
                TestAssert.True(wrapProp != null && wrapProp.PropertyType == typeof(bool), "FlowLayoutPanel.WrapContents 属性可用且为 bool 类型");

                // 校验关键界面尺寸与字号不低于现行定稿下限（文件名>=20pt、按钮>=20pt、胶囊>=18pt、行高>=96px）
                FieldInfo minCardHField = typeof(SlideRow).GetField("MinCardHeightLogical", BindingFlags.Static | BindingFlags.NonPublic);
                int minCardH = minCardHField != null ? (int)minCardHField.GetRawConstantValue() : 0;
                TestAssert.True(minCardH >= 96, "SlideRow 行高不低于现行定稿 96px（当前 " + minCardH + "px）");
                TestAssert.True(FontManager.ScalePointSize(20F) >= 20F, "文件名与按钮字号不低于 20pt");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test15_V152SidebarLayoutAndTodayNew()
        {
            // 1. 「今日新增」纯函数语义：日期（FileTime.Date == now.Date）判定、跨学科汇总计数与正交过滤
            var now = new DateTime(2026, 11, 30, 19, 30, 0);
            var todayMorning = new SlideItem
            {
                FileName = "1130_二次函数图像.pptx",
                Subject = "数学",
                FileTime = new DateTime(2026, 11, 30, 8, 5, 0),
                IsAnswer = false
            };
            var todayMidnight = new SlideItem
            {
                FileName = "1130_牛顿定律参考答案.pdf",
                Subject = "物理",
                FileTime = new DateTime(2026, 11, 30, 0, 0, 0),
                IsAnswer = true
            };
            var todayLateNight = new SlideItem
            {
                FileName = "1130_定语从句讲评.docx",
                Subject = "英语",
                FileTime = new DateTime(2026, 11, 30, 23, 59, 59),
                IsAnswer = true
            };
            var yesterdayEnd = new SlideItem
            {
                FileName = "1129_全等三角形.pptx",
                Subject = "数学",
                FileTime = new DateTime(2026, 11, 29, 23, 59, 59),
                IsAnswer = false
            };
            var lastMonthSlide = new SlideItem
            {
                FileName = "1028_古诗鉴赏答案.pdf",
                Subject = "语文",
                FileTime = new DateTime(2026, 10, 28, 14, 0, 0),
                IsAnswer = true
            };
            var tomorrowSlide = new SlideItem
            {
                FileName = "1201_预习导学.pptx",
                Subject = ClassifierEngine.UnclassifiedSubject,
                FileTime = new DateTime(2026, 12, 1, 0, 0, 0),
                IsAnswer = false
            };

            TestAssert.Equal("今日新增", SlideQueryHelper.TodayNewLabel, "今日新增视图常量为「今日新增」");
            TestAssert.False(SlideQueryHelper.IsTodayNew(null, now), "null 课件项不计入今日新增");
            TestAssert.True(SlideQueryHelper.IsTodayNew(todayMidnight, now), "本地今天 00:00:00 计入今日新增");
            TestAssert.True(SlideQueryHelper.IsTodayNew(todayMorning, now), "本地今天 08:05:00 计入今日新增");
            TestAssert.True(SlideQueryHelper.IsTodayNew(todayLateNight, now), "本地今天 23:59:59 计入今日新增");
            TestAssert.False(SlideQueryHelper.IsTodayNew(yesterdayEnd, now), "昨天 23:59:59 排除出今日新增");
            TestAssert.False(SlideQueryHelper.IsTodayNew(tomorrowSlide, now), "明天 00:00:00 排除出今日新增");

            var allItems = new List<SlideItem>
            {
                todayMorning,
                todayMidnight,
                todayLateNight,
                yesterdayEnd,
                lastMonthSlide,
                tomorrowSlide
            };

            // 1a. 今日新增计数：跨学科汇总、不依赖时间/答案/搜索筛选项
            TestAssert.Equal(3, SlideQueryHelper.CountTodayNew(allItems, now), "CountTodayNew 跨学科汇总今天共有 3 份课件");
            TestAssert.Equal(0, SlideQueryHelper.CountTodayNew(new List<SlideItem>(), now), "空集合 CountTodayNew 返回 0");
            TestAssert.Equal(0, SlideQueryHelper.CountTodayNew(null, now), "null 集合 CountTodayNew 返回 0");
            TestAssert.Equal(0, SlideQueryHelper.CountTodayNew(new List<SlideItem> { yesterdayEnd, lastMonthSlide }, now), "无今日课件时 CountTodayNew 返回 0");

            // 1b. 今日新增视图过滤：跨学科汇总且与学科视图互斥（忽略传入 subject 参数）
            List<SlideItem> todayAll = SlideQueryHelper.Filter(
                allItems,
                "数学",
                TimeRangeFilter.All,
                false,
                now,
                null,
                true);
            TestAssert.Equal(3, todayAll.Count, "今日新增视图跨学科返回全部 3 份今日课件（不受学科参数限制）");

            // 1c. 与时间范围（近3天 / 近7天 / 本月 / 全部）正交叠加
            List<SlideItem> todayLast3 = SlideQueryHelper.Filter(allItems, SlideQueryHelper.AllSubjectsLabel, TimeRangeFilter.Last3Days, false, now, null, true);
            List<SlideItem> todayLast7 = SlideQueryHelper.Filter(allItems, SlideQueryHelper.AllSubjectsLabel, TimeRangeFilter.Last7Days, false, now, null, true);
            List<SlideItem> todayMonth = SlideQueryHelper.Filter(allItems, SlideQueryHelper.AllSubjectsLabel, TimeRangeFilter.ThisMonth, false, now, null, true);
            TestAssert.Equal(3, todayLast3.Count, "今日新增 × 近3天 返回 3 份（昨天排除）");
            TestAssert.Equal(3, todayLast7.Count, "今日新增 × 近7天 返回 3 份（昨天排除）");
            TestAssert.Equal(3, todayMonth.Count, "今日新增 × 本月 返回 3 份");

            // 1d. 与仅看答案 & 搜索关键词正交叠加
            List<SlideItem> todayAnswer = SlideQueryHelper.Filter(allItems, SlideQueryHelper.AllSubjectsLabel, TimeRangeFilter.All, true, now, null, true);
            TestAssert.Equal(2, todayAnswer.Count, "今日新增 × 仅看答案 返回物理与英语 2 份答案课件");

            List<SlideItem> todayAnswerSearch = SlideQueryHelper.Filter(allItems, SlideQueryHelper.AllSubjectsLabel, TimeRangeFilter.Last3Days, true, now, "牛顿", true);
            TestAssert.Equal(1, todayAnswerSearch.Count, "今日新增 × 近3天 × 仅看答案 × 关键词「牛顿」命中 1 份");
            TestAssert.Equal("1130_牛顿定律参考答案.pdf", todayAnswerSearch[0].FileName, "今日新增组合过滤命中正确文件");

            // 1e. 空集及退出今日新增视图切回学科互斥
            List<SlideItem> todayEmptySearch = SlideQueryHelper.Filter(allItems, SlideQueryHelper.AllSubjectsLabel, TimeRangeFilter.All, false, now, "不存在的关键字", true);
            TestAssert.Equal(0, todayEmptySearch.Count, "今日新增叠加无匹配关键字安全返回空集");

            List<SlideItem> noTodayItems = SlideQueryHelper.Filter(new List<SlideItem> { yesterdayEnd, lastMonthSlide }, SlideQueryHelper.AllSubjectsLabel, TimeRangeFilter.All, false, now, null, true);
            TestAssert.Equal(0, noTodayItems.Count, "库内无今日课件时今日新增视图返回空集");

            List<SlideItem> backToMath = SlideQueryHelper.Filter(allItems, "数学", TimeRangeFilter.All, false, now, null, false);
            TestAssert.Equal(2, backToMath.Count, "退出今日新增切回「数学」恢复数学全部 2 份（含昨天）");

            // 2. 文案与数字格式化纯函数校验
            TestAssert.Equal(" · 共找到 24 个课件", SlideDisplayHelper.FormatTopStripCountText(24), "顶条结果数量文案格式正确");
            TestAssert.Equal(" · 共找到 0 个课件", SlideDisplayHelper.FormatTopStripCountText(-5), "顶条结果数量负数安全钳制为 0");
            TestAssert.Equal("今日新增 3 份", SlideDisplayHelper.FormatTodayNewCountText(3), "底部「今日新增 3 份」文案格式正确");
            TestAssert.Equal("今日新增 0 份", SlideDisplayHelper.FormatTodayNewCountText(-1), "底部今日新增数量负数安全钳制为 0");

            // 3. 侧边栏与按钮字号/布局规范校验（逻辑宽 300、导航项高 72、按钮 >= 20pt、字号档与 DPI 缩放）
            TestAssert.Equal(300, SidebarLayoutHelper.SidebarWidthLogical, "侧边栏逻辑宽度定稿为 300px");
            TestAssert.Equal(72, SidebarLayoutHelper.NavItemHeightLogical, "侧边栏导航项逻辑高度为 72px");
            TestAssert.True(SidebarLayoutHelper.NavFontSizePt >= 20F, "侧边栏导航按钮字号 >= 20pt");
            TestAssert.True(SidebarLayoutHelper.SettingsButtonFontSizePt >= 20F, "侧边栏设置按钮字号 >= 20pt");
            TestAssert.True(SidebarLayoutHelper.FontScaleButtonFontSizePt >= 20F, "侧边栏字号切换按钮字号 >= 20pt");
            TestAssert.True(BottomBarLayoutHelper.TodayLinkFontSizePt >= 20F, "底部今日新增快捷入口字号 >= 20pt");

            SidebarLayoutMetrics sideCompact = SidebarLayoutHelper.ComputeLayoutMetrics(1080, 1.0f, 1.0f, 3, 52, 24, 54);
            TestAssert.Equal(300, sideCompact.SidebarWidth, "100% DPI 标准档下侧边栏宽度为 300px");
            TestAssert.False(sideCompact.NavNeedsScroll, "仅 3 项导航时无需滚动");

            SidebarLayoutMetrics sideLarge200 = SidebarLayoutHelper.ComputeLayoutMetrics(2160, 2.0f, 1.25f, 13, 130, 60, 135);
            TestAssert.Equal(750, sideLarge200.SidebarWidth, "200% DPI + Large 1.25x 下侧边栏宽度等比放大至 750px");
            TestAssert.True(sideLarge200.BrandRect.Bottom <= sideLarge200.NavViewportRect.Top, "200% DPI + Large 下品牌区不压盖导航区");
            TestAssert.True(sideLarge200.NavViewportRect.Bottom <= sideLarge200.FooterRect.Top, "200% DPI + Large 下导航区不溢出到底部固定区");

            // 4. 底部操作栏与搜索框红线校验（高 116、搜索框高 76、v1.5.3 暖纸课堂 2px 墨色描边、无发光）
            TestAssert.Equal(116, BottomBarLayoutHelper.HeightLogical, "底部操作栏逻辑高度为 116px");
            TestAssert.Equal(76, SearchBoxControl.MinHeightLogical, "底部搜索框逻辑高度为 76px");
            TestAssert.Equal(2.0f, SearchBoxControl.BorderWidthLogical, "底部搜索框描边厚度为 2px");
            TestAssert.True(
                typeof(SearchBoxControl).GetField("HaloMarginLogical", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public) == null,
                "搜索框无发光外圈 HaloMarginLogical");
            ThemeManager.ApplyTheme(AppConfig.SkinThemeWarmPaper);
            try
            {
                TestAssert.Equal("#FFFDF8", FormatHex(ColorHelper.SearchPillBackground), "WarmPaper 下搜索框白纸填充色为 #FFFDF8");
                TestAssert.Equal("#EFEBE0", FormatHex(ColorHelper.SidebarBackground), "WarmPaper 下侧边栏暖米灰底色为 #EFEBE0");
                TestAssert.Equal("#E3DDCC", FormatHex(ColorHelper.SidebarDivider), "WarmPaper 下侧边栏分隔线颜色为 #E3DDCC");
                TestAssert.Equal("#1F1E1B", FormatHex(ColorHelper.BrandTitleColor), "WarmPaper 下品牌主色为墨黑 #1F1E1B");

                ThemeManager.ApplyTheme(AppConfig.SkinThemeTeal);
                TestAssert.Equal("#F2FAF9", FormatHex(ColorHelper.SearchPillBackground), "Teal 下搜索框浅青填充色为 #F2FAF9");
                TestAssert.Equal("#F7FAFA", FormatHex(ColorHelper.SidebarBackground), "Teal 下侧边栏浅灰白底色为 #F7FAFA");
                TestAssert.Equal("#E3ECEC", FormatHex(ColorHelper.SidebarDivider), "Teal 下侧边栏分隔线颜色为 #E3ECEC");
                TestAssert.Equal("#0B7D7B", FormatHex(ColorHelper.BrandTitleColor), "Teal 下品牌主色为深蓝绿 #0B7D7B");
            }
            finally
            {
                ThemeManager.ApplyTheme(AppConfig.DefaultSkinTheme);
            }

            BottomBarLayoutMetrics bottomWide = BottomBarLayoutHelper.ComputeLayoutMetrics(1620, 1.0f, 1.0f, 76, 180, 46);
            TestAssert.Equal(116, bottomWide.TotalHeight, "100% DPI 标准档下底部操作栏总高为 116px");
            TestAssert.True(bottomWide.SearchBoxRect.Height >= 76, "底部药丸搜索框高度 >= 76px");
            TestAssert.True(bottomWide.SearchBoxRect.Right < bottomWide.TodayLinkRect.Left, "1920px 宽屏下搜索框与今日新增提示左右无重叠");

            BottomBarLayoutMetrics bottomNarrowLarge = BottomBarLayoutHelper.ComputeLayoutMetrics(465, 1.0f, 1.25f, 95, 225, 58);
            TestAssert.True(bottomNarrowLarge.SearchBoxRect.Right < bottomNarrowLarge.TodayLinkRect.Left, "840px 最小窗宽叠加 Large 档时底部搜索框与今日新增提示仍不重叠");
        }

        private static void Test16_V153WarmPaperSkin()
        {
            string prevSkin = ThemeManager.Current.Name;
            ThemeManager.ApplyTheme(AppConfig.SkinThemeWarmPaper);
            try
            {
            // 1. 暖纸课堂核心配色常量（纸面/侧栏/白纸卡/墨黑/次要暖灰/陶土橙/描边/时钟/开关/横幅/徽章）
            TestAssert.Equal("#F7F4EC", FormatHex(ColorHelper.PageBackground), "主背景纸面色为 #F7F4EC");
            TestAssert.Equal("#EFEBE0", FormatHex(ColorHelper.SidebarBackground), "侧边栏暖米灰底色为 #EFEBE0");
            TestAssert.Equal("#FFFDF8", FormatHex(ColorHelper.SurfaceBackground), "卡片/列表行/输入框白纸底为 #FFFDF8");
            TestAssert.Equal("#F7F4EC", FormatHex(ColorHelper.HeaderBackground), "顶条底色与主背景一致为 #F7F4EC");
            TestAssert.Equal("#FFFDF8", FormatHex(ColorHelper.CardBackground), "列表行卡片底色为 #FFFDF8");
            TestAssert.Equal("#FFFDF8", FormatHex(ColorHelper.SearchBoxBackground), "搜索框底色为 #FFFDF8");

            TestAssert.Equal("#1F1E1B", FormatHex(ColorHelper.InkBlack), "墨黑主色为 #1F1E1B");
            TestAssert.Equal("#1F1E1B", FormatHex(ColorHelper.PrimaryText), "主文字墨色为 #1F1E1B");
            TestAssert.Equal("#1F1E1B", FormatHex(ColorHelper.SearchBoxBorder), "搜索框默认墨色描边为 #1F1E1B");
            TestAssert.Equal("#6B6559", FormatHex(ColorHelper.SecondaryText), "次要文字暖灰为 #6B6559");

            TestAssert.Equal("#C96442", FormatHex(ColorHelper.AccentClay), "陶土橙强调色为 #C96442");
            TestAssert.Equal("#B2553A", FormatHex(ColorHelper.AccentClayDark), "陶土橙按下深色为 #B2553A");
            TestAssert.Equal("#F3E4DC", FormatHex(ColorHelper.AccentClayLight), "陶土浅底为 #F3E4DC");
            TestAssert.Equal("#C96442", FormatHex(ColorHelper.SearchBoxFocusBorder), "搜索框聚焦描边为陶土橙 #C96442");
            TestAssert.Equal("#C96442", FormatHex(ColorHelper.AnswerBadgeBackground), "答案徽章底色为陶土橙 #C96442");
            TestAssert.Equal("#FFFFFF", FormatHex(ColorHelper.AnswerBadgeText), "答案徽章文字为白字 #FFFFFF");

            TestAssert.Equal("#E3DDCC", FormatHex(ColorHelper.BorderColor), "卡片细边为 #E3DDCC");
            TestAssert.Equal("#E3DDCC", FormatHex(ColorHelper.CardBorder), "列表卡片细边为 #E3DDCC");
            TestAssert.Equal("#E3DDCC", FormatHex(ColorHelper.TopStripDivider), "顶条分隔线为 #E3DDCC");
            TestAssert.Equal("#EFEBE0", FormatHex(ColorHelper.ClockBoxBackground), "只读时钟框底色保持 #EFEBE0");
            TestAssert.Equal("#A79E88", FormatHex(ColorHelper.ClockBoxBorder), "时钟框细描边为 #A79E88");
            TestAssert.Equal("#D8D2C2", FormatHex(ColorHelper.SwitchOffTrack), "开关关闭轨底色为 #D8D2C2");

            TestAssert.Equal("#DCEAE8", FormatHex(ColorHelper.SubjectBadgeBackground), "学科徽章浅底为 #DCEAE8");
            TestAssert.Equal("#2F6F6A", FormatHex(ColorHelper.SubjectBadgeText), "学科徽章文字色为 #2F6F6A");
            TestAssert.Equal("#9DBEBA", FormatHex(ColorHelper.SubjectBadgeBorder), "学科徽章细描边为 #9DBEBA");
            TestAssert.Equal("#9DBEBA", SubjectColorPalette.ResolveBadgeBorderHex("数学"), "SubjectColorPalette 学科徽章边框为 #9DBEBA");

            TestAssert.Equal("#5A7D5A", FormatHex(ColorHelper.SuccessColor), "成功苔绿色为 #5A7D5A");
            TestAssert.Equal("#EAF0E6", FormatHex(ColorHelper.SuccessBackground), "成功横幅浅苔绿底为 #EAF0E6");
            TestAssert.Equal("#B2503F", FormatHex(ColorHelper.ErrorColor), "失败砖红色为 #B2503F");
            TestAssert.Equal("#F5E6E1", FormatHex(ColorHelper.ErrorBackground), "失败横幅砖红浅底为 #F5E6E1");

            TestAssert.Equal("#D97B4F", FormatHex(ColorHelper.FormatTagPptBackground), "PPT 色块颜色为 #D97B4F");
            TestAssert.Equal("#FFFFFF", FormatHex(ColorHelper.FormatTagPptColor), "PPT 色块内文字为白字 #FFFFFF");
            TestAssert.Equal("#5B6B7A", FormatHex(ColorHelper.FormatTagPdfBackground), "PDF 色块颜色为 #5B6B7A");
            TestAssert.Equal("#FFFFFF", FormatHex(ColorHelper.FormatTagPdfColor), "PDF 色块内文字为白字 #FFFFFF");
            TestAssert.Equal("#736C60", FormatHex(ColorHelper.FormatTagOtherBackground), "其余类型色块降饱和暖灰褐为 #736C60");
            TestAssert.Equal("#FFFFFF", FormatHex(ColorHelper.FormatTagOtherColor), "其余类型色块内文字为白字 #FFFFFF");

            // 2. 全面圆角矩形形状常量校验（圆角半径约 7–16px，全面退出全药丸形）
            TestAssert.Equal(16, SearchBoxControl.CornerRadiusLogical, "搜索框改为 16px 圆角矩形（不再为高度一半全药丸）");
            TestAssert.True(SearchBoxControl.CornerRadiusLogical < SearchBoxControl.MinHeightLogical / 2, "搜索框圆角严格小于半高");
            TestAssert.Equal(12, SidebarLayoutHelper.NavCornerRadiusLogical, "侧边栏导航项圆角为 12px");
            TestAssert.Equal(8, SidebarLayoutHelper.NavBadgeCornerRadiusLogical, "今日新增角标圆角为 8px");
            TestAssert.Equal(14, SidebarLayoutHelper.SettingsCornerRadiusLogical, "设置按钮圆角为 14px");
            TestAssert.Equal(12, SidebarLayoutHelper.FontScaleContainerCornerRadiusLogical, "字号分段外框圆角为 12px");
            TestAssert.Equal(9, SidebarLayoutHelper.FontScaleCornerRadiusLogical, "字号分段选项圆角为 9px");
            TestAssert.Equal(12, FilterFlowLayoutHelper.ChipCornerRadiusLogical, "筛选片圆角为 12px");
            TestAssert.Equal(12, SlideRow.ActionButtonCornerRadiusLogical, "列表行内三按钮圆角为 12px");
            TestAssert.Equal(7, SlideRow.BadgeCornerRadiusLogical, "列表行徽章圆角为 7px");
            TestAssert.Equal(10, ToggleSwitchControl.TrackCornerRadiusLogical, "开关滑轨圆角为 10px");
            TestAssert.Equal(7, ToggleSwitchControl.KnobCornerRadiusLogical, "开关方角滑块圆角为 7px");
            TestAssert.Equal(14, MainTopStripPanel.ClockCornerRadiusLogical, "时钟框圆角为 14px");
            TestAssert.Equal(12, HintBarPanel.CornerRadiusLogical, "底部提示条圆角为 12px");
            TestAssert.Equal(12, CapsuleButton.DefaultCornerRadiusLogical, "CapsuleButton 默认圆角为 12px");

            // 3. 衬线字体栈（"Georgia", "Times New Roman", "SimSun", "宋体", serif）选择与缩放校验
            TestAssert.Equal(4, FontFamilyResolver.SerifFontStack.Length, "SerifFontStack 包含 4 个优先衬线族");
            TestAssert.Equal("Georgia", FontFamilyResolver.SerifFontStack[0], "SerifFontStack 第 1 优先为 Georgia");
            TestAssert.Equal("Times New Roman", FontFamilyResolver.SerifFontStack[1], "SerifFontStack 第 2 优先为 Times New Roman");
            TestAssert.Equal("SimSun", FontFamilyResolver.SerifFontStack[2], "SerifFontStack 第 3 优先为 SimSun");
            TestAssert.Equal("宋体", FontFamilyResolver.SerifFontStack[3], "SerifFontStack 第 4 优先为 宋体");

            TestAssert.Equal(
                "Georgia",
                FontFamilyResolver.ResolveSerifFamilyName(new[] { "宋体", "SimSun", "Times New Roman", "Georgia" }),
                "全字栈齐全时按顺序优先命中 Georgia");
            TestAssert.Equal(
                "Times New Roman",
                FontFamilyResolver.ResolveSerifFamilyName(new[] { "宋体", "SimSun", "Times New Roman" }),
                "缺 Georgia 时顺延命中 Times New Roman");
            TestAssert.Equal(
                "SimSun",
                FontFamilyResolver.ResolveSerifFamilyName(new[] { "宋体", "SimSun", "Microsoft YaHei UI" }),
                "缺西文衬线时顺延命中 SimSun");
            TestAssert.Equal(
                "宋体",
                FontFamilyResolver.ResolveSerifFamilyName(new[] { "宋体", "Arial" }),
                "仅存在中文字体名「宋体」时命中 宋体");
            TestAssert.Equal(
                "georgia",
                FontFamilyResolver.ResolveSerifFamilyName(new[] { "georgia", "simsun" }),
                "衬线族名匹配大小写不敏感");
            TestAssert.True(
                FontFamilyResolver.ResolveSerifFamilyName(new[] { "DejaVu Sans", "Liberation Serif" }) == null,
                "字栈全部缺失时返回 null 以回退系统默认 serif");
            TestAssert.True(
                FontFamilyResolver.ResolveSerifFamilyName(null) == null,
                "null 字体列表安全返回 null 回退系统默认 serif");

            string prevScale = FontManager.CurrentUiScaleName;
            try
            {
                FontManager.SetUiScale(AppConfig.FontScaleStandard);
                using (Font stdSerif = FontManager.CreateSerifFont(20F, FontStyle.Bold))
                {
                    TestAssert.True(stdSerif != null, "Standard 档下成功创建衬线字体对象");
                    TestAssert.Equal(20F, stdSerif.SizeInPoints, "Standard 档衬线字号保持 20pt");
                }

                FontManager.SetUiScale(AppConfig.FontScaleLarge);
                using (Font largeSerif = FontManager.CreateSerifFont(20F, FontStyle.Bold))
                {
                    TestAssert.True(largeSerif != null, "Large 档下成功创建衬线字体对象");
                    TestAssert.Equal(25F, largeSerif.SizeInPoints, "Large 档衬线字号按 1.25x 放大至 25pt");
                }
            }
            finally
            {
                FontManager.SetUiScale(prevScale);
            }
            }
            finally
            {
                ThemeManager.ApplyTheme(prevSkin);
            }
        }

        private static void Test17_V16PartAIndexCacheAndVirtualList()
        {
            string tempDir = CreateTempSubDir("viewer_test17_v16_parta");
            try
            {
                // 1. LibraryScanner.LoadFromIndexOrScan 启动读索引、缺失/损坏/版本不符重建与 ReconcileIndex 增量核对
                string libRoot = Path.Combine(tempDir, "Library");
                Directory.CreateDirectory(libRoot);
                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(Path.Combine(libRoot, "_Config"));

                string mathDir = Path.Combine(libRoot, "数学", "2026-11");
                string physDir = Path.Combine(libRoot, "物理", "2026-11");
                Directory.CreateDirectory(mathDir);
                Directory.CreateDirectory(physDir);

                string slideA = Path.Combine(mathDir, "1120_二次函数.pptx");
                string slideB = Path.Combine(physDir, "1128_牛顿定律参考答案.pdf");
                WriteDummyFile(slideA, 1024, 0x11);
                WriteDummyFile(slideB, 2048, 0x22);
                File.SetLastWriteTime(slideA, new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Local));
                File.SetLastWriteTime(slideB, new DateTime(2026, 11, 28, 15, 0, 0, DateTimeKind.Local));

                bool usedCache;
                List<SlideItem> firstLoad = LibraryScanner.LoadFromIndexOrScan(libRoot, loaded.Config, loaded.Rules, out usedCache);
                TestAssert.False(usedCache, "首次无索引时 LoadFromIndexOrScan 扫描磁盘并重建索引");
                TestAssert.Equal(2, firstLoad.Count, "首次加载扫出 2 份课件");
                TestAssert.True(File.Exists(LibraryIndexManager.GetIndexPath(libRoot)), "首次重建后已生成 _Config/library-index.json");

                // 再次加载应直接命中索引
                List<SlideItem> secondLoad = LibraryScanner.LoadFromIndexOrScan(libRoot, loaded.Config, loaded.Rules, out usedCache);
                TestAssert.True(usedCache, "二次加载命中 _Config/library-index.json 缓存");
                TestAssert.Equal(2, secondLoad.Count, "命中缓存返回 2 份课件");

                // 损坏索引注入：写坏 JSON 后仍不报错不漏课件，自动静默全量重建
                string indexPath = LibraryIndexManager.GetIndexPath(libRoot);
                File.WriteAllText(indexPath, "{CORRUPT_INDEX!!!", new UTF8Encoding(false));
                List<SlideItem> afterCorrupt = LibraryScanner.LoadFromIndexOrScan(libRoot, loaded.Config, loaded.Rules, out usedCache);
                TestAssert.False(usedCache, "索引损坏时自动退回全量扫描");
                TestAssert.Equal(2, afterCorrupt.Count, "索引损坏重建后绝不漏课件（仍为 2 份）");
                TestAssert.True(LibraryIndexManager.TryLoadSlideItems(libRoot, loaded.Config) != null, "损坏索引已静默重写为有效索引");

                // 版本不符注入：version=99 触发静默重建
                File.WriteAllText(indexPath, "{\"version\": 99, \"entries\": []}", new UTF8Encoding(false));
                List<SlideItem> afterVersionMismatch = LibraryScanner.LoadFromIndexOrScan(libRoot, loaded.Config, loaded.Rules, out usedCache);
                TestAssert.False(usedCache, "索引版本不符时自动退回全量扫描");
                TestAssert.Equal(2, afterVersionMismatch.Count, "索引版本不符重建后完整恢复 2 份课件");

                // 增量核对：磁盘新增 slideC 且删除 slideA，验证 ReconcileIndex 同步磁盘事实源
                string slideC = Path.Combine(mathDir, "1201_导数压轴.pptx");
                WriteDummyFile(slideC, 4096, 0x33);
                File.SetLastWriteTime(slideC, new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Local));
                File.Delete(slideA);

                bool updated;
                List<SlideItem> reconciled = LibraryScanner.ReconcileIndex(libRoot, loaded.Config, loaded.Rules, out updated);
                TestAssert.True(updated, "磁盘增删变化时 ReconcileIndex 更新索引");
                TestAssert.Equal(2, reconciled.Count, "增量核对后结果仍为 2 份（删 A 增 C）");
                TestAssert.True(reconciled.Exists(x => x.FileName == "1201_导数压轴.pptx"), "增量核对纳入新课件 slideC");
                TestAssert.False(reconciled.Exists(x => x.FileName == "1120_二次函数.pptx"), "增量核对剔除已删课件 slideA");

                // 2. 取消 300 行上限与溢出提示页脚 + 搜索防抖 200ms 常量校验
                TestAssert.True(
                    typeof(MainForm).GetField("MaxRenderedRows", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public) == null,
                    "已取消 MainForm.MaxRenderedRows (300 行上限)");
                TestAssert.True(
                    typeof(MainForm).GetField("_overflowFooterLabel", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) == null,
                    "已取消 MainForm._overflowFooterLabel 溢出提示页脚");
                TestAssert.Equal(200, VirtualListLayoutHelper.SearchDebounceIntervalMs, "搜索输入防抖间隔为 200ms");

                // 3. 列表虚拟化可见范围与大列表 (>32767px) 滚动条参数纯函数校验
                VisibleRowRange emptyRange = VirtualListLayoutHelper.ComputeVisibleRange(0, 118, 20, 0, 800, 4);
                TestAssert.Equal(0, emptyRange.VisibleCount, "空列表可见行数为 0");
                TestAssert.Equal(0, emptyRange.TotalListHeight, "空列表总高为 0");

                VisibleRowRange topRange = VirtualListLayoutHelper.ComputeVisibleRange(2000, 118, 20, 0, 800, 4);
                TestAssert.Equal(0, topRange.StartIndex, "2000 行顶部视图起始索引为 0");
                TestAssert.True(topRange.VisibleCount > 0 && topRange.VisibleCount <= 16, "2000 行顶部仅创建可视区+缓冲行（actual=" + topRange.VisibleCount + "）");
                TestAssert.Equal(236000, topRange.TotalListHeight, "2000 行总逻辑列表高为 236000px（不再截断 300 行）");

                VisibleRowRange midRange = VirtualListLayoutHelper.ComputeVisibleRange(2000, 118, 20, 118020, 800, 4);
                TestAssert.Equal(996, midRange.StartIndex, "滚动至第 1000 行时含 4 行上缓冲起始索引为 996");
                TestAssert.Equal(1011, midRange.EndIndex, "滚动至第 1000 行时含 4 行下缓冲结束索引为 1011");
                TestAssert.Equal(15, midRange.VisibleCount, "中部可视区+上下缓冲合计仅 15 行控件");

                VisibleRowRange bottomRange = VirtualListLayoutHelper.ComputeVisibleRange(2000, 118, 20, 236000, 800, 4);
                TestAssert.Equal(2000, bottomRange.EndIndex, "滚动到底部时精确对齐末尾第 2000 项");
                TestAssert.True(bottomRange.VisibleCount <= 12, "底部视图保持 O(1) 常量级行数");

                VirtualScrollBarMetrics shortSb = VirtualListLayoutHelper.ComputeScrollBarMetrics(500, 800, 100, 59);
                TestAssert.False(shortSb.ShowScrollBar, "内容不超过视口高度时隐藏滚动条");
                TestAssert.Equal(0, shortSb.ClampedOffsetY, "无需滚动时偏移归零");

                VirtualScrollBarMetrics hugeSb = VirtualListLayoutHelper.ComputeScrollBarMetrics(236120, 800, 999999, 59);
                TestAssert.True(hugeSb.ShowScrollBar, "超长列表 (>32767px) 显示滚动条");
                TestAssert.Equal(235320, hugeSb.MaxScrollY, "MaxScrollY 精确等于总高减视口高 (236120 - 800)");
                TestAssert.Equal(235320, hugeSb.ClampedOffsetY, "超界滚动偏移正确钳制到 MaxScrollY");
                TestAssert.Equal(hugeSb.MaxScrollY, hugeSb.Maximum - hugeSb.LargeChange + 1, "WinForms VScrollBar Maximum - LargeChange + 1 精确可达 MaxScrollY");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test18_V16PartBAutoRefreshTodayArchivedAtAndBatch()
        {
            string tempDir = CreateTempSubDir("viewer_test18_v16_partb");
            try
            {
                var now = new DateTime(2026, 12, 1, 20, 0, 0, DateTimeKind.Local);

                // 1. 今日新增判定改用索引 archivedAt，并保留 FileTime 降级
                var oldFileArchivedToday = new SlideItem
                {
                    FileName = "1115_陈年旧课件.pptx",
                    Subject = "数学",
                    FileTime = new DateTime(2026, 11, 15, 9, 0, 0, DateTimeKind.Local),
                    ArchivedAt = new DateTime(2026, 12, 1, 14, 30, 0, DateTimeKind.Local)
                };
                var editedTodayArchivedYesterday = new SlideItem
                {
                    FileName = "1128_昨日归档今日编辑.pptx",
                    Subject = "物理",
                    FileTime = new DateTime(2026, 12, 1, 18, 0, 0, DateTimeKind.Local),
                    ArchivedAt = new DateTime(2026, 11, 30, 18, 0, 0, DateTimeKind.Local)
                };
                var noIndexFallbackToday = new SlideItem
                {
                    FileName = "1201_无索引降级.pptx",
                    Subject = "化学",
                    FileTime = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Local),
                    ArchivedAt = DateTime.MinValue
                };

                TestAssert.True(SlideQueryHelper.IsTodayNew(oldFileArchivedToday, now), "文件修改时间为半月前但今日入库(archivedAt=今天)判定为今日新增");
                TestAssert.False(SlideQueryHelper.IsTodayNew(editedTodayArchivedYesterday, now), "昨日入库今日编辑修改不误判为今日新增");
                TestAssert.True(SlideQueryHelper.IsTodayNew(noIndexFallbackToday, now), "索引不可用(archivedAt=MinValue)时降级按 FileTime 判定今日新增");

                var mixedTodayList = new List<SlideItem> { oldFileArchivedToday, editedTodayArchivedYesterday, noIndexFallbackToday };
                TestAssert.Equal(2, SlideQueryHelper.CountTodayNew(mixedTodayList, now), "CountTodayNew 与侧边栏/底栏计数统一为 2");

                List<SlideItem> todayLast3 = SlideQueryHelper.Filter(
                    mixedTodayList,
                    SlideQueryHelper.AllSubjectsLabel,
                    TimeRangeFilter.Last3Days,
                    false,
                    now,
                    null,
                    true);
                TestAssert.Equal(2, todayLast3.Count, "今日新增视图叠加默认近3天筛选保留老文件今日入库条目");

                // 2. LibraryWatcher 过滤、防抖 1 秒事件风暴合并与自身变化抑制
                string libRoot = Path.Combine(tempDir, "Library");
                Directory.CreateDirectory(Path.Combine(libRoot, "_Config"));
                var watcherCfg = new AppConfig { LibraryRoot = libRoot };

                TestAssert.True(LibraryWatcher.ShouldIgnorePath(libRoot, Path.Combine(libRoot, "_Config", "library-index.json"), watcherCfg), "LibraryWatcher 忽略 _Config/library-index.json");
                TestAssert.True(LibraryWatcher.ShouldIgnorePath(libRoot, Path.Combine(libRoot, "数学", "2026-12", "foo.pptx.abcd.part"), watcherCfg), "LibraryWatcher 忽略 .part 临时文件");
                TestAssert.True(LibraryWatcher.ShouldIgnorePath(libRoot, Path.Combine(libRoot, "数学", "2026-12", "~$正在编辑.pptx"), watcherCfg), "LibraryWatcher 忽略 ~$ 临时锁文件");
                TestAssert.True(LibraryWatcher.ShouldIgnorePath(libRoot, Path.Combine(libRoot, "数学", "2026-12", "readme.txt"), watcherCfg), "LibraryWatcher 忽略非白名单 .txt");
                TestAssert.False(LibraryWatcher.ShouldIgnorePath(libRoot, Path.Combine(libRoot, "数学", "2026-12", "1201_导数.pptx"), watcherCfg), "LibraryWatcher 放行库内白名单课件");

                using (var libWatcher = new LibraryWatcher())
                {
                    libWatcher.ConfigureAndStart(libRoot, watcherCfg);
                    int refreshEvents = 0;
                    libWatcher.ChangesDetected += (s, e) => refreshEvents++;

                    string selfFile = Path.Combine(libRoot, "物理", "2026-12", "1201_自改科.pptx");
                    libWatcher.MarkSelfPaths(selfFile);
                    TestAssert.False(libWatcher.RecordIncomingEvent(selfFile, null, DateTime.UtcNow), "自身归档/改科标记路径在抑制窗口内不二次触发刷新");

                    DateTime t0 = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
                    string incomingA = Path.Combine(libRoot, "数学", "2026-12", "1201_风暴1.pptx");
                    string incomingB = Path.Combine(libRoot, "数学", "2026-12", "1201_风暴2.pptx");
                    TestAssert.True(libWatcher.RecordIncomingEvent(incomingA, null, t0), "新课件入库事件记录成功");
                    TestAssert.True(libWatcher.RecordIncomingEvent(incomingB, null, t0.AddMilliseconds(300)), "300ms 后第二个事件合并进同一防抖窗口");
                    TestAssert.False(libWatcher.FlushIfDue(t0.AddMilliseconds(900)), "未满 1 秒防抖期不提前触发刷新");
                    TestAssert.True(libWatcher.FlushIfDue(t0.AddMilliseconds(1350)), "静默超 1 秒后合并触发一次刷新");
                    TestAssert.Equal(1, refreshEvents, "多次事件风暴最终仅合并为 1 次 ChangesDetected 回调");
                }

                // 3. 多选触控区 >= 48px、批量改科逐份计数、批量放映计数及自适应防重叠布局
                TestAssert.True(SlideRow.SelectionTouchZoneWidthLogical >= 48, "SlideRow 左侧复选框触控区逻辑宽度 >= 48px");
                Rectangle touch100 = SlideRow.ComputeSelectionTouchBounds(new Rectangle(1, 1, 800, 104), 1.0f, 1.0f);
                TestAssert.True(touch100.Width >= 48 && touch100.Height >= 48, "100% DPI 下复选框实际触控区 >= 48x48px");
                TestAssert.Equal("已选 3 份", SlideDisplayHelper.FormatBatchSelectedCountText(3), "底部批量栏计数文案格式为「已选 3 份」");
                TestAssert.Equal("已选 0 份", SlideDisplayHelper.FormatBatchSelectedCountText(-2), "负数选中数安全钳制为「已选 0 份」");

                // 批量改科逐份执行与失败计数
                string mathMonth = Path.Combine(libRoot, "数学", "2026-12");
                Directory.CreateDirectory(mathMonth);
                string b1 = Path.Combine(mathMonth, "1201_批量1.pptx");
                string b2 = Path.Combine(mathMonth, "1201_批量2.pptx");
                string bMissing = Path.Combine(mathMonth, "1201_不存在.pptx");
                WriteDummyFile(b1, 512, 0x11);
                WriteDummyFile(b2, 512, 0x22);

                var batchItems = new List<SlideItem>
                {
                    new SlideItem { FullPath = b1, FileName = "1201_批量1.pptx", Subject = "数学", SizeBytes = 512, FileTime = now },
                    new SlideItem { FullPath = b2, FileName = "1201_批量2.pptx", Subject = "数学", SizeBytes = 512, FileTime = now },
                    new SlideItem { FullPath = bMissing, FileName = "1201_不存在.pptx", Subject = "数学", SizeBytes = 512, FileTime = now }
                };
                BatchReclassifyResult batchReclassify = ReclassifyHelper.MoveSlidesToSubject(batchItems, libRoot, "物理");
                TestAssert.Equal(3, batchReclassify.TotalCount, "批量改科总计处理 3 份");
                TestAssert.Equal(2, batchReclassify.SucceededCount, "批量改科成功 2 份");
                TestAssert.Equal(1, batchReclassify.FailedCount, "批量改科缺失文件失败计数 1 份");
                TestAssert.True(File.Exists(Path.Combine(libRoot, "物理", "2026-12", "1201_批量1.pptx")), "批量改科文件 1 已移入物理目录");
                TestAssert.True(File.Exists(Path.Combine(libRoot, "物理", "2026-12", "1201_批量2.pptx")), "批量改科文件 2 已移入物理目录");
                TestAssert.True(batchReclassify.StatusMessage.Contains("成功 2 份") && batchReclassify.StatusMessage.Contains("失败 1 份"), "批量改科汇总提示含成功与失败计数");

                // 批量放映逐份路由与失败计数
                int launchIndex = 0;
                BatchLaunchResult batchLaunch = SlideLauncher.LaunchSlideshowBatchCore(
                    batchItems,
                    path =>
                    {
                        launchIndex++;
                        return launchIndex == 2
                            ? new LaunchResult { Success = false, ErrorMessage = "未找到希沃白板" }
                            : new LaunchResult { Success = true, MethodUsed = LaunchMethod.WpsSlideshow };
                    });
                TestAssert.Equal(3, batchLaunch.TotalCount, "批量放映总计处理 3 份");
                TestAssert.Equal(2, batchLaunch.SucceededCount, "批量放映成功 2 份");
                TestAssert.Equal(1, batchLaunch.FailedCount, "批量放映失败 1 份");
                TestAssert.True(batchLaunch.StatusMessage.Contains("失败 1 份") && batchLaunch.StatusMessage.Contains("未找到希沃白板"), "批量放映失败计数与提示信息准确");

                // 筛选行多选按钮与底部批量条字号/无重叠校验
                TestAssert.True(FilterFlowLayoutHelper.MultiSelectFontSizePt >= 20F, "筛选行多选按钮字号 >= 20pt");
                TestAssert.True(BatchActionBarLayoutHelper.ButtonFontSizePt >= 20F, "底部批量操作栏按钮字号 >= 20pt");

                FilterStripLayoutMetrics fsWide = FilterFlowLayoutHelper.ComputeStripLayoutMetrics(1620, 1.0f, 1.0f, new[] { 90, 90, 80, 80 }, 50, 100, 50, 180, 32, 68, 38);
                TestAssert.False(fsWide.TwoRowLayout, "1920 宽屏筛选行保持单行排列");
                TestAssert.True(fsWide.TimeFlowRect.Right < fsWide.MultiSelectRect.Left, "宽屏筛选行时间胶囊与多选按钮无重叠");
                TestAssert.True(fsWide.MultiSelectRect.Right < fsWide.AnswerLabelRect.Left, "宽屏多选按钮与答案标签无重叠");

                FilterStripLayoutMetrics fsNarrowLarge = FilterFlowLayoutHelper.ComputeStripLayoutMetrics(465, 1.0f, 1.25f, new[] { 112, 112, 100, 100 }, 62, 125, 62, 225, 40, 85, 48);
                TestAssert.True(fsNarrowLarge.TwoRowLayout, "840px+Large 窄屏筛选行自动折成两行防挤占");
                TestAssert.True(fsNarrowLarge.TimeFlowRect.Bottom <= fsNarrowLarge.MultiSelectRect.Top, "窄屏两行模式下时间胶囊与第二行按钮不重叠");
                TestAssert.True(fsNarrowLarge.MultiSelectRect.Right <= fsNarrowLarge.AnswerLabelRect.Left, "窄屏第二行多选按钮与仅看答案不重叠");

                BatchActionBarLayoutMetrics bbWide = BatchActionBarLayoutHelper.ComputeLayoutMetrics(1620, 1.0f, 1.0f, 120, 34, 130, 140, 130, 52);
                TestAssert.False(bbWide.TwoRowLayout, "宽屏底部批量操作条单行排列");
                TestAssert.True(bbWide.CountLabelRect.Right < bbWide.ReclassifyButtonRect.Left, "宽屏计数与批量按钮不重叠");
                TestAssert.True(bbWide.ReclassifyButtonRect.Right < bbWide.LaunchButtonRect.Left && bbWide.LaunchButtonRect.Right < bbWide.CancelButtonRect.Left, "宽屏三个批量按钮水平依次排布无重叠");

                BatchActionBarLayoutMetrics bbNarrowLarge = BatchActionBarLayoutHelper.ComputeLayoutMetrics(465, 1.0f, 1.25f, 150, 42, 155, 165, 140, 65);
                TestAssert.True(bbNarrowLarge.TwoRowLayout, "840px+Large 窄屏底部批量操作条自动两行排布");
                TestAssert.True(bbNarrowLarge.CountLabelRect.Bottom <= bbNarrowLarge.ReclassifyButtonRect.Top, "窄屏计数行与按钮行无纵向压盖");
                TestAssert.True(bbNarrowLarge.ReclassifyButtonRect.Right <= bbNarrowLarge.LaunchButtonRect.Left && bbNarrowLarge.LaunchButtonRect.Right <= bbNarrowLarge.CancelButtonRect.Left, "窄屏三个批量按钮水平无重叠");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test19_V16PartCPreviewDialogBannerAndUndo()
        {
            string tempDir = CreateTempSubDir("v16_partc_viewer");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string cfgDir = Path.Combine(libRoot, "_Config");
                string srcDrive = Path.Combine(tempDir, "DriveD");
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(srcDrive);

                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(cfgDir);
                loaded.Config.LibraryRoot = libRoot;
                loaded.Config.DriveSweepConfirmed = false;
                ConfigManager.SaveAppConfig(cfgDir, loaded.Config);

                string candidate1 = Path.Combine(srcDrive, "高二化学平衡专题.pptx");
                string candidateMissing = Path.Combine(srcDrive, "已消失物理.pptx");
                WriteDummyFile(candidate1, 1024, 0x21);

                var now = new DateTime(2026, 12, 1, 15, 0, 0);
                DriveSweepPreviewManager.SavePreview(
                    libRoot,
                    new List<DriveSweepPreviewEntry>
                    {
                        new DriveSweepPreviewEntry { SourcePath = candidate1, Subject = "化学", SizeBytes = 1024 },
                        new DriveSweepPreviewEntry { SourcePath = candidateMissing, Subject = "物理", SizeBytes = 512 }
                    },
                    now);

                // 1. 引导横幅显示条件与文案格式化，以及预览对话框学科汇总文案
                DriveSweepPreviewDocument doc = DriveSweepPreviewManager.TryLoadPreview(libRoot);
                TestAssert.True(DriveSweepBannerPanel.ShouldShowBanner(loaded.Config, doc), "未确认且存在待确认项时 ShouldShowBanner 返回 true");
                TestAssert.Equal("全盘扫描找到 2 份课件待确认", DriveSweepBannerPanel.FormatBannerMessage(doc.Items.Count), "顶部引导横幅文案格式正确");
                string summaryText = DriveSweepPreviewDialog.BuildSubjectSummaryText(doc);
                TestAssert.True(summaryText.Contains("化学 × 1") && summaryText.Contains("物理 × 1"), "预览分组汇总按学科统计人数与大小");

                // 2. 点击「暂不」忽略但不搬运、保持 DriveSweepConfirmed=false
                TestAssert.True(DriveSweepPreviewManager.DismissPreview(libRoot), "点击「暂不」记录 DismissPreview 成功");
                DriveSweepPreviewDocument dismissedDoc = DriveSweepPreviewManager.TryLoadPreview(libRoot);
                TestAssert.False(DriveSweepBannerPanel.ShouldShowBanner(loaded.Config, dismissedDoc), "暂不忽略后 ShouldShowBanner 返回 false");
                TestAssert.True(File.Exists(candidate1), "点击「暂不」不搬运任何文件");
                TestAssert.False(ConfigManager.LoadOrCreateDefaults(cfgDir).Config.DriveSweepConfirmed, "点击「暂不」保持 DriveSweepConfirmed=false");

                // 3. 重新扫描生成未忽略预览并点击「确认搬运」
                DriveSweepPreviewManager.SavePreview(
                    libRoot,
                    new List<DriveSweepPreviewEntry>
                    {
                        new DriveSweepPreviewEntry { SourcePath = candidate1, Subject = "化学", SizeBytes = 1024 },
                        new DriveSweepPreviewEntry { SourcePath = candidateMissing, Subject = "物理", SizeBytes = 512 }
                    },
                    now);
                DriveSweepPreviewDocument activeDoc = DriveSweepPreviewManager.TryLoadPreview(libRoot);
                TestAssert.True(DriveSweepBannerPanel.ShouldShowBanner(loaded.Config, activeDoc), "恢复待确认列表后横幅重新可显示");

                DriveSweepConfirmResult confirmRes = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    libRoot,
                    loaded.Config,
                    loaded.Rules,
                    now);
                TestAssert.Equal(1, confirmRes.MovedCount, "确认搬运成功移动 1 份仍存在课件");
                TestAssert.Equal(1, confirmRes.SkippedMissingCount, "已消失文件安全跳过");
                TestAssert.False(DriveSweepBannerPanel.ShouldShowBanner(loaded.Config, DriveSweepPreviewManager.TryLoadPreview(libRoot)), "确认搬运后横幅条件为 false");
                TestAssert.False(File.Exists(candidate1), "原路径文件已安全移入课件库");
                TestAssert.False(ConfigManager.LoadOrCreateDefaults(cfgDir).Config.DriveSweepConfirmed, "确认搬运后保持 DriveSweepConfirmed=false（不再开启静默全盘自动搬运）");

                // 4. SettingsDialog 撤销行描述与撤销执行（将刚搬运的文件还原至 DriveD）
                string beforeUndoDesc = SettingsDialog.BuildUndoRowDescription(libRoot);
                TestAssert.True(beforeUndoDesc.Contains("高二化学平衡专题.pptx"), "设置弹窗撤销行展示最近归档文件名");

                UndoArchiveResult dialogUndoRes = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.True(dialogUndoRes.Success, "撤销最近归档成功还原文件");
                TestAssert.True(File.Exists(candidate1), "撤销后课件还原至原路径 DriveD");
                TestAssert.Equal("暂无可撤销的最近归档记录", SettingsDialog.BuildUndoRowDescription(libRoot), "日志清空后撤销行显示暂无可撤销记录");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test20_V16PartDSwitchableDualThemes()
        {
            string initialTheme = ThemeManager.Current.Name;
            try
            {
                // 1. 默认启用的蓝绿风格（v1.5.2）全部核心色值、几何形态与无衬线字栈
                ThemeManager.ApplyTheme(AppConfig.SkinThemeTeal);
                TestAssert.True(ThemeManager.IsTeal, "默认皮肤激活 Teal (蓝绿)");
                TestAssert.False(ThemeManager.IsWarmPaper, "Teal 模式下 IsWarmPaper 为 false");
                TestAssert.Equal("蓝绿", ThemeManager.Current.DisplayName, "Teal 中文显示名为 蓝绿");
                TestAssert.Equal("#F3F6F8", FormatHex(ColorHelper.PageBackground), "Teal 主背景色为 #F3F6F8");
                TestAssert.Equal("#F7FAFA", FormatHex(ColorHelper.SidebarBackground), "Teal 侧边栏底色为 #F7FAFA");
                TestAssert.Equal("#FFFFFF", FormatHex(ColorHelper.SurfaceBackground), "Teal 卡片/内容区底色为 #FFFFFF");
                TestAssert.Equal("#FFFFFF", FormatHex(ColorHelper.HeaderBackground), "Teal 顶条底色为 #FFFFFF");
                TestAssert.Equal("#0EA5A3", FormatHex(ColorHelper.AccentClay), "Teal 主强调色为 #0EA5A3");
                TestAssert.Equal("#0B8683", FormatHex(ColorHelper.AccentClayDark), "Teal 深青色为 #0B8683");
                TestAssert.Equal("#E3FBF9", FormatHex(ColorHelper.AccentClayLight), "Teal 浅青底色为 #E3FBF9");
                TestAssert.Equal("#0EA5A3", FormatHex(ColorHelper.SearchBoxBorder), "Teal 搜索框描边色为 #0EA5A3");
                TestAssert.Equal("#0EA5A3", FormatHex(ColorHelper.SearchBoxFocusBorder), "Teal 搜索框聚焦保持 #0EA5A3 不跳转");
                TestAssert.Equal(3.0f, ThemeManager.Current.SearchBoxBorderWidthLogical, "Teal 搜索框描边厚度为 3px");
                TestAssert.Equal(Color.Transparent, ColorHelper.ClockBoxBorder, "Teal 时钟框无描边");
                TestAssert.Equal("#0B8683", FormatHex(ThemeManager.Current.ClockTimeTextColor), "Teal 时钟数字为 #0B8683");
                TestAssert.Equal("#FF6B4A", FormatHex(ThemeManager.Current.SwitchOnTrack), "Teal 开关开启轨为珊瑚橙 #FF6B4A");
                TestAssert.Equal("#FF6B4A", FormatHex(ThemeManager.Current.ChipSelectedFill), "Teal 选中时间胶囊为珊瑚橙 #FF6B4A");
                TestAssert.Equal("#FFE8E1", FormatHex(ColorHelper.AnswerBadgeBackground), "Teal 答案标签为 #FFE8E1");
                TestAssert.Equal("#FF6B4A", FormatHex(ColorHelper.AnswerBadgeText), "Teal 答案文字为 #FF6B4A");
                TestAssert.True(ThemeManager.Current.UsePillGeometry, "Teal 使用全药丸几何形态");
                TestAssert.False(ThemeManager.Current.UseSerifForHeadings, "Teal 标题使用无衬线字体");
                TestAssert.False(ThemeManager.Current.ShowFontScaleContainerBorder, "Teal 字号外框无黑边（两颗独立药丸）");

                using (Font tealHeading = FontManager.CreateHeadingFont(20F, FontStyle.Bold))
                {
                    ThemeManager.ApplyTheme(AppConfig.SkinThemeWarmPaper);
                    using (Font warmHeading = FontManager.CreateHeadingFont(20F, FontStyle.Bold))
                    {
                        TestAssert.True(ThemeManager.IsWarmPaper, "ApplyTheme(WarmPaper) 切换为暖纸课堂");
                        TestAssert.False(ThemeManager.Current.UsePillGeometry, "WarmPaper 切换为固定圆角矩形");
                        TestAssert.True(ThemeManager.Current.UseSerifForHeadings, "WarmPaper 切换为衬线标题");
                        TestAssert.True(ThemeManager.Current.ShowFontScaleContainerBorder, "WarmPaper 字号切换开启外框");
                        TestAssert.Equal("#F7F4EC", FormatHex(ColorHelper.PageBackground), "切至 WarmPaper 后主背景为 #F7F4EC");
                        TestAssert.True(warmHeading != null && tealHeading != null, "双皮肤标题字体均正常创建");
                    }
                }

                // 2. 切回 Teal 验证零残留
                ThemeManager.ApplyTheme(AppConfig.SkinThemeTeal);
                TestAssert.Equal("#F3F6F8", FormatHex(ColorHelper.PageBackground), "切回 Teal 后主背景恢复 #F3F6F8");
                TestAssert.Equal("#0EA5A3", FormatHex(ColorHelper.SearchBoxBorder), "切回 Teal 后搜索框描边恢复 #0EA5A3");

                // 3. MainFormViewState 换皮快照保持：学科、今日新增、时间筛选、仅看答案、搜索关键字、多选及滚动位置
                var snapshot = new MainFormViewState
                {
                    SelectedSubject = "物理",
                    TodayNewSelected = false,
                    SelectedRange = TimeRangeFilter.Last7Days,
                    AnswerOnly = true,
                    SearchKeyword = "动量守恒",
                    MultiSelectMode = true,
                    SelectedPaths = new List<string> { @"D:\班级课件库\物理\2026-12\1201_动量.pptx" },
                    ScrollOffsetY = 480
                };
                MainFormViewState cloned = snapshot.Clone();
                TestAssert.Equal("物理", cloned.SelectedSubject, "换皮快照保留选中学科");
                TestAssert.Equal(TimeRangeFilter.Last7Days, cloned.SelectedRange, "换皮快照保留时间筛选范围");
                TestAssert.True(cloned.AnswerOnly, "换皮快照保留仅看答案开关");
                TestAssert.Equal("动量守恒", cloned.SearchKeyword, "换皮快照保留搜索关键字");
                TestAssert.True(cloned.MultiSelectMode && cloned.SelectedPaths.Count == 1, "换皮快照保留多选模式及勾选列表");
                TestAssert.Equal(480, cloned.ScrollOffsetY, "换皮快照保留列表滚动位置");
            }
            finally
            {
                ThemeManager.ApplyTheme(initialTheme);
            }
        }

        private static void Test21_V16Addendum2ManualButtonAndRenamedShortcut()
        {
            // 1. 使用说明 PDF 路径拼装纯函数校验
            TestAssert.Equal("SlideKeeper-使用说明.pdf", SlideLauncher.ManualPdfFileName, "使用说明 PDF 文件名常量正确");
            TestAssert.Equal(
                @"D:\SlideKeeper\SlideKeeper-使用说明.pdf",
                SlideLauncher.ResolveManualPdfPath(@"D:\SlideKeeper"),
                "Windows 无尾斜杠基目录拼装 SlideKeeper-使用说明.pdf 正确");
            TestAssert.Equal(
                @"D:\SlideKeeper\SlideKeeper-使用说明.pdf",
                SlideLauncher.ResolveManualPdfPath(@"D:\SlideKeeper\"),
                "Windows 带尾斜杠基目录拼装 SlideKeeper-使用说明.pdf 不出现双斜杠");
            TestAssert.Equal(
                @"D:\SlideKeeper-使用说明.pdf",
                SlideLauncher.ResolveManualPdfPath(@"D:\"),
                "Windows 盘符根目录拼装 SlideKeeper-使用说明.pdf 正确");
            TestAssert.Equal(
                "/opt/slidekeeper/SlideKeeper-使用说明.pdf",
                SlideLauncher.ResolveManualPdfPath("/opt/slidekeeper/"),
                "Unix 路径拼装 SlideKeeper-使用说明.pdf 正确");
            TestAssert.Equal(
                string.Empty,
                SlideLauncher.ResolveManualPdfPath("   "),
                "空白基目录安全返回空串");

            // 2. OpenManualPdfCore 可注入委托分支测试（存在成功 / 缺文件失败 / ShellOpen 失败或抛异常）
            string openedManualPath = null;
            int shellCallCount = 0;
            SlideLauncher.ShellOpenHandler captureShellOk = (string p, out string err) =>
            {
                shellCallCount++;
                openedManualPath = p;
                err = string.Empty;
                return true;
            };
            SlideLauncher.ShellOpenHandler failShell = (string p, out string err) =>
            {
                shellCallCount++;
                err = "No PDF viewer installed";
                return false;
            };
            SlideLauncher.ShellOpenHandler throwShell = (string p, out string err) =>
            {
                shellCallCount++;
                throw new InvalidOperationException("模拟 ShellExecute 失败");
            };

            LaunchResult missingInjected = SlideLauncher.OpenManualPdfCore(@"D:\SlideKeeper", _ => false, captureShellOk);
            TestAssert.False(missingInjected.Success, "缺使用说明文件时 OpenManualPdfCore 返回 Success=false");
            TestAssert.Equal(0, shellCallCount, "缺文件时不调用 ShellOpen");
            TestAssert.Equal(SlideLauncher.MissingManualErrorMessage, missingInjected.ErrorMessage, "缺文件返回明确中文提示（供顶部横幅展示）");

            LaunchResult emptyDirResult = SlideLauncher.OpenManualPdfCore("  ", _ => true, captureShellOk);
            TestAssert.False(emptyDirResult.Success, "基目录为空时安全走失败分支不崩溃");
            TestAssert.Equal(0, shellCallCount, "基目录为空时不调用 ShellOpen");

            LaunchResult okManual = SlideLauncher.OpenManualPdfCore(@"D:\SlideKeeper\", p => string.Equals(p, @"D:\SlideKeeper\SlideKeeper-使用说明.pdf", StringComparison.Ordinal), captureShellOk);
            TestAssert.True(okManual.Success, "使用说明 PDF 存在且 ShellOpen 成功时返回 Success=true");
            TestAssert.Equal(LaunchMethod.ShellOpen, okManual.MethodUsed, "打开使用说明 PDF 走 ShellOpen");
            TestAssert.Equal(@"D:\SlideKeeper\SlideKeeper-使用说明.pdf", openedManualPath, "ShellOpen 接收到正确拼装的使用说明路径");
            TestAssert.Equal(1, shellCallCount, "ShellOpen 恰好被调用 1 次");

            LaunchResult shellFailManual = SlideLauncher.OpenManualPdfCore(@"D:\SlideKeeper", _ => true, failShell);
            TestAssert.False(shellFailManual.Success, "ShellOpen 返回 false 时走失败分支");
            TestAssert.True(shellFailManual.ErrorMessage.Contains("无法打开使用说明") && shellFailManual.ErrorMessage.Contains("PDF"), "ShellOpen 失败返回含 PDF 阅读器提示的中文文案");

            LaunchResult shellThrowManual = SlideLauncher.OpenManualPdfCore(@"D:\SlideKeeper", _ => true, throwShell);
            TestAssert.False(shellThrowManual.Success, "ShellOpen 抛异常时安全捕获并返回 Success=false");
            TestAssert.True(shellThrowManual.ErrorMessage.Contains("无法打开使用说明"), "ShellOpen 异常时保留中文提示不崩溃");

            // 真实临时目录缺文件测试
            string tempDir = CreateTempSubDir("viewer_test21_manual");
            try
            {
                LaunchResult missingReal = SlideLauncher.OpenManualPdf(tempDir);
                TestAssert.False(missingReal.Success, "真实空目录下 OpenManualPdf 缺文件安全走失败分支");
                TestAssert.Equal(SlideLauncher.MissingManualErrorMessage, missingReal.ErrorMessage, "真实空目录返回「使用说明文件不见了，请联系管理员」");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }

            // 3. 侧边栏「使用说明」按钮字号下限、布局防重叠（标准/大屏/200% DPI）及双皮肤样式
            TestAssert.True(SidebarLayoutHelper.ManualButtonFontSizePt >= 20F, "使用说明按钮字号下限 >= 20pt 与既有按钮一致");
            TestAssert.Equal(SidebarLayoutHelper.SettingsButtonFontSizePt, SidebarLayoutHelper.ManualButtonFontSizePt, "使用说明按钮与设置按钮基础字号一致");

            SidebarLayoutMetrics manual1080 = SidebarLayoutHelper.ComputeLayoutMetrics(1080, 1.0f, 1.0f, 13, 52, 52, 24, 54);
            TestAssert.True(manual1080.SettingsButtonRect.Bottom < manual1080.ManualButtonRect.Top, "1080p 下设置按钮与使用说明按钮纵向不重叠");
            TestAssert.True(manual1080.ManualButtonRect.Bottom < manual1080.FontLabelRect.Top, "1080p 下使用说明按钮与字号标签纵向不重叠");
            TestAssert.Equal(manual1080.SettingsButtonRect.Width, manual1080.ManualButtonRect.Width, "使用说明按钮与设置按钮同宽对齐");
            TestAssert.Equal(manual1080.SettingsButtonRect.Left, manual1080.ManualButtonRect.Left, "使用说明按钮与设置按钮左对齐");
            TestAssert.True(manual1080.ManualButtonRect.Height >= 52, "100% DPI 下使用说明按钮高度 >= 52px");

            SidebarLayoutMetrics manual600Large = SidebarLayoutHelper.ComputeLayoutMetrics(600, 1.0f, 1.25f, 13, 65, 65, 30, 68);
            TestAssert.True(
                manual600Large.BrandRect.Bottom <= manual600Large.NavViewportRect.Top
                && manual600Large.NavViewportRect.Bottom <= manual600Large.FooterRect.Top
                && manual600Large.SettingsButtonRect.Bottom < manual600Large.ManualButtonRect.Top
                && manual600Large.ManualButtonRect.Bottom < manual600Large.FontLabelRect.Top
                && manual600Large.NavNeedsScroll,
                "600px 最小窗高 + 大屏 1.25x 下新增使用说明按钮后所有区段不重叠且导航可滚动");

            SidebarLayoutMetrics manual2160Large = SidebarLayoutHelper.ComputeLayoutMetrics(2160, 2.0f, 1.25f, 13, 130, 130, 60, 135);
            TestAssert.True(manual2160Large.ManualButtonRect.Height >= 130 && manual2160Large.ManualButtonRect.Bottom < manual2160Large.FontLabelRect.Top, "200% DPI + 大屏下使用说明按钮等比放大且无重叠");

            // 双皮肤颜色与几何形态校验
            TestAssert.True(AppTheme.Teal.UsePillGeometry && AppTheme.Teal.ManualCornerRadiusLogical == 26, "Teal 皮肤下使用说明按钮为全药丸风格");
            TestAssert.True(
                AppTheme.Teal.ManualButtonFill != Color.Empty
                && AppTheme.Teal.ManualButtonBorder != Color.Empty
                && AppTheme.Teal.ManualButtonText != Color.Empty
                && AppTheme.Teal.ManualButtonFill != AppTheme.Teal.ManualButtonText,
                "Teal 皮肤下使用说明按钮填充、描边与文字对比色齐全");

            TestAssert.True(!AppTheme.WarmPaper.UsePillGeometry && AppTheme.WarmPaper.ManualCornerRadiusLogical == 14, "WarmPaper 皮肤下使用说明按钮为 14px 圆角矩形");
            TestAssert.True(
                AppTheme.WarmPaper.ManualButtonFill != Color.Empty
                && AppTheme.WarmPaper.ManualButtonBorder != Color.Empty
                && AppTheme.WarmPaper.ManualButtonText != Color.Empty
                && AppTheme.WarmPaper.ManualButtonFill != AppTheme.WarmPaper.ManualButtonText,
                "WarmPaper 皮肤下使用说明按钮填充、描边与文字对比色齐全");

            // 反射确认 SidebarPanel 暴露 _manualButton 与 ManualClicked（无头安全，不触发 X11）
            FieldInfo manualBtnField = typeof(SidebarPanel).GetField("_manualButton", BindingFlags.Instance | BindingFlags.NonPublic);
            EventInfo manualClickedEvent = typeof(SidebarPanel).GetEvent("ManualClicked", BindingFlags.Instance | BindingFlags.Public);
            TestAssert.True(manualBtnField != null && manualBtnField.FieldType == typeof(CapsuleButton), "SidebarPanel 包含 CapsuleButton 类型的 _manualButton");
            TestAssert.True(manualClickedEvent != null, "SidebarPanel 声明公开事件 ManualClicked");

            // 4. Viewer 侧快捷方式改名常量一致校验
            TestAssert.Equal("课件管家.lnk", ShortcutHelper.ShortcutFileName, "Viewer 侧快捷方式文件名常量已更新为 课件管家.lnk");
            TestAssert.Equal("SlideKeeper.lnk", ShortcutHelper.LegacyShortcutFileName, "Viewer 侧旧名兼容常量为 SlideKeeper.lnk");
        }

        private static void Test22_V161AsyncDriveSweepConfirmRunner()
        {
            string tempDir = CreateTempSubDir("v161_async_confirm");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string cfgDir = Path.Combine(libRoot, "_Config");
                string srcDrive = Path.Combine(tempDir, "DriveD");
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(srcDrive);

                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(cfgDir);
                loaded.Config.LibraryRoot = libRoot;
                loaded.Config.DriveSweepConfirmed = false;
                ConfigManager.SaveAppConfig(cfgDir, loaded.Config);

                string candidate1 = Path.Combine(srcDrive, "高二化学平衡专题.pptx");
                string candidateMissing = Path.Combine(srcDrive, "已消失物理.pptx");
                WriteDummyFile(candidate1, 1024, 0x31);

                var now = new DateTime(2026, 12, 1, 21, 30, 0);
                DriveSweepPreviewManager.SavePreview(
                    libRoot,
                    new List<DriveSweepPreviewEntry>
                    {
                        new DriveSweepPreviewEntry { SourcePath = candidate1, Subject = "化学", SizeBytes = 1024 },
                        new DriveSweepPreviewEntry { SourcePath = candidateMissing, Subject = "物理", SizeBytes = 512 }
                    },
                    now);

                // 1. 可注入后台执行器 + UI 封送器验证异步提交、防重入与状态回调刷新
                var submittedWork = new Queue<Action>();
                var uiMarshaledWork = new Queue<Action>();
                var busyStates = new List<bool>();
                DriveSweepConfirmResult completedResult = null;
                Exception completedError = null;
                int callbackThreadId = -1;
                int callerThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;

                var runner = new DriveSweepConfirmationRunner(
                    work =>
                    {
                        submittedWork.Enqueue(work);
                        return true;
                    },
                    uiWork => uiMarshaledWork.Enqueue(uiWork));

                bool started = runner.StartAsync(
                    () => DriveSweepPreviewManager.ExecuteConfirmedPreview(libRoot, loaded.Config, loaded.Rules, now),
                    busy => busyStates.Add(busy),
                    (res, err) =>
                    {
                        callbackThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;
                        completedResult = res;
                        completedError = err;
                    });

                TestAssert.True(started, "StartAsync 成功提交后台任务并返回 true");
                TestAssert.Equal(1, submittedWork.Count, "确认流程已提交给后台执行器队列而非同步阻塞");
                TestAssert.True(runner.IsRunning, "后台执行完成前 IsRunning 为 true");
                TestAssert.Equal(1, busyStates.Count, "启动时立即通知 UI 进入忙态");
                TestAssert.True(busyStates[0], "首次状态回调为 busy=true（禁用横幅并显示正在整理）");
                TestAssert.True(File.Exists(candidate1), "提交后台尚未运行前文件尚未搬运（证明未在 UI 线程同步执行）");
                TestAssert.Equal(0, uiMarshaledWork.Count, "后台未完成前尚未触发 UI 完成回调");

                // 防重入：执行期间再次触发被拒绝
                bool reentrantStarted = runner.StartAsync(
                    () => new DriveSweepConfirmResult(),
                    busy => busyStates.Add(busy),
                    (res, err) => { });
                TestAssert.False(reentrantStarted, "后台整理进行中再次触发 StartAsync 防重入返回 false");
                TestAssert.Equal(1, submittedWork.Count, "防重入拒绝后未新增后台任务");

                // 在真实后台线程池线程运行提交的工作项
                Action bgWork = submittedWork.Dequeue();
                using (var bgDone = new System.Threading.ManualResetEventSlim(false))
                {
                    int workerThreadId = -1;
                    System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                    {
                        workerThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;
                        bgWork();
                        bgDone.Set();
                    });

                    TestAssert.True(bgDone.Wait(5000), "后台确认任务在线程池顺利执行完成");
                    TestAssert.True(workerThreadId != callerThreadId, "实际在非调用线程的后台线程完成 ExecuteConfirmedPreview");
                }

                TestAssert.False(runner.IsRunning, "后台工作完成后 IsRunning 重置为 false");
                TestAssert.False(File.Exists(candidate1), "后台工作已完成文件安全移入课件库");
                TestAssert.Equal(1, uiMarshaledWork.Count, "后台完成后通过 BeginInvoke/封送器向 UI 线程投递 1 个完成回调");

                // 在 UI 线程执行封送回来的回调，刷新列表与横幅状态
                uiMarshaledWork.Dequeue()();
                TestAssert.Equal(callerThreadId, callbackThreadId, "完成回调被封送回 UI 调用线程执行");
                TestAssert.Equal(2, busyStates.Count, "完成回调前先恢复 UI 非忙态");
                TestAssert.False(busyStates[1], "完成阶段状态回调为 busy=false");
                TestAssert.True(completedError == null, "正常确认无异常");
                TestAssert.True(completedResult != null && completedResult.Completed, "既有 DriveSweepConfirmResult.Completed 语义不变");
                TestAssert.Equal(1, completedResult.MovedCount, "既有 MovedCount == 1 断言保持");
                TestAssert.Equal(1, completedResult.SkippedMissingCount, "既有 SkippedMissingCount == 1 断言保持");
                TestAssert.False(ConfigManager.LoadOrCreateDefaults(cfgDir).Config.DriveSweepConfirmed, "确认后配置保持 DriveSweepConfirmed=false");
                TestAssert.True(DriveSweepPreviewManager.TryLoadPreview(libRoot) == null, "确认后已清理预览文件");

                // 2. 后台抛异常分支：重置 IsRunning、恢复 UI 忙态并透传异常给 UI 完成回调
                busyStates.Clear();
                completedResult = null;
                completedError = null;
                var immediateRunner = new DriveSweepConfirmationRunner(
                    work => { work(); return true; },
                    uiWork => uiWork());

                bool errStarted = immediateRunner.StartAsync(
                    () => { throw new InvalidOperationException("模拟后台失败"); },
                    busy => busyStates.Add(busy),
                    (res, err) =>
                    {
                        completedResult = res;
                        completedError = err;
                    });
                TestAssert.True(errStarted, "异常用例后台提交成功");
                TestAssert.False(immediateRunner.IsRunning, "后台抛异常后 IsRunning 安全复位为 false");
                TestAssert.Equal(2, busyStates.Count, "异常后仍触发 true -> false 完整 UI 状态恢复");
                TestAssert.True(busyStates[0] && !busyStates[1], "异常后禁用状态正确解除");
                TestAssert.True(completedError is InvalidOperationException && completedResult == null, "异常完整回传 UI 回调以便展示错误横幅");

                // 3. 反射核对 MainForm / DriveSweepBannerPanel / DriveSweepPreviewDialog 异步改造接口完整存在（无头安全）
                FieldInfo runnerField = typeof(MainForm).GetField("_driveSweepConfirmRunner", BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo setOrganizingMethod = typeof(DriveSweepBannerPanel).GetMethod("SetOrganizingState", BindingFlags.Instance | BindingFlags.Public);
                PropertyInfo isOrganizingProp = typeof(DriveSweepBannerPanel).GetProperty("IsOrganizing", BindingFlags.Instance | BindingFlags.Public);
                MethodInfo setProcessingMethod = typeof(DriveSweepPreviewDialog).GetMethod("SetProcessingState", BindingFlags.Instance | BindingFlags.Public);
                TestAssert.True(runnerField != null && runnerField.FieldType == typeof(DriveSweepConfirmationRunner), "MainForm 持有 DriveSweepConfirmationRunner 后台执行协调器");
                TestAssert.True(setOrganizingMethod != null && isOrganizingProp != null, "DriveSweepBannerPanel 暴露 SetOrganizingState 与 IsOrganizing 状态属性");
                TestAssert.True(setProcessingMethod != null, "DriveSweepPreviewDialog 暴露 SetProcessingState 按钮禁用控制");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test28_V211Fix2ReclassifyFingerprintDedupe()
        {
            string tempDir = CreateTempSubDir("v211_fix2_reclassify");
            try
            {
                string libRoot = Path.Combine(tempDir, "Library");
                string cfgDir = Path.Combine(libRoot, "_Config");
                Directory.CreateDirectory(cfgDir);
                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(cfgDir);

                string physDir = Path.Combine(libRoot, "物理", "2026-12");
                string mathDir = Path.Combine(libRoot, "数学", "2026-12");
                string engDir = Path.Combine(libRoot, "英语", "2026-12");
                Directory.CreateDirectory(physDir);
                Directory.CreateDirectory(mathDir);
                Directory.CreateDirectory(engDir);

                byte[] origPayload = new byte[200 * 1024];
                for (int i = 0; i < origPayload.Length; i++)
                {
                    origPayload[i] = (byte)((i * 37 + 13) & 0xFF);
                }

                // 首 64KB 与尾 64KB 完全相同，中间字节不同（100KB 处）
                byte[] midDiffPayload = (byte[])origPayload.Clone();
                midDiffPayload[100 * 1024] ^= 0xFF;

                byte[] copyPayload = (byte[])origPayload.Clone();

                const string slideName = "1202_函数与导数.pptx";
                string targetOrigPath = Path.Combine(physDir, slideName);
                string srcMidDiffPath = Path.Combine(mathDir, slideName);
                string srcTrueCopyPath = Path.Combine(engDir, slideName);

                File.WriteAllBytes(targetOrigPath, origPayload);
                File.WriteAllBytes(srcMidDiffPath, midDiffPayload);
                File.WriteAllBytes(srcTrueCopyPath, copyPayload);

                DateTime now = new DateTime(2026, 12, 2, 10, 0, 0);
                LibraryIndexManager.UpsertFile(libRoot, targetOrigPath, "物理", origPayload.Length, now, now, false);
                LibraryIndexManager.UpsertFile(libRoot, srcMidDiffPath, "数学", midDiffPayload.Length, now, now, false);
                LibraryIndexManager.UpsertFile(libRoot, srcTrueCopyPath, "英语", copyPayload.Length, now, now, false);

                TestAssert.True(
                    FileFingerprintHelper.TryAreFingerprintsEqual(targetOrigPath, srcMidDiffPath),
                    "前置条件：目标与源同名同大小且抽样指纹一致");
                TestAssert.False(
                    FileFingerprintHelper.TryAreContentsIdentical(targetOrigPath, srcMidDiffPath),
                    "前置条件：目标与源中间内容不同（全量校验不相等）");

                // 1. 同名同大小、中间内容不同 -> 改科落 _2 路径、两份都在、不删源合并
                var midDiffItem = new SlideItem
                {
                    FullPath = srcMidDiffPath,
                    FileName = slideName,
                    Subject = "数学",
                    SizeBytes = midDiffPayload.Length,
                    FileTime = now
                };

                ReclassifyResult midDiffRes = ReclassifyHelper.MoveSlideToSubject(midDiffItem, libRoot, "物理");
                string expectedRenamedPath = Path.Combine(physDir, "1202_函数与导数_2.pptx");
                TestAssert.True(midDiffRes.Success, "同名同大小但中间不同改科成功");
                TestAssert.False(midDiffRes.Merged, "同名同大小但中间不同不走合并分支");
                TestAssert.False(
                    midDiffRes.StatusMessage.Contains("已合并"),
                    "同名同大小但中间不同状态不得含「已合并」");
                TestAssert.Equal(expectedRenamedPath, midDiffRes.DestinationPath, "中间内容不同文件改科落 _2 路径");
                TestAssert.True(File.Exists(targetOrigPath), "改科后目标原文件保留在物理目录");
                TestAssert.True(File.Exists(expectedRenamedPath), "改科后源文件落盘于物理目录 _2 路径");
                TestAssert.False(File.Exists(srcMidDiffPath), "改科后数学原路径已移走至物理 _2");

                byte[] actualOrigBytes = File.ReadAllBytes(targetOrigPath);
                byte[] actualRenamedBytes = File.ReadAllBytes(expectedRenamedPath);
                TestAssert.Equal(
                    origPayload[100 * 1024],
                    actualOrigBytes[100 * 1024],
                    "目标原文件中段字节保持原内容不被覆盖");
                TestAssert.Equal(
                    midDiffPayload[100 * 1024],
                    actualRenamedBytes[100 * 1024],
                    "_2 文件完整保留源文件中段差异内容");

                List<SlideItem> indexAfterMidDiff = LibraryIndexManager.TryLoadSlideItems(libRoot, loaded.Config);
                TestAssert.True(indexAfterMidDiff != null, "中间不同改科后 LibraryIndex 仍有效");
                TestAssert.Equal(3, indexAfterMidDiff.Count, "中间不同改科后索引仍保留全部 3 份课件");
                TestAssert.True(
                    indexAfterMidDiff.Exists(x => string.Equals(Path.GetFullPath(x.FullPath), Path.GetFullPath(expectedRenamedPath), StringComparison.OrdinalIgnoreCase)),
                    "LibraryIndex 已记录改科后的 _2 路径");

                // 2. 同名同大小同内容 -> 仍合并删源，状态含「已合并」
                var trueCopyItem = new SlideItem
                {
                    FullPath = srcTrueCopyPath,
                    FileName = slideName,
                    Subject = "英语",
                    SizeBytes = copyPayload.Length,
                    FileTime = now
                };

                ReclassifyResult mergeRes = ReclassifyHelper.MoveSlideToSubject(trueCopyItem, libRoot, "物理");
                TestAssert.True(mergeRes.Success, "同名同大小同内容改科成功");
                TestAssert.True(mergeRes.Merged, "同名同大小同内容仍触发合并语义");
                TestAssert.True(
                    mergeRes.StatusMessage.Contains("已合并"),
                    "真同内容合并状态含「已合并」");
                TestAssert.Equal(targetOrigPath, mergeRes.DestinationPath, "真同内容合并指向目标原文件路径");
                TestAssert.False(File.Exists(srcTrueCopyPath), "真同内容合并后源文件已删除");
                TestAssert.True(File.Exists(targetOrigPath), "真同内容合并后目标原文件保留");
                TestAssert.True(File.Exists(expectedRenamedPath), "真同内容合并不影响已有的 _2 文件");

                List<SlideItem> indexAfterMerge = LibraryIndexManager.TryLoadSlideItems(libRoot, loaded.Config);
                TestAssert.True(indexAfterMerge != null, "真同内容合并后 LibraryIndex 仍有效");
                TestAssert.Equal(2, indexAfterMerge.Count, "真同内容合并后索引收敛为 2 份（原文件 + _2）");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test34_V216Task2DriveSweepBatchConfirmAndAutoArchiveSettings()
        {
            string tempDir = CreateTempSubDir("v216_task2_viewer");
            string prevScale = FontManager.CurrentUiScaleName;
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string cfgDir = Path.Combine(libRoot, "_Config");
                string srcDrive = Path.Combine(tempDir, "DriveD");
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(srcDrive);

                // 1. 旧配置 DriveSweepConfirmed=true 且缺 AutoArchiveFolders：ViewerConfigLoader 加载迁移
                string legacyCfgPath = Path.Combine(cfgDir, ConfigManager.ConfigFileName);
                File.WriteAllText(
                    legacyCfgPath,
                    "{\"LibraryRoot\":\"" + libRoot.Replace("\\", "\\\\") + "\",\"MaxFileSizeMB\":120,\"DriveSweepConfirmed\":true,\"SkinTheme\":\"WarmPaper\"}",
                    new UTF8Encoding(false));

                ViewerConfiguration loaded = ViewerConfigLoader.Load(libRoot);
                TestAssert.False(loaded.AppConfig.DriveSweepConfirmed, "Viewer 加载旧配置后 DriveSweepConfirmed 被清为 false");
                TestAssert.True(loaded.AppConfig.AutoArchiveFolders != null && loaded.AppConfig.AutoArchiveFolders.Count == 0, "Viewer 加载旧配置后 AutoArchiveFolders 默认为空列表");
                TestAssert.Equal(120, loaded.AppConfig.MaxFileSizeMB, "Viewer 加载迁移保留 MaxFileSizeMB=120");
                TestAssert.Equal(AppConfig.SkinThemeWarmPaper, loaded.AppConfig.SkinTheme, "Viewer 加载迁移保留 SkinTheme=WarmPaper");

                // 2. 确认只搬预览清单内的当批文件，预览生成之后新增的同类有效课件原地不动
                string batchFile = Path.Combine(srcDrive, "高二化学氧化还原.pptx");
                WriteDummyFile(batchFile, 1024, 0x51);
                var now = new DateTime(2026, 12, 12, 11, 0, 0);
                TestAssert.True(
                    DriveSweepPreviewManager.SavePreview(
                        libRoot,
                        new List<DriveSweepPreviewEntry>
                        {
                            new DriveSweepPreviewEntry { SourcePath = batchFile, Subject = "化学", SizeBytes = 1024 }
                        },
                        now),
                    "保存单批预览成功");

                // 预览保存之后在同盘新增另一份学科明确课件
                string postPreviewFile = Path.Combine(srcDrive, "高二数学圆锥曲线.pptx");
                WriteDummyFile(postPreviewFile, 2048, 0x52);

                // 即使传入对象的 DriveSweepConfirmed 为 true，只要有未忽略预览，横幅依然展示
                var staleCfg = new AppConfig { DriveSweepConfirmed = true };
                TestAssert.True(
                    DriveSweepBannerPanel.ShouldShowBanner(staleCfg, DriveSweepPreviewManager.TryLoadPreview(libRoot)),
                    "存在未忽略预览时 ShouldShowBanner 不再受 DriveSweepConfirmed 屏蔽");

                DriveSweepConfirmResult batchConfirm = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    libRoot,
                    loaded.AppConfig,
                    loaded.RulesConfig,
                    now);
                TestAssert.True(batchConfirm.Completed, "确认搬运完成");
                TestAssert.Equal(1, batchConfirm.MovedCount, "仅搬运当批预览内的 1 份课件");
                TestAssert.False(File.Exists(batchFile), "当批预览文件已安全移入课件库");
                TestAssert.True(File.Exists(postPreviewFile), "预览后新增的同类文件未被带走，保留原地");
                TestAssert.False(loaded.AppConfig.DriveSweepConfirmed, "确认搬运后内存 DriveSweepConfirmed=false");
                TestAssert.False(ConfigManager.LoadOrCreateDefaults(cfgDir).Config.DriveSweepConfirmed, "确认搬运后磁盘 DriveSweepConfirmed=false");
                TestAssert.False(
                    DriveSweepBannerPanel.ShouldShowBanner(loaded.AppConfig, DriveSweepPreviewManager.TryLoadPreview(libRoot)),
                    "确认清空预览后横幅不再显示");

                // 空清单确认返回中性完成提示，不提「已开启后续全盘自动扫描」
                DriveSweepConfirmResult emptyConfirm = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    libRoot,
                    loaded.AppConfig,
                    loaded.RulesConfig,
                    now);
                TestAssert.True(emptyConfirm.Completed, "空清单确认完成");
                TestAssert.False(emptyConfirm.SummaryMessage.Contains("自动扫描"), "空清单提示为中性文案（不含自动扫描字样）");

                // 3. AutoArchiveFolders 保存回配置往返 + 排除判定校验
                string dropA = Path.Combine(tempDir, "DropA");
                string dropB = Path.Combine(tempDir, "DropB");
                string wxDrop = Path.Combine(tempDir, "WeChat Files", "wx_u1", "FileStorage");
                Directory.CreateDirectory(dropA);
                Directory.CreateDirectory(dropB);
                Directory.CreateDirectory(wxDrop);

                loaded.AppConfig.AutoArchiveFolders = new List<string> { dropA, dropB };
                TestAssert.True(ViewerConfigLoader.TrySaveConfigIfDirectoryExists(libRoot, loaded.AppConfig), "ViewerConfigLoader 保存 AutoArchiveFolders 成功");
                ViewerConfiguration reloadedCfg = ViewerConfigLoader.Load(libRoot);
                TestAssert.Equal(2, reloadedCfg.AppConfig.AutoArchiveFolders.Count, "重新加载配置保留 2 个投递目录");
                TestAssert.Equal(dropA, reloadedCfg.AppConfig.AutoArchiveFolders[0], "第 1 个投递目录往返一致");
                TestAssert.Equal(dropB, reloadedCfg.AppConfig.AutoArchiveFolders[1], "第 2 个投递目录往返一致");
                TestAssert.Equal(120, reloadedCfg.AppConfig.MaxFileSizeMB, "保存投递目录不丢失其他配置字段");

                List<string> viewerExcluded = AutoArchiveExclusionHelper.BuildAutoArchiveExcludedSubtrees(
                    libRoot,
                    Path.Combine(tempDir, "AppDir"),
                    Path.Combine(tempDir, "EmptyDocs"),
                    reloadedCfg.AppConfig.WatchPaths);
                string exclReason;
                TestAssert.True(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(wxDrop, viewerExcluded, out exclReason), "设置排除校验拦截微信存储目录");
                TestAssert.True(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(libRoot, viewerExcluded, out exclReason), "设置排除校验拦截课件库根目录");
                TestAssert.False(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(dropA, viewerExcluded, out exclReason), "设置排除校验放行合法投递目录");

                // 4. SettingsDialog & MainForm 无头结构反射与字号合规校验
                Type dlgType = typeof(SettingsDialog);
                FieldInfo folderListField = dlgType.GetField("_folderListBox", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo addBtnField = dlgType.GetField("_addFolderButton", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo removeBtnField = dlgType.GetField("_removeFolderButton", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo contentPanelField = dlgType.GetField("_contentPanel", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo actionBtnFontField = dlgType.GetField("_actionButtonFont", BindingFlags.Instance | BindingFlags.NonPublic);
                TestAssert.True(folderListField != null && folderListField.FieldType == typeof(ListBox), "SettingsDialog 包含投递目录 ListBox");
                TestAssert.True(addBtnField != null && addBtnField.FieldType == typeof(CapsuleButton), "SettingsDialog 包含「添加」CapsuleButton");
                TestAssert.True(removeBtnField != null && removeBtnField.FieldType == typeof(CapsuleButton), "SettingsDialog 包含「移除」CapsuleButton");
                TestAssert.True(contentPanelField != null && contentPanelField.FieldType == typeof(Panel), "SettingsDialog 包含可滚动内容区容器");
                TestAssert.True(actionBtnFontField != null, "SettingsDialog 包含 _actionButtonFont");

                PropertyInfo changedCbProp = typeof(MainForm).GetProperty("AutoArchiveFoldersChangedCallback", BindingFlags.Instance | BindingFlags.Public);
                TestAssert.True(changedCbProp != null && changedCbProp.PropertyType == typeof(Action<List<string>>), "MainForm 暴露 AutoArchiveFoldersChangedCallback 属性");

                FontManager.SetUiScale(AppConfig.FontScaleStandard);
                TestAssert.True(FontManager.ScalePointSize(20F) >= 20F, "标准档操作按钮逻辑字号 >= 20pt");
                FontManager.SetUiScale(AppConfig.FontScaleLarge);
                TestAssert.True(FontManager.ScalePointSize(20F) >= 25F, "大屏档操作按钮字号随字号档等比放大至 >= 25pt");
            }
            finally
            {
                FontManager.SetUiScale(prevScale);
                TryDeleteDirectory(tempDir);
            }
        }

        private static int RunXvfbSmoke()
        {
            string tempDir = CreateTempSubDir("v161_xvfb_smoke");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string cfgDir = Path.Combine(libRoot, "_Config");
                string driveRoot = Path.Combine(tempDir, "DriveD");
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(driveRoot);

                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(cfgDir);
                loaded.Config.LibraryRoot = libRoot;
                loaded.Config.DriveSweepConfirmed = false;
                ConfigManager.SaveAppConfig(cfgDir, loaded.Config);

                string candidate = Path.Combine(driveRoot, "高三数学导数复习.pptx");
                WriteDummyFile(candidate, 1024, 0x41);
                var now = new DateTime(2026, 12, 1, 21, 30, 0);
                DriveSweepPreviewManager.SavePreview(
                    libRoot,
                    new List<DriveSweepPreviewEntry>
                    {
                        new DriveSweepPreviewEntry { SourcePath = candidate, Subject = "数学", SizeBytes = 1024 }
                    },
                    now);

                using (var form = new MainForm(libRoot))
                {
                    form.WindowState = FormWindowState.Normal;
                    form.Size = new Size(900, 640);
                    form.Show();
                    Application.DoEvents();

                    if (!form.DriveSweepBannerForTest.Visible || form.DriveSweepBannerForTest.PendingCount != 1)
                    {
                        Console.WriteLine("XVFB_SMOKE_FAIL: banner not visible or pending count != 1");
                        return 2;
                    }

                    using (var previewDlg = new DriveSweepPreviewDialog(DriveSweepPreviewManager.TryLoadPreview(libRoot)))
                    {
                        previewDlg.SetProcessingState(true);
                        if (!previewDlg.IsProcessing || previewDlg.ConfirmButton.Enabled || previewDlg.LaterButton.Enabled)
                        {
                            Console.WriteLine("XVFB_SMOKE_FAIL: preview dialog processing state invalid");
                            return 3;
                        }
                    }

                    int confirmedCallbacks = 0;
                    form.DriveSweepConfirmedCallback = () => confirmedCallbacks++;
                    if (!form.StartDriveSweepConfirmationAsync(now))
                    {
                        Console.WriteLine("XVFB_SMOKE_FAIL: StartDriveSweepConfirmationAsync returned false");
                        return 4;
                    }

                    DateTime deadline = DateTime.UtcNow.AddSeconds(10);
                    while (DateTime.UtcNow < deadline && (form.DriveSweepConfirmRunnerForTest.IsRunning || confirmedCallbacks == 0))
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(20);
                    }

                    for (int i = 0; i < 10; i++)
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(15);
                    }

                    if (confirmedCallbacks != 1 || form.DriveSweepBannerForTest.Visible || File.Exists(candidate))
                    {
                        Console.WriteLine(
                            "XVFB_SMOKE_FAIL: callbacks=" + confirmedCallbacks +
                            ", bannerVisible=" + form.DriveSweepBannerForTest.Visible +
                            ", srcExists=" + File.Exists(candidate));
                        return 5;
                    }

                    // 验证 SettingsDialog 双皮肤 + 标准/大屏字号 + 投递目录添加/排除/移除（真实窗口句柄）
                    string prevSmokeTheme = ThemeManager.Current.Name;
                    string prevSmokeScale = FontManager.CurrentUiScaleName;
                    try
                    {
                        string smokeDrop = Path.Combine(tempDir, "SmokeDrop");
                        string smokeWx = Path.Combine(tempDir, "WeChat Files", "wx_smoke");
                        Directory.CreateDirectory(smokeDrop);
                        Directory.CreateDirectory(smokeWx);

                        string[] themes = { AppConfig.SkinThemeTeal, AppConfig.SkinThemeWarmPaper };
                        string[] scales = { AppConfig.FontScaleStandard, AppConfig.FontScaleLarge };
                        for (int t = 0; t < themes.Length; t++)
                        {
                            for (int s = 0; s < scales.Length; s++)
                            {
                                ThemeManager.ApplyTheme(themes[t]);
                                FontManager.SetUiScale(scales[s]);

                                List<string> savedFolders = new List<string>();
                                using (var dlg = new SettingsDialog(
                                    () => false,
                                    enabled => new SettingToggleResult { Success = true, EffectiveState = enabled, Message = "ok" },
                                    () => true,
                                    enabled => new SettingToggleResult { Success = true, EffectiveState = enabled, Message = "ok" },
                                    libRoot,
                                    () => { },
                                    () => new UndoArchiveResult { Success = true, Message = "ok" },
                                    themes[t],
                                    _ => { },
                                    savedFolders,
                                    folders =>
                                    {
                                        savedFolders = new List<string>(folders);
                                        return new SettingSaveResult { Success = true, Message = string.Empty };
                                    }))
                                {
                                    dlg.Show();
                                    Application.DoEvents();

                                    float minExpectedPt = string.Equals(scales[s], AppConfig.FontScaleLarge, StringComparison.Ordinal) ? 24.5f : 19.5f;
                                    if (dlg.AddAutoArchiveFolderButtonForTest == null
                                        || dlg.RemoveAutoArchiveFolderButtonForTest == null
                                        || dlg.AutoArchiveFolderListBoxForTest == null
                                        || dlg.AddAutoArchiveFolderButtonForTest.Font.SizeInPoints < minExpectedPt
                                        || dlg.RemoveAutoArchiveFolderButtonForTest.Font.SizeInPoints < minExpectedPt
                                        || dlg.AutoArchiveSectionTopForTest <= 0)
                                    {
                                        Console.WriteLine("XVFB_SMOKE_FAIL: SettingsDialog auto-archive controls or font invalid for " + themes[t] + "/" + scales[s]);
                                        return 6;
                                    }

                                    if (dlg.AddAutoArchiveFolderForTest(smokeWx))
                                    {
                                        Console.WriteLine("XVFB_SMOKE_FAIL: SettingsDialog allowed excluded WeChat folder");
                                        return 7;
                                    }

                                    if (!dlg.AddAutoArchiveFolderForTest(smokeDrop)
                                        || dlg.AutoArchiveFoldersForTest.Count != 1
                                        || savedFolders.Count != 1)
                                    {
                                        Console.WriteLine("XVFB_SMOKE_FAIL: SettingsDialog add valid folder failed");
                                        return 8;
                                    }

                                    if (!dlg.RemoveSelectedAutoArchiveFolderForTest()
                                        || dlg.AutoArchiveFoldersForTest.Count != 0
                                        || savedFolders.Count != 0)
                                    {
                                        Console.WriteLine("XVFB_SMOKE_FAIL: SettingsDialog remove folder failed");
                                        return 9;
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        FontManager.SetUiScale(prevSmokeScale);
                        ThemeManager.ApplyTheme(prevSmokeTheme);
                    }

                    Console.WriteLine(
                        "XVFB_SMOKE_OK banner=" + form.BannerTextForTest +
                        " callbacks=" + confirmedCallbacks +
                        " confirmed=" + ConfigManager.LoadOrCreateDefaults(cfgDir).Config.DriveSweepConfirmed);
                    return 0;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("XVFB_SMOKE_EXCEPTION: " + ex);
                return 9;
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static string FormatHex(Color color)
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
        }

        private static string CreateTempSubDir(string prefix)
        {
            string path = Path.Combine(Path.GetTempPath(), "SlideKeeperViewerTests_" + prefix + "_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
                // 临时目录清理失败忽略
            }
        }

        private static void WriteDummyFile(string path, int size, byte fillByte)
        {
            byte[] buf = new byte[size];
            for (int i = 0; i < buf.Length; i++)
            {
                buf[i] = fillByte;
            }

            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(buf, 0, buf.Length);
                fs.Flush(true);
            }
        }
    }
}
