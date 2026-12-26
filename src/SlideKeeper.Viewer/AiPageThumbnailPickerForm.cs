// 全屏无边框缩略图选页窗体：顶部只读信息条（零按钮）、中部三态切换（墙/预览/文字列表）、底部操作栏（返回/切换/选这一页）与导出协调器接线
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 缩略图选页器中部三态视图枚举。
    /// </summary>
    public enum AiThumbnailPickerViewMode
    {
        Wall = 0,
        Preview = 1,
        List = 2
    }

    /// <summary>
    /// 选页窗体顶部只读条、内容区与底部操作栏几何布局快照（纯结构，可直接单测）。
    /// </summary>
    public struct AiThumbnailPickerChromeMetrics
    {
        public Size FormSize;
        public int TopBarHeight;
        public int BottomBarHeight;
        public Rectangle TopBarRect;
        public Rectangle ContentRect;
        public Rectangle BottomBarRect;
        public Rectangle BackButtonRect;
        public Rectangle RightButtonRect;
    }

    /// <summary>
    /// 文字列表单行展示模型（复用 AiPageRowDisplay 的首行与选中判定，并补充次行摘要）。
    /// </summary>
    public sealed class AiThumbnailTextListRowItem
    {
        public AiThumbnailTextListRowItem(AiPageRowDisplay baseDisplay, string secondLine)
        {
            BaseDisplay = baseDisplay ?? new AiPageRowDisplay(0, string.Empty, true, false);
            SecondLine = secondLine ?? string.Empty;
        }

        public AiPageRowDisplay BaseDisplay { get; private set; }
        public string SecondLine { get; private set; }

        public int PageNumber
        {
            get { return BaseDisplay.PageNumber; }
        }

        public string FirstLine
        {
            get { return BaseDisplay.DisplayText; }
        }

        public bool IsEmptyText
        {
            get { return BaseDisplay.IsEmptyText; }
        }

        public bool IsCurrent
        {
            get { return BaseDisplay.IsSelected; }
        }
    }

    /// <summary>
    /// 全屏选页窗体布局、按键状态流转、文本文案与降级判定纯函数集合（可直接无头单测）。
    /// </summary>
    public static class AiThumbnailPickerLayoutHelper
    {
        public const int TopBarMinHeightLogical = 58;
        public const int BottomBarMinHeightLogical = 92;
        public const int BottomButtonMinHeightLogical = 56;
        public const int PrimaryConfirmMinHeightLogical = 60;
        public const int PrimaryConfirmMinWidthLogical = 220;
        public const int OuterPadXLogical = 26;

        public const float TopTitleFontSizePt = 16.5F;
        public const float TopMetaFontSizePt = 13.5F;
        public const float BottomSecondaryButtonFontSizePt = 17F;
        public const float BottomPrimaryButtonFontSizePt = 19F;
        public const float ListPageBadgeFontSizePt = 15F;
        public const float ListLine1FontSizePt = 16F;
        public const float ListLine2FontSizePt = 13F;

        public const string BackButtonText = "返回";
        public const string SwitchToListButtonText = "文字列表";
        public const string SwitchToWallButtonText = "缩略图";
        public const string ConfirmPageButtonText = "选这一页";

        private static readonly string[] SupportedPresentationExtensions = new[]
        {
            ".pptx",
            ".ppt",
            ".ppsx",
            ".pps",
            ".dps"
        };

        public static Rectangle ComputeFullscreenModalBounds(
            Point ownerClientScreenOrigin,
            Size ownerClientSize,
            Rectangle fallbackBounds)
        {
            if (ownerClientSize.Width > 0 && ownerClientSize.Height > 0)
            {
                return new Rectangle(
                    ownerClientScreenOrigin.X,
                    ownerClientScreenOrigin.Y,
                    ownerClientSize.Width,
                    ownerClientSize.Height);
            }

            if (fallbackBounds.Width > 0 && fallbackBounds.Height > 0)
            {
                return fallbackBounds;
            }

            return new Rectangle(0, 0, 1280, 800);
        }

        public static Rectangle ComputeOwnerFullscreenModalBounds(Form owner, Rectangle fallbackBounds)
        {
            if (owner != null && !owner.IsDisposed)
            {
                Size clientSize = owner.ClientSize;
                if (clientSize.Width > 0 && clientSize.Height > 0)
                {
                    Point screenOrigin;
                    try
                    {
                        screenOrigin = owner.PointToScreen(Point.Empty);
                    }
                    catch
                    {
                        screenOrigin = owner.Location;
                    }

                    return ComputeFullscreenModalBounds(screenOrigin, clientSize, fallbackBounds);
                }
            }

            return ComputeFullscreenModalBounds(Point.Empty, Size.Empty, fallbackBounds);
        }

        public static AiThumbnailPickerChromeMetrics ComputeChromeLayout(
            int clientWidth,
            int clientHeight,
            float scale,
            float uiScaleFactor,
            AiThumbnailPickerViewMode mode,
            bool isTextListOnly,
            int backButtonWidth,
            int backButtonHeight,
            int rightButtonWidth,
            int rightButtonHeight)
        {
            float safeScale = Math.Max(1.0f, scale);
            float safeUiScale = Math.Max(1.0f, uiScaleFactor);
            int safeW = Math.Max(320, clientWidth);
            int safeH = Math.Max(240, clientHeight);

            int topH = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, TopBarMinHeightLogical);
            int minBottomH = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, BottomBarMinHeightLogical);
            int padY = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, 14);
            int padX = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, OuterPadXLogical);
            int gap = AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, 16);

            int safeBackW = Math.Max(AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, 112), backButtonWidth);
            int safeBackH = Math.Max(AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, BottomButtonMinHeightLogical), backButtonHeight);

            bool showRightButton = mode == AiThumbnailPickerViewMode.Preview || !isTextListOnly;
            int minRightW = mode == AiThumbnailPickerViewMode.Preview
                ? AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, PrimaryConfirmMinWidthLogical)
                : AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, 130);
            int minRightH = mode == AiThumbnailPickerViewMode.Preview
                ? AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, PrimaryConfirmMinHeightLogical)
                : AiPanelLayoutHelper.ScalePx(safeScale, safeUiScale, BottomButtonMinHeightLogical);
            int safeRightW = showRightButton ? Math.Max(minRightW, rightButtonWidth) : 0;
            int safeRightH = showRightButton ? Math.Max(minRightH, rightButtonHeight) : 0;

            int maxBtnH = Math.Max(safeBackH, safeRightH);
            int bottomH = Math.Max(minBottomH, maxBtnH + padY * 2);
            if (topH + bottomH + 80 > safeH)
            {
                bottomH = Math.Max(maxBtnH + 12, Math.Min(bottomH, safeH / 3));
                topH = Math.Max(40, Math.Min(topH, safeH - bottomH - 40));
            }

            if (showRightButton && safeW - padX * 2 < safeBackW + gap + safeRightW)
            {
                padX = Math.Max(DpiHelper.Scale(safeScale, 10), Math.Min(padX, Math.Max(8, (safeW - safeBackW - gap - safeRightW) / 2)));
                if (safeW - padX * 2 < safeBackW + gap + safeRightW)
                {
                    int availButtons = Math.Max(140, safeW - padX * 2 - gap);
                    int clampedBack = Math.Min(safeBackW, availButtons * 40 / 100);
                    safeBackW = Math.Max(72, clampedBack);
                    safeRightW = Math.Max(80, availButtons - safeBackW);
                }
            }

            int bottomBarY = Math.Max(topH + 1, safeH - bottomH);
            var topRect = new Rectangle(0, 0, safeW, topH);
            var bottomRect = new Rectangle(0, bottomBarY, safeW, safeH - bottomBarY);
            var contentRect = new Rectangle(0, topH, safeW, Math.Max(1, bottomBarY - topH));

            int backY = bottomRect.Y + Math.Max(2, (bottomRect.Height - safeBackH) / 2);
            var backRect = new Rectangle(padX, backY, safeBackW, Math.Min(bottomRect.Height - 4, safeBackH));

            Rectangle rightRect = Rectangle.Empty;
            if (showRightButton)
            {
                int rightY = bottomRect.Y + Math.Max(2, (bottomRect.Height - safeRightH) / 2);
                int rightX = Math.Max(backRect.Right + gap, safeW - padX - safeRightW);
                rightRect = new Rectangle(rightX, rightY, safeRightW, Math.Min(bottomRect.Height - 4, safeRightH));
            }

            return new AiThumbnailPickerChromeMetrics
            {
                FormSize = new Size(safeW, safeH),
                TopBarHeight = topRect.Height,
                BottomBarHeight = bottomRect.Height,
                TopBarRect = topRect,
                ContentRect = contentRect,
                BottomBarRect = bottomRect,
                BackButtonRect = backRect,
                RightButtonRect = rightRect
            };
        }

        public static bool ShouldUseTextListOnly(string filePath, AiThumbnailExportStatus status = null)
        {
            if (status != null && (status.ShouldFallbackToTextList || status.IsTimedOut))
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            string ext;
            try
            {
                ext = Path.GetExtension(filePath.Trim()) ?? string.Empty;
            }
            catch
            {
                ext = string.Empty;
            }

            if (string.IsNullOrEmpty(ext))
            {
                return false;
            }

            for (int i = 0; i < SupportedPresentationExtensions.Length; i++)
            {
                if (string.Equals(ext, SupportedPresentationExtensions[i], StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }

        public static AiThumbnailTextListRowItem BuildTextListRow(CoursePage page, int currentPageNumber)
        {
            AiPageRowDisplay baseDisplay = AiPanelLogic.FormatPageRow(page, currentPageNumber);
            string secondLine = baseDisplay.IsEmptyText
                ? string.Empty
                : ExtractPageSecondLine(page, baseDisplay.DisplayText);
            return new AiThumbnailTextListRowItem(baseDisplay, secondLine);
        }

        public static string ExtractPageSecondLine(CoursePage page, string firstLine)
        {
            if (page == null || string.IsNullOrWhiteSpace(page.Text))
            {
                return string.Empty;
            }

            string normalizedFirst = string.IsNullOrWhiteSpace(firstLine) ? string.Empty : firstLine.Trim();
            string[] lines = page.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            bool skippedFirst = false;

            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    continue;
                }

                if (!skippedFirst)
                {
                    skippedFirst = true;
                    if (string.IsNullOrEmpty(normalizedFirst)
                        || string.Equals(trimmed, normalizedFirst, StringComparison.Ordinal))
                    {
                        continue;
                    }
                }

                return trimmed.Length > 120 ? trimmed.Substring(0, 120) : trimmed;
            }

            return string.Empty;
        }

        public static string FormatProgressSummary(
            AiThumbnailExportStatus status,
            int readyCount,
            int totalPages,
            bool isTextListOnly)
        {
            if (isTextListOnly)
            {
                if (status != null && !string.IsNullOrWhiteSpace(status.StatusText))
                {
                    return status.StatusText;
                }

                return "已切换为文字列表";
            }

            if (status != null && !string.IsNullOrWhiteSpace(status.StatusText))
            {
                return status.StatusText;
            }

            int safeTotal = Math.Max(0, totalPages);
            int safeReady = Math.Max(0, Math.Min(safeTotal, readyCount));
            if (safeTotal > 0 && safeReady >= safeTotal)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "缩略图已就绪 {0} / {1}",
                    safeReady,
                    safeTotal);
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "正在生成缩略图 {0} / {1}",
                safeReady,
                safeTotal);
        }
    }

    /// <summary>
    /// 全屏无边框缩略图选页模态窗体：
    /// 顶部只读信息条（零可点控件）、中部三态（缩略图墙 / 大图预览 / 文字列表）、底部操作栏（「返回」/「文字列表」|「缩略图」/「选这一页」）。
    /// </summary>
    public sealed class AiPageThumbnailPickerForm : Form
    {
        private readonly string _filePath;
        private readonly string _displayFileName;
        private readonly List<CoursePage> _pages;
        private readonly Dictionary<int, CoursePage> _pagesByNumber = new Dictionary<int, CoursePage>();
        private readonly HashSet<int> _readyPages = new HashSet<int>();
        private readonly AiThumbnailCacheManager _cacheManager;
        private readonly AiThumbnailExportCoordinator _coordinator;
        private readonly Form _explicitOwner;

        private readonly ReadOnlyPickerTopBar _topBar;
        private readonly Panel _contentHost;
        private readonly AiThumbnailGridControl _gridControl;
        private readonly AiThumbnailPreviewControl _previewControl;
        private readonly AiThumbnailTextListControl _textListControl;
        private readonly PickerBottomActionBar _bottomBar;
        private readonly CapsuleButton _backButton;
        private readonly CapsuleButton _switchViewButton;
        private readonly CapsuleButton _confirmButton;

        private string _fingerprint;
        private int _currentPageNumber;
        private int _previewPageNumber;
        private AiThumbnailPickerViewMode _viewMode;
        private AiThumbnailPickerViewMode _previousPickMode;
        private bool _isTextListOnly;
        private bool _progressCompleted;
        private string _progressText = string.Empty;
        private bool _sessionStarted;
        private bool _coordinatorEventsAttached;

        private Font _secondaryBtnFont;
        private Font _primaryBtnFont;

        public AiPageThumbnailPickerForm(
            List<CoursePage> pages,
            int currentPage,
            AiThumbnailCacheManager cacheManager,
            AiThumbnailExportCoordinator coordinator)
            : this(string.Empty, pages, currentPage, cacheManager, coordinator, null, null)
        {
        }

        public AiPageThumbnailPickerForm(
            string filePath,
            List<CoursePage> pages,
            int currentPage,
            AiThumbnailCacheManager cacheManager,
            AiThumbnailExportCoordinator coordinator,
            string fingerprint = null,
            Form owner = null)
        {
            _filePath = string.IsNullOrWhiteSpace(filePath) ? string.Empty : filePath.Trim();
            _displayFileName = ResolveDisplayFileName(_filePath);
            _cacheManager = cacheManager;
            _coordinator = coordinator;
            _explicitOwner = owner;
            _pages = NormalizePages(pages);

            for (int i = 0; i < _pages.Count; i++)
            {
                CoursePage p = _pages[i];
                if (!_pagesByNumber.ContainsKey(p.PageNumber))
                {
                    _pagesByNumber[p.PageNumber] = p;
                }
            }

            _currentPageNumber = ResolveInitialCurrentPage(currentPage, _pages);
            _previewPageNumber = _currentPageNumber;
            _fingerprint = ResolveFingerprint(_filePath, fingerprint);
            AiThumbnailExportStatus initialStatus = _coordinator != null ? _coordinator.GetStatusSnapshot() : null;
            _isTextListOnly = AiThumbnailPickerLayoutHelper.ShouldUseTextListOnly(_filePath, null)
                || ShouldApplyCoordinatorFailureStatus(initialStatus, _fingerprint)
                || (_coordinator != null && _coordinator.IsFingerprintTimedOut(_fingerprint));
            _viewMode = _isTextListOnly ? AiThumbnailPickerViewMode.List : AiThumbnailPickerViewMode.Wall;
            _previousPickMode = _viewMode;

            CancelExportOnClose = true;
            CancelExportOnlyWhenCancelled = false;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            ContextMenuStrip = null;
            Text = _displayFileName;

            _secondaryBtnFont = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.BottomSecondaryButtonFontSizePt, FontStyle.Bold);
            _primaryBtnFont = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.BottomPrimaryButtonFontSizePt, FontStyle.Bold);

            _topBar = new ReadOnlyPickerTopBar();
            _contentHost = new Panel
            {
                ContextMenuStrip = null
            };

            _gridControl = new AiThumbnailGridControl
            {
                Dock = DockStyle.Fill,
                Visible = false
            };
            _gridControl.PageClicked += OnPageCellClicked;
            _gridControl.ViewportCenterPageChanged += OnGridViewportCenterPageChanged;

            _previewControl = new AiThumbnailPreviewControl
            {
                Dock = DockStyle.Fill,
                Visible = false
            };

            _textListControl = new AiThumbnailTextListControl
            {
                Dock = DockStyle.Fill,
                Visible = false
            };
            _textListControl.PageClicked += OnTextListRowClicked;

            _contentHost.Controls.Add(_gridControl);
            _contentHost.Controls.Add(_previewControl);
            _contentHost.Controls.Add(_textListControl);

            _bottomBar = new PickerBottomActionBar();
            _backButton = new CapsuleButton
            {
                Text = AiThumbnailPickerLayoutHelper.BackButtonText,
                MinHeightLogical = AiThumbnailPickerLayoutHelper.BottomButtonMinHeightLogical,
                HorizontalPaddingLogical = 28,
                BorderThicknessLogical = 1.5f,
                Font = _secondaryBtnFont
            };
            _backButton.Click += OnBackButtonClicked;

            _switchViewButton = new CapsuleButton
            {
                Text = AiThumbnailPickerLayoutHelper.SwitchToListButtonText,
                MinHeightLogical = AiThumbnailPickerLayoutHelper.BottomButtonMinHeightLogical,
                HorizontalPaddingLogical = 28,
                BorderThicknessLogical = 1.5f,
                Font = _secondaryBtnFont
            };
            _switchViewButton.Click += OnSwitchViewButtonClicked;

            _confirmButton = new CapsuleButton
            {
                Text = AiThumbnailPickerLayoutHelper.ConfirmPageButtonText,
                IsSelected = true,
                MinHeightLogical = AiThumbnailPickerLayoutHelper.PrimaryConfirmMinHeightLogical,
                FixedWidthLogical = AiThumbnailPickerLayoutHelper.PrimaryConfirmMinWidthLogical,
                HorizontalPaddingLogical = 44,
                BorderThicknessLogical = 0f,
                Font = _primaryBtnFont,
                Visible = false
            };
            _confirmButton.Click += OnConfirmButtonClicked;

            _bottomBar.Controls.Add(_backButton);
            _bottomBar.Controls.Add(_switchViewButton);
            _bottomBar.Controls.Add(_confirmButton);

            Controls.Add(_contentHost);
            Controls.Add(_topBar);
            Controls.Add(_bottomBar);

            InitializeInitialCacheAndData(initialStatus);
            RefreshTheme();
            SyncModeUi();
            ApplyChromeLayout();
        }

        public CoursePage SelectedPage { get; private set; }

        public int SelectedPageNumber
        {
            get { return SelectedPage != null ? SelectedPage.PageNumber : 0; }
        }

        public AiThumbnailPickerViewMode ViewMode
        {
            get { return _viewMode; }
        }

        public bool IsTextListOnly
        {
            get { return _isTextListOnly; }
        }

        public string FilePath
        {
            get { return _filePath; }
        }

        public string Fingerprint
        {
            get { return _fingerprint; }
        }

        /// <summary>
        /// 关闭窗体时是否通知协调器取消导出（默认 true；阶段 4 可按需覆盖）。
        /// </summary>
        public bool CancelExportOnClose { get; set; }

        /// <summary>
        /// 若为 true，则仅在取消/未选定关闭时取消导出，点击「选这一页」确认时不取消后台导出。
        /// </summary>
        public bool CancelExportOnlyWhenCancelled { get; set; }

        internal Control TopBarForTest
        {
            get { return _topBar; }
        }

        internal Panel BottomBarForTest
        {
            get { return _bottomBar; }
        }

        internal CapsuleButton BackButtonForTest
        {
            get { return _backButton; }
        }

        internal CapsuleButton SwitchViewButtonForTest
        {
            get { return _switchViewButton; }
        }

        internal CapsuleButton ConfirmButtonForTest
        {
            get { return _confirmButton; }
        }

        internal AiThumbnailGridControl GridControlForTest
        {
            get { return _gridControl; }
        }

        internal AiThumbnailPreviewControl PreviewControlForTest
        {
            get { return _previewControl; }
        }

        internal AiThumbnailTextListControl TextListControlForTest
        {
            get { return _textListControl; }
        }

        internal string ProgressTextForTest
        {
            get { return _progressText; }
        }

        public void CancelExport()
        {
            if (_coordinator != null)
            {
                _coordinator.Cancel();
            }
        }

        public void SwitchToWall()
        {
            if (_isTextListOnly)
            {
                SwitchToTextList();
                return;
            }

            _viewMode = AiThumbnailPickerViewMode.Wall;
            _previousPickMode = AiThumbnailPickerViewMode.Wall;
            SyncModeUi();
            _gridControl.ScrollToPage(_previewPageNumber > 0 ? _previewPageNumber : _currentPageNumber);
        }

        internal void ForceTextListOnlyMode(AiThumbnailExportStatus status = null)
        {
            _isTextListOnly = true;
            _progressCompleted = false;
            _viewMode = AiThumbnailPickerViewMode.List;
            _previousPickMode = AiThumbnailPickerViewMode.List;
            _progressText = AiThumbnailPickerLayoutHelper.FormatProgressSummary(
                status,
                _readyPages.Count,
                _pages.Count,
                true);
            SyncModeUi();
            _textListControl.EnsurePageVisible(_previewPageNumber > 0 ? _previewPageNumber : _currentPageNumber);
        }

        public void SwitchToTextList()
        {
            _viewMode = AiThumbnailPickerViewMode.List;
            _previousPickMode = AiThumbnailPickerViewMode.List;
            SyncModeUi();
            _textListControl.EnsurePageVisible(_previewPageNumber > 0 ? _previewPageNumber : _currentPageNumber);
        }

        public void OpenPreview(int pageNumber)
        {
            CoursePage page = FindPage(pageNumber);
            if (page == null)
            {
                return;
            }

            if (_viewMode != AiThumbnailPickerViewMode.Preview)
            {
                _previousPickMode = _viewMode;
            }

            _previewPageNumber = page.PageNumber;
            _viewMode = AiThumbnailPickerViewMode.Preview;
            _previewControl.SetPage(page, _fingerprint, _cacheManager);
            SyncModeUi();

            if (!_isTextListOnly && _coordinator != null)
            {
                _coordinator.PrioritizePage(page.PageNumber);
            }
        }

        public void RefreshTheme()
        {
            AppTheme theme = ThemeManager.Current;
            BackColor = theme.AiThumbPickerBackground;
            _contentHost.BackColor = theme.AiThumbPickerBackground;

            _topBar.RefreshTheme();
            _gridControl.RefreshTheme();
            _previewControl.RefreshTheme();
            _textListControl.RefreshTheme();
            _bottomBar.RefreshTheme();

            _backButton.IsPill = theme.UsePillGeometry;
            _backButton.CornerRadiusLogical = theme.RowButtonCornerRadiusLogical;
            _backButton.UnselectedBackColor = theme.AiThumbSecondaryButtonFill;
            _backButton.UnselectedHoverBackColor = theme.AiThumbSecondaryButtonHoverFill;
            _backButton.UnselectedBorderColor = theme.AiThumbSecondaryButtonBorder;
            _backButton.UnselectedHoverBorderColor = theme.AiThumbCurrentBorder;
            _backButton.UnselectedForeColor = theme.AiThumbSecondaryButtonText;
            _backButton.UnselectedHoverForeColor = theme.AiThumbSecondaryButtonText;

            _switchViewButton.IsPill = theme.UsePillGeometry;
            _switchViewButton.CornerRadiusLogical = theme.RowButtonCornerRadiusLogical;
            _switchViewButton.UnselectedBackColor = theme.AiThumbSwitchButtonFill;
            _switchViewButton.UnselectedHoverBackColor = theme.AiThumbSwitchButtonHoverFill;
            _switchViewButton.UnselectedBorderColor = theme.AiThumbSwitchButtonBorder;
            _switchViewButton.UnselectedHoverBorderColor = theme.AiThumbCurrentBorder;
            _switchViewButton.UnselectedForeColor = theme.AiThumbSwitchButtonText;
            _switchViewButton.UnselectedHoverForeColor = theme.AiThumbSwitchButtonText;

            _confirmButton.IsPill = theme.UsePillGeometry;
            _confirmButton.CornerRadiusLogical = theme.RowButtonCornerRadiusLogical;
            _confirmButton.SelectedBackColor = theme.AiPrimaryButtonFill;
            _confirmButton.SelectedHoverBackColor = theme.AiPrimaryButtonHoverFill;
            _confirmButton.SelectedForeColor = theme.AiPrimaryButtonText;

            _backButton.Invalidate();
            _switchViewButton.Invalidate();
            _confirmButton.Invalidate();
            Invalidate();
        }

        public void RebuildFonts()
        {
            Font oldSec = _secondaryBtnFont;
            Font oldPri = _primaryBtnFont;

            _secondaryBtnFont = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.BottomSecondaryButtonFontSizePt, FontStyle.Bold);
            _primaryBtnFont = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.BottomPrimaryButtonFontSizePt, FontStyle.Bold);

            _backButton.Font = _secondaryBtnFont;
            _switchViewButton.Font = _secondaryBtnFont;
            _confirmButton.Font = _primaryBtnFont;

            if (oldSec != null && !ReferenceEquals(oldSec, _secondaryBtnFont)) oldSec.Dispose();
            if (oldPri != null && !ReferenceEquals(oldPri, _primaryBtnFont)) oldPri.Dispose();

            _topBar.RebuildFonts();
            _gridControl.RebuildFonts();
            _previewControl.RebuildFonts();
            _textListControl.RebuildFonts();
            ApplyChromeLayout();
        }

        internal void SimulateOpenLifecycleForTest()
        {
            SyncBoundsToOwner();
            ApplyChromeLayout();
            StartSessionIfNeeded();
        }

        internal bool HandleEscapeForTest()
        {
            return HandleEscapeKey();
        }

        internal void ConfirmCurrentPreviewForTest()
        {
            ConfirmPreviewSelection();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            SyncBoundsToOwner();
            ApplyChromeLayout();
            StartSessionIfNeeded();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SyncBoundsToOwner();
            ApplyChromeLayout();
            StartSessionIfNeeded();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ApplyChromeLayout();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((keyData & Keys.KeyCode) == Keys.Escape && HandleEscapeKey())
            {
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            DetachCoordinatorEvents();

            bool shouldCancel = CancelExportOnClose
                && (!CancelExportOnlyWhenCancelled || DialogResult != DialogResult.OK);
            if (shouldCancel)
            {
                CancelExport();
            }

            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DetachCoordinatorEvents();

                _gridControl.PageClicked -= OnPageCellClicked;
                _gridControl.ViewportCenterPageChanged -= OnGridViewportCenterPageChanged;
                _textListControl.PageClicked -= OnTextListRowClicked;
                _backButton.Click -= OnBackButtonClicked;
                _switchViewButton.Click -= OnSwitchViewButtonClicked;
                _confirmButton.Click -= OnConfirmButtonClicked;

                _gridControl.Dispose();
                _previewControl.Dispose();
                _textListControl.Dispose();
                _contentHost.Dispose();
                _topBar.Dispose();
                _backButton.Dispose();
                _switchViewButton.Dispose();
                _confirmButton.Dispose();
                _bottomBar.Dispose();

                if (_secondaryBtnFont != null) _secondaryBtnFont.Dispose();
                if (_primaryBtnFont != null) _primaryBtnFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private void InitializeInitialCacheAndData(AiThumbnailExportStatus initialStatus)
        {
            if (_cacheManager != null && AiThumbnailCacheManager.IsValidFingerprint(_fingerprint))
            {
                List<int> cached = _cacheManager.GetCachedPages(_fingerprint, touchDeck: false);
                for (int i = 0; i < cached.Count; i++)
                {
                    if (_pagesByNumber.ContainsKey(cached[i]))
                    {
                        _readyPages.Add(cached[i]);
                    }
                }
            }

            _gridControl.SetPages(_pages, _currentPageNumber, _fingerprint, _cacheManager);

            var rows = new List<AiThumbnailTextListRowItem>(_pages.Count);
            for (int i = 0; i < _pages.Count; i++)
            {
                rows.Add(AiThumbnailPickerLayoutHelper.BuildTextListRow(_pages[i], _currentPageNumber));
            }
            _textListControl.SetRows(rows);

            AiThumbnailExportStatus statusForSummary = ShouldUseInitialStatusForSummary(initialStatus, _fingerprint)
                ? initialStatus
                : null;
            _progressCompleted = !_isTextListOnly
                && ((statusForSummary != null && statusForSummary.IsCompleted)
                    || (_pages.Count > 0 && _readyPages.Count >= _pages.Count));
            _progressText = AiThumbnailPickerLayoutHelper.FormatProgressSummary(
                statusForSummary,
                _readyPages.Count,
                _pages.Count,
                _isTextListOnly);
        }

        private static bool ShouldApplyCoordinatorFailureStatus(AiThumbnailExportStatus status, string fingerprint)
        {
            if (status == null)
            {
                return false;
            }

            if (status.IsComUnavailable)
            {
                return true;
            }

            return (status.ShouldFallbackToTextList || status.IsTimedOut)
                && (status.IsTimedOut || status.ReadyCount == 0)
                && IsStatusForFingerprint(status, fingerprint);
        }

        private static bool IsStatusForFingerprint(AiThumbnailExportStatus status, string fingerprint)
        {
            return status != null
                && (string.IsNullOrWhiteSpace(status.Fingerprint)
                    || string.IsNullOrWhiteSpace(fingerprint)
                    || string.Equals(status.Fingerprint.Trim(), fingerprint.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private static bool ShouldUseInitialStatusForSummary(AiThumbnailExportStatus status, string fingerprint)
        {
            if (status == null)
            {
                return false;
            }

            if (ShouldApplyCoordinatorFailureStatus(status, fingerprint))
            {
                return true;
            }

            return !string.IsNullOrWhiteSpace(status.Fingerprint)
                && !string.IsNullOrWhiteSpace(fingerprint)
                && string.Equals(status.Fingerprint.Trim(), fingerprint.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private void StartSessionIfNeeded()
        {
            if (_sessionStarted)
            {
                return;
            }

            _sessionStarted = true;
            _gridControl.ScrollToPage(_currentPageNumber);
            _textListControl.EnsurePageVisible(_currentPageNumber);

            if (_isTextListOnly || _coordinator == null || _pages.Count == 0)
            {
                return;
            }

            AttachCoordinatorEvents();

            if (!string.IsNullOrWhiteSpace(_filePath) && AiThumbnailCacheManager.IsValidFingerprint(_fingerprint))
            {
                _coordinator.EnsureStarted(_filePath, _fingerprint, _pages.Count, _currentPageNumber);
            }
        }

        private void AttachCoordinatorEvents()
        {
            if (_coordinator == null || _coordinatorEventsAttached)
            {
                return;
            }

            _coordinatorEventsAttached = true;
            _coordinator.PageReady += OnCoordinatorPageReady;
            _coordinator.StatusChanged += OnCoordinatorStatusChanged;
            _coordinator.ExportCompleted += OnCoordinatorExportCompleted;
            _coordinator.ExportFailed += OnCoordinatorExportFailed;
        }

        private void DetachCoordinatorEvents()
        {
            if (_coordinator == null || !_coordinatorEventsAttached)
            {
                return;
            }

            _coordinatorEventsAttached = false;
            _coordinator.PageReady -= OnCoordinatorPageReady;
            _coordinator.StatusChanged -= OnCoordinatorStatusChanged;
            _coordinator.ExportCompleted -= OnCoordinatorExportCompleted;
            _coordinator.ExportFailed -= OnCoordinatorExportFailed;
        }

        private void OnCoordinatorPageReady(int pageNumber)
        {
            MarshalToUi(() =>
            {
                if (_isTextListOnly)
                {
                    return;
                }

                if (_pagesByNumber.ContainsKey(pageNumber))
                {
                    _readyPages.Add(pageNumber);
                }

                _gridControl.NotifyPageReady(pageNumber);
                _previewControl.RefreshPage(pageNumber);
                UpdateTopBarState();
            });
        }

        private void OnCoordinatorStatusChanged(AiThumbnailExportStatus status)
        {
            MarshalToUi(() =>
            {
                if (status != null && !IsStatusForFingerprint(status, _fingerprint) && !status.IsComUnavailable)
                {
                    return;
                }

                if (ShouldApplyCoordinatorFailureStatus(status, _fingerprint))
                {
                    ApplyFallbackFromCoordinator(status);
                    return;
                }

                if (_isTextListOnly)
                {
                    return;
                }

                ApplyCoordinatorStatus(status);
            });
        }

        private void OnCoordinatorExportCompleted(AiThumbnailExportStatus status)
        {
            MarshalToUi(() =>
            {
                if (_isTextListOnly)
                {
                    return;
                }

                _progressCompleted = true;
                ApplyCoordinatorStatus(status);
            });
        }

        private void OnCoordinatorExportFailed(AiThumbnailExportStatus status)
        {
            MarshalToUi(() =>
            {
                if (status != null && !IsStatusForFingerprint(status, _fingerprint) && !status.IsComUnavailable)
                {
                    return;
                }

                if (status != null && (status.ShouldFallbackToTextList || status.IsTimedOut))
                {
                    ApplyFallbackFromCoordinator(status);
                    return;
                }

                if (!_isTextListOnly)
                {
                    ApplyCoordinatorStatus(status);
                }
            });
        }

        private void ApplyFallbackFromCoordinator(AiThumbnailExportStatus status)
        {
            _isTextListOnly = true;
            _progressCompleted = false;
            ApplyCoordinatorStatus(status);
            if (_viewMode == AiThumbnailPickerViewMode.Wall)
            {
                SwitchToTextList();
            }
            else
            {
                SyncModeUi();
            }
        }

        private void ApplyCoordinatorStatus(AiThumbnailExportStatus status)
        {
            if (status != null && status.IsCompleted)
            {
                _progressCompleted = true;
            }

            if (status != null && (status.ShouldFallbackToTextList || status.IsTimedOut))
            {
                _isTextListOnly = true;
            }

            _progressText = AiThumbnailPickerLayoutHelper.FormatProgressSummary(
                status,
                _readyPages.Count,
                _pages.Count,
                _isTextListOnly);
            UpdateTopBarState();
        }

        private void MarshalToUi(Action action)
        {
            if (action == null || IsDisposed)
            {
                return;
            }

            if (IsHandleCreated && InvokeRequired)
            {
                try
                {
                    BeginInvoke((MethodInvoker)(() =>
                    {
                        if (!IsDisposed)
                        {
                            action();
                        }
                    }));
                }
                catch
                {
                }

                return;
            }

            action();
        }

        private void SyncBoundsToOwner()
        {
            Form ownerForm = Owner ?? _explicitOwner;
            Rectangle fallback = ResolveFallbackScreenBounds();
            Rectangle targetBounds = AiThumbnailPickerLayoutHelper.ComputeOwnerFullscreenModalBounds(ownerForm, fallback);
            if (Bounds != targetBounds)
            {
                Bounds = targetBounds;
            }
        }

        private Rectangle ResolveFallbackScreenBounds()
        {
            try
            {
                Screen target = Screen.FromPoint(Cursor.Position);
                if (target != null && target.WorkingArea.Width > 0 && target.WorkingArea.Height > 0)
                {
                    return target.WorkingArea;
                }
            }
            catch
            {
            }

            return new Rectangle(0, 0, 1280, 800);
        }

        private void SyncModeUi()
        {
            _gridControl.Visible = _viewMode == AiThumbnailPickerViewMode.Wall;
            _previewControl.Visible = _viewMode == AiThumbnailPickerViewMode.Preview;
            _textListControl.Visible = _viewMode == AiThumbnailPickerViewMode.List;

            _backButton.Visible = true;
            _backButton.Text = AiThumbnailPickerLayoutHelper.BackButtonText;

            if (_viewMode == AiThumbnailPickerViewMode.Preview)
            {
                _switchViewButton.Visible = false;
                _confirmButton.Visible = true;
            }
            else
            {
                _confirmButton.Visible = false;
                _switchViewButton.Visible = !_isTextListOnly;
                _switchViewButton.Text = _viewMode == AiThumbnailPickerViewMode.Wall
                    ? AiThumbnailPickerLayoutHelper.SwitchToListButtonText
                    : AiThumbnailPickerLayoutHelper.SwitchToWallButtonText;
            }

            UpdateTopBarState();
            ApplyChromeLayout();
        }

        private void UpdateTopBarState()
        {
            string primaryTitle;
            string metaText;
            string rightProgress = _progressText;

            if (_viewMode == AiThumbnailPickerViewMode.Preview)
            {
                primaryTitle = string.Format(
                    CultureInfo.InvariantCulture,
                    "第 {0} 页 / 共 {1} 页",
                    Math.Max(1, _previewPageNumber),
                    _pages.Count);
                metaText = _displayFileName;
            }
            else if (_viewMode == AiThumbnailPickerViewMode.List)
            {
                primaryTitle = _displayFileName;
                metaText = string.Format(
                    CultureInfo.InvariantCulture,
                    "共 {0} 页 · 文字列表",
                    _pages.Count);
            }
            else
            {
                primaryTitle = _displayFileName;
                metaText = string.Format(
                    CultureInfo.InvariantCulture,
                    "共 {0} 页",
                    _pages.Count);
            }

            _topBar.UpdateInfo(primaryTitle, metaText, rightProgress, _progressCompleted);
        }

        private void ApplyChromeLayout()
        {
            if (IsDisposed || ClientSize.Width <= 0 || ClientSize.Height <= 0)
            {
                return;
            }

            _backButton.UpdateAutoMetrics();
            _switchViewButton.UpdateAutoMetrics();
            _confirmButton.UpdateAutoMetrics();

            CapsuleButton activeRight = _viewMode == AiThumbnailPickerViewMode.Preview
                ? _confirmButton
                : _switchViewButton;

            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;
            AiThumbnailPickerChromeMetrics metrics = AiThumbnailPickerLayoutHelper.ComputeChromeLayout(
                ClientSize.Width,
                ClientSize.Height,
                scale,
                uiScale,
                _viewMode,
                _isTextListOnly,
                _backButton.Width,
                _backButton.Height,
                activeRight.Width,
                activeRight.Height);

            _topBar.SetBounds(metrics.TopBarRect.X, metrics.TopBarRect.Y, metrics.TopBarRect.Width, metrics.TopBarRect.Height);
            _contentHost.SetBounds(metrics.ContentRect.X, metrics.ContentRect.Y, metrics.ContentRect.Width, metrics.ContentRect.Height);
            _bottomBar.SetBounds(metrics.BottomBarRect.X, metrics.BottomBarRect.Y, metrics.BottomBarRect.Width, metrics.BottomBarRect.Height);

            // 按钮坐标在 _bottomBar 局部坐标系内（Y 相对 _bottomBar.Top）
            _backButton.SetBounds(
                metrics.BackButtonRect.X,
                metrics.BackButtonRect.Y - metrics.BottomBarRect.Y,
                metrics.BackButtonRect.Width,
                metrics.BackButtonRect.Height);

            if (!metrics.RightButtonRect.IsEmpty && activeRight.Visible)
            {
                activeRight.SetBounds(
                    metrics.RightButtonRect.X,
                    metrics.RightButtonRect.Y - metrics.BottomBarRect.Y,
                    metrics.RightButtonRect.Width,
                    metrics.RightButtonRect.Height);
            }
        }

        private bool HandleEscapeKey()
        {
            if (_viewMode == AiThumbnailPickerViewMode.Preview)
            {
                ReturnFromPreview();
                return true;
            }

            SelectedPage = null;
            DialogResult = DialogResult.Cancel;
            Close();
            return true;
        }

        private void ReturnFromPreview()
        {
            if (_isTextListOnly || _previousPickMode == AiThumbnailPickerViewMode.List)
            {
                SwitchToTextList();
            }
            else
            {
                SwitchToWall();
            }
        }

        private void ConfirmPreviewSelection()
        {
            CoursePage chosen = FindPage(_previewPageNumber);
            if (chosen == null)
            {
                return;
            }

            SelectedPage = chosen;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void OnPageCellClicked(object sender, int pageNumber)
        {
            OpenPreview(pageNumber);
        }

        private void OnTextListRowClicked(object sender, int pageNumber)
        {
            OpenPreview(pageNumber);
        }

        private void OnGridViewportCenterPageChanged(object sender, int centerPage)
        {
            if (!_isTextListOnly && _coordinator != null && _viewMode == AiThumbnailPickerViewMode.Wall)
            {
                _coordinator.PrioritizePage(centerPage);
            }
        }

        private void OnBackButtonClicked(object sender, EventArgs e)
        {
            HandleEscapeKey();
        }

        private void OnSwitchViewButtonClicked(object sender, EventArgs e)
        {
            if (_viewMode == AiThumbnailPickerViewMode.Wall)
            {
                SwitchToTextList();
            }
            else if (_viewMode == AiThumbnailPickerViewMode.List)
            {
                SwitchToWall();
            }
        }

        private void OnConfirmButtonClicked(object sender, EventArgs e)
        {
            ConfirmPreviewSelection();
        }

        private CoursePage FindPage(int pageNumber)
        {
            CoursePage page;
            return _pagesByNumber.TryGetValue(pageNumber, out page) ? page : null;
        }

        private static List<CoursePage> NormalizePages(List<CoursePage> pages)
        {
            var result = new List<CoursePage>();
            if (pages == null)
            {
                return result;
            }

            for (int i = 0; i < pages.Count; i++)
            {
                CoursePage p = pages[i];
                if (p == null)
                {
                    continue;
                }

                if (p.PageNumber <= 0)
                {
                    p.PageNumber = i + 1;
                }

                result.Add(p);
            }

            return result;
        }

        private static int ResolveInitialCurrentPage(int requestedPage, List<CoursePage> pages)
        {
            if (pages == null || pages.Count == 0)
            {
                return 0;
            }

            for (int i = 0; i < pages.Count; i++)
            {
                if (pages[i].PageNumber == requestedPage)
                {
                    return requestedPage;
                }
            }

            return pages[0].PageNumber;
        }

        private static string ResolveDisplayFileName(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return "课件选页";
            }

            string formatted = SlideDisplayHelper.FormatDisplayName(filePath);
            return string.IsNullOrWhiteSpace(formatted) ? Path.GetFileName(filePath) : formatted;
        }

        private static string ResolveFingerprint(string filePath, string explicitFingerprint)
        {
            if (!string.IsNullOrWhiteSpace(explicitFingerprint))
            {
                string trimmed = explicitFingerprint.Trim();
                if (AiThumbnailCacheManager.IsValidFingerprint(trimmed))
                {
                    return trimmed;
                }
            }

            if (!string.IsNullOrWhiteSpace(filePath))
            {
                string computed;
                if (AiThumbnailCacheManager.TryComputeFileFingerprint(filePath, out computed))
                {
                    return computed;
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// 顶部只读信息条：纯自绘且零子控件（绝不放置关闭按钮或任何可点控件）。
        /// </summary>
        private sealed class ReadOnlyPickerTopBar : Control
        {
            private Font _titleFont;
            private Font _metaFont;
            private string _title = string.Empty;
            private string _meta = string.Empty;
            private string _progress = string.Empty;
            private bool _completed;

            public ReadOnlyPickerTopBar()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);

                TabStop = false;
                Cursor = Cursors.Default;
                ContextMenuStrip = null;
                _titleFont = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.TopTitleFontSizePt, FontStyle.Bold);
                _metaFont = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.TopMetaFontSizePt, FontStyle.Regular);
                RefreshTheme();
            }

            public void UpdateInfo(string title, string meta, string progress, bool completed)
            {
                _title = title ?? string.Empty;
                _meta = meta ?? string.Empty;
                _progress = progress ?? string.Empty;
                _completed = completed;
                Invalidate();
            }

            public void RefreshTheme()
            {
                BackColor = ThemeManager.Current.AiThumbPickerTopBarBackground;
                Invalidate();
            }

            public void RebuildFonts()
            {
                Font oldTitle = _titleFont;
                Font oldMeta = _metaFont;
                _titleFont = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.TopTitleFontSizePt, FontStyle.Bold);
                _metaFont = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.TopMetaFontSizePt, FontStyle.Regular);
                if (oldTitle != null && !ReferenceEquals(oldTitle, _titleFont)) oldTitle.Dispose();
                if (oldMeta != null && !ReferenceEquals(oldMeta, _metaFont)) oldMeta.Dispose();
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                AppTheme theme = ThemeManager.Current;
                Graphics g = e.Graphics;
                g.Clear(theme.AiThumbPickerTopBarBackground);

                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, AiThumbnailPickerLayoutHelper.OuterPadXLogical);
                int gap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 14);
                int divH = Math.Max(1, DpiHelper.Scale(scale, 1));

                using (var divBrush = new SolidBrush(theme.AiThumbPickerDivider))
                {
                    g.FillRectangle(divBrush, 0, Math.Max(0, Height - divH), Width, divH);
                }

                TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                int rightBound = Math.Max(padX + 40, Width - padX);

                if (!string.IsNullOrEmpty(_progress))
                {
                    Size progSize = TextRenderer.MeasureText(g, _progress, _metaFont, new Size(Width / 2, Height), measureFlags);
                    int progW = Math.Min(Width / 2, progSize.Width + 4);
                    int progX = Math.Max(padX, rightBound - progW);
                    Color progColor = _completed ? theme.AiThumbProgressCompletedText : theme.AiThumbProgressText;
                    TextRenderer.DrawText(
                        g,
                        _progress,
                        _metaFont,
                        new Rectangle(progX, 0, progW, Height - divH),
                        progColor,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    rightBound = Math.Max(padX + 40, progX - gap);
                }

                int cursorX = padX;
                if (!string.IsNullOrEmpty(_title))
                {
                    Size titleSize = TextRenderer.MeasureText(g, _title, _titleFont, new Size(Math.Max(40, rightBound - cursorX), Height), measureFlags);
                    int titleW = Math.Min(Math.Max(40, rightBound - cursorX), titleSize.Width + 4);
                    TextRenderer.DrawText(
                        g,
                        _title,
                        _titleFont,
                        new Rectangle(cursorX, 0, titleW, Height - divH),
                        theme.PrimaryText,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    cursorX += titleW + gap;
                }

                if (!string.IsNullOrEmpty(_meta) && cursorX + 20 < rightBound)
                {
                    TextRenderer.DrawText(
                        g,
                        _meta,
                        _metaFont,
                        new Rectangle(cursorX, 0, rightBound - cursorX, Height - divH),
                        theme.SecondaryText,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    if (_titleFont != null) _titleFont.Dispose();
                    if (_metaFont != null) _metaFont.Dispose();
                }

                base.Dispose(disposing);
            }
        }

        private sealed class PickerBottomActionBar : Panel
        {
            public PickerBottomActionBar()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);
                ContextMenuStrip = null;
                RefreshTheme();
            }

            public void RefreshTheme()
            {
                BackColor = ThemeManager.Current.AiThumbPickerBottomBarBackground;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                AppTheme theme = ThemeManager.Current;
                Graphics g = e.Graphics;
                g.Clear(theme.AiThumbPickerBottomBarBackground);

                int divH = Math.Max(1, DpiHelper.Scale(this, 1));
                using (var divBrush = new SolidBrush(theme.AiThumbPickerDivider))
                {
                    g.FillRectangle(divBrush, 0, 0, Width, divH);
                }
            }
        }

        /// <summary>
        /// 文字列表态视图：复用 AiPageRowDisplay 视觉与数据（行 = 页码 + 首行 + 次行，当前页高亮，点击进大图预览）。
        /// </summary>
        internal sealed class AiThumbnailTextListControl : Panel
        {
            private readonly VScrollBar _scrollBar;
            private readonly List<AiThumbnailTextListRowItem> _rows = new List<AiThumbnailTextListRowItem>();

            private Font _badgeFont;
            private Font _line1Font;
            private Font _line2Font;
            private Font _tagFont;
            private int _scrollOffsetY;
            private int _hoverIndex = -1;
            private int _pressedIndex = -1;
            private bool _mouseDown;
            private bool _isDragging;
            private int _dragStartY;
            private int _lastDragY;
            private bool _syncingScroll;

            public event EventHandler<int> PageClicked;

            public AiThumbnailTextListControl()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);
                SetStyle(ControlStyles.StandardDoubleClick, false);

                ContextMenuStrip = null;
                _badgeFont = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.ListPageBadgeFontSizePt, FontStyle.Bold);
                _line1Font = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.ListLine1FontSizePt, FontStyle.Bold);
                _line2Font = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.ListLine2FontSizePt, FontStyle.Regular);
                _tagFont = FontManager.CreateFont(AiThumbnailGridLayoutHelper.CurrentTagFontSizePt, FontStyle.Bold);

                _scrollBar = new VScrollBar
                {
                    Dock = DockStyle.Right,
                    Visible = false,
                    TabStop = false
                };
                _scrollBar.ValueChanged += OnScrollBarValueChanged;
                Controls.Add(_scrollBar);

                RefreshTheme();
            }

            public int RowCount
            {
                get { return _rows.Count; }
            }

            public void SetRows(IReadOnlyList<AiThumbnailTextListRowItem> rows)
            {
                _rows.Clear();
                if (rows != null)
                {
                    for (int i = 0; i < rows.Count; i++)
                    {
                        if (rows[i] != null)
                        {
                            _rows.Add(rows[i]);
                        }
                    }
                }

                _hoverIndex = -1;
                _pressedIndex = -1;
                _mouseDown = false;
                _isDragging = false;
                _scrollOffsetY = 0;
                SyncScrollBar();
                Invalidate();
            }

            public void EnsurePageVisible(int pageNumber)
            {
                int index = -1;
                for (int i = 0; i < _rows.Count; i++)
                {
                    if (_rows[i].PageNumber == pageNumber)
                    {
                        index = i;
                        break;
                    }
                }

                if (index < 0)
                {
                    return;
                }

                int pitch = GetRowPitch();
                int rowTop = GetTopPad() + index * pitch;
                int rowBottom = rowTop + GetRowHeight();
                int viewportH = Math.Max(1, ClientSize.Height);

                if (rowTop < _scrollOffsetY)
                {
                    _scrollOffsetY = Math.Max(0, rowTop - GetTopPad());
                }
                else if (rowBottom > _scrollOffsetY + viewportH)
                {
                    _scrollOffsetY = Math.Max(0, rowBottom + GetTopPad() - viewportH);
                }

                SyncScrollBar();
                Invalidate();
            }

            public void RefreshTheme()
            {
                BackColor = ThemeManager.Current.AiThumbPickerBackground;
                Invalidate();
            }

            public void RebuildFonts()
            {
                Font oldBadge = _badgeFont;
                Font oldLine1 = _line1Font;
                Font oldLine2 = _line2Font;
                Font oldTag = _tagFont;

                _badgeFont = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.ListPageBadgeFontSizePt, FontStyle.Bold);
                _line1Font = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.ListLine1FontSizePt, FontStyle.Bold);
                _line2Font = FontManager.CreateFont(AiThumbnailPickerLayoutHelper.ListLine2FontSizePt, FontStyle.Regular);
                _tagFont = FontManager.CreateFont(AiThumbnailGridLayoutHelper.CurrentTagFontSizePt, FontStyle.Bold);

                if (oldBadge != null && !ReferenceEquals(oldBadge, _badgeFont)) oldBadge.Dispose();
                if (oldLine1 != null && !ReferenceEquals(oldLine1, _line1Font)) oldLine1.Dispose();
                if (oldLine2 != null && !ReferenceEquals(oldLine2, _line2Font)) oldLine2.Dispose();
                if (oldTag != null && !ReferenceEquals(oldTag, _tagFont)) oldTag.Dispose();

                SyncScrollBar();
                Invalidate();
            }

            protected override void OnResize(EventArgs eventargs)
            {
                base.OnResize(eventargs);
                SyncScrollBar();
                Invalidate();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                if (e == null || e.Delta == 0 || !_scrollBar.Visible)
                {
                    return;
                }

                int pitch = GetRowPitch();
                int step = Math.Max(40, (int)Math.Round(pitch * 0.8));
                int delta = (int)Math.Round((-e.Delta / 120.0) * step);
                if (delta == 0)
                {
                    delta = e.Delta > 0 ? -step : step;
                }

                ScrollBy(delta);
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
                        _pressedIndex = -1;
                        Invalidate();
                    }

                    if (_isDragging)
                    {
                        int deltaY = screenY - _lastDragY;
                        _lastDragY = screenY;
                        if (deltaY != 0)
                        {
                            ScrollBy(-deltaY);
                        }
                    }

                    return;
                }

                int hit = HitTestRow(e.Y);
                Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
                if (_hoverIndex != hit)
                {
                    _hoverIndex = hit;
                    Invalidate();
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hoverIndex = -1;
                if (!_mouseDown)
                {
                    _pressedIndex = -1;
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
                _pressedIndex = HitTestRow(e.Y);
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
                int pressedIdx = _pressedIndex;
                _mouseDown = false;
                _isDragging = false;
                _pressedIndex = -1;
                Invalidate();

                if (wasDown && !wasDragging && ClientRectangle.Contains(e.Location))
                {
                    int releaseIdx = HitTestRow(e.Y);
                    if (releaseIdx >= 0 && releaseIdx == pressedIdx && releaseIdx < _rows.Count)
                    {
                        EventHandler<int> handler = PageClicked;
                        if (handler != null)
                        {
                            handler(this, _rows[releaseIdx].PageNumber);
                        }
                    }
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                AppTheme theme = ThemeManager.Current;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(theme.AiThumbPickerBackground);

                if (_rows.Count == 0 || ClientSize.Width <= 0 || ClientSize.Height <= 0)
                {
                    return;
                }

                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                int padX = AiPanelLayoutHelper.ScalePx(scale, uiScale, AiThumbnailPickerLayoutHelper.OuterPadXLogical);
                int topPad = GetTopPad();
                int rowH = GetRowHeight();
                int pitch = GetRowPitch();
                int viewportW = _scrollBar.Visible ? Math.Max(120, ClientSize.Width - _scrollBar.Width) : ClientSize.Width;
                int cardW = Math.Max(80, viewportW - padX * 2);

                int relTop = Math.Max(0, _scrollOffsetY - topPad);
                int relBottom = Math.Max(1, _scrollOffsetY + ClientSize.Height - topPad);
                int first = Math.Max(0, Math.Min(_rows.Count - 1, relTop / pitch));
                int last = Math.Max(first, Math.Min(_rows.Count - 1, relBottom / pitch));

                int cardRadius = DpiHelper.Scale(scale, 12);
                int innerPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 18);
                int badgeW = AiPanelLayoutHelper.ScalePx(scale, uiScale, 90);
                int badgeH = AiPanelLayoutHelper.ScalePx(scale, uiScale, 38);
                int badgeRadius = DpiHelper.Scale(scale, 7);
                int textGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 14);
                TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

                for (int i = first; i <= last; i++)
                {
                    AiThumbnailTextListRowItem row = _rows[i];
                    int rowY = topPad + i * pitch - _scrollOffsetY;
                    var cardRect = new Rectangle(padX, rowY, cardW, rowH);

                    bool isCurrent = row.IsCurrent;
                    bool isHovered = i == _hoverIndex;
                    bool isPressed = i == _pressedIndex;

                    Color fill = isCurrent
                        ? theme.AiPageSelectedRowBackground
                        : (isPressed
                            ? theme.AiCardPressedBackground
                            : (isHovered ? theme.AiThumbCellHoverBackground : theme.AiThumbCellBackground));
                    Color border = isCurrent || isHovered || isPressed
                        ? theme.AiThumbCurrentBorder
                        : theme.AiThumbCellBorder;
                    float borderW = isCurrent
                        ? Math.Max(1.8f, 2.0f * scale)
                        : Math.Max(1.2f, 1.4f * scale);

                    using (GraphicsPath cardPath = ColorHelper.CreateRoundedRectPath(cardRect, cardRadius))
                    using (var fillBrush = new SolidBrush(fill))
                    using (var borderPen = new Pen(border, borderW))
                    {
                        g.FillPath(fillBrush, cardPath);
                        g.DrawPath(borderPen, cardPath);
                    }

                    int badgeY = cardRect.Y + (cardRect.Height - badgeH) / 2;
                    var badgeRect = new Rectangle(cardRect.X + innerPadX, badgeY, badgeW, badgeH);
                    Color numBg = isCurrent ? theme.AiPageSelectedNumberBackground : theme.AiPageNumberBackground;
                    Color numFg = isCurrent ? theme.AiPageSelectedNumberText : theme.AiPageNumberText;
                    using (GraphicsPath badgePath = ColorHelper.CreateRoundedRectPath(badgeRect, badgeRadius))
                    using (var badgeBrush = new SolidBrush(numBg))
                    {
                        g.FillPath(badgeBrush, badgePath);
                    }

                    string badgeText = string.Format(CultureInfo.InvariantCulture, "第 {0} 页", row.PageNumber);
                    TextRenderer.DrawText(
                        g,
                        badgeText,
                        _badgeFont,
                        badgeRect,
                        numFg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                    int textRight = cardRect.Right - innerPadX;
                    if (isCurrent)
                    {
                        const string curTag = "当前页";
                        Size tagSize = TextRenderer.MeasureText(g, curTag, _tagFont, new Size(cardW, rowH), measureFlags);
                        int tagPadX = AiPanelLayoutHelper.ScalePx(scale, uiScale, 10);
                        int tagPadY = AiPanelLayoutHelper.ScalePx(scale, uiScale, 4);
                        int tagW = tagSize.Width + tagPadX * 2;
                        int tagH = Math.Min(rowH - 8, tagSize.Height + tagPadY * 2);
                        int tagX = cardRect.Right - innerPadX - tagW;
                        int tagY = cardRect.Y + (cardRect.Height - tagH) / 2;
                        if (tagX > badgeRect.Right + textGap + 40)
                        {
                            var tagRect = new Rectangle(tagX, tagY, tagW, tagH);
                            using (GraphicsPath tagPath = ColorHelper.CreateRoundedRectPath(tagRect, Math.Max(4, tagH / 2)))
                            using (var tagBrush = new SolidBrush(theme.AiThumbCurrentTagBackground))
                            {
                                g.FillPath(tagBrush, tagPath);
                            }

                            TextRenderer.DrawText(
                                g,
                                curTag,
                                _tagFont,
                                tagRect,
                                theme.AiThumbCurrentTagText,
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                            textRight = tagRect.Left - textGap;
                        }
                    }

                    int textX = badgeRect.Right + textGap;
                    int textW = Math.Max(20, textRight - textX);
                    int l1H = TextRenderer.MeasureText(g, "标题", _line1Font, new Size(textW, rowH), measureFlags).Height;
                    bool hasLine2 = !string.IsNullOrWhiteSpace(row.SecondLine);
                    Color l1Color = row.IsEmptyText ? theme.MutedText : theme.PrimaryText;

                    if (hasLine2)
                    {
                        int l2H = TextRenderer.MeasureText(g, "次行", _line2Font, new Size(textW, rowH), measureFlags).Height;
                        int lineGap = AiPanelLayoutHelper.ScalePx(scale, uiScale, 4);
                        int stackH = l1H + lineGap + l2H;
                        int stackTop = cardRect.Y + Math.Max(6, (cardRect.Height - stackH) / 2);

                        TextRenderer.DrawText(
                            g,
                            row.FirstLine,
                            _line1Font,
                            new Rectangle(textX, stackTop, textW, l1H),
                            l1Color,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                        TextRenderer.DrawText(
                            g,
                            row.SecondLine,
                            _line2Font,
                            new Rectangle(textX, stackTop + l1H + lineGap, textW, l2H),
                            theme.SecondaryText,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    }
                    else
                    {
                        TextRenderer.DrawText(
                            g,
                            row.FirstLine,
                            _line1Font,
                            new Rectangle(textX, cardRect.Y, textW, cardRect.Height),
                            l1Color,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    }
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _scrollBar.ValueChanged -= OnScrollBarValueChanged;
                    _scrollBar.Dispose();
                    if (_badgeFont != null) _badgeFont.Dispose();
                    if (_line1Font != null) _line1Font.Dispose();
                    if (_line2Font != null) _line2Font.Dispose();
                    if (_tagFont != null) _tagFont.Dispose();
                }

                base.Dispose(disposing);
            }

            private int GetTopPad()
            {
                return AiPanelLayoutHelper.ScalePx(DpiHelper.GetScale(this), FontManager.UiScaleFactor, 14);
            }

            private int GetRowHeight()
            {
                return AiPanelLayoutHelper.ScalePx(DpiHelper.GetScale(this), FontManager.UiScaleFactor, 82);
            }

            private int GetRowGap()
            {
                return AiPanelLayoutHelper.ScalePx(DpiHelper.GetScale(this), FontManager.UiScaleFactor, 10);
            }

            private int GetRowPitch()
            {
                return GetRowHeight() + GetRowGap();
            }

            private int HitTestRow(int y)
            {
                int topPad = GetTopPad();
                int rowH = GetRowHeight();
                int pitch = GetRowPitch();
                int relY = _scrollOffsetY + y - topPad;
                if (relY < 0)
                {
                    return -1;
                }

                int idx = relY / pitch;
                int within = relY % pitch;
                if (idx < 0 || idx >= _rows.Count || within > rowH)
                {
                    return -1;
                }

                return idx;
            }

            private void ScrollBy(int deltaY)
            {
                if (deltaY == 0 || !_scrollBar.Visible)
                {
                    return;
                }

                int totalH = GetTotalContentHeight();
                int viewportH = Math.Max(1, ClientSize.Height);
                VirtualScrollBarMetrics sb = VirtualListLayoutHelper.ComputeScrollBarMetrics(
                    totalH,
                    viewportH,
                    _scrollOffsetY + deltaY,
                    GetRowPitch() / 2);

                if (_scrollOffsetY != sb.ClampedOffsetY)
                {
                    _scrollOffsetY = sb.ClampedOffsetY;
                    SyncScrollBar();
                    Invalidate();
                }
            }

            private int GetTotalContentHeight()
            {
                if (_rows.Count == 0)
                {
                    return 0;
                }

                return GetTopPad() * 2 + _rows.Count * GetRowHeight() + (_rows.Count - 1) * GetRowGap();
            }

            private void SyncScrollBar()
            {
                int totalH = GetTotalContentHeight();
                int viewportH = Math.Max(1, ClientSize.Height);
                VirtualScrollBarMetrics sb = VirtualListLayoutHelper.ComputeScrollBarMetrics(
                    totalH,
                    viewportH,
                    _scrollOffsetY,
                    GetRowPitch() / 2);

                if (_scrollBar.Visible != sb.ShowScrollBar)
                {
                    _scrollBar.Visible = sb.ShowScrollBar;
                }

                _scrollOffsetY = sb.ClampedOffsetY;
                _syncingScroll = true;
                try
                {
                    _scrollBar.Minimum = sb.Minimum;
                    _scrollBar.Maximum = sb.Maximum;
                    _scrollBar.LargeChange = sb.LargeChange;
                    _scrollBar.SmallChange = sb.SmallChange;
                    int safeVal = Math.Max(sb.Minimum, Math.Min(sb.Maximum, sb.ClampedOffsetY));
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

            private void OnScrollBarValueChanged(object sender, EventArgs e)
            {
                if (_syncingScroll)
                {
                    return;
                }

                if (_scrollOffsetY != _scrollBar.Value)
                {
                    _scrollOffsetY = _scrollBar.Value;
                    Invalidate();
                }
            }
        }
    }
}
