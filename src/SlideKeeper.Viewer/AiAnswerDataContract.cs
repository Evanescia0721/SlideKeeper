using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    public enum AiAnswerOutcomeKind
    {
        Ok = 0,
        Offline = 1,
        Quota = 2,
        Failed = 3
    }

    public sealed class AiFollowUpOption
    {
        public AiFollowUpOption(string variant, string label)
        {
            Variant = variant ?? string.Empty;
            Label = label ?? string.Empty;
        }

        public string Variant { get; private set; }
        public string Label { get; private set; }
    }

    public static class AiFollowUpVariants
    {
        public const string PrefixLabel = "还可以";
        public const string SuggestedPrefixLabel = "猜你想问";
        public const string Rephrase = "followup-rephrase";
        public const string Example = "followup-example";
        public const string Detail = "followup-detail";

        public const string RephraseLabel = "换个说法再讲";
        public const string ExampleLabel = "举个例子";
        public const string DetailLabel = "讲得再细一点";

        private static readonly AiFollowUpOption[] OrderedOptions = new[]
        {
            new AiFollowUpOption(Rephrase, RephraseLabel),
            new AiFollowUpOption(Example, ExampleLabel),
            new AiFollowUpOption(Detail, DetailLabel)
        };

        public static IReadOnlyList<AiFollowUpOption> GetOptions()
        {
            return OrderedOptions;
        }

        public static string NormalizeVariant(string variant)
        {
            return string.IsNullOrWhiteSpace(variant) ? string.Empty : variant.Trim();
        }

        public static string GetLabel(string variant)
        {
            string normalized = NormalizeVariant(variant);
            if (string.Equals(normalized, Rephrase, StringComparison.Ordinal))
            {
                return RephraseLabel;
            }

            if (string.Equals(normalized, Example, StringComparison.Ordinal))
            {
                return ExampleLabel;
            }

            if (string.Equals(normalized, Detail, StringComparison.Ordinal))
            {
                return DetailLabel;
            }

            return string.Empty;
        }
    }

    public sealed class AiHistoryTurn
    {
        public AiHistoryTurn()
        {
        }

        public AiHistoryTurn(string q, string a)
        {
            Q = q ?? string.Empty;
            A = a ?? string.Empty;
        }

        public string Q { get; set; } = string.Empty;
        public string A { get; set; } = string.Empty;
    }

    public sealed class AiAnswerRequest
    {
        public string FilePath { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public AiScopeEntryMode EntryMode { get; set; }
        public int PageNumber { get; set; }
        public IReadOnlyList<CoursePage> Pages { get; set; }
        public AiActionKind Action { get; set; }
        public string Variant { get; set; } = string.Empty;
        public string Context { get; set; } = string.Empty;
        public string Question { get; set; } = string.Empty;
        public string FollowUpSource { get; set; } = string.Empty;
        public int TurnIndex { get; set; } = 1;
        public List<AiHistoryTurn> History { get; set; }
        public bool WantSuggestions { get; set; } = true;

        public string ActionKey
        {
            get
            {
                switch (Action)
                {
                    case AiActionKind.Explain:
                        return "explain";
                    case AiActionKind.Hint:
                        return "hint";
                    case AiActionKind.Quiz:
                        return "quiz";
                    case AiActionKind.KeyPoints:
                        return "keypoints";
                    case AiActionKind.FreeAsk:
                        return "freeask";
                    default:
                        return string.Empty;
                }
            }
        }

        public string ScopeType
        {
            get
            {
                return EntryMode == AiScopeEntryMode.Page && PageNumber > 0
                    ? "page"
                    : "whole";
            }
        }
    }

    public sealed class AiAnswerProviderResult
    {
        private AiAnswerProviderResult(AiAnswerOutcomeKind kind, string responseJson, bool fromCache = false)
        {
            Kind = kind;
            ResponseJson = responseJson ?? string.Empty;
            FromCache = kind == AiAnswerOutcomeKind.Ok && fromCache;
        }

        public AiAnswerOutcomeKind Kind { get; private set; }
        public string ResponseJson { get; private set; }
        public bool FromCache { get; private set; }

        public static AiAnswerProviderResult Ok(string responseJson)
        {
            return new AiAnswerProviderResult(AiAnswerOutcomeKind.Ok, responseJson, false);
        }

        public static AiAnswerProviderResult Ok(string responseJson, bool fromCache)
        {
            return new AiAnswerProviderResult(AiAnswerOutcomeKind.Ok, responseJson, fromCache);
        }

        public static AiAnswerProviderResult Offline()
        {
            return new AiAnswerProviderResult(AiAnswerOutcomeKind.Offline, string.Empty);
        }

        public static AiAnswerProviderResult Quota()
        {
            return new AiAnswerProviderResult(AiAnswerOutcomeKind.Quota, string.Empty);
        }

        public static AiAnswerProviderResult Failed()
        {
            return new AiAnswerProviderResult(AiAnswerOutcomeKind.Failed, string.Empty);
        }
    }

    public interface IAiAnswerProvider
    {
        AiAnswerProviderResult Ask(AiAnswerRequest request);
    }

    /// <summary>
    /// 单4 假数据提供者：严格按单5 契约 JSON 格式输出《三角函数》示例数据，并支持三种追问变体文案。
    /// </summary>
    public sealed class FakeAiAnswerProvider : IAiAnswerProvider
    {
        public FakeAiAnswerProvider(int simulatedDelayMs = 0)
        {
            SimulatedDelayMs = Math.Max(0, simulatedDelayMs);
        }

        public int SimulatedDelayMs { get; private set; }

        public AiAnswerProviderResult Ask(AiAnswerRequest request)
        {
            if (SimulatedDelayMs > 0)
            {
                Thread.Sleep(SimulatedDelayMs);
            }

            if (request == null)
            {
                return AiAnswerProviderResult.Failed();
            }

            string variant = AiFollowUpVariants.NormalizeVariant(request.Variant);
            string json = request.Action == AiActionKind.FreeAsk
                ? BuildFreeAskJson(variant, request.Question)
                : BuildResponseJson(request.Action, variant);
            return string.IsNullOrEmpty(json)
                ? AiAnswerProviderResult.Failed()
                : AiAnswerProviderResult.Ok(json);
        }

        public static string BuildResponseJson(AiActionKind action, string variant)
        {
            string normalizedVariant = AiFollowUpVariants.NormalizeVariant(variant);
            switch (action)
            {
                case AiActionKind.Explain:
                    return BuildExplainJson(normalizedVariant);
                case AiActionKind.Hint:
                    return BuildHintJson(normalizedVariant);
                case AiActionKind.Quiz:
                    return BuildQuizJson(normalizedVariant);
                case AiActionKind.KeyPoints:
                    return BuildKeyPointsJson(normalizedVariant);
                case AiActionKind.FreeAsk:
                    return BuildFreeAskJson(normalizedVariant, null);
                default:
                    return string.Empty;
            }
        }

        private static string BuildExplainJson(string variant)
        {
            string[] paragraphs;
            if (string.Equals(variant, AiFollowUpVariants.Rephrase, StringComparison.Ordinal))
            {
                paragraphs = new[]
                {
                    "换个角度来理解：把正弦函数 y = Asin(ωx + φ) 想成一圈圈转动的摩天轮，你只需盯紧「转多快」「有多高」「从哪出发」这三件事。",
                    "转多快由 ω 决定：ω 越大转得越急，完整转一圈的时间就越短，所以最小正周期 T = 2π/|ω|；至于前面乘的 A，只影响最高能升到多高，不改变转一圈的用时。",
                    "从哪出发由 φ 决定：想画完整一圈的关键五个点，就让括号里的 ωx + φ 依次停在 0、π/2、π、3π/2、2π 这五个位置，倒推出 x 就能把图画稳。"
                };
            }
            else if (string.Equals(variant, AiFollowUpVariants.Example, StringComparison.Ordinal))
            {
                paragraphs = new[]
                {
                    "拿这页最典型的例题 y = 2sin(2x + π/3) 走一遍：先找三个参数——振幅 A = 2，角频率 ω = 2，初相 φ = π/3。",
                    "求周期只用看 ω = 2：T = 2π ÷ 2 = π。哪怕把前面的 2 改成 5、把 π/3 改成 π/6，周期依然是 π，因为它们只管高低和左右位置。",
                    "再用五点法找第一个波峰：令 2x + π/3 = π/2，解出 2x = π/6，也就是 x = π/12 时函数取到最大值 2，其余四个关键点按同样办法一步就出来。"
                };
            }
            else if (string.Equals(variant, AiFollowUpVariants.Detail, StringComparison.Ordinal))
            {
                paragraphs = new[]
                {
                    "把每一步拆开来看：在 y = Asin(ωx + φ) 中，当 x 增加一个周期 T 时，括号里的角度 ω(x + T) + φ 恰好比原来多出 2π，即 ωT = 2π，这就是周期公式 T = 2π/|ω| 的来历。",
                    "图像变换要特别盯住「针对 x 本身变化」这一点：由 y = sin(2x) 变成 y = sin(2x + π/3)，必须先写成 sin[2(x + π/6)]，所以是向左平移 π/6 个单位，而不是 π/3。",
                    "求单调区间或对称轴时也别硬背：直接把整体 u = ωx + φ 代入标准正弦函数 y = sin(u) 的区间 [-π/2 + 2kπ, π/2 + 2kπ]，再两边同减 φ、同除以 ω，就不容易丢负号。"
                };
            }
            else
            {
                paragraphs = new[]
                {
                    "这节课的核心就一句话：看懂正弦函数 y = Asin(ωx + φ) 里 A、ω、φ 各自管什么，做题时各看各的，别把它们搅在一起。",
                    "最前面的 A 只拉高或压矮波形；x 前面的 ω 决定波形横向压扁还是拉宽，所以最小正周期只看 T = 2π/|ω|；括号里加减的 φ 管整条曲线往左还是往右挪。",
                    "画图和解题都绕不开「五点法」：把 ωx + φ 当成整体，依次令它等于 0、π/2、π、3π/2、2π，反解出五个 x 坐标，图像的高低、周期和对称轴就全清楚了。"
                };
            }

            return SerializeExplain(paragraphs);
        }

        private static string BuildHintJson(string variant)
        {
            if (string.Equals(variant, AiFollowUpVariants.Rephrase, StringComparison.Ordinal))
            {
                return SerializeHint(
                    "换个问法想这道题：把 y = 2sin(2x + π/3) 当成一台「先拉高 2 倍、再横向压缩 2 倍、再挪位」的波形。能决定波浪多久重复一次的，只有「横向压缩」那一步。",
                    "标准正弦 sin(x) 跑完一个完整波浪需要 2π。现在 x 前面乘了 2，相当于速度翻倍，跑完同样一圈需要的 x 跨度就会缩成原来的一半。",
                    "因此周期 T = 2π ÷ 2 = π。前面的 2 只把波峰抬高到 2，括号里的 +π/3 只让波浪整体左移，两者都不影响周期。");
            }

            if (string.Equals(variant, AiFollowUpVariants.Example, StringComparison.Ordinal))
            {
                return SerializeHint(
                    "先拿更简单的 y = sin(2x) 来比着看：当 x 从 0 走到 π 时，括号里的 2x 已经从 0 走到了 2π，正好走完一整圈。原题里多出来的 2 和 π/3 会改掉「多久走完一圈」吗？",
                    "对照一般式 y = Asin(ωx + φ) 抓出系数：这里 A = 2，ω = 2，φ = π/3。把 ω = 2 代入最小正周期公式 T = 2π/|ω|，看看分子分母怎么约。",
                    "算得 T = 2π ÷ 2 = π。再比如 y = 3sin(4x - π/6)，周期也是只看 4，即 T = 2π ÷ 4 = π/2。");
            }

            if (string.Equals(variant, AiFollowUpVariants.Detail, StringComparison.Ordinal))
            {
                return SerializeHint(
                    "第一步先把扰乱视线的数字排开：最小正周期的定义是满足 f(x + T) = f(x) 的最小正数 T。外面的系数 2 会一起出现在等式两边并约掉，所以不用看它。",
                    "第二步把 x + T 塞进括号里：令 2(x + T) + π/3 = (2x + π/3) + 2π。两边消掉相同的 2x + π/3，就能清楚看到只剩下 2T = 2π。",
                    "第三步解方程 2T = 2π，得到 T = π。由此记住通用结论：正弦、余弦函数周期公式为 T = 2π/|ω|。");
            }

            return SerializeHint(
                "先别急着套公式。求 y = 2sin(2x + π/3) 的周期，周期只跟 x 前面的系数有关，2 和 π/3 都是干扰项。先想一层：sin(x) 的周期是 2π，换成 sin(2x)，图像被横向压扁，周期会跟着变短——短到几分之几？",
                "x 前面的系数 ω = 2，相当于自变量走得比原来快 2 倍，所以用公式 T = 2π/|ω|，把 ω = 2 代进去算一下。",
                "答案是 π（T = 2π ÷ 2 = π），核对一下你刚才推导的思路对不对。");
        }

        private static string BuildQuizJson(string variant)
        {
            if (string.Equals(variant, AiFollowUpVariants.Rephrase, StringComparison.Ordinal))
            {
                return SerializeQuiz(new[]
                {
                    new QuizPayloadItem(
                        "如果把函数 y = sin(x) 的周期缩短到原来的一半，下面哪个式子符合要求？（　）",
                        new[] { "y = 2sin(x)", "y = sin(x + π/2)", "y = sin(2x)", "y = sin(x/2)" },
                        2,
                        "来看看为什么——原函数周期为 2π，缩短一半后为 π，需要 ω = 2，所以选 C。A 只改振幅，B 只改左右平移，D 会让周期变成 4π。"),
                    new QuizPayloadItem(
                        "函数 y = 3sin(2x - π/4) 的振幅和最小正周期分别是（　）",
                        new[] { "3 和 π", "2 和 2π", "3 和 2π", "2 和 π" },
                        0,
                        "来看看为什么——振幅看正弦前面的绝对值 |A| = 3，周期看 x 的系数 T = 2π ÷ 2 = π，所以选 A。")
                });
            }

            if (string.Equals(variant, AiFollowUpVariants.Example, StringComparison.Ordinal))
            {
                return SerializeQuiz(new[]
                {
                    new QuizPayloadItem(
                        "用「五点法」画 y = sin(2x + π/3) 在一个周期内的图像时，第一个关键点对应的方程是（　）",
                        new[] { "2x + π/3 = π/2", "2x + π/3 = 0", "x + π/3 = 0", "2x = π" },
                        1,
                        "来看看为什么——五点法把括号里的整体 2x + π/3 依次令为 0、π/2、π、3π/2、2π，第一个关键点就是令整体等于 0，选 B。"),
                    new QuizPayloadItem(
                        "函数 y = 4cos(x/2 + π/6) 的最小正周期是（　）",
                        new[] { "π", "2π", "3π", "4π" },
                        3,
                        "来看看为什么——这里 x 的系数 ω = 1/2，代入 T = 2π/|ω| 得 2π ÷ (1/2) = 4π，选 D。")
                });
            }

            if (string.Equals(variant, AiFollowUpVariants.Detail, StringComparison.Ordinal))
            {
                return SerializeQuiz(new[]
                {
                    new QuizPayloadItem(
                        "要由 y = sin(2x) 的图像得到 y = sin(2x + π/3) 的图像，只需把所有点（　）",
                        new[] { "向左平移 π/3 个单位", "向右平移 π/3 个单位", "向左平移 π/6 个单位", "向右平移 π/6 个单位" },
                        2,
                        "来看看为什么——平移只针对单独的 x 进行：先把 2x + π/3 提公因式写成 2(x + π/6)，可见是把 x 换成了 x + π/6，遵循「左加右减」，向左平移 π/6 个单位，选 C。"),
                    new QuizPayloadItem(
                        "当 x ∈ [0, π] 时，函数 y = 2sin(x) + 1 的最大值是（　）",
                        new[] { "1", "2", "3", "4" },
                        2,
                        "来看看为什么——在 [0, π] 上 sin(x) 最大值在 x = π/2 处取到，等于 1，所以 y 的最大值为 2×1 + 1 = 3，选 C。")
                });
            }

            return SerializeQuiz(new[]
            {
                new QuizPayloadItem(
                    "函数 y = 2sin(2x + π/3) 的最小正周期是（　）",
                    new[] { "2π", "π", "π/2", "4π" },
                    1,
                    "来看看为什么——周期只看 x 前面的系数 ω：T = 2π ÷ 2 = π，选 B。前面的振幅 2 和括号里的 π/3 都不影响周期，误选 π/2 是把系数又多除了一次。"),
                new QuizPayloadItem(
                    "把 y = sin(2x) 的图像向左平移 π/6 个单位，得到的函数解析式是（　）",
                    new[] { "y = sin(2x + π/6)", "y = sin(2x - π/6)", "y = sin(2x + π/3)", "y = sin(2x - π/3)" },
                    2,
                    "来看看为什么——平移要替换括号里的单个 x：把 x 换成 (x + π/6)，再乘外面的 2 得 sin[2(x + π/6)] = sin(2x + π/3)，选 C。")
            });
        }

        private static string BuildKeyPointsJson(string variant)
        {
            if (string.Equals(variant, AiFollowUpVariants.Rephrase, StringComparison.Ordinal))
            {
                return SerializeKeyPoints(
                    new[]
                    {
                        "记参数口诀「A 管高低、ω 管胖瘦、φ 管左右」：求谁就只盯对应的那个数，不被多余数字带偏。",
                        "算周期用 T = 2π/|ω|，千万别忘了 ω 有可能是分数或负数，加上绝对值再除。",
                        "画图锁定「五点」：让括号里的角依次落在 0、π/2、π、3π/2、2π，图像骨架一次成型。"
                    },
                    new[]
                    {
                        "别把图像左右平移当成整个括号加减数字——平移永远只替换单独的 x。",
                        "别看见 2sin(...) 就以为周期会跟着变成 4π——振幅只改变上下最高点，不改变周期长度。"
                    });
            }

            if (string.Equals(variant, AiFollowUpVariants.Example, StringComparison.Ordinal))
            {
                return SerializeKeyPoints(
                    new[]
                    {
                        "周期例算：y = 5sin(3x - π/4) 中 ω = 3，周期 T = 2π/3；和前面的 5、后面的 π/4 无关。",
                        "平移例算：从 y = sin(2x) 左移 π/6，写成 y = sin(2(x + π/6)) = sin(2x + π/3)。",
                        "最值例算：y = 2sin(2x + π/3) 在正弦取 1 时有最大值 2，取 -1 时有最小值 -2。"
                    },
                    new[]
                    {
                        "例题 y = sin(π/2 - 2x) 中 x 前面的系数是 -2，代入周期公式要取绝对值，结果仍是 π 而不是 -π。",
                        "若先左移 π/3 得到 sin(x + π/3)，再横向压半成 sin(2x + π/3)，顺序和先压半再平移不一样。"
                    });
            }

            if (string.Equals(variant, AiFollowUpVariants.Detail, StringComparison.Ordinal))
            {
                return SerializeKeyPoints(
                    new[]
                    {
                        "周期公式推导：由 sin(ω(x + T) + φ) = sin(ωx + φ + 2π) 得 |ω|T = 2π，因此 T = 2π/|ω| 适用于正弦和余弦函数。",
                        "整体代换技巧：求单调递增区间时，令 -π/2 + 2kπ ≤ ωx + φ ≤ π/2 + 2kπ，若 ω < 0 记得不等号要变向。",
                        "五点法验算：算出的五个 x 坐标相邻间距必定相等，且恰好等于周期 T 的四分之一（T/4）。"
                    },
                    new[]
                    {
                        "提取 ω 时漏乘括号里的常数项：2x + π/3 = 2(x + π/6)，常有人错写成 2(x + π/3)。",
                        "五点法解完五个 x 值后忘记代回原式乘振幅 A，导致纵坐标最高点画错成 1 而不是 A。"
                    });
            }

            return SerializeKeyPoints(
                new[]
                {
                    "周期只看 ω：T = 2π/|ω|。振幅管高矮、初相管左右，都不碰周期。",
                    "图像变换的顺序别记混：先平移再伸缩，和先伸缩再平移，平移的量不是同一个数。",
                    "五点法作图：让括号里的式子依次等于 0、π/2、π、3π/2、2π，反解出 x。"
                },
                new[]
                {
                    "看到 2sin 就觉得周期也要翻倍——振幅 2 拉的是图像的高矮，不是胖瘦。",
                    "把 sin(2x) 变成 sin(2x + π/3) 时以为左移了 π/3——先提取 2 得到 2(x + π/6)，实际左移的是 π/6。"
                });
        }

        private sealed class QuizPayloadItem
        {
            public QuizPayloadItem(string stem, string[] options, int answerIndex, string explain)
            {
                Stem = stem;
                Options = options;
                AnswerIndex = answerIndex;
                Explain = explain;
            }

            public string Stem { get; private set; }
            public string[] Options { get; private set; }
            public int AnswerIndex { get; private set; }
            public string Explain { get; private set; }
        }

        private static string BuildFreeAskJson(string variant, string question)
        {
            string trimmedQuestion = string.IsNullOrWhiteSpace(question) ? string.Empty : question.Trim();
            string qSnippet = trimmedQuestion.Length > 40 ? trimmedQuestion.Substring(0, 40) + "…" : trimmedQuestion;
            string lead = string.IsNullOrEmpty(qSnippet)
                ? "关于你的问题，这里抓住一个关键："
                : "针对「" + qSnippet + "」，这里抓住一个关键：";

            string[] paragraphs;
            if (string.Equals(variant, AiFollowUpVariants.Example, StringComparison.Ordinal))
            {
                paragraphs = new[]
                {
                    lead + "拿 y = 2sin(2x + π/3) 举例看，前面的 2 是振幅 A，只把波峰抬高到 2，不会拉长或压短一个周期。",
                    "求最小正周期只看 x 前面的 ω = 2，代入 T = 2π ÷ 2 = π 就稳稳得出结果。"
                };
            }
            else if (string.Equals(variant, AiFollowUpVariants.Rephrase, StringComparison.Ordinal))
            {
                paragraphs = new[]
                {
                    lead + "换个方式说：你可以把 A、ω、φ 想成互不打架的三个开关——A 调高低，ω 调快慢（周期），φ 调左右起点。",
                    "只要题里问周期，先把 A 和 φ 暂时盖住，只拿 |ω| 去算 2π/|ω| 就不容易绕晕。"
                };
            }
            else if (string.Equals(variant, AiFollowUpVariants.Detail, StringComparison.Ordinal))
            {
                paragraphs = new[]
                {
                    lead + "从定义拆开看：x 增加一个周期 T 时，括号里必须多出整整一圈 2π，即 ω(x + T) + φ = ωx + φ + 2π。",
                    "两边消去 ωx + φ 后得到 |ω|T = 2π，所以周期只跟 |ω| 有关，和前面的 A 以及括号里的 +φ 都没有关系。"
                };
            }
            else
            {
                paragraphs = new[]
                {
                    lead + "在 y = Asin(ωx + φ) 里，前面的 A 只管波形上下能伸到多高，并不影响自变量走完一圈的跨度。",
                    "最小正周期只由 x 前面的系数 ω 决定，代入 T = 2π/|ω| 就能算出来；括号里的 φ 只负责整条图像左右平移。"
                };
            }

            string takeaway = "记住：A 管高低，ω 管周期，φ 管左右平移，三者互不干扰。";
            var suggestedFollowUps = new[]
            {
                "如果ω是负数怎么算？",
                "括号里的+π/3怎么左移？",
                "能再举个具体例子吗？"
            };
            return SerializeFreeAsk(paragraphs, takeaway, suggestedFollowUps);
        }

        private static string SerializeExplain(string[] paragraphs)
        {
            var sb = new StringBuilder();
            sb.Append("{\"type\":\"explain\",\"paragraphs\":[");
            AppendStringArrayBody(sb, paragraphs);
            sb.Append("]}");
            return sb.ToString();
        }

        private static string SerializeHint(string step1, string step2, string conclusion)
        {
            var sb = new StringBuilder();
            sb.Append("{\"type\":\"hint\",\"step1\":");
            AppendJsonString(sb, step1);
            sb.Append(",\"step2\":");
            AppendJsonString(sb, step2);
            sb.Append(",\"conclusion\":");
            AppendJsonString(sb, conclusion);
            sb.Append('}');
            return sb.ToString();
        }

        private static string SerializeQuiz(QuizPayloadItem[] questions)
        {
            var sb = new StringBuilder();
            sb.Append("{\"type\":\"quiz\",\"questions\":[");
            for (int i = 0; i < questions.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }

                QuizPayloadItem q = questions[i];
                sb.Append("{\"stem\":");
                AppendJsonString(sb, q.Stem);
                sb.Append(",\"options\":[");
                AppendStringArrayBody(sb, q.Options);
                sb.Append("],\"answerIndex\":");
                sb.Append(q.AnswerIndex.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"explain\":");
                AppendJsonString(sb, q.Explain);
                sb.Append('}');
            }

            sb.Append("]}");
            return sb.ToString();
        }

        private static string SerializeKeyPoints(string[] points, string[] pitfalls)
        {
            var sb = new StringBuilder();
            sb.Append("{\"type\":\"keypoints\",\"points\":[");
            AppendStringArrayBody(sb, points);
            sb.Append("],\"pitfalls\":[");
            AppendStringArrayBody(sb, pitfalls);
            sb.Append("]}");
            return sb.ToString();
        }

        private static string SerializeFreeAsk(string[] paragraphs, string takeaway, string[] suggestedFollowUps)
        {
            var sb = new StringBuilder();
            sb.Append("{\"type\":\"freeask\",\"paragraphs\":[");
            AppendStringArrayBody(sb, paragraphs);
            sb.Append("]");
            if (!string.IsNullOrWhiteSpace(takeaway))
            {
                sb.Append(",\"takeaway\":");
                AppendJsonString(sb, takeaway.Trim());
            }

            sb.Append(",\"suggestedFollowUps\":[");
            AppendStringArrayBody(sb, suggestedFollowUps);
            sb.Append("]}");
            return sb.ToString();
        }

        private static void AppendStringArrayBody(StringBuilder sb, string[] items)
        {
            if (items == null)
            {
                return;
            }

            for (int i = 0; i < items.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }

                AppendJsonString(sb, items[i] ?? string.Empty);
            }
        }

        private static void AppendJsonString(StringBuilder sb, string value)
        {
            sb.Append('"');
            string text = value ?? string.Empty;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                switch (ch)
                {
                    case '"':
                        sb.Append("\\\"");
                        break;
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '\b':
                        sb.Append("\\b");
                        break;
                    case '\f':
                        sb.Append("\\f");
                        break;
                    case '\n':
                        sb.Append("\\n");
                        break;
                    case '\r':
                        sb.Append("\\r");
                        break;
                    case '\t':
                        sb.Append("\\t");
                        break;
                    default:
                        if (ch < ' ')
                        {
                            sb.Append("\\u");
                            sb.Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(ch);
                        }
                        break;
                }
            }

            sb.Append('"');
        }
    }

    public static class AiHistoryAssembler
    {
        public const int MaxHistoryTurns = 3;
        public const int MaxAnswerSummaryLength = 400;

        public static string GetTurnQuestionText(AiSessionTurn turn)
        {
            if (turn == null)
            {
                return string.Empty;
            }

            if (turn.HasAskStrip && !string.IsNullOrWhiteSpace(turn.QuestionText))
            {
                return turn.QuestionText.Trim();
            }

            if (!string.IsNullOrWhiteSpace(turn.QuestionText))
            {
                return turn.QuestionText.Trim();
            }

            return AiPanelLogic.GetActionTitle(turn.Action);
        }

        public static string SummarizeTurnAnswer(AiSessionTurn turn, int maxLength = MaxAnswerSummaryLength)
        {
            if (turn == null)
            {
                return string.Empty;
            }

            return SummarizeParsedResult(turn.ParsedResult, turn.CardState, maxLength);
        }

        public static string SummarizeParsedResult(
            AiAnswerParsedResult parsed,
            AiCardInteractionState cardState,
            int maxLength = MaxAnswerSummaryLength)
        {
            if (parsed == null || !parsed.IsSuccess || maxLength <= 0)
            {
                return string.Empty;
            }

            switch (parsed.Kind)
            {
                case AiParsedResultKind.Explain:
                case AiParsedResultKind.FreeAsk:
                    return SummarizeExplainOrFreeAsk(parsed, maxLength);
                case AiParsedResultKind.Hint:
                    return SummarizeHint(parsed, cardState, maxLength);
                case AiParsedResultKind.KeyPoints:
                    return SummarizeKeyPoints(parsed, maxLength);
                case AiParsedResultKind.Quiz:
                    return SummarizeQuiz(parsed, cardState, maxLength);
                default:
                    return string.Empty;
            }
        }

        public static List<AiHistoryTurn> AssembleRecentHistory(
            IReadOnlyList<AiSessionTurn> completedTurns,
            int maxTurns = MaxHistoryTurns,
            int maxAnswerLength = MaxAnswerSummaryLength)
        {
            var result = new List<AiHistoryTurn>();
            if (completedTurns == null || completedTurns.Count == 0 || maxTurns <= 0 || maxAnswerLength <= 0)
            {
                return result;
            }

            var eligible = new List<AiSessionTurn>(completedTurns.Count);
            for (int i = 0; i < completedTurns.Count; i++)
            {
                AiSessionTurn turn = completedTurns[i];
                if (turn != null
                    && turn.Phase == AiResultPhase.Ready
                    && turn.ParsedResult != null
                    && turn.ParsedResult.IsSuccess)
                {
                    eligible.Add(turn);
                }
            }

            if (eligible.Count == 0)
            {
                return result;
            }

            int start = Math.Max(0, eligible.Count - maxTurns);
            for (int i = start; i < eligible.Count; i++)
            {
                AiSessionTurn turn = eligible[i];
                string q = GetTurnQuestionText(turn);
                string a = SummarizeTurnAnswer(turn, maxAnswerLength);
                if (string.IsNullOrWhiteSpace(q) && string.IsNullOrWhiteSpace(a))
                {
                    continue;
                }

                result.Add(new AiHistoryTurn(q, a));
            }

            return result;
        }

        private static string SummarizeExplainOrFreeAsk(AiAnswerParsedResult parsed, int maxLength)
        {
            var sb = new StringBuilder();
            if (parsed.Paragraphs != null)
            {
                for (int i = 0; i < parsed.Paragraphs.Count; i++)
                {
                    AppendLine(sb, parsed.Paragraphs[i]);
                }
            }

            string body = sb.ToString().Trim();
            string takeaway = string.IsNullOrWhiteSpace(parsed.Takeaway) ? string.Empty : parsed.Takeaway.Trim();
            if (string.IsNullOrEmpty(takeaway))
            {
                return Truncate(body, maxLength);
            }

            if (takeaway.Length >= maxLength)
            {
                return Truncate(takeaway, maxLength);
            }

            if (string.IsNullOrEmpty(body))
            {
                return takeaway;
            }

            if (body.Length + 1 + takeaway.Length <= maxLength)
            {
                return body + "\n" + takeaway;
            }

            int bodyBudget = maxLength - 1 - takeaway.Length;
            if (bodyBudget >= 2)
            {
                return body.Substring(0, bodyBudget - 1) + "…" + "\n" + takeaway;
            }

            if (bodyBudget == 1)
            {
                return body.Substring(0, 1) + "\n" + takeaway;
            }

            return takeaway;
        }

        private static string SummarizeHint(AiAnswerParsedResult parsed, AiCardInteractionState cardState, int maxLength)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(parsed.HintStep1))
            {
                AppendLine(sb, AiPanelLogic.HintLayer1Title + "：" + parsed.HintStep1.Trim());
            }

            // 防剧透红线：未展开的层一个字都不许拼入历史
            if (cardState != null && cardState.HintStep2Expanded && !string.IsNullOrWhiteSpace(parsed.HintStep2))
            {
                AppendLine(sb, AiPanelLogic.HintLayer2Title + "：" + parsed.HintStep2.Trim());
            }

            if (cardState != null && cardState.HintStep3Expanded && !string.IsNullOrWhiteSpace(parsed.HintConclusion))
            {
                AppendLine(sb, AiPanelLogic.HintLayer3Title + "：" + parsed.HintConclusion.Trim());
            }

            return Truncate(sb.ToString().Trim(), maxLength);
        }

        private static string SummarizeKeyPoints(AiAnswerParsedResult parsed, int maxLength)
        {
            var sb = new StringBuilder();
            if (parsed.KeyPoints != null)
            {
                int added = 0;
                for (int i = 0; i < parsed.KeyPoints.Count && added < 3; i++)
                {
                    string pt = parsed.KeyPoints[i];
                    if (string.IsNullOrWhiteSpace(pt))
                    {
                        continue;
                    }

                    added++;
                    AppendLine(sb, added.ToString(CultureInfo.InvariantCulture) + ". " + pt.Trim());
                }
            }

            return Truncate(sb.ToString().Trim(), maxLength);
        }

        private static string SummarizeQuiz(AiAnswerParsedResult parsed, AiCardInteractionState cardState, int maxLength)
        {
            if (parsed.Questions == null || parsed.Questions.Count == 0)
            {
                return string.Empty;
            }

            int qIdx = cardState != null
                ? Math.Max(0, Math.Min(parsed.Questions.Count - 1, cardState.QuizQuestionIndex))
                : 0;
            AiQuizQuestion q = parsed.Questions[qIdx];
            if (q == null)
            {
                return string.Empty;
            }

            string stem = string.IsNullOrWhiteSpace(q.Stem) ? string.Empty : q.Stem.Trim();
            bool answered = cardState != null
                && q.Options != null
                && cardState.QuizSelectedOptionIndex >= 0
                && cardState.QuizSelectedOptionIndex < q.Options.Count;
            if (!answered)
            {
                return Truncate(stem, maxLength);
            }

            int pickedIdx = cardState.QuizSelectedOptionIndex;
            string pickedLetter = ((char)('A' + pickedIdx)).ToString();
            string pickedText = (q.Options[pickedIdx] ?? string.Empty).Trim();

            int answerIdx = Math.Max(0, Math.Min(q.Options.Count - 1, q.AnswerIndex));
            string correctLetter = ((char)('A' + answerIdx)).ToString();
            string correctText = (q.Options[answerIdx] ?? string.Empty).Trim();
            string explain = string.IsNullOrWhiteSpace(q.Explain) ? string.Empty : q.Explain.Trim();

            var sb = new StringBuilder();
            AppendLine(sb, "题干：" + stem);
            AppendLine(sb, "学生选了：" + pickedLetter + "．" + pickedText);
            AppendLine(sb, "正确答案：" + correctLetter + "．" + correctText);
            if (!string.IsNullOrEmpty(explain))
            {
                AppendLine(sb, "解析：" + explain);
            }

            return Truncate(sb.ToString().Trim(), maxLength);
        }

        private static void AppendLine(StringBuilder sb, string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            if (sb.Length > 0)
            {
                sb.Append('\n');
            }

            sb.Append(line.Trim());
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

    internal static class AiAnswerRequestBuilder
    {
        public static AiAnswerRequest Build(AiPanelLogic logic, string variant, string contextSummary)
        {
            if (logic == null)
            {
                return null;
            }

            AiSessionTurn activeTurn = logic.PendingTurn ?? logic.LatestCompletedTurn;
            AiActionKind? actionOpt = activeTurn != null
                ? (AiActionKind?)activeTurn.Action
                : logic.SelectedAction;
            if (!actionOpt.HasValue)
            {
                return null;
            }

            string filePath = logic.CurrentFilePath ?? string.Empty;
            string fileName = string.IsNullOrWhiteSpace(filePath)
                ? string.Empty
                : Path.GetFileName(filePath);

            AiActionKind action = actionOpt.Value;
            bool isFreeAsk = action == AiActionKind.FreeAsk;
            string rawVariant = activeTurn != null ? activeTurn.Variant : variant;
            string normalizedVariant = AiFollowUpVariants.NormalizeVariant(rawVariant);

            string followUpSource = activeTurn != null
                ? (activeTurn.FollowUpSource ?? string.Empty)
                : (isFreeAsk ? (!string.IsNullOrEmpty(normalizedVariant) ? "preset" : "typed") : string.Empty);

            string question = isFreeAsk
                ? (activeTurn != null ? (activeTurn.QuestionText ?? string.Empty) : (logic.CurrentFreeAskQuestion ?? string.Empty))
                : string.Empty;

            List<AiHistoryTurn> assembledHistory = AiHistoryAssembler.AssembleRecentHistory(logic.CompletedTurns);
            List<AiHistoryTurn> requestHistory = assembledHistory.Count > 0
                ? assembledHistory
                : (isFreeAsk ? new List<AiHistoryTurn>() : null);

            return new AiAnswerRequest
            {
                FilePath = filePath,
                FileName = fileName,
                Subject = logic.CurrentSubject ?? string.Empty,
                EntryMode = logic.EntryMode,
                PageNumber = logic.EntryMode == AiScopeEntryMode.Page ? logic.SelectedPageNumber : 0,
                Pages = logic.Pages,
                Action = action,
                Variant = normalizedVariant,
                Context = contextSummary ?? string.Empty,
                Question = question,
                FollowUpSource = followUpSource,
                TurnIndex = activeTurn != null ? Math.Max(1, activeTurn.TurnIndex) : logic.TurnIndex,
                History = requestHistory,
                WantSuggestions = true
            };
        }
    }
}
