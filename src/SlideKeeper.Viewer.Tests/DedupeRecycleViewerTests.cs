using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer.Tests
{
    internal static class DedupeRecycleViewerTests
    {
        public static void RunAll()
        {
            TestReclassifyMergeMovesToRecycleAndChainedUndoWorks();
            TestReclassifyMergePreservesOriginalWhenRecycleFails();
            TestUndoRowDescriptionAndUndoOutcomesForDedupeRecycle();
        }

        private static void TestReclassifyMergeMovesToRecycleAndChainedUndoWorks()
        {
            string tempDir = CreateTempSubDir("viewer_reclassify_recycle");
            try
            {
                string libRoot = Path.Combine(tempDir, "Library");
                string desktopDir = Path.Combine(tempDir, "Desktop");
                string physDir = Path.Combine(libRoot, "物理", "2026-12");
                string mathDir = Path.Combine(libRoot, "数学", "2026-12");
                string cfgDir = Path.Combine(libRoot, "_Config");
                Directory.CreateDirectory(physDir);
                Directory.CreateDirectory(mathDir);
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(desktopDir);

                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(cfgDir);
                byte[] payload = BuildPatternBytes(160 * 1024, 43);

                const string fileName = "1212_牛顿第一定律.pptx";
                string physPath = Path.Combine(physDir, fileName);
                string mathPath = Path.Combine(mathDir, fileName);
                string origDesktopPath = Path.Combine(desktopDir, "牛顿第一定律.pptx");
                File.WriteAllBytes(physPath, payload);
                File.WriteAllBytes(mathPath, payload);

                DateTime now = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Local);
                LibraryIndexManager.UpsertFile(libRoot, physPath, "物理", payload.Length, now, now, false);
                LibraryIndexManager.UpsertFile(libRoot, mathPath, "数学", payload.Length, now, now, false);

                // 先记录一条早期从桌面归档到数学的 Move 日志，验证合并走回收区后可两步连环撤销而不误动物理文件
                OperationLogManager.AppendMoveRecord(libRoot, origDesktopPath, mathPath, now.AddMinutes(-10), payload.Length, "数学");

                var mathItem = new SlideItem
                {
                    FullPath = mathPath,
                    FileName = fileName,
                    Subject = "数学",
                    SizeBytes = payload.Length,
                    FileTime = now
                };

                ReclassifyResult mergeRes = ReclassifyHelper.MoveSlideToSubject(mathItem, libRoot, "物理");
                TestAssert.True(mergeRes.Success, "改科合并走回收区成功");
                TestAssert.True(mergeRes.Merged, "改科合并仍置 Merged=true");
                TestAssert.True(mergeRes.StatusMessage != null && mergeRes.StatusMessage.Contains("已合并"), "改科合并提示包含已合并");
                TestAssert.False(File.Exists(mathPath), "改科合并后数学原路径已移走");
                TestAssert.True(File.Exists(physPath), "改科合并后物理目标文件保留");

                List<OperationLogEntry> entriesAfterMerge = OperationLogManager.LoadEntries(libRoot);
                TestAssert.Equal(2, entriesAfterMerge.Count, "日志共有 2 条（早先 Move + 本次 DedupeRecycle）");
                OperationLogEntry latest = entriesAfterMerge[1];
                TestAssert.Equal(OperationLogEntry.ActionDedupeRecycle, latest.Action, "最新记录类型为 DedupeRecycle");
                TestAssert.Equal(mathPath, latest.SourcePath, "DedupeRecycle SourcePath 为改科前数学路径");
                TestAssert.Equal(physPath, latest.DuplicateLibraryPath, "DedupeRecycle DuplicateLibraryPath 为物理目标路径");
                TestAssert.True(File.Exists(latest.RecyclePath), "原件实际保存在 _Config/recycle/");
                TestAssert.True(FilesEqualBytes(latest.RecyclePath, payload), "回收区原件逐字节一致");

                List<SlideItem> indexAfterMerge = LibraryIndexManager.TryLoadSlideItems(libRoot, loaded.Config);
                TestAssert.Equal(1, indexAfterMerge.Count, "改科合并后索引收敛为 1 份（物理）");

                // 第 1 次撤销：从回收区还原回 数学\2026-12\...
                UndoArchiveResult undo1 = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.True(undo1.Success, "第 1 次撤销（判重回收）成功");
                TestAssert.Equal(mathPath, undo1.RestoredSourcePath, "第 1 次撤销还原回数学路径");
                TestAssert.True(File.Exists(mathPath), "第 1 次撤销后数学文件回到原位");
                TestAssert.True(FilesEqualBytes(mathPath, payload), "第 1 次撤销还原文件内容逐字节一致");
                TestAssert.True(File.Exists(physPath), "第 1 次撤销不影响物理原件");
                List<SlideItem> indexAfterUndo1 = LibraryIndexManager.TryLoadSlideItems(libRoot, loaded.Config);
                TestAssert.Equal(2, indexAfterUndo1.Count, "第 1 次撤销后索引恢复为 2 份");

                // 第 2 次撤销：还原早期 Move，将数学文件移回桌面且完全不动物理文件
                UndoArchiveResult undo2 = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.True(undo2.Success, "第 2 次撤销（早期 Move）成功");
                TestAssert.Equal(origDesktopPath, undo2.RestoredSourcePath, "第 2 次撤销还原回桌面路径");
                TestAssert.True(File.Exists(origDesktopPath), "桌面文件恢复");
                TestAssert.True(FilesEqualBytes(origDesktopPath, payload), "桌面还原文件逐字节一致");
                TestAssert.False(File.Exists(mathPath), "第 2 次撤销移走数学文件");
                TestAssert.True(File.Exists(physPath), "两步撤销全过程物理库内原件始终完好保留");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestReclassifyMergePreservesOriginalWhenRecycleFails()
        {
            string tempDir = CreateTempSubDir("viewer_reclassify_fail");
            try
            {
                string libRoot = Path.Combine(tempDir, "Library");
                string physDir = Path.Combine(libRoot, "物理", "2026-12");
                string mathDir = Path.Combine(libRoot, "数学", "2026-12");
                string cfgDir = Path.Combine(libRoot, "_Config");
                Directory.CreateDirectory(physDir);
                Directory.CreateDirectory(mathDir);
                Directory.CreateDirectory(cfgDir);

                ConfigLoadResult loaded = ConfigManager.LoadOrCreateDefaults(cfgDir);
                byte[] payload = BuildPatternBytes(120 * 1024, 37);

                const string fileName = "1212_能量守恒.pptx";
                string physPath = Path.Combine(physDir, fileName);
                string mathPath = Path.Combine(mathDir, fileName);
                File.WriteAllBytes(physPath, payload);
                File.WriteAllBytes(mathPath, payload);

                DateTime now = new DateTime(2026, 12, 12, 11, 0, 0, DateTimeKind.Local);
                LibraryIndexManager.UpsertFile(libRoot, physPath, "物理", payload.Length, now, now, false);
                LibraryIndexManager.UpsertFile(libRoot, mathPath, "数学", payload.Length, now, now, false);

                // 用同名文件阻塞 _Config/recycle，触发回收移动失败
                File.WriteAllText(DedupeRecycleManager.GetRecycleRoot(libRoot), "recycle-blocked");

                var mathItem = new SlideItem
                {
                    FullPath = mathPath,
                    FileName = fileName,
                    Subject = "数学",
                    SizeBytes = payload.Length,
                    FileTime = now
                };

                ReclassifyResult failRes = ReclassifyHelper.MoveSlideToSubject(mathItem, libRoot, "物理");
                TestAssert.False(failRes.Success, "回收写入失败时改科合并返回失败");
                TestAssert.True(File.Exists(mathPath), "回收写入失败时数学源文件保留在原地");
                TestAssert.True(FilesEqualBytes(mathPath, payload), "回收写入失败时源文件逐字节无损");
                TestAssert.True(File.Exists(physPath), "回收写入失败时物理目标文件保留");
                List<SlideItem> idx = LibraryIndexManager.TryLoadSlideItems(libRoot, loaded.Config);
                TestAssert.Equal(2, idx.Count, "回收失败时库索引仍保持 2 条不丢失");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestUndoRowDescriptionAndUndoOutcomesForDedupeRecycle()
        {
            string tempDir = CreateTempSubDir("viewer_undo_ui_desc");
            try
            {
                string libRoot = Path.Combine(tempDir, "Library");
                string dropDir = Path.Combine(tempDir, "Drop");
                Directory.CreateDirectory(Path.Combine(libRoot, "语文", "2026-12"));
                Directory.CreateDirectory(dropDir);

                byte[] payload = BuildPatternBytes(48 * 1024, 19);
                byte[] occupier = Encoding.UTF8.GetBytes("already-occupied");
                string dupLib = Path.Combine(libRoot, "语文", "2026-12", "1212_古诗词赏析.pptx");
                string srcPath = Path.Combine(dropDir, "古诗词赏析.pptx");
                File.WriteAllBytes(dupLib, payload);
                File.WriteAllBytes(srcPath, payload);

                DateTime now = new DateTime(2026, 12, 12, 13, 0, 0, DateTimeKind.Local);
                SourceFileSnapshot snap;
                DedupeRecycleManager.TryCaptureSourceSnapshot(srcPath, out snap);
                DedupeRecycleResult rValid = DedupeRecycleManager.MoveDuplicateToRecycle(libRoot, srcPath, dupLib, "语文", snap, now);
                TestAssert.True(rValid.Success, "写入正常判重回收记录");

                string descValid = SettingsDialog.BuildUndoRowDescription(libRoot);
                TestAssert.True(descValid.Contains("古诗词赏析.pptx"), "设置撤销描述显示原始文件名（不带回收前缀）");
                TestAssert.True(descValid.Contains("判重回收"), "设置撤销描述注明判重回收");

                // 占用原路径后撤销 -> 落唯一名并在结果报实际路径
                File.WriteAllBytes(srcPath, occupier);
                UndoArchiveResult occupiedUndo = OperationLogManager.UndoLatestArchive(libRoot);
                string expectedRecovered = Path.Combine(dropDir, "古诗词赏析 (已恢复).pptx");
                TestAssert.True(occupiedUndo.Success, "占用时判重撤销成功");
                TestAssert.Equal(expectedRecovered, occupiedUndo.RestoredSourcePath, "占用时返回实际唯一落点路径");
                TestAssert.True(occupiedUndo.Message != null && occupiedUndo.Message.Contains(expectedRecovered), "UI 展示消息包含实际落点路径");
                TestAssert.True(FilesEqualBytes(srcPath, occupier), "原占用文件未被覆盖");
                TestAssert.True(FilesEqualBytes(expectedRecovered, payload), "恢复唯一名文件逐字节一致");
                TestAssert.Equal("暂无可撤销的最近归档记录", SettingsDialog.BuildUndoRowDescription(libRoot), "撤销后设置行恢复空提示");

                // 过期后描述与撤销结果
                string srcOld = Path.Combine(dropDir, "过期文言文.pptx");
                File.WriteAllBytes(srcOld, payload);
                SourceFileSnapshot snapOld;
                DedupeRecycleManager.TryCaptureSourceSnapshot(srcOld, out snapOld);
                DedupeRecycleResult rOld = DedupeRecycleManager.MoveDuplicateToRecycle(libRoot, srcOld, dupLib, "语文", snapOld, now.AddDays(-31));
                TestAssert.True(rOld.Success, "写入 31 天前判重回收记录");

                DedupeRecycleManager.PurgeExpired(libRoot, now);
                string descExpired = SettingsDialog.BuildUndoRowDescription(libRoot);
                TestAssert.True(descExpired.Contains("过期文言文.pptx") && descExpired.Contains("已过期"), "设置撤销描述对已清理项注明已过期");

                UndoArchiveResult expiredUndo = OperationLogManager.UndoLatestArchive(libRoot);
                TestAssert.False(expiredUndo.Success, "已过期记录撤销返回失败");
                TestAssert.Equal("RecycleExpired", expiredUndo.ErrorCode, "已过期记录撤销返回 RecycleExpired");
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
                buf[i] = (byte)((i * seed + 7) & 0xFF);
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
            }
        }
    }
}
