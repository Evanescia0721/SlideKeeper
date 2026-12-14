// 课件列表暖白纸卡片行 UserControl（v1.5.3 暖纸课堂）：左侧 PPT/PDF 实心暖调色块、中间衬线文件名与学科/答案/日期圆角徽章、右侧墨黑「编辑」「改科」与陶土橙「▶ 放映」圆角矩形按钮
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    internal sealed class SlideRow : UserControl
    {
        private const int CardCornerRadiusLogical = 16;
        public const int ActionButtonCornerRadiusLogical = 12;
        public const int BadgeCornerRadiusLogical = 7;
        private const int CardBottomGapLogical = 14;
        private const int FormatTagSizeLogical = 64;
        private const int FormatTagRadiusLogical = 10;
        private const int MinCardHeightLogical = 104;
        private const int ActionButtonMinHeightLogical = 52;
        public const int SelectionTouchZoneWidthLogical = 52;
        public const int SelectionCheckboxSizeLogical = 26;
        private const int SelectionCheckboxCornerRadiusLogical = 7;

        private SlideItem _item;
        private Color _formatTagColor;
        private Color _formatTagBackground;
        private string _formatTagLabel;
        private string _subjectName;
        private string _answerBadgeLabel;
        private string _displayName;
        private string _relativeTimeText;

        private readonly CapsuleButton _editButton;
        private readonly CapsuleButton _reclassifyButton;
        private readonly CapsuleButton _playButton;
        #if !SLIDEKEEPER_NOAI
        private readonly CapsuleButton _aiButton;
        #endif

        private Font _formatTagFont;
        private Font _titleFont;
        private Font _badgeFont;
        private Font _dateFont;
        private Font _secondaryButtonFont;
        private Font _playButtonFont;
        #if !SLIDEKEEPER_NOAI
        private Font _aiButtonFont;
        #endif

        private bool _isHovered;
        private bool _isPressed;
        private bool _mouseDown;
        private bool _isDragging;
        private bool _multiSelectMode;
        private bool _isRowSelected;
        private bool _isActiveSingleRow;
        private int _dragStartScreenX;
        private int _dragStartScreenY;
        private int _lastDragScreenY;

        public event EventHandler<SlideItem> SlideClicked;
        public event EventHandler<SlideItem> EditClicked;
        public event EventHandler<SlideItem> ReclassifyClicked;
        #if !SLIDEKEEPER_NOAI
        public event EventHandler<SlideItem> AiAnswerClicked;
        #endif
        public event EventHandler<SlideItem> SelectionToggled;
        public event Action<int> DragScrolled;

        public SlideRow(SlideItem item, DateTime now)
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);
            SetStyle(ControlStyles.StandardDoubleClick, false);

            BackColor = ColorHelper.PageBackground;
            Cursor = Cursors.Hand;
            ContextMenuStrip = null;

            _formatTagFont = FontManager.CreateFont(11.5F, FontStyle.Bold);
            _titleFont = FontManager.CreateHeadingFont(20F, FontStyle.Bold);
            _badgeFont = FontManager.CreateFont(11.5F, FontStyle.Bold);
            _dateFont = FontManager.CreateFont(11.5F, UiFontWeight.Medium);
            _secondaryButtonFont = FontManager.CreateFont(20F, FontStyle.Regular);
            _playButtonFont = FontManager.CreateFont(20F, FontStyle.Bold);
            #if !SLIDEKEEPER_NOAI
            _aiButtonFont = FontManager.CreateFont(20F, FontStyle.Bold);
            #endif

            AppTheme theme = ThemeManager.Current;
            _editButton = new CapsuleButton
            {
                Text = "编辑",
                IsPill = theme.UsePillGeometry,
                CornerRadiusLogical = theme.RowButtonCornerRadiusLogical,
                MinHeightLogical = ActionButtonMinHeightLogical,
                FixedWidthLogical = 92,
                HorizontalPaddingLogical = 16,
                BorderThicknessLogical = theme.RowSecondaryButtonBorderThicknessLogical,
                UnselectedBackColor = theme.RowSecondaryButtonFill,
                UnselectedHoverBackColor = theme.RowSecondaryButtonHoverFill,
                UnselectedBorderColor = theme.RowSecondaryButtonBorder,
                UnselectedHoverBorderColor = theme.RowSecondaryButtonHoverBorder,
                UnselectedForeColor = theme.RowSecondaryButtonText,
                UnselectedHoverForeColor = theme.RowSecondaryButtonHoverText,
                Font = _secondaryButtonFont
            };
            _editButton.Click += OnEditButtonClick;

            _reclassifyButton = new CapsuleButton
            {
                Text = "改科",
                IsPill = theme.UsePillGeometry,
                CornerRadiusLogical = theme.RowButtonCornerRadiusLogical,
                MinHeightLogical = ActionButtonMinHeightLogical,
                FixedWidthLogical = 92,
                HorizontalPaddingLogical = 16,
                BorderThicknessLogical = theme.RowSecondaryButtonBorderThicknessLogical,
                UnselectedBackColor = theme.RowSecondaryButtonFill,
                UnselectedHoverBackColor = theme.RowSecondaryButtonHoverFill,
                UnselectedBorderColor = theme.RowSecondaryButtonBorder,
                UnselectedHoverBorderColor = theme.RowSecondaryButtonHoverBorder,
                UnselectedForeColor = theme.RowSecondaryButtonText,
                UnselectedHoverForeColor = theme.RowSecondaryButtonHoverText,
                Font = _secondaryButtonFont
            };
            _reclassifyButton.Click += OnReclassifyButtonClick;

            _playButton = new CapsuleButton
            {
                Text = "放映",
                IsPill = theme.UsePillGeometry,
                CornerRadiusLogical = theme.RowButtonCornerRadiusLogical,
                IsSelected = true,
                PrefixIcon = CapsulePrefixIcon.PlayTriangle,
                MinHeightLogical = ActionButtonMinHeightLogical,
                HorizontalPaddingLogical = 24,
                BorderThicknessLogical = 0f,
                SelectedBackColor = theme.RowPlayButtonFill,
                SelectedHoverBackColor = theme.RowPlayButtonHoverFill,
                SelectedForeColor = theme.RowPlayButtonText,
                Font = _playButtonFont
            };
            _playButton.Click += OnPlayButtonClick;

            #if !SLIDEKEEPER_NOAI
            _aiButton = new CapsuleButton
            {
                Text = "AI 解答",
                IsPill = theme.UsePillGeometry,
                CornerRadiusLogical = theme.RowButtonCornerRadiusLogical,
                MinHeightLogical = ActionButtonMinHeightLogical,
                HorizontalPaddingLogical = 18,
                BorderThicknessLogical = 1.5f,
                UnselectedBackColor = theme.AiRowButtonFill,
                UnselectedHoverBackColor = theme.AiRowButtonHoverFill,
                UnselectedBorderColor = theme.AiRowButtonBorder,
                UnselectedHoverBorderColor = theme.AiRowButtonHoverBorder,
                UnselectedForeColor = theme.AiRowButtonText,
                UnselectedHoverForeColor = theme.AiRowButtonHoverText,
                Font = _aiButtonFont
            };
            _aiButton.Click += OnAiButtonClick;
            #endif

            Controls.Add(_editButton);
            Controls.Add(_reclassifyButton);
            Controls.Add(_playButton);
            #if !SLIDEKEEPER_NOAI
            Controls.Add(_aiButton);
            #endif

            BindItem(item, now);
            ApplyLayoutMetrics();
        }

        public SlideItem Item
        {
            get { return _item; }
        }

        public bool MultiSelectMode
        {
            get { return _multiSelectMode; }
        }

        public bool IsRowSelected
        {
            get { return _isRowSelected; }
        }

        public bool IsActiveSingleRow
        {
            get { return _isActiveSingleRow; }
        }

        #if !SLIDEKEEPER_NOAI
        internal CapsuleButton AiButtonForTest
        {
            get { return _aiButton; }
        }
        #endif

        public void BindItem(SlideItem item, DateTime now)
        {
            BindItem(item, now, false, false, false);
        }

        public void BindItem(SlideItem item, DateTime now, bool multiSelectMode, bool isRowSelected)
        {
            BindItem(item, now, multiSelectMode, isRowSelected, false);
        }

        public void BindItem(SlideItem item, DateTime now, bool multiSelectMode, bool isRowSelected, bool isActiveSingleRow)
        {
            _item = item ?? new SlideItem();
            _multiSelectMode = multiSelectMode;
            _isRowSelected = multiSelectMode && isRowSelected;
            _isActiveSingleRow = !multiSelectMode && isActiveSingleRow;
            _formatTagLabel = SlideDisplayHelper.ResolveFileTypeLabel(_item.FileName);
            _formatTagColor = ColorHelper.ParseHexOrDefault(
                SlideDisplayHelper.ResolveFileTypeColorHex(_item.FileName),
                ColorHelper.FormatTagOtherColor);
            _formatTagBackground = ColorHelper.ParseHexOrDefault(
                SlideDisplayHelper.ResolveFileTypeBackgroundHex(_item.FileName),
                ColorHelper.FormatTagOtherBackground);
            _subjectName = string.IsNullOrWhiteSpace(_item.Subject)
                ? ClassifierEngine.UnclassifiedSubject
                : _item.Subject.Trim();
            _answerBadgeLabel = SlideDisplayHelper.ResolveAnswerBadgeLabel(_item);
            _displayName = SlideDisplayHelper.FormatDisplayName(_item.FileName);
            _relativeTimeText = SlideDisplayHelper.FormatRelativeTime(_item.FileTime, now);

            _isHovered = false;
            _isPressed = false;
            _mouseDown = false;
            _isDragging = false;
            Invalidate();
        }

        public void SetMultiSelectState(bool multiSelectMode, bool isRowSelected)
        {
            bool effectiveSelected = multiSelectMode && isRowSelected;
            bool effectiveActive = !multiSelectMode && _isActiveSingleRow;
            if (_multiSelectMode != multiSelectMode || _isRowSelected != effectiveSelected || _isActiveSingleRow != effectiveActive)
            {
                _multiSelectMode = multiSelectMode;
                _isRowSelected = effectiveSelected;
                _isActiveSingleRow = effectiveActive;
                Invalidate();
            }
        }

        public void SetActiveSingleRow(bool isActiveSingleRow)
        {
            bool effectiveActive = !_multiSelectMode && isActiveSingleRow;
            if (_isActiveSingleRow != effectiveActive)
            {
                _isActiveSingleRow = effectiveActive;
                Invalidate();
            }
        }

        public void RefreshTheme()
        {
            AppTheme theme = ThemeManager.Current;
            BackColor = ColorHelper.PageBackground;

            _editButton.IsPill = theme.UsePillGeometry;
            _editButton.CornerRadiusLogical = theme.RowButtonCornerRadiusLogical;
            _editButton.BorderThicknessLogical = theme.RowSecondaryButtonBorderThicknessLogical;
            _editButton.UnselectedBackColor = theme.RowSecondaryButtonFill;
            _editButton.UnselectedHoverBackColor = theme.RowSecondaryButtonHoverFill;
            _editButton.UnselectedBorderColor = theme.RowSecondaryButtonBorder;
            _editButton.UnselectedHoverBorderColor = theme.RowSecondaryButtonHoverBorder;
            _editButton.UnselectedForeColor = theme.RowSecondaryButtonText;
            _editButton.UnselectedHoverForeColor = theme.RowSecondaryButtonHoverText;

            _reclassifyButton.IsPill = theme.UsePillGeometry;
            _reclassifyButton.CornerRadiusLogical = theme.RowButtonCornerRadiusLogical;
            _reclassifyButton.BorderThicknessLogical = theme.RowSecondaryButtonBorderThicknessLogical;
            _reclassifyButton.UnselectedBackColor = theme.RowSecondaryButtonFill;
            _reclassifyButton.UnselectedHoverBackColor = theme.RowSecondaryButtonHoverFill;
            _reclassifyButton.UnselectedBorderColor = theme.RowSecondaryButtonBorder;
            _reclassifyButton.UnselectedHoverBorderColor = theme.RowSecondaryButtonHoverBorder;
            _reclassifyButton.UnselectedForeColor = theme.RowSecondaryButtonText;
            _reclassifyButton.UnselectedHoverForeColor = theme.RowSecondaryButtonHoverText;

            _playButton.IsPill = theme.UsePillGeometry;
            _playButton.CornerRadiusLogical = theme.RowButtonCornerRadiusLogical;
            _playButton.SelectedBackColor = theme.RowPlayButtonFill;
            _playButton.SelectedHoverBackColor = theme.RowPlayButtonHoverFill;
            _playButton.SelectedForeColor = theme.RowPlayButtonText;

            #if !SLIDEKEEPER_NOAI
            _aiButton.IsPill = theme.UsePillGeometry;
            _aiButton.CornerRadiusLogical = theme.RowButtonCornerRadiusLogical;
            _aiButton.UnselectedBackColor = theme.AiRowButtonFill;
            _aiButton.UnselectedHoverBackColor = theme.AiRowButtonHoverFill;
            _aiButton.UnselectedBorderColor = theme.AiRowButtonBorder;
            _aiButton.UnselectedHoverBorderColor = theme.AiRowButtonHoverBorder;
            _aiButton.UnselectedForeColor = theme.AiRowButtonText;
            _aiButton.UnselectedHoverForeColor = theme.AiRowButtonHoverText;
            #endif

            RebuildFonts();
        }

        public void RebuildFonts()
        {
            Font oldTag = _formatTagFont;
            Font oldTitle = _titleFont;
            Font oldBadge = _badgeFont;
            Font oldDate = _dateFont;
            Font oldSec = _secondaryButtonFont;
            Font oldPlay = _playButtonFont;
            #if !SLIDEKEEPER_NOAI
            Font oldAi = _aiButtonFont;
            #endif

            Font nextTag = FontManager.CreateFont(11.5F, FontStyle.Bold);
            Font nextTitle = FontManager.CreateHeadingFont(20F, FontStyle.Bold);
            Font nextBadge = FontManager.CreateFont(11.5F, FontStyle.Bold);
            Font nextDate = FontManager.CreateFont(11.5F, UiFontWeight.Medium);
            Font nextSec = FontManager.CreateFont(20F, FontStyle.Regular);
            Font nextPlay = FontManager.CreateFont(20F, FontStyle.Bold);
            #if !SLIDEKEEPER_NOAI
            Font nextAi = FontManager.CreateFont(20F, FontStyle.Bold);
            #endif

            _formatTagFont = nextTag;
            _titleFont = nextTitle;
            _badgeFont = nextBadge;
            _dateFont = nextDate;
            _secondaryButtonFont = nextSec;
            _playButtonFont = nextPlay;
            #if !SLIDEKEEPER_NOAI
            _aiButtonFont = nextAi;
            #endif

            _editButton.Font = nextSec;
            _reclassifyButton.Font = nextSec;
            _playButton.Font = nextPlay;
            #if !SLIDEKEEPER_NOAI
            _aiButton.Font = nextAi;
            #endif

            DisposeFontIfDifferent(oldTag, nextTag);
            DisposeFontIfDifferent(oldTitle, nextTitle);
            DisposeFontIfDifferent(oldBadge, nextBadge);
            DisposeFontIfDifferent(oldDate, nextDate);
            DisposeFontIfDifferent(oldSec, nextSec);
            DisposeFontIfDifferent(oldPlay, nextPlay);
            #if !SLIDEKEEPER_NOAI
            DisposeFontIfDifferent(oldAi, nextAi);
            #endif

            ApplyLayoutMetrics();
        }

        private static void DisposeFontIfDifferent(Font oldFont, Font newFont)
        {
            if (oldFont != null && !ReferenceEquals(oldFont, newFont))
            {
                oldFont.Dispose();
            }
        }

        public void ApplyLayoutMetrics()
        {
            float scale = DpiHelper.GetScale(this);
            _editButton.UpdateAutoMetrics();
            _reclassifyButton.UpdateAutoMetrics();
            _playButton.UpdateAutoMetrics();
            #if !SLIDEKEEPER_NOAI
            _aiButton.UpdateAutoMetrics();
            #endif

            int secondaryW = Math.Max(_editButton.Width, _reclassifyButton.Width);
            int btnHeight = Math.Max(
                DpiHelper.Scale(scale, FontManager.ScaleLogical(ActionButtonMinHeightLogical)),
#if !SLIDEKEEPER_NOAI
                Math.Max(_aiButton.Height, Math.Max(_playButton.Height, Math.Max(_editButton.Height, _reclassifyButton.Height))));
#else
                Math.Max(_playButton.Height, Math.Max(_editButton.Height, _reclassifyButton.Height)));
#endif

            _editButton.ApplyUnifiedSize(secondaryW, btnHeight);
            _reclassifyButton.ApplyUnifiedSize(secondaryW, btnHeight);
            _playButton.ApplyUnifiedSize(_playButton.Width, btnHeight);
            #if !SLIDEKEEPER_NOAI
            _aiButton.ApplyUnifiedSize(_aiButton.Width, btnHeight);
            #endif

            int titleH = TextRenderer.MeasureText(
                "课件标题",
                _titleFont,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height;
            int badgeTextH = TextRenderer.MeasureText(
                "数学",
                _badgeFont,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height;
            int badgeH = badgeTextH + DpiHelper.Scale(scale, FontManager.ScaleLogical(8));

            int textStackH = titleH + DpiHelper.Scale(scale, FontManager.ScaleLogical(8)) + badgeH + DpiHelper.Scale(scale, FontManager.ScaleLogical(36));
            int buttonNeededH = btnHeight + DpiHelper.Scale(scale, FontManager.ScaleLogical(32));
            int tagNeededH = DpiHelper.Scale(scale, FontManager.ScaleLogical(FormatTagSizeLogical)) + DpiHelper.Scale(scale, FontManager.ScaleLogical(36));
            int cardHeight = Math.Max(DpiHelper.Scale(scale, FontManager.ScaleLogical(MinCardHeightLogical)), Math.Max(tagNeededH, Math.Max(textStackH, buttonNeededH)));
            int targetHeight = cardHeight + DpiHelper.Scale(scale, FontManager.ScaleLogical(CardBottomGapLogical));

            if (Height != targetHeight)
            {
                Height = targetHeight;
            }

            PositionActionButtons(scale);
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PositionActionButtons(DpiHelper.GetScale(this));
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
            if (!_mouseDown)
            {
                _isPressed = false;
            }

            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e == null || e.Button != MouseButtons.Left)
            {
                return;
            }

            Point screenPt = Control.MousePosition;
            _mouseDown = true;
            _isDragging = false;
            _isPressed = true;
            _dragStartScreenX = screenPt.X;
            _dragStartScreenY = screenPt.Y;
            _lastDragScreenY = screenPt.Y;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_mouseDown)
            {
                return;
            }

            Point screenPt = Control.MousePosition;
            int threshold = DpiHelper.Scale(this, 10);
            if (!_isDragging)
            {
                if (Math.Abs(screenPt.Y - _dragStartScreenY) > threshold
                    || Math.Abs(screenPt.X - _dragStartScreenX) > threshold)
                {
                    _isDragging = true;
                    _isPressed = false;
                    Invalidate();
                }
            }

            if (_isDragging)
            {
                int deltaY = screenPt.Y - _lastDragScreenY;
                _lastDragScreenY = screenPt.Y;
                if (deltaY != 0)
                {
                    Action<int> handler = DragScrolled;
                    if (handler != null)
                    {
                        handler(-deltaY);
                    }
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e == null || e.Button != MouseButtons.Left)
            {
                return;
            }

            bool wasDragging = _isDragging;
            bool wasDown = _mouseDown;
            _mouseDown = false;
            _isDragging = false;
            _isPressed = false;
            Invalidate();

            if (wasDown && !wasDragging && ClientRectangle.Contains(e.Location))
            {
                if (_multiSelectMode)
                {
                    RaiseSelectionToggled();
                }
                else
                {
                    RaiseSlideClicked();
                }
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            _mouseDown = false;
            _isDragging = false;
            _isPressed = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(ColorHelper.PageBackground);

            float scale = DpiHelper.GetScale(this);
            int cardRadius = DpiHelper.Scale(scale, ThemeManager.Current.CardCornerRadiusLogical);
            int cardMarginBottom = DpiHelper.Scale(scale, FontManager.ScaleLogical(CardBottomGapLogical));
            var cardRect = new Rectangle(1, 1, Math.Max(4, Width - 3), Math.Max(4, Height - cardMarginBottom - 2));

            bool showActiveVisual = _isRowSelected || (_isActiveSingleRow && !_multiSelectMode);
            Color cardFill = _isPressed
                ? ColorHelper.CardPressedBackground
                : (_isRowSelected
                    ? ColorHelper.Blend(ColorHelper.CardBackground, ColorHelper.AccentClayLight, 0.55f)
                    : (_isActiveSingleRow && !_multiSelectMode
                        ? ColorHelper.Blend(ColorHelper.CardBackground, ColorHelper.AccentClayLight, 0.25f)
                        : (_isHovered ? ColorHelper.CardHoverBackground : ColorHelper.CardBackground)));
            Color cardBorder = (showActiveVisual || _isHovered || _isPressed) ? ColorHelper.CardHoverBorder : ColorHelper.CardBorder;
            float borderW = (showActiveVisual || _isHovered || _isPressed)
                ? Math.Max(1.3f, 1.5f * scale)
                : Math.Max(1.0f, 1.0f * scale);

            using (GraphicsPath cardPath = ColorHelper.CreateRoundedRectPath(cardRect, cardRadius))
            using (var cardBrush = new SolidBrush(cardFill))
            using (var borderPen = new Pen(cardBorder, borderW))
            {
                g.FillPath(cardBrush, cardPath);
                g.DrawPath(borderPen, cardPath);
            }

            int leftInset = DpiHelper.Scale(scale, FontManager.ScaleLogical(24));
            if (_multiSelectMode)
            {
                Rectangle touchZone = ComputeSelectionTouchBounds(cardRect, scale, FontManager.UiScaleFactor);
                DrawSelectionCheckbox(g, touchZone, scale, _isRowSelected);
                leftInset = touchZone.Width + DpiHelper.Scale(scale, FontManager.ScaleLogical(6));
            }

            // 左侧 64x64（大屏档等比放大）文件格式色块标签
            int tagX = cardRect.X + leftInset;
            int tagSize = DpiHelper.Scale(scale, FontManager.ScaleLogical(FormatTagSizeLogical));
            int tagY = cardRect.Y + (cardRect.Height - tagSize) / 2;
            var tagRect = new Rectangle(tagX, tagY, tagSize, tagSize);
            DrawFileTypeTile(g, tagRect, scale);

            // 中间文件名 + 下一行（学科浅绿胶囊 + 可选含答案/讲评橙色胶囊 + 日期）
            int textLeft = tagRect.Right + DpiHelper.Scale(scale, FontManager.ScaleLogical(22));
            int textRight = Math.Max(textLeft + 40, _editButton.Left - DpiHelper.Scale(scale, FontManager.ScaleLogical(20)));
            int textWidth = Math.Max(20, textRight - textLeft);

            TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            int titleHeight = TextRenderer.MeasureText(g, "课件标题", _titleFont, new Size(textWidth, int.MaxValue), measureFlags).Height;
            int badgeTextHeight = TextRenderer.MeasureText(g, "数学", _badgeFont, new Size(textWidth, int.MaxValue), measureFlags).Height;
            int badgePadY = DpiHelper.Scale(scale, FontManager.ScaleLogical(4));
            int badgeHeight = badgeTextHeight + badgePadY * 2;
            int lineGap = DpiHelper.Scale(scale, FontManager.ScaleLogical(8));
            int totalContentHeight = titleHeight + lineGap + badgeHeight;
            int contentTop = cardRect.Y + Math.Max(DpiHelper.Scale(scale, 8), (cardRect.Height - totalContentHeight) / 2);

            var titleRect = new Rectangle(textLeft, contentTop, textWidth, titleHeight);
            TextRenderer.DrawText(
                g,
                _displayName,
                _titleFont,
                titleRect,
                ColorHelper.PrimaryText,
                TextFormatFlags.Left
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.NoPrefix
                | TextFormatFlags.SingleLine
                | TextFormatFlags.NoPadding);

            int metaY = contentTop + titleHeight + lineGap;
            int cursorX = textLeft;
            int metaGap = DpiHelper.Scale(scale, FontManager.ScaleLogical(12));

            // 1. 学科圆角小标签（柔和灰绿底 #DCEAE8 + 深灰绿字 #2F6F6A + 细描边 #9DBEBA）
            Color subjectBack = ColorHelper.ParseHexOrDefault(
                SubjectColorPalette.ResolveBadgeBackgroundHex(_subjectName),
                ColorHelper.SubjectBadgeBackground);
            Color subjectText = ColorHelper.ParseHexOrDefault(
                SubjectColorPalette.ResolveBadgeTextHex(_subjectName),
                ColorHelper.SubjectBadgeText);
            Color subjectBorder = ColorHelper.ParseHexOrDefault(
                SubjectColorPalette.ResolveBadgeBorderHex(_subjectName),
                ColorHelper.SubjectBadgeBorder);

            cursorX = DrawMetaBadge(
                g,
                _subjectName,
                cursorX,
                metaY,
                badgeHeight,
                textRight,
                subjectBack,
                subjectText,
                subjectBorder,
                scale);

            // 2. 含答案 / 含讲评 陶土橙实心小标签（#C96442 底 + 白字）
            if (!string.IsNullOrEmpty(_answerBadgeLabel) && cursorX + metaGap < textRight)
            {
                cursorX += metaGap;
                cursorX = DrawMetaBadge(
                    g,
                    _answerBadgeLabel,
                    cursorX,
                    metaY,
                    badgeHeight,
                    textRight,
                    ColorHelper.AnswerBadgeBackground,
                    ColorHelper.AnswerBadgeText,
                    Color.Empty,
                    scale);
            }

            // 3. 相对日期时间
            int dateX = cursorX + metaGap;
            int dateW = Math.Max(0, textRight - dateX);
            if (dateW > 8)
            {
                var dateRect = new Rectangle(dateX, metaY, dateW, badgeHeight);
                TextRenderer.DrawText(
                    g,
                    _relativeTimeText,
                    _dateFont,
                    dateRect,
                    ColorHelper.MutedText,
                    TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPadding);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _formatTagFont.Dispose();
                _titleFont.Dispose();
                _badgeFont.Dispose();
                _dateFont.Dispose();
                _secondaryButtonFont.Dispose();
                _playButtonFont.Dispose();
                #if !SLIDEKEEPER_NOAI
                _aiButtonFont.Dispose();
                #endif

                _editButton.Click -= OnEditButtonClick;
                _reclassifyButton.Click -= OnReclassifyButtonClick;
                _playButton.Click -= OnPlayButtonClick;
                #if !SLIDEKEEPER_NOAI
                _aiButton.Click -= OnAiButtonClick;
                #endif
                _editButton.Dispose();
                _reclassifyButton.Dispose();
                _playButton.Dispose();
                #if !SLIDEKEEPER_NOAI
                _aiButton.Dispose();
                #endif
            }

            base.Dispose(disposing);
        }

        private void DrawFileTypeTile(Graphics g, Rectangle tagRect, float scale)
        {
            int tagRadius = DpiHelper.Scale(scale, FormatTagRadiusLogical);
            using (GraphicsPath tagPath = ColorHelper.CreateRoundedRectPath(tagRect, tagRadius))
            using (var tagBrush = new SolidBrush(_formatTagBackground))
            {
                g.FillPath(tagBrush, tagPath);
            }

            // 上半部分矢量文档图标
            int iconSize = DpiHelper.Scale(scale, FontManager.ScaleLogical(22));
            int iconX = tagRect.X + (tagRect.Width - iconSize) / 2;
            int iconY = tagRect.Y + DpiHelper.Scale(scale, FontManager.ScaleLogical(10));
            float strokeW = Math.Max(1.6f, 1.9f * scale);

            float docLeft = iconX + iconSize * 0.16f;
            float docRight = iconX + iconSize * 0.84f;
            float docTop = iconY + iconSize * 0.08f;
            float docBottom = iconY + iconSize * 0.92f;
            float fold = iconSize * 0.28f;

            PointF[] docOutline = new[]
            {
                new PointF(docLeft, docTop),
                new PointF(docRight - fold, docTop),
                new PointF(docRight, docTop + fold),
                new PointF(docRight, docBottom),
                new PointF(docLeft, docBottom)
            };

            using (var pen = new Pen(_formatTagColor, strokeW))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawPolygon(pen, docOutline);
                g.DrawLine(pen, docRight - fold, docTop, docRight - fold, docTop + fold);
                g.DrawLine(pen, docRight - fold, docTop + fold, docRight, docTop + fold);
            }

            // 下半部分格式文字（PPT / PDF 等）
            var labelRect = new Rectangle(
                tagRect.X + 2,
                iconY + iconSize + DpiHelper.Scale(scale, 1),
                tagRect.Width - 4,
                Math.Max(12, tagRect.Bottom - (iconY + iconSize) - DpiHelper.Scale(scale, 4)));

            TextRenderer.DrawText(
                g,
                _formatTagLabel,
                _formatTagFont,
                labelRect,
                _formatTagColor,
                TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.NoPrefix
                | TextFormatFlags.NoPadding);
        }

        private int DrawMetaBadge(
            Graphics g,
            string text,
            int x,
            int y,
            int badgeHeight,
            int maxRight,
            Color backColor,
            Color textColor,
            Color borderColor,
            float scale)
        {
            TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            Size textSize = TextRenderer.MeasureText(g, text, _badgeFont, new Size(int.MaxValue, badgeHeight), measureFlags);
            int padX = DpiHelper.Scale(scale, FontManager.ScaleLogical(13));
            int pillW = Math.Min(Math.Max(0, maxRight - x), textSize.Width + padX * 2);
            if (pillW <= DpiHelper.Scale(scale, FontManager.ScaleLogical(20)))
            {
                return x;
            }

            var pillRect = new Rectangle(x, y, pillW, badgeHeight);
            int radius = ThemeManager.Current.UsePillGeometry
                ? Math.Max(4, pillRect.Height / 2)
                : DpiHelper.Scale(scale, ThemeManager.Current.BadgeCornerRadiusLogical);
            using (GraphicsPath pillPath = ColorHelper.CreateRoundedRectPath(pillRect, radius))
            using (var bgBrush = new SolidBrush(backColor))
            {
                g.FillPath(bgBrush, pillPath);
                if (!borderColor.IsEmpty && borderColor.A > 0)
                {
                    using (var borderPen = new Pen(borderColor, Math.Max(1.0f, scale)))
                    {
                        g.DrawPath(borderPen, pillPath);
                    }
                }
            }

            TextRenderer.DrawText(
                g,
                text,
                _badgeFont,
                pillRect,
                textColor,
                TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.SingleLine
                | TextFormatFlags.NoPrefix
                | TextFormatFlags.NoPadding);

            return pillRect.Right;
        }

        private void PositionActionButtons(float scale)
        {
            int rightPad = DpiHelper.Scale(scale, FontManager.ScaleLogical(24));
            int primaryGap = DpiHelper.Scale(scale, FontManager.ScaleLogical(12));
            int secondaryGap = DpiHelper.Scale(scale, FontManager.ScaleLogical(10));
            int cardBottomGap = DpiHelper.Scale(scale, FontManager.ScaleLogical(CardBottomGapLogical));
            int cardRight = Math.Max(1, Width - 2);
            int cardCenterY = Math.Max(0, (Height - cardBottomGap) / 2);

#if !SLIDEKEEPER_NOAI
            _aiButton.Location = new Point(
                Math.Max(0, cardRight - rightPad - _aiButton.Width),
                Math.Max(2, cardCenterY - _aiButton.Height / 2));

            _playButton.Location = new Point(
                Math.Max(0, _aiButton.Left - primaryGap - _playButton.Width),
                Math.Max(2, cardCenterY - _playButton.Height / 2));
#else
            _playButton.Location = new Point(
                Math.Max(0, cardRight - rightPad - _playButton.Width),
                Math.Max(2, cardCenterY - _playButton.Height / 2));
#endif

            _reclassifyButton.Location = new Point(
                Math.Max(0, _playButton.Left - primaryGap - _reclassifyButton.Width),
                Math.Max(2, cardCenterY - _reclassifyButton.Height / 2));

            _editButton.Location = new Point(
                Math.Max(0, _reclassifyButton.Left - secondaryGap - _editButton.Width),
                Math.Max(2, cardCenterY - _editButton.Height / 2));
        }

        internal static Rectangle ComputeSelectionTouchBounds(Rectangle cardRect, float scale, float uiScale)
        {
            int leftPad = (int)Math.Round(FontFamilyResolver.ScaleLogicalPx(12, uiScale) * Math.Max(1.0f, scale));
            int touchW = (int)Math.Round(FontFamilyResolver.ScaleLogicalPx(SelectionTouchZoneWidthLogical, uiScale) * Math.Max(1.0f, scale));
            return new Rectangle(
                cardRect.X,
                cardRect.Y,
                Math.Max(1, leftPad + touchW),
                Math.Max(1, cardRect.Height));
        }

        private static void DrawSelectionCheckbox(Graphics g, Rectangle touchZone, float scale, bool isSelected)
        {
            int boxSize = DpiHelper.Scale(scale, FontManager.ScaleLogical(SelectionCheckboxSizeLogical));
            int boxX = touchZone.X + Math.Max(DpiHelper.Scale(scale, 12), (touchZone.Width - boxSize) / 2);
            int boxY = touchZone.Y + (touchZone.Height - boxSize) / 2;
            var boxRect = new Rectangle(boxX, boxY, boxSize, boxSize);
            int radius = DpiHelper.Scale(scale, SelectionCheckboxCornerRadiusLogical);

            Color fillColor = isSelected ? ColorHelper.AccentClay : ColorHelper.SurfaceBackground;
            Color borderColor = isSelected ? ColorHelper.AccentClay : ColorHelper.SecondaryText;
            float strokeW = Math.Max(1.6f, 2.0f * scale);

            using (GraphicsPath boxPath = ColorHelper.CreateRoundedRectPath(boxRect, radius))
            using (var fillBrush = new SolidBrush(fillColor))
            using (var borderPen = new Pen(borderColor, strokeW))
            {
                g.FillPath(fillBrush, boxPath);
                g.DrawPath(borderPen, boxPath);
            }

            if (isSelected)
            {
                PointF[] checkPts = new[]
                {
                    new PointF(boxRect.X + boxRect.Width * 0.22f, boxRect.Y + boxRect.Height * 0.52f),
                    new PointF(boxRect.X + boxRect.Width * 0.43f, boxRect.Y + boxRect.Height * 0.72f),
                    new PointF(boxRect.X + boxRect.Width * 0.78f, boxRect.Y + boxRect.Height * 0.28f)
                };
                using (var checkPen = new Pen(Color.White, Math.Max(2.2f, 2.5f * scale)))
                {
                    checkPen.StartCap = LineCap.Round;
                    checkPen.EndCap = LineCap.Round;
                    checkPen.LineJoin = LineJoin.Round;
                    g.DrawLines(checkPen, checkPts);
                }
            }
        }

        private void RaiseSlideClicked()
        {
            EventHandler<SlideItem> handler = SlideClicked;
            if (handler != null)
            {
                handler(this, _item);
            }
        }

        private void RaiseSelectionToggled()
        {
            EventHandler<SlideItem> handler = SelectionToggled;
            if (handler != null)
            {
                handler(this, _item);
            }
        }

        private void OnPlayButtonClick(object sender, EventArgs e)
        {
            RaiseSlideClicked();
        }

        private void OnEditButtonClick(object sender, EventArgs e)
        {
            EventHandler<SlideItem> handler = EditClicked;
            if (handler != null)
            {
                handler(this, _item);
            }
        }

        private void OnReclassifyButtonClick(object sender, EventArgs e)
        {
            EventHandler<SlideItem> handler = ReclassifyClicked;
            if (handler != null)
            {
                handler(this, _item);
            }
        }

        #if !SLIDEKEEPER_NOAI
        private void OnAiButtonClick(object sender, EventArgs e)
        {
            EventHandler<SlideItem> handler = AiAnswerClicked;
            if (handler != null)
            {
                handler(this, _item);
            }
        }
        #endif
    }
}
