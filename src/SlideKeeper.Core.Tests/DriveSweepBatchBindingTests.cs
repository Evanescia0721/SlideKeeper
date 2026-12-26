using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core.Tests
{
    // v2.1.6 验收修复回归：确认绑定用户实际看到的批次。
    // 先展示 A，扫描再写入 B，确认 A 永远不会搬动 B，B 的待确认预览保留。
    internal static class DriveSweepBatchBindingTests
    {
        public static void RunAll()
        {
            TestConfirmDisplayedBatchNeverMovesNewerBatch();
            TestDismissBoundToDisplayedBatch();
            TestLegacyPreviewWithoutBatchIdStillBound();
        }

        private static void TestConfirmDisplayedBatchNeverMovesNewerBatch()
        {
            string tempDir = CreateTempSubDir("batch_binding");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string scanDir = Path.Combine(tempDir, "ScanD");
                Directory.CreateDirectory(Path.Combine(libRoot, "_Config"));
                Directory.CreateDirectory(scanDir);

                var cfg = new AppConfig { LibraryRoot = libRoot, DriveSweepConfirmed = false };
                var rules = ConfigManager.CreateDefaultRulesConfig();
                DateTime now = new DateTime(2026, 12, 12, 18, 0, 0, DateTimeKind.Local);

                string fileA = Path.Combine(scanDir, "数学_函数图像.pptx");
                string fileB = Path.Combine(scanDir, "语文_文言文复习.pptx");
                File.WriteAllBytes(fileA, BuildPatternBytes(120 * 1024, 7));
                File.WriteAllBytes(fileB, BuildPatternBytes(130 * 1024, 9));
                File.SetLastWriteTime(fileA, now);
                File.SetLastWriteTime(fileB, now);

                // 1) 扫描写入批次 A，用户打开预览看到 A
                var itemsA = new List<DriveSweepPreviewEntry>
                {
                    new DriveSweepPreviewEntry
                    {
                        SourcePath = fileA,
                        Subject = "数学",
                        SizeBytes = new FileInfo(fileA).Length
                    }
                };
                TestAssert.True(DriveSweepPreviewManager.SavePreview(libRoot, itemsA, now), "保存批次 A 预览");
                DriveSweepPreviewDocument displayedA = DriveSweepPreviewManager.TryLoadPreview(libRoot);
                TestAssert.NotNull(displayedA, "用户看到批次 A");
                TestAssert.True(!string.IsNullOrWhiteSpace(displayedA.BatchId), "批次 A 带 BatchId");

                // 2) 用户确认前，扫描又写入批次 B（覆盖磁盘预览）
                var itemsB = new List<DriveSweepPreviewEntry>
                {
                    new DriveSweepPreviewEntry
                    {
                        SourcePath = fileB,
                        Subject = "语文",
                        SizeBytes = new FileInfo(fileB).Length
                    }
                };
                TestAssert.True(
                    DriveSweepPreviewManager.SavePreview(libRoot, itemsB, now.AddMinutes(1)),
                    "扫描写入批次 B");
                DriveSweepPreviewDocument onDiskB = DriveSweepPreviewManager.TryLoadPreview(libRoot);
                TestAssert.True(
                    !string.Equals(onDiskB.BatchId, displayedA.BatchId, StringComparison.Ordinal),
                    "批次 B 是新批次");

                // 3) 用户确认的是 A：只搬 A，B 原地不动、预览保留
                DriveSweepConfirmResult result = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    libRoot, cfg, rules, now.AddMinutes(2), displayedA);
                TestAssert.True(result.Completed, "确认 A 执行完成");
                TestAssert.Equal(1, result.MovedCount, "只归档了确认批次的 1 份");
                TestAssert.False(File.Exists(fileA), "A 已搬走");
                TestAssert.True(File.Exists(fileB), "B 未被误搬，原地保留");

                DriveSweepPreviewDocument afterConfirm = DriveSweepPreviewManager.TryLoadPreview(libRoot);
                TestAssert.NotNull(afterConfirm, "批次 B 待确认预览保留，未被清掉");
                TestAssert.Equal(onDiskB.BatchId, afterConfirm.BatchId, "保留的仍是批次 B");
                TestAssert.Equal(1, afterConfirm.Items.Count, "批次 B 条目完整");
                TestAssert.Equal(fileB, afterConfirm.Items[0].SourcePath, "批次 B 条目仍是 B 文件");

                // 4) 之后确认 B 本身：正常搬走并清预览
                DriveSweepConfirmResult resultB = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    libRoot, cfg, rules, now.AddMinutes(3), afterConfirm);
                TestAssert.Equal(1, resultB.MovedCount, "确认 B 归档 1 份");
                TestAssert.False(File.Exists(fileB), "B 确认后搬走");
                TestAssert.Null(DriveSweepPreviewManager.TryLoadPreview(libRoot), "B 确认后预览已清");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestDismissBoundToDisplayedBatch()
        {
            string tempDir = CreateTempSubDir("batch_dismiss");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string scanDir = Path.Combine(tempDir, "ScanD");
                Directory.CreateDirectory(Path.Combine(libRoot, "_Config"));
                Directory.CreateDirectory(scanDir);
                DateTime now = new DateTime(2026, 12, 12, 18, 30, 0, DateTimeKind.Local);

                string fileA = Path.Combine(scanDir, "英语_阅读理解.pptx");
                string fileB = Path.Combine(scanDir, "历史_近代史.pptx");
                File.WriteAllBytes(fileA, BuildPatternBytes(64 * 1024, 3));
                File.WriteAllBytes(fileB, BuildPatternBytes(64 * 1024, 5));

                DriveSweepPreviewManager.SavePreview(
                    libRoot,
                    new List<DriveSweepPreviewEntry>
                    {
                        new DriveSweepPreviewEntry
                        {
                            SourcePath = fileA, Subject = "英语", SizeBytes = new FileInfo(fileA).Length
                        }
                    },
                    now);
                DriveSweepPreviewDocument displayedA = DriveSweepPreviewManager.TryLoadPreview(libRoot);

                DriveSweepPreviewManager.SavePreview(
                    libRoot,
                    new List<DriveSweepPreviewEntry>
                    {
                        new DriveSweepPreviewEntry
                        {
                            SourcePath = fileB, Subject = "历史", SizeBytes = new FileInfo(fileB).Length
                        }
                    },
                    now.AddMinutes(1));

                bool dismissed = DriveSweepPreviewManager.DismissPreview(libRoot, displayedA);
                TestAssert.False(dismissed, "忽略旧批次 A 不作用于新批次 B");
                DriveSweepPreviewDocument current = DriveSweepPreviewManager.TryLoadPreview(libRoot);
                TestAssert.NotNull(current, "批次 B 预览仍在");
                TestAssert.False(current.Dismissed, "批次 B 未被误标忽略");

                bool dismissedB = DriveSweepPreviewManager.DismissPreview(libRoot, current);
                TestAssert.True(dismissedB, "忽略当前批次 B 成功");
                TestAssert.True(
                    DriveSweepPreviewManager.TryLoadPreview(libRoot).Dismissed,
                    "批次 B 已标记忽略");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestLegacyPreviewWithoutBatchIdStillBound()
        {
            string tempDir = CreateTempSubDir("batch_legacy");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string scanDir = Path.Combine(tempDir, "ScanD");
                Directory.CreateDirectory(Path.Combine(libRoot, "_Config"));
                Directory.CreateDirectory(scanDir);

                var cfg = new AppConfig { LibraryRoot = libRoot, DriveSweepConfirmed = false };
                var rules = ConfigManager.CreateDefaultRulesConfig();
                DateTime now = new DateTime(2026, 12, 12, 19, 0, 0, DateTimeKind.Local);

                string fileA = Path.Combine(scanDir, "物理_牛顿定律.pptx");
                string fileB = Path.Combine(scanDir, "化学_元素周期表.pptx");
                File.WriteAllBytes(fileA, BuildPatternBytes(110 * 1024, 11));
                File.WriteAllBytes(fileB, BuildPatternBytes(115 * 1024, 13));
                File.SetLastWriteTime(fileA, now);
                File.SetLastWriteTime(fileB, now);

                // 旧版预览文件：无 BatchId 字段
                string legacyJson = "{\"Version\":1,\"GeneratedAt\":\"2026-12-12 19:00:00\",\"Dismissed\":false,"
                    + "\"Items\":[{\"SourcePath\":\"" + fileA.Replace("\\", "\\\\")
                    + "\",\"Subject\":\"物理\",\"SizeBytes\":" + new FileInfo(fileA).Length
                    + ",\"ModifiedAt\":\"2026-12-12 19:00:00\"}]}";
                File.WriteAllText(
                    DriveSweepPreviewManager.GetPreviewPath(libRoot),
                    legacyJson,
                    new UTF8Encoding(false));

                DriveSweepPreviewDocument displayedA = DriveSweepPreviewManager.TryLoadPreview(libRoot);
                TestAssert.NotNull(displayedA, "旧版预览可加载");
                TestAssert.True(string.IsNullOrWhiteSpace(displayedA.BatchId), "旧版预览无 BatchId");

                DriveSweepPreviewManager.SavePreview(
                    libRoot,
                    new List<DriveSweepPreviewEntry>
                    {
                        new DriveSweepPreviewEntry
                        {
                            SourcePath = fileB, Subject = "化学", SizeBytes = new FileInfo(fileB).Length
                        }
                    },
                    now.AddMinutes(1));

                DriveSweepConfirmResult result = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    libRoot, cfg, rules, now.AddMinutes(2), displayedA);
                TestAssert.Equal(1, result.MovedCount, "旧版批次确认只搬 A");
                TestAssert.False(File.Exists(fileA), "旧版 A 已搬走");
                TestAssert.True(File.Exists(fileB), "新批次 B 未被误搬");
                DriveSweepPreviewDocument after = DriveSweepPreviewManager.TryLoadPreview(libRoot);
                TestAssert.NotNull(after, "新批次 B 预览保留");
                TestAssert.Equal(fileB, after.Items[0].SourcePath, "保留的是 B 条目");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static byte[] BuildPatternBytes(int length, int seed)
        {
            var bytes = new byte[length];
            for (int i = 0; i < length; i++)
            {
                bytes[i] = (byte)((i * 31 + seed * 17) % 251);
            }

            return bytes;
        }

        private static string CreateTempSubDir(string prefix)
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "SlideKeeperCoreTests_" + prefix + "_" + Guid.NewGuid().ToString("N"));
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
