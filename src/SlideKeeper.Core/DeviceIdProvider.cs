using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace SlideKeeper.Core
{
    /// <summary>
    /// 读写 {configDir}/device-id.txt 的稳定本机设备标识提供器（失败不抛异常）。
    /// </summary>
    public static class DeviceIdProvider
    {
        public const string DeviceIdFileName = "device-id.txt";
        private static readonly object SyncRoot = new object();
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static string GetDeviceIdPath(string configDir)
        {
            if (string.IsNullOrWhiteSpace(configDir))
            {
                return string.Empty;
            }

            return Path.Combine(configDir.Trim(), DeviceIdFileName);
        }

        public static string GetOrCreate(string configDir)
        {
            if (string.IsNullOrWhiteSpace(configDir))
            {
                return Guid.NewGuid().ToString("N");
            }

            try
            {
                string path = GetDeviceIdPath(configDir);
                if (string.IsNullOrEmpty(path))
                {
                    return Guid.NewGuid().ToString("N");
                }

                lock (SyncRoot)
                {
                    try
                    {
                        if (File.Exists(path))
                        {
                            string existing = ReadUtf8Text(path);
                            if (!string.IsNullOrWhiteSpace(existing))
                            {
                                return existing;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Trace.TraceWarning("DeviceIdProvider 读取设备 ID 失败 (" + path + "): " + ex.Message);
                    }

                    string newId = Guid.NewGuid().ToString("N");
                    TryWriteTextAtomic(path, newId);
                    return newId;
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("DeviceIdProvider 处理设备 ID 异常: " + ex.Message);
                return Guid.NewGuid().ToString("N");
            }
        }

        private static string ReadUtf8Text(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(fs, Utf8NoBom, true))
            {
                return reader.ReadToEnd();
            }
        }

        private static void TryWriteTextAtomic(string targetPath, string content)
        {
            string tmpPath = targetPath + ".tmp";
            try
            {
                string parentDir = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
                {
                    Directory.CreateDirectory(parentDir);
                }

                using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    using (var writer = new StreamWriter(fs, Utf8NoBom, 1024, true))
                    {
                        writer.Write(content);
                        writer.Flush();
                    }

                    fs.Flush(true);
                }

                JsonFileHelper.ReplaceOrMoveTempFile(tmpPath, targetPath);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("DeviceIdProvider 写入设备 ID 失败 (" + targetPath + "): " + ex.Message);
                JsonFileHelper.TryDeleteQuietly(tmpPath);
            }
        }
    }
}
