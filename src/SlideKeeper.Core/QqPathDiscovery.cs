// 探测老版 QQ 与 QQNT 的真实存在接收目录（UserDataInfo.ini -> 文档目录 -> 各固定盘根回落）并合并额外自定义监听路径
using System;
using System.Collections.Generic;
using System.IO;

namespace SlideKeeper.Core
{
    public static class QqPathDiscovery
    {
        private const string TencentFilesFolderName = "Tencent Files";

        public static string BuildUserDataInfoIniPath(string publicRootPath)
        {
            if (string.IsNullOrWhiteSpace(publicRootPath))
            {
                return string.Empty;
            }

            return PathDiscoveryHelper.CombineSegments(
                publicRootPath.Trim(),
                "Documents",
                "Tencent",
                "QQ",
                "UserDataInfo.ini");
        }

        public static List<string> ParseUserDataInfoIni(string iniContent)
        {
            var results = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (string.IsNullOrWhiteSpace(iniContent))
            {
                return results;
            }

            string[] lines = iniContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim('\0', '\uFEFF', ' ', '\t');
                if (string.IsNullOrWhiteSpace(line)
                    || line.StartsWith("[", StringComparison.Ordinal)
                    || line.StartsWith(";", StringComparison.Ordinal)
                    || line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                int eqIndex = line.IndexOf('=');
                string candidate = eqIndex >= 0 ? line.Substring(eqIndex + 1).Trim() : line;
                if (candidate.Length >= 2 && candidate[0] == '"' && candidate[candidate.Length - 1] == '"')
                {
                    candidate = candidate.Substring(1, candidate.Length - 2).Trim();
                }

                if (!PathDiscoveryHelper.IsAbsolutePath(candidate))
                {
                    continue;
                }

                string normalized = PathDiscoveryHelper.TrimTrailingSeparatorsPreservingRoot(candidate);
                string lastSegment = PathDiscoveryHelper.ExtractLastSegment(normalized);
                if (!string.Equals(lastSegment, TencentFilesFolderName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (seen.Add(normalized))
                {
                    results.Add(normalized);
                }
            }

            return results;
        }

        public static List<string> ReadUserDataInfoIniPaths(string iniFilePath)
        {
            string content = PathDiscoveryHelper.ReadIniTextTolerant(iniFilePath);
            return ParseUserDataInfoIni(content);
        }

        public static List<string> DiscoverQqStorageRoots(string documentsPath)
        {
            List<string> iniCandidates = BuildDefaultUserDataInfoIniCandidates();
            List<string> fixedDrives = PathDiscoveryHelper.GetFixedReadyDriveRoots();
            return DiscoverQqStorageRootsCore(documentsPath, iniCandidates, fixedDrives);
        }

        public static List<string> DiscoverQqStorageRoots(
            string documentsPath,
            string userDataInfoIniPath,
            IEnumerable<string> fixedDriveRoots)
        {
            var iniCandidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(userDataInfoIniPath))
            {
                iniCandidates.Add(userDataInfoIniPath.Trim());
            }

            return DiscoverQqStorageRootsCore(documentsPath, iniCandidates, fixedDriveRoots);
        }

        public static List<string> DiscoverQqWatchPaths(string documentsPath, IEnumerable<string> extraPaths = null)
        {
            List<string> iniCandidates = BuildDefaultUserDataInfoIniCandidates();
            List<string> fixedDrives = PathDiscoveryHelper.GetFixedReadyDriveRoots();
            return DiscoverQqWatchPathsCore(documentsPath, extraPaths, iniCandidates, fixedDrives);
        }

        public static List<string> DiscoverQqWatchPaths(
            string documentsPath,
            IEnumerable<string> extraPaths,
            string userDataInfoIniPath,
            IEnumerable<string> fixedDriveRoots)
        {
            var iniCandidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(userDataInfoIniPath))
            {
                iniCandidates.Add(userDataInfoIniPath.Trim());
            }

            return DiscoverQqWatchPathsCore(documentsPath, extraPaths, iniCandidates, fixedDriveRoots);
        }

        private static List<string> DiscoverQqStorageRootsCore(
            string documentsPath,
            IEnumerable<string> iniFilePaths,
            IEnumerable<string> fixedDriveRoots)
        {
            var candidateTencentRoots = new List<string>();
            var seenTencentRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. UserDataInfo.ini 给出的路径
            if (iniFilePaths != null)
            {
                foreach (string iniPath in iniFilePaths)
                {
                    List<string> parsedPaths = ReadUserDataInfoIniPaths(iniPath);
                    for (int i = 0; i < parsedPaths.Count; i++)
                    {
                        AddTencentRootCandidate(parsedPaths[i], candidateTencentRoots, seenTencentRoots);
                    }
                }
            }

            // 2. 文档目录 \Tencent Files
            if (!string.IsNullOrWhiteSpace(documentsPath))
            {
                string docTencentRoot = PathDiscoveryHelper.CombineSegments(documentsPath, TencentFilesFolderName);
                AddTencentRootCandidate(docTencentRoot, candidateTencentRoots, seenTencentRoots);
            }

            // 3. 各固定盘根 \Tencent Files
            if (fixedDriveRoots != null)
            {
                foreach (string driveRoot in fixedDriveRoots)
                {
                    if (string.IsNullOrWhiteSpace(driveRoot))
                    {
                        continue;
                    }

                    string driveTencentRoot = PathDiscoveryHelper.CombineSegments(driveRoot, TencentFilesFolderName);
                    AddTencentRootCandidate(driveTencentRoot, candidateTencentRoots, seenTencentRoots);
                }
            }

            var existingRoots = new List<string>();
            var seenExisting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < candidateTencentRoots.Count; i++)
            {
                PathDiscoveryHelper.TryAddExistingDirectory(candidateTencentRoots[i], existingRoots, seenExisting);
            }

            return existingRoots;
        }

        private static List<string> DiscoverQqWatchPathsCore(
            string documentsPath,
            IEnumerable<string> extraPaths,
            IEnumerable<string> iniFilePaths,
            IEnumerable<string> fixedDriveRoots)
        {
            var results = new List<string>();
            var seenWatchDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> existingTencentRoots = DiscoverQqStorageRootsCore(documentsPath, iniFilePaths, fixedDriveRoots);

            for (int i = 0; i < existingTencentRoots.Count; i++)
            {
                TryDiscoverUnderTencentRoot(existingTencentRoots[i], results, seenWatchDirs);
            }

            if (extraPaths != null)
            {
                foreach (string rawPath in extraPaths)
                {
                    if (string.IsNullOrWhiteSpace(rawPath))
                    {
                        continue;
                    }

                    string trimmed = rawPath.Trim();
                    // "auto" 字面量由上层调用方解析，此处不作路径处理
                    if (string.Equals(trimmed, "auto", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    PathDiscoveryHelper.TryAddExistingDirectory(trimmed, results, seenWatchDirs);
                }
            }

            return results;
        }

        private static List<string> BuildDefaultUserDataInfoIniCandidates()
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string publicRoot = PathDiscoveryHelper.SafeGetEnvironmentVariable("PUBLIC");
            if (!string.IsNullOrWhiteSpace(publicRoot))
            {
                string path = BuildUserDataInfoIniPath(publicRoot);
                if (!string.IsNullOrWhiteSpace(path) && seen.Add(path))
                {
                    list.Add(path);
                }
            }

            string commonDocs = PathDiscoveryHelper.SafeGetSpecialFolder(Environment.SpecialFolder.CommonDocuments);
            if (!string.IsNullOrWhiteSpace(commonDocs))
            {
                string path = PathDiscoveryHelper.CombineSegments(commonDocs, "Tencent", "QQ", "UserDataInfo.ini");
                if (!string.IsNullOrWhiteSpace(path) && seen.Add(path))
                {
                    list.Add(path);
                }
            }

            return list;
        }

        private static void AddTencentRootCandidate(string rawRoot, List<string> roots, HashSet<string> seen)
        {
            if (string.IsNullOrWhiteSpace(rawRoot))
            {
                return;
            }

            string normalized = PathDiscoveryHelper.TrimTrailingSeparatorsPreservingRoot(rawRoot);
            if (!string.IsNullOrWhiteSpace(normalized) && seen.Add(normalized))
            {
                roots.Add(normalized);
            }
        }

        private static void TryDiscoverUnderTencentRoot(string tencentRoot, List<string> results, HashSet<string> seen)
        {
            try
            {
                if (!Directory.Exists(tencentRoot))
                {
                    return;
                }

                foreach (string accountDir in Directory.EnumerateDirectories(tencentRoot, "*", SearchOption.TopDirectoryOnly))
                {
                    // 老版 QQ 接收目录
                    string legacyRecv = Path.Combine(accountDir, "FileRecv");
                    PathDiscoveryHelper.TryAddExistingDirectory(legacyRecv, results, seen);

                    // QQNT 9.x 接收目录
                    string ntRecv = Path.Combine(accountDir, "nt_qq", "nt_data", "File", "Recv");
                    PathDiscoveryHelper.TryAddExistingDirectory(ntRecv, results, seen);
                }
            }
            catch
            {
                // 权限不足或目录不可访问时静默跳过，绝不抛出异常
            }
        }
    }
}
