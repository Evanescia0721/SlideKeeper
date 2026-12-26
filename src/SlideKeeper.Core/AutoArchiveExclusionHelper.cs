// 提供投递目录与全盘扫描共用的目录路径规范化、黑名单目录名校验及排除子树判定逻辑
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core
{
    public static class AutoArchiveExclusionHelper
    {
        private static readonly char[] PathSeparators = { '\\', '/' };

        private static readonly string[] BlacklistedDirectoryNameList =
        {
            "$RECYCLE.BIN",
            "System Volume Information",
            "Windows",
            "Program Files",
            "Program Files (x86)",
            "ProgramData",
            "Recovery",
            "WeChat Files",
            "xwechat_files",
            "Tencent Files"
        };

        private static readonly HashSet<string> BlacklistedDirectoryNames = new HashSet<string>(
            BlacklistedDirectoryNameList,
            StringComparer.OrdinalIgnoreCase);

        public static string GetBlacklistedDirectoryNamesSummary()
        {
            return string.Join(", ", BlacklistedDirectoryNameList);
        }

        public static bool IsBlacklistedDirectoryName(string dirPath)
        {
            string dirName = ExtractDirectoryName(dirPath);
            if (string.IsNullOrEmpty(dirName))
            {
                return false;
            }

            return IsBlacklistedSegmentName(dirName);
        }

        public static bool HasBlacklistedDirectorySegment(string dirPath)
        {
            string normalized = NormalizeDirectoryPath(dirPath);
            if (string.IsNullOrEmpty(normalized) || IsWindowsDriveRootOnly(normalized) || normalized == "/")
            {
                return false;
            }

            string remainder = normalized;
            if (remainder.Length >= 2 && IsAsciiLetter(remainder[0]) && remainder[1] == ':')
            {
                remainder = remainder.Substring(2);
            }
            else if (remainder.StartsWith(@"\\", StringComparison.Ordinal))
            {
                // UNC 路径跳过 \\server\share 前缀，仅检查后续目录段
                string uncBody = remainder.Substring(2);
                string[] uncParts = uncBody.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 2; i < uncParts.Length; i++)
                {
                    if (IsBlacklistedSegmentName(uncParts[i]))
                    {
                        return true;
                    }
                }

                return false;
            }

            string[] segments = remainder.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < segments.Length; i++)
            {
                if (IsBlacklistedSegmentName(segments[i]))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool ShouldEnterDirectoryAttributes(FileAttributes attributes)
        {
            const FileAttributes blockedAttributes =
                FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System;
            return (attributes & blockedAttributes) == 0;
        }

        public static List<string> NormalizeExclusionList(IEnumerable<string> rawExclusions)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (rawExclusions == null)
            {
                return list;
            }

            foreach (string raw in rawExclusions)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                string normalized = NormalizeDirectoryPath(raw);
                if (!string.IsNullOrEmpty(normalized) && seen.Add(normalized))
                {
                    list.Add(normalized);
                }
            }

            return list;
        }

        public static bool IsExcludedDirectory(string candidateDir, IReadOnlyList<string> excludedDirs)
        {
            if (string.IsNullOrWhiteSpace(candidateDir) || excludedDirs == null || excludedDirs.Count == 0)
            {
                return false;
            }

            string normalizedCandidate = NormalizeDirectoryPath(candidateDir);
            if (string.IsNullOrEmpty(normalizedCandidate))
            {
                return false;
            }

            for (int i = 0; i < excludedDirs.Count; i++)
            {
                if (IsPathEqualOrSubtree(normalizedCandidate, excludedDirs[i]))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsPathEqualOrSubtree(string candidateDir, string excludedRoot)
        {
            string normCandidate = NormalizeDirectoryPath(candidateDir);
            string normExcluded = NormalizeDirectoryPath(excludedRoot);
            if (string.IsNullOrEmpty(normCandidate) || string.IsNullOrEmpty(normExcluded))
            {
                return false;
            }

            string cmpCandidate = normCandidate.Replace('/', '\\');
            string cmpExcluded = normExcluded.Replace('/', '\\');

            if (string.Equals(cmpCandidate, cmpExcluded, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string prefix = cmpExcluded.EndsWith("\\", StringComparison.Ordinal)
                ? cmpExcluded
                : cmpExcluded + "\\";
            return cmpCandidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        public static string ExtractDirectoryName(string dirPath)
        {
            string normalized = NormalizeDirectoryPath(dirPath);
            if (string.IsNullOrEmpty(normalized) || IsWindowsDriveRootOnly(normalized) || normalized == "/")
            {
                return string.Empty;
            }

            int lastSep = normalized.LastIndexOfAny(PathSeparators);
            return lastSep >= 0 ? normalized.Substring(lastSep + 1) : normalized;
        }

        public static string NormalizeDirectoryPath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return string.Empty;
            }

            string trimmed = rawPath.Trim();
            if (IsWindowsDriveOrUncPath(trimmed))
            {
                return NormalizeWindowsStylePath(trimmed);
            }

            try
            {
                string fullPath = Path.GetFullPath(trimmed);
                if (fullPath.Length > 1 && !IsWindowsDriveRootOnly(fullPath))
                {
                    fullPath = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                }

                return fullPath;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static List<string> BuildAutoArchiveExcludedSubtrees(
            string libraryRoot,
            string appDirectory,
            string documentsPath,
            IEnumerable<WatchPathEntry> watchPaths,
            IEnumerable<string> extraExcludedDirs = null)
        {
            var raw = new List<string>();
            if (!string.IsNullOrWhiteSpace(libraryRoot))
            {
                raw.Add(libraryRoot);
            }

            if (!string.IsNullOrWhiteSpace(appDirectory))
            {
                raw.Add(appDirectory);
            }

            try
            {
                string docs = string.IsNullOrWhiteSpace(documentsPath)
                    ? PathDiscoveryHelper.SafeGetSpecialFolder(Environment.SpecialFolder.MyDocuments)
                    : documentsPath;

                AddNonDriveRootPaths(raw, QqPathDiscovery.DiscoverQqStorageRoots(docs));
                AddNonDriveRootPaths(raw, WeChatPathDiscovery.DiscoverWeChatStorageRoots(docs));
            }
            catch
            {
                // 微信/QQ 探测失败时保留基础排除名单，不阻断调用方
            }

            if (watchPaths != null)
            {
                foreach (WatchPathEntry entry in watchPaths)
                {
                    if (entry == null || string.IsNullOrWhiteSpace(entry.Path))
                    {
                        continue;
                    }

                    string trimmed = entry.Path.Trim();
                    if (string.Equals(trimmed, "auto", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    AddNonDriveRootPath(raw, trimmed);
                }
            }

            AddNonDriveRootPaths(raw, extraExcludedDirs);
            return NormalizeExclusionList(raw);
        }

        public static bool IsExcludedAutoArchiveFolder(
            string candidatePath,
            IReadOnlyList<string> excludedSubtrees,
            out string reason)
        {
            reason = string.Empty;
            if (string.IsNullOrWhiteSpace(candidatePath))
            {
                reason = "请选择有效的文件夹路径";
                return true;
            }

            string normalized = NormalizeDirectoryPath(candidatePath);
            if (string.IsNullOrEmpty(normalized))
            {
                reason = "文件夹路径无效";
                return true;
            }

            if (IsExcludedDirectory(normalized, excludedSubtrees))
            {
                reason = "不能将课件库、程序目录或微信/QQ 存储目录设为投递目录";
                return true;
            }

            if (HasBlacklistedDirectorySegment(normalized))
            {
                reason = "不能将系统保护目录、隐藏目录或微信/QQ 专有目录设为投递目录";
                return true;
            }

            if (!IsWindowsDriveRootOnly(normalized) && !string.Equals(normalized, "/", StringComparison.Ordinal))
            {
                try
                {
                    if (Directory.Exists(normalized))
                    {
                        FileAttributes attrs = File.GetAttributes(normalized);
                        if (!ShouldEnterDirectoryAttributes(attrs))
                        {
                            reason = "不能将隐藏、系统或链接目录设为投递目录";
                            return true;
                        }
                    }
                }
                catch
                {
                    reason = "无法读取该目录属性，已拒绝设为投递目录";
                    return true;
                }
            }

            return false;
        }

        public static bool IsFilePathAllowedUnderAutoArchiveRoot(
            string rootPath,
            string filePath,
            int maxDepth,
            IReadOnlyList<string> excludedSubtrees,
            Func<string, FileAttributes> getAttributes = null)
        {
            string normalizedRoot = NormalizeDirectoryPath(rootPath);
            if (string.IsNullOrEmpty(normalizedRoot) || string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            string parentDir;
            try
            {
                parentDir = NormalizeDirectoryPath(Path.GetDirectoryName(filePath.Trim()));
            }
            catch
            {
                return false;
            }

            if (string.IsNullOrEmpty(parentDir) || !IsPathEqualOrSubtree(parentDir, normalizedRoot))
            {
                return false;
            }

            Func<string, FileAttributes> effectiveGetAttrs = getAttributes ?? File.GetAttributes;
            int depth = 0;
            string current = parentDir;

            while (!string.Equals(current.Replace('/', '\\'), normalizedRoot.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase))
            {
                depth++;
                if (depth > maxDepth)
                {
                    return false;
                }

                if (IsExcludedDirectory(current, excludedSubtrees) || IsBlacklistedDirectoryName(current))
                {
                    return false;
                }

                try
                {
                    if (!ShouldEnterDirectoryAttributes(effectiveGetAttrs(current)))
                    {
                        return false;
                    }
                }
                catch
                {
                    return false;
                }

                string nextParent;
                try
                {
                    nextParent = NormalizeDirectoryPath(Path.GetDirectoryName(current));
                }
                catch
                {
                    return false;
                }

                if (string.IsNullOrEmpty(nextParent) || string.Equals(nextParent, current, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                current = nextParent;
            }

            return !IsExcludedDirectory(normalizedRoot, excludedSubtrees)
                && !HasBlacklistedDirectorySegment(normalizedRoot);
        }

        public static bool IsWindowsDriveOrUncPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            if (path.Length >= 3 && IsAsciiLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/'))
            {
                return true;
            }

            return path.Length >= 2 && path[0] == '\\' && path[1] == '\\';
        }

        public static bool IsWindowsDriveRootOnly(string path)
        {
            return !string.IsNullOrEmpty(path)
                && path.Length == 3
                && IsAsciiLetter(path[0])
                && path[1] == ':'
                && (path[2] == '\\' || path[2] == '/');
        }

        public static bool IsAsciiLetter(char ch)
        {
            return (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z');
        }

        public static char DetectPreferredSeparator(string path)
        {
            if (IsWindowsDriveOrUncPath(path) || (!string.IsNullOrEmpty(path) && path.IndexOf('\\') >= 0))
            {
                return '\\';
            }

            if (!string.IsNullOrEmpty(path) && path.IndexOf('/') >= 0)
            {
                return '/';
            }

            return Path.DirectorySeparatorChar;
        }

        private static bool IsBlacklistedSegmentName(string segment)
        {
            if (string.IsNullOrEmpty(segment))
            {
                return false;
            }

            if (segment.StartsWith(".", StringComparison.Ordinal))
            {
                return true;
            }

            return BlacklistedDirectoryNames.Contains(segment);
        }

        private static void AddNonDriveRootPaths(List<string> target, IEnumerable<string> paths)
        {
            if (paths == null)
            {
                return;
            }

            foreach (string path in paths)
            {
                AddNonDriveRootPath(target, path);
            }
        }

        private static void AddNonDriveRootPath(List<string> target, string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return;
            }

            string normalized = NormalizeDirectoryPath(rawPath);
            if (string.IsNullOrEmpty(normalized)
                || IsWindowsDriveRootOnly(normalized)
                || string.Equals(normalized, "/", StringComparison.Ordinal))
            {
                return;
            }

            target.Add(normalized);
        }

        private static string NormalizeWindowsStylePath(string path)
        {
            if (Path.DirectorySeparatorChar == '\\')
            {
                try
                {
                    string fullPath = Path.GetFullPath(path);
                    if (!IsWindowsDriveRootOnly(fullPath))
                    {
                        fullPath = fullPath.TrimEnd('\\', '/');
                    }

                    return fullPath;
                }
                catch
                {
                    return string.Empty;
                }
            }

            string replaced = path.Replace('/', '\\');
            bool isUnc = replaced.StartsWith("\\\\", StringComparison.Ordinal);
            var sb = new StringBuilder(replaced.Length);
            bool prevSlash = false;

            for (int i = 0; i < replaced.Length; i++)
            {
                char ch = replaced[i];
                if (ch == '\\')
                {
                    if (i < 2 && isUnc)
                    {
                        sb.Append(ch);
                    }
                    else if (!prevSlash)
                    {
                        sb.Append(ch);
                    }

                    prevSlash = true;
                }
                else
                {
                    sb.Append(ch);
                    prevSlash = false;
                }
            }

            string normalized = sb.ToString();
            if (!IsWindowsDriveRootOnly(normalized) && !(isUnc && normalized.Length <= 2))
            {
                normalized = normalized.TrimEnd('\\');
            }

            return normalized;
        }
    }
}
