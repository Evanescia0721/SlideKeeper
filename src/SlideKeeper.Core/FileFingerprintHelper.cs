using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace SlideKeeper.Core
{
    /// <summary>
    /// 基于“首 64KB + 尾 64KB + 文件总大小”的快速内容指纹工具，避免大课件全量哈希导致 I/O 抖动。
    /// </summary>
    public static class FileFingerprintHelper
    {
        public const int SampleChunkBytes = 65536;
        private const int FullHashBufferBytes = SampleChunkBytes;

        public static bool TryComputeFingerprint(string filePath, out string fingerprintHex)
        {
            fingerprintHex = string.Empty;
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

                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, SampleChunkBytes))
                using (SHA256 sha = SHA256.Create())
                {
                    long totalLength = fs.Length;
                    byte[] buffer = new byte[SampleChunkBytes];

                    if (totalLength > 0)
                    {
                        int headTarget = (int)Math.Min(SampleChunkBytes, totalLength);
                        int headRead = ReadExactly(fs, buffer, headTarget);
                        if (headRead > 0)
                        {
                            sha.TransformBlock(buffer, 0, headRead, buffer, 0);
                        }

                        if (totalLength > SampleChunkBytes)
                        {
                            fs.Seek(-SampleChunkBytes, SeekOrigin.End);
                            int tailRead = ReadExactly(fs, buffer, SampleChunkBytes);
                            if (tailRead > 0)
                            {
                                sha.TransformBlock(buffer, 0, tailRead, buffer, 0);
                            }
                        }
                    }

                    byte[] sizeBytes = new byte[8];
                    ulong remaining = (ulong)(totalLength < 0 ? 0 : totalLength);
                    for (int i = 0; i < 8; i++)
                    {
                        sizeBytes[i] = (byte)(remaining & 0xFF);
                        remaining >>= 8;
                    }

                    sha.TransformFinalBlock(sizeBytes, 0, sizeBytes.Length);
                    byte[] hash = sha.Hash;
                    if (hash == null || hash.Length == 0)
                    {
                        return false;
                    }

                    var hexChars = new char[hash.Length * 2];
                    const string hexAlphabet = "0123456789abcdef";
                    for (int i = 0; i < hash.Length; i++)
                    {
                        hexChars[i * 2] = hexAlphabet[hash[i] >> 4];
                        hexChars[i * 2 + 1] = hexAlphabet[hash[i] & 0x0F];
                    }

                    fingerprintHex = new string(hexChars);
                    return true;
                }
            }
            catch
            {
                fingerprintHex = string.Empty;
                return false;
            }
        }

        public static bool TryAreFingerprintsEqual(string pathA, string pathB)
        {
            if (string.IsNullOrWhiteSpace(pathA) || string.IsNullOrWhiteSpace(pathB))
            {
                return false;
            }

            if (!TryComputeFingerprint(pathA, out string fpA) || !TryComputeFingerprint(pathB, out string fpB))
            {
                return false;
            }

            return string.Equals(fpA, fpB, StringComparison.Ordinal);
        }

        /// <summary>
        /// 流式比对两个文件的全量 SHA-256 哈希；任一路径无效、文件大小不等或读取异常均返回 false。
        /// </summary>
        public static bool TryAreContentsIdentical(string pathA, string pathB)
        {
            if (string.IsNullOrWhiteSpace(pathA) || string.IsNullOrWhiteSpace(pathB))
            {
                return false;
            }

            try
            {
                var infoA = new FileInfo(pathA);
                var infoB = new FileInfo(pathB);
                if (!infoA.Exists || !infoB.Exists || infoA.Length != infoB.Length)
                {
                    return false;
                }

                long expectedLength = infoA.Length;
                if (!TryComputeFullSha256(pathA, expectedLength, out byte[] hashA) ||
                    !TryComputeFullSha256(pathB, expectedLength, out byte[] hashB))
                {
                    return false;
                }

                return AreHashesEqual(hashA, hashB);
            }
            catch
            {
                return false;
            }
        }

        private static bool TryComputeFullSha256(string filePath, long expectedLength, out byte[] hash)
        {
            hash = null;
            try
            {
                using (var fs = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete,
                    FullHashBufferBytes,
                    FileOptions.SequentialScan))
                using (SHA256 sha = SHA256.Create())
                {
                    if (fs.Length != expectedLength)
                    {
                        return false;
                    }

                    byte[] buffer = new byte[FullHashBufferBytes];
                    long totalRead = 0;
                    int bytesRead;
                    while ((bytesRead = fs.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        sha.TransformBlock(buffer, 0, bytesRead, null, 0);
                        totalRead += bytesRead;
                    }

                    if (totalRead != expectedLength)
                    {
                        return false;
                    }

                    sha.TransformFinalBlock(buffer, 0, 0);
                    byte[] computed = sha.Hash;
                    if (computed == null || computed.Length == 0)
                    {
                        return false;
                    }

                    hash = computed;
                    return true;
                }
            }
            catch
            {
                hash = null;
                return false;
            }
        }

        private static bool AreHashesEqual(byte[] hashA, byte[] hashB)
        {
            if (hashA == null || hashB == null || hashA.Length == 0 || hashA.Length != hashB.Length)
            {
                return false;
            }

            for (int i = 0; i < hashA.Length; i++)
            {
                if (hashA[i] != hashB[i])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 先从索引（或无索引时回退库目录磁盘）筛出同 SizeBytes 候选，抽样指纹命中后再经全量内容确认。
        /// </summary>
        public static bool FindDuplicateInLibrary(string libraryRoot, string srcFilePath, out string matchedDestPath)
        {
            SourceFileSnapshot unusedSnapshot;
            return FindDuplicateInLibrary(libraryRoot, srcFilePath, out matchedDestPath, out unusedSnapshot);
        }

        /// <summary>
        /// 先从索引（或无索引时回退库目录磁盘）筛出同 SizeBytes 候选，抽样指纹命中后再经全量内容确认，并记录判重哈希时的源文件大小与修改时间快照。
        /// </summary>
        public static bool FindDuplicateInLibrary(
            string libraryRoot,
            string srcFilePath,
            out string matchedDestPath,
            out SourceFileSnapshot sourceSnapshotAtHash)
        {
            matchedDestPath = null;
            sourceSnapshotAtHash = null;
            if (string.IsNullOrWhiteSpace(libraryRoot) || string.IsNullOrWhiteSpace(srcFilePath))
            {
                return false;
            }

            FileInfo srcInfo;
            try
            {
                srcInfo = new FileInfo(srcFilePath);
                if (!srcInfo.Exists)
                {
                    return false;
                }

                sourceSnapshotAtHash = new SourceFileSnapshot
                {
                    SizeBytes = srcInfo.Length,
                    LastWriteTimeUtc = srcInfo.LastWriteTimeUtc
                };
            }
            catch
            {
                sourceSnapshotAtHash = null;
                return false;
            }

            long srcSize = sourceSnapshotAtHash.SizeBytes;
            string normalizedSrc = TryNormalizeFullPath(srcFilePath);

            List<string> candidates = LibraryIndexManager.FindCandidatePathsBySize(libraryRoot, srcSize);
            if (candidates == null)
            {
                candidates = ScanLibraryCandidatesBySize(libraryRoot, srcSize);
            }

            if (candidates == null || candidates.Count == 0)
            {
                return false;
            }

            var filtered = new List<string>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++)
            {
                string cand = candidates[i];
                if (string.IsNullOrWhiteSpace(cand))
                {
                    continue;
                }

                string normalizedCand = TryNormalizeFullPath(cand);
                if (!string.IsNullOrEmpty(normalizedSrc) &&
                    string.Equals(normalizedSrc, normalizedCand, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (File.Exists(cand))
                {
                    filtered.Add(cand);
                }
            }

            if (filtered.Count == 0)
            {
                return false;
            }

            if (!TryComputeFingerprint(srcFilePath, out string srcFp))
            {
                return false;
            }

            for (int i = 0; i < filtered.Count; i++)
            {
                string cand = filtered[i];
                if (TryComputeFingerprint(cand, out string candFp) &&
                    string.Equals(srcFp, candFp, StringComparison.Ordinal) &&
                    TryAreContentsIdentical(srcFilePath, cand))
                {
                    matchedDestPath = cand;
                    return true;
                }
            }

            return false;
        }

        private static List<string> ScanLibraryCandidatesBySize(string libraryRoot, long targetSize)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(libraryRoot) || !Directory.Exists(libraryRoot))
            {
                return result;
            }

            try
            {
                var stack = new Stack<string>();
                stack.Push(libraryRoot.Trim());
                while (stack.Count > 0)
                {
                    string dir = stack.Pop();
                    string[] subDirs;
                    try
                    {
                        subDirs = Directory.GetDirectories(dir);
                    }
                    catch
                    {
                        continue;
                    }

                    for (int i = 0; i < subDirs.Length; i++)
                    {
                        string name = Path.GetFileName(subDirs[i]);
                        if (string.Equals(name, "_Config", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        stack.Push(subDirs[i]);
                    }

                    string[] files;
                    try
                    {
                        files = Directory.GetFiles(dir);
                    }
                    catch
                    {
                        continue;
                    }

                    for (int i = 0; i < files.Length; i++)
                    {
                        string f = files[i];
                        string fileName = Path.GetFileName(f);
                        if (string.IsNullOrEmpty(fileName) ||
                            fileName.StartsWith("~$", StringComparison.Ordinal) ||
                            fileName.StartsWith(".", StringComparison.Ordinal) ||
                            fileName.StartsWith("~", StringComparison.Ordinal) ||
                            fileName.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        try
                        {
                            if (new FileInfo(f).Length == targetSize)
                            {
                                result.Add(f);
                            }
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch
            {
            }

            return result;
        }

        private static int ReadExactly(Stream stream, byte[] buffer, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, total, count - total);
                if (read <= 0)
                {
                    break;
                }

                total += read;
            }

            return total;
        }

        private static string TryNormalizeFullPath(string path)
        {
            try
            {
                return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch
            {
                return path ?? string.Empty;
            }
        }
    }
}
