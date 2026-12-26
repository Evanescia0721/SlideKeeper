// SlideKeeper.Core 阶段1控制台单元测试入口，覆盖派工单全部8组测试及补遗验收点
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core.Tests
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
                // 重定向输出流不支持设置编码时忽略
            }

            Console.WriteLine("=== SlideKeeper.Core 阶段1单元测试开始 ===");

            RunGroup("1. 关键词命中与V2默认词库校验", Test01_KeywordClassification);
            RunGroup("2. 无特征名不再猜课表与时间钳制", Test02_ScheduleAndFileTimeRules);
            RunGroup("3. 同名同大小去重", Test03_DeduplicationSameNameAndSize);
            RunGroup("4. 同名不同大小加序号", Test04_NumberedSuffixWhenSizeDiffers);
            RunGroup("5. 中文路径 .lnk 二进制解析", Test05_ShellLinkParsing);
            RunGroup("6. 日期前缀不重复加与240字符截断", Test06_BuildDestinationPathAndTruncation);
            RunGroup("7. SafeMove 跨卷流程与 .part 清理", Test07_FileSafetyAndSafeMoveFlow);
            RunGroup("8. Config 首次生成、损坏恢复与 WatchPaths/QQ 探测", Test08_ConfigRecoveryAndQqDiscovery);
            RunGroup("9. 阶段5 Config 新字段、原子保存与 ShortcutHelper 逻辑", Test09_Stage5ConfigAndShortcutHelper);
            RunGroup("10. 阶段8 三级分类、预处理与 rules.json 版本迁移", Test10_Stage8ClassificationAndRulesMigration);
            RunGroup("11. 阶段8补丁 默认17项扩展名与旧 config.json 自动补齐", Test11_Stage8PatchAllowedExtensionsAutoMerge);
            RunGroup("12. 阶段9A ConfigLoadResult、LastWriteTime时间基准与跨卷时间戳保全", Test12_Stage9aNet46AndTimestampPreservation);
            RunGroup("13. 阶段9B 微信/QQ 路径探测、EnableDriveSweep 补齐与英语「派生词」v3 升级", Test13_Stage9bWeChatQqDiscoveryAndRulesV3);
            RunGroup("14. 阶段9C OfficeSuiteDetector 探测判定与 ViewerFontScale 配置补齐", Test14_Stage9cOfficeSuiteDetectorAndFontScaleConfig);
            RunGroup("15. v1.5.1 LibraryDateRepairHelper 编码日期解析、修复判定与 LibraryDateRepairDone 配置", Test15_V151LibraryDateRepairHelperAndConfig);
            RunGroup("16. v1.6 Part A 速度项：库索引读写与损坏重建、首字分组分类等价回归及 1MB 拷贝缓冲", Test16_V16PartASpeedIndexClassifierBuffer);
            RunGroup("17. v1.6 Part B 易用项：DesktopSweepNotified 默认值、旧配置补齐与持久化往返", Test17_V16PartBConfigDesktopSweepNotified);
            RunGroup("18. v1.6 Part C 安全+准确+去重+撤销：DriveSweepConfirmed、正文兜底、指纹去重与操作日志撤销", Test18_V16PartCSecurityAndAccuracy);
            RunGroup("19. v1.6 Part D 双皮肤配置：SkinTheme 默认蓝绿、旧配置升级与持久化往返", Test19_V16PartDSkinThemeConfig);
            RunGroup("20. v1.6 追加单 快捷方式/自启动换版自愈", Test20_V16AddendumShortcutSelfHeal);
            RunGroup("21. v1.6 追加二 快捷方式改名「课件管家.lnk」与旧名 SlideKeeper.lnk 兼容清除", Test21_V16Addendum2ShortcutRenameAndLegacyCleanup);
            RunGroup("22. v1.6.1 撤销归档防回吸豁免持久化/缓存失效与只读文件跨卷 SafeMove", Test22_V161UndoExemptionAndReadOnlySafeMove);
            RunGroup("23. V2 阶段1 CoursewarePageExtractor 分页提取与条目读取", CoursewarePageExtractorTests.RunAll);
            RunGroup("24. V2 阶段2 AI 缓存、每日计数与设备 ID", AiFoundationTests.RunAll);
            RunGroup("25. v2.1.1 修复1 判重全量内容确认（首尾同中间不同不判重）", Test25_V211Fix1FullContentDedupe);
            RunGroup("26. v2.1.1 修复3+4 撤销跳死记录、UpdateDestPath 同步与规则备份失败中止升级", Test26_V211Fix34UndoSkipDeadAndRulesBackupAbort);
            RunGroup("27. v2.1.6 单2 DriveSweepConfirmed 迁移清零、确认只动当批与 AutoArchiveFolders 配置迁移", Test27_V216Task2DriveSweepMigrationAndAutoArchiveConfig);
            RunGroup("28. v2.1.6 单3 判重回收区、可撤销恢复（含占用重命名）、归档前复查、失败安全保留与 30 天过期清理", DedupeRecycleTests.RunAll);
            RunGroup("29. v2.1.6 单4 白名单排障 ZIP：条目白名单、凭据/缓存/缩略图排除、日志脱敏与尾部上限", DiagnosticPackageTests.RunAll);
            RunGroup("30. v2.1.6 验收修复 预览批次绑定：展示 A 后写 B，确认永不搬 B 且 B 预览保留", DriveSweepBatchBindingTests.RunAll);

            Console.WriteLine();
            Console.WriteLine(string.Format(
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

        private static void Test01_KeywordClassification()
        {
            RulesConfig rules = ConfigManager.CreateDefaultRulesConfig();
            var engine = new ClassifierEngine(rules, new List<ScheduleSlot>());
            var sampleTime = new DateTime(2026, 11, 2, 10, 0, 0);

            TestAssert.Equal(
                "数学",
                engine.Classify("圆锥曲线专题.pptx", sampleTime, sampleTime),
                "关键词命中：圆锥曲线专题.pptx -> 数学");

            TestAssert.Equal(
                "英语",
                engine.Classify("Unit 3 语法完形.pptx", sampleTime, sampleTime),
                "关键词命中（跨学科顺序）：Unit 3 语法完形.pptx -> 英语");

            TestAssert.Equal(
                "化学",
                engine.Classify("化学方程式整理.pptx", sampleTime, sampleTime),
                "关键词命中：化学方程式整理.pptx -> 化学");

            TestAssert.Equal(
                ClassifierEngine.UnclassifiedSubject,
                engine.Classify("PYTHON算法导论.pptx", sampleTime, sampleTime),
                "原信息技术已从默认学科删除：PYTHON算法导论.pptx -> 其他-未归类");

            TestAssert.Equal(
                "数学",
                engine.Classify("MATH函数专题.pptx", sampleTime, sampleTime),
                "关键词大小写不敏感：MATH函数专题.pptx -> 数学");

            TestAssert.False(
                rules.Subjects.Exists(s => s != null && string.Equals(s.Name, "信息技术", StringComparison.Ordinal)),
                "默认学科列表不包含「信息技术」");

            TestAssert.Equal(RulesConfig.LatestVersion, rules.Version, "默认规则版本号 Version == 3");
            TestAssert.Equal(3, RulesConfig.LatestVersion, "RulesConfig.LatestVersion 常量为 3");
            TestAssert.Equal(10, rules.Subjects.Count, "默认词库共 10 个类目");
            string[] expectedCategories = new[]
            {
                "语文", "数学", "英语", "物理", "化学", "生物", "历史", "地理", "政治", "班级与综合"
            };
            int totalKeywords = 0;
            for (int i = 0; i < expectedCategories.Length; i++)
            {
                TestAssert.Equal(expectedCategories[i], rules.Subjects[i].Name, "类目顺序第" + (i + 1) + "项为 " + expectedCategories[i]);
                totalKeywords += rules.Subjects[i].Keywords.Count;
            }
            TestAssert.Equal(867, totalKeywords, "V3 默认词库合计 867 个关键词（含「派生词」）");
            TestAssert.Equal("#607D8B", rules.Subjects[9].ColorHex, "班级与综合 ColorHex 为 #607D8B");

            TestAssert.True(
                engine.IsAnswerFile("圆锥曲线参考答案.pdf"),
                "答案识别：圆锥曲线参考答案.pdf -> true");

            TestAssert.False(
                engine.IsAnswerFile("圆锥曲线专题.pptx"),
                "答案识别：圆锥曲线专题.pptx -> false");
        }

        private static void Test02_ScheduleAndFileTimeRules()
        {
            var schedule = new List<ScheduleSlot>
            {
                new ScheduleSlot
                {
                    DayOfWeek = 1,
                    StartTime = new TimeSpan(7, 45, 0),
                    EndTime = new TimeSpan(8, 25, 0),
                    Subject = "语文"
                },
                new ScheduleSlot
                {
                    DayOfWeek = 1,
                    StartTime = new TimeSpan(8, 25, 0),
                    EndTime = new TimeSpan(9, 5, 0),
                    Subject = "数学"
                },
                new ScheduleSlot
                {
                    DayOfWeek = 7,
                    StartTime = new TimeSpan(19, 0, 0),
                    EndTime = new TimeSpan(19, 45, 0),
                    Subject = "物理"
                }
            };

            var engine = new ClassifierEngine(new RulesConfig(), schedule);
            // 2026-11-02 为周一
            var monday0735 = new DateTime(2026, 11, 2, 7, 35, 0);
            var monday0730 = new DateTime(2026, 11, 2, 7, 30, 0);
            var monday0729 = new DateTime(2026, 11, 2, 7, 29, 0);
            var monday0825 = new DateTime(2026, 11, 2, 8, 25, 0);
            var monday0820 = new DateTime(2026, 11, 2, 8, 20, 0);
            var now = new DateTime(2026, 11, 2, 12, 0, 0);

            // 阶段8起不再按课表猜科目：原 6 条按课表兜底猜科目的用例统一改写为断言落入 其他-未归类
            TestAssert.Equal(
                ClassifierEngine.UnclassifiedSubject,
                engine.Classify("课件1.pptx", monday0735, now),
                "原课表15分钟缓冲内(周一07:35->语文)阶段8改写：不猜课表 -> 其他-未归类");

            TestAssert.Equal(
                ClassifierEngine.UnclassifiedSubject,
                engine.Classify("课件1.pptx", monday0730, now),
                "原课表左边界(周一07:30->语文)阶段8改写：不猜课表 -> 其他-未归类");

            TestAssert.Equal(
                ClassifierEngine.UnclassifiedSubject,
                engine.Classify("课件1.pptx", monday0729, now),
                "缓冲外时间：周一 07:29 -> 其他-未归类");

            TestAssert.Equal(
                ClassifierEngine.UnclassifiedSubject,
                engine.Classify("课件1.pptx", monday0820, now),
                "原课表多节重叠(周一08:20->数学)阶段8改写：不猜课表 -> 其他-未归类");

            TestAssert.Equal(
                ClassifierEngine.UnclassifiedSubject,
                engine.Classify("课件1.pptx", monday0825, now),
                "原课表开区间(周一08:25->数学)阶段8改写：不猜课表 -> 其他-未归类");

            // 2026-11-01 为周日（映射为 7）
            var sunday1850 = new DateTime(2026, 11, 1, 18, 50, 0);
            TestAssert.Equal(
                ClassifierEngine.UnclassifiedSubject,
                engine.Classify("课件1.pptx", sunday1850, now),
                "原课表周日映射(周日18:50->物理)阶段8改写：不猜课表 -> 其他-未归类");

            // B3：未来时间钳制为 now；早于 2000 年视为无效
            var futureMonday1500 = new DateTime(2026, 11, 2, 15, 0, 0);
            var nowMonday0740 = new DateTime(2026, 11, 2, 7, 40, 0);
            TestAssert.Equal(
                ClassifierEngine.UnclassifiedSubject,
                engine.Classify("课件1.pptx", futureMonday1500, nowMonday0740),
                "原课表未来时间钳制(15:00>07:40->语文)阶段8改写：不猜课表 -> 其他-未归类");

            var invalid1998Monday = new DateTime(1998, 5, 4, 7, 40, 0);
            TestAssert.Equal(
                ClassifierEngine.UnclassifiedSubject,
                engine.Classify("课件1.pptx", invalid1998Monday, now),
                "早于2000年时间无效：1998-05-04 -> 其他-未归类");

            DateTime resolvedB3 = ClassifierEngine.ResolveEffectiveFileTime(
                new DateTime(2026, 11, 2, 7, 50, 0),
                new DateTime(1985, 1, 1, 0, 0, 0),
                now);
            TestAssert.Equal(
                new DateTime(2026, 11, 2, 7, 50, 0),
                resolvedB3,
                "B3双时间：较早时间早于2000年时回退较晚有效时间");

            DateTime clampedFuture = ClassifierEngine.ResolveEffectiveFileTime(
                futureMonday1500,
                futureMonday1500,
                nowMonday0740);
            TestAssert.Equal(
                nowMonday0740,
                clampedFuture,
                "B3双时间：晚于 now 时钳制为 now");
        }

        private static void Test03_DeduplicationSameNameAndSize()
        {
            string tempDir = CreateTempSubDir("test03");
            try
            {
                string existingFile = Path.Combine(tempDir, "函数.pptx");
                WriteDummyFile(existingFile, 128, 0x31);

                string resolved = FileSafetyHelper.ResolveUniqueDestination(tempDir, "函数.pptx", 128);
                TestAssert.Null(resolved, "同名同大小去重返回 null");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test04_NumberedSuffixWhenSizeDiffers()
        {
            string tempDir = CreateTempSubDir("test04");
            try
            {
                string existingFile = Path.Combine(tempDir, "函数.pptx");
                WriteDummyFile(existingFile, 128, 0x41);

                string secondPath = FileSafetyHelper.ResolveUniqueDestination(tempDir, "函数.pptx", 256);
                TestAssert.Equal(
                    Path.Combine(tempDir, "函数_2.pptx"),
                    secondPath,
                    "同名不同大小首次加序号 _2");

                WriteDummyFile(secondPath, 64, 0x42);
                string thirdPath = FileSafetyHelper.ResolveUniqueDestination(tempDir, "函数.pptx", 256);
                TestAssert.Equal(
                    Path.Combine(tempDir, "函数_3.pptx"),
                    thirdPath,
                    "占用 _2 后加序号 _3");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test05_ShellLinkParsing()
        {
            Encoding gbk = Encoding.GetEncoding(936);

            // 5.1 仅 GBK ANSI（LinkInfoHeaderSize = 0x1C），LocalBasePath + CommonPathSuffix 拼接
            byte[] gbkSplitLnk = BuildLinkInfoLnkBytes(
                gbk.GetBytes(@"D:\课件\数学"),
                gbk.GetBytes(@"函数.pptx"),
                null,
                null);
            TestAssert.Equal(
                @"D:\课件\数学\函数.pptx",
                ShellLinkParser.ParseHeaderForTest(gbkSplitLnk),
                "老式 GBK .lnk（无 Unicode 字段）拼接 LocalBasePath+CommonPathSuffix");

            // 5.2 含空格中文目录与文件名（GBK）
            byte[] gbkSpaceLnk = BuildLinkInfoLnkBytes(
                gbk.GetBytes(@"D:\高一 课件\物理 力学\"),
                gbk.GetBytes(@"牛顿 第一定律.pptx"),
                null,
                null);
            TestAssert.Equal(
                @"D:\高一 课件\物理 力学\牛顿 第一定律.pptx",
                ShellLinkParser.ParseHeaderForTest(gbkSpaceLnk),
                "含空格纯中文 GBK .lnk 解析一致");

            // 5.3 Unicode LinkInfo（LinkInfoHeaderSize = 0x24），验证优先 Unicode 且前后段拼接
            byte[] unicodeLnk = BuildLinkInfoLnkBytes(
                Encoding.ASCII.GetBytes(@"C:\wrong_ansi"),
                Encoding.ASCII.GetBytes(@"wrong.pptx"),
                Encoding.Unicode.GetBytes(@"D:\课件\数学"),
                Encoding.Unicode.GetBytes(@"函数.pptx"));
            TestAssert.Equal(
                @"D:\课件\数学\函数.pptx",
                ShellLinkParser.ParseHeaderForTest(unicodeLnk),
                "带 Unicode 字段 .lnk 优先解析并拼接 LocalBasePathUnicode+CommonPathSuffixUnicode");

            // 5.4 落盘 .lnk 文件解析
            string tempDir = CreateTempSubDir("test05");
            try
            {
                string lnkPath = Path.Combine(tempDir, "数学函数.lnk");
                using (var fs = new FileStream(lnkPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(unicodeLnk, 0, unicodeLnk.Length);
                    fs.Flush(true);
                }

                string parsedFromDisk;
                bool okDisk = ShellLinkParser.TryParseTarget(lnkPath, out parsedFromDisk);
                TestAssert.True(okDisk, "磁盘 .lnk 文件解析返回 true");
                TestAssert.Equal(@"D:\课件\数学\函数.pptx", parsedFromDisk, "磁盘 .lnk 目标路径一致");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }

            // 5.5 StringData (IsUnicode=0/1) 回退与 RelativePath+WorkingDir 拼接
            byte[] stringDataUnicodeLnk = BuildStringDataOnlyLnkBytes(
                true,
                "说明文本",
                @"..\数学\函数.pptx",
                @"D:\课件\物理");
            TestAssert.Equal(
                @"D:\课件\数学\函数.pptx",
                ShellLinkParser.ParseHeaderForTest(stringDataUnicodeLnk),
                "LinkInfo 缺失时 StringData(IsUnicode=1) 字符计数与相对路径回退");

            byte[] stringDataAnsiLnk = BuildStringDataOnlyLnkBytes(
                false,
                "说明文本",
                @"函数.pptx",
                @"D:\课件\数学");
            TestAssert.Equal(
                @"D:\课件\数学\函数.pptx",
                ShellLinkParser.ParseHeaderForTest(stringDataAnsiLnk),
                "LinkInfo 缺失时 StringData(IsUnicode=0) GBK 字节计数与工作目录拼接");

            // 5.6 EnvironmentVariableDataBlock (0xA0000001) 回退与环境变量展开
            Environment.SetEnvironmentVariable("SLIDEKEEPER_TEST_ROOT", @"D:\课件");
            try
            {
                byte[] envLnk = BuildEnvBlockLnkBytes(
                    @"%SLIDEKEEPER_TEST_ROOT%\ansi.pptx",
                    @"%SLIDEKEEPER_TEST_ROOT%\数学\函数.pptx");
                TestAssert.Equal(
                    @"D:\课件\数学\函数.pptx",
                    ShellLinkParser.ParseHeaderForTest(envLnk),
                    "EnvironmentVariableDataBlock (0xA0000001) Unicode 优先及变量展开");
            }
            finally
            {
                Environment.SetEnvironmentVariable("SLIDEKEEPER_TEST_ROOT", null);
            }

            // 5.7 损坏/越界数据安全返回 false
            TestAssert.Null(
                ShellLinkParser.ParseHeaderForTest(new byte[] { 0x4C, 0x00, 0x00, 0x00, 0x01 }),
                "截断损坏 .lnk 安全返回 null/false 不抛异常");
        }

        private static void Test06_BuildDestinationPathAndTruncation()
        {
            RulesConfig rules = ConfigManager.CreateDefaultRulesConfig();
            var engine = new ClassifierEngine(rules, new List<ScheduleSlot>());
            string root = @"D:\班级课件库";
            var fileTime = new DateTime(2026, 11, 5, 9, 0, 0);

            TestAssert.Equal(
                Path.Combine(root, "数学", "2026-11", "1105_函数.pptx"),
                engine.BuildDestinationPath(root, "数学", "1105_函数.pptx", fileTime),
                "已有 MMdd_ 前缀不重复添加");

            TestAssert.Equal(
                Path.Combine(root, "数学", "2026-11", "20261105函数.pptx"),
                engine.BuildDestinationPath(root, "数学", "20261105函数.pptx", fileTime),
                "已有 yyyyMMdd 前缀不重复添加");

            TestAssert.Equal(
                Path.Combine(root, "数学", "2026-11", "2026-11-05函数.pptx"),
                engine.BuildDestinationPath(root, "数学", "2026-11-05函数.pptx", fileTime),
                "已有 yyyy- 前缀不重复添加");

            TestAssert.Equal(
                Path.Combine(root, "数学", "2026-11", "1105_函数.pptx"),
                engine.BuildDestinationPath(root, "数学", "函数.pptx", fileTime),
                "无日期前缀时自动补 MMdd_");

            string longName = new string('课', 245) + ".pptx";
            string truncated = engine.BuildDestinationPath(root, "数学", longName, fileTime);
            TestAssert.True(
                truncated.Length <= ClassifierEngine.MaxDestinationPathLength,
                "超长路径截断后总长 <= 240 (实际: " + truncated.Length + ")");
            TestAssert.True(
                Path.GetFileName(truncated).StartsWith("1105_", StringComparison.Ordinal)
                && truncated.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase),
                "超长路径截断后仍保留日期前缀与扩展名");
        }

        private static void Test07_FileSafetyAndSafeMoveFlow()
        {
            string tempDir = CreateTempSubDir("test07");
            try
            {
                string srcDir = Path.Combine(tempDir, "src");
                string destDir = Path.Combine(tempDir, "dest");
                Directory.CreateDirectory(srcDir);
                Directory.CreateDirectory(destDir);

                // 稳定性与锁检测
                string emptyFile = Path.Combine(srcDir, "empty.pptx");
                WriteDummyFile(emptyFile, 0, 0x00);
                TestAssert.False(FileSafetyHelper.IsFileStable(emptyFile), "0字节文件 IsFileStable 返回 false");
                TestAssert.False(FileSafetyHelper.WaitStable(emptyFile, 2, 15), "0字节文件 WaitStable 返回 false");
                TestAssert.False(FileSafetyHelper.WaitStable(Path.Combine(srcDir, "missing.pptx"), 2, 15), "不存在文件 WaitStable 返回 false");

                string srcSame = Path.Combine(srcDir, "same_vol.pptx");
                WritePatternFile(srcSame, 180 * 1024);
                TestAssert.True(FileSafetyHelper.IsFileStable(srcSame), "非空文件 IsFileStable 返回 true");
                TestAssert.True(FileSafetyHelper.WaitStable(srcSame, 2, 15), "稳定文件 WaitStable 返回 true");

                using (var lockStream = File.Open(srcSame, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    TestAssert.True(FileSafetyHelper.IsFileLocked(srcSame), "独占打开时 IsFileLocked 返回 true");
                }
                TestAssert.False(FileSafetyHelper.IsFileLocked(srcSame), "关闭句柄后 IsFileLocked 返回 false");

                // 同卷 SafeMove
                string destSame = Path.Combine(destDir, "same_vol.pptx");
                byte[] expectedSameHashSample = ReadSampleHeader(srcSame);
                bool movedSame = FileSafetyHelper.SafeMove(srcSame, destSame);
                TestAssert.True(movedSame, "同卷 SafeMove 返回 true");
                TestAssert.False(File.Exists(srcSame), "同卷 SafeMove 后源文件消失");
                TestAssert.True(File.Exists(destSame), "同卷 SafeMove 后目标文件存在");
                TestAssert.Equal(180L * 1024L, new FileInfo(destSame).Length, "同卷 SafeMove 后文件长度一致");
                TestAssert.True(ByteArraysEqual(expectedSameHashSample, ReadSampleHeader(destSame)), "同卷 SafeMove 后头部内容一致");

                // 模拟跨卷 .part 流程（200KB > 64KB 缓冲，验证流式写入 + Flush(true) + 长度校验 + 改名 + 删源）
                string srcCross = Path.Combine(srcDir, "cross_vol.pptx");
                WritePatternFile(srcCross, 200 * 1024);
                string copyMirror = Path.Combine(tempDir, "mirror.pptx");
                File.Copy(srcCross, copyMirror);

                string destCross = Path.Combine(destDir, "cross_vol.pptx");
                bool movedCross = FileSafetyHelper.SafeMoveCrossVolume(srcCross, destCross);
                TestAssert.True(movedCross, "模拟跨卷 SafeMoveCrossVolume 返回 true");
                TestAssert.False(File.Exists(srcCross), "跨卷移动成功后源文件删除");
                TestAssert.True(File.Exists(destCross), "跨卷移动成功后目标文件存在");
                TestAssert.True(FilesEqualStreaming(copyMirror, destCross), "跨卷移动后逐字节内容完全一致");
                TestAssert.Equal(0, Directory.GetFiles(destDir, "*.part").Length, "跨卷移动成功后无残留 .part");

                // 目标已存在时禁止覆盖并保留源、清理 .part
                WritePatternFile(srcCross, 1024);
                bool blockedOverwrite = FileSafetyHelper.SafeMoveCrossVolume(srcCross, destCross);
                TestAssert.False(blockedOverwrite, "目标已存在时跨卷移动拒绝覆盖并返回 false");
                TestAssert.True(File.Exists(srcCross), "移动失败时保留源文件");
                TestAssert.Equal(0, Directory.GetFiles(destDir, "*.part").Length, "移动失败时无残留 .part");

                // CleanupStaleParts 仅清理自有 32 位十六进制 Guid .part 文件
                string staleOwnPart = Path.Combine(destDir, "slide.pptx." + Guid.NewGuid().ToString("N") + ".part");
                string otherPart = Path.Combine(destDir, "download.part");
                string shortPart = Path.Combine(destDir, "slide.pptx.12345.part");
                WriteDummyFile(staleOwnPart, 32, 0x55);
                WriteDummyFile(otherPart, 32, 0x55);
                WriteDummyFile(shortPart, 32, 0x55);

                int cleaned = FileSafetyHelper.CleanupStaleParts(destDir);
                TestAssert.Equal(1, cleaned, "CleanupStaleParts 精确清理 1 个自有残留 .part");
                TestAssert.False(File.Exists(staleOwnPart), "自有模式 .part 已被删除");
                TestAssert.True(File.Exists(otherPart), "非自有 .part 保留不误删");
                TestAssert.True(File.Exists(shortPart), "非32位十六进制 .part 保留不误删");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test08_ConfigRecoveryAndQqDiscovery()
        {
            string tempDir = CreateTempSubDir("test08");
            try
            {
                string cfgDir = Path.Combine(tempDir, "cfg");
                var first = ConfigManager.LoadOrCreateDefaults(cfgDir);

                string configPath = Path.Combine(cfgDir, "config.json");
                string rulesPath = Path.Combine(cfgDir, "rules.json");
                string schedulePath = Path.Combine(cfgDir, "schedule.csv");

                TestAssert.True(File.Exists(configPath), "首次加载生成 config.json");
                TestAssert.True(File.Exists(rulesPath), "首次加载生成 rules.json");
                TestAssert.True(File.Exists(schedulePath), "首次加载生成 schedule.csv");

                string configText = ReadUtf8Text(configPath);
                TestAssert.True(configText.Contains("\n  \""), "config.json 按缩进格式写出");
                TestAssert.Equal(@"D:\班级课件库", first.Config.LibraryRoot, "首次默认 LibraryRoot 为 D:\\班级课件库");
                TestAssert.Equal(1, first.Config.WatchPaths.Count, "默认合成 1 个 WatchPathEntry");
                TestAssert.Equal("auto", first.Config.WatchPaths[0].Path, "默认 WatchPaths[0].Path == auto");
                TestAssert.True(first.Config.WatchPaths[0].IncludeSubdirectories, "默认 auto 项 IncludeSubdirectories == true");

                var second = ConfigManager.LoadOrCreateDefaults(cfgDir);
                TestAssert.Equal(first.Config.LibraryRoot, second.Config.LibraryRoot, "二次读取 LibraryRoot 一致");
                TestAssert.Equal(first.Config.DesktopDelayHours, second.Config.DesktopDelayHours, "二次读取 DesktopDelayHours 一致");
                TestAssert.Equal(first.Config.WatchPaths.Count, second.Config.WatchPaths.Count, "二次读取 WatchPaths 数量一致");
                TestAssert.Equal(first.Rules.Subjects.Count, second.Rules.Subjects.Count, "二次读取学科规则数量一致");
                TestAssert.Equal(first.Rules.AnswerKeywords.Count, second.Rules.AnswerKeywords.Count, "二次读取答案关键词数量一致");
                TestAssert.Equal(first.Schedule.Count, second.Schedule.Count, "二次读取课表条目数一致");

                // 验证 WatchPaths 为空时由 QqWatchPaths 合成
                string legacyDir = Path.Combine(tempDir, "legacy_cfg");
                Directory.CreateDirectory(legacyDir);
                string legacyJson =
                    "{\n" +
                    "  \"LibraryRoot\": \"D:\\\\Slides\",\n" +
                    "  \"QqWatchPaths\": [\n" +
                    "    \"auto\",\n" +
                    "    \"C:\\\\Users\\\\Teacher\\\\Documents\\\\Tencent Files\\\\10001\\\\nt_qq\\\\nt_data\\\\File\\\\Recv\",\n" +
                    "    \"D:\\\\ManualRecv\"\n" +
                    "  ],\n" +
                    "  \"WatchPaths\": []\n" +
                    "}";
                WriteUtf8Text(Path.Combine(legacyDir, "config.json"), legacyJson);
                var legacyLoaded = ConfigManager.LoadOrCreateDefaults(legacyDir);
                TestAssert.Equal(@"D:\Slides", legacyLoaded.Config.LibraryRoot, "已有 config.json 时优先保留配置中的 LibraryRoot");
                TestAssert.Equal(3, legacyLoaded.Config.WatchPaths.Count, "WatchPaths 为空时由 QqWatchPaths 合成3项");
                TestAssert.True(legacyLoaded.Config.WatchPaths[0].IncludeSubdirectories, "合成 auto -> IncludeSubdirectories=true");
                TestAssert.True(legacyLoaded.Config.WatchPaths[1].IncludeSubdirectories, "合成 nt_qq -> IncludeSubdirectories=true");
                TestAssert.False(legacyLoaded.Config.WatchPaths[2].IncludeSubdirectories, "合成手动路径 -> IncludeSubdirectories=false");

                // 故意写坏 config.json -> 备份 .bad 并回落默认值
                WriteUtf8Text(configPath, "{ broken json !!!");
                var recovered = ConfigManager.LoadOrCreateDefaults(cfgDir);
                TestAssert.True(File.Exists(configPath + ".bad"), "损坏 config.json 后生成 config.json.bad");
                TestAssert.Equal(@"D:\班级课件库", recovered.Config.LibraryRoot, "损坏 config.json 后回落默认配置");
                TestAssert.Equal(1, recovered.Config.WatchPaths.Count, "损坏回落后 WatchPaths 默认值正常");

                // QQ 路径探测测试
                string docsDir = Path.Combine(tempDir, "Docs");
                string legacyQqRecv = Path.Combine(docsDir, "Tencent Files", "10001", "FileRecv");
                string ntQqRecv = Path.Combine(docsDir, "Tencent Files", "20002", "nt_qq", "nt_data", "File", "Recv");
                string manualExtra = Path.Combine(tempDir, "CustomExtra");
                Directory.CreateDirectory(legacyQqRecv);
                Directory.CreateDirectory(ntQqRecv);
                Directory.CreateDirectory(manualExtra);

                List<string> discovered = QqPathDiscovery.DiscoverQqWatchPaths(
                    docsDir,
                    new[] { "auto", manualExtra, Path.Combine(tempDir, "NonExistent"), legacyQqRecv });
                TestAssert.Equal(3, discovered.Count, "QqPathDiscovery 仅返回真实存在且去重后的3个目录");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test09_Stage5ConfigAndShortcutHelper()
        {
            // 1. 新字段默认值校验
            var freshConfig = new AppConfig();
            TestAssert.False(freshConfig.FirstRunCompleted, "新配置默认 FirstRunCompleted=false");
            TestAssert.True(freshConfig.AutoStartEnabled, "新配置默认 AutoStartEnabled=true");

            string tempDir = CreateTempSubDir("core_test09");
            try
            {
                // 2. 老版本 config.json 缺新字段时的反序列化兼容回落
                string legacyCfgDir = Path.Combine(tempDir, "legacy_cfg");
                Directory.CreateDirectory(legacyCfgDir);
                string legacyJson =
                    "{\n" +
                    "  \"LibraryRoot\": \"D:\\\\班级课件库\",\n" +
                    "  \"DesktopDelayHours\": 24\n" +
                    "}";
                WriteUtf8Text(Path.Combine(legacyCfgDir, "config.json"), legacyJson);
                var legacyLoaded = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.False(legacyLoaded.Config.FirstRunCompleted, "老 config 缺失 FirstRunCompleted 时回落 false");
                TestAssert.True(legacyLoaded.Config.AutoStartEnabled, "老 config 缺失 AutoStartEnabled 时回落 true");

                // 3. SaveAppConfig 原子写入与再次读取
                legacyLoaded.Config.FirstRunCompleted = true;
                legacyLoaded.Config.AutoStartEnabled = false;
                bool savedOk = ConfigManager.SaveAppConfig(legacyCfgDir, legacyLoaded.Config);
                TestAssert.True(savedOk, "SaveAppConfig 原子写入返回 true");

                string savedRaw = ReadUtf8Text(Path.Combine(legacyCfgDir, "config.json"));
                TestAssert.True(savedRaw.Contains("\"FirstRunCompleted\""), "保存后的 config.json 包含 FirstRunCompleted 字段");
                TestAssert.True(savedRaw.Contains("\"AutoStartEnabled\""), "保存后的 config.json 包含 AutoStartEnabled 字段");
                TestAssert.True(savedRaw.Contains("\n  "), "保存后的 config.json 保持缩进格式");

                byte[] rawBytes = File.ReadAllBytes(Path.Combine(legacyCfgDir, "config.json"));
                bool hasBom = rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF;
                TestAssert.False(hasBom, "保存后的 config.json 为 UTF-8 无 BOM");

                var reloaded = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.True(reloaded.Config.FirstRunCompleted, "再次加载保持 FirstRunCompleted=true");
                TestAssert.False(reloaded.Config.AutoStartEnabled, "再次加载保持 AutoStartEnabled=false");

                TestAssert.False(ConfigManager.SaveAppConfig(string.Empty, reloaded.Config), "空配置目录 SaveAppConfig 安全返回 false");

                // 4. 快捷方式路径、目标与参数拼装纯逻辑
                string desktopLnk = ShortcutHelper.BuildDesktopShortcutPath(@"C:\Users\Teacher\Desktop\");
                string startupLnk = ShortcutHelper.BuildStartupShortcutPath(@"C:\Users\Teacher\Startup");
                TestAssert.Equal(@"C:\Users\Teacher\Desktop\课件管家.lnk", desktopLnk, "桌面快捷方式路径拼装正确");
                TestAssert.Equal(@"C:\Users\Teacher\Startup\课件管家.lnk", startupLnk, "启动目录快捷方式路径拼装正确");

                ShortcutSpec desktopSpec = ShortcutHelper.BuildShortcutSpec(
                    ShortcutKind.Desktop,
                    @"D:\SlideKeeper\SlideKeeper.exe");
                TestAssert.Equal(@"D:\SlideKeeper\SlideKeeper.exe", desktopSpec.TargetPath, "桌面快捷方式目标为 exe 全路径");
                TestAssert.Equal(@"D:\SlideKeeper", desktopSpec.WorkingDirectory, "桌面快捷方式工作目录为 exe 所在目录");
                TestAssert.Equal(string.Empty, desktopSpec.Arguments, "桌面快捷方式无启动参数");
                TestAssert.Equal(@"D:\SlideKeeper\SlideKeeper.exe", desktopSpec.IconPath, "桌面快捷方式图标为 exe 自身");
                TestAssert.Equal(0, desktopSpec.IconIndex, "桌面快捷方式图标索引为 0");

                ShortcutSpec autoSpec = ShortcutHelper.BuildShortcutSpec(
                    ShortcutKind.AutoStart,
                    "\"D:\\课件工具\\SlideKeeper\\SlideKeeper.exe\"");
                TestAssert.Equal(@"D:\课件工具\SlideKeeper\SlideKeeper.exe", autoSpec.TargetPath, "自启快捷方式自动去掉包裹引号并保留中文路径");
                TestAssert.Equal(@"D:\课件工具\SlideKeeper", autoSpec.WorkingDirectory, "自启快捷方式工作目录保留中文路径");
                TestAssert.Equal("--autostart", autoSpec.Arguments, "自启快捷方式带 --autostart 参数");

                // 5. 自启开关存在性判定与创建/删除模拟（使用临时目录与替身写入器）
                string fakeDesktop = Path.Combine(tempDir, "Desktop");
                string fakeStartup = Path.Combine(tempDir, "Startup");
                Directory.CreateDirectory(fakeDesktop);
                Directory.CreateDirectory(fakeStartup);

                Action<string, ShortcutSpec> stubWriter = (path, spec) =>
                {
                    WriteUtf8Text(path, spec.TargetPath + "|" + spec.Arguments + "|" + spec.IconPath);
                };

                TestAssert.False(ShortcutHelper.IsAutoStartShortcutPresent(fakeStartup), "初始无快捷方式时存在性为 false");

                string errMsg;
                bool enableOk = ShortcutHelper.TrySetAutoStart(
                    fakeStartup,
                    true,
                    @"D:\SlideKeeper\SlideKeeper.exe",
                    stubWriter,
                    out errMsg);
                TestAssert.True(enableOk, "开启自启创建快捷方式返回 true");
                TestAssert.True(ShortcutHelper.IsAutoStartShortcutPresent(fakeStartup), "创建后启动目录快捷方式存在性为 true");

                string writtenStartupContent = ReadUtf8Text(Path.Combine(fakeStartup, ShortcutHelper.ShortcutFileName));
                TestAssert.True(writtenStartupContent.Contains("--autostart"), "自启快捷方式写入内容包含 --autostart");

                bool disableOk = ShortcutHelper.TrySetAutoStart(
                    fakeStartup,
                    false,
                    @"D:\SlideKeeper\SlideKeeper.exe",
                    stubWriter,
                    out errMsg);
                TestAssert.True(disableOk, "关闭自启删除快捷方式返回 true");
                TestAssert.False(ShortcutHelper.IsAutoStartShortcutPresent(fakeStartup), "删除后启动目录快捷方式存在性为 false");

                bool disableAgainOk = ShortcutHelper.TrySetAutoStart(
                    fakeStartup,
                    false,
                    @"D:\SlideKeeper\SlideKeeper.exe",
                    stubWriter,
                    out errMsg);
                TestAssert.True(disableAgainOk, "快捷方式已不存在时再次关闭仍返回 true");

                Action<string, ShortcutSpec> failingWriter = (path, spec) =>
                {
                    throw new UnauthorizedAccessException("模拟权限不足");
                };
                bool failOk = ShortcutHelper.TrySetAutoStart(
                    fakeStartup,
                    true,
                    @"D:\SlideKeeper\SlideKeeper.exe",
                    failingWriter,
                    out errMsg);
                TestAssert.False(failOk, "写入失败时 TrySetAutoStart 返回 false 不抛异常");
                TestAssert.True(!string.IsNullOrWhiteSpace(errMsg), "写入失败时返回简短错误信息");

                // 6. 首次运行自动化仅执行一次、且失败不崩溃
                string firstRunCfgDir = Path.Combine(tempDir, "firstrun_cfg");
                Directory.CreateDirectory(firstRunCfgDir);
                var firstRunCfg = new AppConfig();
                int writerCallCount = 0;
                Action<string, ShortcutSpec> countingWriter = (path, spec) =>
                {
                    writerCallCount++;
                    WriteUtf8Text(path, spec.TargetPath + "|" + spec.Arguments);
                };

                var infoLogs = new List<string>();
                var warnLogs = new List<string>();
                ShortcutHelper.RunFirstRunAutomationIfNeeded(
                    firstRunCfg,
                    firstRunCfgDir,
                    fakeDesktop,
                    fakeStartup,
                    @"D:\SlideKeeper\SlideKeeper.exe",
                    countingWriter,
                    msg => infoLogs.Add(msg),
                    msg => warnLogs.Add(msg));

                TestAssert.Equal(2, writerCallCount, "首次运行生成桌面与自启共 2 个快捷方式");
                TestAssert.True(File.Exists(Path.Combine(fakeDesktop, ShortcutHelper.ShortcutFileName)), "首次运行生成桌面 课件管家.lnk");
                TestAssert.True(File.Exists(Path.Combine(fakeStartup, ShortcutHelper.ShortcutFileName)), "首次运行生成启动文件夹 课件管家.lnk");
                TestAssert.True(firstRunCfg.FirstRunCompleted, "首次运行完成后将 FirstRunCompleted 置为 true");

                // 模拟用户手工删除桌面快捷方式后再启动，不应重复创建
                File.Delete(Path.Combine(fakeDesktop, ShortcutHelper.ShortcutFileName));
                ShortcutHelper.RunFirstRunAutomationIfNeeded(
                    firstRunCfg,
                    firstRunCfgDir,
                    fakeDesktop,
                    fakeStartup,
                    @"D:\SlideKeeper\SlideKeeper.exe",
                    countingWriter,
                    msg => infoLogs.Add(msg),
                    msg => warnLogs.Add(msg));

                TestAssert.Equal(2, writerCallCount, "FirstRunCompleted=true 后再次运行不再创建快捷方式");
                TestAssert.False(File.Exists(Path.Combine(fakeDesktop, ShortcutHelper.ShortcutFileName)), "已删除的桌面快捷方式不会被强制重建");

                // 模拟写入异常时只记录日志并标记完成，绝不崩溃
                var errorRunCfg = new AppConfig { FirstRunCompleted = false, AutoStartEnabled = true };
                var failWarns = new List<string>();
                ShortcutHelper.RunFirstRunAutomationIfNeeded(
                    errorRunCfg,
                    firstRunCfgDir,
                    fakeDesktop,
                    fakeStartup,
                    @"D:\SlideKeeper\SlideKeeper.exe",
                    failingWriter,
                    null,
                    msg => failWarns.Add(msg));
                TestAssert.True(errorRunCfg.FirstRunCompleted, "首次运行创建快捷方式失败后仍标记 FirstRunCompleted=true 避免循环重试");
                TestAssert.Equal(2, failWarns.Count, "首次运行两处失败均静默记录告警日志");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test10_Stage8ClassificationAndRulesMigration()
        {
            RulesConfig v2Rules = ConfigManager.CreateDefaultRulesConfig();
            var fullSchedule = ConfigManager.CreateDefaultSchedule();
            var engine = new ClassifierEngine(v2Rules, fullSchedule);
            var now = new DateTime(2026, 11, 2, 8, 10, 0);

            // 1. 预处理纯函数校验（去扩展名、剥括号、剥开头非字母数字汉字前缀、去多余空白）
            TestAssert.Equal("函数", ClassifierEngine.PreprocessFileName("函数（最终版）.pptx"), "预处理剥除全角括号片段");
            TestAssert.Equal("细胞呼吸", ClassifierEngine.PreprocessFileName("（王老师上课版）细胞呼吸.pptx"), "预处理剥除前置全角括号片段");
            TestAssert.Equal("课件", ClassifierEngine.PreprocessFileName("课件(1).pptx"), "预处理剥除半角括号片段");
            TestAssert.Equal("数学阅读理解", ClassifierEngine.PreprocessFileName("???---  数学阅读理解.pptx"), "预处理剥除开头乱码符号与空白前缀");
            TestAssert.Equal("Unit 5 Reading", ClassifierEngine.PreprocessFileName("（2026）  Unit   5  (Revise)  Reading .pptx"), "预处理合并中间与首尾多余空白");
            TestAssert.Equal(string.Empty, ClassifierEngine.PreprocessFileName("（仅括号）.pptx"), "仅含括号内容剥除后为空");

            // 2. 派工单第三节必测分类清单
            TestAssert.Equal("数学", engine.Classify("数学阅读理解.pptx", now, now), "显式科目锁定：数学阅读理解 -> 数学（压过阅读理解）");
            TestAssert.Equal("语文", engine.Classify("语文阅读理解.pptx", now, now), "显式科目锁定：语文阅读理解 -> 语文");
            TestAssert.Equal("英语", engine.Classify("阅读理解.pptx", now, now), "词库命中：阅读理解 -> 英语");
            TestAssert.Equal("语文", engine.Classify("早读材料.pptx", now, now), "词库命中：早读材料 -> 语文");
            TestAssert.Equal("化学", engine.Classify("配平技巧.pptx", now, now), "词库命中：配平技巧 -> 化学");
            TestAssert.Equal("物理", engine.Classify("电阻.pptx", now, now), "词库命中：电阻 -> 物理");
            TestAssert.Equal(ClassifierEngine.UnclassifiedSubject, engine.Classify("选必1复习提纲.pptx", now, now), "未命中兜底：选必1复习提纲 -> 其他-未归类");
            TestAssert.Equal(ClassifierEngine.UnclassifiedSubject, engine.Classify("新建 Microsoft PowerPoint 演示文稿.pptx", now, now), "未命中兜底：新建 Microsoft PowerPoint 演示文稿 -> 其他-未归类");
            TestAssert.Equal("数学", engine.Classify("函数（最终版）.pptx", now, now), "去括号后命中：函数（最终版） -> 数学");
            TestAssert.Equal("生物", engine.Classify("（王老师上课版）细胞呼吸.pptx", now, now), "去括号后命中：细胞呼吸 -> 生物");
            TestAssert.Equal("生物", engine.Classify("光合作用(1).pptx", now, now), "去括号后命中：光合作用(1) -> 生物");
            TestAssert.Equal("英语", engine.Classify("Unit 5 Reading.pptx", now, now), "英文大小写不敏感：Unit 5 Reading -> 英语");
            TestAssert.Equal("英语", engine.Classify("unit 5 reading.pptx", now, now), "全小写英文关键词：unit 5 reading -> 英语");
            TestAssert.Equal("班级与综合", engine.Classify("班会记录.pptx", now, now), "新增正式类目命中：班会记录 -> 班级与综合");
            TestAssert.Equal("化学", engine.Classify("化学方程式配平.pptx", now, now), "化学显式与词库一致：化学方程式配平 -> 化学");

            // 3. 显式科目锁定与预处理协同规则（最靠前学科胜出、括号内学科不锁定、思想政治锁定政治）
            TestAssert.Equal("物理", engine.Classify("物理与数学综合.pptx", now, now), "多个显式科目出现时取最靠前者：物理与数学综合 -> 物理");
            TestAssert.Equal("政治", engine.Classify("思想政治必修一.pptx", now, now), "思想政治含「政治」锁定政治");
            TestAssert.Equal("数学", engine.Classify("（语文组）函数专题.pptx", now, now), "括号内显式科目不参与锁定：函数专题 -> 数学");
            TestAssert.Equal("生物", engine.Classify("■■■--- (1) 细胞呼吸.pptx", now, now), "开头符号前缀剥除后命中生物");
            TestAssert.Equal(
                ClassifierEngine.UnclassifiedSubject,
                engine.Classify("无特征课件.pptx", now.AddMinutes(-10), now, now),
                "双时间戳 Overload 同样不再走课表兜底 -> 其他-未归类");

            // 4. 第二优先级得分排序规则（最长命中长度 > 命中词数 > 词库类目顺序）
            var customRules = new RulesConfig
            {
                Version = RulesConfig.LatestVersion,
                Subjects = new List<SubjectRule>
                {
                    new SubjectRule
                    {
                        Name = "甲科",
                        Keywords = new List<string> { "专题", "短词", "共词一", "共词二" }
                    },
                    new SubjectRule
                    {
                        Name = "乙科",
                        Keywords = new List<string> { "专题", "超长复合关键词", "共词三" }
                    }
                }
            };
            var scoredEngine = new ClassifierEngine(customRules, null);
            TestAssert.Equal("乙科", scoredEngine.Classify("短词与超长复合关键词.pptx", now, now), "最长命中关键词长度优先：乙科(7字) > 甲科(2字)");
            TestAssert.Equal("甲科", scoredEngine.Classify("共词一和共词二以及共词三.pptx", now, now), "最长长度相同(3字)时命中个数多者胜：甲科(2个) > 乙科(1个)");
            TestAssert.Equal("甲科", scoredEngine.Classify("专题.pptx", now, now), "长度与命中个数均相同时按词库类目顺序取先者：甲科");

            // 5. 未归类常量与落盘路径校验（连字符「其他-未归类」，不含斜杠破坏两层目录）
            TestAssert.Equal("其他-未归类", ClassifierEngine.UnclassifiedSubject, "UnclassifiedSubject 常量值为 其他-未归类");
            TestAssert.Equal(
                Path.Combine(@"D:\班级课件库", "其他-未归类", "2026-11", "1102_选必1复习提纲.pptx"),
                engine.BuildDestinationPath(@"D:\班级课件库", ClassifierEngine.UnclassifiedSubject, "选必1复习提纲.pptx", now),
                "未归类目标路径保持 学科\\yyyy-MM 两层目录结构");

            // 6. rules.json 版本迁移用例
            string tempDir = CreateTempSubDir("core_test10");
            try
            {
                // 6a. 缺失 Version 字段的旧版 rules.json -> 备份为 rules.json.v1.bak 并覆盖生成 Version=2
                string missingVerDir = Path.Combine(tempDir, "missing_ver");
                Directory.CreateDirectory(missingVerDir);
                string missingVerJson = "{\n  \"Subjects\": [\n    {\n      \"Name\": \"旧语文\",\n      \"ColorHex\": \"#FB8C00\",\n      \"Keywords\": [\"旧词\"]\n    }\n  ],\n  \"AnswerKeywords\": [\"答案\"]\n}";
                string missingVerRulesPath = Path.Combine(missingVerDir, "rules.json");
                WriteUtf8Text(missingVerRulesPath, missingVerJson);

                var migrated1 = ConfigManager.LoadOrCreateDefaults(missingVerDir);
                string bakPath1 = missingVerRulesPath + ".v1.bak";
                TestAssert.True(File.Exists(bakPath1), "缺失 Version 的旧 rules.json 已备份为 rules.json.v1.bak");
                TestAssert.Equal(missingVerJson, ReadUtf8Text(bakPath1), "rules.json.v1.bak 完整保留原旧文件内容");
                TestAssert.Equal(RulesConfig.LatestVersion, migrated1.Rules.Version, "迁移后内存规则 Version == 3");
                TestAssert.Equal(10, migrated1.Rules.Subjects.Count, "迁移后内存规则包含全部 10 个类目");
                TestAssert.True(ReadUtf8Text(missingVerRulesPath).Contains("\"Version\": 3"), "迁移后磁盘 rules.json 已覆盖写出 Version=3");

                // 6b. Version=1 且已有 rules.json.v1.bak -> 覆盖备份并再生 Version=3
                string v1Json = "{\n  \"Version\": 1,\n  \"Subjects\": [\n    {\n      \"Name\": \"信息技术\",\n      \"ColorHex\": \"#607D8B\",\n      \"Keywords\": [\"python\"]\n    }\n  ],\n  \"AnswerKeywords\": [\"答案\"]\n}";
                WriteUtf8Text(bakPath1, "stale-old-backup");
                WriteUtf8Text(missingVerRulesPath, v1Json);

                var migrated2 = ConfigManager.LoadOrCreateDefaults(missingVerDir);
                TestAssert.Equal(v1Json, ReadUtf8Text(bakPath1), "Version=1 旧文件迁移时覆盖已存在的 rules.json.v1.bak");
                TestAssert.Equal(RulesConfig.LatestVersion, migrated2.Rules.Version, "Version=1 迁移后重新生成 Version=3");
                TestAssert.Equal(10, migrated2.Rules.Subjects.Count, "Version=1 迁移后恢复 10 类目词库");

                // 6c. 最新 Version=3 的用户文件不被备份也不被覆盖
                string v3Dir = Path.Combine(tempDir, "v3_custom");
                Directory.CreateDirectory(v3Dir);
                string v3CustomJson = "{\n  \"Version\": 3,\n  \"Subjects\": [\n    {\n      \"Name\": \"校本课程\",\n      \"ColorHex\": \"#123456\",\n      \"Keywords\": [\"自定义关键词\"]\n    }\n  ],\n  \"AnswerKeywords\": [\"答案\"]\n}";
                string v3RulesPath = Path.Combine(v3Dir, "rules.json");
                WriteUtf8Text(v3RulesPath, v3CustomJson);

                var loadedV3 = ConfigManager.LoadOrCreateDefaults(v3Dir);
                TestAssert.False(File.Exists(v3RulesPath + ".v1.bak"), "Version=3 文件加载时不生成 v1 备份文件");
                TestAssert.False(File.Exists(v3RulesPath + ".v2.bak"), "Version=3 文件加载时不生成 v2 备份文件");
                TestAssert.Equal(v3CustomJson, ReadUtf8Text(v3RulesPath), "Version=3 用户自定义 rules.json 原文不被触碰");
                TestAssert.Equal(1, loadedV3.Rules.Subjects.Count, "Version=3 加载保留用户自定义类目数");
                TestAssert.Equal("校本课程", loadedV3.Rules.Subjects[0].Name, "Version=3 加载保留用户自定义类目名");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test11_Stage8PatchAllowedExtensionsAutoMerge()
        {
            string[] expected17 = new[]
            {
                ".ppt", ".pptx", ".pps", ".ppsx", ".pdf", ".doc", ".docx",
                ".hht", ".hhtx", ".enb", ".enbx", ".dps", ".wps", ".iwb",
                ".notebook", ".flipchart", ".flp"
            };

            var freshAppConfig = new AppConfig();
            TestAssert.Equal(17, freshAppConfig.AllowedExtensions.Count, "默认 AllowedExtensions 共 17 项");
            for (int i = 0; i < expected17.Length; i++)
            {
                TestAssert.Equal(
                    expected17[i],
                    freshAppConfig.AllowedExtensions[i],
                    "默认扩展名第" + (i + 1) + "项顺序与值一致: " + expected17[i]);
            }

            string tempDir = CreateTempSubDir("core_test11_patch");
            try
            {
                // 1. 旧 config（只有 .ppt/.pptx/.pdf）加载后补齐到 17 项并回存缩进 JSON
                string partialDir = Path.Combine(tempDir, "partial");
                Directory.CreateDirectory(partialDir);
                string partialConfigPath = Path.Combine(partialDir, "config.json");
                string partialJson =
                    "{\n" +
                    "  \"LibraryRoot\": \"D:\\\\班级课件库\",\n" +
                    "  \"AllowedExtensions\": [\n" +
                    "    \".ppt\",\n" +
                    "    \".pptx\",\n" +
                    "    \".pdf\"\n" +
                    "  ]\n" +
                    "}";
                WriteUtf8Text(partialConfigPath, partialJson);

                var capturedTraces = new List<string>();
                using (var traceListener = new CaptureTraceListener(capturedTraces))
                {
                    Trace.Listeners.Add(traceListener);
                    try
                    {
                        var partialLoaded = ConfigManager.LoadOrCreateDefaults(partialDir);
                        TestAssert.Equal(17, partialLoaded.Config.AllowedExtensions.Count, "旧 config(.ppt/.pptx/.pdf)加载后自动补齐到 17 项");
                        for (int i = 0; i < expected17.Length; i++)
                        {
                            TestAssert.True(
                                partialLoaded.Config.AllowedExtensions.Contains(expected17[i]),
                                "补齐后内存名单包含 " + expected17[i]);
                        }
                    }
                    finally
                    {
                        Trace.Listeners.Remove(traceListener);
                    }
                }

                string joinedTrace = string.Join("\n", capturedTraces);
                TestAssert.True(
                    joinedTrace.Contains("自动补齐") && joinedTrace.Contains(".enbx") && joinedTrace.Contains(".flp"),
                    "补齐后通过 Trace 留存一行记录补入的扩展名");

                string persistedPartialText = ReadUtf8Text(partialConfigPath);
                TestAssert.True(persistedPartialText.Contains("\n  \""), "补齐回存的 config.json 保持缩进格式");
                TestAssert.True(persistedPartialText.Contains("\".enbx\"") && persistedPartialText.Contains("\".flp\""), "补齐后的新扩展名已回存到磁盘 config.json");

                // 2. 名单已完整时不改动、不回存（验证文件内容与修改时间均未变化）
                string completeDir = Path.Combine(tempDir, "complete");
                Directory.CreateDirectory(completeDir);
                string completeConfigPath = Path.Combine(completeDir, "config.json");
                ConfigManager.LoadOrCreateDefaults(completeDir);
                DateTime frozenTimeUtc = new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(completeConfigPath, frozenTimeUtc);
                string completeOriginalText = ReadUtf8Text(completeConfigPath);

                var completeReloaded = ConfigManager.LoadOrCreateDefaults(completeDir);
                TestAssert.Equal(17, completeReloaded.Config.AllowedExtensions.Count, "完整名单再次加载仍保持 17 项");
                TestAssert.Equal(frozenTimeUtc, File.GetLastWriteTimeUtc(completeConfigPath), "名单已完整时不回存 config.json（修改时间未变）");
                TestAssert.Equal(completeOriginalText, ReadUtf8Text(completeConfigPath), "名单已完整时磁盘 config.json 原文未改");

                // 3. 用户自加扩展名（如 .xyz）被保留且补齐缺失默认项
                string customDir = Path.Combine(tempDir, "custom_ext");
                Directory.CreateDirectory(customDir);
                string customConfigPath = Path.Combine(customDir, "config.json");
                string customJson =
                    "{\n" +
                    "  \"LibraryRoot\": \"D:\\\\班级课件库\",\n" +
                    "  \"AllowedExtensions\": [\n" +
                    "    \".ppt\",\n" +
                    "    \".xyz\"\n" +
                    "  ]\n" +
                    "}";
                WriteUtf8Text(customConfigPath, customJson);

                var customLoaded = ConfigManager.LoadOrCreateDefaults(customDir);
                TestAssert.Equal(18, customLoaded.Config.AllowedExtensions.Count, "用户自加 .xyz + 17 默认项合并后共 18 项");
                TestAssert.True(customLoaded.Config.AllowedExtensions.Contains(".xyz"), "合并后保留用户自加扩展名 .xyz");
                TestAssert.True(ReadUtf8Text(customConfigPath).Contains("\".xyz\""), "回存磁盘 config.json 保留 .xyz");

                // 4. 大小写混写（.DOCX）不重复添加且统一小写存储
                string mixedCaseDir = Path.Combine(tempDir, "mixed_case");
                Directory.CreateDirectory(mixedCaseDir);
                string mixedCaseConfigPath = Path.Combine(mixedCaseDir, "config.json");
                string mixedCaseJson =
                    "{\n" +
                    "  \"LibraryRoot\": \"D:\\\\班级课件库\",\n" +
                    "  \"AllowedExtensions\": [\n" +
                    "    \".ppt\",\n" +
                    "    \".pptx\",\n" +
                    "    \".DOCX\"\n" +
                    "  ]\n" +
                    "}";
                WriteUtf8Text(mixedCaseConfigPath, mixedCaseJson);

                var mixedLoaded = ConfigManager.LoadOrCreateDefaults(mixedCaseDir);
                TestAssert.Equal(17, mixedLoaded.Config.AllowedExtensions.Count, "含 .DOCX 混写的旧名单补齐后共 17 项不重复");
                int docxCount = 0;
                for (int i = 0; i < mixedLoaded.Config.AllowedExtensions.Count; i++)
                {
                    if (string.Equals(mixedLoaded.Config.AllowedExtensions[i], ".docx", StringComparison.OrdinalIgnoreCase))
                    {
                        docxCount++;
                        TestAssert.Equal(".docx", mixedLoaded.Config.AllowedExtensions[i], "混写 .DOCX 统一小写存储为 .docx");
                    }
                }
                TestAssert.Equal(1, docxCount, ".docx 在合并结果中仅出现 1 次");
                string persistedMixedText = ReadUtf8Text(mixedCaseConfigPath);
                TestAssert.False(persistedMixedText.Contains(".DOCX"), "回存磁盘不再保留大写 .DOCX");
                TestAssert.True(persistedMixedText.Contains("\".docx\""), "回存磁盘统一写入小写 .docx");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test12_Stage9aNet46AndTimestampPreservation()
        {
            // 1. ConfigLoadResult 公开类、只读属性与往返等价校验
            MethodInfo loadMethod = typeof(ConfigManager).GetMethod("LoadOrCreateDefaults", new[] { typeof(string) });
            TestAssert.NotNull(loadMethod, "ConfigManager.LoadOrCreateDefaults 方法存在");
            TestAssert.Equal(typeof(ConfigLoadResult), loadMethod.ReturnType, "LoadOrCreateDefaults 返回公开类 ConfigLoadResult");

            PropertyInfo propConfig = typeof(ConfigLoadResult).GetProperty("Config");
            PropertyInfo propRules = typeof(ConfigLoadResult).GetProperty("Rules");
            PropertyInfo propSchedule = typeof(ConfigLoadResult).GetProperty("Schedule");
            TestAssert.True(propConfig != null && propConfig.CanRead && !propConfig.CanWrite, "ConfigLoadResult.Config 为只读属性");
            TestAssert.True(propRules != null && propRules.CanRead && !propRules.CanWrite, "ConfigLoadResult.Rules 为只读属性");
            TestAssert.True(propSchedule != null && propSchedule.CanRead && !propSchedule.CanWrite, "ConfigLoadResult.Schedule 为只读属性");

            ConfigLoadResult nullDirResult = ConfigManager.LoadOrCreateDefaults(null);
            TestAssert.NotNull(nullDirResult, "空配置目录返回非 null ConfigLoadResult");
            TestAssert.Equal(@"D:\班级课件库", nullDirResult.Config.LibraryRoot, "空配置目录 ConfigLoadResult.Config 默认 LibraryRoot 一致");
            TestAssert.Equal(10, nullDirResult.Rules.Subjects.Count, "空配置目录 ConfigLoadResult.Rules 默认类目数一致");
            TestAssert.Equal(30, nullDirResult.Schedule.Count, "空配置目录 ConfigLoadResult.Schedule 默认课表条目一致");

            var directApp = new AppConfig { LibraryRoot = @"E:\CustomLib", DesktopDelayHours = 48 };
            var directRules = new RulesConfig { Version = 2 };
            var directSchedule = new List<ScheduleSlot> { new ScheduleSlot { DayOfWeek = 1, Subject = "数学" } };
            var directResult = new ConfigLoadResult(directApp, directRules, directSchedule);
            TestAssert.True(object.ReferenceEquals(directApp, directResult.Config), "ConfigLoadResult 构造函数准确持有 Config 引用");
            TestAssert.True(object.ReferenceEquals(directRules, directResult.Rules), "ConfigLoadResult 构造函数准确持有 Rules 引用");
            TestAssert.True(object.ReferenceEquals(directSchedule, directResult.Schedule), "ConfigLoadResult 构造函数准确持有 Schedule 引用");

            // 2. LastWriteTime 统一时间基准校验
            var now = new DateTime(2026, 11, 30, 12, 0, 0);
            var olderWrite = new DateTime(2025, 10, 15, 8, 30, 0);
            var newerCreate = new DateTime(2026, 11, 29, 10, 0, 0);
            TestAssert.Equal(
                olderWrite,
                ClassifierEngine.ResolveEffectiveFileTime(newerCreate, olderWrite, now),
                "基准统一：CreationTime 晚于 LastWriteTime 时以 LastWriteTime 为准");

            var olderCreate = new DateTime(2025, 9, 1, 9, 0, 0);
            var newerWrite = new DateTime(2026, 11, 20, 14, 20, 0);
            TestAssert.Equal(
                newerWrite,
                ClassifierEngine.ResolveEffectiveFileTime(olderCreate, newerWrite, now),
                "基准统一：CreationTime 早于 LastWriteTime 时仍以 LastWriteTime 为准");

            var invalidOldWrite = new DateTime(1999, 12, 31, 23, 59, 59);
            var validCreateFallback = new DateTime(2026, 11, 5, 9, 15, 0);
            TestAssert.Equal(
                validCreateFallback,
                ClassifierEngine.ResolveEffectiveFileTime(validCreateFallback, invalidOldWrite, now),
                "基准回退：LastWriteTime 早于 2000-01-01 时回退有效 CreationTime");

            TestAssert.Equal(
                DateTime.MinValue,
                ClassifierEngine.ResolveEffectiveFileTime(new DateTime(1995, 1, 1), invalidOldWrite, now),
                "基准无效：两者均早于 2000-01-01 返回 DateTime.MinValue");

            var futureWrite = new DateTime(2026, 12, 5, 18, 0, 0);
            TestAssert.Equal(
                now,
                ClassifierEngine.ResolveEffectiveFileTime(olderCreate, futureWrite, now),
                "基准钳制：LastWriteTime 晚于 now 时钳制为 now");

            string tempDir = CreateTempSubDir("core_test12_stage9a");
            try
            {
                // ConfigLoadResult 磁盘往返等价
                string cfgDir = Path.Combine(tempDir, "cfg");
                ConfigLoadResult initialLoad = ConfigManager.LoadOrCreateDefaults(cfgDir);
                initialLoad.Config.LibraryRoot = Path.Combine(tempDir, "Lib");
                initialLoad.Config.DesktopDelayHours = 36;
                initialLoad.Config.FirstRunCompleted = true;
                TestAssert.True(ConfigManager.SaveAppConfig(cfgDir, initialLoad.Config), "ConfigLoadResult 修改并保存成功");

                ConfigLoadResult roundTripLoad = ConfigManager.LoadOrCreateDefaults(cfgDir);
                TestAssert.Equal(initialLoad.Config.LibraryRoot, roundTripLoad.Config.LibraryRoot, "ConfigLoadResult 往返 LibraryRoot 一致");
                TestAssert.Equal(36, roundTripLoad.Config.DesktopDelayHours, "ConfigLoadResult 往返 DesktopDelayHours 一致");
                TestAssert.True(roundTripLoad.Config.FirstRunCompleted, "ConfigLoadResult 往返 FirstRunCompleted 一致");
                TestAssert.Equal(initialLoad.Rules.Subjects.Count, roundTripLoad.Rules.Subjects.Count, "ConfigLoadResult 往返 Rules 类目数一致");
                TestAssert.Equal(initialLoad.Schedule.Count, roundTripLoad.Schedule.Count, "ConfigLoadResult 往返 Schedule 条目数一致");

                // 3. FileSafetyHelper 模拟跨卷（双目录）移动时间戳保全
                string srcDir = Path.Combine(tempDir, "vol_src");
                string destDir = Path.Combine(tempDir, "vol_dest");
                Directory.CreateDirectory(srcDir);
                Directory.CreateDirectory(destDir);

                string srcFile = Path.Combine(srcDir, "微积分历史课件.pptx");
                string destFile = Path.Combine(destDir, "微积分历史课件.pptx");
                WritePatternFile(srcFile, 160 * 1024);

                var expectedLwtUtc = new DateTime(2025, 10, 15, 6, 30, 0, DateTimeKind.Utc);
                var expectedCtUtc = new DateTime(2025, 10, 10, 4, 15, 0, DateTimeKind.Utc);
                File.SetCreationTimeUtc(srcFile, expectedCtUtc);
                File.SetLastWriteTimeUtc(srcFile, expectedLwtUtc);

                DateTime beforeLwtUtc = File.GetLastWriteTimeUtc(srcFile);
                DateTime beforeCtUtc = File.GetCreationTimeUtc(srcFile);
                bool creationTimeWritableOnFs = beforeCtUtc == expectedCtUtc;

                bool movedCross = FileSafetyHelper.SafeMoveCrossVolume(srcFile, destFile);
                TestAssert.True(movedCross, "模拟跨卷 SafeMoveCrossVolume 执行成功");
                TestAssert.False(File.Exists(srcFile), "安全移动后源文件已删除");
                TestAssert.True(File.Exists(destFile), "安全移动后目标文件存在");
                TestAssert.Equal(beforeLwtUtc, File.GetLastWriteTimeUtc(destFile), "安全移动后目标 LastWriteTimeUtc 与移动前源文件一致");
                if (creationTimeWritableOnFs)
                {
                    TestAssert.Equal(beforeCtUtc, File.GetCreationTimeUtc(destFile), "本地文件系统可写回 CreationTimeUtc 时目标与源一致");
                }
                else
                {
                    TestAssert.True(File.GetCreationTimeUtc(destFile) > DateTime.MinValue, "当前文件系统不支持单独写回 CreationTimeUtc，目标文件仍可正常读取 CreationTimeUtc 且不回滚");
                }

                // 写回失败只记日志不抛异常、不回滚
                var warnLogs = new List<string>();
                string missingDest = Path.Combine(destDir, "missing_target.pptx");
                FileSafetyHelper.PreserveTimestamps(missingDest, expectedCtUtc, expectedLwtUtc, warnLogs.Add);
                TestAssert.True(warnLogs.Count >= 1, "写回目标时间戳失败时仅记录告警日志且不抛出异常");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test13_Stage9bWeChatQqDiscoveryAndRulesV3()
        {
            string tempDir = CreateTempSubDir("core_test13_stage9b");
            try
            {
                // 1. 微信 3ebffe94.ini 解析三态：绝对路径 / MyDocument: / 文件缺失
                string sampleDocs = @"C:\Users\Teacher\Documents";
                TestAssert.Equal(
                    @"D:\WeChatData",
                    WeChatPathDiscovery.ParseWeChatIniRoot("D:\\WeChatData\\\r\nignored_line", sampleDocs),
                    "微信 ini 解析态1：绝对路径去掉尾部多余分隔符并只取首行");
                TestAssert.Equal(
                    sampleDocs,
                    WeChatPathDiscovery.ParseWeChatIniRoot("MyDocument:\r\n", sampleDocs),
                    "微信 ini 解析态2：MyDocument: 回落到当前用户文档目录");
                TestAssert.Equal(
                    sampleDocs,
                    WeChatPathDiscovery.ParseWeChatIniRoot("mydocument:\0", sampleDocs),
                    "微信 ini 解析态2b：忽略大小写与尾部空字节的 MyDocument:");
                TestAssert.True(
                    WeChatPathDiscovery.ParseWeChatIniRoot("   \r\n ", sampleDocs) == null,
                    "微信 ini 解析空白内容返回 null");

                string missingWeChatIni = Path.Combine(tempDir, "missing_3ebffe94.ini");
                TestAssert.True(
                    WeChatPathDiscovery.ReadWeChatIniRoot(missingWeChatIni, sampleDocs) == null,
                    "微信 ini 解析态3：文件缺失时静默返回 null 不抛异常");

                // 2. 微信 3.x (WeChat Files) 与 4.0 (xwechat_files) 假目录树探测、顺序与去重
                string wxIniRoot = Path.Combine(tempDir, "WxIniRoot");
                string wxDocsRoot = Path.Combine(tempDir, "WxDocsRoot");
                string wx3IniFile = Path.Combine(wxIniRoot, "WeChat Files", "wxid_teacher1", "FileStorage", "File");
                string wx3IniFileMonth = Path.Combine(wx3IniFile, "2026-11");
                string wx3IniAttach = Path.Combine(wxIniRoot, "WeChat Files", "wxid_teacher1", "FileStorage", "MsgAttach");
                string wx3DocsFile = Path.Combine(wxDocsRoot, "WeChat Files", "wxid_teacher2", "FileStorage", "File");
                string wx4DocsFile = Path.Combine(wxDocsRoot, "xwechat_files", "wxid_v4_doc", "msg", "file");
                string wx4DocsFileMonth = Path.Combine(wx4DocsFile, "2026-11");
                string wx4IniFile = Path.Combine(wxIniRoot, "xwechat_files", "wxid_v4_ini", "msg", "file");
                Directory.CreateDirectory(wx3IniFileMonth);
                Directory.CreateDirectory(wx3IniAttach);
                Directory.CreateDirectory(wx3DocsFile);
                Directory.CreateDirectory(wx4DocsFileMonth);
                Directory.CreateDirectory(wx4IniFile);

                string realWeChatIni = Path.Combine(tempDir, "3ebffe94.ini");
                WriteUtf8Text(realWeChatIni, wxIniRoot + "\n");

                List<string> wxDiscovered = WeChatPathDiscovery.DiscoverWeChatWatchPaths(
                    wxDocsRoot,
                    realWeChatIni,
                    new[] { "auto", wx3IniFile, Path.Combine(tempDir, "WxNotExist") });
                TestAssert.Equal(5, wxDiscovered.Count, "微信 3.x/4.0 探测返回真实存在且去重后的 5 个目录");
                TestAssert.Equal(Path.GetFullPath(wx3IniFile), wxDiscovered[0], "微信 3.x 优先探测 ini 根下的 FileStorage\\File");
                TestAssert.Equal(Path.GetFullPath(wx3IniAttach), wxDiscovered[1], "微信 3.x 探测 ini 根下的 FileStorage\\MsgAttach");
                TestAssert.Equal(Path.GetFullPath(wx3DocsFile), wxDiscovered[2], "微信 3.x 其次回落文档目录下的 WeChat Files");
                TestAssert.Equal(Path.GetFullPath(wx4DocsFile), wxDiscovered[3], "微信 4.0 优先探测文档目录下的 xwechat_files\\msg\\file");
                TestAssert.Equal(Path.GetFullPath(wx4IniFile), wxDiscovered[4], "微信 4.0 其次探测 ini 根下的 xwechat_files\\msg\\file");

                // MyDocument: 与 ini 缺失均静默回落文档目录中的 xwechat_files / WeChat Files
                string myDocIni = Path.Combine(tempDir, "3ebffe94_mydoc.ini");
                WriteUtf8Text(myDocIni, "MyDocument:");
                List<string> wxFallbackMyDoc = WeChatPathDiscovery.DiscoverWeChatWatchPaths(wxDocsRoot, myDocIni, null);
                TestAssert.Equal(2, wxFallbackMyDoc.Count, "MyDocument: 回落文档目录命中 WeChat Files 与 xwechat_files 共 2 个目录");
                List<string> wxFallbackMissing = WeChatPathDiscovery.DiscoverWeChatWatchPaths(wxDocsRoot, missingWeChatIni, null);
                TestAssert.Equal(2, wxFallbackMissing.Count, "ini 缺失时静默回落文档目录命中 2 个目录");

                // 3. QQ UserDataInfo.ini 容错解析与多级回落顺序
                string qqIniContent =
                    "; QQ config comment\r\n" +
                    "[UserDataSet]\r\n" +
                    "UserDataSavePathType=2\r\n" +
                    "InstallPath=C:\\Program Files\\Tencent\\QQ\r\n" +
                    "RelativeBad=Tencent Files\r\n" +
                    "UserDataSavePath=\"D:\\QQData\\Tencent Files\\\"\r\n" +
                    "# duplicate entry\r\n" +
                    "BackupPath=d:\\qqdata\\tencent files\r\n" +
                    "E:\\ExtraQQ\\Tencent Files\r\n";
                List<string> parsedQqIni = QqPathDiscovery.ParseUserDataInfoIni(qqIniContent);
                TestAssert.Equal(2, parsedQqIni.Count, "ParseUserDataInfoIni 容错提取并去重 2 条 Tencent Files 绝对路径");
                TestAssert.Equal(@"D:\QQData\Tencent Files", parsedQqIni[0], "ParseUserDataInfoIni 去除引号与尾部斜杠");
                TestAssert.Equal(@"E:\ExtraQQ\Tencent Files", parsedQqIni[1], "ParseUserDataInfoIni 支持无键名纯路径行并忽略非 Tencent Files 行");
                TestAssert.Equal(0, QqPathDiscovery.ParseUserDataInfoIni(null).Count, "ParseUserDataInfoIni 对 null 返回空列表");

                string qqIniRoot = Path.Combine(tempDir, "QqIniRoot");
                string qqDocsRoot = Path.Combine(tempDir, "QqDocsRoot");
                string qqDriveRoot = Path.Combine(tempDir, "QqDriveD");
                string qqIniNtRecv = Path.Combine(qqIniRoot, "Tencent Files", "10001", "nt_qq", "nt_data", "File", "Recv");
                string qqDocsLegacyRecv = Path.Combine(qqDocsRoot, "Tencent Files", "20002", "FileRecv");
                string qqDriveNtRecv = Path.Combine(qqDriveRoot, "Tencent Files", "30003", "nt_qq", "nt_data", "File", "Recv");
                Directory.CreateDirectory(qqIniNtRecv);
                Directory.CreateDirectory(qqDocsLegacyRecv);
                Directory.CreateDirectory(qqDriveNtRecv);

                string qqIniFile = Path.Combine(tempDir, "UserDataInfo.ini");
                WriteUtf8Text(
                    qqIniFile,
                    "[UserDataSet]\r\nUserDataSavePath=" + Path.Combine(qqIniRoot, "Tencent Files") + "\r\n");

                List<string> qqDiscovered = QqPathDiscovery.DiscoverQqWatchPaths(
                    qqDocsRoot,
                    new[] { "auto", qqIniNtRecv },
                    qqIniFile,
                    new[] { qqDriveRoot, Path.Combine(tempDir, "QqDriveMissing") });
                TestAssert.Equal(3, qqDiscovered.Count, "QQ 路径探测按 ini->文档->固定盘根 命中全部 3 个去重目录");
                TestAssert.Equal(Path.GetFullPath(qqIniNtRecv), qqDiscovered[0], "QQ 候选顺序第1优先为 UserDataInfo.ini");
                TestAssert.Equal(Path.GetFullPath(qqDocsLegacyRecv), qqDiscovered[1], "QQ 候选顺序第2优先为 文档\\Tencent Files");
                TestAssert.Equal(Path.GetFullPath(qqDriveNtRecv), qqDiscovered[2], "QQ 候选顺序第3优先为 固定盘根\\Tencent Files");

                List<string> qqFallbackNoIni = QqPathDiscovery.DiscoverQqWatchPaths(
                    qqDocsRoot,
                    null,
                    Path.Combine(tempDir, "missing_UserDataInfo.ini"),
                    new[] { qqDriveRoot });
                TestAssert.Equal(2, qqFallbackNoIni.Count, "UserDataInfo.ini 缺失时静默回落文档与固定盘根");

                // 4. EnableDriveSweep 默认值与旧 config.json 自动补齐（不覆盖用户 false、完整配置不重存）
                var freshApp = new AppConfig();
                TestAssert.True(freshApp.EnableDriveSweep, "新构造 AppConfig 默认 EnableDriveSweep == true");

                string oldCfgNoDriveDir = Path.Combine(tempDir, "cfg_no_drivesweep");
                Directory.CreateDirectory(oldCfgNoDriveDir);
                string oldCfgNoDrivePath = Path.Combine(oldCfgNoDriveDir, "config.json");
                string oldCfgFullExtsJson =
                    "{\n" +
                    "  \"LibraryRoot\": \"D:\\\\班级课件库\",\n" +
                    "  \"AllowedExtensions\": [\".ppt\", \".pptx\", \".pps\", \".ppsx\", \".pdf\", \".doc\", \".docx\", \".hht\", \".hhtx\", \".enb\", \".enbx\", \".dps\", \".wps\", \".iwb\", \".notebook\", \".flipchart\", \".flp\"]\n" +
                    "}";
                WriteUtf8Text(oldCfgNoDrivePath, oldCfgFullExtsJson);
                var loadedNoDrive = ConfigManager.LoadOrCreateDefaults(oldCfgNoDriveDir);
                TestAssert.True(loadedNoDrive.Config.EnableDriveSweep, "旧 config.json 缺少 EnableDriveSweep 时自动补齐为 true");
                string savedNoDriveText = ReadUtf8Text(oldCfgNoDrivePath);
                TestAssert.True(savedNoDriveText.Contains("\"EnableDriveSweep\": true"), "补齐后的 EnableDriveSweep=true 已回存磁盘 config.json");

                string cfgFalseDir = Path.Combine(tempDir, "cfg_false_drivesweep");
                Directory.CreateDirectory(cfgFalseDir);
                string cfgFalsePath = Path.Combine(cfgFalseDir, "config.json");
                loadedNoDrive.Config.EnableDriveSweep = false;
                ConfigManager.SaveAppConfig(cfgFalseDir, loadedNoDrive.Config);
                DateTime frozenFalseUtc = new DateTime(2026, 11, 10, 8, 0, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(cfgFalsePath, frozenFalseUtc);
                string rawFalseBefore = ReadUtf8Text(cfgFalsePath);

                var reloadedFalse = ConfigManager.LoadOrCreateDefaults(cfgFalseDir);
                TestAssert.False(reloadedFalse.Config.EnableDriveSweep, "用户显式设置 EnableDriveSweep=false 时加载后保留 false");
                TestAssert.Equal(frozenFalseUtc, File.GetLastWriteTimeUtc(cfgFalsePath), "已含 EnableDriveSweep=false 且扩展名完整时不回存 config.json");
                TestAssert.Equal(rawFalseBefore, ReadUtf8Text(cfgFalsePath), "已含 EnableDriveSweep=false 时磁盘 config.json 原文未改");

                // 5. 英语关键词「派生词」与 rules.json v2 -> v3 自动升级及 .v2.bak 备份
                RulesConfig defaultV3 = ConfigManager.CreateDefaultRulesConfig();
                SubjectRule englishRule = defaultV3.Subjects.Find(s => s != null && string.Equals(s.Name, "英语", StringComparison.Ordinal));
                TestAssert.NotNull(englishRule, "默认规则存在英语类目");
                TestAssert.True(englishRule.Keywords.Contains("派生词"), "默认规则英语类目包含「派生词」");

                var v3Engine = new ClassifierEngine(defaultV3, null);
                var now = new DateTime(2026, 11, 30, 10, 0, 0);
                TestAssert.Equal("英语", v3Engine.Classify("高三英语复习_派生词专项.pptx", now, now), "含「派生词」且含英语分类归属英语");
                TestAssert.Equal("英语", v3Engine.Classify("派生词专题汇总(1).pptx", now, now), "纯「派生词」文件名命中词库分类到英语");

                string v2UpgradeDir = Path.Combine(tempDir, "rules_v2_to_v3");
                Directory.CreateDirectory(v2UpgradeDir);
                string v2RulesPath = Path.Combine(v2UpgradeDir, "rules.json");
                string v2OldJson = "{\n  \"Version\": 2,\n  \"Subjects\": [\n    {\n      \"Name\": \"英语\",\n      \"ColorHex\": \"#1E88E5\",\n      \"Keywords\": [\"阅读理解\"]\n    }\n  ],\n  \"AnswerKeywords\": [\"答案\"]\n}";
                WriteUtf8Text(v2RulesPath, v2OldJson);

                ConfigLoadResult upgradedFromV2 = ConfigManager.LoadOrCreateDefaults(v2UpgradeDir);
                string v2BakPath = v2RulesPath + ".v2.bak";
                TestAssert.True(File.Exists(v2BakPath), "Version=2 升级到 v3 时生成 rules.json.v2.bak 备份");
                TestAssert.Equal(v2OldJson, ReadUtf8Text(v2BakPath), "rules.json.v2.bak 完整保留原 v2 内容");
                TestAssert.Equal(3, upgradedFromV2.Rules.Version, "升级后内存 rules Version == 3");
                SubjectRule upgradedEnglish = upgradedFromV2.Rules.Subjects.Find(s => s != null && s.Name == "英语");
                TestAssert.True(upgradedEnglish != null && upgradedEnglish.Keywords.Contains("派生词"), "升级后英语类目自动包含「派生词」");
                string diskV3Json = ReadUtf8Text(v2RulesPath);
                TestAssert.True(diskV3Json.Contains("\"Version\": 3") && diskV3Json.Contains("派生词"), "升级后磁盘 rules.json 已写出 Version=3 与「派生词」");

                // 6. 纯文件名分类入口 ClassifyByFileName 与 IsClassifiedSubject（护栏口径基础）
                var morningSchedule = new List<ScheduleSlot>
                {
                    new ScheduleSlot
                    {
                        DayOfWeek = 1,
                        StartTime = new TimeSpan(7, 30, 0),
                        EndTime = new TimeSpan(8, 0, 0),
                        Subject = "语文"
                    }
                };
                var scheduledEngine = new ClassifierEngine(defaultV3, morningSchedule);
                TestAssert.Equal("物理", scheduledEngine.ClassifyByFileName("高三物理电磁感应.pptx"), "ClassifyByFileName 显式学科名锁定 -> 物理");
                TestAssert.Equal("英语", scheduledEngine.ClassifyByFileName("派生词专项练习.pptx"), "ClassifyByFileName 关键词命中 -> 英语");
                TestAssert.Equal(ClassifierEngine.UnclassifiedSubject, scheduledEngine.ClassifyByFileName("杂项工作总结.pptx"), "ClassifyByFileName 无命中返回 其他-未归类（不使用课表上下文兜底）");
                TestAssert.True(ClassifierEngine.IsClassifiedSubject("数学"), "IsClassifiedSubject 对真实学科返回 true");
                TestAssert.True(ClassifierEngine.IsClassifiedSubject("班级与综合"), "IsClassifiedSubject 对正式类目「班级与综合」返回 true");
                TestAssert.False(ClassifierEngine.IsClassifiedSubject(ClassifierEngine.UnclassifiedSubject), "IsClassifiedSubject 对「其他-未归类」返回 false");
                TestAssert.False(ClassifierEngine.IsClassifiedSubject(null), "IsClassifiedSubject 对 null 返回 false");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test14_Stage9cOfficeSuiteDetectorAndFontScaleConfig()
        {
            string tempDir = CreateTempSubDir("core_test14_stage9c");
            try
            {
                // 1. OfficeSuiteDetector 探测源顺序：App Paths -> Uninstall (HKLM/HKCU 32/64) -> 常见安装目录
                string appPathWpp = @"D:\CustomApps\WPS\office6\wpp.exe";
                string uninstallWpp = @"E:\Kingsoft\WPS Office\12.1.0.16388\office6\wpp.exe";
                string commonWppOld = @"C:\Users\Teacher\AppData\Local\Kingsoft\WPS Office\11.1.0.1000\office6\wpp.exe";
                string commonWppNew = @"C:\Users\Teacher\AppData\Local\Kingsoft\WPS Office\12.1.0.16388\office6\wpp.exe";
                string commonWpsRoaming = @"C:\Users\Teacher\AppData\Roaming\Kingsoft\WPS Office\12.1.0.16388\office6\wps.exe";
                string commonPpt = @"C:\Program Files\Microsoft Office\root\Office16\POWERPNT.EXE";
                string uninstallSeewo = @"C:\Program Files (x86)\Seewo\EasiNote5\Main\EasiNote.exe";
                string commonSeewo5Exe = @"C:\Program Files (x86)\Seewo\EasiNote5\EasiNote5.exe";
                string uninstallHite = @"D:\Program Files\HiteVision\HiteTouchPro\HiteTouchPro.exe";
                string commonHiteBoard = @"C:\Program Files (x86)\HiteVision\HiteBoard\bin\HiteBoard.exe";

                var existingPriority = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    appPathWpp,
                    uninstallWpp,
                    commonWppOld,
                    commonWppNew
                };

                var fullContext = new OfficeProbeContext
                {
                    AppPathCandidatesProvider = exe =>
                    {
                        if (string.Equals(exe, "wpp.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            return new[] { appPathWpp };
                        }

                        return new string[0];
                    },
                    UninstallEntries = new List<UninstallAppEntry>
                    {
                        new UninstallAppEntry
                        {
                            SubKeyName = "Kingsoft Office",
                            DisplayName = "WPS Office",
                            InstallLocation = @"E:\Kingsoft\WPS Office\12.1.0.16388",
                            DisplayIcon = @"E:\Kingsoft\WPS Office\12.1.0.16388\office6\ksolaunch.exe,0"
                        },
                        new UninstallAppEntry
                        {
                            SubKeyName = "EasiNote5",
                            DisplayName = "希沃白板 5",
                            InstallLocation = @"C:\Program Files (x86)\Seewo\EasiNote5",
                            DisplayIcon = "\"" + uninstallSeewo + "\",0"
                        },
                        new UninstallAppEntry
                        {
                            SubKeyName = "HiteTouchPro",
                            DisplayName = "鸿合白板",
                            InstallLocation = string.Empty,
                            DisplayIcon = string.Empty,
                            UninstallString = "\"D:\\Program Files\\HiteVision\\HiteTouchPro\\uninst.exe\" /S"
                        }
                    },
                    ProgramFilesRoots = new List<string>
                    {
                        @"C:\Program Files",
                        @"C:\Program Files (x86)"
                    },
                    AppDataRoots = new List<string>
                    {
                        @"C:\Users\Teacher\AppData\Local",
                        @"C:\Users\Teacher\AppData\Roaming"
                    },
                    TopSubdirEnumerator = dir =>
                    {
                        if (string.Equals(dir, @"C:\Users\Teacher\AppData\Local\Kingsoft\WPS Office", StringComparison.OrdinalIgnoreCase))
                        {
                            return new[]
                            {
                                @"C:\Users\Teacher\AppData\Local\Kingsoft\WPS Office\11.1.0.1000",
                                @"C:\Users\Teacher\AppData\Local\Kingsoft\WPS Office\12.1.0.16388"
                            };
                        }

                        if (string.Equals(dir, @"C:\Users\Teacher\AppData\Roaming\Kingsoft\WPS Office", StringComparison.OrdinalIgnoreCase))
                        {
                            return new[]
                            {
                                @"C:\Users\Teacher\AppData\Roaming\Kingsoft\WPS Office\12.1.0.16388"
                            };
                        }

                        return new string[0];
                    }
                };

                TestAssert.Equal(
                    appPathWpp,
                    OfficeSuiteDetector.DetectExecutable(OfficeSuiteApp.WpsPresentation, fullContext, existingPriority.Contains),
                    "App Paths 存在时优先命中 App Paths 中的 wpp.exe");

                // 去掉 App Paths 命中后，应回落到 Uninstall 键
                existingPriority.Remove(appPathWpp);
                TestAssert.Equal(
                    uninstallWpp,
                    OfficeSuiteDetector.DetectExecutable(OfficeSuiteApp.WpsPresentation, fullContext, existingPriority.Contains),
                    "App Paths 未命中时回落 Uninstall 键的 wpp.exe");

                // 去掉 Uninstall 命中后，应回落常见安装目录且高版本号 12.x 优先于 11.x
                existingPriority.Remove(uninstallWpp);
                TestAssert.Equal(
                    commonWppNew,
                    OfficeSuiteDetector.DetectExecutable(OfficeSuiteApp.WpsPresentation, fullContext, existingPriority.Contains),
                    "Uninstall 未命中时回落常见安装目录且优先命中较新版本 12.1.0.16388");

                // 2. 五大软件在假候选路径存在性下的全量探测与未命中校验
                var suiteFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    commonPpt,
                    commonWppNew,
                    commonWpsRoaming,
                    uninstallSeewo,
                    uninstallHite
                };

                OfficeSuiteDetectionResult allDetected = OfficeSuiteDetector.DetectAll(fullContext, suiteFiles.Contains);
                TestAssert.Equal(commonPpt, allDetected.PowerPointPath, "常见目录探测命中 PowerPoint POWERPNT.EXE");
                TestAssert.Equal(commonWppNew, allDetected.WpsPresentationPath, "常见目录探测命中 %LOCALAPPDATA% 下 WPS 演示 wpp.exe");
                TestAssert.Equal(commonWpsRoaming, allDetected.WpsWriterPath, "常见目录探测命中 %APPDATA% 下 WPS 文字 wps.exe");
                TestAssert.Equal(uninstallSeewo, allDetected.SeewoEasiNotePath, "Uninstall DisplayIcon(,0) 探测命中希沃白板 EasiNote.exe");
                TestAssert.Equal(uninstallHite, allDetected.HiteBoardPath, "UninstallString 提取目录探测命中鸿合白板 HiteTouchPro.exe");

                // EasiNote5.exe 与 HiteBoard.exe 备选可执行命中校验
                var altSuiteFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    commonSeewo5Exe,
                    commonHiteBoard
                };
                var commonOnlyContext = new OfficeProbeContext
                {
                    ProgramFilesRoots = new List<string> { @"C:\Program Files", @"C:\Program Files (x86)" },
                    AppDataRoots = new List<string>()
                };
                TestAssert.Equal(
                    commonSeewo5Exe,
                    OfficeSuiteDetector.DetectExecutable(OfficeSuiteApp.SeewoEasiNote, commonOnlyContext, altSuiteFiles.Contains),
                    "常见目录探测支持命中 EasiNote5.exe");
                TestAssert.Equal(
                    commonHiteBoard,
                    OfficeSuiteDetector.DetectExecutable(OfficeSuiteApp.HiteBoard, commonOnlyContext, altSuiteFiles.Contains),
                    "常见目录探测支持命中 HiteBoard.exe");

                // 全不存在时全部返回 null 且不误判 WPS 为 PowerPoint
                OfficeSuiteDetectionResult noneDetected = OfficeSuiteDetector.DetectAll(fullContext, _ => false);
                TestAssert.False(noneDetected.HasPowerPoint, "全未安装时 HasPowerPoint == false");
                TestAssert.False(noneDetected.HasWpsPresentation, "全未安装时 HasWpsPresentation == false");
                TestAssert.False(noneDetected.HasWpsWriter, "全未安装时 HasWpsWriter == false");
                TestAssert.False(noneDetected.HasSeewoEasiNote, "全未安装时 HasSeewoEasiNote == false");
                TestAssert.False(noneDetected.HasHiteBoard, "全未安装时 HasHiteBoard == false");

                // DisplayIcon / CommandLine 解析辅助纯函数校验
                TestAssert.Equal(
                    @"C:\Program Files (x86)\Seewo\EasiNote5\Main\EasiNote.exe",
                    OfficeSuiteDetector.NormalizeDisplayIconPath("\"C:\\Program Files (x86)\\Seewo\\EasiNote5\\Main\\EasiNote.exe\",0"),
                    "NormalizeDisplayIconPath 正确剥离引号与 ,0 索引");
                TestAssert.Equal(
                    @"D:\Program Files\HiteVision\HiteTouchPro\uninst.exe",
                    OfficeSuiteDetector.ExtractExecutableFromCommandLine("D:\\Program Files\\HiteVision\\HiteTouchPro\\uninst.exe /S"),
                    "ExtractExecutableFromCommandLine 正确提取带空格无引号路径中的 exe");

                // 3. AppConfig.ViewerFontScale 默认值、旧 config 自动补齐与 Large 持久化往返
                var freshCfg = new AppConfig();
                TestAssert.Equal(AppConfig.FontScaleStandard, freshCfg.ViewerFontScale, "新构造 AppConfig 默认 ViewerFontScale == Standard");
                TestAssert.Equal(AppConfig.FontScaleLarge, AppConfig.NormalizeViewerFontScale("large"), "ViewerFontScale 大小写不敏感规范化为 Large");
                TestAssert.Equal(AppConfig.FontScaleStandard, AppConfig.NormalizeViewerFontScale("unknown"), "未知 ViewerFontScale 安全回落 Standard");

                string legacyCfgDir = Path.Combine(tempDir, "legacy_no_fontscale");
                Directory.CreateDirectory(legacyCfgDir);
                string legacyCfgPath = Path.Combine(legacyCfgDir, "config.json");
                string legacyJson =
                    "{\n" +
                    "  \"LibraryRoot\": \"D:\\\\班级课件库\",\n" +
                    "  \"EnableDriveSweep\": true,\n" +
                    "  \"AllowedExtensions\": [\".ppt\", \".pptx\", \".pps\", \".ppsx\", \".pdf\", \".doc\", \".docx\", \".hht\", \".hhtx\", \".enb\", \".enbx\", \".dps\", \".wps\", \".iwb\", \".notebook\", \".flipchart\", \".flp\"]\n" +
                    "}";
                WriteUtf8Text(legacyCfgPath, legacyJson);

                ConfigLoadResult legacyLoaded = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.Equal(AppConfig.FontScaleStandard, legacyLoaded.Config.ViewerFontScale, "旧 config.json 缺少 ViewerFontScale 时自动补齐为 Standard");
                string savedLegacyText = ReadUtf8Text(legacyCfgPath);
                TestAssert.True(savedLegacyText.Contains("\"ViewerFontScale\": \"Standard\""), "补齐后的 ViewerFontScale=Standard 已回存磁盘 config.json");

                // Large 往返持久化且完整配置再次加载不触发无谓重写
                legacyLoaded.Config.ViewerFontScale = AppConfig.FontScaleLarge;
                TestAssert.True(ConfigManager.SaveAppConfig(legacyCfgDir, legacyLoaded.Config), "SaveAppConfig 保存 Large 成功");
                DateTime frozenLargeUtc = new DateTime(2026, 11, 20, 9, 0, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(legacyCfgPath, frozenLargeUtc);
                string rawLargeBefore = ReadUtf8Text(legacyCfgPath);

                ConfigLoadResult largeReloaded = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.Equal(AppConfig.FontScaleLarge, largeReloaded.Config.ViewerFontScale, "ViewerFontScale=Large 持久化往返保留 Large");
                TestAssert.Equal(frozenLargeUtc, File.GetLastWriteTimeUtc(legacyCfgPath), "已含 ViewerFontScale=Large 时再次加载不改写文件 mtime");
                TestAssert.Equal(rawLargeBefore, ReadUtf8Text(legacyCfgPath), "已含 ViewerFontScale=Large 时磁盘原文保持不变");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test15_V151LibraryDateRepairHelperAndConfig()
        {
            string tempDir = CreateTempSubDir("core_test15_v151");
            try
            {
                // 1. 合法编码日期解析（月目录 + 文件名前缀、闰年、相对路径正反斜杠）
                DateTime parsedDate;
                TestAssert.True(
                    LibraryDateRepairHelper.TryParseEncodedDate("2026-11", "1128_圆锥曲线专题.pptx", out parsedDate),
                    "合法路径段 2026-11/1128_圆锥曲线专题.pptx 解析成功");
                TestAssert.Equal(new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Local), parsedDate, "解析日期精确为 2026-11-28 00:00:00 本地时间");
                TestAssert.Equal(DateTimeKind.Local, parsedDate.Kind, "解析结果 Kind 为 Local");

                TestAssert.True(
                    LibraryDateRepairHelper.TryParseEncodedDate("2024-02", "0229_闰年数学.pptx", out parsedDate),
                    "闰年 2024-02/0229_闰年数学.pptx 解析成功");
                TestAssert.Equal(new DateTime(2024, 2, 29, 0, 0, 0, DateTimeKind.Local), parsedDate, "闰年解析结果为 2024-02-29 00:00:00");

                TestAssert.True(
                    LibraryDateRepairHelper.TryParseEncodedDateFromRelativePath(@"数学\2026-11\1128_函数.pptx", out parsedDate),
                    "反斜杠三段相对路径解析成功");
                TestAssert.Equal(new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Local), parsedDate, "反斜杠相对路径解析日期正确");

                TestAssert.True(
                    LibraryDateRepairHelper.TryParseEncodedDateFromRelativePath("英语/2026-03/0305_Unit1.pdf", out parsedDate),
                    "正斜杠三段相对路径解析成功");
                TestAssert.Equal(new DateTime(2026, 3, 5, 0, 0, 0, DateTimeKind.Local), parsedDate, "正斜杠相对路径解析日期正确");

                // 2. 非法输入与边界拒绝（月份不一致、非法日期如 0230、前缀缺失、文件夹不合规、非三段结构）
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("2026-11", "1028_月份不一致.pptx", out parsedDate),
                    "文件名前缀月份 10 与文件夹月份 11 不一致时解析失败");
                TestAssert.Equal(DateTime.MinValue, parsedDate, "解析失败时输出 DateTime.MinValue");

                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("2026-02", "0230_二月三十.pptx", out parsedDate),
                    "非法日期 0230 解析失败");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("2025-02", "0229_平年二月廿九.pptx", out parsedDate),
                    "平年 2025-02/0229 解析失败");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("2026-04", "0431_四月三十一.pptx", out parsedDate),
                    "小月 0431 解析失败");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("2026-11", "1100_零号.pptx", out parsedDate),
                    "0日 1100 解析失败");

                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("2026-11", "无前缀课件.pptx", out parsedDate),
                    "缺失 MMdd_ 前缀解析失败");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("2026-11", "1128-横杠分隔.pptx", out parsedDate),
                    "MMdd- 非下划线分隔解析失败");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("2026-11", "1128无分隔.pptx", out parsedDate),
                    "MMdd 无下划线解析失败");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("2026-11", "20261128_全日期.pptx", out parsedDate),
                    "yyyyMMdd_ 前缀不匹配 MMdd_ 严格结构");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("2026-11", "1128_", out parsedDate),
                    "仅前缀无原名时解析失败");

                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("2026-1", "0105_单月.pptx", out parsedDate),
                    "月份文件夹 2026-1 不合规解析失败");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("2026_11", "1105_下划线月.pptx", out parsedDate),
                    "月份文件夹 2026_11 不合规解析失败");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("2026-13", "1305_十三月.pptx", out parsedDate),
                    "月份文件夹 2026-13 非法月份解析失败");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDate("0000-11", "1105_零年.pptx", out parsedDate),
                    "年份 0000-11 解析失败");

                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDateFromRelativePath("数学/1128_缺少月目录.pptx", out parsedDate),
                    "缺少月份目录的两段路径解析失败");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDateFromRelativePath("数学/2026-11/子目录/1128_四段路径.pptx", out parsedDate),
                    "超过三层的四段路径解析失败");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDateFromRelativePath("_Config/2026-11/1128_配置.pptx", out parsedDate),
                    "_Config 目录路径被拒绝");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDateFromRelativePath(".hidden/2026-11/1128_隐藏.pptx", out parsedDate),
                    "点开头目录路径被拒绝");
                TestAssert.False(
                    LibraryDateRepairHelper.TryParseEncodedDateFromRelativePath("_tmp/2026-11/1128_临时.pptx", out parsedDate),
                    "下划线开头目录路径被拒绝");

                // 3. 修复判定纯函数（日期相等跳过、不等修复、幂等）
                var encodedTarget = new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Local);
                TestAssert.False(
                    LibraryDateRepairHelper.NeedsRepair(new DateTime(2026, 11, 28, 16, 20, 45, DateTimeKind.Local), encodedTarget),
                    "同日不同时分判定无需修复（保留原始时间）");
                TestAssert.False(
                    LibraryDateRepairHelper.NeedsRepair(new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Local), encodedTarget),
                    "已修复为当天 00:00 后再次判定无需修复（幂等）");
                TestAssert.True(
                    LibraryDateRepairHelper.NeedsRepair(new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Local), encodedTarget),
                    "LastWriteTime 日期与编码日期不同时判定需要修复");
                TestAssert.True(
                    LibraryDateRepairHelper.NeedsRepair(new DateTime(2025, 11, 28, 0, 0, 0, DateTimeKind.Local), encodedTarget),
                    "跨年同月同日判定需要修复");

                // 4. AppConfig.LibraryDateRepairDone 默认值、旧配置自动补齐与往返持久化
                var freshApp = new AppConfig();
                TestAssert.False(freshApp.LibraryDateRepairDone, "新构造 AppConfig 默认 LibraryDateRepairDone == false");

                string legacyCfgDir = Path.Combine(tempDir, "legacy_no_repair_flag");
                Directory.CreateDirectory(legacyCfgDir);
                string legacyCfgPath = Path.Combine(legacyCfgDir, "config.json");
                string legacyJson =
                    "{\n" +
                    "  \"LibraryRoot\": \"D:\\\\班级课件库\",\n" +
                    "  \"EnableDriveSweep\": true,\n" +
                    "  \"ViewerFontScale\": \"Standard\",\n" +
                    "  \"AllowedExtensions\": [\".ppt\", \".pptx\", \".pps\", \".ppsx\", \".pdf\", \".doc\", \".docx\", \".hht\", \".hhtx\", \".enb\", \".enbx\", \".dps\", \".wps\", \".iwb\", \".notebook\", \".flipchart\", \".flp\"]\n" +
                    "}";
                WriteUtf8Text(legacyCfgPath, legacyJson);

                ConfigLoadResult loadedLegacy = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.False(loadedLegacy.Config.LibraryDateRepairDone, "旧 config.json 缺少 LibraryDateRepairDone 时自动补齐为 false");
                string savedLegacyText = ReadUtf8Text(legacyCfgPath);
                TestAssert.True(savedLegacyText.Contains("\"LibraryDateRepairDone\": false"), "补齐后的 LibraryDateRepairDone=false 已回存磁盘 config.json");

                loadedLegacy.Config.LibraryDateRepairDone = true;
                TestAssert.True(ConfigManager.SaveAppConfig(legacyCfgDir, loadedLegacy.Config), "SaveAppConfig 保存 LibraryDateRepairDone=true 成功");
                DateTime frozenDoneUtc = new DateTime(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(legacyCfgPath, frozenDoneUtc);
                string rawDoneBefore = ReadUtf8Text(legacyCfgPath);

                ConfigLoadResult reloadedDone = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.True(reloadedDone.Config.LibraryDateRepairDone, "LibraryDateRepairDone=true 持久化往返保留 true");
                TestAssert.Equal(frozenDoneUtc, File.GetLastWriteTimeUtc(legacyCfgPath), "已含 LibraryDateRepairDone=true 时再次加载不改写 config.json");
                TestAssert.Equal(rawDoneBefore, ReadUtf8Text(legacyCfgPath), "已含 LibraryDateRepairDone=true 时磁盘原文未改");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test16_V16PartASpeedIndexClassifierBuffer()
        {
            string tempDir = CreateTempSubDir("core_test16_v16_parta");
            try
            {
                // 1. LibraryIndexManager 读写、Upsert 保留 archivedAt、MoveOrMerge、Remove、损坏/版本不符降级
                string libRoot = Path.Combine(tempDir, "Lib");
                Directory.CreateDirectory(libRoot);
                var cfg = new AppConfig { LibraryRoot = libRoot };

                TestAssert.Null(LibraryIndexManager.TryLoadSlideItems(libRoot, cfg), "索引缺失时 TryLoadSlideItems 返回 null");

                string slide1 = Path.Combine(libRoot, "数学", "2026-11", "1120_函数专题.pptx");
                string slide2 = Path.Combine(libRoot, "物理", "2026-11", "1125_牛顿定律参考答案.pdf");
                var mod1 = new DateTime(2026, 11, 20, 9, 15, 30, DateTimeKind.Local);
                var mod2 = new DateTime(2026, 11, 25, 14, 0, 0, DateTimeKind.Local);
                var archived1 = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Local);

                TestAssert.True(
                    LibraryIndexManager.UpsertFile(libRoot, slide1, "数学", 4096, mod1, archived1, false),
                    "UpsertFile 成功写入索引条目");
                TestAssert.True(File.Exists(LibraryIndexManager.GetIndexPath(libRoot)), "_Config/library-index.json 已生成");

                List<SlideItem> loaded1 = LibraryIndexManager.TryLoadSlideItems(libRoot, cfg);
                TestAssert.NotNull(loaded1, "有效索引成功加载");
                TestAssert.Equal(1, loaded1.Count, "索引条目数为 1");
                TestAssert.Equal(slide1, loaded1[0].FullPath, "索引还原 FullPath 一致");
                TestAssert.Equal("数学", loaded1[0].Subject, "索引还原学科为数学");
                TestAssert.Equal(4096L, loaded1[0].SizeBytes, "索引还原文件大小一致");
                TestAssert.Equal(mod1, loaded1[0].FileTime, "索引还原文件修改时间一致");
                TestAssert.Equal(archived1, loaded1[0].ArchivedAt, "索引还原入库时间 archivedAt 一致");
                TestAssert.False(loaded1[0].IsAnswer, "索引还原 IsAnswer=false");

                // 增量核对：slide1 文件修改时间和大小变化（如教师编辑保存后），archivedAt 应保留原入库时间；slide2 无预先索引时回落 FileTime
                var editedMod1 = new DateTime(2026, 12, 1, 18, 0, 0, DateTimeKind.Local);
                bool idxUpdated;
                List<SlideItem> reconciled = LibraryIndexManager.ReconcileAndSave(
                    libRoot,
                    new[]
                    {
                        new SlideItem { FullPath = slide1, FileName = "1120_函数专题.pptx", Subject = "数学", SizeBytes = 8192, FileTime = editedMod1, IsAnswer = false },
                        new SlideItem { FullPath = slide2, FileName = "1125_牛顿定律参考答案.pdf", Subject = "物理", SizeBytes = 2048, FileTime = mod2, IsAnswer = true }
                    },
                    out idxUpdated);
                TestAssert.True(idxUpdated, "盘面变化时 ReconcileAndSave 更新索引文件");
                TestAssert.Equal(2, reconciled.Count, "核对后共 2 条");
                SlideItem r1 = reconciled.Find(x => x.FileName == "1120_函数专题.pptx");
                SlideItem r2 = reconciled.Find(x => x.FileName == "1125_牛顿定律参考答案.pdf");
                TestAssert.NotNull(r1, "核对结果包含 slide1");
                TestAssert.Equal(archived1, r1.ArchivedAt, "编辑更新后仍保留原入库时间 archivedAt");
                TestAssert.NotNull(r2, "核对结果包含 slide2");
                TestAssert.Equal(mod2, r2.ArchivedAt, "未记录入库时间的新文件核对重建时降级为 FileTime");

                // MoveOrMergeFile 保留 archivedAt 并更新路径与学科；RemoveFile 移除条目
                string moved1 = Path.Combine(libRoot, "物理", "2026-11", "1120_函数专题.pptx");
                TestAssert.True(
                    LibraryIndexManager.MoveOrMergeFile(libRoot, slide1, moved1, "物理", 8192, editedMod1, false, false),
                    "MoveOrMergeFile 成功更新索引路径");
                List<SlideItem> afterMove = LibraryIndexManager.TryLoadSlideItems(libRoot, cfg);
                SlideItem m1 = afterMove.Find(x => x.FullPath == moved1);
                TestAssert.NotNull(m1, "改科后索引路径已更新到物理");
                TestAssert.Equal(archived1, m1.ArchivedAt, "改科后保留原 archivedAt");
                TestAssert.True(LibraryIndexManager.RemoveFile(libRoot, moved1), "RemoveFile 成功删除索引条目");
                TestAssert.Equal(1, LibraryIndexManager.TryLoadSlideItems(libRoot, cfg).Count, "RemoveFile 后剩余 1 条");

                // 损坏与版本不符静默返回 null
                string indexPath = LibraryIndexManager.GetIndexPath(libRoot);
                WriteUtf8Text(indexPath, "{not-valid-json");
                TestAssert.Null(LibraryIndexManager.TryLoadSlideItems(libRoot, cfg), "索引 JSON 损坏时静默返回 null 不抛异常");

                WriteUtf8Text(indexPath, "{\"version\": 999, \"entries\": []}");
                TestAssert.Null(LibraryIndexManager.TryLoadSlideItems(libRoot, cfg), "索引版本不符时静默返回 null 触发重建");

                WriteUtf8Text(indexPath, "{\"version\": 1, \"entries\": [{\"relativePath\": \"../evil.pptx\", \"subject\": \"数学\", \"month\": \"2026-11\", \"sizeBytes\": 10, \"fileModifiedAt\": \"2026-11-20T09:00:00.0000000+08:00\", \"archivedAt\": \"\", \"isAnswer\": false}]}");
                TestAssert.Null(LibraryIndexManager.TryLoadSlideItems(libRoot, cfg), "非法相对路径穿越时静默返回 null");

                // 2. ClassifierEngine 首字分组索引与线性基线等价回归
                RulesConfig defaultRules = ConfigManager.CreateDefaultRulesConfig();
                var indexedEngine = new ClassifierEngine(defaultRules, null);
                TestAssert.True(indexedEngine.IndexedFirstCharBucketCount > 100, "默认 V3 词库首字分组桶数量大于 100");

                string[] equivalenceSamples = new[]
                {
                    "1128_圆锥曲线专题.pptx",
                    "高三数学压轴题汇编.pptx",
                    "Unit 3 Grammar and Vocabulary.pptx",
                    "派生词专项训练(含答案).docx",
                    "牛顿第二定律与动量守恒综合.pptx",
                    "氧化还原反应方程式配平.pptx",
                    "细胞呼吸与光合作用对比.enbx",
                    "中外历史纲要上册复习.pptx",
                    "喀斯特地貌与三圈环流.pptx",
                    "马克思主义哲学唯物辩证法.pptx",
                    "期中家长会通知与座位表.pptx",
                    "物理数学跨学科_英语词汇.pptx",
                    "   ---  .pptx",
                    string.Empty,
                    "超长干扰前缀_" + new string('x', 80) + "_楞次定律与法拉第电磁感应定律综合应用.pptx",
                    "未知普通文档_20261201.pptx"
                };

                bool allEquivalent = true;
                for (int i = 0; i < equivalenceSamples.Length; i++)
                {
                    string sample = equivalenceSamples[i];
                    string actual = indexedEngine.ClassifyByFileName(sample);
                    string expected = ClassifyByFileNameReferenceLinear(defaultRules, sample);
                    if (!string.Equals(actual, expected, StringComparison.Ordinal))
                    {
                        allEquivalent = false;
                        TestAssert.Fail("分类等价回归", sample + " indexed=" + actual + " linear=" + expected);
                    }
                }
                TestAssert.True(allEquivalent, "首字分组索引分类与线性参考实现 100% 等价");

                // 自定义规则同分裁决顺序等价验证
                var tieRules = new RulesConfig
                {
                    Subjects = new List<SubjectRule>
                    {
                        new SubjectRule { Name = "甲科", Keywords = new List<string> { "Alpha", "alpha", "Beta" } },
                        new SubjectRule { Name = "乙科", Keywords = new List<string> { "Gamma", "Delta" } }
                    }
                };
                var tieEngine = new ClassifierEngine(tieRules, null);
                TestAssert.Equal("甲科", tieEngine.ClassifyByFileName("alpha_gamma.pptx"), "重复大小写词去重后按顺序先出者甲科胜出");
                TestAssert.Equal("乙科", tieEngine.ClassifyByFileName("alpha_gamma_delta.pptx"), "同长度时命中词数更多者乙科胜出");

                // 3. 1MB 拷贝缓冲与跨卷大文件搬运校验
                TestAssert.Equal(1024 * 1024, FileSafetyHelper.CopyBufferSize, "FileSafetyHelper.CopyBufferSize 升级为 1MB (1048576)");
                string bigSrc = Path.Combine(tempDir, "big_src.pptx");
                string bigDest = Path.Combine(tempDir, "dest", "big_dest.pptx");
                WritePatternFile(bigSrc, 2 * 1024 * 1024 + 137);
                byte[] expectedHead = ReadSampleHeader(bigSrc);
                var bigTimeUtc = new DateTime(2026, 11, 15, 11, 22, 33, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(bigSrc, bigTimeUtc);

                TestAssert.True(FileSafetyHelper.SafeMoveCrossVolume(bigSrc, bigDest), "2MB+ 文件跨卷 SafeMoveCrossVolume (1MB+SequentialScan) 成功");
                TestAssert.False(File.Exists(bigSrc), "大文件跨卷移动后源文件已删除");
                TestAssert.True(File.Exists(bigDest), "大文件跨卷移动后目标文件存在");
                TestAssert.Equal(2L * 1024 * 1024 + 137, new FileInfo(bigDest).Length, "大文件跨卷移动后字节数完全一致");
                TestAssert.True(ByteArraysEqual(expectedHead, ReadSampleHeader(bigDest)), "大文件跨卷移动后头部字节一致");
                TestAssert.Equal(bigTimeUtc, File.GetLastWriteTimeUtc(bigDest), "大文件跨卷移动后保留 LastWriteTimeUtc");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test17_V16PartBConfigDesktopSweepNotified()
        {
            string tempDir = CreateTempSubDir("core_test17_v16_partb");
            try
            {
                var freshApp = new AppConfig();
                TestAssert.False(freshApp.DesktopSweepNotified, "新构造 AppConfig 默认 DesktopSweepNotified == false");

                string legacyCfgDir = Path.Combine(tempDir, "legacy_no_desktop_notified");
                Directory.CreateDirectory(legacyCfgDir);
                string legacyCfgPath = Path.Combine(legacyCfgDir, "config.json");
                string legacyJson =
                    "{\n" +
                    "  \"LibraryRoot\": \"D:\\\\班级课件库\",\n" +
                    "  \"EnableDriveSweep\": true,\n" +
                    "  \"ViewerFontScale\": \"Standard\",\n" +
                    "  \"LibraryDateRepairDone\": true,\n" +
                    "  \"AllowedExtensions\": [\".ppt\", \".pptx\", \".pps\", \".ppsx\", \".pdf\", \".doc\", \".docx\", \".hht\", \".hhtx\", \".enb\", \".enbx\", \".dps\", \".wps\", \".iwb\", \".notebook\", \".flipchart\", \".flp\"]\n" +
                    "}";
                WriteUtf8Text(legacyCfgPath, legacyJson);

                ConfigLoadResult loadedLegacy = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.False(loadedLegacy.Config.DesktopSweepNotified, "旧 config.json 缺省 DesktopSweepNotified 时自动补齐为 false");
                TestAssert.True(ReadUtf8Text(legacyCfgPath).Contains("\"DesktopSweepNotified\": false"), "补齐后的 DesktopSweepNotified=false 已回存磁盘 config.json");

                loadedLegacy.Config.DesktopSweepNotified = true;
                TestAssert.True(ConfigManager.SaveAppConfig(legacyCfgDir, loadedLegacy.Config), "SaveAppConfig 保存 DesktopSweepNotified=true 成功");
                DateTime frozenUtc = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(legacyCfgPath, frozenUtc);

                ConfigLoadResult reloaded = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.True(reloaded.Config.DesktopSweepNotified, "DesktopSweepNotified=true 持久化往返保留 true");
                TestAssert.Equal(frozenUtc, File.GetLastWriteTimeUtc(legacyCfgPath), "已含 DesktopSweepNotified=true 时再次加载不改写 config.json");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static string ClassifyByFileNameReferenceLinear(RulesConfig rules, string fileName)
        {
            string matchText = ClassifierEngine.PreprocessFileName(fileName);
            if (string.IsNullOrEmpty(matchText))
            {
                return ClassifierEngine.UnclassifiedSubject;
            }

            string[] explicitSubjects = new[] { "语文", "数学", "英语", "物理", "化学", "生物", "历史", "地理", "政治" };
            string explicitWinner = null;
            int earliestIdx = int.MaxValue;
            for (int i = 0; i < explicitSubjects.Length; i++)
            {
                int idx = matchText.IndexOf(explicitSubjects[i], StringComparison.Ordinal);
                if (idx >= 0 && idx < earliestIdx)
                {
                    earliestIdx = idx;
                    explicitWinner = explicitSubjects[i];
                }
            }
            if (explicitWinner != null)
            {
                return explicitWinner;
            }

            string lowerMatch = matchText.ToLowerInvariant();
            string bestSubject = null;
            int bestMaxLen = 0;
            int bestHits = 0;
            if (rules != null && rules.Subjects != null)
            {
                for (int i = 0; i < rules.Subjects.Count; i++)
                {
                    SubjectRule rule = rules.Subjects[i];
                    if (rule == null || string.IsNullOrWhiteSpace(rule.Name) || rule.Keywords == null)
                    {
                        continue;
                    }

                    int catMax = 0;
                    int catHits = 0;
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int j = 0; j < rule.Keywords.Count; j++)
                    {
                        string kw = rule.Keywords[j];
                        if (string.IsNullOrWhiteSpace(kw))
                        {
                            continue;
                        }

                        string trimmed = kw.Trim();
                        if (lowerMatch.Contains(trimmed.ToLowerInvariant()) && seen.Add(trimmed))
                        {
                            catHits++;
                            if (trimmed.Length > catMax)
                            {
                                catMax = trimmed.Length;
                            }
                        }
                    }

                    if (catHits > 0 && (bestSubject == null || catMax > bestMaxLen || (catMax == bestMaxLen && catHits > bestHits)))
                    {
                        bestMaxLen = catMax;
                        bestHits = catHits;
                        bestSubject = rule.Name.Trim();
                    }
                }
            }

            return bestSubject ?? ClassifierEngine.UnclassifiedSubject;
        }

        private static byte[] BuildLinkInfoLnkBytes(
            byte[] localBaseAnsi,
            byte[] suffixAnsi,
            byte[] localBaseUnicode,
            byte[] suffixUnicode)
        {
            bool hasUnicode = localBaseUnicode != null || suffixUnicode != null;
            uint linkInfoHeaderSize = hasUnicode ? 0x24u : 0x1Cu;

            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                // ShellLinkHeader (76 字节)
                bw.Write((uint)0x4C);
                // 标准 LinkCLSID: 00021401-0000-0000-C000-000000000046
                bw.Write(new byte[]
                {
                    0x01, 0x14, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00,
                    0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46
                });
                // LinkFlags: HasLinkInfo (0x02)
                bw.Write((uint)0x02);
                bw.Write(new byte[76 - 24]);

                // LinkInfo 内容块拼接
                using (var liBody = new MemoryStream())
                {
                    uint cursor = linkInfoHeaderSize;

                    uint localBaseAnsiOffset = 0;
                    if (localBaseAnsi != null)
                    {
                        localBaseAnsiOffset = cursor;
                        liBody.Write(localBaseAnsi, 0, localBaseAnsi.Length);
                        liBody.WriteByte(0);
                        cursor += (uint)localBaseAnsi.Length + 1;
                    }

                    uint suffixAnsiOffset = 0;
                    if (suffixAnsi != null)
                    {
                        suffixAnsiOffset = cursor;
                        liBody.Write(suffixAnsi, 0, suffixAnsi.Length);
                        liBody.WriteByte(0);
                        cursor += (uint)suffixAnsi.Length + 1;
                    }

                    uint localBaseUnicodeOffset = 0;
                    if (localBaseUnicode != null)
                    {
                        localBaseUnicodeOffset = cursor;
                        liBody.Write(localBaseUnicode, 0, localBaseUnicode.Length);
                        liBody.WriteByte(0);
                        liBody.WriteByte(0);
                        cursor += (uint)localBaseUnicode.Length + 2;
                    }

                    uint suffixUnicodeOffset = 0;
                    if (suffixUnicode != null)
                    {
                        suffixUnicodeOffset = cursor;
                        liBody.Write(suffixUnicode, 0, suffixUnicode.Length);
                        liBody.WriteByte(0);
                        liBody.WriteByte(0);
                        cursor += (uint)suffixUnicode.Length + 2;
                    }

                    uint linkInfoSize = cursor;
                    bw.Write(linkInfoSize);
                    bw.Write(linkInfoHeaderSize);
                    // LinkInfoFlags: VolumeIDAndLocalBasePath (0x01)
                    bw.Write((uint)0x01);
                    // VolumeIDOffset (未用置0)
                    bw.Write((uint)0);
                    bw.Write(localBaseAnsiOffset);
                    // CommonNetworkRelativeLinkOffset
                    bw.Write((uint)0);
                    bw.Write(suffixAnsiOffset);

                    if (hasUnicode)
                    {
                        bw.Write(localBaseUnicodeOffset);
                        bw.Write(suffixUnicodeOffset);
                    }

                    byte[] bodyBytes = liBody.ToArray();
                    bw.Write(bodyBytes, 0, bodyBytes.Length);
                }

                // TerminalBlock
                bw.Write((uint)0);
                return ms.ToArray();
            }
        }

        private static byte[] BuildStringDataOnlyLnkBytes(
            bool isUnicode,
            string name,
            string relativePath,
            string workingDir)
        {
            Encoding gbk = Encoding.GetEncoding(936);
            uint flags = 0x04u | 0x08u | 0x10u | (isUnicode ? 0x80u : 0u);

            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write((uint)0x4C);
                bw.Write(new byte[]
                {
                    0x01, 0x14, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00,
                    0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46
                });
                bw.Write(flags);
                bw.Write(new byte[76 - 24]);

                WriteCountedString(bw, name, isUnicode, gbk);
                WriteCountedString(bw, relativePath, isUnicode, gbk);
                WriteCountedString(bw, workingDir, isUnicode, gbk);

                bw.Write((uint)0);
                return ms.ToArray();
            }
        }

        private static void WriteCountedString(BinaryWriter bw, string value, bool isUnicode, Encoding ansiEncoding)
        {
            if (isUnicode)
            {
                byte[] bytes = Encoding.Unicode.GetBytes(value);
                bw.Write((ushort)value.Length);
                bw.Write(bytes);
            }
            else
            {
                byte[] bytes = ansiEncoding.GetBytes(value);
                bw.Write((ushort)bytes.Length);
                bw.Write(bytes);
            }
        }

        private static byte[] BuildEnvBlockLnkBytes(string ansiValue, string unicodeValue)
        {
            Encoding gbk = Encoding.GetEncoding(936);
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write((uint)0x4C);
                bw.Write(new byte[]
                {
                    0x01, 0x14, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00,
                    0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46
                });
                // HasExpString (0x200)
                bw.Write((uint)0x200);
                bw.Write(new byte[76 - 24]);

                // EnvironmentVariableDataBlock (788 bytes = 0x314)
                bw.Write((uint)0x00000314);
                bw.Write((uint)0xA0000001);

                byte[] ansiBuf = new byte[260];
                byte[] ansiRaw = gbk.GetBytes(ansiValue);
                Array.Copy(ansiRaw, 0, ansiBuf, 0, Math.Min(ansiRaw.Length, 259));
                bw.Write(ansiBuf);

                byte[] unicodeBuf = new byte[520];
                byte[] unicodeRaw = Encoding.Unicode.GetBytes(unicodeValue);
                Array.Copy(unicodeRaw, 0, unicodeBuf, 0, Math.Min(unicodeRaw.Length, 518));
                bw.Write(unicodeBuf);

                bw.Write((uint)0);
                return ms.ToArray();
            }
        }

        private static void Test18_V16PartCSecurityAndAccuracy()
        {
            string tempDir = CreateTempSubDir("v16_partc");
            try
            {
                // 1. AppConfig.DriveSweepConfirmed 默认 false + 旧配置缺字段迁移为 false + 持久化往返
                var defaultCfg = new AppConfig();
                TestAssert.False(defaultCfg.DriveSweepConfirmed, "新建 AppConfig 默认 DriveSweepConfirmed=false");

                string legacyCfgDir = Path.Combine(tempDir, "LegacyCfg");
                Directory.CreateDirectory(legacyCfgDir);
                File.WriteAllText(
                    Path.Combine(legacyCfgDir, "config.json"),
                    "{\"LibraryRoot\":\"D:\\\\Lib\",\"MaxFileSizeMB\":50,\"DesktopSweepNotified\":true}",
                    new UTF8Encoding(false));
                ConfigLoadResult legacyLoaded = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.False(legacyLoaded.Config.DriveSweepConfirmed, "旧 config.json 缺 DriveSweepConfirmed 字段自动补为 false");

                legacyLoaded.Config.DriveSweepConfirmed = true;
                TestAssert.True(ConfigManager.SaveAppConfig(legacyCfgDir, legacyLoaded.Config), "SaveAppConfig 写入旧版 DriveSweepConfirmed=true");
                ConfigLoadResult reloaded = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.False(reloaded.Config.DriveSweepConfirmed, "重新读取含 DriveSweepConfirmed=true 的旧配置自动迁移清为 false");

                // 2. SlideContentExtractor + ClassifierEngine.ClassifyWithContentFallback 正文兜底与优先级锁定
                var rules = ConfigManager.CreateDefaultRulesConfig();
                var classifier = new ClassifierEngine(rules, null);

                string contentDir = Path.Combine(tempDir, "ContentSamples");
                Directory.CreateDirectory(contentDir);

                string pptxUnclassified = Path.Combine(contentDir, "未命名课件1.pptx");
                CreateZipXmlFile(
                    pptxUnclassified,
                    "ppt/slides/slide1.xml",
                    "<p:sld xmlns:p=\"urn:p\" xmlns:a=\"urn:a\"><a:t>一次函数与二次函数图像专题训练</a:t></p:sld>");
                TestAssert.Equal("数学", classifier.ClassifyWithContentFallback(pptxUnclassified), "无特征名 PPTX 读取 slide1 正文兜底分类为数学");

                string docxUnclassified = Path.Combine(contentDir, "学习资料2.docx");
                CreateZipXmlFile(
                    docxUnclassified,
                    "word/document.xml",
                    "<w:document xmlns:w=\"urn:w\"><w:body><w:p><w:t>牛顿第二定律与受力分析</w:t></w:p></w:body></w:document>");
                TestAssert.Equal("物理", classifier.ClassifyWithContentFallback(docxUnclassified), "无特征名 DOCX 读取正文兜底分类为物理");

                string pdfUnclassified = Path.Combine(contentDir, "扫描材料3.pdf");
                WriteSimplePdf(pdfUnclassified, "光合作用与叶绿体呼吸作用探究");
                TestAssert.Equal("生物", classifier.ClassifyWithContentFallback(pdfUnclassified), "无特征名 PDF 读取文本流兜底分类为生物");

                string pdfFlate = Path.Combine(contentDir, "压缩材料4.pdf");
                WriteFlatePdf(pdfFlate, "酸化还原与化学方程式配平练习");
                TestAssert.Equal("化学", classifier.ClassifyWithContentFallback(pdfFlate), "FlateDecode 压缩 PDF 提取正文兜底分类为化学");

                string namePrioritySlide = Path.Combine(contentDir, "语文古诗文专题.pptx");
                CreateZipXmlFile(
                    namePrioritySlide,
                    "ppt/slides/slide1.xml",
                    "<p:sld xmlns:p=\"urn:p\" xmlns:a=\"urn:a\"><a:t>数学圆锥曲线三角函数几何</a:t></p:sld>");
                TestAssert.Equal("语文", classifier.ClassifyWithContentFallback(namePrioritySlide), "文件名显式前缀优先级高于正文学科关键词（不被正文带偏）");

                string corruptSlide = Path.Combine(contentDir, "损坏课件9.pptx");
                File.WriteAllBytes(corruptSlide, Encoding.UTF8.GetBytes("NOT-A-VALID-ZIP-CONTENT"));
                TestAssert.Equal(ClassifierEngine.UnclassifiedSubject, classifier.ClassifyWithContentFallback(corruptSlide), "损坏 PPTX 静默降级为 其他-未归类 不抛异常");

                string hugeXmlSlide = Path.Combine(contentDir, "超大正文10.pptx");
                string paddingBody = new string('甲', 300 * 1024) + "数学圆锥曲线";
                CreateZipXmlFile(
                    hugeXmlSlide,
                    "ppt/slides/slide1.xml",
                    "<p:sld xmlns:p=\"urn:p\" xmlns:a=\"urn:a\"><a:t>" + paddingBody + "</a:t></p:sld>");
                string hugeResult = classifier.ClassifyWithContentFallback(hugeXmlSlide);
                TestAssert.Equal(ClassifierEngine.UnclassifiedSubject, hugeResult, "超过 256KB 上限部分被安全截断不无限读取");

                // 3. FileFingerprintHelper 指纹计算、同内容不同名查重与同名同大小不同内容 _2 防覆盖
                string fpLibRoot = Path.Combine(tempDir, "FpLib");
                string fpSubDir = Path.Combine(fpLibRoot, "数学", "2026-11");
                Directory.CreateDirectory(fpSubDir);

                byte[] bigPayloadA = new byte[200 * 1024];
                for (int i = 0; i < bigPayloadA.Length; i++)
                {
                    bigPayloadA[i] = (byte)((i * 31 + 7) & 0xFF);
                }

                byte[] bigPayloadB = (byte[])bigPayloadA.Clone();
                bigPayloadB[bigPayloadB.Length - 10] ^= 0xFF; // 修改末尾 64KB 内的 1 个字节

                string libOrig = Path.Combine(fpSubDir, "导数综合.pptx");
                string srcSameContentDiffName = Path.Combine(contentDir, "重命名副本.pptx");
                string srcSameNameDiffContent = Path.Combine(fpSubDir, "导数综合.pptx");
                string incomingDiffContent = Path.Combine(contentDir, "导数综合.pptx");
                File.WriteAllBytes(libOrig, bigPayloadA);
                File.WriteAllBytes(srcSameContentDiffName, bigPayloadA);
                File.WriteAllBytes(incomingDiffContent, bigPayloadB);

                DateTime now = new DateTime(2026, 12, 1, 10, 0, 0);
                LibraryIndexManager.UpsertFile(fpLibRoot, libOrig, "数学", bigPayloadA.Length, now, now, false);

                TestAssert.True(FileFingerprintHelper.TryAreFingerprintsEqual(libOrig, srcSameContentDiffName), "同内容文件指纹完全一致");
                TestAssert.False(FileFingerprintHelper.TryAreFingerprintsEqual(libOrig, incomingDiffContent), "尾部 64KB 修改 1 字节即改变指纹");

                string matchedDup;
                TestAssert.True(FileFingerprintHelper.FindDuplicateInLibrary(fpLibRoot, srcSameContentDiffName, out matchedDup), "通过索引同 Size 候选 + 指纹识别出同内容不同名重复文件");
                TestAssert.Equal(Path.GetFullPath(libOrig), Path.GetFullPath(matchedDup), "重复命中路径精确对应库内原文件");

                string notDupMatched;
                TestAssert.False(FileFingerprintHelper.FindDuplicateInLibrary(fpLibRoot, incomingDiffContent, out notDupMatched), "同大小不同内容不误判为重复");

                string numberedDest = FileSafetyHelper.ResolveUniqueDestination(fpSubDir, "导数综合.pptx", bigPayloadB.Length, incomingDiffContent);
                TestAssert.Equal(Path.Combine(fpSubDir, "导数综合_2.pptx"), numberedDest, "同文件名同大小不同内容生成 _2 不覆盖不跳过");

                // 缺失索引时回退磁盘查重
                File.Delete(LibraryIndexManager.GetIndexPath(fpLibRoot));
                string fallbackMatched;
                TestAssert.True(FileFingerprintHelper.FindDuplicateInLibrary(fpLibRoot, srcSameContentDiffName, out fallbackMatched), "索引缺失时安全退回磁盘扫描按大小+指纹查重");

                // 4. OperationLogManager 滚动上限 200 条、损坏容错、撤销与原路径占用拒覆盖
                string opLibRoot = Path.Combine(tempDir, "OpLib");
                Directory.CreateDirectory(opLibRoot);
                for (int i = 1; i <= 205; i++)
                {
                    OperationLogManager.AppendMoveRecord(
                        opLibRoot,
                        Path.Combine(tempDir, "src_" + i + ".pptx"),
                        Path.Combine(opLibRoot, "数学", "2026-12", "dest_" + i + ".pptx"),
                        now.AddMinutes(i),
                        1024 + i,
                        "数学");
                }

                List<OperationLogEntry> rolled = OperationLogManager.LoadEntries(opLibRoot);
                TestAssert.Equal(OperationLogDocument.MaxEntries, rolled.Count, "OperationLog 滚动上限保持 200 条");
                TestAssert.Equal(Path.Combine(tempDir, "src_6.pptx"), rolled[0].SourcePath, "超出 200 条后淘汰最旧第 1~5 条保留第 6~205 条");
                TestAssert.Equal(Path.Combine(tempDir, "src_205.pptx"), OperationLogManager.TryPeekLatest(opLibRoot).SourcePath, "TryPeekLatest 返回最新第 205 条");

                string undoSrc = Path.Combine(tempDir, "UndoOrigin", "物理实验.pptx");
                string undoDestDir = Path.Combine(opLibRoot, "物理", "2026-12");
                string undoDest = Path.Combine(undoDestDir, "1201_物理实验.pptx");
                Directory.CreateDirectory(undoDestDir);
                File.WriteAllBytes(undoDest, Encoding.UTF8.GetBytes("undo-payload"));
                LibraryIndexManager.UpsertFile(opLibRoot, undoDest, "物理", 12, now, now, false);
                OperationLogManager.AppendMoveRecord(opLibRoot, undoSrc, undoDest, now, 12, "物理");

                // 4a. 原路径已被占用时拒绝覆盖
                Directory.CreateDirectory(Path.GetDirectoryName(undoSrc));
                File.WriteAllBytes(undoSrc, Encoding.UTF8.GetBytes("occupied"));
                UndoArchiveResult conflictUndo = OperationLogManager.UndoLatestArchive(opLibRoot);
                TestAssert.False(conflictUndo.Success, "原路径已被占用时 UndoLatestArchive 拒绝覆盖");
                TestAssert.Equal("SourceOccupied", conflictUndo.ErrorCode, "返回 SourceOccupied 错误码");
                TestAssert.True(File.Exists(undoDest), "冲突拒绝后库内文件保留未动");

                // 4b. 原路径空出后正常移回并更新索引+日志
                File.Delete(undoSrc);
                UndoArchiveResult okUndo = OperationLogManager.UndoLatestArchive(opLibRoot);
                TestAssert.True(okUndo.Success, "原路径空出后撤销成功将文件移回原位");
                TestAssert.True(File.Exists(undoSrc), "撤销后源文件恢复至原路径");
                TestAssert.False(File.Exists(undoDest), "撤销后库内目标文件已移除");
                List<SlideItem> afterUndoIdx = LibraryIndexManager.TryLoadSlideItems(opLibRoot, new AppConfig { LibraryRoot = opLibRoot });
                TestAssert.False(afterUndoIdx.Exists(s => string.Equals(s.FullPath, undoDest, StringComparison.OrdinalIgnoreCase)), "撤销后从 _Config/library-index.json 移除条目");

                File.WriteAllText(OperationLogManager.GetLogPath(opLibRoot), "{corrupt json", new UTF8Encoding(false));
                TestAssert.Equal(0, OperationLogManager.LoadEntries(opLibRoot).Count, "operation-log.json 损坏时静默降级为空列表");

                // 5. DriveSweepPreviewManager 预览、按科汇总、确认执行(跳过消失与变更文件)及持久化确认
                string pvLib = Path.Combine(tempDir, "PreviewLib");
                string pvSrcDir = Path.Combine(tempDir, "PreviewSrc");
                Directory.CreateDirectory(Path.Combine(pvLib, "_Config"));
                Directory.CreateDirectory(pvSrcDir);

                var pvCfg = new AppConfig { LibraryRoot = pvLib, DriveSweepConfirmed = false };
                string validFile = Path.Combine(pvSrcDir, "函数专题.pptx");
                string missingFile = Path.Combine(pvSrcDir, "已删除物理.pptx");
                string changedFile = Path.Combine(pvSrcDir, "大小已改化学.pptx");
                File.WriteAllBytes(validFile, new byte[1200]);
                File.WriteAllBytes(changedFile, new byte[800]);

                var pvItems = new List<DriveSweepPreviewEntry>
                {
                    new DriveSweepPreviewEntry { SourcePath = validFile, Subject = "数学", SizeBytes = 1200 },
                    new DriveSweepPreviewEntry { SourcePath = missingFile, Subject = "物理", SizeBytes = 500 },
                    new DriveSweepPreviewEntry { SourcePath = changedFile, Subject = "化学", SizeBytes = 800 }
                };
                TestAssert.True(DriveSweepPreviewManager.SavePreview(pvLib, pvItems, now), "保存全盘预览文件成功");
                File.WriteAllBytes(changedFile, new byte[950]); // 确认前修改大小

                var pvLogs = new List<string>();
                DriveSweepConfirmResult confirmRes = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    pvLib,
                    pvCfg,
                    rules,
                    now,
                    msg => pvLogs.Add(msg));
                TestAssert.True(confirmRes.Completed, "确认执行预览完成");
                TestAssert.Equal(1, confirmRes.MovedCount, "仅搬运 1 份仍存在且大小未变的课件");
                TestAssert.Equal(1, confirmRes.SkippedMissingCount, "已消失课件计入跳过并记日志");
                TestAssert.Equal(1, confirmRes.SkippedChangedCount, "大小变更课件计入跳过并记日志");
                TestAssert.False(File.Exists(validFile), "合法课件已安全移入库内");
                TestAssert.True(File.Exists(changedFile), "大小已变更文件保留原地不被搬移");
                TestAssert.False(pvCfg.DriveSweepConfirmed, "确认执行后不写 DriveSweepConfirmed=true（保持 false）");
                TestAssert.Null(DriveSweepPreviewManager.TryLoadPreview(pvLib), "确认后清空 drive-sweep-preview.json");
                TestAssert.True(OperationLogManager.TryPeekLatest(pvLib) != null, "确认搬运写入 operation-log.json");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void CreateZipXmlFile(string zipPath, string entryPath, string xmlContent)
        {
            using (var fs = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var archive = new ZipArchive(fs, ZipArchiveMode.Create, false))
            {
                ZipArchiveEntry entry = archive.CreateEntry(entryPath);
                using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
                {
                    writer.Write(xmlContent);
                }
            }
        }

        private static void WriteSimplePdf(string path, string text)
        {
            string body = "%PDF-1.4\n1 0 obj << /Length 64 >> stream\nBT /F1 12 Tf 72 720 Td (" + text + ") Tj ET\nendstream\n%%EOF\n";
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes(body));
        }

        private static void WriteFlatePdf(string path, string text)
        {
            byte[] content = Encoding.UTF8.GetBytes("BT /F1 12 Tf 72 720 Td (" + text + ") Tj ET");
            byte[] deflated;
            using (var ms = new MemoryStream())
            {
                ms.WriteByte(0x78);
                ms.WriteByte(0x9C);
                using (var df = new DeflateStream(ms, CompressionMode.Compress, true))
                {
                    df.Write(content, 0, content.Length);
                }

                deflated = ms.ToArray();
            }

            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] header = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj << /Filter /FlateDecode >> stream\n");
                byte[] footer = Encoding.ASCII.GetBytes("\nendstream\nendobj\n%%EOF\n");
                fs.Write(header, 0, header.Length);
                fs.Write(deflated, 0, deflated.Length);
                fs.Write(footer, 0, footer.Length);
            }
        }

        private static void Test19_V16PartDSkinThemeConfig()
        {
            string tempDir = CreateTempSubDir("v16_partd_cfg");
            try
            {
                var defCfg = new AppConfig();
                TestAssert.Equal(AppConfig.SkinThemeTeal, defCfg.SkinTheme, "新建 AppConfig 默认 SkinTheme 为 Teal");
                TestAssert.Equal(AppConfig.SkinThemeWarmPaper, AppConfig.NormalizeSkinTheme("warmpaper"), "NormalizeSkinTheme 大小写不敏感匹配 WarmPaper");
                TestAssert.Equal(AppConfig.SkinThemeTeal, AppConfig.NormalizeSkinTheme("unknown-skin"), "未知 SkinTheme 归一化回退默认 Teal");
                TestAssert.Equal(AppConfig.SkinThemeTeal, AppConfig.NormalizeSkinTheme(null), "null SkinTheme 归一化回退默认 Teal");

                string legacyCfgDir = Path.Combine(tempDir, "LegacySkinCfg");
                Directory.CreateDirectory(legacyCfgDir);
                File.WriteAllText(
                    Path.Combine(legacyCfgDir, "config.json"),
                    "{\"LibraryRoot\":\"D:\\\\Lib\",\"MaxFileSizeMB\":50,\"DriveSweepConfirmed\":true}",
                    new UTF8Encoding(false));

                ConfigLoadResult upgraded = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.Equal(AppConfig.SkinThemeTeal, upgraded.Config.SkinTheme, "旧 config.json 缺 SkinTheme 字段自动升级为 Teal");

                upgraded.Config.SkinTheme = AppConfig.SkinThemeWarmPaper;
                TestAssert.True(ConfigManager.SaveAppConfig(legacyCfgDir, upgraded.Config), "持久化 SkinTheme=WarmPaper 成功");
                ConfigLoadResult reloadedWarm = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.Equal(AppConfig.SkinThemeWarmPaper, reloadedWarm.Config.SkinTheme, "重新加载 config.json 保持 WarmPaper");

                reloadedWarm.Config.SkinTheme = AppConfig.SkinThemeTeal;
                TestAssert.True(ConfigManager.SaveAppConfig(legacyCfgDir, reloadedWarm.Config), "切回 SkinTheme=Teal 并持久化成功");
                ConfigLoadResult reloadedTeal = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.Equal(AppConfig.SkinThemeTeal, reloadedTeal.Config.SkinTheme, "重新加载 config.json 保持 Teal");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test20_V16AddendumShortcutSelfHeal()
        {
            string tempDir = CreateTempSubDir("v16_addendum_shortcut");
            try
            {
                string oldExe = @"D:\OldSlideKeeper\v1.5.3\SlideKeeper.exe";
                string newExe = @"D:\NewSlideKeeper\v1.6.0\SlideKeeper.exe";

                var writes = new List<KeyValuePair<string, ShortcutSpec>>();
                Action<string, ShortcutSpec> recordingWriter = (path, spec) =>
                {
                    writes.Add(new KeyValuePair<string, ShortcutSpec>(path, spec));
                    string serialized = string.Join(
                        "|",
                        spec.TargetPath,
                        spec.WorkingDirectory,
                        spec.Arguments,
                        spec.IconPath,
                        spec.IconIndex.ToString(),
                        spec.Description);
                    WriteUtf8Text(path, serialized);
                };

                // 场景 ① ③ ⑤：换版保留 _Config/config.json (FirstRunCompleted=true, AutoStartEnabled=true)，
                // 桌面与启动目录原有 .lnk 均指向旧 exe -> 首运自动化跳过，自愈仍执行并重写指向当前 exe
                string cfgDir1 = Path.Combine(tempDir, "cfg1");
                string desktop1 = Path.Combine(tempDir, "desktop1");
                string startup1 = Path.Combine(tempDir, "startup1");
                Directory.CreateDirectory(cfgDir1);
                Directory.CreateDirectory(desktop1);
                Directory.CreateDirectory(startup1);

                var persistedCfg = new AppConfig
                {
                    LibraryRoot = Path.Combine(tempDir, "lib1"),
                    FirstRunCompleted = true,
                    AutoStartEnabled = true
                };
                TestAssert.True(ConfigManager.SaveAppConfig(cfgDir1, persistedCfg), "保存换版保留的 config.json 成功");
                AppConfig loadedCfg1 = ConfigManager.LoadOrCreateDefaults(cfgDir1).Config;
                TestAssert.True(loadedCfg1.FirstRunCompleted, "换版加载配置保持 FirstRunCompleted=true");

                string desktopLnk1 = Path.Combine(desktop1, ShortcutHelper.ShortcutFileName);
                string startupLnk1 = Path.Combine(startup1, ShortcutHelper.ShortcutFileName);
                WriteUtf8Text(desktopLnk1, oldExe + "||");
                WriteUtf8Text(startupLnk1, oldExe + "|--autostart|");

                var infoLogs1 = new List<string>();
                var warnLogs1 = new List<string>();
                ShortcutHelper.RunFirstRunAutomationIfNeeded(
                    loadedCfg1,
                    cfgDir1,
                    desktop1,
                    startup1,
                    newExe,
                    recordingWriter,
                    msg => infoLogs1.Add(msg),
                    msg => warnLogs1.Add(msg));
                TestAssert.Equal(0, writes.Count, "FirstRunCompleted=true 时首运自动化保持跳过不写快捷方式");

                ShortcutHelper.HealShortcutsOnStartup(
                    loadedCfg1,
                    desktop1,
                    startup1,
                    newExe,
                    recordingWriter,
                    msg => infoLogs1.Add(msg),
                    msg => warnLogs1.Add(msg));

                TestAssert.Equal(2, writes.Count, "⑤ FirstRunCompleted=true 时自愈仍执行并重写启动项与已存在桌面快捷方式");
                TestAssert.True(loadedCfg1.FirstRunCompleted, "自愈不改变 FirstRunCompleted 语义");
                TestAssert.Equal(0, warnLogs1.Count, "正常自愈无 Warn 日志");

                ShortcutSpec healedStartupSpec = writes[0].Value;
                ShortcutSpec healedDesktopSpec = writes[1].Value;
                TestAssert.Equal(startupLnk1, writes[0].Key, "① 先重写启动文件夹 课件管家.lnk");
                TestAssert.Equal(newExe, healedStartupSpec.TargetPath, "① 旧路径启动项 + 自启开 -> 自愈后指向当前 exe");
                TestAssert.Equal(@"D:\NewSlideKeeper\v1.6.0", healedStartupSpec.WorkingDirectory, "① 启动项工作目录与 BuildShortcutSpec 一致");
                TestAssert.Equal(ShortcutHelper.AutoStartArgument, healedStartupSpec.Arguments, "① 启动项保留 --autostart 参数");
                TestAssert.Equal("SlideKeeper 后台静默收集与课件管理", healedStartupSpec.Description, "① 启动项描述文案与 BuildShortcutSpec 一致");

                TestAssert.Equal(desktopLnk1, writes[1].Key, "③ 重写已存在的桌面 课件管家.lnk");
                TestAssert.Equal(newExe, healedDesktopSpec.TargetPath, "③ 桌面 .lnk 存在且指向旧路径 -> 被重写为当前 exe");
                TestAssert.Equal(@"D:\NewSlideKeeper\v1.6.0", healedDesktopSpec.WorkingDirectory, "③ 桌面工作目录与 BuildShortcutSpec 一致");
                TestAssert.Equal(string.Empty, healedDesktopSpec.Arguments, "③ 桌面快捷方式保持无参数");
                TestAssert.Equal("SlideKeeper 课件助手", healedDesktopSpec.Description, "③ 桌面快捷方式描述文案与 BuildShortcutSpec 一致");
                TestAssert.True(ReadUtf8Text(startupLnk1).Contains(newExe), "磁盘启动项 .lnk 内容已更新为新 exe");
                TestAssert.True(ReadUtf8Text(desktopLnk1).Contains(newExe), "磁盘桌面 .lnk 内容已更新为新 exe");
                TestAssert.Equal(1, Directory.GetFiles(desktop1).Length, "桌面目录无重复快捷方式文件");
                TestAssert.Equal(1, Directory.GetFiles(startup1).Length, "启动目录无重复快捷方式文件");

                // 场景 ⑥：同一路径未变化时再次自愈 -> 逐字节等价、无重复文件
                byte[] desktopBeforeSamePath = File.ReadAllBytes(desktopLnk1);
                byte[] startupBeforeSamePath = File.ReadAllBytes(startupLnk1);
                ShortcutHelper.HealShortcutsOnStartup(
                    loadedCfg1,
                    desktop1,
                    startup1,
                    newExe,
                    recordingWriter,
                    msg => infoLogs1.Add(msg),
                    msg => warnLogs1.Add(msg));
                TestAssert.True(
                    ByteArraysEqual(desktopBeforeSamePath, File.ReadAllBytes(desktopLnk1)),
                    "同路径再次自愈后桌面 .lnk 逐字节等价");
                TestAssert.True(
                    ByteArraysEqual(startupBeforeSamePath, File.ReadAllBytes(startupLnk1)),
                    "同路径再次自愈后启动 .lnk 逐字节等价");
                TestAssert.Equal(1, Directory.GetFiles(desktop1).Length, "同路径再次自愈桌面目录仍仅 1 个文件");
                TestAssert.Equal(1, Directory.GetFiles(startup1).Length, "同路径再次自愈启动目录仍仅 1 个文件");

                // 场景 ② ④：自启关 + 启动 .lnk 存在 -> 删除；桌面 .lnk 不存在 -> 仍不存在
                string desktop2 = Path.Combine(tempDir, "desktop2");
                string startup2 = Path.Combine(tempDir, "startup2");
                Directory.CreateDirectory(desktop2);
                Directory.CreateDirectory(startup2);

                string startupLnk2 = Path.Combine(startup2, ShortcutHelper.ShortcutFileName);
                string desktopLnk2 = Path.Combine(desktop2, ShortcutHelper.ShortcutFileName);
                WriteUtf8Text(startupLnk2, oldExe + "|--autostart|");

                var cfgOffNoDesktop = new AppConfig
                {
                    FirstRunCompleted = true,
                    AutoStartEnabled = false
                };
                var infoLogs2 = new List<string>();
                var warnLogs2 = new List<string>();
                writes.Clear();

                ShortcutHelper.HealShortcutsOnStartup(
                    cfgOffNoDesktop,
                    desktop2,
                    startup2,
                    newExe,
                    recordingWriter,
                    msg => infoLogs2.Add(msg),
                    msg => warnLogs2.Add(msg));

                TestAssert.False(ShortcutHelper.IsAutoStartShortcutPresent(startup2), "② 自启关 + .lnk 存在 -> 自愈后被删除");
                TestAssert.False(File.Exists(desktopLnk2), "④ 桌面 .lnk 不存在 -> 自愈后仍不存在（不主动重建）");
                TestAssert.Equal(0, writes.Count, "自启关且桌面不存在时未执行写入");
                TestAssert.Equal(0, warnLogs2.Count, "正常删除与跳过无 Warn 日志");

                // 场景 ⑦：自启开但启动项缺失 + 桌面缺失 -> 仅补齐启动项，桌面仍不主动重建
                var cfgOnNoDesktop = new AppConfig
                {
                    FirstRunCompleted = true,
                    AutoStartEnabled = true
                };
                ShortcutHelper.HealShortcutsOnStartup(
                    cfgOnNoDesktop,
                    desktop2,
                    startup2,
                    newExe,
                    recordingWriter,
                    msg => infoLogs2.Add(msg),
                    msg => warnLogs2.Add(msg));
                TestAssert.True(ShortcutHelper.IsAutoStartShortcutPresent(startup2), "自启开且缺失时自愈自动补齐启动项");
                TestAssert.False(File.Exists(desktopLnk2), "桌面 .lnk 不存在时即使自启开也绝不重建桌面快捷方式");

                // 场景 ⑧：自愈失败只记 Warn 日志，不抛异常、不阻断启动
                string desktop3 = Path.Combine(tempDir, "desktop3");
                string startup3 = Path.Combine(tempDir, "startup3");
                Directory.CreateDirectory(desktop3);
                Directory.CreateDirectory(startup3);
                WriteUtf8Text(Path.Combine(desktop3, ShortcutHelper.ShortcutFileName), oldExe);
                WriteUtf8Text(Path.Combine(startup3, ShortcutHelper.ShortcutFileName), oldExe);

                Action<string, ShortcutSpec> failingWriter = (path, spec) =>
                {
                    throw new UnauthorizedAccessException("模拟权限不足");
                };
                var failWarns = new List<string>();
                ShortcutHelper.HealShortcutsOnStartup(
                    loadedCfg1,
                    desktop3,
                    startup3,
                    newExe,
                    failingWriter,
                    null,
                    msg => failWarns.Add(msg));
                TestAssert.Equal(2, failWarns.Count, "写入失败时静默捕获不抛异常并记录桌面与自启共 2 条 Warn");

                var emptyDirWarns = new List<string>();
                ShortcutHelper.HealShortcutsOnStartup(
                    loadedCfg1,
                    string.Empty,
                    string.Empty,
                    newExe,
                    recordingWriter,
                    null,
                    msg => emptyDirWarns.Add(msg));
                TestAssert.Equal(2, emptyDirWarns.Count, "目录为空时安全降级记录 Warn 而不阻断启动");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test21_V16Addendum2ShortcutRenameAndLegacyCleanup()
        {
            TestAssert.Equal("课件管家.lnk", ShortcutHelper.ShortcutFileName, "ShortcutHelper.ShortcutFileName 已改为 课件管家.lnk");
            TestAssert.Equal("SlideKeeper.lnk", ShortcutHelper.LegacyShortcutFileName, "ShortcutHelper.LegacyShortcutFileName 保留 SlideKeeper.lnk 供兼容清理");

            ShortcutSpec spec = ShortcutHelper.BuildShortcutSpec(ShortcutKind.Desktop, @"D:\SlideKeeper\SlideKeeper.exe");
            TestAssert.Equal("课件管家.lnk", spec.ShortcutFileName, "ShortcutSpec.ShortcutFileName 同步为 课件管家.lnk");
            TestAssert.Equal(@"D:\SlideKeeper\SlideKeeper.exe", spec.TargetPath, "exe 本名保持 SlideKeeper.exe 不动");

            string tempDir = CreateTempSubDir("v16_addendum2_shortcut_rename");
            try
            {
                string oldExe = @"D:\OldSlideKeeper\v1.5.3\SlideKeeper.exe";
                string newExe = @"D:\NewSlideKeeper\v1.6.0\SlideKeeper.exe";

                Action<string, ShortcutSpec> stubWriter = (path, s) =>
                {
                    WriteUtf8Text(path, s.TargetPath + "|" + s.Arguments + "|" + s.Description);
                };

                // 场景 1：首次运行前桌面/启动文件夹已有旧名 SlideKeeper.lnk -> 旧名被清除且新名 课件管家.lnk 生成
                string cfgDir1 = Path.Combine(tempDir, "cfg1");
                string desktop1 = Path.Combine(tempDir, "desktop1");
                string startup1 = Path.Combine(tempDir, "startup1");
                Directory.CreateDirectory(cfgDir1);
                Directory.CreateDirectory(desktop1);
                Directory.CreateDirectory(startup1);

                string legacyDesktop1 = ShortcutHelper.BuildLegacyDesktopShortcutPath(desktop1);
                string legacyStartup1 = ShortcutHelper.BuildLegacyStartupShortcutPath(startup1);
                string newDesktop1 = ShortcutHelper.BuildDesktopShortcutPath(desktop1);
                string newStartup1 = ShortcutHelper.BuildStartupShortcutPath(startup1);

                WriteUtf8Text(legacyDesktop1, oldExe);
                WriteUtf8Text(legacyStartup1, oldExe + "|--autostart");

                var firstRunCfg = new AppConfig { FirstRunCompleted = false, AutoStartEnabled = true };
                var info1 = new List<string>();
                var warn1 = new List<string>();
                ShortcutHelper.RunFirstRunAutomationIfNeeded(
                    firstRunCfg,
                    cfgDir1,
                    desktop1,
                    startup1,
                    newExe,
                    stubWriter,
                    msg => info1.Add(msg),
                    msg => warn1.Add(msg));

                TestAssert.False(File.Exists(legacyDesktop1), "首次运行时桌面旧名 SlideKeeper.lnk 被清除");
                TestAssert.False(File.Exists(legacyStartup1), "首次运行时启动文件夹旧名 SlideKeeper.lnk 被清除");
                TestAssert.True(File.Exists(newDesktop1), "首次运行时桌面新名 课件管家.lnk 已生成");
                TestAssert.True(File.Exists(newStartup1), "首次运行时启动文件夹新名 课件管家.lnk 已生成");
                TestAssert.Equal(0, warn1.Count, "首次运行旧名清理无 Warn 日志");

                // 场景 2：换版升级自愈（FirstRunCompleted=true），仅存在旧名 SlideKeeper.lnk -> 旧名清除且新名生成并指向当前 exe
                string desktop2 = Path.Combine(tempDir, "desktop2");
                string startup2 = Path.Combine(tempDir, "startup2");
                Directory.CreateDirectory(desktop2);
                Directory.CreateDirectory(startup2);

                string legacyDesktop2 = ShortcutHelper.BuildLegacyDesktopShortcutPath(desktop2);
                string legacyStartup2 = ShortcutHelper.BuildLegacyStartupShortcutPath(startup2);
                string newDesktop2 = ShortcutHelper.BuildDesktopShortcutPath(desktop2);
                string newStartup2 = ShortcutHelper.BuildStartupShortcutPath(startup2);

                WriteUtf8Text(legacyDesktop2, oldExe);
                WriteUtf8Text(legacyStartup2, oldExe + "|--autostart");

                var upgradeCfgOn = new AppConfig { FirstRunCompleted = true, AutoStartEnabled = true };
                var info2 = new List<string>();
                var warn2 = new List<string>();
                ShortcutHelper.HealShortcutsOnStartup(
                    upgradeCfgOn,
                    desktop2,
                    startup2,
                    newExe,
                    stubWriter,
                    msg => info2.Add(msg),
                    msg => warn2.Add(msg));

                TestAssert.False(File.Exists(legacyDesktop2), "换版自愈清除桌面旧名 SlideKeeper.lnk");
                TestAssert.False(File.Exists(legacyStartup2), "换版自愈清除启动文件夹旧名 SlideKeeper.lnk");
                TestAssert.True(File.Exists(newDesktop2), "换版自愈为原有桌面旧名用户生成新名 课件管家.lnk");
                TestAssert.True(File.Exists(newStartup2), "换版自愈为自启开启用户生成新名 课件管家.lnk");
                TestAssert.True(ReadUtf8Text(newDesktop2).Contains(newExe), "自愈生成的新名桌面快捷方式指向当前 exe");
                TestAssert.True(ReadUtf8Text(newStartup2).Contains(newExe) && ReadUtf8Text(newStartup2).Contains("--autostart"), "自愈生成的新名自启快捷方式指向当前 exe 且带 --autostart");
                TestAssert.Equal(1, Directory.GetFiles(desktop2).Length, "自愈后桌面仅保留 1 个新名快捷方式");
                TestAssert.Equal(1, Directory.GetFiles(startup2).Length, "自愈后启动文件夹仅保留 1 个新名快捷方式");
                TestAssert.Equal(0, warn2.Count, "换版自愈迁移旧名无 Warn 日志");

                // 场景 3：新名 课件管家.lnk 已存在并指向旧路径 + 同目录残留旧名 -> 再次自愈清除旧名并重写新名指向最新 exe
                string newerExe = @"E:\SlideKeeper\v1.6.1\SlideKeeper.exe";
                WriteUtf8Text(legacyDesktop2, oldExe);
                WriteUtf8Text(legacyStartup2, oldExe + "|--autostart");

                ShortcutHelper.HealShortcutsOnStartup(
                    upgradeCfgOn,
                    desktop2,
                    startup2,
                    newerExe,
                    stubWriter,
                    null,
                    msg => warn2.Add(msg));

                TestAssert.False(File.Exists(legacyDesktop2), "自愈同时清除残留桌面旧名");
                TestAssert.False(File.Exists(legacyStartup2), "自愈同时清除残留启动文件夹旧名");
                TestAssert.True(ReadUtf8Text(newDesktop2).Contains(newerExe), "自愈对新名桌面 课件管家.lnk 生效并重写为最新 exe");
                TestAssert.True(ReadUtf8Text(newStartup2).Contains(newerExe), "自愈对新名自启 课件管家.lnk 生效并重写为最新 exe");

                // 场景 4：自启关 + 仅存在旧名启动项 + 桌面无快捷方式 -> 清除旧名且不重建桌面、不生成新自启
                string desktop4 = Path.Combine(tempDir, "desktop4");
                string startup4 = Path.Combine(tempDir, "startup4");
                Directory.CreateDirectory(desktop4);
                Directory.CreateDirectory(startup4);

                string legacyStartup4 = ShortcutHelper.BuildLegacyStartupShortcutPath(startup4);
                WriteUtf8Text(legacyStartup4, oldExe + "|--autostart");

                var cfgOff = new AppConfig { FirstRunCompleted = true, AutoStartEnabled = false };
                ShortcutHelper.HealShortcutsOnStartup(cfgOff, desktop4, startup4, newerExe, stubWriter, null, null);
                TestAssert.False(File.Exists(legacyStartup4), "自启关时启动文件夹旧名 SlideKeeper.lnk 被清除");
                TestAssert.False(File.Exists(ShortcutHelper.BuildStartupShortcutPath(startup4)), "自启关时不生成新名启动快捷方式");
                TestAssert.False(File.Exists(ShortcutHelper.BuildDesktopShortcutPath(desktop4)), "桌面原本无任何快捷方式时自愈仍不重建");

                // 场景 5：设置里直接关闭/开启自启也清理旧名 SlideKeeper.lnk
                WriteUtf8Text(legacyStartup4, oldExe + "|--autostart");
                string err;
                TestAssert.True(ShortcutHelper.TrySetAutoStart(startup4, false, newerExe, stubWriter, out err), "设置关闭自启返回 true");
                TestAssert.False(File.Exists(legacyStartup4), "TrySetAutoStart(false) 一并清理遗留旧名 SlideKeeper.lnk");

                WriteUtf8Text(legacyStartup4, oldExe + "|--autostart");
                TestAssert.True(ShortcutHelper.TrySetAutoStart(startup4, true, newerExe, stubWriter, out err), "设置开启自启返回 true");
                TestAssert.False(File.Exists(legacyStartup4), "TrySetAutoStart(true) 创建新名后同步清理旧名 SlideKeeper.lnk");
                TestAssert.True(ShortcutHelper.IsAutoStartShortcutPresent(startup4), "TrySetAutoStart(true) 后新名 课件管家.lnk 在场");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test22_V161UndoExemptionAndReadOnlySafeMove()
        {
            string tempDir = CreateTempSubDir("v161_core");
            try
            {
                UndoExemptionManager.ResetCacheForTest();

                // 1. 撤销归档写入豁免、时间戳+大小缓存命中、文件修改后失效并清理、50 条滚动上限及损坏降级
                string libRoot = Path.Combine(tempDir, "UndoLib");
                string originDir = Path.Combine(tempDir, "Origin");
                string destDir = Path.Combine(libRoot, "数学", "2026-12");
                Directory.CreateDirectory(Path.Combine(libRoot, "_Config"));
                Directory.CreateDirectory(originDir);
                Directory.CreateDirectory(destDir);

                string originFile = Path.Combine(originDir, "高二导数复习.pptx");
                string archivedFile = Path.Combine(destDir, "1201_高二导数复习.pptx");
                byte[] originalBytes = Encoding.UTF8.GetBytes("undo-exemption-content-v1");
                File.WriteAllBytes(archivedFile, originalBytes);
                DateTime archivedMtimeUtc = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(archivedFile, archivedMtimeUtc);

                DateTime opTime = new DateTime(2026, 12, 1, 10, 0, 0);
                LibraryIndexManager.UpsertFile(libRoot, archivedFile, "数学", originalBytes.Length, archivedMtimeUtc.ToLocalTime(), opTime, false);
                OperationLogManager.AppendMoveRecord(libRoot, originFile, archivedFile, opTime, originalBytes.Length, "数学");

                UndoArchiveResult undoRes = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.True(undoRes.Success, "撤销归档成功将文件移回原路径");
                TestAssert.True(File.Exists(originFile), "撤销后源文件已还原到 Origin 目录");

                string exemptionPath = UndoExemptionManager.GetExemptionPath(libRoot);
                TestAssert.True(File.Exists(exemptionPath), "撤销成功后已生成 _Config/undo-exemptions.json");

                List<UndoExemptionEntry> entries = UndoExemptionManager.LoadEntries(libRoot);
                TestAssert.Equal(1, entries.Count, "豁免列表包含 1 条记录");
                TestAssert.Equal(Path.GetFullPath(originFile), entries[0].SourcePath, "豁免记录 SourcePath 精确匹配");
                TestAssert.Equal(originalBytes.LongLength, entries[0].Size, "豁免记录 Size 精确匹配");

                var restoredInfo = new FileInfo(originFile);
                UndoExemptionManager.ResetCacheForTest();
                for (int i = 0; i < 5; i++)
                {
                    TestAssert.True(
                        UndoExemptionManager.ShouldExemptAndPruneIfChanged(libRoot, originFile, restoredInfo.Length, restoredInfo.LastWriteTimeUtc),
                        "第 " + (i + 1) + " 次检查同路径同大小同时间戳文件命中豁免");
                }

                TestAssert.Equal(1, UndoExemptionManager.DiskReadCountForTest, "豁免检查命中文件时间戳+长度缓存，5 次调用仅读盘 1 次");

                // 文件修改（大小或时间变化）后豁免失效并自动移除该条豁免
                File.WriteAllBytes(originFile, Encoding.UTF8.GetBytes("undo-exemption-content-modified-v2"));
                var modifiedInfo = new FileInfo(originFile);
                TestAssert.False(
                    UndoExemptionManager.ShouldExemptAndPruneIfChanged(libRoot, originFile, modifiedInfo.Length, modifiedInfo.LastWriteTimeUtc),
                    "文件大小改动后豁免失效并返回 false 允许再收");
                TestAssert.Equal(0, UndoExemptionManager.LoadEntries(libRoot).Count, "豁免失效后已顺手清除该条豁免记录");

                // 滚动上限 50 条
                string capLib = Path.Combine(tempDir, "CapLib");
                Directory.CreateDirectory(Path.Combine(capLib, "_Config"));
                for (int i = 1; i <= 55; i++)
                {
                    UndoExemptionManager.AddExemption(
                        capLib,
                        Path.Combine(originDir, "cap_" + i + ".pptx"),
                        1000 + i,
                        archivedMtimeUtc.AddMinutes(i));
                }

                List<UndoExemptionEntry> capped = UndoExemptionManager.LoadEntries(capLib);
                TestAssert.Equal(UndoExemptionDocument.MaxEntries, capped.Count, "豁免记录滚动上限严格保持 50 条");
                TestAssert.Equal(Path.Combine(originDir, "cap_6.pptx"), capped[0].SourcePath, "超出 50 条后淘汰最旧前 5 条并保留第 6..55 条");
                TestAssert.Equal(Path.Combine(originDir, "cap_55.pptx"), capped[49].SourcePath, "最新第 55 条保留在队尾");

                // 豁免文件损坏时静默降级不崩且不拦截正常收集
                File.WriteAllText(exemptionPath, "{corrupt json!!!", new UTF8Encoding(false));
                TestAssert.Equal(0, UndoExemptionManager.LoadEntries(libRoot).Count, "undo-exemptions.json 损坏时 LoadEntries 降级为空列表");
                TestAssert.False(
                    UndoExemptionManager.ShouldExemptAndPruneIfChanged(libRoot, originFile, modifiedInfo.Length, modifiedInfo.LastWriteTimeUtc),
                    "undo-exemptions.json 损坏时 ShouldExempt 返回 false 不拦截正常收集");

                // 2. 只读文件跨卷 SafeMove（真实磁盘 ReadOnly + 可注入属性提供器双重验证）
                string roSrcDir = Path.Combine(tempDir, "RoSrc");
                string roDestDir = Path.Combine(tempDir, "RoDest");
                Directory.CreateDirectory(roSrcDir);
                Directory.CreateDirectory(roDestDir);

                string roSrc = Path.Combine(roSrcDir, "只读跨卷课件.pptx");
                string roDest = Path.Combine(roDestDir, "只读跨卷课件.pptx");
                WritePatternFile(roSrc, 96 * 1024);
                File.SetAttributes(roSrc, FileAttributes.ReadOnly);
                bool readOnlyBitPersisted = (File.GetAttributes(roSrc) & FileAttributes.ReadOnly) != 0;
                TestAssert.True(readOnlyBitPersisted, "当前文件系统支持保留 FileAttributes.ReadOnly 属性位");

                bool roMoved = FileSafetyHelper.SafeMoveCrossVolume(roSrc, roDest);
                TestAssert.True(roMoved, "只读文件跨卷 SafeMoveCrossVolume 返回 true");
                TestAssert.False(File.Exists(roSrc), "只读文件跨卷 SafeMoveCrossVolume 后源文件已删除");
                TestAssert.True(File.Exists(roDest), "只读文件跨卷 SafeMoveCrossVolume 后目标文件已落盘");
                TestAssert.Equal(96L * 1024L, new FileInfo(roDest).Length, "只读文件跨卷搬运后大小完整一致");

                // 可注入属性提供器校验：仅带 ReadOnly 时先清 ReadOnly（保留 Archive 等其他位）再删源；无 ReadOnly 不调用 SetAttributes；异常则返回 false
                string injSrc = Path.Combine(roSrcDir, "注入属性只读.pptx");
                string injDest = Path.Combine(roDestDir, "注入属性只读.pptx");
                WritePatternFile(injSrc, 16 * 1024);

                var callOrder = new List<string>();
                FileAttributes? clearedAttrs = null;
                bool injMoved = FileSafetyHelper.SafeMoveCrossVolumeCore(
                    injSrc,
                    injDest,
                    p => FileAttributes.ReadOnly | FileAttributes.Archive,
                    (p, attrs) =>
                    {
                        callOrder.Add("SetAttributes");
                        clearedAttrs = attrs;
                    },
                    p =>
                    {
                        callOrder.Add("Delete");
                        File.Delete(p);
                    });
                TestAssert.True(injMoved, "注入 ReadOnly|Archive 属性时 SafeMoveCrossVolumeCore 成功");
                TestAssert.Equal(2, callOrder.Count, "ReadOnly 命中时先后执行 SetAttributes 与 Delete");
                TestAssert.Equal("SetAttributes", callOrder[0], "删源前先调用 SetAttributes");
                TestAssert.Equal("Delete", callOrder[1], "清除 ReadOnly 后再调用 Delete");
                TestAssert.Equal(FileAttributes.Archive, clearedAttrs.GetValueOrDefault(), "SetAttributes 仅清除 ReadOnly 并保留 Archive 位");
                TestAssert.False(File.Exists(injSrc), "注入模式下源文件已删除");

                int setAttrCallsOnNormal = 0;
                int deleteCallsOnNormal = 0;
                FileSafetyHelper.DeleteFileClearingReadOnlyCore(
                    "dummy.pptx",
                    p => FileAttributes.Archive,
                    (p, attrs) => setAttrCallsOnNormal++,
                    p => deleteCallsOnNormal++);
                TestAssert.Equal(0, setAttrCallsOnNormal, "非只读文件删源不额外调用 SetAttributes");
                TestAssert.Equal(1, deleteCallsOnNormal, "非只读文件直接调用 Delete");

                string errSrc = Path.Combine(roSrcDir, "只读删源失败.pptx");
                string errDest = Path.Combine(roDestDir, "只读删源失败.pptx");
                WriteDummyFile(errSrc, 512, 0x33);
                bool errMoved = FileSafetyHelper.SafeMoveCrossVolumeCore(
                    errSrc,
                    errDest,
                    p => FileAttributes.ReadOnly,
                    (p, attrs) => { throw new UnauthorizedAccessException("mock denied"); },
                    p => File.Delete(p));
                TestAssert.False(errMoved, "清 ReadOnly 抛异常时 SafeMoveCrossVolumeCore 按既有 catch 返回 false");
            }
            finally
            {
                UndoExemptionManager.ResetCacheForTest();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test25_V211Fix1FullContentDedupe()
        {
            string tempDir = CreateTempSubDir("v211_fix1_dedupe");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string libSubDir = Path.Combine(libRoot, "数学", "2026-12");
                string incomingDir = Path.Combine(tempDir, "Incoming");
                Directory.CreateDirectory(libSubDir);
                Directory.CreateDirectory(incomingDir);

                byte[] origPayload = new byte[200 * 1024];
                for (int i = 0; i < origPayload.Length; i++)
                {
                    origPayload[i] = (byte)((i * 37 + 13) & 0xFF);
                }

                byte[] midDiffPayload = (byte[])origPayload.Clone();
                // 64KB < 100KB < 136KB，严格处于首 64KB 与尾 64KB 之间
                midDiffPayload[100 * 1024] ^= 0xFF;

                byte[] copyPayload = (byte[])origPayload.Clone();
                byte[] diffSizePayload = new byte[origPayload.Length + 1];
                Buffer.BlockCopy(origPayload, 0, diffSizePayload, 0, origPayload.Length);
                diffSizePayload[diffSizePayload.Length - 1] = 0x5A;

                string libOrig = Path.Combine(libSubDir, "高等数学_第1版.pptx");
                string srcMidDiff = Path.Combine(incomingDir, "高等数学_第1版.pptx");
                string srcTrueCopy = Path.Combine(incomingDir, "高等数学_副本.pptx");
                string srcDiffSize = Path.Combine(incomingDir, "高等数学_大小不同.pptx");
                string emptyA = Path.Combine(incomingDir, "emptyA.pptx");
                string emptyB = Path.Combine(incomingDir, "emptyB.pptx");

                File.WriteAllBytes(libOrig, origPayload);
                File.WriteAllBytes(srcMidDiff, midDiffPayload);
                File.WriteAllBytes(srcTrueCopy, copyPayload);
                File.WriteAllBytes(srcDiffSize, diffSizePayload);
                File.WriteAllBytes(emptyA, new byte[0]);
                File.WriteAllBytes(emptyB, new byte[0]);

                DateTime now = new DateTime(2026, 12, 2, 10, 0, 0);
                LibraryIndexManager.UpsertFile(libRoot, libOrig, "数学", origPayload.Length, now, now, false);

                // 1. TryAreContentsIdentical 基础边界与全量哈希比对
                TestAssert.False(FileFingerprintHelper.TryAreContentsIdentical(null, libOrig), "TryAreContentsIdentical 空路径返回 false");
                TestAssert.False(FileFingerprintHelper.TryAreContentsIdentical(libOrig, "   "), "TryAreContentsIdentical 空白路径返回 false");
                TestAssert.False(FileFingerprintHelper.TryAreContentsIdentical(libOrig, Path.Combine(incomingDir, "not_exists.pptx")), "TryAreContentsIdentical 不存在文件返回 false");
                TestAssert.False(FileFingerprintHelper.TryAreContentsIdentical(libOrig, incomingDir), "TryAreContentsIdentical 目录路径返回 false");
                TestAssert.False(FileFingerprintHelper.TryAreContentsIdentical(libOrig, srcDiffSize), "TryAreContentsIdentical 大小不同返回 false");
                TestAssert.True(FileFingerprintHelper.TryAreContentsIdentical(emptyA, emptyB), "TryAreContentsIdentical 0字节同内容文件返回 true");

                // 2. 同大小、首64KB与尾64KB完全相同、中间1字节不同 -> 抽样碰撞但全量不判重
                TestAssert.True(FileFingerprintHelper.TryAreFingerprintsEqual(libOrig, srcMidDiff), "同大小首尾相同中间不同文件触发抽样指纹一致");
                TestAssert.False(FileFingerprintHelper.TryAreContentsIdentical(libOrig, srcMidDiff), "首尾相同中间1字节不同时 TryAreContentsIdentical 返回 false");
                TestAssert.True(FileFingerprintHelper.TryAreContentsIdentical(libOrig, srcTrueCopy), "真同内容副本 TryAreContentsIdentical 返回 true");

                // 3. FindDuplicateInLibrary：索引路径下，中间不同不判重，真同内容仍命中
                string midMatched;
                TestAssert.False(FileFingerprintHelper.FindDuplicateInLibrary(libRoot, srcMidDiff, out midMatched), "FindDuplicateInLibrary 对首尾同中间不同文件返回 false（不判重）");
                TestAssert.Null(midMatched, "不判重时 matchedDestPath 为 null");

                string copyMatched;
                TestAssert.True(FileFingerprintHelper.FindDuplicateInLibrary(libRoot, srcTrueCopy, out copyMatched), "FindDuplicateInLibrary 对真同内容副本仍命中重复");
                TestAssert.Equal(Path.GetFullPath(libOrig), Path.GetFullPath(copyMatched), "真同内容副本命中路径指向库内原文件");

                // 4. FindDuplicateInLibrary：多同大小且抽样均命中的候选，跳过中间不同继续命中真副本
                string multiLibRoot = Path.Combine(tempDir, "MultiLib");
                string multiSubDir = Path.Combine(multiLibRoot, "数学", "2026-12");
                Directory.CreateDirectory(multiSubDir);
                string candColliding = Path.Combine(multiSubDir, "aaa_中间差异.pptx");
                string candActual = Path.Combine(multiSubDir, "zzz_真同内容.pptx");
                File.WriteAllBytes(candColliding, midDiffPayload);
                File.WriteAllBytes(candActual, origPayload);
                LibraryIndexManager.UpsertFile(multiLibRoot, candColliding, "数学", midDiffPayload.Length, now, now, false);
                LibraryIndexManager.UpsertFile(multiLibRoot, candActual, "数学", origPayload.Length, now, now, false);

                string multiMatched;
                TestAssert.True(FileFingerprintHelper.FindDuplicateInLibrary(multiLibRoot, srcTrueCopy, out multiMatched), "多候选抽样碰撞后继续检查并命中真同内容候选");
                TestAssert.Equal(Path.GetFullPath(candActual), Path.GetFullPath(multiMatched), "多候选场景精确返回真同内容文件路径");

                // 5. 索引缺失回退磁盘扫描路径：同样遵守全量确认
                File.Delete(LibraryIndexManager.GetIndexPath(libRoot));
                string fallbackMidMatched;
                TestAssert.False(FileFingerprintHelper.FindDuplicateInLibrary(libRoot, srcMidDiff, out fallbackMidMatched), "回退磁盘扫描路径对中间不同文件不判重");
                string fallbackCopyMatched;
                TestAssert.True(FileFingerprintHelper.FindDuplicateInLibrary(libRoot, srcTrueCopy, out fallbackCopyMatched), "回退磁盘扫描路径对真同内容副本仍命中");

                // 6. FileSafetyHelper.ResolveUniqueDestination / IsDuplicateTargetFile：
                // 4参路径对首尾同中间不同走 _2 防覆盖，对真同内容返回 null，3参旧语义保持不变
                string resolvedMidDiff = FileSafetyHelper.ResolveUniqueDestination(libSubDir, "高等数学_第1版.pptx", midDiffPayload.Length, srcMidDiff);
                TestAssert.Equal(Path.Combine(libSubDir, "高等数学_第1版_2.pptx"), resolvedMidDiff, "4参 ResolveUniqueDestination 对同大小首尾同中间不同文件生成 _2 不误判重");

                string resolvedTrueCopy = FileSafetyHelper.ResolveUniqueDestination(libSubDir, "高等数学_第1版.pptx", copyPayload.Length, srcTrueCopy);
                TestAssert.Null(resolvedTrueCopy, "4参 ResolveUniqueDestination 对真同内容文件仍判重返回 null");

                string resolvedLegacy3Arg = FileSafetyHelper.ResolveUniqueDestination(libSubDir, "高等数学_第1版.pptx", midDiffPayload.Length);
                TestAssert.Null(resolvedLegacy3Arg, "3参旧重载（srcFilePath 为空）保持仅按名称+大小判重返回 null");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test26_V211Fix34UndoSkipDeadAndRulesBackupAbort()
        {
            string tempDir = CreateTempSubDir("v211_fix34");
            try
            {
                DateTime now = new DateTime(2026, 12, 2, 11, 0, 0);

                // 1. 撤销跳死记录：日志含 B（在后）和 A（在前），删掉 B 的 DestPath 后应跳过 B 并成功撤销 A，再撤返回 EmptyLog
                string skipLib = Path.Combine(tempDir, "SkipLib");
                string originDir = Path.Combine(tempDir, "Origin");
                string destDirA = Path.Combine(skipLib, "数学", "2026-12");
                string destDirB = Path.Combine(skipLib, "物理", "2026-12");
                Directory.CreateDirectory(originDir);
                Directory.CreateDirectory(destDirA);
                Directory.CreateDirectory(destDirB);

                string srcA = Path.Combine(originDir, "A_微积分.pptx");
                string destA = Path.Combine(destDirA, "1202_A_微积分.pptx");
                string srcB = Path.Combine(originDir, "B_力学.pptx");
                string destB = Path.Combine(destDirB, "1202_B_力学.pptx");

                WriteDummyFile(destA, 128, 0x11);
                WriteDummyFile(destB, 256, 0x22);
                LibraryIndexManager.UpsertFile(skipLib, destA, "数学", 128, now, now, false);
                LibraryIndexManager.UpsertFile(skipLib, destB, "物理", 256, now, now, false);

                TestAssert.True(OperationLogManager.AppendMoveRecord(skipLib, srcA, destA, now, 128, "数学"), "写入较早 Move 记录 A");
                TestAssert.True(OperationLogManager.AppendMoveRecord(skipLib, srcB, destB, now.AddMinutes(1), 256, "物理"), "写入较晚 Move 记录 B");

                File.Delete(destB);

                UndoArchiveResult undoA = OperationLogManager.UndoLatestArchive(skipLib);
                TestAssert.True(undoA.Success, "B 失效时撤销应跳过 B 并成功撤销更早的 A");
                TestAssert.Equal(srcA, undoA.RestoredSourcePath, "撤销还原目标路径为 A 原路径");
                TestAssert.Equal(destA, undoA.OriginalDestPath, "撤销来源目标路径为 A 归档路径");
                TestAssert.Equal(0, undoA.RemainingCount, "跳过死记录 B 并撤销 A 后日志剩余 0 条");
                TestAssert.True(undoA.Message != null && undoA.Message.Contains("已跳过 1 条失效记录"), "撤销结果 Message 注明已跳过 1 条失效记录");
                TestAssert.True(File.Exists(srcA), "A 已还原回原路径");
                TestAssert.False(File.Exists(destA), "A 归档路径文件已移除");
                TestAssert.Equal(0, OperationLogManager.GetEntryCount(skipLib), "磁盘操作日志已同步清空");

                UndoArchiveResult undoAfterEmpty = OperationLogManager.UndoLatestArchive(skipLib);
                TestAssert.False(undoAfterEmpty.Success, "日志耗尽后再次撤销返回失败");
                TestAssert.Equal("EmptyLog", undoAfterEmpty.ErrorCode, "日志耗尽后返回 EmptyLog 错误码");

                // 2. 全为死记录时耗尽日志：删除死记录落盘并返回 EmptyLog，Message 说明已清理死记录
                string deadOnlyLib = Path.Combine(tempDir, "DeadOnlyLib");
                Directory.CreateDirectory(deadOnlyLib);
                OperationLogManager.AppendMoveRecord(deadOnlyLib, Path.Combine(originDir, "dead1.pptx"), Path.Combine(deadOnlyLib, "数学", "2026-12", "dead1.pptx"), now, 64, "数学");
                OperationLogManager.AppendMoveRecord(deadOnlyLib, Path.Combine(originDir, "dead2.pptx"), Path.Combine(deadOnlyLib, "数学", "2026-12", "dead2.pptx"), now.AddMinutes(1), 64, "数学");

                UndoArchiveResult deadOnlyRes = OperationLogManager.UndoLatestArchive(deadOnlyLib);
                TestAssert.False(deadOnlyRes.Success, "全部记录失效时撤销返回失败");
                TestAssert.Equal("EmptyLog", deadOnlyRes.ErrorCode, "全部记录失效耗尽后返回 EmptyLog");
                TestAssert.Equal(0, deadOnlyRes.RemainingCount, "全部失效记录均已从日志删除");
                TestAssert.True(deadOnlyRes.Message != null && deadOnlyRes.Message.Contains("已清理 2 条失效记录"), "EmptyLog Message 说明已清理 2 条失效记录");
                TestAssert.Equal(0, OperationLogManager.GetEntryCount(deadOnlyLib), "死记录清理结果已持久化到磁盘");

                // 3. SourceOccupied 语义不变：跳过死记录 B 后命中原路径被占用的 A，不跳过 A 且返回 SourceOccupied（同时落盘删除死记录 B）
                string occupiedLib = Path.Combine(tempDir, "OccupiedLib");
                string occupiedDestDir = Path.Combine(occupiedLib, "数学", "2026-12");
                Directory.CreateDirectory(occupiedDestDir);
                string occSrcA = Path.Combine(originDir, "Occupied_A.pptx");
                string occDestA = Path.Combine(occupiedDestDir, "Occupied_A.pptx");
                string occDeadB = Path.Combine(occupiedDestDir, "Dead_B.pptx");
                WriteDummyFile(occSrcA, 32, 0x33);
                WriteDummyFile(occDestA, 64, 0x44);
                OperationLogManager.AppendMoveRecord(occupiedLib, occSrcA, occDestA, now, 64, "数学");
                OperationLogManager.AppendMoveRecord(occupiedLib, Path.Combine(originDir, "Dead_B.pptx"), occDeadB, now.AddMinutes(1), 64, "数学");

                UndoArchiveResult occRes = OperationLogManager.UndoLatestArchive(occupiedLib);
                TestAssert.False(occRes.Success, "原路径占用时撤销返回失败");
                TestAssert.Equal("SourceOccupied", occRes.ErrorCode, "跳过死记录后遇到原路径占用仍返回 SourceOccupied");
                TestAssert.Equal(1, occRes.RemainingCount, "跳过死记录 B 后 A 仍保留在日志中");
                TestAssert.True(occRes.Message != null && occRes.Message.Contains("已跳过 1 条失效记录"), "SourceOccupied Message 同样注明已跳过 1 条失效记录");
                TestAssert.True(File.Exists(occDestA), "SourceOccupied 拒覆盖后归档文件保留未动");
                List<OperationLogEntry> afterOccEntries = OperationLogManager.LoadEntries(occupiedLib);
                TestAssert.Equal(1, afterOccEntries.Count, "死记录 B 已落盘清理而占用记录 A 保留");
                TestAssert.Equal(occDestA, afterOccEntries[0].DestPath, "保留的记录指向 A");

                // 4. UpdateDestPath 更新（含大小写与尾随分隔符规范化、多条匹配、失败静默 TraceWarning）及更新后可撤销
                string updateLib = Path.Combine(tempDir, "UpdateLib");
                string oldSubjectDir = Path.Combine(updateLib, "Math", "2026-12");
                string newSubjectDir = Path.Combine(updateLib, "Physics", "2026-12");
                Directory.CreateDirectory(oldSubjectDir);
                Directory.CreateDirectory(newSubjectDir);

                string updSrc = Path.Combine(originDir, "Reclassified_Slide.pptx");
                if (File.Exists(updSrc))
                {
                    File.Delete(updSrc);
                }

                string oldDest = Path.Combine(oldSubjectDir, "1202_Reclassified.pptx");
                string newDest = Path.Combine(newSubjectDir, "1202_Reclassified.pptx");
                string otherDest = Path.Combine(oldSubjectDir, "1202_Other.pptx");
                WriteDummyFile(newDest, 512, 0x55);
                WriteDummyFile(otherDest, 256, 0x66);
                LibraryIndexManager.UpsertFile(updateLib, newDest, "Physics", 512, now, now, false);

                // 日志记录带大写路径及尾随分隔符差异
                string loggedOldDestWithTrailing = oldDest + "/";
                OperationLogManager.AppendMoveRecord(updateLib, Path.Combine(originDir, "Other.pptx"), otherDest, now, 256, "Math");
                OperationLogManager.AppendMoveRecord(updateLib, updSrc, loggedOldDestWithTrailing, now.AddMinutes(1), 512, "Math");
                OperationLogManager.AppendMoveRecord(updateLib, updSrc, oldDest, now.AddMinutes(2), 512, "Math");

                string lookupOldDestDifferentCaseAndSep = Path.Combine(updateLib, "math", "2026-12", "1202_reclassified.pptx") + "\\";
                TestAssert.True(
                    OperationLogManager.UpdateDestPath(updateLib, lookupOldDestDifferentCaseAndSep, newDest),
                    "UpdateDestPath 忽略大小写并规范化尾随分隔符匹配并更新落盘");

                List<OperationLogEntry> updatedEntries = OperationLogManager.LoadEntries(updateLib);
                TestAssert.Equal(3, updatedEntries.Count, "UpdateDestPath 不增删条目数");
                TestAssert.Equal(otherDest, updatedEntries[0].DestPath, "未匹配的 Move 记录 DestPath 保持不变");
                TestAssert.Equal(newDest, updatedEntries[1].DestPath, "第 1 条匹配旧路径（含尾随斜杠）已更新为新路径");
                TestAssert.Equal(newDest, updatedEntries[2].DestPath, "第 2 条匹配旧路径已更新为新路径");

                UndoArchiveResult undoUpdated = OperationLogManager.UndoLatestArchive(updateLib);
                TestAssert.True(undoUpdated.Success, "UpdateDestPath 后按新路径可正常撤销");
                TestAssert.Equal(updSrc, undoUpdated.RestoredSourcePath, "UpdateDestPath 后撤销还原至原路径");
                TestAssert.Equal(newDest, undoUpdated.OriginalDestPath, "UpdateDestPath 后撤销从新路径移回");
                TestAssert.True(File.Exists(updSrc), "UpdateDestPath 后撤销文件已恢复至原路径");
                TestAssert.False(File.Exists(newDest), "UpdateDestPath 后撤销已移走新路径文件");

                // 无匹配时不写新文件且返回 false
                string noLogLib = Path.Combine(tempDir, "NoLogLib");
                Directory.CreateDirectory(noLogLib);
                TestAssert.False(OperationLogManager.UpdateDestPath(noLogLib, oldDest, newDest), "日志不存在或无匹配记录时 UpdateDestPath 返回 false");
                TestAssert.False(File.Exists(OperationLogManager.GetLogPath(noLogLib)), "无匹配记录时不额外生成 operation-log.json");

                // 落盘失败时静默返回 false 不抛异常，并输出 TraceWarning
                string failLogLib = Path.Combine(tempDir, "FailLogLib");
                string failConfigDir = Path.Combine(failLogLib, "_Config");
                Directory.CreateDirectory(failConfigDir);
                OperationLogManager.AppendMoveRecord(failLogLib, updSrc, oldDest, now, 100, "Math");
                string logFilePath = OperationLogManager.GetLogPath(failLogLib);
                string savedLogText = ReadUtf8Text(logFilePath);
                // 用只读目录占用 .tmp 目标使原子写入必然失败
                Directory.CreateDirectory(logFilePath + ".tmp");
                var updateFailTraces = new List<string>();
                using (var listener = new CaptureTraceListener(updateFailTraces))
                {
                    Trace.Listeners.Add(listener);
                    try
                    {
                        bool failedUpdate = OperationLogManager.UpdateDestPath(failLogLib, oldDest, newDest);
                        TestAssert.False(failedUpdate, "操作日志写盘失败时 UpdateDestPath 静默返回 false 不抛异常");
                    }
                    finally
                    {
                        Trace.Listeners.Remove(listener);
                    }
                }
                TestAssert.True(updateFailTraces.Count > 0, "UpdateDestPath 写盘失败时产生 TraceWarning");
                TestAssert.Equal(savedLogText, ReadUtf8Text(logFilePath), "UpdateDestPath 写盘失败时原日志内容未被破坏");

                // 5. 修复4：rules.json 为 v2 内容 + 预置目录占用 rules.json.v2.bak -> 中止升级、不覆盖 rules.json、返回 Version==2
                string rulesAbortDir = Path.Combine(tempDir, "RulesBackupAbort");
                Directory.CreateDirectory(rulesAbortDir);
                string rulesPath = Path.Combine(rulesAbortDir, "rules.json");
                string v2CustomJson =
                    "{\n" +
                    "  \"Version\": 2,\n" +
                    "  \"Subjects\": [\n" +
                    "    {\n" +
                    "      \"Name\": \"自定义实验课\",\n" +
                    "      \"ColorHex\": \"#1E88E5\",\n" +
                    "      \"Keywords\": [\"自定义关键词A\", \"实验专题\"]\n" +
                    "    }\n" +
                    "  ],\n" +
                    "  \"AnswerKeywords\": [\"自定义答案\"]\n" +
                    "}";
                WriteUtf8Text(rulesPath, v2CustomJson);
                // 预置目录占用 rules.json.v2.bak，使 File.Copy 必失败
                Directory.CreateDirectory(rulesPath + ".v2.bak");

                var rulesTraces = new List<string>();
                ConfigLoadResult abortedLoad;
                using (var listener = new CaptureTraceListener(rulesTraces))
                {
                    Trace.Listeners.Add(listener);
                    try
                    {
                        abortedLoad = ConfigManager.LoadOrCreateDefaults(rulesAbortDir);
                    }
                    finally
                    {
                        Trace.Listeners.Remove(listener);
                    }
                }

                TestAssert.NotNull(abortedLoad.Rules, "备份失败中止升级时仍返回有效 RulesConfig");
                TestAssert.Equal(2, abortedLoad.Rules.Version, "备份失败中止升级时返回的规则 Version 仍为 2");
                TestAssert.Equal(1, abortedLoad.Rules.Subjects.Count, "内存保留原 v2 自定义学科列表");
                TestAssert.Equal("自定义实验课", abortedLoad.Rules.Subjects[0].Name, "内存保留原 v2 自定义学科名");
                TestAssert.True(abortedLoad.Rules.Subjects[0].Keywords.Contains("实验专题"), "内存保留原 v2 自定义关键词");
                TestAssert.Equal(v2CustomJson, ReadUtf8Text(rulesPath), "备份失败中止升级时磁盘 rules.json 内容仍是 v2 原文未被 V3 覆盖");
                TestAssert.True(Directory.Exists(rulesPath + ".v2.bak"), "占位的 .v2.bak 目录未被破坏");
                string joinedRulesTrace = string.Join("\n", rulesTraces);
                TestAssert.True(joinedRulesTrace.Contains("中止升级") || joinedRulesTrace.Contains("备份旧版 rules.json 失败"), "规则备份失败中止升级时输出 TraceWarning");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static string CreateTempSubDir(string prefix)
        {
            string path = Path.Combine(Path.GetTempPath(), "SlideKeeperTests_" + prefix + "_" + Guid.NewGuid().ToString("N"));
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
                // 临时测试目录清理失败不影响测试结果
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

        private static void WritePatternFile(string path, int size)
        {
            byte[] chunk = new byte[64 * 1024];
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                int remaining = size;
                int offsetSeed = 0;
                while (remaining > 0)
                {
                    int writeCount = Math.Min(remaining, chunk.Length);
                    for (int i = 0; i < writeCount; i++)
                    {
                        chunk[i] = (byte)((offsetSeed + i) % 251);
                    }

                    fs.Write(chunk, 0, writeCount);
                    remaining -= writeCount;
                    offsetSeed += writeCount;
                }

                fs.Flush(true);
            }
        }

        private static byte[] ReadSampleHeader(string path)
        {
            byte[] buf = new byte[64];
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                int read = fs.Read(buf, 0, buf.Length);
                if (read == buf.Length)
                {
                    return buf;
                }

                byte[] trimmed = new byte[read];
                Array.Copy(buf, trimmed, read);
                return trimmed;
            }
        }

        private static bool ByteArraysEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static bool FilesEqualStreaming(string pathA, string pathB)
        {
            var infoA = new FileInfo(pathA);
            var infoB = new FileInfo(pathB);
            if (!infoA.Exists || !infoB.Exists || infoA.Length != infoB.Length)
            {
                return false;
            }

            byte[] bufA = new byte[64 * 1024];
            byte[] bufB = new byte[64 * 1024];
            using (var fsA = new FileStream(pathA, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var fsB = new FileStream(pathB, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                while (true)
                {
                    int readA = fsA.Read(bufA, 0, bufA.Length);
                    int readB = fsB.Read(bufB, 0, bufB.Length);
                    if (readA != readB)
                    {
                        return false;
                    }

                    if (readA == 0)
                    {
                        return true;
                    }

                    for (int i = 0; i < readA; i++)
                    {
                        if (bufA[i] != bufB[i])
                        {
                            return false;
                        }
                    }
                }
            }
        }

        private static void Test27_V216Task2DriveSweepMigrationAndAutoArchiveConfig()
        {
            string tempDir = CreateTempSubDir("v216_task2_core");
            try
            {
                // 1. AppConfig 模型校验：无 Dictionary、AutoArchiveFolders 默认空列表、DataMember Order 18
                var defCfg = new AppConfig();
                TestAssert.True(defCfg.AutoArchiveFolders != null && defCfg.AutoArchiveFolders.Count == 0, "新建 AppConfig 默认 AutoArchiveFolders 为空列表");

                PropertyInfo[] props = typeof(AppConfig).GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                for (int i = 0; i < props.Length; i++)
                {
                    Type pType = props[i].PropertyType;
                    bool isDict = pType.IsGenericType && pType.GetGenericTypeDefinition() == typeof(Dictionary<,>);
                    TestAssert.False(isDict, "AppConfig 属性禁 Dictionary: " + props[i].Name);
                }

                PropertyInfo autoProp = typeof(AppConfig).GetProperty("AutoArchiveFolders");
                TestAssert.True(autoProp != null && autoProp.PropertyType == typeof(List<string>), "AppConfig.AutoArchiveFolders 类型为 List<string>");
                var dmAttr = autoProp.GetCustomAttribute(typeof(System.Runtime.Serialization.DataMemberAttribute)) as System.Runtime.Serialization.DataMemberAttribute;
                TestAssert.True(dmAttr != null && dmAttr.Order == 18, "AppConfig.AutoArchiveFolders 标注 DataMember(Order = 18)");

                // 2. 旧配置含 DriveSweepConfirmed=true 且缺 AutoArchiveFolders 字段：加载后清零持久化 + 补空列表且不丢其他字段
                string legacyCfgDir = Path.Combine(tempDir, "LegacyCfg");
                Directory.CreateDirectory(legacyCfgDir);
                string legacyJson =
                    "{" +
                    "\"LibraryRoot\":\"E:\\\\CustomLib\"," +
                    "\"QqWatchPaths\":[\"auto\",\"D:\\\\TeacherRecv\"]," +
                    "\"DesktopDelayHours\":12," +
                    "\"DesktopDailySweepTime\":\"18:15\"," +
                    "\"MaxFileSizeMB\":88," +
                    "\"DebounceSeconds\":9," +
                    "\"FirstRunCompleted\":true," +
                    "\"AutoStartEnabled\":false," +
                    "\"EnableDriveSweep\":true," +
                    "\"ViewerFontScale\":\"Large\"," +
                    "\"LibraryDateRepairDone\":true," +
                    "\"DesktopSweepNotified\":true," +
                    "\"DriveSweepConfirmed\":true," +
                    "\"SkinTheme\":\"WarmPaper\"" +
                    "}";
                string legacyConfigPath = Path.Combine(legacyCfgDir, "config.json");
                WriteUtf8Text(legacyConfigPath, legacyJson);

                ConfigLoadResult migrated = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.False(migrated.Config.DriveSweepConfirmed, "旧配置 DriveSweepConfirmed=true 加载后被清为 false");
                TestAssert.True(migrated.Config.AutoArchiveFolders != null && migrated.Config.AutoArchiveFolders.Count == 0, "旧配置缺 AutoArchiveFolders 加载为空列表");
                TestAssert.Equal("E:\\CustomLib", migrated.Config.LibraryRoot, "迁移不丢 LibraryRoot");
                TestAssert.Equal(12, migrated.Config.DesktopDelayHours, "迁移不丢 DesktopDelayHours");
                TestAssert.Equal("18:15", migrated.Config.DesktopDailySweepTime, "迁移不丢 DesktopDailySweepTime");
                TestAssert.Equal(88, migrated.Config.MaxFileSizeMB, "迁移不丢 MaxFileSizeMB");
                TestAssert.Equal(9, migrated.Config.DebounceSeconds, "迁移不丢 DebounceSeconds");
                TestAssert.True(migrated.Config.FirstRunCompleted, "迁移不丢 FirstRunCompleted");
                TestAssert.False(migrated.Config.AutoStartEnabled, "迁移不丢 AutoStartEnabled");
                TestAssert.True(migrated.Config.EnableDriveSweep, "迁移不丢 EnableDriveSweep");
                TestAssert.Equal(AppConfig.FontScaleLarge, migrated.Config.ViewerFontScale, "迁移不丢 ViewerFontScale=Large");
                TestAssert.True(migrated.Config.LibraryDateRepairDone, "迁移不丢 LibraryDateRepairDone");
                TestAssert.True(migrated.Config.DesktopSweepNotified, "迁移不丢 DesktopSweepNotified");
                TestAssert.Equal(AppConfig.SkinThemeWarmPaper, migrated.Config.SkinTheme, "迁移不丢 SkinTheme=WarmPaper");
                TestAssert.True(migrated.Config.WatchPaths.Count >= 2, "迁移不丢 WatchPaths 合成结果");

                string persistedAfterMigration = ReadUtf8Text(legacyConfigPath);
                TestAssert.True(persistedAfterMigration.Contains("\"DriveSweepConfirmed\": false") || persistedAfterMigration.Contains("\"DriveSweepConfirmed\":false"), "迁移后磁盘 config.json 已持久化 DriveSweepConfirmed=false");
                TestAssert.True(persistedAfterMigration.Contains("\"AutoArchiveFolders\""), "迁移后磁盘 config.json 已写入 AutoArchiveFolders 字段");

                // 3. AutoArchiveFolders 往返保存不丢其他字段，且大小写去重
                migrated.Config.AutoArchiveFolders = new List<string>
                {
                    "  D:\\投递课件  ",
                    "",
                    "d:\\投递课件",
                    "E:\\公开课材料"
                };
                TestAssert.True(ConfigManager.SaveAppConfig(legacyCfgDir, migrated.Config), "SaveAppConfig 保存 AutoArchiveFolders 成功");
                ConfigLoadResult reloadedWithFolders = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.Equal(2, reloadedWithFolders.Config.AutoArchiveFolders.Count, "AutoArchiveFolders 去重去空后往返保留 2 项");
                TestAssert.Equal("D:\\投递课件", reloadedWithFolders.Config.AutoArchiveFolders[0], "AutoArchiveFolders 第 1 项保留");
                TestAssert.Equal("E:\\公开课材料", reloadedWithFolders.Config.AutoArchiveFolders[1], "AutoArchiveFolders 第 2 项保留");
                TestAssert.Equal(88, reloadedWithFolders.Config.MaxFileSizeMB, "往返保存后 MaxFileSizeMB 仍保留");
                TestAssert.Equal(AppConfig.SkinThemeWarmPaper, reloadedWithFolders.Config.SkinTheme, "往返保存后 SkinTheme 仍保留");
                TestAssert.False(reloadedWithFolders.Config.DriveSweepConfirmed, "往返保存后 DriveSweepConfirmed 保持 false");

                // 4. ExecuteConfirmedPreview 只搬当批清单，预览后新增文件不动，空清单中性文案且不置 true
                string pvLib = Path.Combine(tempDir, "BatchLib");
                string pvCfgDir = Path.Combine(pvLib, "_Config");
                string pvSrc = Path.Combine(tempDir, "BatchSrc");
                Directory.CreateDirectory(pvCfgDir);
                Directory.CreateDirectory(pvSrc);

                ConfigLoadResult pvLoaded = ConfigManager.LoadOrCreateDefaults(pvCfgDir);
                pvLoaded.Config.LibraryRoot = pvLib;
                ConfigManager.SaveAppConfig(pvCfgDir, pvLoaded.Config);

                string inBatchFile = Path.Combine(pvSrc, "高一数学集合.pptx");
                File.WriteAllBytes(inBatchFile, new byte[1024]);
                DateTime now = new DateTime(2026, 12, 12, 9, 0, 0);

                TestAssert.True(
                    DriveSweepPreviewManager.SavePreview(
                        pvLib,
                        new List<DriveSweepPreviewEntry>
                        {
                            new DriveSweepPreviewEntry { SourcePath = inBatchFile, Subject = "数学", SizeBytes = 1024 }
                        },
                        now),
                    "保存预览清单成功");

                // 预览生成之后新增的同类有效课件
                string afterPreviewFile = Path.Combine(pvSrc, "高一物理牛顿定律.pptx");
                File.WriteAllBytes(afterPreviewFile, new byte[2048]);

                DriveSweepConfirmResult batchResult = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    pvLib,
                    pvLoaded.Config,
                    pvLoaded.Rules,
                    now);
                TestAssert.True(batchResult.Completed, "确认搬运完成");
                TestAssert.Equal(1, batchResult.MovedCount, "仅搬运预览清单内 1 份文件");
                TestAssert.False(File.Exists(inBatchFile), "预览清单内文件已安全移入库");
                TestAssert.True(File.Exists(afterPreviewFile), "预览后新增的同类文件未被带走，保留原地");
                TestAssert.False(pvLoaded.Config.DriveSweepConfirmed, "确认后内存配置 DriveSweepConfirmed 保持 false");
                TestAssert.False(ConfigManager.LoadOrCreateDefaults(pvCfgDir).Config.DriveSweepConfirmed, "确认后磁盘配置 DriveSweepConfirmed 保持 false");

                DriveSweepConfirmResult emptyResult = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    pvLib,
                    pvLoaded.Config,
                    pvLoaded.Rules,
                    now);
                TestAssert.True(emptyResult.Completed, "空清单确认正常完成");
                TestAssert.False(emptyResult.SummaryMessage.Contains("自动扫描"), "空清单提示不再包含已开启后续全盘自动扫描");
                TestAssert.False(pvLoaded.Config.DriveSweepConfirmed, "空清单确认后 DriveSweepConfirmed 仍为 false");

                // 5. AutoArchiveExclusionHelper 护栏矩阵校验
                string exLib = Path.Combine(tempDir, "ExcludedLib");
                string exApp = Path.Combine(tempDir, "AppDir");
                string exDocs = Path.Combine(tempDir, "Docs");
                string exWx3 = Path.Combine(exDocs, "WeChat Files");
                string exWx4 = Path.Combine(exDocs, "xwechat_files");
                string exQq = Path.Combine(exDocs, "Tencent Files");
                string exCustomChat = Path.Combine(tempDir, "CustomChat");
                string exNormalDrop = Path.Combine(tempDir, "NormalDrop");
                Directory.CreateDirectory(exLib);
                Directory.CreateDirectory(exApp);
                Directory.CreateDirectory(exWx3);
                Directory.CreateDirectory(exWx4);
                Directory.CreateDirectory(exQq);
                Directory.CreateDirectory(exCustomChat);
                Directory.CreateDirectory(exNormalDrop);

                List<string> excludedList = AutoArchiveExclusionHelper.BuildAutoArchiveExcludedSubtrees(
                    exLib,
                    exApp,
                    exDocs,
                    new List<WatchPathEntry> { new WatchPathEntry { Path = exCustomChat, IncludeSubdirectories = true } });

                string reason;
                TestAssert.True(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(exLib, excludedList, out reason), "课件库根自身被排除");
                TestAssert.True(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(Path.Combine(exLib, "数学"), excludedList, out reason), "课件库子目录被排除");
                TestAssert.True(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(exApp, excludedList, out reason), "程序目录被排除");
                TestAssert.True(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(exWx3, excludedList, out reason), "WeChat Files 根被排除");
                TestAssert.True(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(Path.Combine(exWx4, "acc1", "msg", "file"), excludedList, out reason), "xwechat_files 子目录被排除");
                TestAssert.True(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(Path.Combine(exQq, "10001", "FileRecv"), excludedList, out reason), "Tencent Files 子目录被排除");
                TestAssert.True(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(exCustomChat, excludedList, out reason), "自定义 WatchPath 目录被排除");
                TestAssert.True(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(@"D:\WeChat Files\user1\Drop", excludedList, out reason), "黑名单目录段 WeChat Files 子路径被排除");
                TestAssert.True(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(@"D:\Program Files\MyDrop", excludedList, out reason), "黑名单目录段 Program Files 子路径被排除");
                TestAssert.True(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(Path.Combine(tempDir, ".hiddenDrop"), excludedList, out reason), "点开头隐藏目录名被排除");
                TestAssert.False(AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(exNormalDrop, excludedList, out reason), "普通投递目录允许通过排除检查");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static string ReadUtf8Text(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(fs, new UTF8Encoding(false), true))
            {
                return reader.ReadToEnd();
            }
        }

        private static void WriteUtf8Text(string path, string content)
        {
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(fs, new UTF8Encoding(false)))
            {
                writer.Write(content);
                writer.Flush();
            }
        }

        private sealed class CaptureTraceListener : TraceListener
        {
            private readonly List<string> _messages;

            public CaptureTraceListener(List<string> messages)
            {
                _messages = messages;
            }

            public override void Write(string message)
            {
                if (message != null)
                {
                    _messages.Add(message);
                }
            }

            public override void WriteLine(string message)
            {
                if (message != null)
                {
                    _messages.Add(message);
                }
            }
        }
    }
}
