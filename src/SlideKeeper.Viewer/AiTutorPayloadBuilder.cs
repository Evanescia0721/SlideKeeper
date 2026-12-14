using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    [DataContract]
    public sealed class AiTutorScopePayload
    {
        [DataMember(Name = "type", Order = 1)]
        public string Type { get; set; }

        [DataMember(Name = "pageNumber", Order = 2)]
        public int PageNumber { get; set; }

        public AiTutorScopePayload()
        {
            Type = "whole";
            PageNumber = 0;
        }
    }

    [DataContract]
    public sealed class AiTutorHistoryTurnPayload
    {
        [DataMember(Name = "q", Order = 1)]
        public string Q { get; set; }

        [DataMember(Name = "a", Order = 2)]
        public string A { get; set; }

        public AiTutorHistoryTurnPayload()
        {
            Q = string.Empty;
            A = string.Empty;
        }
    }

    [DataContract]
    public sealed class AiTutorRequestPayload
    {
        [DataMember(Name = "deviceId", Order = 1)]
        public string DeviceId { get; set; }

        [DataMember(Name = "action", Order = 2)]
        public string Action { get; set; }

        [DataMember(Name = "variant", Order = 3)]
        public string Variant { get; set; }

        [DataMember(Name = "context", Order = 4)]
        public string Context { get; set; }

        [DataMember(Name = "subject", Order = 5)]
        public string Subject { get; set; }

        [DataMember(Name = "fileName", Order = 6)]
        public string FileName { get; set; }

        [DataMember(Name = "scope", Order = 7)]
        public AiTutorScopePayload Scope { get; set; }

        [DataMember(Name = "pageText", Order = 8)]
        public string PageText { get; set; }

        [DataMember(Name = "imageBase64", Order = 9)]
        public string ImageBase64 { get; set; }

        [DataMember(Name = "imageMime", Order = 10)]
        public string ImageMime { get; set; }

        [DataMember(Name = "question", Order = 11)]
        public string Question { get; set; }

        [DataMember(Name = "followUpSource", Order = 12)]
        public string FollowUpSource { get; set; }

        [DataMember(Name = "turnIndex", Order = 13)]
        public int TurnIndex { get; set; }

        [DataMember(Name = "history", Order = 14)]
        public List<AiTutorHistoryTurnPayload> History { get; set; }

        [DataMember(Name = "wantSuggestions", Order = 15)]
        public bool WantSuggestions { get; set; }

        public AiTutorRequestPayload()
        {
            DeviceId = string.Empty;
            Action = string.Empty;
            Variant = string.Empty;
            Context = string.Empty;
            Subject = string.Empty;
            FileName = string.Empty;
            Scope = new AiTutorScopePayload();
            PageText = string.Empty;
            ImageBase64 = null;
            ImageMime = null;
            Question = string.Empty;
            FollowUpSource = string.Empty;
            TurnIndex = 1;
            History = null;
            WantSuggestions = true;
        }
    }

    /// <summary>
    /// 纯逻辑请求负载组装与图片降级编码辅助，所有路径异常均静默降级。
    /// </summary>
    public static class AiTutorPayloadBuilder
    {
        public const int MaxPageTextLength = 9000;
        public const int MaxContextLength = 2000;
        public const int MaxQuestionLength = 300;
        public const int MaxHistoryTurns = 3;
        public const int MaxHistoryQuestionLength = 150;
        public const int MaxHistoryAnswerLength = 400;
        public const int MaxHistoryTotalLength = 1800;
        public const int MaxRawImageBytes = 4 * 1024 * 1024;
        public const int MaxImageBase64Length = 950000;
        public const long JpegQuality = 80L;
        public const string ImageMimeJpeg = "image/jpeg";

        private static readonly int[] DefaultImageWidthSteps = new[] { 1280, 960, 720 };
        private static readonly char[] LineBreakChars = new[] { '\r', '\n' };
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static AiTutorRequestPayload BuildPayload(
            AiAnswerRequest request,
            string deviceId,
            string imageBase64 = null)
        {
            if (request == null)
            {
                return null;
            }

            string scopeType = string.Equals(request.ScopeType, "page", StringComparison.Ordinal)
                ? "page"
                : "whole";
            int scopePageNumber = string.Equals(scopeType, "page", StringComparison.Ordinal)
                ? request.PageNumber
                : 0;

            bool hasImage = string.Equals(scopeType, "page", StringComparison.Ordinal)
                && !string.IsNullOrEmpty(imageBase64);
            bool isFreeAsk = request.Action == AiActionKind.FreeAsk;
            string question = isFreeAsk
                ? Truncate((request.Question ?? string.Empty).Trim(), MaxQuestionLength)
                : string.Empty;

            return new AiTutorRequestPayload
            {
                DeviceId = deviceId ?? string.Empty,
                Action = request.ActionKey ?? string.Empty,
                Variant = AiFollowUpVariants.NormalizeVariant(request.Variant),
                Context = Truncate(request.Context ?? string.Empty, MaxContextLength),
                Subject = string.IsNullOrWhiteSpace(request.Subject) ? string.Empty : request.Subject.Trim(),
                FileName = ResolveFileName(request),
                Scope = new AiTutorScopePayload
                {
                    Type = scopeType,
                    PageNumber = scopePageNumber
                },
                PageText = BuildPageText(request),
                ImageBase64 = hasImage ? imageBase64 : null,
                ImageMime = hasImage ? ImageMimeJpeg : null,
                Question = question,
                FollowUpSource = NormalizeFollowUpSource(request.FollowUpSource),
                TurnIndex = Math.Max(1, request.TurnIndex),
                History = BuildHistoryPayload(request.History),
                WantSuggestions = request.WantSuggestions
            };
        }

        internal static List<AiTutorHistoryTurnPayload> BuildHistoryPayload(
            IList<AiHistoryTurn> history,
            int maxTurns = MaxHistoryTurns,
            int maxQuestionLength = MaxHistoryQuestionLength,
            int maxAnswerLength = MaxHistoryAnswerLength,
            int maxTotalLength = MaxHistoryTotalLength)
        {
            if (history == null || history.Count == 0 || maxTurns <= 0 || maxTotalLength <= 0)
            {
                return null;
            }

            var valid = new List<AiHistoryTurn>(history.Count);
            for (int i = 0; i < history.Count; i++)
            {
                AiHistoryTurn turn = history[i];
                if (turn == null)
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(turn.Q) && string.IsNullOrWhiteSpace(turn.A))
                {
                    continue;
                }

                valid.Add(turn);
            }

            if (valid.Count == 0)
            {
                return null;
            }

            int start = Math.Max(0, valid.Count - maxTurns);
            var trimmed = new List<AiTutorHistoryTurnPayload>(valid.Count - start);
            int totalLength = 0;

            for (int i = start; i < valid.Count; i++)
            {
                AiHistoryTurn turn = valid[i];
                string q = Truncate((turn.Q ?? string.Empty).Trim(), maxQuestionLength);
                string a = Truncate((turn.A ?? string.Empty).Trim(), maxAnswerLength);
                totalLength += q.Length + a.Length;
                trimmed.Add(new AiTutorHistoryTurnPayload
                {
                    Q = q,
                    A = a
                });
            }

            while (trimmed.Count > 0 && totalLength > maxTotalLength)
            {
                totalLength -= trimmed[0].Q.Length + trimmed[0].A.Length;
                trimmed.RemoveAt(0);
            }

            return trimmed.Count > 0 ? trimmed : null;
        }

        private static string NormalizeFollowUpSource(string followUpSource)
        {
            if (string.IsNullOrWhiteSpace(followUpSource))
            {
                return string.Empty;
            }

            switch (followUpSource.Trim().ToLowerInvariant())
            {
                case "preset":
                    return "preset";
                case "suggested":
                    return "suggested";
                case "typed":
                    return "typed";
                default:
                    return string.Empty;
            }
        }

        public static string SerializePayloadJson(AiTutorRequestPayload payload)
        {
            if (payload == null)
            {
                return string.Empty;
            }

            using (var ms = new MemoryStream())
            {
                using (var writer = JsonReaderWriterFactory.CreateJsonWriter(ms, Utf8NoBom, false, false))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AiTutorRequestPayload));
                    serializer.WriteObject(writer, payload);
                    writer.Flush();
                }

                return Utf8NoBom.GetString(ms.ToArray());
            }
        }

        public static string BuildPageText(AiAnswerRequest request)
        {
            if (request == null || request.Pages == null || request.Pages.Count == 0)
            {
                return string.Empty;
            }

            if (string.Equals(request.ScopeType, "page", StringComparison.Ordinal))
            {
                CoursePage targetPage = FindTargetPage(request);
                string pageText = targetPage != null ? (targetPage.Text ?? string.Empty) : string.Empty;
                return Truncate(pageText, MaxPageTextLength);
            }

            // v2.1.1 修复8：整份范围拼全文（每页带页码标记），不再只拼首行大纲——
            // 只带首行时问到具体页深处的内容（如第 20 页的 KMO）根本不在请求里。
            // 正文为空的页回退首行，保证页码标记不缺页；选页分支在上方原样不动。
            var fullText = new StringBuilder();
            for (int i = 0; i < request.Pages.Count; i++)
            {
                CoursePage page = request.Pages[i];
                if (page == null)
                {
                    continue;
                }

                int pageNum = page.PageNumber > 0 ? page.PageNumber : (i + 1);

                string body = !string.IsNullOrWhiteSpace(page.Text)
                    ? page.Text.Trim()
                    : (!string.IsNullOrWhiteSpace(page.FirstLine)
                        ? page.FirstLine.Trim()
                        : ExtractFallbackFirstLine(page.Text));

                if (fullText.Length > 0)
                {
                    fullText.Append('\n');
                    fullText.Append('\n');
                }

                fullText.Append("第");
                fullText.Append(pageNum.ToString(CultureInfo.InvariantCulture));
                fullText.Append("页：");

                if (!string.IsNullOrWhiteSpace(body))
                {
                    fullText.Append('\n');
                    fullText.Append(body);
                }

                if (fullText.Length >= MaxPageTextLength)
                {
                    break;
                }
            }

            return Truncate(fullText.ToString(), MaxPageTextLength);
        }

        public static CoursePage FindTargetPage(AiAnswerRequest request)
        {
            if (request == null
                || !string.Equals(request.ScopeType, "page", StringComparison.Ordinal)
                || request.Pages == null
                || request.PageNumber <= 0)
            {
                return null;
            }

            for (int i = 0; i < request.Pages.Count; i++)
            {
                CoursePage page = request.Pages[i];
                if (page != null && page.PageNumber == request.PageNumber)
                {
                    return page;
                }
            }

            return null;
        }

        public static Size ComputeScaledDimensions(int srcWidth, int srcHeight, int maxWidth)
        {
            if (srcWidth <= 0 || srcHeight <= 0 || maxWidth <= 0)
            {
                return Size.Empty;
            }

            if (srcWidth <= maxWidth)
            {
                return new Size(srcWidth, srcHeight);
            }

            int targetHeight = Math.Max(1, (int)Math.Round(srcHeight * ((double)maxWidth / srcWidth)));
            return new Size(maxWidth, targetHeight);
        }

        public static string SelectImageBase64WithRetry(
            int srcWidth,
            int srcHeight,
            Func<int, int, string> encodeToBase64,
            int maxBase64Length = MaxImageBase64Length,
            int[] widthSteps = null)
        {
            if (srcWidth <= 0 || srcHeight <= 0 || encodeToBase64 == null || maxBase64Length <= 0)
            {
                return null;
            }

            int[] steps = (widthSteps != null && widthSteps.Length > 0) ? widthSteps : DefaultImageWidthSteps;
            int prevWidth = -1;
            int prevHeight = -1;

            for (int i = 0; i < steps.Length; i++)
            {
                Size target = ComputeScaledDimensions(srcWidth, srcHeight, steps[i]);
                if (target.Width <= 0 || target.Height <= 0)
                {
                    return null;
                }

                if (target.Width == prevWidth && target.Height == prevHeight)
                {
                    continue;
                }

                prevWidth = target.Width;
                prevHeight = target.Height;

                string encoded;
                try
                {
                    encoded = encodeToBase64(target.Width, target.Height);
                }
                catch
                {
                    return null;
                }

                if (string.IsNullOrEmpty(encoded))
                {
                    return null;
                }

                if (encoded.Length <= maxBase64Length)
                {
                    return encoded;
                }
            }

            return null;
        }

        public static string TryPreparePageImageBase64(AiAnswerRequest request)
        {
            try
            {
                CoursePage targetPage = FindTargetPage(request);
                if (targetPage == null
                    || string.IsNullOrWhiteSpace(request.FilePath)
                    || string.IsNullOrWhiteSpace(targetPage.LargestImageEntryName))
                {
                    return null;
                }

                byte[] rawBytes = CoursewarePageExtractor.ExtractEntryBytes(
                    request.FilePath,
                    targetPage.LargestImageEntryName,
                    MaxRawImageBytes);
                if (rawBytes == null || rawBytes.Length == 0)
                {
                    return null;
                }

                using (var ms = new MemoryStream(rawBytes))
                using (Image srcImage = Image.FromStream(ms))
                {
                    if (srcImage == null || srcImage.Width <= 0 || srcImage.Height <= 0)
                    {
                        return null;
                    }

                    return SelectImageBase64WithRetry(
                        srcImage.Width,
                        srcImage.Height,
                        (targetW, targetH) => EncodeJpegBase64(srcImage, targetW, targetH, JpegQuality));
                }
            }
            catch
            {
                return null;
            }
        }

        private static string EncodeJpegBase64(Image srcImage, int targetWidth, int targetHeight, long quality)
        {
            using (var bmp = new Bitmap(targetWidth, targetHeight, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.DrawImage(
                        srcImage,
                        new Rectangle(0, 0, targetWidth, targetHeight),
                        0,
                        0,
                        srcImage.Width,
                        srcImage.Height,
                        GraphicsUnit.Pixel);
                }

                using (var outMs = new MemoryStream())
                {
                    ImageCodecInfo jpegCodec = FindJpegCodec();
                    if (jpegCodec != null)
                    {
                        using (var encoderParams = new EncoderParameters(1))
                        using (var qualityParam = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality))
                        {
                            encoderParams.Param[0] = qualityParam;
                            bmp.Save(outMs, jpegCodec, encoderParams);
                        }
                    }
                    else
                    {
                        bmp.Save(outMs, ImageFormat.Jpeg);
                    }

                    return Convert.ToBase64String(outMs.ToArray());
                }
            }
        }

        private static ImageCodecInfo FindJpegCodec()
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            if (codecs == null)
            {
                return null;
            }

            Guid jpegGuid = ImageFormat.Jpeg.Guid;
            for (int i = 0; i < codecs.Length; i++)
            {
                ImageCodecInfo codec = codecs[i];
                if (codec != null
                    && (codec.FormatID == jpegGuid
                        || string.Equals(codec.MimeType, ImageMimeJpeg, StringComparison.OrdinalIgnoreCase)))
                {
                    return codec;
                }
            }

            return null;
        }

        private static string ResolveFileName(AiAnswerRequest request)
        {
            if (request == null)
            {
                return string.Empty;
            }

            if (!string.IsNullOrWhiteSpace(request.FileName))
            {
                return request.FileName.Trim();
            }

            if (!string.IsNullOrWhiteSpace(request.FilePath))
            {
                try
                {
                    return Path.GetFileName(request.FilePath.Trim()) ?? string.Empty;
                }
                catch
                {
                    return string.Empty;
                }
            }

            return string.Empty;
        }

        private static string ExtractFallbackFirstLine(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            int start = 0;
            while (start < text.Length)
            {
                int end = text.IndexOfAny(LineBreakChars, start);
                if (end < 0)
                {
                    end = text.Length;
                }

                string line = text.Substring(start, end - start).Trim();
                if (!string.IsNullOrEmpty(line))
                {
                    return line;
                }

                start = end + 1;
            }

            return string.Empty;
        }

        private static string Truncate(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text) || maxLength <= 0)
            {
                return string.Empty;
            }

            return text.Length <= maxLength ? text : text.Substring(0, maxLength);
        }
    }
}