using System;
using System.Collections.Generic;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core
{
    /// <summary>
    /// 仅依据路径与当前配置识别聊天原件，不访问目录或重新探测账号。
    /// </summary>
    public static class ChatSourceGuard
    {
        private static readonly HashSet<string> ChatDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Tencent Files", "nt_qq", "WeChat Files", "xwechat_files"
        };

        public static bool IsProtected(string filePath, AppConfig config)
        {
            return IsProtectedPath(filePath, config, false);
        }

        public static bool IsProtectedDirectory(string directoryPath, AppConfig config)
        {
            return IsProtectedPath(directoryPath, config, true);
        }

        private static bool IsProtectedPath(string path, AppConfig config, bool isDirectory)
        {
            string normalized = Normalize(path);
            if (string.IsNullOrEmpty(normalized))
            {
                return false;
            }

            string[] segments = normalized.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            int firstDirectoryIndex = normalized.StartsWith(@"\\", StringComparison.Ordinal) ? 1 : 0;
            int directoryCount = isDirectory ? segments.Length : segments.Length - 1;
            for (int i = firstDirectoryIndex; i < directoryCount; i++)
            {
                if (ChatDirectoryNames.Contains(segments[i]))
                {
                    return true;
                }

                // 独立的 FileRecv 也可能是普通用户目录。只有 QQ 账号目录下才额外保护。
                if (i > firstDirectoryIndex && EqualsIgnoreCase(segments[i], "FileRecv")
                    && segments[i - 1].Length >= 5 && Array.TrueForAll(segments[i - 1].ToCharArray(), char.IsDigit))
                {
                    return true;
                }

                // Windows 客户端的 Tencent\QQ / Tencent\WeChat 等标准目录。
                if (i > firstDirectoryIndex && EqualsIgnoreCase(segments[i - 1], "Tencent") &&
                    (EqualsIgnoreCase(segments[i], "QQ") || EqualsIgnoreCase(segments[i], "QQNT") ||
                     EqualsIgnoreCase(segments[i], "WeChat") || EqualsIgnoreCase(segments[i], "Weixin")))
                {
                    return true;
                }
            }

            if (config == null)
            {
                return false;
            }

            if (config.WatchPaths != null)
            {
                foreach (WatchPathEntry entry in config.WatchPaths)
                {
                    if (entry != null && IsUnderConfiguredRoot(normalized, entry.Path))
                    {
                        return true;
                    }
                }
            }

            if (config.QqWatchPaths != null)
            {
                foreach (string root in config.QqWatchPaths)
                {
                    if (IsUnderConfiguredRoot(normalized, root))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static string Normalize(string path)
        {
            return AutoArchiveExclusionHelper.NormalizeDirectoryPath(path).Replace('/', '\\');
        }

        private static bool IsUnderConfiguredRoot(string normalizedPath, string root)
        {
            if (string.IsNullOrWhiteSpace(root) || EqualsIgnoreCase(root.Trim(), "auto"))
            {
                return false;
            }

            string normalizedRoot = Normalize(root);
            if (string.IsNullOrEmpty(normalizedRoot))
            {
                return false;
            }

            if (EqualsIgnoreCase(normalizedPath, normalizedRoot))
            {
                return true;
            }

            string prefix = normalizedRoot.EndsWith("\\", StringComparison.Ordinal)
                ? normalizedRoot
                : normalizedRoot + "\\";
            return normalizedPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private static bool EqualsIgnoreCase(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}
