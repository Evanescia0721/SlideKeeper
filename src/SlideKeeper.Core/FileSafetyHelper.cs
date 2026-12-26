// 提供文件稳定性检测、锁检测、跨盘流式安全移动及去重命名辅助能力
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace SlideKeeper.Core
{
    public static class FileSafetyHelper
    {
        public const int CopyBufferSize = 1024 * 1024;
        private const int MaxDestinationPathLength = 240;
        private const int MaxPartPathLength = 248;

        private static readonly Regex StalePartRegex = new Regex(
            @"^.+\.[0-9a-fA-F]{32}\.part$",
            RegexOptions.CultureInvariant);

        public static bool IsFileStable(string path)
        {
            long length;
            return TryGetFileLength(path, out length) && length > 0;
        }

        public static bool TryGetFileLength(string path, out long length)
        {
            length = 0;
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            try
            {
                var info = new FileInfo(path);
                if (!info.Exists)
                {
                    return false;
                }

                length = info.Length;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool WaitStable(string path, int checks = 2, int intervalMs = 2000)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            if (checks < 2)
            {
                checks = 2;
            }

            if (intervalMs < 0)
            {
                intervalMs = 0;
            }

            long prevLength;
            if (!TryGetFileLength(path, out prevLength))
            {
                return false;
            }

            int consecutiveMatches = prevLength > 0 ? 1 : 0;

            for (int i = 1; i < checks; i++)
            {
                if (intervalMs > 0)
                {
                    Thread.Sleep(intervalMs);
                }

                long currentLength;
                if (!TryGetFileLength(path, out currentLength))
                {
                    return false;
                }

                if (currentLength > 0 && currentLength == prevLength)
                {
                    consecutiveMatches++;
                    if (consecutiveMatches >= checks)
                    {
                        return true;
                    }
                }
                else
                {
                    consecutiveMatches = currentLength > 0 ? 1 : 0;
                }

                prevLength = currentLength;
            }

            return false;
        }

        public static bool IsFileLocked(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return true;
            }

            try
            {
                if (!File.Exists(path))
                {
                    return true;
                }

                using (FileStream fs = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    return false;
                }
            }
            catch
            {
                return true;
            }
        }

        public static bool SafeMove(string src, string destPath)
        {
            if (string.IsNullOrWhiteSpace(src) || string.IsNullOrWhiteSpace(destPath))
            {
                return false;
            }

            try
            {
                if (!File.Exists(src) || File.Exists(destPath))
                {
                    return false;
                }

                if (IsSameVolume(src, destPath))
                {
                    string destDir = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(destDir) && !Directory.Exists(destDir))
                    {
                        Directory.CreateDirectory(destDir);
                    }

                    File.Move(src, destPath);
                    return true;
                }

                return SafeMoveCrossVolume(src, destPath);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("FileSafetyHelper.SafeMove 失败: " + ex.Message);
                return false;
            }
        }

        // 供测试工程在单盘符环境下模拟验证跨卷 .part 拷贝、Flush(true) 与长度校验流程
        internal static bool SafeMoveCrossVolume(string src, string destPath)
        {
            return SafeMoveCrossVolumeCore(src, destPath, File.GetAttributes, File.SetAttributes, File.Delete);
        }

        internal static bool SafeMoveCrossVolumeCore(
            string src,
            string destPath,
            Func<string, FileAttributes> getAttributes,
            Action<string, FileAttributes> setAttributes,
            Action<string> deleteFile)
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

                partPath = BuildPartFilePath(destDir, Path.GetFileName(destPath));

                if (!CopyToPartAndVerify(src, partPath, srcLength, FileShare.Read, DefaultTraceWarn))
                {
                    TryDeleteQuietly(partPath);
                    return false;
                }

                if (File.Exists(destPath))
                {
                    TryDeleteQuietly(partPath);
                    return false;
                }

                File.Move(partPath, destPath);
                partPath = null;

                PreserveTimestamps(destPath, srcCreationTimeUtc, srcLastWriteTimeUtc);

                DeleteFileClearingReadOnlyCore(src, getAttributes, setAttributes, deleteFile);
                return true;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("FileSafetyHelper 跨卷安全移动失败: " + ex.Message);
                if (!string.IsNullOrEmpty(partPath))
                {
                    TryDeleteQuietly(partPath);
                }

                return false;
            }
        }

        /// <summary>
        /// 删除文件前若带 ReadOnly 属性则先清除 ReadOnly，避免 Windows 抛 UnauthorizedAccessException。
        /// </summary>
        public static void DeleteFileClearingReadOnly(string path)
        {
            DeleteFileClearingReadOnlyCore(path, File.GetAttributes, File.SetAttributes, File.Delete);
        }

        internal static void DeleteFileClearingReadOnlyCore(
            string path,
            Func<string, FileAttributes> getAttributes,
            Action<string, FileAttributes> setAttributes,
            Action<string> deleteFile)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            FileAttributes attrs = getAttributes(path);
            if ((attrs & FileAttributes.ReadOnly) != 0)
            {
                setAttributes(path, attrs & ~FileAttributes.ReadOnly);
            }

            deleteFile(path);
        }

        public static int CleanupStaleParts(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir))
            {
                return 0;
            }

            int deletedCount = 0;
            try
            {
                if (!Directory.Exists(dir))
                {
                    return 0;
                }

                // Win32 ? 通配符匹配宽松，先枚举 *.part 再用精确正则校验 32 位 Guid 十六进制格式
                foreach (string filePath in Directory.EnumerateFiles(dir, "*.part", SearchOption.TopDirectoryOnly))
                {
                    string fileName = Path.GetFileName(filePath);
                    if (string.IsNullOrEmpty(fileName) || !StalePartRegex.IsMatch(fileName))
                    {
                        continue;
                    }

                    try
                    {
                        DeleteFileClearingReadOnly(filePath);
                        deletedCount++;
                    }
                    catch
                    {
                        // 正在写入或无权限删除的 .part 跳过
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("FileSafetyHelper.CleanupStaleParts 失败: " + ex.Message);
            }

            return deletedCount;
        }

        public static string ResolveUniqueDestination(string destDir, string fileName, long srcSize)
        {
            string unusedDupPath;
            SourceFileSnapshot unusedSnapshot;
            return ResolveUniqueDestinationCore(destDir, fileName, srcSize, null, out unusedDupPath, out unusedSnapshot);
        }

        /// <summary>
        /// 解析不冲突的目标路径：同名同大小且抽样指纹与全量内容均相同时返回 null（视为重复）；
        /// 同名同大小但内容不同时不覆盖、不跳过，生成 _2 / _3 等递增后缀路径。
        /// </summary>
        public static string ResolveUniqueDestination(string destDir, string fileName, long srcSize, string srcFilePath)
        {
            string unusedDupPath;
            SourceFileSnapshot unusedSnapshot;
            return ResolveUniqueDestinationCore(destDir, fileName, srcSize, srcFilePath, out unusedDupPath, out unusedSnapshot);
        }

        /// <summary>
        /// 解析不冲突的目标路径，并在判重命中时返回库内重复目标路径及判重哈希时刻的源文件快照。
        /// </summary>
        public static string ResolveUniqueDestination(
            string destDir,
            string fileName,
            long srcSize,
            string srcFilePath,
            out string matchedDuplicatePath,
            out SourceFileSnapshot sourceSnapshotAtHash)
        {
            return ResolveUniqueDestinationCore(
                destDir,
                fileName,
                srcSize,
                srcFilePath,
                out matchedDuplicatePath,
                out sourceSnapshotAtHash);
        }

        private static string ResolveUniqueDestinationCore(
            string destDir,
            string fileName,
            long srcSize,
            string srcFilePath,
            out string matchedDuplicatePath,
            out SourceFileSnapshot sourceSnapshotAtHash)
        {
            matchedDuplicatePath = null;
            sourceSnapshotAtHash = null;
            if (string.IsNullOrWhiteSpace(destDir) || string.IsNullOrWhiteSpace(fileName))
            {
                return null;
            }

            string cleanName = Path.GetFileName(fileName);
            string primaryPath = Path.Combine(destDir, cleanName);

            if (!File.Exists(primaryPath) && !Directory.Exists(primaryPath))
            {
                return primaryPath;
            }

            long effectiveSize = srcSize;
            if (!string.IsNullOrWhiteSpace(srcFilePath))
            {
                DedupeRecycleManager.TryCaptureSourceSnapshot(srcFilePath, out sourceSnapshotAtHash);
                if (sourceSnapshotAtHash != null)
                {
                    effectiveSize = sourceSnapshotAtHash.SizeBytes;
                }
            }

            if (IsDuplicateTargetFile(primaryPath, effectiveSize, srcFilePath))
            {
                matchedDuplicatePath = primaryPath;
                return null;
            }

            string nameWithoutExt = Path.GetFileNameWithoutExtension(cleanName);
            string ext = Path.GetExtension(cleanName);

            for (int index = 2; index < int.MaxValue; index++)
            {
                string suffix = "_" + index.ToString(CultureInfo.InvariantCulture);
                string candidate = BuildNumberedCandidate(destDir, nameWithoutExt, suffix, ext);
                if (!File.Exists(candidate) && !Directory.Exists(candidate))
                {
                    return candidate;
                }

                if (!string.IsNullOrWhiteSpace(srcFilePath) && IsDuplicateTargetFile(candidate, effectiveSize, srcFilePath))
                {
                    matchedDuplicatePath = candidate;
                    return null;
                }
            }

            return null;
        }

        private static bool IsDuplicateTargetFile(string existingPath, long srcSize, string srcFilePath)
        {
            if (!File.Exists(existingPath) || srcSize < 0)
            {
                return false;
            }

            try
            {
                long existingSize = new FileInfo(existingPath).Length;
                if (existingSize != srcSize)
                {
                    return false;
                }

                if (string.IsNullOrWhiteSpace(srcFilePath))
                {
                    // 仅按名称+大小判断的旧 3 参重载语义保持完全一致
                    return true;
                }

                return FileFingerprintHelper.TryAreFingerprintsEqual(srcFilePath, existingPath)
                    && FileFingerprintHelper.TryAreContentsIdentical(srcFilePath, existingPath);
            }
            catch
            {
                // 读取已存在文件失败时走重命名路径，绝不覆盖
                return false;
            }
        }

        internal static bool IsSameVolume(string path1, string path2)
        {
            string root1 = Path.GetPathRoot(Path.GetFullPath(path1));
            string root2 = Path.GetPathRoot(Path.GetFullPath(path2));
            if (string.IsNullOrEmpty(root1) || string.IsNullOrEmpty(root2))
            {
                return false;
            }

            return string.Equals(root1, root2, StringComparison.OrdinalIgnoreCase);
        }

        public static string BuildPartFilePath(string destDir, string destFileName)
        {
            string guidPart = Guid.NewGuid().ToString("N");
            string suffix = "." + guidPart + ".part";
            string candidate = Path.Combine(destDir, destFileName + suffix);

            if (candidate.Length <= MaxPartPathLength)
            {
                return candidate;
            }

            // 目标名接近 240 字符时，仅缩短临时前缀以免拼接 .<guid>.part 超过 260 限制
            int dirPrefixLen = Path.Combine(destDir, "x").Length - 1;
            int maxPrefixLen = MaxPartPathLength - dirPrefixLen - suffix.Length;
            string prefix = maxPrefixLen >= 1
                ? destFileName.Substring(0, Math.Min(destFileName.Length, maxPrefixLen))
                : "p";
            if (prefix.Length > 0 && char.IsHighSurrogate(prefix[prefix.Length - 1]))
            {
                prefix = prefix.Substring(0, prefix.Length - 1);
                if (prefix.Length == 0)
                {
                    prefix = "p";
                }
            }

            return Path.Combine(destDir, prefix + suffix);
        }

        /// <summary>
        /// 使用 1MB 缓冲与 SequentialScan 顺序读标志将源文件流式写入 .part 并强制 Flush(true) 落盘校验长度。
        /// </summary>
        public static bool CopyToPartAndVerify(
            string src,
            string partPath,
            long expectedSrcLength,
            FileShare sourceShare,
            Action<string> warnLogger = null)
        {
            if (string.IsNullOrWhiteSpace(src) || string.IsNullOrWhiteSpace(partPath))
            {
                return false;
            }

            Action<string> log = warnLogger ?? DefaultTraceWarn;
            byte[] buffer = new byte[CopyBufferSize];
            using (var sourceStream = new FileStream(
                src,
                FileMode.Open,
                FileAccess.Read,
                sourceShare,
                CopyBufferSize,
                FileOptions.SequentialScan))
            using (var partStream = new FileStream(
                partPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                CopyBufferSize))
            {
                int bytesRead;
                while ((bytesRead = sourceStream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    partStream.Write(buffer, 0, bytesRead);
                }

                // 必须强制刷新内核缓冲区落盘（FlushFileBuffers），防断电/拔盘半截文件
                partStream.Flush(true);
            }

            var partInfo = new FileInfo(partPath);
            var currentSrcInfo = new FileInfo(src);
            if (!partInfo.Exists || !currentSrcInfo.Exists
                || partInfo.Length != expectedSrcLength || partInfo.Length != currentSrcInfo.Length)
            {
                log("拷贝长度校验失败，已准备清理临时文件: " + src);
                return false;
            }

            return true;
        }

        private static string BuildNumberedCandidate(string destDir, string baseName, string suffix, string ext)
        {
            string candidate = Path.Combine(destDir, baseName + suffix + ext);
            if (candidate.Length <= MaxDestinationPathLength)
            {
                return candidate;
            }

            int dirPrefixLen = Path.Combine(destDir, string.Empty).Length;
            int maxBaseLen = MaxDestinationPathLength - dirPrefixLen - suffix.Length - ext.Length;
            if (maxBaseLen <= 0)
            {
                return candidate;
            }

            string trimmedBase = baseName.Length > maxBaseLen ? baseName.Substring(0, maxBaseLen) : baseName;
            if (trimmedBase.Length > 0 && char.IsHighSurrogate(trimmedBase[trimmedBase.Length - 1]))
            {
                trimmedBase = trimmedBase.Substring(0, trimmedBase.Length - 1);
            }

            return Path.Combine(destDir, trimmedBase + suffix + ext);
        }

        /// <summary>
        /// 将源文件的最后修改时间与创建时间写回目标文件；写回失败仅记日志不回滚。
        /// </summary>
        public static void PreserveTimestamps(
            string destPath,
            DateTime creationTimeUtc,
            DateTime lastWriteTimeUtc,
            Action<string> warnLogger = null)
        {
            if (string.IsNullOrWhiteSpace(destPath))
            {
                return;
            }

            Action<string> log = warnLogger ?? DefaultTraceWarn;

            try
            {
                File.SetCreationTimeUtc(destPath, creationTimeUtc);
            }
            catch (Exception ex)
            {
                log("写回目标文件 CreationTimeUtc 失败 (" + destPath + "): " + ex.Message);
            }

            try
            {
                File.SetLastWriteTimeUtc(destPath, lastWriteTimeUtc);
            }
            catch (Exception ex)
            {
                log("写回目标文件 LastWriteTimeUtc 失败 (" + destPath + "): " + ex.Message);
            }
        }

        private static void DefaultTraceWarn(string message)
        {
            Trace.TraceWarning(message);
        }

        private static void TryDeleteQuietly(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    DeleteFileClearingReadOnly(path);
                }
            }
            catch
            {
                // 临时文件清理失败不向上抛出
            }
        }
    }
}
