using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace SlideKeeper.Core
{
    /// <summary>
    /// 安全、只读、限流的正文预览文本提取器（严格限读取 <= 256KB、单文件超时 ~500ms、最多提取 500 字），
    /// 仅作为文件名命中“其他”时的分类兜底辅助；异常/加密/损坏静默回退空串。
    /// </summary>
    public static class SlideContentExtractor
    {
        public const int MaxReadBytes = 256 * 1024;
        public const int MaxExtractedChars = 500;
        public const int DefaultTimeoutMs = 500;

        public static string ExtractPreviewText(string filePath, int timeoutMs = DefaultTimeoutMs)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return string.Empty;
            }

            int effectiveTimeoutMs = timeoutMs <= 0 ? DefaultTimeoutMs : timeoutMs;
            Stopwatch sw = Stopwatch.StartNew();

            try
            {
                if (!File.Exists(filePath))
                {
                    return string.Empty;
                }

                string ext = Path.GetExtension(filePath);
                if (string.IsNullOrEmpty(ext))
                {
                    return string.Empty;
                }

                if (string.Equals(ext, ".pptx", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ext, ".ppsx", StringComparison.OrdinalIgnoreCase))
                {
                    return ExtractZipXmlText(filePath, isPresentation: true, sw: sw, timeoutMs: effectiveTimeoutMs);
                }

                if (string.Equals(ext, ".docx", StringComparison.OrdinalIgnoreCase))
                {
                    return ExtractZipXmlText(filePath, isPresentation: false, sw: sw, timeoutMs: effectiveTimeoutMs);
                }

                if (string.Equals(ext, ".wps", StringComparison.OrdinalIgnoreCase) && IsZipHeader(filePath))
                {
                    return ExtractZipXmlText(filePath, isPresentation: false, sw: sw, timeoutMs: effectiveTimeoutMs);
                }

                if (string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    return ExtractPdfPreviewText(filePath, sw, effectiveTimeoutMs);
                }

                return string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static bool IsZipHeader(string filePath)
        {
            try
            {
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    byte[] magic = new byte[4];
                    int read = fs.Read(magic, 0, magic.Length);
                    return read >= 4 && magic[0] == (byte)'P' && magic[1] == (byte)'K';
                }
            }
            catch
            {
                return false;
            }
        }

        private static string ExtractZipXmlText(string filePath, bool isPresentation, Stopwatch sw, int timeoutMs)
        {
            var sb = new StringBuilder(MaxExtractedChars);
            int remainingBudget = MaxReadBytes;

            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var archive = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false))
            {
                List<ZipArchiveEntry> targetEntries = SelectTargetXmlEntries(archive, isPresentation);
                for (int i = 0; i < targetEntries.Count; i++)
                {
                    if (sw.ElapsedMilliseconds >= timeoutMs || sb.Length >= MaxExtractedChars || remainingBudget <= 0)
                    {
                        break;
                    }

                    ZipArchiveEntry entry = targetEntries[i];
                    try
                    {
                        using (Stream rawStream = entry.Open())
                        using (var bounded = new BoundedReadStream(rawStream, remainingBudget))
                        {
                            ExtractTextNodesFromXml(bounded, sb, sw, timeoutMs);
                            remainingBudget -= bounded.BytesReadTotal;
                        }
                    }
                    catch
                    {
                        // 单个 XML 节损坏或超限不影响已有提取片段
                    }
                }
            }

            return NormalizeExtractedText(sb.ToString());
        }

        private static List<ZipArchiveEntry> SelectTargetXmlEntries(ZipArchive archive, bool isPresentation)
        {
            var matched = new List<KeyValuePair<int, ZipArchiveEntry>>();
            if (!isPresentation)
            {
                ZipArchiveEntry docEntry = archive.GetEntry("word/document.xml");
                if (docEntry != null)
                {
                    return new List<ZipArchiveEntry> { docEntry };
                }

                return new List<ZipArchiveEntry>();
            }

            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.FullName))
                {
                    continue;
                }

                string norm = entry.FullName.Replace('\\', '/');
                if (!norm.StartsWith("ppt/slides/slide", StringComparison.OrdinalIgnoreCase) ||
                    !norm.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string numPart = norm.Substring("ppt/slides/slide".Length, norm.Length - "ppt/slides/slide".Length - ".xml".Length);
                if (int.TryParse(numPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int slideNumber) && slideNumber > 0)
                {
                    matched.Add(new KeyValuePair<int, ZipArchiveEntry>(slideNumber, entry));
                }
            }

            matched.Sort((a, b) => a.Key.CompareTo(b.Key));
            var result = new List<ZipArchiveEntry>();
            int limit = Math.Min(5, matched.Count);
            for (int i = 0; i < limit; i++)
            {
                result.Add(matched[i].Value);
            }

            return result;
        }

        private static void ExtractTextNodesFromXml(Stream xmlStream, StringBuilder sb, Stopwatch sw, int timeoutMs)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
                IgnoreWhitespace = true,
                CheckCharacters = false
            };

            using (XmlReader reader = XmlReader.Create(xmlStream, settings))
            {
                while (reader.Read())
                {
                    if (sw.ElapsedMilliseconds >= timeoutMs || sb.Length >= MaxExtractedChars)
                    {
                        break;
                    }

                    if (reader.NodeType == XmlNodeType.Text || reader.NodeType == XmlNodeType.CDATA)
                    {
                        AppendNormalizedFragment(sb, reader.Value);
                    }
                }
            }
        }

        private static string ExtractPdfPreviewText(string filePath, Stopwatch sw, int timeoutMs)
        {
            byte[] rawBytes;
            int rawLength;
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                int toRead = (int)Math.Min(MaxReadBytes, Math.Max(0L, fs.Length));
                if (toRead < 8)
                {
                    return string.Empty;
                }

                rawBytes = new byte[toRead];
                rawLength = 0;
                while (rawLength < toRead)
                {
                    int read = fs.Read(rawBytes, rawLength, toRead - rawLength);
                    if (read <= 0)
                    {
                        break;
                    }

                    rawLength += read;
                }
            }

            if (rawLength < 8 || !HasPdfSignature(rawBytes, rawLength))
            {
                return string.Empty;
            }

            var sb = new StringBuilder(MaxExtractedChars);
            ExtractPdfStringsFromBuffer(rawBytes, 0, rawLength, sb, sw, timeoutMs);

            if (sb.Length < MaxExtractedChars && sw.ElapsedMilliseconds < timeoutMs)
            {
                ExtractFlateStreamsFromPdfBuffer(rawBytes, rawLength, sb, sw, timeoutMs);
            }

            return NormalizeExtractedText(sb.ToString());
        }

        private static bool HasPdfSignature(byte[] buffer, int length)
        {
            int limit = Math.Min(length - 4, 1024);
            for (int i = 0; i <= limit; i++)
            {
                if (buffer[i] == (byte)'%' &&
                    buffer[i + 1] == (byte)'P' &&
                    buffer[i + 2] == (byte)'D' &&
                    buffer[i + 3] == (byte)'F')
                {
                    return true;
                }
            }

            return false;
        }

        private static void ExtractFlateStreamsFromPdfBuffer(
            byte[] rawBytes,
            int rawLength,
            StringBuilder sb,
            Stopwatch sw,
            int timeoutMs)
        {
            byte[] streamMarker = Encoding.ASCII.GetBytes("stream");
            byte[] endStreamMarker = Encoding.ASCII.GetBytes("endstream");
            int pos = 0;
            int remainingDecompressBudget = MaxReadBytes;

            while (pos < rawLength && sw.ElapsedMilliseconds < timeoutMs && sb.Length < MaxExtractedChars && remainingDecompressBudget > 0)
            {
                int streamIdx = IndexOfBytes(rawBytes, pos, rawLength, streamMarker);
                if (streamIdx < 0)
                {
                    break;
                }

                int dataStart = streamIdx + streamMarker.Length;
                if (dataStart < rawLength && rawBytes[dataStart] == (byte)'\r')
                {
                    dataStart++;
                }

                if (dataStart < rawLength && rawBytes[dataStart] == (byte)'\n')
                {
                    dataStart++;
                }
                else
                {
                    pos = dataStart;
                    continue;
                }

                int endIdx = IndexOfBytes(rawBytes, dataStart, rawLength, endStreamMarker);
                int dataEnd = endIdx >= 0 ? endIdx : rawLength;
                int headerCheckStart = Math.Max(0, streamIdx - 320);
                string dictSnippet = Encoding.ASCII.GetString(rawBytes, headerCheckStart, streamIdx - headerCheckStart);
                if (dictSnippet.IndexOf("FlateDecode", StringComparison.OrdinalIgnoreCase) >= 0 && dataEnd - dataStart > 2)
                {
                    int payloadStart = dataStart;
                    if (rawBytes[payloadStart] == 0x78)
                    {
                        payloadStart += 2;
                    }

                    int compressedLen = dataEnd - payloadStart;
                    if (compressedLen > 0)
                    {
                        try
                        {
                            using (var ms = new MemoryStream(rawBytes, payloadStart, compressedLen, writable: false))
                            using (var deflate = new DeflateStream(ms, CompressionMode.Decompress))
                            using (var outMs = new MemoryStream())
                            {
                                byte[] temp = new byte[4096];
                                int cap = Math.Min(remainingDecompressBudget, 128 * 1024);
                                int totalOut = 0;
                                while (totalOut < cap && sw.ElapsedMilliseconds < timeoutMs)
                                {
                                    int r = deflate.Read(temp, 0, Math.Min(temp.Length, cap - totalOut));
                                    if (r <= 0)
                                    {
                                        break;
                                    }

                                    outMs.Write(temp, 0, r);
                                    totalOut += r;
                                }

                                remainingDecompressBudget -= totalOut;
                                byte[] decompressed = outMs.ToArray();
                                ExtractPdfStringsFromBuffer(decompressed, 0, decompressed.Length, sb, sw, timeoutMs);
                            }
                        }
                        catch
                        {
                            // 单个压缩流异常静默跳过
                        }
                    }
                }

                pos = endIdx >= 0 ? endIdx + endStreamMarker.Length : rawLength;
            }
        }

        private static void ExtractPdfStringsFromBuffer(
            byte[] data,
            int offset,
            int length,
            StringBuilder sb,
            Stopwatch sw,
            int timeoutMs)
        {
            int end = Math.Min(data.Length, offset + length);
            var literalBytes = new List<byte>(128);

            for (int i = offset; i < end; i++)
            {
                if (sw.ElapsedMilliseconds >= timeoutMs || sb.Length >= MaxExtractedChars)
                {
                    break;
                }

                byte b = data[i];
                if (b == (byte)'(')
                {
                    literalBytes.Clear();
                    int depth = 1;
                    i++;
                    while (i < end && depth > 0 && literalBytes.Count < 1024)
                    {
                        byte cur = data[i];
                        if (cur == (byte)'\\' && i + 1 < end)
                        {
                            byte next = data[i + 1];
                            if (next == (byte)'n') { literalBytes.Add((byte)'\n'); i += 2; continue; }
                            if (next == (byte)'r') { literalBytes.Add((byte)'\r'); i += 2; continue; }
                            if (next == (byte)'t') { literalBytes.Add((byte)'\t'); i += 2; continue; }
                            if (next == (byte)'b' || next == (byte)'f' || next == (byte)'(' || next == (byte)')' || next == (byte)'\\')
                            {
                                literalBytes.Add(next);
                                i += 2;
                                continue;
                            }

                            literalBytes.Add(next);
                            i += 2;
                            continue;
                        }

                        if (cur == (byte)'(')
                        {
                            depth++;
                        }
                        else if (cur == (byte)')')
                        {
                            depth--;
                            if (depth == 0)
                            {
                                break;
                            }
                        }

                        literalBytes.Add(cur);
                        i++;
                    }

                    if (literalBytes.Count > 0)
                    {
                        string decoded = DecodePdfLiteralBytes(literalBytes.ToArray());
                        AppendPdfSnippetFiltered(sb, decoded);
                    }
                }
                else if (b == (byte)'<' && i + 5 < end && data[i + 1] != (byte)'<')
                {
                    int closeIdx = -1;
                    int searchEnd = Math.Min(end, i + 512);
                    for (int j = i + 1; j < searchEnd; j++)
                    {
                        if (data[j] == (byte)'>')
                        {
                            closeIdx = j;
                            break;
                        }
                    }

                    if (closeIdx > i + 4)
                    {
                        string hexStr = Encoding.ASCII.GetString(data, i + 1, closeIdx - i - 1).Replace(" ", string.Empty);
                        if (hexStr.StartsWith("FEFF", StringComparison.OrdinalIgnoreCase) && hexStr.Length >= 8)
                        {
                            byte[] utf16 = ParseHexBytes(hexStr, 4);
                            if (utf16.Length >= 2)
                            {
                                AppendPdfSnippetFiltered(sb, Encoding.BigEndianUnicode.GetString(utf16));
                            }
                        }

                        i = closeIdx;
                    }
                }
            }
        }

        private static string DecodePdfLiteralBytes(byte[] bytes)
        {
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }

            try
            {
                return Encoding.UTF8.GetString(bytes);
            }
            catch
            {
                return Encoding.Default.GetString(bytes);
            }
        }

        private static byte[] ParseHexBytes(string hex, int startIndex)
        {
            int pairCount = (hex.Length - startIndex) / 2;
            var result = new byte[pairCount];
            int written = 0;
            for (int i = 0; i < pairCount; i++)
            {
                string pair = hex.Substring(startIndex + i * 2, 2);
                if (byte.TryParse(pair, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte val))
                {
                    result[written++] = val;
                }
            }

            if (written == result.Length)
            {
                return result;
            }

            var trimmed = new byte[written];
            Array.Copy(result, trimmed, written);
            return trimmed;
        }

        private static void AppendPdfSnippetFiltered(StringBuilder sb, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            int meaningfulChars = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch >= 0x4E00 && ch <= 0x9FFF)
                {
                    meaningfulChars += 2;
                }
                else if (char.IsLetterOrDigit(ch))
                {
                    meaningfulChars++;
                }
            }

            if (meaningfulChars == 0)
            {
                return;
            }

            AppendNormalizedFragment(sb, text);
        }

        private static void AppendNormalizedFragment(StringBuilder sb, string text)
        {
            if (string.IsNullOrWhiteSpace(text) || sb.Length >= MaxExtractedChars)
            {
                return;
            }

            string trimmed = text.Trim();
            if (trimmed.Length == 0)
            {
                return;
            }

            if (sb.Length > 0 && sb[sb.Length - 1] != ' ')
            {
                sb.Append(' ');
            }

            int remaining = MaxExtractedChars - sb.Length;
            if (trimmed.Length <= remaining)
            {
                sb.Append(trimmed);
            }
            else
            {
                sb.Append(trimmed, 0, remaining);
            }
        }

        private static string NormalizeExtractedText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var sb = new StringBuilder(Math.Min(raw.Length, MaxExtractedChars));
            bool lastSpace = true;
            for (int i = 0; i < raw.Length && sb.Length < MaxExtractedChars; i++)
            {
                char ch = raw[i];
                if (char.IsControl(ch) || char.IsWhiteSpace(ch))
                {
                    if (!lastSpace)
                    {
                        sb.Append(' ');
                        lastSpace = true;
                    }

                    continue;
                }

                sb.Append(ch);
                lastSpace = false;
            }

            return sb.ToString().Trim();
        }

        private static int IndexOfBytes(byte[] haystack, int start, int length, byte[] needle)
        {
            int limit = length - needle.Length;
            for (int i = start; i <= limit; i++)
            {
                bool match = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j])
                    {
                        match = false;
                        break;
                    }
                }

                if (match)
                {
                    return i;
                }
            }

            return -1;
        }

        private sealed class BoundedReadStream : Stream
        {
            private readonly Stream _inner;
            private readonly int _maxBytes;
            private int _bytesRead;

            public BoundedReadStream(Stream inner, int maxBytes)
            {
                _inner = inner;
                _maxBytes = Math.Max(0, maxBytes);
            }

            public int BytesReadTotal => _bytesRead;

            public override bool CanRead => _inner.CanRead;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => _bytesRead;
                set => throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int allowed = _maxBytes - _bytesRead;
                if (allowed <= 0 || count <= 0)
                {
                    return 0;
                }

                int read = _inner.Read(buffer, offset, Math.Min(count, allowed));
                if (read > 0)
                {
                    _bytesRead += read;
                }

                return read;
            }

            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
