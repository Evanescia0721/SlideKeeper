using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    internal enum AiResultScrollMode
    {
        Preserve = 0,
        Top = 1,
        LatestAskStripTop = 2,
        Bottom = 3
    }

    internal sealed class AiQuizOptionSelectionEventArgs : EventArgs
    {
        public AiQuizOptionSelectionEventArgs(int turnIndex, int optionIndex)
        {
            TurnIndex = turnIndex;
            OptionIndex = optionIndex;
        }

        public int TurnIndex { get; private set; }
        public int OptionIndex { get; private set; }
    }

    internal sealed class BackLinkControl : Control
    {
        private Font _font;
        private bool _isHovered;
        private bool _isPressed;

        public event EventHandler Clicked;

        public BackLinkControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);
            SetStyle(ControlStyles.StandardDoubleClick, false);

            Cursor = Cursors.Hand;
            _font = FontManager.CreateFont(AiPanelLayoutHelper.BackButtonFontSizePt, FontStyle.Bold);
            RefreshTheme();
            UpdateMetrics();
        }

        public void RefreshTheme()
        {
            BackColor = ThemeManager.Current.AiPanelBackground;
            Invalidate();
        }

        public void RebuildFonts()
        {
            Font old = _font;
            Font next = FontManager.CreateFont(AiPanelLayoutHelper.BackButtonFontSizePt, FontStyle.Bold);
            _font = next;
            if (old != null && !ReferenceEquals(old, next)) old.Dispose();
            UpdateMetrics();
        }

        public void UpdateMetrics()
        {
            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;
            Size txt = TextRenderer.MeasureText(
                AiPanelLogic.BackButtonText,
                _font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
            int padY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 5);
            int targetW = Math.Max(AiPanelLayoutHelper.ScalePx(scale, uiScale, 96), txt.Width + padX * 2);
            int targetH = Math.Max(AiPanelLayoutHelper.ScalePx(scale, uiScale, 36), txt.Height + padY * 2);
            Size = new Size(targetW, targetH);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _isHovered = true;
            Invalidate();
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
            if (e != null && e.Button == MouseButtons.Left)
            {
                _isPressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool fire = _pressedAndInside(e);
            _isPressed = false;
            Invalidate();

            if (fire)
            {
                EventHandler handler = Clicked;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        private bool _pressedAndInside(MouseEventArgs e)
        {
            return _isPressed && e != null && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            AppTheme theme = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(theme.AiPanelBackground);

            if (_isHovered || _isPressed)
            {
                var rect = new Rectangle(1, 1, Math.Max(4, Width - 3), Math.Max(4, Height - 3));
                Color fill = _isPressed ? theme.AiAttitudeBarBackground : theme.AiScopeRowBackground;
                using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(rect, Math.Max(4, rect.Height / 2)))
                using (var fillBrush = new SolidBrush(fill))
                {
                    g.FillPath(fillBrush, path);
                }
            }

            TextRenderer.DrawText(
                g,
                AiPanelLogic.BackButtonText,
                _font,
                ClientRectangle,
                theme.AccentClay,
                TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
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

    internal sealed class AiFollowUpBarControl : Panel
    {
        private const int MaxButtonSlots = 3;

        private readonly CapsuleButton[] _buttons;
        private readonly List<AiFollowUpBarOption> _activeOptions = new List<AiFollowUpBarOption>(MaxButtonSlots);
        private AiFollowUpRowMode _mode = AiFollowUpRowMode.PresetFallback;
        private string _prefixLabel = AiFollowUpVariants.PrefixLabel;
        private Font _prefixFont;
        private Font _buttonFont;
        private AiFollowUpBarLayoutMetrics _metrics;

        public event EventHandler<string> FollowUpRequested;
        public event EventHandler<string> SuggestedFollowUpRequested;

        public AiFollowUpBarControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            _buttons = new CapsuleButton[MaxButtonSlots];
            _prefixFont = FontManager.CreateFont(AiPanelLayoutHelper.FollowUpPrefixFontSizePt, FontStyle.Regular);
            _buttonFont = FontManager.CreateFont(AiPanelLayoutHelper.FollowUpPillFontSizePt, FontStyle.Regular);

            for (int i = 0; i < MaxButtonSlots; i++)
            {
                var btn = new CapsuleButton
                {
                    Text = string.Empty,
                    IsPill = true,
                    IsSelected = false,
                    MinHeightLogical = AiPanelLayoutHelper.FollowUpPillMinHeightLogical,
                    HorizontalPaddingLogical = 18,
                    BorderThicknessLogical = 1.6f,
                    Font = _buttonFont,
                    Visible = false
                };
                btn.Click += OnPillButtonClick;
                _buttons[i] = btn;
                Controls.Add(btn);
            }

            IReadOnlyList<AiFollowUpOption> defaults = AiFollowUpVariants.GetOptions();
            var defaultOpts = new List<AiFollowUpBarOption>(defaults.Count);
            for (int i = 0; i < defaults.Count; i++)
            {
                defaultOpts.Add(new AiFollowUpBarOption(defaults[i].Label, defaults[i].Variant, false));
            }

            BindSpec(new AiFollowUpRowSpec(AiFollowUpRowMode.PresetFallback, AiFollowUpVariants.PrefixLabel, defaultOpts));
            RefreshTheme();
        }

        internal CapsuleButton[] PillButtonsForTest
        {
            get
            {
                var active = new List<CapsuleButton>(_activeOptions.Count);
                for (int i = 0; i < _buttons.Length && i < _activeOptions.Count; i++)
                {
                    active.Add(_buttons[i]);
                }

                return active.ToArray();
            }
        }

        internal string PrefixLabelTextForTest
        {
            get { return _prefixLabel; }
        }

        internal AiFollowUpRowMode ModeForTest
        {
            get { return _mode; }
        }

        public void BindSpec(AiFollowUpRowSpec spec)
        {
            _activeOptions.Clear();
            if (spec == null || !spec.IsVisible)
            {
                _mode = AiFollowUpRowMode.Hidden;
                _prefixLabel = string.Empty;
            }
            else
            {
                _mode = spec.Mode;
                _prefixLabel = spec.PrefixLabel ?? string.Empty;
                for (int i = 0; i < spec.Options.Count && _activeOptions.Count < MaxButtonSlots; i++)
                {
                    if (spec.Options[i] != null)
                    {
                        _activeOptions.Add(spec.Options[i]);
                    }
                }
            }

            for (int i = 0; i < _buttons.Length; i++)
            {
                if (i < _activeOptions.Count)
                {
                    AiFollowUpBarOption opt = _activeOptions[i];
                    _buttons[i].Text = opt.Text;
                    _buttons[i].Tag = opt;
                    _buttons[i].Visible = true;
                }
                else
                {
                    _buttons[i].Text = string.Empty;
                    _buttons[i].Tag = null;
                    _buttons[i].Visible = false;
                }
            }

            UpdateMetrics();
        }

        public void RefreshTheme()
        {
            AppTheme theme = ThemeManager.Current;
            BackColor = theme.AiPanelBackground;
            for (int i = 0; i < _buttons.Length; i++)
            {
                CapsuleButton btn = _buttons[i];
                btn.IsPill = true;
                btn.UnselectedBackColor = theme.AiPillButtonFill;
                btn.UnselectedHoverBackColor = theme.AiPillButtonHoverFill;
                btn.UnselectedBorderColor = theme.AiPillButtonBorder;
                btn.UnselectedHoverBorderColor = theme.AccentClayDark;
                btn.UnselectedForeColor = theme.AiPillButtonText;
                btn.UnselectedHoverForeColor = theme.AccentClayDark;
                btn.Invalidate();
            }

            Invalidate();
        }

        public void RebuildFonts()
        {
            Font oldPrefix = _prefixFont;
            Font oldButton = _buttonFont;

            Font nextPrefix = FontManager.CreateFont(AiPanelLayoutHelper.FollowUpPrefixFontSizePt, FontStyle.Regular);
            Font nextButton = FontManager.CreateFont(AiPanelLayoutHelper.FollowUpPillFontSizePt, FontStyle.Regular);

            _prefixFont = nextPrefix;
            _buttonFont = nextButton;

            for (int i = 0; i < _buttons.Length; i++)
            {
                _buttons[i].Font = nextButton;
            }

            if (oldPrefix != null && !ReferenceEquals(oldPrefix, nextPrefix)) oldPrefix.Dispose();
            if (oldButton != null && !ReferenceEquals(oldButton, nextButton)) oldButton.Dispose();

            UpdateMetrics();
        }

        public void UpdateMetrics()
        {
            int activeCount = Math.Min(_buttons.Length, _activeOptions.Count);
            var pillW = new int[activeCount];
            var pillH = new int[activeCount];
            for (int i = 0; i < activeCount; i++)
            {
                _buttons[i].UpdateAutoMetrics();
                pillW[i] = _buttons[i].Width;
                pillH[i] = _buttons[i].Height;
            }

            Size prefixSize = string.IsNullOrEmpty(_prefixLabel)
                ? Size.Empty
                : TextRenderer.MeasureText(
                    _prefixLabel,
                    _prefixFont,
                    new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;

            AiFollowUpBarLayoutMetrics metrics = AiPanelLayoutHelper.ComputeFollowUpBarLayout(
                ClientSize.Width,
                scale,
                uiScale,
                prefixSize.Width,
                prefixSize.Height,
                pillW,
                pillH);
            _metrics = metrics;

            if (Height != metrics.TotalHeight)
            {
                Height = metrics.TotalHeight;
            }

            if (ClientSize.Width > 0 && metrics.PillRects != null)
            {
                for (int i = 0; i < activeCount && i < metrics.PillRects.Length; i++)
                {
                    AiLayoutRect r = metrics.PillRects[i];
                    _buttons[i].MinimumSize = Size.Empty;
                    _buttons[i].SetBounds(r.X, r.Y, r.Width, r.Height);
                }
            }

            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            UpdateMetrics();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            AppTheme theme = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.Clear(theme.AiPanelBackground);

            int divH = Math.Max(1, _metrics.DividerHeight);
            using (var divBrush = new SolidBrush(theme.AiDividerColor))
            {
                g.FillRectangle(divBrush, 0, 0, Width, divH);
            }

            if (_metrics.ShowPrefixLabel && _metrics.PrefixRect.Width > 0 && !string.IsNullOrEmpty(_prefixLabel))
            {
                var pRect = new Rectangle(
                    _metrics.PrefixRect.X,
                    _metrics.PrefixRect.Y,
                    _metrics.PrefixRect.Width + 4,
                    _metrics.PrefixRect.Height + 2);
                TextRenderer.DrawText(
                    g,
                    _prefixLabel,
                    _prefixFont,
                    pRect,
                    theme.AiFollowUpLabelText,
                    TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                for (int i = 0; i < _buttons.Length; i++)
                {
                    _buttons[i].Click -= OnPillButtonClick;
                    _buttons[i].Dispose();
                }

                _prefixFont.Dispose();
                _buttonFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private void OnPillButtonClick(object sender, EventArgs e)
        {
            var btn = sender as CapsuleButton;
            var opt = btn != null ? btn.Tag as AiFollowUpBarOption : null;
            if (opt == null)
            {
                return;
            }

            if (opt.IsSuggested)
            {
                if (!string.IsNullOrWhiteSpace(opt.Text))
                {
                    SuggestedFollowUpRequested?.Invoke(this, opt.Text);
                }
                return;
            }

            if (!string.IsNullOrWhiteSpace(opt.Variant))
            {
                FollowUpRequested?.Invoke(this, opt.Variant);
            }
        }
    }

    internal sealed class AiResultViewControl : Panel
    {
        private enum HitTargetKind
        {
            None = 0,
            HintToggle2 = 1,
            HintToggle3 = 2,
            QuizOption = 3,
            QuizNext = 4,
            StatusSwitchMethod = 5,
            StatusRetry = 6,
            StatusViewCache = 7
        }

        private struct HitRegion
        {
            public HitTargetKind Kind;
            public int TurnIndex;
            public int Index;
            public Rectangle ContentRect;

            public bool Matches(HitRegion other)
            {
                return Kind == other.Kind && TurnIndex == other.TurnIndex && Index == other.Index;
            }
        }

        private sealed class ResultBodyCanvas : Panel
        {
            private enum CachedBlockKind
            {
                AskStrip = 0,
                ResultCard = 1,
                Status = 2
            }

            private sealed class CachedTextBlock
            {
                public List<string> Lines;
                public int X;
                public int Y;
                public int MaxWidth;
                public int LinePitch;
            }

            private sealed class CachedHintLayerItem
            {
                public int LayerNumber;
                public Rectangle BoxRect;
                public int StripeWidth;
                public string Title;
                public Rectangle TitleRect;
                public List<string> BodyLines;
                public int BodyX;
                public int BodyY;
                public int BodyWidth;
                public int BodyPitch;
                public bool DrawBorder;
            }

            private sealed class CachedHintToggleItem
            {
                public HitTargetKind Kind;
                public Rectangle Rect;
                public string Text;
                public bool Expanded;
            }

            private sealed class CachedQuizOptionItem
            {
                public int OptionIndex;
                public Rectangle Rect;
                public List<string> Lines;
                public int TextX;
                public int TextY;
                public int TextWidth;
                public int LinePitch;
                public bool UseBoldFont;
                public bool Answered;
                public bool IsPickedOption;
                public bool IsCorrectOption;
                public string RightTag;
                public Rectangle RightTagRect;
                public Rectangle GlyphRect;
                public bool DrawCheckGlyph;
                public bool DrawCrossGlyph;
            }

            private sealed class CachedQuizExplainItem
            {
                public Rectangle BoxRect;
                public bool PickedCorrect;
                public string FeedbackLabel;
                public Rectangle FeedbackRect;
                public Rectangle CheckRect;
                public List<string> Lines;
                public int TextX;
                public int TextY;
                public int TextWidth;
                public int LinePitch;
            }

            private sealed class CachedQuizSummaryItem
            {
                public Rectangle BoxRect;
                public List<string> Lines;
                public int TextX;
                public int TextY;
                public int TextWidth;
                public int LinePitch;
            }

            private sealed class CachedKeyPointItem
            {
                public string NumberText;
                public Rectangle CircleRect;
                public List<string> Lines;
                public int TextX;
                public int TextY;
                public int TextWidth;
                public int LinePitch;
            }

            private sealed class CachedPitfallLine
            {
                public List<string> Lines;
                public int X;
                public int Y;
                public int Width;
                public int Pitch;
            }

            private sealed class CachedStatusButtonItem
            {
                public HitTargetKind Kind;
                public Rectangle Rect;
                public string Text;
                public bool IsHollowPill;
            }

            private sealed class CachedStreamBlock
            {
                public string CacheId;
                public string CacheSignature;
                public CachedBlockKind Kind;
                public int TurnIndex;
                public int BlockX;
                public int BlockWidth;
                public int Height;
                public int PlacedTopY;
                public int PlacedBottomY { get { return PlacedTopY + Height; } }
                public int Radius;
                public float Scale;
                public float UiScale;
                public List<HitRegion> LocalHitRegions = new List<HitRegion>();

                // AskStrip 数据
                public Rectangle AskBadgeRect;
                public List<string> AskQuestionLines;
                public int AskTextX;
                public int AskTextY;
                public int AskTextWidth;
                public int AskLinePitch;
                public string AskSourceText;
                public Rectangle AskSourceRect;

                // ResultCard 数据
                public AiParsedResultKind CardResultKind;
                public bool HasCardHeader;
                public string CardTitle;
                public Rectangle CardTitleRect;
                public bool CardShowCacheBadge;
                public Rectangle CardCacheBadgeRect;
                public string CardQuizProgressText;
                public Rectangle CardQuizProgressRect;
                public Rectangle CardHeaderDividerRect;

                // Explain / FreeAsk
                public List<CachedTextBlock> ExplainParagraphs;
                public bool HasTakeaway;
                public Rectangle TakeawayBoxRect;
                public int TakeawayStripeWidth;
                public List<string> TakeawayLines;
                public int TakeawayTextX;
                public int TakeawayTextY;
                public int TakeawayTextWidth;
                public int TakeawayLinePitch;

                // Hint
                public List<CachedHintLayerItem> HintLayers;
                public List<CachedHintToggleItem> HintToggles;

                // Quiz
                public List<string> QuizStemLines;
                public int QuizStemX;
                public int QuizStemY;
                public int QuizStemWidth;
                public int QuizStemPitch;
                public List<CachedQuizOptionItem> QuizOptions;
                public CachedQuizExplainItem QuizExplain;
                public Rectangle QuizNextButtonRect;
                public CachedQuizSummaryItem QuizSummary;

                // KeyPoints
                public List<CachedKeyPointItem> KeyPointRows;
                public Rectangle PitfallsBoxRect;
                public Rectangle PitfallsTitleRect;
                public List<CachedPitfallLine> PitfallLines;

                // Status
                public AiResultPhase StatusPhase;
                public bool StatusIsStandalone;
                public Rectangle StatusIconRect;
                public List<string> StatusMainLines;
                public int StatusMainY;
                public int StatusMainPitch;
                public List<string> StatusSlowLines;
                public int StatusSlowY;
                public int StatusSlowPitch;
                public int StatusViewportWidth;
                public List<CachedStatusButtonItem> StatusButtons;
            }

            private readonly VScrollBar _scrollBar;
            private readonly Timer _animTimer;
            private readonly List<HitRegion> _hitRegions = new List<HitRegion>();
            private readonly List<CachedStreamBlock> _placedBlocks = new List<CachedStreamBlock>();
            private readonly Dictionary<string, CachedStreamBlock> _blockCache = new Dictionary<string, CachedStreamBlock>(StringComparer.Ordinal);
            private readonly List<AiSessionTurn> _turnsSnapshot = new List<AiSessionTurn>();

            private AiSessionTurn _pendingTurnSnapshot;
            private AiScopeEntryMode _entryMode = AiScopeEntryMode.None;
            private int _selectedPageNumber;
            private bool _hasCachedHistory;

            private Font _bodyFont;
            private Font _subHeadingFont;
            private Font _stemFont;
            private Font _optionFont;
            private Font _optionBoldFont;
            private Font _badgeFont;
            private Font _statusMsgFont;
            private Font _statusBtnFont;
            private Font _cardTitleFont;
            private Font _cardBadgeFont;
            private Font _cardProgressFont;
            private Font _askBadgeFont;
            private Font _askTextFont;

            private int _fontVersion = 1;
            private int _cachedEffectiveWidth;
            private bool _layoutDirty = true;
            private int _scrollOffsetY;
            // 放大可能使末尾暂时无法顶对齐；保留原偏移，直到用户滚动或内容变化。
            private int? _resizeAnchor;
            private int _contentHeight;
            private int _angleDeg;
            private HitRegion _hoverTarget;
            private HitRegion _pressedTarget;
            private bool _mouseDown;
            private bool _isDragging;
            private int _dragStartY;
            private int _lastDragY;
            private bool _syncingScroll;

            private AiResultScrollMode _pendingScrollMode = AiResultScrollMode.Preserve;
            private int _pendingEnsureTurnVisible;

            private int _layoutMeasurePassCount;
            private int _paintMeasureCallCount;
            private int _lastPaintedBlockCount;
            private int _lastSkippedBlockCount;

            public event EventHandler<int> HintStep2ToggleRequested;
            public event EventHandler<int> HintStep3ToggleRequested;
            public event EventHandler<AiQuizOptionSelectionEventArgs> QuizOptionSelected;
            public event EventHandler<int> QuizNextRequested;
            public event EventHandler SwitchMethodRequested;
            public event EventHandler RetryRequested;
            public event EventHandler ViewCachedHistoryRequested;

            public ResultBodyCanvas()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);
                SetStyle(ControlStyles.StandardDoubleClick, false);

                CreateFonts();

                _scrollBar = new VScrollBar
                {
                    Dock = DockStyle.Right,
                    Visible = false,
                    TabStop = false
                };
                _scrollBar.ValueChanged += OnScrollBarValueChanged;
                Controls.Add(_scrollBar);

                _animTimer = new Timer { Interval = 80 };
                _animTimer.Tick += OnAnimTimerTick;

                RefreshTheme();
            }

            public int LastContentHeight
            {
                get { return _contentHeight; }
            }

            public int ScrollOffsetY
            {
                get { return _scrollOffsetY; }
            }

            internal int LayoutMeasurePassCountForTest
            {
                get { return _layoutMeasurePassCount; }
            }

            internal int PaintMeasureCallCountForTest
            {
                get { return _paintMeasureCallCount; }
            }

            internal int LastPaintedBlockCountForTest
            {
                get { return _lastPaintedBlockCount; }
            }

            internal int LastSkippedBlockCountForTest
            {
                get { return _lastSkippedBlockCount; }
            }

            internal int CachedBlockCountForTest
            {
                get { return _placedBlocks.Count; }
            }

            public void BindLogicState(
                AiPanelLogic logic,
                bool hasCachedHistory,
                bool isVisibleInHost,
                AiResultScrollMode scrollMode,
                int ensureTurnVisible = 0)
            {
                _resizeAnchor = null;
                _turnsSnapshot.Clear();
                if (logic != null && logic.CompletedTurns != null)
                {
                    for (int i = 0; i < logic.CompletedTurns.Count; i++)
                    {
                        if (logic.CompletedTurns[i] != null)
                        {
                            _turnsSnapshot.Add(logic.CompletedTurns[i]);
                        }
                    }
                }

                _pendingTurnSnapshot = logic != null ? logic.PendingTurn : null;
                _entryMode = logic != null ? logic.EntryMode : AiScopeEntryMode.None;
                _selectedPageNumber = logic != null ? logic.SelectedPageNumber : 0;
                _hasCachedHistory = hasCachedHistory;

                if (scrollMode != AiResultScrollMode.Preserve)
                {
                    _pendingScrollMode = scrollMode;
                }

                if (ensureTurnVisible > 0)
                {
                    _pendingEnsureTurnVisible = ensureTurnVisible;
                }

                _hoverTarget = default(HitRegion);
                _pressedTarget = default(HitRegion);

                AiResultPhase activePhase = logic != null ? logic.ResultPhase : AiResultPhase.None;
                bool shouldAnimate = isVisibleInHost && (activePhase == AiResultPhase.Loading || activePhase == AiResultPhase.Slow);
                SetAnimating(shouldAnimate);

                _layoutDirty = true;
                EnsureLayoutValid();
                Invalidate();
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
                DisposeFonts();
                CreateFonts();
                _fontVersion++;
                _blockCache.Clear();
                _layoutDirty = true;
                EnsureLayoutValid();
                Invalidate();
            }

            public void ScrollByDelta(int deltaY)
            {
                if (deltaY == 0 || !_scrollBar.Visible)
                {
                    return;
                }

                int viewportH = Math.Max(1, ClientSize.Height);
                int maxScroll = Math.Max(0, _contentHeight - viewportH);
                int next = Math.Max(0, Math.Min(maxScroll, _scrollOffsetY + deltaY));
                if (next != _scrollOffsetY)
                {
                    _resizeAnchor = null;
                    _scrollOffsetY = next;
                    SyncScrollBar();
                    Invalidate();
                }
            }

            public void ScrollToOffset(int offsetY)
            {
                EnsureLayoutValid();
                int viewportH = Math.Max(1, ClientSize.Height);
                int maxScroll = Math.Max(0, _contentHeight - viewportH);
                int clamped = Math.Max(0, Math.Min(maxScroll, offsetY));
                if (_scrollOffsetY != clamped)
                {
                    _resizeAnchor = null;
                    _scrollOffsetY = clamped;
                    SyncScrollBar();
                    Invalidate();
                }
            }

            public void ScrollToBottom()
            {
                EnsureLayoutValid();
                int viewportH = Math.Max(1, ClientSize.Height);
                int maxScroll = Math.Max(0, _contentHeight - viewportH);
                if (_scrollOffsetY != maxScroll)
                {
                    _resizeAnchor = null;
                    _scrollOffsetY = maxScroll;
                    SyncScrollBar();
                    Invalidate();
                }
            }

            internal int GetAskStripTopYForTest(int turnIndex)
            {
                EnsureLayoutValid();
                for (int i = 0; i < _placedBlocks.Count; i++)
                {
                    CachedStreamBlock b = _placedBlocks[i];
                    if (b.Kind == CachedBlockKind.AskStrip && b.TurnIndex == turnIndex)
                    {
                        return b.PlacedTopY;
                    }
                }

                return -1;
            }

            internal int GetCardTopYForTest(int turnIndex)
            {
                EnsureLayoutValid();
                for (int i = 0; i < _placedBlocks.Count; i++)
                {
                    CachedStreamBlock b = _placedBlocks[i];
                    if (b.Kind == CachedBlockKind.ResultCard && b.TurnIndex == turnIndex)
                    {
                        return b.PlacedTopY;
                    }
                }

                return -1;
            }

            internal Rectangle GetHitRectForTest(string targetKey, int index)
            {
                return GetHitRectForTest(0, targetKey, index);
            }

            internal Rectangle GetHitRectForTest(int turnIndex, string targetKey, int index)
            {
                EnsureLayoutValid();
                HitTargetKind expectedKind;
                switch (targetKey)
                {
                    case "hint2":
                        expectedKind = HitTargetKind.HintToggle2;
                        break;
                    case "hint3":
                        expectedKind = HitTargetKind.HintToggle3;
                        break;
                    case "quiz_option":
                        expectedKind = HitTargetKind.QuizOption;
                        break;
                    case "quiz_next":
                        expectedKind = HitTargetKind.QuizNext;
                        break;
                    case "switch_method":
                        expectedKind = HitTargetKind.StatusSwitchMethod;
                        break;
                    case "retry":
                        expectedKind = HitTargetKind.StatusRetry;
                        break;
                    case "view_cache":
                        expectedKind = HitTargetKind.StatusViewCache;
                        break;
                    default:
                        return Rectangle.Empty;
                }

                for (int i = _hitRegions.Count - 1; i >= 0; i--)
                {
                    HitRegion hr = _hitRegions[i];
                    if (hr.Kind == expectedKind
                        && hr.Index == index
                        && (turnIndex <= 0 || hr.TurnIndex == turnIndex))
                    {
                        return hr.ContentRect;
                    }
                }

                return Rectangle.Empty;
            }

            internal bool SimulateClickAtClientPointForTest(Point clientPt)
            {
                EnsureLayoutValid();
                HitRegion hit = HitTest(clientPt);
                if (hit.Kind == HitTargetKind.None)
                {
                    return false;
                }

                DispatchHit(hit);
                return true;
            }

            protected override void OnResize(EventArgs eventargs)
            {
                base.OnResize(eventargs);
                if (_pendingScrollMode == AiResultScrollMode.Preserve && _pendingEnsureTurnVisible == 0)
                {
                    if (!_resizeAnchor.HasValue) _resizeAnchor = _scrollOffsetY;
                    _scrollOffsetY = _resizeAnchor.Value;
                }
                _layoutDirty = true;
                EnsureLayoutValid();
                Invalidate();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                if (e == null || e.Delta == 0 || !_scrollBar.Visible)
                {
                    return;
                }

                int step = Math.Max(36, DpiHelper.Scale(this, 48));
                int delta = (int)Math.Round((-e.Delta / 120.0) * step);
                if (delta == 0)
                {
                    delta = e.Delta > 0 ? -step : step;
                }

                ScrollByDelta(delta);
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
                        _pressedTarget = default(HitRegion);
                        Invalidate();
                    }

                    if (_isDragging)
                    {
                        int deltaY = screenY - _lastDragY;
                        _lastDragY = screenY;
                        if (deltaY != 0)
                        {
                            ScrollByDelta(-deltaY);
                        }
                    }

                    return;
                }

                HitRegion hit = HitTest(e.Location);
                Cursor = hit.Kind != HitTargetKind.None ? Cursors.Hand : Cursors.Default;
                if (!_hoverTarget.Matches(hit))
                {
                    _hoverTarget = hit;
                    Invalidate();
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hoverTarget = default(HitRegion);
                if (!_mouseDown)
                {
                    _pressedTarget = default(HitRegion);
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
                _pressedTarget = HitTest(e.Location);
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
                HitRegion pressed = _pressedTarget;
                _mouseDown = false;
                _isDragging = false;
                _pressedTarget = default(HitRegion);
                Invalidate();

                if (wasDown && !wasDragging && ClientRectangle.Contains(e.Location))
                {
                    HitRegion released = HitTest(e.Location);
                    if (pressed.Kind != HitTargetKind.None && pressed.Matches(released))
                    {
                        DispatchHit(released);
                    }
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                // 低配性能红线：OnPaint 禁止做文本测算，只绘制视口内（含一屏缓冲）已缓存的块
                int measureBefore = _layoutMeasurePassCount;
                AppTheme theme = ThemeManager.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(theme.AiPanelBackground);

                int viewportH = Math.Max(1, ClientSize.Height);
                int bufferH = viewportH;
                int visTop = _scrollOffsetY - bufferH;
                int visBottom = _scrollOffsetY + viewportH + bufferH;

                int painted = 0;
                int skipped = 0;
                for (int i = 0; i < _placedBlocks.Count; i++)
                {
                    CachedStreamBlock block = _placedBlocks[i];
                    if (block.PlacedBottomY < visTop || block.PlacedTopY > visBottom)
                    {
                        skipped++;
                        continue;
                    }

                    DrawCachedBlock(g, theme, block);
                    painted++;
                }

                _lastPaintedBlockCount = painted;
                _lastSkippedBlockCount = skipped;
                _paintMeasureCallCount += Math.Max(0, _layoutMeasurePassCount - measureBefore);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _animTimer.Stop();
                    _animTimer.Tick -= OnAnimTimerTick;
                    _animTimer.Dispose();
                    _scrollBar.ValueChanged -= OnScrollBarValueChanged;
                    _scrollBar.Dispose();
                    DisposeFonts();
                }

                base.Dispose(disposing);
            }

            private void CreateFonts()
            {
                _bodyFont = FontManager.CreateFont(AiPanelLayoutHelper.ResultBodyFontSizePt, FontStyle.Regular);
                _subHeadingFont = FontManager.CreateFont(AiPanelLayoutHelper.ResultSubHeadingFontSizePt, FontStyle.Bold);
                _stemFont = FontManager.CreateFont(AiPanelLayoutHelper.QuizStemFontSizePt, FontStyle.Bold);
                _optionFont = FontManager.CreateFont(AiPanelLayoutHelper.QuizOptionFontSizePt, FontStyle.Regular);
                _optionBoldFont = FontManager.CreateFont(AiPanelLayoutHelper.QuizOptionFontSizePt, FontStyle.Bold);
                _badgeFont = FontManager.CreateFont(17F, FontStyle.Bold);
                _statusMsgFont = FontManager.CreateFont(AiPanelLayoutHelper.StatusMessageFontSizePt, FontStyle.Regular);
                _statusBtnFont = FontManager.CreateFont(AiPanelLayoutHelper.StatusButtonFontSizePt, FontStyle.Bold);
                _cardTitleFont = FontManager.CreateFont(18.5F, FontStyle.Bold);
                _cardBadgeFont = FontManager.CreateFont(AiPanelLayoutHelper.CacheBadgeFontSizePt, FontStyle.Regular);
                _cardProgressFont = FontManager.CreateFont(AiPanelLayoutHelper.QuizProgressFontSizePt, FontStyle.Regular);
                _askBadgeFont = FontManager.CreateFont(AiPanelLayoutHelper.AskBadgeFontSizePt, FontStyle.Bold);
                _askTextFont = FontManager.CreateFont(AiPanelLayoutHelper.AskStripTextFontSizePt, FontStyle.Regular);
            }

            private void DisposeFonts()
            {
                if (_bodyFont != null) _bodyFont.Dispose();
                if (_subHeadingFont != null) _subHeadingFont.Dispose();
                if (_stemFont != null) _stemFont.Dispose();
                if (_optionFont != null) _optionFont.Dispose();
                if (_optionBoldFont != null) _optionBoldFont.Dispose();
                if (_badgeFont != null) _badgeFont.Dispose();
                if (_statusMsgFont != null) _statusMsgFont.Dispose();
                if (_statusBtnFont != null) _statusBtnFont.Dispose();
                if (_cardTitleFont != null) _cardTitleFont.Dispose();
                if (_cardBadgeFont != null) _cardBadgeFont.Dispose();
                if (_cardProgressFont != null) _cardProgressFont.Dispose();
                if (_askBadgeFont != null) _askBadgeFont.Dispose();
                if (_askTextFont != null) _askTextFont.Dispose();
            }

            private void OnAnimTimerTick(object sender, EventArgs e)
            {
                _angleDeg = (_angleDeg + 30) % 360;
                Invalidate();
            }

            private void OnScrollBarValueChanged(object sender, EventArgs e)
            {
                if (_syncingScroll)
                {
                    return;
                }

                if (_scrollOffsetY != _scrollBar.Value)
                {
                    _resizeAnchor = null;
                    _scrollOffsetY = _scrollBar.Value;
                    Invalidate();
                }
            }

            private HitRegion HitTest(Point clientPt)
            {
                int contentY = clientPt.Y + _scrollOffsetY;
                var pt = new Point(clientPt.X, contentY);
                for (int i = _hitRegions.Count - 1; i >= 0; i--)
                {
                    if (_hitRegions[i].ContentRect.Contains(pt))
                    {
                        return _hitRegions[i];
                    }
                }

                return default(HitRegion);
            }

            private void DispatchHit(HitRegion hit)
            {
                switch (hit.Kind)
                {
                    case HitTargetKind.HintToggle2:
                        HintStep2ToggleRequested?.Invoke(this, hit.TurnIndex);
                        break;
                    case HitTargetKind.HintToggle3:
                        HintStep3ToggleRequested?.Invoke(this, hit.TurnIndex);
                        break;
                    case HitTargetKind.QuizOption:
                        QuizOptionSelected?.Invoke(this, new AiQuizOptionSelectionEventArgs(hit.TurnIndex, hit.Index));
                        break;
                    case HitTargetKind.QuizNext:
                        QuizNextRequested?.Invoke(this, hit.TurnIndex);
                        break;
                    case HitTargetKind.StatusSwitchMethod:
                        SwitchMethodRequested?.Invoke(this, EventArgs.Empty);
                        break;
                    case HitTargetKind.StatusRetry:
                        RetryRequested?.Invoke(this, EventArgs.Empty);
                        break;
                    case HitTargetKind.StatusViewCache:
                        ViewCachedHistoryRequested?.Invoke(this, EventArgs.Empty);
                        break;
                }
            }

            private void EnsureLayoutValid()
            {
                if (IsDisposed || ClientSize.Width <= 0)
                {
                    return;
                }

                if (!_layoutDirty)
                {
                    return;
                }

                if (!IsHandleCreated)
                {
                    ComputeAndPlaceCachedBlocks(null);
                    return;
                }

                try
                {
                    using (Graphics g = CreateGraphics())
                    {
                        ComputeAndPlaceCachedBlocks(g);
                    }
                }
                catch
                {
                    ComputeAndPlaceCachedBlocks(null);
                }
            }

            private void ComputeAndPlaceCachedBlocks(Graphics g)
            {
                int fullW = Math.Max(80, Width);
                int viewportH = Math.Max(1, ClientSize.Height);
                int scrollBarW = _scrollBar.Width > 0 ? _scrollBar.Width : SystemInformation.VerticalScrollBarWidth;
                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;

                int firstTryW = (_cachedEffectiveWidth > 0 && _cachedEffectiveWidth < fullW)
                    ? Math.Max(80, fullW - scrollBarW)
                    : fullW;

                List<CachedStreamBlock> built;
                int totalH = BuildAndMeasureStreamBlocks(g, firstTryW, viewportH, scale, uiScale, out built);
                bool needScroll = totalH > viewportH;
                int targetW = needScroll ? Math.Max(80, fullW - scrollBarW) : fullW;

                if (targetW != firstTryW)
                {
                    totalH = BuildAndMeasureStreamBlocks(g, targetW, viewportH, scale, uiScale, out built);
                }

                _cachedEffectiveWidth = targetW;
                _placedBlocks.Clear();
                _placedBlocks.AddRange(built);
                _contentHeight = totalH;

                _hitRegions.Clear();
                for (int i = 0; i < _placedBlocks.Count; i++)
                {
                    CachedStreamBlock b = _placedBlocks[i];
                    for (int h = 0; h < b.LocalHitRegions.Count; h++)
                    {
                        HitRegion localHr = b.LocalHitRegions[h];
                        _hitRegions.Add(new HitRegion
                        {
                            Kind = localHr.Kind,
                            TurnIndex = localHr.TurnIndex,
                            Index = localHr.Index,
                            ContentRect = new Rectangle(
                                localHr.ContentRect.X,
                                b.PlacedTopY + localHr.ContentRect.Y,
                                localHr.ContentRect.Width,
                                localHr.ContentRect.Height)
                        });
                    }
                }

                _layoutDirty = false;
                ApplyPendingScroll(viewportH, scale, uiScale);
                SyncScrollBar();
            }

            private void ApplyPendingScroll(int viewportH, float scale, float uiScale)
            {
                if (ClientSize.Width <= 0 || ClientSize.Height <= 0)
                {
                    return;
                }

                int topPad = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
                int maxScroll = Math.Max(0, _contentHeight - viewportH);

                if (_pendingScrollMode == AiResultScrollMode.Top)
                {
                    _scrollOffsetY = 0;
                    _pendingScrollMode = AiResultScrollMode.Preserve;
                    _pendingEnsureTurnVisible = 0;
                    return;
                }

                if (_pendingScrollMode == AiResultScrollMode.Bottom)
                {
                    _scrollOffsetY = maxScroll;
                    _pendingScrollMode = AiResultScrollMode.Preserve;
                    _pendingEnsureTurnVisible = 0;
                    return;
                }

                if (_pendingScrollMode == AiResultScrollMode.LatestAskStripTop)
                {
                    int targetY = 0;
                    if (_turnsSnapshot.Count > 1)
                    {
                        AiSessionTurn latest = _turnsSnapshot[_turnsSnapshot.Count - 1];
                        if (latest != null)
                        {
                            for (int i = _placedBlocks.Count - 1; i >= 0; i--)
                            {
                                CachedStreamBlock b = _placedBlocks[i];
                                if (b.Kind == CachedBlockKind.AskStrip && b.TurnIndex == latest.TurnIndex)
                                {
                                    targetY = Math.Max(0, b.PlacedTopY - topPad);
                                    break;
                                }
                            }
                        }
                    }

                    _scrollOffsetY = Math.Max(0, Math.Min(maxScroll, targetY));
                    _pendingScrollMode = AiResultScrollMode.Preserve;
                    _pendingEnsureTurnVisible = 0;
                    return;
                }

                if (_pendingEnsureTurnVisible > 0)
                {
                    int turnIdx = _pendingEnsureTurnVisible;
                    _pendingEnsureTurnVisible = 0;
                    for (int i = 0; i < _placedBlocks.Count; i++)
                    {
                        CachedStreamBlock b = _placedBlocks[i];
                        if (b.Kind == CachedBlockKind.ResultCard && b.TurnIndex == turnIdx)
                        {
                            if (b.PlacedBottomY > _scrollOffsetY + viewportH)
                            {
                                int desired = Math.Min(
                                    Math.Max(0, b.PlacedTopY - topPad),
                                    Math.Max(0, b.PlacedBottomY - viewportH + topPad));
                                _scrollOffsetY = Math.Max(_scrollOffsetY, Math.Min(maxScroll, desired));
                            }
                            break;
                        }
                    }
                }

                _scrollOffsetY = Math.Max(0, Math.Min(maxScroll, _scrollOffsetY));
            }

            private int BuildAndMeasureStreamBlocks(
                Graphics g,
                int viewportW,
                int viewportH,
                float scale,
                float uiScale,
                out List<CachedStreamBlock> blocks)
            {
                blocks = new List<CachedStreamBlock>();
                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, AiPanelLayoutHelper.PanelPadXLogical);
                int availW = Math.Max(80, viewportW - padX * 2);
                int topPad = AiPanelLayoutHelper.ScalePx(scale, uiScale, 8);
                int bottomPad = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
                int blockGap = AiPanelLayoutHelper.ComputeStreamBlockGap(scale, uiScale);

                for (int i = 0; i < _turnsSnapshot.Count; i++)
                {
                    AiSessionTurn turn = _turnsSnapshot[i];
                    if (turn == null || turn.Phase != AiResultPhase.Ready || turn.ParsedResult == null || !turn.ParsedResult.IsSuccess)
                    {
                        continue;
                    }

                    if (turn.HasAskStrip)
                    {
                        blocks.Add(GetOrBuildAskStripBlock(g, turn, padX, availW, scale, uiScale));
                    }

                    blocks.Add(GetOrBuildResultCardBlock(g, turn, padX, availW, scale, uiScale));
                }

                if (_pendingTurnSnapshot != null)
                {
                    bool standaloneCentered = _turnsSnapshot.Count == 0 && !_pendingTurnSnapshot.HasAskStrip;
                    if (_pendingTurnSnapshot.HasAskStrip)
                    {
                        blocks.Add(GetOrBuildAskStripBlock(g, _pendingTurnSnapshot, padX, availW, scale, uiScale));
                    }

                    blocks.Add(GetOrBuildStatusBlock(
                        g,
                        _pendingTurnSnapshot,
                        standaloneCentered,
                        viewportW,
                        viewportH,
                        padX,
                        availW,
                        scale,
                        uiScale));
                }

                if (blocks.Count == 0)
                {
                    return 0;
                }

                if (blocks.Count == 1 && blocks[0].Kind == CachedBlockKind.Status && blocks[0].StatusIsStandalone)
                {
                    blocks[0].PlacedTopY = 0;
                    return blocks[0].Height;
                }

                int y = topPad;
                for (int i = 0; i < blocks.Count; i++)
                {
                    CachedStreamBlock b = blocks[i];
                    b.PlacedTopY = y;
                    y += b.Height;
                    if (i + 1 < blocks.Count)
                    {
                        y += blockGap;
                    }
                }

                return y + bottomPad;
            }

            private CachedStreamBlock GetOrBuildAskStripBlock(
                Graphics g,
                AiSessionTurn turn,
                int blockX,
                int blockWidth,
                float scale,
                float uiScale)
            {
                string sourceLabel = string.Equals(turn.FollowUpSource, "typed", StringComparison.OrdinalIgnoreCase)
                    ? AiPanelLogic.AskSourceTypedText
                    : AiPanelLogic.AskSourcePickedText;
                string qText = (turn.QuestionText ?? string.Empty).Trim();
                string cacheId = "ask:" + turn.TurnIndex.ToString(CultureInfo.InvariantCulture);
                string signature = string.Format(
                    CultureInfo.InvariantCulture,
                    "w={0}|s={1:0.###}|u={2:0.###}|f={3}|src={4}|q={5}",
                    blockWidth,
                    scale,
                    uiScale,
                    _fontVersion,
                    sourceLabel,
                    qText);

                CachedStreamBlock existing;
                if (_blockCache.TryGetValue(cacheId, out existing)
                    && string.Equals(existing.CacheSignature, signature, StringComparison.Ordinal))
                {
                    return existing;
                }

                _layoutMeasurePassCount++;
                int stripPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 18);
                int stripPadY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 9);
                int badgeSize = AiPanelLayoutHelper.ComputeAskBadgeSize(scale, uiScale);
                int badgeGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
                int sourceGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);

                Size sourceSize = MeasureSingleLineSize(g, sourceLabel, _cardBadgeFont);
                int textAvailW = Math.Max(40, blockWidth - stripPadX * 2 - badgeSize - badgeGap - sourceGap - sourceSize.Width);

                int singleH = MeasureSingleLineHeight(g, _askTextFont);
                int linePitch = Math.Max(singleH + 4, (int)Math.Ceiling(singleH * 1.24f));
                List<string> displayLines = WrapLinesMaxWithEllipsis(g, qText, _askTextFont, textAvailW, AiPanelLayoutHelper.AskStripMaxLines);
                if (displayLines.Count == 0)
                {
                    displayLines.Add(string.Empty);
                }

                int textH = Math.Max(linePitch, displayLines.Count * linePitch);
                int stripH = Math.Max(badgeSize + stripPadY * 2, textH + stripPadY * 2);

                int badgeX = blockX + stripPadX;
                int textY = displayLines.Count == 1
                    ? Math.Max(stripPadY, (stripH - textH) / 2)
                    : stripPadY;
                int badgeY = displayLines.Count == 1
                    ? Math.Max(0, (stripH - badgeSize) / 2)
                    : textY + Math.Max(0, (linePitch - badgeSize) / 2);
                int textX = badgeX + badgeSize + badgeGap;

                int sourceX = blockX + blockWidth - stripPadX - sourceSize.Width;
                int sourceY = displayLines.Count == 1
                    ? Math.Max(0, (stripH - sourceSize.Height) / 2)
                    : textY + Math.Max(0, (linePitch - sourceSize.Height) / 2);

                var block = new CachedStreamBlock
                {
                    CacheId = cacheId,
                    CacheSignature = signature,
                    Kind = CachedBlockKind.AskStrip,
                    TurnIndex = turn.TurnIndex,
                    BlockX = blockX,
                    BlockWidth = blockWidth,
                    Height = stripH,
                    Radius = DpiHelper.Scale(scale, 12),
                    Scale = scale,
                    UiScale = uiScale,
                    AskBadgeRect = new Rectangle(badgeX, badgeY, badgeSize, badgeSize),
                    AskQuestionLines = displayLines,
                    AskTextX = textX,
                    AskTextY = textY,
                    AskTextWidth = textAvailW,
                    AskLinePitch = linePitch,
                    AskSourceText = sourceLabel,
                    AskSourceRect = new Rectangle(sourceX, sourceY, sourceSize.Width + 4, sourceSize.Height + 2)
                };

                _blockCache[cacheId] = block;
                return block;
            }

            private CachedStreamBlock GetOrBuildResultCardBlock(
                Graphics g,
                AiSessionTurn turn,
                int blockX,
                int blockWidth,
                float scale,
                float uiScale)
            {
                AiCardInteractionState cardState = turn.CardState ?? new AiCardInteractionState();
                string cardTitle = !turn.HasAskStrip
                    ? AiPanelLogic.FormatResultHeaderTitle(turn.Action, _entryMode, _selectedPageNumber)
                    : string.Empty;
                string quizProgress = AiPanelLogic.FormatQuizProgressText(turn);

                string cacheId = "card:" + turn.TurnIndex.ToString(CultureInfo.InvariantCulture);
                string signature = string.Format(
                    CultureInfo.InvariantCulture,
                    "w={0}|s={1:0.###}|u={2:0.###}|f={3}|v={4}|c={5}|title={6}|json={7}",
                    blockWidth,
                    scale,
                    uiScale,
                    _fontVersion,
                    cardState.Version,
                    turn.FromCache ? 1 : 0,
                    cardTitle,
                    turn.ResponseJson ?? string.Empty);

                CachedStreamBlock existing;
                if (_blockCache.TryGetValue(cacheId, out existing)
                    && string.Equals(existing.CacheSignature, signature, StringComparison.Ordinal))
                {
                    return existing;
                }

                _layoutMeasurePassCount++;
                int cardPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 22);
                int cardPadY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
                int innerW = Math.Max(40, blockWidth - cardPadX * 2);
                int innerX = blockX + cardPadX;

                var block = new CachedStreamBlock
                {
                    CacheId = cacheId,
                    CacheSignature = signature,
                    Kind = CachedBlockKind.ResultCard,
                    TurnIndex = turn.TurnIndex,
                    BlockX = blockX,
                    BlockWidth = blockWidth,
                    Radius = DpiHelper.Scale(scale, 14),
                    Scale = scale,
                    UiScale = uiScale,
                    CardResultKind = turn.ParsedResult.Kind,
                    CardTitle = cardTitle,
                    CardShowCacheBadge = turn.FromCache,
                    CardQuizProgressText = quizProgress
                };

                int y = cardPadY;
                bool hasHeader = !string.IsNullOrEmpty(cardTitle) || turn.FromCache || !string.IsNullOrEmpty(quizProgress);
                if (hasHeader)
                {
                    block.HasCardHeader = true;
                    y = BuildCardHeaderLayout(g, block, innerX, y, innerW, scale, uiScale);
                }

                switch (turn.ParsedResult.Kind)
                {
                    case AiParsedResultKind.Explain:
                    case AiParsedResultKind.FreeAsk:
                        y = BuildExplainBodyLayout(g, block, turn.ParsedResult, innerX, y, innerW, scale, uiScale);
                        break;
                    case AiParsedResultKind.Hint:
                        y = BuildHintBodyLayout(g, block, turn.ParsedResult, cardState, innerX, y, innerW, scale, uiScale);
                        break;
                    case AiParsedResultKind.Quiz:
                        y = BuildQuizBodyLayout(g, block, turn.ParsedResult, cardState, innerX, y, innerW, scale, uiScale);
                        break;
                    case AiParsedResultKind.KeyPoints:
                        y = BuildKeyPointsBodyLayout(g, block, turn.ParsedResult, innerX, y, innerW, scale, uiScale);
                        break;
                }

                block.Height = y + cardPadY;
                _blockCache[cacheId] = block;
                return block;
            }

            private int BuildCardHeaderLayout(
                Graphics g,
                CachedStreamBlock block,
                int innerX,
                int topY,
                int innerW,
                float scale,
                float uiScale)
            {
                int gap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
                Size titleSize = string.IsNullOrEmpty(block.CardTitle)
                    ? Size.Empty
                    : MeasureSingleLineSize(g, block.CardTitle, _cardTitleFont);
                Size progSize = string.IsNullOrEmpty(block.CardQuizProgressText)
                    ? Size.Empty
                    : MeasureSingleLineSize(g, block.CardQuizProgressText, _cardProgressFont);

                Size badgeSize = Size.Empty;
                int badgePadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
                int badgePadY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 4);
                if (block.CardShowCacheBadge)
                {
                    Size rawBadge = MeasureSingleLineSize(g, AiPanelLogic.CacheBadgeText, _cardBadgeFont);
                    badgeSize = new Size(rawBadge.Width + badgePadX * 2, rawBadge.Height + badgePadY * 2);
                }

                int rightNeedW = 0;
                if (badgeSize.Width > 0)
                {
                    rightNeedW += badgeSize.Width;
                }
                if (progSize.Width > 0)
                {
                    rightNeedW += (rightNeedW > 0 ? gap : 0) + progSize.Width + 4;
                }

                bool singleRow = titleSize.Width == 0 || (titleSize.Width + (rightNeedW > 0 ? gap + rightNeedW : 0) <= innerW);
                int bottomY;

                if (singleRow)
                {
                    int rowH = Math.Max(20, Math.Max(titleSize.Height, Math.Max(badgeSize.Height, progSize.Height)));
                    int rightCursor = innerX + innerW;
                    if (badgeSize.Width > 0)
                    {
                        int bx = rightCursor - badgeSize.Width;
                        int by = topY + Math.Max(0, (rowH - badgeSize.Height) / 2);
                        block.CardCacheBadgeRect = new Rectangle(bx, by, badgeSize.Width, badgeSize.Height);
                        rightCursor = bx - gap;
                    }

                    if (progSize.Width > 0)
                    {
                        int pw = progSize.Width + 4;
                        int px = rightCursor - pw;
                        block.CardQuizProgressRect = new Rectangle(px, topY, pw, rowH);
                        rightCursor = px - gap;
                    }

                    if (titleSize.Width > 0)
                    {
                        int tw = Math.Max(40, rightCursor - innerX);
                        block.CardTitleRect = new Rectangle(innerX, topY, tw, rowH);
                    }

                    bottomY = topY + rowH;
                }
                else
                {
                    int row1H = Math.Max(20, titleSize.Height);
                    block.CardTitleRect = new Rectangle(innerX, topY, innerW, row1H);
                    int row2Y = topY + row1H + AiPanelLayoutHelper.ScalePx(scale, uiScale, 6);
                    int row2H = Math.Max(20, Math.Max(badgeSize.Height, progSize.Height));
                    int rightCursor = innerX + innerW;

                    if (badgeSize.Width > 0)
                    {
                        int bx = rightCursor - badgeSize.Width;
                        int by = row2Y + Math.Max(0, (row2H - badgeSize.Height) / 2);
                        block.CardCacheBadgeRect = new Rectangle(bx, by, badgeSize.Width, badgeSize.Height);
                        rightCursor = bx - gap;
                    }

                    if (progSize.Width > 0)
                    {
                        int pw = progSize.Width + 4;
                        int px = rightCursor - pw;
                        block.CardQuizProgressRect = new Rectangle(px, row2Y, pw, row2H);
                    }

                    bottomY = row2Y + row2H;
                }

                int divGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 6);
                int divH = Math.Max(1, DpiHelper.Scale(scale, 1));
                int divY = bottomY + divGap;
                block.CardHeaderDividerRect = new Rectangle(innerX, divY, innerW, divH);
                return divY + divH + AiPanelLayoutHelper.ScalePx(scale, uiScale, 10);
            }

            private int BuildExplainBodyLayout(
                Graphics g,
                CachedStreamBlock block,
                AiAnswerParsedResult parsed,
                int innerX,
                int startY,
                int innerW,
                float scale,
                float uiScale)
            {
                int y = startY;
                int paraGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 16);
                IReadOnlyList<string> paragraphs = parsed.Paragraphs;
                block.ExplainParagraphs = new List<CachedTextBlock>(paragraphs.Count);

                for (int i = 0; i < paragraphs.Count; i++)
                {
                    List<string> lines;
                    int linePitch;
                    int blockH = MeasureWrappedText(g, paragraphs[i], _bodyFont, innerW, out lines, out linePitch);
                    block.ExplainParagraphs.Add(new CachedTextBlock
                    {
                        Lines = lines,
                        X = innerX,
                        Y = y,
                        MaxWidth = innerW,
                        LinePitch = linePitch
                    });

                    y += blockH;
                    if (i + 1 < paragraphs.Count)
                    {
                        y += paraGap;
                    }
                }

                if (!string.IsNullOrWhiteSpace(parsed.Takeaway))
                {
                    y += AiPanelLayoutHelper.ScalePx(scale, uiScale, 16);
                    int stripeW = Math.Max(4, DpiHelper.Scale(scale, 5));
                    int boxPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 18);
                    int boxPadY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
                    int textX = innerX + stripeW + boxPadX;
                    int textAvailW = Math.Max(40, innerW - stripeW - boxPadX * 2);

                    List<string> takeawayLines;
                    int takeawayPitch;
                    int takeawayTextH = MeasureWrappedText(
                        g,
                        parsed.Takeaway.Trim(),
                        _subHeadingFont,
                        textAvailW,
                        out takeawayLines,
                        out takeawayPitch);
                    int boxH = boxPadY * 2 + takeawayTextH;

                    block.HasTakeaway = true;
                    block.TakeawayBoxRect = new Rectangle(innerX, y, innerW, boxH);
                    block.TakeawayStripeWidth = stripeW;
                    block.TakeawayLines = takeawayLines;
                    block.TakeawayTextX = textX;
                    block.TakeawayTextY = y + boxPadY;
                    block.TakeawayTextWidth = textAvailW;
                    block.TakeawayLinePitch = takeawayPitch;
                    y += boxH;
                }

                return y;
            }

            private int BuildHintBodyLayout(
                Graphics g,
                CachedStreamBlock block,
                AiAnswerParsedResult parsed,
                AiCardInteractionState cardState,
                int innerX,
                int startY,
                int innerW,
                float scale,
                float uiScale)
            {
                int y = startY;
                int layerGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 10);
                int cardPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 20);
                int cardPadY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 14);
                int titleGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 6);
                int toggleMinH = AiPanelLayoutHelper.ScalePx(scale, uiScale, AiPanelLayoutHelper.HintToggleMinHeightLogical);

                block.HintLayers = new List<CachedHintLayerItem>(3);
                block.HintToggles = new List<CachedHintToggleItem>(2);

                // 第 1 层（思路）默认展开
                CachedHintLayerItem layer1 = BuildHintLayerItem(
                    g,
                    1,
                    innerX,
                    y,
                    innerW,
                    cardPadX,
                    cardPadY,
                    titleGap,
                    Math.Max(4, DpiHelper.Scale(scale, 5)),
                    AiPanelLogic.HintLayer1Title,
                    parsed.HintStep1,
                    true);
                block.HintLayers.Add(layer1);
                y = layer1.BoxRect.Bottom + layerGap;

                // 第 2 层触发钮
                bool step2Expanded = cardState != null && cardState.HintStep2Expanded;
                string trig2Text = step2Expanded
                    ? AiPanelLogic.HintLayerCollapseButtonText
                    : AiPanelLogic.HintLayer2ExpandButtonText;
                int trig2H = Math.Max(toggleMinH, MeasureSingleLineHeight(g, _subHeadingFont) + AiPanelLayoutHelper.ScalePx(scale, uiScale, 18));
                var trig2Rect = new Rectangle(innerX, y, innerW, trig2H);
                block.HintToggles.Add(new CachedHintToggleItem
                {
                    Kind = HitTargetKind.HintToggle2,
                    Rect = trig2Rect,
                    Text = trig2Text,
                    Expanded = step2Expanded
                });
                block.LocalHitRegions.Add(new HitRegion
                {
                    Kind = HitTargetKind.HintToggle2,
                    TurnIndex = block.TurnIndex,
                    Index = 0,
                    ContentRect = trig2Rect
                });
                y += trig2H + layerGap;

                if (step2Expanded)
                {
                    CachedHintLayerItem layer2 = BuildHintLayerItem(
                        g,
                        2,
                        innerX,
                        y,
                        innerW,
                        cardPadX,
                        cardPadY,
                        titleGap,
                        Math.Max(3, DpiHelper.Scale(scale, 3)),
                        AiPanelLogic.HintLayer2Title,
                        parsed.HintStep2,
                        true);
                    block.HintLayers.Add(layer2);
                    y = layer2.BoxRect.Bottom + layerGap;
                }

                // 第 3 层触发钮
                bool step3Expanded = cardState != null && cardState.HintStep3Expanded;
                string trig3Text = step3Expanded
                    ? AiPanelLogic.HintLayerCollapseButtonText
                    : AiPanelLogic.HintLayer3ExpandButtonText;
                int trig3H = Math.Max(toggleMinH, MeasureSingleLineHeight(g, _subHeadingFont) + AiPanelLayoutHelper.ScalePx(scale, uiScale, 18));
                var trig3Rect = new Rectangle(innerX, y, innerW, trig3H);
                block.HintToggles.Add(new CachedHintToggleItem
                {
                    Kind = HitTargetKind.HintToggle3,
                    Rect = trig3Rect,
                    Text = trig3Text,
                    Expanded = step3Expanded
                });
                block.LocalHitRegions.Add(new HitRegion
                {
                    Kind = HitTargetKind.HintToggle3,
                    TurnIndex = block.TurnIndex,
                    Index = 0,
                    ContentRect = trig3Rect
                });
                y += trig3H;

                if (step3Expanded)
                {
                    y += layerGap;
                    CachedHintLayerItem layer3 = BuildHintLayerItem(
                        g,
                        3,
                        innerX,
                        y,
                        innerW,
                        cardPadX,
                        cardPadY,
                        titleGap,
                        Math.Max(2, DpiHelper.Scale(scale, 2)),
                        AiPanelLogic.HintLayer3Title,
                        parsed.HintConclusion,
                        false);
                    block.HintLayers.Add(layer3);
                    y = layer3.BoxRect.Bottom;
                }

                return y;
            }

            private CachedHintLayerItem BuildHintLayerItem(
                Graphics g,
                int layerNumber,
                int x,
                int y,
                int width,
                int padX,
                int padY,
                int titleGap,
                int stripeW,
                string title,
                string body,
                bool drawBorder)
            {
                int textX = x + stripeW + padX;
                int textAvailW = Math.Max(40, width - stripeW - padX * 2);
                int titleH = MeasureSingleLineHeight(g, _subHeadingFont);

                List<string> bodyLines;
                int linePitch;
                int bodyH = MeasureWrappedText(g, body, _bodyFont, textAvailW, out bodyLines, out linePitch);
                int boxH = padY * 2 + titleH + titleGap + bodyH;

                return new CachedHintLayerItem
                {
                    LayerNumber = layerNumber,
                    BoxRect = new Rectangle(x, y, width, boxH),
                    StripeWidth = stripeW,
                    Title = title,
                    TitleRect = new Rectangle(textX, y + padY, textAvailW, titleH),
                    BodyLines = bodyLines,
                    BodyX = textX,
                    BodyY = y + padY + titleH + titleGap,
                    BodyWidth = textAvailW,
                    BodyPitch = linePitch,
                    DrawBorder = drawBorder
                };
            }

            private int BuildQuizBodyLayout(
                Graphics g,
                CachedStreamBlock block,
                AiAnswerParsedResult parsed,
                AiCardInteractionState cardState,
                int innerX,
                int startY,
                int innerW,
                float scale,
                float uiScale)
            {
                if (parsed.Questions.Count == 0)
                {
                    return startY;
                }

                int rawQIdx = cardState != null ? cardState.QuizQuestionIndex : 0;
                int selectedOptIdx = cardState != null ? cardState.QuizSelectedOptionIndex : -1;
                int correctCount = cardState != null ? cardState.QuizCorrectCount : 0;

                int qIdx = Math.Max(0, Math.Min(parsed.Questions.Count - 1, rawQIdx));
                AiQuizQuestion q = parsed.Questions[qIdx];
                bool answered = selectedOptIdx >= 0;
                bool pickedCorrect = answered && selectedOptIdx == q.AnswerIndex;

                int y = startY;
                List<string> stemLines;
                int stemPitch;
                int stemH = MeasureWrappedText(g, q.Stem, _stemFont, innerW, out stemLines, out stemPitch);
                block.QuizStemLines = stemLines;
                block.QuizStemX = innerX;
                block.QuizStemY = y;
                block.QuizStemWidth = innerW;
                block.QuizStemPitch = stemPitch;

                y += stemH + AiPanelLayoutHelper.ScalePx(scale, uiScale, 14);

                int minOptH = AiPanelLayoutHelper.ComputeQuizOptionMinHeight(scale, uiScale);
                int optGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 10);
                int optPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 20);
                int optPadY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);

                block.QuizOptions = new List<CachedQuizOptionItem>(q.Options.Count);
                for (int i = 0; i < q.Options.Count; i++)
                {
                    string prefix = ((char)('A' + i)).ToString() + "．";
                    string optFullText = prefix + q.Options[i];

                    bool isPickedOption = answered && i == selectedOptIdx;
                    bool isCorrectOption = answered && i == q.AnswerIndex;

                    string rightTag = string.Empty;
                    bool drawCheckGlyph = false;
                    bool drawCrossGlyph = false;
                    if (isPickedOption && isCorrectOption)
                    {
                        rightTag = AiPanelLogic.QuizRightText;
                        drawCheckGlyph = true;
                    }
                    else if (isPickedOption && !isCorrectOption)
                    {
                        rightTag = AiPanelLogic.QuizYourPickTagText;
                        drawCrossGlyph = true;
                    }
                    else if (isCorrectOption && !isPickedOption)
                    {
                        rightTag = AiPanelLogic.QuizCorrectOptionTagText;
                        drawCheckGlyph = true;
                    }

                    int tagAreaW = 0;
                    int tagTxtW = 0;
                    int glyphSize = AiPanelLayoutHelper.ScalePx(scale, uiScale, 18);
                    int glyphGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 6);
                    if (!string.IsNullOrEmpty(rightTag))
                    {
                        int glyphSlotW = AiPanelLayoutHelper.ScalePx(scale, uiScale, 20);
                        tagTxtW = MeasureSingleLineWidth(g, rightTag, _optionBoldFont);
                        tagAreaW = glyphSlotW + glyphGap + tagTxtW + AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
                    }

                    bool useBold = isPickedOption || isCorrectOption;
                    Font optFont = useBold ? _optionBoldFont : _optionFont;
                    int optTextW = Math.Max(40, innerW - optPadX * 2 - tagAreaW);
                    List<string> optLines;
                    int optPitch;
                    int optTextH = MeasureWrappedText(g, optFullText, optFont, optTextW, out optLines, out optPitch);
                    int optH = Math.Max(minOptH, optTextH + optPadY * 2);

                    var optRect = new Rectangle(innerX, y, innerW, optH);
                    if (!answered)
                    {
                        block.LocalHitRegions.Add(new HitRegion
                        {
                            Kind = HitTargetKind.QuizOption,
                            TurnIndex = block.TurnIndex,
                            Index = i,
                            ContentRect = optRect
                        });
                    }

                    Rectangle rightTagRect = Rectangle.Empty;
                    Rectangle glyphRect = Rectangle.Empty;
                    if (!string.IsNullOrEmpty(rightTag))
                    {
                        int tagX = optRect.Right - optPadX - tagTxtW;
                        int glyphX = tagX - glyphGap - glyphSize;
                        int glyphY = optRect.Y + (optRect.Height - glyphSize) / 2;
                        glyphRect = new Rectangle(glyphX, glyphY, glyphSize, glyphSize);
                        rightTagRect = new Rectangle(tagX, optRect.Y, tagTxtW + 4, optRect.Height);
                    }

                    block.QuizOptions.Add(new CachedQuizOptionItem
                    {
                        OptionIndex = i,
                        Rect = optRect,
                        Lines = optLines,
                        TextX = optRect.X + optPadX,
                        TextY = optRect.Y + Math.Max(4, (optRect.Height - optTextH) / 2),
                        TextWidth = optTextW,
                        LinePitch = optPitch,
                        UseBoldFont = useBold,
                        Answered = answered,
                        IsPickedOption = isPickedOption,
                        IsCorrectOption = isCorrectOption,
                        RightTag = rightTag,
                        RightTagRect = rightTagRect,
                        GlyphRect = glyphRect,
                        DrawCheckGlyph = drawCheckGlyph,
                        DrawCrossGlyph = drawCrossGlyph
                    });

                    y += optH;
                    if (i + 1 < q.Options.Count)
                    {
                        y += optGap;
                    }
                }

                if (answered)
                {
                    y += optGap;
                    int expPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 20);
                    int expPadY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 14);
                    int expGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 6);
                    int expTextW = Math.Max(40, innerW - expPadX * 2);

                    string feedbackLabel = pickedCorrect ? AiPanelLogic.QuizRightText : AiPanelLogic.QuizWrongText;
                    int feedbackH = MeasureSingleLineHeight(g, _subHeadingFont);
                    List<string> explainLines;
                    int explainPitch;
                    int explainH = MeasureWrappedText(g, q.Explain, _bodyFont, expTextW, out explainLines, out explainPitch);
                    int expBoxH = expPadY * 2 + feedbackH + expGap + explainH;
                    var expRect = new Rectangle(innerX, y, innerW, expBoxH);

                    int fbTextX = expRect.X + expPadX;
                    Rectangle checkRect = Rectangle.Empty;
                    if (pickedCorrect)
                    {
                        int ckSize = AiPanelLayoutHelper.ScalePx(scale, uiScale, 18);
                        int ckY = expRect.Y + expPadY + (feedbackH - ckSize) / 2;
                        checkRect = new Rectangle(fbTextX, ckY, ckSize, ckSize);
                        fbTextX += ckSize + AiPanelLayoutHelper.ScalePx(scale, uiScale, 8);
                    }

                    block.QuizExplain = new CachedQuizExplainItem
                    {
                        BoxRect = expRect,
                        PickedCorrect = pickedCorrect,
                        FeedbackLabel = feedbackLabel,
                        FeedbackRect = new Rectangle(fbTextX, expRect.Y + expPadY, Math.Max(40, expRect.Right - expPadX - fbTextX), feedbackH),
                        CheckRect = checkRect,
                        Lines = explainLines,
                        TextX = expRect.X + expPadX,
                        TextY = expRect.Y + expPadY + feedbackH + expGap,
                        TextWidth = expTextW,
                        LinePitch = explainPitch
                    };

                    y += expBoxH + AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);

                    if (qIdx < parsed.Questions.Count - 1)
                    {
                        int btnPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 28);
                        int btnMinH = AiPanelLayoutHelper.ScalePx(scale, uiScale, 52);
                        int btnTxtW = MeasureSingleLineWidth(g, AiPanelLogic.QuizNextButtonText, _statusBtnFont);
                        int btnTxtH = MeasureSingleLineHeight(g, _statusBtnFont);
                        int btnW = Math.Max(AiPanelLayoutHelper.ScalePx(scale, uiScale, 150), btnTxtW + btnPadX * 2);
                        int btnH = Math.Max(btnMinH, btnTxtH + AiPanelLayoutHelper.ScalePx(scale, uiScale, 16));
                        var nextRect = new Rectangle(innerX + Math.Max(0, innerW - btnW), y, btnW, btnH);
                        block.QuizNextButtonRect = nextRect;
                        block.LocalHitRegions.Add(new HitRegion
                        {
                            Kind = HitTargetKind.QuizNext,
                            TurnIndex = block.TurnIndex,
                            Index = 0,
                            ContentRect = nextRect
                        });

                        y += btnH;
                    }
                    else
                    {
                        string summaryText = AiPanelLogic.FormatQuizSummary(parsed.Questions.Count, correctCount);
                        int sumPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 20);
                        int sumPadY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 14);
                        int sumTextW = Math.Max(40, innerW - sumPadX * 2);
                        List<string> sumLines;
                        int sumPitch;
                        int sumTextH = MeasureWrappedText(g, summaryText, _subHeadingFont, sumTextW, out sumLines, out sumPitch);
                        int sumH = Math.Max(AiPanelLayoutHelper.ScalePx(scale, uiScale, 50), sumTextH + sumPadY * 2);
                        var sumRect = new Rectangle(innerX, y, innerW, sumH);

                        block.QuizSummary = new CachedQuizSummaryItem
                        {
                            BoxRect = sumRect,
                            Lines = sumLines,
                            TextX = sumRect.X + sumPadX,
                            TextY = sumRect.Y + Math.Max(4, (sumRect.Height - sumTextH) / 2),
                            TextWidth = sumTextW,
                            LinePitch = sumPitch
                        };

                        y += sumH;
                    }
                }

                return y;
            }

            private int BuildKeyPointsBodyLayout(
                Graphics g,
                CachedStreamBlock block,
                AiAnswerParsedResult parsed,
                int innerX,
                int startY,
                int innerW,
                float scale,
                float uiScale)
            {
                int y = startY;
                int badgeSize = AiPanelLayoutHelper.ScalePx(scale, uiScale, 36);
                int badgeGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 14);
                int rowGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 14);
                int textX = innerX + badgeSize + badgeGap;
                int textW = Math.Max(40, innerW - badgeSize - badgeGap);

                block.KeyPointRows = new List<CachedKeyPointItem>(parsed.KeyPoints.Count);
                for (int i = 0; i < parsed.KeyPoints.Count; i++)
                {
                    List<string> lines;
                    int pitch;
                    int txtH = MeasureWrappedText(g, parsed.KeyPoints[i], _bodyFont, textW, out lines, out pitch);
                    int rowH = Math.Max(badgeSize, txtH);
                    int badgeY = y + Math.Max(0, (Math.Min(pitch, rowH) - badgeSize) / 2);
                    int textOffsetY = y + Math.Max(0, (badgeSize - Math.Min(pitch, txtH)) / 2);

                    block.KeyPointRows.Add(new CachedKeyPointItem
                    {
                        NumberText = (i + 1).ToString(CultureInfo.InvariantCulture),
                        CircleRect = new Rectangle(innerX, badgeY, badgeSize, badgeSize),
                        Lines = lines,
                        TextX = textX,
                        TextY = textOffsetY,
                        TextWidth = textW,
                        LinePitch = pitch
                    });

                    y += rowH;
                    if (i + 1 < parsed.KeyPoints.Count)
                    {
                        y += rowGap;
                    }
                }

                if (parsed.Pitfalls != null && parsed.Pitfalls.Count > 0)
                {
                    y += rowGap;
                    int warnPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 20);
                    int warnPadY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 14);
                    int warnTitleGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 8);
                    int pitfallGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 6);
                    int warnTextW = Math.Max(40, innerW - warnPadX * 2);

                    int titleH = MeasureSingleLineHeight(g, _subHeadingFont);
                    block.PitfallLines = new List<CachedPitfallLine>(parsed.Pitfalls.Count);
                    int totalPitH = 0;
                    int py = y + warnPadY + titleH + warnTitleGap;

                    for (int i = 0; i < parsed.Pitfalls.Count; i++)
                    {
                        List<string> pLines;
                        int pPitch;
                        int pH = MeasureWrappedText(g, "· " + parsed.Pitfalls[i], _bodyFont, warnTextW, out pLines, out pPitch);
                        block.PitfallLines.Add(new CachedPitfallLine
                        {
                            Lines = pLines,
                            X = innerX + warnPadX,
                            Y = py,
                            Width = warnTextW,
                            Pitch = pPitch
                        });
                        py += pLines.Count * pPitch + pitfallGap;
                        totalPitH += pH;
                        if (i + 1 < parsed.Pitfalls.Count)
                        {
                            totalPitH += pitfallGap;
                        }
                    }

                    int warnH = warnPadY * 2 + titleH + warnTitleGap + totalPitH;
                    block.PitfallsBoxRect = new Rectangle(innerX, y, innerW, warnH);
                    block.PitfallsTitleRect = new Rectangle(innerX + warnPadX, y + warnPadY, warnTextW, titleH);
                    y += warnH;
                }

                return y;
            }

            private CachedStreamBlock GetOrBuildStatusBlock(
                Graphics g,
                AiSessionTurn pendingTurn,
                bool standaloneCentered,
                int viewportW,
                int viewportH,
                int blockX,
                int blockWidth,
                float scale,
                float uiScale)
            {
                AiResultPhase phase = pendingTurn.Phase;
                string cacheId = "status:" + pendingTurn.TurnIndex.ToString(CultureInfo.InvariantCulture);
                int relevantVh = standaloneCentered ? viewportH : 0;
                string signature = string.Format(
                    CultureInfo.InvariantCulture,
                    "w={0}|vh={1}|s={2:0.###}|u={3:0.###}|f={4}|p={5}|hc={6}|st={7}",
                    blockWidth,
                    relevantVh,
                    scale,
                    uiScale,
                    _fontVersion,
                    (int)phase,
                    _hasCachedHistory ? 1 : 0,
                    standaloneCentered ? 1 : 0);

                CachedStreamBlock existing;
                if (_blockCache.TryGetValue(cacheId, out existing)
                    && string.Equals(existing.CacheSignature, signature, StringComparison.Ordinal))
                {
                    return existing;
                }

                _layoutMeasurePassCount++;
                var block = new CachedStreamBlock
                {
                    CacheId = cacheId,
                    CacheSignature = signature,
                    Kind = CachedBlockKind.Status,
                    TurnIndex = pendingTurn.TurnIndex,
                    BlockX = blockX,
                    BlockWidth = blockWidth,
                    Radius = DpiHelper.Scale(scale, 14),
                    Scale = scale,
                    UiScale = uiScale,
                    StatusPhase = phase,
                    StatusIsStandalone = standaloneCentered,
                    StatusViewportWidth = standaloneCentered ? viewportW : blockWidth,
                    StatusButtons = new List<CachedStatusButtonItem>(2)
                };

                int measureAvailW = standaloneCentered ? blockWidth : Math.Max(80, blockWidth - AiPanelLayoutHelper.ScalePx(scale, uiScale, 40));
                int topMargin = standaloneCentered ? 0 : AiPanelLayoutHelper.ScalePx(scale, uiScale, 20);
                int bottomMargin = AiPanelLayoutHelper.ScalePx(scale, uiScale, standaloneCentered ? 14 : 20);

                if (phase == AiResultPhase.Loading || phase == AiResultPhase.Slow)
                {
                    bool isSlow = phase == AiResultPhase.Slow;
                    int ringSize = AiPanelLayoutHelper.ScalePx(scale, uiScale, 40);
                    int gap1 = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
                    int gap2 = AiPanelLayoutHelper.ScalePx(scale, uiScale, 8);
                    int gap3 = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);

                    List<string> mainLines;
                    int mainPitch;
                    int mainH = MeasureWrappedText(g, AiPanelLogic.LoadingText, _statusMsgFont, measureAvailW, out mainLines, out mainPitch);

                    List<string> slowLines = null;
                    int slowPitch = 0;
                    int slowH = 0;
                    int btnW = 0;
                    int btnH = 0;
                    if (isSlow)
                    {
                        slowH = MeasureWrappedText(g, AiPanelLogic.SlowLoadingText, _statusMsgFont, measureAvailW, out slowLines, out slowPitch);
                        MeasureStatusButton(g, AiPanelLogic.SwitchMethodButtonText, scale, uiScale, out btnW, out btnH);
                    }

                    int innerTotalH = ringSize + gap1 + mainH + (isSlow ? (gap2 + slowH + gap3 + btnH) : 0);
                    int startY = standaloneCentered
                        ? Math.Max(AiPanelLayoutHelper.ScalePx(scale, uiScale, 12), (viewportH - innerTotalH) / 2)
                        : topMargin;
                    int centerBaseX = standaloneCentered ? 0 : blockX;
                    int centerSpanW = standaloneCentered ? viewportW : blockWidth;

                    block.StatusIconRect = new Rectangle(centerBaseX + (centerSpanW - ringSize) / 2, startY, ringSize, ringSize);
                    block.StatusMainLines = mainLines;
                    block.StatusMainY = startY + ringSize + gap1;
                    block.StatusMainPitch = mainPitch;

                    if (isSlow)
                    {
                        int slowY = startY + ringSize + gap1 + mainH + gap2;
                        block.StatusSlowLines = slowLines;
                        block.StatusSlowY = slowY;
                        block.StatusSlowPitch = slowPitch;

                        int btnY = slowY + slowH + gap3;
                        var btnRect = new Rectangle(centerBaseX + (centerSpanW - btnW) / 2, btnY, btnW, btnH);
                        block.StatusButtons.Add(new CachedStatusButtonItem
                        {
                            Kind = HitTargetKind.StatusSwitchMethod,
                            Rect = btnRect,
                            Text = AiPanelLogic.SwitchMethodButtonText,
                            IsHollowPill = true
                        });
                        block.LocalHitRegions.Add(new HitRegion
                        {
                            Kind = HitTargetKind.StatusSwitchMethod,
                            TurnIndex = pendingTurn.TurnIndex,
                            Index = 0,
                            ContentRect = btnRect
                        });
                    }

                    block.Height = startY + innerTotalH + bottomMargin;
                }
                else
                {
                    string message;
                    bool showRetry;
                    bool showCacheEntry;
                    if (phase == AiResultPhase.Offline)
                    {
                        message = AiPanelLogic.OfflineText;
                        showRetry = true;
                        showCacheEntry = _hasCachedHistory;
                    }
                    else if (phase == AiResultPhase.Quota)
                    {
                        message = AiPanelLogic.QuotaText;
                        showRetry = false;
                        showCacheEntry = _hasCachedHistory;
                    }
                    else
                    {
                        message = AiPanelLogic.FailedText;
                        showRetry = true;
                        showCacheEntry = false;
                    }

                    int iconSize = AiPanelLayoutHelper.ScalePx(scale, uiScale, 42);
                    int gap1 = AiPanelLayoutHelper.ScalePx(scale, uiScale, 14);
                    int gap2 = AiPanelLayoutHelper.ScalePx(scale, uiScale, 18);

                    List<string> msgLines;
                    int msgPitch;
                    int msgH = MeasureWrappedText(g, message, _statusMsgFont, measureAvailW, out msgLines, out msgPitch);

                    int retryW = 0;
                    int retryH = 0;
                    if (showRetry)
                    {
                        MeasureStatusButton(g, AiPanelLogic.RetryButtonText, scale, uiScale, out retryW, out retryH);
                    }

                    int cacheW = 0;
                    int cacheH = 0;
                    if (showCacheEntry)
                    {
                        MeasureStatusButton(g, AiPanelLogic.ViewCachedHistoryButtonText, scale, uiScale, out cacheW, out cacheH);
                    }

                    int btnGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 14);
                    int btnRowH = (showRetry || showCacheEntry) ? Math.Max(retryH, cacheH) : 0;
                    int innerTotalH = iconSize + gap1 + msgH + (btnRowH > 0 ? gap2 + btnRowH : 0);
                    int startY = standaloneCentered
                        ? Math.Max(AiPanelLayoutHelper.ScalePx(scale, uiScale, 12), (viewportH - innerTotalH) / 2)
                        : topMargin;

                    int centerBaseX = standaloneCentered ? 0 : blockX;
                    int centerSpanW = standaloneCentered ? viewportW : blockWidth;

                    block.StatusIconRect = new Rectangle(centerBaseX + (centerSpanW - iconSize) / 2, startY, iconSize, iconSize);
                    block.StatusMainLines = msgLines;
                    block.StatusMainY = startY + iconSize + gap1;
                    block.StatusMainPitch = msgPitch;

                    if (btnRowH > 0)
                    {
                        int btnY = startY + iconSize + gap1 + msgH + gap2;
                        int totalBtnW = (showRetry ? retryW : 0) + (showCacheEntry ? cacheW : 0) + (showRetry && showCacheEntry ? btnGap : 0);
                        int cursorX = centerBaseX + Math.Max(AiPanelLayoutHelper.ScalePx(scale, uiScale, 12), (centerSpanW - totalBtnW) / 2);

                        if (showRetry)
                        {
                            var retryRect = new Rectangle(cursorX, btnY, retryW, retryH);
                            block.StatusButtons.Add(new CachedStatusButtonItem
                            {
                                Kind = HitTargetKind.StatusRetry,
                                Rect = retryRect,
                                Text = AiPanelLogic.RetryButtonText,
                                IsHollowPill = false
                            });
                            block.LocalHitRegions.Add(new HitRegion
                            {
                                Kind = HitTargetKind.StatusRetry,
                                TurnIndex = pendingTurn.TurnIndex,
                                Index = 0,
                                ContentRect = retryRect
                            });
                            cursorX += retryW + btnGap;
                        }

                        if (showCacheEntry)
                        {
                            var cacheRect = new Rectangle(cursorX, btnY, cacheW, cacheH);
                            block.StatusButtons.Add(new CachedStatusButtonItem
                            {
                                Kind = HitTargetKind.StatusViewCache,
                                Rect = cacheRect,
                                Text = AiPanelLogic.ViewCachedHistoryButtonText,
                                IsHollowPill = true
                            });
                            block.LocalHitRegions.Add(new HitRegion
                            {
                                Kind = HitTargetKind.StatusViewCache,
                                TurnIndex = pendingTurn.TurnIndex,
                                Index = 0,
                                ContentRect = cacheRect
                            });
                        }
                    }

                    block.Height = startY + innerTotalH + bottomMargin;
                }

                _blockCache[cacheId] = block;
                return block;
            }

            private void DrawCachedBlock(Graphics g, AppTheme theme, CachedStreamBlock block)
            {
                int dy = block.PlacedTopY - _scrollOffsetY;
                switch (block.Kind)
                {
                    case CachedBlockKind.AskStrip:
                        DrawCachedAskStrip(g, theme, block, dy);
                        break;
                    case CachedBlockKind.ResultCard:
                        DrawCachedResultCard(g, theme, block, dy);
                        break;
                    case CachedBlockKind.Status:
                        DrawCachedStatus(g, theme, block, dy);
                        break;
                }
            }

            private void DrawCachedAskStrip(Graphics g, AppTheme theme, CachedStreamBlock block, int dy)
            {
                var stripRect = new Rectangle(block.BlockX, dy, block.BlockWidth, block.Height);
                using (GraphicsPath stripPath = ColorHelper.CreateRoundedRectPath(stripRect, block.Radius))
                using (var bgBrush = new SolidBrush(theme.AiAskStripBackground))
                using (var borderPen = new Pen(theme.AiAskStripBorder, Math.Max(1.0f, block.Scale)))
                {
                    g.FillPath(bgBrush, stripPath);
                    g.DrawPath(borderPen, stripPath);
                }

                Rectangle badgeRect = OffsetRect(block.AskBadgeRect, dy);
                int badgeRadius = Math.Max(4, DpiHelper.Scale(block.Scale, 7));
                using (GraphicsPath badgePath = ColorHelper.CreateRoundedRectPath(badgeRect, badgeRadius))
                using (var badgeBrush = new SolidBrush(theme.AiAskBadgeBackground))
                {
                    g.FillPath(badgeBrush, badgePath);
                }

                TextRenderer.DrawText(
                    g,
                    AiPanelLogic.AskBadgeText,
                    _askBadgeFont,
                    badgeRect,
                    theme.AiAskBadgeText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                DrawWrappedLines(
                    g,
                    block.AskQuestionLines,
                    _askTextFont,
                    block.AskTextX,
                    block.AskTextY + dy,
                    block.AskTextWidth,
                    block.AskLinePitch,
                    theme.PrimaryText);

                if (!string.IsNullOrEmpty(block.AskSourceText))
                {
                    Rectangle srcRect = OffsetRect(block.AskSourceRect, dy);
                    TextRenderer.DrawText(
                        g,
                        block.AskSourceText,
                        _cardBadgeFont,
                        srcRect,
                        theme.MutedText,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                }
            }

            private void DrawCachedResultCard(Graphics g, AppTheme theme, CachedStreamBlock block, int dy)
            {
                var cardRect = new Rectangle(block.BlockX, dy, block.BlockWidth, block.Height);
                using (GraphicsPath cardPath = ColorHelper.CreateRoundedRectPath(cardRect, block.Radius))
                using (var cardBrush = new SolidBrush(theme.AiCardBackground))
                using (var cardPen = new Pen(theme.AiCardBorder, Math.Max(1.1f, 1.2f * block.Scale)))
                {
                    g.FillPath(cardBrush, cardPath);
                    g.DrawPath(cardPen, cardPath);
                }

                if (block.HasCardHeader)
                {
                    if (!string.IsNullOrEmpty(block.CardTitle) && !block.CardTitleRect.IsEmpty)
                    {
                        TextRenderer.DrawText(
                            g,
                            block.CardTitle,
                            _cardTitleFont,
                            OffsetRect(block.CardTitleRect, dy),
                            theme.PrimaryText,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    }

                    if (block.CardShowCacheBadge && !block.CardCacheBadgeRect.IsEmpty)
                    {
                        Rectangle badgeRect = OffsetRect(block.CardCacheBadgeRect, dy);
                        using (GraphicsPath badgePath = ColorHelper.CreateRoundedRectPath(badgeRect, Math.Max(4, badgeRect.Height / 2)))
                        using (var badgeBrush = new SolidBrush(theme.AiCacheBadgeBackground))
                        {
                            g.FillPath(badgeBrush, badgePath);
                        }

                        TextRenderer.DrawText(
                            g,
                            AiPanelLogic.CacheBadgeText,
                            _cardBadgeFont,
                            badgeRect,
                            theme.AiCacheBadgeText,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    }

                    if (!string.IsNullOrEmpty(block.CardQuizProgressText) && !block.CardQuizProgressRect.IsEmpty)
                    {
                        TextRenderer.DrawText(
                            g,
                            block.CardQuizProgressText,
                            _cardProgressFont,
                            OffsetRect(block.CardQuizProgressRect, dy),
                            theme.MutedText,
                            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    }

                    if (!block.CardHeaderDividerRect.IsEmpty)
                    {
                        using (var divBrush = new SolidBrush(theme.AiDividerColor))
                        {
                            g.FillRectangle(divBrush, OffsetRect(block.CardHeaderDividerRect, dy));
                        }
                    }
                }

                switch (block.CardResultKind)
                {
                    case AiParsedResultKind.Explain:
                    case AiParsedResultKind.FreeAsk:
                        DrawCachedExplainCard(g, theme, block, dy);
                        break;
                    case AiParsedResultKind.Hint:
                        DrawCachedHintCard(g, theme, block, dy);
                        break;
                    case AiParsedResultKind.Quiz:
                        DrawCachedQuizCard(g, theme, block, dy);
                        break;
                    case AiParsedResultKind.KeyPoints:
                        DrawCachedKeyPointsCard(g, theme, block, dy);
                        break;
                }
            }

            private void DrawCachedExplainCard(Graphics g, AppTheme theme, CachedStreamBlock block, int dy)
            {
                if (block.ExplainParagraphs != null)
                {
                    for (int i = 0; i < block.ExplainParagraphs.Count; i++)
                    {
                        CachedTextBlock para = block.ExplainParagraphs[i];
                        DrawWrappedLines(g, para.Lines, _bodyFont, para.X, para.Y + dy, para.MaxWidth, para.LinePitch, theme.AiBodyText);
                    }
                }

                if (block.HasTakeaway)
                {
                    Rectangle boxRect = OffsetRect(block.TakeawayBoxRect, dy);
                    int boxRadius = DpiHelper.Scale(block.Scale, 12);
                    using (GraphicsPath boxPath = ColorHelper.CreateRoundedRectPath(boxRect, boxRadius))
                    using (var bgBrush = new SolidBrush(theme.AiScopeRowBackground))
                    using (var borderPen = new Pen(theme.AiDividerColor, 1.2f))
                    {
                        g.FillPath(bgBrush, boxPath);
                        g.DrawPath(borderPen, boxPath);

                        GraphicsState saved = g.Save();
                        try
                        {
                            g.SetClip(boxPath, CombineMode.Intersect);
                            using (var stripeBrush = new SolidBrush(theme.AccentClay))
                            {
                                g.FillRectangle(stripeBrush, boxRect.X, boxRect.Y, block.TakeawayStripeWidth, boxRect.Height);
                            }
                        }
                        finally
                        {
                            g.Restore(saved);
                        }
                    }

                    DrawWrappedLines(
                        g,
                        block.TakeawayLines,
                        _subHeadingFont,
                        block.TakeawayTextX,
                        block.TakeawayTextY + dy,
                        block.TakeawayTextWidth,
                        block.TakeawayLinePitch,
                        theme.PrimaryText);
                }
            }

            private void DrawCachedHintCard(Graphics g, AppTheme theme, CachedStreamBlock block, int dy)
            {
                int layerRadius = DpiHelper.Scale(block.Scale, 12);

                if (block.HintLayers != null)
                {
                    for (int i = 0; i < block.HintLayers.Count; i++)
                    {
                        CachedHintLayerItem layer = block.HintLayers[i];
                        Color bgColor;
                        Color borderColor;
                        Color stripeColor;
                        Color titleColor;
                        Color bodyColor;
                        if (layer.LayerNumber == 1)
                        {
                            bgColor = theme.AiHintLayer1Background;
                            borderColor = theme.AiCardBorder;
                            stripeColor = theme.AiHintLayer1Stripe;
                            titleColor = theme.PrimaryText;
                            bodyColor = theme.AiBodyText;
                        }
                        else if (layer.LayerNumber == 2)
                        {
                            bgColor = theme.AiHintLayer2Background;
                            borderColor = theme.AiDividerColor;
                            stripeColor = theme.AiHintLayer2Stripe;
                            titleColor = theme.AiBodyText;
                            bodyColor = theme.AiBodyText;
                        }
                        else
                        {
                            bgColor = theme.AiHintLayer3Background;
                            borderColor = theme.AiHintLayer3Stripe;
                            stripeColor = theme.AiHintLayer3Stripe;
                            titleColor = theme.AiHintLayer3Text;
                            bodyColor = theme.AiHintLayer3Text;
                        }

                        Rectangle boxRect = OffsetRect(layer.BoxRect, dy);
                        using (GraphicsPath boxPath = ColorHelper.CreateRoundedRectPath(boxRect, layerRadius))
                        using (var bgBrush = new SolidBrush(bgColor))
                        {
                            g.FillPath(bgBrush, boxPath);
                            if (layer.DrawBorder)
                            {
                                using (var pen = new Pen(borderColor, 1.2f))
                                {
                                    g.DrawPath(pen, boxPath);
                                }
                            }

                            GraphicsState saved = g.Save();
                            try
                            {
                                g.SetClip(boxPath, CombineMode.Intersect);
                                using (var stripeBrush = new SolidBrush(stripeColor))
                                {
                                    g.FillRectangle(stripeBrush, boxRect.X, boxRect.Y, layer.StripeWidth, boxRect.Height);
                                }
                            }
                            finally
                            {
                                g.Restore(saved);
                            }
                        }

                        TextRenderer.DrawText(
                            g,
                            layer.Title,
                            _subHeadingFont,
                            OffsetRect(layer.TitleRect, dy),
                            titleColor,
                            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                        DrawWrappedLines(
                            g,
                            layer.BodyLines,
                            _bodyFont,
                            layer.BodyX,
                            layer.BodyY + dy,
                            layer.BodyWidth,
                            layer.BodyPitch,
                            bodyColor);
                    }
                }

                if (block.HintToggles != null)
                {
                    for (int i = 0; i < block.HintToggles.Count; i++)
                    {
                        CachedHintToggleItem trig = block.HintToggles[i];
                        var hr = new HitRegion { Kind = trig.Kind, TurnIndex = block.TurnIndex, Index = 0 };
                        DrawHintToggleBar(
                            g,
                            theme,
                            OffsetRect(trig.Rect, dy),
                            trig.Text,
                            trig.Expanded,
                            _hoverTarget.Matches(hr),
                            _pressedTarget.Matches(hr),
                            layerRadius,
                            block.Scale,
                            block.UiScale);
                    }
                }
            }

            private void DrawCachedQuizCard(Graphics g, AppTheme theme, CachedStreamBlock block, int dy)
            {
                if (block.QuizStemLines != null)
                {
                    DrawWrappedLines(
                        g,
                        block.QuizStemLines,
                        _stemFont,
                        block.QuizStemX,
                        block.QuizStemY + dy,
                        block.QuizStemWidth,
                        block.QuizStemPitch,
                        theme.PrimaryText);
                }

                int optRadius = DpiHelper.Scale(block.Scale, 12);
                if (block.QuizOptions != null)
                {
                    for (int i = 0; i < block.QuizOptions.Count; i++)
                    {
                        CachedQuizOptionItem opt = block.QuizOptions[i];
                        Rectangle drawRect = OffsetRect(opt.Rect, dy);
                        var hr = new HitRegion { Kind = HitTargetKind.QuizOption, TurnIndex = block.TurnIndex, Index = opt.OptionIndex };
                        bool isHovered = !opt.Answered && _hoverTarget.Matches(hr);
                        bool isPressed = !opt.Answered && _pressedTarget.Matches(hr);

                        Color fill;
                        Color border;
                        Color fg;
                        float borderW = Math.Max(1.3f, 1.5f * block.Scale);

                        if (!opt.Answered)
                        {
                            fill = isPressed
                                ? theme.AiCardPressedBackground
                                : (isHovered ? theme.AiCardHoverBackground : theme.AiCardBackground);
                            border = (isHovered || isPressed) ? theme.AiCardHoverBorder : theme.AiCardBorder;
                            fg = theme.PrimaryText;
                        }
                        else if (opt.IsCorrectOption)
                        {
                            fill = theme.AiQuizCorrectBackground;
                            border = theme.AiQuizCorrectBorder;
                            fg = theme.AiQuizCorrectText;
                            borderW = Math.Max(1.8f, 2.0f * block.Scale);
                        }
                        else if (opt.IsPickedOption)
                        {
                            fill = theme.AiQuizWrongBackground;
                            border = theme.AiQuizWrongBorder;
                            fg = theme.AiQuizWrongText;
                        }
                        else
                        {
                            fill = theme.AiQuizDimBackground;
                            border = theme.AiQuizDimBorder;
                            fg = theme.AiQuizDimText;
                        }

                        using (GraphicsPath optPath = ColorHelper.CreateRoundedRectPath(drawRect, optRadius))
                        using (var fillBrush = new SolidBrush(fill))
                        using (var borderPen = new Pen(border, borderW))
                        {
                            g.FillPath(fillBrush, optPath);
                            g.DrawPath(borderPen, optPath);
                        }

                        Font optFont = opt.UseBoldFont ? _optionBoldFont : _optionFont;
                        DrawWrappedLines(g, opt.Lines, optFont, opt.TextX, opt.TextY + dy, opt.TextWidth, opt.LinePitch, fg);

                        if (!string.IsNullOrEmpty(opt.RightTag))
                        {
                            Rectangle glyphRect = OffsetRect(opt.GlyphRect, dy);
                            if (opt.DrawCheckGlyph)
                            {
                                DrawCheckmarkGlyph(g, glyphRect, block.Scale, fg);
                            }
                            else if (opt.DrawCrossGlyph)
                            {
                                DrawCrossGlyph(g, glyphRect, block.Scale, fg);
                            }

                            TextRenderer.DrawText(
                                g,
                                opt.RightTag,
                                _optionBoldFont,
                                OffsetRect(opt.RightTagRect, dy),
                                fg,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                        }
                    }
                }

                if (block.QuizExplain != null)
                {
                    CachedQuizExplainItem exp = block.QuizExplain;
                    Rectangle expRect = OffsetRect(exp.BoxRect, dy);
                    using (GraphicsPath expPath = ColorHelper.CreateRoundedRectPath(expRect, DpiHelper.Scale(block.Scale, 12)))
                    using (var expBrush = new SolidBrush(theme.AiQuizExplainBackground))
                    {
                        g.FillPath(expBrush, expPath);
                    }

                    Color fbColor = exp.PickedCorrect ? theme.AiQuizCorrectText : theme.AiQuizWrongFeedbackText;
                    if (exp.PickedCorrect && !exp.CheckRect.IsEmpty)
                    {
                        DrawCheckmarkGlyph(g, OffsetRect(exp.CheckRect, dy), block.Scale, fbColor);
                    }

                    TextRenderer.DrawText(
                        g,
                        exp.FeedbackLabel,
                        _subHeadingFont,
                        OffsetRect(exp.FeedbackRect, dy),
                        fbColor,
                        TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                    DrawWrappedLines(g, exp.Lines, _bodyFont, exp.TextX, exp.TextY + dy, exp.TextWidth, exp.LinePitch, theme.AiBodyText);
                }

                if (!block.QuizNextButtonRect.IsEmpty)
                {
                    Rectangle drawNext = OffsetRect(block.QuizNextButtonRect, dy);
                    var nextHit = new HitRegion { Kind = HitTargetKind.QuizNext, TurnIndex = block.TurnIndex, Index = 0 };
                    bool hov = _hoverTarget.Matches(nextHit);
                    bool prs = _pressedTarget.Matches(nextHit);
                    Color btnBg = prs
                        ? ColorHelper.AdjustBrightness(theme.AiPrimaryButtonHoverFill, 0.92f)
                        : (hov ? theme.AiPrimaryButtonHoverFill : theme.AiPrimaryButtonFill);

                    using (GraphicsPath btnPath = ColorHelper.CreateRoundedRectPath(drawNext, DpiHelper.Scale(block.Scale, 12)))
                    using (var btnBrush = new SolidBrush(btnBg))
                    {
                        g.FillPath(btnBrush, btnPath);
                    }

                    TextRenderer.DrawText(
                        g,
                        AiPanelLogic.QuizNextButtonText,
                        _statusBtnFont,
                        drawNext,
                        theme.AiPrimaryButtonText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                }
                else if (block.QuizSummary != null)
                {
                    CachedQuizSummaryItem sum = block.QuizSummary;
                    Rectangle sumRect = OffsetRect(sum.BoxRect, dy);
                    using (GraphicsPath sumPath = ColorHelper.CreateRoundedRectPath(sumRect, DpiHelper.Scale(block.Scale, 12)))
                    using (var sumBrush = new SolidBrush(theme.AiScopeRowBackground))
                    using (var sumPen = new Pen(theme.AiDividerColor, 1.2f))
                    {
                        g.FillPath(sumBrush, sumPath);
                        g.DrawPath(sumPen, sumPath);
                    }

                    DrawWrappedLines(g, sum.Lines, _subHeadingFont, sum.TextX, sum.TextY + dy, sum.TextWidth, sum.LinePitch, theme.PrimaryText);
                }
            }

            private void DrawCachedKeyPointsCard(Graphics g, AppTheme theme, CachedStreamBlock block, int dy)
            {
                if (block.KeyPointRows != null)
                {
                    for (int i = 0; i < block.KeyPointRows.Count; i++)
                    {
                        CachedKeyPointItem kp = block.KeyPointRows[i];
                        Rectangle circleRect = OffsetRect(kp.CircleRect, dy);
                        using (var circleBrush = new SolidBrush(theme.AiKeyPointBadgeBackground))
                        {
                            g.FillEllipse(circleBrush, circleRect);
                        }

                        TextRenderer.DrawText(
                            g,
                            kp.NumberText,
                            _badgeFont,
                            circleRect,
                            theme.AiKeyPointBadgeText,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                        DrawWrappedLines(g, kp.Lines, _bodyFont, kp.TextX, kp.TextY + dy, kp.TextWidth, kp.LinePitch, theme.AiBodyText);
                    }
                }

                if (!block.PitfallsBoxRect.IsEmpty && block.PitfallLines != null)
                {
                    Rectangle warnRect = OffsetRect(block.PitfallsBoxRect, dy);
                    using (GraphicsPath warnPath = ColorHelper.CreateRoundedRectPath(warnRect, DpiHelper.Scale(block.Scale, 12)))
                    using (var warnBrush = new SolidBrush(theme.AiWarnBoxBackground))
                    using (var warnPen = new Pen(theme.AiWarnBoxBorder, 1.2f))
                    {
                        g.FillPath(warnBrush, warnPath);
                        g.DrawPath(warnPen, warnPath);
                    }

                    TextRenderer.DrawText(
                        g,
                        AiPanelLogic.KeyPointsPitfallsTitle,
                        _subHeadingFont,
                        OffsetRect(block.PitfallsTitleRect, dy),
                        theme.AiWarnBoxTitleText,
                        TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                    for (int i = 0; i < block.PitfallLines.Count; i++)
                    {
                        CachedPitfallLine pit = block.PitfallLines[i];
                        DrawWrappedLines(g, pit.Lines, _bodyFont, pit.X, pit.Y + dy, pit.Width, pit.Pitch, theme.AiWarnBoxBodyText);
                    }
                }
            }

            private void DrawCachedStatus(Graphics g, AppTheme theme, CachedStreamBlock block, int dy)
            {
                if (!block.StatusIsStandalone)
                {
                    var cardRect = new Rectangle(block.BlockX, dy, block.BlockWidth, block.Height);
                    using (GraphicsPath cardPath = ColorHelper.CreateRoundedRectPath(cardRect, block.Radius))
                    using (var cardBrush = new SolidBrush(theme.AiCardBackground))
                    using (var cardPen = new Pen(theme.AiCardBorder, Math.Max(1.1f, 1.2f * block.Scale)))
                    {
                        g.FillPath(cardBrush, cardPath);
                        g.DrawPath(cardPen, cardPath);
                    }
                }

                Rectangle iconRect = OffsetRect(block.StatusIconRect, dy);
                int centerBaseX = block.StatusIsStandalone ? 0 : block.BlockX;
                int centerSpanW = block.StatusViewportWidth;

                if (block.StatusPhase == AiResultPhase.Loading || block.StatusPhase == AiResultPhase.Slow)
                {
                    float penW = Math.Max(3.0f, 3.5f * block.Scale);
                    using (var trackPen = new Pen(theme.AiDividerColor, penW))
                    using (var arcPen = new Pen(theme.AccentClay, penW))
                    {
                        arcPen.StartCap = LineCap.Round;
                        arcPen.EndCap = LineCap.Round;
                        g.DrawEllipse(trackPen, iconRect);
                        g.DrawArc(arcPen, iconRect, _angleDeg, 105);
                    }

                    DrawCenteredWrappedLines(g, block.StatusMainLines, _statusMsgFont, centerBaseX, centerSpanW, block.StatusMainY + dy, block.StatusMainPitch, theme.AiBodyText);
                    if (block.StatusPhase == AiResultPhase.Slow && block.StatusSlowLines != null)
                    {
                        DrawCenteredWrappedLines(g, block.StatusSlowLines, _statusMsgFont, centerBaseX, centerSpanW, block.StatusSlowY + dy, block.StatusSlowPitch, theme.MutedText);
                    }
                }
                else
                {
                    if (block.StatusPhase == AiResultPhase.Offline)
                    {
                        DrawOfflineIcon(g, iconRect, block.Scale, theme.AiStatusIconColor);
                    }
                    else if (block.StatusPhase == AiResultPhase.Quota)
                    {
                        DrawMoonIcon(g, iconRect, block.Scale, theme.AiStatusIconColor);
                    }
                    else
                    {
                        DrawNoticeRetryIcon(g, iconRect, block.Scale, theme.AiStatusIconColor);
                    }

                    DrawCenteredWrappedLines(g, block.StatusMainLines, _statusMsgFont, centerBaseX, centerSpanW, block.StatusMainY + dy, block.StatusMainPitch, theme.AiBodyText);
                }

                if (block.StatusButtons != null)
                {
                    for (int i = 0; i < block.StatusButtons.Count; i++)
                    {
                        CachedStatusButtonItem sb = block.StatusButtons[i];
                        var hr = new HitRegion { Kind = sb.Kind, TurnIndex = block.TurnIndex, Index = 0 };
                        DrawStatusCapsuleButton(
                            g,
                            theme,
                            OffsetRect(sb.Rect, dy),
                            sb.Text,
                            sb.IsHollowPill,
                            _hoverTarget.Matches(hr),
                            _pressedTarget.Matches(hr),
                            block.Scale);
                    }
                }
            }

            private void DrawHintToggleBar(
                Graphics g,
                AppTheme theme,
                Rectangle rect,
                string text,
                bool expanded,
                bool isHovered,
                bool isPressed,
                int radius,
                float scale,
                float uiScale)
            {
                Color fill = isPressed
                    ? theme.AiCardPressedBackground
                    : (isHovered ? theme.AiHintToggleHoverBackground : theme.AiHintToggleBackground);
                Color border = isHovered ? theme.AiCardHoverBorder : theme.AiHintToggleBorder;
                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 20);

                using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(rect, radius))
                using (var fillBrush = new SolidBrush(fill))
                using (var pen = new Pen(border, 1.2f))
                {
                    g.FillPath(fillBrush, path);
                    g.DrawPath(pen, path);
                }

                int triW = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
                int triH = AiPanelLayoutHelper.ScalePx(scale, uiScale, 7);
                int triX = rect.Right - padX - triW;
                int triY = rect.Y + (rect.Height - triH) / 2;

                var txtRect = new Rectangle(rect.X + padX, rect.Y, Math.Max(20, triX - padX - (rect.X + padX)), rect.Height);
                TextRenderer.DrawText(
                    g,
                    text,
                    _subHeadingFont,
                    txtRect,
                    theme.AiBodyText,
                    TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding);

                PointF[] triPts = expanded
                    ? new[]
                    {
                        new PointF(triX, triY + triH),
                        new PointF(triX + triW, triY + triH),
                        new PointF(triX + triW * 0.5f, triY)
                    }
                    : new[]
                    {
                        new PointF(triX, triY),
                        new PointF(triX + triW, triY),
                        new PointF(triX + triW * 0.5f, triY + triH)
                    };
                using (var triBrush = new SolidBrush(theme.MutedText))
                {
                    g.FillPolygon(triBrush, triPts);
                }
            }

            private void MeasureStatusButton(Graphics g, string text, float scale, float uiScale, out int width, out int height)
            {
                int txtW = MeasureSingleLineWidth(g, text, _statusBtnFont);
                int txtH = MeasureSingleLineHeight(g, _statusBtnFont);
                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 26);
                int minW = AiPanelLayoutHelper.ScalePx(scale, uiScale, 140);
                int minH = AiPanelLayoutHelper.ScalePx(scale, uiScale, AiPanelLayoutHelper.StatusButtonMinHeightLogical);
                width = Math.Max(minW, txtW + padX * 2);
                height = Math.Max(minH, txtH + AiPanelLayoutHelper.ScalePx(scale, uiScale, 14));
            }

            private void DrawStatusCapsuleButton(
                Graphics g,
                AppTheme theme,
                Rectangle rect,
                string text,
                bool isHollowPill,
                bool isHovered,
                bool isPressed,
                float scale)
            {
                int radius = isHollowPill ? Math.Max(4, rect.Height / 2) : DpiHelper.Scale(scale, 12);
                Color fill;
                Color border;
                Color fg;

                if (isHollowPill)
                {
                    fill = isPressed ? theme.AiCardPressedBackground : (isHovered ? theme.AiPillButtonHoverFill : theme.AiPillButtonFill);
                    border = isHovered ? theme.AccentClayDark : theme.AiPillButtonBorder;
                    fg = isHovered ? theme.AccentClayDark : theme.AiPillButtonText;
                }
                else
                {
                    fill = isPressed
                        ? ColorHelper.AdjustBrightness(theme.AiPrimaryButtonHoverFill, 0.92f)
                        : (isHovered ? theme.AiPrimaryButtonHoverFill : theme.AiPrimaryButtonFill);
                    border = Color.Empty;
                    fg = theme.AiPrimaryButtonText;
                }

                using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(rect, radius))
                using (var fillBrush = new SolidBrush(fill))
                {
                    g.FillPath(fillBrush, path);
                    if (isHollowPill)
                    {
                        using (var pen = new Pen(border, Math.Max(1.4f, 1.6f * scale)))
                        {
                            g.DrawPath(pen, path);
                        }
                    }
                }

                TextRenderer.DrawText(
                    g,
                    text,
                    _statusBtnFont,
                    rect,
                    fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }

            private void SyncScrollBar()
            {
                int viewportH = Math.Max(1, ClientSize.Height);
                bool show = _contentHeight > viewportH;
                if (_scrollBar.Visible != show)
                {
                    _scrollBar.Visible = show;
                }

                int maxScroll = Math.Max(0, _contentHeight - viewportH);
                _scrollOffsetY = Math.Max(0, Math.Min(maxScroll, _scrollOffsetY));

                _syncingScroll = true;
                try
                {
                    int smallChange = Math.Max(16, DpiHelper.Scale(this, 36));
                    _scrollBar.Minimum = 0;
                    _scrollBar.SmallChange = smallChange;
                    _scrollBar.LargeChange = Math.Max(smallChange, viewportH);
                    _scrollBar.Maximum = Math.Max(0, _contentHeight - 1);
                    int safeVal = Math.Max(_scrollBar.Minimum, Math.Min(maxScroll, _scrollOffsetY));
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

            private static Rectangle OffsetRect(Rectangle r, int dy)
            {
                return new Rectangle(r.X, r.Y + dy, r.Width, r.Height);
            }

            private static int MeasureSingleLineHeight(Graphics g, Font font)
            {
                return MeasureSingleLineSize(g, "测Ag", font).Height;
            }

            private static int MeasureSingleLineWidth(Graphics g, string text, Font font)
            {
                return MeasureSingleLineSize(g, string.IsNullOrEmpty(text) ? " " : text, font).Width;
            }

            private static Size MeasureSingleLineSize(Graphics g, string text, Font font)
            {
                TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                return g != null
                    ? TextRenderer.MeasureText(g, text, font, new Size(int.MaxValue, int.MaxValue), flags)
                    : TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), flags);
            }

            private static int MeasureWrappedText(
                Graphics g,
                string text,
                Font font,
                int maxWidth,
                out List<string> lines,
                out int linePitch)
            {
                int singleH = MeasureSingleLineHeight(g, font);
                linePitch = Math.Max(singleH + 4, (int)Math.Ceiling(singleH * 1.26f));
                lines = BreakWrappedLines(g, text ?? string.Empty, font, Math.Max(40, maxWidth));
                return Math.Max(linePitch, lines.Count * linePitch);
            }

            private static List<string> WrapLinesMaxWithEllipsis(
                Graphics g,
                string text,
                Font font,
                int maxWidth,
                int maxLines)
            {
                List<string> lines = BreakWrappedLines(g, text ?? string.Empty, font, Math.Max(40, maxWidth));
                if (maxLines <= 0 || lines.Count <= maxLines)
                {
                    return lines;
                }

                var capped = new List<string>(maxLines);
                for (int i = 0; i < maxLines - 1; i++)
                {
                    capped.Add(lines[i]);
                }

                var remainder = new StringBuilder();
                for (int i = maxLines - 1; i < lines.Count; i++)
                {
                    if (!string.IsNullOrEmpty(lines[i]))
                    {
                        if (remainder.Length > 0)
                        {
                            remainder.Append(' ');
                        }
                        remainder.Append(lines[i]);
                    }
                }

                string remText = remainder.ToString();
                const string ellipsis = "…";
                if (MeasureSingleLineWidth(g, remText, font) <= maxWidth)
                {
                    capped.Add(remText);
                    return capped;
                }

                int lo = 0;
                int hi = remText.Length;
                int best = 0;
                while (lo <= hi)
                {
                    int mid = lo + (hi - lo) / 2;
                    string candidate = remText.Substring(0, mid) + ellipsis;
                    if (MeasureSingleLineWidth(g, candidate, font) <= maxWidth)
                    {
                        best = mid;
                        lo = mid + 1;
                    }
                    else
                    {
                        hi = mid - 1;
                    }
                }

                capped.Add(best > 0 ? remText.Substring(0, best) + ellipsis : ellipsis);
                return capped;
            }

            private static List<string> BreakWrappedLines(Graphics g, string text, Font font, int maxWidth)
            {
                var result = new List<string>();
                if (string.IsNullOrEmpty(text))
                {
                    result.Add(string.Empty);
                    return result;
                }

                string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
                string[] rawLines = normalized.Split('\n');
                for (int r = 0; r < rawLines.Length; r++)
                {
                    string line = rawLines[r];
                    if (line.Length == 0)
                    {
                        result.Add(string.Empty);
                        continue;
                    }

                    int start = 0;
                    while (start < line.Length)
                    {
                        string rem = line.Substring(start);
                        if (MeasureSingleLineWidth(g, rem, font) <= maxWidth)
                        {
                            result.Add(rem);
                            break;
                        }

                        int lo = 1;
                        int hi = line.Length - start;
                        int best = 1;
                        while (lo <= hi)
                        {
                            int mid = lo + (hi - lo) / 2;
                            string candidate = line.Substring(start, mid);
                            if (MeasureSingleLineWidth(g, candidate, font) <= maxWidth)
                            {
                                best = mid;
                                lo = mid + 1;
                            }
                            else
                            {
                                hi = mid - 1;
                            }
                        }

                        if (best < line.Length - start && IsAsciiWordChar(line[start + best - 1]) && IsAsciiWordChar(line[start + best]))
                        {
                            int back = best - 1;
                            while (back > 0 && IsAsciiWordChar(line[start + back - 1]))
                            {
                                back--;
                            }

                            if (back > 0)
                            {
                                best = back;
                            }
                        }

                        result.Add(line.Substring(start, best));
                        start += best;
                        while (start < line.Length && line[start] == ' ')
                        {
                            start++;
                        }
                    }
                }

                return result;
            }

            private static bool IsAsciiWordChar(char ch)
            {
                return (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9');
            }

            private static void DrawWrappedLines(
                Graphics g,
                List<string> lines,
                Font font,
                int x,
                int y,
                int maxWidth,
                int linePitch,
                Color color)
            {
                if (lines == null)
                {
                    return;
                }

                TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                for (int i = 0; i < lines.Count; i++)
                {
                    if (!string.IsNullOrEmpty(lines[i]))
                    {
                        var rect = new Rectangle(x, y + i * linePitch, maxWidth + 4, linePitch);
                        TextRenderer.DrawText(g, lines[i], font, rect, color, flags);
                    }
                }
            }

            private static void DrawCenteredWrappedLines(
                Graphics g,
                List<string> lines,
                Font font,
                int baseX,
                int spanW,
                int y,
                int linePitch,
                Color color)
            {
                if (lines == null)
                {
                    return;
                }

                TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                for (int i = 0; i < lines.Count; i++)
                {
                    if (!string.IsNullOrEmpty(lines[i]))
                    {
                        var rect = new Rectangle(baseX + 8, y + i * linePitch, Math.Max(20, spanW - 16), linePitch);
                        TextRenderer.DrawText(g, lines[i], font, rect, color, flags);
                    }
                }
            }

            private static void DrawCheckmarkGlyph(Graphics g, Rectangle bounds, float scale, Color strokeColor)
            {
                float strokeW = Math.Max(2.2f, 2.5f * scale);
                PointF[] pts = new[]
                {
                    new PointF(bounds.X + bounds.Width * 0.12f, bounds.Y + bounds.Height * 0.54f),
                    new PointF(bounds.X + bounds.Width * 0.42f, bounds.Y + bounds.Height * 0.80f),
                    new PointF(bounds.X + bounds.Width * 0.88f, bounds.Y + bounds.Height * 0.22f)
                };

                using (var pen = new Pen(strokeColor, strokeW))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, pts);
                }
            }

            private static void DrawCrossGlyph(Graphics g, Rectangle bounds, float scale, Color strokeColor)
            {
                float strokeW = Math.Max(2.2f, 2.4f * scale);
                float left = bounds.X + bounds.Width * 0.22f;
                float right = bounds.X + bounds.Width * 0.78f;
                float top = bounds.Y + bounds.Height * 0.22f;
                float bottom = bounds.Y + bounds.Height * 0.78f;

                using (var pen = new Pen(strokeColor, strokeW))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, left, top, right, bottom);
                    g.DrawLine(pen, right, top, left, bottom);
                }
            }

            private static void DrawOfflineIcon(Graphics g, Rectangle bounds, float scale, Color strokeColor)
            {
                float strokeW = Math.Max(2.4f, 2.6f * scale);
                float cx = bounds.X + bounds.Width * 0.5f;
                float bottomY = bounds.Y + bounds.Height * 0.78f;

                using (var pen = new Pen(strokeColor, strokeW))
                using (var dotBrush = new SolidBrush(strokeColor))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;

                    float r1 = bounds.Width * 0.42f;
                    g.DrawArc(pen, cx - r1, bottomY - r1, r1 * 2f, r1 * 2f, 220, 100);

                    float r2 = bounds.Width * 0.26f;
                    g.DrawArc(pen, cx - r2, bottomY - r2, r2 * 2f, r2 * 2f, 220, 100);

                    float dotR = Math.Max(2.5f, 3.0f * scale);
                    g.FillEllipse(dotBrush, cx - dotR, bottomY - dotR, dotR * 2f, dotR * 2f);

                    g.DrawLine(
                        pen,
                        bounds.X + bounds.Width * 0.16f,
                        bounds.Y + bounds.Height * 0.20f,
                        bounds.X + bounds.Width * 0.84f,
                        bounds.Y + bounds.Height * 0.82f);
                }
            }

            private static void DrawMoonIcon(Graphics g, Rectangle bounds, float scale, Color strokeColor)
            {
                using (var path = new GraphicsPath())
                {
                    float cx = bounds.X + bounds.Width * 0.48f;
                    float cy = bounds.Y + bounds.Height * 0.50f;
                    float outerR = bounds.Width * 0.36f;

                    path.AddArc(cx - outerR, cy - outerR, outerR * 2f, outerR * 2f, 48, 264);
                    float innerCx = cx + outerR * 0.42f;
                    float innerCy = cy - outerR * 0.14f;
                    float innerR = outerR * 0.78f;
                    path.AddArc(innerCx - innerR, innerCy - innerR, innerR * 2f, innerR * 2f, 290, -180);
                    path.CloseFigure();

                    using (var pen = new Pen(strokeColor, Math.Max(2.2f, 2.4f * scale)))
                    using (var fillBrush = new SolidBrush(Color.FromArgb(42, strokeColor)))
                    {
                        pen.LineJoin = LineJoin.Round;
                        g.FillPath(fillBrush, path);
                        g.DrawPath(pen, path);
                    }
                }
            }

            private static void DrawNoticeRetryIcon(Graphics g, Rectangle bounds, float scale, Color strokeColor)
            {
                float strokeW = Math.Max(2.4f, 2.6f * scale);
                var arcRect = new RectangleF(
                    bounds.X + bounds.Width * 0.14f,
                    bounds.Y + bounds.Height * 0.14f,
                    bounds.Width * 0.72f,
                    bounds.Height * 0.72f);

                using (var pen = new Pen(strokeColor, strokeW))
                using (var dotBrush = new SolidBrush(strokeColor))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, arcRect, -60, 290);

                    float dotR = Math.Max(2.2f, 2.4f * scale);
                    float midY = bounds.Y + bounds.Height * 0.50f;
                    float cx = bounds.X + bounds.Width * 0.50f;
                    float gap = bounds.Width * 0.13f;
                    g.FillEllipse(dotBrush, cx - gap - dotR, midY - dotR, dotR * 2f, dotR * 2f);
                    g.FillEllipse(dotBrush, cx - dotR, midY - dotR, dotR * 2f, dotR * 2f);
                    g.FillEllipse(dotBrush, cx + gap - dotR, midY - dotR, dotR * 2f, dotR * 2f);
                }
            }
        }

        private readonly BackLinkControl _backButton;
        private readonly ResultBodyCanvas _bodyCanvas;

        private Font _titleFont;
        private Font _progressFont;
        private Font _cacheBadgeFont;

        private AiResultPhase _phase = AiResultPhase.None;
        private string _headerTitle = string.Empty;
        private string _displayHeaderTitle = string.Empty;
        private string _turnCounterText = string.Empty;
        private bool _showCacheBadge;
        private string _quizProgressText = string.Empty;
        private HeaderLayout _cachedHeaderLayout;

        public event EventHandler BackClicked;
        public event EventHandler<int> HintStep2ToggleRequested;
        public event EventHandler<int> HintStep3ToggleRequested;
        public event EventHandler<AiQuizOptionSelectionEventArgs> QuizOptionSelected;
        public event EventHandler<int> QuizNextRequested;
        public event EventHandler SwitchMethodRequested;
        public event EventHandler RetryRequested;
        public event EventHandler ViewCachedHistoryRequested;

        public AiResultViewControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            _titleFont = FontManager.CreateFont(AiPanelLayoutHelper.ResultTitleFontSizePt, FontStyle.Bold);
            _progressFont = FontManager.CreateFont(AiPanelLayoutHelper.QuizProgressFontSizePt, FontStyle.Regular);
            _cacheBadgeFont = FontManager.CreateFont(AiPanelLayoutHelper.CacheBadgeFontSizePt, FontStyle.Regular);

            _backButton = new BackLinkControl();
            _backButton.Clicked += OnBackButtonClicked;

            _bodyCanvas = new ResultBodyCanvas();
            _bodyCanvas.HintStep2ToggleRequested += (s, turnIdx) => HintStep2ToggleRequested?.Invoke(this, turnIdx);
            _bodyCanvas.HintStep3ToggleRequested += (s, turnIdx) => HintStep3ToggleRequested?.Invoke(this, turnIdx);
            _bodyCanvas.QuizOptionSelected += (s, args) => QuizOptionSelected?.Invoke(this, args);
            _bodyCanvas.QuizNextRequested += (s, turnIdx) => QuizNextRequested?.Invoke(this, turnIdx);
            _bodyCanvas.SwitchMethodRequested += (s, e) => SwitchMethodRequested?.Invoke(this, EventArgs.Empty);
            _bodyCanvas.RetryRequested += (s, e) => RetryRequested?.Invoke(this, EventArgs.Empty);
            _bodyCanvas.ViewCachedHistoryRequested += (s, e) => ViewCachedHistoryRequested?.Invoke(this, EventArgs.Empty);

            Controls.Add(_backButton);
            Controls.Add(_bodyCanvas);

            RefreshTheme();
            LayoutChildren();
        }

        internal BackLinkControl BackButtonForTest
        {
            get { return _backButton; }
        }

        public string HeaderTitleText
        {
            get { return _headerTitle; }
        }

        public bool IsCacheBadgeVisible
        {
            get { return _showCacheBadge; }
        }

        public string QuizProgressText
        {
            get { return _quizProgressText; }
        }

        public int BodyContentHeightForTest
        {
            get { return _bodyCanvas.LastContentHeight; }
        }

        public int BodyScrollOffsetForTest
        {
            get { return _bodyCanvas.ScrollOffsetY; }
        }

        internal int BodyLayoutMeasurePassCountForTest
        {
            get { return _bodyCanvas.LayoutMeasurePassCountForTest; }
        }

        internal int BodyPaintMeasureCallCountForTest
        {
            get { return _bodyCanvas.PaintMeasureCallCountForTest; }
        }

        internal int BodyLastPaintedBlockCountForTest
        {
            get { return _bodyCanvas.LastPaintedBlockCountForTest; }
        }

        internal int BodyLastSkippedBlockCountForTest
        {
            get { return _bodyCanvas.LastSkippedBlockCountForTest; }
        }

        internal int BodyCachedBlockCountForTest
        {
            get { return _bodyCanvas.CachedBlockCountForTest; }
        }

        public void BindLogic(AiPanelLogic logic, bool hasCachedHistory, bool isVisibleInHost, bool resetScroll)
        {
            BindLogic(
                logic,
                hasCachedHistory,
                isVisibleInHost,
                resetScroll ? AiResultScrollMode.Top : AiResultScrollMode.Preserve,
                0);
        }

        public void BindLogic(
            AiPanelLogic logic,
            bool hasCachedHistory,
            bool isVisibleInHost,
            AiResultScrollMode scrollMode,
            int ensureTurnVisible = 0)
        {
            if (logic == null)
            {
                return;
            }

            _phase = logic.ResultPhase;
            _headerTitle = logic.ResultHeaderTitle;
            _showCacheBadge = _phase == AiResultPhase.Ready && logic.IsResultFromCache;
            _quizProgressText = _phase == AiResultPhase.Ready ? logic.QuizProgressText : string.Empty;

            int completedCount = logic.CompletedTurnCount;
            if (completedCount > 1)
            {
                string scopeText = logic.EntryMode == AiScopeEntryMode.Page && logic.SelectedPageNumber > 0
                    ? AiPanelLogic.FormatPageBadgeText(logic.SelectedPageNumber)
                    : AiPanelLogic.BadgeWholeText;
                _displayHeaderTitle = scopeText;
                _turnCounterText = string.Format(
                    CultureInfo.InvariantCulture,
                    "共 {0}/{1} 轮",
                    completedCount,
                    AiPanelLogic.MaxSessionTurns);
            }
            else if (completedCount == 1)
            {
                AiSessionTurn first = logic.CompletedTurns[0];
                if (first != null && !first.HasAskStrip)
                {
                    // 首轮由四动作按钮发起：卡片顶部沿用动作标题，顶栏仅展示轮次避免重复
                    _displayHeaderTitle = string.Empty;
                    _turnCounterText = string.Format(
                        CultureInfo.InvariantCulture,
                        "第 1/{0} 轮",
                        AiPanelLogic.MaxSessionTurns);
                }
                else
                {
                    _displayHeaderTitle = _headerTitle;
                    _turnCounterText = string.Format(
                        CultureInfo.InvariantCulture,
                        "第 1/{0} 轮",
                        AiPanelLogic.MaxSessionTurns);
                }
            }
            else
            {
                _displayHeaderTitle = _headerTitle;
                _turnCounterText = string.Empty;
            }

            LayoutChildren();
            _bodyCanvas.BindLogicState(logic, hasCachedHistory, isVisibleInHost, scrollMode, ensureTurnVisible);
            Invalidate();
        }

        public void SetAnimating(bool enabled)
        {
            _bodyCanvas.SetAnimating(enabled);
        }

        internal int ResultHeaderHeight => _cachedHeaderLayout.HeaderBottom;
        internal int BodyViewportHeight => _bodyCanvas.ClientSize.Height;

        internal void PageBody(bool down)
        {
            int step = AiPanelLayoutHelper.PageStep(BodyViewportHeight);
            _bodyCanvas.ScrollByDelta(down ? step : -step);
        }

        public void ScrollBodyToBottomForTest()
        {
            _bodyCanvas.ScrollToBottom();
        }

        public void ScrollBodyToOffsetForTest(int offsetY)
        {
            _bodyCanvas.ScrollToOffset(offsetY);
        }

        public int GetAskStripTopYForTest(int turnIndex)
        {
            return _bodyCanvas.GetAskStripTopYForTest(turnIndex);
        }

        public int GetCardTopYForTest(int turnIndex)
        {
            return _bodyCanvas.GetCardTopYForTest(turnIndex);
        }

        public Rectangle GetBodyHitRectForTest(string targetKey, int index = 0)
        {
            return _bodyCanvas.GetHitRectForTest(targetKey, index);
        }

        public Rectangle GetBodyHitRectForTest(int turnIndex, string targetKey, int index = 0)
        {
            return _bodyCanvas.GetHitRectForTest(turnIndex, targetKey, index);
        }

        public bool SimulateBodyClickAtClientPointForTest(Point clientPt)
        {
            return _bodyCanvas.SimulateClickAtClientPointForTest(clientPt);
        }

        public void RefreshTheme()
        {
            BackColor = ThemeManager.Current.AiPanelBackground;
            _backButton.RefreshTheme();
            _bodyCanvas.RefreshTheme();
            Invalidate();
        }

        public void RebuildFonts()
        {
            Font oldTitle = _titleFont;
            Font oldProgress = _progressFont;
            Font oldBadge = _cacheBadgeFont;

            Font nextTitle = FontManager.CreateFont(AiPanelLayoutHelper.ResultTitleFontSizePt, FontStyle.Bold);
            Font nextProgress = FontManager.CreateFont(AiPanelLayoutHelper.QuizProgressFontSizePt, FontStyle.Regular);
            Font nextBadge = FontManager.CreateFont(AiPanelLayoutHelper.CacheBadgeFontSizePt, FontStyle.Regular);

            _titleFont = nextTitle;
            _progressFont = nextProgress;
            _cacheBadgeFont = nextBadge;

            if (oldTitle != null && !ReferenceEquals(oldTitle, nextTitle)) oldTitle.Dispose();
            if (oldProgress != null && !ReferenceEquals(oldProgress, nextProgress)) oldProgress.Dispose();
            if (oldBadge != null && !ReferenceEquals(oldBadge, nextBadge)) oldBadge.Dispose();

            _backButton.RebuildFonts();
            _bodyCanvas.RebuildFonts();
            LayoutChildren();
            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            LayoutChildren();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            AppTheme theme = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(theme.AiPanelBackground);

            HeaderLayout layout = _cachedHeaderLayout;
            if (!layout.TitleRect.IsEmpty && !string.IsNullOrEmpty(_displayHeaderTitle))
            {
                Color titleColor = _phase == AiResultPhase.Ready ? theme.PrimaryText : theme.MutedText;
                TextRenderer.DrawText(
                    g,
                    _displayHeaderTitle,
                    _titleFont,
                    layout.TitleRect,
                    titleColor,
                    TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding);
            }

            if (!string.IsNullOrEmpty(_turnCounterText) && !layout.ProgressRect.IsEmpty)
            {
                TextRenderer.DrawText(
                    g,
                    _turnCounterText,
                    _progressFont,
                    layout.ProgressRect,
                    theme.MutedText,
                    TextFormatFlags.Right
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding);
            }

            if (layout.DividerRect.Height > 0)
            {
                using (var divBrush = new SolidBrush(theme.AiDividerColor))
                {
                    g.FillRectangle(divBrush, layout.DividerRect);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _backButton.Clicked -= OnBackButtonClicked;
                _backButton.Dispose();
                _bodyCanvas.Dispose();
                _titleFont.Dispose();
                _progressFont.Dispose();
                _cacheBadgeFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private void LayoutChildren()
        {
            if (IsDisposed || Width <= 0 || Height <= 0)
            {
                return;
            }

            _backButton.UpdateMetrics();
            HeaderLayout layout = ComputeHeaderLayout(null);
            _cachedHeaderLayout = layout;
            _backButton.Location = new Point(layout.BackX, layout.BackY);

            int bodyTop = layout.HeaderBottom;
            int bodyH = Math.Max(20, Height - bodyTop);
            _bodyCanvas.SetBounds(0, bodyTop, Width, bodyH);
        }

        private struct HeaderLayout
        {
            public int BackX;
            public int BackY;
            public Rectangle TitleRect;
            public Rectangle ProgressRect;
            public Rectangle DividerRect;
            public int HeaderBottom;
        }

        private HeaderLayout ComputeHeaderLayout(Graphics g)
        {
            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;
            int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, AiPanelLayoutHelper.PanelPadXLogical);
            int topY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 4);
            int gap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 12);
            int safeW = Math.Max(padX * 2 + 120, Width);
            int innerW = safeW - padX * 2;

            TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            Size titleSize = string.IsNullOrEmpty(_displayHeaderTitle)
                ? Size.Empty
                : (g != null
                    ? TextRenderer.MeasureText(g, _displayHeaderTitle, _titleFont, new Size(int.MaxValue, int.MaxValue), measureFlags)
                    : TextRenderer.MeasureText(_displayHeaderTitle, _titleFont, new Size(int.MaxValue, int.MaxValue), measureFlags));

            Size progSize = string.IsNullOrEmpty(_turnCounterText)
                ? Size.Empty
                : (g != null
                    ? TextRenderer.MeasureText(g, _turnCounterText, _progressFont, new Size(int.MaxValue, int.MaxValue), measureFlags)
                    : TextRenderer.MeasureText(_turnCounterText, _progressFont, new Size(int.MaxValue, int.MaxValue), measureFlags));

            int rightNeedW = progSize.Width > 0 ? progSize.Width + 4 : 0;
            int leftNeedW = _backButton.Width + (titleSize.Width > 0 ? gap + titleSize.Width : 0);
            bool fitsSingleRow = leftNeedW + (rightNeedW > 0 ? gap + rightNeedW : 0) <= innerW;

            var layout = new HeaderLayout
            {
                BackX = padX,
                BackY = topY
            };

            if (fitsSingleRow)
            {
                int rowH = Math.Max(_backButton.Height, Math.Max(titleSize.Height, progSize.Height));
                layout.BackY = topY + Math.Max(0, (rowH - _backButton.Height) / 2);

                int rightCursor = safeW - padX;
                if (progSize.Width > 0)
                {
                    int pw = progSize.Width + 4;
                    int px = rightCursor - pw;
                    layout.ProgressRect = new Rectangle(px, topY, pw, rowH);
                    rightCursor = px - gap;
                }

                int tx = padX + _backButton.Width + gap;
                int tw = Math.Max(40, rightCursor - tx);
                layout.TitleRect = new Rectangle(tx, topY, tw, rowH);

                int divY = topY + rowH + AiPanelLayoutHelper.ScalePx(scale, uiScale, 6);
                int divH = Math.Max(1, DpiHelper.Scale(scale, 1));
                layout.DividerRect = new Rectangle(padX, divY, innerW, divH);
                layout.HeaderBottom = divY + divH;
            }
            else
            {
                int row1H = Math.Max(_backButton.Height, progSize.Height);
                layout.BackY = topY + Math.Max(0, (row1H - _backButton.Height) / 2);
                if (progSize.Width > 0)
                {
                    int pw = progSize.Width + 4;
                    layout.ProgressRect = new Rectangle(safeW - padX - pw, topY, pw, row1H);
                }

                int row2Y = topY + row1H + AiPanelLayoutHelper.ScalePx(scale, uiScale, 4);
                int row2H = Math.Max(20, titleSize.Height);
                layout.TitleRect = new Rectangle(padX, row2Y, Math.Max(40, innerW), row2H);

                int divY = row2Y + row2H + AiPanelLayoutHelper.ScalePx(scale, uiScale, 6);
                int divH = Math.Max(1, DpiHelper.Scale(scale, 1));
                layout.DividerRect = new Rectangle(padX, divY, innerW, divH);
                layout.HeaderBottom = divY + divH;
            }

            return layout;
        }

        private void OnBackButtonClicked(object sender, EventArgs e)
        {
            BackClicked?.Invoke(this, EventArgs.Empty);
        }
    }
}
