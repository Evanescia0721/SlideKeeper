// 筛选行控件（v1.5.3 暖纸课堂，高约 64）：左侧时间范围圆角矩形片（近3天/近7天/本月/全部，未选中墨黑底白字，选中陶土浅底+橙边橙字），右侧「仅看答案 / 讲评」开关
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    internal struct WrappedFlowMetrics
    {
        public int Rows;
        public int TotalHeight;
        public int[] ItemX;
        public int[] ItemY;
    }

    internal struct SubjectFlowOptions
    {
        public bool AutoSize;
        public bool WrapContents;
        public FlowDirection FlowDirection;
    }

    internal struct FilterStripRect
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;

        public FilterStripRect(int x, int y, int width, int height)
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

    internal struct FilterStripLayoutMetrics
    {
        public bool TwoRowLayout;
        public int TotalHeight;
        public FilterStripRect TimeFlowRect;
        public FilterStripRect MultiSelectRect;
        public FilterStripRect AnswerLabelRect;
        public FilterStripRect AnswerSwitchRect;
    }

    internal static class FilterFlowLayoutHelper
    {
        public const int ChipGapLogical = 12;
        public const int MinChipHeightLogical = 50;
        public const int ChipCornerRadiusLogical = 12;
        public const float ChipFontSizePt = 18F;
        public const float MultiSelectFontSizePt = 20F;

        public static FilterStripLayoutMetrics ComputeStripLayoutMetrics(
            int clientWidth,
            float scale,
            float uiScaleFactor,
            IList<int> timeChipWidths,
            int timeChipHeight,
            int multiSelectWidth,
            int multiSelectHeight,
            int answerLabelWidth,
            int answerLabelHeight,
            int answerSwitchWidth,
            int answerSwitchHeight)
        {
            float safeScale = Math.Max(1.0f, scale);
            float safeUiScale = Math.Max(1.0f, uiScaleFactor);
            int padX = (int)Math.Round(FontFamilyResolver.ScaleLogicalPx(36, safeUiScale) * safeScale);
            int padY = (int)Math.Round(FontFamilyResolver.ScaleLogicalPx(7, safeUiScale) * safeScale);
            int dividerH = Math.Max(1, DpiHelper.Scale(safeScale, 1));
            int chipGapX = (int)Math.Round(FontFamilyResolver.ScaleLogicalPx(ChipGapLogical, safeUiScale) * safeScale);
            int chipGapY = chipGapX;
            int rowGap = (int)Math.Round(FontFamilyResolver.ScaleLogicalPx(8, safeUiScale) * safeScale);
            int toggleGap = (int)Math.Round(FontFamilyResolver.ScaleLogicalPx(12, safeUiScale) * safeScale);
            int clusterGap = (int)Math.Round(FontFamilyResolver.ScaleLogicalPx(18, safeUiScale) * safeScale);
            int minGapBetween = (int)Math.Round(FontFamilyResolver.ScaleLogicalPx(16, safeUiScale) * safeScale);

            int safeW = clientWidth > 0 ? clientWidth : (int)Math.Round(FontFamilyResolver.ScaleLogicalPx(1200, safeUiScale) * safeScale);
            int innerW = Math.Max(120, safeW - padX * 2);

            int rightClusterW = multiSelectWidth + clusterGap + answerLabelWidth + toggleGap + answerSwitchWidth;
            int rightClusterH = Math.Max(multiSelectHeight, Math.Max(answerLabelHeight, answerSwitchHeight));
            int minSingleRowFlowW = (int)Math.Round(FontFamilyResolver.ScaleLogicalPx(220, safeUiScale) * safeScale);

            bool twoRows = innerW - rightClusterW - minGapBetween < minSingleRowFlowW;
            if (!twoRows)
            {
                int flowAvailW = Math.Max(120, innerW - rightClusterW - minGapBetween);
                WrappedFlowMetrics flowMetrics = ComputeWrappedFlowMetrics(timeChipWidths, timeChipHeight, flowAvailW, chipGapX, chipGapY);
                int contentH = Math.Max(flowMetrics.TotalHeight, rightClusterH);
                int minStripH = (int)Math.Round(FontFamilyResolver.ScaleLogicalPx(64, safeUiScale) * safeScale);
                int totalH = Math.Max(minStripH, contentH + padY * 2 + dividerH);
                int innerCenterH = totalH - dividerH;

                int flowY = Math.Max(padY, (innerCenterH - flowMetrics.TotalHeight) / 2);
                var flowRect = new FilterStripRect(padX, flowY, flowAvailW, flowMetrics.TotalHeight);

                int switchX = Math.Max(flowRect.Right + minGapBetween + multiSelectWidth + clusterGap + answerLabelWidth + toggleGap, safeW - padX - answerSwitchWidth);
                int switchY = Math.Max(padY, (innerCenterH - answerSwitchHeight) / 2);
                var switchRect = new FilterStripRect(switchX, switchY, answerSwitchWidth, answerSwitchHeight);

                int labelX = switchX - toggleGap - answerLabelWidth;
                int labelH = Math.Max(answerLabelHeight, answerSwitchHeight);
                int labelY = Math.Max(padY, (innerCenterH - labelH) / 2);
                var labelRect = new FilterStripRect(labelX, labelY, answerLabelWidth, labelH);

                int multiX = labelX - clusterGap - multiSelectWidth;
                int multiY = Math.Max(padY, (innerCenterH - multiSelectHeight) / 2);
                var multiRect = new FilterStripRect(multiX, multiY, multiSelectWidth, multiSelectHeight);

                return new FilterStripLayoutMetrics
                {
                    TwoRowLayout = false,
                    TotalHeight = totalH,
                    TimeFlowRect = flowRect,
                    MultiSelectRect = multiRect,
                    AnswerLabelRect = labelRect,
                    AnswerSwitchRect = switchRect
                };
            }
            else
            {
                int rowClusterMinGap = DpiHelper.Scale(safeScale, 8);
                int rowToggleGap = Math.Min(toggleGap, Math.Max(DpiHelper.Scale(safeScale, 6), toggleGap));
                int minNeededW = multiSelectWidth + rowClusterMinGap + answerLabelWidth + rowToggleGap + answerSwitchWidth;
                int narrowPadX = Math.Min(padX, Math.Max(DpiHelper.Scale(safeScale, 8), (safeW - minNeededW) / 2));
                if (narrowPadX < DpiHelper.Scale(safeScale, 8))
                {
                    narrowPadX = DpiHelper.Scale(safeScale, 8);
                }

                int rowAvailW = Math.Max(120, safeW - narrowPadX * 2);
                WrappedFlowMetrics flowMetrics = ComputeWrappedFlowMetrics(timeChipWidths, timeChipHeight, rowAvailW, chipGapX, chipGapY);
                int flowY = padY;
                var flowRect = new FilterStripRect(narrowPadX, flowY, rowAvailW, flowMetrics.TotalHeight);

                int row2Y = flowRect.Bottom + rowGap;
                if (multiSelectWidth + rowClusterMinGap + answerLabelWidth + DpiHelper.Scale(safeScale, 6) + answerSwitchWidth <= rowAvailW)
                {
                    int actualToggleGap = Math.Min(toggleGap, Math.Max(DpiHelper.Scale(safeScale, 6), rowAvailW - multiSelectWidth - rowClusterMinGap - answerLabelWidth - answerSwitchWidth));
                    int row2H = rightClusterH;
                    int totalH = row2Y + row2H + padY + dividerH;

                    int switchX = Math.Max(narrowPadX + multiSelectWidth + rowClusterMinGap + answerLabelWidth + actualToggleGap, safeW - narrowPadX - answerSwitchWidth);
                    int switchY = row2Y + Math.Max(0, (row2H - answerSwitchHeight) / 2);
                    var switchRect = new FilterStripRect(switchX, switchY, answerSwitchWidth, answerSwitchHeight);

                    int labelX = switchX - actualToggleGap - answerLabelWidth;
                    int labelH = Math.Max(answerLabelHeight, answerSwitchHeight);
                    int labelY = row2Y + Math.Max(0, (row2H - labelH) / 2);
                    var labelRect = new FilterStripRect(labelX, labelY, answerLabelWidth, labelH);

                    int multiX = narrowPadX;
                    int multiY = row2Y + Math.Max(0, (row2H - multiSelectHeight) / 2);
                    var multiRect = new FilterStripRect(multiX, multiY, multiSelectWidth, multiSelectHeight);

                    return new FilterStripLayoutMetrics
                    {
                        TwoRowLayout = true,
                        TotalHeight = totalH,
                        TimeFlowRect = flowRect,
                        MultiSelectRect = multiRect,
                        AnswerLabelRect = labelRect,
                        AnswerSwitchRect = switchRect
                    };
                }
                else
                {
                    var multiRect = new FilterStripRect(narrowPadX, row2Y, multiSelectWidth, multiSelectHeight);
                    int row3Y = multiRect.Bottom + rowGap;
                    int row3H = Math.Max(answerLabelHeight, answerSwitchHeight);
                    int totalH = row3Y + row3H + padY + dividerH;

                    int switchX = Math.Max(narrowPadX + answerLabelWidth + DpiHelper.Scale(safeScale, 6), safeW - narrowPadX - answerSwitchWidth);
                    int switchY = row3Y + Math.Max(0, (row3H - answerSwitchHeight) / 2);
                    var switchRect = new FilterStripRect(switchX, switchY, answerSwitchWidth, answerSwitchHeight);

                    int labelX = Math.Max(narrowPadX, switchX - toggleGap - answerLabelWidth);
                    int labelH = Math.Max(answerLabelHeight, answerSwitchHeight);
                    int labelY = row3Y + Math.Max(0, (row3H - labelH) / 2);
                    var labelRect = new FilterStripRect(labelX, labelY, Math.Min(answerLabelWidth, Math.Max(40, switchX - labelX - DpiHelper.Scale(safeScale, 4))), labelH);

                    return new FilterStripLayoutMetrics
                    {
                        TwoRowLayout = true,
                        TotalHeight = totalH,
                        TimeFlowRect = flowRect,
                        MultiSelectRect = multiRect,
                        AnswerLabelRect = labelRect,
                        AnswerSwitchRect = switchRect
                    };
                }
            }
        }

        public static SubjectFlowOptions CreateSubjectFlowOptions()
        {
            return new SubjectFlowOptions
            {
                AutoSize = false,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight
            };
        }

        public static WrappedFlowMetrics ComputeWrappedFlowMetrics(
            IList<int> chipWidths,
            int chipHeight,
            int availableWidth,
            int gapX,
            int gapY)
        {
            int safeChipH = Math.Max(1, chipHeight);
            int safeGapX = Math.Max(0, gapX);
            int safeGapY = Math.Max(0, gapY);

            if (chipWidths == null || chipWidths.Count == 0)
            {
                return new WrappedFlowMetrics
                {
                    Rows = 1,
                    TotalHeight = safeChipH,
                    ItemX = new int[0],
                    ItemY = new int[0]
                };
            }

            int count = chipWidths.Count;
            var itemX = new int[count];
            var itemY = new int[count];
            int safeAvailW = Math.Max(1, availableWidth);

            int currentX = 0;
            int rows = 1;

            for (int i = 0; i < count; i++)
            {
                int chipW = Math.Max(1, chipWidths[i]);
                // FlowLayoutPanel 在每项右侧带 Margin.Right = gapX，判断换行时需一并计入以免尾项折行被裁切
                if (currentX > 0 && currentX + chipW + safeGapX > safeAvailW)
                {
                    rows++;
                    currentX = 0;
                }

                itemX[i] = currentX;
                itemY[i] = (rows - 1) * (safeChipH + safeGapY);
                currentX += chipW + safeGapX;
            }

            int totalHeight = rows * safeChipH + Math.Max(0, rows - 1) * safeGapY;
            return new WrappedFlowMetrics
            {
                Rows = rows,
                TotalHeight = totalHeight,
                ItemX = itemX,
                ItemY = itemY
            };
        }
    }

    internal sealed class FilterStripPanel : Panel
    {
        private static readonly TimeOptionEntry[] TimeOptions = new[]
        {
            new TimeOptionEntry("近3天", TimeRangeFilter.Last3Days),
            new TimeOptionEntry("近7天", TimeRangeFilter.Last7Days),
            new TimeOptionEntry("本月", TimeRangeFilter.ThisMonth),
            new TimeOptionEntry("全部", TimeRangeFilter.All)
        };

        private readonly FlowLayoutPanel _timeFlow;
        private readonly CapsuleButton _multiSelectButton;
        private readonly Label _answerTitleLabel;
        private readonly ToggleSwitchControl _answerSwitch;
        private readonly List<CapsuleButton> _timeButtons = new List<CapsuleButton>();

        private Font _chipFont;
        private Font _chipSelectedFont;
        private Font _multiSelectFont;
        private Font _toggleTitleFont;

        private bool _updatingAnswerSwitch;
        private TimeRangeFilter _selectedRange = TimeRangeFilter.Last3Days;
        private bool _multiSelectMode;

        public event EventHandler<TimeRangeFilter> TimeRangeSelected;
        public event EventHandler<bool> AnswerOnlyChanged;
        public event EventHandler<bool> MultiSelectChanged;

        public FilterStripPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            Dock = DockStyle.Top;
            BackColor = ColorHelper.PageBackground;
            ContextMenuStrip = null;

            _chipFont = FontManager.CreateFont(FilterFlowLayoutHelper.ChipFontSizePt, UiFontWeight.Medium);
            _chipSelectedFont = FontManager.CreateFont(FilterFlowLayoutHelper.ChipFontSizePt, FontStyle.Bold);
            _multiSelectFont = FontManager.CreateFont(FilterFlowLayoutHelper.MultiSelectFontSizePt, FontStyle.Bold);
            _toggleTitleFont = FontManager.CreateFont(18F, FontStyle.Bold);

            SubjectFlowOptions flowOpts = FilterFlowLayoutHelper.CreateSubjectFlowOptions();
            _timeFlow = new FlowLayoutPanel
            {
                AutoSize = flowOpts.AutoSize,
                WrapContents = flowOpts.WrapContents,
                FlowDirection = flowOpts.FlowDirection,
                BackColor = ColorHelper.PageBackground,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            AppTheme theme = ThemeManager.Current;
            _multiSelectButton = new CapsuleButton
            {
                Text = "多选",
                IsPill = theme.UsePillGeometry,
                CornerRadiusLogical = theme.ChipCornerRadiusLogical,
                PrefixIcon = CapsulePrefixIcon.None,
                ShowCheckmarkWhenSelected = true,
                SelectedBackColor = theme.ChipSelectedFill,
                SelectedHoverBackColor = theme.ChipSelectedHoverFill,
                SelectedBorderColor = theme.ChipSelectedBorder,
                SelectedForeColor = theme.ChipSelectedText,
                UnselectedBackColor = theme.ChipUnselectedFill,
                UnselectedHoverBackColor = theme.ChipUnselectedHoverFill,
                UnselectedBorderColor = theme.ChipUnselectedBorder,
                UnselectedHoverBorderColor = theme.ChipUnselectedHoverBorder,
                UnselectedForeColor = theme.ChipUnselectedText,
                UnselectedHoverForeColor = theme.ChipUnselectedHoverText,
                MinHeightLogical = FilterFlowLayoutHelper.MinChipHeightLogical,
                HorizontalPaddingLogical = 18,
                BorderThicknessLogical = theme.ChipBorderThicknessLogical,
                Font = _multiSelectFont
            };
            _multiSelectButton.Click += OnMultiSelectButtonClick;

            _answerTitleLabel = new Label
            {
                AutoSize = false,
                UseMnemonic = false,
                BackColor = ColorHelper.PageBackground,
                ForeColor = ColorHelper.InkBlack,
                Font = _toggleTitleFont,
                Text = "仅看答案 / 讲评",
                TextAlign = ContentAlignment.MiddleRight,
                Cursor = Cursors.Hand
            };
            _answerTitleLabel.Click += OnAnswerAreaClicked;

            _answerSwitch = new ToggleSwitchControl
            {
                OnColor = theme.SwitchOnTrack,
                OffColor = ColorHelper.SwitchOffTrack,
                BackColor = ColorHelper.PageBackground
            };
            _answerSwitch.CheckedChanged += OnAnswerSwitchCheckedChanged;

            Controls.Add(_timeFlow);
            Controls.Add(_multiSelectButton);
            Controls.Add(_answerTitleLabel);
            Controls.Add(_answerSwitch);

            BuildTimeButtons();
            UpdateMetrics();
        }

        public TimeRangeFilter SelectedRange
        {
            get { return _selectedRange; }
            set
            {
                _selectedRange = value;
                SyncTimeSelection();
                UpdateMetrics();
            }
        }

        public bool AnswerOnly
        {
            get { return _answerSwitch.Checked; }
            set
            {
                _updatingAnswerSwitch = true;
                try
                {
                    _answerSwitch.Checked = value;
                }
                finally
                {
                    _updatingAnswerSwitch = false;
                }
            }
        }

        public bool MultiSelectMode
        {
            get { return _multiSelectMode; }
            set
            {
                if (_multiSelectMode != value)
                {
                    _multiSelectMode = value;
                    _multiSelectButton.IsSelected = value;
                    UpdateMetrics();
                }
            }
        }

        public void RebuildFonts()
        {
            Font oldChip = _chipFont;
            Font oldChipSel = _chipSelectedFont;
            Font oldMulti = _multiSelectFont;
            Font oldToggleTitle = _toggleTitleFont;

            Font nextChip = FontManager.CreateFont(FilterFlowLayoutHelper.ChipFontSizePt, UiFontWeight.Medium);
            Font nextChipSel = FontManager.CreateFont(FilterFlowLayoutHelper.ChipFontSizePt, FontStyle.Bold);
            Font nextMulti = FontManager.CreateFont(FilterFlowLayoutHelper.MultiSelectFontSizePt, FontStyle.Bold);
            Font nextToggleTitle = FontManager.CreateFont(18F, FontStyle.Bold);

            _chipFont = nextChip;
            _chipSelectedFont = nextChipSel;
            _multiSelectFont = nextMulti;
            _toggleTitleFont = nextToggleTitle;

            _multiSelectButton.Font = nextMulti;
            _answerTitleLabel.Font = nextToggleTitle;
            SyncTimeSelection();

            DisposeFontIfDifferent(oldChip, nextChip);
            DisposeFontIfDifferent(oldChipSel, nextChipSel);
            DisposeFontIfDifferent(oldMulti, nextMulti);
            DisposeFontIfDifferent(oldToggleTitle, nextToggleTitle);

            UpdateMetrics();
        }

        public void UpdateMetrics()
        {
            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;
            int chipGapX = DpiHelper.Scale(scale, FontManager.ScaleLogical(FilterFlowLayoutHelper.ChipGapLogical));
            int chipGapY = chipGapX;

            _answerSwitch.UpdateMetrics();
            _multiSelectButton.UpdateAutoMetrics();

            Size toggleLabelSize = TextRenderer.MeasureText(
                _answerTitleLabel.Text,
                _toggleTitleFont,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            int toggleLabelW = toggleLabelSize.Width + DpiHelper.Scale(scale, 4);

            List<int> chipWidths;
            int chipUnifiedH = MeasureChipFlowSizes(chipGapX, chipGapY, scale, out chipWidths);

            FilterStripLayoutMetrics layout = FilterFlowLayoutHelper.ComputeStripLayoutMetrics(
                ClientSize.Width,
                scale,
                uiScale,
                chipWidths,
                chipUnifiedH,
                _multiSelectButton.Width,
                _multiSelectButton.Height,
                toggleLabelW,
                toggleLabelSize.Height,
                _answerSwitch.Width,
                _answerSwitch.Height);

            int timeFlowH = LayoutChipFlow(
                _timeFlow,
                _timeButtons,
                layout.TimeFlowRect.Width,
                chipGapX,
                chipGapY,
                scale);
            int extraFlowH = Math.Max(0, timeFlowH - layout.TimeFlowRect.Height);
            int targetH = layout.TotalHeight + extraFlowH;

            if (Height != targetH)
            {
                Height = targetH;
            }

            _timeFlow.SetBounds(
                layout.TimeFlowRect.X,
                layout.TimeFlowRect.Y,
                layout.TimeFlowRect.Width,
                timeFlowH);
            _multiSelectButton.SetBounds(
                layout.MultiSelectRect.X,
                layout.MultiSelectRect.Y + extraFlowH,
                layout.MultiSelectRect.Width,
                layout.MultiSelectRect.Height);
            _answerTitleLabel.SetBounds(
                layout.AnswerLabelRect.X,
                layout.AnswerLabelRect.Y + extraFlowH,
                layout.AnswerLabelRect.Width,
                layout.AnswerLabelRect.Height);
            _answerSwitch.Location = new Point(
                layout.AnswerSwitchRect.X,
                layout.AnswerSwitchRect.Y + extraFlowH);

            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            UpdateMetrics();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.Clear(ColorHelper.PageBackground);

            float scale = DpiHelper.GetScale(this);
            int dividerH = Math.Max(1, DpiHelper.Scale(scale, 1));
            using (var divBrush = new SolidBrush(ColorHelper.TopStripDivider))
            {
                g.FillRectangle(divBrush, 0, Height - dividerH, Width, dividerH);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _answerSwitch.CheckedChanged -= OnAnswerSwitchCheckedChanged;
                _answerTitleLabel.Click -= OnAnswerAreaClicked;
                _multiSelectButton.Click -= OnMultiSelectButtonClick;

                ClearTimeButtons();

                _timeFlow.Dispose();
                _multiSelectButton.Dispose();
                _answerTitleLabel.Dispose();
                _answerSwitch.Dispose();

                _chipFont.Dispose();
                _chipSelectedFont.Dispose();
                _multiSelectFont.Dispose();
                _toggleTitleFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private void BuildTimeButtons()
        {
            _timeFlow.SuspendLayout();
            ClearTimeButtons();

            AppTheme theme = ThemeManager.Current;
            for (int i = 0; i < TimeOptions.Length; i++)
            {
                TimeOptionEntry opt = TimeOptions[i];
                var btn = new CapsuleButton
                {
                    Text = opt.Label,
                    IsPill = theme.UsePillGeometry,
                    CornerRadiusLogical = theme.ChipCornerRadiusLogical,
                    PrefixIcon = CapsulePrefixIcon.None,
                    SelectedBackColor = theme.ChipSelectedFill,
                    SelectedHoverBackColor = theme.ChipSelectedHoverFill,
                    SelectedBorderColor = theme.ChipSelectedBorder,
                    SelectedForeColor = theme.ChipSelectedText,
                    UnselectedBackColor = theme.ChipUnselectedFill,
                    UnselectedHoverBackColor = theme.ChipUnselectedHoverFill,
                    UnselectedBorderColor = theme.ChipUnselectedBorder,
                    UnselectedHoverBorderColor = theme.ChipUnselectedHoverBorder,
                    UnselectedForeColor = theme.ChipUnselectedText,
                    UnselectedHoverForeColor = theme.ChipUnselectedHoverText,
                    MinHeightLogical = FilterFlowLayoutHelper.MinChipHeightLogical,
                    HorizontalPaddingLogical = 22,
                    BorderThicknessLogical = theme.ChipBorderThicknessLogical,
                    Font = _chipFont,
                    Tag = opt.Range
                };
                btn.Click += OnTimeButtonClicked;
                _timeButtons.Add(btn);
                _timeFlow.Controls.Add(btn);
            }

            SyncTimeSelection();
            _timeFlow.ResumeLayout(true);
        }

        private int MeasureChipFlowSizes(int gapX, int gapY, float scale, out List<int> chipWidths)
        {
            int minH = DpiHelper.Scale(scale, FontManager.ScaleLogical(FilterFlowLayoutHelper.MinChipHeightLogical));
            chipWidths = new List<int>(_timeButtons.Count);
            if (_timeButtons.Count == 0)
            {
                return minH;
            }

            int unifiedH = minH;
            for (int i = 0; i < _timeButtons.Count; i++)
            {
                _timeButtons[i].Margin = new Padding(0, 0, gapX, gapY);
                _timeButtons[i].UpdateAutoMetrics();
                unifiedH = Math.Max(unifiedH, _timeButtons[i].Height);
            }

            for (int i = 0; i < _timeButtons.Count; i++)
            {
                _timeButtons[i].ApplyUnifiedSize(_timeButtons[i].Width, unifiedH);
                chipWidths.Add(_timeButtons[i].Width);
            }

            return unifiedH;
        }

        private int LayoutChipFlow(
            FlowLayoutPanel flow,
            List<CapsuleButton> buttons,
            int availableWidth,
            int gapX,
            int gapY,
            float scale)
        {
            int minH = DpiHelper.Scale(scale, FontManager.ScaleLogical(FilterFlowLayoutHelper.MinChipHeightLogical));
            if (buttons.Count == 0)
            {
                return minH;
            }

            int unifiedH = minH;
            var widths = new List<int>(buttons.Count);
            flow.SuspendLayout();
            try
            {
                for (int i = 0; i < buttons.Count; i++)
                {
                    buttons[i].Margin = new Padding(0, 0, gapX, gapY);
                    buttons[i].UpdateAutoMetrics();
                    unifiedH = Math.Max(unifiedH, buttons[i].Height);
                }

                for (int i = 0; i < buttons.Count; i++)
                {
                    buttons[i].ApplyUnifiedSize(buttons[i].Width, unifiedH);
                    widths.Add(buttons[i].Width);
                }
            }
            finally
            {
                flow.ResumeLayout(false);
            }

            WrappedFlowMetrics metrics = FilterFlowLayoutHelper.ComputeWrappedFlowMetrics(
                widths,
                unifiedH,
                availableWidth,
                gapX,
                gapY);

            flow.Size = new Size(availableWidth, Math.Max(metrics.TotalHeight, unifiedH * buttons.Count + gapY * buttons.Count));
            flow.PerformLayout();

            int laidOutBottom = 0;
            for (int i = 0; i < buttons.Count; i++)
            {
                laidOutBottom = Math.Max(laidOutBottom, buttons[i].Bottom);
            }

            return Math.Max(metrics.TotalHeight, laidOutBottom);
        }

        private void SyncTimeSelection()
        {
            for (int i = 0; i < _timeButtons.Count; i++)
            {
                CapsuleButton btn = _timeButtons[i];
                if (btn.Tag is TimeRangeFilter)
                {
                    var range = (TimeRangeFilter)btn.Tag;
                    bool selected = range == _selectedRange;
                    btn.IsSelected = selected;
                    btn.Font = selected ? _chipSelectedFont : _chipFont;
                }
            }
        }

        private void OnTimeButtonClicked(object sender, EventArgs e)
        {
            var btn = sender as CapsuleButton;
            if (btn == null || !(btn.Tag is TimeRangeFilter))
            {
                return;
            }

            _selectedRange = (TimeRangeFilter)btn.Tag;
            SyncTimeSelection();
            UpdateMetrics();
            EventHandler<TimeRangeFilter> handler = TimeRangeSelected;
            if (handler != null)
            {
                handler(this, _selectedRange);
            }
        }

        private void OnMultiSelectButtonClick(object sender, EventArgs e)
        {
            _multiSelectMode = !_multiSelectMode;
            _multiSelectButton.IsSelected = _multiSelectMode;
            UpdateMetrics();
            EventHandler<bool> handler = MultiSelectChanged;
            if (handler != null)
            {
                handler(this, _multiSelectMode);
            }
        }

        private void OnAnswerAreaClicked(object sender, EventArgs e)
        {
            _answerSwitch.Toggle();
        }

        private void OnAnswerSwitchCheckedChanged(object sender, EventArgs e)
        {
            if (_updatingAnswerSwitch)
            {
                return;
            }

            EventHandler<bool> handler = AnswerOnlyChanged;
            if (handler != null)
            {
                handler(this, _answerSwitch.Checked);
            }
        }

        private void ClearTimeButtons()
        {
            for (int i = 0; i < _timeButtons.Count; i++)
            {
                CapsuleButton btn = _timeButtons[i];
                btn.Click -= OnTimeButtonClicked;
                _timeFlow.Controls.Remove(btn);
                btn.Dispose();
            }

            _timeButtons.Clear();
        }

        private static void DisposeFontIfDifferent(Font oldFont, Font newFont)
        {
            if (oldFont != null && !ReferenceEquals(oldFont, newFont))
            {
                oldFont.Dispose();
            }
        }

        private struct TimeOptionEntry
        {
            public TimeOptionEntry(string label, TimeRangeFilter range)
            {
                Label = label;
                Range = range;
            }

            public string Label { get; private set; }
            public TimeRangeFilter Range { get; private set; }
        }
    }
}
