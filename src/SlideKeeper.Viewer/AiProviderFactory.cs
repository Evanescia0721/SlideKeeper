using System;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// AI 提供者装配点，面板只认这里：
    /// - 自定义版（SLIDEKEEPER_BYOK，v1.6.4）：恒走直连提供者，产物里没有中转代码。
    /// - 中转版（2.x）：默认走内置中转；用户在设置里切了「自定义」且填好 Key 时走直连。
    /// 两种来源的缓存互相隔离（ProviderTag），换来源不会命中对方的旧答案。
    /// </summary>
    public static class AiProviderFactory
    {
        public const string RelayTag = "relay";

        public static CachingAiAnswerProvider CreateCachingProvider(Func<string> configDirProvider)
        {
            Func<string> effective = configDirProvider ?? (() => string.Empty);
#if SLIDEKEEPER_BYOK
            AiCustomSettings settings = LoadSettings(effective);
            string tag = settings != null ? settings.ProviderTag : "custom:none";
            return new CachingAiAnswerProvider(
                new DirectAiAnswerProvider(effective), effective, null, tag,
                () =>
                {
                    AiCustomSettings live = LoadSettings(effective);
                    return live != null ? live.ProviderTag : "custom:none";
                });
#else
            AiCustomSettings settings = LoadSettings(effective);
            if (settings != null && settings.UseCustom && settings.IsConfigured)
            {
                return new CachingAiAnswerProvider(
                    new DirectAiAnswerProvider(effective), effective, null, settings.ProviderTag,
                    () =>
                    {
                        // 内层已是直连提供者：标签永远按自定义来源算，绝不回退 "relay"，
                        // 免得用户关掉开关后直连答案被写进中转缓存（Neon 复审修复）
                        AiCustomSettings live = LoadSettings(effective);
                        return live != null ? live.ProviderTag : "custom:none";
                    });
            }

            return new CachingAiAnswerProvider(
                new HttpAiAnswerProvider(effective), effective, null, RelayTag);
#endif
        }

        private static AiCustomSettings LoadSettings(Func<string> configDirProvider)
        {
            try
            {
                return AiCustomSettingsStore.Load(configDirProvider() ?? string.Empty);
            }
            catch
            {
                return new AiCustomSettings();
            }
        }
    }
}
