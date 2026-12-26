// 白名单排障 ZIP 导出器：仅打包版本环境摘要、操作记录计数摘要及脱敏后的日志尾部（≤200 行）
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core
{
    public sealed class DiagnosticPackageRequest
    {
        public string LibraryRoot { get; set; }
        public string AppVersion { get; set; }
        public string OsVersion { get; set; }
        public string SkinTheme { get; set; }
        public string ViewerFontScale { get; set; }
        public int? SubjectCount { get; set; }
        public int? TotalSlideCount { get; set; }
        public string AiProviderType { get; set; }
        public string UserProfileOverride { get; set; }
        public DateTime? ExportTime { get; set; }
    }

    public sealed class DiagnosticExportResult
    {
        public bool Success { get; set; }
        public string OutputZipPath { get; set; }
        public string Message { get; set; }
        public List<string> IncludedEntries { get; set; }
    }

    public static class DiagnosticPackageExporter
    {
        public const string SummaryEntryName = "summary.txt";
        public const string OperationSummaryEntryName = "operation-summary.txt";
        public const string AgentLogEntryName = "agent.log";
        public const string ViewerLogEntryName = "viewer.log";
        public const int MaxLogTailLines = 200;

        public const string LibraryRootPlaceholder = "<LIBRARY_ROOT>";
        public const string UserProfilePlaceholder = "<USER_PROFILE>";

        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly char[] PathSeparators = { '\\', '/' };

        private static readonly Regex WindowsUserPathRegex = new Regex(
            @"[A-Za-z]:\\Users\\[^\\/\s\r\n]+",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex UnixHomePathRegex = new Regex(
            @"(?<=^|[\s""'(=:])/home/[^/\s\r\n]+",
            RegexOptions.Compiled);

        private static readonly Regex BearerTokenRegex = new Regex(
            @"Bearer\s+[A-Za-z0-9._\-+/=]+",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static IReadOnlyList<string> WhitelistEntryNames
        {
            get
            {
                return new[]
                {
                    SummaryEntryName,
                    OperationSummaryEntryName,
                    AgentLogEntryName,
                    ViewerLogEntryName
                };
            }
        }

        public static DiagnosticExportResult Export(string outputZipPath, DiagnosticPackageRequest request)
        {
            if (string.IsNullOrWhiteSpace(outputZipPath))
            {
                return new DiagnosticExportResult
                {
                    Success = false,
                    OutputZipPath = string.Empty,
                    Message = "导出路径不能为空。",
                    IncludedEntries = new List<string>()
                };
            }

            string targetZipPath = outputZipPath.Trim();
            string tmpZipPath = targetZipPath + ".tmp";

            try
            {
                string parentDir = Path.GetDirectoryName(targetZipPath);
                if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
                {
                    Directory.CreateDirectory(parentDir);
                }

                DiagnosticPackageRequest req = request ?? new DiagnosticPackageRequest();
                string libraryRoot = string.IsNullOrWhiteSpace(req.LibraryRoot) ? string.Empty : req.LibraryRoot.Trim();
                string configDir = string.IsNullOrEmpty(libraryRoot)
                    ? string.Empty
                    : Path.Combine(libraryRoot, LibraryIndexManager.ConfigFolderName);

                AppConfig readOnlyAppConfig = TryLoadAppConfigReadOnly(configDir);
                RulesConfig readOnlyRulesConfig = TryLoadRulesConfigReadOnly(configDir);

                string appVersion = !string.IsNullOrWhiteSpace(req.AppVersion)
                    ? req.AppVersion.Trim()
                    : ResolveDefaultAppVersion();
                string osVersion = !string.IsNullOrWhiteSpace(req.OsVersion)
                    ? req.OsVersion.Trim()
                    : ResolveDefaultOsVersion();
                string skinTheme = !string.IsNullOrWhiteSpace(req.SkinTheme)
                    ? AppConfig.NormalizeSkinTheme(req.SkinTheme)
                    : AppConfig.NormalizeSkinTheme(readOnlyAppConfig != null ? readOnlyAppConfig.SkinTheme : null);
                string fontScale = !string.IsNullOrWhiteSpace(req.ViewerFontScale)
                    ? AppConfig.NormalizeViewerFontScale(req.ViewerFontScale)
                    : AppConfig.NormalizeViewerFontScale(readOnlyAppConfig != null ? readOnlyAppConfig.ViewerFontScale : null);
                int subjectCount = req.SubjectCount.HasValue
                    ? Math.Max(0, req.SubjectCount.Value)
                    : ResolveSubjectCount(readOnlyRulesConfig);
                int totalSlideCount = req.TotalSlideCount.HasValue
                    ? Math.Max(0, req.TotalSlideCount.Value)
                    : ResolveTotalSlideCount(libraryRoot, readOnlyAppConfig);
                string aiProviderType = !string.IsNullOrWhiteSpace(req.AiProviderType)
                    ? req.AiProviderType.Trim()
                    : "未知";
                DateTime exportTime = req.ExportTime ?? DateTime.Now;

                List<PathReplacement> pathReplacements = BuildPathReplacements(libraryRoot, req.UserProfileOverride);

                string agentLogPath = string.IsNullOrEmpty(configDir) ? string.Empty : Path.Combine(configDir, AgentLogEntryName);
                string viewerLogPath = string.IsNullOrEmpty(configDir) ? string.Empty : Path.Combine(configDir, ViewerLogEntryName);

                bool hasAgentLog = !string.IsNullOrEmpty(agentLogPath) && File.Exists(agentLogPath);
                bool hasViewerLog = !string.IsNullOrEmpty(viewerLogPath) && File.Exists(viewerLogPath);

                List<string> agentTail = hasAgentLog
                    ? SanitizeLines(ReadTailLines(agentLogPath, MaxLogTailLines), pathReplacements)
                    : new List<string>();
                List<string> viewerTail = hasViewerLog
                    ? SanitizeLines(ReadTailLines(viewerLogPath, MaxLogTailLines), pathReplacements)
                    : new List<string>();

                string summaryText = BuildEnvironmentSummaryText(
                    appVersion,
                    osVersion,
                    skinTheme,
                    fontScale,
                    subjectCount,
                    totalSlideCount,
                    aiProviderType,
                    exportTime,
                    hasAgentLog,
                    agentTail.Count,
                    hasViewerLog,
                    viewerTail.Count);

                string operationSummaryText = BuildOperationSummaryText(libraryRoot);
                var included = new List<string>();

                JsonFileHelper.TryDeleteQuietly(tmpZipPath);
                using (var fs = new FileStream(tmpZipPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    using (var archive = new ZipArchive(fs, ZipArchiveMode.Create, true, Utf8NoBom))
                    {
                        WriteTextEntry(archive, SummaryEntryName, summaryText);
                        included.Add(SummaryEntryName);

                        WriteTextEntry(archive, OperationSummaryEntryName, operationSummaryText);
                        included.Add(OperationSummaryEntryName);

                        if (hasAgentLog)
                        {
                            WriteTextEntry(archive, AgentLogEntryName, string.Join(Environment.NewLine, agentTail));
                            included.Add(AgentLogEntryName);
                        }

                        if (hasViewerLog)
                        {
                            WriteTextEntry(archive, ViewerLogEntryName, string.Join(Environment.NewLine, viewerTail));
                            included.Add(ViewerLogEntryName);
                        }
                    }

                    fs.Flush(true);
                }

                JsonFileHelper.ReplaceOrMoveTempFile(tmpZipPath, targetZipPath);

                return new DiagnosticExportResult
                {
                    Success = true,
                    OutputZipPath = targetZipPath,
                    Message = "已导出排障包：" + Path.GetFileName(targetZipPath),
                    IncludedEntries = included
                };
            }
            catch (Exception ex)
            {
                JsonFileHelper.TryDeleteQuietly(tmpZipPath);
                return new DiagnosticExportResult
                {
                    Success = false,
                    OutputZipPath = targetZipPath,
                    Message = "导出排障包失败：" + ex.Message,
                    IncludedEntries = new List<string>()
                };
            }
        }

        internal static List<string> ReadTailLines(string filePath, int maxLines)
        {
            var tail = new Queue<string>(Math.Max(1, maxLines));
            if (string.IsNullOrWhiteSpace(filePath) || maxLines <= 0 || !File.Exists(filePath))
            {
                return new List<string>();
            }

            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(fs, Encoding.UTF8, true))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (tail.Count == maxLines)
                    {
                        tail.Dequeue();
                    }

                    tail.Enqueue(line);
                }
            }

            return new List<string>(tail);
        }

        internal static string SanitizeLogLine(string line, string libraryRoot, string userProfileOverride = null)
        {
            List<PathReplacement> replacements = BuildPathReplacements(libraryRoot, userProfileOverride);
            return SanitizeLine(line, replacements);
        }

        private static List<string> SanitizeLines(IList<string> lines, List<PathReplacement> replacements)
        {
            var result = new List<string>(lines != null ? lines.Count : 0);
            if (lines == null)
            {
                return result;
            }

            for (int i = 0; i < lines.Count; i++)
            {
                result.Add(SanitizeLine(lines[i], replacements));
            }

            return result;
        }

        private static string SanitizeLine(string line, List<PathReplacement> replacements)
        {
            if (string.IsNullOrEmpty(line))
            {
                return string.Empty;
            }

            string current = line;
            if (replacements != null)
            {
                for (int i = 0; i < replacements.Count; i++)
                {
                    current = ReplaceOrdinalIgnoreCase(current, replacements[i].SourcePath, replacements[i].Placeholder);
                }
            }

            current = WindowsUserPathRegex.Replace(current, UserProfilePlaceholder);
            current = UnixHomePathRegex.Replace(current, UserProfilePlaceholder);
            current = BearerTokenRegex.Replace(current, "Bearer <REDACTED>");
            return current;
        }

        private static List<PathReplacement> BuildPathReplacements(string libraryRoot, string userProfileOverride)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // 先加课件库根路径（若与用户目录同长或位于其内，最长优先匹配将先命中库根）
            AddPathVariants(map, libraryRoot, LibraryRootPlaceholder);
            TryAddFullPathVariants(map, libraryRoot, LibraryRootPlaceholder);

            var profileRoots = new List<string>();
            CollectNonEmpty(profileRoots, userProfileOverride);
            CollectNonEmpty(profileRoots, SafeGetSpecialFolder(Environment.SpecialFolder.UserProfile));
            CollectNonEmpty(profileRoots, SafeGetEnvVar("USERPROFILE"));
            CollectNonEmpty(profileRoots, SafeGetEnvVar("HOME"));

            for (int i = 0; i < profileRoots.Count; i++)
            {
                AddPathVariants(map, profileRoots[i], UserProfilePlaceholder);
                TryAddFullPathVariants(map, profileRoots[i], UserProfilePlaceholder);
            }

            // 若桌面/文档/AppData 被重定向到 UserProfile 之外，也一并脱敏
            AddSpecialFolderIfOutsideProfiles(map, profileRoots, Environment.SpecialFolder.DesktopDirectory, "<USER_DESKTOP>");
            AddSpecialFolderIfOutsideProfiles(map, profileRoots, Environment.SpecialFolder.Personal, "<USER_DOCUMENTS>");
            AddSpecialFolderIfOutsideProfiles(map, profileRoots, Environment.SpecialFolder.ApplicationData, "<USER_APPDATA>");
            AddSpecialFolderIfOutsideProfiles(map, profileRoots, Environment.SpecialFolder.LocalApplicationData, "<USER_LOCALAPPDATA>");

            var list = new List<PathReplacement>(map.Count);
            foreach (KeyValuePair<string, string> kv in map)
            {
                list.Add(new PathReplacement(kv.Key, kv.Value));
            }

            list.Sort((a, b) =>
            {
                int lenCmp = b.SourcePath.Length.CompareTo(a.SourcePath.Length);
                if (lenCmp != 0)
                {
                    return lenCmp;
                }

                return string.CompareOrdinal(a.SourcePath, b.SourcePath);
            });

            return list;
        }

        private static void AddSpecialFolderIfOutsideProfiles(
            Dictionary<string, string> map,
            List<string> profileRoots,
            Environment.SpecialFolder folder,
            string placeholder)
        {
            string folderPath = SafeGetSpecialFolder(folder);
            string trimmed = TrimTrailingSeparators(folderPath);
            if (IsTooShortOrRoot(trimmed))
            {
                return;
            }

            for (int i = 0; i < profileRoots.Count; i++)
            {
                string prof = TrimTrailingSeparators(profileRoots[i]);
                if (IsTooShortOrRoot(prof))
                {
                    continue;
                }

                if (string.Equals(trimmed, prof, StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith(prof + "\\", StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith(prof + "/", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            AddPathVariants(map, trimmed, placeholder);
        }

        private static void TryAddFullPathVariants(Dictionary<string, string> map, string rawPath, string placeholder)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return;
            }

            try
            {
                string full = Path.GetFullPath(rawPath.Trim());
                AddPathVariants(map, full, placeholder);
            }
            catch
            {
                // 非法或虚拟跨平台路径忽略 GetFullPath
            }
        }

        private static void AddPathVariants(Dictionary<string, string> map, string rawPath, string placeholder)
        {
            string trimmed = TrimTrailingSeparators(rawPath);
            if (IsTooShortOrRoot(trimmed))
            {
                return;
            }

            AddMappingIfAbsent(map, trimmed, placeholder);
            AddMappingIfAbsent(map, trimmed.Replace('/', '\\'), placeholder);
            AddMappingIfAbsent(map, trimmed.Replace('\\', '/'), placeholder);
        }

        private static void AddMappingIfAbsent(Dictionary<string, string> map, string key, string placeholder)
        {
            if (!IsTooShortOrRoot(key) && !map.ContainsKey(key))
            {
                map[key] = placeholder;
            }
        }

        private static string TrimTrailingSeparators(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            return path.Trim().TrimEnd(PathSeparators);
        }

        private static bool IsTooShortOrRoot(string trimmedPath)
        {
            if (string.IsNullOrWhiteSpace(trimmedPath) || trimmedPath.Length <= 3)
            {
                return true;
            }

            try
            {
                string root = TrimTrailingSeparators(Path.GetPathRoot(trimmedPath));
                if (!string.IsNullOrEmpty(root)
                    && string.Equals(trimmedPath, root, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            catch
            {
                // 忽略跨平台根判断异常
            }

            return false;
        }

        private static void CollectNonEmpty(List<string> list, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                list.Add(value.Trim());
            }
        }

        private static string SafeGetSpecialFolder(Environment.SpecialFolder folder)
        {
            try
            {
                return Environment.GetFolderPath(folder);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string SafeGetEnvVar(string name)
        {
            try
            {
                return Environment.GetEnvironmentVariable(name);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string ReplaceOrdinalIgnoreCase(string input, string oldValue, string newValue)
        {
            if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(oldValue))
            {
                return input;
            }

            int index = input.IndexOf(oldValue, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return input;
            }

            var sb = new StringBuilder(input.Length);
            int pos = 0;
            while (index >= 0)
            {
                sb.Append(input, pos, index - pos);
                sb.Append(newValue);
                pos = index + oldValue.Length;
                index = input.IndexOf(oldValue, pos, StringComparison.OrdinalIgnoreCase);
            }

            sb.Append(input, pos, input.Length - pos);
            return sb.ToString();
        }

        private static AppConfig TryLoadAppConfigReadOnly(string configDir)
        {
            if (string.IsNullOrWhiteSpace(configDir))
            {
                return null;
            }

            string path = Path.Combine(configDir, ConfigManager.ConfigFileName);
            AppConfig config;
            return JsonFileHelper.TryReadJson(path, out config) ? config : null;
        }

        private static RulesConfig TryLoadRulesConfigReadOnly(string configDir)
        {
            if (string.IsNullOrWhiteSpace(configDir))
            {
                return null;
            }

            string path = Path.Combine(configDir, "rules.json");
            RulesConfig rules;
            return JsonFileHelper.TryReadJson(path, out rules) ? rules : null;
        }

        private static int ResolveSubjectCount(RulesConfig rulesConfig)
        {
            if (rulesConfig != null && rulesConfig.Subjects != null)
            {
                int count = 0;
                for (int i = 0; i < rulesConfig.Subjects.Count; i++)
                {
                    if (rulesConfig.Subjects[i] != null && !string.IsNullOrWhiteSpace(rulesConfig.Subjects[i].Name))
                    {
                        count++;
                    }
                }

                return count;
            }

            return 0;
        }

        private static int ResolveTotalSlideCount(string libraryRoot, AppConfig appConfig)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) || !Directory.Exists(libraryRoot))
            {
                return 0;
            }

            List<SlideItem> indexed = LibraryIndexManager.TryLoadSlideItems(libraryRoot, appConfig);
            if (indexed != null)
            {
                return indexed.Count;
            }

            // 索引不可用时只读统计两层学科\yyyy-MM 内白名单课件总数，绝不收集文件名
            AppConfig effective = appConfig ?? new AppConfig();
            int count = 0;
            try
            {
                string[] subjectDirs = Directory.GetDirectories(libraryRoot);
                for (int i = 0; i < subjectDirs.Length; i++)
                {
                    string subjectDir = subjectDirs[i];
                    string subjectName = Path.GetFileName(subjectDir);
                    if (string.IsNullOrWhiteSpace(subjectName)
                        || subjectName.StartsWith("_", StringComparison.Ordinal)
                        || string.Equals(subjectName, LibraryIndexManager.ConfigFolderName, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string[] monthDirs = Directory.GetDirectories(subjectDir);
                    for (int m = 0; m < monthDirs.Length; m++)
                    {
                        string monthName = Path.GetFileName(monthDirs[m]);
                        if (!IsYearMonthFolder(monthName))
                        {
                            continue;
                        }

                        string[] files = Directory.GetFiles(monthDirs[m]);
                        for (int f = 0; f < files.Length; f++)
                        {
                            if (LibraryIndexManager.IsWhitelistedSlideFile(Path.GetFileName(files[f]), effective))
                            {
                                count++;
                            }
                        }
                    }
                }
            }
            catch
            {
                return count;
            }

            return count;
        }

        private static bool IsYearMonthFolder(string folderName)
        {
            if (string.IsNullOrWhiteSpace(folderName) || folderName.Length != 7 || folderName[4] != '-')
            {
                return false;
            }

            for (int i = 0; i < 7; i++)
            {
                if (i == 4)
                {
                    continue;
                }

                if (folderName[i] < '0' || folderName[i] > '9')
                {
                    return false;
                }
            }

            return true;
        }

        private static string ResolveDefaultAppVersion()
        {
            try
            {
                Assembly assembly = Assembly.GetEntryAssembly() ?? typeof(DiagnosticPackageExporter).Assembly;
                Version version = assembly.GetName().Version;
                return version != null ? version.ToString() : "0.0.0.0";
            }
            catch
            {
                return "0.0.0.0";
            }
        }

        private static string ResolveDefaultOsVersion()
        {
            try
            {
                return Environment.OSVersion.VersionString
                    + (Environment.Is64BitOperatingSystem ? " (64-bit)" : " (32-bit)");
            }
            catch
            {
                return "Unknown";
            }
        }

        private static string BuildEnvironmentSummaryText(
            string appVersion,
            string osVersion,
            string skinTheme,
            string fontScale,
            int subjectCount,
            int totalSlideCount,
            string aiProviderType,
            DateTime exportTime,
            bool hasAgentLog,
            int agentLineCount,
            bool hasViewerLog,
            int viewerLineCount)
        {
            var sb = new StringBuilder();
            sb.AppendLine("SlideKeeper 排障环境摘要（白名单导出，不含密钥、规则原文与课件清单）");
            sb.AppendLine("============================================================");
            sb.AppendLine("程序版本: " + appVersion);
            sb.AppendLine("OS 版本: " + osVersion);
            sb.AppendLine("界面皮肤: " + skinTheme);
            sb.AppendLine("字号档位: " + fontScale);
            sb.AppendLine("学科数量: " + subjectCount.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("课件总数: " + totalSlideCount.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("AI 服务商类型: " + aiProviderType);
            sb.AppendLine("导出时间: " + exportTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            sb.AppendLine("agent.log 尾部行数: " + (hasAgentLog ? agentLineCount.ToString(CultureInfo.InvariantCulture) : "无文件"));
            sb.AppendLine("viewer.log 尾部行数: " + (hasViewerLog ? viewerLineCount.ToString(CultureInfo.InvariantCulture) : "无文件"));
            return sb.ToString();
        }

        private static string BuildOperationSummaryText(string libraryRoot)
        {
            List<OperationLogEntry> entries = OperationLogManager.LoadEntries(libraryRoot);
            int total = entries.Count;
            int moveCount = 0;
            int dedupeRecycleCount = 0;
            int activeDedupeRecycleCount = 0;
            int expiredDedupeRecycleCount = 0;
            int otherCount = 0;
            string latestTimestamp = "无";

            for (int i = 0; i < entries.Count; i++)
            {
                OperationLogEntry entry = entries[i];
                if (entry == null)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(entry.Timestamp))
                {
                    latestTimestamp = entry.Timestamp.Trim();
                }

                if (string.Equals(entry.Action, OperationLogEntry.ActionMove, StringComparison.OrdinalIgnoreCase))
                {
                    moveCount++;
                }
                else if (string.Equals(entry.Action, OperationLogEntry.ActionDedupeRecycle, StringComparison.OrdinalIgnoreCase))
                {
                    dedupeRecycleCount++;
                    if (entry.IsExpired)
                    {
                        expiredDedupeRecycleCount++;
                    }
                    else
                    {
                        activeDedupeRecycleCount++;
                    }
                }
                else
                {
                    otherCount++;
                }
            }

            var sb = new StringBuilder();
            sb.AppendLine("SlideKeeper 操作记录计数摘要（仅统计计数，不含任何文件名与路径清单）");
            sb.AppendLine("================================================================");
            sb.AppendLine("总记录数: " + total.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("归档移动 (Move): " + moveCount.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("判重回收 (DedupeRecycle): " + dedupeRecycleCount.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("可撤销判重回收: " + activeDedupeRecycleCount.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("已过期判重回收: " + expiredDedupeRecycleCount.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("其他动作记录: " + otherCount.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("最近记录时间: " + latestTimestamp);
            return sb.ToString();
        }

        private static void WriteTextEntry(ZipArchive archive, string entryName, string content)
        {
            ZipArchiveEntry entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
            using (Stream entryStream = entry.Open())
            using (var writer = new StreamWriter(entryStream, Utf8NoBom))
            {
                writer.Write(content ?? string.Empty);
            }
        }

        private sealed class PathReplacement
        {
            public PathReplacement(string sourcePath, string placeholder)
            {
                SourcePath = sourcePath;
                Placeholder = placeholder;
            }

            public string SourcePath { get; private set; }
            public string Placeholder { get; private set; }
        }
    }
}
