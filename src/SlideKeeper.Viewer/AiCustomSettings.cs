using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using SlideKeeper.Core;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 自定义 AI 服务商预设：四家都是 OpenAI 兼容的 chat/completions 接口，
    /// 直连不需要经过任何中转。BaseUrl 不带末尾斜杠，调用时拼 /chat/completions。
    /// </summary>
    public sealed class AiProviderPreset
    {
        public AiProviderPreset(string id, string displayName, string baseUrl, string defaultModel)
        {
            Id = id;
            DisplayName = displayName;
            BaseUrl = baseUrl;
            DefaultModel = defaultModel;
        }

        public string Id { get; private set; }
        public string DisplayName { get; private set; }
        public string BaseUrl { get; private set; }
        public string DefaultModel { get; private set; }
    }

    public static class AiProviderPresets
    {
        public const string DeepSeekId = "deepseek";
        public const string MiniMaxId = "minimax";
        public const string MiMoId = "mimo";
        public const string GlmId = "glm";
        public const string CustomId = "custom";

        public static readonly AiProviderPreset DeepSeek =
            new AiProviderPreset(DeepSeekId, "DeepSeek 官方", "https://api.deepseek.com/v1", "deepseek-chat");
        public static readonly AiProviderPreset MiniMax =
            new AiProviderPreset(MiniMaxId, "MiniMax", "https://api.minimaxi.com/v1", "MiniMax-M2");
        public static readonly AiProviderPreset MiMo =
            new AiProviderPreset(MiMoId, "小米 MiMo", "https://api.xiaomimimo.com/v1", "mimo-v2.6-flash");
        public static readonly AiProviderPreset Glm =
            new AiProviderPreset(GlmId, "智谱 GLM", "https://open.bigmodel.cn/api/paas/v4", "glm-4.6");
        public static readonly AiProviderPreset Custom =
            new AiProviderPreset(CustomId, "自定义（OpenAI 兼容）", string.Empty, string.Empty);

        public static IReadOnlyList<AiProviderPreset> All
        {
            get { return new[] { DeepSeek, MiniMax, MiMo, Glm, Custom }; }
        }

        public static AiProviderPreset Find(string id)
        {
            if (!string.IsNullOrWhiteSpace(id))
            {
                foreach (AiProviderPreset preset in All)
                {
                    if (string.Equals(preset.Id, id.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        return preset;
                    }
                }
            }

            return DeepSeek;
        }
    }

    /// <summary>
    /// 自定义 AI 设置，存课件库 _Config/ai-settings.json（本机文件，Key 明文，
    /// 只在本机使用）。UseCustom 只在带中转的版本里有意义：true 表示不用内置
    /// 中转、改走自定义直连；不带中转的版本（v1.6.4）恒走自定义。
    /// </summary>
    [DataContract]
    public sealed class AiCustomSettings
    {
        [DataMember(Order = 1)]
        public bool UseCustom { get; set; }

        [DataMember(Order = 2)]
        public string PresetId { get; set; } = AiProviderPresets.DeepSeekId;

        [DataMember(Order = 3)]
        public string BaseUrl { get; set; } = string.Empty;

        [DataMember(Order = 4)]
        public string ApiKey { get; set; } = string.Empty;

        [DataMember(Order = 5)]
        public string Model { get; set; } = string.Empty;

        public bool IsConfigured
        {
            get
            {
                return !string.IsNullOrWhiteSpace(BaseUrl)
                    && !string.IsNullOrWhiteSpace(ApiKey)
                    && !string.IsNullOrWhiteSpace(Model);
            }
        }

        /// <summary>
        /// 缓存来源标签：换服务商、换模型、换接口地址后，旧缓存不再自动命中。
        /// 地址只进哈希（前 8 位），标签本身不含 Key（Neon 复审修复）。
        /// </summary>
        public string ProviderTag
        {
            get
            {
                return IsConfigured
                    ? "custom:" + (PresetId ?? string.Empty).Trim().ToLowerInvariant()
                        + ":" + Model.Trim() + ":" + BaseUrlHash(BaseUrl)
                    : "custom:none";
            }
        }

        private static string BaseUrlHash(string baseUrl)
        {
            string normalized = (baseUrl ?? string.Empty).Trim().TrimEnd('/').ToLowerInvariant();
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(normalized));
                var builder = new StringBuilder(8);
                for (int i = 0; i < 4; i++)
                {
                    builder.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                }

                return builder.ToString();
            }
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            // DataContract 反序列化不走属性初始化器：磁盘文件缺字段时先垫默认值，
            // 免得 PresetId 变 null、标签跟着变样（Neon 复审修复，与 AiAnswerRecord 同款）
            PresetId = AiProviderPresets.DeepSeekId;
            BaseUrl = string.Empty;
            ApiKey = string.Empty;
            Model = string.Empty;
        }

        public AiCustomSettings Clone()
        {
            return new AiCustomSettings
            {
                UseCustom = UseCustom,
                PresetId = PresetId ?? AiProviderPresets.DeepSeekId,
                BaseUrl = BaseUrl ?? string.Empty,
                ApiKey = ApiKey ?? string.Empty,
                Model = Model ?? string.Empty
            };
        }
    }

    public static class AiCustomSettingsStore
    {
        public const string SettingsFileName = "ai-settings.json";

        public static string GetSettingsPath(string configDir)
        {
            return string.IsNullOrWhiteSpace(configDir)
                ? string.Empty
                : Path.Combine(configDir, SettingsFileName);
        }

        public static AiCustomSettings Load(string configDir)
        {
            try
            {
                string path = GetSettingsPath(configDir);
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    return new AiCustomSettings();
                }

                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AiCustomSettings));
                    var settings = serializer.ReadObject(stream) as AiCustomSettings;
                    return settings ?? new AiCustomSettings();
                }
            }
            catch
            {
                return new AiCustomSettings();
            }
        }

        public static bool Save(string configDir, AiCustomSettings settings)
        {
            if (settings == null)
            {
                return false;
            }

            try
            {
                string path = GetSettingsPath(configDir);
                if (string.IsNullOrEmpty(path))
                {
                    return false;
                }

                // 原子替换（临时文件写完再换名）：写一半崩溃也不会把 Key 文件截成空的，
                // 也不会和后台读设置撞独占锁（Neon 复审修复）
                return JsonFileHelper.TrySaveJsonAtomic(path, settings);
            }
            catch
            {
                return false;
            }
        }
    }
}
