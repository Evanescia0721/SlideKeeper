// 提供流式 1MB（SequentialScan） .part 安全拷贝逻辑（Flush(true) 落盘 + 长度校验 + 原子改名，不删源文件）
using System;
using System.IO;
using SlideKeeper.Core;

namespace SlideKeeper.Agent
{
    public static class FileCopyHelper
    {
        internal const int CopyBufferSize = FileSafetyHelper.CopyBufferSize;

        public static bool CopyToDestination(string src, string destPath)
        {
            if (string.IsNullOrWhiteSpace(src) || string.IsNullOrWhiteSpace(destPath))
            {
                return false;
            }

            string partPath = null;
            try
            {
                var srcInfo = new FileInfo(src);
                if (!srcInfo.Exists || File.Exists(destPath))
                {
                    return false;
                }

                long srcLength = srcInfo.Length;
                DateTime srcCreationTimeUtc = srcInfo.CreationTimeUtc;
                DateTime srcLastWriteTimeUtc = srcInfo.LastWriteTimeUtc;
                string destDir = Path.GetDirectoryName(destPath);
                if (string.IsNullOrEmpty(destDir))
                {
                    return false;
                }

                if (!Directory.Exists(destDir))
                {
                    Directory.CreateDirectory(destDir);
                }

                partPath = FileSafetyHelper.BuildPartFilePath(destDir, Path.GetFileName(destPath));

                if (!FileSafetyHelper.CopyToPartAndVerify(src, partPath, srcLength, FileShare.ReadWrite, AgentLog.Warn))
                {
                    TryDeleteQuietly(partPath);
                    AgentLog.Warn("FileCopyHelper 长度校验失败，已清理临时文件: " + src);
                    return false;
                }

                if (File.Exists(destPath))
                {
                    TryDeleteQuietly(partPath);
                    return false;
                }

                File.Move(partPath, destPath);
                partPath = null;

                FileSafetyHelper.PreserveTimestamps(destPath, srcCreationTimeUtc, srcLastWriteTimeUtc, AgentLog.Warn);
                return true;
            }
            catch (Exception ex)
            {
                AgentLog.Error("FileCopyHelper.CopyToDestination 失败 (" + src + " -> " + destPath + ")", ex);
                if (!string.IsNullOrEmpty(partPath))
                {
                    TryDeleteQuietly(partPath);
                }

                return false;
            }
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
                // 临时文件清理失败静默忽略
            }
        }
    }
}
