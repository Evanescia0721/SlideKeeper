// 晚修大屏触控查看器主窗体（v1.5.3 暖纸课堂换皮）：沿用 v1.5.2 左侧边栏 + 主区 + 底部全宽搜索栏骨架，应用暖纸面/墨黑白字/陶土橙/全面圆角矩形/衬线字体分工
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    internal sealed class MainForm : Form
    {
        internal const int OuterPaddingXLogical = 36;
        private const int SuccessBannerDurationMs = 5000;
        private const int ErrorBannerDurationMs = 8000;
        internal const int WmDpiChanged = 0x02E0;

        private readonly string _libraryRootOverride;

        private readonly SidebarPanel _sidebarPanel;
        private readonly Panel _mainWorkspacePanel;
        private readonly MainTopStripPanel _topStrip;
        private readonly DriveSweepBannerPanel _driveSweepBanner;
        private readonly RoundedBannerPanel _bannerPanel;
        private readonly Label _bannerLabel;
        private readonly FilterStripPanel _filterStrip;
        private readonly VirtualSlideListPanel _virtualListPanel;
        private readonly BatchActionBarPanel _batchActionBar;
        #if !SLIDEKEEPER_NOAI
        private readonly AiSelectionBarPanel _aiSelectionBar;
        #endif
        private readonly BottomActionBarPanel _bottomActionBar;
        #if !SLIDEKEEPER_NOAI
        private readonly AiAnswerPanel _aiAnswerPanel;
        private readonly AiOutsideClickFilter _outsideClickFilter;
        #endif
        private readonly LibraryWatcher _libraryWatcher;
        private readonly DriveSweepConfirmationRunner _driveSweepConfirmRunner;
        private readonly System.Windows.Forms.Timer _bannerTimer;
        private readonly System.Windows.Forms.Timer _searchDebounceTimer;
        private readonly System.Windows.Forms.Timer _collectionStatusTimer;

        private readonly Action _relayoutOnDpiChanged;

        private Font _bannerFont;

        private AppConfig _appConfig = new AppConfig();
        private RulesConfig _rulesConfig = new RulesConfig();
        private string _effectiveLibraryRoot = string.Empty;
        private List<SlideItem> _allSlides = new List<SlideItem>();
        private List<SlideItem> _currentFilteredSlides = new List<SlideItem>();
        private readonly HashSet<string> _selectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string _activeSlidePath = string.Empty;
#if !SLIDEKEEPER_NOAI
        private bool _outsideFilterAttached;
#endif

        private string _selectedSubject = SlideQueryHelper.AllSubjectsLabel;
        private bool _todayNewSelected;
        private TimeRangeFilter _selectedRange = TimeRangeFilter.Last3Days;
        private bool _answerOnly;
        private bool _multiSelectMode;
        private string _searchKeyword = string.Empty;
        private bool _loadedOnce;
        private bool _hideOnUserClose;
        private bool _forceClosing;
        private int _reconcileGeneration;
        private MainFormViewState _pendingViewState;

        public MainForm()
            : this(null)
        {
        }

        public MainForm(string libraryRootOverride)
        {
            _libraryRootOverride = libraryRootOverride;
            _relayoutOnDpiChanged = HandleDpiChangedRelayout;

            try
            {
                ViewerConfiguration preloaded = ViewerConfigLoader.Load(libraryRootOverride);
                if (preloaded != null)
                {
                    if (!string.IsNullOrWhiteSpace(preloaded.EffectiveLibraryRoot))
                    {
                        _effectiveLibraryRoot = preloaded.EffectiveLibraryRoot.Trim();
                    }

                    if (preloaded.AppConfig != null)
                    {
                        ThemeManager.ApplyTheme(preloaded.AppConfig.SkinTheme);
                        FontManager.SetUiScale(preloaded.AppConfig.ViewerFontScale);
                    }
                }
            }
            catch
            {
                ThemeManager.ApplyTheme(AppConfig.DefaultSkinTheme);
            }

            AutoScaleMode = AutoScaleMode.Dpi;
            WindowState = FormWindowState.Maximized;
            MinimumSize = new Size(840, 600);
            Text = SlideDisplayHelper.HeaderBrandTitle;
            BackColor = ColorHelper.PageBackground;
            ForeColor = ColorHelper.PrimaryText;
            KeyPreview = true;
            ContextMenuStrip = null;

            _bannerFont = FontManager.CreateFont(16F, FontStyle.Bold);

            _sidebarPanel = new SidebarPanel
            {
                SelectedSubject = _selectedSubject,
                IsTodayNewSelected = _todayNewSelected
            };
            _sidebarPanel.SubjectSelected += OnSubjectSelected;
            _sidebarPanel.TodayNewSelected += OnTodayNewSelected;
            _sidebarPanel.SettingsClicked += OnSettingsButtonClicked;
            _sidebarPanel.ManualClicked += OnManualButtonClicked;
            _sidebarPanel.FontScaleToggleClicked += OnFontScaleToggleClicked;

            _topStrip = new MainTopStripPanel
            {
                ViewTitle = _selectedSubject
            };

            _driveSweepBanner = new DriveSweepBannerPanel();
            _driveSweepBanner.ReviewClicked += OnDriveSweepBannerReviewClicked;

            _bannerLabel = new Label
            {
                Dock = DockStyle.Fill,
                Font = _bannerFont,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                AutoEllipsis = true,
                Cursor = Cursors.Hand
            };
            _bannerLabel.Click += OnBannerClicked;

            _bannerPanel = new RoundedBannerPanel
            {
                Dock = DockStyle.Top,
                Visible = false,
                BackColor = ColorHelper.PageBackground,
                Cursor = Cursors.Hand
            };
            _bannerPanel.Click += OnBannerClicked;
            _bannerPanel.Controls.Add(_bannerLabel);

            _filterStrip = new FilterStripPanel
            {
                SelectedRange = _selectedRange,
                AnswerOnly = _answerOnly
            };
            _filterStrip.TimeRangeSelected += OnTimeRangeSelected;
            _filterStrip.AnswerOnlyChanged += OnAnswerOnlyChanged;
            _filterStrip.MultiSelectChanged += OnMultiSelectChanged;

            _virtualListPanel = new VirtualSlideListPanel();
            _virtualListPanel.SlideClicked += OnRowSlideClicked;
            _virtualListPanel.EditClicked += OnRowEditClicked;
            _virtualListPanel.ReclassifyClicked += OnRowReclassifyClicked;
            #if !SLIDEKEEPER_NOAI
            _virtualListPanel.AiAnswerClicked += OnRowAiAnswerClicked;
            #endif
            _virtualListPanel.SelectionToggled += OnRowSelectionToggled;

            _batchActionBar = new BatchActionBarPanel
            {
                Visible = false
            };
            _batchActionBar.BatchReclassifyClicked += OnBatchReclassifyClicked;
            _batchActionBar.BatchLaunchClicked += OnBatchLaunchClicked;
            _batchActionBar.CancelMultiSelectClicked += OnCancelMultiSelectClicked;

            #if !SLIDEKEEPER_NOAI
            _aiSelectionBar = new AiSelectionBarPanel
            {
                Visible = false
            };
            _aiSelectionBar.AiAnswerRequested += OnAiSelectionBarAnswerClicked;
            _aiSelectionBar.PickPageRequested += OnPickPageRequested;
            #endif

            _bottomActionBar = new BottomActionBarPanel();
            _bottomActionBar.SearchTextChanged += OnSearchBoxTextChanged;
            _bottomActionBar.TodayNewClicked += OnTodayNewSelected;
            _bottomActionBar.CollectionRecordsClicked += OnCollectionRecordsClicked;

            #if !SLIDEKEEPER_NOAI
            _aiAnswerPanel = new AiAnswerPanel(ResolveAiConfigDir);
            _aiAnswerPanel.PanelCollapsed += OnAiPanelCollapsed;
            _aiAnswerPanel.PanelStateChanged += OnAiPanelStateChanged;
            _outsideClickFilter = new AiOutsideClickFilter(this, _aiAnswerPanel, CollapseAiPanel);
            #endif

            _libraryWatcher = new LibraryWatcher();
            _libraryWatcher.ChangesDetected += OnLibraryWatcherChangesDetected;
            _driveSweepConfirmRunner = new DriveSweepConfirmationRunner();

            _mainWorkspacePanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ColorHelper.PageBackground,
                ContextMenuStrip = null
            };
            _mainWorkspacePanel.Controls.Add(_virtualListPanel);
            _mainWorkspacePanel.Controls.Add(_batchActionBar);
            #if !SLIDEKEEPER_NOAI
            _mainWorkspacePanel.Controls.Add(_aiSelectionBar);
            #endif
            _mainWorkspacePanel.Controls.Add(_bottomActionBar);
            _mainWorkspacePanel.Controls.Add(_filterStrip);
            _mainWorkspacePanel.Controls.Add(_bannerPanel);
            _mainWorkspacePanel.Controls.Add(_driveSweepBanner);
            _mainWorkspacePanel.Controls.Add(_topStrip);

            _bannerTimer = new System.Windows.Forms.Timer();
            _bannerTimer.Tick += OnBannerTimerTick;

            _searchDebounceTimer = new System.Windows.Forms.Timer
            {
                Interval = VirtualListLayoutHelper.SearchDebounceIntervalMs
            };
            _searchDebounceTimer.Tick += OnSearchDebounceTimerTick;

            _collectionStatusTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            _collectionStatusTimer.Tick += OnCollectionStatusTimerTick;

            Controls.Add(_mainWorkspacePanel);
            Controls.Add(_sidebarPanel);
            #if !SLIDEKEEPER_NOAI
            Controls.Add(_aiAnswerPanel);
            #endif
#if !SLIDEKEEPER_NOAI
            _aiAnswerPanel.BringToFront();
#endif

            ApplyTopMetrics();
        }

        public bool HideOnUserClose
        {
            get { return _hideOnUserClose; }
            set { _hideOnUserClose = value; }
        }

        public Func<bool> AutoCollectGetter { get; set; }

        public Func<bool, bool> AutoCollectSetter { get; set; }

        public Action OpenLibraryFolderRequested { get; set; }

        public Action RefreshRequested { get; set; }

        public Action DriveSweepConfirmedCallback { get; set; }

        public Action<List<string>> AutoArchiveFoldersChangedCallback { get; set; }

        public event Action<string> ThemeSwitchRequested;

        internal DriveSweepBannerPanel DriveSweepBannerForTest => _driveSweepBanner;
        internal DriveSweepConfirmationRunner DriveSweepConfirmRunnerForTest => _driveSweepConfirmRunner;
        internal SidebarPanel SidebarForTest => _sidebarPanel;
        internal BottomActionBarPanel BottomActionBarForTest => _bottomActionBar;
        #if !SLIDEKEEPER_NOAI
        internal AiSelectionBarPanel AiSelectionBarForTest => _aiSelectionBar;
        internal AiAnswerPanel AiAnswerPanelForTest => _aiAnswerPanel;
        #endif
        internal VirtualSlideListPanel VirtualListForTest => _virtualListPanel;
        internal string ActiveSlidePathForTest => _activeSlidePath;
        internal bool IsBannerVisibleForTest => _bannerPanel.Visible;
        internal string BannerTextForTest => _bannerLabel.Text;

        internal void SetActiveSlideForTest(SlideItem item)
        {
            SetActiveSlide(item);
        }

        internal void RefreshThemeForTest()
        {
            BackColor = ColorHelper.PageBackground;
            ForeColor = ColorHelper.PrimaryText;
            _mainWorkspacePanel.BackColor = ColorHelper.PageBackground;
            _virtualListPanel.RefreshTheme();
#if !SLIDEKEEPER_NOAI
            _aiSelectionBar.RefreshTheme();
            _aiAnswerPanel.RefreshTheme();
#endif
            Invalidate(true);
        }

        public MainFormViewState ExportViewStateSnapshot()
        {
            return new MainFormViewState
            {
                SelectedSubject = _selectedSubject,
                TodayNewSelected = _todayNewSelected,
                SelectedRange = _selectedRange,
                AnswerOnly = _answerOnly,
                SearchKeyword = _searchKeyword,
                MultiSelectMode = _multiSelectMode,
                SelectedPaths = new List<string>(_selectedPaths),
                ScrollOffsetY = _virtualListPanel.ScrollOffsetY,
                ActiveSlidePath = _activeSlidePath,
                #if !SLIDEKEEPER_NOAI
                AiPanelSnapshot = _aiAnswerPanel.ExportSnapshot()
                #endif
            };
        }

        public void RestoreViewStateSnapshot(MainFormViewState snapshot)
        {
            if (snapshot == null)
            {
                return;
            }

            _pendingViewState = snapshot.Clone();
            ApplySnapshotFields(snapshot);

            if (_loadedOnce)
            {
                ApplyFilterAndRender(false);
                _virtualListPanel.ScrollOffsetY = Math.Max(0, snapshot.ScrollOffsetY);
                #if !SLIDEKEEPER_NOAI
                PositionAiAnswerPanel();
                SyncAiMessageFilter();
                #endif
                _pendingViewState = null;
            }
        }

        private void ApplySnapshotFields(MainFormViewState snapshot)
        {
            _searchDebounceTimer.Stop();
            _todayNewSelected = snapshot.TodayNewSelected;
            _selectedSubject = string.IsNullOrWhiteSpace(snapshot.SelectedSubject)
                ? SlideQueryHelper.AllSubjectsLabel
                : snapshot.SelectedSubject;
            _selectedRange = snapshot.SelectedRange;
            _answerOnly = snapshot.AnswerOnly;
            _searchKeyword = snapshot.SearchKeyword ?? string.Empty;
            _multiSelectMode = snapshot.MultiSelectMode;
            _activeSlidePath = snapshot.ActiveSlidePath ?? string.Empty;
            _selectedPaths.Clear();
            if (_multiSelectMode && snapshot.SelectedPaths != null)
            {
                for (int i = 0; i < snapshot.SelectedPaths.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(snapshot.SelectedPaths[i]))
                    {
                        _selectedPaths.Add(snapshot.SelectedPaths[i]);
                    }
                }
            }

            _sidebarPanel.SelectedSubject = _selectedSubject;
            _sidebarPanel.IsTodayNewSelected = _todayNewSelected;
            _filterStrip.SelectedRange = _selectedRange;
            _filterStrip.AnswerOnly = _answerOnly;
            _filterStrip.MultiSelectMode = _multiSelectMode;
            _batchActionBar.SelectedCount = _selectedPaths.Count;
            _batchActionBar.Visible = _multiSelectMode;
            _bottomActionBar.SearchText = _searchKeyword;
            #if !SLIDEKEEPER_NOAI
            _aiAnswerPanel.RestoreSnapshot(snapshot.AiPanelSnapshot);
            PositionAiAnswerPanel();
            SyncAiMessageFilter();
            #endif
            _searchDebounceTimer.Stop();
        }

        public void RefreshDriveSweepPreviewBanner()
        {
            if (IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke((Action)RefreshDriveSweepPreviewBanner);
                }
                catch
                {
                }

                return;
            }

            if (_driveSweepConfirmRunner.IsRunning)
            {
                return;
            }

            DriveSweepPreviewDocument doc = DriveSweepPreviewManager.TryLoadPreview(_effectiveLibraryRoot);
            if (DriveSweepBannerPanel.ShouldShowBanner(_appConfig, doc))
            {
                _driveSweepBanner.SetPreviewCount(doc.Items.Count);
            }
            else
            {
                _driveSweepBanner.SetPreviewCount(0);
            }
        }

        internal DriveSweepConfirmResult ConfirmDriveSweepPreviewForTest(DateTime now)
        {
            DriveSweepConfirmResult result = DriveSweepPreviewManager.ExecuteConfirmedPreview(
                _effectiveLibraryRoot,
                _appConfig,
                _rulesConfig,
                now);
            CompleteDriveSweepConfirmationOnUi(result, null);
            return result;
        }

        internal void DismissDriveSweepPreviewForTest()
        {
            DriveSweepPreviewManager.DismissPreview(_effectiveLibraryRoot);
            _driveSweepBanner.SetPreviewCount(0);
        }

        public void ForceClose()
        {
            _forceClosing = true;
            if (!IsDisposed)
            {
                Close();
            }
        }

        public void RefreshLibraryAndSettings()
        {
            if (IsDisposed || !_loadedOnce)
            {
                return;
            }

            _topStrip.UpdateClock(DateTime.Now);
            ReloadFromIndexAndReconcileInBackground(true, false);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_hideOnUserClose && !_forceClosing && e != null && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            base.OnFormClosing(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_loadedOnce)
            {
                return;
            }

            _loadedOnce = true;
            LoadConfigAndScanDisk();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            DispatchDpiChangedMessage(m.Msg, _relayoutOnDpiChanged);
        }

        internal static bool DispatchDpiChangedMessage(int msg, Action relayoutAction)
        {
            if (msg != WmDpiChanged)
            {
                return false;
            }

            if (relayoutAction != null)
            {
                relayoutAction();
            }

            return true;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateCollectionStatusTimer();
#if !SLIDEKEEPER_NOAI
            PositionAiAnswerPanel();
#endif
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateCollectionStatusTimer();
            if (Disposing || IsDisposed) return;
            _virtualListPanel?.SetRenderingSuspended(!Visible);
#if !SLIDEKEEPER_NOAI
            _aiAnswerPanel?.SetPrewarmSuspended(!Visible);
#endif
        }

        private void UpdateCollectionStatusTimer()
        {
            if (_collectionStatusTimer == null || IsDisposed || Disposing)
            {
                return;
            }

            if (Visible && WindowState != FormWindowState.Minimized)
            {
                if (!_collectionStatusTimer.Enabled)
                {
                    OnCollectionStatusTimerTick(this, EventArgs.Empty);
                    _collectionStatusTimer.Start();
                }
            }
            else
            {
                _collectionStatusTimer.Stop();
            }
        }

        private void OnCollectionStatusTimerTick(object sender, EventArgs e)
        {
            _bottomActionBar.SetCollectionStatus(CollectionRecordsDialog.FormatStatus(CollectionStatus.Snapshot()));
        }

        private void OnCollectionRecordsClicked(object sender, EventArgs e)
        {
            using (var dialog = new CollectionRecordsDialog())
            {
                SettingsDialog.ShowModalWithBackdrop(this, dialog);
            }
        }

        private void HandleDpiChangedRelayout()
        {
            if (IsDisposed)
            {
                return;
            }

            _sidebarPanel.ApplyLayoutMetrics();
            _topStrip.ApplyLayoutMetrics();
            _driveSweepBanner.ApplyLayoutMetrics();
            _filterStrip.UpdateMetrics();
            _batchActionBar.ApplyLayoutMetrics();
#if !SLIDEKEEPER_NOAI
            _aiSelectionBar.ApplyLayoutMetrics();
#endif
            _bottomActionBar.ApplyLayoutMetrics();
            ApplyTopMetrics();
            _virtualListPanel.ApplyLayoutMetrics();
#if !SLIDEKEEPER_NOAI
            _aiAnswerPanel.ApplyLayoutMetrics();
            PositionAiAnswerPanel();
#endif
        }

#if !SLIDEKEEPER_NOAI
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_aiAnswerPanel != null && _aiAnswerPanel.TryPageResult(keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }
#endif

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e == null)
            {
                return;
            }

            if (e.KeyCode == Keys.F5)
            {
                if (RefreshRequested != null)
                {
                    try
                    {
                        RefreshRequested();
                    }
                    catch
                    {
                        // 后台补扫触发异常不影响界面刷新
                    }
                }

                _topStrip.UpdateClock(DateTime.Now);
                ReloadFromIndexAndReconcileInBackground(true, true);
                e.Handled = true;
                return;
            }

            if (e.KeyCode == Keys.Escape && !string.IsNullOrEmpty(_bottomActionBar.SearchText))
            {
                _bottomActionBar.ClearSearch();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }

            #if !SLIDEKEEPER_NOAI
            if (e.KeyCode == Keys.Escape && _aiAnswerPanel.IsOpen)
            {
                if (_aiAnswerPanel.InputHasFocus)
                {
                    return;
                }

                CollapseAiPanel();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            #endif
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Interlocked.Increment(ref _reconcileGeneration);

                #if !SLIDEKEEPER_NOAI
                if (_outsideFilterAttached)
                {
                    Application.RemoveMessageFilter(_outsideClickFilter);
                    _outsideFilterAttached = false;
                }
                #endif

                _bannerTimer.Stop();
                _bannerTimer.Tick -= OnBannerTimerTick;
                _bannerTimer.Dispose();

                _searchDebounceTimer.Stop();
                _searchDebounceTimer.Tick -= OnSearchDebounceTimerTick;
                _searchDebounceTimer.Dispose();

                _collectionStatusTimer.Stop();
                _collectionStatusTimer.Tick -= OnCollectionStatusTimerTick;
                _collectionStatusTimer.Dispose();

                _sidebarPanel.SubjectSelected -= OnSubjectSelected;
                _sidebarPanel.TodayNewSelected -= OnTodayNewSelected;
                _sidebarPanel.SettingsClicked -= OnSettingsButtonClicked;
                _sidebarPanel.ManualClicked -= OnManualButtonClicked;
                _sidebarPanel.FontScaleToggleClicked -= OnFontScaleToggleClicked;
                _filterStrip.TimeRangeSelected -= OnTimeRangeSelected;
                _filterStrip.AnswerOnlyChanged -= OnAnswerOnlyChanged;
                _filterStrip.MultiSelectChanged -= OnMultiSelectChanged;
                _batchActionBar.BatchReclassifyClicked -= OnBatchReclassifyClicked;
                _batchActionBar.BatchLaunchClicked -= OnBatchLaunchClicked;
                _batchActionBar.CancelMultiSelectClicked -= OnCancelMultiSelectClicked;
                #if !SLIDEKEEPER_NOAI
                _aiSelectionBar.AiAnswerRequested -= OnAiSelectionBarAnswerClicked;
                _aiSelectionBar.PickPageRequested -= OnPickPageRequested;
                _aiSelectionBar.Dispose();
                #endif
                _bottomActionBar.SearchTextChanged -= OnSearchBoxTextChanged;
                _bottomActionBar.TodayNewClicked -= OnTodayNewSelected;
                _bottomActionBar.CollectionRecordsClicked -= OnCollectionRecordsClicked;
                #if !SLIDEKEEPER_NOAI
                _aiAnswerPanel.PanelCollapsed -= OnAiPanelCollapsed;
                _aiAnswerPanel.PanelStateChanged -= OnAiPanelStateChanged;
                _aiAnswerPanel.Dispose();
                #endif
                _bannerPanel.Click -= OnBannerClicked;
                _bannerLabel.Click -= OnBannerClicked;
                _driveSweepBanner.ReviewClicked -= OnDriveSweepBannerReviewClicked;
                _driveSweepBanner.Dispose();

                _libraryWatcher.ChangesDetected -= OnLibraryWatcherChangesDetected;
                _libraryWatcher.Dispose();

                _virtualListPanel.SlideClicked -= OnRowSlideClicked;
                _virtualListPanel.EditClicked -= OnRowEditClicked;
                _virtualListPanel.ReclassifyClicked -= OnRowReclassifyClicked;
                #if !SLIDEKEEPER_NOAI
                _virtualListPanel.AiAnswerClicked -= OnRowAiAnswerClicked;
                #endif
                _virtualListPanel.SelectionToggled -= OnRowSelectionToggled;
                _virtualListPanel.Dispose();

                _bannerFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private void LoadConfigAndScanDisk()
        {
            try
            {
                ViewerConfiguration config = ViewerConfigLoader.Load(_libraryRootOverride);
                _appConfig = config.AppConfig ?? new AppConfig();
                _rulesConfig = config.RulesConfig ?? new RulesConfig();
                _effectiveLibraryRoot = config.EffectiveLibraryRoot ?? string.Empty;

                string configuredScale = AppConfig.NormalizeViewerFontScale(_appConfig.ViewerFontScale);
                _appConfig.ViewerFontScale = configuredScale;
                _appConfig.SkinTheme = AppConfig.NormalizeSkinTheme(_appConfig.SkinTheme);
                ApplyUiFontScale(configuredScale, false);

                _sidebarPanel.BuildSubjects(_rulesConfig);
                if (_pendingViewState != null)
                {
                    ApplySnapshotFields(_pendingViewState);
                }

                _sidebarPanel.SelectedSubject = _selectedSubject;
                _sidebarPanel.IsTodayNewSelected = _todayNewSelected;
                _filterStrip.SelectedRange = _selectedRange;
                _filterStrip.AnswerOnly = _answerOnly;
                _filterStrip.MultiSelectMode = _multiSelectMode;
                _batchActionBar.Visible = _multiSelectMode;

                ApplyTopMetrics();
                RefreshDriveSweepPreviewBanner();
                _libraryWatcher.ConfigureAndStart(_effectiveLibraryRoot, _appConfig);
                ReloadFromIndexAndReconcileInBackground(false, false);

                if (_pendingViewState != null)
                {
                    int targetScroll = Math.Max(0, _pendingViewState.ScrollOffsetY);
                    _pendingViewState = null;
                    _virtualListPanel.ScrollOffsetY = targetScroll;
                }
            }
            catch (Exception ex)
            {
                ShowBanner("加载配置失败：" + ex.Message, true);
            }
        }

        private void ReloadFromIndexAndReconcileInBackground(bool preserveScroll, bool showRefreshedBannerOnReconcile)
        {
            bool usedIndexCache = false;
            try
            {
                _allSlides = LibraryScanner.LoadFromIndexOrScan(
                    _effectiveLibraryRoot,
                    _appConfig,
                    _rulesConfig,
                    out usedIndexCache);
            }
            catch
            {
                _allSlides = new List<SlideItem>();
            }

            ApplyFilterAndRender(preserveScroll);

            if (usedIndexCache)
            {
                StartBackgroundIndexReconcile(showRefreshedBannerOnReconcile);
            }
            else if (showRefreshedBannerOnReconcile)
            {
                ShowBanner("已刷新课件库", false);
            }
        }

        private void StartBackgroundIndexReconcile(bool showRefreshedBannerOnComplete)
        {
            int generation = Interlocked.Increment(ref _reconcileGeneration);
            string rootSnapshot = _effectiveLibraryRoot;
            AppConfig appConfigSnapshot = _appConfig;
            RulesConfig rulesSnapshot = _rulesConfig;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                List<SlideItem> reconciled = null;
                try
                {
                    bool unused;
                    reconciled = LibraryScanner.ReconcileIndex(rootSnapshot, appConfigSnapshot, rulesSnapshot, out unused);
                }
                catch
                {
                    reconciled = null;
                }

                if (reconciled == null || IsDisposed || !IsHandleCreated)
                {
                    return;
                }

                try
                {
                    BeginInvoke((MethodInvoker)(() =>
                    {
                        if (IsDisposed || generation != Volatile.Read(ref _reconcileGeneration))
                        {
                            return;
                        }

                        if (AreSlideListsDifferent(_allSlides, reconciled))
                        {
                            _allSlides = reconciled;
                            ApplyFilterAndRender(true);
                        }

                        if (showRefreshedBannerOnComplete)
                        {
                            ShowBanner("已刷新课件库", false);
                        }
                    }));
                }
                catch
                {
                    // 窗口销毁阶段忽略跨线程投递异常
                }
            });
        }

        private static bool AreSlideListsDifferent(IList<SlideItem> a, IList<SlideItem> b)
        {
            if (a == null || b == null)
            {
                return !ReferenceEquals(a, b);
            }

            if (a.Count != b.Count)
            {
                return true;
            }

            for (int i = 0; i < a.Count; i++)
            {
                SlideItem sa = a[i];
                SlideItem sb = b[i];
                if (ReferenceEquals(sa, sb))
                {
                    continue;
                }

                if (sa == null || sb == null)
                {
                    return true;
                }

                if (!string.Equals(sa.FullPath, sb.FullPath, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(sa.Subject, sb.Subject, StringComparison.Ordinal)
                    || sa.SizeBytes != sb.SizeBytes
                    || sa.FileTime != sb.FileTime
                    || sa.ArchivedAt != sb.ArchivedAt
                    || sa.IsAnswer != sb.IsAnswer)
                {
                    return true;
                }
            }

            return false;
        }

        private void ApplyTopMetrics()
        {
            float scale = DpiHelper.GetScale(this);
            int outerPadX = DpiHelper.Scale(scale, FontManager.ScaleLogical(OuterPaddingXLogical));

            _sidebarPanel.ApplyLayoutMetrics();
            _topStrip.ApplyLayoutMetrics();
            _driveSweepBanner.ApplyLayoutMetrics();
            _filterStrip.UpdateMetrics();
            _batchActionBar.ApplyLayoutMetrics();
#if !SLIDEKEEPER_NOAI
            _aiSelectionBar.ApplyLayoutMetrics();
#endif
            _bottomActionBar.ApplyLayoutMetrics();
#if !SLIDEKEEPER_NOAI
            PositionAiAnswerPanel();
#endif
            _bannerPanel.Height = DpiHelper.Scale(scale, FontManager.ScaleLogical(52));
            int bannerInnerPadX = DpiHelper.Scale(scale, 16);
            int bannerPadV = DpiHelper.Scale(scale, 5);
            _bannerPanel.OuterPadX = outerPadX;
            _bannerPanel.Padding = new Padding(outerPadX + bannerInnerPadX, bannerPadV, outerPadX + bannerInnerPadX, bannerPadV);
            _bannerPanel.Invalidate();
        }

        private void ApplyUiFontScale(string targetScaleName, bool rerenderRows)
        {
            string normalizedScale = AppConfig.NormalizeViewerFontScale(targetScaleName);
            bool scaleChanged = !string.Equals(FontManager.CurrentUiScaleName, normalizedScale, StringComparison.Ordinal);

            FontManager.SetUiScale(normalizedScale);

            if (scaleChanged || rerenderRows)
            {
                SuspendLayout();
                try
                {
                    RebuildFormFonts();
                    _sidebarPanel.ApplyFontScale(normalizedScale);
                    _topStrip.RebuildFonts();
                    _driveSweepBanner.RebuildFonts();
                    _filterStrip.RebuildFonts();
                    _batchActionBar.RebuildFonts();
                    #if !SLIDEKEEPER_NOAI
                    _aiSelectionBar.RebuildFonts();
                    #endif
                    _bottomActionBar.RebuildFonts();
                    _virtualListPanel.RebuildFonts();
                    #if !SLIDEKEEPER_NOAI
                    _aiAnswerPanel.RebuildFonts();
                    #endif
                    ApplyTopMetrics();

                    if (rerenderRows)
                    {
                        ApplyFilterAndRender(true);
                    }
                    else
                    {
                        _virtualListPanel.ApplyLayoutMetrics();
                    }
                }
                finally
                {
                    ResumeLayout(true);
                }
            }
            else
            {
                _sidebarPanel.SyncFontScaleButtonState(normalizedScale);
            }
        }

        private void RebuildFormFonts()
        {
            Font oldBanner = _bannerFont;
            Font nextBanner = FontManager.CreateFont(16F, FontStyle.Bold);

            _bannerFont = nextBanner;
            _bannerLabel.Font = nextBanner;

            if (oldBanner != null && !ReferenceEquals(oldBanner, nextBanner)) oldBanner.Dispose();
        }

        private void ApplyFilterAndRender(bool preserveScroll = false)
        {
            DateTime now = DateTime.Now;
            _topStrip.UpdateClock(now);

            int todayNewCount = SlideQueryHelper.CountTodayNew(_allSlides, now);
            _sidebarPanel.TodayNewCount = todayNewCount;
            _bottomActionBar.TodayNewCount = todayNewCount;
            _topStrip.ViewTitle = _todayNewSelected ? SlideQueryHelper.TodayNewLabel : _selectedSubject;

            List<SlideItem> filtered = SlideQueryHelper.Filter(
                _allSlides,
                _selectedSubject,
                _selectedRange,
                _answerOnly,
                now,
                _searchKeyword,
                _todayNewSelected);

            _currentFilteredSlides = filtered ?? new List<SlideItem>();
            _topStrip.ResultCount = _currentFilteredSlides.Count;
            PruneMissingSelections();
            _batchActionBar.SelectedCount = _selectedPaths.Count;
            _virtualListPanel.SetSelectionState(_multiSelectMode, _selectedPaths);
            string emptyMsg = string.IsNullOrWhiteSpace(_searchKeyword)
                ? "这个范围里还没有课件"
                : "没有找到匹配的课件";
            _virtualListPanel.SetItems(_currentFilteredSlides, now, preserveScroll, emptyMsg);
            SyncActiveSelectionUi();
        }

        private void ShowBanner(string message, bool isError, bool persistent = false)
        {
            _bannerTimer.Stop();

            if (string.IsNullOrWhiteSpace(message))
            {
                _bannerPanel.Visible = false;
                return;
            }

            Color bannerFill = isError
                ? ColorHelper.ErrorBackground
                : ColorHelper.SuccessBackground;
            Color bannerBorder = isError
                ? ColorHelper.ErrorColor
                : ColorHelper.SuccessColor;
            Color bannerText = isError
                ? ColorHelper.ErrorColor
                : ColorHelper.SuccessColor;

            _bannerPanel.SetThemeColors(bannerFill, bannerBorder);
            _bannerLabel.BackColor = bannerFill;
            _bannerLabel.ForeColor = bannerText;
            _bannerLabel.Text = message;
            _bannerPanel.Visible = true;
            _bannerPanel.Invalidate();

            if (!persistent)
            {
                _bannerTimer.Interval = isError ? ErrorBannerDurationMs : SuccessBannerDurationMs;
                _bannerTimer.Start();
            }
        }

        private void OnSubjectSelected(object sender, string subject)
        {
            _todayNewSelected = false;
            _selectedSubject = string.IsNullOrWhiteSpace(subject)
                ? SlideQueryHelper.AllSubjectsLabel
                : subject;
            _sidebarPanel.IsTodayNewSelected = false;
            _sidebarPanel.SelectedSubject = _selectedSubject;
            ApplyFilterAndRender();
        }

        private void OnTodayNewSelected(object sender, EventArgs e)
        {
            _todayNewSelected = true;
            _sidebarPanel.IsTodayNewSelected = true;
            ApplyFilterAndRender();
        }

        private void OnTimeRangeSelected(object sender, TimeRangeFilter range)
        {
            _selectedRange = range;
            ApplyFilterAndRender();
        }

        private void OnAnswerOnlyChanged(object sender, bool answerOnly)
        {
            _answerOnly = answerOnly;
            ApplyFilterAndRender();
        }

        private void OnSearchBoxTextChanged(object sender, EventArgs e)
        {
            _searchDebounceTimer.Stop();
            _searchDebounceTimer.Start();
        }

        private void OnSearchDebounceTimerTick(object sender, EventArgs e)
        {
            _searchDebounceTimer.Stop();
            string nextKeyword = _bottomActionBar.SearchText;
            if (!string.Equals(_searchKeyword, nextKeyword, StringComparison.Ordinal))
            {
                _searchKeyword = nextKeyword;
                ApplyFilterAndRender();
            }
        }

        private void OnFontScaleToggleClicked(object sender, EventArgs e)
        {
            string currentScale = _appConfig != null
                ? _appConfig.ViewerFontScale
                : FontManager.CurrentUiScaleName;
            string nextScale = FontFamilyResolver.ToggleViewerFontScale(currentScale);

            if (_appConfig == null)
            {
                _appConfig = new AppConfig();
            }

            _appConfig.ViewerFontScale = nextScale;
            ViewerConfigLoader.TrySaveConfigIfDirectoryExists(_effectiveLibraryRoot, _appConfig);
            ApplyUiFontScale(nextScale, true);
        }

        private void OnManualButtonClicked(object sender, EventArgs e)
        {
            OpenManualPdfWithBanner(null);
        }

        internal void OpenManualPdfWithBanner(string baseDirectoryOverride)
        {
            try
            {
                ExecuteLaunchWithBanner(() => string.IsNullOrWhiteSpace(baseDirectoryOverride)
                    ? SlideLauncher.OpenManualPdf()
                    : SlideLauncher.OpenManualPdf(baseDirectoryOverride), false);
            }
            catch (Exception ex)
            {
                ShowBanner("打开使用说明失败：" + ex.Message, true);
            }
        }

        private void OnSettingsButtonClicked(object sender, EventArgs e)
        {
            try
            {
                Func<bool> getAutoCollect = AutoCollectGetter;
                Func<bool, SettingToggleResult> setAutoCollect = null;
                if (AutoCollectGetter != null && AutoCollectSetter != null)
                {
                    setAutoCollect = HandleAutoCollectToggleFromSettings;
                }

                Action openLib = OpenLibraryFolderRequested ?? OpenLibraryFolderFallback;

                string currentSkin = _appConfig != null
                    ? AppConfig.NormalizeSkinTheme(_appConfig.SkinTheme)
                    : ThemeManager.Current.Name;

                string pendingSwitchTheme = null;
#if !SLIDEKEEPER_NOAI
                Func<AiCustomSettings> getAiSettings = () => AiCustomSettingsStore.Load(ResolveAiConfigDir());
                Action<AiCustomSettings> saveAiSettings =
                    next => AiCustomSettingsStore.Save(ResolveAiConfigDir(), next);
                Func<AiCustomSettings, SettingSaveResult> saveAiSettingsWithResult = next =>
                {
                    string saveErr;
                    bool ok = AiCustomSettingsStore.TrySave(ResolveAiConfigDir(), next, out saveErr);
                    return new SettingSaveResult
                    {
                        Success = ok,
                        Message = ok ? "AI 模型设置已保存" : saveErr
                    };
                };
#endif
                IList<string> autoArchiveFolders = _appConfig != null && _appConfig.AutoArchiveFolders != null
                    ? (IList<string>)_appConfig.AutoArchiveFolders
                    : new List<string>();
                using (var dialog = new SettingsDialog(
                    ShortcutHelper.IsCurrentAutoStartShortcutPresent,
                    HandleAutoStartToggleFromSettings,
                    getAutoCollect,
                    setAutoCollect,
                    _effectiveLibraryRoot,
                    openLib,
                    HandleUndoLatestArchiveFromSettings,
                    currentSkin,
                    HandleSkinThemePersistedFromSettings,
                    autoArchiveFolders,
                    HandleAutoArchiveFoldersSavedFromSettings,
                    null,
                    ValidateAutoArchiveFolderFromSettings
#if !SLIDEKEEPER_NOAI
                    ,
                    getAiSettings,
                    saveAiSettings,
                    saveAiSettingsWithResult
#endif
                    ,
                    ExportDiagnosticPackageFromMainForm
                    ))
                {
                    SettingsDialog.ShowModalWithBackdrop(this, dialog);
                    if (dialog.SkinThemeChanged)
                    {
                        pendingSwitchTheme = dialog.SelectedSkinTheme;
                    }
                }

                if (!string.IsNullOrEmpty(pendingSwitchTheme))
                {
                    ThemeSwitchRequested?.Invoke(pendingSwitchTheme);
                }
            }
            catch (Exception ex)
            {
                ShowBanner("打开设置失败：" + ex.Message, true);
            }
        }

        private string ValidateAutoArchiveFolderFromSettings(string folderPath)
        {
            List<string> excluded = AutoArchiveExclusionHelper.BuildAutoArchiveExcludedSubtrees(
                _effectiveLibraryRoot,
                AppDomain.CurrentDomain.BaseDirectory,
                null,
                _appConfig != null ? _appConfig.WatchPaths : null);
            string reason;
            return AutoArchiveExclusionHelper.IsExcludedAutoArchiveFolder(folderPath, excluded, out reason)
                ? reason
                : null;
        }

        private SettingSaveResult HandleAutoArchiveFoldersSavedFromSettings(IList<string> folders)
        {
            try
            {
                List<string> normalized = AppConfig.NormalizeAutoArchiveFolders(folders);
                if (_appConfig == null)
                {
                    _appConfig = new AppConfig();
                }

                _appConfig.AutoArchiveFolders = normalized;
                ViewerConfigLoader.TrySaveConfigIfDirectoryExists(_effectiveLibraryRoot, _appConfig);
                AutoArchiveFoldersChangedCallback?.Invoke(new List<string>(normalized));
                return new SettingSaveResult
                {
                    Success = true,
                    Message = string.Empty
                };
            }
            catch (Exception ex)
            {
                return new SettingSaveResult
                {
                    Success = false,
                    Message = "保存投递目录失败：" + ex.Message
                };
            }
        }

        private void HandleSkinThemePersistedFromSettings(string nextSkinTheme)
        {
            string normalized = AppConfig.NormalizeSkinTheme(nextSkinTheme);
            if (_appConfig != null)
            {
                _appConfig.SkinTheme = normalized;
                ViewerConfigLoader.TrySaveConfigIfDirectoryExists(_effectiveLibraryRoot, _appConfig);
            }
        }

        internal SettingSaveResult ExportDiagnosticPackageForTest(string zipPath)
        {
            return ExportDiagnosticPackageFromMainForm(zipPath);
        }

        private SettingSaveResult ExportDiagnosticPackageFromMainForm(string zipPath)
        {
            var request = new DiagnosticPackageRequest
            {
                LibraryRoot = _effectiveLibraryRoot,
                AppVersion = typeof(MainForm).Assembly.GetName().Version.ToString(),
                SkinTheme = _appConfig != null
                    ? AppConfig.NormalizeSkinTheme(_appConfig.SkinTheme)
                    : ThemeManager.Current.Name,
                ViewerFontScale = _appConfig != null
                    ? AppConfig.NormalizeViewerFontScale(_appConfig.ViewerFontScale)
                    : FontManager.CurrentUiScaleName,
                SubjectCount = _rulesConfig != null && _rulesConfig.Subjects != null
                    ? _rulesConfig.Subjects.Count
                    : (int?)null,
                TotalSlideCount = _allSlides != null ? _allSlides.Count : (int?)null,
                AiProviderType = ResolveAiProviderTypeForDiagnostic()
            };

            DiagnosticExportResult result = DiagnosticPackageExporter.Export(zipPath, request);
            return new SettingSaveResult
            {
                Success = result != null && result.Success,
                Message = result != null ? result.Message : "导出排障包失败"
            };
        }

        private string ResolveAiProviderTypeForDiagnostic()
        {
#if SLIDEKEEPER_NOAI
            return "无 AI (NoAI)";
#else
            AiCustomSettings settings = null;
            try
            {
                settings = AiCustomSettingsStore.Load(ResolveAiConfigDir());
            }
            catch
            {
                settings = null;
            }

            string presetId = settings != null && !string.IsNullOrWhiteSpace(settings.PresetId)
                ? settings.PresetId.Trim().ToLowerInvariant()
                : AiProviderPresets.DeepSeekId;
            bool configured = settings != null && settings.IsConfigured;

#if SLIDEKEEPER_BYOK
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "BYOK 直连 ({0}, 已配置={1})", presetId, configured);
#else
            if (settings != null && settings.UseCustom)
            {
                return string.Format(System.Globalization.CultureInfo.InvariantCulture, "自定义直连 ({0}, 已配置={1})", presetId, configured);
            }

            return "内置中转 (Relay)";
#endif
#endif
        }

        private UndoArchiveResult HandleUndoLatestArchiveFromSettings()
        {
            UndoArchiveResult result = OperationLogManager.UndoLatestArchive(_effectiveLibraryRoot);
            if (result != null && result.Success)
            {
                _libraryWatcher.MarkSelfPaths(result.OriginalDestPath, result.RestoredSourcePath);
                ReloadFromIndexAndReconcileInBackground(true, false);
                ShowBanner(result.Message, false);
            }

            return result;
        }

        private void OnDriveSweepBannerReviewClicked(object sender, EventArgs e)
        {
            if (_driveSweepConfirmRunner.IsRunning)
            {
                return;
            }

            DriveSweepPreviewDocument doc = DriveSweepPreviewManager.TryLoadPreview(_effectiveLibraryRoot);
            if (doc == null || doc.Items == null || doc.Items.Count == 0)
            {
                _driveSweepBanner.SetPreviewCount(0);
                ShowBanner("暂无待确认的全盘扫描课件", false);
                return;
            }

            try
            {
                using (var previewDialog = new DriveSweepPreviewDialog(doc))
                {
                    DialogResult dr = SettingsDialog.ShowModalWithBackdrop(this, previewDialog);
                    if (dr == DialogResult.OK)
                    {
                        // 绑定用户实际看到的这一批：确认只处理 doc 内的文件，
                        // 期间扫描写入的新批次保留待下次确认。
                        StartDriveSweepConfirmationAsync(DateTime.Now, doc);
                    }
                    else
                    {
                        DriveSweepPreviewManager.DismissPreview(_effectiveLibraryRoot, doc);
                        RefreshDriveSweepPreviewBanner();
                    }
                }
            }
            catch (Exception ex)
            {
                ShowBanner("确认全盘扫描课件失败：" + ex.Message, true);
            }
        }

        internal bool StartDriveSweepConfirmationAsync(DateTime now, DriveSweepPreviewDocument confirmedDoc = null)
        {
            string rootSnapshot = _effectiveLibraryRoot;
            AppConfig configSnapshot = _appConfig;
            RulesConfig rulesSnapshot = _rulesConfig;
            DriveSweepPreviewDocument docSnapshot = confirmedDoc;

            bool started = _driveSweepConfirmRunner.StartAsync(
                () => DriveSweepPreviewManager.ExecuteConfirmedPreview(
                    rootSnapshot,
                    configSnapshot,
                    rulesSnapshot,
                    now,
                    docSnapshot),
                busy =>
                {
                    if (IsDisposed)
                    {
                        return;
                    }

                    _driveSweepBanner.SetOrganizingState(busy);
                    if (busy)
                    {
                        ShowBanner("正在整理全盘课件，请稍候…", false, true);
                    }
                },
                CompleteDriveSweepConfirmationOnUi,
                MarshalDriveSweepCompletionToUi);

            if (!started)
            {
                ShowBanner("正在整理全盘课件，请稍候…", false);
            }

            return started;
        }

        private void MarshalDriveSweepCompletionToUi(Action uiAction)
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

        private void CompleteDriveSweepConfirmationOnUi(DriveSweepConfirmResult result, Exception error)
        {
            if (IsDisposed)
            {
                return;
            }

            if (error != null)
            {
                RefreshDriveSweepPreviewBanner();
                ShowBanner("确认全盘扫描课件失败：" + error.Message, true);
                return;
            }

            if (result != null && result.MovedDestPaths.Count > 0)
            {
                _libraryWatcher.MarkSelfPaths(result.MovedDestPaths.ToArray());
            }

            // 确认期间可能已有新批次待确认：按磁盘现状刷新横幅计数，不无条件清零。
            RefreshDriveSweepPreviewBanner();
            try
            {
                DriveSweepConfirmedCallback?.Invoke();
            }
            catch
            {
            }

            ReloadFromIndexAndReconcileInBackground(false, false);
            if (result != null && !string.IsNullOrWhiteSpace(result.SummaryMessage))
            {
                ShowBanner(result.SummaryMessage, result.FailedCount > 0);
            }
        }

        private SettingToggleResult HandleAutoStartToggleFromSettings(bool targetEnabled)
        {
            string exePath = ShortcutHelper.GetCurrentExecutablePath();
            string errorMessage;
            bool success = ShortcutHelper.TrySetAutoStart(targetEnabled, exePath, out errorMessage);
            bool actualPresent = ShortcutHelper.IsCurrentAutoStartShortcutPresent();

            if (success)
            {
                if (_appConfig != null)
                {
                    _appConfig.AutoStartEnabled = targetEnabled;
                    ViewerConfigLoader.TrySaveConfigIfDirectoryExists(_effectiveLibraryRoot, _appConfig);
                }

                string msg = targetEnabled ? "已开启开机自启动" : "已关闭开机自启动";
                ShowBanner(msg, false);
                return new SettingToggleResult
                {
                    Success = true,
                    EffectiveState = actualPresent,
                    Message = msg
                };
            }

            string detail = string.IsNullOrWhiteSpace(errorMessage) ? "权限不足或目录不可写" : errorMessage;
            string errMsg = (targetEnabled ? "开启" : "关闭") + "开机自启动失败：" + detail;
            ShowBanner(errMsg, true);
            return new SettingToggleResult
            {
                Success = false,
                EffectiveState = actualPresent,
                Message = errMsg
            };
        }

        private SettingToggleResult HandleAutoCollectToggleFromSettings(bool targetEnabled)
        {
            if (AutoCollectSetter == null)
            {
                return new SettingToggleResult
                {
                    Success = false,
                    EffectiveState = true,
                    Message = "当前运行模式不支持切换自动收集"
                };
            }

            bool success = AutoCollectSetter(targetEnabled);
            bool actualEnabled = AutoCollectGetter != null ? AutoCollectGetter() : targetEnabled;
            string msg = success
                ? (actualEnabled ? "已开启课件自动收集" : "已暂停课件自动收集")
                : "切换自动收集状态失败";
            ShowBanner(msg, !success);
            return new SettingToggleResult
            {
                Success = success,
                EffectiveState = actualEnabled,
                Message = msg
            };
        }

        private void OpenLibraryFolderFallback()
        {
            if (string.IsNullOrWhiteSpace(_effectiveLibraryRoot) || !Directory.Exists(_effectiveLibraryRoot))
            {
                ShowBanner("课件库目录尚不存在：" + _effectiveLibraryRoot, true);
                return;
            }

            using (Process.Start(new ProcessStartInfo
            {
                FileName = _effectiveLibraryRoot,
                UseShellExecute = true
            }))
            {
            }
        }

        private void OnRowSlideClicked(object sender, SlideItem item)
        {
            if (item == null)
            {
                return;
            }

            #if !SLIDEKEEPER_NOAI
            if (_aiAnswerPanel.IsOpen)
            {
                CollapseAiPanel();
                return;
            }
            #endif

            SetActiveSlide(item);
            ExecuteLaunchWithBanner(() => SlideLauncher.OpenSlideshow(item.FullPath), true);
        }

        private void OnRowEditClicked(object sender, SlideItem item)
        {
            if (item == null)
            {
                return;
            }

            #if !SLIDEKEEPER_NOAI
            if (_aiAnswerPanel.IsOpen)
            {
                CollapseAiPanel();
                return;
            }
            #endif

            SetActiveSlide(item);
            ExecuteLaunchWithBanner(() => SlideLauncher.OpenEdit(item.FullPath), false);
        }

        private void ExecuteLaunchWithBanner(Func<LaunchResult> launchAction, bool warnShellFallback)
        {
            LaunchResult result = launchAction();
            if (result != null && !result.Success)
            {
                string message = string.IsNullOrWhiteSpace(result.ErrorMessage)
                    ? "打不开这个课件，请检查电脑上是否安装了对应的软件"
                    : result.ErrorMessage;
                ShowBanner(message, true);
                return;
            }

            // v2.1.1 修复9：回退到系统默认打开也算成功，但不是全屏放映，必须明说，
            // 不能让老师对着白板等全屏（旧版完全静默）。
            if (warnShellFallback && SlideLauncher.ShouldWarnShellFallback(result))
            {
                ShowBanner("已用系统默认方式打开，未能全屏放映", false);
            }
        }

        private void OnRowReclassifyClicked(object sender, SlideItem item)
        {
            if (item == null)
            {
                return;
            }

            #if !SLIDEKEEPER_NOAI
            if (_aiAnswerPanel.IsOpen)
            {
                CollapseAiPanel();
                return;
            }
            #endif

            SetActiveSlide(item);

            try
            {
                using (var dialog = new ReclassifyDialog(item, _rulesConfig, _effectiveLibraryRoot))
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK && dialog.MoveResult != null)
                    {
                        if (!string.IsNullOrWhiteSpace(dialog.MoveResult.DestinationPath))
                        {
                            _activeSlidePath = dialog.MoveResult.DestinationPath.Trim();
                        }

                        _libraryWatcher.MarkSelfPaths(item.FullPath, dialog.MoveResult.DestinationPath);
                        ReloadFromIndexAndReconcileInBackground(true, false);
                        ShowBanner(dialog.MoveResult.StatusMessage, false);
                    }
                }
            }
            catch (Exception ex)
            {
                ShowBanner("改科失败：" + ex.Message, true);
            }
        }

#if !SLIDEKEEPER_NOAI
        private void OnRowAiAnswerClicked(object sender, SlideItem item)
        {
            if (item == null)
            {
                return;
            }

            SetActiveSlide(item);
            OpenAiPanelForSlide(item);
        }

        private void OnAiSelectionBarAnswerClicked(object sender, EventArgs e)
        {
            SlideItem active = ResolveActiveSlideItem(true);
            if (active != null)
            {
                OpenAiPanelForSlide(active);
            }
        }

        private void OnPickPageRequested(object sender, EventArgs e)
        {
            OpenAiPanelForSlide(ResolveActiveSlideItem(true), true);
        }

        private string ResolveAiConfigDir()
        {
            string root = !string.IsNullOrWhiteSpace(_effectiveLibraryRoot)
                ? _effectiveLibraryRoot
                : (!string.IsNullOrWhiteSpace(_libraryRootOverride)
                    ? _libraryRootOverride
                    : ViewerConfigLoader.DetermineInitialLibraryRoot());
            return ViewerConfigLoader.ResolveConfigDir(root);
        }

        private void OpenAiPanelForSlide(SlideItem item, bool pickPage = false)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.FullPath))
            {
                return;
            }

            PositionAiAnswerPanel();
            _aiAnswerPanel.OpenForSlide(item, pickPage);
            SyncAiMessageFilter();
        }

        private void CollapseAiPanel()
        {
            if (_aiAnswerPanel.IsOpen)
            {
                _aiAnswerPanel.Collapse();
            }

            SyncAiMessageFilter();
        }

        private void OnAiPanelCollapsed(object sender, EventArgs e)
        {
            SyncAiMessageFilter();
        }

        private void OnAiPanelStateChanged(object sender, EventArgs e)
        {
            PositionAiAnswerPanel();
            SyncAiMessageFilter();
        }

        private void PositionAiAnswerPanel()
        {
            if (IsDisposed || _aiAnswerPanel == null || _aiAnswerPanel.IsDisposed)
            {
                return;
            }

            _aiAnswerPanel.FitToHost(ClientSize);
        }

        private void SyncAiMessageFilter()
        {
            bool shouldAttach = !IsDisposed && _aiAnswerPanel != null && _aiAnswerPanel.IsOpen;
            if (shouldAttach && !_outsideFilterAttached)
            {
                Application.AddMessageFilter(_outsideClickFilter);
                _outsideFilterAttached = true;
            }
            else if (!shouldAttach && _outsideFilterAttached)
            {
                Application.RemoveMessageFilter(_outsideClickFilter);
                _outsideFilterAttached = false;
            }
        }
#endif

        private void SetActiveSlide(SlideItem item)
        {
            _activeSlidePath = (item != null && !string.IsNullOrWhiteSpace(item.FullPath))
                ? item.FullPath.Trim()
                : string.Empty;
            SyncActiveSelectionUi();
        }

        private SlideItem ResolveActiveSlideItem(bool fallbackToAllSlides)
        {
            if (string.IsNullOrWhiteSpace(_activeSlidePath))
            {
                return null;
            }

            if (_currentFilteredSlides != null)
            {
                for (int i = 0; i < _currentFilteredSlides.Count; i++)
                {
                    SlideItem candidate = _currentFilteredSlides[i];
                    if (candidate != null
                        && !string.IsNullOrWhiteSpace(candidate.FullPath)
                        && string.Equals(candidate.FullPath.Trim(), _activeSlidePath, StringComparison.OrdinalIgnoreCase))
                    {
                        return candidate;
                    }
                }
            }

            if (fallbackToAllSlides && _allSlides != null)
            {
                for (int i = 0; i < _allSlides.Count; i++)
                {
                    SlideItem candidate = _allSlides[i];
                    if (candidate != null
                        && !string.IsNullOrWhiteSpace(candidate.FullPath)
                        && string.Equals(candidate.FullPath.Trim(), _activeSlidePath, StringComparison.OrdinalIgnoreCase))
                    {
                        return candidate;
                    }
                }
            }

            return null;
        }

        private void SyncActiveSelectionUi()
        {
#if !SLIDEKEEPER_NOAI
            SlideItem activeItem = ResolveActiveSlideItem(_aiAnswerPanel != null && _aiAnswerPanel.IsOpen);
#else
            SlideItem activeItem = ResolveActiveSlideItem(false);
#endif
            if (activeItem == null)
            {
                _activeSlidePath = string.Empty;
            }

            _virtualListPanel.SetActiveSinglePath(_activeSlidePath);
            #if !SLIDEKEEPER_NOAI
            _aiSelectionBar.SetSelectedSlide(activeItem);
            _aiSelectionBar.Visible = !_multiSelectMode && activeItem != null;
            #endif
        }

#if !SLIDEKEEPER_NOAI
        internal enum AiOutsideClickOutcome
        {
            Ignore = 0,
            DefocusInput = 1,
            DismissPanel = 2
        }

        internal static bool ShouldDismissPanelOnOutsideMouseDown(Control target, Control panel, Form ownerForm)
        {
            if (panel == null || !panel.Visible || ownerForm == null || ownerForm.IsDisposed || target == null)
            {
                return false;
            }

            if (target.FindForm() != ownerForm)
            {
                return false;
            }

            Control current = target;
            while (current != null)
            {
                if (ReferenceEquals(current, panel))
                {
                    return false;
                }

                current = current.Parent;
            }

            return true;
        }

        internal static AiOutsideClickOutcome DecideOutsideClickOutcome(bool isOutsideTarget, bool inputHasFocus)
        {
            if (!isOutsideTarget)
            {
                return AiOutsideClickOutcome.Ignore;
            }

            return inputHasFocus
                ? AiOutsideClickOutcome.DefocusInput
                : AiOutsideClickOutcome.DismissPanel;
        }

        internal static AiOutsideClickOutcome ResolveOutsideMouseDownAction(
            Control target,
            Control panel,
            Form ownerForm,
            bool inputHasFocus)
        {
            return DecideOutsideClickOutcome(
                ShouldDismissPanelOnOutsideMouseDown(target, panel, ownerForm),
                inputHasFocus);
        }

        private sealed class AiOutsideClickFilter : IMessageFilter
        {
            private const int WmLButtonDown = 0x0201;

            private readonly Form _owner;
            private readonly AiAnswerPanel _panel;
            private readonly Action _onDismiss;

            public AiOutsideClickFilter(Form owner, AiAnswerPanel panel, Action onDismiss)
            {
                _owner = owner;
                _panel = panel;
                _onDismiss = onDismiss;
            }

            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != WmLButtonDown)
                {
                    return false;
                }

                Control target = Control.FromHandle(m.HWnd);
                AiOutsideClickOutcome outcome = ResolveOutsideMouseDownAction(
                    target,
                    _panel,
                    _owner,
                    _panel != null && _panel.InputHasFocus);

                if (outcome == AiOutsideClickOutcome.DefocusInput)
                {
                    _panel.DefocusInput();
                    return true;
                }

                if (outcome == AiOutsideClickOutcome.DismissPanel)
                {
                    _onDismiss?.Invoke();
                    return true;
                }

                return false;
            }
        }

#endif
        private void OnLibraryWatcherChangesDetected(object sender, EventArgs e)
        {
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }

            try
            {
                BeginInvoke((MethodInvoker)(() =>
                {
                    if (!IsDisposed && _loadedOnce)
                    {
                        _topStrip.UpdateClock(DateTime.Now);
                        ReloadFromIndexAndReconcileInBackground(true, false);
                    }
                }));
            }
            catch
            {
                // 窗体关闭阶段忽略跨线程投递异常
            }
        }

        private void OnMultiSelectChanged(object sender, bool enabled)
        {
            _multiSelectMode = enabled;
            if (!_multiSelectMode)
            {
                _selectedPaths.Clear();
            }

            _batchActionBar.SelectedCount = _selectedPaths.Count;
            _batchActionBar.Visible = _multiSelectMode;
            _virtualListPanel.SetSelectionState(_multiSelectMode, _selectedPaths);
            SyncActiveSelectionUi();
        }

        private void OnCancelMultiSelectClicked(object sender, EventArgs e)
        {
            _filterStrip.MultiSelectMode = false;
            OnMultiSelectChanged(this, false);
        }

        private void OnRowSelectionToggled(object sender, SlideItem item)
        {
            if (!_multiSelectMode || item == null || string.IsNullOrWhiteSpace(item.FullPath))
            {
                return;
            }

            string path = item.FullPath.Trim();
            if (!_selectedPaths.Add(path))
            {
                _selectedPaths.Remove(path);
            }

            _batchActionBar.SelectedCount = _selectedPaths.Count;
            _virtualListPanel.SetSelectionState(_multiSelectMode, _selectedPaths);
        }

        private void OnBatchReclassifyClicked(object sender, EventArgs e)
        {
            List<SlideItem> selectedItems = CollectSelectedSlideItems();
            if (selectedItems.Count == 0)
            {
                ShowBanner("请先勾选需要改科的课件", true);
                return;
            }

            try
            {
                var origPaths = new string[selectedItems.Count];
                for (int i = 0; i < selectedItems.Count; i++)
                {
                    origPaths[i] = selectedItems[i].FullPath;
                }

                _libraryWatcher.MarkSelfPaths(origPaths);
                using (var dialog = new ReclassifyDialog(selectedItems, _rulesConfig, _effectiveLibraryRoot))
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK && dialog.BatchResult != null)
                    {
                        _libraryWatcher.MarkSelfPaths(origPaths);
                        BatchReclassifyResult batch = dialog.BatchResult;
                        for (int i = 0; i < batch.SucceededOriginalPaths.Count; i++)
                        {
                            _selectedPaths.Remove(batch.SucceededOriginalPaths[i]);
                        }

                        ReloadFromIndexAndReconcileInBackground(true, false);
                        ShowBanner(batch.StatusMessage, batch.FailedCount > 0);
                    }
                }
            }
            catch (Exception ex)
            {
                ShowBanner("批量改科失败：" + ex.Message, true);
            }
        }

        private void OnBatchLaunchClicked(object sender, EventArgs e)
        {
            List<SlideItem> selectedItems = CollectSelectedSlideItems();
            if (selectedItems.Count == 0)
            {
                ShowBanner("请先勾选需要放映的课件", true);
                return;
            }

            BatchLaunchResult result = SlideLauncher.LaunchSlideshowBatch(selectedItems);
            ShowBanner(result.StatusMessage, result.FailedCount > 0);
        }

        private List<SlideItem> CollectSelectedSlideItems()
        {
            var selected = new List<SlideItem>();
            if (_selectedPaths.Count == 0 || _allSlides == null)
            {
                return selected;
            }

            for (int i = 0; i < _allSlides.Count; i++)
            {
                SlideItem item = _allSlides[i];
                if (item != null && !string.IsNullOrWhiteSpace(item.FullPath) && _selectedPaths.Contains(item.FullPath.Trim()))
                {
                    selected.Add(item);
                }
            }

            return selected;
        }

        private void PruneMissingSelections()
        {
            if (_selectedPaths.Count == 0)
            {
                return;
            }

            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_allSlides != null)
            {
                for (int i = 0; i < _allSlides.Count; i++)
                {
                    SlideItem item = _allSlides[i];
                    if (item != null && !string.IsNullOrWhiteSpace(item.FullPath))
                    {
                        existing.Add(item.FullPath.Trim());
                    }
                }
            }

            _selectedPaths.RemoveWhere(path => !existing.Contains(path));
        }

        private void OnBannerClicked(object sender, EventArgs e)
        {
            _bannerTimer.Stop();
            _bannerPanel.Visible = false;
        }

        private void OnBannerTimerTick(object sender, EventArgs e)
        {
            _bannerTimer.Stop();
            _bannerPanel.Visible = false;
        }

        private sealed class RoundedBannerPanel : Panel
        {
            public const int CornerRadiusLogical = 12;

            private Color _cardFillColor = ColorHelper.SuccessBackground;
            private Color _cardBorderColor = ColorHelper.SuccessColor;
            private int _outerPadX;

            public RoundedBannerPanel()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);
                BackColor = ColorHelper.PageBackground;
            }

            public int OuterPadX
            {
                get { return _outerPadX; }
                set { _outerPadX = Math.Max(0, value); }
            }

            public void SetThemeColors(Color fillColor, Color borderColor)
            {
                _cardFillColor = fillColor;
                _cardBorderColor = borderColor;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(ColorHelper.PageBackground);

                float scale = DpiHelper.GetScale(this);
                int padV = DpiHelper.Scale(scale, 3);
                int x = Math.Min(_outerPadX, Math.Max(0, Width / 4));
                var cardRect = new Rectangle(
                    x,
                    padV,
                    Math.Max(8, Width - x * 2 - 1),
                    Math.Max(8, Height - padV * 2 - 1));
                int radius = DpiHelper.Scale(scale, CornerRadiusLogical);

                using (GraphicsPath cardPath = ColorHelper.CreateRoundedRectPath(cardRect, radius))
                using (var fillBrush = new SolidBrush(_cardFillColor))
                using (var borderPen = new Pen(_cardBorderColor, Math.Max(1.0f, scale)))
                {
                    g.FillPath(fillBrush, cardPath);
                    g.DrawPath(borderPen, cardPath);
                }
            }
        }
    }
}
