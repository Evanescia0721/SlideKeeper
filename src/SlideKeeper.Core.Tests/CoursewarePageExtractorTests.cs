using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core.Tests
{
    /// <summary>
    /// V2 阶段1 CoursewarePageExtractor 分页提取与条目字节读取单元测试。
    /// </summary>
    internal static class CoursewarePageExtractorTests
    {
        private const string PresentationNs = "http://schemas.openxmlformats.org/presentationml/2006/main";
        private const string DrawingNs = "http://schemas.openxmlformats.org/drawingml/2006/main";
        private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const string PackageRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";
        private const string WordNs = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        private const string ImageRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
        private const string SlideRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
        private const string LayoutRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout";

        public static void RunAll()
        {
            string tempDir = Path.Combine(
                Path.GetTempPath(),
                "SlideKeeperTests_v2_pages_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                TestPptxPresentationOrderTextAndImages(tempDir);
                TestPptxMissingAndCorruptPresentationFallback(tempDir);
                TestDocxHeadingPageBreakAndSinglePage(tempDir);
                TestLimitsPageCountTextLengthFirstLineAndDocxHeadingOverflow(tempDir);
                TestUnsupportedCorruptAndMissingFilesNeverThrow(tempDir);
                TestExtractEntryBytes(tempDir);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, true);
                    }
                }
                catch
                {
                    // 临时目录清理失败不影响测试结果
                }
            }
        }

        private static void TestPptxPresentationOrderTextAndImages(string tempDir)
        {
            string pptxPath = Path.Combine(tempDir, "ordered_with_images.pptx");

            // 故意让 presentation.xml 的 sldId 顺序与 slideN 文件名顺序、rId 编号均不一致：
            // 第1页 -> rId10 -> slides/slide2.xml（两段文字，无图）
            // 第2页 -> rId2  -> slides/slide1.xml（文字 + 两张图片 + 忽略 slideLayout 与 External 图片）
            string presentationXml =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<p:presentation xmlns:p=\"" + PresentationNs + "\" xmlns:r=\"" + RelNs + "\">" +
                "<p:sldIdLst>" +
                "<p:sldId id=\"256\" r:id=\"rId10\"/>" +
                "<p:sldId id=\"257\" r:id=\"rId2\"/>" +
                "</p:sldIdLst>" +
                "</p:presentation>";

            string presentationRelsXml =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<Relationships xmlns=\"" + PackageRelNs + "\">" +
                "<Relationship Id=\"rId2\" Type=\"" + SlideRelType + "\" Target=\"slides/slide1.xml\"/>" +
                "<Relationship Id=\"rId10\" Type=\"" + SlideRelType + "\" Target=\"slides/slide2.xml\"/>" +
                "</Relationships>";

            string slide2Xml = BuildPptxSlideXml(
                new[] { "第一段", "拼接内容" },
                new[] { "第二段文字内容" });

            string slide1Xml = BuildPptxSlideXml(
                new[] { "第二页标题" });

            string slide1RelsXml =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<Relationships xmlns=\"" + PackageRelNs + "\">" +
                "<Relationship Id=\"rId1\" Type=\"" + LayoutRelType + "\" Target=\"../slideLayouts/slideLayout1.xml\"/>" +
                "<Relationship Id=\"rId2\" Type=\"" + ImageRelType + "\" Target=\"../media/imageSmall.png\"/>" +
                "<Relationship Id=\"rId3\" Type=\"" + ImageRelType + "\" Target=\"../media/imageBig.png\"/>" +
                "<Relationship Id=\"rId4\" Type=\"" + ImageRelType + "\" Target=\"https://example.com/ext.png\" TargetMode=\"External\"/>" +
                "</Relationships>";

            byte[] smallImgBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x01, 0x02, 0x03, 0x04 };
            byte[] bigImgBytes = new byte[128];
            for (int i = 0; i < bigImgBytes.Length; i++)
            {
                bigImgBytes[i] = (byte)(i & 0xFF);
            }

            CreateZipFile(pptxPath, archive =>
            {
                AddTextEntry(archive, "ppt/presentation.xml", presentationXml);
                AddTextEntry(archive, "ppt/_rels/presentation.xml.rels", presentationRelsXml);
                AddTextEntry(archive, "ppt/slides/slide1.xml", slide1Xml);
                AddTextEntry(archive, "ppt/slides/_rels/slide1.xml.rels", slide1RelsXml);
                AddTextEntry(archive, "ppt/slides/slide2.xml", slide2Xml);
                AddBinaryEntry(archive, "ppt/media/imageSmall.png", smallImgBytes);
                AddBinaryEntry(archive, "ppt/media/imageBig.png", bigImgBytes);
            });

            List<CoursePage> pages = CoursewarePageExtractor.ExtractPages(pptxPath);
            TestAssert.Equal(2, pages.Count, "PPTX 按 presentation.xml+rels 出页总数=2");

            CoursePage page1 = pages[0];
            TestAssert.Equal(1, page1.PageNumber, "PPTX 第1页 PageNumber=1");
            TestAssert.Equal("第一段拼接内容\n第二段文字内容", page1.Text, "PPTX 第1页按 rels 顺序取 slide2.xml 且正确拼接 a:t 与段落换行");
            TestAssert.Equal("第一段拼接内容", page1.FirstLine, "PPTX 第1页 FirstLine 为第一条非空行");
            TestAssert.NotNull(page1.ImageEntryNames, "PPTX 无图页 ImageEntryNames 不为 null");
            TestAssert.Equal(0, page1.ImageEntryNames.Count, "PPTX 无图页 ImageEntryNames 为空列表");
            TestAssert.Null(page1.LargestImageEntryName, "PPTX 无图页 LargestImageEntryName 为 null");

            CoursePage page2 = pages[1];
            TestAssert.Equal(2, page2.PageNumber, "PPTX 第2页 PageNumber=2");
            TestAssert.Equal("第二页标题", page2.Text, "PPTX 第2页按 rels 顺序取 slide1.xml");
            TestAssert.Equal(2, page2.ImageEntryNames.Count, "PPTX 第2页仅收集内部 image 关系条目（排除 layout 与 External）");
            TestAssert.True(
                page2.ImageEntryNames.Contains("ppt/media/imageSmall.png") &&
                page2.ImageEntryNames.Contains("ppt/media/imageBig.png"),
                "PPTX 第2页 ImageEntryNames 归一化 ../media/ 为 ppt/media/");
            TestAssert.Equal("ppt/media/imageBig.png", page2.LargestImageEntryName, "PPTX 第2页 LargestImageEntryName 选体积最大条目");
        }

        private static void TestPptxMissingAndCorruptPresentationFallback(string tempDir)
        {
            string missingPresPath = Path.Combine(tempDir, "fallback_missing_pres.pptx");
            CreateZipFile(missingPresPath, archive =>
            {
                AddTextEntry(archive, "ppt/slides/slide10.xml", BuildPptxSlideXml(new[] { "第十页" }));
                AddTextEntry(archive, "ppt/slides/slide2.xml", BuildPptxSlideXml(new[] { "第二页" }));
                AddTextEntry(archive, "ppt/slides/slide1.xml", BuildPptxSlideXml(new[] { "第一页" }));
                AddTextEntry(archive, "ppt/slides/slideLayout1.xml", BuildPptxSlideXml(new[] { "版式噪音" }));
            });

            List<CoursePage> pages = CoursewarePageExtractor.ExtractPages(missingPresPath);
            TestAssert.Equal(3, pages.Count, "PPTX 缺 presentation.xml 时兜底收集全部 slideN.xml（忽略 slideLayout）");
            TestAssert.Equal(1, pages[0].PageNumber, "PPTX 兜底第1页编号=1");
            TestAssert.Equal("第一页", pages[0].Text, "PPTX 兜底按数值升序第1页为 slide1.xml");
            TestAssert.Equal("第二页", pages[1].Text, "PPTX 兜底按数值升序第2页为 slide2.xml");
            TestAssert.Equal("第十页", pages[2].Text, "PPTX 兜底按数值升序第3页为 slide10.xml（非字典序）");

            string corruptPresPath = Path.Combine(tempDir, "fallback_corrupt_pres.pptx");
            CreateZipFile(corruptPresPath, archive =>
            {
                AddTextEntry(archive, "ppt/presentation.xml", "<p:presentation><broken");
                AddTextEntry(archive, "ppt/_rels/presentation.xml.rels", "<Relationships/>");
                AddTextEntry(archive, "ppt/slides/slide3.xml", BuildPptxSlideXml(new[] { "兜底三" }));
                AddTextEntry(archive, "ppt/slides/slide1.xml", BuildPptxSlideXml(new[] { "兜底一" }));
            });

            List<CoursePage> corruptPages = CoursewarePageExtractor.ExtractPages(corruptPresPath);
            TestAssert.Equal(2, corruptPages.Count, "PPTX presentation.xml 损坏时兜底按 slideN 升序返回 2 页");
            TestAssert.Equal("兜底一", corruptPages[0].Text, "PPTX 损坏兜底第1页正确");
            TestAssert.Equal("兜底三", corruptPages[1].Text, "PPTX 损坏兜底第2页正确");
        }

        private static void TestDocxHeadingPageBreakAndSinglePage(string tempDir)
        {
            // 1. Heading 样式切分 2 页
            string headingDocx = Path.Combine(tempDir, "heading_split.docx");
            string headingXml =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<w:document xmlns:w=\"" + WordNs + "\"><w:body>" +
                "<w:p><w:r><w:t>前置正文</w:t></w:r></w:p>" +
                "<w:p><w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr><w:r><w:t>第一章 导数</w:t></w:r></w:p>" +
                "<w:p><w:r><w:t>导数定义说明</w:t></w:r></w:p>" +
                "</w:body></w:document>";
            CreateZipFile(headingDocx, archive => AddTextEntry(archive, "word/document.xml", headingXml));

            List<CoursePage> headingPages = CoursewarePageExtractor.ExtractPages(headingDocx);
            TestAssert.Equal(2, headingPages.Count, "DOCX 含 Heading 样式段落切成 2 页");
            TestAssert.Equal(1, headingPages[0].PageNumber, "DOCX 第1页 PageNumber=1");
            TestAssert.Equal("前置正文", headingPages[0].Text, "DOCX Heading 切分第1页文字正确");
            TestAssert.Equal(2, headingPages[1].PageNumber, "DOCX 第2页 PageNumber=2");
            TestAssert.Equal("第一章 导数\n导数定义说明", headingPages[1].Text, "DOCX Heading 切分第2页文字按换行拼接");
            TestAssert.NotNull(headingPages[1].ImageEntryNames, "DOCX ImageEntryNames 不为 null");
            TestAssert.Equal(0, headingPages[1].ImageEntryNames.Count, "DOCX ImageEntryNames 为空列表");
            TestAssert.Null(headingPages[1].LargestImageEntryName, "DOCX LargestImageEntryName 为 null");

            // 2. 中文「标题」样式 + w:br type="page" + w:lastRenderedPageBreak
            string mixedBreakDocx = Path.Combine(tempDir, "mixed_breaks.docx");
            string mixedXml =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<w:document xmlns:w=\"" + WordNs + "\"><w:body>" +
                "<w:p><w:pPr><w:pStyle w:val=\"标题 1\"/></w:pPr><w:r><w:t>中文标题页</w:t></w:r></w:p>" +
                "<w:p><w:r><w:t>第一页末段</w:t><w:br w:type=\"page\"/></w:r></w:p>" +
                "<w:p><w:r><w:lastRenderedPageBreak/><w:t>第二页内容</w:t></w:r></w:p>" +
                "<w:p><w:r><w:t>第三页内容</w:t></w:r></w:p>" +
                "</w:body></w:document>";
            CreateZipFile(mixedBreakDocx, archive => AddTextEntry(archive, "word/document.xml", mixedXml));

            List<CoursePage> mixedPages = CoursewarePageExtractor.ExtractPages(mixedBreakDocx);
            TestAssert.Equal(3, mixedPages.Count, "DOCX 中文标题样式与两种分页符共切成 3 页");
            TestAssert.Equal("中文标题页\n第一页末段", mixedPages[0].Text, "DOCX w:br type=page 在段落后切分");
            TestAssert.Equal("第二页内容", mixedPages[1].Text, "DOCX w:lastRenderedPageBreak 在段落后切分");
            TestAssert.Equal("第三页内容", mixedPages[2].Text, "DOCX 末尾组正确收尾");

            // 3. 无任何切分点整篇为 1 页
            string singleDocx = Path.Combine(tempDir, "single_page.docx");
            string singleXml =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<w:document xmlns:w=\"" + WordNs + "\"><w:body>" +
                "<w:p><w:r><w:t>普通段落一</w:t></w:r></w:p>" +
                "<w:p><w:r><w:t>普通段落二</w:t></w:r></w:p>" +
                "</w:body></w:document>";
            CreateZipFile(singleDocx, archive => AddTextEntry(archive, "word/document.xml", singleXml));

            List<CoursePage> singlePages = CoursewarePageExtractor.ExtractPages(singleDocx);
            TestAssert.Equal(1, singlePages.Count, "DOCX 无切分点时整篇合并为 1 页");
            TestAssert.Equal("普通段落一\n普通段落二", singlePages[0].Text, "DOCX 单页段落换行拼接正确");
        }

        private static void TestLimitsPageCountTextLengthFirstLineAndDocxHeadingOverflow(string tempDir)
        {
            // 1. PPTX 超过 300 页截断 + 单页超 8000 字截断 + FirstLine 60 字截断
            string bigPptx = Path.Combine(tempDir, "limits.pptx");
            string longFirstLine = new string('甲', 75);
            string longSecondPara = new string('乙', 8100);

            CreateZipFile(bigPptx, archive =>
            {
                AddTextEntry(
                    archive,
                    "ppt/slides/slide1.xml",
                    BuildPptxSlideXml(new[] { "   " }, new[] { longFirstLine }, new[] { longSecondPara }));

                for (int i = 2; i <= 305; i++)
                {
                    AddTextEntry(
                        archive,
                        "ppt/slides/slide" + i + ".xml",
                        BuildPptxSlideXml(new[] { "第" + i + "页" }));
                }
            });

            List<CoursePage> pptxPages = CoursewarePageExtractor.ExtractPages(bigPptx);
            TestAssert.Equal(300, pptxPages.Count, "PPTX 超 300 页时截断为 300 页");
            TestAssert.Equal(300, pptxPages[299].PageNumber, "PPTX 第 300 页编号=300");
            TestAssert.Equal(8000, pptxPages[0].Text.Length, "PPTX 单页 Text 截断上限为 8000 字符");
            TestAssert.Equal(60, pptxPages[0].FirstLine.Length, "PPTX FirstLine 截断上限为 60 字符");
            TestAssert.Equal(new string('甲', 60), pptxPages[0].FirstLine, "PPTX FirstLine 跳过空白行并取前 60 字符");

            // 2. DOCX 305 个 Heading 页截断为 300 页，且第 1 页满 8000 字后第 2 页 Heading 标题不被截断
            string bigDocx = Path.Combine(tempDir, "limits_heading.docx");
            var bodySb = new StringBuilder();
            bodySb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            bodySb.Append("<w:document xmlns:w=\"").Append(WordNs).Append("\"><w:body>");
            bodySb.Append("<w:p><w:r><w:t>").Append(new string('A', 8050)).Append("</w:t></w:r></w:p>");
            bodySb.Append("<w:p><w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr><w:r><w:t>第二页完整标题不被前页字数截断</w:t></w:r></w:p>");
            for (int i = 3; i <= 305; i++)
            {
                bodySb.Append("<w:p><w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr><w:r><w:t>标题")
                    .Append(i)
                    .Append("</w:t></w:r></w:p>");
            }
            bodySb.Append("</w:body></w:document>");

            CreateZipFile(bigDocx, archive => AddTextEntry(archive, "word/document.xml", bodySb.ToString()));
            List<CoursePage> docxPages = CoursewarePageExtractor.ExtractPages(bigDocx);
            TestAssert.Equal(300, docxPages.Count, "DOCX 超 300 页时截断为 300 页");
            TestAssert.Equal(8000, docxPages[0].Text.Length, "DOCX 第1页 Text 截断为 8000 字符");
            TestAssert.Equal("第二页完整标题不被前页字数截断", docxPages[1].Text, "DOCX 前页满 8000 字后 Heading 新页标题完整保留");
        }

        private static void TestUnsupportedCorruptAndMissingFilesNeverThrow(string tempDir)
        {
            string pptPath = Path.Combine(tempDir, "legacy.ppt");
            File.WriteAllBytes(pptPath, new byte[] { 0xD0, 0xCF, 0x11, 0xE0 });

            string pdfPath = Path.Combine(tempDir, "handout.pdf");
            File.WriteAllText(pdfPath, "%PDF-1.4\n", new UTF8Encoding(false));

            string fakePptxPath = Path.Combine(tempDir, "corrupt_random.pptx");
            File.WriteAllBytes(fakePptxPath, new byte[] { 0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88 });

            string fakeDocxPath = Path.Combine(tempDir, "corrupt_random.docx");
            File.WriteAllBytes(fakeDocxPath, new byte[] { 0x99, 0xAA, 0xBB, 0xCC });

            string missingPath = Path.Combine(tempDir, "does_not_exist.pptx");

            TestAssert.Equal(0, CoursewarePageExtractor.ExtractPages(pptPath).Count, "不支持扩展名 .ppt 返回空列表");
            TestAssert.Equal(0, CoursewarePageExtractor.ExtractPages(pdfPath).Count, "不支持扩展名 .pdf 返回空列表");
            TestAssert.Equal(0, CoursewarePageExtractor.ExtractPages(fakePptxPath).Count, "随机字节假 .pptx 返回空列表且不抛异常");
            TestAssert.Equal(0, CoursewarePageExtractor.ExtractPages(fakeDocxPath).Count, "随机字节假 .docx 返回空列表且不抛异常");
            TestAssert.Equal(0, CoursewarePageExtractor.ExtractPages(missingPath).Count, "不存在路径返回空列表且不抛异常");
            TestAssert.Equal(0, CoursewarePageExtractor.ExtractPages(null).Count, "null 路径返回空列表且不抛异常");
            TestAssert.Equal(0, CoursewarePageExtractor.ExtractPages(string.Empty).Count, "空字符串路径返回空列表且不抛异常");
        }

        private static void TestExtractEntryBytes(string tempDir)
        {
            string zipPptx = Path.Combine(tempDir, "entries.pptx");
            byte[] payload = new byte[] { 0x10, 0x20, 0x30, 0x40, 0x50, 0x60 };

            CreateZipFile(zipPptx, archive =>
            {
                AddBinaryEntry(archive, "ppt/media/img1.png", payload);
            });

            byte[] extracted = CoursewarePageExtractor.ExtractEntryBytes(zipPptx, "ppt/media/img1.png", 6);
            TestAssert.NotNull(extracted, "ExtractEntryBytes 在精确等于 maxBytes 时正常返回字节数组");
            TestAssert.True(BytesEqual(payload, extracted), "ExtractEntryBytes 返回字节内容与原条目完全一致");

            byte[] extractedSlash = CoursewarePageExtractor.ExtractEntryBytes(zipPptx, "/ppt\\media\\img1.png", 1024);
            TestAssert.True(extractedSlash != null && BytesEqual(payload, extractedSlash), "ExtractEntryBytes 支持前导斜杠与反斜杠路径归一化");

            TestAssert.Null(CoursewarePageExtractor.ExtractEntryBytes(zipPptx, "ppt/media/img1.png", 5), "ExtractEntryBytes 条目超过 maxBytes 返回 null");
            TestAssert.Null(CoursewarePageExtractor.ExtractEntryBytes(zipPptx, "ppt/media/missing.png", 1024), "ExtractEntryBytes 条目不存在返回 null");
            TestAssert.Null(CoursewarePageExtractor.ExtractEntryBytes(Path.Combine(tempDir, "no_file.pptx"), "ppt/media/img1.png", 1024), "ExtractEntryBytes 文件不存在返回 null");
            TestAssert.Null(CoursewarePageExtractor.ExtractEntryBytes(zipPptx, "ppt/media/img1.png", -1), "ExtractEntryBytes 负 maxBytes 返回 null");
        }

        private static string BuildPptxSlideXml(params string[][] paragraphsRuns)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            sb.Append("<p:sld xmlns:p=\"").Append(PresentationNs).Append("\" xmlns:a=\"").Append(DrawingNs).Append("\">");
            sb.Append("<p:cSld><p:spTree><p:sp><p:txBody>");
            for (int i = 0; i < paragraphsRuns.Length; i++)
            {
                sb.Append("<a:p>");
                string[] runs = paragraphsRuns[i];
                for (int j = 0; j < runs.Length; j++)
                {
                    sb.Append("<a:r><a:t>").Append(EscapeXml(runs[j])).Append("</a:t></a:r>");
                }
                sb.Append("</a:p>");
            }
            sb.Append("</p:txBody></p:sp></p:spTree></p:cSld></p:sld>");
            return sb.ToString();
        }

        private static string EscapeXml(string value)
        {
            return value
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;");
        }

        private static void CreateZipFile(string path, Action<ZipArchive> populate)
        {
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var archive = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false))
            {
                populate(archive);
            }
        }

        private static void AddTextEntry(ZipArchive archive, string entryName, string content)
        {
            AddBinaryEntry(archive, entryName, new UTF8Encoding(false).GetBytes(content));
        }

        private static void AddBinaryEntry(ZipArchive archive, string entryName, byte[] data)
        {
            ZipArchiveEntry entry = archive.CreateEntry(entryName, CompressionLevel.Fastest);
            using (Stream s = entry.Open())
            {
                s.Write(data, 0, data.Length);
            }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length)
            {
                return false;
            }

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
