using System;
using System.IO;
using System.Text;
using SlideKeeper.Viewer;

namespace SlideKeeper.Viewer.Tests
{
    // v2.1.6 单4：自定义 AI Key DPAPI 存放——旧明文迁移清备份、fake 往返、加密失败绝不落明文
    internal static class AiCustomSettingsDpapiTests
    {
        private const string FakeKey = "sk-FAKE-PLAIN-KEY-9876543210";

        private sealed class FakeProtector : ISecretProtector
        {
            public string Protect(string plaintext)
            {
                return "fake-protected:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(plaintext));
            }

            public string Unprotect(string protectedText)
            {
                const string prefix = "fake-protected:";
                if (!protectedText.StartsWith(prefix, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("fake 密文格式不对");
                }

                return Encoding.UTF8.GetString(
                    Convert.FromBase64String(protectedText.Substring(prefix.Length)));
            }
        }

        private sealed class ThrowingProtector : ISecretProtector
        {
            public string Protect(string plaintext)
            {
                throw new InvalidOperationException("DPAPI 不可用（fake）");
            }

            public string Unprotect(string protectedText)
            {
                throw new InvalidOperationException("DPAPI 不可用（fake）");
            }
        }

        public static void RunAll()
        {
            TestLegacyPlaintextMigratesAndScrubsBackups();
            TestSaveWritesOnlyProtectedAndRoundTrips();
            TestProtectFailureWritesNoPlaintext();
            TestMissingFileLoadsDefaults();
        }

        private static void TestLegacyPlaintextMigratesAndScrubsBackups()
        {
            string configDir = CreateTempSubDir("dpapi_migrate");
            try
            {
                string settingsPath = Path.Combine(configDir, AiCustomSettingsStore.SettingsFileName);
                File.WriteAllText(
                    settingsPath,
                    "{\"UseCustom\":true,\"PresetId\":\"deepseek\","
                    + "\"BaseUrl\":\"https://api.deepseek.com/v1\","
                    + "\"ApiKey\":\"" + FakeKey + "\",\"Model\":\"deepseek-chat\"}",
                    Encoding.UTF8);
                // 含明文的历史备份也必须被清掉
                string backupPath = settingsPath + ".bak";
                File.WriteAllText(backupPath, "{\"ApiKey\":\"" + FakeKey + "\"}", Encoding.UTF8);
                string tmpPath = settingsPath + ".tmp";
                File.WriteAllText(tmpPath, "{\"ApiKey\":\"" + FakeKey + "\"}", Encoding.UTF8);
                // 名字里带 ai-settings 的用户文件不是程序备份，清理绝不能碰
                string userNotesPath = Path.Combine(configDir, "ai-settings-notes.txt");
                File.WriteAllText(userNotesPath, "老师自己的备忘", Encoding.UTF8);
                string userBackupPath = Path.Combine(configDir, "my-ai-settings-backup.json");
                File.WriteAllText(userBackupPath, "{}", Encoding.UTF8);

                AiCustomSettings loaded = AiCustomSettingsStore.Load(configDir, new FakeProtector());
                TestAssert.Equal(FakeKey, loaded.ApiKey, "迁移后内存中 Key 正确");
                TestAssert.True(loaded.UseCustom, "迁移保留 UseCustom");
                TestAssert.Equal("deepseek-chat", loaded.Model, "迁移保留 Model");

                string onDisk = File.ReadAllText(settingsPath, Encoding.UTF8);
                TestAssert.False(onDisk.Contains(FakeKey), "迁移后设置文件无明文 Key");
                TestAssert.True(onDisk.Contains("apiKeyProtected"), "迁移后写入密文字段");
                TestAssert.False(File.Exists(backupPath), "含明文的 .bak 备份已被清除");
                TestAssert.False(File.Exists(tmpPath), "含明文的 .tmp 残留已被清除");
                TestAssert.True(File.Exists(userNotesPath), "名字带 ai-settings 的用户备忘不被清理");
                TestAssert.True(File.Exists(userBackupPath), "用户自备的 ai-settings 备份不被清理");

                AiCustomSettings reloaded = AiCustomSettingsStore.Load(configDir, new FakeProtector());
                TestAssert.Equal(FakeKey, reloaded.ApiKey, "迁移后重新加载可解密往返");
            }
            finally
            {
                TryDeleteDirectory(configDir);
            }
        }

        private static void TestSaveWritesOnlyProtectedAndRoundTrips()
        {
            string configDir = CreateTempSubDir("dpapi_save");
            try
            {
                var settings = new AiCustomSettings
                {
                    UseCustom = true,
                    PresetId = "custom",
                    BaseUrl = "https://example.invalid/v1",
                    ApiKey = FakeKey,
                    Model = "some-model"
                };

                string error;
                bool ok = AiCustomSettingsStore.TrySave(configDir, settings, out error, new FakeProtector());
                TestAssert.True(ok, "保存成功");

                string settingsPath = Path.Combine(configDir, AiCustomSettingsStore.SettingsFileName);
                string onDisk = File.ReadAllText(settingsPath, Encoding.UTF8);
                TestAssert.False(onDisk.Contains(FakeKey), "新保存不写明文 Key");
                TestAssert.False(onDisk.Contains("\"ApiKey\""), "新保存不写明文字段名");
                TestAssert.True(onDisk.Contains("apiKeyProtected"), "新保存写密文字段");

                AiCustomSettings loaded = AiCustomSettingsStore.Load(configDir, new FakeProtector());
                TestAssert.Equal(FakeKey, loaded.ApiKey, "保存后加载往返一致");
                TestAssert.Equal("some-model", loaded.Model, "保存后 Model 往返一致");
            }
            finally
            {
                TryDeleteDirectory(configDir);
            }
        }

        private static void TestProtectFailureWritesNoPlaintext()
        {
            string configDir = CreateTempSubDir("dpapi_fail");
            try
            {
                var settings = new AiCustomSettings
                {
                    UseCustom = true,
                    PresetId = "deepseek",
                    BaseUrl = "https://api.deepseek.com/v1",
                    ApiKey = FakeKey,
                    Model = "deepseek-chat"
                };

                string error;
                bool ok = AiCustomSettingsStore.TrySave(configDir, settings, out error, new ThrowingProtector());
                TestAssert.False(ok, "加密失败时保存返回失败");
                TestAssert.True(!string.IsNullOrEmpty(error), "加密失败给出明确错误信息");

                string settingsPath = Path.Combine(configDir, AiCustomSettingsStore.SettingsFileName);
                TestAssert.False(File.Exists(settingsPath), "加密失败不落任何设置文件");
                foreach (string file in Directory.GetFiles(configDir, "*", SearchOption.AllDirectories))
                {
                    TestAssert.False(
                        File.ReadAllText(file, Encoding.UTF8).Contains(FakeKey),
                        "加密失败后目录内无明文残留: " + Path.GetFileName(file));
                }
            }
            finally
            {
                TryDeleteDirectory(configDir);
            }
        }

        private static void TestMissingFileLoadsDefaults()
        {
            string configDir = CreateTempSubDir("dpapi_missing");
            try
            {
                AiCustomSettings loaded = AiCustomSettingsStore.Load(configDir, new FakeProtector());
                TestAssert.True(loaded != null, "无设置文件时返回默认对象");
                TestAssert.Equal(string.Empty, loaded.ApiKey ?? string.Empty, "默认 Key 为空");
                TestAssert.False(loaded.IsConfigured, "默认未配置");
            }
            finally
            {
                TryDeleteDirectory(configDir);
            }
        }

        private static string CreateTempSubDir(string prefix)
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "SlideKeeperViewerTests_" + prefix + "_" + Guid.NewGuid().ToString("N"));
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
