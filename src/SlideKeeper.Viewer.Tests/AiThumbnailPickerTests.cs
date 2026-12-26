// 缩略图选页墙阶段1-3单元测试：缓存/LRU/无锁加载、COM 导出/串行协调器、网格/预览/窗体布局纯函数、24张内存LRU与双皮肤几何可达性
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer.Tests
{
    internal static class AiThumbnailPickerTests
    {
        public static void RunAll()
        {
            TestPathBuildingAndModels();
            TestAtomicWriteOverwriteAndStaleCleanup();
            TestLruByteCapacityAndLowWatermark();
            TestLruDeckCountLimitDefault200();
            TestActiveFingerprintExemption();
            TestCorruptIndexSelfHealingRebuild();
            TestUnlockedBitmapLoading();

            // 阶段 2：COM 导出器纯逻辑/桥接模拟、协调器串行/取消/generation、优先窗口、>100页限流、缓存跳过、看门狗与失败降级
            TestStage2ComExporterPureAndBridgeLogic();
            TestStage2PriorityWindowAndLargeDeckQueue();
            TestStage2CoordinatorSerializationCancellationAndReuse();
            TestStage2CoordinatorCacheIntegration();
            TestStage2CoordinatorWatchdogsAndFailureDegradation();

            // 阶段 3：选页器界面三件套纯布局、24张位图LRU淘汰、分栏阈值、底部栏几何可达性、双皮肤与契约检查
            TestStage3GridLayoutAndBitmapLru();
            TestStage3PreviewLayoutThresholdAndTextRows();
            TestStage3PickerFormDualThemeReachabilityAndContracts();

            // 阶段 4：AiAnswerPanel 接入（.pptx预热/.docx跳过/换一页打开选页器与回填/Collapse&换文件&Dispose取消/NoCom降级）
            TestStage4AiAnswerPanelIntegration();

            // v2.1.6 单1：取消强杀、超时回退文字选页、会话内不再重试、迟到完成保护与多PID归属不明不退共享实例
            TestV216Task1TimeoutFallbackAndSharedInstance();
        }

        private static void TestPathBuildingAndModels()
        {
            string tempDir = CreateTempDir("paths");
            try
            {
                string configDir = Path.Combine(tempDir, "_Config");
                string expectedRoot = Path.Combine(configDir, "thumb-cache");
                string expectedIndex = Path.Combine(expectedRoot, "thumb-index.json");
                string fp = "a1b2c3d4e5f6";
                string expectedDeckDir = Path.Combine(expectedRoot, fp);
                string expectedPage1 = Path.Combine(expectedDeckDir, "p0001.jpg");
                string expectedPage14 = Path.Combine(expectedDeckDir, "p0014.jpg");

                TestAssert.Equal(expectedRoot, AiThumbnailCacheManager.BuildCacheRoot("  " + configDir + "  "), "缓存根目录拼接并裁剪空白");
                TestAssert.Equal(expectedIndex, AiThumbnailCacheManager.BuildIndexPath(configDir), "索引文件路径拼接");
                TestAssert.Equal("p0001.jpg", AiThumbnailCacheManager.BuildPageFileName(1), "第1页文件名 p0001.jpg");
                TestAssert.Equal("p0014.jpg", AiThumbnailCacheManager.BuildPageFileName(14), "第14页文件名 p0014.jpg");
                TestAssert.Equal("p10000.jpg", AiThumbnailCacheManager.BuildPageFileName(10000), "超过4位页码仍正常格式化");
                TestAssert.Equal(string.Empty, AiThumbnailCacheManager.BuildPageFileName(0), "页码 0 返回空文件名");
                TestAssert.Equal(string.Empty, AiThumbnailCacheManager.BuildPageFileName(-3), "负页码返回空文件名");
                TestAssert.Equal(expectedDeckDir, AiThumbnailCacheManager.BuildDeckDirectory(configDir, fp), "课件指纹目录拼接");
                TestAssert.Equal(expectedPage1, AiThumbnailCacheManager.BuildPageImagePath(configDir, fp, 1), "单页缩略图路径拼接");
                TestAssert.Equal(expectedPage14, AiThumbnailCacheManager.BuildPageImagePath(configDir, fp, 14), "第14页缩略图路径拼接");
                TestAssert.Equal(expectedPage1 + ".tmp", AiThumbnailCacheManager.BuildPageTempPath(configDir, fp, 1, ".tmp"), ".tmp 临时文件路径拼接");
                TestAssert.Equal(Path.Combine(expectedDeckDir, "p0001.raw"), AiThumbnailCacheManager.BuildPageTempPath(configDir, fp, 1, ".raw"), ".raw 临时文件路径拼接");

                TestAssert.False(AiThumbnailCacheManager.IsValidFingerprint(null), "null 指纹无效");
                TestAssert.False(AiThumbnailCacheManager.IsValidFingerprint(" "), "空白指纹无效");
                TestAssert.False(AiThumbnailCacheManager.IsValidFingerprint("."), "单点指纹无效");
                TestAssert.False(AiThumbnailCacheManager.IsValidFingerprint(".."), "双点指纹无效");
                TestAssert.False(AiThumbnailCacheManager.IsValidFingerprint("../escape"), "路径穿越指纹无效");
                TestAssert.False(AiThumbnailCacheManager.IsValidFingerprint("a/b"), "含斜杠指纹无效");
                TestAssert.False(AiThumbnailCacheManager.IsValidFingerprint(@"a\b"), "含反斜杠指纹无效");
                TestAssert.False(AiThumbnailCacheManager.IsValidFingerprint("c:bad"), "含冒号指纹无效");
                TestAssert.True(AiThumbnailCacheManager.IsValidFingerprint(fp), "合法十六进制指纹有效");
                TestAssert.Equal(string.Empty, AiThumbnailCacheManager.BuildDeckDirectory(configDir, "../escape"), "非法指纹拒绝拼接路径");

                string slideFile = Path.Combine(tempDir, "sample.pptx");
                File.WriteAllBytes(slideFile, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
                string expectedFp;
                string actualFp;
                TestAssert.True(FileFingerprintHelper.TryComputeFingerprint(slideFile, out expectedFp), "Core 指纹计算成功");
                TestAssert.True(AiThumbnailCacheManager.TryComputeFileFingerprint(slideFile, out actualFp), "CacheManager 复用指纹计算成功");
                TestAssert.Equal(expectedFp, actualFp, "缩略图缓存指纹与 FileFingerprintHelper 完全同源");

                // DataContract 序列化往返（纯 List<T>，无 Dictionary）
                var index = new AiThumbnailCacheIndex
                {
                    Entries = new List<AiThumbnailCacheEntry>
                    {
                        new AiThumbnailCacheEntry
                        {
                            Fingerprint = fp,
                            PageCount = 24,
                            TotalBytes = 4096,
                            LastAccessUtc = "2026-12-06T04:00:00.0000000Z",
                            CachedPages = new List<int> { 14, 1, 14, 0, -2, 3 }
                        }
                    }
                };
                string json;
                using (var ms = new MemoryStream())
                {
                    var serializer = new DataContractJsonSerializer(typeof(AiThumbnailCacheIndex));
                    serializer.WriteObject(ms, index);
                    json = Encoding.UTF8.GetString(ms.ToArray());
                }
                TestAssert.True(json.Contains("\"version\":1"), "DataContract 输出 version 字段");
                TestAssert.True(json.Contains("\"fingerprint\":\"" + fp + "\""), "DataContract 输出 fingerprint 字段");
                TestAssert.True(json.Contains("\"cachedPages\":"), "DataContract 输出 cachedPages 字段");

                AiThumbnailCacheIndex roundtrip;
                using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AiThumbnailCacheIndex));
                    roundtrip = serializer.ReadObject(ms) as AiThumbnailCacheIndex;
                }
                TestAssert.True(roundtrip != null && roundtrip.Entries != null && roundtrip.Entries.Count == 1, "DataContract 反序列化恢复条目");
                TestAssert.Equal(24, roundtrip.Entries[0].PageCount, "PageCount 往返一致");
                TestAssert.Equal(4096L, roundtrip.Entries[0].TotalBytes, "TotalBytes 往返一致");
                List<int> normalizedPages = roundtrip.Entries[0].CachedPages;
                TestAssert.True(
                    normalizedPages.Count == 3 && normalizedPages[0] == 1 && normalizedPages[1] == 3 && normalizedPages[2] == 14,
                    "CachedPages 反序列化后自动去重、过滤非正数并升序排列");

                var slot = new AiThumbnailPageSlot
                {
                    PageNumber = 5,
                    FirstLine = "正弦函数图像",
                    Text = "定义域 R",
                    State = AiThumbnailSlotState.Ready,
                    ImagePath = expectedPage1
                };
                AiThumbnailPageSlot clonedSlot = slot.Clone();
                TestAssert.Equal(AiThumbnailSlotState.Ready, clonedSlot.State, "槽位状态枚举往返一致");
                TestAssert.Equal("正弦函数图像", clonedSlot.FirstLine, "槽位克隆保留标题");

                var exportStatus = new AiThumbnailExportStatus
                {
                    Generation = 7,
                    Fingerprint = fp,
                    TotalPages = 24,
                    ReadyCount = 18,
                    IsExporting = true,
                    StatusText = "正在生成预览 18 / 24"
                };
                AiThumbnailExportStatus clonedStatus = exportStatus.Clone();
                TestAssert.Equal(7L, clonedStatus.Generation, "导出状态克隆保留 generation");
                TestAssert.Equal(18, clonedStatus.ReadyCount, "导出状态克隆保留就绪数");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestAtomicWriteOverwriteAndStaleCleanup()
        {
            string tempDir = CreateTempDir("atomic");
            try
            {
                string configDir = Path.Combine(tempDir, "_Config");
                var manager = new AiThumbnailCacheManager(configDir);
                string fp = "fp_atomic_01";

                byte[] payload1 = MakeBytePayload(512, 0x11);
                TestAssert.True(manager.TrySavePageImage(fp, 1, payload1, pageCount: 10), "第1页缩略图原子写入成功");

                string p1Path = AiThumbnailCacheManager.BuildPageImagePath(configDir, fp, 1);
                TestAssert.True(File.Exists(p1Path), "p0001.jpg 已落盘");
                TestAssert.False(File.Exists(p1Path + ".tmp"), "写入后无残留 p0001.jpg.tmp");
                TestAssert.True(File.Exists(manager.IndexPath), "thumb-index.json 已落盘");
                TestAssert.False(File.Exists(manager.IndexPath + ".tmp"), "写入后无残留 thumb-index.json.tmp");

                // 覆盖写入第1页，校验字节与索引总大小不漂移、页码不重复
                byte[] payload1Updated = MakeBytePayload(768, 0x22);
                TestAssert.True(manager.TrySavePageImage(fp, 1, payload1Updated, pageCount: 12), "覆盖写入 p0001.jpg 成功");
                byte[] diskBytes = File.ReadAllBytes(p1Path);
                TestAssert.Equal(768, diskBytes.Length, "覆盖后磁盘字节长度为新大小");
                TestAssert.Equal((byte)0x22, diskBytes[0], "覆盖后磁盘字节为新内容");

                // 从临时文件原子提交第2页
                string externalRaw = Path.Combine(tempDir, "stage2_export.raw");
                File.WriteAllBytes(externalRaw, MakeBytePayload(256, 0x33));
                TestAssert.True(manager.TryCommitTempPageImage(fp, 2, externalRaw, pageCount: 12), "从外部临时文件提交 p0002.jpg 成功");
                TestAssert.False(File.Exists(externalRaw), "外部临时文件提交后已清理");

                AiThumbnailCacheIndex index = manager.LoadIndex();
                TestAssert.Equal(1, index.Entries.Count, "索引保留1份课件记录");
                TestAssert.Equal(12, index.Entries[0].PageCount, "PageCount 更新为 12");
                TestAssert.Equal(768L + 256L, index.Entries[0].TotalBytes, "TotalBytes 精确反映覆盖后磁盘总量");
                TestAssert.True(
                    index.Entries[0].CachedPages.Count == 2
                    && index.Entries[0].CachedPages[0] == 1
                    && index.Entries[0].CachedPages[1] == 2,
                    "CachedPages 无重复且包含 [1, 2]");

                // 非法输入拦截
                TestAssert.False(manager.TrySavePageImage(fp, 0, payload1), "页码 0 拒绝落盘");
                TestAssert.False(manager.TrySavePageImage(fp, 3, new byte[0]), "空字节数组拒绝落盘");
                TestAssert.False(manager.TrySavePageImage("../bad", 3, payload1), "非法指纹拒绝落盘");

                // 启动清理残留 .tmp / .raw
                string deckDir = AiThumbnailCacheManager.BuildDeckDirectory(configDir, fp);
                string emptySubDir = Path.Combine(manager.CacheRoot, "fp_orphan_empty");
                Directory.CreateDirectory(emptySubDir);
                File.WriteAllBytes(manager.IndexPath + ".tmp", new byte[] { 1, 2 });
                File.WriteAllBytes(Path.Combine(manager.CacheRoot, "root_leftover.raw"), new byte[] { 3, 4 });
                File.WriteAllBytes(Path.Combine(deckDir, "p0003.jpg.tmp"), new byte[] { 5, 6 });
                File.WriteAllBytes(Path.Combine(deckDir, "p0004.raw"), new byte[] { 7, 8 });
                File.WriteAllBytes(Path.Combine(emptySubDir, "stale.tmp"), new byte[] { 9 });

                int cleaned = manager.CleanupStaleTempFiles();
                TestAssert.Equal(5, cleaned, "CleanupStaleTempFiles 精确清理 5 个残留 .tmp/.raw");
                TestAssert.False(File.Exists(manager.IndexPath + ".tmp"), "索引残留 .tmp 已清理");
                TestAssert.False(File.Exists(Path.Combine(manager.CacheRoot, "root_leftover.raw")), "根目录残留 .raw 已清理");
                TestAssert.False(File.Exists(Path.Combine(deckDir, "p0003.jpg.tmp")), "子目录残留 .tmp 已清理");
                TestAssert.False(File.Exists(Path.Combine(deckDir, "p0004.raw")), "子目录残留 .raw 已清理");
                TestAssert.False(Directory.Exists(emptySubDir), "清理后空孤儿目录一并移除");
                TestAssert.True(File.Exists(p1Path), "正常缩略图 p0001.jpg 未受清理误伤");
                TestAssert.True(File.Exists(manager.IndexPath), "正常索引 thumb-index.json 未受清理误伤");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestLruByteCapacityAndLowWatermark()
        {
            TestAssert.Equal(100L * 1024L * 1024L, AiThumbnailCacheManager.DefaultMaxTotalBytes, "默认上限常量为 100MB");
            TestAssert.Equal(80L * 1024L * 1024L, AiThumbnailCacheManager.DefaultLowWatermarkBytes, "默认低水位常量为 80MB");
            TestAssert.Equal(200, AiThumbnailCacheManager.DefaultMaxDeckCount, "默认套数上限常量为 200 份");

            string tempDir = CreateTempDir("lru_bytes");
            try
            {
                string configDir = Path.Combine(tempDir, "_Config");
                DateTime clock = new DateTime(2026, 12, 6, 4, 0, 0, DateTimeKind.Utc);
                var manager = new AiThumbnailCacheManager(
                    configDir,
                    maxTotalBytes: 1000,
                    lowWatermarkBytes: 800,
                    maxDeckCount: 200,
                    utcNowProvider: () =>
                    {
                        clock = clock.AddSeconds(1);
                        return clock;
                    });

                // 写入 5 份 * 200B = 1000B（恰在 1000B 上限内，不淘汰）
                for (int i = 1; i <= 5; i++)
                {
                    string fp = "fp_deck_" + i;
                    TestAssert.True(manager.TrySavePageImage(fp, 1, MakeBytePayload(200, (byte)i)), "写入测试课件 " + fp);
                }
                TestAssert.Equal(5, manager.LoadIndex().Entries.Count, "1000B 未超上限时不触发淘汰");

                // 刷新 fp_deck_1 访问时间，使其成为最新；此时最久未用的是 fp_deck_2
                TestAssert.True(manager.TouchDeck("fp_deck_1"), "刷新 fp_deck_1 访问时间");

                // 再写 fp_deck_6 (100B) -> 总量 1100B > 1000B，应淘汰至 <= 800B（需淘汰 fp_deck_2 与 fp_deck_3，剩 700B）
                TestAssert.True(manager.TrySavePageImage("fp_deck_6", 1, MakeBytePayload(100, 0x06)), "写入超限触发低水位淘汰");

                AiThumbnailCacheIndex afterEvict = manager.LoadIndex();
                TestAssert.Equal(4, afterEvict.Entries.Count, "淘汰到低水位后剩余 4 份（700B <= 800B）");
                TestAssert.False(Directory.Exists(AiThumbnailCacheManager.BuildDeckDirectory(configDir, "fp_deck_2")), "最旧的 fp_deck_2 目录已删除");
                TestAssert.False(Directory.Exists(AiThumbnailCacheManager.BuildDeckDirectory(configDir, "fp_deck_3")), "次旧的 fp_deck_3 目录已删除");
                TestAssert.True(Directory.Exists(AiThumbnailCacheManager.BuildDeckDirectory(configDir, "fp_deck_1")), "被 Touch 的 fp_deck_1 幸免保留");
                TestAssert.True(Directory.Exists(AiThumbnailCacheManager.BuildDeckDirectory(configDir, "fp_deck_4")), "较新的 fp_deck_4 保留");
                TestAssert.True(Directory.Exists(AiThumbnailCacheManager.BuildDeckDirectory(configDir, "fp_deck_5")), "较新的 fp_deck_5 保留");
                TestAssert.True(Directory.Exists(AiThumbnailCacheManager.BuildDeckDirectory(configDir, "fp_deck_6")), "刚写入的 fp_deck_6 保留");

                // 滞回区间：700B + 100B = 800B <= 1000B，不淘汰
                TestAssert.True(manager.TrySavePageImage("fp_deck_7", 1, MakeBytePayload(100, 0x07)), "低于上限时不再额外淘汰");
                TestAssert.Equal(5, manager.LoadIndex().Entries.Count, "滞回区间内保留全部 5 份");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestLruDeckCountLimitDefault200()
        {
            string tempDir = CreateTempDir("lru_count200");
            try
            {
                string configDir = Path.Combine(tempDir, "_Config");
                var manager = new AiThumbnailCacheManager(configDir);
                byte[] tiny = MakeBytePayload(32, 0x5A);

                for (int i = 1; i <= 200; i++)
                {
                    string fp = "fp_" + i.ToString("D3");
                    TestAssert.True(manager.TrySavePageImage(fp, 1, tiny), "写入第 " + i + " 份微缩图");
                }

                TestAssert.Equal(200, manager.LoadIndex().Entries.Count, "默认 200 份上限内全部保留");

                // 刷新 fp_001，使其不再是最旧，第 201 份写入后应淘汰 fp_002
                TestAssert.True(manager.TouchDeck("fp_001"), "默认管理器刷新 fp_001 访问顺序");
                TestAssert.True(manager.TrySavePageImage("fp_201", 1, tiny), "写入第 201 份触发套数淘汰");

                AiThumbnailCacheIndex after = manager.LoadIndex();
                TestAssert.Equal(200, after.Entries.Count, "套数超 200 后裁剪回 200 份");
                TestAssert.False(Directory.Exists(AiThumbnailCacheManager.BuildDeckDirectory(configDir, "fp_002")), "最久未用的 fp_002 已淘汰");
                TestAssert.True(Directory.Exists(AiThumbnailCacheManager.BuildDeckDirectory(configDir, "fp_001")), "已刷新访问的 fp_001 保留");
                TestAssert.True(Directory.Exists(AiThumbnailCacheManager.BuildDeckDirectory(configDir, "fp_201")), "新写入的 fp_201 保留");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestActiveFingerprintExemption()
        {
            string tempDir = CreateTempDir("active_exempt");
            try
            {
                string configDir = Path.Combine(tempDir, "_Config");
                DateTime clock = new DateTime(2026, 12, 6, 5, 0, 0, DateTimeKind.Utc);
                var manager = new AiThumbnailCacheManager(
                    configDir,
                    maxTotalBytes: 1000,
                    lowWatermarkBytes: 800,
                    maxDeckCount: 200,
                    utcNowProvider: () =>
                    {
                        clock = clock.AddSeconds(1);
                        return clock;
                    });

                string activeFp = "fp_active_oldest";
                // 先写入活跃指纹（时间戳最老！），占 600B
                TestAssert.True(manager.TrySavePageImage(activeFp, 1, MakeBytePayload(600, 0xAA), activeFingerprint: activeFp), "写入活跃指纹缓存 600B");
                // 再写入两个较新的非活跃指纹，各 300B -> 总 1200B > 1000B
                TestAssert.True(manager.TrySavePageImage("fp_other_1", 1, MakeBytePayload(300, 0xBB), activeFingerprint: activeFp), "写入干扰指纹1");
                TestAssert.True(manager.TrySavePageImage("fp_other_2", 1, MakeBytePayload(300, 0xCC), activeFingerprint: activeFp), "写入干扰指纹2触发淘汰");

                AiThumbnailCacheIndex after = manager.LoadIndex();
                TestAssert.True(Directory.Exists(AiThumbnailCacheManager.BuildDeckDirectory(configDir, activeFp)), "活跃指纹即使时间最老仍获豁免保留");
                TestAssert.False(Directory.Exists(AiThumbnailCacheManager.BuildDeckDirectory(configDir, "fp_other_1")), "最老的非活跃指纹 fp_other_1 被淘汰");
                TestAssert.False(Directory.Exists(AiThumbnailCacheManager.BuildDeckDirectory(configDir, "fp_other_2")), "低水位淘汰继续清理非活跃指纹 fp_other_2");
                TestAssert.Equal(1, after.Entries.Count, "仅剩被豁免的活跃指纹");
                TestAssert.Equal(activeFp, after.Entries[0].Fingerprint, "索引中仅存活跃指纹");

                // 若活跃指纹自身超过上限且无其他可淘汰项，也不能删自身
                TestAssert.True(manager.TrySavePageImage(activeFp, 2, MakeBytePayload(600, 0xDD), activeFingerprint: activeFp), "活跃指纹单独超上限仍可继续写入");
                TestAssert.Equal(0, manager.EvictIfNeeded(activeFp), "仅有活跃指纹超上限时不执行自杀淘汰");
                TestAssert.Equal(2, manager.GetCachedPages(activeFp).Count, "活跃指纹两页缩略图完整保留");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestCorruptIndexSelfHealingRebuild()
        {
            string tempDir = CreateTempDir("corrupt_rebuild");
            try
            {
                string configDir = Path.Combine(tempDir, "_Config");
                var manager = new AiThumbnailCacheManager(configDir);

                TestAssert.True(manager.TrySavePageImage("fp_heal_a", 1, MakeBytePayload(150, 0x01)), "写入 fp_heal_a 第1页");
                TestAssert.True(manager.TrySavePageImage("fp_heal_a", 5, MakeBytePayload(250, 0x05)), "写入 fp_heal_a 第5页");
                TestAssert.True(manager.TrySavePageImage("fp_heal_b", 2, MakeBytePayload(300, 0x02)), "写入 fp_heal_b 第2页");
                TestAssert.True(manager.TrySavePageImage("fp_heal_b", 3, MakeBytePayload(100, 0x03)), "写入 fp_heal_b 第3页");

                // 放置干扰文件与空目录，确保重建只计入有效的 p{D4+}.jpg
                string dirA = AiThumbnailCacheManager.BuildDeckDirectory(configDir, "fp_heal_a");
                File.WriteAllBytes(Path.Combine(dirA, "p0002.jpg.tmp"), MakeBytePayload(99, 0x99));
                File.WriteAllBytes(Path.Combine(dirA, "p0003.raw"), MakeBytePayload(88, 0x88));
                File.WriteAllBytes(Path.Combine(dirA, "notes.txt"), MakeBytePayload(77, 0x77));
                Directory.CreateDirectory(Path.Combine(manager.CacheRoot, "fp_empty_dir"));

                string[] corruptPayloads = new[]
                {
                    "{ broken json !!!",
                    string.Empty,
                    "{\"version\":999,\"entries\":[]}",
                    "{\"version\":1}"
                };

                for (int c = 0; c < corruptPayloads.Length; c++)
                {
                    File.WriteAllText(manager.IndexPath, corruptPayloads[c], new UTF8Encoding(false));
                    AiThumbnailCacheIndex healed = manager.LoadIndex();
                    TestAssert.Equal(AiThumbnailCacheIndex.CurrentVersion, healed.Version, "损坏样本#" + c + " 重建后版本号恢复为 1");
                    TestAssert.Equal(2, healed.Entries.Count, "损坏样本#" + c + " 重建精确恢复 2 份有效课件");

                    AiThumbnailCacheEntry entryA = healed.Entries.Find(e => e.Fingerprint == "fp_heal_a");
                    AiThumbnailCacheEntry entryB = healed.Entries.Find(e => e.Fingerprint == "fp_heal_b");
                    TestAssert.True(entryA != null, "损坏样本#" + c + " 找回 fp_heal_a");
                    TestAssert.True(entryB != null, "损坏样本#" + c + " 找回 fp_heal_b");
                    TestAssert.Equal(400L, entryA.TotalBytes, "损坏样本#" + c + " fp_heal_a 总字节排除干扰文件");
                    TestAssert.Equal(400L, entryB.TotalBytes, "损坏样本#" + c + " fp_heal_b 总字节正确");
                    TestAssert.True(
                        entryA.CachedPages.Count == 2 && entryA.CachedPages[0] == 1 && entryA.CachedPages[1] == 5,
                        "损坏样本#" + c + " fp_heal_a 页码 [1, 5] 正确");
                    TestAssert.True(
                        entryB.CachedPages.Count == 2 && entryB.CachedPages[0] == 2 && entryB.CachedPages[1] == 3,
                        "损坏样本#" + c + " fp_heal_b 页码 [2, 3] 正确");

                    // 确认磁盘 thumb-index.json 已被覆盖修复为可读合法 JSON
                    AiThumbnailCacheIndex diskCheck;
                    TestAssert.True(JsonFileHelper.TryReadJson(manager.IndexPath, out diskCheck) && diskCheck != null && diskCheck.Entries.Count == 2,
                        "损坏样本#" + c + " 自愈后磁盘 thumb-index.json 已修复");
                }

                // 索引完全删除时亦能从目录重建
                File.Delete(manager.IndexPath);
                AiThumbnailCacheIndex recoveredFromMissing = manager.LoadIndex();
                TestAssert.Equal(2, recoveredFromMissing.Entries.Count, "缺失索引时扫盘恢复 2 份缓存");
                TestAssert.True(File.Exists(manager.IndexPath), "缺失索引重建后写回 thumb-index.json");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestUnlockedBitmapLoading()
        {
            string tempDir = CreateTempDir("bitmap_unlocked");
            try
            {
                string configDir = Path.Combine(tempDir, "_Config");
                var manager = new AiThumbnailCacheManager(configDir);
                string fp = "fp_bmp_01";

                byte[] jpegBytes;
                using (var src = new Bitmap(120, 80))
                using (Graphics g = Graphics.FromImage(src))
                using (var ms = new MemoryStream())
                {
                    g.Clear(Color.FromArgb(201, 100, 66));
                    src.Save(ms, ImageFormat.Jpeg);
                    jpegBytes = ms.ToArray();
                }

                TestAssert.True(manager.TrySavePageImage(fp, 1, jpegBytes), "写入真实 JPEG 缩略图");
                string imagePath = manager.TryGetPageImagePath(fp, 1);
                TestAssert.True(!string.IsNullOrEmpty(imagePath) && File.Exists(imagePath), "查询已缓存路径存在");

                using (Bitmap loaded = manager.LoadPageBitmapUnlocked(fp, 1))
                {
                    TestAssert.True(loaded != null, "无锁读取返回非空 Bitmap");
                    TestAssert.Equal(120, loaded.Width, "Bitmap 宽度为 120");
                    TestAssert.Equal(80, loaded.Height, "Bitmap 高度为 80");

                    // 加载后立即删除磁盘原文件：若存在文件锁会在此抛异常
                    File.Delete(imagePath);
                    TestAssert.False(File.Exists(imagePath), "Bitmap 存活期间可立即删除原文件（零文件锁）");

                    // 确认 MemoryStream 关闭与原文件删除后，Bitmap 副本仍可正常读像素并绘制
                    Color px = loaded.GetPixel(60, 40);
                    TestAssert.True(px.R > 150 && px.G < 140, "原文件删除后 Bitmap 像素数据依然完整");

                    using (var canvas = new Bitmap(120, 80))
                    using (Graphics cg = Graphics.FromImage(canvas))
                    {
                        cg.DrawImage(loaded, 0, 0, 120, 80);
                    }
                    TestAssert.True(true, "脱离 MemoryStream 的 Bitmap 副本可安全绘制");
                }

                // 异常图像兜底测试
                TestAssert.True(AiThumbnailCacheManager.LoadBitmapUnlocked(null) == null, "null 路径安全返回 null");
                TestAssert.True(AiThumbnailCacheManager.LoadBitmapUnlocked(Path.Combine(tempDir, "missing.jpg")) == null, "缺失文件安全返回 null");

                string emptyImg = Path.Combine(tempDir, "empty.jpg");
                File.WriteAllBytes(emptyImg, new byte[0]);
                TestAssert.True(AiThumbnailCacheManager.LoadBitmapUnlocked(emptyImg) == null, "0 字节文件安全返回 null");

                string brokenImg = Path.Combine(tempDir, "broken.jpg");
                File.WriteAllBytes(brokenImg, Encoding.UTF8.GetBytes("not a jpeg"));
                TestAssert.True(AiThumbnailCacheManager.LoadBitmapUnlocked(brokenImg) == null, "损坏图像字节安全返回 null");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestStage2ComExporterPureAndBridgeLogic()
        {
            // 1. ProgID 回退顺序与 OfficeSuiteDetector 快筛纯逻辑
            List<string> both = ComAiThumbnailExporter.BuildCandidateProgIds(true, true);
            TestAssert.Equal(3, both.Count, "WPS 与 PowerPoint 都检测到时保留全部 3 个 ProgID");
            TestAssert.Equal("KWPP.Application", both[0], "ProgID 第 1 顺位为 KWPP.Application");
            TestAssert.Equal("WPP.Application", both[1], "ProgID 第 2 顺位为 WPP.Application");
            TestAssert.Equal("PowerPoint.Application", both[2], "ProgID 第 3 顺位为 PowerPoint.Application");

            List<string> wpsOnly = ComAiThumbnailExporter.BuildCandidateProgIds(true, false);
            TestAssert.Equal(2, wpsOnly.Count, "仅检测到 WPS 时保留 2 个 WPS ProgID");
            TestAssert.Equal("KWPP.Application", wpsOnly[0], "仅 WPS 顺序第 1 为 KWPP.Application");
            TestAssert.Equal("WPP.Application", wpsOnly[1], "仅 WPS 顺序第 2 为 WPP.Application");

            List<string> pptOnly = ComAiThumbnailExporter.BuildCandidateProgIds(false, true);
            TestAssert.Equal(1, pptOnly.Count, "仅检测到 PowerPoint 时只保留 PowerPoint.Application");
            TestAssert.Equal("PowerPoint.Application", pptOnly[0], "仅 PowerPoint 命中 PowerPoint.Application");

            List<string> neither = ComAiThumbnailExporter.BuildCandidateProgIds(false, false);
            TestAssert.Equal(0, neither.Count, "两者都未检测到时快筛为空");

            List<string> negFiltered = ComAiThumbnailExporter.BuildCandidateProgIds(true, true, new[] { "kwpp.application" });
            TestAssert.Equal(2, negFiltered.Count, "负缓存命中后过滤不可用 ProgID");
            TestAssert.Equal("WPP.Application", negFiltered[0], "负缓存跳过 KWPP 后顺延 WPP.Application");

            // 2. PID 快照 diff 与 Quit 决策纯函数
            TestAssert.True(
                ComAiThumbnailExporter.SelectNewlySpawnedPid(new[] { 101, 202 }, new[] { 101, 202 }) == null,
                "无新出现 PID 时不记 ownedPid（保护老师已有进程）");
            TestAssert.Equal(
                303,
                ComAiThumbnailExporter.SelectNewlySpawnedPid(new[] { 101 }, new[] { 101, 303 }).GetValueOrDefault(-1),
                "恰有 1 个新增 PID 时返回该 PID");
            TestAssert.True(
                ComAiThumbnailExporter.SelectNewlySpawnedPid(new[] { 101 }, new[] { 101, 303, 404 }) == null,
                "同时出现 2 个新增 PID 时归属不明返回 null（按共享实例对待）");
            TestAssert.True(ComAiThumbnailExporter.ShouldQuitComApplication(303, 0), "仅 ownedPid 存在且 presentations.Count==0 才 Quit");
            TestAssert.False(ComAiThumbnailExporter.ShouldQuitComApplication(303, 1), "presentations.Count>0 时绝不 Quit");
            TestAssert.False(ComAiThumbnailExporter.ShouldQuitComApplication(303, -1), "presentations.Count 读取失败时绝不 Quit");
            TestAssert.False(ComAiThumbnailExporter.ShouldQuitComApplication(null, 0), "无 ownedPid 时绝不 Quit");

            // 3. PageSetup 宽高换算与 OleComMessageFilter 重试策略纯函数
            Size s169 = ComAiThumbnailExporter.ComputeTargetSizeForWidth(960, 540, 320);
            TestAssert.Equal(320, s169.Width, "16:9 换算目标宽 320");
            TestAssert.Equal(180, s169.Height, "16:9 换算目标高 180");
            Size s43 = ComAiThumbnailExporter.ComputeTargetSizeForWidth(720, 540, 320);
            TestAssert.Equal(240, s43.Height, "4:3 换算目标高 240");

            int sleptMs = 0;
            int retryDelay = OleComMessageFilter.EvaluateRetryRejectedCall(100, 2, ms => sleptMs += ms);
            TestAssert.Equal(50, sleptMs, "SERVERCALL_RETRYLATER 时短睡 50ms 重试");
            TestAssert.True(retryDelay >= 0 && retryDelay < 100, "RetryRejectedCall 返回 <100 避免弹出服务器正忙弹窗");
            TestAssert.Equal(-1, OleComMessageFilter.EvaluateRetryRejectedCall(20000, 2, _ => { }), "超过重试上限返回 -1 取消等待");
            TestAssert.Equal(-1, OleComMessageFilter.EvaluateRetryRejectedCall(100, 1, _ => { }), "SERVERCALL_REJECTED 返回 -1");

            // 4. 导出图像尺寸检查与 >360px 重采样规整到 320px
            byte[] smallJpg = CreateSolidJpegBytes(320, 180, Color.SteelBlue);
            int outW1;
            int outH1;
            byte[] keepSmall = ComAiThumbnailExporter.NormalizeExportedJpegBytes(smallJpg, 360, 320, 80L, out outW1, out outH1);
            TestAssert.True(keepSmall != null && outW1 == 320 && outH1 == 180, "宽度 <= 360 时保留原尺寸 320x180");

            byte[] bigJpg = CreateSolidJpegBytes(1280, 720, Color.DarkOrange);
            int outW2;
            int outH2;
            byte[] resampled = ComAiThumbnailExporter.NormalizeExportedJpegBytes(bigJpg, 360, 320, 80L, out outW2, out outH2);
            TestAssert.True(resampled != null && outW2 == 320 && outH2 == 180, "宽度 > 360 时用 HighQualityBicubic 重采样规整到 320x180");
            using (var ms = new MemoryStream(resampled, false))
            using (Image decoded = Image.FromStream(ms))
            {
                TestAssert.Equal(320, decoded.Width, "重采样落盘 JPEG 实际宽度精确为 320");
                TestAssert.Equal(180, decoded.Height, "重采样落盘 JPEG 实际高度精确为 180");
            }

            // 5. 模拟 COM 桥接验证：快筛拦截、ProgID 穿透与负缓存、隐藏打开参数、2参降级+重采样、PID 保护与逆序释放
            string tempDir = CreateTempDir("com_bridge");
            try
            {
                string pptxPath = Path.Combine(tempDir, "sample.pptx");
                File.WriteAllBytes(pptxPath, new byte[] { 1, 2, 3 });

                // (a) 未安装 WPS/PowerPoint 时快筛直接返回 ComUnavailable
                var noSuiteBridge = new FakeComAutomationBridge();
                using (var noSuiteExporter = new ComAiThumbnailExporter(
                    noSuiteBridge,
                    () => new OfficeSuiteProbeFlags(false, false),
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase)))
                {
                    AiThumbnailPageExportResult res = noSuiteExporter.OpenPresentation(pptxPath);
                    TestAssert.False(res.Success, "未检测到办公软件时打开失败");
                    TestAssert.True(res.IsComUnavailable, "未检测到办公软件返回 ComUnavailable");
                    TestAssert.Equal(0, noSuiteBridge.GetTypeCallHistory.Count, "快筛拦截后零 COM ProgID 探测开销");
                }

                // (b) KWPP CreateInstance 失败穿透到 WPP；会话负缓存记住 KWPP；WPP Visible=0 失败降级最小化；2 参降级 + >360px 规整
                var sharedNegCache = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var wppFallbackBridge = new FakeComAutomationBridge
                {
                    FailCreateForProgId = "KWPP.Application",
                    ThrowOnWppVisibleZero = true,
                    ThrowOnAlertsAndSecurity = true,
                    FailFourArgExport = true,
                    ExportedRawSizeOnTwoArg = new Size(1024, 576),
                    ExistingPidsBeforeLaunch = new[] { 111 },
                    SpawnedPidOnCreate = 222,
                    RemainingPresentationsCountOnClose = 0
                };
                using (var exp1 = new ComAiThumbnailExporter(
                    wppFallbackBridge,
                    () => new OfficeSuiteProbeFlags(true, true),
                    sharedNegCache))
                {
                    AiThumbnailPageExportResult openOk = exp1.OpenPresentation(pptxPath);
                    TestAssert.True(openOk.Success, "KWPP CreateInstance 失败后成功穿透到 WPP.Application");
                    TestAssert.Equal(2, wppFallbackBridge.GetTypeCallHistory.Count, "按 KWPP -> WPP 顺序探测");
                    TestAssert.Equal("KWPP.Application", wppFallbackBridge.GetTypeCallHistory[0], "首试 KWPP.Application");
                    TestAssert.Equal("WPP.Application", wppFallbackBridge.GetTypeCallHistory[1], "次试 WPP.Application");
                    TestAssert.True(sharedNegCache.Contains("KWPP.Application"), "彻底不可用的 KWPP.Application 记入负缓存");
                    TestAssert.True(wppFallbackBridge.SetWindowStateMinimizedCalled, "WPP Visible=0 失败后兜底设 WindowState=2 最小化");
                    TestAssert.True(wppFallbackBridge.OpenArgsMatchedReadOnlyUntitledNoWindow, "Presentations.Open 严格传 ReadOnly=-1, Untitled=-1, WithWindow=0");
                    TestAssert.Equal(222, exp1.OwnedProcessId.GetValueOrDefault(-1), "新出现的 PID 222 记为 ownedPid");

                    string outImg = Path.Combine(tempDir, "out_p1.jpg");
                    AiThumbnailPageExportResult pageRes = exp1.ExportPage(pptxPath, 1, outImg);
                    TestAssert.True(pageRes.Success, "4 参 Export 失败后降级 2 参成功");
                    TestAssert.Equal(320, pageRes.ExportedWidth, "2 参产出 1024x576 自动规整到 320 宽");
                    TestAssert.Equal(180, pageRes.ExportedHeight, "2 参产出 1024x576 自动规整到 180 高");

                    exp1.CloseSession();
                    TestAssert.True(wppFallbackBridge.QuitCalled, "ownedPid=222 且 presentations.Count==0 时调用 app.Quit()");
                    TestAssert.True(wppFallbackBridge.VerifyReverseReleaseOrder(), "关闭时按 PageSetup->Slides->Presentation->Presentations->Application 逆序释放 RCW");
                }

                // 再次使用同一负缓存：直接跳过 KWPP.Application
                var secondPassBridge = new FakeComAutomationBridge();
                using (var exp2 = new ComAiThumbnailExporter(
                    secondPassBridge,
                    () => new OfficeSuiteProbeFlags(true, true),
                    sharedNegCache))
                {
                    TestAssert.True(exp2.OpenPresentation(pptxPath).Success, "二次打开复用负缓存成功");
                    TestAssert.Equal(1, secondPassBridge.GetTypeCallHistory.Count, "命中负缓存直接跳过 KWPP");
                    TestAssert.Equal("WPP.Application", secondPassBridge.GetTypeCallHistory[0], "直接从 WPP.Application 启动");
                }

                // (c) CreateInstance 成功但 Open 失败（文件损坏）穿透到 PowerPoint 且不把 KWPP 误加入永久负缓存；PowerPoint 绝不设 Visible=0；已有进程绝不 Quit
                var pptFallbackBridge = new FakeComAutomationBridge
                {
                    FailOpenForProgIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    {
                        "KWPP.Application",
                        "WPP.Application"
                    },
                    ExistingPidsBeforeLaunch = new[] { 999 },
                    SpawnedPidOnCreate = null // 复用老师已开进程，无新 PID
                };
                var openFailNegCache = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var exp3 = new ComAiThumbnailExporter(
                    pptFallbackBridge,
                    () => new OfficeSuiteProbeFlags(true, true),
                    openFailNegCache))
                {
                    TestAssert.True(exp3.OpenPresentation(pptxPath).Success, "KWPP/WPP Open 失败后穿透到 PowerPoint.Application 成功");
                    TestAssert.False(pptFallbackBridge.PowerPointVisibleSetAttempted, "PowerPoint.Application 绝不设置 Visible=0");
                    TestAssert.False(openFailNegCache.Contains("KWPP.Application"), "单文件 Open 失败不误拉黑 KWPP ProgID");
                    TestAssert.True(exp3.OwnedProcessId == null, "未出现新 PID 时 ownedPid 为空");

                    exp3.CloseSession();
                    TestAssert.False(pptFallbackBridge.QuitCalled, "无 ownedPid 时绝不调用 app.Quit() 影响老师已打开进程");
                    TestAssert.True(pptFallbackBridge.VerifyReverseReleaseOrder(), "无 ownedPid 时仅按逆序释放 RCW 而不退出共享实例");
                }

                // (d) 4参直接成功 + 有 ownedPid 但 presentations.Count>0 时绝不 Quit
                var sharedInstanceBridge = new FakeComAutomationBridge
                {
                    FailFourArgExport = false,
                    ExistingPidsBeforeLaunch = new int[0],
                    SpawnedPidOnCreate = 456,
                    RemainingPresentationsCountOnClose = 1
                };
                using (var exp4 = new ComAiThumbnailExporter(
                    sharedInstanceBridge,
                    () => new OfficeSuiteProbeFlags(true, false),
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase)))
                {
                    AiThumbnailPageExportResult res4 = exp4.ExportPage(pptxPath, 2, Path.Combine(tempDir, "out_p2.jpg"));
                    TestAssert.True(res4.Success && res4.ExportedWidth == 320 && res4.ExportedHeight == 180, "4 参 Slide.Export 直接导出 320x180 成功");
                    exp4.CloseSession();
                    TestAssert.False(sharedInstanceBridge.QuitCalled, "ownedPid 存在但 presentations.Count>0 时绝不调用 app.Quit()");
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestStage2PriorityWindowAndLargeDeckQueue()
        {
            // 1. <=100 页全导：优先页窗口 [p-2, p+6] 必须全部排在其余页之前
            List<int> q20 = AiThumbnailExportCoordinator.BuildExportQueue(20, 10);
            TestAssert.Equal(20, q20.Count, "20 页课件导出队列包含全部 20 页");
            TestAssert.Equal(10, q20[0], "第 1 个导出的是当前优先页 10");
            var first9 = new HashSet<int>(q20.GetRange(0, 9));
            for (int p = 8; p <= 16; p++)
            {
                TestAssert.True(first9.Contains(p), "优先窗口 [8..16] 页 " + p + " 全部位于前 9 位");
            }

            // 2. 边界 <=100 vs >100
            TestAssert.Equal(100, AiThumbnailExportCoordinator.BuildExportQueue(100, 50).Count, "100 页走正常全导共 100 页");
            List<int> q120 = AiThumbnailExportCoordinator.BuildExportQueue(120, 50);
            TestAssert.Equal(25, q120.Count, ">100 页启用窗口模式，50 前后各 12 页共 25 页");
            for (int i = 0; i < q120.Count; i++)
            {
                TestAssert.True(q120[i] >= 38 && q120[i] <= 62, ">100 页窗口页码 " + q120[i] + " 落在 [38..62]");
            }

            // 3. 真实协调器在 STA + BelowNormal 后台线程上按窗口导出 & 动态 SetPriorityPage 补导
            string tempDir = CreateTempDir("coord_window");
            try
            {
                string configDir = Path.Combine(tempDir, "_Config");
                var cache = new AiThumbnailCacheManager(configDir);
                var fakeExporter = new FakeScriptedExporter();

                using (var firstDone = new ManualResetEventSlim(false))
                using (var secondDone = new ManualResetEventSlim(false))
                using (var coordinator = new AiThumbnailExportCoordinator(
                    cache,
                    fakeExporter,
                    action => action(),
                    openTimeoutMs: 5000,
                    pageTimeoutMs: 5000,
                    interPageSleepMs: 15))
                {
                    int completedEvents = 0;
                    coordinator.ExportCompleted += status =>
                    {
                        int n = Interlocked.Increment(ref completedEvents);
                        if (n == 1)
                        {
                            firstDone.Set();
                        }
                        else if (n == 2)
                        {
                            secondDone.Set();
                        }
                    };

                    // 120 页课件从第 20 页打开：只导 [8..32]
                    long gen = coordinator.EnsureStarted("deck120.pptx", "fp_120", 120, 20);
                    TestAssert.True(gen > 0, ">100 页任务启动返回有效 generation");
                    TestAssert.True(firstDone.Wait(5000), ">100 页首批窗口导出完成");

                    TestAssert.Equal(ThreadPriority.BelowNormal, fakeExporter.ObservedThreadPriority, "协调器后台线程优先级为 BelowNormal");
                    TestAssert.Equal(ApartmentState.STA, fakeExporter.ObservedApartmentState, "协调器后台线程公寓模型为 STA");
                    TestAssert.Equal(25, fakeExporter.ExportedPages.Count, "120 页课件首批仅导出 [8..32] 共 25 页");
                    for (int p = 8; p <= 32; p++)
                    {
                        TestAssert.True(fakeExporter.ExportedPages.Contains(p), "首批窗口包含第 " + p + " 页");
                    }

                    // 验证 [18..26] 优先窗口排在其余页之前
                    int lastPriorityIdx = -1;
                    int firstOuterIdx = int.MaxValue;
                    for (int i = 0; i < fakeExporter.ExportedPages.Count; i++)
                    {
                        int p = fakeExporter.ExportedPages[i];
                        if (p >= 18 && p <= 26)
                        {
                            lastPriorityIdx = Math.Max(lastPriorityIdx, i);
                        }
                        else
                        {
                            firstOuterIdx = Math.Min(firstOuterIdx, i);
                        }
                    }
                    TestAssert.True(lastPriorityIdx < firstOuterIdx, "优先窗口 [18..26] 严格先于其余窗口页导出");

                    // 移动窗口到第 80 页 -> 仅补导 [68..92]
                    coordinator.SetPriorityPage(80);
                    TestAssert.True(secondDone.Wait(5000), "SetPriorityPage(80) 移动窗口后补导完成");
                    TestAssert.Equal(50, fakeExporter.ExportedPages.Count, "补导后累计导出 [8..32] + [68..92] 共 50 页");
                    for (int p = 68; p <= 92; p++)
                    {
                        TestAssert.True(fakeExporter.ExportedPages.Contains(p), "补导窗口包含第 " + p + " 页");
                    }
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestStage2CoordinatorSerializationCancellationAndReuse()
        {
            string tempDir = CreateTempDir("coord_serial");
            try
            {
                string configDir = Path.Combine(tempDir, "_Config");
                var cache = new AiThumbnailCacheManager(configDir);

                using (var fileAPage1Entered = new ManualResetEventSlim(false))
                using (var releaseFileAPage1 = new ManualResetEventSlim(false))
                using (var fileBDone = new ManualResetEventSlim(false))
                {
                    var exporter = new FakeScriptedExporter
                    {
                        OnBeforeExportPage = (file, page) =>
                        {
                            if (file == "A.pptx" && page == 1)
                            {
                                fileAPage1Entered.Set();
                                releaseFileAPage1.Wait(5000);
                            }
                        }
                    };

                    var uiQueue = new Queue<Action>();
                    var uiQueueLock = new object();
                    var readyPagesReceived = new List<int>();
                    AiThumbnailExportStatus completedStatus = null;

                    using (var coordinator = new AiThumbnailExportCoordinator(
                        cache,
                        exporter,
                        action =>
                        {
                            lock (uiQueueLock)
                            {
                                uiQueue.Enqueue(action);
                            }
                        },
                        openTimeoutMs: 5000,
                        pageTimeoutMs: 5000,
                        interPageSleepMs: 0))
                    {
                        coordinator.PageReady += p => readyPagesReceived.Add(p);
                        coordinator.ExportCompleted += s =>
                        {
                            completedStatus = s;
                            if (s != null && s.Fingerprint == "fp_file_b")
                            {
                                fileBDone.Set();
                            }
                        };

                        long g1 = coordinator.EnsureStarted("A.pptx", "fp_file_a", 12, 1);
                        TestAssert.True(fileAPage1Entered.Wait(3000), "File A 开始导出第 1 页并暂停");

                        // 同文件复用在途任务并更新优先页
                        long g1Reuse = coordinator.EnsureStarted("A.pptx", "fp_file_a", 12, 10);
                        TestAssert.Equal(g1, g1Reuse, "同文件在途复用原 generation 不重启任务");
                        TestAssert.Equal(1, exporter.OpenCallCount, "同文件复用未重复调用 OpenPresentation");

                        // 换文件：generation++ 取消旧任务，调用方不阻塞，且旧会话必须关闭释放后才起新任务
                        long g2 = coordinator.EnsureStarted("B.pptx", "fp_file_b", 3, 1);
                        TestAssert.Equal(g1 + 1, g2, "换文件后 generation 严格递增");
                        TestAssert.False(exporter.OpenedFilesHistory.Contains("B.pptx"), "旧任务未释放前绝不启动新文件 B 的 COM 打开");

                        // 放行 File A 第 1 页，旧任务收尾 CloseSession 后新任务 File B 自动启动
                        releaseFileAPage1.Set();
                        TestAssert.True(coordinator.WaitForIdleForTest(5000), "等待协调器串行完成 File B");

                        // 排空 UI 投递队列：File A 残留的 gen1 回调必须被 generation 防串台全部拦截
                        DrainUiQueue(uiQueue, uiQueueLock);
                        TestAssert.True(fileBDone.IsSet, "File B 在旧任务释放后顺利完成");
                        TestAssert.Equal(1, exporter.MaxConcurrentSessions, "全程严格串行：最大并发会话数为 1");
                        TestAssert.True(exporter.ClosedBeforeNextOpened, "旧任务 CloseSession 先于新任务 OpenPresentation 执行");
                        TestAssert.Equal(g2, completedStatus != null ? completedStatus.Generation : -1, "完成状态属于最新 generation");
                        TestAssert.Equal(3, readyPagesReceived.Count, "过期 generation 1 回调全部被拦截，仅收到 File B 的 3 页 Ready");
                    }
                }

                // 验证 SynchronizationContext 注入投递路径
                var syncCtx = new RecordingSyncContext();
                var syncExporter = new FakeScriptedExporter();
                using (var syncDone = new ManualResetEventSlim(false))
                using (var syncCoordinator = new AiThumbnailExportCoordinator(cache, syncExporter, syncCtx))
                {
                    syncCoordinator.ExportCompleted += _ => syncDone.Set();
                    syncCoordinator.EnsureStarted("C.pptx", "fp_file_c", 2, 1);
                    TestAssert.True(syncDone.Wait(5000), "SynchronizationContext 注入路径完成导出");
                    TestAssert.True(syncCtx.PostCount >= 3, "PageReady/StatusChanged/ExportCompleted 经 SynchronizationContext.Post 投递");
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestStage2CoordinatorCacheIntegration()
        {
            string tempDir = CreateTempDir("coord_cache");
            try
            {
                string configDir = Path.Combine(tempDir, "_Config");
                var cache = new AiThumbnailCacheManager(configDir);
                string fp = "fp_cached_mix";
                byte[] existingImg = CreateSolidJpegBytes(320, 180, Color.ForestGreen);

                // 预先落盘第 1、3、5 页
                TestAssert.True(cache.TrySavePageImage(fp, 1, existingImg, pageCount: 6), "预缓存第 1 页");
                TestAssert.True(cache.TrySavePageImage(fp, 3, existingImg, pageCount: 6), "预缓存第 3 页");
                TestAssert.True(cache.TrySavePageImage(fp, 5, existingImg, pageCount: 6), "预缓存第 5 页");

                var exporter = new FakeScriptedExporter();
                var readyPages = new List<int>();
                AiThumbnailExportStatus finalStatus = null;

                using (var done = new ManualResetEventSlim(false))
                using (var coordinator = new AiThumbnailExportCoordinator(
                    cache,
                    exporter,
                    action => action(),
                    openTimeoutMs: 5000,
                    pageTimeoutMs: 5000,
                    interPageSleepMs: 0))
                {
                    coordinator.PageReady += p => readyPages.Add(p);
                    coordinator.ExportCompleted += s =>
                    {
                        finalStatus = s;
                        done.Set();
                    };

                    coordinator.EnsureStarted("mix.pptx", fp, 6, 1);
                    TestAssert.True(done.Wait(5000), "混合缓存课件导出完成");

                    TestAssert.Equal(3, exporter.ExportedPages.Count, "仅导出未缓存的 2、4、6 页");
                    TestAssert.False(exporter.ExportedPages.Contains(1), "已缓存第 1 页跳过导出");
                    TestAssert.False(exporter.ExportedPages.Contains(3), "已缓存第 3 页跳过导出");
                    TestAssert.False(exporter.ExportedPages.Contains(5), "已缓存第 5 页跳过导出");
                    TestAssert.Equal(6, readyPages.Count, "所有 6 页（含跳过缓存页）均报告 PageReady");
                    TestAssert.True(finalStatus != null && finalStatus.IsCompleted && finalStatus.ReadyCount == 6 && !finalStatus.IsExporting,
                        "完成状态标记 Completed 且 ReadyCount=6");

                    AiThumbnailCacheIndex idx = cache.LoadIndex();
                    AiThumbnailCacheEntry entry = idx.Entries.Find(e => e.Fingerprint == fp);
                    TestAssert.True(entry != null && entry.PageCount == 6 && entry.CachedPages.Count == 6,
                        "缓存索引已更新 PageCount=6 与全部 6 页记录");
                }

                // 二次打开全缓存课件：零 COM 启动，直接完成
                var zeroComExporter = new FakeScriptedExporter();
                var cachedReady = new List<int>();
                using (var done2 = new ManualResetEventSlim(false))
                using (var coordinator2 = new AiThumbnailExportCoordinator(
                    cache,
                    zeroComExporter,
                    action => action(),
                    openTimeoutMs: 5000,
                    pageTimeoutMs: 5000,
                    interPageSleepMs: 0))
                {
                    coordinator2.PageReady += p => cachedReady.Add(p);
                    coordinator2.ExportCompleted += _ => done2.Set();
                    coordinator2.EnsureStarted("mix.pptx", fp, 6, 1);
                    TestAssert.True(done2.Wait(5000), "全缓存命中直接完成");
                    TestAssert.Equal(0, zeroComExporter.OpenCallCount, "全缓存命中不启动 COM Open");
                    TestAssert.Equal(0, zeroComExporter.ExportedPages.Count, "全缓存命中不导出任何页");
                    TestAssert.Equal(6, cachedReady.Count, "全缓存命中仍汇报全部 6 页 Ready");
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestStage2CoordinatorWatchdogsAndFailureDegradation()
        {
            string tempDir = CreateTempDir("coord_watchdog");
            try
            {
                string configDir = Path.Combine(tempDir, "_Config");
                var cache = new AiThumbnailCacheManager(configDir);

                // 1. Open 超时看门狗：不强杀进程，立即返回超时降级且迟到完成不改写已回退结果
                using (var releaseLateOpen = new ManualResetEventSlim(false))
                using (var openFailedDone = new ManualResetEventSlim(false))
                {
                    var hangOpenExporter = new FakeScriptedExporter
                    {
                        SimulatedOwnedPid = 4242,
                        OnOpenPresentation = _ =>
                        {
                            releaseLateOpen.Wait(2000);
                            return AiThumbnailPageExportResult.Ok();
                        }
                    };

                    AiThumbnailExportStatus openTimeoutStatus = null;
                    int openLatePageReadyCount = 0;
                    int openLateCompletedCount = 0;
                    using (var coord = new AiThumbnailExportCoordinator(
                        cache,
                        hangOpenExporter,
                        action => action(),
                        openTimeoutMs: 60,
                        pageTimeoutMs: 5000,
                        interPageSleepMs: 0))
                    {
                        coord.PageReady += _ => Interlocked.Increment(ref openLatePageReadyCount);
                        coord.ExportCompleted += _ => Interlocked.Increment(ref openLateCompletedCount);
                        coord.ExportFailed += s =>
                        {
                            openTimeoutStatus = s;
                            openFailedDone.Set();
                        };

                        coord.EnsureStarted("hang_open.pptx", "fp_hang_open", 5, 1);
                        TestAssert.True(openFailedDone.Wait(1000), "Open 看门狗在超时后立即触发 ExportFailed");
                        TestAssert.True(openTimeoutStatus != null && !openTimeoutStatus.IsExporting && !openTimeoutStatus.IsCompleted && openTimeoutStatus.IsTimedOut && openTimeoutStatus.ShouldFallbackToTextList,
                            "Open 超时状态正确标记 IsTimedOut 与降级退文字列表");
                        TestAssert.True(AiThumbnailPickerLayoutHelper.ShouldUseTextListOnly("hang_open.pptx", openTimeoutStatus),
                            "Open 超时状态驱动选页器判定为文字列表");

                        releaseLateOpen.Set();
                        TestAssert.True(coord.WaitForIdleForTest(2000), "Open 迟到完成后协调器安全结束");
                        AiThumbnailExportStatus afterLate = coord.GetStatusSnapshot();
                        TestAssert.True(afterLate.IsTimedOut && afterLate.ShouldFallbackToTextList && !afterLate.IsCompleted,
                            "Open 迟到完成不覆盖已回退的超时状态");
                        TestAssert.Equal(0, openLatePageReadyCount, "Open 迟到完成不触发 PageReady");
                        TestAssert.Equal(0, openLateCompletedCount, "Open 迟到完成不触发 ExportCompleted");
                    }
                }

                // 2. 单页导出超时看门狗：不杀进程，外部计时器立即通知超时回退，迟到完成不写缓存
                using (var releaseLatePage = new ManualResetEventSlim(false))
                using (var pageFailedDone = new ManualResetEventSlim(false))
                {
                    var hangPageExporter = new FakeScriptedExporter
                    {
                        SimulatedOwnedPid = 5353,
                        OnBeforeExportPage = (_, __) => releaseLatePage.Wait(2000)
                    };

                    AiThumbnailExportStatus pageTimeoutStatus = null;
                    int pageLateReadyCount = 0;
                    int pageLateCompletedCount = 0;
                    using (var coord = new AiThumbnailExportCoordinator(
                        cache,
                        hangPageExporter,
                        action => action(),
                        openTimeoutMs: 5000,
                        pageTimeoutMs: 50,
                        interPageSleepMs: 0))
                    {
                        coord.PageReady += _ => Interlocked.Increment(ref pageLateReadyCount);
                        coord.ExportCompleted += _ => Interlocked.Increment(ref pageLateCompletedCount);
                        coord.ExportFailed += s =>
                        {
                            pageTimeoutStatus = s;
                            pageFailedDone.Set();
                        };

                        coord.EnsureStarted("hang_page.pptx", "fp_hang_page", 4, 1);
                        TestAssert.True(pageFailedDone.Wait(500), "单页看门狗不等待阻塞线程，快速通知失败");
                        TestAssert.True(pageTimeoutStatus != null && pageTimeoutStatus.IsTimedOut && pageTimeoutStatus.ShouldFallbackToTextList && !pageTimeoutStatus.IsExporting,
                            "单页超时标记 IsTimedOut 且建议退文字列表");
                        TestAssert.True(AiThumbnailPickerLayoutHelper.ShouldUseTextListOnly("hang_page.pptx", pageTimeoutStatus),
                            "单页超时状态驱动选页器判定为文字列表");

                        releaseLatePage.Set();
                        TestAssert.True(coord.WaitForIdleForTest(2000), "单页迟到完成后协调器安全结束");
                        AiThumbnailExportStatus afterPageLate = coord.GetStatusSnapshot();
                        TestAssert.True(afterPageLate.IsTimedOut && afterPageLate.ShouldFallbackToTextList && !afterPageLate.IsCompleted,
                            "单页迟到完成不改写已回退状态");
                        TestAssert.Equal(0, cache.GetCachedPages("fp_hang_page").Count, "单页超时迟到完成绝不写入缩略图缓存");
                        TestAssert.Equal(0, pageLateReadyCount, "单页超时迟到完成不触发 PageReady");
                        TestAssert.Equal(0, pageLateCompletedCount, "单页超时迟到完成不触发 ExportCompleted");
                    }
                }

                // 3. 无 COM 可用降级状态
                using (var noComDone = new ManualResetEventSlim(false))
                {
                    var noComExporter = new FakeScriptedExporter
                    {
                        OnOpenPresentation = _ => AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.ComUnavailable, "no com")
                    };
                    AiThumbnailExportStatus noComStatus = null;
                    using (var coord = new AiThumbnailExportCoordinator(
                        cache,
                        noComExporter,
                        action => action(),
                        openTimeoutMs: 5000,
                        pageTimeoutMs: 5000,
                        interPageSleepMs: 0))
                    {
                        coord.ExportFailed += s =>
                        {
                            noComStatus = s;
                            noComDone.Set();
                        };

                        coord.EnsureStarted("nocom.pptx", "fp_nocom", 5, 1);
                        TestAssert.True(noComDone.Wait(3000), "无 COM 立即回调失败");
                        TestAssert.True(noComStatus != null && noComStatus.IsComUnavailable && noComStatus.ShouldFallbackToTextList && !noComStatus.IsCompleted,
                            "无 COM 正确设置 IsComUnavailable 与 ShouldFallbackToTextList");
                    }
                }

                // 4. 单页局部失败 vs 全部页失败
                using (var partialDone = new ManualResetEventSlim(false))
                {
                    var partialExporter = new FakeScriptedExporter
                    {
                        FailPages = new HashSet<int> { 2 }
                    };
                    AiThumbnailExportStatus partialStatus = null;
                    using (var coord = new AiThumbnailExportCoordinator(
                        cache,
                        partialExporter,
                        action => action(),
                        openTimeoutMs: 5000,
                        pageTimeoutMs: 5000,
                        interPageSleepMs: 0))
                    {
                        coord.ExportCompleted += s =>
                        {
                            partialStatus = s;
                            partialDone.Set();
                        };
                        coord.EnsureStarted("partial.pptx", "fp_partial", 4, 1);
                        TestAssert.True(partialDone.Wait(3000), "单页失败不阻断其余页完成");
                        TestAssert.True(partialStatus != null && partialStatus.IsCompleted && partialStatus.ReadyCount == 3 && partialStatus.FailedCount == 1 && !partialStatus.ShouldFallbackToTextList,
                            "局部失败仍 Completed (Ready=3, Failed=1) 不退文字列表");
                    }
                }

                using (var allFailDone = new ManualResetEventSlim(false))
                {
                    var allFailExporter = new FakeScriptedExporter
                    {
                        FailPages = new HashSet<int> { 1, 2, 3 }
                    };
                    AiThumbnailExportStatus allFailStatus = null;
                    using (var coord = new AiThumbnailExportCoordinator(
                        cache,
                        allFailExporter,
                        action => action(),
                        openTimeoutMs: 5000,
                        pageTimeoutMs: 5000,
                        interPageSleepMs: 0))
                    {
                        coord.ExportFailed += s =>
                        {
                            allFailStatus = s;
                            allFailDone.Set();
                        };
                        coord.EnsureStarted("allfail.pptx", "fp_allfail", 3, 1);
                        TestAssert.True(allFailDone.Wait(3000), "全部页失败触发 ExportFailed");
                        TestAssert.True(allFailStatus != null && !allFailStatus.IsCompleted && allFailStatus.ReadyCount == 0 && allFailStatus.ShouldFallbackToTextList,
                            "全部页失败自动设置 ShouldFallbackToTextList=true");
                    }
                }

                // 5. 仅实现基础单页接口 IAiThumbnailExporter 的轻量假实现也能直接驱动协调器
                using (var simpleDone = new ManualResetEventSlim(false))
                {
                    var simpleExporter = new SimpleSinglePageFakeExporter();
                    AiThumbnailExportStatus simpleStatus = null;
                    using (var coord = new AiThumbnailExportCoordinator(
                        cache,
                        simpleExporter,
                        action => action(),
                        openTimeoutMs: 5000,
                        pageTimeoutMs: 5000,
                        interPageSleepMs: 0))
                    {
                        coord.ExportCompleted += s =>
                        {
                            simpleStatus = s;
                            simpleDone.Set();
                        };
                        coord.EnsureStarted("simple.pptx", "fp_simple", 3, 2);
                        TestAssert.True(simpleDone.Wait(3000), "仅实现单页接口 IAiThumbnailExporter 的假实现完成导出");
                        TestAssert.Equal(3, simpleExporter.ExportedCount, "单页假实现导出全部 3 页");
                        TestAssert.Equal(2, simpleExporter.FirstPageExported, "单页假实现先导出优先页 2");
                        TestAssert.True(simpleStatus != null && simpleStatus.IsCompleted && simpleStatus.ReadyCount == 3, "单页假实现完成状态 ReadyCount=3");
                    }
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private sealed class SimpleSinglePageFakeExporter : IAiThumbnailExporter
        {
            public int ExportedCount;
            public int FirstPageExported;

            public AiThumbnailPageExportResult ExportPage(string filePath, int pageNumber, string targetJpgPath)
            {
                if (ExportedCount == 0)
                {
                    FirstPageExported = pageNumber;
                }

                ExportedCount++;
                byte[] bytes = CreateSolidJpegBytes(320, 180, Color.MediumSeaGreen);
                string dir = Path.GetDirectoryName(targetJpgPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllBytes(targetJpgPath, bytes);
                return AiThumbnailPageExportResult.Ok(320, 180);
            }
        }

        private static void DrainUiQueue(Queue<Action> queue, object gate)
        {
            while (true)
            {
                Action next = null;
                lock (gate)
                {
                    if (queue.Count > 0)
                    {
                        next = queue.Dequeue();
                    }
                }

                if (next == null)
                {
                    break;
                }

                next();
            }
        }

        private static byte[] CreateSolidJpegBytes(int width, int height, Color color)
        {
            using (var src = new Bitmap(width, height))
            using (Graphics g = Graphics.FromImage(src))
            using (var ms = new MemoryStream())
            {
                g.Clear(color);
                src.Save(ms, ImageFormat.Jpeg);
                return ms.ToArray();
            }
        }

        private sealed class RecordingSyncContext : SynchronizationContext
        {
            public int PostCount;

            public override void Post(SendOrPostCallback d, object state)
            {
                Interlocked.Increment(ref PostCount);
                if (d != null)
                {
                    d(state);
                }
            }
        }

        private sealed class FakeScriptedExporter : IAiThumbnailSessionExporter
        {
            private readonly object _gate = new object();
            private int _concurrentSessions;
            private bool _hasOpenSession;
            private string _openFile;

            public readonly List<int> ExportedPages = new List<int>();
            public readonly List<string> OpenedFilesHistory = new List<string>();
            public readonly HashSet<string> FailedOpenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<int> FailPages = new HashSet<int>();
            public Func<string, AiThumbnailPageExportResult> OnOpenPresentation;
            public Action<string, int> OnBeforeExportPage;
            public int? SimulatedOwnedPid;
            public int OpenCallCount;
            public int MaxConcurrentSessions;
            public bool ClosedBeforeNextOpened = true;
            public ThreadPriority ObservedThreadPriority;
            public ApartmentState ObservedApartmentState;

            public int? OwnedProcessId
            {
                get { return SimulatedOwnedPid; }
            }

            public AiThumbnailPageExportResult OpenPresentation(string filePath)
            {
                lock (_gate)
                {
                    OpenCallCount++;
                    ObservedThreadPriority = Thread.CurrentThread.Priority;
                    ObservedApartmentState = Thread.CurrentThread.GetApartmentState();
                    if (_hasOpenSession)
                    {
                        ClosedBeforeNextOpened = false;
                    }

                    _hasOpenSession = true;
                    _openFile = filePath;
                    _concurrentSessions++;
                    if (_concurrentSessions > MaxConcurrentSessions)
                    {
                        MaxConcurrentSessions = _concurrentSessions;
                    }

                    OpenedFilesHistory.Add(filePath);
                }

                if (OnOpenPresentation != null)
                {
                    return OnOpenPresentation(filePath);
                }

                if (FailedOpenFiles.Contains(filePath))
                {
                    return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.OpenFailed, "scripted open fail");
                }

                return AiThumbnailPageExportResult.Ok();
            }

            public AiThumbnailPageExportResult ExportPage(string filePath, int pageNumber, string targetJpgPath)
            {
                lock (_gate)
                {
                    ObservedThreadPriority = Thread.CurrentThread.Priority;
                    ObservedApartmentState = Thread.CurrentThread.GetApartmentState();
                }

                if (OnBeforeExportPage != null)
                {
                    OnBeforeExportPage(filePath, pageNumber);
                }

                if (FailPages.Contains(pageNumber))
                {
                    return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.ExportFailed, "scripted page fail");
                }

                lock (_gate)
                {
                    ExportedPages.Add(pageNumber);
                }

                byte[] bytes = CreateSolidJpegBytes(320, 180, Color.CornflowerBlue);
                string dir = Path.GetDirectoryName(targetJpgPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllBytes(targetJpgPath, bytes);
                return AiThumbnailPageExportResult.Ok(320, 180);
            }

            public void CloseSession()
            {
                lock (_gate)
                {
                    if (_hasOpenSession)
                    {
                        _hasOpenSession = false;
                        _openFile = null;
                        _concurrentSessions = Math.Max(0, _concurrentSessions - 1);
                    }
                }
            }

            public void Dispose()
            {
                CloseSession();
            }
        }

        private sealed class FakeComAutomationBridge : IComAutomationBridge
        {
            private sealed class FakeComObj
            {
                public string Kind;
                public string ProgId;
                public int SlideIndex;
            }

            public readonly List<string> GetTypeCallHistory = new List<string>();
            public readonly List<string> ReleasedOrder = new List<string>();

            public string FailCreateForProgId;
            public HashSet<string> FailOpenForProgIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public bool ThrowOnWppVisibleZero;
            public bool ThrowOnAlertsAndSecurity;
            public bool FailFourArgExport;
            public Size ExportedRawSizeOnTwoArg = new Size(320, 180);
            public int[] ExistingPidsBeforeLaunch = new int[0];
            public int? SpawnedPidOnCreate;
            public int[] SpawnedPidsOnCreate;
            public int RemainingPresentationsCountOnClose = 0;

            public bool SetWindowStateMinimizedCalled;
            public bool OpenArgsMatchedReadOnlyUntitledNoWindow;
            public bool PowerPointVisibleSetAttempted;
            public bool QuitCalled;

            private bool _instanceCreated;
            private string _currentProgId;

            public Type GetTypeFromProgId(string progId)
            {
                GetTypeCallHistory.Add(progId);
                return typeof(FakeComObj);
            }

            public object CreateInstance(Type progType)
            {
                string progId = GetTypeCallHistory.Count > 0 ? GetTypeCallHistory[GetTypeCallHistory.Count - 1] : string.Empty;
                if (string.Equals(progId, FailCreateForProgId, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("CreateInstance failed for " + progId);
                }

                _instanceCreated = true;
                _currentProgId = progId;
                return new FakeComObj { Kind = "Application", ProgId = progId };
            }

            public object GetProperty(object target, string propertyName)
            {
                var obj = target as FakeComObj;
                if (obj == null)
                {
                    return null;
                }

                if (obj.Kind == "Application" && propertyName == "Presentations")
                {
                    return new FakeComObj { Kind = "Presentations", ProgId = obj.ProgId };
                }

                if (obj.Kind == "Presentations" && propertyName == "Count")
                {
                    return RemainingPresentationsCountOnClose;
                }

                if (obj.Kind == "Presentation" && propertyName == "Slides")
                {
                    return new FakeComObj { Kind = "Slides", ProgId = obj.ProgId };
                }

                if (obj.Kind == "Presentation" && propertyName == "PageSetup")
                {
                    return new FakeComObj { Kind = "PageSetup", ProgId = obj.ProgId };
                }

                if (obj.Kind == "Slides" && propertyName == "Count")
                {
                    return 5;
                }

                if (obj.Kind == "PageSetup" && propertyName == "SlideWidth")
                {
                    return 960.0f;
                }

                if (obj.Kind == "PageSetup" && propertyName == "SlideHeight")
                {
                    return 540.0f;
                }

                return null;
            }

            public void SetProperty(object target, string propertyName, object value)
            {
                var obj = target as FakeComObj;
                if (obj == null)
                {
                    return;
                }

                if (ThrowOnAlertsAndSecurity && (propertyName == "DisplayAlerts" || propertyName == "AutomationSecurity"))
                {
                    throw new NotSupportedException("property unsupported");
                }

                if (propertyName == "Visible" && ComAiThumbnailExporter.IsPowerPointProgId(obj.ProgId))
                {
                    PowerPointVisibleSetAttempted = true;
                }

                if (ThrowOnWppVisibleZero && propertyName == "Visible" && !ComAiThumbnailExporter.IsPowerPointProgId(obj.ProgId))
                {
                    throw new NotSupportedException("Visible unsupported");
                }

                if (propertyName == "WindowState" && Convert.ToInt32(value) == 2)
                {
                    SetWindowStateMinimizedCalled = true;
                }
            }

            public object InvokeMethod(object target, string methodName, params object[] args)
            {
                var obj = target as FakeComObj;
                if (obj == null)
                {
                    return null;
                }

                if (obj.Kind == "Presentations" && methodName == "Open")
                {
                    if (args != null
                        && args.Length == 4
                        && Convert.ToInt32(args[1]) == -1
                        && Convert.ToInt32(args[2]) == -1
                        && Convert.ToInt32(args[3]) == 0)
                    {
                        OpenArgsMatchedReadOnlyUntitledNoWindow = true;
                    }

                    if (FailOpenForProgIds.Contains(obj.ProgId))
                    {
                        throw new InvalidOperationException("Open failed for " + obj.ProgId);
                    }

                    return new FakeComObj { Kind = "Presentation", ProgId = obj.ProgId };
                }

                if (obj.Kind == "Slide" && methodName == "Export")
                {
                    string exportPath = args[0] as string;
                    if (args.Length == 4)
                    {
                        if (FailFourArgExport)
                        {
                            throw new NotSupportedException("4-arg export unsupported");
                        }

                        File.WriteAllBytes(exportPath, CreateSolidJpegBytes(Convert.ToInt32(args[2]), Convert.ToInt32(args[3]), Color.Teal));
                        return null;
                    }

                    File.WriteAllBytes(exportPath, CreateSolidJpegBytes(ExportedRawSizeOnTwoArg.Width, ExportedRawSizeOnTwoArg.Height, Color.Teal));
                    return null;
                }

                if (obj.Kind == "Application" && methodName == "Quit")
                {
                    QuitCalled = true;
                }

                return null;
            }

            public object GetIndexedItem(object collection, int oneBasedIndex)
            {
                var obj = collection as FakeComObj;
                return new FakeComObj { Kind = "Slide", ProgId = obj != null ? obj.ProgId : string.Empty, SlideIndex = oneBasedIndex };
            }

            public void ReleaseComObject(object comObject)
            {
                var obj = comObject as FakeComObj;
                if (obj != null)
                {
                    ReleasedOrder.Add(obj.Kind);
                }
            }

            public IList<int> SnapshotProcessIds(string processName)
            {
                var pids = new List<int>(ExistingPidsBeforeLaunch);
                if (_instanceCreated)
                {
                    if (SpawnedPidsOnCreate != null && SpawnedPidsOnCreate.Length > 0)
                    {
                        pids.AddRange(SpawnedPidsOnCreate);
                    }
                    else if (SpawnedPidOnCreate.HasValue)
                    {
                        pids.Add(SpawnedPidOnCreate.Value);
                    }
                }

                return pids;
            }

            public bool VerifyReverseReleaseOrder()
            {
                // Expect PageSetup -> Slides -> Presentation -> Presentations -> Application in the closed session
                int idxPageSetup = ReleasedOrder.LastIndexOf("PageSetup");
                if (idxPageSetup < 0)
                {
                    return false;
                }

                int idxSlides = ReleasedOrder.IndexOf("Slides", idxPageSetup + 1);
                int idxPresentation = idxSlides >= 0 ? ReleasedOrder.IndexOf("Presentation", idxSlides + 1) : -1;
                int idxPresentations = idxPresentation >= 0 ? ReleasedOrder.IndexOf("Presentations", idxPresentation + 1) : -1;
                int idxApp = idxPresentations >= 0 ? ReleasedOrder.IndexOf("Application", idxPresentations + 1) : -1;
                return idxSlides > idxPageSetup
                    && idxPresentation > idxSlides
                    && idxPresentations > idxPresentation
                    && idxApp > idxPresentations;
            }
        }

        private static void TestStage3GridLayoutAndBitmapLru()
        {
            // 1. 纯函数：3 列列宽、16:9 图区高、格高、行数与网格坐标
            TestAssert.Equal(3, AiThumbnailGridLayoutHelper.ColumnCount, "缩略图墙固定 3 列");
            TestAssert.Equal(24, AiThumbnailGridLayoutHelper.DefaultBitmapCacheCapacity, "内存位图 LRU 默认上限 24 张");
            TestAssert.Equal(50, AiThumbnailGridLayoutHelper.CoalesceRepaintIntervalMs, "合并重绘间隔 50ms");

            TestAssert.Equal(0, AiThumbnailGridLayoutHelper.ComputeRowCount(0), "0 页行数为 0");
            TestAssert.Equal(1, AiThumbnailGridLayoutHelper.ComputeRowCount(1), "1 页行数为 1");
            TestAssert.Equal(1, AiThumbnailGridLayoutHelper.ComputeRowCount(3), "3 页行数为 1");
            TestAssert.Equal(2, AiThumbnailGridLayoutHelper.ComputeRowCount(4), "4 页行数为 2");
            TestAssert.Equal(8, AiThumbnailGridLayoutHelper.ComputeRowCount(24), "24 页行数为 8");
            TestAssert.Equal(9, AiThumbnailGridLayoutHelper.ComputeRowCount(25), "25 页行数为 9");

            int colW = AiThumbnailGridLayoutHelper.ComputeColumnWidth(1440, 26, 18);
            TestAssert.Equal(450, colW, "1440 宽视口 3 列单列宽为 450px");
            Size imgSize = AiThumbnailGridLayoutHelper.ComputeImageSize(colW, 10);
            TestAssert.Equal(430, imgSize.Width, "减去 10px 内边距后图区宽 430px");
            TestAssert.True(Math.Abs(imgSize.Width * 9.0 / 16.0 - imgSize.Height) <= 1.0, "图区高度严格符合 16:9 比例");
            int cellH = AiThumbnailGridLayoutHelper.ComputeCellHeight(imgSize.Height, 10, 9, 34);
            TestAssert.Equal(10 + imgSize.Height + 9 + 34 + 10, cellH, "格高精确等于内边距 + 16:9图区 + 间距 + 信息行 + 内边距");

            // 2. 长课件（24 页 / 8 行）：超过一屏时底部对齐偏移为 0，可视行与缓冲行范围随滚动推进
            AiThumbnailGridLayoutMetrics tallTop = AiThumbnailGridLayoutHelper.ComputeLayout(
                itemCount: 24,
                viewportWidth: 1440,
                viewportHeight: 800,
                scrollOffsetY: 0,
                scale: 1.0f,
                uiScaleFactor: 1.0f,
                measuredInfoRowHeight: 34,
                bufferRows: 1);
            TestAssert.Equal(8, tallTop.RowCount, "24 页共 8 行");
            TestAssert.True(tallTop.ShowScrollBar && tallTop.MaxScrollY > 0, "超过一屏时显示滚动条且 MaxScrollY > 0");
            TestAssert.Equal(0, tallTop.BottomAlignOffsetY, "超过一屏时底部对齐偏移为 0");
            TestAssert.Equal(0, tallTop.VisibleStartRow, "scroll=0 时首可见行为 0");
            TestAssert.Equal(0, tallTop.BufferedStartRow, "scroll=0 时缓冲起始行钳制为 0");
            TestAssert.True(tallTop.VisibleEndRow >= 1 && tallTop.VisibleEndRow < 7, "800px 视口仅绘制前数行而非全部 8 行");
            TestAssert.Equal(Math.Min(7, tallTop.VisibleEndRow + 1), tallTop.BufferedEndRow, "底部缓冲向下多取 1 行");

            Rectangle c0 = AiThumbnailGridLayoutHelper.ComputeCellContentBounds(tallTop, 0);
            Rectangle c1 = AiThumbnailGridLayoutHelper.ComputeCellContentBounds(tallTop, 1);
            Rectangle c2 = AiThumbnailGridLayoutHelper.ComputeCellContentBounds(tallTop, 2);
            Rectangle c3 = AiThumbnailGridLayoutHelper.ComputeCellContentBounds(tallTop, 3);
            TestAssert.True(c0.Right < c1.Left && c1.Right < c2.Left && c2.Right <= tallTop.ViewportWidth, "3 列格子水平依次排列不重叠不越界");
            TestAssert.Equal(c0.Y, c1.Y, "第 0 行第 0、1 列 Y 对齐");
            TestAssert.Equal(c0.Y, c2.Y, "第 0 行第 0、2 列 Y 对齐");
            TestAssert.Equal(c0.X, c3.X, "第 1 行第 0 列与第 0 行第 0 列左对齐");
            TestAssert.Equal(c0.Bottom + tallTop.RowGap, c3.Y, "行间距精确等于 RowGap");

            int midScroll = tallTop.MaxScrollY / 2;
            AiThumbnailGridLayoutMetrics tallMid = AiThumbnailGridLayoutHelper.ComputeLayout(
                itemCount: 24,
                viewportWidth: 1440,
                viewportHeight: 800,
                scrollOffsetY: midScroll,
                scale: 1.0f,
                uiScaleFactor: 1.0f,
                measuredInfoRowHeight: 34,
                bufferRows: 1);
            TestAssert.True(tallMid.VisibleStartRow > 0, "滚动到中部后首可见行 > 0");
            TestAssert.Equal(tallMid.VisibleStartRow - 1, tallMid.BufferedStartRow, "中部滚动时上缓冲为 VisibleStartRow - 1");
            TestAssert.Equal(Math.Min(7, tallMid.VisibleEndRow + 1), tallMid.BufferedEndRow, "中部滚动时下缓冲为 VisibleEndRow + 1");

            AiThumbnailGridLayoutMetrics tallBottom = AiThumbnailGridLayoutHelper.ComputeLayout(
                itemCount: 24,
                viewportWidth: 1440,
                viewportHeight: 800,
                scrollOffsetY: tallTop.MaxScrollY + 999,
                scale: 1.0f,
                uiScaleFactor: 1.0f,
                measuredInfoRowHeight: 34,
                bufferRows: 1);
            TestAssert.Equal(tallTop.MaxScrollY, tallBottom.ClampedScrollY, "超出 MaxScrollY 时自动钳制");
            TestAssert.Equal(7, tallBottom.VisibleEndRow, "滚到底部时末可见行为第 7 行");
            TestAssert.Equal(7, tallBottom.BufferedEndRow, "滚到底部时末缓冲行钳制为第 7 行");

            int scrollFor14 = AiThumbnailGridLayoutHelper.ComputeScrollOffsetToEnsureIndexVisible(tallTop, 13, centerInViewport: true);
            TestAssert.True(scrollFor14 >= 0 && scrollFor14 <= tallTop.MaxScrollY, "第 14 页居中滚动偏移落在合法滚动范围内");
            AiThumbnailGridLayoutMetrics centered14 = AiThumbnailGridLayoutHelper.ComputeLayout(
                24, 1440, 800, scrollFor14, 1.0f, 1.0f, 34, 1);
            TestAssert.True(centered14.VisibleStartRow <= 4 && centered14.VisibleEndRow >= 4, "滚动后第 14 页所在第 4 行处于可视区内");

            // 3. 短课件（不足一屏）：网格从底部向上贴近底部栏排布（可达性）
            AiThumbnailGridLayoutMetrics shortDeck = AiThumbnailGridLayoutHelper.ComputeLayout(
                itemCount: 3,
                viewportWidth: 1440,
                viewportHeight: 900,
                scrollOffsetY: 0,
                scale: 1.0f,
                uiScaleFactor: 1.0f,
                measuredInfoRowHeight: 34,
                bufferRows: 1);
            TestAssert.False(shortDeck.ShowScrollBar, "短课件 1 行不显示滚动条");
            TestAssert.True(shortDeck.TotalGridHeight < 900, "短课件网格总高小于视口高");
            TestAssert.Equal(900 - shortDeck.TotalGridHeight, shortDeck.BottomAlignOffsetY, "短课件底部对齐偏移等于 ViewportHeight - TotalGridHeight");
            TestAssert.True(shortDeck.BottomAlignOffsetY > 0, "短课件底部对齐偏移 > 0");
            Rectangle shortCell = AiThumbnailGridLayoutHelper.ComputeCellClientBounds(shortDeck, 0);
            TestAssert.Equal(900, shortCell.Bottom + shortDeck.OuterPadY, "短课件单行贴近视口底边（紧邻底部栏）");

            // 4. 24 张内存位图 LRU 缓存：满 24 张后按 LRU 顺序淘汰且淘汰即 Dispose
            var evictedPages = new List<int>();
            var bitmapsByPage = new Dictionary<int, Bitmap>();
            using (var cache = new AiThumbnailBitmapLruCache(24))
            {
                cache.EntryEvictedForTest += p => evictedPages.Add(p);

                for (int p = 1; p <= 24; p++)
                {
                    var bmp = new Bitmap(32, 18);
                    bitmapsByPage[p] = bmp;
                    cache.Put(p, bmp);
                }

                TestAssert.Equal(24, cache.Count, "写入 24 张位图后缓存计数为 24");
                TestAssert.Equal(0, evictedPages.Count, "未超过 24 张上限时不触发淘汰");

                // 访问第 1 页使其升至 MRU，最久未用变为第 2 页
                Bitmap hit1;
                TestAssert.True(cache.TryGet(1, out hit1) && ReferenceEquals(hit1, bitmapsByPage[1]), "命中第 1 页位图");
                List<int> orderBeforeEvict = cache.GetPageOrderMruToLru();
                TestAssert.Equal(1, orderBeforeEvict[0], "刚访问的第 1 页位于 MRU 队头");
                TestAssert.Equal(2, orderBeforeEvict[orderBeforeEvict.Count - 1], "第 2 页位于 LRU 队尾");

                // 插入第 25 页 -> 淘汰第 2 页并立即 Dispose
                var bmp25 = new Bitmap(32, 18);
                bitmapsByPage[25] = bmp25;
                cache.Put(25, bmp25);

                TestAssert.Equal(24, cache.Count, "插入第 25 张后仍维持上限 24 张");
                TestAssert.Equal(1, evictedPages.Count, "超限后淘汰 1 张");
                TestAssert.Equal(2, evictedPages[0], "精确淘汰最久未用的第 2 页");
                TestAssert.False(cache.Contains(2), "第 2 页已从 LRU 缓存移除");
                TestAssert.True(cache.Contains(1), "被访问过的第 1 页保留在缓存中");
                TestAssert.True(IsBitmapDisposed(bitmapsByPage[2]), "被淘汰的第 2 页 Bitmap 立即被 Dispose");
                TestAssert.Equal(32, bitmapsByPage[1].Width, "未淘汰的第 1 页 Bitmap 仍有效可读");

                // 触摸第 3 页后插入第 26 页 -> 应淘汰第 4 页
                Bitmap hit3;
                TestAssert.True(cache.TryGet(3, out hit3), "访问第 3 页提升 MRU");
                var bmp26 = new Bitmap(32, 18);
                bitmapsByPage[26] = bmp26;
                cache.Put(26, bmp26);

                TestAssert.Equal(2, evictedPages.Count, "再插第 26 张累计淘汰 2 张");
                TestAssert.Equal(4, evictedPages[1], "精确淘汰最久未用的第 4 页");
                TestAssert.True(IsBitmapDisposed(bitmapsByPage[4]), "被淘汰的第 4 页 Bitmap 立即被 Dispose");
                TestAssert.True(cache.Contains(3), "刚访问过的第 3 页保留");
            }

            // cache.Dispose() 后其余保留位图也全部释放
            TestAssert.True(IsBitmapDisposed(bitmapsByPage[1]), "缓存 Dispose 时释放全部剩余 Bitmap");
            TestAssert.True(IsBitmapDisposed(bitmapsByPage[25]), "缓存 Dispose 时释放第 25 页 Bitmap");
        }

        private static void TestStage3PreviewLayoutThresholdAndTextRows()
        {
            // 1. 预览分栏阈值与 58%/42% 宽屏分栏、窄窗口上下分栏
            TestAssert.Equal(760, AiThumbnailPreviewLayoutHelper.NarrowWidthThresholdLogical, "预览上下分栏逻辑宽度阈值为 760px");
            TestAssert.True(AiThumbnailPreviewLayoutHelper.ShouldUseStackedLayout(759, 1.0f), "1.0x 下 759px 低于阈值触发上下分栏");
            TestAssert.False(AiThumbnailPreviewLayoutHelper.ShouldUseStackedLayout(760, 1.0f), "1.0x 下 760px 保持左右分栏");
            TestAssert.True(AiThumbnailPreviewLayoutHelper.ShouldUseStackedLayout(1139, 1.5f), "1.5x DPI 下 1139px 低于缩放阈值触发上下分栏");
            TestAssert.False(AiThumbnailPreviewLayoutHelper.ShouldUseStackedLayout(1140, 1.5f), "1.5x DPI 下 1140px 保持左右分栏");

            AiThumbnailPreviewLayoutMetrics wide = AiThumbnailPreviewLayoutHelper.ComputeLayout(1440, 800, 1.0f, 1.0f);
            TestAssert.False(wide.IsStacked, "1440px 宽屏使用左图右文分栏");
            TestAssert.True(Math.Abs(wide.ImagePaneRect.Width - (int)Math.Round(1440 * 0.58)) <= 2, "宽屏左图区占约 58% 宽度");
            TestAssert.True(wide.TextPaneRect.Left >= wide.ImagePaneRect.Right && wide.TextPaneRect.Right == 1440, "宽屏右文区占剩余 42% 且不重叠");
            TestAssert.Equal(800, wide.ImagePaneRect.Height, "左右分栏左区全高");
            TestAssert.Equal(800, wide.TextPaneRect.Height, "左右分栏右区全高");
            TestAssert.True(wide.ImagePaneRect.Contains(wide.ImageFrameRect), "16:9 大图框完全落在左图区内");
            TestAssert.True(Math.Abs(wide.ImageFrameRect.Width * 9.0 / 16.0 - wide.ImageFrameRect.Height) <= 1.0, "宽屏预览图框保持 16:9 比例");

            AiThumbnailPreviewLayoutMetrics narrow = AiThumbnailPreviewLayoutHelper.ComputeLayout(640, 720, 1.0f, 1.0f);
            TestAssert.True(narrow.IsStacked, "640px 窄屏切换上下分栏");
            TestAssert.Equal(640, narrow.ImagePaneRect.Width, "上下分栏上方图区全宽");
            TestAssert.Equal(640, narrow.TextPaneRect.Width, "上下分栏下方文字区全宽");
            TestAssert.True(narrow.ImagePaneRect.Bottom <= narrow.TextPaneRect.Top && narrow.TextPaneRect.Bottom == 720, "上下分栏图区在上方、文字区在下方不重叠");
            TestAssert.True(narrow.ImagePaneRect.Contains(narrow.ImageFrameRect), "窄屏 16:9 大图框完全落在上方图区内");

            // 2. 文字列表行模型复用：页码 + 首行 + 次行 + 当前页高亮 + 空白页兜底
            var multiLinePage = new CoursePage
            {
                PageNumber = 14,
                FirstLine = "图像变换",
                Text = "图像变换\r\n先相位后周期，或先周期后相位\r\n两种顺序平移量不同"
            };
            AiThumbnailTextListRowItem row14 = AiThumbnailPickerLayoutHelper.BuildTextListRow(multiLinePage, 14);
            TestAssert.Equal(14, row14.PageNumber, "文字列表行保留页码 14");
            TestAssert.Equal("图像变换", row14.FirstLine, "文字列表行首行正确");
            TestAssert.Equal("先相位后周期，或先周期后相位", row14.SecondLine, "文字列表行提取次行摘要");
            TestAssert.False(row14.IsEmptyText, "有文字页 IsEmptyText=false");
            TestAssert.True(row14.IsCurrent, "命中当前页时标记 IsCurrent=true");

            var emptyPage = new CoursePage { PageNumber = 16, FirstLine = "", Text = "   " };
            AiThumbnailTextListRowItem row16 = AiThumbnailPickerLayoutHelper.BuildTextListRow(emptyPage, 14);
            TestAssert.True(row16.IsEmptyText, "空白页 IsEmptyText=true");
            TestAssert.Equal(AiPanelLogic.EmptyPageHintText, row16.FirstLine, "空白页复用 AiPanelLogic 诚实提示文案");
            TestAssert.Equal(string.Empty, row16.SecondLine, "空白页无次行");
            TestAssert.False(row16.IsCurrent, "非当前页 IsCurrent=false");
        }

        private static void TestStage3PickerFormDualThemeReachabilityAndContracts()
        {
            // 1. 最大化 owner 的 ClientSize / PointToScreen 边界计算（避免 -8px 边框裁切底部栏）
            Rectangle maximizedClientBounds = AiThumbnailPickerLayoutHelper.ComputeFullscreenModalBounds(
                new Point(0, 0),
                new Size(1920, 1040),
                new Rectangle(0, 0, 1280, 800));
            TestAssert.Equal(0, maximizedClientBounds.X, "最大化窗体全屏模态起点 X=0（避开 -8px 边框偏移）");
            TestAssert.Equal(0, maximizedClientBounds.Y, "最大化窗体全屏模态起点 Y=0（避开 -8px 边框偏移）");
            TestAssert.Equal(1920, maximizedClientBounds.Width, "全屏模态宽度精确取 owner.ClientSize.Width");
            TestAssert.Equal(1040, maximizedClientBounds.Height, "全屏模态高度精确取 owner.ClientSize.Height");

            Rectangle fallbackBounds = AiThumbnailPickerLayoutHelper.ComputeFullscreenModalBounds(
                Point.Empty,
                Size.Empty,
                new Rectangle(100, 50, 1360, 880));
            TestAssert.Equal(new Rectangle(100, 50, 1360, 880), fallbackBounds, "无有效 owner 时回落安全工作区矩形");

            // 2. 平实书面文案与非 pptx 降级纯函数
            TestAssert.Equal("选这一页", AiThumbnailPickerLayoutHelper.ConfirmPageButtonText, "确认按钮文案使用平实书面「选这一页」");
            TestAssert.Equal("返回", AiThumbnailPickerLayoutHelper.BackButtonText, "返回按钮文案为「返回」");
            TestAssert.Equal("文字列表", AiThumbnailPickerLayoutHelper.SwitchToListButtonText, "切文字列表文案为「文字列表」");
            TestAssert.Equal("缩略图", AiThumbnailPickerLayoutHelper.SwitchToWallButtonText, "切缩略图文案为「缩略图」");

            TestAssert.False(AiThumbnailPickerLayoutHelper.ShouldUseTextListOnly(@"D:\课件\三角函数.pptx"), ".pptx 默认走缩略图墙");
            TestAssert.False(AiThumbnailPickerLayoutHelper.ShouldUseTextListOnly(@"D:\课件\三角函数.ppt"), ".ppt 支持缩略图导出");
            TestAssert.True(AiThumbnailPickerLayoutHelper.ShouldUseTextListOnly(@"D:\课件\数列.docx"), ".docx 直接走文字列表");
            TestAssert.True(AiThumbnailPickerLayoutHelper.ShouldUseTextListOnly(@"D:\课件\讲义.pdf"), ".pdf 直接走文字列表");
            TestAssert.True(
                AiThumbnailPickerLayoutHelper.ShouldUseTextListOnly(
                    @"D:\课件\三角函数.pptx",
                    new AiThumbnailExportStatus { ShouldFallbackToTextList = true }),
                "COM 不可用或导出失败时自动降级文字列表");

            // 3. 双皮肤（Teal & WarmPaper）语义色检查 + 双皮肤下各跑一遍布局与底部栏几何可达性断言
            AppTheme[] themes = new[] { AppTheme.Teal, AppTheme.WarmPaper };
            string prevSkin = ThemeManager.Current.Name;
            string prevScale = FontManager.CurrentUiScaleName;
            try
            {
                for (int tIdx = 0; tIdx < themes.Length; tIdx++)
                {
                    AppTheme theme = themes[tIdx];
                    ThemeManager.ApplyTheme(theme.Name);

                    TestAssert.True(
                        theme.AiThumbPickerBackground != Color.Empty
                        && theme.AiThumbPickerTopBarBackground != Color.Empty
                        && theme.AiThumbPickerBottomBarBackground != Color.Empty
                        && theme.AiThumbPickerDivider != Color.Empty,
                        theme.Name + " 选页窗体底色与分割线语义色齐全");
                    TestAssert.True(
                        theme.AiThumbPageBadgeBackground != Color.Empty
                        && theme.AiThumbPageBadgeText != Color.Empty
                        && theme.AiThumbPageBadgeBackground != theme.AiThumbPageBadgeText,
                        theme.Name + " 页码徽标底/字色齐全且对比明确");
                    TestAssert.True(
                        theme.AiThumbCurrentBorder != Color.Empty
                        && theme.AiThumbCurrentBorder != theme.AiThumbCellBorder
                        && theme.AiThumbCurrentBadgeBackground != Color.Empty,
                        theme.Name + " 当前页高亮描边与徽标色区分明确");
                    TestAssert.True(
                        theme.AiThumbPlaceholderBackground != Color.Empty
                        && theme.AiThumbPlaceholderBorder != Color.Empty
                        && theme.AiThumbPlaceholderBackground != theme.AiThumbImageBackground
                        && theme.AiThumbPreviewBorder != Color.Empty,
                        theme.Name + " 占位格底色与预览边框语义色齐全");

                    float[] uiScales = new[] { 1.0f, 1.25f };
                    Size[] formSizes = new[] { new Size(1920, 1080), new Size(1440, 820), new Size(840, 600) };
                    AiThumbnailPickerViewMode[] modes = new[]
                    {
                        AiThumbnailPickerViewMode.Wall,
                        AiThumbnailPickerViewMode.List,
                        AiThumbnailPickerViewMode.Preview
                    };

                    for (int sIdx = 0; sIdx < uiScales.Length; sIdx++)
                    {
                        float uiScale = uiScales[sIdx];
                        for (int szIdx = 0; szIdx < formSizes.Length; szIdx++)
                        {
                            Size sz = formSizes[szIdx];
                            for (int mIdx = 0; mIdx < modes.Length; mIdx++)
                            {
                                AiThumbnailPickerViewMode mode = modes[mIdx];
                                AiThumbnailPickerChromeMetrics chrome = AiThumbnailPickerLayoutHelper.ComputeChromeLayout(
                                    sz.Width,
                                    sz.Height,
                                    1.0f,
                                    uiScale,
                                    mode,
                                    isTextListOnly: false,
                                    backButtonWidth: 120,
                                    backButtonHeight: 56,
                                    rightButtonWidth: mode == AiThumbnailPickerViewMode.Preview ? 220 : 140,
                                    rightButtonHeight: mode == AiThumbnailPickerViewMode.Preview ? 60 : 56);

                                string tag = string.Format(
                                    CultureInfo.InvariantCulture,
                                    "[{0} {1}x {2}x{3} {4}]",
                                    theme.Name,
                                    uiScale,
                                    sz.Width,
                                    sz.Height,
                                    mode);

                                TestAssert.Equal(0, chrome.TopBarRect.Top, tag + " 顶部信息条贴顶 Y=0");
                                TestAssert.Equal(sz.Height, chrome.BottomBarRect.Bottom, tag + " 底部操作栏贴底不超界");
                                TestAssert.True(chrome.BottomBarRect.Top >= sz.Height / 2, tag + " 底部操作栏位于窗体下部区域");
                                TestAssert.Equal(chrome.TopBarRect.Bottom, chrome.ContentRect.Top, tag + " 中部内容区紧接顶部信息条");
                                TestAssert.Equal(chrome.BottomBarRect.Top, chrome.ContentRect.Bottom, tag + " 中部内容区底接底部操作栏");

                                // 底部栏内所有按钮矩形均位于窗体下部区域且不越界不重叠
                                TestAssert.True(
                                    chrome.BottomBarRect.Contains(chrome.BackButtonRect)
                                    && chrome.BackButtonRect.Top >= sz.Height / 2
                                    && chrome.BackButtonRect.Left >= 0,
                                    tag + " 左「返回」按钮矩形严格位于底部栏及窗体下部区域");

                                TestAssert.True(
                                    !chrome.RightButtonRect.IsEmpty
                                    && chrome.BottomBarRect.Contains(chrome.RightButtonRect)
                                    && chrome.RightButtonRect.Top >= sz.Height / 2
                                    && chrome.RightButtonRect.Right <= sz.Width
                                    && chrome.RightButtonRect.Left > chrome.BackButtonRect.Right,
                                    tag + " 右按钮矩形严格位于底部栏及窗体下部区域且与左按钮不重叠");
                            }

                            // 同步验证双皮肤 × 尺寸 × 字号档下的网格布局与预览布局纯函数不变量
                            AiThumbnailGridLayoutMetrics gridMetrics = AiThumbnailGridLayoutHelper.ComputeLayout(
                                18, sz.Width, Math.Max(200, sz.Height - 150), 0, 1.0f, uiScale, 34, 1);
                            TestAssert.Equal(3, gridMetrics.ColumnCount, theme.Name + " 网格保持 3 列");
                            TestAssert.True(gridMetrics.ColumnWidth >= 48 && gridMetrics.ImageHeight > 0, theme.Name + " 网格列宽与图区有效");

                            AiThumbnailPreviewLayoutMetrics previewMetrics = AiThumbnailPreviewLayoutHelper.ComputeLayout(
                                sz.Width, Math.Max(200, sz.Height - 150), 1.0f, uiScale);
                            TestAssert.False(previewMetrics.IsStacked, theme.Name + " 宽度 >= 760px 时预览保持左右分栏");
                            TestAssert.True(previewMetrics.ImagePaneRect.Right <= previewMetrics.TextPaneRect.Left, theme.Name + " 预览左右分栏无重叠");
                        }
                    }
                }

                TestAssert.True(
                    AppTheme.Teal.AiThumbPickerBackground != AppTheme.WarmPaper.AiThumbPickerBackground
                    && AppTheme.Teal.AiThumbCurrentBorder != AppTheme.WarmPaper.AiThumbCurrentBorder
                    && AppTheme.Teal.AiThumbPlaceholderBackground != AppTheme.WarmPaper.AiThumbPlaceholderBackground,
                    "Teal 与 WarmPaper 双皮肤选页器核心语义色各自独立");
            }
            finally
            {
                ThemeManager.ApplyTheme(prevSkin);
                FontManager.SetUiScale(prevScale);
            }

            // 4. 反射与契约校验（无头安全）：顶部条零按钮类型约束、公开接口签名、禁止 Image.FromFile 检查
            Type gridType = typeof(AiThumbnailGridControl);
            TestAssert.True(gridType.GetEvent("PageClicked", BindingFlags.Instance | BindingFlags.Public) != null, "AiThumbnailGridControl 暴露 PageClicked 事件");
            TestAssert.True(gridType.GetMethod("SetPages", BindingFlags.Instance | BindingFlags.Public) != null, "AiThumbnailGridControl 暴露 SetPages");
            TestAssert.True(gridType.GetMethod("NotifyPageReady", BindingFlags.Instance | BindingFlags.Public) != null, "AiThumbnailGridControl 暴露 NotifyPageReady");
            TestAssert.True(gridType.GetMethod("ScrollToPage", BindingFlags.Instance | BindingFlags.Public) != null, "AiThumbnailGridControl 暴露 ScrollToPage");

            Type previewType = typeof(AiThumbnailPreviewControl);
            TestAssert.True(previewType.GetMethod("RefreshPage", BindingFlags.Instance | BindingFlags.Public) != null, "AiThumbnailPreviewControl 暴露 RefreshPage(page)");
            TestAssert.True(previewType.GetMethod("SetPage", BindingFlags.Instance | BindingFlags.Public) != null, "AiThumbnailPreviewControl 暴露 SetPage");

            Type formType = typeof(AiPageThumbnailPickerForm);
            PropertyInfo selectedPageProp = formType.GetProperty("SelectedPage", BindingFlags.Instance | BindingFlags.Public);
            TestAssert.True(selectedPageProp != null && selectedPageProp.PropertyType == typeof(CoursePage), "AiPageThumbnailPickerForm 暴露 CoursePage 类型的 SelectedPage 属性");
            TestAssert.True(formType.GetMethod("CancelExport", BindingFlags.Instance | BindingFlags.Public) != null, "AiPageThumbnailPickerForm 暴露 CancelExport 入口");
            TestAssert.True(
                formType.GetConstructor(new[] { typeof(List<CoursePage>), typeof(int), typeof(AiThumbnailCacheManager), typeof(AiThumbnailExportCoordinator) }) != null,
                "AiPageThumbnailPickerForm 提供四参构造注入 pages/currentPage/cacheManager/coordinator");

            // 验证顶部条嵌套类不声明任何按钮/可点子控件字段（顶部条内无按钮）
            Type topBarType = formType.GetNestedType("ReadOnlyPickerTopBar", BindingFlags.NonPublic);
            TestAssert.True(topBarType != null, "AiPageThumbnailPickerForm 包含 ReadOnlyPickerTopBar");
            if (topBarType != null)
            {
                FieldInfo[] topBarFields = topBarType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                bool hasAnyButtonField = false;
                for (int i = 0; i < topBarFields.Length; i++)
                {
                    if (typeof(ButtonBase).IsAssignableFrom(topBarFields[i].FieldType)
                        || typeof(Control).IsAssignableFrom(topBarFields[i].FieldType))
                    {
                        hasAnyButtonField = true;
                        break;
                    }
                }

                TestAssert.False(hasAnyButtonField, "ReadOnlyPickerTopBar 零按钮/零子控件（顶部条内无按钮）");
            }

            // 源码检查：3 个新控件文件严禁调用 Image.FromFile
            string viewerSrcDir = ResolveViewerSourceDirectoryForTest();
            TestAssert.True(!string.IsNullOrEmpty(viewerSrcDir), "定位 SlideKeeper.Viewer 源码目录成功");
            if (!string.IsNullOrEmpty(viewerSrcDir))
            {
                string[] newFiles = new[]
                {
                    "AiThumbnailGridControl.cs",
                    "AiThumbnailPreviewControl.cs",
                    "AiPageThumbnailPickerForm.cs"
                };
                for (int i = 0; i < newFiles.Length; i++)
                {
                    string filePath = Path.Combine(viewerSrcDir, newFiles[i]);
                    TestAssert.True(File.Exists(filePath), "源码文件存在: " + newFiles[i]);
                    if (File.Exists(filePath))
                    {
                        string content = File.ReadAllText(filePath, Encoding.UTF8);
                        TestAssert.False(content.Contains("Image.FromFile"), newFiles[i] + " 严禁使用 Image.FromFile");
                    }
                }
            }
        }

        private static void TestStage4AiAnswerPanelIntegration()
        {
            // 1. 纯逻辑判定：.pptx 预热 / .docx 不预热 / NoCom 与 0 页全失败降级文字列表
            TestAssert.True(AiAnswerPanel.ShouldPrewarmThumbnailsForFile(@"D:\课件\函数.pptx", true), ".pptx 可分页时允许预热");
            TestAssert.True(AiAnswerPanel.ShouldPrewarmThumbnailsForFile(@"D:\课件\函数.PPTX", true), ".PPTX 大写扩展名允许预热");
            TestAssert.False(AiAnswerPanel.ShouldPrewarmThumbnailsForFile(@"D:\课件\函数.pptx", false), "无分页时不预热");
            TestAssert.False(AiAnswerPanel.ShouldPrewarmThumbnailsForFile(@"D:\课件\讲义.docx", true), ".docx 不导缩略图预热");
            TestAssert.False(AiAnswerPanel.ShouldPrewarmThumbnailsForFile(@"D:\课件\讲义.pdf", true), ".pdf 不导缩略图预热");
            TestAssert.False(AiAnswerPanel.ShouldPrewarmThumbnailsForFile(string.Empty, true), "空路径不预热");

            TestAssert.False(
                AiAnswerPanel.ShouldOpenPickerInTextListOnly(@"D:\课件\函数.pptx", "fp_a", null, false, string.Empty),
                ".pptx 正常状态默认走缩略图墙");
            TestAssert.True(
                AiAnswerPanel.ShouldOpenPickerInTextListOnly(@"D:\课件\讲义.docx", string.Empty, null, false, string.Empty),
                ".docx 直接进入文字列表态");
            TestAssert.True(
                AiAnswerPanel.ShouldOpenPickerInTextListOnly(@"D:\课件\函数.pptx", "fp_a", new AiThumbnailExportStatus { IsComUnavailable = true }, false, string.Empty),
                "协调器状态报 IsComUnavailable 时降级文字列表");
            TestAssert.True(
                AiAnswerPanel.ShouldOpenPickerInTextListOnly(@"D:\课件\函数.pptx", "fp_a", null, true, string.Empty),
                "会话已标记 COM 不可用时降级文字列表");
            TestAssert.True(
                AiAnswerPanel.ShouldOpenPickerInTextListOnly(
                    @"D:\课件\函数.pptx",
                    "fp_a",
                    new AiThumbnailExportStatus { Fingerprint = "fp_a", ShouldFallbackToTextList = true, ReadyCount = 0 },
                    false,
                    string.Empty),
                "当前课件导出 0 页全失败时降级文字列表");
            TestAssert.True(
                AiAnswerPanel.ShouldOpenPickerInTextListOnly(
                    @"D:\课件\函数.pptx",
                    "fp_a",
                    null,
                    false,
                    "fp_a"),
                "同课件已记录 0 页全失败指纹时仍降级文字列表");
            TestAssert.False(
                AiAnswerPanel.ShouldOpenPickerInTextListOnly(
                    @"D:\课件\函数.pptx",
                    "fp_b",
                    new AiThumbnailExportStatus { Fingerprint = "fp_a", ShouldFallbackToTextList = true, ReadyCount = 0 },
                    false,
                    "fp_a"),
                "另一份课件的 0 页失败不误降级当前有效 .pptx 课件");
            TestAssert.False(
                AiAnswerPanel.ShouldOpenPickerInTextListOnly(
                    @"D:\课件\函数.pptx",
                    "fp_a",
                    new AiThumbnailExportStatus { Fingerprint = "fp_a", IsCompleted = true, ReadyCount = 3, FailedCount = 1, ShouldFallbackToTextList = false },
                    false,
                    string.Empty),
                "局部页成功（ReadyCount>0）仍走缩略图墙");

            // 2. 反射契约校验：AiAnswerPanel 新增字段与保留路径
            Type panelType = typeof(AiAnswerPanel);
            FieldInfo coordField = panelType.GetField("_thumbnailCoordinator", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo cacheField = panelType.GetField("_thumbnailCacheManager", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo openerField = panelType.GetField("_openPickerFunc", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo switchField = panelType.GetField("_useThumbnailPicker", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo sessionField = panelType.GetField("_thumbnailSession", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo legacyChangeMethod = panelType.GetMethod("ChangePageFromUi", BindingFlags.Instance | BindingFlags.NonPublic);
            TestAssert.True(coordField != null && coordField.FieldType == typeof(AiThumbnailExportCoordinator), "AiAnswerPanel 声明 _thumbnailCoordinator 字段");
            TestAssert.True(cacheField != null && cacheField.FieldType == typeof(AiThumbnailCacheManager), "AiAnswerPanel 声明 _thumbnailCacheManager 字段");
            TestAssert.True(openerField != null, "AiAnswerPanel 声明可注入委托 _openPickerFunc 字段");
            TestAssert.True(switchField != null && switchField.FieldType == typeof(bool), "AiAnswerPanel 声明内部开关 _useThumbnailPicker");
            TestAssert.True(sessionField != null && sessionField.FieldType == typeof(AiAnswerPanelThumbnailSession), "AiAnswerPanel 接入 AiAnswerPanelThumbnailSession");
            TestAssert.True(legacyChangeMethod != null, "AiAnswerPanel 保留现有 ChangePageFromUi() 方法");

            // 3. 无头会话编排全量测试（不依赖 X11/WinForms 句柄，保证无头直跑与 Windows 均覆盖）
            TestStage4HeadlessSessionFlow();
            TestDirectPickAndSessionProtection();

            // 4. 实控件交互测试（Windows 或 Xvfb 存在 DISPLAY 时直跑真实 AiAnswerPanel + AiPageThumbnailPickerForm）
            if (CanInstantiateWinFormsControls())
            {
                TestStage4LivePanelControlFlow();
            }
        }

        internal static void TestDirectPickAndSessionProtection()
        {
            TestAssert.True(AiAnswerPanelThumbnailSession.ShouldOpenPickerInTextListOnly(
                "slides.pptx", "fp", null, true, ""), "无 PowerPoint COM 时回退到文字列表");
            TestAssert.True(AiAnswerPanelThumbnailSession.ShouldOpenPickerInTextListOnly(
                "slides.pptx", "fp", null, false, "", true), "缩略图超时回退到文字列表");
            TestAssert.False(AiAnswerPanelThumbnailSession.ShouldOpenPickerInTextListOnly(
                "slides.pptx", "fp", null, false, ""), "普通 PPTX 优先显示缩略图");
            const string file = "pages.docx";
            var logic = new AiPanelLogic();
            logic.BeginOpen(file);
            logic.CompletePageLoad(file, BuildSampleCoursePages(3, "选页"));
            int? chosen = 2;
            int prompts = 0, cancellations = 0;
            bool allow = false;
            AiAnswerPanelThumbnailSession session = null;
            using (session = new AiAnswerPanelThumbnailSession(logic, null, null,
                () => request =>
                {
                    TestAssert.False(session.OpenPickerFromActions(), "避免重复打开选页器");
                    return chosen;
                },
                () => cancellations++, page => logic.SelectPage(page), null,
                page => { prompts++; return allow; }))
            {
                TestAssert.True(session.OpenPickerFromActions(), "无需预选即可打开选页器");
                TestAssert.Equal(2, logic.SelectedPageNumber, "直接选第 2 页");
                logic.DraftText = "保留的问题";
                chosen = null;
                TestAssert.False(session.OpenPickerFromActions(), "取消选页");
                chosen = 2;
                TestAssert.False(session.OpenPickerFromActions(), "重复选中当前页");
                TestAssert.Equal(0, prompts, "同页及取消不提示");
                chosen = 3;
                TestAssert.False(session.OpenPickerFromActions(), "拒绝放弃草稿");
                TestAssert.Equal("保留的问题", logic.DraftText, "保留草稿");
                TestAssert.Equal(1, prompts, "有草稿时提示");
                logic.DraftText = "";
                logic.SelectAction(AiActionKind.Hint);
                TestAssert.False(session.OpenPickerFromActions(), "拒绝切换时保留生成中的回答");
                TestAssert.Equal(0, cancellations, "确认前不取消请求");
                logic.CompleteAnswerLoad(AiAnswerProviderResult.Ok(
                    FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Hint, "")), false);
                chosen = 2;
                TestAssert.False(session.OpenPickerFromActions(), "结果态选同页不重置");
                chosen = 3;
                TestAssert.False(session.OpenPickerFromActions(), "拒绝新对话");
                TestAssert.Equal(1, logic.CompletedTurns.Count, "原对话仍在");
                TestAssert.Equal(3, prompts, "生成中与已有对话均需确认");
                allow = true;
                TestAssert.True(session.OpenPickerFromActions(), "同意开启新对话");
                TestAssert.Equal(3, logic.SelectedPageNumber, "确认后选第 3 页");
                TestAssert.Equal(0, logic.CompletedTurns.Count, "新页清除旧对话");
                TestAssert.Equal(1, cancellations, "仅在提交切换时取消旧请求");
                logic.ChangePage();
                logic.SelectWhole();
                logic.DraftText = "整份提问";
                allow = false;
                TestAssert.False(session.OpenPickerFromActions(), "整份切到上次选中的页仍需确认");
                TestAssert.Equal(AiScopeEntryMode.Whole, logic.EntryMode, "取消后保留整份范围");
                TestAssert.Equal("整份提问", logic.DraftText, "整份问题不丢失");
                logic.Collapse();
                TestAssert.False(session.OpenPickerFromActions(), "关闭面板后不再触发选择");
            }
        }

        private static bool CanInstantiateWinFormsControls()
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                return true;
            }

            return !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY"));
        }

        private static void TestStage4HeadlessSessionFlow()
        {
            string tempDir = CreateTempDir("stage4_headless");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string slidesDir = Path.Combine(libRoot, "数学", "2026-12");
                Directory.CreateDirectory(slidesDir);

                string pptxA = Path.Combine(slidesDir, "1206_三角函数.pptx");
                string pptxB = Path.Combine(slidesDir, "1206_立体几何.pptx");
                string docxC = Path.Combine(slidesDir, "1206_文言文讲义.docx");
                File.WriteAllBytes(pptxA, Encoding.UTF8.GetBytes("FAKE_PPTX_A_CONTENT_12345"));
                File.WriteAllBytes(pptxB, Encoding.UTF8.GetBytes("FAKE_PPTX_B_CONTENT_67890"));
                File.WriteAllBytes(docxC, Encoding.UTF8.GetBytes("FAKE_DOCX_C_CONTENT_ABCDE"));

                string fpA;
                TestAssert.True(FileFingerprintHelper.TryComputeFingerprint(pptxA, out fpA), "无头用例：计算 pptxA 文件指纹成功");

                List<CoursePage> pptxPages = BuildSampleCoursePages(5, "三角函数");
                List<CoursePage> pptxBPages = BuildSampleCoursePages(3, "立体几何");
                List<CoursePage> docxPages = BuildSampleCoursePages(4, "文言文");

                // (a) .pptx 进入 PickPage 触发预热 + 懒创建同源 configDir 缓存 + 换一页打开选页器并回填页码
                string cfgMain = Path.Combine(tempDir, "cfg_main", "_Config");
                var exporterA = new FakeScriptedExporter();
                var openedRequests = new List<AiThumbnailPickerOpenRequest>();
                int? pickerReturnPage = 4;
                Func<AiThumbnailPickerOpenRequest, int?> opener = req =>
                {
                    openedRequests.Add(req);
                    return pickerReturnPage;
                };

                var logicMain = new AiPanelLogic();
                using (var sessionMain = CreateHeadlessThumbnailSession(logicMain, cfgMain, () => opener))
                {
                    TestAssert.True(sessionMain.CacheManager == null, "无头用例：未进缩略图前 CacheManager 懒创建为 null");
                    TestAssert.True(sessionMain.Coordinator == null, "无头用例：未进缩略图前 Coordinator 懒创建为 null");
                    sessionMain.SetExporterOverride(exporterA);

                    logicMain.BeginOpen(pptxA, "数学");
                    logicMain.CompletePageLoad(pptxA, pptxPages);
                    sessionMain.TryPrewarmIfInPickPage();

                    TestAssert.Equal(AiPanelState.PickPage, logicMain.State, "无头用例：.pptx 进入 PickPage");
                    TestAssert.True(sessionMain.CacheManager != null, "无头用例：进入 PickPage 后懒创建 CacheManager");
                    TestAssert.Equal(cfgMain, sessionMain.CacheManager.ConfigDir, "无头用例：configDir 与 ResolveAiConfigDir 同源");
                    TestAssert.True(sessionMain.Coordinator != null, "无头用例：进入 PickPage 后懒创建 Coordinator");
                    TestAssert.True(sessionMain.Coordinator.WaitForIdleForTest(5000), "无头用例：.pptx 预热导出完成");
                    TestAssert.Equal(1, exporterA.OpenCallCount, "无头用例：仅触发 1 次单文件 OpenPresentation");
                    TestAssert.Equal(5, exporterA.ExportedPages.Count, "无头用例：预热导出全部 5 页");
                    TestAssert.Equal(5, sessionMain.CacheManager.GetCachedPages(fpA).Count, "无头用例：5 页缩略图全部落盘");

                    logicMain.SelectPage(2);
                    pickerReturnPage = 4;
                    TestAssert.True(sessionMain.OpenPickerFromActions(), "无头用例：Actions 态打开选页器确认成功");
                    TestAssert.Equal(1, openedRequests.Count, "无头用例：调用 _openPickerFunc 打开选页器");
                    TestAssert.Equal(pptxA, openedRequests[0].FilePath, "无头用例：选页器收到课件路径");
                    TestAssert.Equal(fpA, openedRequests[0].Fingerprint, "无头用例：选页器收到文件指纹");
                    TestAssert.Equal(2, openedRequests[0].CurrentPageNumber, "无头用例：选页器定位当前第 2 页");
                    TestAssert.False(openedRequests[0].UseTextListOnly, "无头用例：.pptx 默认走缩略图墙");
                    TestAssert.Equal(AiPanelState.Actions, logicMain.State, "无头用例：确认后回到 Actions 态");
                    TestAssert.Equal(4, logicMain.SelectedPageNumber, "无头用例：回填 SelectedPageNumber=4");

                    pickerReturnPage = null;
                    TestAssert.False(sessionMain.OpenPickerFromActions(), "无头用例：取消选页器返回 false");
                    TestAssert.Equal(AiPanelState.Actions, logicMain.State, "无头用例：取消后仍停留在 Actions 态");
                    TestAssert.Equal(4, logicMain.SelectedPageNumber, "无头用例：取消后原页码 4 不变");
                }

                // (b) .docx 进入 PickPage 不触发导图 + 换一页直接走文字列表态
                string cfgDocx = Path.Combine(tempDir, "cfg_docx", "_Config");
                var docxExporter = new FakeScriptedExporter();
                var docxRequests = new List<AiThumbnailPickerOpenRequest>();
                Func<AiThumbnailPickerOpenRequest, int?> docxOpener = req =>
                {
                    docxRequests.Add(req);
                    return 3;
                };
                var logicDocx = new AiPanelLogic();
                using (var sessionDocx = CreateHeadlessThumbnailSession(logicDocx, cfgDocx, () => docxOpener))
                {
                    sessionDocx.SetExporterOverride(docxExporter);
                    logicDocx.BeginOpen(docxC, "语文");
                    logicDocx.CompletePageLoad(docxC, docxPages);
                    sessionDocx.TryPrewarmIfInPickPage();

                    TestAssert.Equal(AiPanelState.PickPage, logicDocx.State, "无头用例：.docx 进入 PickPage");
                    TestAssert.Equal(0, docxExporter.OpenCallCount, "无头用例：.docx 不触发 COM 导图");
                    TestAssert.True(sessionDocx.Coordinator == null, "无头用例：.docx 不创建协调器");

                    logicDocx.SelectPage(1);
                    TestAssert.True(sessionDocx.OpenPickerFromActions(), "无头用例：.docx 打开选页器确认成功");
                    TestAssert.Equal(1, docxRequests.Count, "无头用例：.docx 调用选页器");
                    TestAssert.True(docxRequests[0].UseTextListOnly, "无头用例：.docx 直接文字列表态");
                    TestAssert.Equal(0, docxExporter.OpenCallCount, "无头用例：.docx 选页后仍零 COM 导图");
                    TestAssert.Equal(3, logicDocx.SelectedPageNumber, "无头用例：.docx 回填第 3 页");
                }

                // (c) Collapse / 换文件 / Dispose 取消在途导出（各自独立缓存目录，避免命中历史缓存跳过导出）
                using (var page1Entered = new ManualResetEventSlim(false))
                using (var releaseBlock = new ManualResetEventSlim(false))
                {
                    string cfgCollapse = Path.Combine(tempDir, "cfg_collapse", "_Config");
                    var collapseExporter = new FakeScriptedExporter
                    {
                        OnBeforeExportPage = (file, page) =>
                        {
                            if (page == 1)
                            {
                                page1Entered.Set();
                                releaseBlock.Wait(5000);
                            }
                        }
                    };
                    var logicCollapse = new AiPanelLogic();
                    using (var sessionCollapse = CreateHeadlessThumbnailSession(logicCollapse, cfgCollapse, null))
                    {
                        sessionCollapse.SetExporterOverride(collapseExporter);
                        logicCollapse.BeginOpen(pptxA, "数学");
                        logicCollapse.CompletePageLoad(pptxA, pptxPages);
                        sessionCollapse.TryPrewarmIfInPickPage();

                        TestAssert.True(page1Entered.Wait(3000), "无头 Collapse 用例：pptxA 开始导出第 1 页");
                        long genBefore = sessionCollapse.Coordinator.CurrentGeneration;
                        sessionCollapse.CancelPendingExport();
                        logicCollapse.Collapse();
                        TestAssert.True(sessionCollapse.Coordinator.CurrentGeneration > genBefore, "无头 Collapse 用例：立即递增 generation 取消在途导出");
                        releaseBlock.Set();
                        TestAssert.True(sessionCollapse.Coordinator.WaitForIdleForTest(5000), "无头 Collapse 用例：工作线程退出");
                        TestAssert.True(collapseExporter.ExportedPages.Count <= 1, "无头 Collapse 用例：取消后停止导出剩余页");
                    }
                }

                using (var fileAEntered = new ManualResetEventSlim(false))
                using (var releaseFileA = new ManualResetEventSlim(false))
                {
                    string cfgSwitch = Path.Combine(tempDir, "cfg_switch", "_Config");
                    var switchExporter = new FakeScriptedExporter
                    {
                        OnBeforeExportPage = (file, page) =>
                        {
                            if (string.Equals(file, pptxA, StringComparison.OrdinalIgnoreCase) && page == 1)
                            {
                                fileAEntered.Set();
                                releaseFileA.Wait(5000);
                            }
                        }
                    };
                    var logicSwitch = new AiPanelLogic();
                    using (var sessionSwitch = CreateHeadlessThumbnailSession(logicSwitch, cfgSwitch, null))
                    {
                        sessionSwitch.SetExporterOverride(switchExporter);
                        logicSwitch.BeginOpen(pptxA, "数学");
                        logicSwitch.CompletePageLoad(pptxA, pptxPages);
                        sessionSwitch.TryPrewarmIfInPickPage();

                        TestAssert.True(fileAEntered.Wait(3000), "无头换文件用例：pptxA 开始导出第 1 页");
                        long genBefore = sessionSwitch.Coordinator.CurrentGeneration;
                        sessionSwitch.HandleBeforeOpenSlide(pptxA, pptxB);
                        TestAssert.True(sessionSwitch.Coordinator.CurrentGeneration > genBefore, "无头换文件用例：立即取消旧文件导出");
                        TestAssert.False(switchExporter.OpenedFilesHistory.Contains(pptxB), "无头换文件用例：旧会话关闭前新文件不抢占");

                        logicSwitch.BeginOpen(pptxB, "数学");
                        logicSwitch.CompletePageLoad(pptxB, pptxBPages);
                        sessionSwitch.TryPrewarmIfInPickPage();
                        releaseFileA.Set();
                        TestAssert.True(sessionSwitch.Coordinator.WaitForIdleForTest(5000), "无头换文件用例：新文件导出完成");
                        TestAssert.True(switchExporter.OpenedFilesHistory.Contains(pptxB), "无头换文件用例：pptxB 在旧任务关闭后完成导出");
                    }
                }

                using (var disposeEntered = new ManualResetEventSlim(false))
                using (var releaseDispose = new ManualResetEventSlim(false))
                {
                    string cfgDispose = Path.Combine(tempDir, "cfg_dispose", "_Config");
                    var disposeExporter = new FakeScriptedExporter
                    {
                        OnBeforeExportPage = (file, page) =>
                        {
                            if (page == 1)
                            {
                                disposeEntered.Set();
                                releaseDispose.Wait(5000);
                            }
                        }
                    };
                    var logicDispose = new AiPanelLogic();
                    var sessionDispose = CreateHeadlessThumbnailSession(logicDispose, cfgDispose, null);
                    AiThumbnailExportCoordinator coordRef;
                    long genBefore;
                    try
                    {
                        sessionDispose.SetExporterOverride(disposeExporter);
                        logicDispose.BeginOpen(pptxA, "数学");
                        logicDispose.CompletePageLoad(pptxA, pptxPages);
                        sessionDispose.TryPrewarmIfInPickPage();
                        TestAssert.True(disposeEntered.Wait(3000), "无头 Dispose 用例：pptxA 开始导出第 1 页");
                        coordRef = sessionDispose.Coordinator;
                        genBefore = coordRef.CurrentGeneration;
                    }
                    finally
                    {
                        sessionDispose.Dispose();
                    }

                    TestAssert.True(coordRef.CurrentGeneration > genBefore, "无头 Dispose 用例：立即递增 generation 取消导出");
                    releaseDispose.Set();
                    TestAssert.True(coordRef.WaitForIdleForTest(5000), "无头 Dispose 用例：线程退出");
                    TestAssert.True(disposeExporter.ExportedPages.Count <= 1, "无头 Dispose 用例：停止导出剩余页面");
                }

                // (d) NoComAvailable 与 0 页全失败降级文字列表 vs 局部失败走缩略图墙
                string cfgNoCom = Path.Combine(tempDir, "cfg_nocom", "_Config");
                var noComExporter = new FakeScriptedExporter
                {
                    OnOpenPresentation = _ => AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.ComUnavailable, "no com")
                };
                var noComRequests = new List<AiThumbnailPickerOpenRequest>();
                Func<AiThumbnailPickerOpenRequest, int?> noComOpener = req =>
                {
                    noComRequests.Add(req);
                    return 5;
                };
                var logicNoCom = new AiPanelLogic();
                using (var sessionNoCom = CreateHeadlessThumbnailSession(logicNoCom, cfgNoCom, () => noComOpener))
                {
                    sessionNoCom.SetExporterOverride(noComExporter);
                    logicNoCom.BeginOpen(pptxA, "数学");
                    logicNoCom.CompletePageLoad(pptxA, pptxPages);
                    sessionNoCom.TryPrewarmIfInPickPage();
                    TestAssert.True(sessionNoCom.Coordinator.WaitForIdleForTest(5000), "无头 NoCom 用例：导出失败结束");
                    TestAssert.True(sessionNoCom.IsComUnavailableDetected, "无头 NoCom 用例：会话记录 NoComAvailable");

                    logicNoCom.SelectPage(1);
                    TestAssert.True(sessionNoCom.OpenPickerFromActions(), "无头 NoCom 用例：打开选页器确认成功");
                    TestAssert.True(noComRequests[0].UseTextListOnly, "无头 NoCom 用例：直接文字列表态");
                    TestAssert.True(noComRequests[0].CoordinatorStatus != null && noComRequests[0].CoordinatorStatus.IsComUnavailable, "无头 NoCom 用例：携带 IsComUnavailable");
                    TestAssert.Equal(5, logicNoCom.SelectedPageNumber, "无头 NoCom 用例：回填第 5 页");
                }

                string cfgAllFail = Path.Combine(tempDir, "cfg_allfail", "_Config");
                var allFailExporter = new FakeScriptedExporter
                {
                    FailPages = new HashSet<int> { 1, 2, 3, 4, 5 }
                };
                var allFailRequests = new List<AiThumbnailPickerOpenRequest>();
                Func<AiThumbnailPickerOpenRequest, int?> allFailOpener = req =>
                {
                    allFailRequests.Add(req);
                    return 2;
                };
                var logicAllFail = new AiPanelLogic();
                using (var sessionAllFail = CreateHeadlessThumbnailSession(logicAllFail, cfgAllFail, () => allFailOpener))
                {
                    sessionAllFail.SetExporterOverride(allFailExporter);
                    logicAllFail.BeginOpen(pptxA, "数学");
                    logicAllFail.CompletePageLoad(pptxA, pptxPages);
                    sessionAllFail.TryPrewarmIfInPickPage();
                    TestAssert.True(sessionAllFail.Coordinator.WaitForIdleForTest(5000), "无头 0 页全失败用例：导出任务结束");

                    logicAllFail.SelectPage(1);
                    TestAssert.True(sessionAllFail.OpenPickerFromActions(), "无头 0 页全失败用例：打开选页器确认成功");
                    TestAssert.True(allFailRequests[0].UseTextListOnly, "无头 0 页全失败用例：直接文字列表态");
                    TestAssert.Equal(2, logicAllFail.SelectedPageNumber, "无头 0 页全失败用例：回填第 2 页");
                }

                string cfgPartial = Path.Combine(tempDir, "cfg_partial", "_Config");
                var partialExporter = new FakeScriptedExporter
                {
                    FailPages = new HashSet<int> { 2 }
                };
                var partialRequests = new List<AiThumbnailPickerOpenRequest>();
                Func<AiThumbnailPickerOpenRequest, int?> partialOpener = req =>
                {
                    partialRequests.Add(req);
                    return 3;
                };
                var logicPartial = new AiPanelLogic();
                using (var sessionPartial = CreateHeadlessThumbnailSession(logicPartial, cfgPartial, () => partialOpener))
                {
                    sessionPartial.SetExporterOverride(partialExporter);
                    logicPartial.BeginOpen(pptxB, "数学");
                    logicPartial.CompletePageLoad(pptxB, pptxBPages);
                    sessionPartial.TryPrewarmIfInPickPage();
                    TestAssert.True(sessionPartial.Coordinator.WaitForIdleForTest(5000), "无头局部失败用例：导出任务结束");

                    logicPartial.SelectPage(1);
                    TestAssert.True(sessionPartial.OpenPickerFromActions(), "无头局部失败用例：打开选页器确认成功");
                    TestAssert.False(partialRequests[0].UseTextListOnly, "无头局部失败用例：ReadyCount>0 时仍走缩略图墙态");
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static AiAnswerPanelThumbnailSession CreateHeadlessThumbnailSession(
            AiPanelLogic logic,
            string configDir,
            Func<Func<AiThumbnailPickerOpenRequest, int?>> openerProvider)
        {
            return new AiAnswerPanelThumbnailSession(
                logic,
                () => configDir,
                action =>
                {
                    if (action != null)
                    {
                        action();
                    }
                },
                openerProvider,
                null,
                page => logic.SelectPage(page),
                null);
        }

        private static void TestStage4LivePanelControlFlow()
        {
            string tempDir = CreateTempDir("stage4_panel");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string cfgMain = Path.Combine(libRoot, "cfg_main", "_Config");
                string cfgDocx = Path.Combine(libRoot, "cfg_docx", "_Config");
                string cfgCollapse = Path.Combine(libRoot, "cfg_collapse", "_Config");
                string cfgSwitch = Path.Combine(libRoot, "cfg_switch", "_Config");
                string cfgDispose = Path.Combine(libRoot, "cfg_dispose", "_Config");
                string cfgNoCom = Path.Combine(libRoot, "cfg_nocom", "_Config");
                string cfgAllFail = Path.Combine(libRoot, "cfg_allfail", "_Config");
                string cfgPartial = Path.Combine(libRoot, "cfg_partial", "_Config");
                string slidesDir = Path.Combine(libRoot, "数学", "2026-12");
                Directory.CreateDirectory(slidesDir);

                string pptxA = Path.Combine(slidesDir, "1206_三角函数.pptx");
                string pptxB = Path.Combine(slidesDir, "1206_立体几何.pptx");
                string docxC = Path.Combine(slidesDir, "1206_文言文讲义.docx");
                File.WriteAllBytes(pptxA, Encoding.UTF8.GetBytes("FAKE_PPTX_A_CONTENT_12345"));
                File.WriteAllBytes(pptxB, Encoding.UTF8.GetBytes("FAKE_PPTX_B_CONTENT_67890"));
                File.WriteAllBytes(docxC, Encoding.UTF8.GetBytes("FAKE_DOCX_C_CONTENT_ABCDE"));

                string fpA;
                TestAssert.True(FileFingerprintHelper.TryComputeFingerprint(pptxA, out fpA), "计算 pptxA 文件指纹成功");

                List<CoursePage> pptxPages = BuildSampleCoursePages(5, "三角函数");
                List<CoursePage> pptxBPages = BuildSampleCoursePages(3, "立体几何");
                List<CoursePage> docxPages = BuildSampleCoursePages(4, "文言文");

                Func<string, List<CoursePage>> fakeExtractor = path =>
                {
                    if (string.Equals(path, pptxA, StringComparison.OrdinalIgnoreCase)) return pptxPages;
                    if (string.Equals(path, pptxB, StringComparison.OrdinalIgnoreCase)) return pptxBPages;
                    if (string.Equals(path, docxC, StringComparison.OrdinalIgnoreCase)) return docxPages;
                    return new List<CoursePage>();
                };

                // 3. .pptx 进入 PickPage 触发预热 + 懒创建同源 configDir 缓存 + 换一页打开选页器并回填页码 + 取消选页保留原页 + 内部开关兼容旧列表
                var exporterA = new FakeScriptedExporter();
                var openedRequests = new List<AiThumbnailPickerOpenRequest>();
                int? pickerReturnPage = 4;

                using (var panel = CreateTestAiAnswerPanel(cfgMain, fakeExtractor))
                {
                    TestAssert.True(panel.ThumbnailCacheManagerForTest == null, "未进入缩略图流程前 _thumbnailCacheManager 懒创建保持 null");
                    TestAssert.True(panel.ThumbnailCoordinatorForTest == null, "未进入缩略图流程前 _thumbnailCoordinator 懒创建保持 null");

                    panel.SetThumbnailExporterForTest(exporterA);
                    panel.SetOpenPickerFuncForTest(req =>
                    {
                        openedRequests.Add(req);
                        return pickerReturnPage;
                    });

                    panel.OpenForSlide(new SlideItem { FullPath = pptxA, FileName = Path.GetFileName(pptxA), Subject = "数学" });
                    TestAssert.Equal(AiPanelState.PickPage, panel.Logic.State, ".pptx 打开后进入 PickPage 态");
                    TestAssert.True(panel.ThumbnailCacheManagerForTest != null, ".pptx 进入 PickPage 后懒创建 _thumbnailCacheManager");
                    TestAssert.Equal(cfgMain, panel.ThumbnailCacheManagerForTest.ConfigDir, "缓存管理器 configDir 与 ResolveAiConfigDir 同源");
                    TestAssert.True(panel.ThumbnailCoordinatorForTest != null, ".pptx 进入 PickPage 后懒创建 _thumbnailCoordinator");
                    TestAssert.True(panel.ThumbnailCoordinatorForTest.WaitForIdleForTest(5000), ".pptx 后台预热导出完成");
                    TestAssert.Equal(1, exporterA.OpenCallCount, ".pptx 进入 PickPage 仅触发 1 次单文件 OpenPresentation");
                    TestAssert.Equal(5, exporterA.ExportedPages.Count, ".pptx 预热导出全部 5 页缩略图");
                    TestAssert.Equal(5, panel.ThumbnailCacheManagerForTest.GetCachedPages(fpA).Count, "预热缩略图均落盘到 thumb-cache");

                    // 选第 2 页进 Actions -> 点击「换一页」触发选页器并回填第 4 页
                    panel.SelectPageFromUi(2);
                    TestAssert.Equal(AiPanelState.Actions, panel.Logic.State, "选第 2 页进入 Actions 态");
                    TestAssert.Equal(2, panel.Logic.SelectedPageNumber, "当前选中第 2 页");

                    pickerReturnPage = 4;
                    panel.PickerButtonForTest.PerformClick();
                    TestAssert.Equal(1, openedRequests.Count, "Actions 态点「换一页」调用 _openPickerFunc 打开选页器");
                    TestAssert.Equal(pptxA, openedRequests[0].FilePath, "选页器收到当前课件路径");
                    TestAssert.Equal(fpA, openedRequests[0].Fingerprint, "选页器收到同源指纹");
                    TestAssert.Equal(2, openedRequests[0].CurrentPageNumber, "选页器初始定位到当前第 2 页");
                    TestAssert.False(openedRequests[0].UseTextListOnly, ".pptx 默认走缩略图墙态（UseTextListOnly=false）");
                    TestAssert.Equal(5, openedRequests[0].Pages.Count, "选页器收到全部 5 页数据");
                    TestAssert.True(ReferenceEquals(openedRequests[0].CacheManager, panel.ThumbnailCacheManagerForTest), "选页器复用面板缓存管理器");
                    TestAssert.True(ReferenceEquals(openedRequests[0].Coordinator, panel.ThumbnailCoordinatorForTest), "选页器复用面板导出协调器");
                    TestAssert.Equal(AiPanelState.Actions, panel.Logic.State, "确认选页后回到 Actions 态");
                    TestAssert.Equal(4, panel.Logic.SelectedPageNumber, "确认选页后回填 SelectedPageNumber=4");
                    TestAssert.Equal("正在问第 4 页", panel.ScopeBarForTest.ScopeText, "范围行文案刷新为 正在问第 4 页");

                    // 取消选页（返回 null）保持原有选页与状态
                    pickerReturnPage = null;
                    panel.PickerButtonForTest.PerformClick();
                    TestAssert.Equal(2, openedRequests.Count, "再次点「换一页」打开选页器");
                    TestAssert.Equal(AiPanelState.Actions, panel.Logic.State, "取消选页器仍保持 Actions 态");
                    TestAssert.Equal(4, panel.Logic.SelectedPageNumber, "取消选页器保持原第 4 页不变");

                    // 内部开关切为 false + 直调 ChangePageFromUi() 保留现有内置列表路径
                    panel.UseThumbnailPickerForTest = false;
                    panel.PickerButtonForTest.PerformClick();
                    TestAssert.Equal(2, openedRequests.Count, "内部开关关闭时走原内置列表不触发新选页器");
                    TestAssert.Equal(AiPanelState.PickPage, panel.Logic.State, "内部开关关闭时点击换一页进入内置 PickPage 列表");
                    panel.SelectPageFromUi(4);

                    panel.UseThumbnailPickerForTest = true;
                    panel.ChangePageFromUi();
                    TestAssert.Equal(2, openedRequests.Count, "单测直调 ChangePageFromUi() 不弹窗、不走 _openPickerFunc");
                    TestAssert.Equal(AiPanelState.PickPage, panel.Logic.State, "直调 ChangePageFromUi() 进入内置 PickPage");
                    TestAssert.Equal(4, panel.Logic.HighlightedPageNumber, "直调 ChangePageFromUi() 保留第 4 页高亮");
                }

                // 4. .docx 进入 PickPage 不触发导图，点击「换一页」直接走文字列表态
                var docxExporter = new FakeScriptedExporter();
                var docxRequests = new List<AiThumbnailPickerOpenRequest>();
                using (var docxPanel = CreateTestAiAnswerPanel(cfgDocx, fakeExtractor))
                {
                    docxPanel.SetThumbnailExporterForTest(docxExporter);
                    docxPanel.SetOpenPickerFuncForTest(req =>
                    {
                        docxRequests.Add(req);
                        return 3;
                    });

                    docxPanel.OpenForSlide(new SlideItem { FullPath = docxC, FileName = Path.GetFileName(docxC), Subject = "语文" });
                    TestAssert.Equal(AiPanelState.PickPage, docxPanel.Logic.State, ".docx 可分页进入 PickPage 态");
                    TestAssert.Equal(0, docxExporter.OpenCallCount, ".docx 进入 PickPage 不触发导图");
                    TestAssert.Equal(0, docxExporter.ExportedPages.Count, ".docx 不导出任何页");
                    TestAssert.True(docxPanel.ThumbnailCoordinatorForTest == null, ".docx 未触发时保持零协调器创建");

                    docxPanel.SelectPageFromUi(1);
                    docxPanel.PickerButtonForTest.PerformClick();
                    TestAssert.Equal(1, docxRequests.Count, ".docx Actions 态点「换一页」打开选页器");
                    TestAssert.True(docxRequests[0].UseTextListOnly, ".docx 直接走文字列表态（UseTextListOnly=true）");
                    TestAssert.Equal(0, docxExporter.OpenCallCount, ".docx 选页器打开后仍不触发 COM 导图");
                    TestAssert.Equal(AiPanelState.Actions, docxPanel.Logic.State, ".docx 选页确认回到 Actions 态");
                    TestAssert.Equal(3, docxPanel.Logic.SelectedPageNumber, ".docx 回填第 3 页");
                }

                // 5. Collapse()、OpenForSlide 切换课件、Dispose() 时取消在途导出
                using (var page1Entered = new ManualResetEventSlim(false))
                using (var releaseBlock = new ManualResetEventSlim(false))
                {
                    var collapseExporter = new FakeScriptedExporter
                    {
                        OnBeforeExportPage = (file, page) =>
                        {
                            if (page == 1)
                            {
                                page1Entered.Set();
                                releaseBlock.Wait(5000);
                            }
                        }
                    };

                    using (var collapsePanel = CreateTestAiAnswerPanel(cfgCollapse, fakeExtractor))
                    {
                        collapsePanel.SetThumbnailExporterForTest(collapseExporter);
                        collapsePanel.OpenForSlide(new SlideItem { FullPath = pptxA, FileName = Path.GetFileName(pptxA), Subject = "数学" });
                        TestAssert.True(page1Entered.Wait(3000), "Collapse 用例：pptxA 开始导出第 1 页");

                        AiThumbnailExportCoordinator coord = collapsePanel.ThumbnailCoordinatorForTest;
                        long genBeforeCollapse = coord.CurrentGeneration;
                        collapsePanel.Collapse();
                        TestAssert.True(coord.CurrentGeneration > genBeforeCollapse, "Collapse() 立即递增 generation 取消在途导出");

                        releaseBlock.Set();
                        TestAssert.True(coord.WaitForIdleForTest(5000), "Collapse() 后导出线程尽快退出");
                        TestAssert.True(collapseExporter.ExportedPages.Count <= 1, "Collapse() 后未导出的后续页面立即停止");
                    }
                }

                using (var fileAEntered = new ManualResetEventSlim(false))
                using (var releaseFileA = new ManualResetEventSlim(false))
                {
                    var switchExporter = new FakeScriptedExporter
                    {
                        OnBeforeExportPage = (file, page) =>
                        {
                            if (string.Equals(file, pptxA, StringComparison.OrdinalIgnoreCase) && page == 1)
                            {
                                fileAEntered.Set();
                                releaseFileA.Wait(5000);
                            }
                        }
                    };

                    using (var switchPanel = CreateTestAiAnswerPanel(cfgSwitch, fakeExtractor))
                    {
                        switchPanel.SetThumbnailExporterForTest(switchExporter);
                        switchPanel.OpenForSlide(new SlideItem { FullPath = pptxA, FileName = Path.GetFileName(pptxA), Subject = "数学" });
                        TestAssert.True(fileAEntered.Wait(3000), "换文件用例：pptxA 开始导出第 1 页");

                        AiThumbnailExportCoordinator coord = switchPanel.ThumbnailCoordinatorForTest;
                        long genBeforeSwitch = coord.CurrentGeneration;
                        switchPanel.OpenForSlide(new SlideItem { FullPath = pptxB, FileName = Path.GetFileName(pptxB), Subject = "数学" });
                        TestAssert.True(coord.CurrentGeneration > genBeforeSwitch, "OpenForSlide 到不同文件立即取消旧课件导出");
                        TestAssert.False(switchExporter.OpenedFilesHistory.Contains(pptxB), "旧任务未释放前新课件不抢占 COM");

                        releaseFileA.Set();
                        TestAssert.True(coord.WaitForIdleForTest(5000), "换文件后新课件导出完成");
                        TestAssert.True(switchExporter.OpenedFilesHistory.Contains(pptxB), "新课件 pptxB 在旧任务取消释放后完成导出");
                    }
                }

                using (var disposeEntered = new ManualResetEventSlim(false))
                using (var releaseDispose = new ManualResetEventSlim(false))
                {
                    var disposeExporter = new FakeScriptedExporter
                    {
                        OnBeforeExportPage = (file, page) =>
                        {
                            if (page == 1)
                            {
                                disposeEntered.Set();
                                releaseDispose.Wait(5000);
                            }
                        }
                    };

                    AiThumbnailExportCoordinator disposedPanelCoord;
                    long genBeforeDispose;
                    var disposePanel = CreateTestAiAnswerPanel(cfgDispose, fakeExtractor);
                    try
                    {
                        disposePanel.SetThumbnailExporterForTest(disposeExporter);
                        disposePanel.OpenForSlide(new SlideItem { FullPath = pptxA, FileName = Path.GetFileName(pptxA), Subject = "数学" });
                        TestAssert.True(disposeEntered.Wait(3000), "Dispose 用例：pptxA 开始导出第 1 页");
                        disposedPanelCoord = disposePanel.ThumbnailCoordinatorForTest;
                        genBeforeDispose = disposedPanelCoord.CurrentGeneration;
                    }
                    finally
                    {
                        disposePanel.Dispose();
                    }

                    TestAssert.True(disposedPanelCoord.CurrentGeneration > genBeforeDispose, "Dispose() 取消在途导出并推进 generation");
                    releaseDispose.Set();
                    TestAssert.True(disposedPanelCoord.WaitForIdleForTest(5000), "Dispose() 后协调器线程安全退出");
                    TestAssert.True(disposeExporter.ExportedPages.Count <= 1, "Dispose() 后不再导出剩余页面");
                }

                // 6. NoComAvailable 与导出 0 页全失败 -> 直接文字列表态；局部失败仍走缩略图墙；窗体尊重状态直接进文字列表
                var noComExporter = new FakeScriptedExporter
                {
                    OnOpenPresentation = _ => AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.ComUnavailable, "no com")
                };
                var noComRequests = new List<AiThumbnailPickerOpenRequest>();
                using (var noComPanel = CreateTestAiAnswerPanel(cfgNoCom, fakeExtractor))
                {
                    noComPanel.SetThumbnailExporterForTest(noComExporter);
                    noComPanel.SetOpenPickerFuncForTest(req =>
                    {
                        noComRequests.Add(req);
                        return 5;
                    });

                    noComPanel.OpenForSlide(new SlideItem { FullPath = pptxA, FileName = Path.GetFileName(pptxA), Subject = "数学" });
                    TestAssert.True(noComPanel.ThumbnailCoordinatorForTest.WaitForIdleForTest(5000), "NoCom 导出任务快速失败结束");
                    TestAssert.True(noComPanel.IsComUnavailableDetectedForTest, "面板记录 NoComAvailable 状态");

                    noComPanel.SelectPageFromUi(1);
                    noComPanel.PickerButtonForTest.PerformClick();
                    TestAssert.Equal(1, noComRequests.Count, "NoCom 后点击「换一页」仍可打开选页器");
                    TestAssert.True(noComRequests[0].UseTextListOnly, "NoCom 后选页器直接走文字列表态");
                    TestAssert.True(
                        noComRequests[0].CoordinatorStatus != null && noComRequests[0].CoordinatorStatus.IsComUnavailable,
                        "选页器请求携带 IsComUnavailable 状态");
                    TestAssert.Equal(5, noComPanel.Logic.SelectedPageNumber, "NoCom 降级文字列表确认后仍回填第 5 页");

                    // 实测 AiPageThumbnailPickerForm 构造即识别 NoCom 状态进入文字列表且隐藏切换按钮
                    using (var formFromNoCom = new AiPageThumbnailPickerForm(
                        pptxA,
                        pptxPages,
                        5,
                        noComPanel.ThumbnailCacheManagerForTest,
                        noComPanel.ThumbnailCoordinatorForTest,
                        fpA))
                    {
                        TestAssert.True(formFromNoCom.IsTextListOnly, "AiPageThumbnailPickerForm 感知协调器 NoCom 状态自动进入 IsTextListOnly");
                        TestAssert.Equal(AiThumbnailPickerViewMode.List, formFromNoCom.ViewMode, "NoCom 时选页窗体默认 List 视图");
                        TestAssert.False(formFromNoCom.SwitchViewButtonForTest.Visible, "NoCom 文字列表态隐藏「缩略图」切换按钮");
                        TestAssert.False(formFromNoCom.CancelExportOnClose == false, "独立构造默认 CancelExportOnClose=true");
                        formFromNoCom.ForceTextListOnlyMode(noComRequests[0].CoordinatorStatus);
                        TestAssert.Equal(AiThumbnailPickerViewMode.List, formFromNoCom.ViewMode, "ForceTextListOnlyMode 保持 List 视图");
                    }
                }

                // 0 页全失败 -> 降级文字列表
                var allFailExporter = new FakeScriptedExporter
                {
                    FailPages = new HashSet<int> { 1, 2, 3, 4, 5 }
                };
                var allFailRequests = new List<AiThumbnailPickerOpenRequest>();
                using (var allFailPanel = CreateTestAiAnswerPanel(cfgAllFail, fakeExtractor))
                {
                    allFailPanel.SetThumbnailExporterForTest(allFailExporter);
                    allFailPanel.SetOpenPickerFuncForTest(req =>
                    {
                        allFailRequests.Add(req);
                        return 2;
                    });

                    allFailPanel.OpenForSlide(new SlideItem { FullPath = pptxA, FileName = Path.GetFileName(pptxA), Subject = "数学" });
                    TestAssert.True(allFailPanel.ThumbnailCoordinatorForTest.WaitForIdleForTest(5000), "0 页全失败导出任务结束");
                    allFailPanel.SelectPageFromUi(1);
                    allFailPanel.PickerButtonForTest.PerformClick();
                    TestAssert.Equal(1, allFailRequests.Count, "0 页全失败后打开选页器");
                    TestAssert.True(allFailRequests[0].UseTextListOnly, "导出 0 页全失败时直接走文字列表态");
                    TestAssert.Equal(2, allFailPanel.Logic.SelectedPageNumber, "0 页全失败降级文字列表选页仍正常回填");
                }

                // 局部页失败（ReadyCount > 0）-> 保持缩略图墙态
                var partialFailExporter = new FakeScriptedExporter
                {
                    FailPages = new HashSet<int> { 2 }
                };
                var partialFailRequests = new List<AiThumbnailPickerOpenRequest>();
                using (var partialPanel = CreateTestAiAnswerPanel(cfgPartial, fakeExtractor))
                {
                    partialPanel.SetThumbnailExporterForTest(partialFailExporter);
                    partialPanel.SetOpenPickerFuncForTest(req =>
                    {
                        partialFailRequests.Add(req);
                        return 3;
                    });

                    partialPanel.OpenForSlide(new SlideItem { FullPath = pptxB, FileName = Path.GetFileName(pptxB), Subject = "数学" });
                    TestAssert.True(partialPanel.ThumbnailCoordinatorForTest.WaitForIdleForTest(5000), "局部失败导出任务结束");
                    partialPanel.SelectPageFromUi(1);
                    partialPanel.PickerButtonForTest.PerformClick();
                    TestAssert.Equal(1, partialFailRequests.Count, "局部失败后打开选页器");
                    TestAssert.False(partialFailRequests[0].UseTextListOnly, "导出有成功页时（ReadyCount>0）保持缩略图墙态");
                }

                // 7. 活体选页窗体在缩略图墙态遭遇 Timeout 立即落到文字列表，且迟到成功回调不翻回缩略图墙
                string cfgTimeoutForm = Path.Combine(libRoot, "cfg_timeout_form", "_Config");
                using (var releaseTimeoutFormExport = new ManualResetEventSlim(false))
                using (var exportFailedSignal = new ManualResetEventSlim(false))
                {
                    var timeoutFormCache = new AiThumbnailCacheManager(cfgTimeoutForm);
                    var timeoutFormExporter = new FakeScriptedExporter
                    {
                        OnBeforeExportPage = (_, __) => releaseTimeoutFormExport.Wait(2000)
                    };
                    using (var timeoutCoord = new AiThumbnailExportCoordinator(
                        timeoutFormCache,
                        timeoutFormExporter,
                        action => action(),
                        openTimeoutMs: 5000,
                        pageTimeoutMs: 250,
                        interPageSleepMs: 0))
                    {
                        timeoutCoord.ExportFailed += _ => exportFailedSignal.Set();
                        using (var picker = new AiPageThumbnailPickerForm(
                            pptxA,
                            pptxPages,
                            1,
                            timeoutFormCache,
                            timeoutCoord,
                            fpA))
                        {
                            TestAssert.Equal(AiThumbnailPickerViewMode.Wall, picker.ViewMode, "活体窗体初始进入缩略图墙态");
                            picker.CancelExportOnClose = false;
                            picker.Show();
                            Application.DoEvents();
                            if (!exportFailedSignal.IsSet)
                            {
                                TestAssert.True(picker.SwitchViewButtonForTest.Visible, "活体窗体缩略图墙态显示「文字列表」切换按钮");
                            }
                            else
                            {
                                TestAssert.True(picker.IsTextListOnly, "活体窗体若已超时则直接处于 IsTextListOnly");
                            }

                            bool switchedToFallback = SpinWait.SpinUntil(() =>
                            {
                                Application.DoEvents();
                                return exportFailedSignal.IsSet && picker.IsTextListOnly && picker.ViewMode == AiThumbnailPickerViewMode.List;
                            }, 2000);
                            TestAssert.True(switchedToFallback, "活体窗体导出触发超时通知并落到文字列表");
                            TestAssert.True(picker.IsTextListOnly, "活体窗体超时后立即切换为 IsTextListOnly");
                            TestAssert.Equal(AiThumbnailPickerViewMode.List, picker.ViewMode, "活体窗体超时后直接落到文字列表视图");
                            TestAssert.False(picker.SwitchViewButtonForTest.Visible, "活体窗体落到文字列表后隐藏「缩略图」切换按钮");

                            releaseTimeoutFormExport.Set();
                            TestAssert.True(timeoutCoord.WaitForIdleForTest(2000), "活体窗体迟到完成后协调器空闲");
                            Application.DoEvents();
                            TestAssert.True(picker.IsTextListOnly, "迟到完成后活体窗体保持 IsTextListOnly 不回退");
                            TestAssert.Equal(AiThumbnailPickerViewMode.List, picker.ViewMode, "迟到完成后活体窗体仍停留在文字列表视图");
                            picker.Close();
                        }
                    }
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestV216Task1TimeoutFallbackAndSharedInstance()
        {
            // 1. 强杀方法彻底移除契约校验
            TestAssert.True(typeof(IAiThumbnailSessionExporter).GetMethod("TryKillOwnedProcess") == null,
                "IAiThumbnailSessionExporter 已删除 TryKillOwnedProcess");
            TestAssert.True(typeof(ComAiThumbnailExporter).GetMethod("TryKillOwnedProcess") == null,
                "ComAiThumbnailExporter 已删除 TryKillOwnedProcess");
            Type bridgeInterface = typeof(ComAiThumbnailExporter).Assembly.GetType("SlideKeeper.Viewer.IComAutomationBridge");
            TestAssert.True(bridgeInterface != null && bridgeInterface.GetMethod("TryKillProcess") == null,
                "IComAutomationBridge 已删除 TryKillProcess");

            // 2. SelectNewlySpawnedPid：0 新增 -> null；1 新增 -> 该 PID；2 新增 -> null
            TestAssert.True(
                ComAiThumbnailExporter.SelectNewlySpawnedPid(new[] { 100, 200 }, new[] { 100, 200 }) == null,
                "SelectNewlySpawnedPid：0 新增返回 null");
            TestAssert.True(
                ComAiThumbnailExporter.SelectNewlySpawnedPid(new[] { 100 }, new int[0]) == null,
                "SelectNewlySpawnedPid：空 afterPids 返回 null");
            TestAssert.Equal(
                301,
                ComAiThumbnailExporter.SelectNewlySpawnedPid(new[] { 100 }, new[] { 100, 301 }).GetValueOrDefault(-1),
                "SelectNewlySpawnedPid：1 新增返回该 PID");
            TestAssert.Equal(
                401,
                ComAiThumbnailExporter.SelectNewlySpawnedPid(new int[0], new[] { 401 }).GetValueOrDefault(-1),
                "SelectNewlySpawnedPid：before 为空且 1 新增返回该 PID");
            TestAssert.True(
                ComAiThumbnailExporter.SelectNewlySpawnedPid(new[] { 100 }, new[] { 100, 301, 302 }) == null,
                "SelectNewlySpawnedPid：2 新增返回 null（归属不明按共享实例处理）");
            TestAssert.True(
                ComAiThumbnailExporter.SelectNewlySpawnedPid(new int[0], new[] { 501, 502 }) == null,
                "SelectNewlySpawnedPid：无前置进程但出现 2 个新增 PID 返回 null");

            // 3. ShouldQuitComApplication：自有+0文稿->true；自有+有文稿->false；非自有->false
            TestAssert.True(ComAiThumbnailExporter.ShouldQuitComApplication(501, 0),
                "ShouldQuitComApplication：自有进程且 0 剩余文稿返回 true");
            TestAssert.False(ComAiThumbnailExporter.ShouldQuitComApplication(501, 1),
                "ShouldQuitComApplication：自有进程但仍有 1 份文稿返回 false");
            TestAssert.False(ComAiThumbnailExporter.ShouldQuitComApplication(null, 0),
                "ShouldQuitComApplication：非自有/归属不明即使 0 文稿也返回 false");
            TestAssert.False(ComAiThumbnailExporter.ShouldQuitComApplication(null, 2),
                "ShouldQuitComApplication：非自有且有文稿返回 false");

            // 4. 桥接模拟：出现 2 个新增 PID 时归属不明 -> OwnedProcessId 为 null，CloseSession 只释放 RCW 绝不 Quit
            string tempDir = CreateTempDir("v216_task1");
            try
            {
                string pptxPath = Path.Combine(tempDir, "shared_deck.pptx");
                string pptxBPath = Path.Combine(tempDir, "other_deck.pptx");
                File.WriteAllBytes(pptxPath, Encoding.UTF8.GetBytes("FAKE_V216_DECK_A"));
                File.WriteAllBytes(pptxBPath, Encoding.UTF8.GetBytes("FAKE_V216_DECK_B"));

                var twoNewPidsBridge = new FakeComAutomationBridge
                {
                    ExistingPidsBeforeLaunch = new[] { 100 },
                    SpawnedPidsOnCreate = new[] { 201, 202 },
                    RemainingPresentationsCountOnClose = 0
                };
                using (var ambiguousExp = new ComAiThumbnailExporter(
                    twoNewPidsBridge,
                    () => new OfficeSuiteProbeFlags(true, false),
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase)))
                {
                    TestAssert.True(ambiguousExp.OpenPresentation(pptxPath).Success, "多新增 PID 场景打开成功");
                    TestAssert.True(ambiguousExp.OwnedProcessId == null, "2 个新增 PID 时 OwnedProcessId 置空（按共享实例对待）");
                    ambiguousExp.CloseSession();
                    TestAssert.False(twoNewPidsBridge.QuitCalled, "归属不明时 CloseSession 绝不调用 Quit");
                    TestAssert.True(twoNewPidsBridge.VerifyReverseReleaseOrder(), "归属不明时 CloseSession 仍逆序释放全部 RCW");
                }

                // 5. 协调器超时（含 Bridge 即使有 1 个自有 PID 也不杀不强退）+ 同步 Timeout 返回 + 第1页成功后第2页超时 + 会话内不再重试 + 迟到完成不写缓存/不改状态
                string cfgCoord = Path.Combine(tempDir, "cfg_coord", "_Config");
                var coordCache = new AiThumbnailCacheManager(cfgCoord);

                // (a) Bridge 导出阻塞超时：即使有单一 ownedPid (888)，超时也不杀进程、返回 Timeout、回退文字列表
                var slowBridge = new FakeComAutomationBridge
                {
                    ExistingPidsBeforeLaunch = new[] { 100 },
                    SpawnedPidOnCreate = 888,
                    RemainingPresentationsCountOnClose = 0
                };
                using (var allowBridgeClose = new ManualResetEventSlim(false))
                using (var bridgeFailed = new ManualResetEventSlim(false))
                {
                    var bridgeExporter = new ComAiThumbnailExporter(
                        slowBridge,
                        () => new OfficeSuiteProbeFlags(true, false),
                        new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                    var gatedExporter = new GatedSessionExporter(bridgeExporter, () => allowBridgeClose.Wait(2000));
                    AiThumbnailExportStatus bridgeTimeoutStatus = null;
                    using (var coord = new AiThumbnailExportCoordinator(
                        coordCache,
                        gatedExporter,
                        action => action(),
                        openTimeoutMs: 50,
                        pageTimeoutMs: 5000,
                        interPageSleepMs: 0))
                    {
                        coord.ExportFailed += s =>
                        {
                            bridgeTimeoutStatus = s;
                            bridgeFailed.Set();
                        };

                        coord.EnsureStarted(pptxPath, "fp_v216_bridge", 3, 1);
                        TestAssert.True(bridgeFailed.Wait(1000), "单新增 PID 挂起时协调器按时超时通知");
                        TestAssert.False(slowBridge.QuitCalled, "看门狗超时瞬间未强杀或强退 COM 实例");
                        TestAssert.True(bridgeTimeoutStatus != null && bridgeTimeoutStatus.IsTimedOut && bridgeTimeoutStatus.ShouldFallbackToTextList,
                            "协调器超时返回 IsTimedOut 与 ShouldFallbackToTextList=true");
                        TestAssert.True(AiThumbnailPickerLayoutHelper.ShouldUseTextListOnly(pptxPath, bridgeTimeoutStatus),
                            "选页布局回退判定为文字列表");

                        allowBridgeClose.Set();
                        TestAssert.True(coord.WaitForIdleForTest(2000), "迟到 Open 完成后协调器收尾退出");
                    }
                }

                // (b) 第 1 页成功后第 2 页超时 + 迟到写出合法文件也不得入缓存或改写已回退结果 + 再次 EnsureStarted 同文件不重试
                using (var releasePage2 = new ManualResetEventSlim(false))
                using (var page2Failed = new ManualResetEventSlim(false))
                {
                    var partialTimeoutExporter = new FakeScriptedExporter
                    {
                        OnBeforeExportPage = (_, page) =>
                        {
                            if (page == 2)
                            {
                                releasePage2.Wait(2000);
                            }
                        }
                    };

                    var readyPagesSeen = new List<int>();
                    int completedCalls = 0;
                    AiThumbnailExportStatus partialTimeoutStatus = null;
                    using (var coord = new AiThumbnailExportCoordinator(
                        coordCache,
                        partialTimeoutExporter,
                        action => action(),
                        openTimeoutMs: 5000,
                        pageTimeoutMs: 60,
                        interPageSleepMs: 0))
                    {
                        coord.PageReady += p => readyPagesSeen.Add(p);
                        coord.ExportCompleted += _ => Interlocked.Increment(ref completedCalls);
                        coord.ExportFailed += s =>
                        {
                            partialTimeoutStatus = s;
                            page2Failed.Set();
                        };

                        coord.EnsureStarted(pptxPath, "fp_v216_partial_to", 3, 1);
                        TestAssert.True(page2Failed.Wait(1500), "第1页成功后第2页挂起触发超时通知");
                        TestAssert.True(partialTimeoutStatus != null && partialTimeoutStatus.IsTimedOut && partialTimeoutStatus.ShouldFallbackToTextList,
                            "第2页超时即使 ReadyCount>0 仍设 IsTimedOut 与 ShouldFallbackToTextList=true");
                        TestAssert.True(AiAnswerPanel.ShouldOpenPickerInTextListOnly(pptxPath, "fp_v216_partial_to", partialTimeoutStatus, false, string.Empty),
                            "第2页超时后 ShouldOpenPickerInTextListOnly 判定落文字列表");

                        releasePage2.Set();
                        TestAssert.True(coord.WaitForIdleForTest(2000), "第2页迟到导出返回 Ok 后线程退出");

                        List<int> cachedAfterLate = coordCache.GetCachedPages("fp_v216_partial_to", touchDeck: false);
                        TestAssert.False(cachedAfterLate.Contains(2), "第2页超时迟到完成绝不提交写入缓存");
                        TestAssert.False(readyPagesSeen.Contains(2), "第2页迟到完成绝不发送 PageReady");
                        TestAssert.Equal(0, completedCalls, "超时后迟到完成绝不发送 ExportCompleted");
                        TestAssert.True(coord.GetStatusSnapshot().IsTimedOut && coord.GetStatusSnapshot().ShouldFallbackToTextList,
                            "迟到完成后状态快照仍保持超时回退文字列表");

                        int openCountBeforeRetry = partialTimeoutExporter.OpenCallCount;
                        coord.EnsureStarted(pptxPath, "fp_v216_partial_to", 3, 2);
                        TestAssert.True(coord.WaitForIdleForTest(1000), "再次 EnsureStarted 快速返回空闲");
                        TestAssert.Equal(openCountBeforeRetry, partialTimeoutExporter.OpenCallCount, "同一文件超时后在会话内不再重试缩略图导出");
                        TestAssert.True(coord.IsFingerprintTimedOut("fp_v216_partial_to"), "协调器持续记录超时文件指纹");
                    }
                }

                // (c) 同步返回 AiThumbnailExportFailureReason.Timeout 也接通超时回退路径
                using (var syncTimeoutDone = new ManualResetEventSlim(false))
                {
                    var syncTimeoutExporter = new FakeScriptedExporter
                    {
                        OnOpenPresentation = _ => AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.Timeout, "internal timeout")
                    };
                    AiThumbnailExportStatus syncTimeoutStatus = null;
                    using (var coord = new AiThumbnailExportCoordinator(
                        coordCache,
                        syncTimeoutExporter,
                        action => action(),
                        openTimeoutMs: 5000,
                        pageTimeoutMs: 5000,
                        interPageSleepMs: 0))
                    {
                        coord.ExportFailed += s =>
                        {
                            syncTimeoutStatus = s;
                            syncTimeoutDone.Set();
                        };
                        coord.EnsureStarted(pptxPath, "fp_v216_sync_to", 3, 1);
                        TestAssert.True(syncTimeoutDone.Wait(1500), "Open 直接返回 Timeout 结果触发 ExportFailed");
                        TestAssert.True(syncTimeoutStatus != null && syncTimeoutStatus.IsTimedOut && syncTimeoutStatus.ShouldFallbackToTextList,
                            "直接 Timeout 结果正确标记 IsTimedOut 与 ShouldFallbackToTextList");
                    }
                }

                // (d) 队列中先排队的旧 PageReady / 进度 StatusChanged 在超时后不得再刷新 UI
                var deferredQueue = new Queue<Action>();
                var deferredGate = new object();
                using (var page2Entered = new ManualResetEventSlim(false))
                using (var releaseDeferredPage2 = new ManualResetEventSlim(false))
                using (var deferredTimedOut = new ManualResetEventSlim(false))
                {
                    var deferredExporter = new FakeScriptedExporter
                    {
                        OnBeforeExportPage = (_, page) =>
                        {
                            if (page == 2)
                            {
                                page2Entered.Set();
                                releaseDeferredPage2.Wait(2000);
                            }
                        }
                    };
                    var deliveredPages = new List<int>();
                    var deliveredFallback = new List<bool>();
                    using (var coord = new AiThumbnailExportCoordinator(
                        coordCache,
                        deferredExporter,
                        action =>
                        {
                            lock (deferredGate)
                            {
                                deferredQueue.Enqueue(action);
                            }
                        },
                        openTimeoutMs: 5000,
                        pageTimeoutMs: 60,
                        interPageSleepMs: 0))
                    {
                        coord.PageReady += p => deliveredPages.Add(p);
                        coord.ExportFailed += s =>
                        {
                            deliveredFallback.Add(s != null && s.ShouldFallbackToTextList);
                            deferredTimedOut.Set();
                        };

                        coord.EnsureStarted(pptxPath, "fp_v216_deferred", 3, 1);
                        TestAssert.True(page2Entered.Wait(2000), "延迟队列用例进入第2页并等待超时");
                        TestAssert.True(SpinWait.SpinUntil(() => coord.GetStatusSnapshot().IsTimedOut, 1500), "第2页看门狗在后台触发超时");
                        releaseDeferredPage2.Set();
                        TestAssert.True(coord.WaitForIdleForTest(2000), "延迟队列用例工作线程收尾");

                        DrainUiQueue(deferredQueue, deferredGate);
                        TestAssert.True(deferredTimedOut.IsSet && deliveredFallback.Count == 1 && deliveredFallback[0],
                            "延迟队列用例收到超时 ExportFailed 回退回调");
                        TestAssert.Equal(0, deliveredPages.Count, "超时前已入队的旧 PageReady 被 generation/活动态守卫拦截，不再更新 UI");
                    }
                }

                // (e) AiAnswerPanelThumbnailSession：超时后切到文件 B 再切回文件 A，本次会话内仍直接落文字列表且不重试导出
                string cfgSession = Path.Combine(tempDir, "cfg_session", "_Config");
                string fpA;
                TestAssert.True(FileFingerprintHelper.TryComputeFingerprint(pptxPath, out fpA), "计算文件 A 指纹成功");
                List<CoursePage> pagesA = BuildSampleCoursePages(3, "会话超时测试A");
                List<CoursePage> pagesB = BuildSampleCoursePages(2, "会话正常测试B");

                using (var releaseSessionOpen = new ManualResetEventSlim(false))
                using (var sessionFailed = new ManualResetEventSlim(false))
                {
                    var sessionExporter = new FakeScriptedExporter
                    {
                        OnOpenPresentation = path =>
                        {
                            if (string.Equals(path, pptxPath, StringComparison.OrdinalIgnoreCase))
                            {
                                releaseSessionOpen.Wait(2000);
                            }

                            return AiThumbnailPageExportResult.Ok();
                        }
                    };
                    var sessionRequests = new List<AiThumbnailPickerOpenRequest>();
                    Func<AiThumbnailPickerOpenRequest, int?> sessionOpener = req =>
                    {
                        sessionRequests.Add(req);
                        return 2;
                    };
                    var sessionLogic = new AiPanelLogic();
                    using (var session = CreateHeadlessThumbnailSession(sessionLogic, cfgSession, () => sessionOpener))
                    {
                        var fastTimeoutCoord = new AiThumbnailExportCoordinator(
                            new AiThumbnailCacheManager(cfgSession),
                            sessionExporter,
                            action => action(),
                            openTimeoutMs: 50,
                            pageTimeoutMs: 5000,
                            interPageSleepMs: 0);
                        fastTimeoutCoord.ExportFailed += _ => sessionFailed.Set();
                        session.SetCoordinator(fastTimeoutCoord);

                        sessionLogic.BeginOpen(pptxPath, "数学");
                        sessionLogic.CompletePageLoad(pptxPath, pagesA);
                        session.TryPrewarmIfInPickPage();
                        TestAssert.True(sessionFailed.Wait(1500), "会话预热触发 Open 超时");
                        releaseSessionOpen.Set();
                        TestAssert.True(fastTimeoutCoord.WaitForIdleForTest(2000), "会话超时协调器退出");

                        int openCallsAfterTimeout = sessionExporter.OpenCallCount;
                        sessionLogic.SelectPage(1);
                        TestAssert.True(session.OpenPickerFromActions(), "超时后打开选页器确认成功");
                        TestAssert.True(sessionRequests[0].UseTextListOnly, "超时后选页器直接落到文字列表");

                        // 收起再重新打开同一文件：不再重试导出
                        session.CancelPendingExport();
                        sessionLogic.Collapse();
                        sessionLogic.BeginOpen(pptxPath, "数学");
                        sessionLogic.CompletePageLoad(pptxPath, pagesA);
                        session.TryPrewarmIfInPickPage();
                        TestAssert.Equal(openCallsAfterTimeout, sessionExporter.OpenCallCount, "收起重开同一超时文件不再重试 COM 导出");

                        // 切到文件 B 再切回文件 A：本次会话内文件 A 仍不重试导出且直接落文字列表
                        session.HandleBeforeOpenSlide(pptxPath, pptxBPath);
                        sessionLogic.BeginOpen(pptxBPath, "数学");
                        sessionLogic.CompletePageLoad(pptxBPath, pagesB);
                        session.TryPrewarmIfInPickPage();
                        TestAssert.True(fastTimeoutCoord.WaitForIdleForTest(2000), "切到文件 B 导出完成");

                        session.HandleBeforeOpenSlide(pptxBPath, pptxPath);
                        sessionLogic.BeginOpen(pptxPath, "数学");
                        sessionLogic.CompletePageLoad(pptxPath, pagesA);
                        int openCallsBeforeSwitchBack = sessionExporter.OpenCallCount;
                        session.TryPrewarmIfInPickPage();
                        TestAssert.Equal(openCallsBeforeSwitchBack, sessionExporter.OpenCallCount, "切回曾超时文件 A 不再启动重试");
                        TestAssert.False(sessionExporter.OpenedFilesHistory.FindAll(f => string.Equals(f, pptxPath, StringComparison.OrdinalIgnoreCase)).Count > 1,
                            "整个会话期间超时文件 A 仅尝试打开过 1 次");

                        sessionLogic.SelectPage(1);
                        TestAssert.True(session.OpenPickerFromActions(), "切回文件 A 后打开选页器");
                        TestAssert.True(sessionRequests[1].UseTextListOnly, "切回文件 A 后仍直接落到文字列表");

                        fastTimeoutCoord.Dispose();
                    }
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private sealed class GatedSessionExporter : IAiThumbnailSessionExporter
        {
            private readonly IAiThumbnailSessionExporter _inner;
            private readonly Action _beforeOpen;

            public GatedSessionExporter(IAiThumbnailSessionExporter inner, Action beforeOpen)
            {
                _inner = inner;
                _beforeOpen = beforeOpen;
            }

            public int? OwnedProcessId
            {
                get { return _inner.OwnedProcessId; }
            }

            public AiThumbnailPageExportResult OpenPresentation(string filePath)
            {
                if (_beforeOpen != null)
                {
                    _beforeOpen();
                }

                return _inner.OpenPresentation(filePath);
            }

            public AiThumbnailPageExportResult ExportPage(string filePath, int pageNumber, string targetJpgPath)
            {
                return _inner.ExportPage(filePath, pageNumber, targetJpgPath);
            }

            public void CloseSession()
            {
                _inner.CloseSession();
            }

            public void Dispose()
            {
                _inner.Dispose();
            }
        }

        private static AiAnswerPanel CreateTestAiAnswerPanel(
            string configDir,
            Func<string, List<CoursePage>> extractPages)
        {
            var syncRunner = new AiPageLoadRunner(work =>
            {
                work();
                return true;
            }, action =>
            {
                if (action != null)
                {
                    action();
                }
            });
            var panel = new AiAnswerPanel(
                syncRunner,
                extractPages,
                new FakeAiAnswerProvider(),
                new AiAnswerLoadRunner(work =>
                {
                    work();
                    return true;
                }, action =>
                {
                    if (action != null)
                    {
                        action();
                    }
                }),
                _ => false,
                () => configDir,
                null);
            panel.SetUiDispatcherForTest(action =>
            {
                if (action != null)
                {
                    action();
                }
            });
            return panel;
        }

        private static List<CoursePage> BuildSampleCoursePages(int count, string topic)
        {
            var pages = new List<CoursePage>(count);
            for (int i = 1; i <= count; i++)
            {
                pages.Add(new CoursePage
                {
                    PageNumber = i,
                    FirstLine = string.Format(CultureInfo.InvariantCulture, "{0} 第 {1} 页", topic, i),
                    Text = string.Format(CultureInfo.InvariantCulture, "{0} 第 {1} 页\r\n示例正文内容 {1}", topic, i)
                });
            }

            return pages;
        }

        private static bool IsBitmapDisposed(Bitmap bmp)
        {
            if (bmp == null)
            {
                return true;
            }

            try
            {
                int unused = bmp.Width;
                return unused < 0;
            }
            catch (ArgumentException)
            {
                return true;
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
        }

        private static string ResolveViewerSourceDirectoryForTest()
        {
            string dir = (AppDomain.CurrentDomain.BaseDirectory ?? string.Empty).TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);
            for (int i = 0; i < 10 && !string.IsNullOrEmpty(dir); i++)
            {
                string candidate = Path.Combine(dir, "src", "SlideKeeper.Viewer");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }

                DirectoryInfo parent = Directory.GetParent(dir);
                dir = parent != null ? parent.FullName : null;
            }

            return string.Empty;
        }

        private static byte[] MakeBytePayload(int length, byte fill)
        {
            byte[] data = new byte[length];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = fill;
            }

            return data;
        }

        private static string CreateTempDir(string suffix)
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "SlideKeeperThumbTests_" + suffix + "_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
                // 临时测试目录清理失败忽略
            }
        }
    }
}
