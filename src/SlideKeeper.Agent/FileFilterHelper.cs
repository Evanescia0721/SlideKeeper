// 提供课件文件名白名单扩展名、忽略前缀及文件大小限制的统一过滤逻辑
using System;
using System.IO;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent
{
    internal static class FileFilterHelper
    {
        private static readonly char[] PathSeparators = { '\\', '/' };

        public static bool IsCandidateFileName(string filePath, AppConfig config)
        {
            if (string.IsNullOrWhiteSpace(filePath) || config == null)
            {
                return false;
            }

            string fileName = ExtractFileName(filePath);
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return false;
            }

            if (config.IgnorePrefixes != null)
            {
                for (int i = 0; i < config.IgnorePrefixes.Count; i++)
                {
                    string prefix = config.IgnorePrefixes[i];
                    if (!string.IsNullOrEmpty(prefix)
                        && fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
            }

            string ext = Path.GetExtension(fileName);
            if (string.IsNullOrEmpty(ext) || config.AllowedExtensions == null)
            {
                return false;
            }

            for (int i = 0; i < config.AllowedExtensions.Count; i++)
            {
                string allowed = config.AllowedExtensions[i];
                if (string.IsNullOrWhiteSpace(allowed))
                {
                    continue;
                }

                string normalized = allowed.Trim();
                if (!normalized.StartsWith(".", StringComparison.Ordinal))
                {
                    normalized = "." + normalized;
                }

                if (string.Equals(ext, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsWithinSizeLimit(long fileSizeBytes, int maxFileSizeMb, out long maxAllowedBytes)
        {
            int effectiveMb = maxFileSizeMb > 0 ? maxFileSizeMb : 200;
            maxAllowedBytes = (long)effectiveMb * 1024L * 1024L;
            return fileSizeBytes >= 0 && fileSizeBytes <= maxAllowedBytes;
        }

        internal static string ExtractFileName(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return string.Empty;
            }

            string trimmed = filePath.Trim();
            int lastSep = trimmed.LastIndexOfAny(PathSeparators);
            return lastSep >= 0 ? trimmed.Substring(lastSep + 1) : trimmed;
        }
    }
}
