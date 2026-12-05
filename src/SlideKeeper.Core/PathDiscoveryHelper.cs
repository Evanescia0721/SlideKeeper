// 提供微信/QQ 路径探测共享的 INI 安全读取、路径样式兼容拼接、固定盘枚举及目录存在性去重辅助
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SlideKeeper.Core
{
    internal static class PathDiscoveryHelper
    {
        private static readonly char[] PathSeparators = { '\\', '/' };

        public static string ReadIniTextTolerant(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return null;
            }

            try
            {
                if (!File.Exists(filePath))
                {
                    return null;
                }

                byte[] bytes = File.ReadAllBytes(filePath);
                if (bytes == null || bytes.Length == 0)
                {
                    return string.Empty;
                }

                if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                {
                    return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
                }

                if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                {
                    return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
                }

                if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
                {
                    return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
                }

                if (LooksLikeUtf16LeWithoutBom(bytes))
                {
                    return Encoding.Unicode.GetString(bytes);
                }

                try
                {
                    var strictUtf8 = new UTF8Encoding(false, true);
                    return strictUtf8.GetString(bytes);
                }
                catch (DecoderFallbackException)
                {
                    return Encoding.Default.GetString(bytes);
                }
            }
            catch
            {
                return null;
            }
        }

        public static bool IsAbsolutePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            string trimmed = path.Trim();
            if (trimmed.Length >= 3
                && IsAsciiLetter(trimmed[0])
                && trimmed[1] == ':'
                && (trimmed[2] == '\\' || trimmed[2] == '/'))
            {
                return true;
            }

            if (trimmed.Length >= 3 && trimmed[0] == '\\' && trimmed[1] == '\\' && trimmed[2] != '\\')
            {
                return true;
            }

            return trimmed.Length >= 1 && trimmed[0] == '/';
        }

        public static string TrimTrailingSeparatorsPreservingRoot(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            string trimmed = path.Trim();
            if (IsWindowsDriveRootOnly(trimmed))
            {
                return trimmed[0] + @":\";
            }

            if (trimmed == "/")
            {
                return "/";
            }

            return trimmed.TrimEnd(PathSeparators);
        }

        public static string ExtractLastSegment(string path)
        {
            string normalized = TrimTrailingSeparatorsPreservingRoot(path);
            if (string.IsNullOrEmpty(normalized) || IsWindowsDriveRootOnly(normalized) || normalized == "/")
            {
                return string.Empty;
            }

            int lastSep = normalized.LastIndexOfAny(PathSeparators);
            return lastSep >= 0 ? normalized.Substring(lastSep + 1) : normalized;
        }

        public static string CombineSegments(string basePath, params string[] segments)
        {
            if (string.IsNullOrWhiteSpace(basePath))
            {
                return string.Empty;
            }

            string current = TrimTrailingSeparatorsPreservingRoot(basePath);
            char sep = DetectPreferredSeparator(current);

            if (segments == null)
            {
                return current;
            }

            for (int i = 0; i < segments.Length; i++)
            {
                string seg = segments[i];
                if (string.IsNullOrWhiteSpace(seg))
                {
                    continue;
                }

                string cleanSeg = seg.Trim().Trim(PathSeparators);
                if (string.IsNullOrEmpty(cleanSeg))
                {
                    continue;
                }

                if (current.Length > 0 && (current[current.Length - 1] == '\\' || current[current.Length - 1] == '/'))
                {
                    current = current + cleanSeg;
                }
                else
                {
                    current = current + sep + cleanSeg;
                }
            }

            return current;
        }

        public static List<string> GetFixedReadyDriveRoots()
        {
            var roots = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                for (int i = 0; i < drives.Length; i++)
                {
                    try
                    {
                        DriveInfo drive = drives[i];
                        if (drive == null || drive.DriveType != DriveType.Fixed || !drive.IsReady)
                        {
                            continue;
                        }

                        string root = drive.RootDirectory != null ? drive.RootDirectory.FullName : drive.Name;
                        if (!string.IsNullOrWhiteSpace(root))
                        {
                            string trimmed = root.Trim();
                            if (seen.Add(trimmed))
                            {
                                roots.Add(trimmed);
                            }
                        }
                    }
                    catch
                    {
                        // 单个未就绪或异常盘符跳过，不影响其余盘符枚举
                    }
                }
            }
            catch
            {
                // 驱动器列表枚举失败时静默返回空
            }

            return roots;
        }

        public static void TryAddExistingDirectory(string path, List<string> results, HashSet<string> seen)
        {
            if (string.IsNullOrWhiteSpace(path) || results == null || seen == null)
            {
                return;
            }

            try
            {
                string fullPath = Path.GetFullPath(path.Trim());
                fullPath = TrimTrailingSeparatorsPreservingRoot(fullPath);
                if (string.IsNullOrWhiteSpace(fullPath) || !Directory.Exists(fullPath))
                {
                    return;
                }

                if (seen.Add(fullPath))
                {
                    results.Add(fullPath);
                }
            }
            catch
            {
                // 非法路径或无权限目录直接忽略
            }
        }

        public static string SafeGetSpecialFolder(Environment.SpecialFolder folder)
        {
            try
            {
                return Environment.GetFolderPath(folder) ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static string SafeGetEnvironmentVariable(string name)
        {
            try
            {
                return Environment.GetEnvironmentVariable(name) ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static bool LooksLikeUtf16LeWithoutBom(byte[] bytes)
        {
            if (bytes.Length < 4 || (bytes.Length % 2) != 0)
            {
                return false;
            }

            int zeroOddCount = 0;
            int samplePairs = Math.Min(bytes.Length / 2, 32);
            for (int i = 0; i < samplePairs; i++)
            {
                if (bytes[i * 2] != 0 && bytes[i * 2 + 1] == 0)
                {
                    zeroOddCount++;
                }
            }

            return zeroOddCount > samplePairs / 2;
        }

        private static bool IsWindowsDriveRootOnly(string path)
        {
            return path.Length == 3
                && IsAsciiLetter(path[0])
                && path[1] == ':'
                && (path[2] == '\\' || path[2] == '/');
        }

        private static char DetectPreferredSeparator(string path)
        {
            if ((path.Length >= 2 && IsAsciiLetter(path[0]) && path[1] == ':')
                || path.IndexOf('\\') >= 0)
            {
                return '\\';
            }

            if (path.IndexOf('/') >= 0)
            {
                return '/';
            }

            return Path.DirectorySeparatorChar;
        }

        private static bool IsAsciiLetter(char ch)
        {
            return (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z');
        }
    }
}
