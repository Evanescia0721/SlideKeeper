// 改科弹窗（v1.5.3 暖纸课堂）：暖白纸面学科圆角矩形网格（当前学科呈陶土浅底+橙边橙字）+ [其他-未归类] + 墨黑 [取消] 按钮
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    internal sealed class ReclassifyDialog : Form
    {
        private readonly SlideItem _item;
        private readonly IList<SlideItem> _batchItems;
        private readonly string _libraryRoot;
        private readonly RulesConfig _rulesConfig;

        private readonly Label _titleLabel;
        private readonly Label _subTitleLabel;
        private readonly TableLayoutPanel _gridPanel;
        private readonly Label _statusLabel;
        private readonly CapsuleButton _cancelButton;
        private readonly List<CapsuleButton> _subjectButtons = new List<CapsuleButton>();

        private Font _titleFont;
        private Font _subTitleFont;
        private Font _buttonFont;

        public ReclassifyDialog(SlideItem item, RulesConfig rulesConfig, string libraryRoot)
            : this(item, null, rulesConfig, libraryRoot)
        {
        }

        public ReclassifyDialog(IList<SlideItem> items, RulesConfig rulesConfig, string libraryRoot)
            : this(null, items, rulesConfig, libraryRoot)
        {
        }

        private ReclassifyDialog(SlideItem item, IList<SlideItem> batchItems, RulesConfig rulesConfig, string libraryRoot)
        {
            bool isBatch = batchItems != null;
            _item = item ?? new SlideItem();
            _batchItems = batchItems;
            _rulesConfig = rulesConfig ?? new RulesConfig();
            _libraryRoot = libraryRoot ?? string.Empty;

            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = ColorHelper.PageBackground;
            Text = isBatch ? "批量修改学科" : "修改学科";
            ContextMenuStrip = null;

            _titleFont = FontManager.CreateFont(18F, FontStyle.Bold);
            _subTitleFont = FontManager.CreateFont(16F, FontStyle.Regular);
            _buttonFont = FontManager.CreateFont(20F, FontStyle.Bold);

            string displayName = SlideDisplayHelper.FormatDisplayName(_item.FileName);
            string currentSubject = isBatch
                ? string.Empty
                : (string.IsNullOrWhiteSpace(_item.Subject)
                    ? ClassifierEngine.UnclassifiedSubject
                    : _item.Subject);

            _titleLabel = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Top,
                Font = _titleFont,
                ForeColor = ColorHelper.PrimaryText,
                Text = isBatch
                    ? "批量移动到其他学科（共 " + _batchItems.Count + " 份）"
                    : "移动到其他学科：" + displayName,
                AutoEllipsis = true,
                UseMnemonic = false,
                TextAlign = ContentAlignment.BottomLeft
            };

            _subTitleLabel = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Top,
                Font = _subTitleFont,
                ForeColor = ColorHelper.SecondaryText,
                Text = isBatch
                    ? "点击下方目标学科，将所选课件逐份移入该学科"
                    : "当前所在学科：「" + currentSubject + "」，点击下方目标学科即可移动",
                AutoEllipsis = true,
                UseMnemonic = false,
                TextAlign = ContentAlignment.TopLeft
            };

            _gridPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = ColorHelper.PageBackground,
                AutoScroll = true
            };

            _statusLabel = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Top,
                Font = _subTitleFont,
                ForeColor = ColorHelper.SecondaryText,
                Text = string.Empty,
                UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft
            };

            _cancelButton = new CapsuleButton
            {
                Text = "取消",
                IsPill = ThemeManager.Current.UsePillGeometry,
                CornerRadiusLogical = ThemeManager.Current.RowButtonCornerRadiusLogical,
                MinHeightLogical = 64,
                FixedWidthLogical = 170,
                BorderThicknessLogical = ThemeManager.Current.RowSecondaryButtonBorderThicknessLogical,
                UnselectedBackColor = ThemeManager.Current.RowSecondaryButtonFill,
                UnselectedHoverBackColor = ThemeManager.Current.RowSecondaryButtonHoverFill,
                UnselectedBorderColor = ThemeManager.Current.RowSecondaryButtonBorder,
                UnselectedHoverBorderColor = ThemeManager.Current.RowSecondaryButtonHoverBorder,
                UnselectedForeColor = ThemeManager.Current.RowSecondaryButtonText,
                UnselectedHoverForeColor = ThemeManager.Current.RowSecondaryButtonHoverText,
                Font = _buttonFont,
                DialogResult = DialogResult.Cancel
            };
            CancelButton = _cancelButton;

            BuildDialogLayout(currentSubject);
        }

        public ReclassifyResult MoveResult { get; private set; }
        public BatchReclassifyResult BatchResult { get; private set; }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                for (int i = 0; i < _subjectButtons.Count; i++)
                {
                    _subjectButtons[i].Click -= OnSubjectButtonClicked;
                    _subjectButtons[i].Dispose();
                }

                _subjectButtons.Clear();
                _cancelButton.Dispose();
                _titleFont.Dispose();
                _subTitleFont.Dispose();
                _buttonFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private void BuildDialogLayout(string currentSubject)
        {
            float scale = DpiHelper.GetScale(this);
            int pad = DpiHelper.Scale(scale, FontManager.ScaleLogical(24));
            int gap = DpiHelper.Scale(scale, FontManager.ScaleLogical(12));

            _titleLabel.Height = DpiHelper.Scale(scale, FontManager.ScaleLogical(38));
            _subTitleLabel.Height = DpiHelper.Scale(scale, FontManager.ScaleLogical(32));
            _statusLabel.Height = DpiHelper.Scale(scale, FontManager.ScaleLogical(34));

            List<string> entries = BuildSubjectChoices();
            int columns = 3;
            int rows = Math.Max(1, (entries.Count + columns - 1) / columns);

            _gridPanel.ColumnCount = columns;
            _gridPanel.RowCount = rows;
            _gridPanel.ColumnStyles.Clear();
            _gridPanel.RowStyles.Clear();

            for (int c = 0; c < columns; c++)
            {
                _gridPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
            }

            int btnCellWidth = DpiHelper.Scale(scale, FontManager.ScaleLogical(200));
            int maxBtnHeight = DpiHelper.Scale(scale, FontManager.ScaleLogical(68));
            int maxBtnWidth = btnCellWidth;

            for (int i = 0; i < entries.Count; i++)
            {
                string choiceName = entries[i];
                bool isCurrent = string.Equals(choiceName, currentSubject, StringComparison.OrdinalIgnoreCase);

                var btn = new CapsuleButton
                {
                    Text = isCurrent ? choiceName + " (当前)" : choiceName,
                    Tag = choiceName,
                    IsPill = ThemeManager.Current.UsePillGeometry,
                    CornerRadiusLogical = ThemeManager.Current.RowButtonCornerRadiusLogical,
                    PrefixIcon = CapsulePrefixIcon.None,
                    SelectedBackColor = ColorHelper.AccentClayLight,
                    SelectedHoverBackColor = ColorHelper.AccentClayLightHover,
                    SelectedBorderColor = ColorHelper.AccentClay,
                    SelectedForeColor = ColorHelper.AccentClay,
                    IsSelected = isCurrent,
                    MinHeightLogical = 66,
                    FixedWidthLogical = 190,
                    HorizontalPaddingLogical = 18,
                    BorderThicknessLogical = 1.5f,
                    UnselectedBackColor = ColorHelper.SurfaceBackground,
                    UnselectedHoverBackColor = ColorHelper.AccentClayLight,
                    UnselectedBorderColor = ColorHelper.BorderColor,
                    UnselectedHoverBorderColor = ColorHelper.AccentClay,
                    UnselectedForeColor = ColorHelper.InkBlack,
                    UnselectedHoverForeColor = ColorHelper.AccentClay,
                    Font = _buttonFont,
                    Dock = DockStyle.Fill,
                    Margin = new Padding(gap / 2)
                };
                btn.Click += OnSubjectButtonClicked;

                Size pref = btn.ComputePreferredSize();
                maxBtnHeight = Math.Max(maxBtnHeight, pref.Height);
                maxBtnWidth = Math.Max(maxBtnWidth, pref.Width);

                int col = i % columns;
                int row = i / columns;
                _gridPanel.Controls.Add(btn, col, row);
                _subjectButtons.Add(btn);
            }

            int rowHeight = maxBtnHeight + gap;
            for (int r = 0; r < rows; r++)
            {
                _gridPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeight));
            }

            _cancelButton.UpdateAutoMetrics();

            var footerPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = _statusLabel.Height + _cancelButton.Height + DpiHelper.Scale(scale, 20),
                BackColor = ColorHelper.PageBackground
            };

            var cancelRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Height = _cancelButton.Height + DpiHelper.Scale(scale, 10),
                Padding = new Padding(0, DpiHelper.Scale(scale, 4), 0, 0),
                BackColor = ColorHelper.PageBackground
            };
            cancelRow.Controls.Add(_cancelButton);

            footerPanel.Controls.Add(cancelRow);
            footerPanel.Controls.Add(_statusLabel);

            var headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = _titleLabel.Height + _subTitleLabel.Height + DpiHelper.Scale(scale, 10),
                BackColor = ColorHelper.PageBackground
            };
            headerPanel.Controls.Add(_subTitleLabel);
            headerPanel.Controls.Add(_titleLabel);

            Padding = new Padding(pad);
            Controls.Add(_gridPanel);
            Controls.Add(footerPanel);
            Controls.Add(headerPanel);

            int dialogWidth = Math.Max(DpiHelper.Scale(scale, FontManager.ScaleLogical(680)), columns * (maxBtnWidth + gap) + pad * 2);
            int visibleRows = Math.Min(rows, 5);
            int dialogHeight = pad * 2 + headerPanel.Height + footerPanel.Height + visibleRows * rowHeight + DpiHelper.Scale(scale, FontManager.ScaleLogical(24));
            ClientSize = new Size(dialogWidth, dialogHeight);
        }

        private List<string> BuildSubjectChoices()
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (_rulesConfig.Subjects != null)
            {
                for (int i = 0; i < _rulesConfig.Subjects.Count; i++)
                {
                    SubjectRule rule = _rulesConfig.Subjects[i];
                    if (rule == null || string.IsNullOrWhiteSpace(rule.Name))
                    {
                        continue;
                    }

                    string name = rule.Name.Trim();
                    if (string.Equals(name, ClassifierEngine.UnclassifiedSubject, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (seen.Add(name))
                    {
                        list.Add(name);
                    }
                }
            }

            list.Add(ClassifierEngine.UnclassifiedSubject);
            return list;
        }

        private void OnSubjectButtonClicked(object sender, EventArgs e)
        {
            var button = sender as CapsuleButton;
            if (button == null)
            {
                return;
            }

            string targetSubject = button.Tag as string;
            if (string.IsNullOrWhiteSpace(targetSubject))
            {
                return;
            }

            if (_batchItems != null)
            {
                BatchResult = ReclassifyHelper.MoveSlidesToSubject(_batchItems, _libraryRoot, targetSubject);
                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            ReclassifyResult result = ReclassifyHelper.MoveSlideToSubject(_item, _libraryRoot, targetSubject);
            if (!result.Success)
            {
                _statusLabel.ForeColor = ColorHelper.ErrorColor;
                _statusLabel.Text = result.StatusMessage;
                return;
            }

            MoveResult = result;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
