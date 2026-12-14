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
    public sealed class AiHttpTransportResponse
    {
        public int StatusCode { get; set; }
        public string Body { get; set; } = string.Empty;
        public bool IsNetworkFailure { get; set; }
        public bool IsTimeout { get; set; }
        public Exception Error { get; set; }
    }

    public interface IAiHttpTransport
    {
        AiHttpTransportResponse PostJson(string endpointUrl, string jsonBody, int timeoutMs);

        AiHttpTransportResponse PostJson(string endpointUrl, string jsonBody, int timeoutMs, IReadOnlyDictionary<string, string> headers);
    }

    internal sealed class WebRequestAiHttpTransport : IAiHttpTransport
    {
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public AiHttpTransportResponse PostJson(string endpointUrl, string jsonBody, int timeoutMs)
        {
            return PostJson(endpointUrl, jsonBody, timeoutMs, null);
        }

        public AiHttpTransportResponse PostJson(string endpointUrl, string jsonBody, int timeoutMs, IReadOnlyDictionary<string, string> headers)
        {
            if (string.IsNullOrWhiteSpace(endpointUrl))
            {
                return new AiHttpTransportResponse { Error = new ArgumentException("endpointUrl is empty") };
            }

            try
            {
                EnsureTls12Enabled();

                var request = (HttpWebRequest)WebRequest.Create(endpointUrl);
                request.Method = "POST";
                request.ContentType = "application/json";
                request.Accept = "application/json";
                if (headers != null)
                {
                    foreach (KeyValuePair<string, string> header in headers)
                    {
                        if (string.IsNullOrWhiteSpace(header.Key) || header.Value == null)
                        {
                            continue;
                        }

                        request.Headers[header.Key] = header.Value;
                    }
                }
                // 不跟随重定向：校园网认证页/CDN 的 302 会把 POST 降级成 GET 并吞掉请求体，
                // 3xx 原样回到 MapTransportResponse 按「连不上」处理更符合现场。
                request.AllowAutoRedirect = false;
                if (request.ServicePoint != null)
                {
                    request.ServicePoint.Expect100Continue = false;
                }
                request.Timeout = timeoutMs;
                request.ReadWriteTimeout = timeoutMs;

                byte[] bodyBytes = Utf8NoBom.GetBytes(jsonBody ?? string.Empty);
                request.ContentLength = bodyBytes.Length;
                using (Stream reqStream = request.GetRequestStream())
                {
                    reqStream.Write(bodyBytes, 0, bodyBytes.Length);
                }

                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    return new AiHttpTransportResponse
                    {
                        StatusCode = (int)response.StatusCode,
                        Body = ReadResponseBodySafely(response)
                    };
                }
            }
            catch (WebException wex)
            {
                return FromWebException(wex);
            }
            catch (SocketException sex)
            {
                return new AiHttpTransportResponse
                {
                    IsNetworkFailure = true,
                    Error = sex
                };
            }
            catch (TimeoutException tex)
            {
                return new AiHttpTransportResponse
                {
                    IsTimeout = true,
                    Error = tex
                };
            }
            catch (Exception ex)
            {
                return new AiHttpTransportResponse
                {
                    Error = ex
                };
            }
        }

        internal static AiHttpTransportResponse FromWebException(WebException wex)
        {
            if (wex == null)
            {
                return new AiHttpTransportResponse();
            }

            if (wex.Status == WebExceptionStatus.Timeout)
            {
                return new AiHttpTransportResponse
                {
                    IsTimeout = true,
                    Error = wex
                };
            }

            var errResp = wex.Response as HttpWebResponse;
            if (errResp != null)
            {
                using (errResp)
                {
                    return new AiHttpTransportResponse
                    {
                        StatusCode = (int)errResp.StatusCode,
                        Body = ReadResponseBodySafely(errResp),
                        Error = wex
                    };
                }
            }

            if (IsNetworkWebExceptionStatus(wex.Status) || HasSocketException(wex.InnerException))
            {
                return new AiHttpTransportResponse
                {
                    IsNetworkFailure = true,
                    Error = wex
                };
            }

            return new AiHttpTransportResponse
            {
                Error = wex
            };
        }

        private static bool IsNetworkWebExceptionStatus(WebExceptionStatus status)
        {
            switch (status)
            {
                case WebExceptionStatus.NameResolutionFailure:
                case WebExceptionStatus.ConnectFailure:
                case WebExceptionStatus.ConnectionClosed:
                case WebExceptionStatus.KeepAliveFailure:
                case WebExceptionStatus.ProxyNameResolutionFailure:
                case WebExceptionStatus.ReceiveFailure:
                case WebExceptionStatus.SendFailure:
                case WebExceptionStatus.PipelineFailure:
                case WebExceptionStatus.RequestProhibitedByProxy:
                    return true;
                default:
                    return false;
            }
        }

        private static bool HasSocketException(Exception ex)
        {
            Exception current = ex;
            int guard = 0;
            while (current != null && guard++ < 8)
            {
                if (current is SocketException)
                {
                    return true;
                }

                current = current.InnerException;
            }

            return false;
        }

        private static string ReadResponseBodySafely(HttpWebResponse response)
        {
            if (response == null)
            {
                return string.Empty;
            }

            try
            {
                using (Stream stream = response.GetResponseStream())
                {
                    if (stream == null)
                    {
                        return string.Empty;
                    }

                    using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                    {
                        return reader.ReadToEnd() ?? string.Empty;
                    }
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        private static void EnsureTls12Enabled()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
                // 旧运行时不支持修改时静默忽略
            }
        }
    }


    internal static class AiProviderErrorMapping
    {
            public static AiAnswerProviderResult MapException(Exception ex)
            {
                if (ex == null)
                {
                    return AiAnswerProviderResult.Failed();
                }

                if (ex is TimeoutException)
                {
                    return AiAnswerProviderResult.Failed();
                }

                if (ex is SocketException)
                {
                    return AiAnswerProviderResult.Offline();
                }

                var wex = ex as WebException;
                if (wex != null)
                {
                    AiHttpTransportResponse mapped = WebRequestAiHttpTransport.FromWebException(wex);
                    if (mapped.IsTimeout)
                    {
                        return AiAnswerProviderResult.Failed();
                    }

                    if (mapped.IsNetworkFailure)
                    {
                        return AiAnswerProviderResult.Offline();
                    }

                    if (mapped.StatusCode == 429)
                    {
                        return AiAnswerProviderResult.Quota();
                    }

                    if (mapped.StatusCode >= 300 && mapped.StatusCode < 400)
                    {
                        return AiAnswerProviderResult.Offline();
                    }

                    if (mapped.StatusCode > 0)
                    {
                        return AiAnswerProviderResult.Failed();
                    }

                    return AiAnswerProviderResult.Failed();
                }

                return AiAnswerProviderResult.Failed();
            }
    }
}
