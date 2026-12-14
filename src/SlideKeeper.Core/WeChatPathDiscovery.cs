// 探测微信 3.x（WeChat Files）与微信 4.0（xwechat_files）真实存在的接收目录并去重
using System;
using System.Collections.Generic;
using System.IO;

namespace SlideKeeper.Core
{
    public static class WeChatPathDiscovery
    {
        public const string MyDocumentMarker = "MyDocument:";
        private const string WeChatFilesFolderName = "WeChat Files";
        private const string XWeChatFilesFolderName = "xwechat_files";

        public static string BuildWeChatIniPath(string appDataPath)
        {
            if (string.IsNullOrWhiteSpace(appDataPath))
            {
                return string.Empty;
            }

            return PathDiscoveryHelper.CombineSegments(
                appDataPath.Trim(),
                "Tencent",
                "WeChat",
                "All Users",
                "config",
                "3ebffe94.ini");
        }

        public static string ParseWeChatIniRoot(string iniContent, string documentsPath)
        {
            if (string.IsNullOrWhiteSpace(iniContent))
            {
                return null;
            }

            int lineBreak = iniContent.IndexOfAny(new[] { '\r', '\n' });
            string firstLine = lineBreak >= 0 ? iniContent.Substring(0, lineBreak) : iniContent;
            firstLine = firstLine.Trim('\0', '\uFEFF', ' ', '\t', '\r', '\n');
            if (firstLine.Length >= 2
                && firstLine[0] == '"'
                && firstLine[firstLine.Length - 1] == '"')
            {
                firstLine = firstLine.Substring(1, firstLine.Length - 2).Trim();
            }

            if (string.IsNullOrWhiteSpace(firstLine))
            {
                return null;
            }

            if (string.Equals(firstLine, MyDocumentMarker, StringComparison.OrdinalIgnoreCase))
            {
                return string.IsNullOrWhiteSpace(documentsPath)
                    ? null
                    : PathDiscoveryHelper.TrimTrailingSeparatorsPreservingRoot(documentsPath);
            }

            return PathDiscoveryHelper.TrimTrailingSeparatorsPreservingRoot(firstLine);
        }

        public static string ReadWeChatIniRoot(string iniFilePath, string documentsPath)
        {
            string content = PathDiscoveryHelper.ReadIniTextTolerant(iniFilePath);
            return ParseWeChatIniRoot(content, documentsPath);
        }

        public static List<string> DiscoverWeChatStorageRoots(string documentsPath)
        {
            string defaultIni = BuildWeChatIniPath(PathDiscoveryHelper.SafeGetSpecialFolder(Environment.SpecialFolder.ApplicationData));
            return DiscoverWeChatStorageRoots(documentsPath, defaultIni);
        }

        public static List<string> DiscoverWeChatStorageRoots(string documentsPath, string iniFilePath)
        {
            var results = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            List<string> v3StorageRoots;
            List<string> v4StorageRoots;
            DiscoverWeChatStorageRootsByVersion(documentsPath, iniFilePath, out v3StorageRoots, out v4StorageRoots);

            for (int i = 0; i < v3StorageRoots.Count; i++)
            {
                if (seen.Add(v3StorageRoots[i]))
                {
                    results.Add(v3StorageRoots[i]);
                }
            }

            for (int i = 0; i < v4StorageRoots.Count; i++)
            {
                if (seen.Add(v4StorageRoots[i]))
                {
                    results.Add(v4StorageRoots[i]);
                }
            }

            return results;
        }

        public static List<string> DiscoverWeChatWatchPaths(string documentsPath, IEnumerable<string> extraPaths = null)
        {
            string defaultIni = BuildWeChatIniPath(PathDiscoveryHelper.SafeGetSpecialFolder(Environment.SpecialFolder.ApplicationData));
            return DiscoverWeChatWatchPaths(documentsPath, defaultIni, extraPaths);
        }

        public static List<string> DiscoverWeChatWatchPaths(
            string documentsPath,
            string iniFilePath,
            IEnumerable<string> extraPaths = null)
        {
            var results = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            List<string> v3StorageRoots;
            List<string> v4StorageRoots;
            DiscoverWeChatStorageRootsByVersion(documentsPath, iniFilePath, out v3StorageRoots, out v4StorageRoots);

            for (int i = 0; i < v3StorageRoots.Count; i++)
            {
                TryDiscoverWeChat3UnderStorageRoot(v3StorageRoots[i], results, seen);
            }

            for (int i = 0; i < v4StorageRoots.Count; i++)
            {
                TryDiscoverWeChat4UnderStorageRoot(v4StorageRoots[i], results, seen);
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
                    if (string.Equals(trimmed, "auto", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    PathDiscoveryHelper.TryAddExistingDirectory(trimmed, results, seen);
                }
            }

            return results;
        }

        private static void DiscoverWeChatStorageRootsByVersion(
            string documentsPath,
            string iniFilePath,
            out List<string> v3StorageRoots,
            out List<string> v4StorageRoots)
        {
            v3StorageRoots = new List<string>();
            v4StorageRoots = new List<string>();

            string iniRoot = ReadWeChatIniRoot(iniFilePath, documentsPath);
            string cleanDocs = string.IsNullOrWhiteSpace(documentsPath)
                ? string.Empty
                : PathDiscoveryHelper.TrimTrailingSeparatorsPreservingRoot(documentsPath);

            // 微信 3.x 候选根顺序：ini 给出的路径 -> 文档目录
            List<string> rootsV3 = BuildOrderedUniqueRoots(iniRoot, cleanDocs);
            var seenV3 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rootsV3.Count; i++)
            {
                AddExistingWeChatStorageRoot(rootsV3[i], WeChatFilesFolderName, v3StorageRoots, seenV3);
            }

            // 微信 4.0 候选根顺序：文档目录 -> ini 给出的根（若不同）
            List<string> rootsV4 = BuildOrderedUniqueRoots(cleanDocs, iniRoot);
            var seenV4 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rootsV4.Count; i++)
            {
                AddExistingWeChatStorageRoot(rootsV4[i], XWeChatFilesFolderName, v4StorageRoots, seenV4);
            }
        }

        private static void AddExistingWeChatStorageRoot(
            string candidateRoot,
            string folderName,
            List<string> results,
            HashSet<string> seen)
        {
            if (string.IsNullOrWhiteSpace(candidateRoot))
            {
                return;
            }

            string combined = PathDiscoveryHelper.CombineSegments(candidateRoot, folderName);
            PathDiscoveryHelper.TryAddExistingDirectory(combined, results, seen);

            // 若配置直接指向 WeChat Files / xwechat_files 目录本身，也纳入存储根（绝不扩大到其父目录）
            if (string.Equals(PathDiscoveryHelper.ExtractLastSegment(candidateRoot), folderName, StringComparison.OrdinalIgnoreCase))
            {
                PathDiscoveryHelper.TryAddExistingDirectory(candidateRoot, results, seen);
            }
        }

        private static List<string> BuildOrderedUniqueRoots(string firstRoot, string secondRoot)
        {
            var roots = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddNormalizedCandidateRoot(firstRoot, roots, seen);
            AddNormalizedCandidateRoot(secondRoot, roots, seen);
            return roots;
        }

        private static void AddNormalizedCandidateRoot(string rawRoot, List<string> roots, HashSet<string> seen)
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

        private static void TryDiscoverWeChat3UnderStorageRoot(string weChatFilesRoot, List<string> results, HashSet<string> seen)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(weChatFilesRoot) || !Directory.Exists(weChatFilesRoot))
                {
                    return;
                }

                foreach (string accountDir in Directory.EnumerateDirectories(weChatFilesRoot, "*", SearchOption.TopDirectoryOnly))
                {
                    string fileStorageFile = Path.Combine(accountDir, "FileStorage", "File");
                    PathDiscoveryHelper.TryAddExistingDirectory(fileStorageFile, results, seen);

                    string fileStorageAttach = Path.Combine(accountDir, "FileStorage", "MsgAttach");
                    PathDiscoveryHelper.TryAddExistingDirectory(fileStorageAttach, results, seen);
                }
            }
            catch
            {
                // 权限不足或目录不可访问时静默跳过，绝不抛出异常
            }
        }

        private static void TryDiscoverWeChat4UnderStorageRoot(string xWeChatFilesRoot, List<string> results, HashSet<string> seen)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(xWeChatFilesRoot) || !Directory.Exists(xWeChatFilesRoot))
                {
                    return;
                }

                foreach (string accountDir in Directory.EnumerateDirectories(xWeChatFilesRoot, "*", SearchOption.TopDirectoryOnly))
                {
                    string msgFileDir = Path.Combine(accountDir, "msg", "file");
                    PathDiscoveryHelper.TryAddExistingDirectory(msgFileDir, results, seen);
                }
            }
            catch
            {
                // 权限不足或目录不可访问时静默跳过，绝不抛出异常
            }
        }
    }
}
