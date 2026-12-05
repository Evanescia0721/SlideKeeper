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
            int labelHeight)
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
            if (safeW - padX * 2 < safeBtnW + gap + minLabelW)
            {
                padX = Math.Max(DpiHelper.Scale(safeScale, 12), Math.Min(padX, (safeW - safeBtnW - gap - minLabelW) / 2));
                if (padX < DpiHelper.Scale(safeScale, 8))
                {
                    padX = DpiHelper.Scale(safeScale, 8);
                }
            }

            int btnX = Math.Max(padX + minLabelW + gap, safeW - padX - safeBtnW);
            int btnY = dividerH + Math.Max(1, (contentH - safeBtnH) / 2);
            var buttonRect = new AiSelectionBarRect(btnX, btnY, safeBtnW, safeBtnH);

            int labelH = Math.Max(labelHeight, ScalePx(safeScale, safeUiScale, 32));
            int labelY = dividerH + Math.Max(1, (contentH - labelH) / 2);
            int labelW = Math.Max(40, btnX - gap - padX);
            var labelRect = new AiSelectionBarRect(padX, labelY, labelW, labelH);

            return new AiSelectionBarLayoutMetrics
            {
                DividerHeight = dividerH,
                TotalHeight = totalH,
                LabelRect = labelRect,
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

        private Font _labelFont;
        private Font _buttonFont;
        private AiSelectionBarLayoutMetrics _lastMetrics;
        private string _selectedFileName = string.Empty;

        public event EventHandler AiAnswerRequested;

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

            Controls.Add(_selectionLabel);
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

            _aiButton.IsPill = theme.UsePillGeometry;
            _aiButton.CornerRadiusLogical = AiSelectionBarLayoutHelper.ButtonCornerRadiusLogical;
            _aiButton.SelectedBackColor = theme.AiPrimaryButtonFill;
            _aiButton.SelectedHoverBackColor = theme.AiPrimaryButtonHoverFill;
            _aiButton.SelectedForeColor = theme.AiPrimaryButtonText;
            _aiButton.Invalidate();
            Invalidate();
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

            if (oldLabel != null && !ReferenceEquals(oldLabel, nextLabel)) oldLabel.Dispose();
            if (oldBtn != null && !ReferenceEquals(oldBtn, nextBtn)) oldBtn.Dispose();

            ApplyLayoutMetrics();
        }

        public void ApplyLayoutMetrics()
        {
            _aiButton.UpdateAutoMetrics();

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
                _aiButton.Width,
                _aiButton.Height,
                labelSize.Height);
            _lastMetrics = metrics;

            if (Height != metrics.TotalHeight)
            {
                Height = metrics.TotalHeight;
            }

            if (ClientSize.Width > 0)
            {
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
                _aiButton.Dispose();
                _selectionLabel.Dispose();
                _labelFont.Dispose();
                _buttonFont.Dispose();
            }

            base.Dispose(disposing);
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
