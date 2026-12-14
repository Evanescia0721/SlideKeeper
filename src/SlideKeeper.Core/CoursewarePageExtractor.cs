using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core
{
    /// <summary>
    /// 只读、零外部依赖的课件分页提取器：支持 .pptx 与 .docx 按页拆解文本及图片条目元数据；
    /// 任何异常、损坏或不支持的格式均静默降级返回空列表或 null，绝不向外抛异常。
    /// </summary>
    public static class CoursewarePageExtractor
    {
        public const int MaxPages = 300;
        public const int MaxPageTextLength = 8000;
        public const int MaxFirstLineLength = 60;

        private const string PresentationEntryPath = "ppt/presentation.xml";
        private const string PresentationRelsEntryPath = "ppt/_rels/presentation.xml.rels";
        private const string WordDocumentEntryPath = "word/document.xml";
        private const string SlideEntryPrefix = "ppt/slides/slide";
        private const string XmlExtension = ".xml";

        private static readonly char[] LineBreakChars = new[] { '\r', '\n' };

        public static List<CoursePage> ExtractPages(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return new List<CoursePage>();
            }

            try
            {
                if (!File.Exists(filePath))
                {
                    return new List<CoursePage>();
                }

                string ext = Path.GetExtension(filePath);
                if (string.Equals(ext, ".pptx", StringComparison.OrdinalIgnoreCase))
                {
                    return ExtractPptxPages(filePath);
                }

                if (string.Equals(ext, ".docx", StringComparison.OrdinalIgnoreCase))
                {
                    return ExtractDocxPages(filePath);
                }

                return new List<CoursePage>();
            }
            catch
            {
                return new List<CoursePage>();
            }
        }

        public static byte[] ExtractEntryBytes(string filePath, string entryName, int maxBytes)
        {
            if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(entryName) || maxBytes < 0)
            {
                return null;
            }

            try
            {
                if (!File.Exists(filePath))
                {
                    return null;
                }

                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var archive = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false))
                {
                    ZipArchiveEntry entry = FindEntry(archive, entryName);
                    if (entry == null || entry.Length > maxBytes)
                    {
                        return null;
                    }

                    using (Stream stream = entry.Open())
                    using (var ms = new MemoryStream())
                    {
                        byte[] buffer = new byte[8192];
                        int totalRead = 0;
                        while (true)
                        {
                            int read = stream.Read(buffer, 0, buffer.Length);
                            if (read <= 0)
                            {
                                break;
                            }

                            if (totalRead + read > maxBytes)
                            {
                                return null;
                            }

                            ms.Write(buffer, 0, read);
                            totalRead += read;
                        }

                        return ms.ToArray();
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static List<CoursePage> ExtractPptxPages(string filePath)
        {
            var pages = new List<CoursePage>();
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var archive = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false))
            {
                List<ZipArchiveEntry> slideEntries = ResolvePptxSlideEntries(archive);
                int pageLimit = Math.Min(MaxPages, slideEntries.Count);
                for (int i = 0; i < pageLimit; i++)
                {
                    ZipArchiveEntry slideEntry = slideEntries[i];
                    List<string> paragraphs = ExtractPptxSlideParagraphs(slideEntry);

                    string largestImageEntryName;
                    List<string> imageEntryNames = ExtractPptxSlideImages(archive, slideEntry, out largestImageEntryName);

                    pages.Add(BuildCoursePage(i + 1, paragraphs, imageEntryNames, largestImageEntryName));
                }
            }

            return pages;
        }

        private static List<ZipArchiveEntry> ResolvePptxSlideEntries(ZipArchive archive)
        {
            List<ZipArchiveEntry> ordered = TryResolveSlidesFromPresentation(archive);
            if (ordered != null && ordered.Count > 0)
            {
                return ordered;
            }

            return CollectSlidesByNumberFallback(archive);
        }

        private static List<ZipArchiveEntry> TryResolveSlidesFromPresentation(ZipArchive archive)
        {
            try
            {
                ZipArchiveEntry presEntry = FindEntry(archive, PresentationEntryPath);
                ZipArchiveEntry relsEntry = FindEntry(archive, PresentationRelsEntryPath);
                if (presEntry == null || relsEntry == null)
                {
                    return null;
                }

                Dictionary<string, string> relMap = ParseRelationships(relsEntry, "ppt/", null);
                if (relMap.Count == 0)
                {
                    return null;
                }

                var result = new List<ZipArchiveEntry>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (Stream presStream = presEntry.Open())
                using (XmlReader reader = CreateSafeXmlReader(presStream))
                {
                    while (reader.Read())
                    {
                        if (reader.NodeType != XmlNodeType.Element ||
                            !string.Equals(reader.LocalName, "sldId", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        string rId = ReadRelationshipIdAttribute(reader);
                        if (string.IsNullOrWhiteSpace(rId))
                        {
                            continue;
                        }

                        string targetEntryPath;
                        if (!relMap.TryGetValue(rId, out targetEntryPath))
                        {
                            continue;
                        }

                        ZipArchiveEntry slideEntry = FindEntry(archive, targetEntryPath);
                        if (slideEntry == null)
                        {
                            continue;
                        }

                        string canonical = NormalizeEntryName(slideEntry.FullName);
                        if (seen.Add(canonical))
                        {
                            result.Add(slideEntry);
                        }
                    }
                }

                return result;
            }
            catch
            {
                return null;
            }
        }

        private static List<ZipArchiveEntry> CollectSlidesByNumberFallback(ZipArchive archive)
        {
            var numbered = new List<KeyValuePair<int, ZipArchiveEntry>>();
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.FullName))
                {
                    continue;
                }

                string norm = NormalizeEntryName(entry.FullName);
                if (!norm.StartsWith(SlideEntryPrefix, StringComparison.OrdinalIgnoreCase) ||
                    !norm.EndsWith(XmlExtension, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string numPart = norm.Substring(
                    SlideEntryPrefix.Length,
                    norm.Length - SlideEntryPrefix.Length - XmlExtension.Length);
                int slideNumber;
                if (int.TryParse(numPart, NumberStyles.None, CultureInfo.InvariantCulture, out slideNumber) && slideNumber > 0)
                {
                    numbered.Add(new KeyValuePair<int, ZipArchiveEntry>(slideNumber, entry));
                }
            }

            numbered.Sort((a, b) => a.Key.CompareTo(b.Key));
            var result = new List<ZipArchiveEntry>(numbered.Count);
            for (int i = 0; i < numbered.Count; i++)
            {
                result.Add(numbered[i].Value);
            }

            return result;
        }

        private static List<string> ExtractPptxSlideParagraphs(ZipArchiveEntry slideEntry)
        {
            var paragraphs = new List<string>();
            if (slideEntry == null)
            {
                return paragraphs;
            }

            try
            {
                var paraBuilder = new StringBuilder();
                int totalChars = 0;
                bool inParagraph = false;
                int paragraphDepth = -1;
                bool inText = false;
                int textDepth = -1;

                using (Stream stream = slideEntry.Open())
                using (XmlReader reader = CreateSafeXmlReader(stream))
                {
                    while (reader.Read())
                    {
                        if (reader.NodeType == XmlNodeType.Element)
                        {
                            if (!inParagraph && string.Equals(reader.LocalName, "p", StringComparison.Ordinal))
                            {
                                if (!reader.IsEmptyElement)
                                {
                                    inParagraph = true;
                                    paragraphDepth = reader.Depth;
                                    paraBuilder.Clear();
                                }
                            }
                            else if (inParagraph && !inText && string.Equals(reader.LocalName, "t", StringComparison.Ordinal))
                            {
                                if (!reader.IsEmptyElement)
                                {
                                    inText = true;
                                    textDepth = reader.Depth;
                                }
                            }
                        }
                        else if (inText && IsTextContentNode(reader.NodeType))
                        {
                            AppendBoundedParagraphText(paraBuilder, reader.Value, MaxPageTextLength - totalChars);
                        }
                        else if (reader.NodeType == XmlNodeType.EndElement)
                        {
                            if (inText && reader.Depth == textDepth && string.Equals(reader.LocalName, "t", StringComparison.Ordinal))
                            {
                                inText = false;
                                textDepth = -1;
                            }
                            else if (inParagraph && reader.Depth == paragraphDepth && string.Equals(reader.LocalName, "p", StringComparison.Ordinal))
                            {
                                inParagraph = false;
                                paragraphDepth = -1;

                                string paraText = paraBuilder.ToString();
                                if (!string.IsNullOrWhiteSpace(paraText))
                                {
                                    paragraphs.Add(paraText);
                                    totalChars += paraText.Length + 1;
                                    if (totalChars >= MaxPageTextLength)
                                    {
                                        break;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // 单页 XML 损坏时返回已读部分或空段落，不影响其他页
            }

            return paragraphs;
        }

        private static List<string> ExtractPptxSlideImages(
            ZipArchive archive,
            ZipArchiveEntry slideEntry,
            out string largestImageEntryName)
        {
            var imageEntryNames = new List<string>();
            largestImageEntryName = null;

            if (archive == null || slideEntry == null)
            {
                return imageEntryNames;
            }

            try
            {
                string slideNorm = NormalizeEntryName(slideEntry.FullName);
                string slideDir = GetParentDirectory(slideNorm);
                string relsPath = BuildRelsEntryPath(slideNorm);
                ZipArchiveEntry relsEntry = FindEntry(archive, relsPath);
                if (relsEntry == null)
                {
                    return imageEntryNames;
                }

                Dictionary<string, string> imageRels = ParseRelationships(relsEntry, slideDir, IsImageRelationshipType);
                if (imageRels.Count == 0)
                {
                    return imageEntryNames;
                }

                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long largestLength = -1;

                foreach (KeyValuePair<string, string> kv in imageRels)
                {
                    ZipArchiveEntry imgEntry = FindEntry(archive, kv.Value);
                    if (imgEntry == null)
                    {
                        continue;
                    }

                    string canonicalName = NormalizeEntryName(imgEntry.FullName);
                    if (seen.Add(canonicalName))
                    {
                        imageEntryNames.Add(canonicalName);
                    }

                    try
                    {
                        long len = imgEntry.Length;
                        if (largestImageEntryName == null || len > largestLength)
                        {
                            largestLength = len;
                            largestImageEntryName = canonicalName;
                        }
                    }
                    catch
                    {
                        // 单个压缩包条目头异常时跳过大小比较
                    }
                }
            }
            catch
            {
                // 关系 XML 损坏时保留已有结果不抛异常
            }

            return imageEntryNames;
        }

        private static List<CoursePage> ExtractDocxPages(string filePath)
        {
            var pages = new List<CoursePage>();
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var archive = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false))
            {
                ZipArchiveEntry docEntry = FindEntry(archive, WordDocumentEntryPath);
                if (docEntry == null)
                {
                    return pages;
                }

                var currentGroup = new List<string>();
                int currentGroupChars = 0;
                var paraBuilder = new StringBuilder();
                bool inParagraph = false;
                int paragraphDepth = -1;
                bool inText = false;
                int textDepth = -1;
                bool isHeading = false;
                bool hasPageBreakAfter = false;

                using (Stream stream = docEntry.Open())
                using (XmlReader reader = CreateSafeXmlReader(stream))
                {
                    while (reader.Read())
                    {
                        if (reader.NodeType == XmlNodeType.Element)
                        {
                            if (!inParagraph && string.Equals(reader.LocalName, "p", StringComparison.Ordinal))
                            {
                                if (!reader.IsEmptyElement)
                                {
                                    inParagraph = true;
                                    paragraphDepth = reader.Depth;
                                    paraBuilder.Clear();
                                    isHeading = false;
                                    hasPageBreakAfter = false;
                                }
                            }
                            else if (inParagraph)
                            {
                                if (!inText && string.Equals(reader.LocalName, "t", StringComparison.Ordinal))
                                {
                                    if (!reader.IsEmptyElement)
                                    {
                                        inText = true;
                                        textDepth = reader.Depth;
                                    }
                                }
                                else if (string.Equals(reader.LocalName, "pStyle", StringComparison.Ordinal))
                                {
                                    string styleVal = ReadAttributeByLocalName(reader, "val", StringComparison.OrdinalIgnoreCase);
                                    if (IsHeadingStyleValue(styleVal))
                                    {
                                        isHeading = true;
                                    }
                                }
                                else if (string.Equals(reader.LocalName, "br", StringComparison.Ordinal))
                                {
                                    string brType = ReadAttributeByLocalName(reader, "type", StringComparison.OrdinalIgnoreCase);
                                    if (string.Equals(brType, "page", StringComparison.OrdinalIgnoreCase))
                                    {
                                        hasPageBreakAfter = true;
                                    }
                                }
                                else if (string.Equals(reader.LocalName, "lastRenderedPageBreak", StringComparison.Ordinal))
                                {
                                    hasPageBreakAfter = true;
                                }
                            }
                        }
                        else if (inText && IsTextContentNode(reader.NodeType))
                        {
                            // 先按单页上限缓冲当前段落；Heading 开新页后才扣除目标页已占用字数，避免前页占满时截断/丢失下一页标题
                            AppendBoundedParagraphText(paraBuilder, reader.Value, MaxPageTextLength);
                        }
                        else if (reader.NodeType == XmlNodeType.EndElement)
                        {
                            if (inText && reader.Depth == textDepth && string.Equals(reader.LocalName, "t", StringComparison.Ordinal))
                            {
                                inText = false;
                                textDepth = -1;
                            }
                            else if (inParagraph && reader.Depth == paragraphDepth && string.Equals(reader.LocalName, "p", StringComparison.Ordinal))
                            {
                                inParagraph = false;
                                paragraphDepth = -1;

                                if (isHeading && currentGroup.Count > 0)
                                {
                                    FlushDocxPageGroup(pages, currentGroup);
                                    currentGroupChars = 0;
                                    if (pages.Count >= MaxPages)
                                    {
                                        break;
                                    }
                                }

                                string paraText = paraBuilder.ToString();
                                if (!string.IsNullOrWhiteSpace(paraText) && currentGroupChars < MaxPageTextLength)
                                {
                                    int remaining = MaxPageTextLength - currentGroupChars;
                                    if (paraText.Length > remaining)
                                    {
                                        paraText = paraText.Substring(0, remaining);
                                    }

                                    if (!string.IsNullOrWhiteSpace(paraText))
                                    {
                                        currentGroup.Add(paraText);
                                        currentGroupChars += paraText.Length + 1;
                                    }
                                }

                                if (hasPageBreakAfter && currentGroup.Count > 0)
                                {
                                    FlushDocxPageGroup(pages, currentGroup);
                                    currentGroupChars = 0;
                                    if (pages.Count >= MaxPages)
                                    {
                                        break;
                                    }
                                }
                            }
                        }
                    }
                }

                if (pages.Count < MaxPages && currentGroup.Count > 0)
                {
                    FlushDocxPageGroup(pages, currentGroup);
                }
            }

            return pages;
        }

        private static void FlushDocxPageGroup(List<CoursePage> pages, List<string> currentGroup)
        {
            if (currentGroup.Count == 0 || pages.Count >= MaxPages)
            {
                return;
            }

            pages.Add(BuildCoursePage(pages.Count + 1, currentGroup, new List<string>(), null));
            currentGroup.Clear();
        }

        private static bool IsHeadingStyleValue(string styleVal)
        {
            if (string.IsNullOrWhiteSpace(styleVal))
            {
                return false;
            }

            return styleVal.IndexOf("Heading", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   styleVal.IndexOf("标题", StringComparison.Ordinal) >= 0;
        }

        private static Dictionary<string, string> ParseRelationships(
            ZipArchiveEntry relsEntry,
            string baseDir,
            Func<string, bool> typeFilter)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            using (Stream stream = relsEntry.Open())
            using (XmlReader reader = CreateSafeXmlReader(stream))
            {
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element ||
                        !string.Equals(reader.LocalName, "Relationship", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string id = ReadAttributeByLocalName(reader, "Id", StringComparison.OrdinalIgnoreCase);
                    string type = ReadAttributeByLocalName(reader, "Type", StringComparison.OrdinalIgnoreCase);
                    string target = ReadAttributeByLocalName(reader, "Target", StringComparison.OrdinalIgnoreCase);
                    string targetMode = ReadAttributeByLocalName(reader, "TargetMode", StringComparison.OrdinalIgnoreCase);

                    if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(target))
                    {
                        continue;
                    }

                    if (string.Equals(targetMode, "External", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (typeFilter != null && !typeFilter(type))
                    {
                        continue;
                    }

                    string normalizedTarget = NormalizePackagePath(baseDir, target);
                    if (!string.IsNullOrEmpty(normalizedTarget) && !map.ContainsKey(id))
                    {
                        map.Add(id, normalizedTarget);
                    }
                }
            }

            return map;
        }

        private static bool IsImageRelationshipType(string type)
        {
            if (string.IsNullOrWhiteSpace(type))
            {
                return false;
            }

            return type.EndsWith("/image", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(type, "image", StringComparison.OrdinalIgnoreCase);
        }

        private static CoursePage BuildCoursePage(
            int pageNumber,
            List<string> paragraphs,
            List<string> imageEntryNames,
            string largestImageEntryName)
        {
            string rawText = paragraphs != null && paragraphs.Count > 0
                ? string.Join("\n", paragraphs)
                : string.Empty;

            string text = rawText.Length > MaxPageTextLength
                ? rawText.Substring(0, MaxPageTextLength)
                : rawText;

            return new CoursePage
            {
                PageNumber = pageNumber,
                Text = text,
                FirstLine = ExtractFirstLine(text),
                ImageEntryNames = imageEntryNames ?? new List<string>(),
                LargestImageEntryName = largestImageEntryName
            };
        }

        private static string ExtractFirstLine(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            int start = 0;
            while (start < text.Length)
            {
                int lineEnd = text.IndexOfAny(LineBreakChars, start);
                if (lineEnd < 0)
                {
                    lineEnd = text.Length;
                }

                string line = text.Substring(start, lineEnd - start).Trim();
                if (line.Length > 0)
                {
                    return line.Length > MaxFirstLineLength
                        ? line.Substring(0, MaxFirstLineLength)
                        : line;
                }

                start = lineEnd + 1;
            }

            return string.Empty;
        }

        private static void AppendBoundedParagraphText(StringBuilder builder, string value, int remainingBudget)
        {
            if (string.IsNullOrEmpty(value) || remainingBudget <= 0)
            {
                return;
            }

            int allowance = remainingBudget - builder.Length;
            if (allowance <= 0)
            {
                return;
            }

            if (value.Length <= allowance)
            {
                builder.Append(value);
            }
            else
            {
                builder.Append(value, 0, allowance);
            }
        }

        private static bool IsTextContentNode(XmlNodeType nodeType)
        {
            return nodeType == XmlNodeType.Text ||
                   nodeType == XmlNodeType.CDATA ||
                   nodeType == XmlNodeType.SignificantWhitespace;
        }

        private static XmlReader CreateSafeXmlReader(Stream xmlStream)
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

            return XmlReader.Create(xmlStream, settings);
        }

        private static string ReadAttributeByLocalName(XmlReader reader, string localName, StringComparison comparison)
        {
            if (!reader.HasAttributes)
            {
                return null;
            }

            string result = null;
            if (reader.MoveToFirstAttribute())
            {
                do
                {
                    if (string.Equals(reader.LocalName, localName, comparison))
                    {
                        result = reader.Value;
                        break;
                    }
                }
                while (reader.MoveToNextAttribute());

                reader.MoveToElement();
            }

            return result;
        }

        private static string ReadRelationshipIdAttribute(XmlReader reader)
        {
            if (!reader.HasAttributes)
            {
                return null;
            }

            string result = null;
            if (reader.MoveToFirstAttribute())
            {
                do
                {
                    if (string.Equals(reader.LocalName, "id", StringComparison.Ordinal) &&
                        (!string.IsNullOrEmpty(reader.NamespaceURI) ||
                         string.Equals(reader.Prefix, "r", StringComparison.Ordinal) ||
                         string.Equals(reader.Name, "r:id", StringComparison.Ordinal)))
                    {
                        result = reader.Value;
                        break;
                    }
                }
                while (reader.MoveToNextAttribute());

                reader.MoveToElement();
            }

            return result;
        }

        private static ZipArchiveEntry FindEntry(ZipArchive archive, string entryPath)
        {
            if (archive == null || string.IsNullOrWhiteSpace(entryPath))
            {
                return null;
            }

            string normalized = NormalizeEntryName(entryPath);
            if (string.IsNullOrEmpty(normalized))
            {
                return null;
            }

            ZipArchiveEntry exact = archive.GetEntry(normalized);
            if (exact != null)
            {
                return exact;
            }

            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (entry != null && string.Equals(NormalizeEntryName(entry.FullName), normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return entry;
                }
            }

            return null;
        }

        private static string NormalizeEntryName(string entryPath)
        {
            if (string.IsNullOrWhiteSpace(entryPath))
            {
                return string.Empty;
            }

            return entryPath.Replace('\\', '/').TrimStart('/');
        }

        private static string GetParentDirectory(string entryPath)
        {
            string norm = NormalizeEntryName(entryPath);
            int lastSlash = norm.LastIndexOf('/');
            return lastSlash >= 0 ? norm.Substring(0, lastSlash + 1) : string.Empty;
        }

        private static string BuildRelsEntryPath(string entryPath)
        {
            string norm = NormalizeEntryName(entryPath);
            int lastSlash = norm.LastIndexOf('/');
            if (lastSlash < 0)
            {
                return "_rels/" + norm + ".rels";
            }

            string dir = norm.Substring(0, lastSlash + 1);
            string fileName = norm.Substring(lastSlash + 1);
            return dir + "_rels/" + fileName + ".rels";
        }

        private static string NormalizePackagePath(string baseDir, string target)
        {
            if (string.IsNullOrWhiteSpace(target))
            {
                return string.Empty;
            }

            string cleaned = target.Replace('\\', '/').Trim();
            string combined = cleaned.StartsWith("/", StringComparison.Ordinal)
                ? cleaned.TrimStart('/')
                : NormalizeEntryName(baseDir) + cleaned;

            string[] parts = combined.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            var stack = new List<string>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                string seg = parts[i];
                if (string.Equals(seg, ".", StringComparison.Ordinal))
                {
                    continue;
                }

                if (string.Equals(seg, "..", StringComparison.Ordinal))
                {
                    if (stack.Count > 0)
                    {
                        stack.RemoveAt(stack.Count - 1);
                    }

                    continue;
                }

                stack.Add(seg);
            }

            return string.Join("/", stack);
        }
    }
}
