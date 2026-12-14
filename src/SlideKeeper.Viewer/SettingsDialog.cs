// 弹出设置面板（v1.5.3 暖纸课堂）：暖白纸面卡片 + 墨黑遮罩层、开机自启动/课件自动收集圆角矩形开关、墨黑「打开」按钮与陶土橙「完成」按钮
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    internal sealed class SettingsDialog : Form
    {
        private readonly Func<bool> _getAutoStartState;
        private readonly Func<bool, SettingToggleResult> _setAutoStartState;
        private readonly Func<bool> _getAutoCollectState;
        private readonly Func<bool, SettingToggleResult> _setAutoCollectState;
        private readonly Action _openLibraryFolderAction;
        private readonly string _libraryRoot;
        private readonly Func<UndoArchiveResult> _undoLatestArchive;
        private readonly string _initialSkinTheme;
        private readonly Action<string> _persistSkinThemeAction;
#if !SLIDEKEEPER_NOAI
        private readonly Func<AiCustomSettings> _getAiSettings;
        private readonly Action<AiCustomSettings> _saveAiSettings;
#endif
        private SettingRowControls _undoRow;
        private CapsuleButton _tealSkinButton;
        private CapsuleButton _warmPaperSkinButton;
        private string _selectedSkinTheme;

        private readonly Label _titleLabel;
        private readonly Label _statusLabel;
        private readonly CapsuleButton _closeButton;
        private readonly List<SettingRowControls> _rows = new List<SettingRowControls>();
        private readonly List<int> _dividerYs = new List<int>();

        private readonly Font _titleFont;
        private readonly Font _itemTitleFont;
        private readonly Font _itemDescFont;
        private readonly Font _statusFont;
        private readonly Font _buttonFont;
        private readonly Font _actionButtonFont;

        private bool _updatingSwitches;

        public SettingsDialog(
            Func<bool> getAutoStartState,
            Func<bool, SettingToggleResult> setAutoStartState,
            Func<bool> getAutoCollectState,
            Func<bool, SettingToggleResult> setAutoCollectState,
            string libraryRoot,
            Action openLibraryFolderAction)
            : this(
                getAutoStartState,
                setAutoStartState,
                getAutoCollectState,
                setAutoCollectState,
                libraryRoot,
                openLibraryFolderAction,
                null)
        {
        }

        public SettingsDialog(
            Func<bool> getAutoStartState,
            Func<bool, SettingToggleResult> setAutoStartState,
            Func<bool> getAutoCollectState,
            Func<bool, SettingToggleResult> setAutoCollectState,
            string libraryRoot,
            Action openLibraryFolderAction,
            Func<UndoArchiveResult> undoLatestArchive)
            : this(
                getAutoStartState,
                setAutoStartState,
                getAutoCollectState,
                setAutoCollectState,
                libraryRoot,
                openLibraryFolderAction,
                undoLatestArchive,
                AppConfig.DefaultSkinTheme,
                null)
        {
        }

        public SettingsDialog(
            Func<bool> getAutoStartState,
            Func<bool, SettingToggleResult> setAutoStartState,
            Func<bool> getAutoCollectState,
            Func<bool, SettingToggleResult> setAutoCollectState,
            string libraryRoot,
            Action openLibraryFolderAction,
            Func<UndoArchiveResult> undoLatestArchive,
            string currentSkinTheme,
            Action<string> persistSkinThemeAction
#if !SLIDEKEEPER_NOAI
            ,
            Func<AiCustomSettings> getAiSettings = null,
            Action<AiCustomSettings> saveAiSettings = null
#endif
            )
        {
            _getAutoStartState = getAutoStartState;
            _setAutoStartState = setAutoStartState;
            _getAutoCollectState = getAutoCollectState;
            _setAutoCollectState = setAutoCollectState;
            _libraryRoot = string.IsNullOrWhiteSpace(libraryRoot) ? string.Empty : libraryRoot.Trim();
            _openLibraryFolderAction = openLibraryFolderAction;
            _undoLatestArchive = undoLatestArchive;
            _initialSkinTheme = AppConfig.NormalizeSkinTheme(currentSkinTheme);
            _selectedSkinTheme = _initialSkinTheme;
            _persistSkinThemeAction = persistSkinThemeAction;
#if !SLIDEKEEPER_NOAI
            _getAiSettings = getAiSettings;
            _saveAiSettings = saveAiSettings;
#endif

            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            BackColor = ColorHelper.SurfaceBackground;
            Text = "设置";
            ContextMenuStrip = null;

            _titleFont = FontManager.CreateFont(20F, FontStyle.Bold);
            _itemTitleFont = FontManager.CreateFont(17F, FontStyle.Bold);
            _itemDescFont = FontManager.CreateFont(12F, FontStyle.Regular);
            _statusFont = FontManager.CreateFont(12.5F, UiFontWeight.Medium);
            _buttonFont = FontManager.CreateFont(20F, FontStyle.Bold);
            _actionButtonFont = FontManager.CreateFont(20F, FontStyle.Regular);

            _titleLabel = new Label
            {
                AutoSize = false,
                UseMnemonic = false,
                BackColor = ColorHelper.SurfaceBackground,
                ForeColor = ColorHelper.PrimaryText,
                Font = _titleFont,
                Text = "设置",
                TextAlign = ContentAlignment.MiddleLeft
            };

            _statusLabel = new Label
            {
                AutoSize = false,
                UseMnemonic = false,
                BackColor = ColorHelper.SurfaceBackground,
                ForeColor = ColorHelper.SuccessColor,
                Font = _statusFont,
                Text = string.Empty,
                TextAlign = ContentAlignment.MiddleLeft,
                Visible = false
            };

            _closeButton = new CapsuleButton
            {
                Text = "完成",
                IsPill = ThemeManager.Current.UsePillGeometry,
                IsSelected = true,
                CornerRadiusLogical = ThemeManager.Current.RowButtonCornerRadiusLogical,
                MinHeightLogical = 56,
                BorderThicknessLogical = 0f,
                SelectedBackColor = ColorHelper.AccentClay,
                SelectedHoverBackColor = ColorHelper.AccentClayDark,
                SelectedForeColor = Color.White,
                Font = _buttonFont,
                DialogResult = DialogResult.OK
            };
            _closeButton.Click += OnCloseButtonClick;
            AcceptButton = _closeButton;
            CancelButton = _closeButton;

            Controls.Add(_titleLabel);
            Controls.Add(_statusLabel);
            Controls.Add(_closeButton);

            BuildSettingRows();
            LayoutContent();
        }

        public static DialogResult ShowModalWithBackdrop(Form owner, Form dialog)
        {
            if (dialog == null)
            {
                return DialogResult.Cancel;
            }

            if (owner == null || owner.IsDisposed || Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return owner != null && !owner.IsDisposed ? dialog.ShowDialog(owner) : dialog.ShowDialog();
            }

            Form backdrop = null;
            try
            {
                backdrop = new Form
                {
                    FormBorderStyle = FormBorderStyle.None,
                    StartPosition = FormStartPosition.Manual,
                    ShowInTaskbar = false,
                    BackColor = ColorHelper.OverlayBackdrop,
                    Opacity = 0.45,
                    Bounds = owner.Bounds
                };
                backdrop.Click += (s, e) =>
                {
                    if (!dialog.IsDisposed && dialog.Visible)
                    {
                        dialog.DialogResult = DialogResult.OK;
                        dialog.Close();
                    }
                };
                backdrop.Show(owner);
                return dialog.ShowDialog(backdrop);
            }
            catch
            {
                return dialog.ShowDialog(owner);
            }
            finally
            {
                if (backdrop != null && !backdrop.IsDisposed)
                {
                    try
                    {
                        backdrop.Close();
                        backdrop.Dispose();
                    }
                    catch
                    {
                        // 忽略背景遮罩释放异常
                    }
                }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e != null && e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.OK;
                Close();
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float scale = DpiHelper.GetScale(this);
            using (var borderPen = new Pen(ColorHelper.BorderColor, Math.Max(1.5f, 1.8f * scale)))
            {
                g.DrawRectangle(borderPen, 0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            }

            int padX = DpiHelper.Scale(scale, 30);
            int lineRight = Math.Max(padX + 10, ClientSize.Width - padX);
            using (var divPen = new Pen(ColorHelper.BorderColor, Math.Max(1.0f, scale)))
            {
                for (int i = 0; i < _dividerYs.Count; i++)
                {
                    g.DrawLine(divPen, padX, _dividerYs[i], lineRight, _dividerYs[i]);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _closeButton.Click -= OnCloseButtonClick;
                _closeButton.Dispose();
                _titleLabel.Dispose();
                _statusLabel.Dispose();

                for (int i = 0; i < _rows.Count; i++)
                {
                    _rows[i].Dispose();
                }

                _rows.Clear();
                _titleFont.Dispose();
                _itemTitleFont.Dispose();
                _itemDescFont.Dispose();
                _statusFont.Dispose();
                _buttonFont.Dispose();
                _actionButtonFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private void BuildSettingRows()
        {
            // 1. 开机自启动
            bool initialAutoStart = _getAutoStartState != null && _getAutoStartState();
            AddToggleRow(
                "开机自启动",
                "电脑开机后自动打开 SlideKeeper",
                initialAutoStart,
                OnAutoStartSwitchChanged);

            // 2. 课件自动收集（在单程序整合上下文中同步后台收集暂停状态）
            if (_getAutoCollectState != null && _setAutoCollectState != null)
            {
                AddToggleRow(
                    "课件自动收集",
                    "白天自动扫描并归档老师上传的课件",
                    _getAutoCollectState(),
                    OnAutoCollectSwitchChanged);
            }

            // 3. 课件库目录（展示生效路径并提供快速打开）
            string pathText = string.IsNullOrWhiteSpace(_libraryRoot)
                ? SlideKeeper.Core.Models.AppConfig.DefaultLibraryRoot
                : _libraryRoot;
            AddActionRow(
                "课件库位置",
                pathText,
                "打开",
                OnOpenLibraryClicked);

            // 4. 撤销最近归档（将最近一次 Move 归档安全移回原位）
            _undoRow = AddActionRowAndReturn(
                "撤销最近归档",
                BuildUndoRowDescription(),
                "撤销",
                OnUndoLatestClicked);

            // 5. 界面风格切换（「蓝绿」/「暖纸课堂」实时持久化并无缝重建主界面）
            AddSkinThemeRow();
#if !SLIDEKEEPER_NOAI
            // 6. AI 模型（自定义 API 入口；不带 AI 版整段不编译）
            if (_getAiSettings != null && _saveAiSettings != null)
            {
                AddActionRow(
                    "AI 模型",
#if SLIDEKEEPER_BYOK
                    "填你自己的 API Key，直连大模型服务商",
#else
                    "可改用你自己的 API Key 直连服务商",
#endif
                    "设置",
                    OnAiSettingsClicked);
            }
#endif
        }

#if !SLIDEKEEPER_NOAI
        private void OnAiSettingsClicked(object sender, EventArgs e)
        {
            AiCustomSettings current = _getAiSettings() ?? new AiCustomSettings();
#if SLIDEKEEPER_BYOK
            bool showModeToggle = false;
#else
            bool showModeToggle = true;
#endif
            using (var dialog = new AiSettingsDialog(current, showModeToggle))
            {
                if (ShowModalWithBackdrop(this, dialog) == DialogResult.OK && dialog.ResultSettings != null)
                {
                    _saveAiSettings(dialog.ResultSettings);
                    ShowInlineStatus("AI 模型设置已保存", false);
                }
            }
        }
#endif

        public string SelectedSkinTheme => _selectedSkinTheme;

        public bool SkinThemeChanged =>
            !string.Equals(_selectedSkinTheme, _initialSkinTheme, StringComparison.Ordinal);

        internal void SelectSkinThemeForTest(string targetSkinTheme)
        {
            ApplySelectedSkinTheme(targetSkinTheme, closeAfterSwitch: false);
        }

        private void AddSkinThemeRow()
        {
            AppTheme theme = ThemeManager.Current;
            var selectorPanel = new Panel
            {
                AutoSize = false,
                BackColor = ColorHelper.SurfaceBackground,
                ContextMenuStrip = null
            };

            _tealSkinButton = CreateSkinOptionButton("蓝绿", AppConfig.SkinThemeTeal, theme);
            _warmPaperSkinButton = CreateSkinOptionButton("暖纸课堂", AppConfig.SkinThemeWarmPaper, theme);
            _tealSkinButton.Click += (s, e) => ApplySelectedSkinTheme(AppConfig.SkinThemeTeal, closeAfterSwitch: true);
            _warmPaperSkinButton.Click += (s, e) => ApplySelectedSkinTheme(AppConfig.SkinThemeWarmPaper, closeAfterSwitch: true);

            selectorPanel.Controls.Add(_tealSkinButton);
            selectorPanel.Controls.Add(_warmPaperSkinButton);
            SyncSkinOptionVisuals(selectorPanel);

            var row = CreateRowLabels(
                "界面风格",
                "在清爽「蓝绿」与复古「暖纸课堂」之间切换（保留当前筛选位置）",
                selectorPanel);
            _rows.Add(row);
        }

        private CapsuleButton CreateSkinOptionButton(string text, string skinValue, AppTheme theme)
        {
            return new CapsuleButton
            {
                Text = text,
                Tag = skinValue,
                IsPill = theme.UsePillGeometry,
                CornerRadiusLogical = theme.ChipCornerRadiusLogical,
                MinHeightLogical = 42,
                HorizontalPaddingLogical = 14,
                BorderThicknessLogical = theme.ChipBorderThicknessLogical,
                SelectedBackColor = theme.ChipSelectedFill,
                SelectedHoverBackColor = theme.ChipSelectedHoverFill,
                SelectedBorderColor = theme.ChipSelectedBorder,
                SelectedForeColor = theme.ChipSelectedText,
                UnselectedBackColor = ColorHelper.SurfaceBackground,
                UnselectedHoverBackColor = ColorHelper.SidebarBackground,
                UnselectedBorderColor = ColorHelper.BorderColor,
                UnselectedHoverBorderColor = ColorHelper.AccentClay,
                UnselectedForeColor = ColorHelper.InkBlack,
                UnselectedHoverForeColor = ColorHelper.InkBlack,
                Font = _actionButtonFont
            };
        }

        private void SyncSkinOptionVisuals(Panel selectorPanel)
        {
            if (_tealSkinButton == null || _warmPaperSkinButton == null)
            {
                return;
            }

            _tealSkinButton.IsSelected = string.Equals(_selectedSkinTheme, AppConfig.SkinThemeTeal, StringComparison.Ordinal);
            _warmPaperSkinButton.IsSelected = string.Equals(_selectedSkinTheme, AppConfig.SkinThemeWarmPaper, StringComparison.Ordinal);
            _tealSkinButton.UpdateAutoMetrics();
            _warmPaperSkinButton.UpdateAutoMetrics();

            int gap = DpiHelper.Scale(DpiHelper.GetScale(this), 8);
            int totalH = Math.Max(_tealSkinButton.Height, _warmPaperSkinButton.Height);
            _tealSkinButton.Location = new Point(0, Math.Max(0, (totalH - _tealSkinButton.Height) / 2));
            _warmPaperSkinButton.Location = new Point(_tealSkinButton.Right + gap, Math.Max(0, (totalH - _warmPaperSkinButton.Height) / 2));
            selectorPanel.Size = new Size(_warmPaperSkinButton.Right, totalH);
        }

        private void ApplySelectedSkinTheme(string targetSkinTheme, bool closeAfterSwitch)
        {
            string normalized = AppConfig.NormalizeSkinTheme(targetSkinTheme);
            _selectedSkinTheme = normalized;
            if (_tealSkinButton != null && _tealSkinButton.Parent is Panel selectorPanel)
            {
                SyncSkinOptionVisuals(selectorPanel);
            }

            try
            {
                _persistSkinThemeAction?.Invoke(normalized);
                string display = string.Equals(normalized, AppConfig.SkinThemeWarmPaper, StringComparison.Ordinal)
                    ? "暖纸课堂"
                    : "蓝绿";
                ShowInlineStatus("已切换风格为「" + display + "」", false);
                if (closeAfterSwitch && SkinThemeChanged && !IsDisposed && Visible)
                {
                    DialogResult = DialogResult.OK;
                    Close();
                }
            }
            catch (Exception ex)
            {
                ShowInlineStatus("切换界面风格失败：" + ex.Message, true);
            }
        }

        private void AddToggleRow(string title, string desc, bool initialChecked, EventHandler handler)
        {
            var toggle = new ToggleSwitchControl
            {
                OnColor = ThemeManager.Current.SwitchOnTrack,
                OffColor = ColorHelper.SwitchOffTrack,
                BackColor = ColorHelper.SurfaceBackground,
                Checked = initialChecked
            };
            toggle.CheckedChanged += handler;

            var row = CreateRowLabels(title, desc, toggle);
            _rows.Add(row);
        }

        private void AddActionRow(string title, string desc, string actionText, EventHandler handler)
        {
            AddActionRowAndReturn(title, desc, actionText, handler);
        }

        private SettingRowControls AddActionRowAndReturn(string title, string desc, string actionText, EventHandler handler)
        {
            AppTheme theme = ThemeManager.Current;
            var actionBtn = new CapsuleButton
            {
                Text = actionText,
                IsPill = theme.UsePillGeometry,
                CornerRadiusLogical = theme.RowButtonCornerRadiusLogical,
                MinHeightLogical = 46,
                FixedWidthLogical = 92,
                HorizontalPaddingLogical = 18,
                BorderThicknessLogical = theme.RowSecondaryButtonBorderThicknessLogical,
                UnselectedBackColor = theme.RowSecondaryButtonFill,
                UnselectedHoverBackColor = theme.RowSecondaryButtonHoverFill,
                UnselectedBorderColor = theme.RowSecondaryButtonBorder,
                UnselectedHoverBorderColor = theme.RowSecondaryButtonHoverBorder,
                UnselectedForeColor = theme.RowSecondaryButtonText,
                UnselectedHoverForeColor = theme.RowSecondaryButtonHoverText,
                Font = _actionButtonFont
            };
            actionBtn.Click += handler;

            var row = CreateRowLabels(title, desc, actionBtn);
            _rows.Add(row);
            return row;
        }

        private SettingRowControls CreateRowLabels(string title, string desc, Control rightControl)
        {
            var titleLbl = new Label
            {
                AutoSize = false,
                UseMnemonic = false,
                BackColor = ColorHelper.SurfaceBackground,
                ForeColor = ColorHelper.PrimaryText,
                Font = _itemTitleFont,
                Text = title,
                TextAlign = ContentAlignment.BottomLeft
            };

            var descLbl = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                UseMnemonic = false,
                BackColor = ColorHelper.SurfaceBackground,
                ForeColor = ColorHelper.MutedText,
                Font = _itemDescFont,
                Text = desc,
                TextAlign = ContentAlignment.TopLeft
            };

            Controls.Add(titleLbl);
            Controls.Add(descLbl);
            Controls.Add(rightControl);

            return new SettingRowControls(titleLbl, descLbl, rightControl);
        }

        private void LayoutContent()
        {
            float scale = DpiHelper.GetScale(this);
            int pad = DpiHelper.Scale(scale, FontManager.ScaleLogical(30));
            int cardWidth = DpiHelper.Scale(scale, FontManager.ScaleLogical(520));
            int innerW = cardWidth - pad * 2;

            int titleH = MeasureLineHeight("设置", _titleFont);
            _titleLabel.SetBounds(pad, pad, innerW, titleH);

            int cursorY = pad + titleH + DpiHelper.Scale(scale, FontManager.ScaleLogical(16));
            int rowPadY = DpiHelper.Scale(scale, FontManager.ScaleLogical(18));
            int lineGap = DpiHelper.Scale(scale, 4);

            _dividerYs.Clear();
            for (int i = 0; i < _rows.Count; i++)
            {
                SettingRowControls row = _rows[i];
                if (row.RightControl is ToggleSwitchControl)
                {
                    ((ToggleSwitchControl)row.RightControl).UpdateMetrics();
                }
                else if (row.RightControl is CapsuleButton)
                {
                    ((CapsuleButton)row.RightControl).UpdateAutoMetrics();
                }

                int rowTitleH = MeasureLineHeight("开机自启动", _itemTitleFont);
                int rowDescH = MeasureLineHeight("说明文字", _itemDescFont);
                int textStackH = rowTitleH + lineGap + rowDescH;
                int rowContentH = Math.Max(textStackH, row.RightControl.Height);
                int rowTop = cursorY + rowPadY;

                int rightX = pad + innerW - row.RightControl.Width;
                int rightY = rowTop + Math.Max(0, (rowContentH - row.RightControl.Height) / 2);
                row.RightControl.Location = new Point(rightX, rightY);

                int textW = Math.Max(120, rightX - DpiHelper.Scale(scale, 16) - pad);
                int textTop = rowTop + Math.Max(0, (rowContentH - textStackH) / 2);
                row.TitleLabel.SetBounds(pad, textTop, textW, rowTitleH);
                row.DescLabel.SetBounds(pad, textTop + rowTitleH + lineGap, textW, rowDescH);

                cursorY = rowTop + rowContentH + rowPadY;
                if (i < _rows.Count - 1)
                {
                    _dividerYs.Add(cursorY);
                    cursorY += 1;
                }
            }

            if (_statusLabel.Visible)
            {
                int statusH = MeasureLineHeight(_statusLabel.Text, _statusFont) + DpiHelper.Scale(scale, 6);
                _statusLabel.SetBounds(pad, cursorY + DpiHelper.Scale(scale, 4), innerW, statusH);
                cursorY += statusH + DpiHelper.Scale(scale, 8);
            }

            _closeButton.UpdateAutoMetrics();
            int closeTop = cursorY + DpiHelper.Scale(scale, 12);
            _closeButton.ApplyUnifiedSize(innerW, _closeButton.Height);
            _closeButton.SetBounds(pad, closeTop, innerW, _closeButton.Height);

            int cardHeight = _closeButton.Bottom + pad;
            ClientSize = new Size(cardWidth, cardHeight);
            Invalidate();
        }

        private void ShowInlineStatus(string message, bool isError)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                _statusLabel.Visible = false;
                LayoutContent();
                return;
            }

            _statusLabel.ForeColor = isError
                ? ColorHelper.ErrorColor
                : ColorHelper.SuccessColor;
            _statusLabel.Text = message;
            _statusLabel.Visible = true;
            LayoutContent();
        }

        private void OnAutoStartSwitchChanged(object sender, EventArgs e)
        {
            if (_updatingSwitches || _setAutoStartState == null)
            {
                return;
            }

            var sw = sender as ToggleSwitchControl;
            if (sw == null)
            {
                return;
            }

            SettingToggleResult result = _setAutoStartState(sw.Checked);
            _updatingSwitches = true;
            try
            {
                sw.Checked = result.EffectiveState;
            }
            finally
            {
                _updatingSwitches = false;
            }

            ShowInlineStatus(result.Message, !result.Success);
        }

        private void OnAutoCollectSwitchChanged(object sender, EventArgs e)
        {
            if (_updatingSwitches || _setAutoCollectState == null)
            {
                return;
            }

            var sw = sender as ToggleSwitchControl;
            if (sw == null)
            {
                return;
            }

            SettingToggleResult result = _setAutoCollectState(sw.Checked);
            _updatingSwitches = true;
            try
            {
                sw.Checked = result.EffectiveState;
            }
            finally
            {
                _updatingSwitches = false;
            }

            ShowInlineStatus(result.Message, !result.Success);
        }

        private void OnOpenLibraryClicked(object sender, EventArgs e)
        {
            try
            {
                if (_openLibraryFolderAction != null)
                {
                    _openLibraryFolderAction();
                    return;
                }

                if (string.IsNullOrWhiteSpace(_libraryRoot) || !Directory.Exists(_libraryRoot))
                {
                    ShowInlineStatus("课件库目录尚不存在：" + _libraryRoot, true);
                    return;
                }

                using (Process.Start(new ProcessStartInfo
                {
                    FileName = _libraryRoot,
                    UseShellExecute = true
                }))
                {
                }
            }
            catch (Exception ex)
            {
                ShowInlineStatus("打开课件库失败：" + ex.Message, true);
            }
        }

        internal static string BuildUndoRowDescription(string libraryRoot)
        {
            OperationLogEntry latest = OperationLogManager.TryPeekLatest(libraryRoot);
            if (latest == null)
            {
                return "暂无可撤销的最近归档记录";
            }

            string fileName = Path.GetFileName(latest.DestPath);
            int total = OperationLogManager.GetEntryCount(libraryRoot);
            return string.Format("最近：{0}（共 {1} 条可撤销）", fileName, total);
        }

        private string BuildUndoRowDescription()
        {
            return BuildUndoRowDescription(_libraryRoot);
        }

        private void OnUndoLatestClicked(object sender, EventArgs e)
        {
            try
            {
                UndoArchiveResult result = _undoLatestArchive != null
                    ? _undoLatestArchive()
                    : OperationLogManager.UndoLatestArchive(_libraryRoot);
                if (result == null)
                {
                    ShowInlineStatus("撤销操作未返回有效结果", true);
                    return;
                }

                ShowInlineStatus(result.Message, !result.Success);
                if (_undoRow != null)
                {
                    _undoRow.DescLabel.Text = BuildUndoRowDescription();
                }
            }
            catch (Exception ex)
            {
                ShowInlineStatus("撤销归档失败：" + ex.Message, true);
            }
        }

        private void OnCloseButtonClick(object sender, EventArgs e)
        {
            DialogResult = DialogResult.OK;
            Close();
        }

        private static int MeasureLineHeight(string sample, Font font)
        {
            return TextRenderer.MeasureText(
                string.IsNullOrEmpty(sample) ? " " : sample,
                font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height;
        }

        private sealed class SettingRowControls : IDisposable
        {
            public SettingRowControls(Label titleLabel, Label descLabel, Control rightControl)
            {
                TitleLabel = titleLabel;
                DescLabel = descLabel;
                RightControl = rightControl;
            }

            public Label TitleLabel { get; private set; }
            public Label DescLabel { get; private set; }
            public Control RightControl { get; private set; }

            public void Dispose()
            {
                TitleLabel.Dispose();
                DescLabel.Dispose();
                RightControl.Dispose();
            }
        }
    }

    internal sealed class SettingToggleResult
    {
        public bool Success { get; set; }
        public bool EffectiveState { get; set; }
        public string Message { get; set; }
    }
}
