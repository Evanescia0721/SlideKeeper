using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core.Tests
{
    /// <summary>
    /// V2 阶段2 Core 基础组件单元测试：AiAnswerCacheManager 与 DeviceIdProvider。
    /// </summary>
    internal static class AiFoundationTests
    {
        public static void RunAll()
        {
            string tempDir = Path.Combine(
                Path.GetTempPath(),
                "SlideKeeperTests_v2_aicache_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                TestCachePutGetReplaceVariantsAndHasAny(tempDir);
                TestCacheEvictionDualPoolByCreatedAt(tempDir);
                TestCacheCorruptAndFailureResilience(tempDir);
                TestDeviceIdGenerationPersistenceAndResilience(tempDir);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, true);
                    }
                }
                catch
                {
                    // 临时目录清理失败不影响测试结果
                }
            }
        }

        private static void TestCachePutGetReplaceVariantsAndHasAny(string tempRoot)
        {
            string configDir = Path.Combine(tempRoot, "cache_basic", "_Config");
            const string fpA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            const string fpB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

            TestAssert.False(AiAnswerCacheManager.HasAnyForFile(configDir, fpA), "缓存文件未创建时 HasAnyForFile 返回 false");
            TestAssert.Null(AiAnswerCacheManager.TryGet(configDir, fpA, 1, "explain", string.Empty), "缓存文件未创建时 TryGet 返回 null");

            var rec1 = new AiAnswerRecord
            {
                FileFingerprint = fpA,
                PageNumber = 3,
                Action = "explain",
                Variant = string.Empty,
                ResponseJson = "{\"type\":\"explain\",\"paragraphs\":[\"第一段\",\"第二段\"]}",
                CreatedAt = "2026-12-01 20:00:00",
                ModelUsed = "gemini-4-hydrogen"
            };
            AiAnswerCacheManager.Put(configDir, rec1);

            AiAnswerRecord hit1 = AiAnswerCacheManager.TryGet(configDir, fpA, 3, "explain", string.Empty);
            TestAssert.NotNull(hit1, "Put 后 TryGet 精确命中");
            if (hit1 != null)
            {
                TestAssert.Equal(fpA, hit1.FileFingerprint, "命中记录 FileFingerprint 一致");
                TestAssert.Equal(3, hit1.PageNumber, "命中记录 PageNumber 一致");
                TestAssert.Equal("explain", hit1.Action, "命中记录 Action 一致");
                TestAssert.Equal(string.Empty, hit1.Variant, "命中记录 Variant 一致");
                TestAssert.Equal(rec1.ResponseJson, hit1.ResponseJson, "命中记录 ResponseJson 一致");
                TestAssert.Equal("2026-12-01 20:00:00", hit1.CreatedAt, "命中记录 CreatedAt 一致");
                TestAssert.Equal("gemini-4-hydrogen", hit1.ModelUsed, "命中记录 ModelUsed 一致");
            }

            // 同键再次 Put 应替换原记录而不增加总条数
            var rec1Updated = new AiAnswerRecord
            {
                FileFingerprint = fpA,
                PageNumber = 3,
                Action = "explain",
                Variant = null,
                ResponseJson = "{\"type\":\"explain\",\"paragraphs\":[\"更新后内容\"]}",
                CreatedAt = "2026-12-01 20:05:00",
                ModelUsed = null
            };
            AiAnswerCacheManager.Put(configDir, rec1Updated);

            AiAnswerRecord hitUpdated = AiAnswerCacheManager.TryGet(configDir, fpA, 3, "explain", string.Empty);
            TestAssert.NotNull(hitUpdated, "同键替换后仍可命中（Variant null 归一为空串）");
            if (hitUpdated != null)
            {
                TestAssert.Equal("{\"type\":\"explain\",\"paragraphs\":[\"更新后内容\"]}", hitUpdated.ResponseJson, "同键替换后 ResponseJson 已更新");
                TestAssert.Equal("2026-12-01 20:05:00", hitUpdated.CreatedAt, "同键替换后 CreatedAt 已更新");
                TestAssert.Null(hitUpdated.ModelUsed, "同键替换后 ModelUsed 可空且正确保存为 null");
            }

            List<AiAnswerRecord> persistedAfterReplace;
            bool readListOk = JsonFileHelper.TryReadJson(
                AiAnswerCacheManager.GetCachePath(configDir),
                out persistedAfterReplace);
            TestAssert.True(readListOk && persistedAfterReplace != null, "ai-answer-cache.json 可按 List<AiAnswerRecord> 反序列化");
            TestAssert.Equal(1, persistedAfterReplace != null ? persistedAfterReplace.Count : -1, "同键再 Put 替换不增加总条数");

            // 不同 Variant、PageNumber=0 整份、不同 Action 互相隔离不串
            AiAnswerCacheManager.Put(configDir, new AiAnswerRecord
            {
                FileFingerprint = fpA,
                PageNumber = 3,
                Action = "explain",
                Variant = "followup-rephrase",
                ResponseJson = "{\"type\":\"explain\",\"paragraphs\":[\"换个说法\"]}",
                CreatedAt = "2026-12-01 20:06:00",
                ModelUsed = "gemini-3.8-flash"
            });
            AiAnswerCacheManager.Put(configDir, new AiAnswerRecord
            {
                FileFingerprint = fpA,
                PageNumber = 0,
                Action = "keypoints",
                Variant = string.Empty,
                ResponseJson = "{\"type\":\"keypoints\",\"points\":[\"重点1\"]}",
                CreatedAt = "2026-12-01 20:07:00",
                ModelUsed = null
            });

            AiAnswerRecord hitVariant = AiAnswerCacheManager.TryGet(configDir, fpA, 3, "explain", "followup-rephrase");
            AiAnswerRecord hitPlain = AiAnswerCacheManager.TryGet(configDir, fpA, 3, "explain", string.Empty);
            AiAnswerRecord hitWhole = AiAnswerCacheManager.TryGet(configDir, fpA, 0, "keypoints", string.Empty);
            AiAnswerRecord missVariant = AiAnswerCacheManager.TryGet(configDir, fpA, 3, "explain", "followup-example");

            TestAssert.True(
                hitVariant != null && hitVariant.ResponseJson.Contains("换个说法"),
                "不同 Variant 命中对应变体记录");
            TestAssert.True(
                hitPlain != null && hitPlain.ResponseJson.Contains("更新后内容"),
                "写入 Variant 不影响普通问缓存记录");
            TestAssert.True(
                hitWhole != null && hitWhole.PageNumber == 0 && hitWhole.ResponseJson.Contains("重点1"),
                "PageNumber=0 整份缓存可正常存取");
            TestAssert.Null(missVariant, "未写入的其他 Variant 返回 null 不串数据");

            TestAssert.True(AiAnswerCacheManager.HasAnyForFile(configDir, fpA), "已缓存指纹 HasAnyForFile 返回 true");
            TestAssert.False(AiAnswerCacheManager.HasAnyForFile(configDir, fpB), "无缓存指纹 HasAnyForFile 返回 false");
        }

        private static void TestCacheEvictionDualPoolByCreatedAt(string tempRoot)
        {
            string configDir = Path.Combine(tempRoot, "cache_eviction", "_Config");
            DateTime baseTime = new DateTime(2026, 12, 1, 8, 0, 0);

            // 1. 顺序写入 260 条核心动作记录（explain），核心池上限 250：最旧 10 条（第 0..9 条）被裁掉
            for (int i = 0; i < 260; i++)
            {
                AiAnswerCacheManager.Put(configDir, new AiAnswerRecord
                {
                    FileFingerprint = "fp_evict",
                    PageNumber = i + 1,
                    Action = "explain",
                    Variant = string.Empty,
                    ResponseJson = "{\"seq\":" + i.ToString(CultureInfo.InvariantCulture) + "}",
                    CreatedAt = baseTime.AddSeconds(i).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    ModelUsed = "gemini-4-hydrogen"
                });
            }

            List<AiAnswerRecord> after260;
            bool readOk = JsonFileHelper.TryReadJson(AiAnswerCacheManager.GetCachePath(configDir), out after260);
            TestAssert.True(readOk && after260 != null, "写入 260 条核心记录后缓存文件可正常读取");
            TestAssert.Equal(250, after260 != null ? after260.Count : -1, "核心池写入 260 条后裁剪到 250");

            bool oldestTenEvicted = true;
            for (int i = 0; i < 10; i++)
            {
                if (AiAnswerCacheManager.TryGet(configDir, "fp_evict", i + 1, "explain", string.Empty) != null)
                {
                    oldestTenEvicted = false;
                    break;
                }
            }
            TestAssert.True(oldestTenEvicted, "核心池裁剪后最旧 10 条已被淘汰");

            bool newest250Kept = true;
            for (int i = 10; i < 260; i++)
            {
                AiAnswerRecord item = AiAnswerCacheManager.TryGet(configDir, "fp_evict", i + 1, "explain", string.Empty);
                if (item == null || !string.Equals(item.ResponseJson, "{\"seq\":" + i.ToString(CultureInfo.InvariantCulture) + "}", StringComparison.Ordinal))
                {
                    newest250Kept = false;
                    break;
                }
            }
            TestAssert.True(newest250Kept, "核心池裁剪后最新 250 条全部完整保留");

            // 2. 乱序 CreatedAt：插入一条 CreatedAt 比现有 250 条都更旧的记录，仍应按 CreatedAt 裁掉最旧者（即它自己）
            AiAnswerCacheManager.Put(configDir, new AiAnswerRecord
            {
                FileFingerprint = "fp_evict_old_late",
                PageNumber = 999,
                Action = "hint",
                Variant = string.Empty,
                ResponseJson = "{\"lateButOldest\":true}",
                CreatedAt = baseTime.AddHours(-1).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                ModelUsed = null
            });

            TestAssert.Null(
                AiAnswerCacheManager.TryGet(configDir, "fp_evict_old_late", 999, "hint", string.Empty),
                "后写入但 CreatedAt 最旧的记录在核心池已满时被正确裁掉");
            TestAssert.NotNull(
                AiAnswerCacheManager.TryGet(configDir, "fp_evict", 11, "explain", string.Empty),
                "核心池现存最旧记录（第 11 条）未被错误淘汰");

            // 3. 自由池独立裁剪：写入 160 条 freeask（上限 150），最旧 10 条被裁；核心池 250 条不受影响，总数 400
            for (int i = 0; i < 160; i++)
            {
                AiAnswerCacheManager.Put(configDir, new AiAnswerRecord
                {
                    FileFingerprint = "fp_free",
                    PageNumber = 0,
                    Action = "freeask",
                    Variant = "q:pool" + i.ToString(CultureInfo.InvariantCulture),
                    ResponseJson = "{\"fseq\":" + i.ToString(CultureInfo.InvariantCulture) + "}",
                    CreatedAt = baseTime.AddSeconds(1000 + i).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    ModelUsed = null
                });
            }

            List<AiAnswerRecord> afterFree;
            bool readOk2 = JsonFileHelper.TryReadJson(AiAnswerCacheManager.GetCachePath(configDir), out afterFree);
            TestAssert.True(readOk2 && afterFree != null, "写入 freeask 后缓存文件可正常读取");
            TestAssert.Equal(400, afterFree != null ? afterFree.Count : -1, "双池合计 250 + 150 = 400 条");

            int freeCount = 0;
            int coreCount = 0;
            if (afterFree != null)
            {
                foreach (AiAnswerRecord item in afterFree)
                {
                    if (string.Equals(item.Action, "freeask", StringComparison.Ordinal))
                    {
                        freeCount++;
                    }
                    else
                    {
                        coreCount++;
                    }
                }
            }
            TestAssert.Equal(150, freeCount, "自由池裁剪到 150 条");
            TestAssert.Equal(250, coreCount, "自由池写入不影响核心池 250 条");

            TestAssert.Null(
                AiAnswerCacheManager.TryGet(configDir, "fp_free", 0, "freeask", "q:pool0"),
                "自由池最旧记录已被淘汰");
            TestAssert.NotNull(
                AiAnswerCacheManager.TryGet(configDir, "fp_free", 0, "freeask", "q:pool159"),
                "自由池最新记录保留");
            TestAssert.NotNull(
                AiAnswerCacheManager.TryGet(configDir, "fp_evict", 260, "explain", string.Empty),
                "自由池裁剪后核心池最新记录仍在");
        }
        private static void TestCacheCorruptAndFailureResilience(string tempRoot)
        {
            string configDir = Path.Combine(tempRoot, "cache_corrupt", "_Config");
            Directory.CreateDirectory(configDir);
            string cachePath = AiAnswerCacheManager.GetCachePath(configDir);

            // 损坏 JSON
            File.WriteAllText(cachePath, "{ broken json [", new UTF8Encoding(false));
            TestAssert.Null(
                AiAnswerCacheManager.TryGet(configDir, "fp1", 1, "explain", string.Empty),
                "损坏 JSON 文件 TryGet 返回 null 且不抛异常");
            TestAssert.False(
                AiAnswerCacheManager.HasAnyForFile(configDir, "fp1"),
                "损坏 JSON 文件 HasAnyForFile 返回 false 且不抛异常");

            // 非数组对象 JSON
            File.WriteAllText(cachePath, "{\"notAList\":true}", new UTF8Encoding(false));
            TestAssert.Null(
                AiAnswerCacheManager.TryGet(configDir, "fp1", 1, "explain", string.Empty),
                "结构异常 JSON 文件 TryGet 返回 null 且不抛异常");

            // 将 configDir 指向一个已存在的普通文件，模拟目录创建/写入失败
            string fileAsDir = Path.Combine(tempRoot, "not_a_dir.txt");
            File.WriteAllText(fileAsDir, "occupied", new UTF8Encoding(false));

            bool noThrow = true;
            try
            {
                AiAnswerCacheManager.Put(fileAsDir, new AiAnswerRecord
                {
                    FileFingerprint = "fp_fail",
                    PageNumber = 1,
                    Action = "explain",
                    Variant = string.Empty,
                    ResponseJson = "{}",
                    CreatedAt = "2026-12-01 21:00:00"
                });
                AiAnswerCacheManager.Put(null, new AiAnswerRecord
                {
                    FileFingerprint = "fp_fail",
                    PageNumber = 1,
                    Action = "explain"
                });
                TestAssert.Null(AiAnswerCacheManager.TryGet(fileAsDir, "fp_fail", 1, "explain", string.Empty), "非法目录 TryGet 返回 null");
                TestAssert.False(AiAnswerCacheManager.HasAnyForFile(fileAsDir, "fp_fail"), "非法目录 HasAnyForFile 返回 false");
            }
            catch
            {
                noThrow = false;
            }
            TestAssert.True(noThrow, "缓存读写失败路径一律静默不抛异常");
        }

        private static void TestDeviceIdGenerationPersistenceAndResilience(string tempRoot)
        {
            string configDir = Path.Combine(tempRoot, "device_id", "_Config");
            string filePath = DeviceIdProvider.GetDeviceIdPath(configDir);

            string firstId = DeviceIdProvider.GetOrCreate(configDir);
            TestAssert.True(!string.IsNullOrWhiteSpace(firstId), "首次生成 DeviceId 非空");

            Guid parsedGuid;
            TestAssert.True(
                firstId.Length == 32 && Guid.TryParseExact(firstId, "N", out parsedGuid),
                "首次生成 DeviceId 为 32 位 N 格式 GUID");

            TestAssert.True(File.Exists(filePath), "device-id.txt 已落盘生成");
            string fileContent = File.ReadAllText(filePath, new UTF8Encoding(false));
            TestAssert.Equal(firstId, fileContent, "device-id.txt 文件内容与返回值一致");

            string secondId = DeviceIdProvider.GetOrCreate(configDir);
            TestAssert.Equal(firstId, secondId, "二次调用 GetOrCreate 返回同一设备 ID");

            // 文件已有非空内容时原样返回
            string presetDir = Path.Combine(tempRoot, "device_id_preset", "_Config");
            Directory.CreateDirectory(presetDir);
            string presetPath = DeviceIdProvider.GetDeviceIdPath(presetDir);
            File.WriteAllText(presetPath, "custom-classroom-pc-01", new UTF8Encoding(false));
            TestAssert.Equal(
                "custom-classroom-pc-01",
                DeviceIdProvider.GetOrCreate(presetDir),
                "device-id.txt 已有非空内容时原样返回");

            // 文件为空白时重新生成并写回
            File.WriteAllText(presetPath, "   \r\n", new UTF8Encoding(false));
            string regenerated = DeviceIdProvider.GetOrCreate(presetDir);
            TestAssert.True(
                regenerated.Length == 32 && Guid.TryParseExact(regenerated, "N", out parsedGuid),
                "device-id.txt 仅含空白时重新生成有效 GUID");
            TestAssert.Equal(
                regenerated,
                File.ReadAllText(presetPath, new UTF8Encoding(false)),
                "重新生成的设备 ID 已覆盖写回文件");

            // 写失败返回内存值且不抛异常
            string fileAsDir = Path.Combine(tempRoot, "device_not_a_dir.txt");
            File.WriteAllText(fileAsDir, "occupied", new UTF8Encoding(false));
            string fallbackId = DeviceIdProvider.GetOrCreate(fileAsDir);
            TestAssert.True(
                !string.IsNullOrWhiteSpace(fallbackId) && Guid.TryParseExact(fallbackId, "N", out parsedGuid),
                "写失败时 GetOrCreate 返回本次生成的内存 GUID 且不抛异常");
        }
    }
}
