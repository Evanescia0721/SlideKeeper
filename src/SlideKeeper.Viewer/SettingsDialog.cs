// 弹出设置面板（v1.5.3 暖纸课堂）：暖白纸面卡片 + 墨黑遮罩层、开机自启动/课件自动收集圆角矩形开关、墨黑「打开」按钮与陶土橙「完成」按钮
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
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
        private readonly Func<IList<string>, SettingSaveResult> _saveAutoArchiveFoldersAction;
        private readonly Func<string> _pickAutoArchiveFolderAction;
        private readonly Func<string, string> _validateFolderCandidateAction;
        private readonly Func<string, SettingSaveResult> _exportDiagnosticPackageAction;
        private readonly Func<string> _pickDiagnosticZipPathAction;
#if !SLIDEKEEPER_NOAI
        private readonly Func<AiCustomSettings> _getAiSettings;
        private readonly Action<AiCustomSettings> _saveAiSettings;
        private readonly Func<AiCustomSettings, SettingSaveResult> _saveAiSettingsWithResult;
#endif
        private SettingRowControls _undoRow;
        private CapsuleButton _tealSkinButton;
        private CapsuleButton _warmPaperSkinButton;
        private string _selectedSkinTheme;

        private readonly List<string> _autoArchiveFolders = new List<string>();
        private Label _autoArchiveTitleLabel;
        private Label _autoArchiveDescLabel;
        private CapsuleButton _addFolderButton;
        private CapsuleButton _removeFolderButton;
        private ListBox _folderListBox;
        private Label _folderEmptyLabel;
        private int _autoArchiveSectionTop;

        private Label _diagnosticTitleLabel;
        private Label _diagnosticDescLabel;
        private CapsuleButton _exportDiagnosticButton;
        private int _diagnosticSectionTop;

        private readonly Panel _contentPanel;
        private readonly Label _titleLabel;
        private readonly Label _statusLabel;
        private readonly CapsuleButton _closeButton;
        private readonly List<SettingRowControls> _rows = new List<SettingRowControls>();
        private readonly List<int> _dividerYs = new List<int>();

        private readonly Font _titleFont;
        private readonly Font _itemTitleFont;
        private readonly Font _itemDescFont;
        private readonly Font _folderListFont;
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
            : this(
                getAutoStartState,
                setAutoStartState,
                getAutoCollectState,
                setAutoCollectState,
                libraryRoot,
                openLibraryFolderAction,
                undoLatestArchive,
                currentSkinTheme,
                persistSkinThemeAction,
                null,
                null,
                null,
                null
#if !SLIDEKEEPER_NOAI
                ,
                getAiSettings,
                saveAiSettings
#endif
                )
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
            Action<string> persistSkinThemeAction,
            IList<string> initialAutoArchiveFolders,
            Func<IList<string>, SettingSaveResult> saveAutoArchiveFoldersAction,
            Func<string> pickAutoArchiveFolderAction = null,
            Func<string, string> validateFolderCandidateAction = null
#if !SLIDEKEEPER_NOAI
            ,
            Func<AiCustomSettings> getAiSettings = null,
            Action<AiCustomSettings> saveAiSettings = null,
            Func<AiCustomSettings, SettingSaveResult> saveAiSettingsWithResult = null
#endif
            ,
            Func<string, SettingSaveResult> exportDiagnosticPackageAction = null,
            Func<string> pickDiagnosticZipPathAction = null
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
            _saveAutoArchiveFoldersAction = saveAutoArchiveFoldersAction;
            _pickAutoArchiveFolderAction = pickAutoArchiveFolderAction;
            _validateFolderCandidateAction = validateFolderCandidateAction;
            _exportDiagnosticPackageAction = exportDiagnosticPackageAction;
            _pickDiagnosticZipPathAction = pickDiagnosticZipPathAction;
            _autoArchiveFolders.AddRange(AppConfig.NormalizeAutoArchiveFolders(initialAutoArchiveFolders));
#if !SLIDEKEEPER_NOAI
            _getAiSettings = getAiSettings;
            _saveAiSettings = saveAiSettings;
            _saveAiSettingsWithResult = saveAiSettingsWithResult;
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
            _folderListFont = FontManager.CreateFont(12.5F, FontStyle.Regular);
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

            _contentPanel = new Panel
            {
                AutoScroll = true,
                BackColor = ColorHelper.SurfaceBackground,
                ContextMenuStrip = null
            };
            _contentPanel.Paint += OnContentPanelPaint;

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
            Controls.Add(_contentPanel);
            Controls.Add(_statusLabel);
            Controls.Add(_closeButton);

            BuildSettingRows();
            BuildAutoArchiveSection();
            BuildDiagnosticSection();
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
        }

        private void OnContentPanelPaint(object sender, PaintEventArgs e)
        {
            if (e == null || _dividerYs.Count == 0)
            {
                return;
            }

            float scale = DpiHelper.GetScale(this);
            int padX = DpiHelper.Scale(scale, FontManager.ScaleLogical(26));
            int lineRight = Math.Max(padX + 10, _contentPanel.ClientSize.Width - padX);
            int scrollOffsetY = _contentPanel.AutoScrollPosition.Y;
            using (var divPen = new Pen(ColorHelper.BorderColor, Math.Max(1.0f, scale)))
            {
                for (int i = 0; i < _dividerYs.Count; i++)
                {
                    int y = _dividerYs[i] + scrollOffsetY;
                    e.Graphics.DrawLine(divPen, padX, y, lineRight, y);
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
                _contentPanel.Paint -= OnContentPanelPaint;

                if (_addFolderButton != null)
                {
                    _addFolderButton.Click -= OnAddAutoArchiveFolderClicked;
                    _addFolderButton.Dispose();
                }

                if (_removeFolderButton != null)
                {
                    _removeFolderButton.Click -= OnRemoveAutoArchiveFolderClicked;
                    _removeFolderButton.Dispose();
                }

                if (_folderListBox != null)
                {
                    _folderListBox.DrawItem -= OnDrawAutoArchiveFolderItem;
                    _folderListBox.SelectedIndexChanged -= OnAutoArchiveSelectionChanged;
                    _folderListBox.Dispose();
                }

                _folderEmptyLabel?.Dispose();
                _autoArchiveTitleLabel?.Dispose();
                _autoArchiveDescLabel?.Dispose();

                if (_exportDiagnosticButton != null)
                {
                    _exportDiagnosticButton.Click -= OnExportDiagnosticPackageClicked;
                    _exportDiagnosticButton.Dispose();
                }

                _diagnosticTitleLabel?.Dispose();
                _diagnosticDescLabel?.Dispose();

                for (int i = 0; i < _rows.Count; i++)
                {
                    _rows[i].Dispose();
                }

                _rows.Clear();
                _contentPanel.Dispose();
                _titleFont.Dispose();
                _itemTitleFont.Dispose();
                _itemDescFont.Dispose();
                _folderListFont.Dispose();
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

            AddActionRow(
                "收集记录",
                "查看本次运行的最近收集结果",
                "查看",
                OnCollectionRecordsClicked);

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
            if (_getAiSettings != null && (_saveAiSettings != null || _saveAiSettingsWithResult != null))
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

        private void OnCollectionRecordsClicked(object sender, EventArgs e)
        {
            using (var dialog = new CollectionRecordsDialog())
            {
                ShowModalWithBackdrop(this, dialog);
            }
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
            Func<AiCustomSettings, string> trySave = null;
            if (_saveAiSettingsWithResult != null)
            {
                trySave = candidate =>
                {
                    SettingSaveResult res = _saveAiSettingsWithResult(candidate);
                    return (res != null && !res.Success)
                        ? (string.IsNullOrWhiteSpace(res.Message) ? "保存 AI 设置失败，未写入明文文件。" : res.Message)
                        : null;
                };
            }

            using (var dialog = new AiSettingsDialog(current, showModeToggle, trySave))
            {
                if (ShowModalWithBackdrop(this, dialog) == DialogResult.OK && dialog.ResultSettings != null)
                {
                    if (trySave != null)
                    {
                        ShowInlineStatus("AI 模型设置已保存", false);
                    }
                    else if (_saveAiSettings != null)
                    {
                        try
                        {
                            _saveAiSettings(dialog.ResultSettings);
                            ShowInlineStatus("AI 模型设置已保存", false);
                        }
                        catch (Exception ex)
                        {
                            ShowInlineStatus("保存 AI 设置失败：" + ex.Message, true);
                        }
                    }
                }
            }
        }

        internal bool SaveAiSettingsForTest(AiCustomSettings candidate)
        {
            if (_saveAiSettingsWithResult != null)
            {
                SettingSaveResult res = _saveAiSettingsWithResult(candidate);
                if (res != null && !res.Success)
                {
                    ShowInlineStatus(
                        string.IsNullOrWhiteSpace(res.Message) ? "保存 AI 设置失败" : res.Message,
                        true);
                    return false;
                }

                ShowInlineStatus(
                    res != null && !string.IsNullOrWhiteSpace(res.Message) ? res.Message : "AI 模型设置已保存",
                    false);
                return true;
            }

            if (_saveAiSettings != null)
            {
                try
                {
                    _saveAiSettings(candidate);
                    ShowInlineStatus("AI 模型设置已保存", false);
                    return true;
                }
                catch (Exception ex)
                {
                    ShowInlineStatus("保存 AI 设置失败：" + ex.Message, true);
                    return false;
                }
            }

            return false;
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

        internal CapsuleButton AddAutoArchiveFolderButtonForTest => _addFolderButton;

        internal CapsuleButton RemoveAutoArchiveFolderButtonForTest => _removeFolderButton;

        internal ListBox AutoArchiveFolderListBoxForTest => _folderListBox;

        internal IReadOnlyList<string> AutoArchiveFoldersForTest => _autoArchiveFolders;

        internal int AutoArchiveSectionTopForTest => _autoArchiveSectionTop;

        internal bool AddAutoArchiveFolderForTest(string folderPath)
        {
            return TryAddAutoArchiveFolderPath(folderPath);
        }

        internal bool RemoveSelectedAutoArchiveFolderForTest()
        {
            return TryRemoveSelectedAutoArchiveFolder();
        }

        internal CapsuleButton ExportDiagnosticButtonForTest => _exportDiagnosticButton;

        internal int DiagnosticSectionTopForTest => _diagnosticSectionTop;

        internal string StatusMessageForTest => _statusLabel != null ? _statusLabel.Text : string.Empty;

        internal bool IsStatusErrorForTest =>
            _statusLabel != null
            && _statusLabel.Visible
            && _statusLabel.ForeColor == ColorHelper.ErrorColor;

        internal SettingSaveResult ExportDiagnosticPackageForTest(string zipPath)
        {
            return ExportDiagnosticPackage(zipPath);
        }

        private void BuildDiagnosticSection()
        {
            AppTheme theme = ThemeManager.Current;

            _diagnosticTitleLabel = new Label
            {
                AutoSize = false,
                UseMnemonic = false,
                BackColor = ColorHelper.SurfaceBackground,
                ForeColor = ColorHelper.PrimaryText,
                Font = _itemTitleFont,
                Text = "排障诊断",
                TextAlign = ContentAlignment.BottomLeft
            };

            _diagnosticDescLabel = new Label
            {
                AutoSize = false,
                UseMnemonic = false,
                BackColor = ColorHelper.SurfaceBackground,
                ForeColor = ColorHelper.MutedText,
                Font = _itemDescFont,
                Text = "导出脱敏日志、计数与环境摘要（不含密钥与课件）",
                TextAlign = ContentAlignment.TopLeft
            };

            _exportDiagnosticButton = CreateSecondaryActionButton("导出排障包", theme, fixedWidthLogical: 0);
            _exportDiagnosticButton.Click += OnExportDiagnosticPackageClicked;

            _contentPanel.Controls.Add(_diagnosticTitleLabel);
            _contentPanel.Controls.Add(_diagnosticDescLabel);
            _contentPanel.Controls.Add(_exportDiagnosticButton);
        }

        private void OnExportDiagnosticPackageClicked(object sender, EventArgs e)
        {
            try
            {
                string targetZipPath = null;
                if (_pickDiagnosticZipPathAction != null)
                {
                    targetZipPath = _pickDiagnosticZipPathAction();
                }
                else
                {
                    using (var sfd = new SaveFileDialog())
                    {
                        sfd.Title = "导出排障包";
                        sfd.Filter = "ZIP 压缩包 (*.zip)|*.zip";
                        sfd.DefaultExt = "zip";
                        sfd.AddExtension = true;
                        sfd.FileName = BuildDefaultDiagnosticZipFileName(DateTime.Now);
                        string desktop = SafeGetDesktopDirectory();
                        if (!string.IsNullOrWhiteSpace(desktop) && Directory.Exists(desktop))
                        {
                            sfd.InitialDirectory = desktop;
                        }

                        if (sfd.ShowDialog(this) == DialogResult.OK)
                        {
                            targetZipPath = sfd.FileName;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(targetZipPath))
                {
                    return;
                }

                ExportDiagnosticPackage(targetZipPath);
            }
            catch (Exception ex)
            {
                ShowInlineStatus("导出排障包失败：" + ex.Message, true);
            }
        }

        private SettingSaveResult ExportDiagnosticPackage(string targetZipPath)
        {
            SettingSaveResult result;
            if (_exportDiagnosticPackageAction != null)
            {
                result = _exportDiagnosticPackageAction(targetZipPath);
            }
            else
            {
                var request = new DiagnosticPackageRequest
                {
                    LibraryRoot = _libraryRoot,
                    AppVersion = typeof(SettingsDialog).Assembly.GetName().Version.ToString(),
                    SkinTheme = _selectedSkinTheme,
                    ViewerFontScale = FontManager.CurrentUiScaleName,
                    AiProviderType = ResolveDiagnosticAiProviderType()
                };
                DiagnosticExportResult exportResult = DiagnosticPackageExporter.Export(targetZipPath, request);
                result = new SettingSaveResult
                {
                    Success = exportResult != null && exportResult.Success,
                    Message = exportResult != null ? exportResult.Message : "导出排障包失败"
                };
            }

            if (result == null)
            {
                result = new SettingSaveResult
                {
                    Success = false,
                    Message = "导出排障包未返回结果"
                };
            }

            ShowInlineStatus(result.Message, !result.Success);
            return result;
        }

        private string ResolveDiagnosticAiProviderType()
        {
#if SLIDEKEEPER_NOAI
            return "无 AI (NoAI)";
#else
            AiCustomSettings aiSettings = null;
            try
            {
                if (_getAiSettings != null)
                {
                    aiSettings = _getAiSettings();
                }
                else if (!string.IsNullOrWhiteSpace(_libraryRoot))
                {
                    aiSettings = AiCustomSettingsStore.Load(ViewerConfigLoader.ResolveConfigDir(_libraryRoot));
                }
            }
            catch
            {
                aiSettings = null;
            }

            string presetId = aiSettings != null && !string.IsNullOrWhiteSpace(aiSettings.PresetId)
                ? aiSettings.PresetId.Trim().ToLowerInvariant()
                : AiProviderPresets.DeepSeekId;
            bool configured = aiSettings != null && aiSettings.IsConfigured;

#if SLIDEKEEPER_BYOK
            return string.Format(CultureInfo.InvariantCulture, "BYOK 直连 ({0}, 已配置={1})", presetId, configured);
#else
            if (aiSettings != null && aiSettings.UseCustom)
            {
                return string.Format(CultureInfo.InvariantCulture, "自定义直连 ({0}, 已配置={1})", presetId, configured);
            }

            return "内置中转 (Relay)";
#endif
#endif
        }

        private static string BuildDefaultDiagnosticZipFileName(DateTime now)
        {
            return "SlideKeeper-排障包-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip";
        }

        private static string SafeGetDesktopDirectory()
        {
            try
            {
                return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            }
            catch
            {
                return string.Empty;
            }
        }

        private void BuildAutoArchiveSection()
        {
            AppTheme theme = ThemeManager.Current;

            _autoArchiveTitleLabel = new Label
            {
                AutoSize = false,
                UseMnemonic = false,
                BackColor = ColorHelper.SurfaceBackground,
                ForeColor = ColorHelper.PrimaryText,
                Font = _itemTitleFont,
                Text = "投递目录",
                TextAlign = ContentAlignment.BottomLeft
            };

            _autoArchiveDescLabel = new Label
            {
                AutoSize = false,
                UseMnemonic = false,
                BackColor = ColorHelper.SurfaceBackground,
                ForeColor = ColorHelper.MutedText,
                Font = _itemDescFont,
                Text = "放入这些文件夹的课件将自动归档（仅收能识别学科的文件）",
                TextAlign = ContentAlignment.TopLeft
            };

            _addFolderButton = CreateSecondaryActionButton("添加", theme);
            _addFolderButton.Click += OnAddAutoArchiveFolderClicked;

            _removeFolderButton = CreateSecondaryActionButton("移除", theme);
            _removeFolderButton.Click += OnRemoveAutoArchiveFolderClicked;

            _folderListBox = new ListBox
            {
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = ColorHelper.PageBackground,
                ForeColor = ColorHelper.PrimaryText,
                Font = _folderListFont,
                DrawMode = DrawMode.OwnerDrawFixed,
                IntegralHeight = false,
                HorizontalScrollbar = false
            };
            _folderListBox.DrawItem += OnDrawAutoArchiveFolderItem;
            _folderListBox.SelectedIndexChanged += OnAutoArchiveSelectionChanged;

            _folderEmptyLabel = new Label
            {
                AutoSize = false,
                UseMnemonic = false,
                BackColor = ColorHelper.PageBackground,
                ForeColor = ColorHelper.MutedText,
                Font = _itemDescFont,
                Text = "尚未添加投递目录，点击右上「添加」选择文件夹",
                TextAlign = ContentAlignment.MiddleCenter
            };

            _contentPanel.Controls.Add(_autoArchiveTitleLabel);
            _contentPanel.Controls.Add(_autoArchiveDescLabel);
            _contentPanel.Controls.Add(_addFolderButton);
            _contentPanel.Controls.Add(_removeFolderButton);
            _contentPanel.Controls.Add(_folderListBox);
            _contentPanel.Controls.Add(_folderEmptyLabel);
            _folderEmptyLabel.BringToFront();

            RefreshAutoArchiveListUi();
        }

        private CapsuleButton CreateSecondaryActionButton(string actionText, AppTheme theme, int fixedWidthLogical = 92)
        {
            return new CapsuleButton
            {
                Text = actionText,
                IsPill = theme.UsePillGeometry,
                CornerRadiusLogical = theme.RowButtonCornerRadiusLogical,
                MinHeightLogical = 46,
                FixedWidthLogical = fixedWidthLogical,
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
        }

        private void RefreshAutoArchiveListUi(int preferredIndex = -1)
        {
            if (_folderListBox == null)
            {
                return;
            }

            _folderListBox.BeginUpdate();
            try
            {
                _folderListBox.Items.Clear();
                for (int i = 0; i < _autoArchiveFolders.Count; i++)
                {
                    _folderListBox.Items.Add(_autoArchiveFolders[i]);
                }

                if (_autoArchiveFolders.Count > 0 && preferredIndex >= 0)
                {
                    _folderListBox.SelectedIndex = Math.Min(preferredIndex, _autoArchiveFolders.Count - 1);
                }
            }
            finally
            {
                _folderListBox.EndUpdate();
            }

            if (_folderEmptyLabel != null)
            {
                _folderEmptyLabel.Visible = _autoArchiveFolders.Count == 0;
                if (_folderEmptyLabel.Visible)
                {
                    _folderEmptyLabel.BringToFront();
                }
            }

            SyncRemoveFolderButtonState();
        }

        private void SyncRemoveFolderButtonState()
        {
            if (_removeFolderButton == null || _folderListBox == null)
            {
                return;
            }

            bool hasSelection = _folderListBox.SelectedIndex >= 0
                && _folderListBox.SelectedIndex < _autoArchiveFolders.Count;
            _removeFolderButton.Enabled = hasSelection;

            AppTheme theme = ThemeManager.Current;
            if (hasSelection)
            {
                _removeFolderButton.UnselectedBackColor = theme.RowSecondaryButtonFill;
                _removeFolderButton.UnselectedHoverBackColor = theme.RowSecondaryButtonHoverFill;
                _removeFolderButton.UnselectedBorderColor = theme.RowSecondaryButtonBorder;
                _removeFolderButton.UnselectedHoverBorderColor = theme.RowSecondaryButtonHoverBorder;
                _removeFolderButton.UnselectedForeColor = theme.RowSecondaryButtonText;
                _removeFolderButton.UnselectedHoverForeColor = theme.RowSecondaryButtonHoverText;
            }
            else
            {
                _removeFolderButton.UnselectedBackColor = ColorHelper.PageBackground;
                _removeFolderButton.UnselectedHoverBackColor = ColorHelper.PageBackground;
                _removeFolderButton.UnselectedBorderColor = ColorHelper.BorderColor;
                _removeFolderButton.UnselectedHoverBorderColor = ColorHelper.BorderColor;
                _removeFolderButton.UnselectedForeColor = ColorHelper.MutedText;
                _removeFolderButton.UnselectedHoverForeColor = ColorHelper.MutedText;
            }

            _removeFolderButton.Invalidate();
        }

        private void OnAutoArchiveSelectionChanged(object sender, EventArgs e)
        {
            SyncRemoveFolderButtonState();
        }

        private void OnAddAutoArchiveFolderClicked(object sender, EventArgs e)
        {
            try
            {
                string selectedPath = null;
                if (_pickAutoArchiveFolderAction != null)
                {
                    selectedPath = _pickAutoArchiveFolderAction();
                }
                else
                {
                    using (var picker = new FolderBrowserDialog())
                    {
                        picker.Description = "选择要自动归档的投递文件夹";
                        picker.ShowNewFolderButton = true;
                        if (picker.ShowDialog(this) == DialogResult.OK)
                        {
                            selectedPath = picker.SelectedPath;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(selectedPath))
                {
                    return;
                }

                TryAddAutoArchiveFolderPath(selectedPath);
            }
            catch (Exception ex)
            {
                ShowInlineStatus("选择投递目录失败：" + ex.Message, true);
            }
        }

        private bool TryAddAutoArchiveFolderPath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return false;
            }

            string normalized = AutoArchiveExclusionHelper.NormalizeDirectoryPath(rawPath);
            if (string.IsNullOrEmpty(normalized) || !Directory.Exists(normalized))
            {
                ShowInlineStatus("所选文件夹不存在或不可访问", true);
                return false;
            }

            string excludeReason = ValidateAutoArchiveFolderCandidate(normalized);
            if (!string.IsNullOrEmpty(excludeReason))
            {
                ShowInlineStatus(excludeReason, true);
                return false;
            }

            for (int i = 0; i < _autoArchiveFolders.Count; i++)
            {
                if (string.Equals(_autoArchiveFolders[i], normalized, StringComparison.OrdinalIgnoreCase))
                {
                    RefreshAutoArchiveListUi(i);
                    ShowInlineStatus("该目录已在投递列表中", false);
                    return false;
                }
            }

            var nextList = new List<string>(_autoArchiveFolders);
            nextList.Add(normalized);
            if (!PersistAutoArchiveFolders(nextList))
            {
                return false;
            }

            _autoArchiveFolders.Clear();
            _autoArchiveFolders.AddRange(nextList);
            RefreshAutoArchiveListUi(_autoArchiveFolders.Count - 1);
            ShowInlineStatus("已添加投递目录：" + normalized, false);
            return true;
        }

        private void OnRemoveAutoArchiveFolderClicked(object sender, EventArgs e)
        {
            TryRemoveSelectedAutoArchiveFolder();
        }

        private bool TryRemoveSelectedAutoArchiveFolder()
        {
            if (_folderListBox == null)
            {
                return false;
            }

            int idx = _folderListBox.SelectedIndex;
            if (idx < 0 || idx >= _autoArchiveFolders.Count)
            {
                ShowInlineStatus("请先在列表中选中要移除的投递目录", true);
                return false;
            }

            string removed = _autoArchiveFolders[idx];
            var nextList = new List<string>(_autoArchiveFolders);
            nextList.RemoveAt(idx);
            if (!PersistAutoArchiveFolders(nextList))
            {
                return false;
            }

            _autoArchiveFolders.Clear();
            _autoArchiveFolders.AddRange(nextList);
            int nextSelection = _autoArchiveFolders.Count > 0 ? Math.Min(idx, _autoArchiveFolders.Count - 1) : -1;
            RefreshAutoArchiveListUi(nextSelection);
            ShowInlineStatus("已移除投递目录：" + removed, false);
            return true;
        }

        private string ValidateAutoArchiveFolderCandidate(string normalizedPath)
        {
            if (_validateFolderCandidateAction != null)
            {
                string customReason = _validateFolderCandidateAction(normalizedPath);
                if (!string.IsNullOrEmpty(customReason))
                {
                    return customReason;
                }
            }

            List<string> defaultExcluded = AutoArchiveExclusionHelper.BuildAutoArchiveExcludedSubtrees(
                _libraryRoot,
                AppDomain.CurrentDomain.BaseDirectory,
                null,
                null);
            string reason;
            return AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(normalizedPath, defaultExcluded, out reason)
                ? reason
                : string.Empty;
        }

        private bool PersistAutoArchiveFolders(IList<string> nextFolders)
        {
            if (_saveAutoArchiveFoldersAction == null)
            {
                return true;
            }

            SettingSaveResult result = _saveAutoArchiveFoldersAction(nextFolders);
            if (result != null && !result.Success)
            {
                ShowInlineStatus(
                    string.IsNullOrWhiteSpace(result.Message) ? "保存投递目录失败" : result.Message,
                    true);
                return false;
            }

            return true;
        }

        private void OnDrawAutoArchiveFolderItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _autoArchiveFolders.Count)
            {
                return;
            }

            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color bg = selected ? ColorHelper.AccentClayLight : ColorHelper.PageBackground;
            Color fg = ColorHelper.PrimaryText;
            using (var bgBrush = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(bgBrush, e.Bounds);
            }

            float scale = DpiHelper.GetScale(this);
            if (selected)
            {
                int barW = Math.Max(3, DpiHelper.Scale(scale, 4));
                using (var accentBrush = new SolidBrush(ColorHelper.AccentClay))
                {
                    e.Graphics.FillRectangle(accentBrush, e.Bounds.Left, e.Bounds.Top, barW, e.Bounds.Height);
                }
            }

            using (var divPen = new Pen(ColorHelper.BorderColor, 1f))
            {
                e.Graphics.DrawLine(divPen, e.Bounds.Left + 6, e.Bounds.Bottom - 1, e.Bounds.Right - 6, e.Bounds.Bottom - 1);
            }

            int padX = DpiHelper.Scale(scale, 12);
            var textRect = new Rectangle(
                e.Bounds.Left + padX,
                e.Bounds.Top,
                Math.Max(40, e.Bounds.Width - padX * 2),
                e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                _autoArchiveFolders[e.Index] ?? string.Empty,
                _folderListFont,
                textRect,
                fg,
                TextFormatFlags.Left
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.PathEllipsis
                | TextFormatFlags.SingleLine
                | TextFormatFlags.NoPrefix
                | TextFormatFlags.NoPadding);
        }

        private SettingRowControls AddActionRowAndReturn(string title, string desc, string actionText, EventHandler handler)
        {
            AppTheme theme = ThemeManager.Current;
            CapsuleButton actionBtn = CreateSecondaryActionButton(actionText, theme);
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

            _contentPanel.Controls.Add(titleLbl);
            _contentPanel.Controls.Add(descLbl);
            _contentPanel.Controls.Add(rightControl);

            return new SettingRowControls(titleLbl, descLbl, rightControl);
        }

        private void LayoutContent()
        {
            float scale = DpiHelper.GetScale(this);
            int pad = DpiHelper.Scale(scale, FontManager.ScaleLogical(26));
            int cardWidth = DpiHelper.Scale(scale, FontManager.ScaleLogical(580));
            int outerInnerW = cardWidth - pad * 2;

            int titleH = MeasureLineHeight("设置", _titleFont);
            _titleLabel.SetBounds(pad, pad, outerInnerW, titleH);

            int contentTop = pad + titleH + DpiHelper.Scale(scale, FontManager.ScaleLogical(10));

            int statusBlockH = 0;
            if (_statusLabel.Visible)
            {
                int statusH = MeasureLineHeight(_statusLabel.Text, _statusFont) + DpiHelper.Scale(scale, 6);
                statusBlockH = statusH + DpiHelper.Scale(scale, 10);
            }

            _closeButton.UpdateAutoMetrics();
            int closeTopGap = DpiHelper.Scale(scale, 10);
            int bottomFixedH = statusBlockH + closeTopGap + _closeButton.Height + pad;

            int idealContentH = LayoutContentPanelChildren(scale, pad, outerInnerW);
            int maxClientH = ResolveMaxDialogHeight(scale);
            int maxContentH = Math.Max(DpiHelper.Scale(scale, 240), maxClientH - contentTop - bottomFixedH);

            bool needsScroll = idealContentH > maxContentH;
            int contentPanelH = needsScroll ? maxContentH : idealContentH;
            if (needsScroll)
            {
                int scrollBarReserve = SystemInformation.VerticalScrollBarWidth + DpiHelper.Scale(scale, 6);
                int scrollInnerW = Math.Max(DpiHelper.Scale(scale, 260), outerInnerW - scrollBarReserve);
                idealContentH = LayoutContentPanelChildren(scale, pad, scrollInnerW);
                _contentPanel.AutoScrollMinSize = new Size(0, idealContentH);
            }
            else
            {
                _contentPanel.AutoScrollMinSize = Size.Empty;
            }

            _contentPanel.SetBounds(0, contentTop, cardWidth, contentPanelH);

            int bottomCursorY = contentTop + contentPanelH;
            if (_statusLabel.Visible)
            {
                int statusH = MeasureLineHeight(_statusLabel.Text, _statusFont) + DpiHelper.Scale(scale, 6);
                _statusLabel.SetBounds(pad, bottomCursorY + DpiHelper.Scale(scale, 4), outerInnerW, statusH);
                bottomCursorY += statusH + DpiHelper.Scale(scale, 10);
            }

            int closeTop = bottomCursorY + closeTopGap;
            _closeButton.ApplyUnifiedSize(outerInnerW, _closeButton.Height);
            _closeButton.SetBounds(pad, closeTop, outerInnerW, _closeButton.Height);

            int cardHeight = _closeButton.Bottom + pad;
            ClientSize = new Size(cardWidth, cardHeight);
            Invalidate();
            _contentPanel.Invalidate();
        }

        private int LayoutContentPanelChildren(float scale, int padX, int innerW)
        {
            int cursorY = 0;
            int rowPadY = DpiHelper.Scale(scale, FontManager.ScaleLogical(13));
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

                int rightX = padX + innerW - row.RightControl.Width;
                int rightY = rowTop + Math.Max(0, (rowContentH - row.RightControl.Height) / 2);
                row.RightControl.Location = new Point(rightX, rightY);

                int textW = Math.Max(120, rightX - DpiHelper.Scale(scale, 16) - padX);
                int textTop = rowTop + Math.Max(0, (rowContentH - textStackH) / 2);
                row.TitleLabel.SetBounds(padX, textTop, textW, rowTitleH);
                row.DescLabel.SetBounds(padX, textTop + rowTitleH + lineGap, textW, rowDescH);

                cursorY = rowTop + rowContentH + rowPadY;
                _dividerYs.Add(cursorY);
                cursorY += 1;
            }

            if (_autoArchiveTitleLabel != null && _folderListBox != null)
            {
                _autoArchiveSectionTop = cursorY + rowPadY;
                _addFolderButton.UpdateAutoMetrics();
                _removeFolderButton.UpdateAutoMetrics();

                int btnGap = DpiHelper.Scale(scale, 8);
                int buttonsTotalW = _addFolderButton.Width + btnGap + _removeFolderButton.Width;
                int btnH = Math.Max(_addFolderButton.Height, _removeFolderButton.Height);

                int leftTextW = Math.Max(140, innerW - buttonsTotalW - DpiHelper.Scale(scale, 12));
                int secTitleH = MeasureLineHeight("投递目录", _itemTitleFont);
                int secDescH = MeasureWrappedHeight(_autoArchiveDescLabel.Text, _itemDescFont, leftTextW);
                int headerTextStackH = secTitleH + lineGap + secDescH;
                int headerH = Math.Max(headerTextStackH, btnH);

                int headerTextTop = _autoArchiveSectionTop + Math.Max(0, (headerH - headerTextStackH) / 2);
                _autoArchiveTitleLabel.SetBounds(padX, headerTextTop, leftTextW, secTitleH);
                _autoArchiveDescLabel.SetBounds(padX, headerTextTop + secTitleH + lineGap, leftTextW, secDescH);

                int btnTop = _autoArchiveSectionTop + Math.Max(0, (headerH - btnH) / 2);
                int removeX = padX + innerW - _removeFolderButton.Width;
                int addX = removeX - btnGap - _addFolderButton.Width;
                _addFolderButton.Location = new Point(addX, btnTop);
                _removeFolderButton.Location = new Point(removeX, btnTop);

                int listTop = _autoArchiveSectionTop + headerH + DpiHelper.Scale(scale, 10);
                int itemH = DpiHelper.Scale(scale, FontManager.ScaleLogical(34));
                int listH = itemH * 3 + DpiHelper.Scale(scale, 4);
                _folderListBox.ItemHeight = itemH;
                _folderListBox.SetBounds(padX, listTop, innerW, listH);

                if (_folderEmptyLabel != null)
                {
                    int inset = DpiHelper.Scale(scale, 2);
                    _folderEmptyLabel.SetBounds(
                        padX + inset,
                        listTop + inset,
                        Math.Max(40, innerW - inset * 2),
                        Math.Max(20, listH - inset * 2));
                }

                cursorY = listTop + listH + DpiHelper.Scale(scale, 8);
            }

            if (_diagnosticTitleLabel != null && _exportDiagnosticButton != null)
            {
                cursorY += DpiHelper.Scale(scale, 6);
                _dividerYs.Add(cursorY);
                cursorY += 1;

                _diagnosticSectionTop = cursorY + rowPadY;
                _exportDiagnosticButton.UpdateAutoMetrics();

                int rightX = padX + innerW - _exportDiagnosticButton.Width;
                int textW = Math.Max(120, rightX - DpiHelper.Scale(scale, 16) - padX);
                int secTitleH = MeasureLineHeight("排障诊断", _itemTitleFont);
                int secDescH = MeasureWrappedHeight(_diagnosticDescLabel.Text, _itemDescFont, textW);
                int textStackH = secTitleH + lineGap + secDescH;
                int rowContentH = Math.Max(textStackH, _exportDiagnosticButton.Height);

                int rightY = _diagnosticSectionTop + Math.Max(0, (rowContentH - _exportDiagnosticButton.Height) / 2);
                _exportDiagnosticButton.Location = new Point(rightX, rightY);

                int textTop = _diagnosticSectionTop + Math.Max(0, (rowContentH - textStackH) / 2);
                _diagnosticTitleLabel.SetBounds(padX, textTop, textW, secTitleH);
                _diagnosticDescLabel.SetBounds(padX, textTop + secTitleH + lineGap, textW, secDescH);

                cursorY = _diagnosticSectionTop + rowContentH + rowPadY;
            }

            return cursorY;
        }

        private int ResolveMaxDialogHeight(float scale)
        {
            try
            {
                Screen targetScreen = Owner != null && !Owner.IsDisposed
                    ? Screen.FromControl(Owner)
                    : Screen.FromPoint(Cursor.Position);
                if (targetScreen != null && targetScreen.WorkingArea.Height > 0)
                {
                    return Math.Max(
                        DpiHelper.Scale(scale, 480),
                        targetScreen.WorkingArea.Height - DpiHelper.Scale(scale, 40));
                }
            }
            catch
            {
            }

            return DpiHelper.Scale(scale, 900);
        }

        private static int MeasureWrappedHeight(string text, Font font, int maxWidth)
        {
            Size measured = TextRenderer.MeasureText(
                string.IsNullOrEmpty(text) ? " " : text,
                font,
                new Size(Math.Max(40, maxWidth), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            return Math.Max(MeasureLineHeight("说明", font), measured.Height);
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

            int total = OperationLogManager.GetEntryCount(libraryRoot);
            if (string.Equals(latest.Action, OperationLogEntry.ActionDedupeRecycle, StringComparison.OrdinalIgnoreCase))
            {
                string origName = Path.GetFileName(latest.SourcePath);
                if (latest.IsExpired)
                {
                    return string.Format("最近：{0}（判重回收已过期，共 {1} 条）", origName, total);
                }

                return string.Format("最近：{0}（判重回收，共 {1} 条可撤销）", origName, total);
            }

            string fileName = Path.GetFileName(latest.DestPath);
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

    internal sealed class SettingSaveResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
    }
}
