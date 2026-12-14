// 纯托管 MS-SHLLINK (.lnk) 二进制解析器，禁止 COM 互操作并支持中文 GBK/UTF-16LE 双路拼接
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SlideKeeper.Core
{
    public static class ShellLinkParser
    {
        private const int ShellLinkHeaderSize = 0x4C;
        private const int MaxLnkFileBytes = 4 * 1024 * 1024;

        private const uint FlagHasLinkTargetIdList = 0x00000001;
        private const uint FlagHasLinkInfo = 0x00000002;
        private const uint FlagHasName = 0x00000004;
        private const uint FlagHasRelativePath = 0x00000008;
        private const uint FlagHasWorkingDir = 0x00000010;
        private const uint FlagHasArguments = 0x00000020;
        private const uint FlagHasIconLocation = 0x00000040;
        private const uint FlagIsUnicode = 0x00000080;
        private const uint FlagForceNoLinkInfo = 0x00000100;

        private const uint LinkInfoMinHeaderSize = 0x1C;
        private const uint LinkInfoUnicodeHeaderSize = 0x24;
        private const uint LinkInfoFlagVolumeIdAndLocalBasePath = 0x00000001;
        private const uint LinkInfoFlagCommonNetworkRelativeLinkAndPathSuffix = 0x00000002;

        private const uint EnvVarBlockSize = 0x00000314;
        private const uint EnvVarBlockSignature = 0xA0000001;
        private const int EnvVarAnsiOffset = 0x08;
        private const int EnvVarAnsiLength = 260;
        private const int EnvVarUnicodeOffset = 0x10C;
        private const int EnvVarUnicodeLength = 520;

        private static readonly char[] PathSeparators = { '\\', '/' };

        public static bool TryParseTarget(string lnkPath, out string targetPath)
        {
            targetPath = null;
            if (string.IsNullOrWhiteSpace(lnkPath))
            {
                return false;
            }

            try
            {
                if (!File.Exists(lnkPath))
                {
                    return false;
                }

                using (var fs = new FileStream(lnkPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length < ShellLinkHeaderSize || fs.Length > MaxLnkFileBytes)
                    {
                        return false;
                    }

                    int length = (int)fs.Length;
                    byte[] data = new byte[length];
                    int totalRead = 0;
                    while (totalRead < length)
                    {
                        int read = fs.Read(data, totalRead, length - totalRead);
                        if (read <= 0)
                        {
                            break;
                        }

                        totalRead += read;
                    }

                    if (totalRead != length)
                    {
                        return false;
                    }

                    return TryParseBytes(data, Path.GetDirectoryName(lnkPath), out targetPath);
                }
            }
            catch
            {
                targetPath = null;
                return false;
            }
        }

        // 供测试工程直接传入内存字节流测试（含无 Unicode 字段的 GBK 老式 .lnk）
        internal static string ParseHeaderForTest(byte[] data)
        {
            string targetPath;
            return TryParseBytes(data, out targetPath) ? targetPath : null;
        }

        internal static bool TryParseBytes(byte[] data, out string targetPath)
        {
            return TryParseBytes(data, null, out targetPath);
        }

        internal static bool TryParseBytes(byte[] data, string lnkDirectory, out string targetPath)
        {
            targetPath = null;
            if (data == null || data.Length < ShellLinkHeaderSize)
            {
                return false;
            }

            try
            {
                uint headerSize = ReadUInt32(data, 0x00);
                if (headerSize != ShellLinkHeaderSize)
                {
                    return false;
                }

                uint linkFlags = ReadUInt32(data, 0x14);
                bool hasIdList = (linkFlags & FlagHasLinkTargetIdList) != 0;
                bool hasLinkInfo = (linkFlags & FlagHasLinkInfo) != 0;
                bool hasName = (linkFlags & FlagHasName) != 0;
                bool hasRelativePath = (linkFlags & FlagHasRelativePath) != 0;
                bool hasWorkingDir = (linkFlags & FlagHasWorkingDir) != 0;
                bool hasArguments = (linkFlags & FlagHasArguments) != 0;
                bool hasIconLocation = (linkFlags & FlagHasIconLocation) != 0;
                bool isUnicode = (linkFlags & FlagIsUnicode) != 0;
                bool forceNoLinkInfo = (linkFlags & FlagForceNoLinkInfo) != 0;

                int offset = ShellLinkHeaderSize;

                // 1) 可选 LinkTargetIDList
                if (hasIdList)
                {
                    if (offset + 2 > data.Length)
                    {
                        return false;
                    }

                    ushort idListSize = ReadUInt16(data, offset);
                    offset += 2;
                    if (offset + idListSize > data.Length)
                    {
                        return false;
                    }

                    offset += idListSize;
                }

                // 2) 可选 LinkInfo（优先 Unicode 段拼接，再退 ANSI 拼接）
                string linkInfoTarget = null;
                if (hasLinkInfo)
                {
                    if (offset + 4 > data.Length)
                    {
                        return false;
                    }

                    uint linkInfoSize = ReadUInt32(data, offset);
                    if (linkInfoSize < LinkInfoMinHeaderSize || (long)offset + linkInfoSize > data.Length)
                    {
                        return false;
                    }

                    if (!forceNoLinkInfo)
                    {
                        if (!TryParseLinkInfo(data, offset, (int)linkInfoSize, out linkInfoTarget))
                        {
                            return false;
                        }
                    }

                    offset += (int)linkInfoSize;
                }

                // 3) StringData（必须按固定顺序读取，IsUnicode 决定计数单位为字符还是字节）
                string relativePath = null;
                string workingDir = null;

                if (hasName)
                {
                    string ignoredName;
                    if (!TryReadCountedString(data, ref offset, isUnicode, out ignoredName))
                    {
                        return false;
                    }
                }

                if (hasRelativePath)
                {
                    if (!TryReadCountedString(data, ref offset, isUnicode, out relativePath))
                    {
                        return false;
                    }
                }

                if (hasWorkingDir)
                {
                    if (!TryReadCountedString(data, ref offset, isUnicode, out workingDir))
                    {
                        return false;
                    }
                }

                if (hasArguments)
                {
                    string ignoredArgs;
                    if (!TryReadCountedString(data, ref offset, isUnicode, out ignoredArgs))
                    {
                        return false;
                    }
                }

                if (hasIconLocation)
                {
                    string ignoredIcon;
                    if (!TryReadCountedString(data, ref offset, isUnicode, out ignoredIcon))
                    {
                        return false;
                    }
                }

                // 4) ExtraData 块（查找 EnvironmentVariableDataBlock 0xA0000001）
                string envTarget = null;
                while (offset + 4 <= data.Length)
                {
                    uint blockSize = ReadUInt32(data, offset);
                    if (blockSize < 4)
                    {
                        break;
                    }

                    if ((long)offset + blockSize > data.Length)
                    {
                        return false;
                    }

                    if (envTarget == null && blockSize == EnvVarBlockSize && offset + 8 <= data.Length)
                    {
                        uint signature = ReadUInt32(data, offset + 4);
                        if (signature == EnvVarBlockSignature)
                        {
                            envTarget = TryReadEnvironmentVariableTarget(data, offset);
                        }
                    }

                    offset += (int)blockSize;
                }

                if (!string.IsNullOrWhiteSpace(linkInfoTarget))
                {
                    targetPath = linkInfoTarget;
                    return true;
                }

                string relativeTarget = ResolveRelativeTarget(relativePath, workingDir, lnkDirectory);
                if (!string.IsNullOrWhiteSpace(relativeTarget))
                {
                    targetPath = relativeTarget;
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(envTarget))
                {
                    targetPath = envTarget;
                    return true;
                }

                return false;
            }
            catch
            {
                targetPath = null;
                return false;
            }
        }

        private static bool TryParseLinkInfo(byte[] data, int start, int size, out string targetPath)
        {
            targetPath = null;
            int end = start + size;

            uint headerSize = ReadUInt32(data, start + 0x04);
            if (headerSize < LinkInfoMinHeaderSize || headerSize > (uint)size)
            {
                return false;
            }

            uint flags = ReadUInt32(data, start + 0x08);
            uint localBaseOffset = ReadUInt32(data, start + 0x10);
            uint networkLinkOffset = ReadUInt32(data, start + 0x14);
            uint commonSuffixOffset = ReadUInt32(data, start + 0x18);

            bool hasLocalBase = (flags & LinkInfoFlagVolumeIdAndLocalBasePath) != 0;
            bool hasNetwork = (flags & LinkInfoFlagCommonNetworkRelativeLinkAndPathSuffix) != 0;

            string baseUnicode = null;
            string suffixUnicode = null;

            if (headerSize >= LinkInfoUnicodeHeaderSize && start + (int)LinkInfoUnicodeHeaderSize <= end)
            {
                uint localBaseUnicodeOffset = ReadUInt32(data, start + 0x1C);
                uint commonSuffixUnicodeOffset = ReadUInt32(data, start + 0x20);

                if (hasLocalBase && IsValidOffset(localBaseUnicodeOffset, headerSize, (uint)size))
                {
                    baseUnicode = ReadNullTerminatedUnicode(data, start + (int)localBaseUnicodeOffset, end);
                }

                if (IsValidOffset(commonSuffixUnicodeOffset, headerSize, (uint)size))
                {
                    suffixUnicode = ReadNullTerminatedUnicode(data, start + (int)commonSuffixUnicodeOffset, end);
                }
            }

            string baseAnsi = null;
            string suffixAnsi = null;

            if (hasLocalBase && IsValidOffset(localBaseOffset, headerSize, (uint)size))
            {
                baseAnsi = ReadNullTerminatedAnsi(data, start + (int)localBaseOffset, end);
            }

            if (IsValidOffset(commonSuffixOffset, headerSize, (uint)size))
            {
                suffixAnsi = ReadNullTerminatedAnsi(data, start + (int)commonSuffixOffset, end);
            }

            // 必须拼接 LocalBasePath(+Unicode) 与 CommonPathSuffix(+Unicode)
            if (!string.IsNullOrEmpty(baseUnicode))
            {
                string effectiveSuffix = suffixUnicode != null ? suffixUnicode : (suffixAnsi ?? string.Empty);
                targetPath = CombineLinkPathParts(baseUnicode, effectiveSuffix);
                return true;
            }

            if (!string.IsNullOrEmpty(baseAnsi))
            {
                string effectiveSuffix = suffixAnsi ?? string.Empty;
                targetPath = CombineLinkPathParts(baseAnsi, effectiveSuffix);
                return true;
            }

            if (hasNetwork && IsValidOffset(networkLinkOffset, headerSize, (uint)size))
            {
                string netName = TryReadNetworkShareName(data, start + (int)networkLinkOffset, end);
                if (!string.IsNullOrEmpty(netName))
                {
                    string effectiveSuffix = suffixUnicode != null ? suffixUnicode : (suffixAnsi ?? string.Empty);
                    targetPath = CombineLinkPathParts(netName, effectiveSuffix);
                    return true;
                }
            }

            return true;
        }

        private static string TryReadNetworkShareName(byte[] data, int netStart, int linkInfoEnd)
        {
            if (netStart + 0x14 > linkInfoEnd)
            {
                return null;
            }

            uint netSize = ReadUInt32(data, netStart);
            if (netSize < 0x14 || (long)netStart + netSize > linkInfoEnd)
            {
                return null;
            }

            int netEnd = netStart + (int)netSize;
            uint netNameOffset = ReadUInt32(data, netStart + 0x08);
            if (netNameOffset > 0x14 && netStart + 0x18 <= netEnd)
            {
                uint netNameUnicodeOffset = ReadUInt32(data, netStart + 0x14);
                if (netNameUnicodeOffset >= 0x18 && netNameUnicodeOffset < netSize)
                {
                    string unicodeNet = ReadNullTerminatedUnicode(data, netStart + (int)netNameUnicodeOffset, netEnd);
                    if (!string.IsNullOrEmpty(unicodeNet))
                    {
                        return unicodeNet;
                    }
                }
            }

            if (netNameOffset >= 0x14 && netNameOffset < netSize)
            {
                return ReadNullTerminatedAnsi(data, netStart + (int)netNameOffset, netEnd);
            }

            return null;
        }

        private static string TryReadEnvironmentVariableTarget(byte[] data, int blockStart)
        {
            string unicodeValue = ReadNullTerminatedUnicode(
                data,
                blockStart + EnvVarUnicodeOffset,
                blockStart + EnvVarUnicodeOffset + EnvVarUnicodeLength);

            string raw = !string.IsNullOrWhiteSpace(unicodeValue)
                ? unicodeValue
                : ReadNullTerminatedAnsi(
                    data,
                    blockStart + EnvVarAnsiOffset,
                    blockStart + EnvVarAnsiOffset + EnvVarAnsiLength);

            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            return Environment.ExpandEnvironmentVariables(raw);
        }

        private static string ResolveRelativeTarget(string relativePath, string workingDir, string lnkDirectory)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                return null;
            }

            try
            {
                // 手工识别 Windows 盘符路径与根目录路径，避免 Linux/Mono 下 Path.IsPathRooted/Path.GetFullPath 误拼工作目录
                if (IsRootedTargetPath(relativePath))
                {
                    return relativePath;
                }

                string baseDir = !string.IsNullOrWhiteSpace(workingDir) ? workingDir : lnkDirectory;
                if (!string.IsNullOrWhiteSpace(baseDir))
                {
                    return CombineAndNormalizePath(baseDir, relativePath);
                }

                return relativePath;
            }
            catch
            {
                return relativePath;
            }
        }

        private static bool IsRootedTargetPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            if (IsDirectorySeparator(path[0]))
            {
                return true;
            }

            return IsWindowsDriveRooted(path);
        }

        private static bool IsWindowsDriveRooted(string path)
        {
            return path.Length >= 3
                && IsAsciiLetter(path[0])
                && path[1] == ':'
                && IsDirectorySeparator(path[2]);
        }

        private static bool IsUncPath(string path)
        {
            return path.Length >= 2
                && IsDirectorySeparator(path[0])
                && IsDirectorySeparator(path[1]);
        }

        private static bool IsAsciiLetter(char ch)
        {
            return (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z');
        }

        private static bool IsDirectorySeparator(char ch)
        {
            return ch == '\\' || ch == '/';
        }

        private static string CombineAndNormalizePath(string baseDir, string relativePath)
        {
            char separator = DetectPreferredSeparator(baseDir, relativePath);
            string rootPrefix = string.Empty;
            string baseRemainder = baseDir;
            bool isRooted = false;

            if (IsWindowsDriveRooted(baseDir))
            {
                separator = '\\';
                isRooted = true;
                rootPrefix = baseDir.Substring(0, 2) + "\\";
                baseRemainder = baseDir.Substring(3);
            }
            else if (IsUncPath(baseDir))
            {
                separator = '\\';
                isRooted = true;
                int uncRemainderStart;
                rootPrefix = ExtractUncRoot(baseDir, out uncRemainderStart);
                baseRemainder = uncRemainderStart < baseDir.Length
                    ? baseDir.Substring(uncRemainderStart)
                    : string.Empty;
            }
            else if (IsDirectorySeparator(baseDir[0]))
            {
                isRooted = true;
                separator = baseDir[0];
                rootPrefix = separator.ToString();
                baseRemainder = baseDir.Substring(1);
            }

            var segments = new List<string>();
            AppendNormalizedSegments(segments, baseRemainder, isRooted);
            AppendNormalizedSegments(segments, relativePath, isRooted);

            if (segments.Count == 0)
            {
                return isRooted ? rootPrefix : ".";
            }

            string joined = string.Join(separator.ToString(), segments.ToArray());
            if (string.IsNullOrEmpty(rootPrefix))
            {
                return joined;
            }

            if (IsDirectorySeparator(rootPrefix[rootPrefix.Length - 1]))
            {
                return rootPrefix + joined;
            }

            return rootPrefix + separator + joined;
        }

        private static char DetectPreferredSeparator(string baseDir, string relativePath)
        {
            if (baseDir.Length >= 2 && IsAsciiLetter(baseDir[0]) && baseDir[1] == ':')
            {
                return '\\';
            }

            if (baseDir.IndexOf('\\') >= 0)
            {
                return '\\';
            }

            if (baseDir.IndexOf('/') >= 0)
            {
                return '/';
            }

            if (relativePath.IndexOf('\\') >= 0)
            {
                return '\\';
            }

            if (relativePath.IndexOf('/') >= 0)
            {
                return '/';
            }

            return Path.DirectorySeparatorChar;
        }

        private static string ExtractUncRoot(string path, out int remainderStart)
        {
            int index = 2;
            while (index < path.Length && IsDirectorySeparator(path[index]))
            {
                index++;
            }

            int serverStart = index;
            while (index < path.Length && !IsDirectorySeparator(path[index]))
            {
                index++;
            }

            string server = index > serverStart ? path.Substring(serverStart, index - serverStart) : string.Empty;

            while (index < path.Length && IsDirectorySeparator(path[index]))
            {
                index++;
            }

            int shareStart = index;
            while (index < path.Length && !IsDirectorySeparator(path[index]))
            {
                index++;
            }

            string share = index > shareStart ? path.Substring(shareStart, index - shareStart) : string.Empty;
            remainderStart = index;

            if (server.Length == 0)
            {
                return "\\\\";
            }

            if (share.Length == 0)
            {
                return "\\\\" + server;
            }

            return "\\\\" + server + "\\" + share;
        }

        private static void AppendNormalizedSegments(List<string> segments, string pathPart, bool isRooted)
        {
            if (string.IsNullOrEmpty(pathPart))
            {
                return;
            }

            string[] parts = pathPart.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part == ".")
                {
                    continue;
                }

                if (part == "..")
                {
                    if (segments.Count > 0 && segments[segments.Count - 1] != "..")
                    {
                        segments.RemoveAt(segments.Count - 1);
                    }
                    else if (!isRooted)
                    {
                        segments.Add("..");
                    }

                    continue;
                }

                segments.Add(part);
            }
        }

        private static string CombineLinkPathParts(string basePath, string suffix)
        {
            if (string.IsNullOrEmpty(suffix))
            {
                return basePath;
            }

            if (string.IsNullOrEmpty(basePath))
            {
                return suffix;
            }

            bool baseHasSep = basePath[basePath.Length - 1] == '\\' || basePath[basePath.Length - 1] == '/';
            bool suffixHasSep = suffix[0] == '\\' || suffix[0] == '/';

            if (baseHasSep && suffixHasSep)
            {
                return basePath + suffix.TrimStart('\\', '/');
            }

            if (!baseHasSep && !suffixHasSep)
            {
                return basePath + "\\" + suffix;
            }

            return basePath + suffix;
        }

        private static bool TryReadCountedString(byte[] data, ref int offset, bool isUnicode, out string value)
        {
            value = null;
            if (offset + 2 > data.Length)
            {
                return false;
            }

            ushort count = ReadUInt16(data, offset);
            offset += 2;

            int byteLength = isUnicode ? count * 2 : count;
            if ((long)offset + byteLength > data.Length)
            {
                return false;
            }

            if (byteLength == 0)
            {
                value = string.Empty;
                return true;
            }

            value = isUnicode
                ? Encoding.Unicode.GetString(data, offset, byteLength)
                : DecodeAnsiBytes(data, offset, byteLength);

            offset += byteLength;
            return true;
        }

        private static string ReadNullTerminatedUnicode(byte[] data, int start, int endExclusive)
        {
            if (start < 0 || start >= endExclusive)
            {
                return null;
            }

            for (int i = start; i + 1 < endExclusive; i += 2)
            {
                if (data[i] == 0 && data[i + 1] == 0)
                {
                    return i == start ? string.Empty : Encoding.Unicode.GetString(data, start, i - start);
                }
            }

            return null;
        }

        private static string ReadNullTerminatedAnsi(byte[] data, int start, int endExclusive)
        {
            if (start < 0 || start >= endExclusive)
            {
                return null;
            }

            for (int i = start; i < endExclusive; i++)
            {
                if (data[i] == 0)
                {
                    return i == start ? string.Empty : DecodeAnsiBytes(data, start, i - start);
                }
            }

            return null;
        }

        private static string DecodeAnsiBytes(byte[] data, int start, int length)
        {
            Encoding defaultEnc = Encoding.Default;
            if (defaultEnc.CodePage == 936 || defaultEnc.CodePage == 54936)
            {
                return defaultEnc.GetString(data, start, length);
            }

            // 英文系统（如 CI windows-latest 代码页 1252）下遇到高字节时优先按严格 GBK 解码
            bool hasNonAscii = false;
            for (int i = start; i < start + length; i++)
            {
                if (data[i] >= 0x80)
                {
                    hasNonAscii = true;
                    break;
                }
            }

            if (hasNonAscii)
            {
                try
                {
                    Encoding strictGbk = Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                    return strictGbk.GetString(data, start, length);
                }
                catch
                {
                    // 非合法 GBK 序列时退回系统默认代码页
                }
            }

            return defaultEnc.GetString(data, start, length);
        }

        private static bool IsValidOffset(uint fieldOffset, uint minOffset, uint limit)
        {
            return fieldOffset >= minOffset && fieldOffset < limit;
        }

        private static ushort ReadUInt16(byte[] data, int offset)
        {
            return (ushort)(data[offset] | (data[offset + 1] << 8));
        }

        private static uint ReadUInt32(byte[] data, int offset)
        {
            return (uint)(data[offset]
                | (data[offset + 1] << 8)
                | (data[offset + 2] << 16)
                | (data[offset + 3] << 24));
        }
    }
}
