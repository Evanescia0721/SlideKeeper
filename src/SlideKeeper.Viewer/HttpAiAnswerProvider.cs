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

    /// <summary>
    /// 真实 HTTP AI 提供者：按单5契约组装 payload（含可选页内缩放图）、通过可注入传输层 POST 并映射四路状态。
    /// </summary>
    public sealed class HttpAiAnswerProvider : IAiAnswerProvider
    {
        public const string DefaultEndpoint = "https://example.com/slidekeeper-tutor";
        public const int DefaultTimeoutMs = 60000;

        private readonly Func<string> _configDirProvider;
        private readonly IAiHttpTransport _transport;
        private readonly Func<AiAnswerRequest, string> _imageBase64Provider;
        private readonly string _endpoint;
        private readonly int _timeoutMs;

        public HttpAiAnswerProvider()
            : this(() => ViewerConfigLoader.ResolveConfigDir(ViewerConfigLoader.DetermineInitialLibraryRoot()))
        {
        }

        public HttpAiAnswerProvider(string configDir)
            : this(() => configDir ?? string.Empty, null, null, null, DefaultTimeoutMs)
        {
        }

        public HttpAiAnswerProvider(Func<string> configDirProvider)
            : this(configDirProvider, null, null, null, DefaultTimeoutMs)
        {
        }

        public HttpAiAnswerProvider(
            string configDir,
            IAiHttpTransport transport,
            string endpoint = DefaultEndpoint,
            int timeoutMs = DefaultTimeoutMs)
            : this(() => configDir ?? string.Empty, transport, null, endpoint, timeoutMs)
        {
        }

        public HttpAiAnswerProvider(
            Func<string> configDirProvider,
            IAiHttpTransport transport,
            Func<AiAnswerRequest, string> imageBase64Provider = null,
            string endpoint = DefaultEndpoint,
            int timeoutMs = DefaultTimeoutMs)
        {
            _configDirProvider = configDirProvider ?? (() => string.Empty);
            _transport = transport ?? new WebRequestAiHttpTransport();
            _imageBase64Provider = imageBase64Provider ?? AiTutorPayloadBuilder.TryPreparePageImageBase64;
            _endpoint = string.IsNullOrWhiteSpace(endpoint) ? DefaultEndpoint : endpoint.Trim();
            _timeoutMs = timeoutMs > 0 ? timeoutMs : DefaultTimeoutMs;
        }

        public string Endpoint
        {
            get { return _endpoint; }
        }

        public int TimeoutMs
        {
            get { return _timeoutMs; }
        }

        public AiAnswerProviderResult Ask(AiAnswerRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.ActionKey))
            {
                return AiAnswerProviderResult.Failed();
            }

            try
            {
                string configDir = string.Empty;
                try
                {
                    configDir = _configDirProvider() ?? string.Empty;
                }
                catch
                {
                    configDir = string.Empty;
                }

                string deviceId = DeviceIdProvider.GetOrCreate(configDir);
                string imageBase64 = null;
                if (string.Equals(request.ScopeType, "page", StringComparison.Ordinal))
                {
                    try
                    {
                        imageBase64 = _imageBase64Provider(request);
                    }
                    catch
                    {
                        imageBase64 = null;
                    }
                }

                AiTutorRequestPayload payload = AiTutorPayloadBuilder.BuildPayload(request, deviceId, imageBase64);
                string jsonBody = AiTutorPayloadBuilder.SerializePayloadJson(payload);
                if (string.IsNullOrWhiteSpace(jsonBody))
                {
                    return AiAnswerProviderResult.Failed();
                }

                AiHttpTransportResponse response = _transport.PostJson(_endpoint, jsonBody, _timeoutMs);
                return MapTransportResponse(response);
            }
            catch (Exception ex)
            {
                return MapException(ex);
            }
        }

        public static AiAnswerProviderResult MapTransportResponse(AiHttpTransportResponse response)
        {
            if (response == null)
            {
                return AiAnswerProviderResult.Failed();
            }

            if (response.IsTimeout)
            {
                return AiAnswerProviderResult.Failed();
            }

            if (response.IsNetworkFailure)
            {
                return AiAnswerProviderResult.Offline();
            }

            if (response.Error != null && response.StatusCode == 0)
            {
                return MapException(response.Error);
            }

            string body = response.Body ?? string.Empty;
            if (response.StatusCode == 429)
            {
                return AiAnswerProviderResult.Quota();
            }

            AiTutorResponseShell shell = TryParseResponseShell(body);
            if (shell != null && string.Equals(TrimSafe(shell.Error), "quota", StringComparison.OrdinalIgnoreCase))
            {
                return AiAnswerProviderResult.Quota();
            }

            if (shell == null && ContainsQuotaErrorPattern(body))
            {
                return AiAnswerProviderResult.Quota();
            }

            if (response.StatusCode >= 300 && response.StatusCode < 400)
            {
                // 3xx 说明请求根本没到中转（多半是校园网认证拦截或网关跳转），按离线处理
                return AiAnswerProviderResult.Offline();
            }

            if (response.StatusCode != 200)
            {
                return AiAnswerProviderResult.Failed();
            }

            if (string.IsNullOrWhiteSpace(body))
            {
                return AiAnswerProviderResult.Failed();
            }

            if (shell != null && !string.IsNullOrWhiteSpace(shell.Error))
            {
                return AiAnswerProviderResult.Failed();
            }

            if (!AiAnswerResultParser.Parse(body).IsSuccess)
            {
                return AiAnswerProviderResult.Failed();
            }

            return AiAnswerProviderResult.Ok(body);
        }

        public static AiAnswerProviderResult MapException(Exception ex)
        {
            return AiProviderErrorMapping.MapException(ex);
        }

        private static AiTutorResponseShell TryParseResponseShell(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
            {
                return null;
            }

            string trimmed = body.Trim();
            if (!trimmed.StartsWith("{", StringComparison.Ordinal) || !trimmed.EndsWith("}", StringComparison.Ordinal))
            {
                return null;
            }

            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(trimmed);
                using (var ms = new MemoryStream(bytes))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AiTutorResponseShell));
                    return serializer.ReadObject(ms) as AiTutorResponseShell;
                }
            }
            catch
            {
                return null;
            }
        }

        private static bool ContainsQuotaErrorPattern(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
            {
                return false;
            }

            int searchStart = 0;
            while (searchStart < body.Length)
            {
                int keyIndex = body.IndexOf("\"error\"", searchStart, StringComparison.OrdinalIgnoreCase);
                if (keyIndex < 0)
                {
                    return false;
                }

                int pos = keyIndex + "\"error\"".Length;
                while (pos < body.Length && char.IsWhiteSpace(body[pos]))
                {
                    pos++;
                }

                if (pos < body.Length && body[pos] == ':')
                {
                    pos++;
                    while (pos < body.Length && char.IsWhiteSpace(body[pos]))
                    {
                        pos++;
                    }

                    const string quotaToken = "\"quota\"";
                    if (pos + quotaToken.Length <= body.Length
                        && string.Compare(body, pos, quotaToken, 0, quotaToken.Length, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        return true;
                    }
                }

                searchStart = keyIndex + 1;
            }

            return false;
        }

        private static string TrimSafe(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
        }

        [DataContract]
        private sealed class AiTutorResponseShell
        {
            [DataMember(Name = "type")]
            public string Type { get; set; }

            [DataMember(Name = "error")]
            public string Error { get; set; }
        }
    }
}
