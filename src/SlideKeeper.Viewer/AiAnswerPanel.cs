using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 底部半屏 AI 面板（覆盖主窗口下半部约 52%）：态度条、文件名与大触控收起行、范围行、内容区（加载/选页/四动作/四种结果卡与五状态）及追问标签条。
    /// </summary>
    internal sealed class AiAnswerPanel : Panel
    {
        private readonly AiPanelLogic _logic = new AiPanelLogic();
        private readonly AiPageLoadRunner _loadRunner;
        private readonly AiAnswerLoadRunner _answerLoadRunner;
        private readonly Func<string, List<CoursePage>> _extractPagesFunc;
        private IAiAnswerProvider _answerProvider;
        private readonly Func<string, bool> _hasCachedHistoryProvider;
        private readonly Func<string, int, string, string, AiAnswerRecord> _cachedRecordResolver;
        private Func<AiAnswerRequest, AiAnswerProviderResult, bool> _isResultFromCacheResolver;

        private readonly Timer _slowTimer;
        private int _slowThresholdMs = AiPanelLogic.SlowNetworkThresholdMs;
        private long _slowTimerGeneration;
        private bool? _hasCachedHistoryOverrideForTest;
        private bool _nextAnswerFromCacheForTest;

        private readonly HeaderCollapseControl _headerRow;
        private readonly ScopeHeaderControl _scopeBar;
        private readonly Panel _contentHost;
        private readonly LoadingViewControl _loadingView;
        private readonly AiPageListControl _pageListControl;
        private readonly Panel _actionsScrollPanel;
        private readonly Panel _actionsGridHost;
        private readonly AiActionCardControl[] _actionCards;
        private readonly AiResultViewControl _resultView;
        private readonly AiFollowUpBarControl _followUpBar;
        private readonly AiInputNoticeBarControl _inputNoticeBar;
        private readonly AiInputBarControl _inputBar;
        private bool _syncingInputBar;

        public event EventHandler PanelCollapsed;
        public event EventHandler PanelStateChanged;
        public event EventHandler ViewCachedHistoryRequested;

        public AiAnswerPanel()
            : this(null, null, null, null, null, null, null)
        {
        }

        internal AiAnswerPanel(Func<string> configDirProvider)
            : this(null, null, null, null, null, configDirProvider, null)
        {
        }

        internal AiAnswerPanel(
            AiPageLoadRunner loadRunnerOverride,
            Func<string, List<CoursePage>> extractPagesOverride)
            : this(loadRunnerOverride, extractPagesOverride, null, null, null, null, null)
        {
        }

        internal AiAnswerPanel(
            AiPageLoadRunner loadRunnerOverride,
            Func<string, List<CoursePage>> extractPagesOverride,
            IAiAnswerProvider answerProviderOverride,
            AiAnswerLoadRunner answerLoadRunnerOverride,
            Func<string, bool> hasCachedHistoryProvider)
            : this(
                loadRunnerOverride,
                extractPagesOverride,
                answerProviderOverride,
                answerLoadRunnerOverride,
                hasCachedHistoryProvider,
                null,
                null)
        {
        }

        internal AiAnswerPanel(
            AiPageLoadRunner loadRunnerOverride,
            Func<string, List<CoursePage>> extractPagesOverride,
            IAiAnswerProvider answerProviderOverride,
            AiAnswerLoadRunner answerLoadRunnerOverride,
            Func<string, bool> hasCachedHistoryProvider,
            Func<string> configDirProvider,
            Func<string, int, string, string, AiAnswerRecord> cachedRecordResolver)
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            Func<string> effectiveConfigDirProvider = configDirProvider
                ?? (() => ViewerConfigLoader.ResolveConfigDir(ViewerConfigLoader.DetermineInitialLibraryRoot()));

            _extractPagesFunc = extractPagesOverride ?? CoursewarePageExtractor.ExtractPages;
            _loadRunner = loadRunnerOverride ?? new AiPageLoadRunner();
            _answerProvider = answerProviderOverride
                ?? AiProviderFactory.CreateCachingProvider(effectiveConfigDirProvider);
            _answerLoadRunner = answerLoadRunnerOverride ?? new AiAnswerLoadRunner();
            _hasCachedHistoryProvider = hasCachedHistoryProvider
                ?? (filePath => AiHistoryCacheHelper.HasAnyForFile(effectiveConfigDirProvider(), filePath));
            _cachedRecordResolver = cachedRecordResolver
                ?? ((filePath, pageNumber, actionKey, variant) =>
                    AiHistoryCacheHelper.TryLoadRecordForHistory(
                        effectiveConfigDirProvider(),
                        filePath,
                        pageNumber,
                        actionKey,
                        variant));

            _slowTimer = new Timer
            {
                Interval = _slowThresholdMs
            };
            _slowTimer.Tick += OnSlowTimerTick;

            Visible = false;
            ContextMenuStrip = null;

            _headerRow = new HeaderCollapseControl();
            _headerRow.CollapseClicked += OnHeaderCollapseClicked;

            _scopeBar = new ScopeHeaderControl();
            _scopeBar.ScopeButtonClicked += OnScopeButtonClicked;

            _loadingView = new LoadingViewControl
            {
                Dock = DockStyle.Fill,
                Visible = false
            };

            _pageListControl = new AiPageListControl
            {
                Dock = DockStyle.Fill,
                Visible = false
            };
            _pageListControl.PageSelected += OnPageRowSelected;

            _actionsGridHost = new Panel
            {
                Location = Point.Empty
            };
            _actionsScrollPanel = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Visible = false
            };
            _actionsScrollPanel.Resize += OnActionsScrollResize;
            _actionsScrollPanel.Controls.Add(_actionsGridHost);

            _actionCards = new AiActionCardControl[4];
            for (int i = 0; i < _actionCards.Length; i++)
            {
                var card = new AiActionCardControl();
                card.ActionClicked += OnActionCardClicked;
                _actionCards[i] = card;
                _actionsGridHost.Controls.Add(card);
            }

            _resultView = new AiResultViewControl
            {
                Dock = DockStyle.Fill,
                Visible = false
            };
            _resultView.BackClicked += OnResultBackClicked;
            _resultView.HintStep2ToggleRequested += OnResultHintStep2Toggle;
            _resultView.HintStep3ToggleRequested += OnResultHintStep3Toggle;
            _resultView.QuizOptionSelected += OnResultQuizOptionSelected;
            _resultView.QuizNextRequested += OnResultQuizNextRequested;
            _resultView.SwitchMethodRequested += OnResultSwitchMethodRequested;
            _resultView.RetryRequested += OnResultRetryRequested;
            _resultView.ViewCachedHistoryRequested += OnResultViewCachedHistoryRequested;

            _contentHost = new Panel
            {
                ContextMenuStrip = null
            };
            _contentHost.Resize += OnContentHostResize;
            _contentHost.Controls.Add(_loadingView);
            _contentHost.Controls.Add(_pageListControl);
            _contentHost.Controls.Add(_actionsScrollPanel);
            _contentHost.Controls.Add(_resultView);

            _followUpBar = new AiFollowUpBarControl
            {
                Visible = false
            };
            _followUpBar.FollowUpRequested += OnFollowUpRequested;
            _followUpBar.SuggestedFollowUpRequested += OnSuggestedFollowUpRequested;

            _inputNoticeBar = new AiInputNoticeBarControl
            {
                Visible = false
            };

            _inputBar = new AiInputBarControl
            {
                Visible = false
            };
            _inputBar.SubmitRequested += OnInputBarSubmitRequested;
            _inputBar.DraftTextChanged += OnInputBarDraftTextChanged;

            Controls.Add(_headerRow);
            Controls.Add(_scopeBar);
            Controls.Add(_contentHost);
            Controls.Add(_followUpBar);
            Controls.Add(_inputNoticeBar);
            Controls.Add(_inputBar);

            RefreshTheme();
            SyncFromLogic();
        }

        public AiPanelLogic Logic
        {
            get { return _logic; }
        }

        public bool IsOpen
        {
            get { return Visible && _logic.IsOpen; }
        }

        public bool InputHasFocus
        {
            get { return _inputBar != null && !_inputBar.IsDisposed && _inputBar.InputHasFocus; }
        }

        internal AiPageListControl PageListForTest
        {
            get { return _pageListControl; }
        }

        internal ScopeHeaderControl ScopeBarForTest
        {
            get { return _scopeBar; }
        }

        internal AiActionCardControl[] ActionCardsForTest
        {
            get { return _actionCards; }
        }

        internal AiResultViewControl ResultViewForTest
        {
            get { return _resultView; }
        }

        internal AiFollowUpBarControl FollowUpBarForTest
        {
            get { return _followUpBar; }
        }

        internal AiInputBarControl InputBarForTest
        {
            get { return _inputBar; }
        }

        internal string InputValidationTextForTest
        {
            get { return _inputNoticeBar.MessageText; }
        }

        internal bool IsInputValidationVisibleForTest
        {
            get { return _inputNoticeBar.Visible; }
        }

        internal IAiAnswerProvider AnswerProviderForTest
        {
            get { return _answerProvider; }
        }

        internal int SlowThresholdMsForTest
        {
            get { return _slowThresholdMs; }
            set { _slowThresholdMs = Math.Max(20, value); }
        }

        internal void SetAnswerProviderForTest(IAiAnswerProvider provider)
        {
            _answerProvider = provider ?? new FakeAiAnswerProvider();
        }

        internal void SetHasCachedHistoryForTest(bool? value)
        {
            _hasCachedHistoryOverrideForTest = value;
            if (_logic.State == AiPanelState.Result)
            {
                SyncFromLogic(false);
            }
        }

        internal void SetNextAnswerFromCacheForTest(bool isFromCache)
        {
            _nextAnswerFromCacheForTest = isFromCache;
        }

        internal void SetResultFromCacheResolver(Func<AiAnswerRequest, AiAnswerProviderResult, bool> resolver)
        {
            _isResultFromCacheResolver = resolver;
        }

        internal void SetResultFromCacheForTest(bool isFromCache)
        {
            if (_logic.SetResultFromCache(isFromCache))
            {
                SyncFromLogic(false);
                RaiseStateChanged();
            }
        }

        internal void SyncUiFromLogicForTest()
        {
            SyncFromLogic(false);
        }

        public void OpenForSlide(SlideItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.FullPath))
            {
                return;
            }

            CancelPendingAnswer();
            bool needsBackgroundLoad = _logic.BeginOpen(item.FullPath, item.Subject);
            if (!Visible)
            {
                Visible = true;
            }

            BringToFront();
            SyncFromLogic();

            if (needsBackgroundLoad)
            {
                _loadRunner.StartLoad(
                    item.FullPath,
                    _extractPagesFunc,
                    OnBackgroundPagesLoaded,
                    MarshalToUiThread);
            }
            else
            {
                _loadRunner.CancelPending();
            }

            RaiseStateChanged();
        }

        public void DefocusInput()
        {
            if (_inputBar != null && !_inputBar.IsDisposed)
            {
                _inputBar.DefocusInput();
            }
        }

        public void Collapse()
        {
            _loadRunner.CancelPending();
            CancelPendingAnswer();
            if (_inputBar != null && !_inputBar.IsDisposed)
            {
                _logic.DraftText = _inputBar.DraftText;
                _inputBar.DefocusInput();
                _inputBar.Visible = false;
            }

            if (_inputNoticeBar != null && !_inputNoticeBar.IsDisposed)
            {
                _inputNoticeBar.SetMessage(string.Empty);
                _inputNoticeBar.Visible = false;
            }

            _logic.Collapse();
            _loadingView.SetAnimating(false);
            _resultView.SetAnimating(false);
            if (Visible)
            {
                Visible = false;
            }

            RaiseStateChanged();
            EventHandler handler = PanelCollapsed;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        public AiPanelViewSnapshot ExportSnapshot()
        {
            return _logic.ExportSnapshot();
        }

        public void RestoreSnapshot(AiPanelViewSnapshot snapshot)
        {
            _loadRunner.CancelPending();
            CancelPendingAnswer();
            _logic.RestoreSnapshot(snapshot);
            Visible = _logic.IsOpen;
            if (Visible)
            {
                BringToFront();
            }

            SyncFromLogic();
            RaiseStateChanged();
        }

        public void RefreshTheme()
        {
            AppTheme theme = ThemeManager.Current;
            BackColor = theme.AiPanelBackground;
            _contentHost.BackColor = theme.AiPanelBackground;
            _actionsScrollPanel.BackColor = theme.AiPanelBackground;
            _actionsGridHost.BackColor = theme.AiPanelBackground;

            _headerRow.RefreshTheme();
            _scopeBar.RefreshTheme();
            _loadingView.RefreshTheme();
            _pageListControl.RefreshTheme();
            for (int i = 0; i < _actionCards.Length; i++)
            {
                _actionCards[i].RefreshTheme();
            }

            _resultView.RefreshTheme();
            _followUpBar.RefreshTheme();
            _inputNoticeBar.RefreshTheme();
            _inputBar.RefreshTheme();
            Invalidate();
        }

        public void RebuildFonts()
        {
            _headerRow.RebuildFonts();
            _scopeBar.RebuildFonts();
            _loadingView.RebuildFonts();
            _pageListControl.RebuildFonts();
            for (int i = 0; i < _actionCards.Length; i++)
            {
                _actionCards[i].RebuildFonts();
            }

            _resultView.RebuildFonts();
            _followUpBar.RebuildFonts();
            _inputNoticeBar.RebuildFonts();
            _inputBar.RebuildFonts();
            ApplyLayoutMetrics();
        }

        public void ApplyLayoutMetrics()
        {
            LayoutPanelChildren();
            Invalidate();
        }

        internal void SelectPageFromUi(int pageNumber)
        {
            if (_logic.SelectPage(pageNumber))
            {
                SyncFromLogic();
                RaiseStateChanged();
            }
        }

        internal void SelectWholeFromUi()
        {
            if (_logic.SelectWhole())
            {
                SyncFromLogic();
                RaiseStateChanged();
            }
        }

        internal void ChangePageFromUi()
        {
            CancelPendingAnswer();
            if (_logic.ChangePage())
            {
                SyncFromLogic();
                RaiseStateChanged();
            }
        }

        internal void SelectActionFromUi(AiActionKind kind)
        {
            if (_logic.SelectAction(kind))
            {
                StartCurrentAnswerAsk();
            }
        }

        internal void RequestFollowUpFromUi(string variant)
        {
            if (_logic.BeginFollowUp(variant))
            {
                StartCurrentAnswerAsk();
            }
        }

        internal void RequestSuggestedFollowUpFromUi(string question)
        {
            if (_logic.TryBeginSuggestedFollowUp(question))
            {
                StartCurrentAnswerAsk();
            }
        }

        internal void SubmitFreeAskFromUi(string text)
        {
            _logic.DraftText = text ?? string.Empty;
            if (!_logic.TryBeginFreeAsk(text))
            {
                SyncFromLogic(AiResultScrollMode.Preserve);
                RaiseStateChanged();
                return;
            }

            StartCurrentAnswerAsk();
        }

        internal void RetryAskFromUi()
        {
            if (_logic.RetryCurrentAsk())
            {
                StartCurrentAnswerAsk();
            }
        }

        internal void SwitchMethodFromSlowUi()
        {
            BackToActionsFromUi();
        }

        internal void ToggleHintStep2FromUi()
        {
            if (_logic.ToggleHintStep2())
            {
                SyncFromLogic(AiResultScrollMode.Preserve, _logic.TurnIndex);
                RaiseStateChanged();
            }
        }

        internal void ToggleHintStep2FromUi(int turnIndex)
        {
            if (_logic.ToggleHintStep2(turnIndex))
            {
                SyncFromLogic(AiResultScrollMode.Preserve, turnIndex);
                RaiseStateChanged();
            }
        }

        internal void ToggleHintStep3FromUi()
        {
            if (_logic.ToggleHintStep3())
            {
                SyncFromLogic(AiResultScrollMode.Preserve, _logic.TurnIndex);
                RaiseStateChanged();
            }
        }

        internal void ToggleHintStep3FromUi(int turnIndex)
        {
            if (_logic.ToggleHintStep3(turnIndex))
            {
                SyncFromLogic(AiResultScrollMode.Preserve, turnIndex);
                RaiseStateChanged();
            }
        }

        internal void SelectQuizOptionFromUi(int optionIndex)
        {
            if (_logic.SelectQuizOption(optionIndex))
            {
                SyncFromLogic(AiResultScrollMode.Preserve, _logic.TurnIndex);
                RaiseStateChanged();
            }
        }

        internal void SelectQuizOptionFromUi(int turnIndex, int optionIndex)
        {
            if (_logic.SelectQuizOption(turnIndex, optionIndex))
            {
                SyncFromLogic(AiResultScrollMode.Preserve, turnIndex);
                RaiseStateChanged();
            }
        }

        internal void AdvanceQuizNextFromUi()
        {
            if (_logic.AdvanceQuizNextQuestion())
            {
                AiResultScrollMode mode = _logic.CompletedTurnCount <= 1 ? AiResultScrollMode.Top : AiResultScrollMode.Preserve;
                SyncFromLogic(mode, _logic.TurnIndex);
                RaiseStateChanged();
            }
        }

        internal void AdvanceQuizNextFromUi(int turnIndex)
        {
            if (_logic.AdvanceQuizNextQuestion(turnIndex))
            {
                AiResultScrollMode mode = _logic.CompletedTurnCount <= 1 ? AiResultScrollMode.Top : AiResultScrollMode.Preserve;
                SyncFromLogic(mode, turnIndex);
                RaiseStateChanged();
            }
        }

        internal void ViewCachedHistoryFromUi()
        {
            EventHandler handler = ViewCachedHistoryRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
                return;
            }

            AiAnswerRecord cachedRecord = ResolveBestCachedRecordForCurrentView();
            if (cachedRecord != null && _logic.LoadCachedRecord(cachedRecord))
            {
                CancelPendingAnswer();
                SyncFromLogic(true);
                RaiseStateChanged();
                return;
            }

            if (_hasCachedHistoryOverrideForTest == true)
            {
                BackToActionsFromUi();
                return;
            }

            if (!ResolveHasCachedHistory())
            {
                SyncFromLogic(false);
                return;
            }

            BackToActionsFromUi();
        }

        internal void BackToActionsFromUi()
        {
            CancelPendingAnswer();
            if (_logic.BackToActions())
            {
                SyncFromLogic();
                RaiseStateChanged();
            }
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            LayoutPanelChildren();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            AppTheme theme = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.Clear(theme.AiPanelBackground);

            float scale = DpiHelper.GetScale(this);
            int topBorderH = Math.Max(2, DpiHelper.Scale(scale, 2));
            using (var borderBrush = new SolidBrush(theme.AiDividerColor))
            {
                g.FillRectangle(borderBrush, 0, 0, Width, topBorderH);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _loadRunner.CancelPending();
                CancelPendingAnswer();
                _slowTimer.Tick -= OnSlowTimerTick;
                _slowTimer.Dispose();

                _headerRow.CollapseClicked -= OnHeaderCollapseClicked;
                _scopeBar.ScopeButtonClicked -= OnScopeButtonClicked;
                _pageListControl.PageSelected -= OnPageRowSelected;
                _actionsScrollPanel.Resize -= OnActionsScrollResize;
                _contentHost.Resize -= OnContentHostResize;
                _resultView.BackClicked -= OnResultBackClicked;
                _resultView.HintStep2ToggleRequested -= OnResultHintStep2Toggle;
                _resultView.HintStep3ToggleRequested -= OnResultHintStep3Toggle;
                _resultView.QuizOptionSelected -= OnResultQuizOptionSelected;
                _resultView.QuizNextRequested -= OnResultQuizNextRequested;
                _resultView.SwitchMethodRequested -= OnResultSwitchMethodRequested;
                _resultView.RetryRequested -= OnResultRetryRequested;
                _resultView.ViewCachedHistoryRequested -= OnResultViewCachedHistoryRequested;
                _followUpBar.FollowUpRequested -= OnFollowUpRequested;
                _followUpBar.SuggestedFollowUpRequested -= OnSuggestedFollowUpRequested;
                _inputBar.SubmitRequested -= OnInputBarSubmitRequested;
                _inputBar.DraftTextChanged -= OnInputBarDraftTextChanged;

                for (int i = 0; i < _actionCards.Length; i++)
                {
                    _actionCards[i].ActionClicked -= OnActionCardClicked;
                    _actionCards[i].Dispose();
                }

                _headerRow.Dispose();
                _scopeBar.Dispose();
                _loadingView.Dispose();
                _pageListControl.Dispose();
                _actionsGridHost.Dispose();
                _actionsScrollPanel.Dispose();
                _resultView.Dispose();
                _contentHost.Dispose();
                _followUpBar.Dispose();
                _inputNoticeBar.Dispose();
                _inputBar.Dispose();
            }

            base.Dispose(disposing);
        }

        private void StartCurrentAnswerAsk()
        {
            CancelPendingAnswer();
            AiAnswerRequest request = AiAnswerRequestBuilder.Build(_logic, _logic.ActiveVariant, _logic.ActiveContext);
            if (request == null)
            {
                return;
            }

            AiResultScrollMode loadingScroll = _logic.CompletedTurnCount > 0
                ? AiResultScrollMode.Bottom
                : AiResultScrollMode.Top;
            SyncFromLogic(loadingScroll);
            RaiseStateChanged();

            bool started = _answerLoadRunner.StartAsk(
                request,
                _answerProvider,
                result => OnBackgroundAnswerLoaded(request, result),
                MarshalToUiThread);
            if (!started)
            {
                _logic.CompleteAnswerLoad(AiAnswerProviderResult.Failed(), false);
                AiResultScrollMode failScroll = _logic.CompletedTurnCount > 0
                    ? AiResultScrollMode.Bottom
                    : AiResultScrollMode.Top;
                SyncFromLogic(failScroll);
                RaiseStateChanged();
                return;
            }

            if (_logic.State == AiPanelState.Result && _logic.ResultPhase == AiResultPhase.Loading)
            {
                _slowTimerGeneration = _answerLoadRunner.CurrentGeneration;
                _slowTimer.Interval = Math.Max(20, _slowThresholdMs);
                _slowTimer.Start();
            }
        }

        private void CancelPendingAnswer()
        {
            _slowTimer.Stop();
            _slowTimerGeneration = _answerLoadRunner.CancelPending();
        }

        private void OnSlowTimerTick(object sender, EventArgs e)
        {
            _slowTimer.Stop();
            if (IsDisposed
                || !Visible
                || _answerLoadRunner.CurrentGeneration != _slowTimerGeneration)
            {
                return;
            }

            if (_logic.MarkAnswerSlow())
            {
                AiResultScrollMode slowScroll = _logic.CompletedTurnCount > 0
                    ? AiResultScrollMode.Bottom
                    : AiResultScrollMode.Preserve;
                SyncFromLogic(slowScroll);
                RaiseStateChanged();
            }
        }

        private void OnBackgroundAnswerLoaded(AiAnswerRequest request, AiAnswerProviderResult result)
        {
            if (IsDisposed)
            {
                return;
            }

            _slowTimer.Stop();
            bool isFromCache = _nextAnswerFromCacheForTest
                || (result != null && result.Kind == AiAnswerOutcomeKind.Ok && result.FromCache);
            _nextAnswerFromCacheForTest = false;
            if (!isFromCache && _isResultFromCacheResolver != null)
            {
                try
                {
                    isFromCache = _isResultFromCacheResolver(request, result);
                }
                catch
                {
                    isFromCache = false;
                }
            }

            if (_logic.CompleteAnswerLoad(result, isFromCache))
            {
                AiResultScrollMode scrollMode;
                if (_logic.ResultPhase == AiResultPhase.Ready)
                {
                    scrollMode = _logic.CompletedTurnCount <= 1
                        ? AiResultScrollMode.Top
                        : AiResultScrollMode.LatestAskStripTop;
                }
                else
                {
                    scrollMode = _logic.CompletedTurnCount > 0
                        ? AiResultScrollMode.Bottom
                        : AiResultScrollMode.Top;
                }

                SyncFromLogic(scrollMode);
                RaiseStateChanged();
            }
        }

        private AiAnswerRecord ResolveBestCachedRecordForCurrentView()
        {
            if (_cachedRecordResolver == null || string.IsNullOrWhiteSpace(_logic.CurrentFilePath))
            {
                return null;
            }

            int pageNumber = _logic.EntryMode == AiScopeEntryMode.Page
                ? _logic.SelectedPageNumber
                : 0;
            string actionKey = string.Empty;
            if (_logic.SelectedAction.HasValue)
            {
                actionKey = new AiAnswerRequest { Action = _logic.SelectedAction.Value }.ActionKey;
            }

            try
            {
                return _cachedRecordResolver(
                    _logic.CurrentFilePath,
                    pageNumber,
                    actionKey,
                    _logic.ActiveVariant);
            }
            catch
            {
                return null;
            }
        }

        private bool ResolveHasCachedHistory()
        {
            if (_hasCachedHistoryOverrideForTest.HasValue)
            {
                return _hasCachedHistoryOverrideForTest.Value;
            }

            if (_hasCachedHistoryProvider == null || string.IsNullOrWhiteSpace(_logic.CurrentFilePath))
            {
                return false;
            }

            try
            {
                return _hasCachedHistoryProvider(_logic.CurrentFilePath);
            }
            catch
            {
                return false;
            }
        }

        private void OnBackgroundPagesLoaded(string filePath, List<CoursePage> pages)
        {
            if (IsDisposed)
            {
                return;
            }

            if (_logic.CompletePageLoad(filePath, pages))
            {
                SyncFromLogic();
                RaiseStateChanged();
            }
        }

        private void MarshalToUiThread(Action uiAction)
        {
            if (uiAction == null || IsDisposed || !IsHandleCreated)
            {
                return;
            }

            try
            {
                BeginInvoke((MethodInvoker)(() =>
                {
                    if (!IsDisposed)
                    {
                        uiAction();
                    }
                }));
            }
            catch
            {
                // 窗口关闭阶段忽略跨线程投递异常
            }
        }

        private void SyncFromLogic()
        {
            SyncFromLogic(AiResultScrollMode.Top, 0);
        }

        private void SyncFromLogic(bool resetResultScroll)
        {
            SyncFromLogic(resetResultScroll ? AiResultScrollMode.Top : AiResultScrollMode.Preserve, 0);
        }

        private void SyncFromLogic(AiResultScrollMode scrollMode, int ensureTurnVisible = 0)
        {
            _headerRow.SetTitle(_logic.FileHeaderTitle);
            _scopeBar.Visible = _logic.ShowScopeRow;
            if (_logic.ShowScopeRow)
            {
                string buttonText = _logic.State == AiPanelState.PickPage
                    ? AiPanelLogic.WholeDocumentButtonText
                    : AiPanelLogic.ChangePageButtonText;
                bool showButton = _logic.State == AiPanelState.PickPage
                    ? _logic.ShowWholeDocumentButton
                    : _logic.ShowChangePageButton;

                _scopeBar.UpdateState(
                    _logic.ScopeRowText,
                    _logic.State == AiPanelState.Actions && _logic.EntryMode == AiScopeEntryMode.Page
                        ? _logic.SelectedPageNumber
                        : 0,
                    showButton,
                    buttonText);
            }

            AiFollowUpRowSpec followSpec = _logic.GetFollowUpRowSpec();
            _followUpBar.BindSpec(followSpec);
            _followUpBar.Visible = followSpec.IsVisible;

            _inputBar.Visible = _logic.ShowInputBar;
            _inputBar.SetEnabled(_logic.IsInputBarEnabled);
            _inputBar.SetPlaceholder(_logic.InputPlaceholderText);
            _syncingInputBar = true;
            try
            {
                _inputBar.DraftText = _logic.DraftText;
            }
            finally
            {
                _syncingInputBar = false;
            }

            string noticeMsg = _logic.BottomNoticeMessage;
            _inputNoticeBar.SetNotice(noticeMsg, _logic.IsTurnLimitNoticeActive);
            _inputNoticeBar.Visible = !string.IsNullOrEmpty(noticeMsg);

            AiPanelState state = _logic.State;
            _loadingView.Visible = state == AiPanelState.Loading;
            _loadingView.SetAnimating(Visible && state == AiPanelState.Loading);

            _pageListControl.Visible = state == AiPanelState.PickPage;
            if (state == AiPanelState.PickPage)
            {
                IReadOnlyList<AiPageRowDisplay> rows = _logic.GetPageRows();
                _pageListControl.SetRows(rows);
                if (_logic.HighlightedPageNumber > 0)
                {
                    _pageListControl.EnsurePageVisible(_logic.HighlightedPageNumber);
                }
            }

            _actionsScrollPanel.Visible = state == AiPanelState.Actions;
            if (state == AiPanelState.Actions)
            {
                IReadOnlyList<AiActionButtonSpec> specs = _logic.GetActionButtons();
                for (int i = 0; i < _actionCards.Length; i++)
                {
                    if (i < specs.Count)
                    {
                        _actionCards[i].BindSpec(specs[i]);
                        _actionCards[i].Visible = true;
                    }
                    else
                    {
                        _actionCards[i].Visible = false;
                    }
                }
            }

            _resultView.Visible = state == AiPanelState.Result;
            if (state == AiPanelState.Result)
            {
                _resultView.BindLogic(_logic, ResolveHasCachedHistory(), Visible, scrollMode, ensureTurnVisible);
            }
            else
            {
                _resultView.SetAnimating(false);
            }

            LayoutPanelChildren();
        }

        private void LayoutPanelChildren()
        {
            if (IsDisposed || Width <= 0 || Height <= 0)
            {
                return;
            }

            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;
            int topBorderH = Math.Max(2, DpiHelper.Scale(scale, 2));
            int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, AiPanelLayoutHelper.PanelPadXLogical);

            _headerRow.UpdateMetrics();
            _headerRow.SetBounds(0, topBorderH, Width, _headerRow.Height);

            int cursorTop = _headerRow.Bottom;
            if (_scopeBar.Visible)
            {
                _scopeBar.UpdateMetrics();
                int scopeW = Math.Max(80, Width - padX * 2);
                int scopeGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 6);
                _scopeBar.SetBounds(padX, cursorTop + scopeGap, scopeW, _scopeBar.Height);
                cursorTop = _scopeBar.Bottom + AiPanelLayoutHelper.ScalePx(scale, uiScale, 4);
            }

            int contentBottom = Height;
            if (_inputBar.Visible)
            {
                _inputBar.UpdateMetrics();
                int inputY = Math.Max(cursorTop, contentBottom - _inputBar.Height);
                _inputBar.SetBounds(0, inputY, Width, _inputBar.Height);
                contentBottom = inputY;
            }

            if (_inputNoticeBar.Visible)
            {
                int noticeW = Math.Max(80, Width - padX * 2);
                _inputNoticeBar.UpdateMetrics(noticeW);
                int noticeGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 6);
                int noticeY = Math.Max(cursorTop, contentBottom - _inputNoticeBar.Height - noticeGap);
                _inputNoticeBar.SetBounds(padX, noticeY, noticeW, _inputNoticeBar.Height);
                contentBottom = Math.Max(cursorTop, noticeY - noticeGap);
            }

            if (_followUpBar.Visible)
            {
                _followUpBar.UpdateMetrics();
                int followY = Math.Max(cursorTop, contentBottom - _followUpBar.Height);
                _followUpBar.SetBounds(0, followY, Width, _followUpBar.Height);
                contentBottom = followY;
            }

            int contentH = Math.Max(40, contentBottom - cursorTop);
            _contentHost.SetBounds(0, cursorTop, Width, contentH);
            LayoutActionsGrid();
        }

        private void LayoutActionsGrid()
        {
            if (!_actionsScrollPanel.Visible && _actionsScrollPanel.ClientSize.Width <= 0)
            {
                return;
            }

            int hostW = Math.Max(160, _actionsScrollPanel.ClientSize.Width > 0 ? _actionsScrollPanel.ClientSize.Width : _contentHost.Width);
            int hostH = Math.Max(120, _actionsScrollPanel.ClientSize.Height > 0 ? _actionsScrollPanel.ClientSize.Height : _contentHost.Height);
            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;

            AiLayoutRect[] rects = AiPanelLayoutHelper.ComputeActionGridRects(hostW, hostH, scale, uiScale);
            int padY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 8);
            int maxBottom = 0;
            for (int i = 0; i < _actionCards.Length && i < rects.Length; i++)
            {
                AiLayoutRect r = rects[i];
                _actionCards[i].SetBounds(r.X, r.Y, r.Width, r.Height);
                if (r.Bottom > maxBottom)
                {
                    maxBottom = r.Bottom;
                }
            }

            int totalGridH = Math.Max(hostH, maxBottom + padY);
            _actionsGridHost.SetBounds(0, 0, hostW, totalGridH);
        }

        private void OnContentHostResize(object sender, EventArgs e)
        {
            LayoutActionsGrid();
        }

        private void OnActionsScrollResize(object sender, EventArgs e)
        {
            LayoutActionsGrid();
        }

        private void OnHeaderCollapseClicked(object sender, EventArgs e)
        {
            Collapse();
        }

        private void OnScopeButtonClicked(object sender, EventArgs e)
        {
            if (_logic.State == AiPanelState.PickPage)
            {
                SelectWholeFromUi();
            }
            else if (_logic.State == AiPanelState.Actions)
            {
                ChangePageFromUi();
            }
        }

        private void OnPageRowSelected(object sender, int pageNumber)
        {
            SelectPageFromUi(pageNumber);
        }

        private void OnActionCardClicked(object sender, AiActionKind kind)
        {
            SelectActionFromUi(kind);
        }

        private void OnResultBackClicked(object sender, EventArgs e)
        {
            BackToActionsFromUi();
        }

        private void OnResultHintStep2Toggle(object sender, int turnIndex)
        {
            ToggleHintStep2FromUi(turnIndex);
        }

        private void OnResultHintStep3Toggle(object sender, int turnIndex)
        {
            ToggleHintStep3FromUi(turnIndex);
        }

        private void OnResultQuizOptionSelected(object sender, AiQuizOptionSelectionEventArgs e)
        {
            if (e != null)
            {
                SelectQuizOptionFromUi(e.TurnIndex, e.OptionIndex);
            }
        }

        private void OnResultQuizNextRequested(object sender, int turnIndex)
        {
            AdvanceQuizNextFromUi(turnIndex);
        }

        private void OnResultSwitchMethodRequested(object sender, EventArgs e)
        {
            SwitchMethodFromSlowUi();
        }

        private void OnResultRetryRequested(object sender, EventArgs e)
        {
            RetryAskFromUi();
        }

        private void OnResultViewCachedHistoryRequested(object sender, EventArgs e)
        {
            ViewCachedHistoryFromUi();
        }

        private void OnFollowUpRequested(object sender, string variant)
        {
            RequestFollowUpFromUi(variant);
        }

        private void OnSuggestedFollowUpRequested(object sender, string question)
        {
            RequestSuggestedFollowUpFromUi(question);
        }

        private void OnInputBarSubmitRequested(object sender, string text)
        {
            SubmitFreeAskFromUi(text);
        }

        private void OnInputBarDraftTextChanged(object sender, EventArgs e)
        {
            if (_syncingInputBar)
            {
                return;
            }

            _logic.DraftText = _inputBar.DraftText;
            if (!string.IsNullOrEmpty(_logic.InputValidationMessage))
            {
                _logic.ClearInputValidationMessage();
                string nextNotice = _logic.BottomNoticeMessage;
                _inputNoticeBar.SetNotice(nextNotice, _logic.IsTurnLimitNoticeActive);
                _inputNoticeBar.Visible = !string.IsNullOrEmpty(nextNotice);
                LayoutPanelChildren();
            }
        }

        private void RaiseStateChanged()
        {
            EventHandler handler = PanelStateChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        internal sealed class HeaderCollapseControl : Control
        {
            private Font _titleFont;
            private Font _collapseFont;
            private string _title = string.Empty;
            private bool _hoverRightZone;
            private bool _pressedRightZone;
            private Rectangle _rightTouchZone;
            private Rectangle _pillRect;

            public event EventHandler CollapseClicked;

            public HeaderCollapseControl()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);
                SetStyle(ControlStyles.StandardDoubleClick, false);

                _titleFont = FontManager.CreateFont(AiPanelLayoutHelper.FileTitleFontSizePt, FontStyle.Bold);
                _collapseFont = FontManager.CreateFont(AiPanelLayoutHelper.CollapseButtonFontSizePt, FontStyle.Bold);
                RefreshTheme();
                UpdateMetrics();
            }

            public void SetTitle(string title)
            {
                string next = title ?? string.Empty;
                if (!string.Equals(_title, next, StringComparison.Ordinal))
                {
                    _title = next;
                    Invalidate();
                }
            }

            public void RefreshTheme()
            {
                BackColor = ThemeManager.Current.AiPanelBackground;
                Invalidate();
            }

            public void RebuildFonts()
            {
                Font oldTitle = _titleFont;
                Font oldCollapse = _collapseFont;
                Font nextTitle = FontManager.CreateFont(AiPanelLayoutHelper.FileTitleFontSizePt, FontStyle.Bold);
                Font nextCollapse = FontManager.CreateFont(AiPanelLayoutHelper.CollapseButtonFontSizePt, FontStyle.Bold);

                _titleFont = nextTitle;
                _collapseFont = nextCollapse;

                if (oldTitle != null && !ReferenceEquals(oldTitle, nextTitle)) oldTitle.Dispose();
                if (oldCollapse != null && !ReferenceEquals(oldCollapse, nextCollapse)) oldCollapse.Dispose();

                UpdateMetrics();
            }

            public void UpdateMetrics()
            {
                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                int titleH = TextRenderer.MeasureText(
                    "课件.pptx",
                    _titleFont,
                    new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height;
                int pillH = Math.Max(
                    AiPanelLayoutHelper.ScalePx(scale, uiScale, 36),
                    TextRenderer.MeasureText(
                        AiPanelLogic.CollapseButtonText,
                        _collapseFont,
                        new Size(int.MaxValue, int.MaxValue),
                        TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height
                    + AiPanelLayoutHelper.ScalePx(scale, uiScale, 12));
                int padY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 6);
                int targetH = Math.Max(AiPanelLayoutHelper.ScalePx(scale, uiScale, 44), Math.Max(titleH, pillH) + padY * 2);
                if (Height != targetH)
                {
                    Height = targetH;
                }

                UpdateHitZones();
                Invalidate();
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                UpdateHitZones();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                bool inZone = e != null && _rightTouchZone.Contains(e.Location);
                Cursor = inZone ? Cursors.Hand : Cursors.Default;
                if (_hoverRightZone != inZone)
                {
                    _hoverRightZone = inZone;
                    Invalidate();
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hoverRightZone = false;
                _pressedRightZone = false;
                Cursor = Cursors.Default;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e != null && e.Button == MouseButtons.Left && _rightTouchZone.Contains(e.Location))
                {
                    _pressedRightZone = true;
                    Invalidate();
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                bool fire = _pressedRightZone && e != null && e.Button == MouseButtons.Left && _rightTouchZone.Contains(e.Location);
                _pressedRightZone = false;
                Invalidate();

                if (fire)
                {
                    EventHandler handler = CollapseClicked;
                    if (handler != null)
                    {
                        handler(this, EventArgs.Empty);
                    }
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                AppTheme theme = ThemeManager.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(theme.AiPanelBackground);

                UpdateHitZones();

                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, AiPanelLayoutHelper.PanelPadXLogical);

                Color pillFill = _pressedRightZone
                    ? theme.AiCardPressedBackground
                    : (_hoverRightZone ? theme.AiCollapseButtonHoverFill : theme.AiCollapseButtonFill);
                Color pillBorder = _hoverRightZone ? theme.AccentClay : theme.AiCollapseButtonBorder;
                Color pillText = _hoverRightZone ? theme.AccentClay : theme.AiCollapseButtonText;

                int pillRadius = Math.Max(4, _pillRect.Height / 2);
                using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(_pillRect, pillRadius))
                using (var fillBrush = new SolidBrush(pillFill))
                using (var borderPen = new Pen(pillBorder, Math.Max(1.2f, 1.4f * scale)))
                {
                    g.FillPath(fillBrush, path);
                    g.DrawPath(borderPen, path);
                }

                Size txtSize = TextRenderer.MeasureText(
                    g,
                    AiPanelLogic.CollapseButtonText,
                    _collapseFont,
                    new Size(_pillRect.Width, _pillRect.Height),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                int triW = AiPanelLayoutHelper.ScalePx(scale, uiScale, 10);
                int triH = AiPanelLayoutHelper.ScalePx(scale, uiScale, 6);
                int triGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 8);
                int totalInnerW = txtSize.Width + triGap + triW;
                int innerX = _pillRect.X + Math.Max(4, (_pillRect.Width - totalInnerW) / 2);

                var collapseTxtRect = new Rectangle(innerX, _pillRect.Y, txtSize.Width + 2, _pillRect.Height);
                TextRenderer.DrawText(
                    g,
                    AiPanelLogic.CollapseButtonText,
                    _collapseFont,
                    collapseTxtRect,
                    pillText,
                    TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding);

                int triX = innerX + txtSize.Width + triGap;
                int triY = _pillRect.Y + (_pillRect.Height - triH) / 2 + 1;
                PointF[] triPts = new[]
                {
                    new PointF(triX, triY),
                    new PointF(triX + triW, triY),
                    new PointF(triX + triW * 0.5f, triY + triH)
                };
                using (var triBrush = new SolidBrush(pillText))
                {
                    g.FillPolygon(triBrush, triPts);
                }

                int titleW = Math.Max(40, _pillRect.Left - AiPanelLayoutHelper.ScalePx(scale, uiScale, 16) - padX);
                var titleRect = new Rectangle(padX, 0, titleW, Height);
                TextRenderer.DrawText(
                    g,
                    _title,
                    _titleFont,
                    titleRect,
                    theme.PrimaryText,
                    TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _titleFont.Dispose();
                    _collapseFont.Dispose();
                }

                base.Dispose(disposing);
            }

            private void UpdateHitZones()
            {
                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, AiPanelLayoutHelper.PanelPadXLogical);
                Size txtSize = TextRenderer.MeasureText(
                    AiPanelLogic.CollapseButtonText,
                    _collapseFont,
                    new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                int triW = AiPanelLayoutHelper.ScalePx(scale, uiScale, 10);
                int triGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 8);
                int innerPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 18);
                int pillW = Math.Max(AiPanelLayoutHelper.ScalePx(scale, uiScale, 100), txtSize.Width + triGap + triW + innerPadX * 2);
                int pillH = Math.Max(AiPanelLayoutHelper.ScalePx(scale, uiScale, 36), txtSize.Height + AiPanelLayoutHelper.ScalePx(scale, uiScale, 12));
                int pillX = Math.Max(padX, Width - padX - pillW);
                int pillY = Math.Max(2, (Height - pillH) / 2);
                _pillRect = new Rectangle(pillX, pillY, pillW, pillH);

                // 整行右段可点（右 45% 整条触控热区）
                int zoneX = Math.Min(_pillRect.Left - AiPanelLayoutHelper.ScalePx(scale, uiScale, 24), (int)Math.Round(Width * 0.55));
                zoneX = Math.Max(0, zoneX);
                _rightTouchZone = new Rectangle(zoneX, 0, Math.Max(1, Width - zoneX), Math.Max(1, Height));
            }
        }

        internal sealed class ScopeHeaderControl : Panel
        {
            private readonly CapsuleButton _actionButton;
            private Font _textFont;
            private Font _buttonFont;
            private string _scopeText = string.Empty;
            private int _highlightedPageNumber;

            public event EventHandler ScopeButtonClicked;

            public ScopeHeaderControl()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);

                _textFont = FontManager.CreateFont(AiPanelLayoutHelper.ScopeTextFontSizePt, FontStyle.Bold);
                _buttonFont = FontManager.CreateFont(AiPanelLayoutHelper.ScopeButtonFontSizePt, FontStyle.Bold);

                _actionButton = new CapsuleButton
                {
                    Text = AiPanelLogic.WholeDocumentButtonText,
                    IsPill = true,
                    MinHeightLogical = 40,
                    HorizontalPaddingLogical = 22,
                    BorderThicknessLogical = 1.6f,
                    Font = _buttonFont
                };
                _actionButton.Click += OnActionButtonClick;

                Controls.Add(_actionButton);
                RefreshTheme();
                UpdateMetrics();
            }

            public string ScopeText
            {
                get { return _scopeText; }
            }

            internal CapsuleButton ScopeButtonForTest
            {
                get { return _actionButton; }
            }

            public void UpdateState(string scopeText, int highlightedPageNumber, bool showButton, string buttonText)
            {
                _scopeText = scopeText ?? string.Empty;
                _highlightedPageNumber = Math.Max(0, highlightedPageNumber);
                _actionButton.Visible = showButton;
                if (showButton && !string.IsNullOrEmpty(buttonText) && !string.Equals(_actionButton.Text, buttonText, StringComparison.Ordinal))
                {
                    _actionButton.Text = buttonText;
                }

                UpdateMetrics();
                Invalidate();
            }

            public void RefreshTheme()
            {
                AppTheme theme = ThemeManager.Current;
                BackColor = theme.AiPanelBackground;
                _actionButton.IsPill = true;
                _actionButton.UnselectedBackColor = theme.AiPillButtonFill;
                _actionButton.UnselectedHoverBackColor = theme.AiPillButtonHoverFill;
                _actionButton.UnselectedBorderColor = theme.AiPillButtonBorder;
                _actionButton.UnselectedHoverBorderColor = theme.AccentClayDark;
                _actionButton.UnselectedForeColor = theme.AiPillButtonText;
                _actionButton.UnselectedHoverForeColor = theme.AccentClayDark;
                _actionButton.Invalidate();
                Invalidate();
            }

            public void RebuildFonts()
            {
                Font oldText = _textFont;
                Font oldBtn = _buttonFont;
                Font nextText = FontManager.CreateFont(AiPanelLayoutHelper.ScopeTextFontSizePt, FontStyle.Bold);
                Font nextBtn = FontManager.CreateFont(AiPanelLayoutHelper.ScopeButtonFontSizePt, FontStyle.Bold);

                _textFont = nextText;
                _buttonFont = nextBtn;
                _actionButton.Font = nextBtn;

                if (oldText != null && !ReferenceEquals(oldText, nextText)) oldText.Dispose();
                if (oldBtn != null && !ReferenceEquals(oldBtn, nextBtn)) oldBtn.Dispose();

                UpdateMetrics();
            }

            public void UpdateMetrics()
            {
                _actionButton.UpdateAutoMetrics();
                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;

                int textH = TextRenderer.MeasureText(
                    "正在问第 14 页",
                    _textFont,
                    new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height;
                int padY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 6);
                int minH = AiPanelLayoutHelper.ScalePx(scale, uiScale, AiPanelLayoutHelper.ScopeRowHeightLogical);
                int targetH = Math.Max(minH, Math.Max(textH, _actionButton.Height) + padY * 2);
                if (Height != targetH)
                {
                    Height = targetH;
                }

                PositionButton(scale, uiScale);
            }

            protected override void OnResize(EventArgs eventargs)
            {
                base.OnResize(eventargs);
                PositionButton(DpiHelper.GetScale(this), FontManager.UiScaleFactor);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                AppTheme theme = ThemeManager.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(theme.AiPanelBackground);

                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                var cardRect = new Rectangle(0, 0, Math.Max(4, Width - 1), Math.Max(4, Height - 1));
                int radius = DpiHelper.Scale(scale, 12);

                using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(cardRect, radius))
                using (var bgBrush = new SolidBrush(theme.AiScopeRowBackground))
                {
                    g.FillPath(bgBrush, path);
                }

                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 18);
                int textRight = _actionButton.Visible
                    ? Math.Max(padX + 40, _actionButton.Left - AiPanelLayoutHelper.ScalePx(scale, uiScale, 12))
                    : Math.Max(padX + 40, Width - padX);
                int textW = Math.Max(20, textRight - padX);
                var textRect = new Rectangle(padX, 0, textW, Height);

                if (_highlightedPageNumber > 0 && _scopeText.StartsWith("正在问", StringComparison.Ordinal))
                {
                    string prefix = "正在问";
                    string pagePart = _scopeText.Substring(prefix.Length);
                    TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                    Size prefixSize = TextRenderer.MeasureText(g, prefix, _textFont, new Size(textW, Height), measureFlags);
                    int gap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 4);

                    var prefixRect = new Rectangle(padX, 0, Math.Min(textW, prefixSize.Width + 2), Height);
                    TextRenderer.DrawText(
                        g,
                        prefix,
                        _textFont,
                        prefixRect,
                        theme.PrimaryText,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                    int pageX = padX + prefixSize.Width + gap;
                    int pageW = Math.Max(10, textRight - pageX);
                    var pageRect = new Rectangle(pageX, 0, pageW, Height);
                    TextRenderer.DrawText(
                        g,
                        pagePart,
                        _textFont,
                        pageRect,
                        theme.AccentClay,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                }
                else
                {
                    TextRenderer.DrawText(
                        g,
                        _scopeText,
                        _textFont,
                        textRect,
                        theme.PrimaryText,
                        TextFormatFlags.Left
                        | TextFormatFlags.VerticalCenter
                        | TextFormatFlags.EndEllipsis
                        | TextFormatFlags.SingleLine
                        | TextFormatFlags.NoPrefix
                        | TextFormatFlags.NoPadding);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _actionButton.Click -= OnActionButtonClick;
                    _actionButton.Dispose();
                    _textFont.Dispose();
                    _buttonFont.Dispose();
                }

                base.Dispose(disposing);
            }

            private void PositionButton(float scale, float uiScale)
            {
                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 16);
                int btnX = Math.Max(padX, Width - padX - _actionButton.Width);
                int btnY = Math.Max(2, (Height - _actionButton.Height) / 2);
                _actionButton.Location = new Point(btnX, btnY);
            }

            private void OnActionButtonClick(object sender, EventArgs e)
            {
                EventHandler handler = ScopeButtonClicked;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        internal sealed class LoadingViewControl : Control
        {
            private readonly Timer _animTimer;
            private Font _font;
            private int _angleDeg;

            public LoadingViewControl()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);
                _font = FontManager.CreateFont(AiPanelLayoutHelper.LoadingFontSizePt, FontStyle.Regular);
                _animTimer = new Timer
                {
                    Interval = 80
                };
                _animTimer.Tick += OnAnimTimerTick;
                RefreshTheme();
            }

            public void SetAnimating(bool enabled)
            {
                if (enabled)
                {
                    if (!_animTimer.Enabled)
                    {
                        _animTimer.Start();
                    }
                }
                else
                {
                    _animTimer.Stop();
                }
            }

            public void RefreshTheme()
            {
                BackColor = ThemeManager.Current.AiPanelBackground;
                Invalidate();
            }

            public void RebuildFonts()
            {
                Font old = _font;
                Font next = FontManager.CreateFont(AiPanelLayoutHelper.LoadingFontSizePt, FontStyle.Regular);
                _font = next;
                if (old != null && !ReferenceEquals(old, next)) old.Dispose();
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                AppTheme theme = ThemeManager.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(theme.AiPanelBackground);

                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                int ringSize = AiPanelLayoutHelper.ScalePx(scale, uiScale, 42);
                int gap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 16);

                Size txtSize = TextRenderer.MeasureText(
                    g,
                    AiPanelLogic.LoadingText,
                    _font,
                    new Size(Math.Max(120, Width - 40), Height),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                int totalH = ringSize + gap + txtSize.Height;
                int startY = Math.Max(12, (Height - totalH) / 2);
                int ringX = (Width - ringSize) / 2;

                var ringRect = new Rectangle(ringX, startY, ringSize, ringSize);
                float penW = Math.Max(3.0f, 3.5f * scale);
                using (var trackPen = new Pen(theme.AiDividerColor, penW))
                using (var arcPen = new Pen(theme.AccentClay, penW))
                {
                    arcPen.StartCap = LineCap.Round;
                    arcPen.EndCap = LineCap.Round;
                    g.DrawEllipse(trackPen, ringRect);
                    g.DrawArc(arcPen, ringRect, _angleDeg, 105);
                }

                var textRect = new Rectangle(16, startY + ringSize + gap, Math.Max(40, Width - 32), txtSize.Height + 6);
                TextRenderer.DrawText(
                    g,
                    AiPanelLogic.LoadingText,
                    _font,
                    textRect,
                    theme.AiBodyText,
                    TextFormatFlags.HorizontalCenter
                    | TextFormatFlags.Top
                    | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _animTimer.Stop();
                    _animTimer.Tick -= OnAnimTimerTick;
                    _animTimer.Dispose();
                    _font.Dispose();
                }

                base.Dispose(disposing);
            }

            private void OnAnimTimerTick(object sender, EventArgs e)
            {
                _angleDeg = (_angleDeg + 30) % 360;
                Invalidate();
            }
        }

        internal sealed class AiPageListControl : Panel
        {
            private readonly VScrollBar _scrollBar;
            private readonly List<AiPageRowDisplay> _rows = new List<AiPageRowDisplay>();
            private Font _numberFont;
            private Font _lineFont;
            private int _scrollOffsetY;
            private int _hoverIndex = -1;
            private int _pressedIndex = -1;
            private bool _mouseDown;
            private bool _isDragging;
            private int _dragStartY;
            private int _lastDragY;
            private bool _syncingScroll;

            public event EventHandler<int> PageSelected;

            public AiPageListControl()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);
                SetStyle(ControlStyles.StandardDoubleClick, false);

                _numberFont = FontManager.CreateFont(AiPanelLayoutHelper.PageNumberFontSizePt, FontStyle.Bold);
                _lineFont = FontManager.CreateFont(AiPanelLayoutHelper.PageLineFontSizePt, FontStyle.Regular);

                _scrollBar = new VScrollBar
                {
                    Dock = DockStyle.Right,
                    Visible = false,
                    TabStop = false
                };
                _scrollBar.ValueChanged += OnScrollBarValueChanged;
                Controls.Add(_scrollBar);

                RefreshTheme();
            }

            public int RowCount
            {
                get { return _rows.Count; }
            }

            public void SetRows(IReadOnlyList<AiPageRowDisplay> rows)
            {
                _rows.Clear();
                if (rows != null)
                {
                    for (int i = 0; i < rows.Count; i++)
                    {
                        if (rows[i] != null)
                        {
                            _rows.Add(rows[i]);
                        }
                    }
                }

                _hoverIndex = -1;
                _pressedIndex = -1;
                _mouseDown = false;
                _isDragging = false;
                _scrollOffsetY = 0;
                SyncScrollBar();
                Invalidate();
            }

            public void EnsurePageVisible(int pageNumber)
            {
                int index = -1;
                for (int i = 0; i < _rows.Count; i++)
                {
                    if (_rows[i].PageNumber == pageNumber)
                    {
                        index = i;
                        break;
                    }
                }

                if (index < 0)
                {
                    return;
                }

                int rowH = GetRowHeight();
                int rowTop = index * rowH;
                int rowBottom = rowTop + rowH;
                int viewportH = Math.Max(1, ClientSize.Height);

                if (rowTop < _scrollOffsetY)
                {
                    _scrollOffsetY = rowTop;
                }
                else if (rowBottom > _scrollOffsetY + viewportH)
                {
                    _scrollOffsetY = Math.Max(0, rowBottom - viewportH);
                }

                SyncScrollBar();
                Invalidate();
            }

            public void RefreshTheme()
            {
                BackColor = ThemeManager.Current.AiPanelBackground;
                Invalidate();
            }

            public void RebuildFonts()
            {
                Font oldNum = _numberFont;
                Font oldLine = _lineFont;
                Font nextNum = FontManager.CreateFont(AiPanelLayoutHelper.PageNumberFontSizePt, FontStyle.Bold);
                Font nextLine = FontManager.CreateFont(AiPanelLayoutHelper.PageLineFontSizePt, FontStyle.Regular);

                _numberFont = nextNum;
                _lineFont = nextLine;

                if (oldNum != null && !ReferenceEquals(oldNum, nextNum)) oldNum.Dispose();
                if (oldLine != null && !ReferenceEquals(oldLine, nextLine)) oldLine.Dispose();

                SyncScrollBar();
                Invalidate();
            }

            protected override void OnResize(EventArgs eventargs)
            {
                base.OnResize(eventargs);
                SyncScrollBar();
                Invalidate();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                if (e == null || e.Delta == 0 || !_scrollBar.Visible)
                {
                    return;
                }

                int rowH = GetRowHeight();
                int step = Math.Max(36, (int)Math.Round(rowH * 0.8));
                int delta = (int)Math.Round((-e.Delta / 120.0) * step);
                if (delta == 0)
                {
                    delta = e.Delta > 0 ? -step : step;
                }

                ScrollBy(delta);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (e == null)
                {
                    return;
                }

                if (_mouseDown)
                {
                    int screenY = Control.MousePosition.Y;
                    int threshold = DpiHelper.Scale(this, 10);
                    if (!_isDragging && Math.Abs(screenY - _dragStartY) > threshold)
                    {
                        _isDragging = true;
                        _pressedIndex = -1;
                        Invalidate();
                    }

                    if (_isDragging)
                    {
                        int deltaY = screenY - _lastDragY;
                        _lastDragY = screenY;
                        if (deltaY != 0)
                        {
                            ScrollBy(-deltaY);
                        }
                    }

                    return;
                }

                int idx = HitTestRow(e.Y);
                Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
                if (_hoverIndex != idx)
                {
                    _hoverIndex = idx;
                    Invalidate();
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hoverIndex = -1;
                if (!_mouseDown)
                {
                    _pressedIndex = -1;
                }

                Cursor = Cursors.Default;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e == null || e.Button != MouseButtons.Left)
                {
                    return;
                }

                _mouseDown = true;
                _isDragging = false;
                _dragStartY = Control.MousePosition.Y;
                _lastDragY = _dragStartY;
                _pressedIndex = HitTestRow(e.Y);
                Invalidate();
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e == null || e.Button != MouseButtons.Left)
                {
                    return;
                }

                bool wasDown = _mouseDown;
                bool wasDragging = _isDragging;
                int pressedIdx = _pressedIndex;
                _mouseDown = false;
                _isDragging = false;
                _pressedIndex = -1;
                Invalidate();

                if (wasDown && !wasDragging && ClientRectangle.Contains(e.Location))
                {
                    int releaseIdx = HitTestRow(e.Y);
                    if (releaseIdx >= 0 && releaseIdx == pressedIdx && releaseIdx < _rows.Count)
                    {
                        EventHandler<int> handler = PageSelected;
                        if (handler != null)
                        {
                            handler(this, _rows[releaseIdx].PageNumber);
                        }
                    }
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                AppTheme theme = ThemeManager.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(theme.AiPanelBackground);

                if (_rows.Count == 0)
                {
                    return;
                }

                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                int rowH = GetRowHeight();
                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, AiPanelLayoutHelper.PanelPadXLogical);
                int viewportW = _scrollBar.Visible ? Math.Max(80, ClientSize.Width - _scrollBar.Width) : ClientSize.Width;
                int rowW = Math.Max(80, viewportW - padX * 2);

                int firstVisible = Math.Max(0, _scrollOffsetY / rowH);
                int lastVisible = Math.Min(_rows.Count - 1, (_scrollOffsetY + Math.Max(1, ClientSize.Height)) / rowH);

                int numW = AiPanelLayoutHelper.ScalePx(scale, uiScale, 64);
                int numH = AiPanelLayoutHelper.ScalePx(scale, uiScale, 46);
                int numRadius = DpiHelper.Scale(scale, 9);
                int innerPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 8);
                int textGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 18);
                int checkSize = AiPanelLayoutHelper.ScalePx(scale, uiScale, 20);

                for (int i = firstVisible; i <= lastVisible; i++)
                {
                    AiPageRowDisplay row = _rows[i];
                    int rowY = i * rowH - _scrollOffsetY;
                    var rowRect = new Rectangle(padX, rowY, rowW, rowH);

                    if (row.IsSelected)
                    {
                        var selRect = new Rectangle(padX, rowY + 2, rowW, Math.Max(8, rowH - 4));
                        using (GraphicsPath selPath = ColorHelper.CreateRoundedRectPath(selRect, DpiHelper.Scale(scale, 10)))
                        using (var selBrush = new SolidBrush(theme.AiPageSelectedRowBackground))
                        {
                            g.FillPath(selBrush, selPath);
                        }
                    }
                    else if (i == _pressedIndex || i == _hoverIndex)
                    {
                        var hoverRect = new Rectangle(padX, rowY + 2, rowW, Math.Max(8, rowH - 4));
                        Color hoverFill = i == _pressedIndex ? theme.AiCardPressedBackground : theme.AiCardHoverBackground;
                        using (GraphicsPath hoverPath = ColorHelper.CreateRoundedRectPath(hoverRect, DpiHelper.Scale(scale, 10)))
                        using (var hoverBrush = new SolidBrush(hoverFill))
                        {
                            g.FillPath(hoverBrush, hoverPath);
                        }
                    }

                    int numY = rowRect.Y + (rowRect.Height - numH) / 2;
                    var numRect = new Rectangle(rowRect.X + innerPadX, numY, numW, numH);
                    Color numBg = row.IsSelected ? theme.AiPageSelectedNumberBackground : theme.AiPageNumberBackground;
                    Color numFg = row.IsSelected ? theme.AiPageSelectedNumberText : theme.AiPageNumberText;
                    using (GraphicsPath numPath = ColorHelper.CreateRoundedRectPath(numRect, numRadius))
                    using (var numBrush = new SolidBrush(numBg))
                    {
                        g.FillPath(numBrush, numPath);
                    }

                    TextRenderer.DrawText(
                        g,
                        row.PageNumber.ToString(CultureInfo.InvariantCulture),
                        _numberFont,
                        numRect,
                        numFg,
                        TextFormatFlags.HorizontalCenter
                        | TextFormatFlags.VerticalCenter
                        | TextFormatFlags.SingleLine
                        | TextFormatFlags.NoPrefix
                        | TextFormatFlags.NoPadding);

                    int rightReserve = row.IsSelected ? (checkSize + innerPadX * 2) : innerPadX;
                    int textX = numRect.Right + textGap;
                    int textW = Math.Max(20, rowRect.Right - rightReserve - textX);
                    var textRect = new Rectangle(textX, rowRect.Y, textW, rowRect.Height);
                    Color textColor = row.IsEmptyText ? theme.MutedText : theme.AiBodyText;

                    TextRenderer.DrawText(
                        g,
                        row.DisplayText,
                        _lineFont,
                        textRect,
                        textColor,
                        TextFormatFlags.Left
                        | TextFormatFlags.VerticalCenter
                        | TextFormatFlags.EndEllipsis
                        | TextFormatFlags.SingleLine
                        | TextFormatFlags.NoPrefix
                        | TextFormatFlags.NoPadding);

                    if (row.IsSelected)
                    {
                        int checkX = rowRect.Right - innerPadX - checkSize;
                        int checkY = rowRect.Y + (rowRect.Height - checkSize) / 2;
                        DrawCheckmark(g, new Rectangle(checkX, checkY, checkSize, checkSize), scale, theme.AccentClay);
                    }

                    using (var divPen = new Pen(theme.AiDividerColor, Math.Max(1.0f, scale)))
                    {
                        g.DrawLine(divPen, rowRect.Left, rowRect.Bottom - 1, rowRect.Right, rowRect.Bottom - 1);
                    }
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _scrollBar.ValueChanged -= OnScrollBarValueChanged;
                    _scrollBar.Dispose();
                    _numberFont.Dispose();
                    _lineFont.Dispose();
                }

                base.Dispose(disposing);
            }

            private int GetRowHeight()
            {
                return AiPanelLayoutHelper.ComputePageRowHeight(DpiHelper.GetScale(this), FontManager.UiScaleFactor);
            }

            private int HitTestRow(int y)
            {
                int rowH = GetRowHeight();
                int idx = (_scrollOffsetY + y) / rowH;
                if (idx < 0 || idx >= _rows.Count)
                {
                    return -1;
                }

                return idx;
            }

            private void ScrollBy(int deltaY)
            {
                if (deltaY == 0 || !_scrollBar.Visible)
                {
                    return;
                }

                int rowH = GetRowHeight();
                int totalH = _rows.Count * rowH;
                int viewportH = Math.Max(1, ClientSize.Height);
                VirtualScrollBarMetrics sb = VirtualListLayoutHelper.ComputeScrollBarMetrics(
                    totalH,
                    viewportH,
                    _scrollOffsetY + deltaY,
                    rowH / 2);

                if (_scrollOffsetY != sb.ClampedOffsetY)
                {
                    _scrollOffsetY = sb.ClampedOffsetY;
                    SyncScrollBar();
                    Invalidate();
                }
            }

            private void SyncScrollBar()
            {
                int rowH = GetRowHeight();
                int totalH = _rows.Count * rowH;
                int viewportH = Math.Max(1, ClientSize.Height);
                VirtualScrollBarMetrics sb = VirtualListLayoutHelper.ComputeScrollBarMetrics(
                    totalH,
                    viewportH,
                    _scrollOffsetY,
                    rowH / 2);

                if (_scrollBar.Visible != sb.ShowScrollBar)
                {
                    _scrollBar.Visible = sb.ShowScrollBar;
                }

                _scrollOffsetY = sb.ClampedOffsetY;
                _syncingScroll = true;
                try
                {
                    _scrollBar.Minimum = sb.Minimum;
                    _scrollBar.Maximum = sb.Maximum;
                    _scrollBar.LargeChange = sb.LargeChange;
                    _scrollBar.SmallChange = sb.SmallChange;
                    int safeVal = Math.Max(sb.Minimum, Math.Min(sb.Maximum, sb.ClampedOffsetY));
                    if (_scrollBar.Value != safeVal)
                    {
                        _scrollBar.Value = safeVal;
                    }
                }
                finally
                {
                    _syncingScroll = false;
                }
            }

            private void OnScrollBarValueChanged(object sender, EventArgs e)
            {
                if (_syncingScroll)
                {
                    return;
                }

                if (_scrollOffsetY != _scrollBar.Value)
                {
                    _scrollOffsetY = _scrollBar.Value;
                    Invalidate();
                }
            }

            private static void DrawCheckmark(Graphics g, Rectangle bounds, float scale, Color strokeColor)
            {
                float strokeW = Math.Max(2.2f, 2.5f * scale);
                PointF[] pts = new[]
                {
                    new PointF(bounds.X + bounds.Width * 0.14f, bounds.Y + bounds.Height * 0.52f),
                    new PointF(bounds.X + bounds.Width * 0.42f, bounds.Y + bounds.Height * 0.78f),
                    new PointF(bounds.X + bounds.Width * 0.88f, bounds.Y + bounds.Height * 0.24f)
                };

                using (var pen = new Pen(strokeColor, strokeW))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, pts);
                }
            }
        }

        internal sealed class AiActionCardControl : Control
        {
            private AiActionButtonSpec _spec;
            private Font _iconFont;
            private Font _titleFont;
            private Font _subtitleFont;
            private Font _badgeFont;
            private bool _isHovered;
            private bool _isPressed;

            public event EventHandler<AiActionKind> ActionClicked;

            public AiActionCardControl()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);
                SetStyle(ControlStyles.StandardDoubleClick, false);

                _iconFont = FontManager.CreateFont(20F, FontStyle.Bold);
                _titleFont = FontManager.CreateFont(AiPanelLayoutHelper.ActionTitleFontSizePt, FontStyle.Bold);
                _subtitleFont = FontManager.CreateFont(AiPanelLayoutHelper.ActionSubtitleFontSizePt, FontStyle.Regular);
                _badgeFont = FontManager.CreateFont(AiPanelLayoutHelper.ActionBadgeFontSizePt, FontStyle.Regular);
                RefreshTheme();
            }

            public AiActionButtonSpec Spec
            {
                get { return _spec; }
            }

            public void BindSpec(AiActionButtonSpec spec)
            {
                _spec = spec;
                _isHovered = false;
                _isPressed = false;
                Cursor = (spec != null && spec.Enabled) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }

            public void RefreshTheme()
            {
                BackColor = ThemeManager.Current.AiPanelBackground;
                Invalidate();
            }

            public void RebuildFonts()
            {
                Font oldIcon = _iconFont;
                Font oldTitle = _titleFont;
                Font oldSub = _subtitleFont;
                Font oldBadge = _badgeFont;

                Font nextIcon = FontManager.CreateFont(20F, FontStyle.Bold);
                Font nextTitle = FontManager.CreateFont(AiPanelLayoutHelper.ActionTitleFontSizePt, FontStyle.Bold);
                Font nextSub = FontManager.CreateFont(AiPanelLayoutHelper.ActionSubtitleFontSizePt, FontStyle.Regular);
                Font nextBadge = FontManager.CreateFont(AiPanelLayoutHelper.ActionBadgeFontSizePt, FontStyle.Regular);

                _iconFont = nextIcon;
                _titleFont = nextTitle;
                _subtitleFont = nextSub;
                _badgeFont = nextBadge;

                if (oldIcon != null && !ReferenceEquals(oldIcon, nextIcon)) oldIcon.Dispose();
                if (oldTitle != null && !ReferenceEquals(oldTitle, nextTitle)) oldTitle.Dispose();
                if (oldSub != null && !ReferenceEquals(oldSub, nextSub)) oldSub.Dispose();
                if (oldBadge != null && !ReferenceEquals(oldBadge, nextBadge)) oldBadge.Dispose();

                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                if (_spec != null && _spec.Enabled)
                {
                    _isHovered = true;
                    Invalidate();
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _isHovered = false;
                _isPressed = false;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e != null && e.Button == MouseButtons.Left && _spec != null && _spec.Enabled)
                {
                    _isPressed = true;
                    Invalidate();
                }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                bool wasPressed = _isPressed;
                _isPressed = false;
                Invalidate();

                if (wasPressed
                    && _spec != null
                    && _spec.Enabled
                    && e != null
                    && e.Button == MouseButtons.Left
                    && ClientRectangle.Contains(e.Location))
                {
                    EventHandler<AiActionKind> handler = ActionClicked;
                    if (handler != null)
                    {
                        handler(this, _spec.Kind);
                    }
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                AppTheme theme = ThemeManager.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(theme.AiPanelBackground);

                if (_spec == null)
                {
                    return;
                }

                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                var cardRect = new Rectangle(1, 1, Math.Max(4, Width - 3), Math.Max(4, Height - 3));
                int cardRadius = DpiHelper.Scale(scale, 16);

                bool enabled = _spec.Enabled;
                Color fill = !enabled
                    ? theme.AiActionDisabledBackground
                    : (_isPressed
                        ? theme.AiCardPressedBackground
                        : (_isHovered ? theme.AiCardHoverBackground : theme.AiCardBackground));
                Color border = !enabled
                    ? theme.AiActionDisabledBorder
                    : ((_isPressed || _isHovered) ? theme.AiCardHoverBorder : theme.AiCardBorder);
                float borderW = enabled && (_isPressed || _isHovered)
                    ? Math.Max(1.5f, 1.8f * scale)
                    : Math.Max(1.2f, 1.4f * scale);

                using (GraphicsPath cardPath = ColorHelper.CreateRoundedRectPath(cardRect, cardRadius))
                using (var fillBrush = new SolidBrush(fill))
                using (var borderPen = new Pen(border, borderW))
                {
                    g.FillPath(fillBrush, cardPath);
                    g.DrawPath(borderPen, cardPath);
                }

                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 20);
                int iconSize = Math.Min(
                    Math.Max(28, cardRect.Height - AiPanelLayoutHelper.ScalePx(scale, uiScale, 20)),
                    AiPanelLayoutHelper.ScalePx(scale, uiScale, 56));
                int iconY = cardRect.Y + (cardRect.Height - iconSize) / 2;
                var iconRect = new Rectangle(cardRect.X + padX, iconY, iconSize, iconSize);
                int iconRadius = DpiHelper.Scale(scale, 13);

                Color iconBg = enabled ? theme.AiIconTileBackground : theme.AiActionDisabledBadgeBackground;
                Color iconFg = enabled ? theme.AiIconTileText : theme.AiActionDisabledText;
                using (GraphicsPath iconPath = ColorHelper.CreateRoundedRectPath(iconRect, iconRadius))
                using (var iconBrush = new SolidBrush(iconBg))
                {
                    g.FillPath(iconBrush, iconPath);
                }

                TextRenderer.DrawText(
                    g,
                    _spec.IconChar,
                    _iconFont,
                    iconRect,
                    iconFg,
                    TextFormatFlags.HorizontalCenter
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding);

                // 右上角小角标
                TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                Size badgeSize = TextRenderer.MeasureText(
                    g,
                    string.IsNullOrEmpty(_spec.BadgeText) ? "整份" : _spec.BadgeText,
                    _badgeFont,
                    new Size(int.MaxValue, int.MaxValue),
                    measureFlags);
                int badgePadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 10);
                int badgePadY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 4);
                int badgeW = badgeSize.Width + badgePadX * 2;
                int badgeH = badgeSize.Height + badgePadY * 2;
                int badgeMargin = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
                var badgeRect = new Rectangle(
                    Math.Max(iconRect.Right + 8, cardRect.Right - badgeMargin - badgeW),
                    cardRect.Y + badgeMargin,
                    badgeW,
                    badgeH);

                Color badgeBg = enabled ? theme.AiBadgeBackground : theme.AiActionDisabledBadgeBackground;
                Color badgeFg = enabled ? theme.AiBadgeText : theme.AiActionDisabledText;
                using (GraphicsPath badgePath = ColorHelper.CreateRoundedRectPath(badgeRect, Math.Max(4, badgeRect.Height / 2)))
                using (var badgeBrush = new SolidBrush(badgeBg))
                {
                    g.FillPath(badgeBrush, badgePath);
                }

                TextRenderer.DrawText(
                    g,
                    _spec.BadgeText,
                    _badgeFont,
                    badgeRect,
                    badgeFg,
                    TextFormatFlags.HorizontalCenter
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding);

                // 中间动作标题 + 副说明
                int textX = iconRect.Right + AiPanelLayoutHelper.ScalePx(scale, uiScale, 16);
                int titleRight = Math.Max(textX + 20, badgeRect.Left - AiPanelLayoutHelper.ScalePx(scale, uiScale, 8));
                int subRight = Math.Max(textX + 20, cardRect.Right - padX);

                int titleH = TextRenderer.MeasureText(g, "讲讲这份课件", _titleFont, new Size(int.MaxValue, int.MaxValue), measureFlags).Height;
                int subH = TextRenderer.MeasureText(g, "从头说一遍", _subtitleFont, new Size(int.MaxValue, int.MaxValue), measureFlags).Height;
                int lineGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 4);
                int stackH = titleH + lineGap + subH;
                int stackTop = cardRect.Y + Math.Max(8, (cardRect.Height - stackH) / 2);

                Color titleColor = enabled ? theme.PrimaryText : theme.AiActionDisabledText;
                Color subColor = enabled ? theme.MutedText : theme.AiActionDisabledText;

                var titleRect = new Rectangle(textX, stackTop, Math.Max(20, titleRight - textX), titleH);
                TextRenderer.DrawText(
                    g,
                    _spec.Title,
                    _titleFont,
                    titleRect,
                    titleColor,
                    TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding);

                var subRect = new Rectangle(textX, stackTop + titleH + lineGap, Math.Max(20, subRight - textX), subH);
                TextRenderer.DrawText(
                    g,
                    _spec.Subtitle,
                    _subtitleFont,
                    subRect,
                    subColor,
                    TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _iconFont.Dispose();
                    _titleFont.Dispose();
                    _subtitleFont.Dispose();
                    _badgeFont.Dispose();
                }

                base.Dispose(disposing);
            }
        }

        internal sealed class AiInputNoticeBarControl : Control
        {
            private Font _font;
            private string _message = string.Empty;
            private bool _isInfoStyle;

            public AiInputNoticeBarControl()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);

                _font = FontManager.CreateFont(17F, FontStyle.Bold);
                RefreshTheme();
            }

            public string MessageText
            {
                get { return _message; }
            }

            public bool IsInfoStyle
            {
                get { return _isInfoStyle; }
            }

            public void SetMessage(string message)
            {
                SetNotice(message, false);
            }

            public void SetNotice(string message, bool isInfoStyle)
            {
                string next = message ?? string.Empty;
                if (!string.Equals(_message, next, StringComparison.Ordinal) || _isInfoStyle != isInfoStyle)
                {
                    _message = next;
                    _isInfoStyle = isInfoStyle;
                    Invalidate();
                }
            }

            public void RefreshTheme()
            {
                BackColor = ThemeManager.Current.AiPanelBackground;
                Invalidate();
            }

            public void RebuildFonts()
            {
                Font old = _font;
                Font next = FontManager.CreateFont(17F, FontStyle.Bold);
                _font = next;
                if (old != null && !ReferenceEquals(old, next)) old.Dispose();
                Invalidate();
            }

            public void UpdateMetrics(int availableWidth)
            {
                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                string sample = string.IsNullOrEmpty(_message) ? AiPanelLogic.FreeAskTooShortHint : _message;
                int textH = TextRenderer.MeasureText(
                    sample,
                    _font,
                    new Size(Math.Max(80, availableWidth - AiPanelLayoutHelper.ScalePx(scale, uiScale, 28)), int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height;
                int padY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 8);
                int minH = AiPanelLayoutHelper.ScalePx(scale, uiScale, 38);
                int targetH = Math.Max(minH, textH + padY * 2);
                if (Height != targetH)
                {
                    Height = targetH;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                AppTheme theme = ThemeManager.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(theme.AiPanelBackground);

                if (string.IsNullOrEmpty(_message) || Width <= 8 || Height <= 8)
                {
                    return;
                }

                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                var rect = new Rectangle(1, 1, Math.Max(4, Width - 3), Math.Max(4, Height - 3));
                int radius = DpiHelper.Scale(scale, 10);

                Color fill = _isInfoStyle ? theme.AiWarnBoxBackground : theme.ErrorBackground;
                Color border = _isInfoStyle ? theme.AiWarnBoxBorder : theme.ErrorColor;
                Color fg = _isInfoStyle ? theme.AiWarnBoxTitleText : theme.ErrorColor;

                using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(rect, radius))
                using (var fillBrush = new SolidBrush(fill))
                using (var borderPen = new Pen(border, Math.Max(1.2f, 1.4f * scale)))
                {
                    g.FillPath(fillBrush, path);
                    g.DrawPath(borderPen, path);
                }

                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 14);
                var textRect = new Rectangle(padX, 0, Math.Max(20, Width - padX * 2), Height);
                TextRenderer.DrawText(
                    g,
                    _message,
                    _font,
                    textRect,
                    fg,
                    TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.WordBreak
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _font.Dispose();
                }

                base.Dispose(disposing);
            }
        }
    }
}
