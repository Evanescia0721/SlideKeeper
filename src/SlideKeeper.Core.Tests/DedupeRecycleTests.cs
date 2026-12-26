using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core.Tests
{
    internal static class DedupeRecycleTests
    {
        public static void RunAll()
        {
            TestRecycleAndByteForByteUndo();
            TestUndoWhenOriginalPathOccupiedResolvesUniqueName();
            TestCrossVolumePartMoveToRecycle();
            TestAbortWhenSourceChangedOrMissingAfterHash();
            TestPreserveOriginalWhenRecycleMoveOrLogFails();
            TestRetentionPurge31DaysExpiredAnd29DaysKept();
            TestDriveSweepPreviewConfirmDedupeUsesRecycle();
        }

        private static void TestRecycleAndByteForByteUndo()
        {
            string tempDir = CreateTempSubDir("recycle_undo");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string mathDir = Path.Combine(libRoot, "数学", "2026-12");
                string dropDir = Path.Combine(tempDir, "Drop");
                Directory.CreateDirectory(mathDir);
                Directory.CreateDirectory(dropDir);

                byte[] payload = BuildPatternBytes(180 * 1024, 17);
                string libFile = Path.Combine(mathDir, "1212_三角函数.pptx");
                string dupSrc = Path.Combine(dropDir, "三角函数_副本.pptx");
                File.WriteAllBytes(libFile, payload);
                File.WriteAllBytes(dupSrc, payload);

                DateTime now = new DateTime(2026, 12, 12, 10, 30, 0, DateTimeKind.Local);
                DateTime mtimeUtc = new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(dupSrc, mtimeUtc);
                LibraryIndexManager.UpsertFile(libRoot, libFile, "数学", payload.Length, now, now, false);

                string matchedDup;
                SourceFileSnapshot snapshot;
                bool found = FileFingerprintHelper.FindDuplicateInLibrary(libRoot, dupSrc, out matchedDup, out snapshot);
                TestAssert.True(found, "FindDuplicateInLibrary 命中库内同内容文件");
                TestAssert.NotNull(snapshot, "判重哈希时捕获源大小+修改时间快照");
                TestAssert.Equal((long)payload.Length, snapshot.SizeBytes, "快照记录准确文件大小");
                TestAssert.Equal(mtimeUtc.Ticks, snapshot.LastWriteTimeUtc.Ticks, "快照记录准确 LastWriteTimeUtc");

                DedupeRecycleResult recycleRes = DedupeRecycleManager.MoveDuplicateToRecycle(
                    libRoot,
                    dupSrc,
                    matchedDup,
                    "数学",
                    snapshot,
                    now);
                TestAssert.True(recycleRes.Success, "判重回收成功");
                TestAssert.Equal(DedupeRecycleOutcome.Recycled, recycleRes.Outcome, "返回 Recycled 结果");
                TestAssert.False(File.Exists(dupSrc), "判重回收后源路径文件已消失");
                TestAssert.True(File.Exists(recycleRes.RecyclePath), "原件实际落盘在回收区");
                TestAssert.True(
                    recycleRes.RecyclePath.StartsWith(
                        Path.Combine(DedupeRecycleManager.GetRecycleRoot(libRoot), "2026-12-12"),
                        StringComparison.OrdinalIgnoreCase),
                    "回收路径落在 _Config/recycle/yyyy-MM-dd 日期夹下");
                TestAssert.True(
                    Path.GetFileName(recycleRes.RecyclePath).EndsWith("_三角函数_副本.pptx", StringComparison.Ordinal),
                    "回收文件名保持 唯一名_原文件名 格式");
                TestAssert.True(FilesEqualBytes(recycleRes.RecyclePath, payload), "回收区文件与原件逐字节一致");
                TestAssert.True(File.Exists(libFile), "库内重复原文件完整保留");

                List<OperationLogEntry> entries = OperationLogManager.LoadEntries(libRoot);
                TestAssert.Equal(1, entries.Count, "写入 1 条可撤销日志");
                OperationLogEntry rec = entries[0];
                TestAssert.Equal(OperationLogEntry.ActionDedupeRecycle, rec.Action, "日志 Action 为 DedupeRecycle");
                TestAssert.Equal(dupSrc, rec.SourcePath, "日志记录原路径");
                TestAssert.Equal(recycleRes.RecyclePath, rec.RecyclePath, "日志记录回收路径");
                TestAssert.Equal(matchedDup, rec.DuplicateLibraryPath, "日志记录库内重复件路径");
                TestAssert.Equal((long)payload.Length, rec.SizeBytes, "日志记录文件大小");
                TestAssert.Equal("数学", rec.Subject, "日志记录学科");
                TestAssert.False(string.IsNullOrWhiteSpace(rec.Timestamp), "日志记录时间");
                TestAssert.False(rec.IsExpired, "新记录未标记过期");

                UndoArchiveResult undoRes = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.True(undoRes.Success, "撤销判重回收成功");
                TestAssert.Equal(OperationLogEntry.ActionDedupeRecycle, undoRes.Action, "撤销结果标记 DedupeRecycle");
                TestAssert.False(undoRes.RestoredWithRename, "原路径空闲时无需改名恢复");
                TestAssert.Equal(dupSrc, undoRes.RestoredSourcePath, "撤销还原到原路径");
                TestAssert.True(File.Exists(dupSrc), "撤销后原路径文件恢复");
                TestAssert.False(File.Exists(recycleRes.RecyclePath), "撤销后回收区原件已移出");
                TestAssert.True(FilesEqualBytes(dupSrc, payload), "撤销后恢复文件逐字节与原件一致");
                TestAssert.True(File.Exists(libFile), "撤销回收件不影响库内既有文件");
                TestAssert.Equal(0, OperationLogManager.GetEntryCount(libRoot), "撤销后日志条目已移除");

                var restoredInfo = new FileInfo(dupSrc);
                TestAssert.True(
                    UndoExemptionManager.ShouldExemptAndPruneIfChanged(libRoot, dupSrc, restoredInfo.Length, restoredInfo.LastWriteTimeUtc),
                    "撤销判重回收后自动写入防回吸豁免记录");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestUndoWhenOriginalPathOccupiedResolvesUniqueName()
        {
            string tempDir = CreateTempSubDir("recycle_occupied_undo");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string dropDir = Path.Combine(tempDir, "Drop");
                Directory.CreateDirectory(Path.Combine(libRoot, "物理", "2026-12"));
                Directory.CreateDirectory(dropDir);

                byte[] originalBytes = BuildPatternBytes(140 * 1024, 29);
                byte[] occupierBytesA = Encoding.UTF8.GetBytes("occupier-A-do-not-overwrite");
                byte[] occupierBytesB = Encoding.UTF8.GetBytes("occupier-B-also-present");

                string libDup = Path.Combine(libRoot, "物理", "2026-12", "1212_电磁学.pptx");
                string srcPath = Path.Combine(dropDir, "电磁学.pptx");
                File.WriteAllBytes(libDup, originalBytes);
                File.WriteAllBytes(srcPath, originalBytes);

                DateTime now = new DateTime(2026, 12, 12, 11, 0, 0, DateTimeKind.Local);
                SourceFileSnapshot snap;
                TestAssert.True(DedupeRecycleManager.TryCaptureSourceSnapshot(srcPath, out snap), "捕获源快照");
                DedupeRecycleResult r1 = DedupeRecycleManager.MoveDuplicateToRecycle(libRoot, srcPath, libDup, "物理", snap, now);
                TestAssert.True(r1.Success, "第 1 份入回收区成功");

                // 占用原路径
                File.WriteAllBytes(srcPath, occupierBytesA);
                UndoArchiveResult undo1 = OperationLogManager.UndoLatestArchive(libRoot);
                string expectedRename1 = Path.Combine(dropDir, "电磁学 (已恢复).pptx");
                TestAssert.True(undo1.Success, "原路径被占用时判重撤销仍成功落唯一名");
                TestAssert.True(undo1.RestoredWithRename, "标记 RestoredWithRename=true");
                TestAssert.Equal(expectedRename1, undo1.RestoredSourcePath, "RestoredSourcePath 报实际唯一落点");
                TestAssert.True(undo1.Message != null && undo1.Message.Contains(expectedRename1), "撤销结果 Message 明确报实际落点路径");
                TestAssert.True(FilesEqualBytes(srcPath, occupierBytesA), "原路径已有占用文件绝不被覆盖");
                TestAssert.True(FilesEqualBytes(expectedRename1, originalBytes), "恢复唯一名文件逐字节还原原件内容");

                // 再入回收区一次，且原路径与 "(已恢复)" 同时被占用 -> 落 "(已恢复 2)"
                File.WriteAllBytes(srcPath + ".tmpcopy", originalBytes);
                string srcPath2 = Path.Combine(dropDir, "电磁学2.pptx");
                File.Move(srcPath + ".tmpcopy", srcPath2);
                SourceFileSnapshot snap2;
                DedupeRecycleManager.TryCaptureSourceSnapshot(srcPath2, out snap2);
                DedupeRecycleResult r2 = DedupeRecycleManager.MoveDuplicateToRecycle(libRoot, srcPath2, libDup, "物理", snap2, now);
                TestAssert.True(r2.Success, "第 2 份入回收区成功");

                File.WriteAllBytes(srcPath2, occupierBytesA);
                File.WriteAllBytes(Path.Combine(dropDir, "电磁学2 (已恢复).pptx"), occupierBytesB);
                UndoArchiveResult undo2 = OperationLogManager.UndoLatestArchive(libRoot);
                string expectedRename2 = Path.Combine(dropDir, "电磁学2 (已恢复 2).pptx");
                TestAssert.True(undo2.Success, "双重占用时递增生成 (已恢复 2) 成功");
                TestAssert.Equal(expectedRename2, undo2.RestoredSourcePath, "双重占用落点为 (已恢复 2)");
                TestAssert.True(FilesEqualBytes(srcPath2, occupierBytesA), "双重占用下原文件未被覆盖");
                TestAssert.True(FilesEqualBytes(Path.Combine(dropDir, "电磁学2 (已恢复).pptx"), occupierBytesB), "已有 (已恢复) 未被覆盖");
                TestAssert.True(FilesEqualBytes(expectedRename2, originalBytes), "第 2 次恢复文件逐字节一致");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestCrossVolumePartMoveToRecycle()
        {
            string tempDir = CreateTempSubDir("recycle_cross_vol");
            try
            {
                string libRoot = Path.Combine(tempDir, "VolLib");
                string dropDir = Path.Combine(tempDir, "VolUsb");
                Directory.CreateDirectory(Path.Combine(libRoot, "化学", "2026-12"));
                Directory.CreateDirectory(dropDir);

                byte[] payload = BuildPatternBytes(250 * 1024, 53);
                string libDup = Path.Combine(libRoot, "化学", "2026-12", "1212_有机化学.pptx");
                string srcFile = Path.Combine(dropDir, "有机化学.pptx");
                File.WriteAllBytes(libDup, payload);
                File.WriteAllBytes(srcFile, payload);
                File.SetAttributes(srcFile, FileAttributes.ReadOnly);

                DateTime mtimeUtc = new DateTime(2026, 12, 11, 7, 15, 0, DateTimeKind.Utc);
                File.SetAttributes(srcFile, FileAttributes.Normal);
                File.SetLastWriteTimeUtc(srcFile, mtimeUtc);
                File.SetAttributes(srcFile, FileAttributes.ReadOnly);

                SourceFileSnapshot snap;
                TestAssert.True(DedupeRecycleManager.TryCaptureSourceSnapshot(srcFile, out snap), "跨卷只读源快照捕获成功");

                DateTime now = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Local);
                DedupeRecycleResult crossRes = DedupeRecycleManager.MoveDuplicateToRecycleCore(
                    libRoot,
                    srcFile,
                    libDup,
                    "化学",
                    snap,
                    now,
                    null,
                    FileSafetyHelper.SafeMoveCrossVolume,
                    null);

                TestAssert.True(crossRes.Success, "跨卷 .part+校验路线移入回收区成功");
                TestAssert.False(File.Exists(srcFile), "跨卷回收后只读源文件已删除");
                TestAssert.True(File.Exists(crossRes.RecyclePath), "跨卷回收后目标文件落盘");
                TestAssert.True(FilesEqualBytes(crossRes.RecyclePath, payload), "跨卷回收文件内容逐字节一致");
                TestAssert.Equal(mtimeUtc.Ticks, new FileInfo(crossRes.RecyclePath).LastWriteTimeUtc.Ticks, "跨卷回收保留原修改时间戳");
                TestAssert.Equal(
                    0,
                    Directory.GetFiles(Path.GetDirectoryName(crossRes.RecyclePath), "*.part").Length,
                    "跨卷回收后无残留 .part 临时文件");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestAbortWhenSourceChangedOrMissingAfterHash()
        {
            string tempDir = CreateTempSubDir("recycle_source_changed");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string dropDir = Path.Combine(tempDir, "Drop");
                Directory.CreateDirectory(Path.Combine(libRoot, "生物", "2026-12"));
                Directory.CreateDirectory(dropDir);

                byte[] payload = BuildPatternBytes(120 * 1024, 41);
                string libDup = Path.Combine(libRoot, "生物", "2026-12", "1212_遗传规律.pptx");
                File.WriteAllBytes(libDup, payload);
                DateTime now = new DateTime(2026, 12, 12, 14, 0, 0, DateTimeKind.Local);
                LibraryIndexManager.UpsertFile(libRoot, libDup, "生物", payload.Length, now, now, false);

                // 场景 A：哈希后大小改变 -> 中止、保留原件
                string srcSizeChanged = Path.Combine(dropDir, "遗传_改大小.pptx");
                File.WriteAllBytes(srcSizeChanged, payload);
                string matchedDup;
                SourceFileSnapshot snapSize;
                TestAssert.True(FileFingerprintHelper.FindDuplicateInLibrary(libRoot, srcSizeChanged, out matchedDup, out snapSize), "大小变更前哈希判重命中");

                byte[] modifiedBytes = BuildPatternBytes(122 * 1024, 77);
                File.WriteAllBytes(srcSizeChanged, modifiedBytes);

                var warnLogsA = new List<string>();
                DedupeRecycleResult sizeRes = DedupeRecycleManager.MoveDuplicateToRecycle(
                    libRoot,
                    srcSizeChanged,
                    matchedDup,
                    "生物",
                    snapSize,
                    now,
                    msg => warnLogsA.Add(msg));
                TestAssert.False(sizeRes.Success, "哈希后大小改变必须中止判重回收");
                TestAssert.Equal(DedupeRecycleOutcome.SourceChanged, sizeRes.Outcome, "大小改变返回 SourceChanged");
                TestAssert.True(File.Exists(srcSizeChanged), "大小改变中止后原件保留在原地");
                TestAssert.True(FilesEqualBytes(srcSizeChanged, modifiedBytes), "大小改变中止后新内容完整保留");
                TestAssert.True(warnLogsA.Count > 0, "大小改变中止后记录警告日志");
                TestAssert.Equal(0, OperationLogManager.GetEntryCount(libRoot), "大小改变中止时不写入撤销日志");
                TestAssert.False(Directory.Exists(DedupeRecycleManager.GetRecycleRoot(libRoot)), "大小改变中止时不创建回收文件");

                // 场景 B：哈希后仅修改时间变化（大小与字节不变）-> 中止、保留原件
                string srcTimeChanged = Path.Combine(dropDir, "遗传_改时间.pptx");
                File.WriteAllBytes(srcTimeChanged, payload);
                DateTime initialUtc = new DateTime(2026, 12, 10, 6, 0, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(srcTimeChanged, initialUtc);

                SourceFileSnapshot snapTime;
                TestAssert.True(FileFingerprintHelper.FindDuplicateInLibrary(libRoot, srcTimeChanged, out matchedDup, out snapTime), "时间变更前哈希判重命中");
                File.SetLastWriteTimeUtc(srcTimeChanged, initialUtc.AddMinutes(3));

                var warnLogsB = new List<string>();
                DedupeRecycleResult timeRes = DedupeRecycleManager.MoveDuplicateToRecycle(
                    libRoot,
                    srcTimeChanged,
                    matchedDup,
                    "生物",
                    snapTime,
                    now,
                    msg => warnLogsB.Add(msg));
                TestAssert.False(timeRes.Success, "哈希后修改时间变化必须中止判重回收");
                TestAssert.Equal(DedupeRecycleOutcome.SourceChanged, timeRes.Outcome, "时间变化返回 SourceChanged");
                TestAssert.True(File.Exists(srcTimeChanged), "时间变化中止后原件保留在原地");
                TestAssert.True(warnLogsB.Count > 0, "时间变化中止后记录警告日志");
                TestAssert.Equal(0, OperationLogManager.GetEntryCount(libRoot), "时间变化中止时不写入撤销日志");

                // 场景 C：哈希后源文件消失 -> 中止返回 SourceMissing
                string srcMissing = Path.Combine(dropDir, "遗传_已消失.pptx");
                File.WriteAllBytes(srcMissing, payload);
                SourceFileSnapshot snapMissing;
                TestAssert.True(FileFingerprintHelper.FindDuplicateInLibrary(libRoot, srcMissing, out matchedDup, out snapMissing), "消失前哈希判重命中");
                File.Delete(srcMissing);

                DedupeRecycleResult missRes = DedupeRecycleManager.MoveDuplicateToRecycle(
                    libRoot,
                    srcMissing,
                    matchedDup,
                    "生物",
                    snapMissing,
                    now);
                TestAssert.False(missRes.Success, "哈希后源文件消失返回失败");
                TestAssert.Equal(DedupeRecycleOutcome.SourceMissing, missRes.Outcome, "消失返回 SourceMissing");
                TestAssert.Equal(0, OperationLogManager.GetEntryCount(libRoot), "源文件消失时不写入撤销日志");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestPreserveOriginalWhenRecycleMoveOrLogFails()
        {
            string tempDir = CreateTempSubDir("recycle_failure_safety");
            try
            {
                DateTime now = new DateTime(2026, 12, 12, 15, 0, 0, DateTimeKind.Local);
                byte[] payload = BuildPatternBytes(96 * 1024, 61);

                // 1. 回收目录被同名文件阻塞（模拟只读/不可写回收目标）-> 原件保留
                string libBlocked = Path.Combine(tempDir, "LibBlocked");
                string dropBlocked = Path.Combine(tempDir, "DropBlocked");
                Directory.CreateDirectory(Path.Combine(libBlocked, "_Config"));
                Directory.CreateDirectory(dropBlocked);
                File.WriteAllText(DedupeRecycleManager.GetRecycleRoot(libBlocked), "blocker-file");

                string srcBlocked = Path.Combine(dropBlocked, "阻断测试.pptx");
                File.WriteAllBytes(srcBlocked, payload);
                SourceFileSnapshot snapBlocked;
                DedupeRecycleManager.TryCaptureSourceSnapshot(srcBlocked, out snapBlocked);

                var warnBlocked = new List<string>();
                DedupeRecycleResult blockedRes = DedupeRecycleManager.MoveDuplicateToRecycle(
                    libBlocked,
                    srcBlocked,
                    Path.Combine(libBlocked, "数学", "2026-12", "1212_阻断测试.pptx"),
                    "数学",
                    snapBlocked,
                    now,
                    msg => warnBlocked.Add(msg));
                TestAssert.False(blockedRes.Success, "回收目标不可创建时返回失败");
                TestAssert.Equal(DedupeRecycleOutcome.MoveFailed, blockedRes.Outcome, "回收目标被占返回 MoveFailed");
                TestAssert.True(File.Exists(srcBlocked), "回收目标失败时原件完整保留在原地");
                TestAssert.True(FilesEqualBytes(srcBlocked, payload), "回收目标失败时原件内容逐字节无损");
                TestAssert.True(warnBlocked.Count > 0, "回收目标失败记录警告日志");
                TestAssert.Equal(0, OperationLogManager.GetEntryCount(libBlocked), "回收目标失败时不写入撤销日志");

                // 2. 注入回收移动失败 -> 原件保留
                string libInjectMove = Path.Combine(tempDir, "LibInjectMove");
                Directory.CreateDirectory(Path.Combine(libInjectMove, "_Config"));
                string srcInjectMove = Path.Combine(dropBlocked, "注入移动失败.pptx");
                File.WriteAllBytes(srcInjectMove, payload);
                SourceFileSnapshot snapInjectMove;
                DedupeRecycleManager.TryCaptureSourceSnapshot(srcInjectMove, out snapInjectMove);

                DedupeRecycleResult injectMoveRes = DedupeRecycleManager.MoveDuplicateToRecycleCore(
                    libInjectMove,
                    srcInjectMove,
                    Path.Combine(libInjectMove, "数学", "2026-12", "dup.pptx"),
                    "数学",
                    snapInjectMove,
                    now,
                    null,
                    (s, d) => false,
                    null);
                TestAssert.False(injectMoveRes.Success, "注入回收移动失败返回 false");
                TestAssert.Equal(DedupeRecycleOutcome.MoveFailed, injectMoveRes.Outcome, "注入移动失败返回 MoveFailed");
                TestAssert.True(File.Exists(srcInjectMove), "注入移动失败后原件仍保留在原地");
                TestAssert.Equal(0, OperationLogManager.GetEntryCount(libInjectMove), "注入移动失败后无撤销日志");

                // 3. 真实磁盘撤销日志写入失败（.tmp 占用）-> 回滚回收移动，原件回到原地且回收区无残留
                string libLogFail = Path.Combine(tempDir, "LibLogFail");
                Directory.CreateDirectory(Path.Combine(libLogFail, "_Config"));
                string srcLogFail = Path.Combine(dropBlocked, "日志写入失败回滚.pptx");
                File.WriteAllBytes(srcLogFail, payload);
                SourceFileSnapshot snapLogFail;
                DedupeRecycleManager.TryCaptureSourceSnapshot(srcLogFail, out snapLogFail);

                Directory.CreateDirectory(OperationLogManager.GetLogPath(libLogFail) + ".tmp");
                var warnLogFail = new List<string>();
                DedupeRecycleResult logFailRes = DedupeRecycleManager.MoveDuplicateToRecycle(
                    libLogFail,
                    srcLogFail,
                    Path.Combine(libLogFail, "英语", "2026-12", "dup.pptx"),
                    "英语",
                    snapLogFail,
                    now,
                    msg => warnLogFail.Add(msg));

                TestAssert.False(logFailRes.Success, "撤销日志写盘失败时判重回收返回失败");
                TestAssert.Equal(DedupeRecycleOutcome.LogWriteFailed, logFailRes.Outcome, "撤销日志写盘失败返回 LogWriteFailed");
                TestAssert.True(File.Exists(srcLogFail), "撤销日志写入失败时自动回滚，原件完整保留在原路径");
                TestAssert.True(FilesEqualBytes(srcLogFail, payload), "回滚保留的原件内容逐字节无损");
                TestAssert.True(warnLogFail.Count > 0, "撤销日志写入失败记录警告日志");
                TestAssert.False(
                    Directory.Exists(Path.Combine(DedupeRecycleManager.GetRecycleRoot(libLogFail), "2026-12-12")),
                    "回滚后空日期夹被清理，回收区无残留孤立文件");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestRetentionPurge31DaysExpiredAnd29DaysKept()
        {
            string tempDir = CreateTempSubDir("recycle_retention");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string dropDir = Path.Combine(tempDir, "Drop");
                Directory.CreateDirectory(Path.Combine(libRoot, "历史", "2026-11"));
                Directory.CreateDirectory(dropDir);

                byte[] payload31 = BuildPatternBytes(64 * 1024, 11);
                byte[] payload29 = BuildPatternBytes(64 * 1024, 22);
                string dupLib = Path.Combine(libRoot, "历史", "2026-11", "1110_中国近代史.pptx");
                File.WriteAllBytes(dupLib, payload31);

                DateTime now = new DateTime(2026, 12, 12, 9, 0, 0, DateTimeKind.Local);
                DateTime day31Ago = now.AddDays(-31); // 2026-11-11
                DateTime day29Ago = now.AddDays(-29); // 2026-11-13

                // 先放入 31 天前（含 ReadOnly 属性测试）
                string src31 = Path.Combine(dropDir, "近代史_31天前.pptx");
                File.WriteAllBytes(src31, payload31);
                SourceFileSnapshot snap31;
                DedupeRecycleManager.TryCaptureSourceSnapshot(src31, out snap31);
                DedupeRecycleResult res31 = DedupeRecycleManager.MoveDuplicateToRecycle(libRoot, src31, dupLib, "历史", snap31, day31Ago);
                TestAssert.True(res31.Success, "31 天前回收件入回收区成功");
                File.SetAttributes(res31.RecyclePath, FileAttributes.ReadOnly);

                // 再放入 29 天前
                string src29 = Path.Combine(dropDir, "近代史_29天前.pptx");
                File.WriteAllBytes(src29, payload29);
                SourceFileSnapshot snap29;
                DedupeRecycleManager.TryCaptureSourceSnapshot(src29, out snap29);
                DedupeRecycleResult res29 = DedupeRecycleManager.MoveDuplicateToRecycle(libRoot, src29, dupLib, "历史", snap29, day29Ago);
                TestAssert.True(res29.Success, "29 天前回收件入回收区成功");

                // 放置非日期目录确保不被误删
                string nonDateDir = Path.Combine(DedupeRecycleManager.GetRecycleRoot(libRoot), "custom_keep");
                Directory.CreateDirectory(nonDateDir);
                string nonDateFile = Path.Combine(nonDateDir, "keep.txt");
                File.WriteAllText(nonDateFile, "keep");

                DedupeRecyclePurgeResult purgeRes = DedupeRecycleManager.PurgeExpired(libRoot, now);
                TestAssert.Equal(1, purgeRes.DeletedFiles, "清理 31 天前 1 个过期回收文件（含 ReadOnly）");
                TestAssert.Equal(1, purgeRes.DeletedDirs, "清理 31 天前 1 个空日期目录");
                TestAssert.Equal(1, purgeRes.MarkedExpiredRecords, "标记 1 条对应操作日志为过期");
                TestAssert.False(File.Exists(res31.RecyclePath), "31 天前回收文件已被物理清除");
                TestAssert.False(Directory.Exists(Path.GetDirectoryName(res31.RecyclePath)), "31 天前空日期夹已被清理");
                TestAssert.True(File.Exists(res29.RecyclePath), "29 天前回收文件完整保留");
                TestAssert.True(File.Exists(nonDateFile), "非日期目录不受清理影响");

                List<OperationLogEntry> afterPurge = OperationLogManager.LoadEntries(libRoot);
                TestAssert.Equal(2, afterPurge.Count, "过期清理保留日志记录并标记状态而不静默丢失");
                TestAssert.True(afterPurge[0].IsExpired, "31 天前记录已标记 IsExpired=true");
                TestAssert.False(string.IsNullOrWhiteSpace(afterPurge[0].ExpiredAt), "31 天前记录写入 ExpiredAt");
                TestAssert.False(afterPurge[1].IsExpired, "29 天前记录仍为 IsExpired=false");

                // 撤销第 1 次：命中较新的 29 天前记录 -> 正常还原
                UndoArchiveResult undo29 = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.True(undo29.Success, "29 天前未过期记录可正常撤销恢复");
                TestAssert.Equal(src29, undo29.RestoredSourcePath, "29 天前文件还原回原路径");
                TestAssert.True(FilesEqualBytes(src29, payload29), "29 天前还原文件逐字节一致");

                // 撤销第 2 次：命中 31 天前已过期记录 -> 明确失败并报过期
                UndoArchiveResult undo31 = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.False(undo31.Success, "已过期清理的回收件撤销返回失败");
                TestAssert.Equal("RecycleExpired", undo31.ErrorCode, "已过期撤销返回 RecycleExpired 错误码");
                TestAssert.True(undo31.Message != null && undo31.Message.Contains("过期"), "已过期撤销错误文案明确提示已过期清理");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestDriveSweepPreviewConfirmDedupeUsesRecycle()
        {
            string tempDir = CreateTempSubDir("recycle_drive_sweep");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string scanDir = Path.Combine(tempDir, "ScanD");
                string mathDir = Path.Combine(libRoot, "数学", "2026-12");
                string physDir = Path.Combine(libRoot, "物理", "2026-12");
                Directory.CreateDirectory(Path.Combine(libRoot, "_Config"));
                Directory.CreateDirectory(mathDir);
                Directory.CreateDirectory(physDir);
                Directory.CreateDirectory(scanDir);

                var cfg = new AppConfig { LibraryRoot = libRoot, DriveSweepConfirmed = false };
                var rules = ConfigManager.CreateDefaultRulesConfig();
                DateTime now = new DateTime(2026, 12, 12, 16, 0, 0, DateTimeKind.Local);

                byte[] fpBytes = BuildPatternBytes(150 * 1024, 33);
                byte[] samePathBytes = BuildPatternBytes(155 * 1024, 44);

                // 1) 库内已有同内容不同名（命中 FindDuplicateInLibrary 分支）
                string libFpDup = Path.Combine(mathDir, "1212_库内原件.pptx");
                File.WriteAllBytes(libFpDup, fpBytes);
                LibraryIndexManager.UpsertFile(libRoot, libFpDup, "数学", fpBytes.Length, now, now, false);

                string previewFpSrc = Path.Combine(scanDir, "数学_不同名重复件.pptx");
                File.WriteAllBytes(previewFpSrc, fpBytes);

                // 2) 目标计划路径已存在同名同内容（命中 ResolveUniqueDestination == null 分支）
                //    注意：不写入库索引中该文件路径，使 FindDuplicateInLibrary 跳过而落入目标同路径重复分支
                string previewSamePathSrc = Path.Combine(scanDir, "牛顿力学专题.pptx");
                File.WriteAllBytes(previewSamePathSrc, samePathBytes);
                File.SetLastWriteTime(previewSamePathSrc, now);
                string plannedSamePathDest = Path.Combine(physDir, "1212_牛顿力学专题.pptx");
                File.WriteAllBytes(plannedSamePathDest, samePathBytes);

                var previewItems = new List<DriveSweepPreviewEntry>
                {
                    new DriveSweepPreviewEntry { SourcePath = previewFpSrc, Subject = "数学", SizeBytes = fpBytes.Length },
                    new DriveSweepPreviewEntry { SourcePath = previewSamePathSrc, Subject = "物理", SizeBytes = samePathBytes.Length }
                };
                TestAssert.True(DriveSweepPreviewManager.SavePreview(libRoot, previewItems, now), "保存全盘预览清单成功");

                DriveSweepConfirmResult confirmRes = DriveSweepPreviewManager.ExecuteConfirmedPreview(libRoot, cfg, rules, now);
                TestAssert.True(confirmRes.Completed, "全盘确认执行完成");
                TestAssert.Equal(2, confirmRes.DeduplicatedCount, "两处判重均走回收区并计入 DeduplicatedCount=2");
                TestAssert.Equal(0, confirmRes.FailedCount, "两处判重回收无失败");
                TestAssert.False(File.Exists(previewFpSrc), "全盘指纹重复源路径已消失");
                TestAssert.False(File.Exists(previewSamePathSrc), "全盘同路径重复源路径已消失");
                TestAssert.True(File.Exists(libFpDup), "库内指纹原件保留");
                TestAssert.True(File.Exists(plannedSamePathDest), "库内同路径原件保留");

                List<OperationLogEntry> logEntries = OperationLogManager.LoadEntries(libRoot);
                TestAssert.Equal(2, logEntries.Count, "全盘两处判重均写入 DedupeRecycle 可撤销日志");
                TestAssert.Equal(OperationLogEntry.ActionDedupeRecycle, logEntries[0].Action, "第 1 条日志为 DedupeRecycle");
                TestAssert.Equal(OperationLogEntry.ActionDedupeRecycle, logEntries[1].Action, "第 2 条日志为 DedupeRecycle");
                TestAssert.True(File.Exists(logEntries[0].RecyclePath), "第 1 份回收原件存在于回收区");
                TestAssert.True(File.Exists(logEntries[1].RecyclePath), "第 2 份回收原件存在于回收区");

                // 连续撤销两次均可逐字节还原
                UndoArchiveResult u2 = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.True(u2.Success && u2.RestoredSourcePath == previewSamePathSrc, "撤销第 2 条全盘回收件还原原位");
                TestAssert.True(FilesEqualBytes(previewSamePathSrc, samePathBytes), "第 2 份还原逐字节一致");

                UndoArchiveResult u1 = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.True(u1.Success && u1.RestoredSourcePath == previewFpSrc, "撤销第 1 条全盘回收件还原原位");
                TestAssert.True(FilesEqualBytes(previewFpSrc, fpBytes), "第 1 份还原逐字节一致");

                // 3) 全盘确认回收写入失败 -> 保留原件，计入 FailedCount 而非 DeduplicatedCount
                string failLib = Path.Combine(tempDir, "FailSweepLib");
                string failScan = Path.Combine(tempDir, "FailScan");
                string failMath = Path.Combine(failLib, "数学", "2026-12");
                Directory.CreateDirectory(Path.Combine(failLib, "_Config"));
                Directory.CreateDirectory(failMath);
                Directory.CreateDirectory(failScan);

                string failDup = Path.Combine(failMath, "1212_库原件.pptx");
                File.WriteAllBytes(failDup, fpBytes);
                LibraryIndexManager.UpsertFile(failLib, failDup, "数学", fpBytes.Length, now, now, false);

                string failSrc = Path.Combine(failScan, "数学_待失败保留.pptx");
                File.WriteAllBytes(failSrc, fpBytes);
                DriveSweepPreviewManager.SavePreview(
                    failLib,
                    new List<DriveSweepPreviewEntry>
                    {
                        new DriveSweepPreviewEntry { SourcePath = failSrc, Subject = "数学", SizeBytes = fpBytes.Length }
                    },
                    now);
                // 占用回收区根目录迫使回收移动失败
                File.WriteAllText(DedupeRecycleManager.GetRecycleRoot(failLib), "block");

                DriveSweepConfirmResult failConfirm = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    failLib,
                    new AppConfig { LibraryRoot = failLib },
                    rules,
                    now);
                TestAssert.Equal(0, failConfirm.DeduplicatedCount, "全盘回收失败时不计入 DeduplicatedCount");
                TestAssert.Equal(1, failConfirm.FailedCount, "全盘回收失败计入 FailedCount=1");
                TestAssert.True(File.Exists(failSrc), "全盘回收失败时源文件完整保留在原地");
                TestAssert.True(FilesEqualBytes(failSrc, fpBytes), "全盘回收失败保留原件逐字节无损");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static byte[] BuildPatternBytes(int length, int seed)
        {
            byte[] buf = new byte[length];
            for (int i = 0; i < buf.Length; i++)
            {
                buf[i] = (byte)((i * seed + 19) & 0xFF);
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
            string path = Path.Combine(Path.GetTempPath(), "SlideKeeperCoreTests_" + prefix + "_" + Guid.NewGuid().ToString("N"));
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
