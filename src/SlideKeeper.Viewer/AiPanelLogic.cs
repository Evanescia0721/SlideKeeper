using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    public enum AiPanelState
    {
        Closed = 0,
        Loading = 1,
        PickPage = 2,
        Actions = 3,
        Result = 4
    }

    public enum AiScopeEntryMode
    {
        None = 0,
        Page = 1,
        Whole = 2,
        Unpaginatable = 3
    }

    public enum AiActionKind
    {
        Explain = 0,
        Hint = 1,
        Quiz = 2,
        KeyPoints = 3,
        FreeAsk = 4
    }

    public enum AiResultPhase
    {
        None = 0,
        Loading = 1,
        Slow = 2,
        Ready = 3,
        Offline = 4,
        Quota = 5,
        Failed = 6
    }

    public enum AiTurnKind
    {
        Action = 0,
        FreeAsk = 1
    }

    public enum AiFollowUpRowMode
    {
        Hidden = 0,
        Suggested = 1,
        PresetFallback = 2
    }

    public sealed class AiFollowUpBarOption
    {
        public AiFollowUpBarOption(string text, string variant, bool isSuggested)
        {
            Text = text ?? string.Empty;
            Variant = variant ?? string.Empty;
            IsSuggested = isSuggested;
        }

        public string Text { get; private set; }
        public string Variant { get; private set; }
        public bool IsSuggested { get; private set; }
    }

    public sealed class AiFollowUpRowSpec
    {
        private static readonly IReadOnlyList<AiFollowUpBarOption> EmptyOptions = new List<AiFollowUpBarOption>().AsReadOnly();

        public AiFollowUpRowSpec(AiFollowUpRowMode mode, string prefixLabel, IList<AiFollowUpBarOption> options)
        {
            Mode = mode;
            PrefixLabel = prefixLabel ?? string.Empty;
            Options = options != null && options.Count > 0
                ? new List<AiFollowUpBarOption>(options).AsReadOnly()
                : EmptyOptions;
        }

        public AiFollowUpRowMode Mode { get; private set; }
        public string PrefixLabel { get; private set; }
        public IReadOnlyList<AiFollowUpBarOption> Options { get; private set; }

        public bool IsVisible
        {
            get { return Mode != AiFollowUpRowMode.Hidden && Options.Count > 0; }
        }
    }

    public sealed class AiCardInteractionState
    {
        public bool HintStep2Expanded { get; set; }
        public bool HintStep3Expanded { get; set; }
        public int QuizQuestionIndex { get; set; }
        public int QuizSelectedOptionIndex { get; set; } = -1;
        public int QuizCorrectCount { get; set; }
        public int Version { get; private set; }

        public void BumpVersion()
        {
            Version++;
        }

        public void Reset()
        {
            HintStep2Expanded = false;
            HintStep3Expanded = false;
            QuizQuestionIndex = 0;
            QuizSelectedOptionIndex = -1;
            QuizCorrectCount = 0;
            Version++;
        }

        public AiCardInteractionState Clone()
        {
            return new AiCardInteractionState
            {
                HintStep2Expanded = HintStep2Expanded,
                HintStep3Expanded = HintStep3Expanded,
                QuizQuestionIndex = QuizQuestionIndex,
                QuizSelectedOptionIndex = QuizSelectedOptionIndex,
                QuizCorrectCount = QuizCorrectCount,
                Version = Version
            };
        }
    }

    public sealed class AiSessionTurn
    {
        public AiSessionTurn()
        {
            CardState = new AiCardInteractionState();
        }

        public int TurnIndex { get; set; } = 1;
        public AiTurnKind Kind { get; set; }
        public AiActionKind Action { get; set; }
        public string Variant { get; set; } = string.Empty;
        public string QuestionText { get; set; } = string.Empty;
        public string FollowUpSource { get; set; } = string.Empty;
        public AiResultPhase Phase { get; set; } = AiResultPhase.None;
        public string ResponseJson { get; set; } = string.Empty;
        public AiAnswerParsedResult ParsedResult { get; set; }
        public bool FromCache { get; set; }
        public AiCardInteractionState CardState { get; set; }

        public bool HasAskStrip
        {
            get
            {
                return Kind == AiTurnKind.FreeAsk
                    || !string.IsNullOrWhiteSpace(FollowUpSource);
            }
        }

        public AiSessionTurn CloneForSnapshot()
        {
            return new AiSessionTurn
            {
                TurnIndex = Math.Max(1, TurnIndex),
                Kind = Kind,
                Action = Action,
                Variant = Variant ?? string.Empty,
                QuestionText = QuestionText ?? string.Empty,
                FollowUpSource = FollowUpSource ?? string.Empty,
                Phase = Phase,
                ResponseJson = ResponseJson ?? string.Empty,
                ParsedResult = ParsedResult,
                FromCache = FromCache,
                CardState = CardState != null ? CardState.Clone() : new AiCardInteractionState()
            };
        }
    }

    public sealed class AiActionButtonSpec
    {
        public AiActionButtonSpec(
            AiActionKind kind,
            string title,
            string subtitle,
            string iconChar,
            bool enabled,
            string badgeText)
        {
            Kind = kind;
            Title = title ?? string.Empty;
            Subtitle = subtitle ?? string.Empty;
            IconChar = iconChar ?? string.Empty;
            Enabled = enabled;
            BadgeText = badgeText ?? string.Empty;
        }

        public AiActionKind Kind { get; private set; }
        public string Title { get; private set; }
        public string Subtitle { get; private set; }
        public string IconChar { get; private set; }
        public bool Enabled { get; private set; }
        public string BadgeText { get; private set; }
    }

    public sealed class AiPageRowDisplay
    {
        public AiPageRowDisplay(int pageNumber, string displayText, bool isEmptyText, bool isSelected)
        {
            PageNumber = pageNumber;
            DisplayText = displayText ?? string.Empty;
            IsEmptyText = isEmptyText;
            IsSelected = isSelected;
        }

        public int PageNumber { get; private set; }
        public string DisplayText { get; private set; }
        public bool IsEmptyText { get; private set; }
        public bool IsSelected { get; private set; }
    }

    public sealed class AiPanelViewSnapshot
    {
        // 随主题切换保留窗口内的阅读布局，不写入用户配置。
        internal double HeightRatio { get; set; } = AiPanelLayoutHelper.PanelHeightRatio;
        internal bool IsExpanded { get; set; }
        public AiPanelState State { get; set; }
        public AiPanelState ResumeState { get; set; }
        public string CurrentFilePath { get; set; }
        public string CurrentSubject { get; set; }
        public bool LoadedForCurrentFile { get; set; }
        public List<CoursePage> Pages { get; set; }
        public AiScopeEntryMode EntryMode { get; set; }
        public int SelectedPageNumber { get; set; }
        public int HighlightedPageNumber { get; set; }
        public AiActionKind? SelectedAction { get; set; }
        public AiResultPhase ResultPhase { get; set; }
        public string ActiveVariant { get; set; }
        public string ActiveContext { get; set; }
        public string CurrentResponseJson { get; set; }
        public bool IsResultFromCache { get; set; }
        public bool HintStep2Expanded { get; set; }
        public bool HintStep3Expanded { get; set; }
        public int QuizQuestionIndex { get; set; }
        public int QuizSelectedOptionIndex { get; set; } = -1;
        public int QuizCorrectCount { get; set; }
        public string DraftText { get; set; }
        public string CurrentFreeAskQuestion { get; set; }
        public int TurnIndex { get; set; } = 1;
        public bool HasStartedTurnInSession { get; set; }
        public string InputValidationMessage { get; set; }
        public List<AiSessionTurn> Turns { get; set; }
        public AiSessionTurn PendingTurn { get; set; }

        public AiPanelViewSnapshot Clone()
        {
            var pagesCopy = new List<CoursePage>();
            if (Pages != null)
            {
                for (int i = 0; i < Pages.Count; i++)
                {
                    CoursePage src = Pages[i];
                    if (src == null)
                    {
                        continue;
                    }

                    pagesCopy.Add(new CoursePage
                    {
                        PageNumber = src.PageNumber,
                        Text = src.Text,
                        FirstLine = src.FirstLine,
                        ImageEntryNames = src.ImageEntryNames != null
                            ? new List<string>(src.ImageEntryNames)
                            : new List<string>(),
                        LargestImageEntryName = src.LargestImageEntryName
                    });
                }
            }

            List<AiSessionTurn> turnsCopy = null;
            if (Turns != null)
            {
                turnsCopy = new List<AiSessionTurn>(Turns.Count);
                for (int i = 0; i < Turns.Count; i++)
                {
                    if (Turns[i] != null)
                    {
                        turnsCopy.Add(Turns[i].CloneForSnapshot());
                    }
                }
            }

            return new AiPanelViewSnapshot
            {
                HeightRatio = HeightRatio,
                IsExpanded = IsExpanded,
                State = State,
                ResumeState = ResumeState,
                CurrentFilePath = CurrentFilePath ?? string.Empty,
                CurrentSubject = CurrentSubject ?? string.Empty,
                LoadedForCurrentFile = LoadedForCurrentFile,
                Pages = pagesCopy,
                EntryMode = EntryMode,
                SelectedPageNumber = SelectedPageNumber,
                HighlightedPageNumber = HighlightedPageNumber,
                SelectedAction = SelectedAction,
                ResultPhase = ResultPhase,
                ActiveVariant = ActiveVariant ?? string.Empty,
                ActiveContext = ActiveContext ?? string.Empty,
                CurrentResponseJson = CurrentResponseJson ?? string.Empty,
                IsResultFromCache = IsResultFromCache,
                HintStep2Expanded = HintStep2Expanded,
                HintStep3Expanded = HintStep3Expanded,
                QuizQuestionIndex = QuizQuestionIndex,
                QuizSelectedOptionIndex = QuizSelectedOptionIndex,
                QuizCorrectCount = QuizCorrectCount,
                DraftText = DraftText ?? string.Empty,
                CurrentFreeAskQuestion = CurrentFreeAskQuestion ?? string.Empty,
                TurnIndex = Math.Max(1, TurnIndex),
                HasStartedTurnInSession = HasStartedTurnInSession,
                InputValidationMessage = InputValidationMessage ?? string.Empty,
                Turns = turnsCopy,
                PendingTurn = PendingTurn != null ? PendingTurn.CloneForSnapshot() : null
            };
        }
    }

    /// <summary>
    /// AI 解答面板纯逻辑状态机与动作按钮规则（不依赖任何 WinForms/GDI 控件，可直接单测）。
    /// </summary>
    public sealed class AiPanelLogic
    {
        public const string LoadingText = "正在看这份课件，马上说给你听……";
        public const string PickPageScopePrompt = "问哪一页？先点一下";
        public const string WholeDocumentButtonText = "整份 →";
        public const string ChangePageButtonText = "换一页";
        public const string CollapseButtonText = "收起";
        public const string BackButtonText = "‹ 返回";
        public const string EmptyPageHintText = "（这页没有文字，点进去只能讲个大概）";
        public const string WholeScopeText = "正在问整份";
        public const string BadgeWholeText = "整份";
        public const string BadgePickPageFirstText = "先选一页";

        public const string ExplainTitle = "讲讲这份课件";
        public const string ExplainSubtitle = "从头说一遍，像老师带读";
        public const string ExplainIconChar = "讲";

        public const string HintTitle = "题目点拨";
        public const string HintSubtitle = "卡住的题，一步步给思路";
        public const string HintIconChar = "拨";

        public const string QuizTitle = "出题考考我";
        public const string QuizSubtitle = "两道题，当场检验";
        public const string QuizIconChar = "题";

        public const string KeyPointsTitle = "划重点";
        public const string KeyPointsSubtitle = "挑出最该记的那几条";
        public const string KeyPointsIconChar = "重";

        public const string FreeAskTitle = "自由提问";
        public const string FreeAskSubtitle = "围绕当前内容直接提问";
        public const string FreeAskIconChar = "问";
        public const string FreeAskTooShortHint = "再多写两个字让我看明白哦";
        public const string InputPlaceholderResultText = "继续追问，或输入你的新疑问…";
        public const string InputPlaceholderWholeText = "关于整份课件，输入你想问的问题…";

        public const int MaxSessionTurns = 6;
        public const string TurnLimitReachedMessage = "这一轮问得差不多了，收起面板换个课件，或者重新打开就是新的一轮";
        public const string AskBadgeText = "问";
        public const string AskSourceTypedText = "自己问的";
        public const string AskSourcePickedText = "点选的";

        public const int SlowNetworkThresholdMs = 7000;
        public const string SlowLoadingText = "有点慢，再等等";
        public const string SwitchMethodButtonText = "换个方式再试";
        public const string OfflineText = "网络好像断了，连不上";
        public const string QuotaText = "今天的额度用完啦，明天再来问";
        public const string FailedText = "这次没答好，再试一次";
        public const string RetryButtonText = "重新试试";
        public const string ViewCachedHistoryButtonText = "看看以前的回答";
        public const string CacheBadgeText = "之前问过，离线也能看";

        public const string HintLayer1Title = "第一步：破题思路";
        public const string HintLayer2Title = "第二步：关键一步";
        public const string HintLayer3Title = "最终结论";
        public const string HintLayer2ExpandButtonText = "看看关键一步";
        public const string HintLayer3ExpandButtonText = "实在想不出？看结论";
        public const string HintLayerCollapseButtonText = "收起";

        public const string QuizRightText = "答对了";
        public const string QuizWrongText = "差一点";
        public const string QuizCorrectOptionTagText = "正确答案";
        public const string QuizYourPickTagText = "你选的";
        public const string QuizNextButtonText = "下一题";

        public const string KeyPointsPitfallsTitle = "容易踩的坑";

        private static readonly AiActionKind[] OrderedActions = new[]
        {
            AiActionKind.Explain,
            AiActionKind.Hint,
            AiActionKind.Quiz,
            AiActionKind.KeyPoints
        };

        private readonly List<CoursePage> _pages = new List<CoursePage>();
        private readonly List<AiSessionTurn> _turns = new List<AiSessionTurn>();
        private AiSessionTurn _pendingTurn;
        private AiPanelState _state = AiPanelState.Closed;
        private AiPanelState _resumeState = AiPanelState.Closed;
        private string _currentFilePath = string.Empty;
        private string _currentSubject = string.Empty;
        private bool _loadedForCurrentFile;
        private AiScopeEntryMode _entryMode = AiScopeEntryMode.None;
        private int _selectedPageNumber;
        private int _highlightedPageNumber;
        private string _activeContext = string.Empty;
        private string _draftText = string.Empty;
        private string _inputValidationMessage = string.Empty;

        public AiPanelState State
        {
            get { return _state; }
        }

        public string CurrentFilePath
        {
            get { return _currentFilePath; }
        }

        public string CurrentSubject
        {
            get { return _currentSubject; }
        }

        public IReadOnlyList<CoursePage> Pages
        {
            get { return _pages; }
        }

        public IReadOnlyList<AiSessionTurn> CompletedTurns
        {
            get { return _turns; }
        }

        public AiSessionTurn PendingTurn
        {
            get { return _pendingTurn; }
        }

        public AiSessionTurn LatestCompletedTurn
        {
            get { return _turns.Count > 0 ? _turns[_turns.Count - 1] : null; }
        }

        public AiSessionTurn ActiveTurn
        {
            get { return _pendingTurn ?? LatestCompletedTurn; }
        }

        public int CompletedTurnCount
        {
            get { return _turns.Count; }
        }

        public bool IsTurnLimitReached
        {
            get { return _turns.Count >= MaxSessionTurns; }
        }

        public bool HasPages
        {
            get { return _pages.Count > 0; }
        }

        public AiScopeEntryMode EntryMode
        {
            get { return _entryMode; }
        }

        public int SelectedPageNumber
        {
            get { return _selectedPageNumber; }
        }

        public int HighlightedPageNumber
        {
            get { return _highlightedPageNumber; }
        }

        public AiActionKind? SelectedAction
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                return active != null ? (AiActionKind?)active.Action : null;
            }
        }

        public AiResultPhase ResultPhase
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                return active != null ? active.Phase : AiResultPhase.None;
            }
        }

        public string ActiveVariant
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                return active != null ? (active.Variant ?? string.Empty) : string.Empty;
            }
        }

        public string ActiveContext
        {
            get { return _activeContext; }
        }

        public string CurrentResponseJson
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                return active != null ? (active.ResponseJson ?? string.Empty) : string.Empty;
            }
        }

        public AiAnswerParsedResult ParsedResult
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                return active != null ? active.ParsedResult : null;
            }
        }

        public bool IsResultFromCache
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                return active != null && active.FromCache;
            }
        }

        public bool HintStep2Expanded
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                return active != null && active.CardState != null && active.CardState.HintStep2Expanded;
            }
        }

        public bool HintStep3Expanded
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                return active != null && active.CardState != null && active.CardState.HintStep3Expanded;
            }
        }

        public int QuizQuestionIndex
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                return active != null && active.CardState != null ? active.CardState.QuizQuestionIndex : 0;
            }
        }

        public int QuizSelectedOptionIndex
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                return active != null && active.CardState != null ? active.CardState.QuizSelectedOptionIndex : -1;
            }
        }

        public int QuizCorrectCount
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                return active != null && active.CardState != null ? active.CardState.QuizCorrectCount : 0;
            }
        }

        public string DraftText
        {
            get { return _draftText; }
            set { _draftText = value ?? string.Empty; }
        }

        public string CurrentFreeAskQuestion
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                return active != null && active.Action == AiActionKind.FreeAsk
                    ? (active.QuestionText ?? string.Empty)
                    : string.Empty;
            }
        }

        public int TurnIndex
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                return active != null ? Math.Max(1, active.TurnIndex) : 1;
            }
        }

        public string InputValidationMessage
        {
            get { return _inputValidationMessage; }
        }

        public bool IsTurnLimitNoticeActive
        {
            get { return _state == AiPanelState.Result && IsTurnLimitReached; }
        }

        public string BottomNoticeMessage
        {
            get
            {
                if (IsTurnLimitNoticeActive)
                {
                    return TurnLimitReachedMessage;
                }

                return ShowInputBar ? _inputValidationMessage : string.Empty;
            }
        }

        public void ClearInputValidationMessage()
        {
            _inputValidationMessage = string.Empty;
        }

        public bool IsOpen
        {
            get { return _state != AiPanelState.Closed; }
        }

        public bool ShowInputBar
        {
            get { return _state == AiPanelState.Actions || _state == AiPanelState.Result; }
        }

        public bool IsInputBarEnabled
        {
            get
            {
                if (!ShowInputBar)
                {
                    return false;
                }

                if (_state == AiPanelState.Result)
                {
                    if (IsLoadingOrSlowAnswer || IsTurnLimitReached)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        public string InputPlaceholderText
        {
            get
            {
                if (_state == AiPanelState.Result)
                {
                    return InputPlaceholderResultText;
                }

                if (_state == AiPanelState.Actions)
                {
                    if (_entryMode == AiScopeEntryMode.Page && _selectedPageNumber > 0)
                    {
                        return FormatInputPlaceholderPageText(_selectedPageNumber);
                    }

                    return InputPlaceholderWholeText;
                }

                return string.Empty;
            }
        }

        public bool ShowScopeRow
        {
            get { return _state == AiPanelState.PickPage || _state == AiPanelState.Actions; }
        }

        public bool ShowWholeDocumentButton
        {
            get { return _state == AiPanelState.PickPage; }
        }

        public bool ShowChangePageButton
        {
            get { return _state == AiPanelState.Actions && HasPages; }
        }

        public bool ShowFollowUpBar
        {
            get { return GetFollowUpRowSpec().IsVisible; }
        }

        public AiFollowUpRowSpec GetFollowUpRowSpec()
        {
            if (_state != AiPanelState.Result
                || _pendingTurn != null
                || _turns.Count == 0
                || IsTurnLimitReached)
            {
                return new AiFollowUpRowSpec(AiFollowUpRowMode.Hidden, string.Empty, null);
            }

            AiSessionTurn latest = _turns[_turns.Count - 1];
            if (latest == null
                || latest.Phase != AiResultPhase.Ready
                || latest.ParsedResult == null
                || !latest.ParsedResult.IsSuccess)
            {
                return new AiFollowUpRowSpec(AiFollowUpRowMode.Hidden, string.Empty, null);
            }

            IReadOnlyList<string> suggestions = latest.ParsedResult.SuggestedFollowUps;
            if (suggestions != null && suggestions.Count > 0)
            {
                var suggestedOptions = new List<AiFollowUpBarOption>(AiAnswerResultParser.MaxSuggestedFollowUpCount);
                for (int i = 0; i < suggestions.Count && suggestedOptions.Count < AiAnswerResultParser.MaxSuggestedFollowUpCount; i++)
                {
                    string item = suggestions[i];
                    if (string.IsNullOrWhiteSpace(item))
                    {
                        continue;
                    }

                    suggestedOptions.Add(new AiFollowUpBarOption(item.Trim(), string.Empty, true));
                }

                if (suggestedOptions.Count > 0)
                {
                    return new AiFollowUpRowSpec(
                        AiFollowUpRowMode.Suggested,
                        AiFollowUpVariants.SuggestedPrefixLabel,
                        suggestedOptions);
                }
            }

            IReadOnlyList<AiFollowUpOption> preset = AiFollowUpVariants.GetOptions();
            var presetOptions = new List<AiFollowUpBarOption>(preset.Count);
            for (int i = 0; i < preset.Count; i++)
            {
                presetOptions.Add(new AiFollowUpBarOption(preset[i].Label, preset[i].Variant, false));
            }

            return new AiFollowUpRowSpec(
                AiFollowUpRowMode.PresetFallback,
                AiFollowUpVariants.PrefixLabel,
                presetOptions);
        }

        public string ResultHeaderTitle
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                if (_state != AiPanelState.Result || active == null)
                {
                    return string.Empty;
                }

                return FormatResultHeaderTitle(active.Action, _entryMode, _selectedPageNumber);
            }
        }

        public string QuizProgressText
        {
            get
            {
                if (_state != AiPanelState.Result)
                {
                    return string.Empty;
                }

                return FormatQuizProgressText(ActiveTurn);
            }
        }

        public string QuizSummaryText
        {
            get
            {
                if (_state != AiPanelState.Result)
                {
                    return string.Empty;
                }

                return FormatQuizSummaryText(ActiveTurn);
            }
        }

        public static string FormatQuizProgressText(AiSessionTurn turn)
        {
            if (turn == null
                || turn.Phase != AiResultPhase.Ready
                || turn.ParsedResult == null
                || turn.ParsedResult.Kind != AiParsedResultKind.Quiz
                || turn.ParsedResult.Questions.Count == 0)
            {
                return string.Empty;
            }

            int total = turn.ParsedResult.Questions.Count;
            int rawIdx = turn.CardState != null ? turn.CardState.QuizQuestionIndex : 0;
            int current = Math.Max(0, Math.Min(total - 1, rawIdx)) + 1;
            return string.Format(CultureInfo.InvariantCulture, "第 {0} 题 / 共 {1} 题", current, total);
        }

        public static string FormatQuizSummaryText(AiSessionTurn turn)
        {
            if (turn == null
                || turn.Phase != AiResultPhase.Ready
                || turn.ParsedResult == null
                || turn.ParsedResult.Kind != AiParsedResultKind.Quiz
                || turn.ParsedResult.Questions.Count == 0
                || turn.CardState == null)
            {
                return string.Empty;
            }

            int lastIndex = turn.ParsedResult.Questions.Count - 1;
            if (turn.CardState.QuizQuestionIndex != lastIndex || turn.CardState.QuizSelectedOptionIndex < 0)
            {
                return string.Empty;
            }

            return FormatQuizSummary(turn.ParsedResult.Questions.Count, turn.CardState.QuizCorrectCount);
        }

        public string ScopeRowText
        {
            get
            {
                if (_state == AiPanelState.PickPage)
                {
                    return PickPageScopePrompt;
                }

                if (_state == AiPanelState.Actions)
                {
                    if (_entryMode == AiScopeEntryMode.Page && _selectedPageNumber > 0)
                    {
                        return FormatAskingPageScopeText(_selectedPageNumber);
                    }

                    return WholeScopeText;
                }

                return string.Empty;
            }
        }

        public string FileHeaderTitle
        {
            get
            {
                if (string.IsNullOrWhiteSpace(_currentFilePath))
                {
                    return string.Empty;
                }

                string displayName = SlideDisplayHelper.FormatDisplayName(_currentFilePath);
                AiSessionTurn active = ActiveTurn;
                if (_state == AiPanelState.Result && active != null)
                {
                    string scopeLabel = ResolveActionEffectiveScopeLabel(active.Action, _entryMode, _selectedPageNumber);
                    if (_entryMode == AiScopeEntryMode.Page && !string.Equals(scopeLabel, BadgeWholeText, StringComparison.Ordinal))
                    {
                        return displayName + " · " + scopeLabel;
                    }
                }

                return displayName;
            }
        }

        public string PlaceholderResultText
        {
            get
            {
                AiSessionTurn active = ActiveTurn;
                if (_state != AiPanelState.Result || active == null)
                {
                    return string.Empty;
                }

                return FormatPlaceholderResult(active.Action, _entryMode, _selectedPageNumber);
            }
        }

        /// <summary>
        /// 请求打开指定课件。若需在后台线程提取分页则返回 true（此时进入 Loading 态）；若命中同一课件的保留状态直接恢复则返回 false。
        /// </summary>
        public bool BeginOpen(string filePath)
        {
            return BeginOpen(filePath, string.Empty);
        }

        public bool BeginOpen(string filePath, string subject)
        {
            string normalized = NormalizePath(filePath);
            if (string.IsNullOrEmpty(normalized))
            {
                return false;
            }

            string normalizedSubject = string.IsNullOrWhiteSpace(subject) ? string.Empty : subject.Trim();
            bool isSameFile = string.Equals(normalized, _currentFilePath, StringComparison.OrdinalIgnoreCase);
            if (isSameFile && _loadedForCurrentFile)
            {
                if (!string.IsNullOrEmpty(normalizedSubject))
                {
                    _currentSubject = normalizedSubject;
                }

                _inputValidationMessage = string.Empty;

                // v2.1.1 修复6：挂起会话已满 6 轮时不恢复——恢复了输入也锁死，
                // 与「重新打开就是新的一轮」的提示矛盾。满轮重开走下方全新会话路径；
                // 未满轮的挂起恢复（防误触保留会话+草稿）不受影响。
                if (_resumeState == AiPanelState.Result && CanResumeSuspendedResult() && !IsTurnLimitReached)
                {
                    _state = AiPanelState.Result;
                    return false;
                }

                ResetResultState();
                if (_resumeState == AiPanelState.Actions && _entryMode != AiScopeEntryMode.None)
                {
                    _state = AiPanelState.Actions;
                    return false;
                }

                _draftText = string.Empty;
                if (_resumeState == AiPanelState.PickPage && _pages.Count > 0)
                {
                    _state = AiPanelState.PickPage;
                    return false;
                }

                if (_pages.Count == 0)
                {
                    _entryMode = AiScopeEntryMode.Unpaginatable;
                    _selectedPageNumber = 0;
                    _highlightedPageNumber = 0;
                    _state = AiPanelState.Actions;
                    _resumeState = AiPanelState.Actions;
                    return false;
                }

                _state = AiPanelState.PickPage;
                _resumeState = AiPanelState.PickPage;
                return false;
            }

            _currentFilePath = normalized;
            _currentSubject = normalizedSubject;
            _loadedForCurrentFile = false;
            _pages.Clear();
            _entryMode = AiScopeEntryMode.None;
            _selectedPageNumber = 0;
            _highlightedPageNumber = 0;
            _draftText = string.Empty;
            _inputValidationMessage = string.Empty;
            ResetResultState();
            _resumeState = AiPanelState.Closed;
            _state = AiPanelState.Loading;
            return true;
        }

        private bool IsLoadingOrSlowAnswer
        {
            get
            {
                return _state == AiPanelState.Result
                    && _pendingTurn != null
                    && (_pendingTurn.Phase == AiResultPhase.Loading || _pendingTurn.Phase == AiResultPhase.Slow);
            }
        }

        public bool CompletePageLoad(string filePath, IList<CoursePage> pages)
        {
            string normalized = NormalizePath(filePath);
            if (_state != AiPanelState.Loading
                || !string.Equals(normalized, _currentFilePath, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            _pages.Clear();
            if (pages != null)
            {
                for (int i = 0; i < pages.Count; i++)
                {
                    if (pages[i] != null)
                    {
                        _pages.Add(pages[i]);
                    }
                }
            }

            _loadedForCurrentFile = true;
            ResetResultState();

            if (_pages.Count == 0)
            {
                _entryMode = AiScopeEntryMode.Unpaginatable;
                _selectedPageNumber = 0;
                _highlightedPageNumber = 0;
                _state = AiPanelState.Actions;
                _resumeState = AiPanelState.Actions;
            }
            else
            {
                _entryMode = AiScopeEntryMode.None;
                _selectedPageNumber = 0;
                _highlightedPageNumber = 0;
                _state = AiPanelState.PickPage;
                _resumeState = AiPanelState.PickPage;
            }

            return true;
        }

        public bool SelectPage(int pageNumber)
        {
            if (_state != AiPanelState.PickPage || _pages.Count == 0 || pageNumber <= 0)
            {
                return false;
            }

            bool found = false;
            for (int i = 0; i < _pages.Count; i++)
            {
                if (_pages[i].PageNumber == pageNumber)
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return false;
            }

            _entryMode = AiScopeEntryMode.Page;
            _selectedPageNumber = pageNumber;
            _highlightedPageNumber = pageNumber;
            ResetResultState();
            _draftText = string.Empty;
            _inputValidationMessage = string.Empty;
            _state = AiPanelState.Actions;
            _resumeState = AiPanelState.Actions;
            return true;
        }

        public bool SelectWhole()
        {
            if (_state != AiPanelState.PickPage || _pages.Count == 0)
            {
                return false;
            }

            _entryMode = AiScopeEntryMode.Whole;
            _selectedPageNumber = 0;
            ResetResultState();
            _draftText = string.Empty;
            _inputValidationMessage = string.Empty;
            _state = AiPanelState.Actions;
            _resumeState = AiPanelState.Actions;
            return true;
        }

        public bool ChangePage()
        {
            if ((_state != AiPanelState.Actions && _state != AiPanelState.Result) || !HasPages)
            {
                return false;
            }

            ResetResultState();
            _draftText = string.Empty;
            _inputValidationMessage = string.Empty;
            _state = AiPanelState.PickPage;
            _resumeState = AiPanelState.PickPage;
            return true;
        }

        public bool SelectAction(AiActionKind kind)
        {
            if (_state != AiPanelState.Actions)
            {
                return false;
            }

            IReadOnlyList<AiActionButtonSpec> buttons = GetActionButtons();
            for (int i = 0; i < buttons.Count; i++)
            {
                if (buttons[i].Kind == kind)
                {
                    if (!buttons[i].Enabled)
                    {
                        return false;
                    }

                    ResetResultState();
                    _draftText = string.Empty;
                    _inputValidationMessage = string.Empty;
                    _pendingTurn = new AiSessionTurn
                    {
                        TurnIndex = 1,
                        Kind = AiTurnKind.Action,
                        Action = kind,
                        Variant = string.Empty,
                        QuestionText = string.Empty,
                        FollowUpSource = string.Empty,
                        Phase = AiResultPhase.Loading,
                        CardState = new AiCardInteractionState()
                    };
                    _state = AiPanelState.Result;
                    _resumeState = AiPanelState.Actions;
                    return true;
                }
            }

            return false;
        }

        public bool TryBeginFreeAsk(string rawQuestion)
        {
            return TryBeginFreeAsk(rawQuestion, "typed");
        }

        public bool TryBeginSuggestedFollowUp(string question)
        {
            return TryBeginFreeAsk(question, "suggested");
        }

        public bool TryBeginFreeAsk(string rawQuestion, string followUpSource)
        {
            if (_state != AiPanelState.Actions && _state != AiPanelState.Result)
            {
                return false;
            }

            if (IsLoadingOrSlowAnswer)
            {
                return false;
            }

            if (_state == AiPanelState.Result && IsTurnLimitReached)
            {
                return false;
            }

            string trimmed = string.IsNullOrWhiteSpace(rawQuestion) ? string.Empty : rawQuestion.Trim();
            if (trimmed.Length < 2)
            {
                _inputValidationMessage = FreeAskTooShortHint;
                return false;
            }

            if (trimmed.Length > AiTutorPayloadBuilder.MaxQuestionLength)
            {
                trimmed = trimmed.Substring(0, AiTutorPayloadBuilder.MaxQuestionLength);
            }

            _inputValidationMessage = string.Empty;
            _draftText = string.Empty;

            if (_state == AiPanelState.Actions)
            {
                ResetResultState();
            }
            else if (_turns.Count > 0)
            {
                AiSessionTurn latest = _turns[_turns.Count - 1];
                _activeContext = latest != null && latest.ParsedResult != null
                    ? AiAnswerResultParser.BuildFollowUpContextSummary(latest.ParsedResult, 2000)
                    : string.Empty;
            }
            else
            {
                _activeContext = string.Empty;
            }

            string normalizedSource = string.Equals(followUpSource, "suggested", StringComparison.OrdinalIgnoreCase)
                ? "suggested"
                : "typed";

            _pendingTurn = new AiSessionTurn
            {
                TurnIndex = _turns.Count + 1,
                Kind = AiTurnKind.FreeAsk,
                Action = AiActionKind.FreeAsk,
                Variant = string.Empty,
                QuestionText = trimmed,
                FollowUpSource = normalizedSource,
                Phase = AiResultPhase.Loading,
                CardState = new AiCardInteractionState()
            };

            _state = AiPanelState.Result;
            _resumeState = AiPanelState.Actions;
            return true;
        }

        public bool MarkAnswerSlow()
        {
            if (_state != AiPanelState.Result || _pendingTurn == null || _pendingTurn.Phase != AiResultPhase.Loading)
            {
                return false;
            }

            _pendingTurn.Phase = AiResultPhase.Slow;
            return true;
        }

        public bool CompleteAnswerLoad(AiAnswerProviderResult result, bool isFromCache = false)
        {
            if (_state != AiPanelState.Result
                || _pendingTurn == null
                || (_pendingTurn.Phase != AiResultPhase.Loading && _pendingTurn.Phase != AiResultPhase.Slow))
            {
                return false;
            }

            _pendingTurn.ParsedResult = null;
            _pendingTurn.ResponseJson = string.Empty;
            _pendingTurn.FromCache = false;
            if (_pendingTurn.CardState == null)
            {
                _pendingTurn.CardState = new AiCardInteractionState();
            }
            else
            {
                _pendingTurn.CardState.Reset();
            }

            if (result == null)
            {
                _pendingTurn.Phase = AiResultPhase.Failed;
                return true;
            }

            switch (result.Kind)
            {
                case AiAnswerOutcomeKind.Offline:
                    _pendingTurn.Phase = AiResultPhase.Offline;
                    return true;
                case AiAnswerOutcomeKind.Quota:
                    _pendingTurn.Phase = AiResultPhase.Quota;
                    return true;
                case AiAnswerOutcomeKind.Failed:
                    _pendingTurn.Phase = AiResultPhase.Failed;
                    return true;
                case AiAnswerOutcomeKind.Ok:
                    AiAnswerParsedResult parsed = AiAnswerResultParser.Parse(result.ResponseJson);
                    if (!parsed.IsSuccess)
                    {
                        _pendingTurn.Phase = AiResultPhase.Failed;
                        return true;
                    }

                    _pendingTurn.ParsedResult = parsed;
                    _pendingTurn.ResponseJson = result.ResponseJson ?? string.Empty;
                    _pendingTurn.FromCache = isFromCache || result.FromCache;
                    _pendingTurn.Phase = AiResultPhase.Ready;
                    _turns.Add(_pendingTurn);
                    _pendingTurn = null;
                    return true;
                default:
                    _pendingTurn.Phase = AiResultPhase.Failed;
                    return true;
            }
        }

        public bool LoadCachedRecord(AiAnswerRecord record)
        {
            if (record == null)
            {
                return false;
            }

            AiActionKind actionKind;
            if (!TryParseActionKey(record.Action, out actionKind))
            {
                return false;
            }

            AiAnswerParsedResult parsed = AiAnswerResultParser.Parse(record.ResponseJson);
            if (!parsed.IsSuccess)
            {
                return false;
            }

            ResetResultState();
            if (record.PageNumber > 0)
            {
                _entryMode = AiScopeEntryMode.Page;
                _selectedPageNumber = record.PageNumber;
                _highlightedPageNumber = record.PageNumber;
            }
            else
            {
                _entryMode = HasPages ? AiScopeEntryMode.Whole : AiScopeEntryMode.Unpaginatable;
                _selectedPageNumber = 0;
            }

            _inputValidationMessage = string.Empty;
            string normalizedVariant = AiFollowUpVariants.NormalizeVariant(record.Variant);
            var loadedTurn = new AiSessionTurn
            {
                TurnIndex = 1,
                Kind = actionKind == AiActionKind.FreeAsk ? AiTurnKind.FreeAsk : AiTurnKind.Action,
                Action = actionKind,
                Variant = normalizedVariant,
                QuestionText = actionKind == AiActionKind.FreeAsk ? FreeAskTitle : string.Empty,
                FollowUpSource = string.Empty,
                Phase = AiResultPhase.Ready,
                ResponseJson = record.ResponseJson ?? string.Empty,
                ParsedResult = parsed,
                FromCache = true,
                CardState = new AiCardInteractionState()
            };
            _turns.Add(loadedTurn);
            _state = AiPanelState.Result;
            _resumeState = AiPanelState.Actions;
            return true;
        }

        public bool BeginFollowUp(string variant)
        {
            if (_state != AiPanelState.Result
                || _pendingTurn != null
                || _turns.Count == 0
                || IsTurnLimitReached)
            {
                return false;
            }

            AiSessionTurn latest = _turns[_turns.Count - 1];
            if (latest == null
                || latest.Phase != AiResultPhase.Ready
                || latest.ParsedResult == null
                || !latest.ParsedResult.IsSuccess)
            {
                return false;
            }

            string normalizedVariant = AiFollowUpVariants.NormalizeVariant(variant);
            string label = AiFollowUpVariants.GetLabel(normalizedVariant);
            string questionLabel = !string.IsNullOrEmpty(label) ? label : normalizedVariant;

            _activeContext = AiAnswerResultParser.BuildFollowUpContextSummary(latest.ParsedResult, 2000);
            _inputValidationMessage = string.Empty;
            _pendingTurn = new AiSessionTurn
            {
                TurnIndex = _turns.Count + 1,
                Kind = latest.Action == AiActionKind.FreeAsk ? AiTurnKind.FreeAsk : AiTurnKind.Action,
                Action = latest.Action,
                Variant = normalizedVariant,
                QuestionText = questionLabel,
                FollowUpSource = "preset",
                Phase = AiResultPhase.Loading,
                CardState = new AiCardInteractionState()
            };
            return true;
        }

        public bool RetryCurrentAsk()
        {
            if (_state != AiPanelState.Result
                || _pendingTurn == null
                || (_pendingTurn.Phase != AiResultPhase.Offline && _pendingTurn.Phase != AiResultPhase.Failed))
            {
                return false;
            }

            _inputValidationMessage = string.Empty;
            _pendingTurn.ParsedResult = null;
            _pendingTurn.ResponseJson = string.Empty;
            _pendingTurn.FromCache = false;
            if (_pendingTurn.CardState == null)
            {
                _pendingTurn.CardState = new AiCardInteractionState();
            }
            else
            {
                _pendingTurn.CardState.Reset();
            }

            _pendingTurn.Phase = AiResultPhase.Loading;
            return true;
        }

        public bool SetResultFromCache(bool isFromCache)
        {
            if (_state != AiPanelState.Result || _pendingTurn != null || _turns.Count == 0)
            {
                return false;
            }

            AiSessionTurn latest = _turns[_turns.Count - 1];
            if (latest == null || latest.Phase != AiResultPhase.Ready)
            {
                return false;
            }

            latest.FromCache = isFromCache;
            return true;
        }

        public bool ToggleHintStep2()
        {
            if (_pendingTurn != null || _turns.Count == 0)
            {
                return false;
            }

            return ToggleHintStep2(_turns[_turns.Count - 1].TurnIndex);
        }

        public bool ToggleHintStep2(int turnIndex)
        {
            AiSessionTurn turn = FindReadyTurn(turnIndex);
            if (turn == null || turn.ParsedResult.Kind != AiParsedResultKind.Hint)
            {
                return false;
            }

            if (turn.CardState == null)
            {
                turn.CardState = new AiCardInteractionState();
            }

            turn.CardState.HintStep2Expanded = !turn.CardState.HintStep2Expanded;
            turn.CardState.BumpVersion();
            return true;
        }

        public bool ToggleHintStep3()
        {
            if (_pendingTurn != null || _turns.Count == 0)
            {
                return false;
            }

            return ToggleHintStep3(_turns[_turns.Count - 1].TurnIndex);
        }

        public bool ToggleHintStep3(int turnIndex)
        {
            AiSessionTurn turn = FindReadyTurn(turnIndex);
            if (turn == null || turn.ParsedResult.Kind != AiParsedResultKind.Hint)
            {
                return false;
            }

            if (turn.CardState == null)
            {
                turn.CardState = new AiCardInteractionState();
            }

            turn.CardState.HintStep3Expanded = !turn.CardState.HintStep3Expanded;
            turn.CardState.BumpVersion();
            return true;
        }

        public bool SelectQuizOption(int optionIndex)
        {
            if (_pendingTurn != null || _turns.Count == 0)
            {
                return false;
            }

            return SelectQuizOption(_turns[_turns.Count - 1].TurnIndex, optionIndex);
        }

        public bool SelectQuizOption(int turnIndex, int optionIndex)
        {
            AiSessionTurn turn = FindReadyTurn(turnIndex);
            if (turn == null
                || turn.ParsedResult.Kind != AiParsedResultKind.Quiz
                || turn.ParsedResult.Questions.Count == 0)
            {
                return false;
            }

            if (turn.CardState == null)
            {
                turn.CardState = new AiCardInteractionState();
            }

            AiCardInteractionState cardState = turn.CardState;
            if (cardState.QuizSelectedOptionIndex >= 0)
            {
                return false;
            }

            if (cardState.QuizQuestionIndex < 0 || cardState.QuizQuestionIndex >= turn.ParsedResult.Questions.Count)
            {
                return false;
            }

            AiQuizQuestion q = turn.ParsedResult.Questions[cardState.QuizQuestionIndex];
            if (optionIndex < 0 || optionIndex >= q.Options.Count)
            {
                return false;
            }

            cardState.QuizSelectedOptionIndex = optionIndex;
            if (optionIndex == q.AnswerIndex)
            {
                cardState.QuizCorrectCount++;
            }

            cardState.BumpVersion();
            return true;
        }

        public bool AdvanceQuizNextQuestion()
        {
            if (_pendingTurn != null || _turns.Count == 0)
            {
                return false;
            }

            return AdvanceQuizNextQuestion(_turns[_turns.Count - 1].TurnIndex);
        }

        public bool AdvanceQuizNextQuestion(int turnIndex)
        {
            AiSessionTurn turn = FindReadyTurn(turnIndex);
            if (turn == null || turn.ParsedResult.Kind != AiParsedResultKind.Quiz)
            {
                return false;
            }

            if (turn.CardState == null)
            {
                turn.CardState = new AiCardInteractionState();
            }

            AiCardInteractionState cardState = turn.CardState;
            if (cardState.QuizSelectedOptionIndex < 0
                || cardState.QuizQuestionIndex + 1 >= turn.ParsedResult.Questions.Count)
            {
                return false;
            }

            cardState.QuizQuestionIndex++;
            cardState.QuizSelectedOptionIndex = -1;
            cardState.BumpVersion();
            return true;
        }

        public bool BackToActions()
        {
            if (_state != AiPanelState.Result)
            {
                return false;
            }

            ResetResultState();
            _draftText = string.Empty;
            _inputValidationMessage = string.Empty;
            _state = AiPanelState.Actions;
            _resumeState = AiPanelState.Actions;
            return true;
        }

        public void Collapse()
        {
            if (_state == AiPanelState.Closed)
            {
                return;
            }

            _inputValidationMessage = string.Empty;

            if (_state == AiPanelState.Loading)
            {
                _loadedForCurrentFile = false;
                _draftText = string.Empty;
                ResetResultState();
                _resumeState = AiPanelState.Closed;
                _state = AiPanelState.Closed;
                return;
            }

            if (_state == AiPanelState.PickPage)
            {
                _resumeState = AiPanelState.PickPage;
            }
            else if (_state == AiPanelState.Result)
            {
                if (_pendingTurn != null && (_pendingTurn.Phase == AiResultPhase.Loading || _pendingTurn.Phase == AiResultPhase.Slow))
                {
                    if (_turns.Count > 0)
                    {
                        _pendingTurn = null;
                        _resumeState = AiPanelState.Result;
                    }
                    else
                    {
                        ResetResultState();
                        _resumeState = AiPanelState.Actions;
                    }
                }
                else
                {
                    // Result 态挂起当前会话：保留文件、范围、多轮列表、结果与输入草稿
                    _resumeState = AiPanelState.Result;
                }
            }
            else
            {
                _resumeState = AiPanelState.Actions;
            }

            _state = AiPanelState.Closed;
        }

        public IReadOnlyList<AiActionButtonSpec> GetActionButtons()
        {
            return ComputeActionButtons(HasPages, _entryMode, _selectedPageNumber);
        }

        public IReadOnlyList<AiPageRowDisplay> GetPageRows()
        {
            var result = new List<AiPageRowDisplay>(_pages.Count);
            for (int i = 0; i < _pages.Count; i++)
            {
                result.Add(FormatPageRow(_pages[i], _highlightedPageNumber));
            }

            return result;
        }

        public AiPanelViewSnapshot ExportSnapshot()
        {
            var turnsCopy = new List<AiSessionTurn>(_turns.Count);
            for (int i = 0; i < _turns.Count; i++)
            {
                if (_turns[i] != null)
                {
                    turnsCopy.Add(_turns[i].CloneForSnapshot());
                }
            }

            return new AiPanelViewSnapshot
            {
                State = _state,
                ResumeState = _resumeState,
                CurrentFilePath = _currentFilePath,
                CurrentSubject = _currentSubject,
                LoadedForCurrentFile = _loadedForCurrentFile,
                Pages = new List<CoursePage>(_pages),
                EntryMode = _entryMode,
                SelectedPageNumber = _selectedPageNumber,
                HighlightedPageNumber = _highlightedPageNumber,
                SelectedAction = SelectedAction,
                ResultPhase = ResultPhase,
                ActiveVariant = ActiveVariant,
                ActiveContext = _activeContext,
                CurrentResponseJson = CurrentResponseJson,
                IsResultFromCache = IsResultFromCache,
                HintStep2Expanded = HintStep2Expanded,
                HintStep3Expanded = HintStep3Expanded,
                QuizQuestionIndex = QuizQuestionIndex,
                QuizSelectedOptionIndex = QuizSelectedOptionIndex,
                QuizCorrectCount = QuizCorrectCount,
                DraftText = _draftText,
                CurrentFreeAskQuestion = CurrentFreeAskQuestion,
                TurnIndex = TurnIndex,
                HasStartedTurnInSession = _turns.Count > 0 || _pendingTurn != null,
                InputValidationMessage = _inputValidationMessage,
                Turns = turnsCopy,
                PendingTurn = _pendingTurn != null ? _pendingTurn.CloneForSnapshot() : null
            }.Clone();
        }

        public void RestoreSnapshot(AiPanelViewSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return;
            }

            AiPanelViewSnapshot cloned = snapshot.Clone();
            _currentFilePath = cloned.CurrentFilePath ?? string.Empty;
            _currentSubject = cloned.CurrentSubject ?? string.Empty;
            _loadedForCurrentFile = cloned.LoadedForCurrentFile;
            _pages.Clear();
            if (cloned.Pages != null)
            {
                _pages.AddRange(cloned.Pages);
            }

            _entryMode = cloned.EntryMode;
            _selectedPageNumber = cloned.SelectedPageNumber;
            _highlightedPageNumber = cloned.HighlightedPageNumber;
            _resumeState = cloned.ResumeState;
            _state = cloned.State;
            _activeContext = cloned.ActiveContext ?? string.Empty;
            _draftText = cloned.DraftText ?? string.Empty;
            _inputValidationMessage = cloned.InputValidationMessage ?? string.Empty;
            _turns.Clear();
            _pendingTurn = null;

            if (_state == AiPanelState.Loading)
            {
                _state = AiPanelState.Closed;
                _resumeState = AiPanelState.Closed;
                _loadedForCurrentFile = false;
                ResetResultState();
                return;
            }

            if (_state == AiPanelState.Result)
            {
                if (cloned.Turns != null && (cloned.Turns.Count > 0 || cloned.PendingTurn != null))
                {
                    for (int i = 0; i < cloned.Turns.Count && _turns.Count < MaxSessionTurns; i++)
                    {
                        AiSessionTurn t = cloned.Turns[i];
                        if (t == null || string.IsNullOrEmpty(t.ResponseJson))
                        {
                            continue;
                        }

                        AiAnswerParsedResult reparsed = AiAnswerResultParser.Parse(t.ResponseJson);
                        if (!reparsed.IsSuccess)
                        {
                            continue;
                        }

                        t.ParsedResult = reparsed;
                        t.Phase = AiResultPhase.Ready;
                        if (t.CardState == null)
                        {
                            t.CardState = new AiCardInteractionState();
                        }

                        if (reparsed.Kind == AiParsedResultKind.Quiz && reparsed.Questions.Count > 0)
                        {
                            t.CardState.QuizQuestionIndex = Math.Max(0, Math.Min(reparsed.Questions.Count - 1, t.CardState.QuizQuestionIndex));
                        }

                        _turns.Add(t);
                    }

                    if (cloned.PendingTurn != null)
                    {
                        AiResultPhase p = cloned.PendingTurn.Phase;
                        if (p == AiResultPhase.Offline || p == AiResultPhase.Quota || p == AiResultPhase.Failed)
                        {
                            _pendingTurn = cloned.PendingTurn;
                            _pendingTurn.ParsedResult = null;
                        }
                    }

                    if (_turns.Count == 0 && _pendingTurn == null)
                    {
                        ResetResultState();
                        _state = AiPanelState.Actions;
                        _resumeState = AiPanelState.Actions;
                    }

                    return;
                }

                // 兼容仅填充旧单卡字段的快照
                if (cloned.SelectedAction.HasValue)
                {
                    var cardState = new AiCardInteractionState
                    {
                        HintStep2Expanded = cloned.HintStep2Expanded,
                        HintStep3Expanded = cloned.HintStep3Expanded,
                        QuizQuestionIndex = cloned.QuizQuestionIndex,
                        QuizSelectedOptionIndex = cloned.QuizSelectedOptionIndex,
                        QuizCorrectCount = cloned.QuizCorrectCount
                    };

                    if (cloned.ResultPhase == AiResultPhase.Ready && !string.IsNullOrEmpty(cloned.CurrentResponseJson))
                    {
                        AiAnswerParsedResult reparsed = AiAnswerResultParser.Parse(cloned.CurrentResponseJson);
                        if (reparsed.IsSuccess)
                        {
                            if (reparsed.Kind == AiParsedResultKind.Quiz && reparsed.Questions.Count > 0)
                            {
                                cardState.QuizQuestionIndex = Math.Max(0, Math.Min(reparsed.Questions.Count - 1, cardState.QuizQuestionIndex));
                            }

                            _turns.Add(new AiSessionTurn
                            {
                                TurnIndex = Math.Max(1, cloned.TurnIndex),
                                Kind = cloned.SelectedAction.Value == AiActionKind.FreeAsk ? AiTurnKind.FreeAsk : AiTurnKind.Action,
                                Action = cloned.SelectedAction.Value,
                                Variant = cloned.ActiveVariant ?? string.Empty,
                                QuestionText = cloned.SelectedAction.Value == AiActionKind.FreeAsk ? (cloned.CurrentFreeAskQuestion ?? string.Empty) : string.Empty,
                                FollowUpSource = cloned.SelectedAction.Value == AiActionKind.FreeAsk ? "typed" : string.Empty,
                                Phase = AiResultPhase.Ready,
                                ResponseJson = cloned.CurrentResponseJson ?? string.Empty,
                                ParsedResult = reparsed,
                                FromCache = cloned.IsResultFromCache,
                                CardState = cardState
                            });
                        }
                        else
                        {
                            _pendingTurn = new AiSessionTurn
                            {
                                TurnIndex = Math.Max(1, cloned.TurnIndex),
                                Kind = cloned.SelectedAction.Value == AiActionKind.FreeAsk ? AiTurnKind.FreeAsk : AiTurnKind.Action,
                                Action = cloned.SelectedAction.Value,
                                Variant = cloned.ActiveVariant ?? string.Empty,
                                QuestionText = cloned.SelectedAction.Value == AiActionKind.FreeAsk ? (cloned.CurrentFreeAskQuestion ?? string.Empty) : string.Empty,
                                Phase = AiResultPhase.Failed,
                                FromCache = false,
                                CardState = new AiCardInteractionState()
                            };
                        }
                    }
                    else if (cloned.ResultPhase == AiResultPhase.Offline
                        || cloned.ResultPhase == AiResultPhase.Quota
                        || cloned.ResultPhase == AiResultPhase.Failed)
                    {
                        _pendingTurn = new AiSessionTurn
                        {
                            TurnIndex = Math.Max(1, cloned.TurnIndex),
                            Kind = cloned.SelectedAction.Value == AiActionKind.FreeAsk ? AiTurnKind.FreeAsk : AiTurnKind.Action,
                            Action = cloned.SelectedAction.Value,
                            Variant = cloned.ActiveVariant ?? string.Empty,
                            QuestionText = cloned.SelectedAction.Value == AiActionKind.FreeAsk ? (cloned.CurrentFreeAskQuestion ?? string.Empty) : string.Empty,
                            Phase = cloned.ResultPhase,
                            CardState = cardState
                        };
                    }
                    else
                    {
                        ResetResultState();
                        _state = AiPanelState.Actions;
                        _resumeState = AiPanelState.Actions;
                    }
                }
                else
                {
                    ResetResultState();
                    _state = AiPanelState.Actions;
                    _resumeState = AiPanelState.Actions;
                }
            }
        }

        public static IReadOnlyList<AiActionButtonSpec> ComputeActionButtons(
            bool hasPages,
            AiScopeEntryMode entryMode,
            int selectedPageNumber)
        {
            var specs = new List<AiActionButtonSpec>(4);
            for (int i = 0; i < OrderedActions.Length; i++)
            {
                AiActionKind kind = OrderedActions[i];
                bool enabled;
                string badgeText;

                if (!hasPages || entryMode == AiScopeEntryMode.Unpaginatable)
                {
                    enabled = true;
                    badgeText = BadgeWholeText;
                }
                else if (entryMode == AiScopeEntryMode.Whole)
                {
                    bool wholeOnlyAction = kind == AiActionKind.Explain || kind == AiActionKind.KeyPoints;
                    enabled = wholeOnlyAction;
                    badgeText = wholeOnlyAction ? BadgeWholeText : BadgePickPageFirstText;
                }
                else if (entryMode == AiScopeEntryMode.Page && selectedPageNumber > 0)
                {
                    enabled = true;
                    badgeText = (kind == AiActionKind.Explain || kind == AiActionKind.KeyPoints)
                        ? BadgeWholeText
                        : FormatPageBadgeText(selectedPageNumber);
                }
                else
                {
                    enabled = false;
                    badgeText = (kind == AiActionKind.Explain || kind == AiActionKind.KeyPoints)
                        ? BadgeWholeText
                        : BadgePickPageFirstText;
                }

                specs.Add(new AiActionButtonSpec(
                    kind,
                    GetActionTitle(kind),
                    GetActionSubtitle(kind),
                    GetActionIconChar(kind),
                    enabled,
                    badgeText));
            }

            return specs;
        }

        public static AiPageRowDisplay FormatPageRow(CoursePage page, int highlightedPageNumber)
        {
            if (page == null)
            {
                return new AiPageRowDisplay(0, EmptyPageHintText, true, false);
            }

            bool isSelected = highlightedPageNumber > 0 && page.PageNumber == highlightedPageNumber;
            if (string.IsNullOrWhiteSpace(page.Text))
            {
                return new AiPageRowDisplay(page.PageNumber, EmptyPageHintText, true, isSelected);
            }

            string line = !string.IsNullOrWhiteSpace(page.FirstLine)
                ? page.FirstLine.Trim()
                : ExtractFallbackFirstLine(page.Text);
            if (string.IsNullOrWhiteSpace(line))
            {
                return new AiPageRowDisplay(page.PageNumber, EmptyPageHintText, true, isSelected);
            }

            return new AiPageRowDisplay(page.PageNumber, line, false, isSelected);
        }

        public static string FormatInputPlaceholderPageText(int pageNumber)
        {
            return string.Format(CultureInfo.InvariantCulture, "关于第 {0} 页，输入你想问的问题…", Math.Max(1, pageNumber));
        }

        public static string FormatAskingPageScopeText(int pageNumber)
        {
            return string.Format(CultureInfo.InvariantCulture, "正在问第 {0} 页", Math.Max(1, pageNumber));
        }

        public static string FormatPageBadgeText(int pageNumber)
        {
            return string.Format(CultureInfo.InvariantCulture, "第 {0} 页", Math.Max(1, pageNumber));
        }

        public static string FormatSelectedBarText(string fileName)
        {
            string display = SlideDisplayHelper.FormatDisplayName(fileName);
            if (string.IsNullOrWhiteSpace(display))
            {
                return "已选：《课件》";
            }

            string stem = Path.GetFileNameWithoutExtension(display);
            string label = string.IsNullOrWhiteSpace(stem) ? display : stem;
            return "已选：《" + label + "》";
        }

        public static string FormatResultHeaderTitle(AiActionKind action, AiScopeEntryMode entryMode, int pageNumber)
        {
            string scope = ResolveActionEffectiveScopeLabel(action, entryMode, pageNumber);
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} · {1}",
                GetActionTitle(action),
                scope);
        }

        public static string FormatQuizSummary(int totalCount, int correctCount)
        {
            int safeTotal = Math.Max(1, totalCount);
            int safeCorrect = Math.Max(0, Math.Min(safeTotal, correctCount));
            return string.Format(
                CultureInfo.InvariantCulture,
                "这一组 {0} 题，答对 {1} 题",
                safeTotal,
                safeCorrect);
        }

        public static string FormatPlaceholderResult(AiActionKind action, AiScopeEntryMode entryMode, int pageNumber)
        {
            string scope = ResolveActionEffectiveScopeLabel(action, entryMode, pageNumber);
            return string.Format(
                CultureInfo.InvariantCulture,
                "（占位）已点：{0} · {1}",
                GetActionTitle(action),
                scope);
        }

        public static bool TryParseActionKey(string actionKey, out AiActionKind kind)
        {
            kind = AiActionKind.Explain;
            if (string.IsNullOrWhiteSpace(actionKey))
            {
                return false;
            }

            switch (actionKey.Trim().ToLowerInvariant())
            {
                case "explain":
                    kind = AiActionKind.Explain;
                    return true;
                case "hint":
                    kind = AiActionKind.Hint;
                    return true;
                case "quiz":
                    kind = AiActionKind.Quiz;
                    return true;
                case "keypoints":
                    kind = AiActionKind.KeyPoints;
                    return true;
                case "freeask":
                    kind = AiActionKind.FreeAsk;
                    return true;
                default:
                    return false;
            }
        }

        public static string GetActionTitle(AiActionKind kind)
        {
            switch (kind)
            {
                case AiActionKind.Explain:
                    return ExplainTitle;
                case AiActionKind.Hint:
                    return HintTitle;
                case AiActionKind.Quiz:
                    return QuizTitle;
                case AiActionKind.KeyPoints:
                    return KeyPointsTitle;
                case AiActionKind.FreeAsk:
                    return FreeAskTitle;
                default:
                    return string.Empty;
            }
        }

        public static string GetActionSubtitle(AiActionKind kind)
        {
            switch (kind)
            {
                case AiActionKind.Explain:
                    return ExplainSubtitle;
                case AiActionKind.Hint:
                    return HintSubtitle;
                case AiActionKind.Quiz:
                    return QuizSubtitle;
                case AiActionKind.KeyPoints:
                    return KeyPointsSubtitle;
                case AiActionKind.FreeAsk:
                    return FreeAskSubtitle;
                default:
                    return string.Empty;
            }
        }

        public static string GetActionIconChar(AiActionKind kind)
        {
            switch (kind)
            {
                case AiActionKind.Explain:
                    return ExplainIconChar;
                case AiActionKind.Hint:
                    return HintIconChar;
                case AiActionKind.Quiz:
                    return QuizIconChar;
                case AiActionKind.KeyPoints:
                    return KeyPointsIconChar;
                case AiActionKind.FreeAsk:
                    return FreeAskIconChar;
                default:
                    return string.Empty;
            }
        }

        private AiSessionTurn FindReadyTurn(int turnIndex)
        {
            if (_state != AiPanelState.Result)
            {
                return null;
            }

            for (int i = 0; i < _turns.Count; i++)
            {
                AiSessionTurn turn = _turns[i];
                if (turn != null
                    && turn.TurnIndex == turnIndex
                    && turn.Phase == AiResultPhase.Ready
                    && turn.ParsedResult != null
                    && turn.ParsedResult.IsSuccess)
                {
                    return turn;
                }
            }

            return null;
        }

        private bool CanResumeSuspendedResult()
        {
            if (_turns.Count > 0)
            {
                return true;
            }

            if (_pendingTurn == null)
            {
                return false;
            }

            if (_pendingTurn.Phase == AiResultPhase.Ready)
            {
                return _pendingTurn.ParsedResult != null && _pendingTurn.ParsedResult.IsSuccess;
            }

            return _pendingTurn.Phase == AiResultPhase.Offline
                || _pendingTurn.Phase == AiResultPhase.Quota
                || _pendingTurn.Phase == AiResultPhase.Failed;
        }

        private void ResetResultState()
        {
            _turns.Clear();
            _pendingTurn = null;
            _activeContext = string.Empty;
        }

        private static string ResolveActionEffectiveScopeLabel(AiActionKind action, AiScopeEntryMode entryMode, int pageNumber)
        {
            if (entryMode == AiScopeEntryMode.Page
                && pageNumber > 0
                && (action == AiActionKind.Hint || action == AiActionKind.Quiz || action == AiActionKind.FreeAsk))
            {
                return FormatPageBadgeText(pageNumber);
            }

            return BadgeWholeText;
        }

        private static string ExtractFallbackFirstLine(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (!string.IsNullOrEmpty(trimmed))
                {
                    return trimmed.Length > 60 ? trimmed.Substring(0, 60) : trimmed;
                }
            }

            return string.Empty;
        }

        private static string NormalizePath(string filePath)
        {
            return string.IsNullOrWhiteSpace(filePath) ? string.Empty : filePath.Trim();
        }
    }

    internal struct AiLayoutRect
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;

        public AiLayoutRect(int x, int y, int width, int height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public int Left { get { return X; } }
        public int Top { get { return Y; } }
        public int Right { get { return X + Width; } }
        public int Bottom { get { return Y + Height; } }
    }

    internal struct AiFollowUpBarLayoutMetrics
    {
        public int DividerHeight;
        public int TotalHeight;
        public bool ShowPrefixLabel;
        public AiLayoutRect PrefixRect;
        public AiLayoutRect[] PillRects;
    }

    internal static class AiPanelLayoutHelper
    {
        public const float PanelHeightRatio = 0.52f;
        public const int PageRowMinHeightLogical = 72;
        public const int ActionCardMinHeightLogical = 88;
        public const int ActionGridGapLogical = 14;
        public const int PanelPadXLogical = 30;
        public const int ScopeRowHeightLogical = 50;
        public const int FollowUpBarHeightLogical = 62;
        public const int FollowUpPillMinHeightLogical = 48;
        public const int QuizOptionMinHeightLogical = 64;
        public const int HintToggleMinHeightLogical = 48;
        public const int StatusButtonMinHeightLogical = 48;
        public const int StreamBlockGapLogical = 16;
        public const int AskBadgeSizeLogical = 26;
        public const int AskStripMaxLines = 2;

        public const float FileTitleFontSizePt = 20F;
        public const float CollapseButtonFontSizePt = 17F;
        public const float ScopeTextFontSizePt = 19F;
        public const float ScopeButtonFontSizePt = 18F;
        public const float PageNumberFontSizePt = 22F;
        public const float PageLineFontSizePt = 20F;
        public const float ActionTitleFontSizePt = 22F;
        public const float ActionSubtitleFontSizePt = 17F;
        public const float ActionBadgeFontSizePt = 14F;
        public const float BackButtonFontSizePt = 19F;
        public const float LoadingFontSizePt = 20F;

        public const float ResultTitleFontSizePt = 21F;
        public const float ResultBodyFontSizePt = 20.5F;
        public const float ResultSubHeadingFontSizePt = 20F;
        public const float QuizStemFontSizePt = 21F;
        public const float QuizOptionFontSizePt = 20F;
        public const float QuizProgressFontSizePt = 17F;
        public const float CacheBadgeFontSizePt = 14F;
        public const float StatusMessageFontSizePt = 20.5F;
        public const float StatusButtonFontSizePt = 20F;
        public const float FollowUpPrefixFontSizePt = 16F;
        public const float FollowUpPillFontSizePt = 20F;
        public const float AskStripTextFontSizePt = 20F;
        public const float AskStripSourceFontSizePt = 14F;
        public const float AskBadgeFontSizePt = 14F;

        public static int ComputeStreamBlockGap(float scale, float uiScaleFactor)
        {
            return Math.Max(1, ScalePx(scale, uiScaleFactor, StreamBlockGapLogical));
        }

        public static int ComputeAskBadgeSize(float scale, float uiScaleFactor)
        {
            return Math.Max(16, ScalePx(scale, uiScaleFactor, AskBadgeSizeLogical));
        }

        public static int ScalePx(float scale, float uiScaleFactor, int logicalPx)
        {
            int scaledByUi = FontFamilyResolver.ScaleLogicalPx(logicalPx, uiScaleFactor);
            return (int)Math.Round(scaledByUi * Math.Max(1.0f, scale));
        }

        public static AiLayoutRect ComputePanelBounds(int hostWidth, int hostHeight,
            double ratio = PanelHeightRatio, int minimumHeight = 160, bool expanded = false)
        {
            int width = Math.Max(0, hostWidth);
            int height = Math.Max(0, hostHeight);
            int requested = expanded ? height : (int)Math.Round(height * Math.Max(0, Math.Min(1, ratio)));
            int panelH = Math.Min(height, Math.Max(minimumHeight, requested));
            return new AiLayoutRect(0, height - panelH, width, panelH);
        }

        public static int PageStep(int viewportHeight)
        {
            return Math.Max(1, (int)Math.Round(viewportHeight * 0.9));
        }

        public static int ComputePageRowHeight(float scale, float uiScaleFactor)
        {
            return Math.Max(1, ScalePx(scale, uiScaleFactor, PageRowMinHeightLogical));
        }

        public static int ComputeQuizOptionMinHeight(float scale, float uiScaleFactor)
        {
            return Math.Max(1, ScalePx(scale, uiScaleFactor, QuizOptionMinHeightLogical));
        }

        public static int ComputeFollowUpPillMinHeight(float scale, float uiScaleFactor)
        {
            return Math.Max(1, ScalePx(scale, uiScaleFactor, FollowUpPillMinHeightLogical));
        }

        public static AiFollowUpBarLayoutMetrics ComputeFollowUpBarLayout(
            int clientWidth,
            float scale,
            float uiScaleFactor,
            int prefixWidth,
            int prefixHeight,
            int[] pillWidths,
            int[] pillHeights)
        {
            int safeW = clientWidth > 0 ? clientWidth : ScalePx(scale, uiScaleFactor, 1200);
            int padX = ScalePx(scale, uiScaleFactor, PanelPadXLogical);
            int padY = ScalePx(scale, uiScaleFactor, 6);
            int gap = ScalePx(scale, uiScaleFactor, 12);
            int dividerH = Math.Max(1, DpiHelper.Scale(scale, 1));
            int minPillH = ComputeFollowUpPillMinHeight(scale, uiScaleFactor);

            int count = pillWidths != null ? pillWidths.Length : 0;
            int maxPillH = minPillH;
            int pillsTotalW = 0;
            for (int i = 0; i < count; i++)
            {
                int w = Math.Max(40, pillWidths[i]);
                int h = pillHeights != null && i < pillHeights.Length
                    ? Math.Max(minPillH, pillHeights[i])
                    : minPillH;
                pillsTotalW += w;
                if (i > 0)
                {
                    pillsTotalW += gap;
                }

                if (h > maxPillH)
                {
                    maxPillH = h;
                }
            }

            int minBarH = ScalePx(scale, uiScaleFactor, FollowUpBarHeightLogical);
            int contentH = Math.Max(minBarH - dividerH, maxPillH + padY * 2);
            int totalH = dividerH + contentH;

            int availW = Math.Max(120, safeW - padX * 2);
            bool showPrefix = prefixWidth > 0 && (prefixWidth + gap + pillsTotalW <= availW);
            int cursorX = padX;

            AiLayoutRect prefixRect = default(AiLayoutRect);
            if (showPrefix)
            {
                int pH = Math.Max(16, prefixHeight);
                int pY = dividerH + Math.Max(0, (contentH - pH) / 2);
                prefixRect = new AiLayoutRect(cursorX, pY, prefixWidth, pH);
                cursorX += prefixWidth + gap;
            }
            else if (pillsTotalW > availW)
            {
                gap = ScalePx(scale, uiScaleFactor, 8);
                int maxRowW = Math.Max(120, safeW - ScalePx(scale, uiScaleFactor, 16));
                int gapTotal = count > 1 ? (count - 1) * gap : 0;
                int totalWithCompactGap = pillsTotalW - (count > 1 ? (count - 1) * ScalePx(scale, uiScaleFactor, 4) : 0);
                if (totalWithCompactGap > maxRowW && count > 0)
                {
                    int availPillsW = Math.Max(count * 40, maxRowW - gapTotal);
                    int minW = Math.Min(ScalePx(scale, uiScaleFactor, 80), availPillsW / count);
                    var adjustedWidths = new int[count];
                    int sumW = 0;
                    for (int i = 0; i < count; i++)
                    {
                        int origW = Math.Max(40, pillWidths[i]);
                        int scaledW = (int)Math.Floor(origW * ((double)availPillsW / Math.Max(1, pillsTotalW - (count > 1 ? (count - 1) * ScalePx(scale, uiScaleFactor, 12) : 0))));
                        adjustedWidths[i] = Math.Max(minW, scaledW);
                        sumW += adjustedWidths[i];
                    }

                    if (sumW > availPillsW && sumW > 0)
                    {
                        int excess = sumW - availPillsW;
                        for (int i = count - 1; i >= 0 && excess > 0; i--)
                        {
                            int canTrim = Math.Max(0, adjustedWidths[i] - 40);
                            int trim = Math.Min(canTrim, excess);
                            adjustedWidths[i] -= trim;
                            excess -= trim;
                        }
                    }

                    var clampedRects = new AiLayoutRect[count];
                    int x = Math.Max(4, (safeW - (availPillsW + gapTotal)) / 2);
                    for (int i = 0; i < count; i++)
                    {
                        int h = pillHeights != null && i < pillHeights.Length
                            ? Math.Max(minPillH, pillHeights[i])
                            : minPillH;
                        int y = dividerH + Math.Max(0, (contentH - h) / 2);
                        clampedRects[i] = new AiLayoutRect(x, y, adjustedWidths[i], h);
                        x += adjustedWidths[i] + gap;
                    }

                    return new AiFollowUpBarLayoutMetrics
                    {
                        DividerHeight = dividerH,
                        TotalHeight = totalH,
                        ShowPrefixLabel = false,
                        PrefixRect = prefixRect,
                        PillRects = clampedRects
                    };
                }

                padX = Math.Max(8, (safeW - totalWithCompactGap) / 2);
                cursorX = padX;
            }

            var rects = new AiLayoutRect[count];
            for (int i = 0; i < count; i++)
            {
                int w = Math.Max(40, pillWidths[i]);
                int h = pillHeights != null && i < pillHeights.Length
                    ? Math.Max(minPillH, pillHeights[i])
                    : minPillH;
                int y = dividerH + Math.Max(0, (contentH - h) / 2);
                rects[i] = new AiLayoutRect(cursorX, y, w, h);
                cursorX += w + gap;
            }

            return new AiFollowUpBarLayoutMetrics
            {
                DividerHeight = dividerH,
                TotalHeight = totalH,
                ShowPrefixLabel = showPrefix,
                PrefixRect = prefixRect,
                PillRects = rects
            };
        }

        public static AiLayoutRect[] ComputeActionGridRects(
            int contentWidth,
            int contentHeight,
            float scale,
            float uiScaleFactor)
        {
            int padX = ScalePx(scale, uiScaleFactor, PanelPadXLogical);
            int padY = ScalePx(scale, uiScaleFactor, 8);
            int gap = ScalePx(scale, uiScaleFactor, ActionGridGapLogical);
            int minCardH = ScalePx(scale, uiScaleFactor, ActionCardMinHeightLogical);

            int safeW = Math.Max(padX * 2 + gap + 120, contentWidth);
            int innerW = safeW - padX * 2;
            int cardW = Math.Max(60, (innerW - gap) / 2);

            int availH = Math.Max(minCardH * 2 + gap, contentHeight - padY * 2);
            int candidateH = (availH - gap) / 2;
            int maxReasonableH = ScalePx(scale, uiScaleFactor, 132);
            int cardH = Math.Max(minCardH, Math.Min(maxReasonableH, candidateH));

            int col0X = padX;
            int col1X = padX + cardW + gap;
            int row0Y = padY;
            int row1Y = padY + cardH + gap;

            return new[]
            {
                new AiLayoutRect(col0X, row0Y, cardW, cardH),
                new AiLayoutRect(col1X, row0Y, cardW, cardH),
                new AiLayoutRect(col0X, row1Y, cardW, cardH),
                new AiLayoutRect(col1X, row1Y, cardW, cardH)
            };
        }
    }
}
