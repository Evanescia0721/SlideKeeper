using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer.Tests
{
    internal static class AiClientStage5bTests
    {
        public static void RunAll()
        {
            TestPayloadAssemblyAcrossThreeScopesAndTruncation();
            TestImageScalingDegradationAndRealPptxExtraction();
            TestHttpResponseFourWayMapping();
            TestProductionConstructorsAndLoopbackTransport();
            TestCachingAiAnswerProviderHitMissKeyIsolationAndResilience();
            TestHistoryCacheLookupAndPanelIntegration();
        }

        private static void TestPayloadAssemblyAcrossThreeScopesAndTruncation()
        {
            string tempDir = CreateTempSubDir("payload");
            try
            {
                string configDir = Path.Combine(tempDir, "_Config");
                Directory.CreateDirectory(configDir);

                string deviceId1 = DeviceIdProvider.GetOrCreate(configDir);
                string deviceId2 = DeviceIdProvider.GetOrCreate(configDir);
                TestAssert.True(!string.IsNullOrWhiteSpace(deviceId1) && deviceId1 == deviceId2, "DeviceId 在同一 _Config 目录持久化一致");

                var pages = new List<CoursePage>
                {
                    new CoursePage { PageNumber = 1, Text = "第一页详情", FirstLine = "三角函数概念", LargestImageEntryName = "ppt/media/image1.png" },
                    new CoursePage { PageNumber = 2, Text = "", FirstLine = "" },
                    new CoursePage { PageNumber = 3, Text = "第三页正文第一行\n第二行", FirstLine = "" },
                    new CoursePage { PageNumber = 14, Text = "第14页完整内容\n求解过程", FirstLine = "例题讲解", LargestImageEntryName = "ppt/media/image14.png" }
                };

                // 1. 选页范围：pageText 为该页 Text，scope={type:"page",pageNumber:14}
                var pageReq = new AiAnswerRequest
                {
                    FilePath = Path.Combine(tempDir, "1201_三角函数复习.pptx"),
                    FileName = "1201_三角函数复习.pptx",
                    Subject = "数学",
                    EntryMode = AiScopeEntryMode.Page,
                    PageNumber = 14,
                    Pages = pages,
                    Action = AiActionKind.Hint,
                    Variant = AiFollowUpVariants.Example,
                    Context = new string('摘', 2300)
                };

                AiTutorRequestPayload pagePayload = AiTutorPayloadBuilder.BuildPayload(pageReq, deviceId1, "QUJD");
                TestAssert.Equal(deviceId1, pagePayload.DeviceId, "选页 payload 携带 deviceId");
                TestAssert.Equal("hint", pagePayload.Action, "选页 payload action=hint");
                TestAssert.Equal(AiFollowUpVariants.Example, pagePayload.Variant, "选页 payload 携带追问 variant");
                TestAssert.Equal(2000, pagePayload.Context.Length, "选页 payload context 截断至 2000 字符");
                TestAssert.Equal("数学", pagePayload.Subject, "选页 payload 携带 subject");
                TestAssert.Equal("1201_三角函数复习.pptx", pagePayload.FileName, "选页 payload 携带 fileName");
                TestAssert.Equal("page", pagePayload.Scope.Type, "选页 scope.type=page");
                TestAssert.Equal(14, pagePayload.Scope.PageNumber, "选页 scope.pageNumber=14");
                TestAssert.Equal("第14页完整内容\n求解过程", pagePayload.PageText, "选页 pageText 取该页 CoursePage.Text");
                TestAssert.Equal("QUJD", pagePayload.ImageBase64, "选页传入图片 base64 时保留");
                TestAssert.Equal("image/jpeg", pagePayload.ImageMime, "选页有图时 imageMime=image/jpeg");

                string serializedPageJson = AiTutorPayloadBuilder.SerializePayloadJson(pagePayload);
                TestAssert.True(
                    serializedPageJson.Contains("\"deviceId\"")
                    && serializedPageJson.Contains("\"action\":\"hint\"")
                    && serializedPageJson.Contains("\"scope\":{\"type\":\"page\",\"pageNumber\":14}")
                    && serializedPageJson.Contains("\"pageText\"")
                    && serializedPageJson.Contains("\"imageBase64\":\"QUJD\""),
                    "DataContractJsonSerializer 序列化出符合服务端契约的 camelCase JSON");

                // 2. 整份范围（v2.1.1 修复8）：各页全文拼装、带页码标记，空页只留标记，且强制不带图
                var wholeReq = new AiAnswerRequest
                {
                    FilePath = Path.Combine(tempDir, "1201_三角函数复习.pptx"),
                    FileName = "1201_三角函数复习.pptx",
                    Subject = "数学",
                    EntryMode = AiScopeEntryMode.Whole,
                    PageNumber = 14,
                    Pages = pages,
                    Action = AiActionKind.Explain,
                    Variant = string.Empty,
                    Context = string.Empty
                };

                AiTutorRequestPayload wholePayload = AiTutorPayloadBuilder.BuildPayload(wholeReq, deviceId1, "SHOULD_IGNORE");
                TestAssert.Equal("whole", wholePayload.Scope.Type, "整份 scope.type=whole");
                TestAssert.Equal(0, wholePayload.Scope.PageNumber, "整份 scope.pageNumber 固定为 0");
                TestAssert.Equal("第1页：\n第一页详情\n\n第2页：\n\n第3页：\n第三页正文第一行\n第二行\n\n第14页：\n第14页完整内容\n求解过程", wholePayload.PageText, "整份 pageText 为带页码标记的全文拼装（空页只留标记）");
                TestAssert.Equal(null, wholePayload.ImageBase64, "整份范围强制不带图 imageBase64=null");
                TestAssert.Equal(null, wholePayload.ImageMime, "整份范围强制不带图 imageMime=null");

                // 3. Pages 为空（不可分页课件）：pageText 传空串
                var unpagReq = new AiAnswerRequest
                {
                    FilePath = Path.Combine(tempDir, "动量守恒.pdf"),
                    FileName = "动量守恒.pdf",
                    Subject = "物理",
                    EntryMode = AiScopeEntryMode.Unpaginatable,
                    PageNumber = 0,
                    Pages = new List<CoursePage>(),
                    Action = AiActionKind.Quiz
                };

                AiTutorRequestPayload unpagPayload = AiTutorPayloadBuilder.BuildPayload(unpagReq, deviceId1, null);
                TestAssert.Equal("whole", unpagPayload.Scope.Type, "不可分页 scope.type=whole");
                TestAssert.Equal(0, unpagPayload.Scope.PageNumber, "不可分页 scope.pageNumber=0");
                TestAssert.Equal(string.Empty, unpagPayload.PageText, "不可分页 pageText 传空字符串");

                // 4. pageText 超 9000 字符截断（选页与整份均截断至 9000）
                var longPageReq = new AiAnswerRequest
                {
                    EntryMode = AiScopeEntryMode.Page,
                    PageNumber = 1,
                    Pages = new List<CoursePage> { new CoursePage { PageNumber = 1, Text = new string('字', 12000), FirstLine = "长页" } },
                    Action = AiActionKind.Explain
                };
                TestAssert.Equal(9000, AiTutorPayloadBuilder.BuildPageText(longPageReq).Length, "选页超 9000 字符截断到 9000");

                var manyPages = new List<CoursePage>();
                for (int i = 1; i <= 300; i++)
                {
                    manyPages.Add(new CoursePage { PageNumber = i, FirstLine = new string('纲', 50) });
                }
                var longWholeReq = new AiAnswerRequest
                {
                    EntryMode = AiScopeEntryMode.Whole,
                    Pages = manyPages,
                    Action = AiActionKind.KeyPoints
                };
                TestAssert.Equal(9000, AiTutorPayloadBuilder.BuildPageText(longWholeReq).Length, "整份大纲超 9000 字符截断到 9000");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestImageScalingDegradationAndRealPptxExtraction()
        {
            // 1. 纯逻辑尺寸缩放计算
            Size scaledWide = AiTutorPayloadBuilder.ComputeScaledDimensions(2560, 1440, 1280);
            TestAssert.Equal(1280, scaledWide.Width, "宽图 2560 等比缩至 1280");
            TestAssert.Equal(720, scaledWide.Height, "宽图 1440 等比缩至 720");

            Size keepSmall = AiTutorPayloadBuilder.ComputeScaledDimensions(800, 600, 1280);
            TestAssert.Equal(800, keepSmall.Width, "小于 1280 宽图不放大");
            TestAssert.Equal(600, keepSmall.Height, "小于 1280 高不变");
            TestAssert.Equal(Size.Empty, AiTutorPayloadBuilder.ComputeScaledDimensions(0, 100, 1280), "零宽图像安全返回 Empty");

            // 2. 纯逻辑降宽重试序列：1280 -> 960 -> 720 -> null
            var triedWidths1 = new List<int>();
            string fitAt960 = AiTutorPayloadBuilder.SelectImageBase64WithRetry(
                2000,
                1000,
                (w, h) =>
                {
                    triedWidths1.Add(w);
                    return w > 960 ? new string('A', 950001) : "OK_960";
                });
            TestAssert.Equal("OK_960", fitAt960, "1280 超 950000 时降宽 960 成功返回");
            TestAssert.True(triedWidths1.Count == 2 && triedWidths1[0] == 1280 && triedWidths1[1] == 960, "按 1280 -> 960 顺序尝试");

            var triedWidths2 = new List<int>();
            string fitAt720 = AiTutorPayloadBuilder.SelectImageBase64WithRetry(
                2000,
                1000,
                (w, h) =>
                {
                    triedWidths2.Add(w);
                    return w > 720 ? new string('B', 950001) : "OK_720";
                });
            TestAssert.Equal("OK_720", fitAt720, "960 仍超 950000 时继续降宽 720 成功返回");
            TestAssert.True(
                triedWidths2.Count == 3 && triedWidths2[0] == 1280 && triedWidths2[1] == 960 && triedWidths2[2] == 720,
                "按 1280 -> 960 -> 720 顺序尝试");

            string stillTooBig = AiTutorPayloadBuilder.SelectImageBase64WithRetry(
                2000,
                1000,
                (w, h) => new string('C', 950001));
            TestAssert.Equal(null, stillTooBig, "降至 720 仍超 950000 时无图发送返回 null");

            var smallTriedWidths = new List<int>();
            string smallDegrade = AiTutorPayloadBuilder.SelectImageBase64WithRetry(
                800,
                600,
                (w, h) =>
                {
                    smallTriedWidths.Add(w);
                    return w > 720 ? new string('D', 950001) : "OK_SMALL_720";
                });
            TestAssert.Equal("OK_SMALL_720", smallDegrade, "原图 800 宽跳过重复 960 后降宽至 720 成功");
            TestAssert.True(smallTriedWidths.Count == 2 && smallTriedWidths[0] == 800 && smallTriedWidths[1] == 720, "800 宽跳过无效 960 重复编码");

            string throwResult = AiTutorPayloadBuilder.SelectImageBase64WithRetry(
                1600,
                900,
                (w, h) => { throw new InvalidOperationException("gdi fail"); });
            TestAssert.Equal(null, throwResult, "编码器抛异常时静默降级返回 null");

            // 3. 真实 PPTX 带图提取 + System.Drawing 缩放 JPEG base64 + 坏图/整份不带图验证
            string tempDir = CreateTempSubDir("img_pptx");
            try
            {
                string cfgDir = Path.Combine(tempDir, "_Config");
                Directory.CreateDirectory(cfgDir);

                byte[] validPng1600 = CreatePngBytes(1600, 900);
                string pptxWithImg = Path.Combine(tempDir, "带图课件.pptx");
                WriteSamplePptxWithMedia(pptxWithImg, "ppt/media/image1.png", validPng1600);

                List<CoursePage> extracted = CoursewarePageExtractor.ExtractPages(pptxWithImg);
                TestAssert.Equal(1, extracted.Count, "提取带图 PPTX 共 1 页");
                TestAssert.Equal("ppt/media/image1.png", extracted[0].LargestImageEntryName, "识别出最大图条目 ppt/media/image1.png");

                var captureTransport = new FakeHttpTransport((_, __, ___) => new AiHttpTransportResponse
                {
                    StatusCode = 200,
                    Body = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Explain, "")
                });
                var provider = new HttpAiAnswerProvider(cfgDir, captureTransport);

                // 选页范围：应附带缩至 1280x720 的 JPEG base64
                AiAnswerProviderResult pageRes = provider.Ask(new AiAnswerRequest
                {
                    FilePath = pptxWithImg,
                    FileName = "带图课件.pptx",
                    Subject = "物理",
                    EntryMode = AiScopeEntryMode.Page,
                    PageNumber = 1,
                    Pages = extracted,
                    Action = AiActionKind.Explain
                });
                TestAssert.Equal(AiAnswerOutcomeKind.Ok, pageRes.Kind, "选页带图请求成功返回 Ok");
                AiTutorRequestPayload capturedPagePayload = DeserializePayload(captureTransport.LastBody);
                TestAssert.True(
                    capturedPagePayload != null
                    && !string.IsNullOrEmpty(capturedPagePayload.ImageBase64)
                    && capturedPagePayload.ImageMime == "image/jpeg",
                    "选页发送真实图片 base64 与 image/jpeg");

                byte[] jpegBytes = Convert.FromBase64String(capturedPagePayload.ImageBase64);
                using (var ms = new MemoryStream(jpegBytes))
                using (Image decoded = Image.FromStream(ms))
                {
                    TestAssert.True(decoded.RawFormat.Equals(ImageFormat.Jpeg), "发送字节确实为 JPEG 格式");
                    TestAssert.Equal(1280, decoded.Width, "1600 宽原图已被缩放至 1280");
                    TestAssert.Equal(720, decoded.Height, "900 高原图按比例缩放至 720");
                }

                // 整份范围：不带图
                AiAnswerProviderResult wholeRes = provider.Ask(new AiAnswerRequest
                {
                    FilePath = pptxWithImg,
                    FileName = "带图课件.pptx",
                    Subject = "物理",
                    EntryMode = AiScopeEntryMode.Whole,
                    PageNumber = 0,
                    Pages = extracted,
                    Action = AiActionKind.Explain
                });
                TestAssert.Equal(AiAnswerOutcomeKind.Ok, wholeRes.Kind, "整份范围请求返回 Ok");
                AiTutorRequestPayload capturedWholePayload = DeserializePayload(captureTransport.LastBody);
                TestAssert.True(
                    capturedWholePayload != null && capturedWholePayload.ImageBase64 == null && capturedWholePayload.ImageMime == null,
                    "整份范围不附带任何图片");

                // 坏图字节：降级为无图发送，不抛异常、不挡流程
                string pptxBadImg = Path.Combine(tempDir, "坏图课件.pptx");
                WriteSamplePptxWithMedia(pptxBadImg, "ppt/media/bad.png", Encoding.UTF8.GetBytes("not a valid image"));
                List<CoursePage> badExtracted = CoursewarePageExtractor.ExtractPages(pptxBadImg);
                AiAnswerProviderResult badImgRes = provider.Ask(new AiAnswerRequest
                {
                    FilePath = pptxBadImg,
                    FileName = "坏图课件.pptx",
                    EntryMode = AiScopeEntryMode.Page,
                    PageNumber = 1,
                    Pages = badExtracted,
                    Action = AiActionKind.Explain
                });
                TestAssert.Equal(AiAnswerOutcomeKind.Ok, badImgRes.Kind, "图片解码失败时无图发送仍返回 Ok");
                AiTutorRequestPayload capturedBadPayload = DeserializePayload(captureTransport.LastBody);
                TestAssert.True(capturedBadPayload != null && capturedBadPayload.ImageBase64 == null, "坏图场景降级为无图发送");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestHttpResponseFourWayMapping()
        {
            TestAssert.Equal("https://example.com/slidekeeper-tutor", HttpAiAnswerProvider.DefaultEndpoint, "端点常量与派工单一致");
            TestAssert.Equal(60000, HttpAiAnswerProvider.DefaultTimeoutMs, "默认超时常量为 60000ms");

            string validExplain = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Explain, "");
            var req = new AiAnswerRequest
            {
                FileName = "测试.pptx",
                EntryMode = AiScopeEntryMode.Whole,
                Action = AiActionKind.Explain
            };

            // 1. HTTP 200 合法响应 -> Ok(响应原文)
            var okTransport = new FakeHttpTransport((_, __, ___) => new AiHttpTransportResponse
            {
                StatusCode = 200,
                Body = validExplain
            });
            var okProvider = new HttpAiAnswerProvider(string.Empty, okTransport);
            AiAnswerProviderResult okResult = okProvider.Ask(req);
            TestAssert.Equal(AiAnswerOutcomeKind.Ok, okResult.Kind, "HTTP 200 映射为 Ok");
            TestAssert.Equal(validExplain, okResult.ResponseJson, "HTTP 200 保留响应原文");
            TestAssert.False(okResult.FromCache, "HTTP 直连响应 FromCache=false");
            TestAssert.Equal(HttpAiAnswerProvider.DefaultEndpoint, okTransport.LastEndpoint, "请求发送到默认端点常量");
            TestAssert.Equal(60000, okTransport.LastTimeoutMs, "请求传入 60000ms 超时");

            // 2. HTTP 429 或响应体含 "error":"quota" -> Quota()
            TestAssert.Equal(
                AiAnswerOutcomeKind.Quota,
                HttpAiAnswerProvider.MapTransportResponse(new AiHttpTransportResponse { StatusCode = 429, Body = "" }).Kind,
                "HTTP 429 映射为 Quota");
            TestAssert.Equal(
                AiAnswerOutcomeKind.Quota,
                HttpAiAnswerProvider.MapTransportResponse(new AiHttpTransportResponse { StatusCode = 502, Body = "{\"error\":\"quota\",\"message\":\"exhausted\"}" }).Kind,
                "HTTP 502 且含 error:quota 映射为 Quota");
            TestAssert.Equal(
                AiAnswerOutcomeKind.Quota,
                HttpAiAnswerProvider.MapTransportResponse(new AiHttpTransportResponse { StatusCode = 200, Body = "{ \"error\" : \"quota\" }" }).Kind,
                "HTTP 200 且含 error:quota 映射为 Quota");

            // 3. 网络异常 -> Offline()
            TestAssert.Equal(
                AiAnswerOutcomeKind.Offline,
                HttpAiAnswerProvider.MapTransportResponse(new AiHttpTransportResponse { IsNetworkFailure = true }).Kind,
                "IsNetworkFailure 映射为 Offline");
            TestAssert.Equal(
                AiAnswerOutcomeKind.Offline,
                HttpAiAnswerProvider.MapTransportResponse(new AiHttpTransportResponse { StatusCode = 302, Body = "<html>login</html>" }).Kind,
                "HTTP 302 映射为 Offline");
            var dnsTransport = new FakeHttpTransport((_, __, ___) => { throw new WebException("dns", WebExceptionStatus.NameResolutionFailure); });
            TestAssert.Equal(AiAnswerOutcomeKind.Offline, new HttpAiAnswerProvider(string.Empty, dnsTransport).Ask(req).Kind, "DNS 失败异常映射为 Offline");
            var sockTransport = new FakeHttpTransport((_, __, ___) => { throw new SocketException(10061); });
            TestAssert.Equal(AiAnswerOutcomeKind.Offline, new HttpAiAnswerProvider(string.Empty, sockTransport).Ask(req).Kind, "SocketException 映射为 Offline");

            // 4. 其余 (400 / 5xx / 超时 / 坏响应 / 未知异常) -> Failed()
            TestAssert.Equal(
                AiAnswerOutcomeKind.Failed,
                HttpAiAnswerProvider.MapTransportResponse(new AiHttpTransportResponse { StatusCode = 400, Body = "{\"error\":\"bad_request\"}" }).Kind,
                "HTTP 400 映射为 Failed");
            TestAssert.Equal(
                AiAnswerOutcomeKind.Failed,
                HttpAiAnswerProvider.MapTransportResponse(new AiHttpTransportResponse { StatusCode = 500, Body = "{\"error\":\"upstream\"}" }).Kind,
                "HTTP 500 映射为 Failed");
            TestAssert.Equal(
                AiAnswerOutcomeKind.Failed,
                HttpAiAnswerProvider.MapTransportResponse(new AiHttpTransportResponse { IsTimeout = true }).Kind,
                "超时标识映射为 Failed");
            var timeoutTransport = new FakeHttpTransport((_, __, ___) => { throw new WebException("timeout", WebExceptionStatus.Timeout); });
            TestAssert.Equal(AiAnswerOutcomeKind.Failed, new HttpAiAnswerProvider(string.Empty, timeoutTransport).Ask(req).Kind, "WebException Timeout 映射为 Failed");
            TestAssert.Equal(
                AiAnswerOutcomeKind.Failed,
                HttpAiAnswerProvider.MapTransportResponse(new AiHttpTransportResponse { StatusCode = 200, Body = "" }).Kind,
                "HTTP 200 空响应映射为 Failed");
            TestAssert.Equal(
                AiAnswerOutcomeKind.Failed,
                HttpAiAnswerProvider.MapTransportResponse(new AiHttpTransportResponse { StatusCode = 200, Body = "<html>502</html>" }).Kind,
                "HTTP 200 非 JSON 坏响应映射为 Failed");
            TestAssert.Equal(
                AiAnswerOutcomeKind.Failed,
                HttpAiAnswerProvider.MapTransportResponse(new AiHttpTransportResponse { StatusCode = 200, Body = "{\"type\":\"unknown\"}" }).Kind,
                "HTTP 200 未知 type 映射为 Failed");
            var crashTransport = new FakeHttpTransport((_, __, ___) => { throw new InvalidOperationException("unexpected"); });
            TestAssert.Equal(AiAnswerOutcomeKind.Failed, new HttpAiAnswerProvider(string.Empty, crashTransport).Ask(req).Kind, "传输抛未知异常安全降级为 Failed");
        }

        private static void TestProductionConstructorsAndLoopbackTransport()
        {
            // 生产构造器（面板实际用的委托构造器）必须解析到默认端点，而不是空/错地址
            TestAssert.Equal(HttpAiAnswerProvider.DefaultEndpoint, new HttpAiAnswerProvider(() => string.Empty).Endpoint, "委托构造器解析默认端点");
            TestAssert.Equal(HttpAiAnswerProvider.DefaultEndpoint, new HttpAiAnswerProvider(string.Empty).Endpoint, "目录构造器解析默认端点");

            // 本地环回实测真实传输层（不走 Fake）：200 JSON 原样返回；302 不跟随、原样回状态码并映射 Offline
            int port;
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();

            string prefix = "http://127.0.0.1:" + port + "/";
            var listener = new HttpListener();
            listener.Prefixes.Add(prefix);
            listener.Start();
            var serverThread = new Thread(() =>
            {
                try
                {
                    while (listener.IsListening)
                    {
                        HttpListenerContext ctx = listener.GetContext();
                        string path = ctx.Request.Url.AbsolutePath;
                        if (path == "/ok")
                        {
                            byte[] buf = Encoding.UTF8.GetBytes("{\"type\":\"explain\"}");
                            ctx.Response.StatusCode = 200;
                            ctx.Response.ContentType = "application/json";
                            ctx.Response.ContentLength64 = buf.Length;
                            ctx.Response.OutputStream.Write(buf, 0, buf.Length);
                        }
                        else if (path == "/redir")
                        {
                            ctx.Response.StatusCode = 302;
                            ctx.Response.RedirectLocation = prefix + "ok";
                        }
                        else
                        {
                            ctx.Response.StatusCode = 404;
                        }

                        ctx.Response.Close();
                    }
                }
                catch
                {
                    // listener 停止时 GetContext 抛错，测试收尾正常路径
                }
            });
            serverThread.IsBackground = true;
            serverThread.Start();
            try
            {
                var transport = new WebRequestAiHttpTransport();
                AiHttpTransportResponse ok = transport.PostJson(prefix + "ok", "{}", 10000);
                TestAssert.Equal(200, ok.StatusCode, "环回 200 状态码");
                TestAssert.True(ok.Body != null && ok.Body.Contains("explain"), "环回 200 响应体可读");
                AiHttpTransportResponse redir = transport.PostJson(prefix + "redir", "{}", 10000);
                TestAssert.Equal(302, redir.StatusCode, "环回 302 不被自动跟随");
                TestAssert.Equal(AiAnswerOutcomeKind.Offline, HttpAiAnswerProvider.MapTransportResponse(redir).Kind, "环回 302 映射为 Offline");
            }
            finally
            {
                listener.Stop();
                listener.Close();
            }
        }

        private static void TestCachingAiAnswerProviderHitMissKeyIsolationAndResilience()
        {
            string tempDir = CreateTempSubDir("caching");
            try
            {
                string cfgDir = Path.Combine(tempDir, "_Config");
                Directory.CreateDirectory(cfgDir);

                string fileA = Path.Combine(tempDir, "三角函数.pptx");
                string fileB = Path.Combine(tempDir, "立体几何.pptx");
                File.WriteAllBytes(fileA, Encoding.UTF8.GetBytes("courseware-a-content"));
                File.WriteAllBytes(fileB, Encoding.UTF8.GetBytes("courseware-b-content"));

                int innerCalls = 0;
                var fakeInner = new DelegateProvider(r =>
                {
                    innerCalls++;
                    string json = FakeAiAnswerProvider.BuildResponseJson(r.Action, r.Variant);
                    return AiAnswerProviderResult.Ok(json);
                });

                var fixedTime = new DateTime(2026, 12, 2, 1, 20, 30);
                var caching = new CachingAiAnswerProvider(fakeInner, () => cfgDir, () => fixedTime);

                // 1. 首次未命中 -> 调 inner 并写缓存（FromCache=false）
                var reqPage14Explain = new AiAnswerRequest
                {
                    FilePath = fileA,
                    EntryMode = AiScopeEntryMode.Page,
                    PageNumber = 14,
                    Action = AiActionKind.Explain,
                    Variant = ""
                };
                AiAnswerProviderResult miss1 = caching.Ask(reqPage14Explain);
                TestAssert.Equal(AiAnswerOutcomeKind.Ok, miss1.Kind, "首次询问返回 Ok");
                TestAssert.False(miss1.FromCache, "首次未命中 FromCache=false");
                TestAssert.Equal(1, innerCalls, "首次未命中调用 inner 1 次");

                // 2. 再次同键询问 -> 命中缓存，不调 inner，FromCache=true
                AiAnswerProviderResult hit1 = caching.Ask(reqPage14Explain);
                TestAssert.Equal(AiAnswerOutcomeKind.Ok, hit1.Kind, "二次同键询问返回 Ok");
                TestAssert.True(hit1.FromCache, "缓存命中标记 FromCache=true");
                TestAssert.Equal(miss1.ResponseJson, hit1.ResponseJson, "缓存命中返回原文与首次一致");
                TestAssert.Equal(1, innerCalls, "命中缓存时不重复调用 inner");

                // 核验磁盘缓存记录 CreatedAt 与 ModelUsed=null
                TestAssert.True(FileFingerprintHelper.TryComputeFingerprint(fileA, out string fpA), "计算 fileA 指纹成功");
                AiAnswerRecord stored = AiAnswerCacheManager.TryGet(cfgDir, fpA, 14, "explain", "");
                TestAssert.True(
                    stored != null
                    && stored.CreatedAt == "2026-12-02 01:20:30"
                    && stored.ModelUsed == null,
                    "落盘缓存记录包含当前时间 CreatedAt 与可空 ModelUsed=null");

                // 3. 分键隔离：同文件不同页（第3页 / 整份0）、不同动作（Hint）、不同变体（followup-example）、不同文件（fileB）
                var reqPage3Explain = new AiAnswerRequest { FilePath = fileA, EntryMode = AiScopeEntryMode.Page, PageNumber = 3, Action = AiActionKind.Explain };
                var reqWholeExplain = new AiAnswerRequest { FilePath = fileA, EntryMode = AiScopeEntryMode.Whole, PageNumber = 0, Action = AiActionKind.Explain };
                var reqPage14Hint = new AiAnswerRequest { FilePath = fileA, EntryMode = AiScopeEntryMode.Page, PageNumber = 14, Action = AiActionKind.Hint };
                var reqPage14ExplainExample = new AiAnswerRequest { FilePath = fileA, EntryMode = AiScopeEntryMode.Page, PageNumber = 14, Action = AiActionKind.Explain, Variant = AiFollowUpVariants.Example };
                var reqFileBExplain = new AiAnswerRequest { FilePath = fileB, EntryMode = AiScopeEntryMode.Page, PageNumber = 14, Action = AiActionKind.Explain };

                AiAnswerProviderResult rPage3 = caching.Ask(reqPage3Explain);
                AiAnswerProviderResult rWhole = caching.Ask(reqWholeExplain);
                AiAnswerProviderResult rHint = caching.Ask(reqPage14Hint);
                AiAnswerProviderResult rVar = caching.Ask(reqPage14ExplainExample);
                AiAnswerProviderResult rFileB = caching.Ask(reqFileBExplain);

                TestAssert.False(rPage3.FromCache || rWhole.FromCache || rHint.FromCache || rVar.FromCache || rFileB.FromCache, "不同页/整份/动作/变体/指纹均独立未串键");
                TestAssert.Equal(6, innerCalls, "5 个独立键各自调 inner 一次");

                TestAssert.True(caching.Ask(reqPage3Explain).FromCache, "第3页独立命中缓存");
                TestAssert.True(caching.Ask(reqWholeExplain).FromCache, "整份(page=0)独立命中缓存");
                TestAssert.True(caching.Ask(reqPage14Hint).FromCache, "不同动作 Hint 独立命中缓存");
                TestAssert.True(caching.Ask(reqPage14ExplainExample).FromCache, "追问 variant 独立命中缓存");
                TestAssert.True(caching.Ask(reqFileBExplain).FromCache, "不同文件指纹独立命中缓存");
                TestAssert.Equal(6, innerCalls, "二次回查全部命中缓存未增调 inner");

                // 4. 非 Ok 结果（Offline / Quota / Failed）不写缓存
                var nonOkTypes = new[] { AiAnswerOutcomeKind.Offline, AiAnswerOutcomeKind.Quota, AiAnswerOutcomeKind.Failed };
                for (int i = 0; i < nonOkTypes.Length; i++)
                {
                    AiAnswerOutcomeKind kind = nonOkTypes[i];
                    var nonOkProvider = new CachingAiAnswerProvider(
                        new DelegateProvider(_ =>
                        {
                            innerCalls++;
                            return kind == AiAnswerOutcomeKind.Offline
                                ? AiAnswerProviderResult.Offline()
                                : (kind == AiAnswerOutcomeKind.Quota ? AiAnswerProviderResult.Quota() : AiAnswerProviderResult.Failed());
                        }),
                        cfgDir);

                    var quizReq = new AiAnswerRequest
                    {
                        FilePath = fileA,
                        EntryMode = AiScopeEntryMode.Page,
                        PageNumber = 14,
                        Action = AiActionKind.Quiz
                    };
                    AiAnswerProviderResult nonOkRes = nonOkProvider.Ask(quizReq);
                    TestAssert.Equal(kind, nonOkRes.Kind, "非 Ok 结果透传 " + kind);
                    TestAssert.Equal(null, AiAnswerCacheManager.TryGet(cfgDir, fpA, 14, "quiz", ""), kind + " 不写入缓存");
                }

                // 5. 异常降级：缺失文件（算指纹失败）、损坏缓存 JSON、空 configDir 一律直调 inner 不抛异常
                var missingFileReq = new AiAnswerRequest
                {
                    FilePath = Path.Combine(tempDir, "does_not_exist.pptx"),
                    EntryMode = AiScopeEntryMode.Whole,
                    Action = AiActionKind.Explain
                };
                AiAnswerProviderResult missingRes = caching.Ask(missingFileReq);
                TestAssert.Equal(AiAnswerOutcomeKind.Ok, missingRes.Kind, "指纹计算失败降级直调 inner 返回 Ok");
                TestAssert.False(missingRes.FromCache, "指纹失败时 FromCache=false");

                File.WriteAllText(AiAnswerCacheManager.GetCachePath(cfgDir), "{corrupt json", Encoding.UTF8);
                AiAnswerProviderResult corruptCacheRes = caching.Ask(reqPage14Explain);
                TestAssert.Equal(AiAnswerOutcomeKind.Ok, corruptCacheRes.Kind, "缓存文件损坏时降级直调 inner 返回 Ok");

                var emptyCfgCaching = new CachingAiAnswerProvider(fakeInner, () => throw new IOException("cfg err"));
                AiAnswerProviderResult cfgErrRes = emptyCfgCaching.Ask(reqPage14Explain);
                TestAssert.Equal(AiAnswerOutcomeKind.Ok, cfgErrRes.Kind, "configDir 提供者抛异常时降级直调 inner 返回 Ok");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static void TestHistoryCacheLookupAndPanelIntegration()
        {
            string tempDir = CreateTempSubDir("history_wire");
            try
            {
                string cfgDir = Path.Combine(tempDir, "_Config");
                Directory.CreateDirectory(cfgDir);

                string pptxPath = Path.Combine(tempDir, "1201_三角函数复习.pptx");
                string otherPath = Path.Combine(tempDir, "1201_其他课件.pptx");
                File.WriteAllBytes(pptxPath, Encoding.UTF8.GetBytes("slide-a-data"));
                File.WriteAllBytes(otherPath, Encoding.UTF8.GetBytes("slide-b-data"));

                TestAssert.False(AiHistoryCacheHelper.HasAnyForFile(cfgDir, pptxPath), "无缓存时 HasAnyForFile 返回 false");

                TestAssert.True(FileFingerprintHelper.TryComputeFingerprint(pptxPath, out string fp), "计算 pptxPath 指纹");
                TestAssert.True(FileFingerprintHelper.TryComputeFingerprint(otherPath, out string fpOther), "计算 otherPath 指纹");

                // 仅先为 otherPath 写缓存，验证 pptxPath 不误判
                AiAnswerCacheManager.Put(cfgDir, new AiAnswerRecord
                {
                    FileFingerprint = fpOther,
                    PageNumber = 1,
                    Action = "explain",
                    Variant = "",
                    ResponseJson = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Explain, ""),
                    CreatedAt = "2026-12-02 01:00:00"
                });
                TestAssert.False(AiHistoryCacheHelper.HasAnyForFile(cfgDir, pptxPath), "仅他文件有缓存时当前文件 HasAnyForFile 仍为 false");

                // 为 pptxPath 写入 page 5 Hint 缓存 + page 14 KeyPoints 缓存
                string hintP5Json = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Hint, "");
                string kpP14Json = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.KeyPoints, "");
                AiAnswerCacheManager.Put(cfgDir, new AiAnswerRecord
                {
                    FileFingerprint = fp,
                    PageNumber = 5,
                    Action = "hint",
                    Variant = "",
                    ResponseJson = hintP5Json,
                    CreatedAt = "2026-12-02 01:05:00"
                });
                AiAnswerCacheManager.Put(cfgDir, new AiAnswerRecord
                {
                    FileFingerprint = fp,
                    PageNumber = 14,
                    Action = "keypoints",
                    Variant = "",
                    ResponseJson = kpP14Json,
                    CreatedAt = "2026-12-02 01:10:00"
                });
                TestAssert.True(AiHistoryCacheHelper.HasAnyForFile(cfgDir, pptxPath), "当前文件有缓存时 HasAnyForFile 返回 true");

                // 1. 优先命中当前键 (page=5, action=hint)
                AiAnswerRecord exactHit = AiHistoryCacheHelper.TryLoadRecordForHistory(cfgDir, pptxPath, 5, "hint", "");
                TestAssert.True(exactHit != null && exactHit.PageNumber == 5 && exactHit.Action == "hint", "优先加载当前键缓存记录");

                // 2. 当前键未命中 (page=14, action=quiz) -> 回退加载同文件可用缓存 (page=14, keypoints)
                AiAnswerRecord fallbackHit = AiHistoryCacheHelper.TryLoadRecordForHistory(cfgDir, pptxPath, 14, "quiz", "");
                TestAssert.True(fallbackHit != null && fallbackHit.PageNumber == 14 && fallbackHit.Action == "keypoints", "当前键无缓存时加载同文件另一条缓存记录");

                // 3. 另一范围未命中 (page=0, action=explain) -> 回退加载该文件最新有效缓存
                AiAnswerRecord wholeFallback = AiHistoryCacheHelper.TryLoadRecordForHistory(cfgDir, pptxPath, 0, "explain", "");
                TestAssert.True(wholeFallback != null && wholeFallback.Action == "keypoints", "整份未命中时回退加载该文件有效缓存");

                // 4. AiPanelLogic.LoadCachedRecord 按自身 action 渲染并正确显示头部与缓存标记 + 主题快照保留 CurrentSubject
                var logic = new AiPanelLogic();
                logic.BeginOpen(pptxPath, "数学");
                TestAssert.Equal("数学", logic.CurrentSubject, "BeginOpen 记录当前课件学科");
                logic.CompletePageLoad(pptxPath, new List<CoursePage>
                {
                    new CoursePage { PageNumber = 5, Text = "p5", FirstLine = "第5页" },
                    new CoursePage { PageNumber = 14, Text = "p14", FirstLine = "第14页" }
                });
                logic.SelectWhole();
                logic.SelectAction(AiActionKind.Explain);
                logic.CompleteAnswerLoad(AiAnswerProviderResult.Offline(), false);
                TestAssert.Equal(AiResultPhase.Offline, logic.ResultPhase, "先进入 Offline 态");

                AiAnswerRecord loadedForWholeOffline = AiHistoryCacheHelper.TryLoadRecordForHistory(cfgDir, pptxPath, 5, "hint", "");
                TestAssert.True(logic.LoadCachedRecord(loadedForWholeOffline), "LoadCachedRecord 成功加载第 5 页 Hint 缓存");
                TestAssert.Equal(AiPanelState.Result, logic.State, "加载缓存后状态为 Result");
                TestAssert.Equal(AiResultPhase.Ready, logic.ResultPhase, "加载缓存后阶段为 Ready");
                TestAssert.Equal(AiActionKind.Hint, logic.SelectedAction.Value, "按缓存自身 action 切换为 Hint");
                TestAssert.Equal(AiScopeEntryMode.Page, logic.EntryMode, "按缓存自身页范围恢复为 Page");
                TestAssert.Equal(5, logic.SelectedPageNumber, "按缓存自身页码恢复为 5");
                TestAssert.Equal("题目点拨 · 第 5 页", logic.ResultHeaderTitle, "结果头部小标显示缓存自身的动作与页码");
                TestAssert.True(logic.IsResultFromCache, "加载历史缓存时标记 IsResultFromCache=true");
                TestAssert.True(logic.ShowFollowUpBar, "加载历史缓存后显示追问条");

                // Subject 在 RequestBuilder 与 ViewSnapshot 中往返保留
                AiAnswerRequest builtReq = AiAnswerRequestBuilder.Build(logic, "", "");
                TestAssert.Equal("数学", builtReq.Subject, "AiAnswerRequestBuilder 携带学科 Subject");
                AiPanelViewSnapshot snap = logic.ExportSnapshot();
                var restored = new AiPanelLogic();
                restored.RestoreSnapshot(snap);
                TestAssert.Equal("数学", restored.CurrentSubject, "AiPanelViewSnapshot 保留 CurrentSubject");

                // 坏缓存记录不破坏状态
                TestAssert.False(logic.LoadCachedRecord(new AiAnswerRecord { Action = "unknown", ResponseJson = "{}" }), "未知 action 缓存记录拒绝加载");
                TestAssert.False(logic.LoadCachedRecord(new AiAnswerRecord { Action = "explain", ResponseJson = "{bad" }), "损坏 JSON 缓存记录拒绝加载");

                // 5. AiAnswerLoadRunner + CachingAiAnswerProvider + HttpAiAnswerProvider 串联验证 FromCache 自动衔接
                int httpCount = 0;
                var fakeTransport = new FakeHttpTransport((_, __, ___) =>
                {
                    httpCount++;
                    return new AiHttpTransportResponse
                    {
                        StatusCode = 200,
                        Body = FakeAiAnswerProvider.BuildResponseJson(AiActionKind.Explain, "")
                    };
                });
                var chain = new CachingAiAnswerProvider(new HttpAiAnswerProvider(cfgDir, fakeTransport), cfgDir);

                var uiActions = new Queue<Action>();
                var syncRunner = new AiAnswerLoadRunner(w => { w(); return true; }, a => uiActions.Enqueue(a));
                var explainReq = new AiAnswerRequest
                {
                    FilePath = pptxPath,
                    FileName = Path.GetFileName(pptxPath),
                    Subject = "数学",
                    EntryMode = AiScopeEntryMode.Whole,
                    PageNumber = 0,
                    Pages = logic.Pages,
                    Action = AiActionKind.Explain
                };

                AiAnswerProviderResult firstAsync = null;
                syncRunner.StartAsk(explainReq, chain, r => firstAsync = r);
                while (uiActions.Count > 0) uiActions.Dequeue()();
                TestAssert.True(firstAsync != null && firstAsync.Kind == AiAnswerOutcomeKind.Ok && !firstAsync.FromCache, "链路首次请求走 HTTP 且 FromCache=false");
                TestAssert.Equal(1, httpCount, "链路首次触发 HTTP 1 次");

                AiAnswerProviderResult secondAsync = null;
                syncRunner.StartAsk(explainReq, chain, r => secondAsync = r);
                while (uiActions.Count > 0) uiActions.Dequeue()();
                TestAssert.True(secondAsync != null && secondAsync.Kind == AiAnswerOutcomeKind.Ok && secondAsync.FromCache, "链路二次请求命中缓存且 FromCache=true");
                TestAssert.Equal(1, httpCount, "链路二次请求未再打 HTTP");

                logic.BackToActions();
                logic.SelectAction(AiActionKind.Explain);
                logic.CompleteAnswerLoad(secondAsync);
                TestAssert.True(logic.IsResultFromCache, "AiPanelLogic.CompleteAnswerLoad 自动识别 ProviderResult.FromCache 显示缓存角标");

                // 6. 检查 MainForm / AiAnswerPanel 存在配置路径解析与默认真链路接线（无头反射）
                MethodInfo resolveCfgMethod = typeof(MainForm).GetMethod(
                    "ResolveAiConfigDir",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                ConstructorInfo panelCfgCtor = typeof(AiAnswerPanel).GetConstructor(
                    BindingFlags.Instance | BindingFlags.NonPublic,
                    null,
                    new[] { typeof(Func<string>) },
                    null);
                TestAssert.True(resolveCfgMethod != null && panelCfgCtor != null, "MainForm 与 AiAnswerPanel 具备 _Config 路径注入构造函数");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static AiTutorRequestPayload DeserializePayload(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var serializer = new DataContractJsonSerializer(typeof(AiTutorRequestPayload));
                return serializer.ReadObject(ms) as AiTutorRequestPayload;
            }
        }

        private static byte[] CreatePngBytes(int width, int height)
        {
            using (var bmp = new Bitmap(width, height))
            using (Graphics g = Graphics.FromImage(bmp))
            using (var ms = new MemoryStream())
            {
                g.Clear(Color.CornflowerBlue);
                using (var pen = new Pen(Color.White, 8f))
                {
                    g.DrawLine(pen, 0, 0, width, height);
                    g.DrawRectangle(pen, 40, 40, width - 80, height - 80);
                }

                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }

        private static void WriteSamplePptxWithMedia(string outputPath, string mediaEntryPath, byte[] mediaBytes)
        {
            string presXml = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><p:sldIdLst><p:sldId id=\"256\" r:id=\"rId1\"/></p:sldIdLst></p:presentation>";
            string presRels = "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide1.xml\"/></Relationships>";
            string slideXml = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><p:cSld><p:spTree><p:sp><p:txBody><a:p><a:r><a:t>图片页例题</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld></p:sld>";

            string mediaRelTarget = mediaEntryPath.StartsWith("ppt/", StringComparison.OrdinalIgnoreCase)
                ? "../" + mediaEntryPath.Substring("ppt/".Length)
                : mediaEntryPath;
            string slideRels = "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"" + mediaRelTarget + "\"/></Relationships>";

            var entries = new List<KeyValuePair<string, byte[]>>
            {
                new KeyValuePair<string, byte[]>("ppt/presentation.xml", Encoding.UTF8.GetBytes(presXml)),
                new KeyValuePair<string, byte[]>("ppt/_rels/presentation.xml.rels", Encoding.UTF8.GetBytes(presRels)),
                new KeyValuePair<string, byte[]>("ppt/slides/slide1.xml", Encoding.UTF8.GetBytes(slideXml)),
                new KeyValuePair<string, byte[]>("ppt/slides/_rels/slide1.xml.rels", Encoding.UTF8.GetBytes(slideRels)),
                new KeyValuePair<string, byte[]>(mediaEntryPath, mediaBytes ?? new byte[0])
            };

            WriteStoredZip(outputPath, entries);
        }

        private static void WriteStoredZip(string path, IList<KeyValuePair<string, byte[]>> entries)
        {
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var bw = new BinaryWriter(fs))
            {
                var centralRecords = new List<byte[]>();
                for (int i = 0; i < entries.Count; i++)
                {
                    byte[] nameBytes = Encoding.UTF8.GetBytes(entries[i].Key);
                    byte[] data = entries[i].Value ?? new byte[0];
                    uint crc = ComputeCrc32(data);
                    uint localOffset = (uint)fs.Position;

                    bw.Write((uint)0x04034B50);
                    bw.Write((ushort)20);
                    bw.Write((ushort)0x0800);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write(crc);
                    bw.Write((uint)data.Length);
                    bw.Write((uint)data.Length);
                    bw.Write((ushort)nameBytes.Length);
                    bw.Write((ushort)0);
                    bw.Write(nameBytes);
                    bw.Write(data);

                    using (var cdMs = new MemoryStream())
                    using (var cdBw = new BinaryWriter(cdMs))
                    {
                        cdBw.Write((uint)0x02014B50);
                        cdBw.Write((ushort)20);
                        cdBw.Write((ushort)20);
                        cdBw.Write((ushort)0x0800);
                        cdBw.Write((ushort)0);
                        cdBw.Write((ushort)0);
                        cdBw.Write((ushort)0);
                        cdBw.Write(crc);
                        cdBw.Write((uint)data.Length);
                        cdBw.Write((uint)data.Length);
                        cdBw.Write((ushort)nameBytes.Length);
                        cdBw.Write((ushort)0);
                        cdBw.Write((ushort)0);
                        cdBw.Write((ushort)0);
                        cdBw.Write((ushort)0);
                        cdBw.Write((uint)0);
                        cdBw.Write(localOffset);
                        cdBw.Write(nameBytes);
                        centralRecords.Add(cdMs.ToArray());
                    }
                }

                uint cdOffset = (uint)fs.Position;
                int cdSize = 0;
                for (int i = 0; i < centralRecords.Count; i++)
                {
                    bw.Write(centralRecords[i]);
                    cdSize += centralRecords[i].Length;
                }

                bw.Write((uint)0x06054B50);
                bw.Write((ushort)0);
                bw.Write((ushort)0);
                bw.Write((ushort)centralRecords.Count);
                bw.Write((ushort)centralRecords.Count);
                bw.Write((uint)cdSize);
                bw.Write(cdOffset);
                bw.Write((ushort)0);
            }
        }

        private static uint ComputeCrc32(byte[] data)
        {
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < data.Length; i++)
            {
                crc ^= data[i];
                for (int b = 0; b < 8; b++)
                {
                    crc = (crc & 1u) != 0 ? (crc >> 1) ^ 0xEDB88320u : (crc >> 1);
                }
            }

            return crc ^ 0xFFFFFFFFu;
        }

        private static string CreateTempSubDir(string prefix)
        {
            string dir = Path.Combine(Path.GetTempPath(), "SlideKeeperStage5b_" + prefix + "_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }

        private sealed class FakeHttpTransport : IAiHttpTransport
        {
            private readonly Func<string, string, int, AiHttpTransportResponse> _handler;

            public FakeHttpTransport(Func<string, string, int, AiHttpTransportResponse> handler)
            {
                _handler = handler;
            }

            public string LastEndpoint { get; private set; }
            public string LastBody { get; private set; }
            public int LastTimeoutMs { get; private set; }

            public System.Collections.Generic.IReadOnlyDictionary<string, string> LastHeaders { get; private set; }

            public AiHttpTransportResponse PostJson(string endpointUrl, string jsonBody, int timeoutMs)
            {
                return PostJson(endpointUrl, jsonBody, timeoutMs, null);
            }

            public AiHttpTransportResponse PostJson(string endpointUrl, string jsonBody, int timeoutMs, System.Collections.Generic.IReadOnlyDictionary<string, string> headers)
            {
                LastEndpoint = endpointUrl;
                LastBody = jsonBody;
                LastTimeoutMs = timeoutMs;
                LastHeaders = headers;
                return _handler(endpointUrl, jsonBody, timeoutMs);
            }
        }

        private sealed class DelegateProvider : IAiAnswerProvider
        {
            private readonly Func<AiAnswerRequest, AiAnswerProviderResult> _handler;

            public DelegateProvider(Func<AiAnswerRequest, AiAnswerProviderResult> handler)
            {
                _handler = handler;
            }

            public AiAnswerProviderResult Ask(AiAnswerRequest request)
            {
                return _handler(request);
            }
        }
    }
}
