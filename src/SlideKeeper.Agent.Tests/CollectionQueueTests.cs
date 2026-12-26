using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent.Tests
{
    internal static class CollectionQueueTests
    {
        public static void RunAll()
        {
            string root = Path.Combine(Path.GetTempPath(), "SlideKeeperCollection_" + Guid.NewGuid().ToString("N"));
            string library = Path.Combine(root, "Library");
            Directory.CreateDirectory(library);
            string oldLog = AgentLog.CurrentLogPath;
            try
            {
                AgentLog.Configure(Path.Combine(root, "agent.log"));
                var config = new AppConfig { LibraryRoot = library, WatchPaths = new List<WatchPathEntry>() };
                CheckQueue(root, config);
                CheckProtection(root, config);
                CheckSchedules(root, config);
                CheckLoadLimits(root, config);
                CheckBrowserRename(root, config);
                for (int i = 0; i < 105; i++)
                    CollectionStatus.Record(Path.Combine(root, i + ".pptx"), "下载", "已归档");
                var records = CollectionStatus.Snapshot().Records;
                TestAssert.True(records.Count == 100 && records[0].FileName == "104.pptx"
                    && records[99].FileName == "5.pptx", "本次运行最多保留最近 100 条，文件名不包含目录");
            }
            finally
            {
                AgentLog.Configure(oldLog);
                Directory.Delete(root, true);
            }
        }

        private static string Write(string root, string name, string data)
        {
            string path = Path.Combine(root, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, data);
            return path;
        }

        private static void CheckQueue(string root, AppConfig config)
        {
            string regular = Write(root, "数学.pptx", "ordinary");
            string urgent = Write(root, "英语.pptx", "download");
            string busy = Write(root, "物理.pptx", "locked");
            var checks = new List<string>();
            var delays = new List<int>();
            int lockCount = 0;
            using (var queue = new SerialMoveQueue(path => { checks.Add(path); return true; },
                path => path == busy && ++lockCount <= 4, null, null))
            {
                queue.Configure(config, null, null);
                queue.RetryDelayForTest = seconds => { delays.Add(seconds); return TimeSpan.FromMilliseconds(50); };
                queue.Paused = true;
                queue.MoveToLibrary(regular);
                queue.CollectDownload(busy, true);
                queue.MoveToLibrary(urgent);
                TestAssert.False(queue.CollectDownload(urgent, true), "同一下载任务提优且只排一次");
                TestAssert.Equal(3, CollectionStatus.Snapshot().Pending, "暂停期间待处理数量正确");
                queue.Paused = false;
                TestAssert.True(queue.WaitForIdle(8000), "等待到期重试结束");
                TestAssert.True(checks.Take(2).SequenceEqual(new[] { busy, urgent })
                    && checks.IndexOf(regular) > 1 && checks.IndexOf(regular) < checks.LastIndexOf(busy), "下载优先，占用文件不阻塞后续任务");
                TestAssert.True(delays.SequenceEqual(new[] { 15, 30, 60, 180 }), "文件占用逐次延后重试");
                TestAssert.True(!File.Exists(regular) && !File.Exists(busy) && !File.Exists(urgent), "解锁后自动完成移动");
                TestAssert.Equal(0, CollectionStatus.Snapshot().Waiting, "重试完成后清空等待计数");

                string held = Write(root, "化学.pptx", "still writing");
                using (var scheduled = new ManualResetEventSlim())
                using (var waiting = new SerialMoveQueue(_ => false, _ => false, null, null))
                {
                    waiting.Configure(config, null, null);
                    waiting.RetryDelayForTest = seconds => { scheduled.Set(); return TimeSpan.FromMilliseconds(150); };
                    waiting.MoveToLibrary(held);
                    TestAssert.True(scheduled.Wait(2000), "写入中文件安排重试");
                    waiting.Paused = true;
                    TestAssert.Equal(1, waiting.WaitingCount, "已安排的重试在暂停时保留");
                    TestAssert.False(waiting.MoveToLibrary(held), "定时扫描不会重复加入等待中的文件");
                    Thread.Sleep(200);
                    TestAssert.True(File.Exists(held) && waiting.WaitingCount == 1, "暂停时不消耗到期重试");
                    File.Delete(held);
                    waiting.Paused = false;
                    TestAssert.True(waiting.WaitForIdle(2000), "源文件移除后停止重试");
                }
            }
        }

        private static void CheckProtection(string root, AppConfig config)
        {
            string qq = Write(root, Path.Combine("Tencent Files", "123", "FileRecv", "地理.pptx"), "chat");
            string wx = Write(root, Path.Combine("xwechat_files", "wx_1", "msg", "file", "地理.pptx"), "chat");
            using (var queue = new SerialMoveQueue(_ => true, _ => false, null, null))
            {
                queue.Configure(config, null, null);
                queue.MoveToLibrary(qq);
                TestAssert.True(queue.WaitForIdle(3000), "普通移动入口识别 QQ 原件");
                queue.MoveToLibrary(wx);
                queue.MoveToLibrary(qq);
                TestAssert.True(queue.WaitForIdle(3000), "微信同内容文件安静查重");
                TestAssert.True(File.Exists(qq) && File.Exists(wx), "聊天文件首次及重复收集均保留");
                TestAssert.Equal(1, Directory.GetFiles(config.LibraryRoot, "*地理*.pptx", SearchOption.AllDirectories).Length, "同内容只入库一次");

                TestAssert.True(queue.HasVerifiedCopy(qq), "已核实聊天副本复用元数据");
                string late = Write(root, Path.Combine("new-account", "生物.pptx"), "chat");
                queue.BeforeDedupeRecycleHookForTest = path =>
                    config.WatchPaths.Add(new WatchPathEntry { Path = Path.GetDirectoryName(path) });
                queue.MoveToLibrary(late);
                TestAssert.True(queue.WaitForIdle(3000) && File.Exists(late) && config.WatchPaths.Count == 1,
                    "判重后才发现聊天目录也不回收原件");
                File.AppendAllText(qq, "updated");
                TestAssert.False(queue.HasVerifiedCopy(qq), "修改聊天原件后不跳过复核");
                string saved = Directory.GetFiles(config.LibraryRoot, "*地理*.pptx", SearchOption.AllDirectories).Single();
                File.Delete(saved);
                TestAssert.False(queue.HasVerifiedCopy(wx), "库内副本丢失后不跳过复核");
                string changed = Write(root, "历史.pptx", "original");
                queue.Paused = true;
                queue.CollectFolder(changed, "桌面");
                File.SetLastWriteTimeUtc(changed, DateTime.UtcNow.AddMinutes(-2));
                string exempt = Write(root, "语文.pptx", "undone");
                queue.MoveToLibrary(exempt);
                var info = new FileInfo(exempt);
                UndoExemptionManager.AddExemption(config.LibraryRoot, exempt, info.Length, info.LastWriteTimeUtc);
                queue.Paused = false;
                TestAssert.True(queue.WaitForIdle(3000) && File.Exists(changed) && File.Exists(exempt), "桌面更新及在队列中撤销的文件留在原处");
            }
        }

        private static void CheckSchedules(string root, AppConfig config)
        {
            string doc = Write(root, Path.Combine("Documents", "数学.pptx"), "doc");
            string chat = Write(root, Path.Combine("FileRecv", "物理.pptx"), "qq");
            var roots = new[] {
                new UserFolderSweeper.ScanRootEntry { Label = "文档", Path = Path.GetDirectoryName(doc) },
                new UserFolderSweeper.ScanRootEntry { Label = "QQ", IsChatRoot = true, Path = Path.GetDirectoryName(chat) }
            };
            var moved = new List<string>();
            var copied = new List<string>();
            using (var sweeper = new UserFolderSweeper(config, p => { moved.Add(p); return true; }, roots, null, null,
                null, 5, 100, 100, null, null, p => { copied.Add(p); return true; }))
            {
                TestAssert.True(sweeper.StartBackgroundSweep(true) && SpinWait.SpinUntil(() => !sweeper.IsSweeping, 3000), "聊天目录独立检查完成");
                TestAssert.True(copied.SequenceEqual(new[] { chat }) && moved.Count == 0, "短周期不扫描文档");
                sweeper.SweepWithSummary(ScanScope.Desktop);
                TestAssert.True(copied.Count == 1 && moved.Count == 0, "桌面检查不重复扫描文档与聊天");
                sweeper.SweepWithSummary(ScanScope.Documents);
                TestAssert.True(copied.Count == 1 && moved.SequenceEqual(new[] { doc }), "文档检查只处理文档");
                moved.Clear();
                sweeper.SweepNow();
                TestAssert.True(moved.SequenceEqual(new[] { doc }) && copied.Count == 2, "长周期包含文档且不移动聊天原件");
            }
        }

        private static void CheckLoadLimits(string root, AppConfig config)
        {
            const ulong free = 1024UL * 1024 * 1024;
            TestAssert.False(ClassroomLoad.HighLoad(20, 20, free), "空闲时可巡检");
            TestAssert.True(ClassroomLoad.HighLoad(80, 30, free), "CPU 忙时推迟巡检");
            TestAssert.True(ClassroomLoad.HighLoad(10, 85, free), "磁盘忙时推迟巡检");
            TestAssert.True(ClassroomLoad.HighLoad(10, 10, free / 2), "内存紧张时推迟巡检");
            var now = new DateTime(2026, 12, 20, 9, 0, 0);
            using (var planner = new CollectionScheduler(root, () => false, () => true, (s, stop) => true))
            {
                planner.Completed(ScanScope.User | ScanScope.Drives, now);
                TestAssert.Equal(ScanScope.None, planner.Due(now.AddMinutes(9)), "9 分钟无重复巡检");
                TestAssert.Equal(ScanScope.Desktop, planner.Due(now.AddMinutes(10)), "10 分钟仅桌面");
                planner.Completed(ScanScope.Desktop, now.AddMinutes(10));
                TestAssert.Equal(ScanScope.Chat | ScanScope.Drop, planner.Due(now.AddMinutes(15)), "15 分钟检查聊天和投递目录");
                TestAssert.Equal(ScanScope.User, planner.Due(now.AddMinutes(30)), "30 分钟合并到期目录");
            }
            using (var next = new CollectionScheduler(root, () => false, () => true, (s, stop) => true))
            {
                next.LoadStamp();
                TestAssert.Equal(ScanScope.User, next.Due(now.AddHours(1)), "同一天重启不重复全盘预览");
                TestAssert.Equal(ScanScope.User | ScanScope.Drives, next.Due(now.AddDays(1)), "次日恢复全盘预览资格");
            }
            var entry = new DriveSweepPreviewEntry { SourcePath = Path.Combine(root, "previous.pptx"), SizeBytes = 10 };
            DriveSweepPreviewManager.SavePreview(config.LibraryRoot, new List<DriveSweepPreviewEntry> { entry }, now);
            var before = DriveSweepPreviewManager.TryLoadPreview(config.LibraryRoot);
            using (var drives = new DriveSweeper(config, p => false, new[] { Path.Combine(root, "Documents") },
                null, null, null, null, null, null, null, null, 6, 100, 100))
            {
                var result = drives.SweepWithSummary(() => true);
                var after = DriveSweepPreviewManager.TryLoadPreview(config.LibraryRoot);
                TestAssert.True(!result.Completed && before != null && after != null && before.BatchId == after.BatchId,
                    "负载中断保留原完整预览");
            }
        }

        private static void CheckBrowserRename(string root, AppConfig config)
        {
            string downloads = Path.Combine(root, "Downloads");
            Directory.CreateDirectory(downloads);
            using (var queue = new SerialMoveQueue(null, null, null, null))
            using (var watcher = new DownloadFolderWatcher(config, p => queue.CollectDownload(p, true),
                () => queue.Paused, new[] { downloads }, p => queue.CollectDownload(p, false)))
            {
                queue.Configure(config, null, null);
                watcher.Start();
                string partial = Write(downloads, "牛顿运动定律.pptx.crdownload", "new physics presentation");
                string final = Path.ChangeExtension(partial, null);
                Thread.Sleep(1100);
                TestAssert.True(File.Exists(partial) && queue.PendingCount == 0, "真实队列不搬运下载中的临时文件");
                var clock = Stopwatch.StartNew();
                File.Move(partial, final);
                bool moved = SpinWait.SpinUntil(() => !File.Exists(final), 10000) && queue.WaitForIdle(3000);
                TestAssert.True(moved && Directory.GetFiles(config.LibraryRoot, "*牛顿运动定律*.pptx", SearchOption.AllDirectories).Length == 1,
                    "下载完成改名后经真实监听、稳定性检查和移动入库");
                if (moved) Console.WriteLine("Browser rename to archive (ms) = " + clock.ElapsedMilliseconds);
                TestAssert.True(CollectionStatus.Snapshot().Records.Any(r =>
                    r.FileName == Path.GetFileName(final) && r.Source == "下载" && r.Status == "已归档"), "收集记录只显示文件名、来源和处理结果");
            }
        }
    }
}
