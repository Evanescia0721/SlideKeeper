// SlideKeeper.Agent 阶段2控制台单元测试入口，覆盖队列去重、防抖、桌面策略、日志截断与U盘复制
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent.Tests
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

            Console.WriteLine("=== SlideKeeper.Agent 阶段2单元测试开始 ===");

            RunGroup("1. SerialMoveQueue 去重、过滤、暂停与搬运", Test01_SerialMoveQueueDeduplicationAndMove);
            RunGroup("2. QqFolderWatcher 防抖到期、改名重置与目录展开", Test02_QqWatcherDebounceAndDiscovery);
            RunGroup("3. DesktopSweeper 条件判定(ShouldSweep 四组合与扫描)", Test03_DesktopSweeperConditions);
            RunGroup("4. AgentLog 格式与超 2MB 流式截断仍可写", Test04_AgentLogTruncationAndSafety);
            RunGroup("5. CopyToLibrary 不删源文件且目标内容一致", Test05_CopyToLibraryPreservesSourceAndContent);
            RunGroup("6. UsbRecentCapturer 盘符过滤与停用逻辑", Test06_UsbRecentFiltering);
            RunGroup("7. AgentServiceHost 默认路径与单次初始化生命周期", Test07_AgentServiceHostBehavior);
            RunGroup("8. UserFolderSweeper 根目录解析、递归边界、过滤、上限与防重入", Test08_UserFolderSweeperBoundariesAndTriggers);
            RunGroup("9. 阶段8补丁 新增白板/WPS格式过滤、旧配置自动补齐与新分类联动", Test09_Stage8PatchWhiteboardExtensionsAndClassification);
            RunGroup("10. 阶段9A FileCopyHelper 时间戳保全与 SerialMoveQueue LastWriteTime 基准", Test10_Stage9aTimestampPreservationAndBaseline);
            RunGroup("11. 阶段9B DriveSweeper 安全全盘扫描、QQ/微信监听子目录与启动挂载日志", Test11_Stage9bDriveSweeperAndStartupMountLog);
            RunGroup("12. 阶段9B补丁 DriveSweeper 分类护栏（脏盘防误收、共用分类器、护栏不外溢与汇总日志）", Test12_Stage9bPatchDriveGuardrail);
            RunGroup("13. v1.5.1 课件库日期一次性修复执行器、幂等性与 AgentServiceHost 启动集成", Test13_V151LibraryDateRepairerAndHostIntegration);
            RunGroup("14. v1.6 Part A 归档同步更新索引 (archivedAt) 与 1MB 拷贝缓冲验证", Test14_V16PartAIndexSyncAnd1MbCopyBuffer);
            RunGroup("15. v1.6 Part B 桌面24小时规则首次收走托盘气泡、DesktopSweepNotified只提示一次及监听防循环", Test15_V16PartBDesktopSweepBalloonAndWatcherGuard);
            RunGroup("16. v1.6 Part C 首扫安全预览、护栏不退化、正文兜底归档、指纹查重与操作日志", Test16_V16PartCPreviewConfirmContentAndDedup);
            RunGroup("17. v1.6 追加单 Agent 启动就绪回调保留换版配置与自愈 Warn 单行落盘", Test17_V16AddendumAgentInitCallbackAndSingleLineWarn);
            RunGroup("18. v1.6.1 桌面补扫 24h 门槛、QQ/微信复制留底安静查重与撤销防回吸拦截", Test18_V161DesktopGateChatCopyAndUndoExemption);
            RunGroup("19. v1.6.2 全盘扫描排除微信/QQ 路径与目录名兜底（预览/搬运/发现异常不阻断/普通目录不误伤）", Test19_V162DriveSweeperChatExclusions);
            RunGroup("20. v2.1.6 单2 全盘永远仅预览（清零 DriveSweepConfirmed）与投递目录自动归档及全部护栏/暂停控制", Test20_V216Task2DriveSweepPreviewOnlyAndAutoArchiveFolders);
            RunGroup("21. v2.1.6 单3 队列判重回收区、归档前复查、失败安全保留与 Agent 启动过期清理", DedupeRecycleAgentTests.RunAll);
            RunGroup("22. 聊天目录原件保护与监听刷新", ChatProtectionTests.RunAll);
            RunGroup("23. 下载目录实时收集与恢复", DownloadWatcherTests.RunAll);
            RunGroup("24. 下载优先、延迟重试与聊天原件复查", CollectionQueueTests.RunAll);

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

        private static void Test01_SerialMoveQueueDeduplicationAndMove()
        {
            string tempDir = CreateTempSubDir("agent_test01");
            try
            {
                string srcDir = Path.Combine(tempDir, "src");
                string libRoot = Path.Combine(tempDir, "lib");
                Directory.CreateDirectory(srcDir);
                Directory.CreateDirectory(libRoot);

                string cfgDir = Path.Combine(libRoot, "_Config");
                var loaded = ConfigManager.LoadOrCreateDefaults(cfgDir);
                TestAssert.Equal(@"D:\班级课件库", loaded.Config.LibraryRoot, "Agent 首次默认 LibraryRoot 为 D:\\班级课件库");
                loaded.Config.LibraryRoot = libRoot;
                loaded.Config.MaxFileSizeMB = 1;

                var fixedNow = new DateTime(2026, 11, 10, 10, 0, 0);
                int executedCount = 0;

                // 1a. 暂停状态下同一路径连续入队两次：第二次应被 HashSet 去重，恢复后仅执行一次且完成实际搬运
                string mathSlide = Path.Combine(srcDir, "圆锥曲线专题.pptx");
                WritePatternFile(mathSlide, 80 * 1024);

                using (var queue = new SerialMoveQueue(
                    path => FileSafetyHelper.WaitStable(path, 2, 10),
                    FileSafetyHelper.IsFileLocked,
                    () => fixedNow,
                    (src, dest, op) =>
                    {
                        Interlocked.Increment(ref executedCount);
                        return FileSafetyHelper.SafeMove(src, dest);
                    }))
                {
                    queue.Configure(loaded.Config, loaded.Rules, loaded.Schedule);
                    queue.Paused = true;
                    queue.Start();

                    bool firstEnqueue = queue.MoveToLibrary(mathSlide);
                    bool secondEnqueue = queue.MoveToLibrary(mathSlide);

                    TestAssert.True(firstEnqueue, "首次 MoveToLibrary 入队返回 true");
                    TestAssert.False(secondEnqueue, "同路径再次入队被去重返回 false");
                    TestAssert.Equal(1, queue.PendingCount, "暂停期间队列长度保持为 1");

                    Thread.Sleep(60);
                    TestAssert.Equal(0, executedCount, "Paused=true 时工作线程不执行搬运");

                    queue.Paused = false;
                    TestAssert.True(queue.WaitForIdle(5000), "恢复后队列在限时内处理完成");
                    TestAssert.Equal(1, executedCount, "同路径入队两次最终只执行 1 次");
                }

                TestAssert.False(File.Exists(mathSlide), "Move 完成后源文件已移除");
                string expectedDest = Path.Combine(libRoot, "数学", "2026-11", "1110_圆锥曲线专题.pptx");
                TestAssert.True(File.Exists(expectedDest), "Move 目标路径按分类与日期规则生成");

                // 1b. 执行中同路径重复入队去重（WaitStable 阻塞期间再次入队应返回 false）
                string physicsSlide = Path.Combine(srcDir, "牛顿力学复习.pptx");
                WritePatternFile(physicsSlide, 32 * 1024);
                int inFlightExecCount = 0;
                using (var enteredWait = new ManualResetEventSlim(false))
                using (var releaseWait = new ManualResetEventSlim(false))
                using (var queue = new SerialMoveQueue(
                    path =>
                    {
                        enteredWait.Set();
                        releaseWait.Wait(3000);
                        return FileSafetyHelper.WaitStable(path, 2, 10);
                    },
                    FileSafetyHelper.IsFileLocked,
                    () => fixedNow,
                    (src, dest, op) =>
                    {
                        Interlocked.Increment(ref inFlightExecCount);
                        return FileSafetyHelper.SafeMove(src, dest);
                    }))
                {
                    queue.Configure(loaded.Config, loaded.Rules, loaded.Schedule);
                    queue.Start();

                    TestAssert.True(queue.MoveToLibrary(physicsSlide), "执行中去重测试：首次入队成功");
                    TestAssert.True(enteredWait.Wait(3000), "工作线程已进入 WaitStable");
                    TestAssert.False(queue.MoveToLibrary(physicsSlide), "任务执行期间同路径再次入队被去重");

                    releaseWait.Set();
                    TestAssert.True(queue.WaitForIdle(5000), "放行后队列处理完成");
                    TestAssert.Equal(1, inFlightExecCount, "执行期间重复入队只执行 1 次");
                }

                // 1c. 扩展名、忽略前缀与 MaxFileSizeMB 过滤
                string ignoredPrefixFile = Path.Combine(srcDir, "~$数学.pptx");
                string nonWhitelistFile = Path.Combine(srcDir, "readme.txt");
                string oversizedFile = Path.Combine(srcDir, "超大数学课件.pptx");
                WriteDummyFile(ignoredPrefixFile, 1024, 0x11);
                WriteDummyFile(nonWhitelistFile, 1024, 0x22);
                WriteDummyFile(oversizedFile, 1500 * 1024, 0x33);

                using (var queue = new SerialMoveQueue(
                    path => true,
                    path => false,
                    () => fixedNow,
                    null))
                {
                    queue.Configure(loaded.Config, loaded.Rules, loaded.Schedule);
                    queue.Paused = true;

                    TestAssert.False(queue.MoveToLibrary(ignoredPrefixFile), "忽略前缀 ~$ 开头文件拒绝入队");
                    TestAssert.False(queue.MoveToLibrary(nonWhitelistFile), "非白名单扩展名 .txt 拒绝入队");
                    TestAssert.False(queue.MoveToLibrary(oversizedFile), "超过 MaxFileSizeMB(1MB) 文件拒绝入队");
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test02_QqWatcherDebounceAndDiscovery()
        {
            string tempDir = CreateTempSubDir("agent_test02");
            try
            {
                var config = new AppConfig();
                config.DebounceSeconds = 5;

                var enqueued = new List<string>();
                DateTime currentNow = new DateTime(2026, 11, 10, 9, 0, 0);

                string watchDir = Path.Combine(tempDir, "QqRecv");
                string subMonthDir = Path.Combine(watchDir, "2026-11");
                string deepDir = Path.Combine(subMonthDir, "deep");
                Directory.CreateDirectory(deepDir);

                string slidePath = Path.Combine(watchDir, "三角函数.pptx");
                WriteDummyFile(slidePath, 2048, 0x41);

                using (var watcher = new QqFolderWatcher(
                    config,
                    path =>
                    {
                        enqueued.Add(path);
                        return true;
                    },
                    tempDir,
                    () => currentNow))
                {
                    // 2a. 防抖到期与连环改名重置时间
                    TestAssert.True(watcher.RecordCandidateForDebounce(slidePath, currentNow), "白名单文件登记防抖成功");
                    TestAssert.Equal(1, watcher.PendingDebounceCount, "防抖表有 1 条记录");

                    int flushedEarly = watcher.FlushExpiredDebounceEntries(currentNow.AddSeconds(4));
                    TestAssert.Equal(0, flushedEarly, "未到 5 秒到期时间不入队");
                    TestAssert.Equal(0, enqueued.Count, "未到期时回调未被调用");

                    // 第 3 秒时再次触发（模拟连环改名重置到期时间为 t0 + 8s）
                    TestAssert.True(watcher.RecordCandidateForDebounce(slidePath, currentNow.AddSeconds(3)), "第3秒重复事件重置到期时间");
                    int flushedAtSix = watcher.FlushExpiredDebounceEntries(currentNow.AddSeconds(6));
                    TestAssert.Equal(0, flushedAtSix, "重置后原第5秒节点不再触发入队");

                    int flushedAtEight = watcher.FlushExpiredDebounceEntries(currentNow.AddSeconds(8));
                    TestAssert.Equal(1, flushedAtEight, "到达重置后的第8秒到期入队");
                    TestAssert.Equal(1, enqueued.Count, "防抖到期后准确入队 1 次");
                    TestAssert.Equal(Path.GetFullPath(slidePath), enqueued[0], "入队路径匹配原文件");
                    TestAssert.Equal(0, watcher.PendingDebounceCount, "入队后防抖表已清空");

                    // 2b. 忽略前缀与改名清理旧路径
                    string tempPrefixFile = Path.Combine(watchDir, "~$三角函数.pptx");
                    TestAssert.False(watcher.RecordCandidateForDebounce(tempPrefixFile, currentNow), "忽略前缀 ~$ 文件不进防抖表");

                    string oldName = Path.Combine(watchDir, "旧名.pptx");
                    string newName = Path.Combine(watchDir, "新名.pptx");
                    TestAssert.True(watcher.RecordCandidateForDebounce(oldName, currentNow), "旧名进入防抖表");
                    TestAssert.True(watcher.RecordCandidateForDebounce(newName, oldName, currentNow.AddSeconds(2)), "改名事件登记新名并移除旧名");
                    TestAssert.Equal(1, watcher.PendingDebounceCount, "改名后防抖表仅保留新名 1 条");
                    enqueued.Clear();
                    watcher.FlushExpiredDebounceEntries(currentNow.AddSeconds(10));
                    TestAssert.Equal(1, enqueued.Count, "改名到期后仅新名入队");
                    TestAssert.Equal(Path.GetFullPath(newName), enqueued[0], "入队路径为改名后新路径");

                    // 2c. WatchPaths "auto" 展开与不存在路径忽略
                    string docsDir = Path.Combine(tempDir, "Docs");
                    string legacyRecv = Path.Combine(docsDir, "Tencent Files", "12345", "FileRecv");
                    string ntRecv = Path.Combine(docsDir, "Tencent Files", "67890", "nt_qq", "nt_data", "File", "Recv");
                    string manualExisting = Path.Combine(tempDir, "ManualRecv");
                    Directory.CreateDirectory(legacyRecv);
                    Directory.CreateDirectory(ntRecv);
                    Directory.CreateDirectory(manualExisting);

                    var watchCfg = new AppConfig();
                    watchCfg.WatchPaths = new List<WatchPathEntry>
                    {
                        new WatchPathEntry { Path = "auto", IncludeSubdirectories = true },
                        new WatchPathEntry { Path = manualExisting, IncludeSubdirectories = false },
                        new WatchPathEntry { Path = Path.Combine(tempDir, "NotExist"), IncludeSubdirectories = false }
                    };

                    List<QqFolderWatcher.WatchTarget> targets = QqFolderWatcher.ResolveWatchTargets(watchCfg, docsDir);
                    TestAssert.Equal(3, targets.Count, "ResolveWatchTargets 展开 auto 并仅保留存在的3个目录");

                    // 2d. Error 后轻量补扫：顶层 + 一级子目录最近 24h，不深层递归，忽略 >24h
                    enqueued.Clear();
                    string topRecent = Path.Combine(watchDir, "top_recent.pptx");
                    string topOld = Path.Combine(watchDir, "top_old.pptx");
                    string sub1Recent = Path.Combine(subMonthDir, "sub1_recent.pptx");
                    string deepRecent = Path.Combine(deepDir, "deep_recent.pptx");

                    WriteDummyFile(topRecent, 512, 0x01);
                    WriteDummyFile(topOld, 512, 0x02);
                    WriteDummyFile(sub1Recent, 512, 0x03);
                    WriteDummyFile(deepRecent, 512, 0x04);

                    File.SetLastWriteTime(topRecent, currentNow.AddHours(-2));
                    File.SetLastWriteTime(topOld, currentNow.AddHours(-30));
                    File.SetLastWriteTime(sub1Recent, currentNow.AddHours(-1));
                    File.SetLastWriteTime(deepRecent, currentNow.AddHours(-1));

                    int catchupCount = watcher.RunLightweightCatchupScan(new QqFolderWatcher.WatchTarget
                    {
                        Path = watchDir,
                        IncludeSubdirectories = true
                    });

                    // slidePath 也是刚创建的，所以顶层 2 个 (slidePath, topRecent) + 一级子目录 1 个 (sub1Recent) = 3
                    TestAssert.Equal(3, catchupCount, "轻量补扫仅扫顶层与一级子目录最近24h文件(跳过>24h和二级深层)");
                    TestAssert.False(enqueued.Contains(Path.GetFullPath(topOld)), "补扫排除超过24小时旧文件");
                    TestAssert.False(enqueued.Contains(Path.GetFullPath(deepRecent)), "补扫不递归二级子目录");
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test03_DesktopSweeperConditions()
        {
            var sweepTime = new TimeSpan(17, 30, 0);
            int delayHours = 12;

            // 1) 超 12 小时 -> true
            var nowMorning = new DateTime(2026, 11, 10, 10, 0, 0);
            TestAssert.True(
                DesktopSweeper.ShouldSweep(nowMorning.AddHours(-13), nowMorning, delayHours, sweepTime),
                "ShouldSweep 组合1：超过12小时 -> true");

            // 2) 未到延迟且未到 17:30 -> false
            var nowAfternoon = new DateTime(2026, 11, 10, 14, 0, 0);
            TestAssert.False(
                DesktopSweeper.ShouldSweep(nowAfternoon.AddHours(-4), nowAfternoon, delayHours, sweepTime),
                "ShouldSweep 组合2：未超12h且未到17:30 -> false");

            // 3) 已过 17:30 且静止超过 30 分钟 -> true
            var nowEvening = new DateTime(2026, 11, 10, 18, 0, 0);
            TestAssert.True(
                DesktopSweeper.ShouldSweep(nowEvening.AddMinutes(-35), nowEvening, delayHours, sweepTime),
                "ShouldSweep 组合3：已过17:30且静止超30分钟 -> true");

            // 4) 已过 17:30 但刚改过(<=30分钟) -> false
            TestAssert.False(
                DesktopSweeper.ShouldSweep(nowEvening.AddMinutes(-15), nowEvening, delayHours, sweepTime),
                "ShouldSweep 组合4：已过17:30但刚改过15分钟 -> false");

            // 边界补充：恰好 30 分钟仍为 false（要求 > 30 分钟），未来时间也为 false
            TestAssert.False(
                DesktopSweeper.ShouldSweep(nowEvening.AddMinutes(-30), nowEvening, delayHours, sweepTime),
                "ShouldSweep 边界：恰好30分钟 -> false");
            TestAssert.False(
                DesktopSweeper.ShouldSweep(nowEvening.AddMinutes(5), nowEvening, delayHours, sweepTime),
                "ShouldSweep 边界：未来修改时间 -> false");

            // 顶层扫描不递归测试
            string tempDir = CreateTempSubDir("agent_test03");
            try
            {
                string desktopDir = Path.Combine(tempDir, "Desktop");
                string nestedDir = Path.Combine(desktopDir, "Folder");
                Directory.CreateDirectory(nestedDir);

                string oldTopFile = Path.Combine(desktopDir, "物理复习.pptx");
                string freshTopFile = Path.Combine(desktopDir, "刚保存.pptx");
                string nestedFile = Path.Combine(nestedDir, "文件夹内.pptx");

                WriteDummyFile(oldTopFile, 512, 0x01);
                WriteDummyFile(freshTopFile, 512, 0x02);
                WriteDummyFile(nestedFile, 512, 0x03);

                File.SetLastWriteTime(oldTopFile, nowAfternoon.AddHours(-15));
                File.SetLastWriteTime(freshTopFile, nowAfternoon.AddMinutes(-10));
                File.SetLastWriteTime(nestedFile, nowAfternoon.AddHours(-20));

                var cfg = new AppConfig
                {
                    DesktopDelayHours = 12,
                    DesktopDailySweepTime = "17:30"
                };

                var swept = new List<string>();
                using (var sweeper = new DesktopSweeper(
                    cfg,
                    p =>
                    {
                        swept.Add(p);
                        return true;
                    },
                    () => nowAfternoon,
                    new[] { desktopDir }))
                {
                    int scheduledCount = sweeper.SweepScheduled();
                    TestAssert.Equal(1, scheduledCount, "SweepScheduled 仅入队满足条件的顶层文件");
                    TestAssert.Equal(Path.GetFullPath(oldTopFile), swept[0], "SweepScheduled 未递归子文件夹");

                    swept.Clear();
                    int manualCount = sweeper.SweepNow();
                    TestAssert.Equal(2, manualCount, "SweepNow 手动触发入队两个顶层候选文件且仍不递归子文件夹");
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test04_AgentLogTruncationAndSafety()
        {
            string tempDir = CreateTempSubDir("agent_test04");
            try
            {
                string logPath = Path.Combine(tempDir, "_Config", "agent.log");
                AgentLog.Configure(logPath);

                // 写入超过 2MB 日志触发截断
                string payload = new string('A', 300) + " 中文日志内容测试";
                int totalLines = 7200; // ~2.4MB
                for (int i = 0; i < totalLines; i++)
                {
                    AgentLog.Info("SEQ=" + i.ToString(CultureInfo.InvariantCulture) + " " + payload);
                }

                var infoAfterBurst = new FileInfo(logPath);
                TestAssert.True(infoAfterBurst.Exists, "AgentLog 成功生成 agent.log");
                TestAssert.True(
                    infoAfterBurst.Length > 512L * 1024L && infoAfterBurst.Length < AgentLog.DefaultMaxBytes,
                    "AgentLog 超过 2MB 后被截断保留后半部分 (当前=" + infoAfterBurst.Length + " bytes)");

                // 截断后继续追加写入，验证仍可写且格式正确
                string postMarker = "POST_TRUNCATE_WRITABLE_OK";
                AgentLog.Warn(postMarker);

                bool foundLastSeq = false;
                bool foundPostMarker = false;
                bool foundOldestSeq = false;
                string firstLine = null;
                string lastLine = null;

                foreach (string line in ReadLinesShared(logPath))
                {
                    if (firstLine == null)
                    {
                        firstLine = line;
                    }

                    lastLine = line;
                    if (line.Contains("SEQ=0 "))
                    {
                        foundOldestSeq = true;
                    }

                    if (line.Contains("SEQ=" + (totalLines - 1).ToString(CultureInfo.InvariantCulture) + " "))
                    {
                        foundLastSeq = true;
                    }

                    if (line.Contains(postMarker))
                    {
                        foundPostMarker = true;
                    }
                }

                TestAssert.False(foundOldestSeq, "截断后最旧的头部日志已被裁掉");
                TestAssert.True(foundLastSeq, "截断后保留了最新尾部日志");
                TestAssert.True(foundPostMarker, "截断后日志文件仍可正常继续写入");
                TestAssert.True(
                    firstLine != null && Regex.IsMatch(firstLine, @"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} \[(INFO|WARN|ERROR)\] "),
                    "截断后的首行仍符合完整日志行格式（无半行断裂）");
                TestAssert.True(
                    lastLine != null && Regex.IsMatch(lastLine, @"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} \[WARN\] "),
                    "追加日志行格式严格符合 yyyy-MM-dd HH:mm:ss [LEVEL] 消息");

                // 不存在根路径时写入失败静默不抛异常
                string nonexistentDriveLike = Path.Combine(
                    Environment.OSVersion.Platform == PlatformID.Win32NT ? @"Z:\__SlideKeeper_NoDrive__" : "/proc/slidekeeper_invalid_root",
                    "_Config",
                    "agent.log");
                AgentLog.Configure(nonexistentDriveLike);
                AgentLog.Error("不可写路径静默测试");
                TestAssert.True(true, "不可写路径写日志静默吞掉无异常");
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test05_CopyToLibraryPreservesSourceAndContent()
        {
            string tempDir = CreateTempSubDir("agent_test05");
            try
            {
                string usbDir = Path.Combine(tempDir, "usb");
                string libRoot = Path.Combine(tempDir, "lib");
                Directory.CreateDirectory(usbDir);
                Directory.CreateDirectory(libRoot);

                var loaded = ConfigManager.LoadOrCreateDefaults(Path.Combine(libRoot, "_Config"));
                loaded.Config.LibraryRoot = libRoot;

                string srcFile = Path.Combine(usbDir, "函数图像与性质.pptx");
                WritePatternFile(srcFile, 200 * 1024); // 200KB > 64KB 缓冲
                string mirrorFile = Path.Combine(tempDir, "mirror.pptx");
                File.Copy(srcFile, mirrorFile);

                var fixedNow = new DateTime(2026, 11, 12, 14, 30, 0);
                File.SetCreationTime(srcFile, fixedNow);
                File.SetLastWriteTime(srcFile, fixedNow);

                using (var queue = new SerialMoveQueue(
                    path => FileSafetyHelper.WaitStable(path, 2, 10),
                    FileSafetyHelper.IsFileLocked,
                    () => fixedNow,
                    null))
                {
                    queue.Configure(loaded.Config, loaded.Rules, loaded.Schedule);
                    queue.Start();

                    bool enqueuedFirst = queue.CopyToLibrary(srcFile, UsbRecentCapturer.UsbMaxFileSizeMB);
                    TestAssert.True(enqueuedFirst, "CopyToLibrary 首次入队成功");
                    TestAssert.True(queue.WaitForIdle(5000), "CopyToLibrary 首轮处理完成");

                    string expectedDest = Path.Combine(libRoot, "数学", "2026-11", "1112_函数图像与性质.pptx");
                    TestAssert.True(File.Exists(srcFile), "CopyToLibrary 完成后源文件必须保留不被删除");
                    TestAssert.True(File.Exists(expectedDest), "CopyToLibrary 目标文件已生成在对应学科月目录");
                    TestAssert.True(FilesEqualStreaming(mirrorFile, expectedDest), "CopyToLibrary 目标与源逐字节完全一致");
                    TestAssert.Equal(0, Directory.GetFiles(Path.GetDirectoryName(expectedDest), "*.part").Length, "CopyToLibrary 完成后无残留 .part");

                    // 再次对同一未修改文件执行 CopyToLibrary：命中去重时也绝对不能删除源，且不生成 _2 副本
                    bool enqueuedSecond = queue.CopyToLibrary(srcFile, UsbRecentCapturer.UsbMaxFileSizeMB);
                    TestAssert.True(enqueuedSecond, "前轮结束后允许再次入队 CopyToLibrary 检查");
                    TestAssert.True(queue.WaitForIdle(5000), "CopyToLibrary 去重检查完成");

                    TestAssert.True(File.Exists(srcFile), "CopyToLibrary 命中库内同大小重名去重时仍必须保留源文件");
                    TestAssert.Equal(1, Directory.GetFiles(Path.GetDirectoryName(expectedDest)).Length, "去重跳过后未产生多余 _2 副本");
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test06_UsbRecentFiltering()
        {
            string tempDir = CreateTempSubDir("agent_test06");
            try
            {
                string recentDir = Path.Combine(tempDir, "Recent");
                Directory.CreateDirectory(recentDir);

                var cfg = new AppConfig();
                var captured = new List<string>();

                using (var capturer = new UsbRecentCapturer(
                    cfg,
                    p =>
                    {
                        captured.Add(p);
                        return true;
                    },
                    recentDir,
                    () => new[] { 'E' }))
                {
                    capturer.Start();
                    TestAssert.Equal(1, capturer.RemovableDriveCount, "检测到 1 个可移动盘符 E");
                    TestAssert.True(capturer.IsRecentWatcherActive, "可移动盘符非空时启用 Recent 监听");

                    TestAssert.True(capturer.IsEligibleTargetPath(@"E:\课件\高一数学\函数.pptx"), "可移动盘符 E 白名单课件允许备份");
                    TestAssert.False(capturer.IsEligibleTargetPath(@"C:\Users\Teacher\Desktop\函数.pptx"), "非可移动盘符 C 拒绝通过 UsbRecent 备份");
                    TestAssert.False(capturer.IsEligibleTargetPath(@"E:\~$临时.pptx"), "忽略前缀 ~$ 拒绝备份");
                    TestAssert.False(capturer.IsEligibleTargetPath(@"E:\安装包.exe"), "非白名单扩展名 .exe 拒绝备份");

                    capturer.RefreshRemovableDrives(new char[0]);
                    TestAssert.Equal(0, capturer.RemovableDriveCount, "可移动盘符拔出后集合为空");
                    TestAssert.False(capturer.IsRecentWatcherActive, "可移动盘符为空时自动停用 Recent 监听");
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test07_AgentServiceHostBehavior()
        {
            TestAssert.Equal(@"D:\班级课件库", AgentServiceHost.DetermineInitialLibraryRoot(null), "AgentServiceHost 默认路径为 D:\\班级课件库");
            TestAssert.Equal(@"C:\CustomLib", AgentServiceHost.DetermineInitialLibraryRoot("  C:\\CustomLib  "), "AgentServiceHost 尊重自定义覆盖路径");

            string tempDir = CreateTempSubDir("agent_test07");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                Directory.CreateDirectory(libRoot);

                string userRoot = Path.Combine(tempDir, "MockDownloads");
                Directory.CreateDirectory(userRoot);
                string bootSlide = Path.Combine(userRoot, "数学开机补扫.pptx");
                WriteDummyFile(bootSlide, 512, 0x11);

                var sweepCaptured = new List<string>();
                using (var firstCapturedEvent = new ManualResetEventSlim(false))
                {
                    int initCallbackCount = 0;
                    string callbackConfigDir = null;
                    using (var host = new AgentServiceHost(
                        libRoot,
                        (cfg, cfgDir) =>
                        {
                            initCallbackCount++;
                            callbackConfigDir = cfgDir;
                        },
                        null,
                        null,
                        new[] { new UserFolderSweeper.ScanRootEntry { Label = "下载", Path = userRoot } },
                        path =>
                        {
                            lock (sweepCaptured)
                            {
                                sweepCaptured.Add(path);
                            }

                            firstCapturedEvent.Set();
                            return true;
                        }))
                    {
                        host.Start();
                        host.Start();

                        TestAssert.True(host.IsInitialized, "有效目录启动 AgentServiceHost 成功初始化");
                        TestAssert.Equal(1, initCallbackCount, "重复调用 Start 仅初始化一次后台服务");
                        TestAssert.Equal(Path.Combine(libRoot, "_Config"), callbackConfigDir, "就绪回调收到正确 _Config 目录");
                        TestAssert.Equal(libRoot, host.EffectiveLibraryRoot, "EffectiveLibraryRoot 与实际库目录一致");

                        TestAssert.True(firstCapturedEvent.Wait(5000), "AgentServiceHost 初始化末尾异步触发用户目录补扫");
                        TestAssert.True(sweepCaptured.Contains(Path.GetFullPath(bootSlide)), "启动补扫捕获模拟下载目录中的课件");

                        // 补扫线程结束后可再次通过 SweepUserFoldersNow 触发刷新补扫
                        string refreshSlide = Path.Combine(userRoot, "物理刷新补扫.pptx");
                        WriteDummyFile(refreshSlide, 512, 0x22);
                        bool refreshTriggered = false;
                        for (int attempt = 0; attempt < 50; attempt++)
                        {
                            if (host.SweepUserFoldersNow())
                            {
                                refreshTriggered = true;
                                break;
                            }

                            Thread.Sleep(20);
                        }

                        TestAssert.True(refreshTriggered, "SweepUserFoldersNow 在上轮结束后可再次触发补扫");

                        bool refreshCaptured = false;
                        for (int waitIdx = 0; waitIdx < 100; waitIdx++)
                        {
                            lock (sweepCaptured)
                            {
                                if (sweepCaptured.Contains(Path.GetFullPath(refreshSlide)))
                                {
                                    refreshCaptured = true;
                                    break;
                                }
                            }

                            Thread.Sleep(20);
                        }

                        TestAssert.True(refreshCaptured, "SweepUserFoldersNow 成功捕获新增课件");

                        host.Paused = true;
                        TestAssert.True(host.Paused, "AgentServiceHost.Paused 可切换为 true");
                        host.Paused = false;
                        TestAssert.False(host.Paused, "AgentServiceHost.Paused 可恢复为 false");
                    }
                }

                // 模拟盘符不存在（如 Linux 下 Windows 盘符路径）时不崩溃、不落盘
                using (var missingDriveHost = new AgentServiceHost(
                    @"Z:\NotExistDrive\SlideKeeperLib",
                    null,
                    null,
                    null,
                    new UserFolderSweeper.ScanRootEntry[0],
                    _ => false))
                {
                    missingDriveHost.Start();
                    TestAssert.False(missingDriveHost.IsInitialized, "盘符不存在时保持未初始化等待状态");
                    TestAssert.False(missingDriveHost.SweepUserFoldersNow(), "服务未就绪时 SweepUserFoldersNow 返回 false");
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test08_UserFolderSweeperBoundariesAndTriggers()
        {
            string tempDir = CreateTempSubDir("agent_test08");
            try
            {
                // 8a. 三类根目录解析（含 CommonDesktop、Downloads 拼装、异常/缺失跳过与去重）
                TestAssert.Equal(
                    @"C:\Users\Teacher\Downloads",
                    UserFolderSweeper.BuildDownloadsPath(@"C:\Users\Teacher"),
                    "BuildDownloadsPath 正确拼装 Windows Downloads 子目录");
                TestAssert.Equal(
                    @"C:\Users\Teacher\Downloads",
                    UserFolderSweeper.BuildDownloadsPath(@"C:\Users\Teacher\"),
                    "BuildDownloadsPath 去除尾部多余分隔符后拼装 Downloads");
                TestAssert.Equal(
                    string.Empty,
                    UserFolderSweeper.BuildDownloadsPath("   "),
                    "BuildDownloadsPath 对空白 UserProfile 返回空串");

                string mockDesktop = Path.Combine(tempDir, "Desktop");
                string mockCommonDesktop = Path.Combine(tempDir, "CommonDesktop");
                string mockProfile = Path.Combine(tempDir, "Profile");
                string mockDownloads = Path.Combine(mockProfile, "Downloads");
                string mockDocs = Path.Combine(tempDir, "Documents");
                Directory.CreateDirectory(mockDesktop);
                Directory.CreateDirectory(mockCommonDesktop);
                Directory.CreateDirectory(mockDownloads);
                Directory.CreateDirectory(mockDocs);

                List<UserFolderSweeper.ScanRootEntry> resolvedAll = UserFolderSweeper.ResolveScanRoots(
                    folder =>
                    {
                        switch (folder)
                        {
                            case Environment.SpecialFolder.Desktop:
                                return mockDesktop;
                            case Environment.SpecialFolder.CommonDesktopDirectory:
                                return mockCommonDesktop;
                            case Environment.SpecialFolder.UserProfile:
                                return mockProfile;
                            case Environment.SpecialFolder.MyDocuments:
                                return mockDocs;
                            default:
                                return string.Empty;
                        }
                    },
                    Directory.Exists,
                    null);
                TestAssert.Equal(4, resolvedAll.Count, "ResolveScanRoots 解析桌面、公共桌面、下载、文档全部 4 个存在根");
                TestAssert.Equal(Path.GetFullPath(mockDownloads), resolvedAll[2].Path, "ResolveScanRoots 第 3 根为 UserProfile\\Downloads");

                // 模拟 CommonDesktop 解析抛异常、UserProfile 下无 Downloads 时，跳过失败/缺失根
                string profileNoDownloads = Path.Combine(tempDir, "ProfileNoDownloads");
                Directory.CreateDirectory(profileNoDownloads);
                List<UserFolderSweeper.ScanRootEntry> resolvedPartial = UserFolderSweeper.ResolveScanRoots(
                    folder =>
                    {
                        if (folder == Environment.SpecialFolder.CommonDesktopDirectory)
                        {
                            throw new UnauthorizedAccessException("mock error");
                        }

                        if (folder == Environment.SpecialFolder.Desktop)
                        {
                            return mockDesktop;
                        }

                        if (folder == Environment.SpecialFolder.UserProfile)
                        {
                            return profileNoDownloads;
                        }

                        if (folder == Environment.SpecialFolder.MyDocuments)
                        {
                            return mockDocs;
                        }

                        return string.Empty;
                    },
                    Directory.Exists,
                    null);
                TestAssert.Equal(2, resolvedPartial.Count, "ResolveScanRoots 自动跳过解析异常和 Downloads 不存在的根");

                List<UserFolderSweeper.ScanRootEntry> resolvedDedup = UserFolderSweeper.ResolveScanRoots(
                    folder => folder == Environment.SpecialFolder.Desktop || folder == Environment.SpecialFolder.CommonDesktopDirectory
                        ? mockDesktop
                        : string.Empty,
                    Directory.Exists,
                    null);
                TestAssert.Equal(1, resolvedDedup.Count, "ResolveScanRoots 对重复根目录自动去重");

                // 8b. 深度上限截断（MaxDepth = 6：第0..6层入队，第7层截断）
                string depthRoot = Path.Combine(tempDir, "DepthRoot");
                string d5WeChat = Path.Combine(depthRoot, "WeChat Files", "wxid_abc", "FileStorage", "File", "2026-11");
                string d6Dir = Path.Combine(d5WeChat, "sub6");
                string d7Dir = Path.Combine(d6Dir, "sub7");
                Directory.CreateDirectory(d7Dir);

                string fDepth0 = Path.Combine(depthRoot, "0层课件.pptx");
                string fDepth5 = Path.Combine(d5WeChat, "5层微信课件.pptx");
                string fDepth6 = Path.Combine(d6Dir, "6层边界课件.pptx");
                string fDepth7 = Path.Combine(d7Dir, "7层超限课件.pptx");
                WriteDummyFile(fDepth0, 256, 0x01);
                WriteDummyFile(fDepth5, 256, 0x02);
                WriteDummyFile(fDepth6, 256, 0x03);
                WriteDummyFile(fDepth7, 256, 0x04);

                var baseCfg = new AppConfig
                {
                    LibraryRoot = Path.Combine(tempDir, "LibSeparate"),
                    MaxFileSizeMB = 1
                };

                var depthEnqueued = new List<string>();
                using (var depthSweeper = new UserFolderSweeper(
                    baseCfg,
                    p =>
                    {
                        depthEnqueued.Add(p);
                        return true;
                    },
                    new[] { new UserFolderSweeper.ScanRootEntry { Label = "文档", Path = depthRoot } },
                    Path.Combine(tempDir, "AppSeparate"),
                    null, null,
                    UserFolderSweeper.MaxDepth,
                    UserFolderSweeper.MaxVisitedEntries,
                    UserFolderSweeper.MaxEnqueuedCandidates,
                    null, null, p => { depthEnqueued.Add(p); return true; }))
                {
                    int cnt = depthSweeper.SweepNow();
                    TestAssert.Equal(3, cnt, "深度边界 MaxDepth=6 精确入队第0、5、6层共3个课件");
                    TestAssert.True(depthEnqueued.Contains(Path.GetFullPath(fDepth0)), "深度0层课件入队");
                    TestAssert.True(depthEnqueued.Contains(Path.GetFullPath(fDepth5)), "深度5层(模拟微信按月目录)课件入队");
                    TestAssert.True(depthEnqueued.Contains(Path.GetFullPath(fDepth6)), "深度6层边界课件入队");
                    TestAssert.False(depthEnqueued.Contains(Path.GetFullPath(fDepth7)), "深度7层目录被截断不进入");
                }

                // 8c. 重解析点与 Hidden/System 目录跳过（纯函数 + 临时目录替身）
                TestAssert.True(
                    UserFolderSweeper.ShouldEnterDirectoryAttributes(FileAttributes.Directory),
                    "普通目录允许进入");
                TestAssert.True(
                    UserFolderSweeper.ShouldEnterDirectoryAttributes(FileAttributes.Directory | FileAttributes.ReadOnly),
                    "只读普通目录允许进入");
                TestAssert.False(
                    UserFolderSweeper.ShouldEnterDirectoryAttributes(FileAttributes.Directory | FileAttributes.ReparsePoint),
                    "ReparsePoint 属性目录禁止进入");
                TestAssert.False(
                    UserFolderSweeper.ShouldEnterDirectoryAttributes(FileAttributes.Directory | FileAttributes.Hidden),
                    "Hidden 属性目录禁止进入");
                TestAssert.False(
                    UserFolderSweeper.ShouldEnterDirectoryAttributes(FileAttributes.Directory | FileAttributes.System),
                    "System 属性目录禁止进入");
                TestAssert.False(
                    UserFolderSweeper.ShouldEnterDirectoryAttributes(FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint),
                    "组合 Hidden|System|ReparsePoint 目录禁止进入");

                string attrRoot = Path.Combine(tempDir, "AttrRoot");
                string normalSub = Path.Combine(attrRoot, "NormalSub");
                string dotHiddenSub = Path.Combine(attrRoot, ".hiddenSub");
                string symlinkTarget = Path.Combine(tempDir, "SymlinkTarget");
                string symlinkSub = Path.Combine(attrRoot, "LinkSub");
                Directory.CreateDirectory(normalSub);
                Directory.CreateDirectory(dotHiddenSub);
                Directory.CreateDirectory(symlinkTarget);

                string normalSlide = Path.Combine(normalSub, "正常子目录课件.pptx");
                string hiddenSubSlide = Path.Combine(dotHiddenSub, "隐藏目录内课件.pptx");
                string symlinkTargetSlide = Path.Combine(symlinkTarget, "软链目标内课件.pptx");
                WriteDummyFile(normalSlide, 256, 0x10);
                WriteDummyFile(hiddenSubSlide, 256, 0x11);
                WriteDummyFile(symlinkTargetSlide, 256, 0x12);

                TryApplyHiddenAttribute(dotHiddenSub);
                bool dotHiddenDetected = !UserFolderSweeper.ShouldEnterDirectoryAttributes(File.GetAttributes(dotHiddenSub));
                bool symlinkCreatedAsReparse = TryCreateDirectorySymlink(symlinkSub, symlinkTarget)
                    && !UserFolderSweeper.ShouldEnterDirectoryAttributes(File.GetAttributes(symlinkSub));

                var attrEnqueued = new List<string>();
                using (var attrSweeper = new UserFolderSweeper(
                    baseCfg,
                    p =>
                    {
                        attrEnqueued.Add(p);
                        return true;
                    },
                    new[] { new UserFolderSweeper.ScanRootEntry { Label = "文档", Path = attrRoot } },
                    Path.Combine(tempDir, "AppSeparate"),
                    null,
                    UserFolderSweeper.MaxDepth,
                    UserFolderSweeper.MaxVisitedEntries,
                    UserFolderSweeper.MaxEnqueuedCandidates))
                {
                    attrSweeper.SweepNow();
                    TestAssert.True(attrEnqueued.Contains(Path.GetFullPath(normalSlide)), "普通子目录内课件正常入队");
                    if (dotHiddenDetected)
                    {
                        TestAssert.False(attrEnqueued.Contains(Path.GetFullPath(hiddenSubSlide)), "磁盘 Hidden 属性目录被跳过不进入");
                    }
                    else
                    {
                        TestAssert.True(true, "当前文件系统未保留 Hidden 位，Hidden 跳过已由纯函数覆盖");
                    }

                    if (symlinkCreatedAsReparse)
                    {
                        TestAssert.False(attrEnqueued.Contains(Path.GetFullPath(Path.Combine(symlinkSub, "软链目标内课件.pptx"))), "磁盘 ReparsePoint 符号链接目录被跳过不进入");
                    }
                    else
                    {
                        TestAssert.True(true, "当前文件系统未将符号链接标记为 ReparsePoint，重解析点跳过已由纯函数覆盖");
                    }
                }

                // 8d. ~$、.、~ 前缀、非白名单扩展名及大小限制过滤，下载根不套用 24 小时延迟
                string filterRoot = Path.Combine(tempDir, "FilterRoot");
                Directory.CreateDirectory(filterRoot);
                string tildeDollar = Path.Combine(filterRoot, "~$数学讲义.pptx");
                string dotPrefix = Path.Combine(filterRoot, ".隐藏备份.pptx");
                string tildePrefix = Path.Combine(filterRoot, "~临时.pptx");
                string nonWhitelist = Path.Combine(filterRoot, "教学计划.txt");
                string oversized = Path.Combine(filterRoot, "超大视频课件.pptx");
                string freshValid = Path.Combine(filterRoot, "刚保存函数.pptx");
                WriteDummyFile(tildeDollar, 256, 0x01);
                WriteDummyFile(dotPrefix, 256, 0x02);
                WriteDummyFile(tildePrefix, 256, 0x03);
                WriteDummyFile(nonWhitelist, 256, 0x04);
                WriteDummyFile(oversized, 1500 * 1024, 0x05);
                WriteDummyFile(freshValid, 512, 0x06);

                var filterEnqueued = new List<string>();
                using (var filterSweeper = new UserFolderSweeper(
                    baseCfg,
                    p =>
                    {
                        filterEnqueued.Add(p);
                        return true;
                    },
                    new[] { new UserFolderSweeper.ScanRootEntry { Label = "下载", Path = filterRoot } },
                    Path.Combine(tempDir, "AppSeparate"),
                    null,
                    UserFolderSweeper.MaxDepth,
                    UserFolderSweeper.MaxVisitedEntries,
                    UserFolderSweeper.MaxEnqueuedCandidates))
                {
                    int filterCount = filterSweeper.SweepNow();
                    TestAssert.Equal(1, filterCount, "下载补扫仅入队 1 个合法白名单课件（不受 24 小时延迟限制）");
                    TestAssert.Equal(Path.GetFullPath(freshValid), filterEnqueued[0], "刚创建的有效课件立即入队");
                    TestAssert.False(filterEnqueued.Contains(Path.GetFullPath(tildeDollar)), "~$ 前缀文件被过滤");
                    TestAssert.False(filterEnqueued.Contains(Path.GetFullPath(dotPrefix)), ". 前缀文件被过滤");
                    TestAssert.False(filterEnqueued.Contains(Path.GetFullPath(tildePrefix)), "~ 前缀文件被过滤");
                    TestAssert.False(filterEnqueued.Contains(Path.GetFullPath(nonWhitelist)), "非白名单扩展名 .txt 被过滤");
                    TestAssert.False(filterEnqueued.Contains(Path.GetFullPath(oversized)), "超 MaxFileSizeMB 限制文件被过滤");
                }

                // 8e. 排除课件库根目录子树与程序自身所在目录（不误伤同前缀兄弟目录）
                TestAssert.True(
                    UserFolderSweeper.IsPathEqualOrSubtree(@"D:\班级课件库\数学\2026-11", @"D:\班级课件库"),
                    "IsPathEqualOrSubtree 识别课件库子目录");
                TestAssert.False(
                    UserFolderSweeper.IsPathEqualOrSubtree(@"D:\班级课件库备份\数学", @"D:\班级课件库"),
                    "IsPathEqualOrSubtree 不误排同前缀兄弟目录");

                string exclRoot = Path.Combine(tempDir, "ExclRoot");
                string embeddedLib = Path.Combine(exclRoot, "班级课件库");
                string embeddedLibSub = Path.Combine(embeddedLib, "数学", "2026-11");
                string siblingKeep = Path.Combine(exclRoot, "班级课件库备份");
                string embeddedAppDir = Path.Combine(exclRoot, "SlideKeeper");
                Directory.CreateDirectory(embeddedLibSub);
                Directory.CreateDirectory(siblingKeep);
                Directory.CreateDirectory(embeddedAppDir);

                string inLibSlide = Path.Combine(embeddedLibSub, "已归档课件.pptx");
                string inAppSlide = Path.Combine(embeddedAppDir, "自带示例.pptx");
                string siblingSlide = Path.Combine(siblingKeep, "待归档课件.pptx");
                WriteDummyFile(inLibSlide, 256, 0x01);
                WriteDummyFile(inAppSlide, 256, 0x02);
                WriteDummyFile(siblingSlide, 256, 0x03);

                var exclCfg = new AppConfig { LibraryRoot = embeddedLib, MaxFileSizeMB = 10 };
                var exclEnqueued = new List<string>();
                using (var exclSweeper = new UserFolderSweeper(
                    exclCfg,
                    p =>
                    {
                        exclEnqueued.Add(p);
                        return true;
                    },
                    new[] { new UserFolderSweeper.ScanRootEntry { Label = "文档", Path = exclRoot } },
                    embeddedAppDir,
                    null,
                    UserFolderSweeper.MaxDepth,
                    UserFolderSweeper.MaxVisitedEntries,
                    UserFolderSweeper.MaxEnqueuedCandidates))
                {
                    int cnt = exclSweeper.SweepNow();
                    TestAssert.Equal(1, cnt, "排除课件库与程序自身目录后仅收集同前缀兄弟目录课件");
                    TestAssert.Equal(Path.GetFullPath(siblingSlide), exclEnqueued[0], "同前缀兄弟目录课件正常入队");
                    TestAssert.False(exclEnqueued.Contains(Path.GetFullPath(inLibSlide)), "课件库子树内文件被排除");
                    TestAssert.False(exclEnqueued.Contains(Path.GetFullPath(inAppSlide)), "程序自身目录内文件被排除");
                }

                // 8f. 单次访问条目上限与入队候选上限截断 + 日志写汇总
                string logPath = Path.Combine(tempDir, "_Config", "agent.log");
                AgentLog.Configure(logPath);

                string visitedCapRoot = Path.Combine(tempDir, "VisitedCapRoot");
                Directory.CreateDirectory(visitedCapRoot);
                for (int i = 0; i < 12; i++)
                {
                    WriteDummyFile(Path.Combine(visitedCapRoot, "noise_" + i.ToString("00", CultureInfo.InvariantCulture) + ".txt"), 64, 0x01);
                }

                using (var visitedCapSweeper = new UserFolderSweeper(
                    baseCfg,
                    _ => true,
                    new[] { new UserFolderSweeper.ScanRootEntry { Label = "下载", Path = visitedCapRoot } },
                    Path.Combine(tempDir, "AppSeparate"),
                    null,
                    UserFolderSweeper.MaxDepth,
                    5,
                    100))
                {
                    UserFolderSweeper.SweepSummary s = visitedCapSweeper.SweepWithSummary();
                    TestAssert.True(s.VisitedLimitReached, "超出单次访问条目上限(5)时触发截断标记");
                    TestAssert.Equal(5, s.TotalVisitedEntries, "触发访问条目上限后总访问条数严格不超过 5");
                }

                string enqueueCapRoot = Path.Combine(tempDir, "EnqueueCapRoot");
                Directory.CreateDirectory(enqueueCapRoot);
                DateTime overdueStamp = DateTime.Now.AddHours(-25);
                for (int i = 0; i < 6; i++)
                {
                    string capFile = Path.Combine(enqueueCapRoot, "slide_" + i.ToString("00", CultureInfo.InvariantCulture) + ".pptx");
                    WriteDummyFile(capFile, 128, 0x02);
                    File.SetLastWriteTime(capFile, overdueStamp);
                }

                var capEnqueued = new List<string>();
                using (var enqueueCapSweeper = new UserFolderSweeper(
                    baseCfg,
                    p =>
                    {
                        capEnqueued.Add(p);
                        return true;
                    },
                    new[] { new UserFolderSweeper.ScanRootEntry { Label = "桌面", Path = enqueueCapRoot } },
                    Path.Combine(tempDir, "AppSeparate"),
                    null,
                    UserFolderSweeper.MaxDepth,
                    100,
                    3))
                {
                    UserFolderSweeper.SweepSummary s = enqueueCapSweeper.SweepWithSummary();
                    TestAssert.True(s.EnqueuedLimitReached, "超出单次入队上限(3)时触发截断标记");
                    TestAssert.Equal(3, s.TotalEnqueuedFiles, "入队上限截断后仅入队 3 个课件");
                    TestAssert.Equal(3, capEnqueued.Count, "入队回调仅被调用 3 次");
                }

                bool foundCapWarnLog = false;
                bool foundSummaryInfoLog = false;
                foreach (string line in ReadLinesShared(logPath))
                {
                    if (line.Contains("[WARN]") && line.Contains("单次"))
                    {
                        foundCapWarnLog = true;
                    }

                    if (line.Contains("[INFO]")
                        && line.Contains("UserFolderSweeper 补扫汇总:")
                        && line.Contains("桌面(扫描=")
                        && line.Contains("入队=")
                        && line.Contains("跳过="))
                    {
                        foundSummaryInfoLog = true;
                    }
                }

                TestAssert.True(foundCapWarnLog, "超限停止写入 AgentLog 告警");
                TestAssert.True(foundSummaryInfoLog, "每次补扫写入含各根扫描/入队/跳过数的单行汇总日志");

                // 8g. 防重入与后台线程 BelowNormal 优先级验证
                string reentrantRoot = Path.Combine(tempDir, "ReentrantRoot");
                Directory.CreateDirectory(reentrantRoot);
                WriteDummyFile(Path.Combine(reentrantRoot, "并发测试.pptx"), 128, 0x07);

                using (var enteredSweep = new ManualResetEventSlim(false))
                using (var releaseSweep = new ManualResetEventSlim(false))
                {
                    ThreadPriority? observedPriority = null;
                    int callCount = 0;

                    using (var reentrantSweeper = new UserFolderSweeper(
                        baseCfg,
                        p =>
                        {
                            Interlocked.Increment(ref callCount);
                            observedPriority = Thread.CurrentThread.Priority;
                            enteredSweep.Set();
                            releaseSweep.Wait(5000);
                            return true;
                        },
                        new[] { new UserFolderSweeper.ScanRootEntry { Label = "文档", Path = reentrantRoot } },
                        Path.Combine(tempDir, "AppSeparate"),
                        null,
                        UserFolderSweeper.MaxDepth,
                        UserFolderSweeper.MaxVisitedEntries,
                        UserFolderSweeper.MaxEnqueuedCandidates))
                    {
                        bool started = reentrantSweeper.StartBackgroundSweep();
                        TestAssert.True(started, "首次 StartBackgroundSweep 启动后台补扫成功");
                        TestAssert.True(enteredSweep.Wait(5000), "后台补扫线程成功进入执行回调");
                        TestAssert.True(reentrantSweeper.IsSweeping, "补扫进行中 IsSweeping 为 true");
                        TestAssert.Equal(ThreadPriority.BelowNormal, observedPriority.GetValueOrDefault(ThreadPriority.Normal), "后台补扫线程以 BelowNormal 优先级运行");
                        TestAssert.False(reentrantSweeper.StartBackgroundSweep(), "正在补扫时再次调用 StartBackgroundSweep 防重入返回 false");
                        TestAssert.Equal(0, reentrantSweeper.SweepNow(), "正在补扫时调用 SweepNow 防重入直接返回 0");

                        releaseSweep.Set();

                        bool idleAgain = false;
                        for (int i = 0; i < 100; i++)
                        {
                            if (!reentrantSweeper.IsSweeping)
                            {
                                idleAgain = true;
                                break;
                            }

                            Thread.Sleep(20);
                        }

                        TestAssert.True(idleAgain, "首轮补扫释放后 IsSweeping 恢复为 false");
                        TestAssert.Equal(1, callCount, "防重入期间回调仅执行 1 次");
                        TestAssert.Equal(1, reentrantSweeper.SweepNow(), "补扫结束后可再次正常执行");
                    }
                }

                // 8h. 硬边界常量与 SerialMoveQueue 真实串行移动集成（含模拟下载与微信接收目录）
                TestAssert.Equal(6, UserFolderSweeper.MaxDepth, "MaxDepth 硬边界常量为 6");
                TestAssert.Equal(20000, UserFolderSweeper.MaxVisitedEntries, "MaxVisitedEntries 硬边界常量为 20000");
                TestAssert.Equal(5000, UserFolderSweeper.MaxEnqueuedCandidates, "MaxEnqueuedCandidates 硬边界常量为 5000");

                string e2eLib = Path.Combine(tempDir, "E2ELib");
                string e2eDownloads = Path.Combine(tempDir, "E2EDownloads");
                string e2eDocs = Path.Combine(tempDir, "E2EDocs");
                string e2eWeChatMonth = Path.Combine(e2eDocs, "xwechat_files", "wx_u1", "msg", "file", "2026-11");
                Directory.CreateDirectory(e2eLib);
                Directory.CreateDirectory(e2eDownloads);
                Directory.CreateDirectory(e2eWeChatMonth);

                var e2eLoaded = ConfigManager.LoadOrCreateDefaults(Path.Combine(e2eLib, "_Config"));
                e2eLoaded.Config.LibraryRoot = e2eLib;

                string dlSlide = Path.Combine(e2eDownloads, "化学方程式专题.pptx");
                string wxSlide = Path.Combine(e2eWeChatMonth, "牛顿定律课件.pptx");
                string wxTempIgnore = Path.Combine(e2eWeChatMonth, "~$牛顿定律课件.pptx");
                WriteDummyFile(dlSlide, 1024, 0x21);
                WriteDummyFile(wxSlide, 1024, 0x22);
                WriteDummyFile(wxTempIgnore, 1024, 0x23);

                var e2eNow = new DateTime(2026, 11, 29, 10, 0, 0);
                File.SetCreationTime(dlSlide, e2eNow);
                File.SetLastWriteTime(dlSlide, e2eNow);
                File.SetCreationTime(wxSlide, e2eNow);
                File.SetLastWriteTime(wxSlide, e2eNow);

                using (var queue = new SerialMoveQueue(
                    path => FileSafetyHelper.WaitStable(path, 2, 10),
                    FileSafetyHelper.IsFileLocked,
                    () => e2eNow,
                    null))
                {
                    queue.Configure(e2eLoaded.Config, e2eLoaded.Rules, e2eLoaded.Schedule);
                    queue.Start();

                    using (var e2eSweeper = new UserFolderSweeper(
                        e2eLoaded.Config,
                        queue.MoveToLibrary,
                        new[]
                        {
                            new UserFolderSweeper.ScanRootEntry { Label = "下载", Path = e2eDownloads },
                            new UserFolderSweeper.ScanRootEntry { Label = "文档", Path = e2eDocs }
                        },
                        Path.Combine(tempDir, "E2EApp"),
                        null, null,
                        UserFolderSweeper.MaxDepth,
                        UserFolderSweeper.MaxVisitedEntries,
                        UserFolderSweeper.MaxEnqueuedCandidates,
                        null, null, queue.CopyToLibrary))
                    {
                        int movedEnqueued = e2eSweeper.SweepNow();
                        TestAssert.Equal(2, movedEnqueued, "端到端补扫入队下载与微信接收目录共 2 份课件");
                        TestAssert.True(queue.WaitForIdle(5000), "SerialMoveQueue 在限时内完成串行移动");
                    }
                }

                string expectedChemDest = Path.Combine(e2eLib, "化学", "2026-11", "1129_化学方程式专题.pptx");
                string expectedPhysDest = Path.Combine(e2eLib, "物理", "2026-11", "1129_牛顿定律课件.pptx");
                TestAssert.False(File.Exists(dlSlide), "下载目录课件已被移动移除源");
                TestAssert.True(File.Exists(wxSlide), "从文档父目录发现微信课件时也只复制并保留原件");
                TestAssert.True(File.Exists(wxTempIgnore), "~$ 临时文件原封不动保留");
                TestAssert.True(File.Exists(expectedChemDest), "下载目录课件正确分类归档至 化学\\2026-11");
                TestAssert.True(File.Exists(expectedPhysDest), "微信接收目录课件正确分类归档至 物理\\2026-11");
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test09_Stage8PatchWhiteboardExtensionsAndClassification()
        {
            var defaultConfig = new AppConfig();
            TestAssert.True(FileFilterHelper.IsCandidateFileName(@"C:\Desktop\细胞呼吸.enbx", defaultConfig), "FileFilter 接受 .enbx 希沃白板5文件");
            TestAssert.True(FileFilterHelper.IsCandidateFileName(@"C:\Desktop\物理力学.dps", defaultConfig), "FileFilter 接受 .dps WPS演示文件");
            TestAssert.True(FileFilterHelper.IsCandidateFileName(@"C:\Desktop\古诗赏析.wps", defaultConfig), "FileFilter 接受 .wps WPS文字文件");
            TestAssert.True(FileFilterHelper.IsCandidateFileName(@"C:\Desktop\白板.iwb", defaultConfig), "FileFilter 接受 .iwb 通用白板文件");
            TestAssert.True(FileFilterHelper.IsCandidateFileName(@"C:\Desktop\几何.notebook", defaultConfig), "FileFilter 接受 .notebook 白板文件");
            TestAssert.True(FileFilterHelper.IsCandidateFileName(@"C:\Desktop\英语.flipchart", defaultConfig), "FileFilter 接受 .flipchart 白板文件");
            TestAssert.True(FileFilterHelper.IsCandidateFileName(@"C:\Desktop\历史.flp", defaultConfig), "FileFilter 接受 .flp 白板文件");
            TestAssert.True(FileFilterHelper.IsCandidateFileName(@"C:\Desktop\数学.docx", defaultConfig), "FileFilter 接受 数学.docx");
            TestAssert.False(FileFilterHelper.IsCandidateFileName(@"C:\Desktop\~$数学.enbx", defaultConfig), "FileFilter 仍忽略 ~$ 前缀 .enbx 临时文件");

            var classifier = new ClassifierEngine(ConfigManager.LoadOrCreateDefaults(null).Rules, null);
            var now = new DateTime(2026, 11, 29, 10, 0, 0);
            TestAssert.Equal("数学", classifier.Classify("数学.docx", now, now), "阶段8新分类器联动：数学.docx -> 数学");
            TestAssert.Equal("生物", classifier.Classify("细胞呼吸.enbx", now, now), "阶段8新分类器联动：细胞呼吸.enbx -> 生物");

            string tempDir = CreateTempSubDir("agent_test09_patch");
            try
            {
                string libRoot = Path.Combine(tempDir, "lib");
                string cfgDir = Path.Combine(libRoot, "_Config");
                string srcDir = Path.Combine(tempDir, "src");
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(srcDir);

                // 模拟老版本 config.json 只有 .ppt/.pptx/.pdf，加载后应自动补齐 17 项并能成功归档 数学.docx 与 .enbx
                string oldConfigPath = Path.Combine(cfgDir, "config.json");
                using (var fs = new FileStream(oldConfigPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(fs, new UTF8Encoding(false)))
                {
                    writer.Write("{\n  \"LibraryRoot\": \"" + libRoot.Replace("\\", "\\\\") + "\",\n  \"AllowedExtensions\": [\".ppt\", \".pptx\", \".pdf\"]\n}");
                    writer.Flush();
                }

                var loaded = ConfigManager.LoadOrCreateDefaults(cfgDir);
                TestAssert.Equal(17, loaded.Config.AllowedExtensions.Count, "Agent 加载旧 config.json 后扩展名补齐至 17 项");

                string mathDocx = Path.Combine(srcDir, "数学.docx");
                string enbxSlide = Path.Combine(srcDir, "细胞呼吸.enbx");
                WriteDummyFile(mathDocx, 512, 0x31);
                WriteDummyFile(enbxSlide, 512, 0x32);
                File.SetCreationTime(mathDocx, now);
                File.SetLastWriteTime(mathDocx, now);
                File.SetCreationTime(enbxSlide, now);
                File.SetLastWriteTime(enbxSlide, now);

                using (var queue = new SerialMoveQueue(
                    path => FileSafetyHelper.WaitStable(path, 2, 10),
                    FileSafetyHelper.IsFileLocked,
                    () => now,
                    null))
                {
                    queue.Configure(loaded.Config, loaded.Rules, loaded.Schedule);
                    queue.Start();

                    TestAssert.True(queue.MoveToLibrary(mathDocx), "补齐后 SerialMoveQueue 接收 数学.docx 入队");
                    TestAssert.True(queue.MoveToLibrary(enbxSlide), "补齐后 SerialMoveQueue 接收 细胞呼吸.enbx 入队");
                    TestAssert.True(queue.WaitForIdle(5000), "SerialMoveQueue 完成新扩展名文件归档");
                }

                TestAssert.True(File.Exists(Path.Combine(libRoot, "数学", "2026-11", "1129_数学.docx")), "数学.docx 正确归档至 数学\\2026-11");
                TestAssert.True(File.Exists(Path.Combine(libRoot, "生物", "2026-11", "1129_细胞呼吸.enbx")), "细胞呼吸.enbx 正确归档至 生物\\2026-11");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test10_Stage9aTimestampPreservationAndBaseline()
        {
            string tempDir = CreateTempSubDir("agent_test10_stage9a");
            try
            {
                // 1. FileCopyHelper 复制路径保全源文件 LastWriteTimeUtc（及本地支持时的 CreationTimeUtc）
                string usbDir = Path.Combine(tempDir, "usb_src");
                string copyDestDir = Path.Combine(tempDir, "lib_copy");
                Directory.CreateDirectory(usbDir);
                Directory.CreateDirectory(copyDestDir);

                string usbFile = Path.Combine(usbDir, "概率统计历史讲义.pptx");
                string copyDest = Path.Combine(copyDestDir, "0918_概率统计历史讲义.pptx");
                WritePatternFile(usbFile, 160 * 1024);

                var expectedLwtUtc = new DateTime(2025, 9, 18, 7, 45, 0, DateTimeKind.Utc);
                var expectedCtUtc = new DateTime(2025, 9, 12, 3, 20, 0, DateTimeKind.Utc);
                File.SetCreationTimeUtc(usbFile, expectedCtUtc);
                File.SetLastWriteTimeUtc(usbFile, expectedLwtUtc);

                DateTime beforeLwtUtc = File.GetLastWriteTimeUtc(usbFile);
                DateTime beforeCtUtc = File.GetCreationTimeUtc(usbFile);
                bool creationTimeWritableOnFs = beforeCtUtc == expectedCtUtc;

                bool copied = FileCopyHelper.CopyToDestination(usbFile, copyDest);
                TestAssert.True(copied, "FileCopyHelper.CopyToDestination 复制成功");
                TestAssert.True(File.Exists(usbFile), "FileCopyHelper 复制后源文件保留");
                TestAssert.True(File.Exists(copyDest), "FileCopyHelper 复制后目标文件存在");
                TestAssert.True(FilesEqualStreaming(usbFile, copyDest), "FileCopyHelper 复制后内容一致");
                TestAssert.Equal(beforeLwtUtc, File.GetLastWriteTimeUtc(copyDest), "FileCopyHelper 复制后目标 LastWriteTimeUtc 与源一致");
                if (creationTimeWritableOnFs)
                {
                    TestAssert.Equal(beforeCtUtc, File.GetCreationTimeUtc(copyDest), "FileCopyHelper 本地文件系统可写回 CreationTimeUtc 时目标与源一致");
                }
                else
                {
                    TestAssert.True(File.GetCreationTimeUtc(copyDest) > DateTime.MinValue, "当前文件系统不支持单独写回 CreationTimeUtc，FileCopyHelper 复制后仍可读取 CreationTimeUtc");
                }

                // 2. SerialMoveQueue 经统一后的 LastWriteTime 基准决定归档月份与 MMdd_ 前缀，并保全移动后文件时间戳
                string dropDir = Path.Combine(tempDir, "drop_src");
                string libRoot = Path.Combine(tempDir, "lib_root");
                Directory.CreateDirectory(dropDir);
                Directory.CreateDirectory(libRoot);

                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(Path.Combine(libRoot, "_Config"));
                loaded.Config.LibraryRoot = libRoot;

                string oldSlide = Path.Combine(dropDir, "导数专题.pptx");
                WritePatternFile(oldSlide, 90 * 1024);

                var historicalLastWrite = new DateTime(2025, 10, 15, 9, 30, 0);
                var newerCreation = new DateTime(2026, 11, 29, 10, 0, 0);
                var queueNow = new DateTime(2026, 11, 29, 18, 0, 0);
                File.SetCreationTime(oldSlide, newerCreation);
                File.SetLastWriteTime(oldSlide, historicalLastWrite);
                DateTime expectedSlideLwtUtc = File.GetLastWriteTimeUtc(oldSlide);

                using (var queue = new SerialMoveQueue(
                    path => FileSafetyHelper.WaitStable(path, 2, 10),
                    FileSafetyHelper.IsFileLocked,
                    () => queueNow,
                    null))
                {
                    queue.Configure(loaded.Config, loaded.Rules, loaded.Schedule);
                    queue.Start();
                    TestAssert.True(queue.MoveToLibrary(oldSlide), "SerialMoveQueue 接收历史课件入队成功");

                    string usbHistorySlide = Path.Combine(usbDir, "化学平衡历史讲义.pptx");
                    WritePatternFile(usbHistorySlide, 92 * 1024);
                    var usbHistoricalLastWrite = new DateTime(2025, 8, 20, 11, 15, 0);
                    File.SetCreationTime(usbHistorySlide, newerCreation);
                    File.SetLastWriteTime(usbHistorySlide, usbHistoricalLastWrite);
                    DateTime expectedUsbLwtUtc = File.GetLastWriteTimeUtc(usbHistorySlide);

                    TestAssert.True(queue.CopyToLibrary(usbHistorySlide, UsbRecentCapturer.UsbMaxFileSizeMB), "SerialMoveQueue CopyToLibrary 接收历史课件入队成功");
                    TestAssert.True(queue.WaitForIdle(5000), "SerialMoveQueue 处理历史课件完成");

                    string expectedCopiedPath = Path.Combine(libRoot, "化学", "2025-08", "0820_化学平衡历史讲义.pptx");
                    TestAssert.True(File.Exists(usbHistorySlide), "SerialMoveQueue CopyToLibrary 保留源文件");
                    TestAssert.True(File.Exists(expectedCopiedPath), "SerialMoveQueue CopyToLibrary 按 LastWriteTime 归档至 2025-08\\0820_化学平衡历史讲义.pptx");
                    TestAssert.Equal(expectedUsbLwtUtc, File.GetLastWriteTimeUtc(expectedCopiedPath), "SerialMoveQueue CopyToLibrary 经 .part 落盘后保留原 LastWriteTimeUtc");
                }

                string expectedArchivedPath = Path.Combine(libRoot, "数学", "2025-10", "1015_导数专题.pptx");
                TestAssert.False(File.Exists(oldSlide), "SerialMoveQueue 移动后源文件已移除");
                TestAssert.True(File.Exists(expectedArchivedPath), "SerialMoveQueue 按 LastWriteTime 归档至 2025-10\\1015_导数专题.pptx");
                TestAssert.Equal(expectedSlideLwtUtc, File.GetLastWriteTimeUtc(expectedArchivedPath), "SerialMoveQueue 移动后目标文件保留原 LastWriteTimeUtc");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test11_Stage9bDriveSweeperAndStartupMountLog()
        {
            string tempDir = CreateTempSubDir("agent_test11_stage9b");
            try
            {
                string logPath = Path.Combine(tempDir, "_Config", "agent.log");
                AgentLog.Configure(logPath);

                // 1. 盘符筛选：仅保留已就绪非系统固定盘，排除系统盘、可移动盘与未就绪盘
                TestAssert.Equal(@"C:\", DriveSweeper.ResolveSystemDriveRoot(@"C:\Windows\System32"), "ResolveSystemDriveRoot 正确提取系统盘根 C:\\");
                var driveCandidates = new[]
                {
                    new DriveSweeper.DriveProbeInfo { RootPath = @"C:\", DriveType = DriveType.Fixed, IsReady = true },
                    new DriveSweeper.DriveProbeInfo { RootPath = @"D:\", DriveType = DriveType.Fixed, IsReady = true },
                    new DriveSweeper.DriveProbeInfo { RootPath = @"E:\", DriveType = DriveType.Fixed, IsReady = true },
                    new DriveSweeper.DriveProbeInfo { RootPath = @"F:\", DriveType = DriveType.Removable, IsReady = true },
                    new DriveSweeper.DriveProbeInfo { RootPath = @"G:\", DriveType = DriveType.Fixed, IsReady = false }
                };
                List<UserFolderSweeper.ScanRootEntry> resolvedDrives = DriveSweeper.ResolveNonSystemFixedDriveRoots(
                    () => driveCandidates,
                    @"C:\",
                    _ => true,
                    new[] { @"D:\班级课件库", @"D:\SlideKeeper" });
                TestAssert.Equal(2, resolvedDrives.Count, "非系统固定盘筛选精确命中 D:\\ 与 E:\\ 共 2 个盘根");
                TestAssert.Equal(@"D:\", resolvedDrives[0].Path, "非系统固定盘包含 D:\\");
                TestAssert.Equal(@"E:\", resolvedDrives[1].Path, "非系统固定盘包含 E:\\");

                // 2. 安全递归（规格验收项）：注入对某子目录抛 UnauthorizedAccessException / PathTooLongException / IOException 的假枚举器
                string safeLibRoot = Path.Combine(tempDir, "Test11Part2Lib");
                Directory.CreateDirectory(Path.Combine(safeLibRoot, "_Config"));
                var cfg = new AppConfig
                {
                    LibraryRoot = safeLibRoot,
                    MaxFileSizeMB = 50,
                    EnableDriveSweep = true,
                    DriveSweepConfirmed = true
                };

                var virtualDirs = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    { @"D:\", new[] { @"D:\GoodMath", @"D:\ProtectedDir", @"D:\LongPathDir", @"D:\IoFailDir", @"D:\GoodChem" } },
                    { @"D:\GoodMath", new string[0] },
                    { @"D:\GoodChem", new string[0] }
                };
                var virtualFiles = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    { @"D:\", new[] { @"D:\根语文课件.pptx" } },
                    { @"D:\GoodMath", new[] { @"D:\GoodMath\三角函数.pptx" } },
                    { @"D:\ProtectedDir", new[] { @"D:\ProtectedDir\数学不应到达.pptx" } },
                    { @"D:\GoodChem", new[] { @"D:\GoodChem\氧化还原.pptx" } }
                };

                var safeEnqueued = new List<string>();
                using (var safeSweeper = new DriveSweeper(
                    cfg,
                    p =>
                    {
                        safeEnqueued.Add(p);
                        return true;
                    },
                    new[] { @"D:\" },
                    @"D:\SlideKeeperApp",
                    null,
                    @"C:\",
                    dir =>
                    {
                        if (string.Equals(dir, @"D:\ProtectedDir", StringComparison.OrdinalIgnoreCase))
                        {
                            throw new UnauthorizedAccessException("mock denied");
                        }

                        string[] files;
                        return virtualFiles.TryGetValue(dir, out files) ? files : new string[0];
                    },
                    dir =>
                    {
                        if (string.Equals(dir, @"D:\LongPathDir", StringComparison.OrdinalIgnoreCase))
                        {
                            throw new PathTooLongException("mock long path");
                        }

                        if (string.Equals(dir, @"D:\IoFailDir", StringComparison.OrdinalIgnoreCase))
                        {
                            throw new IOException("mock io error");
                        }

                        string[] subDirs;
                        return virtualDirs.TryGetValue(dir, out subDirs) ? subDirs : new string[0];
                    },
                    _ => FileAttributes.Directory,
                    _ => 2048L,
                    _ => true,
                    DriveSweeper.MaxDepth,
                    DriveSweeper.MaxVisitedEntries,
                    DriveSweeper.MaxEnqueuedCandidates))
                {
                    UserFolderSweeper.SweepSummary safeSummary = safeSweeper.SweepWithSummary();
                    TestAssert.Equal(0, safeSummary.TotalEnqueuedFiles, "全盘扫描永远仅预览，TotalEnqueuedFiles 保持 0");
                    TestAssert.Equal(0, safeEnqueued.Count, "全盘扫描绝不调用 EnqueueMove");
                    TestAssert.Equal(3, safeSummary.TotalPreviewCandidates, "单目录抛 UnauthorizedAccessException/PathTooLong/IOException 时其余 3 个目录课件照常进入预览");
                    DriveSweepPreviewDocument safePv = DriveSweepPreviewManager.TryLoadPreview(safeLibRoot);
                    TestAssert.True(safePv != null && safePv.Items.Count == 3, "安全递归预览清单包含 3 份课件");
                    var safePvPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < safePv.Items.Count; i++)
                    {
                        safePvPaths.Add(safePv.Items[i].SourcePath);
                    }
                    TestAssert.True(safePvPaths.Contains(@"D:\根语文课件.pptx"), "根目录课件进入预览");
                    TestAssert.True(safePvPaths.Contains(@"D:\GoodMath\三角函数.pptx"), "正常子目录 GoodMath 进入预览");
                    TestAssert.True(safePvPaths.Contains(@"D:\GoodChem\氧化还原.pptx"), "异常目录之后的 GoodChem 仍照常进入预览");
                    TestAssert.False(safePvPaths.Contains(@"D:\ProtectedDir\数学不应到达.pptx"), "异常目录被跳过不中断整盘扫描");
                }

                string safeLogText = string.Join("\n", ReadLinesShared(logPath));
                TestAssert.True(
                    safeLogText.Contains("[WARN]") && safeLogText.Contains("ProtectedDir") && safeLogText.Contains("LongPathDir") && safeLogText.Contains("IoFailDir"),
                    "单目录异常跳过后向 agent.log 写入警告日志");

                // 3. 黑名单、Hidden/System/ReparsePoint 属性、LibraryRoot/BaseDirectory 子树与深度5截断（假目录树）
                string treeRoot = Path.Combine(tempDir, "MockTreeD");
                string treeLib = Path.Combine(treeRoot, "班级课件库");
                string treeApp = Path.Combine(treeRoot, "SlideKeeperApp");
                string treeSibling = Path.Combine(treeRoot, "班级课件库备份");
                Directory.CreateDirectory(Path.Combine(treeLib, "_Config"));
                var treeCfg = new AppConfig
                {
                    LibraryRoot = treeLib,
                    MaxFileSizeMB = 50,
                    EnableDriveSweep = true,
                    DriveSweepConfirmed = true
                };

                string pRecycle = Path.Combine(treeRoot, "$RECYCLE.BIN");
                string pSysVol = Path.Combine(treeRoot, "System Volume Information");
                string pWin = Path.Combine(treeRoot, "Windows");
                string pProg = Path.Combine(treeRoot, "Program Files");
                string pProg86 = Path.Combine(treeRoot, "Program Files (x86)");
                string pProgData = Path.Combine(treeRoot, "ProgramData");
                string pRecov = Path.Combine(treeRoot, "Recovery");
                string pDotHidden = Path.Combine(treeRoot, ".hidden");
                string pHiddenAttr = Path.Combine(treeRoot, "HiddenAttrDir");
                string pSysAttr = Path.Combine(treeRoot, "SystemAttrDir");
                string pReparse = Path.Combine(treeRoot, "ReparseDir");
                string pL1 = Path.Combine(treeRoot, "L1");
                string pL2 = Path.Combine(pL1, "L2");
                string pL3 = Path.Combine(pL2, "L3");
                string pL4 = Path.Combine(pL3, "L4");
                string pL5 = Path.Combine(pL4, "L5");
                string pL6 = Path.Combine(pL5, "L6");

                var treeDirs = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    {
                        treeRoot,
                        new[]
                        {
                            pRecycle, pSysVol, pWin, pProg, pProg86, pProgData, pRecov,
                            pDotHidden, pHiddenAttr, pSysAttr, pReparse,
                            treeLib, treeApp, treeSibling, pL1
                        }
                    },
                    { pProg, new[] { Path.Combine(pProg, "Sub") } },
                    { pDotHidden, new[] { Path.Combine(pDotHidden, "Sub") } },
                    { treeLib, new[] { Path.Combine(treeLib, "数学") } },
                    { pL1, new[] { pL2 } },
                    { pL2, new[] { pL3 } },
                    { pL3, new[] { pL4 } },
                    { pL4, new[] { pL5 } },
                    { pL5, new[] { pL6 } },
                    { pL6, new string[0] }
                };
                string fRootPhys = Path.Combine(treeRoot, "0层物理.pptx");
                string fProg = Path.Combine(pProg, "数学软件自带.pptx");
                string fDotHidden = Path.Combine(pDotHidden, "英语隐藏点目录.pptx");
                string fHiddenAttr = Path.Combine(pHiddenAttr, "物理隐藏属性.pptx");
                string fSysAttr = Path.Combine(pSysAttr, "化学系统属性.pptx");
                string fReparse = Path.Combine(pReparse, "生物重解析点.pptx");
                string fLib = Path.Combine(treeLib, "历史库内课件.pptx");
                string fApp = Path.Combine(treeApp, "地理程序目录课件.pptx");
                string fSibling = Path.Combine(treeSibling, "兄弟目录数学保留.pptx");
                string fDepth5 = Path.Combine(pL5, "5层边界化学课件.pptx");
                string fDepth6 = Path.Combine(pL6, "6层超深物理课件.pptx");

                var treeFiles = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    { treeRoot, new[] { fRootPhys } },
                    { pProg, new[] { fProg } },
                    { pDotHidden, new[] { fDotHidden } },
                    { pHiddenAttr, new[] { fHiddenAttr } },
                    { pSysAttr, new[] { fSysAttr } },
                    { pReparse, new[] { fReparse } },
                    { treeLib, new[] { fLib } },
                    { treeApp, new[] { fApp } },
                    { treeSibling, new[] { fSibling } },
                    { pL5, new[] { fDepth5 } },
                    { pL6, new[] { fDepth6 } }
                };

                var blacklistEnqueued = new List<string>();
                using (var treeSweeper = new DriveSweeper(
                    treeCfg,
                    p =>
                    {
                        blacklistEnqueued.Add(p);
                        return true;
                    },
                    new[] { treeRoot },
                    treeApp,
                    null,
                    @"C:\",
                    dir =>
                    {
                        string[] files;
                        return treeFiles.TryGetValue(dir, out files) ? files : new string[0];
                    },
                    dir =>
                    {
                        string[] subDirs;
                        return treeDirs.TryGetValue(dir, out subDirs) ? subDirs : new string[0];
                    },
                    dir =>
                    {
                        if (string.Equals(dir, pHiddenAttr, StringComparison.OrdinalIgnoreCase))
                        {
                            return FileAttributes.Directory | FileAttributes.Hidden;
                        }

                        if (string.Equals(dir, pSysAttr, StringComparison.OrdinalIgnoreCase))
                        {
                            return FileAttributes.Directory | FileAttributes.System;
                        }

                        if (string.Equals(dir, pReparse, StringComparison.OrdinalIgnoreCase))
                        {
                            return FileAttributes.Directory | FileAttributes.ReparsePoint;
                        }

                        return FileAttributes.Directory;
                    },
                    _ => 4096L,
                    _ => true,
                    DriveSweeper.MaxDepth,
                    DriveSweeper.MaxVisitedEntries,
                    DriveSweeper.MaxEnqueuedCandidates))
                {
                    UserFolderSweeper.SweepSummary treeSummary = treeSweeper.SweepWithSummary();
                    TestAssert.Equal(0, treeSummary.TotalEnqueuedFiles, "黑名单树全盘扫描入队数保持 0");
                    TestAssert.Equal(0, blacklistEnqueued.Count, "黑名单树全盘扫描绝不调用 EnqueueMove");
                    TestAssert.Equal(3, treeSummary.TotalPreviewCandidates, "黑名单/属性/子树排除与深度5截断精确命中 3 个合法课件进入预览");
                    DriveSweepPreviewDocument treePv = DriveSweepPreviewManager.TryLoadPreview(treeLib);
                    var treePvPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (treePv != null && treePv.Items != null)
                    {
                        for (int i = 0; i < treePv.Items.Count; i++)
                        {
                            treePvPaths.Add(Path.GetFullPath(treePv.Items[i].SourcePath));
                        }
                    }
                    TestAssert.True(treePvPaths.Contains(Path.GetFullPath(fRootPhys)), "深度0层课件命中预览");
                    TestAssert.True(treePvPaths.Contains(Path.GetFullPath(fSibling)), "同前缀兄弟目录不被 LibraryRoot 误排");
                    TestAssert.True(treePvPaths.Contains(Path.GetFullPath(fDepth5)), "最大深度第5层课件正常进入预览");
                    TestAssert.False(treePvPaths.Contains(Path.GetFullPath(fDepth6)), "第6层超深目录正确截断跳过");
                    TestAssert.False(treePvPaths.Contains(Path.GetFullPath(fProg)), "Program Files 黑名单目录正确跳过");
                    TestAssert.False(treePvPaths.Contains(Path.GetFullPath(fDotHidden)), "以 . 开头的目录正确跳过");
                    TestAssert.False(treePvPaths.Contains(Path.GetFullPath(fHiddenAttr)), "Hidden 属性目录正确跳过");
                    TestAssert.False(treePvPaths.Contains(Path.GetFullPath(fSysAttr)), "System 属性目录正确跳过");
                    TestAssert.False(treePvPaths.Contains(Path.GetFullPath(fReparse)), "ReparsePoint 目录正确跳过");
                    TestAssert.False(treePvPaths.Contains(Path.GetFullPath(fLib)), "LibraryRoot 子树正确整棵跳过");
                    TestAssert.False(treePvPaths.Contains(Path.GetFullPath(fApp)), "BaseDirectory 子树正确整棵跳过");
                }

                // 4. EnableDriveSweep=false 开关关闭时不扫描；独立防重入与 BelowNormal 后台线程
                var disabledCfg = new AppConfig { EnableDriveSweep = false, LibraryRoot = @"D:\班级课件库" };
                using (var disabledSweeper = new DriveSweeper(
                    disabledCfg,
                    _ => true,
                    new[] { @"D:\" },
                    @"D:\SlideKeeperApp",
                    null,
                    @"C:\",
                    _ => new[] { @"D:\任何课件.pptx" },
                    _ => new string[0],
                    _ => FileAttributes.Directory,
                    _ => 1024L,
                    _ => true,
                    DriveSweeper.MaxDepth,
                    DriveSweeper.MaxVisitedEntries,
                    DriveSweeper.MaxEnqueuedCandidates))
                {
                    TestAssert.False(disabledSweeper.StartBackgroundSweep(), "EnableDriveSweep=false 时 StartBackgroundSweep 返回 false");
                    TestAssert.Equal(0, disabledSweeper.SweepNow(), "EnableDriveSweep=false 时 SweepNow 返回 0");
                }

                string reentrantUserDir = Path.Combine(tempDir, "ReentrantUser");
                string reentrantDriveDir = Path.Combine(tempDir, "ReentrantDrive");
                Directory.CreateDirectory(reentrantUserDir);
                Directory.CreateDirectory(reentrantDriveDir);
                string reentrantUserSlide = Path.Combine(reentrantUserDir, "用户目录课件.pptx");
                WriteDummyFile(reentrantUserSlide, 256, 0x01);
                File.SetLastWriteTime(reentrantUserSlide, DateTime.Now.AddHours(-25));
                WriteDummyFile(Path.Combine(reentrantDriveDir, "全盘扫描物理课件.pptx"), 256, 0x02);

                using (var userEntered = new ManualResetEventSlim(false))
                using (var userRelease = new ManualResetEventSlim(false))
                using (var driveEntered = new ManualResetEventSlim(false))
                using (var driveRelease = new ManualResetEventSlim(false))
                using (var driveDone = new ManualResetEventSlim(false))
                {
                    ThreadPriority? drivePriority = null;
                    using (var uSweeper = new UserFolderSweeper(
                        cfg,
                        p =>
                        {
                            userEntered.Set();
                            userRelease.Wait(5000);
                            return true;
                        },
                        new[] { new UserFolderSweeper.ScanRootEntry { Label = "桌面", Path = reentrantUserDir } },
                        Path.Combine(tempDir, "AppOnly"),
                        null,
                        UserFolderSweeper.MaxDepth,
                        UserFolderSweeper.MaxVisitedEntries,
                        UserFolderSweeper.MaxEnqueuedCandidates))
                    using (var dSweeper = new DriveSweeper(
                        cfg,
                        _ => true,
                        new[] { reentrantDriveDir },
                        Path.Combine(tempDir, "AppOnly"),
                        null,
                        @"C:\",
                        dir =>
                        {
                            drivePriority = Thread.CurrentThread.Priority;
                            driveEntered.Set();
                            driveRelease.Wait(5000);
                            return Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly);
                        },
                        null,
                        null,
                        null,
                        null,
                        DriveSweeper.MaxDepth,
                        DriveSweeper.MaxVisitedEntries,
                        DriveSweeper.MaxEnqueuedCandidates))
                    {
                        dSweeper.PreviewGenerated += _ => driveDone.Set();
                        TestAssert.True(uSweeper.StartBackgroundSweep(), "UserFolderSweeper 启动后台扫描");
                        TestAssert.True(userEntered.Wait(5000), "UserFolderSweeper 正在运行");
                        TestAssert.True(dSweeper.StartBackgroundSweep(), "UserFolderSweeper 运行期间 DriveSweeper 仍可独立启动（防重入互不干扰）");
                        TestAssert.True(driveEntered.Wait(5000), "DriveSweeper 已进入后台扫描");
                        TestAssert.False(dSweeper.StartBackgroundSweep(), "DriveSweeper 运行期间自身防重入返回 false");
                        driveRelease.Set();
                        TestAssert.True(driveDone.Wait(5000), "DriveSweeper 独立完成扫描");
                        TestAssert.Equal(ThreadPriority.BelowNormal, drivePriority.GetValueOrDefault(ThreadPriority.Normal), "DriveSweeper 在 BelowNormal 后台线程执行");
                        userRelease.Set();
                    }
                }

                // 5. QqFolderWatcher 子目录监听校验（QQ FileRecv / NTQQ Recv / 微信 3.x & 4.0）与 AgentServiceHost 启动日志汇总
                string hostLib = Path.Combine(tempDir, "HostLib");
                string hostDesktop = Path.Combine(tempDir, "HostDesktop");
                string hostDocs = Path.Combine(tempDir, "HostDocs");
                string hostQqLegacyRecv = Path.Combine(hostDocs, "Tencent Files", "10001", "FileRecv");
                string hostQqNtRecv = Path.Combine(hostDocs, "Tencent Files", "20002", "nt_qq", "nt_data", "File", "Recv");
                string hostWeChat3File = Path.Combine(hostDocs, "WeChat Files", "wx_u1", "FileStorage", "File");
                string hostWeChat4File = Path.Combine(hostDocs, "xwechat_files", "wx_u4", "msg", "file");
                string hostDriveD = Path.Combine(tempDir, "HostDriveD");
                string hostRecent = Path.Combine(tempDir, "HostRecent");
                Directory.CreateDirectory(hostLib);
                Directory.CreateDirectory(hostDesktop);
                Directory.CreateDirectory(hostQqLegacyRecv);
                Directory.CreateDirectory(hostQqNtRecv);
                Directory.CreateDirectory(hostWeChat3File);
                Directory.CreateDirectory(hostWeChat4File);
                Directory.CreateDirectory(hostDriveD);
                Directory.CreateDirectory(hostRecent);

                var watchForceCfg = new AppConfig
                {
                    WatchPaths = new List<WatchPathEntry>
                    {
                        new WatchPathEntry { Path = "auto", IncludeSubdirectories = false }
                    }
                };
                List<QqFolderWatcher.WatchTarget> autoTargets = QqFolderWatcher.ResolveWatchTargets(
                    watchForceCfg,
                    hostDocs,
                    Path.Combine(tempDir, "missing_wx.ini"),
                    Path.Combine(tempDir, "missing_qq.ini"),
                    new string[0]);
                TestAssert.Equal(4, autoTargets.Count, "QqFolderWatcher 展开 auto 命中 QQ 2项 + 微信 2项共 4 个目录");
                for (int i = 0; i < autoTargets.Count; i++)
                {
                    TestAssert.True(autoTargets[i].IncludeSubdirectories, "QQ/微信接收目录强制开启 IncludeSubdirectories=true: " + autoTargets[i].Path);
                }

                ConfigLoadResult host11Cfg = ConfigManager.LoadOrCreateDefaults(Path.Combine(hostLib, "_Config"));
                host11Cfg.Config.LibraryRoot = hostLib;
                host11Cfg.Config.DriveSweepConfirmed = true;
                ConfigManager.SaveAppConfig(Path.Combine(hostLib, "_Config"), host11Cfg.Config);

                string desktopSlide = Path.Combine(hostDesktop, "英语派生词桌面.pptx");
                string driveSlide = Path.Combine(hostDriveD, "物理动量守恒.pptx");
                WriteDummyFile(desktopSlide, 256, 0x11);
                File.SetLastWriteTime(desktopSlide, DateTime.Now.AddHours(-25));
                WriteDummyFile(driveSlide, 256, 0x12);

                var hostUserCaptured = new List<string>();
                var hostDriveCaptured = new List<string>();
                int hostDrivePreviewCount = 0;
                using (var hostUserDone = new ManualResetEventSlim(false))
                using (var hostDriveDone = new ManualResetEventSlim(false))
                using (var host = new AgentServiceHost(
                    hostLib,
                    null,
                    null,
                    null,
                    new AgentServiceHost.HostTestOverrides
                    {
                        UserFolderProviderOverride = folder =>
                        {
                            if (folder == Environment.SpecialFolder.Desktop) return hostDesktop;
                            if (folder == Environment.SpecialFolder.MyDocuments) return hostDocs;
                            return string.Empty;
                        },
                        UserFolderEnqueueOverride = p =>
                        {
                            lock (hostUserCaptured) { hostUserCaptured.Add(p); }
                            if (string.Equals(Path.GetFullPath(p), Path.GetFullPath(desktopSlide), StringComparison.OrdinalIgnoreCase))
                            {
                                hostUserDone.Set();
                            }
                            return true;
                        },
                        DriveSweepRootsOverride = new[] { hostDriveD },
                        DriveSweepEnqueueOverride = p =>
                        {
                            lock (hostDriveCaptured) { hostDriveCaptured.Add(p); }
                            return true;
                        },
                        DocumentsPathOverride = hostDocs,
                        UseExplicitDiscoveryOverrides = true,
                        WeChatIniPathOverride = Path.Combine(tempDir, "missing_wx.ini"),
                        QqUserDataIniPathOverride = Path.Combine(tempDir, "missing_qq.ini"),
                        FixedDriveRootsOverride = new string[0],
                        RecentDirOverride = hostRecent,
                        RemovableDriveScannerOverride = () => new[] { 'E' }
                    }))
                {
                    host.DriveSweepPreviewGenerated += cnt =>
                    {
                        hostDrivePreviewCount = cnt;
                        hostDriveDone.Set();
                    };
                    host.Start();
                    TestAssert.True(host.IsInitialized, "AgentServiceHost 综合启动成功");
                    TestAssert.True(hostUserDone.Wait(5000), "AgentServiceHost 启动后异步触发 UserFolderSweeper");
                    TestAssert.True(hostDriveDone.Wait(5000), "AgentServiceHost 启动后异步触发 DriveSweeper 预览");
                    TestAssert.Equal(0, hostDriveCaptured.Count, "即使旧配置曾有 DriveSweepConfirmed=true，启动全盘扫描仍不直接入队");
                    TestAssert.Equal(1, hostDrivePreviewCount, "DriveSweeper 预览捕获 1 份模拟盘课件");
                    DriveSweepPreviewDocument hostPv1 = DriveSweepPreviewManager.TryLoadPreview(hostLib);
                    TestAssert.True(
                        hostPv1 != null && hostPv1.Items.Exists(x => string.Equals(Path.GetFullPath(x.SourcePath), Path.GetFullPath(driveSlide), StringComparison.OrdinalIgnoreCase)),
                        "DriveSweeper 预览包含全盘扫描模拟盘课件");

                    string hostLogPath = Path.Combine(hostLib, "_Config", "agent.log");
                    List<string> logLines = new List<string>(ReadLinesShared(hostLogPath));
                    string joinedLog = string.Join("\n", logLines);
                    TestAssert.True(joinedLog.Contains("=== 本次启动挂载的监控/扫描路径 ==="), "agent.log 打印启动挂载路径标题行");
                    TestAssert.True(joinedLog.Contains("[桌面/下载/文档] 桌面: " + Path.GetFullPath(hostDesktop)), "agent.log 分组打印桌面挂载路径");
                    TestAssert.True(joinedLog.Contains("[QQ] " + Path.GetFullPath(hostQqLegacyRecv)), "agent.log 分组打印老版 QQ FileRecv");
                    TestAssert.True(joinedLog.Contains("[QQ] " + Path.GetFullPath(hostQqNtRecv)), "agent.log 分组打印 QQNT Recv");
                    TestAssert.True(joinedLog.Contains("[微信] " + Path.GetFullPath(hostWeChat3File)), "agent.log 分组打印微信 3.x 路径");
                    TestAssert.True(joinedLog.Contains("[微信] " + Path.GetFullPath(hostWeChat4File)), "agent.log 分组打印微信 4.0 路径");
                    TestAssert.True(joinedLog.Contains("[全盘扫描-盘根] " + Path.GetFullPath(hostDriveD)), "agent.log 分组打印全盘扫描盘根");
                    TestAssert.True(joinedLog.Contains("[全盘扫描-排除子树]"), "agent.log 打印全盘扫描排除子树");
                    TestAssert.True(joinedLog.Contains("[USB监听-可移动盘] E:\\"), "agent.log 分组打印 USB 可移动盘");
                    TestAssert.True(joinedLog.Contains("[USB监听-Recent] " + hostRecent), "agent.log 打印 USB Recent 监听目录");
                    TestAssert.True(joinedLog.Contains("=== 本次启动挂载路径总数:"), "agent.log 末尾打印挂载路径总数");
                    TestAssert.False(joinedLog.Contains("[桌面/下载/文档] 下载:"), "不存在的下载目录不被打印为已挂载");

                    // 再次触发 SweepDrivesNow 应可在上轮结束后正常生成新一轮预览
                    string secondDriveSlide = Path.Combine(hostDriveD, "历史抗日战争.pptx");
                    WriteDummyFile(secondDriveSlide, 256, 0x13);
                    hostDriveDone.Reset();
                    bool secondTriggered = false;
                    for (int attempt = 0; attempt < 50; attempt++)
                    {
                        if (host.SweepDrivesNow())
                        {
                            secondTriggered = true;
                            break;
                        }
                        Thread.Sleep(20);
                    }
                    TestAssert.True(secondTriggered, "SweepDrivesNow 在上轮完成后可再次手动触发");
                    TestAssert.True(hostDriveDone.Wait(5000), "手动 SweepDrivesNow 异步完成新一轮预览生成");
                    DriveSweepPreviewDocument hostPv2 = DriveSweepPreviewManager.TryLoadPreview(hostLib);
                    TestAssert.True(
                        hostPv2 != null && hostPv2.Items.Exists(x => string.Equals(Path.GetFullPath(x.SourcePath), Path.GetFullPath(secondDriveSlide), StringComparison.OrdinalIgnoreCase)),
                        "手动 SweepDrivesNow 成功将新增课件纳入待确认预览");
                    TestAssert.Equal(0, hostDriveCaptured.Count, "手动 SweepDrivesNow 依然保持零直接入队");
                }

                // 6. DriveSweeper 预览 -> ExecuteConfirmedPreview 端到端确认搬运（真实磁盘临时树 + 模拟异常子目录 + 保留 LastWriteTimeUtc）
                string e2eDriveLib = Path.Combine(tempDir, "E2EDriveLib");
                string e2eDriveRoot = Path.Combine(tempDir, "E2EDriveD");
                string e2eGoodSub = Path.Combine(e2eDriveRoot, "教案目录");
                string e2eDeniedSub = Path.Combine(e2eDriveRoot, "受限目录");
                string e2eBlacklistSub = Path.Combine(e2eDriveRoot, "Program Files");
                Directory.CreateDirectory(e2eDriveLib);
                Directory.CreateDirectory(e2eGoodSub);
                Directory.CreateDirectory(e2eDeniedSub);
                Directory.CreateDirectory(e2eBlacklistSub);

                ConfigLoadResult e2eDriveCfg = ConfigManager.LoadOrCreateDefaults(Path.Combine(e2eDriveLib, "_Config"));
                e2eDriveCfg.Config.LibraryRoot = e2eDriveLib;
                e2eDriveCfg.Config.DriveSweepConfirmed = true;

                string e2eSlide = Path.Combine(e2eGoodSub, "英语派生词精炼.pptx");
                string e2eDeniedSlide = Path.Combine(e2eDeniedSub, "被拒目录课件.pptx");
                string e2eBlacklistSlide = Path.Combine(e2eBlacklistSub, "黑名单课件.pptx");
                WritePatternFile(e2eSlide, 4096);
                WritePatternFile(e2eDeniedSlide, 1024);
                WritePatternFile(e2eBlacklistSlide, 1024);

                var historicalTime = new DateTime(2025, 11, 18, 9, 30, 0);
                var e2eNow = new DateTime(2026, 11, 30, 10, 0, 0);
                File.SetLastWriteTime(e2eSlide, historicalTime);
                DateTime expectedE2ELwtUtc = File.GetLastWriteTimeUtc(e2eSlide);

                using (var queue = new SerialMoveQueue(
                    path => FileSafetyHelper.WaitStable(path, 2, 10),
                    FileSafetyHelper.IsFileLocked,
                    () => e2eNow,
                    null))
                {
                    queue.Configure(e2eDriveCfg.Config, e2eDriveCfg.Rules, e2eDriveCfg.Schedule);
                    queue.Start();

                    using (var e2eDriveSweeper = new DriveSweeper(
                        e2eDriveCfg.Config,
                        queue.MoveToLibrary,
                        new[] { e2eDriveRoot },
                        Path.Combine(tempDir, "E2EAppDir"),
                        null,
                        @"C:\",
                        dir =>
                        {
                            if (string.Equals(Path.GetFullPath(dir), Path.GetFullPath(e2eDeniedSub), StringComparison.OrdinalIgnoreCase))
                            {
                                throw new UnauthorizedAccessException("mock e2e denied files");
                            }

                            return Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly);
                        },
                        dir =>
                        {
                            if (string.Equals(Path.GetFullPath(dir), Path.GetFullPath(e2eDeniedSub), StringComparison.OrdinalIgnoreCase))
                            {
                                throw new UnauthorizedAccessException("mock e2e denied dirs");
                            }

                            return Directory.EnumerateDirectories(dir, "*", SearchOption.TopDirectoryOnly);
                        },
                        null,
                        null,
                        null,
                        DriveSweeper.MaxDepth,
                        DriveSweeper.MaxVisitedEntries,
                        DriveSweeper.MaxEnqueuedCandidates,
                        queue.GetClassifierSnapshot))
                    {
                        UserFolderSweeper.SweepSummary e2eSummary = e2eDriveSweeper.SweepWithSummary();
                        TestAssert.Equal(0, e2eSummary.TotalEnqueuedFiles, "DriveSweeper 端到端扫描仅产预览不入队");
                        TestAssert.Equal(1, e2eSummary.TotalPreviewCandidates, "DriveSweeper 端到端仅将合法教案目录课件列入预览（跳过黑名单与异常子目录）");
                        TestAssert.True(File.Exists(e2eSlide), "确认前全盘扫描不搬移源文件");
                    }
                }

                DriveSweepConfirmResult e2eConfirm = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    e2eDriveLib,
                    e2eDriveCfg.Config,
                    e2eDriveCfg.Rules,
                    e2eNow);
                TestAssert.Equal(1, e2eConfirm.MovedCount, "确认搬运成功归档 1 份预览课件");
                string expectedE2EDest = Path.Combine(e2eDriveLib, "英语", "2025-11", "1118_英语派生词精炼.pptx");
                TestAssert.False(File.Exists(e2eSlide), "确认搬运后源文件已移除");
                TestAssert.True(File.Exists(expectedE2EDest), "含「派生词」课件经 DriveSweeper 预览确认归档至 英语\\2025-11");
                TestAssert.Equal(expectedE2ELwtUtc, File.GetLastWriteTimeUtc(expectedE2EDest), "预览确认搬运保留原 LastWriteTimeUtc");
                TestAssert.True(File.Exists(e2eDeniedSlide), "抛异常受限目录内文件保持未动");
                TestAssert.True(File.Exists(e2eBlacklistSlide), "黑名单 Program Files 目录内文件保持未动");
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test12_Stage9bPatchDriveGuardrail()
        {
            string tempDir = CreateTempSubDir("agent_test12_stage9b_patch");
            try
            {
                string logPath = Path.Combine(tempDir, "_Config", "agent.log");
                AgentLog.Configure(logPath);

                // 1. 假目录树放三类文件（显式学科名、关键词命中、无命中）+ 同名早读课表时间窗不放行 + 端到端搬运与保留原地
                string libRoot = Path.Combine(tempDir, "GuardrailLib");
                string driveRoot = Path.Combine(tempDir, "MockDirtyDriveD");
                string subSubjectDir = Path.Combine(driveRoot, "数学");
                string subArchiveDir = Path.Combine(driveRoot, "历年备课", "高二");
                Directory.CreateDirectory(libRoot);
                Directory.CreateDirectory(subSubjectDir);
                Directory.CreateDirectory(subArchiveDir);

                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(Path.Combine(libRoot, "_Config"));
                loaded.Config.LibraryRoot = libRoot;
                loaded.Config.EnableDriveSweep = true;
                loaded.Config.DriveSweepConfirmed = true;

                // 构造周一 07:30-08:00 早读默认语文课表并落在周一 07:35，验证护栏绝不用课节上下文放行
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
                var morningTime = new DateTime(2026, 11, 30, 7, 35, 0);

                // (a) 显式学科名锁定
                string explicitRoot = Path.Combine(driveRoot, "高二化学实验提纲.pptx");
                string explicitSub = Path.Combine(subArchiveDir, "语文现代文讲义.pdf");
                // (b) 关键词命中并裁决到真实学科（不含显式学科名）
                string kwPhysics = Path.Combine(driveRoot, "牛顿第二定律精讲.pptx");
                string kwEnglish = Path.Combine(subArchiveDir, "派生词突破(1).enbx");
                string kwMath = Path.Combine(subArchiveDir, "（上学期）圆锥曲线专题.docx");
                // (c) 完全无命中（含括号剥除后无命中、父目录叫数学但文件名无命中的边界用例）
                string unclassWork = Path.Combine(driveRoot, "2026年度工作总结.docx");
                string unclassDefault = Path.Combine(subArchiveDir, "新建 Microsoft PowerPoint 演示文稿.pptx");
                string unclassParen = Path.Combine(subSubjectDir, "（数学）杂项资料.pptx");
                // 非白名单扩展名（不应计入未分类跳过）
                string nonCandidateTxt = Path.Combine(driveRoot, "随机笔记.txt");

                string[] allCandidatePaths = new[]
                {
                    explicitRoot, explicitSub, kwPhysics, kwEnglish, kwMath,
                    unclassWork, unclassDefault, unclassParen, nonCandidateTxt
                };
                for (int i = 0; i < allCandidatePaths.Length; i++)
                {
                    WriteDummyFile(allCandidatePaths[i], 1024 + i * 32, (byte)(0x10 + i));
                    File.SetCreationTime(allCandidatePaths[i], morningTime);
                    File.SetLastWriteTime(allCandidatePaths[i], morningTime);
                }

                UserFolderSweeper.SweepSummary guardrailSummary;
                using (var queue = new SerialMoveQueue(
                    path => FileSafetyHelper.WaitStable(path, 2, 10),
                    FileSafetyHelper.IsFileLocked,
                    () => morningTime,
                    null))
                {
                    queue.Configure(loaded.Config, loaded.Rules, morningSchedule);
                    queue.Start();

                    using (var driveSweeper = new DriveSweeper(
                        loaded.Config,
                        queue.MoveToLibrary,
                        new[] { driveRoot },
                        Path.Combine(tempDir, "AppDir"),
                        null,
                        @"C:\",
                        null,
                        null,
                        null,
                        null,
                        null,
                        DriveSweeper.MaxDepth,
                        DriveSweeper.MaxVisitedEntries,
                        DriveSweeper.MaxEnqueuedCandidates,
                        queue.GetClassifierSnapshot))
                    {
                        TestAssert.True(
                            object.ReferenceEquals(queue.GetClassifierSnapshot(), driveSweeper.ResolveClassifier()),
                            "DriveSweeper 与 SerialMoveQueue 共用同一个 ClassifierEngine 实例");

                        guardrailSummary = driveSweeper.SweepWithSummary();
                        TestAssert.True(queue.WaitForIdle(5000), "SerialMoveQueue 在限时内完成护栏放行课件搬运");
                    }
                }

                TestAssert.True(guardrailSummary.HasClassificationGuardrail, "SweepSummary 标记已启用分类护栏");
                TestAssert.Equal(0, guardrailSummary.TotalEnqueuedFiles, "全盘扫描仅产预览，TotalEnqueuedFiles == 0");
                TestAssert.Equal(5, guardrailSummary.TotalPreviewCandidates, "三类文件中仅显式学科(2)+关键词命中(3)共5个进入预览");
                TestAssert.Equal(3, guardrailSummary.TotalSkippedUnclassifiedFiles, "3个未分类白名单候选文件被护栏拦截（不含非白名单 .txt）");

                TestAssert.True(File.Exists(explicitRoot), "确认搬运前显式学科文件留在原地");
                TestAssert.True(File.Exists(explicitSub), "确认搬运前显式学科子目录文件留在原地");

                DriveSweepConfirmResult guardrailConfirm = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    libRoot,
                    loaded.Config,
                    loaded.Rules,
                    morningTime);
                TestAssert.Equal(5, guardrailConfirm.MovedCount, "确认搬运后 5 个预览命中课件安全归档");

                TestAssert.False(File.Exists(explicitRoot), "显式学科文件高二化学实验提纲.pptx已移动移除源");
                TestAssert.False(File.Exists(explicitSub), "显式学科文件语文现代文讲义.pdf已移动移除源");
                TestAssert.False(File.Exists(kwPhysics), "关键词文件牛顿第二定律精讲.pptx已移动移除源");
                TestAssert.False(File.Exists(kwEnglish), "关键词文件派生词突破(1).enbx已移动移除源");
                TestAssert.False(File.Exists(kwMath), "关键词文件（上学期）圆锥曲线专题.docx已移动移除源");

                TestAssert.True(File.Exists(Path.Combine(libRoot, "化学", "2026-11", "1130_高二化学实验提纲.pptx")), "显式学科归档至 化学");
                TestAssert.True(File.Exists(Path.Combine(libRoot, "语文", "2026-11", "1130_语文现代文讲义.pdf")), "显式学科归档至 语文");
                TestAssert.True(File.Exists(Path.Combine(libRoot, "物理", "2026-11", "1130_牛顿第二定律精讲.pptx")), "关键词归档至 物理");
                TestAssert.True(File.Exists(Path.Combine(libRoot, "英语", "2026-11", "1130_派生词突破(1).enbx")), "关键词「派生词」归档至 英语");
                TestAssert.True(File.Exists(Path.Combine(libRoot, "数学", "2026-11", "1130_（上学期）圆锥曲线专题.docx")), "括号剥除后关键词「圆锥曲线」归档至 数学");

                TestAssert.True(File.Exists(unclassWork), "未分类文件 2026年度工作总结.docx 留在原地未被移动");
                TestAssert.True(File.Exists(unclassDefault), "未分类文件 新建 Microsoft PowerPoint 演示文稿.pptx 留在原地未被移动");
                TestAssert.True(File.Exists(unclassParen), "括号剥除后无命中且父目录为数学的（数学）杂项资料.pptx 留在原地未被移动");
                TestAssert.True(File.Exists(nonCandidateTxt), "非白名单 随机笔记.txt 留在原地");
                TestAssert.False(Directory.Exists(Path.Combine(libRoot, ClassifierEngine.UnclassifiedSubject)), "全盘扫描未在课件库生成 其他-未归类 目录");

                // 2. agent.log 汇总计数日志验证（只记一行汇总，不逐个刷文件名日志）
                List<string> logLines = new List<string>(ReadLinesShared(logPath));
                string joinedLog = string.Join("\n", logLines);
                bool foundSummaryWithSkipCount = false;
                bool foundExplicitGuardrailLine = false;
                for (int i = 0; i < logLines.Count; i++)
                {
                    string line = logLines[i];
                    if (line.Contains("[INFO]") && line.Contains("DriveSweeper 补扫汇总:") && line.Contains("未分类跳过=3"))
                    {
                        foundSummaryWithSkipCount = true;
                    }

                    if (line.Contains("[INFO]") && line.Contains("DriveSweeper 本次全盘扫描跳过未分类文件 3 个"))
                    {
                        foundExplicitGuardrailLine = true;
                    }
                }

                TestAssert.True(foundSummaryWithSkipCount, "agent.log 补扫汇总行包含 未分类跳过=3");
                TestAssert.True(foundExplicitGuardrailLine, "agent.log 写入单行汇总：DriveSweeper 本次全盘扫描跳过未分类文件 3 个");
                TestAssert.False(joinedLog.Contains("2026年度工作总结.docx"), "agent.log 不逐个刷跳过文件名 2026年度工作总结.docx");
                TestAssert.False(joinedLog.Contains("新建 Microsoft PowerPoint 演示文稿.pptx"), "agent.log 不逐个刷跳过文件名 新建 Microsoft PowerPoint 演示文稿.pptx");
                TestAssert.False(joinedLog.Contains("（数学）杂项资料.pptx"), "agent.log 不逐个刷跳过文件名 （数学）杂项资料.pptx");

                // 3. 自定义 rules 与同一个 ClassifierEngine 口径联动 + 默认构造也带护栏
                string customLib = Path.Combine(tempDir, "CustomRulesLib");
                string customDrive = Path.Combine(tempDir, "CustomDrive");
                Directory.CreateDirectory(customLib);
                Directory.CreateDirectory(customDrive);

                var customCfg = new AppConfig { LibraryRoot = customLib, EnableDriveSweep = true, DriveSweepConfirmed = true };
                var customRules = new RulesConfig
                {
                    Version = RulesConfig.LatestVersion,
                    Subjects = new List<SubjectRule>
                    {
                        new SubjectRule
                        {
                            Name = "物理",
                            ColorHex = "#8E24AA",
                            Keywords = new List<string> { "校本天文观测" }
                        }
                    }
                };
                string customHit = Path.Combine(customDrive, "校本天文观测记录.pptx");
                string customMiss = Path.Combine(customDrive, "通用会议纪要.pptx");
                WriteDummyFile(customHit, 512, 0x21);
                WriteDummyFile(customMiss, 512, 0x22);
                File.SetLastWriteTime(customHit, morningTime);
                File.SetLastWriteTime(customMiss, morningTime);

                using (var customQueue = new SerialMoveQueue(
                    path => FileSafetyHelper.WaitStable(path, 2, 10),
                    FileSafetyHelper.IsFileLocked,
                    () => morningTime,
                    null))
                {
                    customQueue.Configure(customCfg, customRules, null);
                    customQueue.Start();

                    using (var customSweeper = new DriveSweeper(
                        customCfg,
                        customQueue.MoveToLibrary,
                        new[] { customDrive },
                        Path.Combine(tempDir, "AppDir"),
                        null,
                        @"C:\",
                        null,
                        null,
                        null,
                        null,
                        null,
                        DriveSweeper.MaxDepth,
                        DriveSweeper.MaxVisitedEntries,
                        DriveSweeper.MaxEnqueuedCandidates,
                        customQueue.GetClassifierSnapshot))
                    {
                        UserFolderSweeper.SweepSummary customSummary = customSweeper.SweepWithSummary();
                        TestAssert.Equal(0, customSummary.TotalEnqueuedFiles, "自定义规则全盘扫描入队数为 0");
                        TestAssert.Equal(1, customSummary.TotalPreviewCandidates, "自定义规则下 校本天文观测记录.pptx 命中预览");
                        TestAssert.Equal(1, customSummary.TotalSkippedUnclassifiedFiles, "自定义规则下 通用会议纪要.pptx 被护栏跳过");
                    }
                }

                DriveSweepConfirmResult customConfirm = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    customLib,
                    customCfg,
                    customRules,
                    morningTime);
                TestAssert.Equal(1, customConfirm.MovedCount, "自定义规则预览确认后搬运 1 份课件");

                TestAssert.False(File.Exists(customHit), "自定义关键词课件已移动到库");
                TestAssert.True(File.Exists(Path.Combine(customLib, "物理", "2026-11", "1130_校本天文观测记录.pptx")), "自定义关键词课件与入队后分类一致进入 物理");
                TestAssert.True(File.Exists(customMiss), "未命中自定义规则的文件留在原地");

                using (var publicCtorDefault = new DriveSweeper(customCfg, _ => true))
                using (var publicCtorCustom = new DriveSweeper(customCfg, new ClassifierEngine(customRules, null), _ => true))
                {
                    TestAssert.Equal("物理", publicCtorDefault.ResolveClassifier().ClassifyByFileName("电磁感应专题.pptx"), "两参公开构造默认启用完整词库护栏");
                    TestAssert.Equal(ClassifierEngine.UnclassifiedSubject, publicCtorDefault.ResolveClassifier().ClassifyByFileName("通用会议纪要.pptx"), "两参公开构造默认拦截未分类文件");
                    TestAssert.Equal("物理", publicCtorCustom.ResolveClassifier().ClassifyByFileName("校本天文观测记录.pptx"), "三参公开构造支持注入共用 ClassifierEngine");
                }

                // 4. 护栏不外溢：UserFolderSweeper / DesktopSweeper / QqFolderWatcher / UsbRecentCapturer 对未分类文件照常收录
                string overflowLib = Path.Combine(tempDir, "OverflowLib");
                string uDesktop = Path.Combine(tempDir, "UserDesktop");
                string uDownloads = Path.Combine(tempDir, "UserDownloads");
                string uWeChat = Path.Combine(tempDir, "UserWeChat");
                string uQq = Path.Combine(tempDir, "UserQq");
                Directory.CreateDirectory(overflowLib);
                Directory.CreateDirectory(uDesktop);
                Directory.CreateDirectory(uDownloads);
                Directory.CreateDirectory(uWeChat);
                Directory.CreateDirectory(uQq);

                ConfigLoadResult overflowLoaded = ConfigManager.LoadOrCreateDefaults(Path.Combine(overflowLib, "_Config"));
                overflowLoaded.Config.LibraryRoot = overflowLib;

                string ufDeskUnclass = Path.Combine(uDesktop, "未命名白板课件.enbx");
                string ufDlUnclass = Path.Combine(uDownloads, "新建演示文稿.pptx");
                string ufWxUnclass = Path.Combine(uWeChat, "微信班级杂记.docx");
                string ufQqUnclass = Path.Combine(uQq, "QQ未分类文件.pdf");
                string[] ufFiles = new[] { ufDeskUnclass, ufDlUnclass, ufWxUnclass, ufQqUnclass };
                for (int i = 0; i < ufFiles.Length; i++)
                {
                    WriteDummyFile(ufFiles[i], 512, (byte)(0x30 + i));
                    File.SetLastWriteTime(ufFiles[i], morningTime);
                }

                using (var overflowQueue = new SerialMoveQueue(
                    path => FileSafetyHelper.WaitStable(path, 2, 10),
                    FileSafetyHelper.IsFileLocked,
                    () => morningTime,
                    null))
                {
                    overflowQueue.Configure(overflowLoaded.Config, overflowLoaded.Rules, overflowLoaded.Schedule);
                    overflowQueue.Start();

                    using (var userSweeper = new UserFolderSweeper(
                        overflowLoaded.Config,
                        overflowQueue.MoveToLibrary,
                        new[]
                        {
                            new UserFolderSweeper.ScanRootEntry { Label = "桌面", Path = uDesktop },
                            new UserFolderSweeper.ScanRootEntry { Label = "下载", Path = uDownloads },
                            new UserFolderSweeper.ScanRootEntry { Label = "微信", Path = uWeChat },
                            new UserFolderSweeper.ScanRootEntry { Label = "QQ", Path = uQq }
                        },
                        Path.Combine(tempDir, "AppDir"),
                        null,
                        UserFolderSweeper.MaxDepth,
                        UserFolderSweeper.MaxVisitedEntries,
                        UserFolderSweeper.MaxEnqueuedCandidates))
                    {
                        UserFolderSweeper.SweepSummary ufSummary = userSweeper.SweepWithSummary();
                        TestAssert.False(ufSummary.HasClassificationGuardrail, "UserFolderSweeper 不启用分类护栏");
                        TestAssert.Equal(4, ufSummary.TotalEnqueuedFiles, "UserFolderSweeper 命中的全部 4 个无分类文件照常入队");
                        TestAssert.Equal(0, ufSummary.TotalSkippedUnclassifiedFiles, "UserFolderSweeper 未分类跳过计数保持 0");
                        TestAssert.True(overflowQueue.WaitForIdle(5000), "UserFolderSweeper 队列处理完成");
                    }
                }

                TestAssert.True(File.Exists(Path.Combine(overflowLib, ClassifierEngine.UnclassifiedSubject, "2026-11", "1130_未命名白板课件.enbx")), "桌面未分类文件照常归档到 其他-未归类");
                TestAssert.True(File.Exists(Path.Combine(overflowLib, ClassifierEngine.UnclassifiedSubject, "2026-11", "1130_新建演示文稿.pptx")), "下载未分类文件照常归档到 其他-未归类");
                TestAssert.True(File.Exists(Path.Combine(overflowLib, ClassifierEngine.UnclassifiedSubject, "2026-11", "1130_微信班级杂记.docx")), "微信未分类文件照常归档到 其他-未归类");
                TestAssert.True(File.Exists(Path.Combine(overflowLib, ClassifierEngine.UnclassifiedSubject, "2026-11", "1130_QQ未分类文件.pdf")), "QQ未分类文件照常归档到 其他-未归类");

                string deskUnclass2 = Path.Combine(uDesktop, "桌面未命名材料.pptx");
                string qqUnclass2 = Path.Combine(uQq, "QQ未命名材料.pptx");
                string mockRecentDir = Path.Combine(tempDir, "MockRecent");
                Directory.CreateDirectory(mockRecentDir);
                WriteDummyFile(deskUnclass2, 256, 0x38);
                WriteDummyFile(qqUnclass2, 256, 0x39);
                var desktopCaptured = new List<string>();
                var qqCaptured = new List<string>();
                using (var deskSweeper = new DesktopSweeper(overflowLoaded.Config, p => { desktopCaptured.Add(p); return true; }, () => morningTime, new[] { uDesktop }))
                using (var qqWatcher = new QqFolderWatcher(overflowLoaded.Config, p => { qqCaptured.Add(p); return true; }, tempDir, () => morningTime))
                using (var usbCapturer = new UsbRecentCapturer(overflowLoaded.Config, _ => true, mockRecentDir, () => new[] { 'E' }))
                {
                    int deskCount = deskSweeper.SweepNow();
                    TestAssert.Equal(1, deskCount, "DesktopSweeper 对桌面无分类文件照常入队");
                    TestAssert.True(desktopCaptured.Contains(Path.GetFullPath(deskUnclass2)), "DesktopSweeper 捕获桌面未命名材料.pptx");

                    TestAssert.True(qqWatcher.RecordCandidateForDebounce(qqUnclass2, morningTime), "QqFolderWatcher 登记无分类文件防抖成功");
                    int qqFlushed = qqWatcher.FlushExpiredDebounceEntries(morningTime.AddSeconds(10));
                    TestAssert.Equal(1, qqFlushed, "QqFolderWatcher 到期对无分类文件照常入队");
                    TestAssert.True(qqCaptured.Contains(Path.GetFullPath(qqUnclass2)), "QqFolderWatcher 捕获 QQ未命名材料.pptx");

                    usbCapturer.Start();
                    TestAssert.True(usbCapturer.IsEligibleTargetPath(@"E:\未命名教学材料.pptx"), "UsbRecentCapturer 对可移动盘无分类文件照常放行备份");
                }

                // 5. AgentServiceHost 启动串联：DriveSweeper 走护栏且与 SerialMoveQueue 共用规则，桌面补扫不受影响
                string hostLib = Path.Combine(tempDir, "HostPatchLib");
                string hostDesktop = Path.Combine(tempDir, "HostPatchDesktop");
                string hostDrive = Path.Combine(tempDir, "HostPatchDriveD");
                Directory.CreateDirectory(Path.Combine(hostLib, "_Config"));
                Directory.CreateDirectory(hostDesktop);
                Directory.CreateDirectory(hostDrive);

                ConfigLoadResult hostPatchCfg = ConfigManager.LoadOrCreateDefaults(Path.Combine(hostLib, "_Config"));
                hostPatchCfg.Config.LibraryRoot = hostLib;
                hostPatchCfg.Config.DriveSweepConfirmed = true;
                ConfigManager.SaveAppConfig(Path.Combine(hostLib, "_Config"), hostPatchCfg.Config);

                string hostDesktopUnclass = Path.Combine(hostDesktop, "桌面未分类文档.docx");
                string hostDriveExplicit = Path.Combine(hostDrive, "高一生物复习.pptx");
                string hostDriveKeyword = Path.Combine(hostDrive, "氧化还原练习.pptx");
                string hostDriveUnclass = Path.Combine(hostDrive, "教师个人年终总结.docx");
                WriteDummyFile(hostDesktopUnclass, 256, 0x41);
                File.SetLastWriteTime(hostDesktopUnclass, DateTime.Now.AddHours(-25));
                WriteDummyFile(hostDriveExplicit, 256, 0x42);
                WriteDummyFile(hostDriveKeyword, 256, 0x43);
                WriteDummyFile(hostDriveUnclass, 256, 0x44);

                var hostUserCaptured = new List<string>();
                var hostDriveCaptured = new List<string>();
                int hostDrivePreviewCnt = -1;
                using (var hostUserDone = new ManualResetEventSlim(false))
                using (var hostDriveDone = new ManualResetEventSlim(false))
                using (var host = new AgentServiceHost(
                    hostLib,
                    null,
                    null,
                    null,
                    new AgentServiceHost.HostTestOverrides
                    {
                        UserFolderProviderOverride = folder =>
                            folder == Environment.SpecialFolder.Desktop ? hostDesktop : string.Empty,
                        UserFolderEnqueueOverride = p =>
                        {
                            lock (hostUserCaptured) { hostUserCaptured.Add(p); }
                            hostUserDone.Set();
                            return true;
                        },
                        DriveSweepRootsOverride = new[] { hostDrive },
                        DriveSweepEnqueueOverride = p =>
                        {
                            lock (hostDriveCaptured) { hostDriveCaptured.Add(p); }
                            return true;
                        },
                        DocumentsPathOverride = Path.Combine(tempDir, "MissingDocs"),
                        UseExplicitDiscoveryOverrides = true,
                        WeChatIniPathOverride = Path.Combine(tempDir, "missing_wx.ini"),
                        QqUserDataIniPathOverride = Path.Combine(tempDir, "missing_qq.ini"),
                        FixedDriveRootsOverride = new string[0],
                        RecentDirOverride = Path.Combine(tempDir, "MissingRecent"),
                        RemovableDriveScannerOverride = () => new char[0]
                    }))
                {
                    host.DriveSweepPreviewGenerated += cnt =>
                    {
                        hostDrivePreviewCnt = cnt;
                        hostDriveDone.Set();
                    };
                    host.Start();
                    TestAssert.True(host.IsInitialized, "AgentServiceHost 护栏联调启动成功");
                    TestAssert.True(hostUserDone.Wait(5000), "AgentServiceHost 桌面无分类文件正常入队");
                    TestAssert.True(hostDriveDone.Wait(5000), "AgentServiceHost 全盘分类命中文件生成预览完成");

                    // 等待 DriveSweeper 完成日志落盘
                    string hostLogPath = Path.Combine(hostLib, "_Config", "agent.log");
                    bool foundHostSummaryLine = false;
                    for (int wait = 0; wait < 100; wait++)
                    {
                        if (File.Exists(hostLogPath))
                        {
                            string text = string.Join("\n", ReadLinesShared(hostLogPath));
                            if (text.Contains("DriveSweeper 本次全盘扫描跳过未分类文件 1 个"))
                            {
                                foundHostSummaryLine = true;
                                break;
                            }
                        }

                        Thread.Sleep(20);
                    }

                    TestAssert.True(hostUserCaptured.Contains(Path.GetFullPath(hostDesktopUnclass)), "AgentServiceHost 下桌面无分类文件照常入队");
                    TestAssert.Equal(0, hostDriveCaptured.Count, "AgentServiceHost 全盘扫描永远仅产预览不直接入队");
                    TestAssert.Equal(2, hostDrivePreviewCnt, "AgentServiceHost 全盘预览命中 2 份有效学科课件");
                    DriveSweepPreviewDocument hostPv = DriveSweepPreviewManager.TryLoadPreview(hostLib);
                    var hostPvPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (hostPv != null && hostPv.Items != null)
                    {
                        for (int i = 0; i < hostPv.Items.Count; i++)
                        {
                            hostPvPaths.Add(Path.GetFullPath(hostPv.Items[i].SourcePath));
                        }
                    }
                    TestAssert.True(hostPvPaths.Contains(Path.GetFullPath(hostDriveExplicit)), "AgentServiceHost 下全盘显式学科文件进入预览");
                    TestAssert.True(hostPvPaths.Contains(Path.GetFullPath(hostDriveKeyword)), "AgentServiceHost 下全盘关键词文件进入预览");
                    TestAssert.False(hostPvPaths.Contains(Path.GetFullPath(hostDriveUnclass)), "AgentServiceHost 下全盘无分类文件被护栏拦截");
                    TestAssert.True(File.Exists(hostDriveUnclass), "AgentServiceHost 下全盘无分类文件留在原地");
                    TestAssert.True(foundHostSummaryLine, "AgentServiceHost 全盘跳过计数准确写入 agent.log 汇总行");
                }

                // 6. 零跳过时仅在补扫汇总显示 未分类跳过=0，不额外刷「跳过未分类文件 0 个」；EnableDriveSweep=false 语义不变
                string zeroLogPath = Path.Combine(tempDir, "_Config", "zero_agent.log");
                AgentLog.Configure(zeroLogPath);
                string cleanDrive = Path.Combine(tempDir, "CleanDrive");
                Directory.CreateDirectory(cleanDrive);
                WriteDummyFile(Path.Combine(cleanDrive, "化学有机推断.pptx"), 256, 0x51);
                using (var cleanSweeper = new DriveSweeper(
                    loaded.Config,
                    _ => true,
                    new[] { cleanDrive },
                    Path.Combine(tempDir, "AppDir"),
                    null,
                    @"C:\",
                    null,
                    null,
                    null,
                    null,
                    null,
                    DriveSweeper.MaxDepth,
                    DriveSweeper.MaxVisitedEntries,
                    DriveSweeper.MaxEnqueuedCandidates))
                {
                    UserFolderSweeper.SweepSummary cleanSummary = cleanSweeper.SweepWithSummary();
                    TestAssert.Equal(0, cleanSummary.TotalEnqueuedFiles, "全可分类目录全盘扫描入队数为 0");
                    TestAssert.Equal(1, cleanSummary.TotalPreviewCandidates, "全可分类目录进入预览 1 个");
                    TestAssert.Equal(0, cleanSummary.TotalSkippedUnclassifiedFiles, "全可分类目录未分类跳过数为 0");
                }

                string zeroLogText = string.Join("\n", ReadLinesShared(zeroLogPath));
                TestAssert.True(zeroLogText.Contains("未分类跳过=0"), "零跳过时补扫汇总记录 未分类跳过=0");
                TestAssert.False(zeroLogText.Contains("跳过未分类文件 0 个"), "零跳过时不额外打印「跳过未分类文件 0 个」");

                var offConfig = new AppConfig { EnableDriveSweep = false, LibraryRoot = libRoot };
                using (var offSweeper = new DriveSweeper(
                    offConfig,
                    _ => true,
                    new[] { driveRoot },
                    Path.Combine(tempDir, "AppDir"),
                    null,
                    @"C:\",
                    null,
                    null,
                    null,
                    null,
                    null,
                    DriveSweeper.MaxDepth,
                    DriveSweeper.MaxVisitedEntries,
                    DriveSweeper.MaxEnqueuedCandidates))
                {
                    TestAssert.Equal(0, offSweeper.SweepNow(), "EnableDriveSweep=false 开关关闭语义保持不变");
                }
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test13_V151LibraryDateRepairerAndHostIntegration()
        {
            string tempDir = CreateTempSubDir("agent_test13_v151");
            try
            {
                // 1. 真实临时目录构造假库（合规错位、合规已对、各类不合规文件），验证执行器与幂等性
                string libRoot = Path.Combine(tempDir, "FakeLibrary");
                string cfgDir = Path.Combine(libRoot, "_Config");
                Directory.CreateDirectory(cfgDir);

                string logPath = Path.Combine(cfgDir, "agent.log");
                AgentLog.Configure(logPath);

                DateTime wrongStamp = new DateTime(2026, 11, 29, 16, 45, 12, DateTimeKind.Local);
                DateTime alreadyRightStamp = new DateTime(2026, 10, 5, 14, 22, 33, DateTimeKind.Local);

                // 合规且时间错位的文件
                string mathMonthDir = Path.Combine(libRoot, "数学", "2026-11");
                string englishLeapDir = Path.Combine(libRoot, "英语", "2024-02");
                Directory.CreateDirectory(mathMonthDir);
                Directory.CreateDirectory(englishLeapDir);

                string wrongMathFile = Path.Combine(mathMonthDir, "1110_错位函数.pptx");
                string wrongLeapFile = Path.Combine(englishLeapDir, "0229_闰年听力.pdf");
                WritePatternFile(wrongMathFile, 4096);
                WritePatternFile(wrongLeapFile, 3072);
                byte[] wrongMathOriginal = File.ReadAllBytes(wrongMathFile);
                byte[] wrongLeapOriginal = File.ReadAllBytes(wrongLeapFile);
                File.SetLastWriteTime(wrongMathFile, wrongStamp);
                File.SetLastWriteTime(wrongLeapFile, wrongStamp);

                // 合规且日期已对的文件（带非零时分，必须保持不动）
                string physicsMonthDir = Path.Combine(libRoot, "物理", "2026-10");
                Directory.CreateDirectory(physicsMonthDir);
                string rightPhysicsFile = Path.Combine(physicsMonthDir, "1005_牛顿定律.pptx");
                WriteDummyFile(rightPhysicsFile, 512, 0x2A);
                File.SetLastWriteTime(rightPhysicsFile, alreadyRightStamp);

                // 各类不合规文件（必须完全不动）
                string configNestedDir = Path.Combine(cfgDir, "2026-11");
                string underscoreDir = Path.Combine(libRoot, "_Backup", "2026-11");
                string dotDir = Path.Combine(libRoot, ".sync", "2026-11");
                string subjectRootDir = Path.Combine(libRoot, "数学");
                string badMonthDir = Path.Combine(libRoot, "数学", "2026-11-bad");
                string deepSubDir = Path.Combine(mathMonthDir, "sub");
                Directory.CreateDirectory(configNestedDir);
                Directory.CreateDirectory(underscoreDir);
                Directory.CreateDirectory(dotDir);
                Directory.CreateDirectory(badMonthDir);
                Directory.CreateDirectory(deepSubDir);

                string inConfigFile = Path.Combine(configNestedDir, "1110_配置内.pptx");
                string inUnderscoreFile = Path.Combine(underscoreDir, "1110_下划线目录.pptx");
                string inDotFile = Path.Combine(dotDir, "1110_点目录.pptx");
                string looseInSubjectFile = Path.Combine(subjectRootDir, "1110_学科散文件.pptx");
                string inBadMonthFile = Path.Combine(badMonthDir, "1110_坏月名.pptx");
                string inDeepSubFile = Path.Combine(deepSubDir, "1110_深层文件.pptx");
                string noPrefixFile = Path.Combine(mathMonthDir, "无日期前缀.pptx");
                string monthMismatchFile = Path.Combine(mathMonthDir, "1010_月份不一致.pptx");
                string invalidDayFile = Path.Combine(libRoot, "数学", "2026-02");
                Directory.CreateDirectory(invalidDayFile);
                string feb30File = Path.Combine(invalidDayFile, "0230_非法日期.pptx");

                string[] untouchedFiles = new[]
                {
                    inConfigFile,
                    inUnderscoreFile,
                    inDotFile,
                    looseInSubjectFile,
                    inBadMonthFile,
                    inDeepSubFile,
                    noPrefixFile,
                    monthMismatchFile,
                    feb30File
                };
                for (int i = 0; i < untouchedFiles.Length; i++)
                {
                    WriteDummyFile(untouchedFiles[i], 256 + i, (byte)(0x60 + i));
                    File.SetLastWriteTime(untouchedFiles[i], wrongStamp);
                }

                LibraryDateRepairSummary summary1 = LibraryDateRepairer.RepairLibrary(libRoot);
                TestAssert.True(summary1.Completed, "假库首次修复执行完成 Completed=true");
                TestAssert.Equal(2, summary1.RepairedFiles, "首次修复 2 个错位合规文件");
                TestAssert.Equal(0, summary1.FailedFiles, "首次修复失败数为 0");
                TestAssert.Equal(6, summary1.CheckedFiles, "首次仅检查合法月目录下共 6 个文件");

                TestAssert.Equal(
                    new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Local),
                    File.GetLastWriteTime(wrongMathFile),
                    "错位数学课件 LastWriteTime 被改回 2026-11-10 00:00");
                TestAssert.True(
                    ByteArraysEqual(wrongMathOriginal, File.ReadAllBytes(wrongMathFile)),
                    "修复后数学课件文件内容逐字节不变");
                TestAssert.True(File.Exists(wrongMathFile), "修复后数学课件文件名与位置不变");

                TestAssert.Equal(
                    new DateTime(2024, 2, 29, 0, 0, 0, DateTimeKind.Local),
                    File.GetLastWriteTime(wrongLeapFile),
                    "错位闰年英语课件 LastWriteTime 被改回 2024-02-29 00:00");
                TestAssert.True(
                    ByteArraysEqual(wrongLeapOriginal, File.ReadAllBytes(wrongLeapFile)),
                    "修复后闰年英语课件文件内容逐字节不变");

                TestAssert.Equal(
                    alreadyRightStamp,
                    File.GetLastWriteTime(rightPhysicsFile),
                    "日期已对的物理课件未改动（保留原始 14:22:33）");

                for (int i = 0; i < untouchedFiles.Length; i++)
                {
                    TestAssert.Equal(
                        wrongStamp,
                        File.GetLastWriteTime(untouchedFiles[i]),
                        "不合规/排除文件时间未改动: " + Path.GetFileName(untouchedFiles[i]));
                }

                string firstLogText = string.Join("\n", ReadLinesShared(logPath));
                TestAssert.True(
                    firstLogText.Contains("库日期一次性修复完成: 检查 6 个文件，修复 2 个，失败 0 个"),
                    "agent.log 写入一行检查/修复/失败汇总日志");

                // 重复运行验证幂等性
                LibraryDateRepairSummary summary2 = LibraryDateRepairer.RepairLibrary(libRoot);
                TestAssert.True(summary2.Completed, "第二次运行修复完成");
                TestAssert.Equal(0, summary2.RepairedFiles, "幂等复跑不再重复修改任何文件 (修复=0)");
                TestAssert.Equal(alreadyRightStamp, File.GetLastWriteTime(rightPhysicsFile), "幂等复跑后已对文件仍保留原时分");

                // 2. 空库验证：无文件可修时也写一行（修复 0 个）
                string emptyLib = Path.Combine(tempDir, "EmptyLib");
                Directory.CreateDirectory(Path.Combine(emptyLib, "_Config"));
                string emptyLogPath = Path.Combine(emptyLib, "_Config", "agent.log");
                AgentLog.Configure(emptyLogPath);

                LibraryDateRepairSummary emptySummary = LibraryDateRepairer.RepairLibrary(emptyLib);
                TestAssert.True(emptySummary.Completed, "空库修复正常完成");
                TestAssert.Equal(0, emptySummary.CheckedFiles, "空库检查文件数为 0");
                TestAssert.Equal(0, emptySummary.RepairedFiles, "空库修复文件数为 0");
                TestAssert.Equal(0, emptySummary.FailedFiles, "空库失败文件数为 0");
                string emptyLogText = string.Join("\n", ReadLinesShared(emptyLogPath));
                TestAssert.True(
                    emptyLogText.Contains("库日期一次性修复完成: 检查 0 个文件，修复 0 个，失败 0 个"),
                    "空库无文件可修时也向 agent.log 写一行汇总");

                // 3. 单文件失败隔离验证：单文件写回异常只记日志并继续，不中断其他文件
                string partialLib = Path.Combine(tempDir, "PartialFailLib");
                string partialMonthDir = Path.Combine(partialLib, "化学", "2026-11");
                Directory.CreateDirectory(Path.Combine(partialLib, "_Config"));
                Directory.CreateDirectory(partialMonthDir);
                string partialLogPath = Path.Combine(partialLib, "_Config", "agent.log");
                AgentLog.Configure(partialLogPath);

                string lockedFile = Path.Combine(partialMonthDir, "1101_模拟占用只读.pptx");
                string okFile = Path.Combine(partialMonthDir, "1102_正常课件.pptx");
                WriteDummyFile(lockedFile, 128, 0x71);
                WriteDummyFile(okFile, 128, 0x72);
                File.SetLastWriteTime(lockedFile, wrongStamp);
                File.SetLastWriteTime(okFile, wrongStamp);

                LibraryDateRepairSummary partialSummary = LibraryDateRepairer.RepairLibrary(
                    partialLib,
                    Directory.Exists,
                    d => Directory.EnumerateDirectories(d, "*", SearchOption.TopDirectoryOnly),
                    d => Directory.EnumerateFiles(d, "*", SearchOption.TopDirectoryOnly),
                    File.GetAttributes,
                    File.GetLastWriteTime,
                    (p, dt) =>
                    {
                        if (string.Equals(Path.GetFileName(p), Path.GetFileName(lockedFile), StringComparison.Ordinal))
                        {
                            throw new UnauthorizedAccessException("模拟文件只读或被占用");
                        }

                        File.SetLastWriteTime(p, dt);
                    },
                    File.SetCreationTime);

                TestAssert.True(partialSummary.Completed, "单文件失败不影响整体完成标志");
                TestAssert.Equal(2, partialSummary.CheckedFiles, "单文件失败场景共检查 2 个文件");
                TestAssert.Equal(1, partialSummary.RepairedFiles, "单文件失败场景成功修复其余 1 个文件");
                TestAssert.Equal(1, partialSummary.FailedFiles, "单文件失败场景记录失败 1 个文件");
                TestAssert.Equal(wrongStamp, File.GetLastWriteTime(lockedFile), "失败文件原时间戳保持不变");
                TestAssert.Equal(new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Local), File.GetLastWriteTime(okFile), "同目录下其余合规文件继续被成功修复");

                string partialLogText = string.Join("\n", ReadLinesShared(partialLogPath));
                TestAssert.True(partialLogText.Contains("库日期修复单文件失败"), "单文件失败记录告警日志");
                TestAssert.True(partialLogText.Contains("检查 2 个文件，修复 1 个，失败 1 个"), "单文件失败后汇总行准确统计失败数");

                // 3b. 直接验证执行器中途目录枚举异常时返回 Completed=false 并记录告警
                int enumCallCount = 0;
                LibraryDateRepairSummary midCrashSummary = LibraryDateRepairer.RepairLibrary(
                    partialLib,
                    Directory.Exists,
                    d =>
                    {
                        enumCallCount++;
                        if (enumCallCount >= 2)
                        {
                            throw new IOException("模拟中途盘符断开");
                        }

                        return Directory.EnumerateDirectories(d, "*", SearchOption.TopDirectoryOnly);
                    },
                    d => Directory.EnumerateFiles(d, "*", SearchOption.TopDirectoryOnly),
                    File.GetAttributes,
                    File.GetLastWriteTime,
                    File.SetLastWriteTime,
                    File.SetCreationTime);
                TestAssert.False(midCrashSummary.Completed, "目录枚举中途抛异常时执行器返回 Completed=false");
                string midCrashLogText = string.Join("\n", ReadLinesShared(partialLogPath));
                TestAssert.True(midCrashLogText.Contains("库日期一次性修复中途异常"), "中途异常向 agent.log 写入重试保留标志告警");

                // 4. AgentServiceHost 启动集成：中途异常不置标志且下次启动重试；正常完成后写 true 且后续启动不再重复跑
                string hostLib = Path.Combine(tempDir, "HostRepairLib");
                string hostCfgDir = Path.Combine(hostLib, "_Config");
                string hostMonthDir = Path.Combine(hostLib, "生物", "2026-11");
                Directory.CreateDirectory(hostCfgDir);
                Directory.CreateDirectory(hostMonthDir);

                string hostSlide = Path.Combine(hostMonthDir, "1112_遗传规律.pptx");
                WriteDummyFile(hostSlide, 512, 0x81);
                File.SetLastWriteTime(hostSlide, wrongStamp);

                string legacyHostCfgPath = Path.Combine(hostCfgDir, "config.json");
                string legacyHostJson = "{\n  \"LibraryRoot\": \"" + hostLib.Replace("\\", "\\\\") + "\"\n}";
                File.WriteAllText(legacyHostCfgPath, legacyHostJson, new UTF8Encoding(false));

                // 4a. 模拟扫描中途异常（Completed=false）-> 保持 LibraryDateRepairDone=false
                using (var abortHost = new AgentServiceHost(
                    hostLib,
                    null,
                    null,
                    null,
                    new AgentServiceHost.HostTestOverrides
                    {
                        UserFolderRootsOverride = new UserFolderSweeper.ScanRootEntry[0],
                        DriveSweepRootsOverride = new string[0],
                        UseExplicitDiscoveryOverrides = true,
                        DocumentsPathOverride = Path.Combine(tempDir, "MissingDocs"),
                        WeChatIniPathOverride = Path.Combine(tempDir, "missing_wx.ini"),
                        QqUserDataIniPathOverride = Path.Combine(tempDir, "missing_qq.ini"),
                        FixedDriveRootsOverride = new string[0],
                        RecentDirOverride = Path.Combine(tempDir, "MissingRecent"),
                        RemovableDriveScannerOverride = () => new char[0],
                        LibraryDateRepairRunnerOverride = _ => new LibraryDateRepairSummary { Completed = false }
                    }))
                {
                    abortHost.Start();
                    TestAssert.True(abortHost.IsInitialized, "修复扫描异常时服务宿主不崩溃仍正常就绪");
                }

                ConfigLoadResult afterAbortCfg = ConfigManager.LoadOrCreateDefaults(hostCfgDir);
                TestAssert.False(afterAbortCfg.Config.LibraryDateRepairDone, "修复中途未完成时 LibraryDateRepairDone 保持 false 以备下次重试");
                TestAssert.Equal(wrongStamp, File.GetLastWriteTime(hostSlide), "中途未完成时目标文件尚未被修改");

                // 4b. 下次启动重试：真执行修复，同步在监听之前完成并持久化 LibraryDateRepairDone=true
                using (var repairHost = new AgentServiceHost(
                    hostLib,
                    null,
                    null,
                    null,
                    new AgentServiceHost.HostTestOverrides
                    {
                        UserFolderRootsOverride = new UserFolderSweeper.ScanRootEntry[0],
                        DriveSweepRootsOverride = new string[0],
                        UseExplicitDiscoveryOverrides = true,
                        DocumentsPathOverride = Path.Combine(tempDir, "MissingDocs"),
                        WeChatIniPathOverride = Path.Combine(tempDir, "missing_wx.ini"),
                        QqUserDataIniPathOverride = Path.Combine(tempDir, "missing_qq.ini"),
                        FixedDriveRootsOverride = new string[0],
                        RecentDirOverride = Path.Combine(tempDir, "MissingRecent"),
                        RemovableDriveScannerOverride = () => new char[0]
                    }))
                {
                    repairHost.Start();
                    TestAssert.True(repairHost.IsInitialized, "下次启动重试初始化成功");
                }

                TestAssert.Equal(
                    new DateTime(2026, 11, 12, 0, 0, 0, DateTimeKind.Local),
                    File.GetLastWriteTime(hostSlide),
                    "重试启动后错位课件被改回编码日期 2026-11-12 00:00");

                ConfigLoadResult afterDoneCfg = ConfigManager.LoadOrCreateDefaults(hostCfgDir);
                TestAssert.True(afterDoneCfg.Config.LibraryDateRepairDone, "正常跑完后 config.json 自动置 LibraryDateRepairDone=true");

                string hostLogPath = Path.Combine(hostCfgDir, "agent.log");
                string hostLogAfterRun2 = string.Join("\n", ReadLinesShared(hostLogPath));
                int run2StartIdx = hostLogAfterRun2.LastIndexOf("SlideKeeper 后台服务初始化启动:", StringComparison.Ordinal);
                int repairIdx = run2StartIdx >= 0
                    ? hostLogAfterRun2.IndexOf("库日期一次性修复完成:", run2StartIdx, StringComparison.Ordinal)
                    : -1;
                int readyIdx = run2StartIdx >= 0
                    ? hostLogAfterRun2.IndexOf("SlideKeeper 后台所有监听服务已就绪", run2StartIdx, StringComparison.Ordinal)
                    : -1;
                int mountIdx = run2StartIdx >= 0
                    ? hostLogAfterRun2.IndexOf("=== 本次启动挂载的监控/扫描路径 ===", run2StartIdx, StringComparison.Ordinal)
                    : -1;
                TestAssert.True(
                    run2StartIdx >= 0 && repairIdx > run2StartIdx && readyIdx > repairIdx && mountIdx > readyIdx,
                    "库日期修复日志严格出现在本次启动所有监听与扫描服务就绪之前");

                // 4c. 第三次启动：标志已为 true，不再重复扫描写汇总日志
                using (var skipHost = new AgentServiceHost(
                    hostLib,
                    null,
                    null,
                    null,
                    new AgentServiceHost.HostTestOverrides
                    {
                        UserFolderRootsOverride = new UserFolderSweeper.ScanRootEntry[0],
                        DriveSweepRootsOverride = new string[0],
                        UseExplicitDiscoveryOverrides = true,
                        DocumentsPathOverride = Path.Combine(tempDir, "MissingDocs"),
                        WeChatIniPathOverride = Path.Combine(tempDir, "missing_wx.ini"),
                        QqUserDataIniPathOverride = Path.Combine(tempDir, "missing_qq.ini"),
                        FixedDriveRootsOverride = new string[0],
                        RecentDirOverride = Path.Combine(tempDir, "MissingRecent"),
                        RemovableDriveScannerOverride = () => new char[0],
                        LibraryDateRepairRunnerOverride = _ =>
                        {
                            throw new InvalidOperationException("LibraryDateRepairDone=true 时不应再次执行修复器");
                        }
                    }))
                {
                    skipHost.Start();
                    TestAssert.True(skipHost.IsInitialized, "LibraryDateRepairDone=true 时第三次启动正常就绪且跳过修复扫描");
                }

                string hostLogAfterRun3 = string.Join("\n", ReadLinesShared(hostLogPath));
                int firstRepairSummary = hostLogAfterRun3.IndexOf("库日期一次性修复完成:", StringComparison.Ordinal);
                int secondRepairSummary = firstRepairSummary >= 0
                    ? hostLogAfterRun3.IndexOf("库日期一次性修复完成:", firstRepairSummary + 1, StringComparison.Ordinal)
                    : -1;
                TestAssert.True(firstRepairSummary >= 0 && secondRepairSummary < 0, "LibraryDateRepairDone=true 后再次启动不重复执行修复也不多写汇总日志");
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test14_V16PartAIndexSyncAnd1MbCopyBuffer()
        {
            string tempDir = CreateTempSubDir("agent_test14_v16_parta");
            try
            {
                string libRoot = Path.Combine(tempDir, "Library");
                string cfgDir = Path.Combine(libRoot, "_Config");
                string srcDir = Path.Combine(tempDir, "Incoming");
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(srcDir);
                AgentLog.Configure(Path.Combine(cfgDir, "agent.log"));

                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(cfgDir);
                loaded.Config.LibraryRoot = libRoot;

                // 1. FileCopyHelper 升级为 1MB 缓冲并校验多块大文件拷贝
                TestAssert.Equal(1024 * 1024, FileCopyHelper.CopyBufferSize, "FileCopyHelper.CopyBufferSize 升级为 1MB (1048576)");
                string bigSrc = Path.Combine(srcDir, "1120_导数专题.pptx");
                string bigDest = Path.Combine(srcDir, "copy_check.pptx");
                WritePatternFile(bigSrc, 1536 * 1024 + 77);
                var oldFileTime = new DateTime(2026, 11, 20, 9, 30, 0, DateTimeKind.Local);
                var archiveNow = new DateTime(2026, 12, 1, 19, 25, 0, DateTimeKind.Local);
                File.SetLastWriteTime(bigSrc, oldFileTime);

                TestAssert.True(FileCopyHelper.CopyToDestination(bigSrc, bigDest), "1.5MB+ 文件 FileCopyHelper 拷贝成功");
                TestAssert.True(FilesEqualStreaming(bigSrc, bigDest), "1.5MB+ 文件 FileCopyHelper 拷贝字节完全一致");

                // 2. SerialMoveQueue 归档成功后直接写入 _Config/library-index.json 且记录入库时间 archivedAt
                using (var queue = new SerialMoveQueue(
                    path => FileSafetyHelper.WaitStable(path, 2, 10),
                    FileSafetyHelper.IsFileLocked,
                    () => archiveNow,
                    null))
                {
                    queue.Configure(loaded.Config, loaded.Rules, loaded.Schedule);
                    queue.Start();
                    TestAssert.True(queue.MoveToLibrary(bigSrc), "大文件入队归档移动成功");
                    TestAssert.True(queue.WaitForIdle(5000), "SerialMoveQueue 在超时内处理完成");
                }

                string expectedDest = Path.Combine(libRoot, "数学", "2026-11", "1120_导数专题.pptx");
                TestAssert.True(File.Exists(expectedDest), "归档目标文件已落盘");
                List<SlideItem> indexed = LibraryIndexManager.TryLoadSlideItems(libRoot, loaded.Config);
                TestAssert.True(indexed != null, "SerialMoveQueue 归档后已同步生成 _Config/library-index.json");
                TestAssert.Equal(1, indexed.Count, "索引记录包含 1 条新归档课件");
                TestAssert.Equal(expectedDest, indexed[0].FullPath, "索引路径与归档目标一致");
                TestAssert.Equal("数学", indexed[0].Subject, "索引学科为数学");
                TestAssert.Equal(oldFileTime.Date, indexed[0].FileTime.Date, "文件修改时间保留原课件日期 2026-11-20");
                TestAssert.Equal(archiveNow, indexed[0].ArchivedAt, "索引入库时间 archivedAt 准确记录本次归档时间 2026-12-01");
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test15_V16PartBDesktopSweepBalloonAndWatcherGuard()
        {
            string tempDir = CreateTempSubDir("agent_test15_v16_partb");
            try
            {
                TestAssert.Equal("桌面上的课件已自动收进课件库", DesktopSweeper.DesktopSweepBalloonMessage, "桌面首次收走托盘气泡文案精确匹配");

                string libRoot = Path.Combine(tempDir, "Library");
                string cfgDir = Path.Combine(libRoot, "_Config");
                string desktopDir = Path.Combine(tempDir, "Desktop");
                string downloadsDir = Path.Combine(tempDir, "Downloads");
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(desktopDir);
                Directory.CreateDirectory(downloadsDir);
                AgentLog.Configure(Path.Combine(cfgDir, "agent.log"));

                // 1. DesktopSweeper 手动 SweepNow 不触发 24h 自动提示；SweepScheduled 到期收走才触发
                var fixedNow = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Local);
                string freshSlide = Path.Combine(desktopDir, "刚放桌面_数学.pptx");
                string oldSlide = Path.Combine(desktopDir, "昨天桌面_物理.pptx");
                WriteDummyFile(freshSlide, 1024, 0x11);
                WriteDummyFile(oldSlide, 1024, 0x22);
                File.SetLastWriteTime(freshSlide, fixedNow.AddHours(-1));
                File.SetLastWriteTime(oldSlide, fixedNow.AddHours(-26));

                var unitCfg = new AppConfig
                {
                    LibraryRoot = libRoot,
                    DesktopDelayHours = 24,
                    DesktopDailySweepTime = "17:30",
                    LibraryDateRepairDone = true
                };
                ConfigManager.SaveAppConfig(cfgDir, unitCfg);

                int unitAutoNotifyCount = 0;
                using (var unitSweeper = new DesktopSweeper(
                    unitCfg,
                    path => true,
                    () => fixedNow,
                    new[] { desktopDir },
                    () => { unitAutoNotifyCount++; }))
                {
                    int manualCount = unitSweeper.SweepNow();
                    TestAssert.Equal(2, manualCount, "手动 SweepNow 忽略延时收走 2 份桌面文件");
                    TestAssert.Equal(0, unitAutoNotifyCount, "手动 SweepNow 不触发 24 小时自动收走提示");

                    // 仅保留 freshSlide（1h 前）进行定时巡检：不满足 24h 规则也不触发
                    File.Delete(oldSlide);
                    int earlySched = unitSweeper.SweepScheduled();
                    TestAssert.Equal(0, earlySched, "未满 24 小时且未到收口时间时定时巡检不收走");
                    TestAssert.Equal(0, unitAutoNotifyCount, "未收走文件时不触发提示");
                }

                // 2. AgentServiceHost 端到端：首次因 24h 规则收走发气泡并持久化 DesktopSweepNotified=true，再次收走和重启均不再提示
                string oldSlideHost1 = Path.Combine(desktopDir, "超24小时_化学.pptx");
                WriteDummyFile(oldSlideHost1, 1024, 0x33);
                File.SetLastWriteTime(oldSlideHost1, fixedNow.AddHours(-30));

                var notifications = new List<string>();
                var desktopMoved = new List<string>();
                using (var host1 = new AgentServiceHost(
                    libRoot,
                    null,
                    null,
                    null,
                    new AgentServiceHost.HostTestOverrides
                    {
                        UserFolderRootsOverride = new UserFolderSweeper.ScanRootEntry[0],
                        DriveSweepRootsOverride = new string[0],
                        RecentDirOverride = Path.Combine(tempDir, "MissingRecent"),
                        RemovableDriveScannerOverride = () => new char[0],
                        LibraryDateRepairRunnerOverride = _ => new LibraryDateRepairSummary { Completed = true },
                        DesktopDirectoriesOverride = new[] { desktopDir },
                        DesktopEnqueueOverride = p => { desktopMoved.Add(p); File.Delete(p); return true; },
                        NowProviderOverride = () => fixedNow
                    }))
                {
                    host1.BalloonNotificationRequested += (title, msg) => notifications.Add(msg);
                    host1.Start();
                    TestAssert.True(host1.IsInitialized, "AgentServiceHost 初始化完成");

                    int swept1 = host1.SweepDesktopScheduledNowForTest();
                    TestAssert.Equal(1, swept1, "首次 24h 定时巡检收走 1 份桌面课件");
                    TestAssert.Equal(1, notifications.Count, "首次因 24h 规则收走触发 1 次托盘气泡");
                    TestAssert.Equal("桌面上的课件已自动收进课件库", notifications[0], "气泡提示文案准确");

                    ConfigLoadResult persisted = ConfigManager.LoadOrCreateDefaults(cfgDir);
                    TestAssert.True(persisted.Config.DesktopSweepNotified, "触发气泡后 config.json 已持久化 DesktopSweepNotified=true");

                    string oldSlideHost2 = Path.Combine(desktopDir, "超24小时_生物.pptx");
                    WriteDummyFile(oldSlideHost2, 1024, 0x44);
                    File.SetLastWriteTime(oldSlideHost2, fixedNow.AddHours(-30));
                    int swept2 = host1.SweepDesktopScheduledNowForTest();
                    TestAssert.Equal(1, swept2, "第二次 24h 定时巡检继续正常收走第 2 份");
                    TestAssert.Equal(1, notifications.Count, "同一会话第二次收走不再重复弹气泡");
                }

                // 重启新 Host 验证持久化后仍只提示一次
                string oldSlideHost3 = Path.Combine(desktopDir, "超24小时_历史.pptx");
                WriteDummyFile(oldSlideHost3, 1024, 0x55);
                File.SetLastWriteTime(oldSlideHost3, fixedNow.AddHours(-30));
                using (var host2 = new AgentServiceHost(
                    libRoot,
                    null,
                    null,
                    null,
                    new AgentServiceHost.HostTestOverrides
                    {
                        UserFolderRootsOverride = new UserFolderSweeper.ScanRootEntry[0],
                        DriveSweepRootsOverride = new string[0],
                        RecentDirOverride = Path.Combine(tempDir, "MissingRecent"),
                        RemovableDriveScannerOverride = () => new char[0],
                        LibraryDateRepairRunnerOverride = _ => new LibraryDateRepairSummary { Completed = true },
                        DesktopDirectoriesOverride = new[] { desktopDir },
                        DesktopEnqueueOverride = p => { File.Delete(p); return true; },
                        NowProviderOverride = () => fixedNow
                    }))
                {
                    host2.BalloonNotificationRequested += (title, msg) => notifications.Add(msg);
                    host2.Start();
                    int swept3 = host2.SweepDesktopScheduledNowForTest();
                    TestAssert.Equal(1, swept3, "重启后仍正常收走过期桌面课件");
                    TestAssert.Equal(1, notifications.Count, "DesktopSweepNotified=true 后重启不再弹出气泡");
                }

                // 3. UserFolderSweeper 区分「下载」与超 24h「桌面」回调；QqFolderWatcher 拦截库内自归档路径防循环
                string dlFile = Path.Combine(downloadsDir, "下载课件.pptx");
                WriteDummyFile(dlFile, 512, 0x66);
                File.SetLastWriteTime(dlFile, fixedNow.AddHours(-48));
                int ufDesktopTriggerCount = 0;
                string fakeAppDir = Path.Combine(tempDir, "AppBin");
                Directory.CreateDirectory(fakeAppDir);

                using (var ufSweeper = new UserFolderSweeper(
                    unitCfg,
                    p => true,
                    new[] { new UserFolderSweeper.ScanRootEntry { Label = "下载", Path = downloadsDir } },
                    fakeAppDir,
                    null,
                    null,
                    UserFolderSweeper.MaxDepth,
                    UserFolderSweeper.MaxVisitedEntries,
                    UserFolderSweeper.MaxEnqueuedCandidates,
                    () => fixedNow,
                    () => { ufDesktopTriggerCount++; }))
                {
                    TestAssert.Equal(1, ufSweeper.SweepNow(), "下载目录补扫入队 1 份");
                    TestAssert.Equal(0, ufDesktopTriggerCount, "下载目录文件不触发桌面收走提示");
                }

                string ufOldDesktopSlide = Path.Combine(desktopDir, "补扫_超24h.pptx");
                WriteDummyFile(ufOldDesktopSlide, 512, 0x77);
                File.SetLastWriteTime(ufOldDesktopSlide, fixedNow.AddHours(-30));
                using (var ufDesktopSweeper = new UserFolderSweeper(
                    unitCfg,
                    p => true,
                    new[] { new UserFolderSweeper.ScanRootEntry { Label = "桌面", Path = desktopDir } },
                    fakeAppDir,
                    null,
                    null,
                    UserFolderSweeper.MaxDepth,
                    UserFolderSweeper.MaxVisitedEntries,
                    UserFolderSweeper.MaxEnqueuedCandidates,
                    () => fixedNow,
                    () => { ufDesktopTriggerCount++; }))
                {
                    TestAssert.True(ufDesktopSweeper.SweepNow() >= 1, "桌面补扫入队超 24h 文件");
                    TestAssert.True(ufDesktopTriggerCount >= 1, "UserFolderSweeper 收走超 24h 桌面文件时同步触发提示回调");
                }

                using (var watcher = new QqFolderWatcher(unitCfg, p => true))
                {
                    string insideLibFile = Path.Combine(libRoot, "数学", "2026-12", "1201_导数.pptx");
                    TestAssert.False(watcher.RecordCandidateForDebounce(insideLibFile, fixedNow), "QqFolderWatcher 忽略 LibraryRoot 内部路径，防止自归档二次循环");
                }
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static bool ByteArraysEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length)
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

        private static void TryApplyHiddenAttribute(string dirPath)
        {
            try
            {
                FileAttributes attrs = File.GetAttributes(dirPath);
                File.SetAttributes(dirPath, attrs | FileAttributes.Hidden);
            }
            catch
            {
                // 忽略不支持 Hidden 属性设置的文件系统
            }
        }

        private static bool TryCreateDirectorySymlink(string linkPath, string targetPath)
        {
            try
            {
                if (Environment.OSVersion.Platform == PlatformID.Unix)
                {
                    var psi = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "/bin/ln",
                        Arguments = "-s \"" + targetPath + "\" \"" + linkPath + "\"",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using (var proc = System.Diagnostics.Process.Start(psi))
                    {
                        if (proc != null)
                        {
                            proc.WaitForExit(3000);
                            return proc.ExitCode == 0 && Directory.Exists(linkPath);
                        }
                    }
                }
            }
            catch
            {
                // 构造符号链接失败忽略
            }

            return false;
        }

        private static void Test16_V16PartCPreviewConfirmContentAndDedup()
        {
            string tempDir = CreateTempSubDir("v16_partc");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string cfgDir = Path.Combine(libRoot, "_Config");
                string driveRoot = Path.Combine(tempDir, "DriveD");
                string dropDir = Path.Combine(tempDir, "Drop");
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(driveRoot);
                Directory.CreateDirectory(dropDir);

                AgentLog.Configure(Path.Combine(cfgDir, "agent.log"));
                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(cfgDir);
                loaded.Config.LibraryRoot = libRoot;
                loaded.Config.EnableDriveSweep = true;
                loaded.Config.DriveSweepConfirmed = false;
                ConfigManager.SaveAppConfig(cfgDir, loaded.Config);

                // 1. DriveSweeper 默认未确认时：仅写预览不入队，护栏仍生效（正文不越界用于全盘）
                string driveMath = Path.Combine(driveRoot, "椭圆与双曲线专题.pptx");
                string driveUnclassifiedWithPhysicsBody = Path.Combine(driveRoot, "材料01.pptx");
                WriteDummyFile(driveMath, 2048, 0x31);
                CreateTestZipSlide(
                    driveUnclassifiedWithPhysicsBody,
                    "ppt/slides/slide1.xml",
                    "<p:sld xmlns:p=\"urn:p\" xmlns:a=\"urn:a\"><a:t>牛顿第二定律物理实验</a:t></p:sld>");

                int enqueueCalls = 0;
                int previewEvents = 0;
                using (var previewSweeper = new DriveSweeper(
                    loaded.Config,
                    p =>
                    {
                        enqueueCalls++;
                        return true;
                    },
                    new[] { driveRoot },
                    Path.Combine(tempDir, "App"),
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    DriveSweeper.MaxDepth,
                    DriveSweeper.MaxVisitedEntries,
                    DriveSweeper.MaxEnqueuedCandidates,
                    () => new ClassifierEngine(loaded.Rules, null)))
                {
                    previewSweeper.PreviewGenerated += _ => previewEvents++;
                    UserFolderSweeper.SweepSummary pvSummary = previewSweeper.SweepWithSummary();
                    TestAssert.Equal(0, enqueueCalls, "DriveSweepConfirmed=false 时绝不调用 EnqueueMove");
                    TestAssert.Equal(0, pvSummary.TotalEnqueuedFiles, "预览模式 TotalEnqueuedFiles == 0");
                    TestAssert.Equal(1, pvSummary.TotalPreviewCandidates, "仅文件名分类命中的数学课件进入待确认预览");
                    TestAssert.Equal(1, pvSummary.TotalSkippedUnclassifiedFiles, "全盘护栏仍跳过仅正文含物理词的无特征名文件");
                    TestAssert.Equal(1, previewEvents, "预览生成触发 1 次 PreviewGenerated 通知");
                }

                DriveSweepPreviewDocument previewDoc = DriveSweepPreviewManager.TryLoadPreview(libRoot);
                TestAssert.True(previewDoc != null && previewDoc.Items.Count == 1, "已落盘 _Config/drive-sweep-preview.json 含 1 项待确认");
                TestAssert.Equal(Path.GetFullPath(driveMath), Path.GetFullPath(previewDoc.Items[0].SourcePath), "预览条目路径准确");

                // 2. SerialMoveQueue 正文兜底归档 + 同内容不同名 Move/Copy 去重 + 同大小不同内容 _2 重命名 + 操作日志
                DateTime fixedNow = new DateTime(2026, 12, 1, 14, 0, 0);
                using (var queue = new SerialMoveQueue(
                    path => FileSafetyHelper.WaitStable(path, 2, 10),
                    FileSafetyHelper.IsFileLocked,
                    () => fixedNow,
                    null))
                {
                    queue.Configure(loaded.Config, loaded.Rules, loaded.Schedule);
                    queue.Start();

                    // 2a. Move：无特征文件名 PPTX 正文含「氧化还原」-> 归入化学并写入 operation-log.json
                    string unclassContentSlide = Path.Combine(dropDir, "扫码讲义A.pptx");
                    CreateTestZipSlide(
                        unclassContentSlide,
                        "ppt/slides/slide1.xml",
                        "<p:sld xmlns:p=\"urn:p\" xmlns:a=\"urn:a\"><a:t>高二氧化还原反应配平专练</a:t></p:sld>");
                    DateTime stamp = new DateTime(2026, 11, 25, 9, 0, 0);
                    File.SetLastWriteTime(unclassContentSlide, stamp);

                    // 2b. Move：同内容不同名应去重删源；Copy：同内容不同名应跳过复制并保留源
                    byte[] payload1 = new byte[160 * 1024];
                    for (int i = 0; i < payload1.Length; i++)
                    {
                        payload1[i] = (byte)(i * 13 + 3);
                    }

                    byte[] payload2 = (byte[])payload1.Clone();
                    payload2[payload2.Length - 20] ^= 0xFF; // 同大小但尾部 64KB 不同

                    string origMath = Path.Combine(dropDir, "导数复习.pptx");
                    string dupMoveSrc = Path.Combine(dropDir, "导数复习_改名备份.pptx");
                    string dupCopySrc = Path.Combine(dropDir, "数学导数副本.pptx");
                    string diffContentSameName = Path.Combine(dropDir, "DiffSub", "导数复习.pptx");
                    Directory.CreateDirectory(Path.GetDirectoryName(diffContentSameName));

                    File.WriteAllBytes(origMath, payload1);
                    File.WriteAllBytes(dupMoveSrc, payload1);
                    File.WriteAllBytes(dupCopySrc, payload1);
                    File.WriteAllBytes(diffContentSameName, payload2);
                    File.SetLastWriteTime(origMath, stamp);
                    File.SetLastWriteTime(dupMoveSrc, stamp);
                    File.SetLastWriteTime(dupCopySrc, stamp);
                    File.SetLastWriteTime(diffContentSameName, stamp);

                    TestAssert.True(queue.MoveToLibrary(unclassContentSlide), "正文兜底课件入队成功");
                    TestAssert.True(queue.WaitForIdle(5000), "处理正文兜底课件完成");
                    string expectedChemDest = Path.Combine(libRoot, "化学", "2026-11", "1125_扫码讲义A.pptx");
                    TestAssert.True(File.Exists(expectedChemDest), "无特征名课件经正文兜底正确归入 化学 目录");
                    TestAssert.True(OperationLogManager.TryPeekLatest(libRoot) != null, "Move 归档已写入 _Config/operation-log.json");

                    TestAssert.True(queue.MoveToLibrary(origMath), "原导数课件入队");
                    TestAssert.True(queue.WaitForIdle(5000), "原导数课件归档完成");

                    TestAssert.True(queue.MoveToLibrary(dupMoveSrc), "同内容不同名 Move 重复文件入队");
                    TestAssert.True(queue.WaitForIdle(5000), "Move 重复查重处理完成");
                    TestAssert.False(File.Exists(dupMoveSrc), "Move 模式同内容不同名重复源文件已被删除");
                    TestAssert.False(File.Exists(Path.Combine(libRoot, "数学", "2026-11", "1125_导数复习_改名备份.pptx")), "库内未重复写入改名副本");

                    TestAssert.True(queue.CopyToLibrary(dupCopySrc, UsbRecentCapturer.UsbMaxFileSizeMB), "同内容不同名 Copy 重复文件入队");
                    TestAssert.True(queue.WaitForIdle(5000), "Copy 重复查重处理完成");
                    TestAssert.True(File.Exists(dupCopySrc), "Copy 模式跳过重复且保留 U 盘源文件");
                    TestAssert.False(File.Exists(Path.Combine(libRoot, "数学", "2026-11", "1125_数学导数副本.pptx")), "Copy 模式跳过后未在库内复制冗余文件");

                    TestAssert.True(queue.MoveToLibrary(diffContentSameName), "同名同大小不同内容课件入队");
                    TestAssert.True(queue.WaitForIdle(5000), "同名同大小不同内容处理完成");
                    TestAssert.True(File.Exists(Path.Combine(libRoot, "数学", "2026-11", "1125_导数复习_2.pptx")), "同名同大小但内容不同自动重命名为 _2 且不覆盖原文件");
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test17_V16AddendumAgentInitCallbackAndSingleLineWarn()
        {
            string tempDir = CreateTempSubDir("v16_addendum_agent");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string cfgDir = Path.Combine(libRoot, "_Config");
                Directory.CreateDirectory(cfgDir);

                var upgradedConfig = new AppConfig
                {
                    LibraryRoot = libRoot,
                    FirstRunCompleted = true,
                    AutoStartEnabled = false,
                    DriveSweepConfirmed = true
                };
                TestAssert.True(ConfigManager.SaveAppConfig(cfgDir, upgradedConfig), "预置换版保留的 _Config/config.json 成功");

                AppConfig receivedCfg = null;
                string receivedCfgDir = null;
                int callbackCount = 0;

                var overrides = new AgentServiceHost.HostTestOverrides
                {
                    UserFolderRootsOverride = new UserFolderSweeper.ScanRootEntry[0],
                    DriveSweepRootsOverride = new string[0],
                    UseExplicitDiscoveryOverrides = true,
                    DocumentsPathOverride = Path.Combine(tempDir, "MissingDocs"),
                    WeChatIniPathOverride = Path.Combine(tempDir, "MissingWeChat.ini"),
                    QqUserDataIniPathOverride = Path.Combine(tempDir, "MissingQq.ini"),
                    FixedDriveRootsOverride = new string[0],
                    RecentDirOverride = Path.Combine(tempDir, "MissingRecent"),
                    RemovableDriveScannerOverride = () => new char[0],
                    DesktopDirectoriesOverride = new string[0],
                    LibraryDateRepairRunnerOverride = _ => new LibraryDateRepairSummary { Completed = true }
                };

                using (var host = new AgentServiceHost(
                    libRoot,
                    (cfg, dir) =>
                    {
                        callbackCount++;
                        receivedCfg = cfg;
                        receivedCfgDir = dir;
                    },
                    null,
                    null,
                    overrides))
                {
                    host.Start();
                    TestAssert.True(host.IsInitialized, "换版重启 AgentServiceHost 初始化成功");
                }

                TestAssert.Equal(1, callbackCount, "Agent 启动就绪回调仅执行一次");
                TestAssert.Equal(cfgDir, receivedCfgDir, "回调收到课件库 _Config 目录");
                TestAssert.True(receivedCfg != null && receivedCfg.FirstRunCompleted, "回调透传保留的 FirstRunCompleted=true");
                TestAssert.True(receivedCfg != null && !receivedCfg.AutoStartEnabled, "回调透传保留的 AutoStartEnabled=false");

                string logPath = Path.Combine(cfgDir, "agent.log");
                AgentLog.Configure(logPath);
                AgentLog.Warn("启动自愈更新桌面快捷方式失败 (C:\\Users\\Demo\\Desktop\\课件管家.lnk): 拒绝访问\r\n详细信息");
                AgentLog.Info("已清除旧版桌面快捷方式: C:\\Users\\Demo\\Desktop\\" + ShortcutHelper.LegacyShortcutFileName);
                string logRaw = File.ReadAllText(logPath, new UTF8Encoding(false));
                int warnLineCount = 0;
                int legacyInfoCount = 0;
                foreach (string line in ReadLinesShared(logPath))
                {
                    if (line.Contains("[WARN]") && line.Contains("启动自愈更新桌面快捷方式失败"))
                    {
                        warnLineCount++;
                    }
                    else if (line.Contains("[INFO]") && line.Contains("SlideKeeper.lnk"))
                    {
                        legacyInfoCount++;
                    }
                }

                TestAssert.Equal("课件管家.lnk", ShortcutHelper.ShortcutFileName, "Agent 侧可见快捷方式名常量已更新为 课件管家.lnk");
                TestAssert.Equal(1, warnLineCount, "AgentLog.Warn 将自愈失败格式化为 agent.log 单行 Warn");
                TestAssert.Equal(1, legacyInfoCount, "AgentLog.Info 正确记录旧名 SlideKeeper.lnk 清理单行日志");
                TestAssert.True(logRaw.Contains("课件管家.lnk") && logRaw.Contains("拒绝访问  详细信息"), "自愈异常中的新文件名与换行折行保留完整");
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test18_V161DesktopGateChatCopyAndUndoExemption()
        {
            string tempDir = CreateTempSubDir("v161_agent");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string cfgDir = Path.Combine(libRoot, "_Config");
                string desktopDir = Path.Combine(tempDir, "Desktop");
                string commonDesktopDir = Path.Combine(tempDir, "CommonDesktop");
                string userProfileDir = Path.Combine(tempDir, "Profile");
                string downloadsDir = Path.Combine(userProfileDir, "Downloads");
                string docsDir = Path.Combine(tempDir, "Documents");
                string qqRecvDir = Path.Combine(docsDir, "Tencent Files", "10001", "FileRecv");
                string weChatRecvDir = Path.Combine(docsDir, "WeChat Files", "wx_u1", "FileStorage", "File", "2026-12");
                string weChatRootDir = Path.Combine(docsDir, "WeChat Files", "wx_u1", "FileStorage", "File");
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(desktopDir);
                Directory.CreateDirectory(commonDesktopDir);
                Directory.CreateDirectory(downloadsDir);
                Directory.CreateDirectory(qqRecvDir);
                Directory.CreateDirectory(weChatRecvDir);

                string logPath = Path.Combine(cfgDir, "agent.log");
                AgentLog.Configure(logPath);

                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(cfgDir);
                loaded.Config.LibraryRoot = libRoot;
                loaded.Config.DesktopDelayHours = 24;
                loaded.Config.DesktopDailySweepTime = "17:30";
                loaded.Config.DriveSweepConfirmed = true;
                ConfigManager.SaveAppConfig(cfgDir, loaded.Config);

                // 1. 修复 1：UserFolderSweeper 桌面/公共桌面 24h + 当日收口门槛；下载根新文件不受限
                DateTime morningNow = new DateTime(2026, 12, 1, 10, 0, 0);
                DateTime closeoutNow = new DateTime(2026, 12, 1, 18, 10, 0);
                string deskFresh = Path.Combine(desktopDir, "刚放桌面_数学.pptx");
                string deskOld = Path.Combine(desktopDir, "超时桌面_物理.pptx");
                string commonFresh = Path.Combine(commonDesktopDir, "公共桌面_近1小时.pptx");
                string dlFresh = Path.Combine(downloadsDir, "刚下载_化学.pptx");
                WriteDummyFile(deskFresh, 512, 0x11);
                WriteDummyFile(deskOld, 512, 0x12);
                WriteDummyFile(commonFresh, 512, 0x13);
                WriteDummyFile(dlFresh, 512, 0x14);
                File.SetLastWriteTime(deskFresh, morningNow.AddHours(-1));
                File.SetLastWriteTime(deskOld, morningNow.AddHours(-25));
                File.SetLastWriteTime(commonFresh, morningNow.AddHours(-1));
                File.SetLastWriteTime(dlFresh, morningNow.AddHours(-1));

                var gateEnqueued = new List<string>();
                Func<Environment.SpecialFolder, string> folderProvider = folder =>
                {
                    switch (folder)
                    {
                        case Environment.SpecialFolder.Desktop: return desktopDir;
                        case Environment.SpecialFolder.CommonDesktopDirectory: return commonDesktopDir;
                        case Environment.SpecialFolder.UserProfile: return userProfileDir;
                        case Environment.SpecialFolder.MyDocuments: return docsDir;
                        default: return string.Empty;
                    }
                };

                using (var gateSweeper = new UserFolderSweeper(
                    loaded.Config,
                    p => { gateEnqueued.Add(p); return true; },
                    null,
                    Path.Combine(tempDir, "AppDir"),
                    folderProvider,
                    null,
                    UserFolderSweeper.MaxDepth,
                    UserFolderSweeper.MaxVisitedEntries,
                    UserFolderSweeper.MaxEnqueuedCandidates,
                    () => morningNow,
                    null,
                    null))
                {
                    int cnt = gateSweeper.SweepNow();
                    TestAssert.Equal(2, cnt, "10:00 补扫仅入队超 24h 桌面文件与下载新文件共 2 份");
                    TestAssert.False(gateEnqueued.Contains(Path.GetFullPath(deskFresh)), "桌面 1 小时前新文件不入队");
                    TestAssert.False(gateEnqueued.Contains(Path.GetFullPath(commonFresh)), "公共桌面 1 小时前新文件不入队");
                    TestAssert.True(gateEnqueued.Contains(Path.GetFullPath(deskOld)), "桌面超 24h 文件正常入队");
                    TestAssert.True(gateEnqueued.Contains(Path.GetFullPath(dlFresh)), "下载根 1 小时前新文件照常入队");
                }

                // 验证每日收口（17:30 后静止超 30 分钟）：commonFresh 改为 17:20（距 18:10 为 50 分钟 > 30 分钟）
                gateEnqueued.Clear();
                File.SetLastWriteTime(commonFresh, new DateTime(2026, 12, 1, 17, 20, 0));
                File.SetLastWriteTime(deskFresh, closeoutNow.AddMinutes(-10)); // 仅静止 10 分钟不收
                using (var closeoutSweeper = new UserFolderSweeper(
                    loaded.Config,
                    p => { gateEnqueued.Add(p); return true; },
                    new[] { new UserFolderSweeper.ScanRootEntry { Label = "桌面", Path = desktopDir }, new UserFolderSweeper.ScanRootEntry { Label = "公共桌面", Path = commonDesktopDir } },
                    Path.Combine(tempDir, "AppDir"),
                    null,
                    null,
                    UserFolderSweeper.MaxDepth,
                    UserFolderSweeper.MaxVisitedEntries,
                    UserFolderSweeper.MaxEnqueuedCandidates,
                    () => closeoutNow,
                    null,
                    null))
                {
                    int closeoutCount = closeoutSweeper.SweepNow();
                    TestAssert.Equal(2, closeoutCount, "18:10 收口时段满足静止超 30 分钟的公共桌面与超 24h 桌面共 2 份入队");
                    TestAssert.True(gateEnqueued.Contains(Path.GetFullPath(commonFresh)), "公共桌面满足每日收口条件后入队");
                    TestAssert.False(gateEnqueued.Contains(Path.GetFullPath(deskFresh)), "收口时段内仅静止 10 分钟的桌面新文件仍不入队");
                }

                // 2. 修复 2：QQ/微信接收目录改 CopyToLibrary 复制留底 + 二次扫描指纹安静跳过；普通根仍走 MoveToLibrary
                string chatLib = Path.Combine(tempDir, "ChatLib");
                string chatCfgDir = Path.Combine(chatLib, "_Config");
                Directory.CreateDirectory(chatCfgDir);
                ConfigLoadResult chatCfg = ConfigManager.LoadOrCreateDefaults(chatCfgDir);
                chatCfg.Config.LibraryRoot = chatLib;
                chatCfg.Config.DesktopDelayHours = 24;
                chatCfg.Config.DriveSweepConfirmed = true;
                ConfigManager.SaveAppConfig(chatCfgDir, chatCfg.Config);

                string chatLogPath = Path.Combine(chatCfgDir, "agent.log");
                AgentLog.Configure(chatLogPath);

                string qqSlide = Path.Combine(qqRecvDir, "高二数学函数专题.pptx");
                string wxSlide = Path.Combine(weChatRecvDir, "牛顿定律精讲.pptx");
                string normalDlSlide = Path.Combine(downloadsDir, "化学反应平衡.pptx");
                string normalDocSlide = Path.Combine(docsDir, "普通文档语文古诗.pptx");
                WritePatternFile(qqSlide, 80 * 1024);
                WritePatternFile(wxSlide, 84 * 1024);
                WritePatternFile(normalDlSlide, 72 * 1024);
                WritePatternFile(normalDocSlide, 76 * 1024);
                DateTime chatStamp = new DateTime(2026, 12, 1, 9, 30, 0);
                File.SetLastWriteTime(qqSlide, chatStamp);
                File.SetLastWriteTime(wxSlide, chatStamp);
                File.SetLastWriteTime(normalDlSlide, chatStamp);
                File.SetLastWriteTime(normalDocSlide, chatStamp);
                File.SetLastWriteTime(deskOld, morningNow.AddHours(-25));
                File.SetLastWriteTime(deskFresh, morningNow.AddHours(-1));
                File.SetLastWriteTime(commonFresh, morningNow.AddHours(-1));
                File.SetLastWriteTime(dlFresh, morningNow.AddHours(-1));

                // 清理前一段测试残留的下载/桌面文件以便精确断言
                File.Delete(deskOld);
                File.Delete(deskFresh);
                File.Delete(commonFresh);
                File.Delete(dlFresh);

                using (var chatQueue = new SerialMoveQueue(
                    path => FileSafetyHelper.WaitStable(path, 2, 10),
                    FileSafetyHelper.IsFileLocked,
                    () => morningNow,
                    null))
                {
                    chatQueue.Configure(chatCfg.Config, chatCfg.Rules, chatCfg.Schedule);
                    chatQueue.Start();

                    using (var sweeper = new UserFolderSweeper(
                        chatCfg.Config,
                        chatQueue.MoveToLibrary,
                        null,
                        Path.Combine(tempDir, "AppDir"),
                        folderProvider,
                        () => new[]
                        {
                            new UserFolderSweeper.ScanRootEntry { Label = "QQ", Path = qqRecvDir },
                            new UserFolderSweeper.ScanRootEntry { Label = "微信", Path = weChatRootDir }
                        },
                        UserFolderSweeper.MaxDepth,
                        UserFolderSweeper.MaxVisitedEntries,
                        UserFolderSweeper.MaxEnqueuedCandidates,
                        () => morningNow,
                        null,
                        chatQueue.CopyToLibrary))
                    {
                        int firstSweepCount = sweeper.SweepNow();
                        TestAssert.Equal(4, firstSweepCount, "首次补扫入队 QQ + 微信 + 下载 + 普通文档共 4 份课件");
                        TestAssert.True(chatQueue.WaitForIdle(5000), "首次补扫队列全部处理完成");

                        TestAssert.True(File.Exists(qqSlide), "QQ 接收目录走 CopyToLibrary 后源文件保留在原地");
                        TestAssert.True(File.Exists(wxSlide), "微信接收目录走 CopyToLibrary 后源文件保留在原地（不被文档根误移动）");
                        TestAssert.False(File.Exists(normalDlSlide), "普通下载根仍走 MoveToLibrary，源文件已被移动");
                        TestAssert.False(File.Exists(normalDocSlide), "普通文档根仍走 MoveToLibrary，源文件已被移动");

                        string expectedQqDest = Path.Combine(chatLib, "数学", "2026-12", "1201_高二数学函数专题.pptx");
                        string expectedWxDest = Path.Combine(chatLib, "物理", "2026-12", "1201_牛顿定律精讲.pptx");
                        string expectedDlDest = Path.Combine(chatLib, "化学", "2026-12", "1201_化学反应平衡.pptx");
                        string expectedDocDest = Path.Combine(chatLib, "语文", "2026-12", "1201_普通文档语文古诗.pptx");
                        TestAssert.True(File.Exists(expectedQqDest), "QQ 课件已复制入库");
                        TestAssert.True(File.Exists(expectedWxDest), "微信课件已复制入库");
                        TestAssert.True(File.Exists(expectedDlDest), "下载课件已移动入库");
                        TestAssert.True(File.Exists(expectedDocDest), "普通文档课件已移动入库");

                        // 二次扫描同一批聊天文件：应干净跳过，不报错不刷 Copy 跳过日志、不产生 _2 副本
                        int logLinesBeforeSecond = new List<string>(ReadLinesShared(chatLogPath)).Count;
                        bool copySkipQuiet = chatQueue.CopyToLibrary(qqSlide);
                        TestAssert.True(copySkipQuiet, "CopyToLibrary 对已在库中文件直接返回 true（已处理语义）");
                        TestAssert.Equal(0, chatQueue.PendingCount, "指纹命中跳过后未进入后台工作队列等待");

                        int secondSweepCount = sweeper.SweepNow();
                        TestAssert.True(chatQueue.WaitForIdle(5000), "二次扫描等待完成");
                        TestAssert.Equal(2, secondSweepCount, "二次扫描仅遇到保留的 2 份聊天文件均返回已处理");
                        TestAssert.Equal(1, Directory.GetFiles(Path.GetDirectoryName(expectedQqDest)).Length, "二次扫描后 QQ 目标目录未产生 _2 重复文件");
                        TestAssert.Equal(1, Directory.GetFiles(Path.GetDirectoryName(expectedWxDest)).Length, "二次扫描后微信目标目录未产生 _2 重复文件");

                        List<string> logsAfterSecond = new List<string>(ReadLinesShared(chatLogPath));
                        bool hasCopyNoiseLog = false;
                        for (int i = logLinesBeforeSecond; i < logsAfterSecond.Count; i++)
                        {
                            string line = logsAfterSecond[i];
                            if (line.Contains("跳过复制") || line.Contains("高二数学函数专题") || line.Contains("牛顿定律精讲") || line.Contains("[WARN]") || line.Contains("[ERROR]"))
                            {
                                hasCopyNoiseLog = true;
                                break;
                            }
                        }

                        TestAssert.False(hasCopyNoiseLog, "二次扫描聊天重复文件安静跳过，不报错、不刷重复日志");
                    }

                    // QqFolderWatcher 走 CopyToLibrary 保留源文件
                    string qqWatcherSlide = Path.Combine(qqRecvDir, "英文语法新接收.pptx");
                    WritePatternFile(qqWatcherSlide, 88 * 1024);
                    File.SetLastWriteTime(qqWatcherSlide, chatStamp);
                    using (var watcher = new QqFolderWatcher(chatCfg.Config, chatQueue.CopyToLibrary, docsDir, () => morningNow))
                    {
                        TestAssert.True(watcher.RecordCandidateForDebounce(qqWatcherSlide, morningNow), "QqFolderWatcher 登记新文件防抖成功");
                        TestAssert.Equal(1, watcher.FlushExpiredDebounceEntries(morningNow.AddSeconds(10)), "QqFolderWatcher 到期入队 1 份");
                        TestAssert.True(chatQueue.WaitForIdle(5000), "QqFolderWatcher CopyToLibrary 处理完成");
                        TestAssert.True(File.Exists(qqWatcherSlide), "QqFolderWatcher 触发 CopyToLibrary 后源文件保留在 QQ 目录");
                        TestAssert.True(File.Exists(Path.Combine(chatLib, "英语", "2026-12", "1201_英文语法新接收.pptx")), "QqFolderWatcher 课件已复制到英语目录");
                    }

                    // 3. 修复 3：SerialMoveQueue 统一拦截撤销豁免（Move/Copy 均拦截且不写错误日志，改动后恢复收集）
                    string undoSrc = Path.Combine(downloadsDir, "撤销回吸测试_生物.pptx");
                    WritePatternFile(undoSrc, 64 * 1024);
                    File.SetLastWriteTime(undoSrc, chatStamp);
                    TestAssert.True(chatQueue.MoveToLibrary(undoSrc), "首次入队待撤销课件成功");
                    TestAssert.True(chatQueue.WaitForIdle(5000), "待撤销课件归档完成");

                    string undoDest = Path.Combine(chatLib, "生物", "2026-12", "1201_撤销回吸测试_生物.pptx");
                    TestAssert.True(File.Exists(undoDest), "待撤销课件已入库");

                    UndoArchiveResult undoResult = OperationLogManager.UndoLatestArchive(chatLib);
                    TestAssert.True(undoResult.Success, "撤销最近归档成功还原至下载目录");
                    TestAssert.True(File.Exists(undoSrc), "撤销后源文件已回到下载目录");

                    int logsBeforeExempt = new List<string>(ReadLinesShared(chatLogPath)).Count;
                    TestAssert.False(chatQueue.MoveToLibrary(undoSrc), "撤销后同路径同指纹 MoveToLibrary 被静默拦截返回 false");
                    TestAssert.False(chatQueue.CopyToLibrary(undoSrc), "撤销后同路径同指纹 CopyToLibrary 同样被静默拦截返回 false");
                    TestAssert.True(File.Exists(undoSrc), "拦截后文件原封不动保留在原位");
                    TestAssert.False(File.Exists(undoDest), "拦截后库内未重新生成归档文件");

                    List<string> logsAfterExempt = new List<string>(ReadLinesShared(chatLogPath));
                    TestAssert.Equal(logsBeforeExempt, logsAfterExempt.Count, "豁免拦截静默返回 false，不记任何错误/警告日志");

                    // 文件改动后豁免失效，恢复收集
                    byte[] modifiedPayload = new byte[68 * 1024];
                    for (int i = 0; i < modifiedPayload.Length; i++)
                    {
                        modifiedPayload[i] = (byte)(i % 241);
                    }

                    File.WriteAllBytes(undoSrc, modifiedPayload);
                    File.SetLastWriteTime(undoSrc, chatStamp.AddMinutes(5));
                    TestAssert.True(chatQueue.MoveToLibrary(undoSrc), "文件修改后豁免失效，MoveToLibrary 重新受理");
                    TestAssert.True(chatQueue.WaitForIdle(5000), "修改后文件重新归档完成");
                    TestAssert.False(File.Exists(undoSrc), "修改后文件已再次移入课件库");
                    TestAssert.True(File.Exists(undoDest), "修改后文件已重新归档至目标路径");
                    TestAssert.Equal(0, UndoExemptionManager.LoadEntries(chatLib).Count, "重新收集后旧豁免条目已被移除");

                    // 损坏 undo-exemptions.json 不影响正常收集
                    File.WriteAllText(UndoExemptionManager.GetExemptionPath(chatLib), "{broken-json", new UTF8Encoding(false));
                    string afterCorruptSlide = Path.Combine(downloadsDir, "豁免损坏后收集_地理.pptx");
                    WritePatternFile(afterCorruptSlide, 32 * 1024);
                    File.SetLastWriteTime(afterCorruptSlide, chatStamp);
                    TestAssert.True(chatQueue.MoveToLibrary(afterCorruptSlide), "豁免文件损坏时不影响正常收集入队");
                    TestAssert.True(chatQueue.WaitForIdle(5000), "豁免文件损坏后正常文件归档完成");
                    TestAssert.True(File.Exists(Path.Combine(chatLib, "地理", "2026-12", "1201_豁免损坏后收集_地理.pptx")), "豁免文件损坏时正常课件顺利归档");
                }

                // 4. 校验 AgentServiceHost 默认生产接线：QqFolderWatcher 与 UserFolderSweeper 聊天委托均指向 SerialMoveQueue.Instance.CopyToLibrary
                string wireLib = Path.Combine(tempDir, "WireLib");
                Directory.CreateDirectory(Path.Combine(wireLib, "_Config"));
                var wireCfg = ConfigManager.LoadOrCreateDefaults(Path.Combine(wireLib, "_Config"));
                wireCfg.Config.LibraryRoot = wireLib;
                wireCfg.Config.DriveSweepConfirmed = true;
                ConfigManager.SaveAppConfig(Path.Combine(wireLib, "_Config"), wireCfg.Config);

                // 注意：不能 Dispose 会停掉 SerialMoveQueue.Instance 的 Host 在前序测试之后运行；此处为最后一项测试，安全构造并校验其内部接线字段
                using (var wireHost = new AgentServiceHost(
                    wireLib,
                    null,
                    null,
                    null,
                    new AgentServiceHost.HostTestOverrides
                    {
                        UserFolderRootsOverride = new UserFolderSweeper.ScanRootEntry[0],
                        DriveSweepRootsOverride = new string[0],
                        UseExplicitDiscoveryOverrides = true,
                        DocumentsPathOverride = Path.Combine(tempDir, "MissingDocs"),
                        WeChatIniPathOverride = Path.Combine(tempDir, "MissingWx.ini"),
                        QqUserDataIniPathOverride = Path.Combine(tempDir, "MissingQq.ini"),
                        FixedDriveRootsOverride = new string[0],
                        RecentDirOverride = Path.Combine(tempDir, "MissingRecent"),
                        RemovableDriveScannerOverride = () => new char[0],
                        DesktopDirectoriesOverride = new string[0],
                        LibraryDateRepairRunnerOverride = _ => new LibraryDateRepairSummary { Completed = true }
                    }))
                {
                    wireHost.Start();
                    TestAssert.True(wireHost.IsInitialized, "默认接线校验 Host 初始化成功");

                    FieldInfo qqField = typeof(AgentServiceHost).GetField("_qqWatcher", BindingFlags.Instance | BindingFlags.NonPublic);
                    FieldInfo ufField = typeof(AgentServiceHost).GetField("_userFolderSweeper", BindingFlags.Instance | BindingFlags.NonPublic);
                    var qqWatcherObj = qqField.GetValue(wireHost) as QqFolderWatcher;
                    var ufSweeperObj = ufField.GetValue(wireHost) as UserFolderSweeper;

                    FieldInfo qqEnqueueField = typeof(QqFolderWatcher).GetField("_enqueueMoveFunc", BindingFlags.Instance | BindingFlags.NonPublic);
                    FieldInfo ufMoveField = typeof(UserFolderSweeper).GetField("_enqueueMoveFunc", BindingFlags.Instance | BindingFlags.NonPublic);
                    FieldInfo ufChatCopyField = typeof(UserFolderSweeper).GetField("_enqueueChatCopyFunc", BindingFlags.Instance | BindingFlags.NonPublic);

                    var actualQqDelegate = qqEnqueueField.GetValue(qqWatcherObj) as Func<string, bool>;
                    var actualUfMoveDelegate = ufMoveField.GetValue(ufSweeperObj) as Func<string, bool>;
                    var actualUfChatDelegate = ufChatCopyField.GetValue(ufSweeperObj) as Func<string, bool>;

                    TestAssert.True(
                        Delegate.Equals(actualQqDelegate, (Func<string, bool>)SerialMoveQueue.Instance.CopyToLibrary),
                        "AgentServiceHost 默认给 QqFolderWatcher 接线 CopyToLibrary");
                    TestAssert.True(
                        Delegate.Equals(actualUfChatDelegate, (Func<string, bool>)SerialMoveQueue.Instance.CopyToLibrary),
                        "AgentServiceHost 默认给 UserFolderSweeper 聊天根接线 CopyToLibrary");
                    TestAssert.True(
                        Delegate.Equals(actualUfMoveDelegate, (Func<string, bool>)SerialMoveQueue.Instance.MoveToLibrary),
                        "AgentServiceHost 默认给 UserFolderSweeper 普通根保留接线 MoveToLibrary");
                }
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test19_V162DriveSweeperChatExclusions()
        {
            string tempDir = CreateTempSubDir("v162_drivesweep_chat_exclude");
            try
            {
                // 1. 按目录名兜底判定：精确整名、大小写不敏感、不扩大到 msg/FileRecv/相似前缀
                TestAssert.True(DriveSweeper.IsBlacklistedDirectoryName(@"D:\WeChat Files"), "IsBlacklistedDirectoryName 命中 WeChat Files");
                TestAssert.True(DriveSweeper.IsBlacklistedDirectoryName(@"D:\sub\wechat files\"), "IsBlacklistedDirectoryName 大小写不敏感命中 wechat files");
                TestAssert.True(DriveSweeper.IsBlacklistedDirectoryName(@"D:\xwechat_files"), "IsBlacklistedDirectoryName 命中 xwechat_files");
                TestAssert.True(DriveSweeper.IsBlacklistedDirectoryName(@"D:\XWECHAT_FILES"), "IsBlacklistedDirectoryName 大小写不敏感命中 XWECHAT_FILES");
                TestAssert.True(DriveSweeper.IsBlacklistedDirectoryName(@"D:\Tencent Files"), "IsBlacklistedDirectoryName 命中 Tencent Files");
                TestAssert.True(DriveSweeper.IsBlacklistedDirectoryName(@"D:\Data\tencent files"), "IsBlacklistedDirectoryName 大小写不敏感命中 tencent files");
                TestAssert.False(DriveSweeper.IsBlacklistedDirectoryName(@"D:\WeChat Files Backup"), "IsBlacklistedDirectoryName 不误伤相似前缀 WeChat Files Backup");
                TestAssert.False(DriveSweeper.IsBlacklistedDirectoryName(@"D:\My xwechat_files"), "IsBlacklistedDirectoryName 不误伤包含词 My xwechat_files");
                TestAssert.False(DriveSweeper.IsBlacklistedDirectoryName(@"D:\Tencent Files2"), "IsBlacklistedDirectoryName 不误伤 Tencent Files2");
                TestAssert.False(DriveSweeper.IsBlacklistedDirectoryName(@"D:\msg"), "IsBlacklistedDirectoryName 绝不扩大到通用名 msg");
                TestAssert.False(DriveSweeper.IsBlacklistedDirectoryName(@"D:\FileRecv"), "IsBlacklistedDirectoryName 绝不扩大到通用名 FileRecv");
                TestAssert.False(DriveSweeper.IsBlacklistedDirectoryName(@"D:\FileStorage"), "IsBlacklistedDirectoryName 绝不扩大到通用名 FileStorage");

                // 2. 按名兜底（未注入发现根）：DriveSweeper 直接扫描非系统模拟盘时绕开 WeChat Files / xwechat_files / Tencent Files，
                //    普通目录以及 msg / FileRecv 等常规目录照常入选，且不计入未分类跳过也不刷日志
                string fallbackLib = Path.Combine(tempDir, "FallbackLib");
                string fallbackCfgDir = Path.Combine(fallbackLib, "_Config");
                string fallbackDrive = Path.Combine(tempDir, "FallbackDriveD");
                string fallbackLog = Path.Combine(fallbackCfgDir, "agent.log");
                Directory.CreateDirectory(fallbackCfgDir);
                AgentLog.Configure(fallbackLog);

                string fbWx3 = Path.Combine(fallbackDrive, "WeChat Files", "wx_u1", "FileStorage", "File", "2026-12", "数学函数专题.pptx");
                string fbWx4 = Path.Combine(fallbackDrive, "xwechat_files", "wx_u4", "msg", "file", "2026-12", "物理牛顿定律.pptx");
                string fbQq = Path.Combine(fallbackDrive, "Tencent Files", "10001", "FileRecv", "化学反应平衡.pptx");
                string fbNormalMsg = Path.Combine(fallbackDrive, "msg", "语文古诗词.pptx");
                string fbNormalRecv = Path.Combine(fallbackDrive, "FileRecv", "生物细胞呼吸.pptx");
                string fbNormalSameName = Path.Combine(fallbackDrive, "普通备课文件夹", "数学函数专题.pptx");
                string[] fbAll = { fbWx3, fbWx4, fbQq, fbNormalMsg, fbNormalRecv, fbNormalSameName };
                for (int i = 0; i < fbAll.Length; i++)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(fbAll[i]));
                    WriteDummyFile(fbAll[i], 512 + i * 16, (byte)(0x10 + i));
                }

                ConfigLoadResult fbLoaded = ConfigManager.LoadOrCreateDefaults(fallbackCfgDir);
                fbLoaded.Config.LibraryRoot = fallbackLib;
                fbLoaded.Config.EnableDriveSweep = true;
                fbLoaded.Config.DriveSweepConfirmed = true;

                var fbEnqueued = new List<string>();
                using (var fallbackSweeper = new DriveSweeper(
                    fbLoaded.Config,
                    p => { fbEnqueued.Add(Path.GetFullPath(p)); return true; },
                    new[] { fallbackDrive },
                    Path.Combine(tempDir, "AppDir"),
                    null,
                    @"C:\",
                    null,
                    null,
                    null,
                    null,
                    null,
                    DriveSweeper.MaxDepth,
                    DriveSweeper.MaxVisitedEntries,
                    DriveSweeper.MaxEnqueuedCandidates,
                    () => new ClassifierEngine(fbLoaded.Rules, null),
                    null))
                {
                    UserFolderSweeper.SweepSummary fbSummary = fallbackSweeper.SweepWithSummary();
                    TestAssert.Equal(0, fbSummary.TotalEnqueuedFiles, "未注入发现根时全盘扫描入队数保持 0");
                    TestAssert.Equal(0, fbEnqueued.Count, "未注入发现根时全盘扫描绝不调用 EnqueueMove");
                    TestAssert.Equal(3, fbSummary.TotalPreviewCandidates, "未注入发现根时仅普通目录与 msg/FileRecv 共 3 个课件进入预览");
                    TestAssert.Equal(0, fbSummary.TotalSkippedUnclassifiedFiles, "绕开的聊天目录不计入未分类跳过统计");
                    DriveSweepPreviewDocument fbPv = DriveSweepPreviewManager.TryLoadPreview(fallbackLib);
                    var fbPvPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (fbPv != null && fbPv.Items != null)
                    {
                        for (int i = 0; i < fbPv.Items.Count; i++)
                        {
                            fbPvPaths.Add(Path.GetFullPath(fbPv.Items[i].SourcePath));
                        }
                    }
                    TestAssert.False(fbPvPaths.Contains(Path.GetFullPath(fbWx3)), "未注入发现根时绕开 WeChat Files 子树");
                    TestAssert.False(fbPvPaths.Contains(Path.GetFullPath(fbWx4)), "未注入发现根时绕开 xwechat_files 子树");
                    TestAssert.False(fbPvPaths.Contains(Path.GetFullPath(fbQq)), "未注入发现根时绕开 Tencent Files 子树");
                    TestAssert.True(fbPvPaths.Contains(Path.GetFullPath(fbNormalMsg)), "普通名为 msg 的目录不被误伤，课件照常进入预览");
                    TestAssert.True(fbPvPaths.Contains(Path.GetFullPath(fbNormalRecv)), "普通名为 FileRecv 的目录不被误伤，课件照常进入预览");
                    TestAssert.True(fbPvPaths.Contains(Path.GetFullPath(fbNormalSameName)), "同盘普通文件夹里的同名课件照常进入预览");
                }

                // 验证直接把 xwechat_files 当扫描根时同样被跳过
                using (var directBlacklistRootSweeper = new DriveSweeper(
                    fbLoaded.Config,
                    _ => true,
                    new[] { Path.Combine(fallbackDrive, "xwechat_files") },
                    Path.Combine(tempDir, "AppDir"),
                    null,
                    @"C:\",
                    null,
                    null,
                    null,
                    null,
                    null,
                    DriveSweeper.MaxDepth,
                    DriveSweeper.MaxVisitedEntries,
                    DriveSweeper.MaxEnqueuedCandidates,
                    () => new ClassifierEngine(fbLoaded.Rules, null),
                    null))
                {
                    UserFolderSweeper.SweepSummary directBlSummary = directBlacklistRootSweeper.SweepWithSummary();
                    TestAssert.Equal(0, directBlSummary.TotalEnqueuedFiles, "直接以 xwechat_files 为扫描根时入队为 0");
                    TestAssert.Equal(0, directBlSummary.TotalPreviewCandidates, "直接以 xwechat_files 为扫描根且未注入发现根时同样绕开（预览 0）");
                }

                string fbLogText = string.Join("\n", ReadLinesShared(fallbackLog));
                TestAssert.False(fbLogText.Contains("xwechat_files"), "静默绕开聊天目录不向 agent.log 刷 xwechat_files 日志");
                TestAssert.False(fbLogText.Contains("WeChat Files"), "静默绕开聊天目录不向 agent.log 刷 WeChat Files 日志");
                TestAssert.False(fbLogText.Contains("跳过未分类文件"), "绕开聊天目录不触发未分类跳过日志");

                // 3. 按路径排除（独立于目录名兜底）+ 发现异常容错不报错不阻断
                string pathDrive = Path.Combine(tempDir, "PathOnlyDriveD");
                string customChatRoot = Path.Combine(pathDrive, "CustomChatArchive");
                string customChatSlide = Path.Combine(customChatRoot, "Nested", "地理洋流专题.pptx");
                string customSiblingSlide = Path.Combine(pathDrive, "CustomChatArchiveBackup", "历史唐宋变革.pptx");
                string customNormalSlide = Path.Combine(pathDrive, "NormalLessons", "地理洋流专题.pptx");
                Directory.CreateDirectory(Path.GetDirectoryName(customChatSlide));
                Directory.CreateDirectory(Path.GetDirectoryName(customSiblingSlide));
                Directory.CreateDirectory(Path.GetDirectoryName(customNormalSlide));
                WriteDummyFile(customChatSlide, 512, 0x21);
                WriteDummyFile(customSiblingSlide, 512, 0x22);
                WriteDummyFile(customNormalSlide, 512, 0x23);

                var pathOnlyEnqueued = new List<string>();
                using (var pathOnlySweeper = new DriveSweeper(
                    fbLoaded.Config,
                    p => { pathOnlyEnqueued.Add(Path.GetFullPath(p)); return true; },
                    new[] { pathDrive },
                    Path.Combine(tempDir, "AppDir"),
                    null,
                    @"C:\",
                    null,
                    null,
                    null,
                    null,
                    null,
                    DriveSweeper.MaxDepth,
                    DriveSweeper.MaxVisitedEntries,
                    DriveSweeper.MaxEnqueuedCandidates,
                    () => new ClassifierEngine(fbLoaded.Rules, null),
                    () => new[] { customChatRoot }))
                {
                    List<string> subtrees = pathOnlySweeper.GetExcludedSubtrees();
                    TestAssert.True(subtrees.Contains(Path.GetFullPath(customChatRoot)), "GetExcludedSubtrees 并入注入的聊天存储根路径");
                    UserFolderSweeper.SweepSummary pathSummary = pathOnlySweeper.SweepWithSummary();
                    TestAssert.Equal(0, pathSummary.TotalEnqueuedFiles, "按路径排除全盘扫描入队数为 0");
                    TestAssert.Equal(2, pathSummary.TotalPreviewCandidates, "按路径排除非专有命名的聊天目录后，仅兄弟目录与普通目录共 2 个课件进入预览");
                    DriveSweepPreviewDocument pathPv = DriveSweepPreviewManager.TryLoadPreview(fallbackLib);
                    var pathPvPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (pathPv != null && pathPv.Items != null)
                    {
                        for (int i = 0; i < pathPv.Items.Count; i++)
                        {
                            pathPvPaths.Add(Path.GetFullPath(pathPv.Items[i].SourcePath));
                        }
                    }
                    TestAssert.False(pathPvPaths.Contains(Path.GetFullPath(customChatSlide)), "注入聊天根整棵子树被排除");
                    TestAssert.True(pathPvPaths.Contains(Path.GetFullPath(customSiblingSlide)), "同前缀兄弟目录不被误排");
                    TestAssert.True(pathPvPaths.Contains(Path.GetFullPath(customNormalSlide)), "普通目录同名课件照常进入预览");
                }

                // 发现提供器抛异常时保留基础排除名单、不报错、不阻断扫描
                string throwingLog = Path.Combine(tempDir, "throwing_agent.log");
                AgentLog.Configure(throwingLog);
                var resilientEnqueued = new List<string>();
                using (var resilientSweeper = new DriveSweeper(
                    fbLoaded.Config,
                    p => { resilientEnqueued.Add(Path.GetFullPath(p)); return true; },
                    new[] { pathDrive },
                    Path.Combine(tempDir, "AppDir"),
                    null,
                    @"C:\",
                    null,
                    null,
                    null,
                    null,
                    null,
                    DriveSweeper.MaxDepth,
                    DriveSweeper.MaxVisitedEntries,
                    DriveSweeper.MaxEnqueuedCandidates,
                    () => new ClassifierEngine(fbLoaded.Rules, null),
                    () => { throw new InvalidOperationException("mock discovery failure"); }))
                {
                    List<string> baseSubtrees = resilientSweeper.GetExcludedSubtrees();
                    TestAssert.True(baseSubtrees.Contains(Path.GetFullPath(fallbackLib)), "发现失败时仍保留 LibraryRoot 基础排除");
                    UserFolderSweeper.SweepSummary resilientSummary = resilientSweeper.SweepWithSummary();
                    TestAssert.Equal(0, resilientSummary.TotalEnqueuedFiles, "发现失败时全盘扫描仍入队 0");
                    TestAssert.Equal(3, resilientSummary.TotalPreviewCandidates, "发现失败时不阻断全盘扫描，正常生成 3 份预览");
                }

                string throwingLogText = File.Exists(throwingLog) ? string.Join("\n", ReadLinesShared(throwingLog)) : string.Empty;
                TestAssert.False(throwingLogText.Contains("[ERROR]"), "发现失败不记 ERROR 日志");
                TestAssert.False(throwingLogText.Contains("mock discovery failure"), "发现失败静默降级不向外抛错");

                // 4. AgentServiceHost 端到端集成（首次未确认预览 DriveSweepConfirmed=false + 发现根 + 自定义 WatchPaths）
                string hostLib = Path.Combine(tempDir, "HostPreviewLib");
                string hostCfgDir = Path.Combine(hostLib, "_Config");
                string hostDocs = Path.Combine(tempDir, "HostEmptyDocs");
                string hostDriveD = Path.Combine(tempDir, "HostFakeDriveD");
                Directory.CreateDirectory(hostCfgDir);
                Directory.CreateDirectory(hostDocs);
                Directory.CreateDirectory(hostDriveD);

                string hostWx3 = Path.Combine(hostDriveD, "WeChat Files", "wx_t1", "FileStorage", "File", "2026-12", "某课件_数学函数.pptx");
                string hostWx3Cache = Path.Combine(hostDriveD, "WeChat Files", "wx_t1", "Cache", "另一数学讲义.pptx");
                string hostWx4 = Path.Combine(hostDriveD, "xwechat_files", "wx_t4", "msg", "file", "2026-12", "物理电磁感应.pptx");
                string hostQq = Path.Combine(hostDriveD, "Tencent Files", "90001", "nt_qq", "nt_data", "File", "Recv", "化学有机合成.pptx");
                string hostCustomChat = Path.Combine(hostDriveD, "教师私密聊天备份", "英语派生词.pptx");
                string hostNormalSameName = Path.Combine(hostDriveD, "公开课件", "某课件_数学函数.pptx");
                string hostNormalOther = Path.Combine(hostDriveD, "公开课件", "历史工业革命.pptx");
                string[] hostAll = { hostWx3, hostWx3Cache, hostWx4, hostQq, hostCustomChat, hostNormalSameName, hostNormalOther };
                for (int i = 0; i < hostAll.Length; i++)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(hostAll[i]));
                    WriteDummyFile(hostAll[i], 600 + i * 20, (byte)(0x40 + i));
                }

                string wxIni = Path.Combine(tempDir, "3ebffe94.ini");
                string qqIni = Path.Combine(tempDir, "UserDataInfo.ini");
                File.WriteAllText(wxIni, hostDriveD + "\r\n", new UTF8Encoding(false));
                File.WriteAllText(qqIni, "[UserDataSet]\r\nUserDataSavePath=" + Path.Combine(hostDriveD, "Tencent Files") + "\r\n", new UTF8Encoding(false));

                ConfigLoadResult hostLoaded = ConfigManager.LoadOrCreateDefaults(hostCfgDir);
                hostLoaded.Config.LibraryRoot = hostLib;
                hostLoaded.Config.EnableDriveSweep = true;
                hostLoaded.Config.DriveSweepConfirmed = false;
                hostLoaded.Config.WatchPaths = new List<WatchPathEntry>
                {
                    new WatchPathEntry { Path = "auto", IncludeSubdirectories = true },
                    new WatchPathEntry { Path = Path.Combine(hostDriveD, "教师私密聊天备份"), IncludeSubdirectories = true }
                };
                ConfigManager.SaveAppConfig(hostCfgDir, hostLoaded.Config);

                using (var previewDone = new ManualResetEventSlim(false))
                using (var host = new AgentServiceHost(
                    hostLib,
                    null,
                    null,
                    null,
                    new AgentServiceHost.HostTestOverrides
                    {
                        UserFolderRootsOverride = new UserFolderSweeper.ScanRootEntry[0],
                        DriveSweepRootsOverride = new[] { hostDriveD },
                        UseExplicitDiscoveryOverrides = true,
                        DocumentsPathOverride = hostDocs,
                        WeChatIniPathOverride = wxIni,
                        QqUserDataIniPathOverride = qqIni,
                        FixedDriveRootsOverride = new[] { hostDriveD },
                        RecentDirOverride = Path.Combine(tempDir, "MissingRecent"),
                        RemovableDriveScannerOverride = () => new char[0],
                        DesktopDirectoriesOverride = new string[0],
                        LibraryDateRepairRunnerOverride = _ => new LibraryDateRepairSummary { Completed = true }
                    }))
                {
                    int previewReportedCount = -1;
                    host.DriveSweepPreviewGenerated += cnt =>
                    {
                        previewReportedCount = cnt;
                        previewDone.Set();
                    };

                    host.Start();
                    TestAssert.True(host.IsInitialized, "AgentServiceHost 首次预览排除集成启动成功");
                    TestAssert.True(previewDone.Wait(5000), "AgentServiceHost 异步完成全盘首扫预览生成");
                    TestAssert.Equal(2, previewReportedCount, "首扫预览仅上报普通文件夹内 2 份课件（排除微信/QQ/自定义聊天根）");

                    FieldInfo driveField = typeof(AgentServiceHost).GetField("_driveSweeper", BindingFlags.Instance | BindingFlags.NonPublic);
                    var hostDriveSweeper = driveField.GetValue(host) as DriveSweeper;
                    List<string> hostExcluded = hostDriveSweeper.GetExcludedSubtrees();
                    TestAssert.True(hostExcluded.Contains(Path.GetFullPath(Path.Combine(hostDriveD, "WeChat Files"))), "Host 接线后 DriveSweeper 排除清单含 WeChat Files 根");
                    TestAssert.True(hostExcluded.Contains(Path.GetFullPath(Path.Combine(hostDriveD, "xwechat_files"))), "Host 接线后 DriveSweeper 排除清单含 xwechat_files 根");
                    TestAssert.True(hostExcluded.Contains(Path.GetFullPath(Path.Combine(hostDriveD, "Tencent Files"))), "Host 接线后 DriveSweeper 排除清单含 Tencent Files 根");
                    TestAssert.True(hostExcluded.Contains(Path.GetFullPath(Path.Combine(hostDriveD, "教师私密聊天备份"))), "Host 接线后 DriveSweeper 排除清单含自定义聊天 WatchPath");
                }

                DriveSweepPreviewDocument previewDoc = DriveSweepPreviewManager.TryLoadPreview(hostLib);
                TestAssert.True(previewDoc != null && previewDoc.Items.Count == 2, "预览 JSON 精确只含普通文件夹 2 份课件");
                var previewPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < previewDoc.Items.Count; i++)
                {
                    previewPaths.Add(Path.GetFullPath(previewDoc.Items[i].SourcePath));
                }

                TestAssert.True(previewPaths.Contains(Path.GetFullPath(hostNormalSameName)), "普通文件夹同名课件 某课件_数学函数.pptx 照常进入预览");
                TestAssert.True(previewPaths.Contains(Path.GetFullPath(hostNormalOther)), "普通文件夹 历史工业革命.pptx 照常进入预览");
                TestAssert.False(previewPaths.Contains(Path.GetFullPath(hostWx3)), "WeChat Files 内同名课件不进入全盘预览");
                TestAssert.False(previewPaths.Contains(Path.GetFullPath(hostWx3Cache)), "WeChat Files 非 FileStorage 子目录课件同样被整树排除");
                TestAssert.False(previewPaths.Contains(Path.GetFullPath(hostWx4)), "xwechat_files 内课件不进入全盘预览");
                TestAssert.False(previewPaths.Contains(Path.GetFullPath(hostQq)), "Tencent Files 内课件不进入全盘预览");
                TestAssert.False(previewPaths.Contains(Path.GetFullPath(hostCustomChat)), "自定义聊天 WatchPath 内课件不进入全盘预览");

                string hostLogText = string.Join("\n", ReadLinesShared(Path.Combine(hostCfgDir, "agent.log")));
                TestAssert.True(hostLogText.Contains("[全盘扫描-排除子树]") && hostLogText.Contains("WeChat Files"), "启动日志打印排除的 WeChat Files 存储根");
                TestAssert.True(hostLogText.Contains("[全盘扫描-黑名单]") && hostLogText.Contains("xwechat_files") && hostLogText.Contains("Tencent Files"), "启动日志黑名单行同步体现三大聊天目录名");
                TestAssert.False(hostLogText.Contains("跳过未分类文件"), "存在聊天目录时未误计为未分类文件日志");

                // 5. AgentServiceHost 加载旧 DriveSweepConfirmed=true 迁移清零 + 异常发现提供器下仍仅产预览不入队且绕开聊天黑名单
                string confirmedLib = Path.Combine(tempDir, "HostConfirmedLib");
                string confirmedCfgDir = Path.Combine(confirmedLib, "_Config");
                Directory.CreateDirectory(confirmedCfgDir);
                ConfigLoadResult confirmedLoaded = ConfigManager.LoadOrCreateDefaults(confirmedCfgDir);
                confirmedLoaded.Config.LibraryRoot = confirmedLib;
                confirmedLoaded.Config.EnableDriveSweep = true;
                confirmedLoaded.Config.DriveSweepConfirmed = true;
                ConfigManager.SaveAppConfig(confirmedCfgDir, confirmedLoaded.Config);

                var confirmedEnqueued = new List<string>();
                int confirmedPreviewReported = -1;
                using (var confirmedDone = new ManualResetEventSlim(false))
                using (var confirmedHost = new AgentServiceHost(
                    confirmedLib,
                    null,
                    null,
                    null,
                    new AgentServiceHost.HostTestOverrides
                    {
                        UserFolderRootsOverride = new UserFolderSweeper.ScanRootEntry[0],
                        DriveSweepRootsOverride = new[] { hostDriveD },
                        DriveSweepEnqueueOverride = p =>
                        {
                            lock (confirmedEnqueued)
                            {
                                confirmedEnqueued.Add(Path.GetFullPath(p));
                            }
                            return true;
                        },
                        DriveSweepChatExcludedRootsOverride = () => { throw new IOException("mock host discovery error"); },
                        UseExplicitDiscoveryOverrides = true,
                        DocumentsPathOverride = hostDocs,
                        WeChatIniPathOverride = Path.Combine(tempDir, "missing_wx.ini"),
                        QqUserDataIniPathOverride = Path.Combine(tempDir, "missing_qq.ini"),
                        FixedDriveRootsOverride = new string[0],
                        RecentDirOverride = Path.Combine(tempDir, "MissingRecent"),
                        RemovableDriveScannerOverride = () => new char[0],
                        DesktopDirectoriesOverride = new string[0],
                        LibraryDateRepairRunnerOverride = _ => new LibraryDateRepairSummary { Completed = true }
                    }))
                {
                    confirmedHost.DriveSweepPreviewGenerated += cnt =>
                    {
                        confirmedPreviewReported = cnt;
                        confirmedDone.Set();
                    };
                    confirmedHost.Start();
                    TestAssert.True(confirmedHost.IsInitialized, "Host 异常发现提供器场景启动成功");
                    TestAssert.True(confirmedDone.Wait(5000), "Host 异常发现提供器不阻断 DriveSweeper 预览正常完成");
                    Thread.Sleep(150);

                    lock (confirmedEnqueued)
                    {
                        TestAssert.Equal(0, confirmedEnqueued.Count, "即使旧配置 DriveSweepConfirmed=true，Host 启动全盘扫描仍不入队");
                    }
                    TestAssert.Equal(3, confirmedPreviewReported, "异常发现提供器场景不阻断扫描且依赖目录名兜底绕开三大聊天目录（命中其余 3 份）");
                    TestAssert.False(ConfigManager.LoadOrCreateDefaults(confirmedCfgDir).Config.DriveSweepConfirmed, "Host 启动加载旧配置后已将 DriveSweepConfirmed 清零持久化");
                    DriveSweepPreviewDocument confirmedPv = DriveSweepPreviewManager.TryLoadPreview(confirmedLib);
                    var confirmedPvPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (confirmedPv != null && confirmedPv.Items != null)
                    {
                        for (int i = 0; i < confirmedPv.Items.Count; i++)
                        {
                            confirmedPvPaths.Add(Path.GetFullPath(confirmedPv.Items[i].SourcePath));
                        }
                    }
                    TestAssert.True(confirmedPvPaths.Contains(Path.GetFullPath(hostNormalSameName)), "预览态下普通目录课件正常进入预览");
                    TestAssert.True(confirmedPvPaths.Contains(Path.GetFullPath(hostNormalOther)), "预览态下普通目录其余课件正常进入预览");
                    TestAssert.False(confirmedPvPaths.Contains(Path.GetFullPath(hostWx3)), "预览态下依赖目录名兜底仍绕开 WeChat Files");
                    TestAssert.False(confirmedPvPaths.Contains(Path.GetFullPath(hostWx4)), "预览态下依赖目录名兜底仍绕开 xwechat_files");
                    TestAssert.False(confirmedPvPaths.Contains(Path.GetFullPath(hostQq)), "预览态下依赖目录名兜底仍绕开 Tencent Files");
                }

                // 验证聊天目录原文件全部原地保留未动
                for (int i = 0; i < hostAll.Length; i++)
                {
                    TestAssert.True(File.Exists(hostAll[i]), "Mock 聊天与普通测试文件保持物理存在未被误删: " + Path.GetFileName(hostAll[i]));
                }
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void Test20_V216Task2DriveSweepPreviewOnlyAndAutoArchiveFolders()
        {
            string tempDir = CreateTempSubDir("v216_task2_agent");
            bool prevGlobalPaused = SerialMoveQueue.Instance.Paused;
            try
            {
                SerialMoveQueue.Instance.Paused = false;

                // 1. 旧配置 DriveSweepConfirmed=true 加载后被清为 false，DriveSweeper 全盘永远只产预览、入队数为 0
                string legacyLib = Path.Combine(tempDir, "LegacyLib");
                string legacyCfgDir = Path.Combine(legacyLib, "_Config");
                string driveDir = Path.Combine(tempDir, "FakeDriveD");
                Directory.CreateDirectory(legacyCfgDir);
                Directory.CreateDirectory(driveDir);

                string legacyCfgJson = "{\"LibraryRoot\":\"" + legacyLib.Replace("\\", "\\\\") + "\",\"EnableDriveSweep\":true,\"DriveSweepConfirmed\":true}";
                File.WriteAllText(Path.Combine(legacyCfgDir, ConfigManager.ConfigFileName), legacyCfgJson, new UTF8Encoding(false));

                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(legacyCfgDir);
                TestAssert.False(loaded.Config.DriveSweepConfirmed, "旧配置 DriveSweepConfirmed=true 加载后被清为 false");
                TestAssert.True(loaded.Config.AutoArchiveFolders != null && loaded.Config.AutoArchiveFolders.Count == 0, "旧配置加载后 AutoArchiveFolders 默认为空列表");

                string driveSlide = Path.Combine(driveDir, "高二化学平衡专练.pptx");
                WriteDummyFile(driveSlide, 1024, 0x11);

                // 即使强行在内存中置 DriveSweepConfirmed=true，DriveSweeper 仍绝不入队
                loaded.Config.DriveSweepConfirmed = true;
                int driveEnqueueCalls = 0;
                using (var driveSweeper = new DriveSweeper(
                    loaded.Config,
                    _ => { driveEnqueueCalls++; return true; },
                    new[] { driveDir },
                    Path.Combine(tempDir, "AppDir"),
                    null,
                    @"C:\",
                    null,
                    null,
                    null,
                    null,
                    null,
                    DriveSweeper.MaxDepth,
                    DriveSweeper.MaxVisitedEntries,
                    DriveSweeper.MaxEnqueuedCandidates,
                    () => new ClassifierEngine(loaded.Rules, null)))
                {
                    UserFolderSweeper.SweepSummary dsSummary = driveSweeper.SweepWithSummary();
                    TestAssert.Equal(0, driveEnqueueCalls, "全盘扫描永远不调用入队委托");
                    TestAssert.Equal(0, dsSummary.TotalEnqueuedFiles, "全盘扫描 TotalEnqueuedFiles 始终为 0");
                    TestAssert.Equal(0, driveSweeper.SweepNow(), "全盘扫描 SweepNow() 返回 0");
                    TestAssert.Equal(1, dsSummary.TotalPreviewCandidates, "全盘扫描正常产生 1 份待确认预览");
                    TestAssert.True(File.Exists(driveSlide), "全盘扫描不搬运源课件");
                }

                // 2. 专用投递目录自动归档 + 全套护栏（分类护栏、大小上限、深度上限、黑名单目录名、微信/QQ/库/程序目录排除）
                string libRoot = Path.Combine(tempDir, "AutoArchiveLib");
                string cfgDir = Path.Combine(libRoot, "_Config");
                string appDir = Path.Combine(tempDir, "AutoArchiveApp");
                string docsDir = Path.Combine(tempDir, "Docs");
                string dropRoot = Path.Combine(tempDir, "TeacherDrop");
                string wxRoot = Path.Combine(docsDir, "WeChat Files");
                string wxSubDrop = Path.Combine(wxRoot, "wx_user1", "FileStorage", "File");
                string qqRoot = Path.Combine(docsDir, "Tencent Files");
                string qqSubDrop = Path.Combine(qqRoot, "10001", "FileRecv");
                string libSubDrop = Path.Combine(libRoot, "数学");
                string customChatDrop = Path.Combine(tempDir, "CustomChatRoot");

                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(appDir);
                Directory.CreateDirectory(dropRoot);
                Directory.CreateDirectory(wxSubDrop);
                Directory.CreateDirectory(qqSubDrop);
                Directory.CreateDirectory(libSubDrop);
                Directory.CreateDirectory(customChatDrop);

                string dropMath = Path.Combine(dropRoot, "高三数学导数专题.pptx");
                string dropNestedSub = Path.Combine(dropRoot, "物理组");
                Directory.CreateDirectory(dropNestedSub);
                string dropPhysics = Path.Combine(dropNestedSub, "牛顿定律精讲.pptx");
                string dropUnclassified = Path.Combine(dropRoot, "2026年度工作总结.docx");
                string dropNonWhitelist = Path.Combine(dropRoot, "备注说明.txt");
                string dropIgnoredPrefix = Path.Combine(dropRoot, "~$数学临时文件.pptx");
                string dropOversized = Path.Combine(dropRoot, "高一生物超大视频.pptx");
                string dropBlacklistSub = Path.Combine(dropRoot, "WeChat Files");
                Directory.CreateDirectory(dropBlacklistSub);
                string dropInsideBlacklist = Path.Combine(dropBlacklistSub, "语文古诗词.pptx");
                string dropDotSub = Path.Combine(dropRoot, ".hidden");
                Directory.CreateDirectory(dropDotSub);
                string dropInsideDot = Path.Combine(dropDotSub, "化学反应.pptx");
                string dropTooDeepDir = Path.Combine(dropRoot, "D1", "D2", "D3");
                Directory.CreateDirectory(dropTooDeepDir);
                string dropTooDeepFile = Path.Combine(dropTooDeepDir, "地理气候.pptx");

                string wxSlide = Path.Combine(wxSubDrop, "英语语法微信文件.pptx");
                string qqSlide = Path.Combine(qqSubDrop, "历史朝代QQ文件.pptx");
                string libSlide = Path.Combine(libSubDrop, "政治复习库内文件.pptx");
                string appSlide = Path.Combine(appDir, "数学程序内文件.pptx");
                string customChatSlide = Path.Combine(customChatDrop, "物理自定义聊天文件.pptx");

                DateTime now = new DateTime(2026, 12, 12, 10, 0, 0);
                WriteDummyFile(dropMath, 1024, 0x21);
                WriteDummyFile(dropPhysics, 1024, 0x22);
                WriteDummyFile(dropUnclassified, 1024, 0x23);
                WriteDummyFile(dropNonWhitelist, 512, 0x24);
                WriteDummyFile(dropIgnoredPrefix, 512, 0x25);
                WriteDummyFile(dropOversized, 1500 * 1024, 0x26);
                WriteDummyFile(dropInsideBlacklist, 1024, 0x27);
                WriteDummyFile(dropInsideDot, 1024, 0x28);
                WriteDummyFile(dropTooDeepFile, 1024, 0x29);
                WriteDummyFile(wxSlide, 1024, 0x2A);
                WriteDummyFile(qqSlide, 1024, 0x2B);
                WriteDummyFile(libSlide, 1024, 0x2C);
                WriteDummyFile(appSlide, 1024, 0x2D);
                WriteDummyFile(customChatSlide, 1024, 0x2E);

                string[] allTimestampFiles =
                {
                    dropMath, dropPhysics, dropUnclassified, dropNonWhitelist, dropIgnoredPrefix,
                    dropOversized, dropInsideBlacklist, dropInsideDot, dropTooDeepFile
                };
                for (int i = 0; i < allTimestampFiles.Length; i++)
                {
                    File.SetCreationTime(allTimestampFiles[i], now);
                    File.SetLastWriteTime(allTimestampFiles[i], now);
                }

                ConfigLoadResult autoCfg = ConfigManager.LoadOrCreateDefaults(cfgDir);
                autoCfg.Config.LibraryRoot = libRoot;
                autoCfg.Config.MaxFileSizeMB = 1;
                autoCfg.Config.WatchPaths = new List<WatchPathEntry>
                {
                    new WatchPathEntry { Path = customChatDrop, IncludeSubdirectories = true }
                };
                autoCfg.Config.AutoArchiveFolders = new List<string>
                {
                    dropRoot,
                    wxSubDrop,
                    qqSubDrop,
                    libSubDrop,
                    appDir,
                    customChatDrop
                };
                ConfigManager.SaveAppConfig(cfgDir, autoCfg.Config);

                // 2a. 暂停时投递目录不入队
                bool isPausedFlag = true;
                var pausedEnqueued = new List<string>();
                using (var pausedSweeper = new UserFolderSweeper(
                    autoCfg.Config,
                    p => { pausedEnqueued.Add(p); return true; },
                    new UserFolderSweeper.ScanRootEntry[0],
                    appDir,
                    folder => folder == Environment.SpecialFolder.MyDocuments ? docsDir : string.Empty,
                    null,
                    2,
                    UserFolderSweeper.MaxVisitedEntries,
                    UserFolderSweeper.MaxEnqueuedCandidates,
                    () => now,
                    null,
                    null,
                    () => new ClassifierEngine(autoCfg.Rules, null),
                    null,
                    () => isPausedFlag))
                {
                    UserFolderSweeper.SweepSummary pausedSummary = pausedSweeper.SweepWithSummary();
                    TestAssert.Equal(0, pausedSummary.TotalEnqueuedFiles, "暂停时投递目录扫描不入队");
                    TestAssert.Equal(0, pausedEnqueued.Count, "暂停时入队回调零调用");
                    TestAssert.True(File.Exists(dropMath) && File.Exists(dropPhysics), "暂停时投递目录文件保留原地");
                }

                // 2b. 取消暂停后正常扫描入队并经 SerialMoveQueue 归档；排除根与未分类/超限/超深全拦住
                isPausedFlag = false;
                using (var queue = new SerialMoveQueue(
                    path => FileSafetyHelper.WaitStable(path, 2, 10),
                    FileSafetyHelper.IsFileLocked,
                    () => now,
                    null))
                {
                    queue.Configure(autoCfg.Config, autoCfg.Rules, autoCfg.Schedule);
                    queue.Start();

                    using (var activeSweeper = new UserFolderSweeper(
                        autoCfg.Config,
                        queue.MoveToLibrary,
                        new UserFolderSweeper.ScanRootEntry[0],
                        appDir,
                        folder => folder == Environment.SpecialFolder.MyDocuments ? docsDir : string.Empty,
                        null,
                        2,
                        UserFolderSweeper.MaxVisitedEntries,
                        UserFolderSweeper.MaxEnqueuedCandidates,
                        () => now,
                        null,
                        null,
                        queue.GetClassifierSnapshot,
                        null,
                        () => isPausedFlag))
                    {
                        List<UserFolderSweeper.ScanRootEntry> effectiveRoots = activeSweeper.GetEffectiveAutoArchiveRoots();
                        TestAssert.Equal(1, effectiveRoots.Count, "投递目录排除库/程序/微信/QQ/自定义聊天根后仅剩 1 个合法投递目录");
                        TestAssert.Equal(Path.GetFullPath(dropRoot), Path.GetFullPath(effectiveRoots[0].Path), "合法投递目录为 TeacherDrop");

                        UserFolderSweeper.SweepSummary activeSummary = activeSweeper.SweepWithSummary();
                        TestAssert.Equal(2, activeSummary.TotalEnqueuedFiles, "投递目录仅入队 2 份有效学科课件");
                        TestAssert.Equal(1, activeSummary.TotalSkippedUnclassifiedFiles, "投递目录分类护栏跳过 1 份未分类课件");
                        TestAssert.True(queue.WaitForIdle(5000), "SerialMoveQueue 完成投递目录课件归档");
                    }
                }

                TestAssert.False(File.Exists(dropMath), "投递目录数学课件已从源目录移走");
                TestAssert.False(File.Exists(dropPhysics), "投递目录一级子文件夹物理课件已从源目录移走");
                TestAssert.True(File.Exists(Path.Combine(libRoot, "数学", "2026-12", "1212_高三数学导数专题.pptx")), "投递目录数学课件归档至 数学");
                TestAssert.True(File.Exists(Path.Combine(libRoot, "物理", "2026-12", "1212_牛顿定律精讲.pptx")), "投递目录物理课件归档至 物理");
                TestAssert.True(File.Exists(dropUnclassified), "投递目录未分类文件受护栏拦截留在原地");
                TestAssert.False(Directory.Exists(Path.Combine(libRoot, ClassifierEngine.UnclassifiedSubject)), "投递目录未在课件库生成 其他-未归类");
                TestAssert.True(File.Exists(dropNonWhitelist), "非白名单 .txt 留在原地");
                TestAssert.True(File.Exists(dropIgnoredPrefix), "忽略前缀 ~$ 留在原地");
                TestAssert.True(File.Exists(dropOversized), "超出 MaxFileSizeMB(1MB) 文件留在原地");
                TestAssert.True(File.Exists(dropInsideBlacklist), "投递目录内 WeChat Files 黑名单子目录文件留在原地");
                TestAssert.True(File.Exists(dropInsideDot), "投递目录内 .hidden 点子目录文件留在原地");
                TestAssert.True(File.Exists(dropTooDeepFile), "投递目录超出 MaxDepth=2 深层目录文件留在原地");
                TestAssert.True(File.Exists(wxSlide), "落在微信存储根内的投递目录不被归档");
                TestAssert.True(File.Exists(qqSlide), "落在 QQ 存储根内的投递目录不被归档");
                TestAssert.True(File.Exists(libSlide), "落在课件库根内的投递目录不被归档");
                TestAssert.True(File.Exists(appSlide), "落在程序目录内的投递目录不被归档");
                TestAssert.True(File.Exists(customChatSlide), "落在自定义 WatchPath 内的投递目录不被归档");

                // 3. AutoArchiveFolderWatcher 监听防抖与动态更新、护栏及暂停控制
                string watchDrop = Path.Combine(tempDir, "WatchDrop");
                Directory.CreateDirectory(watchDrop);
                string watchSlide = Path.Combine(watchDrop, "化学电离平衡.pptx");
                string watchUnclass = Path.Combine(watchDrop, "随机杂记.pptx");
                string watchInsideWx = Path.Combine(watchDrop, "xwechat_files", "数学立体几何.pptx");
                Directory.CreateDirectory(Path.GetDirectoryName(watchInsideWx));
                WriteDummyFile(watchSlide, 1024, 0x31);
                WriteDummyFile(watchUnclass, 1024, 0x32);
                WriteDummyFile(watchInsideWx, 1024, 0x33);

                var watcherCfg = new AppConfig
                {
                    LibraryRoot = libRoot,
                    DebounceSeconds = 5,
                    MaxFileSizeMB = 10,
                    AutoArchiveFolders = new List<string> { watchDrop, wxSubDrop }
                };
                bool watcherPaused = false;
                var watcherEnqueued = new List<string>();
                using (var watcher = new AutoArchiveFolderWatcher(
                    watcherCfg,
                    p => { watcherEnqueued.Add(Path.GetFullPath(p)); return true; },
                    () => watcherPaused,
                    () => new ClassifierEngine(autoCfg.Rules, null),
                    () => new[] { wxRoot },
                    null,
                    appDir,
                    UserFolderSweeper.MaxDepth,
                    () => now))
                {
                    watcher.Start();
                    TestAssert.Equal(1, watcher.ActiveWatcherCount, "AutoArchiveFolderWatcher 仅对非排除有效投递目录建立 1 个监听");

                    TestAssert.True(watcher.RecordCandidateForDebounce(watchSlide, null, now), "有效学科新课件登记防抖成功");
                    TestAssert.False(watcher.RecordCandidateForDebounce(watchUnclass, null, now), "未分类新课件被 Watcher 护栏直接拒绝");
                    TestAssert.False(watcher.RecordCandidateForDebounce(watchInsideWx, null, now), "黑名单子目录新课件被 Watcher 直接拒绝");

                    watcherPaused = true;
                    TestAssert.Equal(0, watcher.FlushExpiredDebounceEntries(now.AddSeconds(10)), "暂停态下 Watcher 防抖到期绝不入队");
                    TestAssert.False(watcher.RecordCandidateForDebounce(watchSlide, null, now), "暂停态下 Watcher 不接收新事件入防抖");

                    watcherPaused = false;
                    TestAssert.True(watcher.RecordCandidateForDebounce(watchSlide, null, now), "恢复后重新登记防抖成功");
                    TestAssert.Equal(1, watcher.FlushExpiredDebounceEntries(now.AddSeconds(10)), "恢复后到期正常入队 1 份有效课件");
                    TestAssert.True(watcherEnqueued.Contains(Path.GetFullPath(watchSlide)), "Watcher 入队精确命中 watchSlide");

                    watcher.UpdateFolders(new List<string>());
                    TestAssert.Equal(0, watcher.ActiveWatcherCount, "清空投递目录后动态关闭全部监听槽");
                }

                // 4. AgentServiceHost 端到端集成：Paused=true 期间不入队，恢复 Paused=false 后自动触发投递目录归档
                string hostLib = Path.Combine(tempDir, "HostAutoArchiveLib");
                string hostCfgDir = Path.Combine(hostLib, "_Config");
                string hostDrop = Path.Combine(tempDir, "HostDropDir");
                string hostWxExclude = Path.Combine(tempDir, "HostDocs", "WeChat Files");
                Directory.CreateDirectory(hostCfgDir);
                Directory.CreateDirectory(hostDrop);
                Directory.CreateDirectory(hostWxExclude);

                string hostDropSlide = Path.Combine(hostDrop, "生物遗传规律.pptx");
                string hostWxSlide = Path.Combine(hostWxExclude, "数学解析几何.pptx");
                WriteDummyFile(hostDropSlide, 1024, 0x41);
                WriteDummyFile(hostWxSlide, 1024, 0x42);

                ConfigLoadResult hostLoaded = ConfigManager.LoadOrCreateDefaults(hostCfgDir);
                hostLoaded.Config.LibraryRoot = hostLib;
                hostLoaded.Config.AutoArchiveFolders = new List<string> { hostDrop, hostWxExclude };
                ConfigManager.SaveAppConfig(hostCfgDir, hostLoaded.Config);

                var hostAutoEnqueued = new List<string>();
                using (var hostAutoDone = new ManualResetEventSlim(false))
                using (var host = new AgentServiceHost(
                    hostLib,
                    null,
                    null,
                    null,
                    new AgentServiceHost.HostTestOverrides
                    {
                        UserFolderRootsOverride = new UserFolderSweeper.ScanRootEntry[0],
                        DriveSweepRootsOverride = new string[0],
                        AutoArchiveEnqueueOverride = p =>
                        {
                            lock (hostAutoEnqueued)
                            {
                                hostAutoEnqueued.Add(Path.GetFullPath(p));
                            }
                            hostAutoDone.Set();
                            return true;
                        },
                        DriveSweepChatExcludedRootsOverride = () => new[] { hostWxExclude },
                        UseExplicitDiscoveryOverrides = true,
                        DocumentsPathOverride = Path.Combine(tempDir, "HostDocs"),
                        WeChatIniPathOverride = Path.Combine(tempDir, "missing_wx.ini"),
                        QqUserDataIniPathOverride = Path.Combine(tempDir, "missing_qq.ini"),
                        FixedDriveRootsOverride = new string[0],
                        RecentDirOverride = Path.Combine(tempDir, "MissingRecent"),
                        RemovableDriveScannerOverride = () => new char[0],
                        DesktopDirectoriesOverride = new string[0],
                        LibraryDateRepairRunnerOverride = _ => new LibraryDateRepairSummary { Completed = true }
                    }))
                {
                    // 在启动前先置全局暂停，验证启动扫描不入队，恢复后自动触发入队
                    SerialMoveQueue.Instance.Paused = true;
                    host.Start();
                    TestAssert.True(host.IsInitialized, "AgentServiceHost 投递目录测试启动成功");
                    Thread.Sleep(200);
                    lock (hostAutoEnqueued)
                    {
                        TestAssert.Equal(0, hostAutoEnqueued.Count, "Paused=true 时 Host 启动扫描不对投递目录入队");
                    }

                    host.Paused = false;
                    TestAssert.True(hostAutoDone.Wait(5000), "恢复 Paused=false 后 Host 自动触发投递目录入队");
                    Thread.Sleep(100);
                    lock (hostAutoEnqueued)
                    {
                        TestAssert.Equal(1, hostAutoEnqueued.Count, "Host 仅对合法投递目录内 1 份课件入队");
                        TestAssert.True(hostAutoEnqueued.Contains(Path.GetFullPath(hostDropSlide)), "Host 投递目录入队命中生物遗传规律.pptx");
                        TestAssert.False(hostAutoEnqueued.Contains(Path.GetFullPath(hostWxSlide)), "Host 投递目录排除微信存储根内文件");
                    }
                }
            }
            finally
            {
                SerialMoveQueue.Instance.Paused = prevGlobalPaused;
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void CreateTestZipSlide(string zipPath, string entryPath, string xmlContent)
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

        private static string CreateTempSubDir(string prefix)
        {
            string path = Path.Combine(Path.GetTempPath(), "SlideKeeperAgentTests_" + prefix + "_" + Guid.NewGuid().ToString("N"));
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

        private static IEnumerable<string> ReadLinesShared(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(fs, new UTF8Encoding(false), true))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    yield return line;
                }
            }
        }
    }
}
