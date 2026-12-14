using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// AI 解答缓存装饰者：按「文件指纹 + 页码(整份=0) + ActionKey + Variant」查写 Core 缓存，命中时标记 FromCache=true。
    /// 任何指纹或缓存异常一律静默降级直调 inner，不阻断主流程。
    /// </summary>
    public sealed class CachingAiAnswerProvider : IAiAnswerProvider
    {
        private readonly IAiAnswerProvider _inner;
        private readonly Func<string> _configDirProvider;
        private readonly Func<DateTime> _nowProvider;
        private readonly string _providerTag;
        private readonly Func<string> _providerTagProvider;

        public CachingAiAnswerProvider(IAiAnswerProvider inner, string configDir)
            : this(inner, () => configDir ?? string.Empty, null)
        {
        }

        public CachingAiAnswerProvider(
            IAiAnswerProvider inner,
            Func<string> configDirProvider,
            Func<DateTime> nowProvider = null)
            : this(inner, configDirProvider, nowProvider, null)
        {
        }

        public CachingAiAnswerProvider(
            IAiAnswerProvider inner,
            Func<string> configDirProvider,
            Func<DateTime> nowProvider,
            string providerTag)
            : this(inner, configDirProvider, nowProvider, providerTag, null)
        {
        }

        public CachingAiAnswerProvider(
            IAiAnswerProvider inner,
            Func<string> configDirProvider,
            Func<DateTime> nowProvider,
            string providerTag,
            Func<string> providerTagProvider)
        {
            _inner = inner;
            _configDirProvider = configDirProvider ?? (() => string.Empty);
            _nowProvider = nowProvider;
            _providerTag = string.IsNullOrWhiteSpace(providerTag) ? "relay" : providerTag;
            _providerTagProvider = providerTagProvider;
        }

        public string ProviderTag
        {
            get { return CurrentProviderTag(); }
        }

        // 标签每次现算：用户在设置里换了服务商/模型后，同一实例也要立刻按新标签读写缓存，
        // 否则会出现「请求发给新模型、缓存却按旧标签命中」的跨模型串话（v1.6.4 复查修复）。
        private string CurrentProviderTag()
        {
            if (_providerTagProvider != null)
            {
                try
                {
                    string live = _providerTagProvider();
                    if (!string.IsNullOrWhiteSpace(live))
                    {
                        return live;
                    }
                }
                catch
                {
                    // 标签求值失败回落到构造时的静态标签
                }
            }

            return _providerTag;
        }

        public IAiAnswerProvider InnerProvider
        {
            get { return _inner; }
        }

        public static int ResolveCachePageNumber(AiAnswerRequest request)
        {
            if (request == null)
            {
                return 0;
            }

            return string.Equals(request.ScopeType, "page", StringComparison.Ordinal)
                ? request.PageNumber
                : 0;
        }

        private const string FreeAskActionKey = "freeask";
        private const string FreeAskVariantPrefix = "q:";

        public AiAnswerProviderResult Ask(AiAnswerRequest request)
        {
            if (request == null)
            {
                return InvokeInnerSafely(request);
            }

            if (request.Action == AiActionKind.FreeAsk)
            {
                string freeAskVariant;
                if (!TryComputeFreeAskVariant(request, out freeAskVariant))
                {
                    // 带历史的追问、或问题规范化后为空：不读不写缓存，直接透传
                    return InvokeInnerSafely(request);
                }

                return AskFreeAskWithCache(request, freeAskVariant);
            }

            string configDir = ResolveConfigDirSafely();
            string actionKey = request.ActionKey ?? string.Empty;
            string variant = AiFollowUpVariants.NormalizeVariant(request.Variant);
            int pageNumber = ResolveCachePageNumber(request);
            // 入口先抓一次标签，本次读、写共用：请求飞行期间用户改了设置，
            // 也不会把旧模型的答案写进新模型的标签槽（Neon 复审修复）
            string providerTag = CurrentProviderTag();

            string fingerprint;
            bool hasFingerprint = TryComputeFingerprintSafely(request.FilePath, out fingerprint);

            if (!string.IsNullOrWhiteSpace(configDir)
                && hasFingerprint
                && !string.IsNullOrWhiteSpace(actionKey))
            {
                try
                {
                    AiAnswerRecord cached = AiAnswerCacheManager.TryGet(
                        configDir,
                        fingerprint,
                        pageNumber,
                        actionKey,
                        variant,
                        providerTag);
                    if (cached != null && !string.IsNullOrWhiteSpace(cached.ResponseJson))
                    {
                        return AiAnswerProviderResult.Ok(cached.ResponseJson, true);
                    }
                }
                catch
                {
                    // 缓存读取异常降级直调 inner
                }
            }

            AiAnswerProviderResult result = InvokeInnerSafely(request);
            if (result.Kind == AiAnswerOutcomeKind.Ok
                && !string.IsNullOrWhiteSpace(result.ResponseJson)
                && !string.IsNullOrWhiteSpace(configDir)
                && hasFingerprint
                && !string.IsNullOrWhiteSpace(actionKey))
            {
                try
                {
                    DateTime now = _nowProvider != null ? _nowProvider() : DateTime.Now;
                    var record = new AiAnswerRecord
                    {
                        FileFingerprint = fingerprint,
                        PageNumber = pageNumber,
                        Action = actionKey,
                        Variant = variant,
                        ResponseJson = result.ResponseJson,
                        CreatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                        ModelUsed = null,
                        ProviderTag = providerTag
                    };
                    AiAnswerCacheManager.Put(configDir, record);
                }
                catch
                {
                    // 缓存写入异常静默忽略
                }
            }

            return result;
        }

        private AiAnswerProviderResult AskFreeAskWithCache(AiAnswerRequest request, string variant)
        {
            string configDir = ResolveConfigDirSafely();
            int pageNumber = ResolveCachePageNumber(request);
            string providerTag = CurrentProviderTag();
            string fingerprint;
            bool hasFingerprint = TryComputeFingerprintSafely(request.FilePath, out fingerprint);

            if (!string.IsNullOrWhiteSpace(configDir) && hasFingerprint)
            {
                try
                {
                    AiAnswerRecord cached = AiAnswerCacheManager.TryGet(
                        configDir, fingerprint, pageNumber, FreeAskActionKey, variant, providerTag);
                    if (cached != null && !string.IsNullOrWhiteSpace(cached.ResponseJson))
                    {
                        return AiAnswerProviderResult.Ok(cached.ResponseJson, true);
                    }
                }
                catch
                {
                    // 缓存读取异常降级直调 inner
                }
            }

            AiAnswerProviderResult result = InvokeInnerSafely(request);
            if (result.Kind == AiAnswerOutcomeKind.Ok
                && !string.IsNullOrWhiteSpace(result.ResponseJson)
                && !string.IsNullOrWhiteSpace(configDir)
                && hasFingerprint)
            {
                try
                {
                    DateTime now = _nowProvider != null ? _nowProvider() : DateTime.Now;
                    var record = new AiAnswerRecord
                    {
                        FileFingerprint = fingerprint,
                        PageNumber = pageNumber,
                        Action = FreeAskActionKey,
                        Variant = variant,
                        ResponseJson = result.ResponseJson,
                        CreatedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                        ModelUsed = null,
                        ProviderTag = providerTag
                    };
                    AiAnswerCacheManager.Put(configDir, record);
                }
                catch
                {
                    // 缓存写入异常静默忽略
                }
            }

            return result;
        }

        // 仅当 TurnIndex<=1 且 History 为空且问题规范化后非空时可缓存；否则返回 false（不读不写缓存）。
        private static bool TryComputeFreeAskVariant(AiAnswerRequest request, out string variant)
        {
            variant = null;
            if (request.TurnIndex > 1)
            {
                return false;
            }

            if (request.History != null && request.History.Count > 0)
            {
                return false;
            }

            string normalized = NormalizeFreeAskQuestion(request.Question);
            if (string.IsNullOrEmpty(normalized))
            {
                return false;
            }

            variant = FreeAskVariantPrefix + ComputeSha256Hex(normalized);
            return true;
        }

        // Trim、内部连续空白折叠成一个空格。绝不做大小写归一化：
        // 大小写承载语义（CO 一氧化碳 vs Co 钴、专有名词等），归一化会让不同问题撞同一缓存键（v2.1.1 修复）。
        private static string NormalizeFreeAskQuestion(string question)
        {
            if (string.IsNullOrWhiteSpace(question))
            {
                return string.Empty;
            }

            string trimmed = question.Trim();
            return Regex.Replace(trimmed, @"\s+", " ");
        }

        private static string ComputeSha256Hex(string normalizedQuestion)
        {
            using (SHA256 sha256 = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(normalizedQuestion);
                byte[] hash = sha256.ComputeHash(bytes);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash)
                {
                    sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                }

                return sb.ToString();
            }
        }

        private AiAnswerProviderResult InvokeInnerSafely(AiAnswerRequest request)
        {
            if (_inner == null)
            {
                return AiAnswerProviderResult.Failed();
            }

            try
            {
                return _inner.Ask(request) ?? AiAnswerProviderResult.Failed();
            }
            catch
            {
                return AiAnswerProviderResult.Failed();
            }
        }

        private string ResolveConfigDirSafely()
        {
            try
            {
                return _configDirProvider() ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static bool TryComputeFingerprintSafely(string filePath, out string fingerprint)
        {
            fingerprint = string.Empty;
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            try
            {
                return FileFingerprintHelper.TryComputeFingerprint(filePath, out fingerprint)
                    && !string.IsNullOrWhiteSpace(fingerprint);
            }
            catch
            {
                fingerprint = string.Empty;
                return false;
            }
        }
    }

    internal static class AiHistoryCacheHelper
    {
        public static bool HasAnyForFile(string configDir, string filePath)
        {
            if (string.IsNullOrWhiteSpace(configDir) || string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            try
            {
                string fingerprint;
                if (!FileFingerprintHelper.TryComputeFingerprint(filePath, out fingerprint)
                    || string.IsNullOrWhiteSpace(fingerprint))
                {
                    return false;
                }

                return AiAnswerCacheManager.HasAnyForFile(configDir, fingerprint);
            }
            catch
            {
                return false;
            }
        }

        public static AiAnswerRecord TryLoadRecordForHistory(
            string configDir,
            string filePath,
            int preferredPageNumber,
            string preferredActionKey,
            string preferredVariant)
        {
            if (string.IsNullOrWhiteSpace(configDir) || string.IsNullOrWhiteSpace(filePath))
            {
                return null;
            }

            try
            {
                string fingerprint;
                if (!FileFingerprintHelper.TryComputeFingerprint(filePath, out fingerprint)
                    || string.IsNullOrWhiteSpace(fingerprint))
                {
                    return null;
                }

                string normalizedVariant = AiFollowUpVariants.NormalizeVariant(preferredVariant);
                if (!string.IsNullOrWhiteSpace(preferredActionKey))
                {
                    AiAnswerRecord exact = AiAnswerCacheManager.TryGet(
                        configDir,
                        fingerprint,
                        preferredPageNumber,
                        preferredActionKey,
                        normalizedVariant);
                    if (IsRenderableRecord(exact))
                    {
                        return exact;
                    }

                    if (!string.IsNullOrEmpty(normalizedVariant))
                    {
                        AiAnswerRecord baseMatch = AiAnswerCacheManager.TryGet(
                            configDir,
                            fingerprint,
                            preferredPageNumber,
                            preferredActionKey,
                            string.Empty);
                        if (IsRenderableRecord(baseMatch))
                        {
                            return baseMatch;
                        }
                    }
                }

                string cachePath = AiAnswerCacheManager.GetCachePath(configDir);
                if (string.IsNullOrEmpty(cachePath) || !File.Exists(cachePath))
                {
                    return null;
                }

                List<AiAnswerRecord> allRecords;
                if (!JsonFileHelper.TryReadJson(cachePath, out allRecords) || allRecords == null)
                {
                    return null;
                }

                AiAnswerRecord bestSamePage = null;
                DateTime bestSamePageTime = DateTime.MinValue;
                int bestSamePageIdx = -1;

                AiAnswerRecord bestAny = null;
                DateTime bestAnyTime = DateTime.MinValue;
                int bestAnyIdx = -1;

                for (int i = 0; i < allRecords.Count; i++)
                {
                    AiAnswerRecord item = allRecords[i];
                    if (item == null
                        || !string.Equals(item.FileFingerprint, fingerprint, StringComparison.OrdinalIgnoreCase)
                        || !IsRenderableRecord(item))
                    {
                        continue;
                    }

                    DateTime created = ParseCreatedAtSafe(item.CreatedAt);
                    if (item.PageNumber == preferredPageNumber && IsNewerCandidate(created, i, bestSamePage, bestSamePageTime, bestSamePageIdx))
                    {
                        bestSamePage = item;
                        bestSamePageTime = created;
                        bestSamePageIdx = i;
                    }

                    if (IsNewerCandidate(created, i, bestAny, bestAnyTime, bestAnyIdx))
                    {
                        bestAny = item;
                        bestAnyTime = created;
                        bestAnyIdx = i;
                    }
                }

                return bestSamePage ?? bestAny;
            }
            catch
            {
                return null;
            }
        }

        private static bool IsRenderableRecord(AiAnswerRecord record)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.Action) || string.IsNullOrWhiteSpace(record.ResponseJson))
            {
                return false;
            }

            AiActionKind unusedKind;
            if (!AiPanelLogic.TryParseActionKey(record.Action, out unusedKind))
            {
                return false;
            }

            return AiAnswerResultParser.Parse(record.ResponseJson).IsSuccess;
        }

        private static bool IsNewerCandidate(
            DateTime candidateTime,
            int candidateIndex,
            AiAnswerRecord currentBest,
            DateTime currentBestTime,
            int currentBestIndex)
        {
            if (currentBest == null)
            {
                return true;
            }

            int cmp = candidateTime.CompareTo(currentBestTime);
            if (cmp != 0)
            {
                return cmp > 0;
            }

            return candidateIndex > currentBestIndex;
        }

        private static DateTime ParseCreatedAtSafe(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return DateTime.MinValue;
            }

            DateTime parsed;
            if (DateTime.TryParseExact(
                raw.Trim(),
                "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out parsed))
            {
                return parsed;
            }

            return DateTime.TryParse(raw.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out parsed)
                ? parsed
                : DateTime.MinValue;
        }
    }
}
