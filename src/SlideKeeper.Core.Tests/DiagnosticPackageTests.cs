using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace SlideKeeper.Core.Tests
{
    // v2.1.6 单4：白名单排障 ZIP——条目严格白名单、凭据/缓存/缩略图绝不入包、日志脱敏与尾部上限
    internal static class DiagnosticPackageTests
    {
        private const string FakeKey = "sk-FAKE-SECRET-KEY-0123456789";
        private const string FakeAnswer = "FAKE-AI-ANSWER-CONTENT-xyz";
        private const string FakeThumb = "FAKE-THUMB-BYTES-xyz";

        public static void RunAll()
        {
            TestWhitelistOnlyAndSecretsExcluded();
            TestLogTailLimitAndRedaction();
            TestExportWithoutLogsStillWhitelisted();
        }

        private static void TestWhitelistOnlyAndSecretsExcluded()
        {
            string tempDir = CreateTempSubDir("diag_whitelist");
            try
            {
                string libRoot = Path.Combine(tempDir, "班级课件库");
                string configDir = Path.Combine(libRoot, "_Config");
                Directory.CreateDirectory(Path.Combine(configDir, "thumb-cache"));
                Directory.CreateDirectory(Path.Combine(libRoot, "数学", "2026-12"));

                // 预置绝不该入包的敏感文件
                File.WriteAllText(
                    Path.Combine(configDir, "ai-settings.json"),
                    "{\"ApiKey\":\"" + FakeKey + "\"}", Encoding.UTF8);
                File.WriteAllText(
                    Path.Combine(configDir, "ai-answer-cache.json"),
                    "[{\"answer\":\"" + FakeAnswer + "\"}]", Encoding.UTF8);
                File.WriteAllText(
                    Path.Combine(configDir, "thumb-cache", "page1.jpg"), FakeThumb, Encoding.UTF8);
                File.WriteAllText(
                    Path.Combine(configDir, "config.json"),
                    "{\"LibraryRoot\":\"" + libRoot.Replace("\\", "\\\\") + "\"}", Encoding.UTF8);
                File.WriteAllText(
                    Path.Combine(configDir, "rules.json"),
                    "{\"Subjects\":[{\"Name\":\"数学\",\"Keywords\":[\"函数\"]}]}", Encoding.UTF8);
                File.WriteAllText(
                    Path.Combine(libRoot, "数学", "2026-12", "1212_函数.pptx"), "slide", Encoding.UTF8);
                File.WriteAllText(
                    Path.Combine(configDir, "agent.log"),
                    "启动完成 库根=" + libRoot + " 用户目录=C:\\Users\\teacher01\\Desktop" + Environment.NewLine
                    + "请求头 Authorization: Bearer " + FakeKey + Environment.NewLine,
                    Encoding.UTF8);

                string zipPath = Path.Combine(tempDir, "排障包.zip");
                DiagnosticExportResult result = DiagnosticPackageExporter.Export(
                    zipPath,
                    new DiagnosticPackageRequest
                    {
                        LibraryRoot = libRoot,
                        AppVersion = "2.1.6.0",
                        AiProviderType = "自定义直连",
                        UserProfileOverride = @"C:\Users\teacher01"
                    });

                TestAssert.True(result.Success, "排障包导出成功");
                TestAssert.True(File.Exists(zipPath), "排障 ZIP 落盘");

                List<string> entryNames = new List<string>();
                string allText = string.Empty;
                using (FileStream fs = File.OpenRead(zipPath))
                using (var archive = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        entryNames.Add(entry.FullName);
                        using (Stream s = entry.Open())
                        using (var reader = new StreamReader(s, Encoding.UTF8))
                        {
                            allText += reader.ReadToEnd() + "\n";
                        }
                    }
                }

                foreach (string name in entryNames)
                {
                    bool whitelisted = false;
                    foreach (string allowed in DiagnosticPackageExporter.WhitelistEntryNames)
                    {
                        if (string.Equals(name, allowed, StringComparison.Ordinal))
                        {
                            whitelisted = true;
                        }
                    }

                    TestAssert.True(whitelisted, "ZIP 条目在白名单内: " + name);
                }

                TestAssert.True(entryNames.Contains(DiagnosticPackageExporter.SummaryEntryName), "含环境摘要");
                TestAssert.True(entryNames.Contains(DiagnosticPackageExporter.OperationSummaryEntryName), "含操作计数摘要");
                TestAssert.True(entryNames.Contains(DiagnosticPackageExporter.AgentLogEntryName), "含脱敏 agent.log");
                TestAssert.False(entryNames.Contains("ai-settings.json"), "不含 ai-settings.json");
                TestAssert.False(entryNames.Contains("config.json"), "不含 config.json 全文");
                TestAssert.False(entryNames.Contains("ai-answer-cache.json"), "不含 AI 回答缓存");
                TestAssert.False(allText.Contains(FakeKey), "ZIP 内容不含 API Key");
                TestAssert.False(allText.Contains(FakeAnswer), "ZIP 内容不含 AI 回答");
                TestAssert.False(allText.Contains(FakeThumb), "ZIP 内容不含缩略图");
                TestAssert.False(allText.Contains("1212_函数.pptx"), "ZIP 内容不含课件文件名清单");
                TestAssert.False(allText.Contains(libRoot), "日志中课件库根路径已脱敏");
                TestAssert.False(allText.Contains("teacher01"), "日志中用户目录已脱敏");
                TestAssert.True(allText.Contains(DiagnosticPackageExporter.LibraryRootPlaceholder), "库根替换为占位符");
                TestAssert.True(allText.Contains("Bearer <REDACTED>"), "Bearer 令牌已脱敏");
                TestAssert.True(allText.Contains("程序版本: 2.1.6.0"), "摘要含程序版本");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestLogTailLimitAndRedaction()
        {
            string tempDir = CreateTempSubDir("diag_tail");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                string configDir = Path.Combine(libRoot, "_Config");
                Directory.CreateDirectory(configDir);

                var builder = new StringBuilder();
                for (int i = 1; i <= 350; i++)
                {
                    builder.AppendLine("line-" + i + " path=" + libRoot + "\\数学\\a.pptx");
                }

                File.WriteAllText(Path.Combine(configDir, "viewer.log"), builder.ToString(), Encoding.UTF8);

                string zipPath = Path.Combine(tempDir, "diag.zip");
                DiagnosticExportResult result = DiagnosticPackageExporter.Export(
                    zipPath,
                    new DiagnosticPackageRequest { LibraryRoot = libRoot });
                TestAssert.True(result.Success, "仅 viewer.log 时导出成功");

                string viewerText = ReadEntryText(zipPath, DiagnosticPackageExporter.ViewerLogEntryName);
                TestAssert.NotNull(viewerText, "含 viewer.log 条目");
                string[] lines = viewerText.Split(
                    new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                TestAssert.Equal(DiagnosticPackageExporter.MaxLogTailLines, lines.Length, "日志只取尾部 200 行");
                TestAssert.True(lines[0].StartsWith("line-151", StringComparison.Ordinal), "尾部从第 151 行开始");
                TestAssert.True(lines[lines.Length - 1].StartsWith("line-350", StringComparison.Ordinal), "尾部到最后一行");
                TestAssert.False(viewerText.Contains(libRoot), "viewer.log 库根路径已脱敏");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestExportWithoutLogsStillWhitelisted()
        {
            string tempDir = CreateTempSubDir("diag_nolog");
            try
            {
                string libRoot = Path.Combine(tempDir, "Lib");
                Directory.CreateDirectory(Path.Combine(libRoot, "_Config"));

                string zipPath = Path.Combine(tempDir, "diag.zip");
                DiagnosticExportResult result = DiagnosticPackageExporter.Export(
                    zipPath,
                    new DiagnosticPackageRequest { LibraryRoot = libRoot });
                TestAssert.True(result.Success, "无日志文件时导出仍成功");
                TestAssert.Equal(2, result.IncludedEntries.Count, "无日志时只有摘要两条");
                TestAssert.Null(ReadEntryText(zipPath, DiagnosticPackageExporter.AgentLogEntryName), "无 agent.log 条目");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static string ReadEntryText(string zipPath, string entryName)
        {
            using (FileStream fs = File.OpenRead(zipPath))
            using (var archive = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.Equals(entry.FullName, entryName, StringComparison.Ordinal))
                    {
                        using (Stream s = entry.Open())
                        using (var reader = new StreamReader(s, Encoding.UTF8))
                        {
                            return reader.ReadToEnd();
                        }
                    }
                }
            }

            return null;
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
