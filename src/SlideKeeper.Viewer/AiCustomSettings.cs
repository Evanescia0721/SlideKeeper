using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    /// 密钥保护抽象：生产环境使用 Windows DPAPI CurrentUser 加密 API Key，
    /// 单元测试可注入 fake 以覆盖迁移与加密失败路径。
    /// </summary>
    public interface ISecretProtector
    {
        string Protect(string plaintext);
        string Unprotect(string protectedText);
    }

    /// <summary>
    /// 基于 Windows DPAPI（DataProtectionScope.CurrentUser）的密钥保护实现。
    /// </summary>
    public sealed class DpapiSecretProtector : ISecretProtector
    {
        private static readonly byte[] FixedEntropy =
            Encoding.UTF8.GetBytes("SlideKeeper.AiCustomSettings.DPAPI.v1");

        public string Protect(string plaintext)
        {
            if (string.IsNullOrEmpty(plaintext))
            {
                return string.Empty;
            }

            byte[] plainBytes = Encoding.UTF8.GetBytes(plaintext);
            byte[] protectedBytes = ProtectedData.Protect(
                plainBytes,
                FixedEntropy,
                DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(protectedBytes);
        }

        public string Unprotect(string protectedText)
        {
            if (string.IsNullOrWhiteSpace(protectedText))
            {
                return string.Empty;
            }

            byte[] protectedBytes = Convert.FromBase64String(protectedText.Trim());
            byte[] plainBytes = ProtectedData.Unprotect(
                protectedBytes,
                FixedEntropy,
                DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plainBytes);
        }
    }

    /// <summary>
    /// 自定义 AI 设置：内存中持有明文 ApiKey 供请求使用，落盘至课件库
    /// _Config/ai-settings.json 时改用 DPAPI CurrentUser 密文字段（apiKeyProtected），
    /// 不再写入明文 Key。UseCustom 只在带中转的版本里有意义：true 表示不用内置
    /// 中转、改走自定义直连；不带中转的版本恒走自定义。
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
        private static readonly object SyncRoot = new object();
        private static readonly ISecretProtector DefaultProtector = new DpapiSecretProtector();

        [DataContract]
        private sealed class AiCustomSettingsStorageDto
        {
            [DataMember(Name = "UseCustom", Order = 1)]
            public bool UseCustom { get; set; }

            [DataMember(Name = "PresetId", Order = 2)]
            public string PresetId { get; set; }

            [DataMember(Name = "BaseUrl", Order = 3)]
            public string BaseUrl { get; set; }

            // 旧明文字段仅用于加载迁移；保存时永远置 null 且 EmitDefaultValue=false，绝不写出明文
            [DataMember(Name = "ApiKey", Order = 4, EmitDefaultValue = false)]
            public string LegacyApiKey { get; set; }

            [DataMember(Name = "Model", Order = 5)]
            public string Model { get; set; }

            [DataMember(Name = "apiKeyProtected", Order = 6, EmitDefaultValue = false)]
            public string ApiKeyProtected { get; set; }

            // 兼容大小写变体（只读迁移）
            [DataMember(Name = "apiKey", Order = 7, EmitDefaultValue = false)]
            public string LegacyApiKeyLower { get; set; }

            [DataMember(Name = "ApiKeyProtected", Order = 8, EmitDefaultValue = false)]
            public string ApiKeyProtectedUpper { get; set; }
        }

        public static string GetSettingsPath(string configDir)
        {
            return string.IsNullOrWhiteSpace(configDir)
                ? string.Empty
                : Path.Combine(configDir, SettingsFileName);
        }

        public static AiCustomSettings Load(string configDir)
        {
            return Load(configDir, null);
        }

        public static AiCustomSettings Load(string configDir, ISecretProtector protector)
        {
            ISecretProtector effectiveProtector = protector ?? DefaultProtector;
            try
            {
                string path = GetSettingsPath(configDir);
                if (string.IsNullOrEmpty(path))
                {
                    return new AiCustomSettings();
                }

                lock (SyncRoot)
                {
                    if (!File.Exists(path))
                    {
                        return new AiCustomSettings();
                    }

                    AiCustomSettingsStorageDto dto;
                    byte[] rawBytes = File.ReadAllBytes(path);
                    int offset = rawBytes.Length >= 3
                        && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF
                        ? 3
                        : 0;
                    using (var stream = new MemoryStream(rawBytes, offset, rawBytes.Length - offset))
                    {
                        var serializer = new DataContractJsonSerializer(typeof(AiCustomSettingsStorageDto));
                        dto = serializer.ReadObject(stream) as AiCustomSettingsStorageDto;
                    }

                    if (dto == null)
                    {
                        return new AiCustomSettings();
                    }

                    string protectedText = FirstNonEmptyTrimmed(dto.ApiKeyProtected, dto.ApiKeyProtectedUpper);
                    string legacyPlain = FirstNonEmptyRaw(dto.LegacyApiKey, dto.LegacyApiKeyLower);
                    bool hasLegacyField = dto.LegacyApiKey != null
                        || dto.LegacyApiKeyLower != null
                        || dto.ApiKeyProtectedUpper != null;

                    string resolvedKey = string.Empty;
                    bool decryptedFromProtected = false;
                    bool needsMigration = false;

                    if (!string.IsNullOrEmpty(protectedText))
                    {
                        try
                        {
                            resolvedKey = effectiveProtector.Unprotect(protectedText) ?? string.Empty;
                            decryptedFromProtected = !string.IsNullOrEmpty(resolvedKey);
                        }
                        catch (Exception ex)
                        {
                            Trace.TraceWarning("AiCustomSettingsStore 解密 API Key 失败: " + ex.GetType().Name);
                            resolvedKey = string.Empty;
                        }
                    }

                    if (!decryptedFromProtected && !string.IsNullOrEmpty(legacyPlain))
                    {
                        resolvedKey = legacyPlain;
                        needsMigration = true;
                    }
                    else if (hasLegacyField)
                    {
                        needsMigration = true;
                    }

                    var result = new AiCustomSettings
                    {
                        UseCustom = dto.UseCustom,
                        PresetId = string.IsNullOrWhiteSpace(dto.PresetId)
                            ? AiProviderPresets.DeepSeekId
                            : dto.PresetId,
                        BaseUrl = dto.BaseUrl ?? string.Empty,
                        ApiKey = resolvedKey,
                        Model = dto.Model ?? string.Empty
                    };

                    if (needsMigration)
                    {
                        if (TryMigrateToProtectedFileLocked(
                            configDir,
                            path,
                            result,
                            decryptedFromProtected ? protectedText : null,
                            effectiveProtector))
                        {
                            CleanupBackupFiles(configDir, path);
                        }
                    }
                    else
                    {
                        CleanupBackupFiles(configDir, path);
                    }

                    return result;
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("AiCustomSettingsStore 读取设置失败: " + ex.GetType().Name);
                return new AiCustomSettings();
            }
        }

        public static bool Save(string configDir, AiCustomSettings settings)
        {
            string unused;
            return TrySave(configDir, settings, out unused, null);
        }

        public static bool Save(string configDir, AiCustomSettings settings, ISecretProtector protector)
        {
            string unused;
            return TrySave(configDir, settings, out unused, protector);
        }

        public static bool TrySave(string configDir, AiCustomSettings settings, out string errorMessage)
        {
            return TrySave(configDir, settings, out errorMessage, null);
        }

        public static bool TrySave(
            string configDir,
            AiCustomSettings settings,
            out string errorMessage,
            ISecretProtector protector)
        {
            errorMessage = null;
            if (settings == null)
            {
                errorMessage = "AI 设置不能为空。";
                return false;
            }

            ISecretProtector effectiveProtector = protector ?? DefaultProtector;
            try
            {
                string path = GetSettingsPath(configDir);
                if (string.IsNullOrEmpty(path))
                {
                    errorMessage = "未找到有效的配置目录，无法保存 AI 设置。";
                    return false;
                }

                string protectedKey = null;
                if (!string.IsNullOrWhiteSpace(settings.ApiKey))
                {
                    try
                    {
                        protectedKey = effectiveProtector.Protect(settings.ApiKey);
                    }
                    catch (Exception ex)
                    {
                        Trace.TraceWarning("AiCustomSettingsStore 加密保护 API Key 失败: " + ex.GetType().Name);
                        errorMessage = "加密保存 API Key 失败（DPAPI 不可用），未写入任何明文设置。";
                        return false;
                    }

                    if (string.IsNullOrWhiteSpace(protectedKey))
                    {
                        errorMessage = "加密保存 API Key 失败（密文为空），未写入任何明文设置。";
                        return false;
                    }
                }

                AiCustomSettingsStorageDto dto = BuildProtectedDto(settings, protectedKey);
                lock (SyncRoot)
                {
                    // 原子替换（临时文件写完再换名，不生成 .bak 备份），绝不写明文字段
                    if (!JsonFileHelper.TrySaveJsonAtomic(path, dto))
                    {
                        errorMessage = "写入 ai-settings.json 失败，请检查目录权限。";
                        return false;
                    }

                    CleanupBackupFiles(configDir, path);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("AiCustomSettingsStore 保存设置异常: " + ex.GetType().Name);
                errorMessage = "保存 AI 设置失败，未写入明文文件。";
                return false;
            }
        }

        private static bool TryMigrateToProtectedFileLocked(
            string configDir,
            string path,
            AiCustomSettings settings,
            string existingProtectedText,
            ISecretProtector protector)
        {
            try
            {
                string protectedKey = existingProtectedText;
                if (string.IsNullOrWhiteSpace(protectedKey) && !string.IsNullOrWhiteSpace(settings.ApiKey))
                {
                    protectedKey = protector.Protect(settings.ApiKey);
                    if (string.IsNullOrWhiteSpace(protectedKey))
                    {
                        return false;
                    }
                }

                AiCustomSettingsStorageDto migratedDto = BuildProtectedDto(
                    settings,
                    string.IsNullOrWhiteSpace(protectedKey) ? null : protectedKey);
                return JsonFileHelper.TrySaveJsonAtomic(path, migratedDto);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("AiCustomSettingsStore 迁移旧明文设置失败: " + ex.GetType().Name);
                return false;
            }
        }

        private static AiCustomSettingsStorageDto BuildProtectedDto(AiCustomSettings settings, string protectedKey)
        {
            return new AiCustomSettingsStorageDto
            {
                UseCustom = settings.UseCustom,
                PresetId = string.IsNullOrWhiteSpace(settings.PresetId)
                    ? AiProviderPresets.DeepSeekId
                    : settings.PresetId,
                BaseUrl = settings.BaseUrl ?? string.Empty,
                LegacyApiKey = null,
                Model = settings.Model ?? string.Empty,
                ApiKeyProtected = string.IsNullOrWhiteSpace(protectedKey) ? null : protectedKey,
                LegacyApiKeyLower = null,
                ApiKeyProtectedUpper = null
            };
        }

        private static void CleanupBackupFiles(string configDir, string mainSettingsPath)
        {
            if (string.IsNullOrWhiteSpace(configDir) || !Directory.Exists(configDir))
            {
                return;
            }

            try
            {
                string mainFullPath = Path.GetFullPath(mainSettingsPath);
                string[] files = Directory.GetFiles(configDir, "*", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < files.Length; i++)
                {
                    string file = files[i];
                    if (string.IsNullOrWhiteSpace(file))
                    {
                        continue;
                    }

                    string name = Path.GetFileName(file);
                    // 只清程序自己生成的旧设置备份/临时文件（精确文件名），
                    // 不碰任何仅名字里带 ai-settings 的用户文件。
                    if (!string.Equals(name, SettingsFileName + ".tmp", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(name, SettingsFileName + ".bak", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string full = Path.GetFullPath(file);
                    if (string.Equals(full, mainFullPath, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    try
                    {
                        FileAttributes attrs = File.GetAttributes(full);
                        if ((attrs & FileAttributes.ReadOnly) != 0)
                        {
                            File.SetAttributes(full, attrs & ~FileAttributes.ReadOnly);
                        }

                        File.Delete(full);
                    }
                    catch
                    {
                        // 忽略单个备份清理异常
                    }
                }
            }
            catch
            {
                // 忽略枚举异常
            }
        }

        private static string FirstNonEmptyTrimmed(string first, string second)
        {
            if (!string.IsNullOrWhiteSpace(first))
            {
                return first.Trim();
            }

            if (!string.IsNullOrWhiteSpace(second))
            {
                return second.Trim();
            }

            return string.Empty;
        }

        private static string FirstNonEmptyRaw(string first, string second)
        {
            if (!string.IsNullOrWhiteSpace(first))
            {
                return first;
            }

            if (!string.IsNullOrWhiteSpace(second))
            {
                return second;
            }

            return string.Empty;
        }
    }
}
