// 批量多选操作条控件：多选模式下在底部显示「已选 N 份」+「批量改科」+「批量放映」+「取消多选」，支持高 DPI 与标准/大屏字号档自适应布局
using System;
using System.Drawing;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    internal struct BatchActionBarRect
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;

        public BatchActionBarRect(int x, int y, int width, int height)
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

    internal struct BatchActionBarLayoutMetrics
    {
        public int DividerHeight;
        public int TotalHeight;
        public bool TwoRowLayout;
        public BatchActionBarRect CountLabelRect;
        public BatchActionBarRect ReclassifyButtonRect;
        public BatchActionBarRect LaunchButtonRect;
        public BatchActionBarRect CancelButtonRect;
    }

    internal static class BatchActionBarLayoutHelper
    {
        public const int HeightLogical = 84;
        public const int PadXLogical = 36;
        public const int ButtonCornerRadiusLogical = 12;
        public const int MinButtonHeightLogical = 52;
        public const float CountFontSizePt = 20F;
        public const float ButtonFontSizePt = 20F;

        public static int ScalePx(float scale, float uiScaleFactor, int logicalPx)
        {
            int scaledByUi = FontFamilyResolver.ScaleLogicalPx(logicalPx, uiScaleFactor);
            return (int)Math.Round(scaledByUi * Math.Max(1.0f, scale));
        }

        public static BatchActionBarLayoutMetrics ComputeLayoutMetrics(
            int clientWidth,
            float scale,
            float uiScaleFactor,
            int countLabelWidth,
            int countLabelHeight,
            int reclassifyBtnWidth,
            int launchBtnWidth,
            int cancelBtnWidth,
            int buttonHeight)
        {
            float safeScale = Math.Max(1.0f, scale);
            float safeUiScale = Math.Max(1.0f, uiScaleFactor);
            int dividerH = Math.Max(1, DpiHelper.Scale(safeScale, 1));
            int padX = ScalePx(safeScale, safeUiScale, PadXLogical);
            int padY = ScalePx(safeScale, safeUiScale, 12);
            int gap = ScalePx(safeScale, safeUiScale, 12);
            int rowGap = ScalePx(safeScale, safeUiScale, 10);
            int safeW = clientWidth > 0 ? clientWidth : ScalePx(safeScale, safeUiScale, 1200);

            int safeCountW = Math.Max(60, countLabelWidth + ScalePx(safeScale, safeUiScale, 4));
            int safeCountH = Math.Max(ScalePx(safeScale, safeUiScale, 28), countLabelHeight);
            int safeBtnH = Math.Max(ScalePx(safeScale, safeUiScale, MinButtonHeightLogical), buttonHeight);

            int buttonsTotalW = reclassifyBtnWidth + gap + launchBtnWidth + gap + cancelBtnWidth;
            int minGapBetween = ScalePx(safeScale, safeUiScale, 16);
            int innerW = Math.Max(120, safeW - padX * 2);
            bool twoRow = safeCountW + minGapBetween + buttonsTotalW > innerW;

            if (!twoRow)
            {
                int minContentH = ScalePx(safeScale, safeUiScale, HeightLogical) - dividerH;
                int contentH = Math.Max(minContentH, Math.Max(safeCountH, safeBtnH) + padY * 2);
                int totalH = dividerH + contentH;

                int countY = dividerH + Math.Max(1, (contentH - safeCountH) / 2);
                var countRect = new BatchActionBarRect(padX, countY, safeCountW, safeCountH);

                int btnY = dividerH + Math.Max(1, (contentH - safeBtnH) / 2);
                int cancelX = Math.Max(countRect.Right + minGapBetween + reclassifyBtnWidth + gap + launchBtnWidth + gap, safeW - padX - cancelBtnWidth);
                int launchX = cancelX - gap - launchBtnWidth;
                int reclassifyX = launchX - gap - reclassifyBtnWidth;

                return new BatchActionBarLayoutMetrics
                {
                    DividerHeight = dividerH,
                    TotalHeight = totalH,
                    TwoRowLayout = false,
                    CountLabelRect = countRect,
                    ReclassifyButtonRect = new BatchActionBarRect(reclassifyX, btnY, reclassifyBtnWidth, safeBtnH),
                    LaunchButtonRect = new BatchActionBarRect(launchX, btnY, launchBtnWidth, safeBtnH),
                    CancelButtonRect = new BatchActionBarRect(cancelX, btnY, cancelBtnWidth, safeBtnH)
                };
            }
            else
            {
                int narrowPadX = Math.Min(padX, Math.Max(DpiHelper.Scale(safeScale, 12), (safeW - buttonsTotalW) / 2));
                if (narrowPadX < DpiHelper.Scale(safeScale, 8))
                {
                    narrowPadX = DpiHelper.Scale(safeScale, 8);
                }

                int row1Y = dividerH + padY;
                var countRect = new BatchActionBarRect(narrowPadX, row1Y, Math.Max(60, safeW - narrowPadX * 2), safeCountH);

                int row2Y = countRect.Bottom + rowGap;
                int totalH = row2Y + safeBtnH + padY;
                int btnGap = safeW - narrowPadX * 2 >= buttonsTotalW ? gap : Math.Max(DpiHelper.Scale(safeScale, 6), gap / 2);

                int reclassifyX = narrowPadX;
                int launchX = reclassifyX + reclassifyBtnWidth + btnGap;
                int cancelX = launchX + launchBtnWidth + btnGap;

                return new BatchActionBarLayoutMetrics
                {
                    DividerHeight = dividerH,
                    TotalHeight = totalH,
                    TwoRowLayout = true,
                    CountLabelRect = countRect,
                    ReclassifyButtonRect = new BatchActionBarRect(reclassifyX, row2Y, reclassifyBtnWidth, safeBtnH),
                    LaunchButtonRect = new BatchActionBarRect(launchX, row2Y, launchBtnWidth, safeBtnH),
                    CancelButtonRect = new BatchActionBarRect(cancelX, row2Y, cancelBtnWidth, safeBtnH)
                };
            }
        }
    }

    internal sealed class BatchActionBarPanel : Panel
    {
        private readonly Label _countLabel;
        private readonly CapsuleButton _reclassifyButton;
        private readonly CapsuleButton _launchButton;
        private readonly CapsuleButton _cancelButton;

        private Font _countFont;
        private Font _buttonFont;
        private int _selectedCount;
        private BatchActionBarLayoutMetrics _lastMetrics;

        public event EventHandler BatchReclassifyClicked;
        public event EventHandler BatchLaunchClicked;
        public event EventHandler CancelMultiSelectClicked;

        public BatchActionBarPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            Dock = DockStyle.Bottom;
            BackColor = ColorHelper.SurfaceBackground;
            Visible = false;
            ContextMenuStrip = null;

            _countFont = FontManager.CreateFont(BatchActionBarLayoutHelper.CountFontSizePt, FontStyle.Bold);
            _buttonFont = FontManager.CreateFont(BatchActionBarLayoutHelper.ButtonFontSizePt, FontStyle.Bold);

            _countLabel = new Label
            {
                AutoSize = false,
                UseMnemonic = false,
                BackColor = ColorHelper.SurfaceBackground,
                ForeColor = ColorHelper.InkBlack,
                Font = _countFont,
                Text = SlideDisplayHelper.FormatBatchSelectedCountText(0),
                TextAlign = ContentAlignment.MiddleLeft
            };

            AppTheme theme = ThemeManager.Current;
            _reclassifyButton = new CapsuleButton
            {
                Text = "批量改科",
                IsPill = theme.UsePillGeometry,
                CornerRadiusLogical = theme.RowButtonCornerRadiusLogical,
                MinHeightLogical = BatchActionBarLayoutHelper.MinButtonHeightLogical,
                HorizontalPaddingLogical = 20,
                BorderThicknessLogical = theme.RowSecondaryButtonBorderThicknessLogical,
                UnselectedBackColor = theme.RowSecondaryButtonFill,
                UnselectedHoverBackColor = theme.RowSecondaryButtonHoverFill,
                UnselectedBorderColor = theme.RowSecondaryButtonBorder,
                UnselectedHoverBorderColor = theme.RowSecondaryButtonHoverBorder,
                UnselectedForeColor = theme.RowSecondaryButtonText,
                UnselectedHoverForeColor = theme.RowSecondaryButtonHoverText,
                Font = _buttonFont
            };
            _reclassifyButton.Click += OnReclassifyButtonClick;

            _launchButton = new CapsuleButton
            {
                Text = "批量放映",
                IsPill = theme.UsePillGeometry,
                IsSelected = true,
                PrefixIcon = CapsulePrefixIcon.PlayTriangle,
                CornerRadiusLogical = theme.RowButtonCornerRadiusLogical,
                MinHeightLogical = BatchActionBarLayoutHelper.MinButtonHeightLogical,
                HorizontalPaddingLogical = 22,
                BorderThicknessLogical = 0f,
                SelectedBackColor = theme.RowPlayButtonFill,
                SelectedHoverBackColor = theme.RowPlayButtonHoverFill,
                SelectedForeColor = theme.RowPlayButtonText,
                Font = _buttonFont
            };
            _launchButton.Click += OnLaunchButtonClick;

            _cancelButton = new CapsuleButton
            {
                Text = "取消多选",
                IsPill = theme.UsePillGeometry,
                CornerRadiusLogical = theme.RowButtonCornerRadiusLogical,
                MinHeightLogical = BatchActionBarLayoutHelper.MinButtonHeightLogical,
                HorizontalPaddingLogical = 18,
                BorderThicknessLogical = 1.5f,
                UnselectedBackColor = ColorHelper.SurfaceBackground,
                UnselectedHoverBackColor = ColorHelper.SidebarBackground,
                UnselectedBorderColor = ColorHelper.BorderColor,
                UnselectedHoverBorderColor = ColorHelper.InkBlack,
                UnselectedForeColor = ColorHelper.InkBlack,
                UnselectedHoverForeColor = ColorHelper.InkBlack,
                Font = _buttonFont
            };
            _cancelButton.Click += OnCancelButtonClick;

            Controls.Add(_countLabel);
            Controls.Add(_reclassifyButton);
            Controls.Add(_launchButton);
            Controls.Add(_cancelButton);

            ApplyLayoutMetrics();
        }

        public int SelectedCount
        {
            get { return _selectedCount; }
            set
            {
                int normalized = Math.Max(0, value);
                if (_selectedCount != normalized)
                {
                    _selectedCount = normalized;
                    _countLabel.Text = SlideDisplayHelper.FormatBatchSelectedCountText(normalized);
                    ApplyLayoutMetrics();
                }
            }
        }

        public void RebuildFonts()
        {
            Font oldCount = _countFont;
            Font oldBtn = _buttonFont;

            Font nextCount = FontManager.CreateFont(BatchActionBarLayoutHelper.CountFontSizePt, FontStyle.Bold);
            Font nextBtn = FontManager.CreateFont(BatchActionBarLayoutHelper.ButtonFontSizePt, FontStyle.Bold);

            _countFont = nextCount;
            _buttonFont = nextBtn;

            _countLabel.Font = nextCount;
            _reclassifyButton.Font = nextBtn;
            _launchButton.Font = nextBtn;
            _cancelButton.Font = nextBtn;

            if (oldCount != null && !ReferenceEquals(oldCount, nextCount)) oldCount.Dispose();
            if (oldBtn != null && !ReferenceEquals(oldBtn, nextBtn)) oldBtn.Dispose();

            ApplyLayoutMetrics();
        }

        public void ApplyLayoutMetrics()
        {
            _reclassifyButton.UpdateAutoMetrics();
            _launchButton.UpdateAutoMetrics();
            _cancelButton.UpdateAutoMetrics();

            int unifiedBtnH = Math.Max(
                _reclassifyButton.Height,
                Math.Max(_launchButton.Height, _cancelButton.Height));
            _reclassifyButton.ApplyUnifiedSize(_reclassifyButton.Width, unifiedBtnH);
            _launchButton.ApplyUnifiedSize(_launchButton.Width, unifiedBtnH);
            _cancelButton.ApplyUnifiedSize(_cancelButton.Width, unifiedBtnH);

            Size countSize = TextRenderer.MeasureText(
                _countLabel.Text,
                _countFont,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;

            BatchActionBarLayoutMetrics metrics = BatchActionBarLayoutHelper.ComputeLayoutMetrics(
                ClientSize.Width,
                scale,
                uiScale,
                countSize.Width,
                countSize.Height,
                _reclassifyButton.Width,
                _launchButton.Width,
                _cancelButton.Width,
                unifiedBtnH);
            _lastMetrics = metrics;

            if (Height != metrics.TotalHeight)
            {
                Height = metrics.TotalHeight;
            }

            if (ClientSize.Width > 0)
            {
                _countLabel.SetBounds(
                    metrics.CountLabelRect.X,
                    metrics.CountLabelRect.Y,
                    metrics.CountLabelRect.Width,
                    metrics.CountLabelRect.Height);
                _reclassifyButton.SetBounds(
                    metrics.ReclassifyButtonRect.X,
                    metrics.ReclassifyButtonRect.Y,
                    metrics.ReclassifyButtonRect.Width,
                    metrics.ReclassifyButtonRect.Height);
                _launchButton.SetBounds(
                    metrics.LaunchButtonRect.X,
                    metrics.LaunchButtonRect.Y,
                    metrics.LaunchButtonRect.Width,
                    metrics.LaunchButtonRect.Height);
                _cancelButton.SetBounds(
                    metrics.CancelButtonRect.X,
                    metrics.CancelButtonRect.Y,
                    metrics.CancelButtonRect.Width,
                    metrics.CancelButtonRect.Height);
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
            Graphics g = e.Graphics;
            g.Clear(ColorHelper.SurfaceBackground);

            int divH = Math.Max(1, _lastMetrics.DividerHeight);
            using (var divBrush = new SolidBrush(ColorHelper.BorderColor))
            {
                g.FillRectangle(divBrush, 0, 0, Width, divH);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _reclassifyButton.Click -= OnReclassifyButtonClick;
                _launchButton.Click -= OnLaunchButtonClick;
                _cancelButton.Click -= OnCancelButtonClick;

                _countLabel.Dispose();
                _reclassifyButton.Dispose();
                _launchButton.Dispose();
                _cancelButton.Dispose();

                _countFont.Dispose();
                _buttonFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private void OnReclassifyButtonClick(object sender, EventArgs e)
        {
            EventHandler handler = BatchReclassifyClicked;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnLaunchButtonClick(object sender, EventArgs e)
        {
            EventHandler handler = BatchLaunchClicked;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnCancelButtonClick(object sender, EventArgs e)
        {
            EventHandler handler = CancelMultiSelectClicked;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}
