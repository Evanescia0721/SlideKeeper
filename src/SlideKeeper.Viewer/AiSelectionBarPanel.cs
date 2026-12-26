using System;
using System.Drawing;
using System.Windows.Forms;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    internal struct AiSelectionBarRect
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;

        public AiSelectionBarRect(int x, int y, int width, int height)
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

    internal struct AiSelectionBarLayoutMetrics
    {
        public int DividerHeight;
        public int TotalHeight;
        public AiSelectionBarRect LabelRect;
        public AiSelectionBarRect PickerRect;
        public AiSelectionBarRect ButtonRect;
    }

    internal static class AiSelectionBarLayoutHelper
    {
        public const int HeightLogical = 72;
        public const int PadXLogical = 36;
        public const int ButtonMinHeightLogical = 56;
        public const int ButtonMinWidthLogical = 220;
        public const int ButtonCornerRadiusLogical = 12;
        public const float LabelFontSizePt = 20F;
        public const float ButtonFontSizePt = 22F;

        public static int ScalePx(float scale, float uiScaleFactor, int logicalPx)
        {
            int scaledByUi = FontFamilyResolver.ScaleLogicalPx(logicalPx, uiScaleFactor);
            return (int)Math.Round(scaledByUi * Math.Max(1.0f, scale));
        }

        public static AiSelectionBarLayoutMetrics ComputeLayoutMetrics(
            int clientWidth,
            float scale,
            float uiScaleFactor,
            int buttonWidth,
            int buttonHeight,
            int labelHeight,
            int pickerWidth = 0)
        {
            float safeScale = Math.Max(1.0f, scale);
            float safeUiScale = Math.Max(1.0f, uiScaleFactor);

            int dividerH = Math.Max(1, DpiHelper.Scale(safeScale, 1));
            int padX = ScalePx(safeScale, safeUiScale, PadXLogical);
            int padY = ScalePx(safeScale, safeUiScale, 8);
            int gap = ScalePx(safeScale, safeUiScale, 16);
            int safeW = clientWidth > 0 ? clientWidth : ScalePx(safeScale, safeUiScale, 1200);

            int minBtnW = ScalePx(safeScale, safeUiScale, ButtonMinWidthLogical);
            int minBtnH = ScalePx(safeScale, safeUiScale, ButtonMinHeightLogical);
            int safeBtnW = Math.Max(minBtnW, buttonWidth);
            int safeBtnH = Math.Max(minBtnH, buttonHeight);

            int minTotalH = ScalePx(safeScale, safeUiScale, HeightLogical);
            int contentH = Math.Max(minTotalH - dividerH, Math.Max(safeBtnH, labelHeight) + padY * 2);
            int totalH = dividerH + contentH;

            int minLabelW = ScalePx(safeScale, safeUiScale, 120);
            int compactPad = DpiHelper.Scale(safeScale, 8);
            bool withPicker = pickerWidth > 0;
            int buttonsW = safeBtnW + (withPicker ? pickerWidth + gap : 0);
            if (safeW < buttonsW + minLabelW + gap + padX * 2)
            {
                padX = compactPad;
                gap = compactPad;
            }

            int available = Math.Max(1, safeW - 2 * padX);
            int labelH = Math.Max(labelHeight, ScalePx(safeScale, safeUiScale, 32));
            // 窄窗口先省略文件名，再收紧按钮留白，始终保留两个入口。
            if (withPicker)
            {
                safeBtnW = Math.Min(safeBtnW, Math.Max(1, (available - gap) / 2));
                pickerWidth = Math.Min(pickerWidth, Math.Max(1, available - safeBtnW - gap));
            }
            else
            {
                safeBtnW = Math.Min(safeBtnW, available);
            }
            int btnX = safeW - padX - safeBtnW;
            int btnY = dividerH + (contentH - safeBtnH) / 2;
            var buttonRect = new AiSelectionBarRect(btnX, btnY, safeBtnW, safeBtnH);
            var pickerRect = withPicker
                ? new AiSelectionBarRect(btnX - gap - pickerWidth, btnY, pickerWidth, safeBtnH)
                : new AiSelectionBarRect();
            int labelY = dividerH + (contentH - labelH) / 2;
            int labelW = Math.Max(0, (withPicker ? pickerRect.Left : btnX) - gap - padX);
            var labelRect = new AiSelectionBarRect(padX, labelY, labelW, labelH);

            return new AiSelectionBarLayoutMetrics
            {
                DividerHeight = dividerH,
                TotalHeight = totalH,
                LabelRect = labelRect,
                PickerRect = pickerRect,
                ButtonRect = buttonRect
            };
        }
    }

    /// <summary>
    /// 底部常驻 AI 入口条：位于底部搜索栏上方，选中某课件后显示「已选：《文件名》」与大号实心「AI 解答」按钮。
    /// </summary>
    internal sealed class AiSelectionBarPanel : Panel
    {
        private readonly Label _selectionLabel;
        private readonly CapsuleButton _aiButton;
        private readonly CapsuleButton _pickerButton;
        private bool _canPick;

        private Font _labelFont;
        private Font _buttonFont;
        private AiSelectionBarLayoutMetrics _lastMetrics;
        private string _selectedFileName = string.Empty;

        public event EventHandler AiAnswerRequested;
        public event EventHandler PickPageRequested;
        internal CapsuleButton PickerButtonForTest => _pickerButton;

        public AiSelectionBarPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            Dock = DockStyle.Bottom;
            Visible = false;
            ContextMenuStrip = null;

            _labelFont = FontManager.CreateFont(AiSelectionBarLayoutHelper.LabelFontSizePt, FontStyle.Regular);
            _buttonFont = FontManager.CreateFont(AiSelectionBarLayoutHelper.ButtonFontSizePt, FontStyle.Bold);

            _selectionLabel = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                UseMnemonic = false,
                Font = _labelFont,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = string.Empty
            };

            _aiButton = new CapsuleButton
            {
                Text = "AI 解答",
                IsSelected = true,
                MinHeightLogical = AiSelectionBarLayoutHelper.ButtonMinHeightLogical,
                FixedWidthLogical = AiSelectionBarLayoutHelper.ButtonMinWidthLogical,
                HorizontalPaddingLogical = 24,
                BorderThicknessLogical = 0f,
                Font = _buttonFont
            };
            _aiButton.Click += OnAiButtonClick;

            _pickerButton = new CapsuleButton
            {
                Text = "选页提问",
                Visible = false,
                MinHeightLogical = AiSelectionBarLayoutHelper.ButtonMinHeightLogical,
                HorizontalPaddingLogical = 18,
                Font = _buttonFont
            };
            _pickerButton.Click += OnPickerClick;
            Controls.Add(_selectionLabel);
            Controls.Add(_pickerButton);
            Controls.Add(_aiButton);

            RefreshTheme();
            ApplyLayoutMetrics();
        }

        public string SelectedLabelText
        {
            get { return _selectionLabel.Text; }
        }

        internal CapsuleButton AiButtonForTest
        {
            get { return _aiButton; }
        }

        public void SetSelectedSlide(SlideItem item)
        {
            string fileName = item != null ? item.FileName : string.Empty;
            string path = item == null || string.IsNullOrWhiteSpace(item.FullPath) ? fileName : item.FullPath;
            _canPick = path != null && (path.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".docx", StringComparison.OrdinalIgnoreCase));
            _pickerButton.Visible = _canPick;
            _selectedFileName = fileName ?? string.Empty;
            _selectionLabel.Text = string.IsNullOrWhiteSpace(_selectedFileName)
                ? string.Empty
                : AiPanelLogic.FormatSelectedBarText(_selectedFileName);
            ApplyLayoutMetrics();
        }

        public void RefreshTheme()
        {
            AppTheme theme = ThemeManager.Current;
            BackColor = theme.AiSelectionBarBackground;
            _selectionLabel.BackColor = theme.AiSelectionBarBackground;
            _selectionLabel.ForeColor = theme.AiSelectionBarText;

            ApplyOutlineStyle(_pickerButton, theme, true);
            _aiButton.IsPill = theme.UsePillGeometry;
            _aiButton.CornerRadiusLogical = AiSelectionBarLayoutHelper.ButtonCornerRadiusLogical;
            _aiButton.SelectedBackColor = theme.AiPrimaryButtonFill;
            _aiButton.SelectedHoverBackColor = theme.AiPrimaryButtonHoverFill;
            _aiButton.SelectedForeColor = theme.AiPrimaryButtonText;
            _aiButton.Invalidate();
            Invalidate();
        }

        internal static void ApplyOutlineStyle(CapsuleButton button, AppTheme theme, bool accent)
        {
            button.IsPill = theme.UsePillGeometry;
            button.CornerRadiusLogical = AiSelectionBarLayoutHelper.ButtonCornerRadiusLogical;
            button.UnselectedBackColor = accent ? theme.AiRowButtonFill : theme.AiCollapseButtonFill;
            button.UnselectedHoverBackColor = accent ? theme.AiRowButtonHoverFill : theme.AiCollapseButtonHoverFill;
            button.UnselectedBorderColor = accent ? theme.AiRowButtonBorder : theme.AiCollapseButtonBorder;
            button.UnselectedHoverBorderColor = accent ? theme.AiRowButtonHoverBorder : theme.AccentClay;
            button.UnselectedForeColor = accent ? theme.AiRowButtonText : theme.AiCollapseButtonText;
            button.UnselectedHoverForeColor = accent ? theme.AiRowButtonHoverText : theme.AccentClay;
        }

        public void RebuildFonts()
        {
            Font oldLabel = _labelFont;
            Font oldBtn = _buttonFont;

            Font nextLabel = FontManager.CreateFont(AiSelectionBarLayoutHelper.LabelFontSizePt, FontStyle.Regular);
            Font nextBtn = FontManager.CreateFont(AiSelectionBarLayoutHelper.ButtonFontSizePt, FontStyle.Bold);

            _labelFont = nextLabel;
            _buttonFont = nextBtn;

            _selectionLabel.Font = nextLabel;
            _aiButton.Font = nextBtn;
            _pickerButton.Font = nextBtn;

            if (oldLabel != null && !ReferenceEquals(oldLabel, nextLabel)) oldLabel.Dispose();
            if (oldBtn != null && !ReferenceEquals(oldBtn, nextBtn)) oldBtn.Dispose();

            ApplyLayoutMetrics();
        }

        public void ApplyLayoutMetrics()
        {
            if (_aiButton == null || _pickerButton == null) return;
            bool compact = ClientSize.Width < AiSelectionBarLayoutHelper.ScalePx(
                DpiHelper.GetScale(this), FontManager.UiScaleFactor, 290);
            _pickerButton.Text = compact ? "选页" : "选页提问";
            _pickerButton.AccessibleName = "选页提问";
            Size ai = _aiButton.ComputePreferredSize();
            Size pick = _pickerButton.ComputePreferredSize();
            _aiButton.MinimumSize = _pickerButton.MinimumSize = Size.Empty;

            Size labelSize = TextRenderer.MeasureText(
                string.IsNullOrEmpty(_selectionLabel.Text) ? "已选：《课件》" : _selectionLabel.Text,
                _labelFont,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;
            AiSelectionBarLayoutMetrics metrics = AiSelectionBarLayoutHelper.ComputeLayoutMetrics(
                ClientSize.Width,
                scale,
                uiScale,
                ai.Width,
                Math.Max(ai.Height, pick.Height),
                labelSize.Height,
                _canPick ? pick.Width : 0);
            _lastMetrics = metrics;

            if (Height != metrics.TotalHeight)
            {
                Height = metrics.TotalHeight;
            }

            if (ClientSize.Width > 0)
            {
                _selectionLabel.Visible = metrics.LabelRect.Width >= DpiHelper.Scale(scale, 64);
                if (_canPick)
                {
                    AiSelectionBarRect r = metrics.PickerRect;
                    _pickerButton.SetBounds(r.X, r.Y, r.Width, r.Height);
                }
                _selectionLabel.SetBounds(
                    metrics.LabelRect.X,
                    metrics.LabelRect.Y,
                    metrics.LabelRect.Width,
                    metrics.LabelRect.Height);
                _aiButton.SetBounds(
                    metrics.ButtonRect.X,
                    metrics.ButtonRect.Y,
                    metrics.ButtonRect.Width,
                    metrics.ButtonRect.Height);
            }

            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            ApplyLayoutMetrics();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            AppTheme theme = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.Clear(theme.AiSelectionBarBackground);

            int divH = Math.Max(1, _lastMetrics.DividerHeight);
            using (var divBrush = new SolidBrush(theme.AiDividerColor))
            {
                g.FillRectangle(divBrush, 0, 0, Width, divH);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _aiButton.Click -= OnAiButtonClick;
                _pickerButton.Click -= OnPickerClick;
                _pickerButton.Dispose();
                _aiButton.Dispose();
                _selectionLabel.Dispose();
                _labelFont.Dispose();
                _buttonFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private void OnPickerClick(object sender, EventArgs e)
        {
            if (_canPick) PickPageRequested?.Invoke(this, EventArgs.Empty);
        }

        private void OnAiButtonClick(object sender, EventArgs e)
        {
            EventHandler handler = AiAnswerRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}
