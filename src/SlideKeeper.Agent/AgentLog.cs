// 负责将后台运行日志线程安全写入 LibraryRoot\_Config\agent.log，超 2MB 流式截断保留后半部分
using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace SlideKeeper.Agent
{
    public static class AgentLog
    {
        public const long DefaultMaxBytes = 2L * 1024L * 1024L;
        private const int CopyBufferSize = 64 * 1024;
        private const int LineBoundarySearchBytes = 8 * 1024;

        private static readonly object SyncRoot = new object();
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        private static string _logFilePath;
        private static long _maxBytes = DefaultMaxBytes;

        internal static string CurrentLogPath
        {
            get
            {
                lock (SyncRoot)
                {
                    return _logFilePath;
                }
            }
        }

        public static void Configure(string logFilePath)
        {
            Configure(logFilePath, DefaultMaxBytes);
        }

        internal static void Configure(string logFilePath, long maxBytes)
        {
            lock (SyncRoot)
            {
                _logFilePath = string.IsNullOrWhiteSpace(logFilePath) ? null : logFilePath.Trim();
                _maxBytes = maxBytes > 1024L ? maxBytes : DefaultMaxBytes;
            }
        }

        internal static void Reset()
        {
            lock (SyncRoot)
            {
                _logFilePath = null;
                _maxBytes = DefaultMaxBytes;
            }
        }

        public static void Info(string message)
        {
            WriteEntry("INFO", message);
        }

        public static void Warn(string message)
        {
            WriteEntry("WARN", message);
        }

        public static void Error(string message)
        {
            WriteEntry("ERROR", message);
        }

        public static void Error(string message, Exception ex)
        {
            if (ex == null)
            {
                WriteEntry("ERROR", message);
                return;
            }

            string prefix = string.IsNullOrEmpty(message) ? string.Empty : message + ": ";
            WriteEntry("ERROR", prefix + ex.GetType().Name + " - " + ex.Message);
        }

        private static void WriteEntry(string level, string message)
        {
            lock (SyncRoot)
            {
                if (string.IsNullOrWhiteSpace(_logFilePath))
                {
                    return;
                }

                try
                {
                    // 盘符或根路径不存在时直接静默放弃，绝不回落 C 盘
                    string root = Path.GetPathRoot(_logFilePath);
                    if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                    {
                        return;
                    }

                    string dir = Path.GetDirectoryName(_logFilePath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    string safeMessage = SanitizeMessage(message);
                    string line = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0:yyyy-MM-dd HH:mm:ss} [{1}] {2}{3}",
                        DateTime.Now,
                        level,
                        safeMessage,
                        Environment.NewLine);

                    byte[] bytes = Utf8NoBom.GetBytes(line);
                    long currentLength;

                    using (var fs = new FileStream(_logFilePath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
                    {
                        fs.Seek(0, SeekOrigin.End);
                        fs.Write(bytes, 0, bytes.Length);
                        fs.Flush();
                        currentLength = fs.Length;
                    }

                    if (currentLength > _maxBytes)
                    {
                        TruncateKeepLatterHalf(_logFilePath, currentLength, _maxBytes);
                    }
                }
                catch
                {
                    // 日志写入失败静默吞掉，绝不影响主流程或弹窗
                }
            }
        }

        private static void TruncateKeepLatterHalf(string logPath, long currentLength, long maxBytes)
        {
            long keepTarget = Math.Max(1024L, maxBytes / 2L);
            if (keepTarget >= currentLength)
            {
                keepTarget = Math.Max(1L, currentLength / 2L);
            }

            long seekStart = currentLength - keepTarget;
            string tmpPath = logPath + ".tmp";

            try
            {
                using (var src = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, CopyBufferSize))
                {
                    long copyFrom = FindCleanStartOffset(src, seekStart, currentLength);
                    src.Seek(copyFrom, SeekOrigin.Begin);

                    using (var tmp = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, CopyBufferSize))
                    {
                        byte[] buffer = new byte[CopyBufferSize];
                        int read;
                        while ((read = src.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            tmp.Write(buffer, 0, read);
                        }

                        tmp.Flush(true);
                    }
                }

                ReplaceLogFromTemp(tmpPath, logPath);
            }
            finally
            {
                TryDeleteQuietly(tmpPath);
            }
        }

        private static long FindCleanStartOffset(FileStream src, long seekStart, long totalLength)
        {
            if (seekStart <= 0)
            {
                return 0;
            }

            int probeSize = (int)Math.Min(LineBoundarySearchBytes, totalLength - seekStart);
            if (probeSize <= 0)
            {
                return seekStart;
            }

            byte[] probe = new byte[probeSize];
            src.Seek(seekStart, SeekOrigin.Begin);
            int read = src.Read(probe, 0, probeSize);

            for (int i = 0; i < read; i++)
            {
                if (probe[i] == (byte)'\n')
                {
                    long nextLineOffset = seekStart + i + 1;
                    if (nextLineOffset < totalLength)
                    {
                        return nextLineOffset;
                    }

                    break;
                }
            }

            // 未遇到换行符时跳过 UTF-8 续字节，避免截断在多字节字符中间
            int utf8Advance = 0;
            while (utf8Advance < read && utf8Advance < 3 && (probe[utf8Advance] & 0xC0) == 0x80)
            {
                utf8Advance++;
            }

            return seekStart + utf8Advance;
        }

        private static void ReplaceLogFromTemp(string tmpPath, string logPath)
        {
            try
            {
                File.Replace(tmpPath, logPath, null);
                return;
            }
            catch
            {
                // 若有外部查看器以 FileShare.ReadWrite 打开日志导致无法原子替换，则以 ReadWrite 共享方式原位覆盖
            }

            using (var src = new FileStream(tmpPath, FileMode.Open, FileAccess.Read, FileShare.Read, CopyBufferSize))
            using (var dst = new FileStream(logPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite, CopyBufferSize))
            {
                dst.Seek(0, SeekOrigin.Begin);
                byte[] buffer = new byte[CopyBufferSize];
                long totalWritten = 0;
                int read;
                while ((read = src.Read(buffer, 0, buffer.Length)) > 0)
                {
                    dst.Write(buffer, 0, read);
                    totalWritten += read;
                }

                dst.SetLength(totalWritten);
                dst.Flush(true);
            }
        }

        private static string SanitizeMessage(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return string.Empty;
            }

            return message.Replace('\r', ' ').Replace('\n', ' ');
        }

        private static void TryDeleteQuietly(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // 临时日志清理失败静默忽略
            }
        }
    }
}
