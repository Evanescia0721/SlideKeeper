// 提供共享的 DataContract JSON 原子读写辅助（UTF-8 无 BOM、Flush(true)、.tmp 原子替换与损坏降级）
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace SlideKeeper.Core
{
    public static class JsonFileHelper
    {
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static bool TryReadJson<T>(string filePath, out T value) where T : class
        {
            value = null;
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            try
            {
                if (!File.Exists(filePath))
                {
                    return false;
                }

                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length == 0)
                    {
                        return false;
                    }

                    var serializer = new DataContractJsonSerializer(typeof(T));
                    T loaded = serializer.ReadObject(fs) as T;
                    if (loaded == null)
                    {
                        return false;
                    }

                    value = loaded;
                    return true;
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("JsonFileHelper 读取 JSON 失败 (" + filePath + "): " + ex.Message);
                return false;
            }
        }

        public static bool TrySaveJsonAtomic<T>(string targetPath, T value)
        {
            if (string.IsNullOrWhiteSpace(targetPath) || value == null)
            {
                return false;
            }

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
                    using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Utf8NoBom, false, true, "  "))
                    {
                        var serializer = new DataContractJsonSerializer(typeof(T));
                        serializer.WriteObject(writer, value);
                        writer.Flush();
                    }

                    fs.Flush(true);
                }

                ReplaceOrMoveTempFile(tmpPath, targetPath);
                return true;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("JsonFileHelper 原子写入 JSON 失败 (" + targetPath + "): " + ex.Message);
                TryDeleteQuietly(tmpPath);
                return false;
            }
        }

        public static void ReplaceOrMoveTempFile(string tmpPath, string targetPath)
        {
            if (File.Exists(targetPath))
            {
                File.Replace(tmpPath, targetPath, null);
            }
            else
            {
                File.Move(tmpPath, targetPath);
            }
        }

        public static void TryDeleteQuietly(string path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // 临时文件清理失败静默忽略
            }
        }
    }
}
