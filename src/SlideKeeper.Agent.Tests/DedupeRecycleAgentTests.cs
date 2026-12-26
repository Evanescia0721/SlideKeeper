using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent.Tests
{
    internal static class DedupeRecycleAgentTests
    {
        public static void RunAll()
        {
            TestQueueMoveDedupeBothSitesAndCopyPreservesSource();
            TestQueueAbortsWhenSourceChangedAfterHashAndRescansNextRound();
            TestQueuePreservesSourceWhenRecycleFails();
            TestAgentServiceHostStartupPurges31DayAndKeeps29Day();
        }

        private static void TestQueueMoveDedupeBothSitesAndCopyPreservesSource()
        {
            string tempDir = CreateTempSubDir("agent_recycle_both");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string dropDir = Path.Combine(tempDir, "Drop");
                string usbDir = Path.Combine(tempDir, "Usb");
                string mathDir = Path.Combine(libRoot, "数学", "2026-12");
                string physDir = Path.Combine(libRoot, "物理", "2026-12");
                string cfgDir = Path.Combine(libRoot, "_Config");
                Directory.CreateDirectory(mathDir);
                Directory.CreateDirectory(physDir);
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(dropDir);
                Directory.CreateDirectory(usbDir);

                string logFile = Path.Combine(cfgDir, "agent.log");
                AgentLog.Configure(logFile);

                DateTime now = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Local);
                var cfg = ConfigManager.LoadOrCreateDefaults(cfgDir);
                cfg.Config.LibraryRoot = libRoot;
                ConfigManager.SaveAppConfig(cfgDir, cfg.Config);

                byte[] fpBytes = BuildPatternBytes(150 * 1024, 13);
                byte[] samePathBytes = BuildPatternBytes(152 * 1024, 23);

                // 1) 库内已有指纹原件（索引可查）
                string libFpOrig = Path.Combine(mathDir, "1212_函数单调性.pptx");
                File.WriteAllBytes(libFpOrig, fpBytes);
                LibraryIndexManager.UpsertFile(libRoot, libFpOrig, "数学", fpBytes.Length, now, now, false);

                // 2) 库内已有同目标路径原件（刻意不写索引，使之走 ResolveUniqueDestination == null 分支）
                string libSameOrig = Path.Combine(physDir, "1212_动量守恒.pptx");
                File.WriteAllBytes(libSameOrig, samePathBytes);

                string moveFpSrc = Path.Combine(dropDir, "函数单调性_异名重复.pptx");
                string copyDupSrc = Path.Combine(usbDir, "U盘函数单调性副本.pptx");
                string moveSameSrc = Path.Combine(dropDir, "动量守恒.pptx");
                File.WriteAllBytes(moveFpSrc, fpBytes);
                File.WriteAllBytes(copyDupSrc, fpBytes);
                File.WriteAllBytes(moveSameSrc, samePathBytes);
                File.SetLastWriteTime(moveSameSrc, now);

                using (var queue = new SerialMoveQueue(
                    _ => true,
                    _ => false,
                    () => now,
                    null))
                {
                    queue.Configure(cfg.Config, cfg.Rules, cfg.Schedule);
                    queue.Start();

                    // 调用点 1：指纹查重命中（Move）
                    TestAssert.True(queue.MoveToLibrary(moveFpSrc), "指纹重复 Move 入队成功");
                    TestAssert.True(queue.WaitForIdle(5000), "指纹重复 Move 处理完成");
                    TestAssert.False(File.Exists(moveFpSrc), "指纹重复 Move 后原路径消失");
                    TestAssert.True(File.Exists(libFpOrig), "库内指纹原件保留");

                    // Copy 语义不变：不删源、不入回收区
                    TestAssert.True(queue.CopyToLibrary(copyDupSrc, UsbRecentCapturer.UsbMaxFileSizeMB), "Copy 模式重复文件入队返回 true");
                    TestAssert.True(queue.WaitForIdle(5000), "Copy 模式重复处理完成");
                    TestAssert.True(File.Exists(copyDupSrc), "Copy 模式重复文件绝对保留源文件且不入回收区");

                    // 调用点 2：目标同路径重复（Move）
                    TestAssert.True(queue.MoveToLibrary(moveSameSrc), "目标同路径重复 Move 入队成功");
                    TestAssert.True(queue.WaitForIdle(5000), "目标同路径重复 Move 处理完成");
                    TestAssert.False(File.Exists(moveSameSrc), "目标同路径重复 Move 后原路径消失");
                    TestAssert.True(File.Exists(libSameOrig), "库内目标同路径原件保留");
                }

                List<OperationLogEntry> entries = OperationLogManager.LoadEntries(libRoot);
                TestAssert.Equal(2, entries.Count, "仅两条 Move 判重写入 DedupeRecycle 记录（Copy 不写）");
                TestAssert.Equal(OperationLogEntry.ActionDedupeRecycle, entries[0].Action, "第 1 条为 DedupeRecycle");
                TestAssert.Equal(moveFpSrc, entries[0].SourcePath, "第 1 条 SourcePath 匹配");
                TestAssert.Equal(libFpOrig, entries[0].DuplicateLibraryPath, "第 1 条记录库内指纹重复路径");
                TestAssert.True(File.Exists(entries[0].RecyclePath), "第 1 份原件在回收区");
                TestAssert.True(FilesEqualBytes(entries[0].RecyclePath, fpBytes), "第 1 份回收件逐字节一致");

                TestAssert.Equal(OperationLogEntry.ActionDedupeRecycle, entries[1].Action, "第 2 条为 DedupeRecycle");
                TestAssert.Equal(moveSameSrc, entries[1].SourcePath, "第 2 条 SourcePath 匹配");
                TestAssert.Equal(libSameOrig, entries[1].DuplicateLibraryPath, "第 2 条记录库内同路径重复路径");
                TestAssert.True(File.Exists(entries[1].RecyclePath), "第 2 份原件在回收区");
                TestAssert.True(FilesEqualBytes(entries[1].RecyclePath, samePathBytes), "第 2 份回收件逐字节一致");

                // 连续撤销两次
                UndoArchiveResult u2 = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.True(u2.Success && u2.RestoredSourcePath == moveSameSrc, "撤销目标同路径判重恢复原位");
                TestAssert.True(FilesEqualBytes(moveSameSrc, samePathBytes), "第 2 份撤销逐字节一致");

                UndoArchiveResult u1 = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.True(u1.Success && u1.RestoredSourcePath == moveFpSrc, "撤销指纹判重恢复原位");
                TestAssert.True(FilesEqualBytes(moveFpSrc, fpBytes), "第 1 份撤销逐字节一致");
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestQueueAbortsWhenSourceChangedAfterHashAndRescansNextRound()
        {
            string tempDir = CreateTempSubDir("agent_recycle_changed");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string dropDir = Path.Combine(tempDir, "Drop");
                string mathDir = Path.Combine(libRoot, "数学", "2026-12");
                string cfgDir = Path.Combine(libRoot, "_Config");
                Directory.CreateDirectory(mathDir);
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(dropDir);

                string logFile = Path.Combine(cfgDir, "agent.log");
                AgentLog.Configure(logFile);

                DateTime now = new DateTime(2026, 12, 12, 11, 0, 0, DateTimeKind.Local);
                var cfg = ConfigManager.LoadOrCreateDefaults(cfgDir);
                cfg.Config.LibraryRoot = libRoot;
                ConfigManager.SaveAppConfig(cfgDir, cfg.Config);

                byte[] origBytes = BuildPatternBytes(140 * 1024, 31);
                byte[] editedBytes = BuildPatternBytes(144 * 1024, 47);

                string libOrig = Path.Combine(mathDir, "1212_微积分.pptx");
                File.WriteAllBytes(libOrig, origBytes);
                LibraryIndexManager.UpsertFile(libRoot, libOrig, "数学", origBytes.Length, now, now, false);

                string srcChangedSize = Path.Combine(dropDir, "数学_微积分_待改.pptx");
                File.WriteAllBytes(srcChangedSize, origBytes);
                File.SetLastWriteTime(srcChangedSize, now);

                string srcChangedTime = Path.Combine(dropDir, "微积分_改时间.pptx");
                File.WriteAllBytes(srcChangedTime, origBytes);
                DateTime mtimeUtc = new DateTime(2026, 12, 10, 5, 0, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(srcChangedTime, mtimeUtc);

                using (var queue = new SerialMoveQueue(
                    _ => true,
                    _ => false,
                    () => now,
                    null))
                {
                    queue.Configure(cfg.Config, cfg.Rules, cfg.Schedule);
                    queue.Start();

                    // 1) 哈希后改大小 -> 中止、留原地；撤钩后下轮扫描可正常重判归档
                    queue.BeforeDedupeRecycleHookForTest = p =>
                    {
                        if (string.Equals(p, srcChangedSize, StringComparison.OrdinalIgnoreCase))
                        {
                            File.WriteAllBytes(p, editedBytes);
                            File.SetLastWriteTime(p, now);
                        }
                    };

                    TestAssert.True(queue.MoveToLibrary(srcChangedSize), "待改大小文件首次入队");
                    TestAssert.True(queue.WaitForIdle(5000), "待改大小文件首轮结束");
                    TestAssert.True(File.Exists(srcChangedSize), "哈希后改大小中止判重，原件保留在原地");
                    TestAssert.True(FilesEqualBytes(srcChangedSize, editedBytes), "哈希后修改的新内容完整保留");
                    TestAssert.Equal(0, OperationLogManager.GetEntryCount(libRoot), "中止后不记撤销日志");
                    TestAssert.False(Directory.Exists(DedupeRecycleManager.GetRecycleRoot(libRoot)), "中止后不写回收区");

                    // 2) 哈希后仅改时间 -> 中止、留原地
                    queue.BeforeDedupeRecycleHookForTest = p =>
                    {
                        if (string.Equals(p, srcChangedTime, StringComparison.OrdinalIgnoreCase))
                        {
                            File.SetLastWriteTimeUtc(p, mtimeUtc.AddMinutes(10));
                        }
                    };

                    TestAssert.True(queue.MoveToLibrary(srcChangedTime), "改时间文件入队");
                    TestAssert.True(queue.WaitForIdle(5000), "改时间文件处理结束");
                    TestAssert.True(File.Exists(srcChangedTime), "哈希后仅改时间同样中止判重，原件保留");
                    TestAssert.Equal(0, OperationLogManager.GetEntryCount(libRoot), "改时间中止不写撤销日志");

                    // 3) 下轮扫描重新判定（关闭注入钩子后）：srcChangedSize 内容已不同应正常入库为 _2
                    queue.BeforeDedupeRecycleHookForTest = null;
                    TestAssert.True(queue.MoveToLibrary(srcChangedSize), "下轮扫描允许重新入队判定");
                    TestAssert.True(queue.WaitForIdle(5000), "下轮扫描重新归档完成");
                    TestAssert.False(File.Exists(srcChangedSize), "下轮重新判定后新内容已正常归档移走");
                    string expectedNewDest = Path.Combine(mathDir, "1212_数学_微积分_待改.pptx");
                    TestAssert.True(File.Exists(expectedNewDest), "修改后内容非重复，正常归档至目标路径");
                    TestAssert.True(FilesEqualBytes(expectedNewDest, editedBytes), "归档文件内容为修改后新字节");
                }

                string logContent = File.ReadAllText(logFile, new UTF8Encoding(false));
                TestAssert.True(logContent.Contains("[WARN]") && logContent.Contains("中止本次判重"), "哈希后变化中止输出警告日志");
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestQueuePreservesSourceWhenRecycleFails()
        {
            string tempDir = CreateTempSubDir("agent_recycle_fail");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string dropDir = Path.Combine(tempDir, "Drop");
                string mathDir = Path.Combine(libRoot, "数学", "2026-12");
                string cfgDir = Path.Combine(libRoot, "_Config");
                Directory.CreateDirectory(mathDir);
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(dropDir);

                string logFile = Path.Combine(cfgDir, "agent.log");
                AgentLog.Configure(logFile);

                DateTime now = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Local);
                var cfg = ConfigManager.LoadOrCreateDefaults(cfgDir);
                cfg.Config.LibraryRoot = libRoot;
                ConfigManager.SaveAppConfig(cfgDir, cfg.Config);

                byte[] payload = BuildPatternBytes(128 * 1024, 59);
                string libOrig = Path.Combine(mathDir, "1212_概率论.pptx");
                string srcDup = Path.Combine(dropDir, "概率论副本.pptx");
                File.WriteAllBytes(libOrig, payload);
                File.WriteAllBytes(srcDup, payload);
                LibraryIndexManager.UpsertFile(libRoot, libOrig, "数学", payload.Length, now, now, false);

                // 用同名文件占用 _Config/recycle 导致回收写入失败
                File.WriteAllText(DedupeRecycleManager.GetRecycleRoot(libRoot), "occupied");

                using (var queue = new SerialMoveQueue(
                    _ => true,
                    _ => false,
                    () => now,
                    null))
                {
                    queue.Configure(cfg.Config, cfg.Rules, cfg.Schedule);
                    queue.Start();

                    TestAssert.True(queue.MoveToLibrary(srcDup), "失败安全测试入队成功");
                    TestAssert.True(queue.WaitForIdle(5000), "失败安全测试处理完成");
                    TestAssert.True(File.Exists(srcDup), "回收写入失败时原件必须保留在原地");
                    TestAssert.True(FilesEqualBytes(srcDup, payload), "回收写入失败时原件内容无损");
                    TestAssert.Equal(0, OperationLogManager.GetEntryCount(libRoot), "回收写入失败时不记录撤销日志");
                }

                string logContent = File.ReadAllText(logFile, new UTF8Encoding(false));
                TestAssert.True(logContent.Contains("[WARN]"), "回收写入失败记警告日志");
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestAgentServiceHostStartupPurges31DayAndKeeps29Day()
        {
            string tempDir = CreateTempSubDir("agent_host_purge");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string dropDir = Path.Combine(tempDir, "Drop");
                string cfgDir = Path.Combine(libRoot, "_Config");
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(dropDir);

                var loaded = ConfigManager.LoadOrCreateDefaults(cfgDir);
                loaded.Config.LibraryRoot = libRoot;
                loaded.Config.FirstRunCompleted = true;
                ConfigManager.SaveAppConfig(cfgDir, loaded.Config);

                DateTime startupNow = new DateTime(2026, 12, 12, 8, 30, 0, DateTimeKind.Local);
                DateTime day31Ago = startupNow.AddDays(-31);
                DateTime day29Ago = startupNow.AddDays(-29);

                byte[] bytes31 = BuildPatternBytes(32 * 1024, 7);
                byte[] bytes29 = BuildPatternBytes(32 * 1024, 9);
                string dupLib = Path.Combine(libRoot, "英语", "2026-11", "1110_语法.pptx");
                Directory.CreateDirectory(Path.GetDirectoryName(dupLib));
                File.WriteAllBytes(dupLib, bytes31);

                string src31 = Path.Combine(dropDir, "语法_31天前.pptx");
                string src29 = Path.Combine(dropDir, "语法_29天前.pptx");
                File.WriteAllBytes(src31, bytes31);
                File.WriteAllBytes(src29, bytes29);

                SourceFileSnapshot s31;
                SourceFileSnapshot s29;
                DedupeRecycleManager.TryCaptureSourceSnapshot(src31, out s31);
                DedupeRecycleManager.TryCaptureSourceSnapshot(src29, out s29);
                DedupeRecycleResult r31 = DedupeRecycleManager.MoveDuplicateToRecycle(libRoot, src31, dupLib, "英语", s31, day31Ago);
                DedupeRecycleResult r29 = DedupeRecycleManager.MoveDuplicateToRecycle(libRoot, src29, dupLib, "英语", s29, day29Ago);
                TestAssert.True(r31.Success && r29.Success, "预置 31 天与 29 天回收件成功");

                using (var host = new AgentServiceHost(
                    libRoot,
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
                        LibraryDateRepairRunnerOverride = _ => new LibraryDateRepairSummary { Completed = true },
                        NowProviderOverride = () => startupNow
                    }))
                {
                    host.Start();
                    TestAssert.True(host.IsInitialized, "AgentServiceHost 启动初始化成功");
                }

                TestAssert.False(File.Exists(r31.RecyclePath), "Agent 启动时已清理 31 天前过期回收件");
                TestAssert.True(File.Exists(r29.RecyclePath), "Agent 启动时保留 29 天前回收件");

                List<OperationLogEntry> entries = OperationLogManager.LoadEntries(libRoot);
                TestAssert.Equal(2, entries.Count, "日志条目数保持 2 条");
                TestAssert.True(entries[0].IsExpired, "Agent 启动已将 31 天前记录标记为过期");
                TestAssert.False(entries[1].IsExpired, "29 天前记录保持未过期");

                UndoArchiveResult u29 = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.True(u29.Success, "29 天前保留项可正常撤销恢复");
                UndoArchiveResult u31 = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.False(u31.Success, "31 天前已清理项撤销明确失败");
                TestAssert.Equal("RecycleExpired", u31.ErrorCode, "31 天前撤销报 RecycleExpired");
            }
            finally
            {
                AgentLog.Reset();
                TryDeleteDirectory(tempDir);
            }
        }

        private static byte[] BuildPatternBytes(int length, int seed)
        {
            byte[] buf = new byte[length];
            for (int i = 0; i < buf.Length; i++)
            {
                buf[i] = (byte)((i * seed + 11) & 0xFF);
            }

            return buf;
        }

        private static bool FilesEqualBytes(string path, byte[] expected)
        {
            if (!File.Exists(path))
            {
                return false;
            }

            byte[] actual = File.ReadAllBytes(path);
            if (actual.Length != expected.Length)
            {
                return false;
            }

            for (int i = 0; i < actual.Length; i++)
            {
                if (actual[i] != expected[i])
                {
                    return false;
                }
            }

            return true;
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
                    foreach (string f in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
                    {
                        try
                        {
                            File.SetAttributes(f, FileAttributes.Normal);
                        }
                        catch
                        {
                        }
                    }

                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }
    }
}
