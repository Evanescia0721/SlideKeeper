// 左侧边栏控件（v1.5.3 暖纸课堂，逻辑宽 300，底色 #EFEBE0，右 1px 分隔线 #E3DDCC）：衬线品牌区、圆角矩形可滚动导航区（选中陶土浅底+橙边橙字，未选中透明底墨字）、底部墨黑设置按钮与墨色描边字号分段切换
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    internal struct SidebarRect
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;

        public SidebarRect(int x, int y, int width, int height)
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

    internal struct SidebarLayoutMetrics
    {
        public int SidebarWidth;
        public int DividerWidth;
        public int HorizontalDividerHeight;
        public SidebarRect BrandRect;
        public SidebarRect NavViewportRect;
        public int NavContentHeight;
        public bool NavNeedsScroll;
        public SidebarRect FooterRect;
        public SidebarRect SettingsButtonRect;
        public SidebarRect ManualButtonRect;
        public SidebarRect FontLabelRect;
        public SidebarRect FontStandardRect;
        public SidebarRect FontLargeRect;
    }

    internal static class SidebarLayoutHelper
    {
        public const int SidebarWidthLogical = 300;
        public const int BrandHeightLogical = 92;
        public const int BrandPadXLogical = 28;
        public const int NavItemHeightLogical = 72;
        public const int NavItemGapLogical = 8;
        public const int NavPadXLogical = 16;
        public const int NavPadTopLogical = 18;
        public const int NavPadBottomLogical = 18;
        public const float NavFontSizePt = 20F;
        public const float SettingsButtonFontSizePt = 20F;
        public const float ManualButtonFontSizePt = 20F;
        public const float FontScaleButtonFontSizePt = 20F;
        public const int NavCornerRadiusLogical = 12;
        public const int NavBadgeCornerRadiusLogical = 8;
        public const int SettingsCornerRadiusLogical = 14;
        public const int ManualCornerRadiusLogical = 14;
        public const int FontScaleContainerCornerRadiusLogical = 12;
        public const int FontScaleCornerRadiusLogical = 9;
        public const int DividerThicknessLogical = 1;

        public static int ScalePx(float scale, float uiScaleFactor, int logicalPx)
        {
            int scaledByUi = FontFamilyResolver.ScaleLogicalPx(logicalPx, uiScaleFactor);
            return (int)Math.Round(scaledByUi * Math.Max(1.0f, scale));
        }

        public static SidebarLayoutMetrics ComputeLayoutMetrics(
            int totalHeight,
            float scale,
            float uiScaleFactor,
            int navItemCount,
            int settingsBtnHeight,
            int fontLabelHeight,
            int fontBtnHeight)
        {
            return ComputeLayoutMetrics(
                totalHeight,
                scale,
                uiScaleFactor,
                navItemCount,
                settingsBtnHeight,
                settingsBtnHeight,
                fontLabelHeight,
                fontBtnHeight);
        }

        public static SidebarLayoutMetrics ComputeLayoutMetrics(
            int totalHeight,
            float scale,
            float uiScaleFactor,
            int navItemCount,
            int settingsBtnHeight,
            int manualBtnHeight,
            int fontLabelHeight,
            int fontBtnHeight)
        {
            float safeScale = Math.Max(1.0f, scale);
            float safeUiScale = Math.Max(1.0f, uiScaleFactor);

            int sidebarW = ScalePx(safeScale, safeUiScale, SidebarWidthLogical);
            int dividerW = Math.Max(1, DpiHelper.Scale(safeScale, DividerThicknessLogical));
            int hDiv = Math.Max(1, DpiHelper.Scale(safeScale, DividerThicknessLogical));

            int contentW = Math.Max(120, sidebarW - dividerW);
            int brandH = ScalePx(safeScale, safeUiScale, BrandHeightLogical);
            var brandRect = new SidebarRect(0, 0, contentW, brandH);

            int footerPadX = ScalePx(safeScale, safeUiScale, 16);
            int footerPadTop = ScalePx(safeScale, safeUiScale, 14);
            int footerPadBottom = ScalePx(safeScale, safeUiScale, 18);
            int buttonGap = ScalePx(safeScale, safeUiScale, 10);
            int footerGap = ScalePx(safeScale, safeUiScale, 12);
            int labelGap = ScalePx(safeScale, safeUiScale, 8);
            int fontColGap = ScalePx(safeScale, safeUiScale, 10);

            int safeSettingsH = Math.Max(ScalePx(safeScale, safeUiScale, 52), settingsBtnHeight);
            int safeManualH = Math.Max(ScalePx(safeScale, safeUiScale, 52), manualBtnHeight);
            int safeFontLabelH = Math.Max(ScalePx(safeScale, safeUiScale, 20), fontLabelHeight);
            int safeFontBtnH = Math.Max(ScalePx(safeScale, safeUiScale, 54), fontBtnHeight);

            int footerInnerH = footerPadTop
                + safeSettingsH
                + buttonGap
                + safeManualH
                + footerGap
                + safeFontLabelH
                + labelGap
                + safeFontBtnH
                + footerPadBottom;
            int footerH = hDiv + footerInnerH;

            int safeTotalH = Math.Max(brandH + hDiv + footerH, totalHeight);
            int footerTop = safeTotalH - footerH;
            var footerRect = new SidebarRect(0, footerTop, contentW, footerH);

            int footerInnerW = Math.Max(80, contentW - footerPadX * 2);
            int curY = footerTop + hDiv + footerPadTop;
            var settingsRect = new SidebarRect(footerPadX, curY, footerInnerW, safeSettingsH);
            curY += safeSettingsH + buttonGap;

            var manualRect = new SidebarRect(footerPadX, curY, footerInnerW, safeManualH);
            curY += safeManualH + footerGap;

            int labelOffsetX = ScalePx(safeScale, safeUiScale, 10);
            var fontLabelRect = new SidebarRect(
                footerPadX + labelOffsetX,
                curY,
                Math.Max(40, footerInnerW - labelOffsetX * 2),
                safeFontLabelH);
            curY += safeFontLabelH + labelGap;

            int eachFontW = Math.Max(40, (footerInnerW - fontColGap) / 2);
            var fontStandardRect = new SidebarRect(footerPadX, curY, eachFontW, safeFontBtnH);
            var fontLargeRect = new SidebarRect(
                footerPadX + eachFontW + fontColGap,
                curY,
                Math.Max(40, footerInnerW - eachFontW - fontColGap),
                safeFontBtnH);

            int navTop = brandRect.Bottom + hDiv;
            int navViewportH = Math.Max(0, footerTop - navTop);
            var navViewportRect = new SidebarRect(0, navTop, contentW, navViewportH);

            int navPadTop = ScalePx(safeScale, safeUiScale, NavPadTopLogical);
            int navPadBottom = ScalePx(safeScale, safeUiScale, NavPadBottomLogical);
            int navItemH = ScalePx(safeScale, safeUiScale, NavItemHeightLogical);
            int navItemGap = ScalePx(safeScale, safeUiScale, NavItemGapLogical);
            int count = Math.Max(0, navItemCount);
            int navItemsH = count > 0
                ? count * navItemH + Math.Max(0, count - 1) * navItemGap
                : 0;
            int navContentH = navPadTop + navItemsH + navPadBottom;
            bool navNeedsScroll = navContentH > navViewportH;

            return new SidebarLayoutMetrics
            {
                SidebarWidth = sidebarW,
                DividerWidth = dividerW,
                HorizontalDividerHeight = hDiv,
                BrandRect = brandRect,
                NavViewportRect = navViewportRect,
                NavContentHeight = navContentH,
                NavNeedsScroll = navNeedsScroll,
                FooterRect = footerRect,
                SettingsButtonRect = settingsRect,
                ManualButtonRect = manualRect,
                FontLabelRect = fontLabelRect,
                FontStandardRect = fontStandardRect,
                FontLargeRect = fontLargeRect
            };
        }
    }

    internal sealed class SidebarPanel : Panel
    {
        private readonly ScrollableNavPanel _navScrollPanel;
        private readonly List<SidebarNavItemButton> _navButtons = new List<SidebarNavItemButton>();
        private readonly CapsuleButton _settingsButton;
        private readonly CapsuleButton _manualButton;
        private readonly Label _fontScaleLabel;
        private readonly CapsuleButton _standardFontButton;
        private readonly CapsuleButton _largeFontButton;

        private Font _brandTitleFont;
        private Font _brandSubFont;
        private Font _navFont;
        private Font _navSelectedFont;
        private Font _badgeFont;
        private Font _settingsFont;
        private Font _manualFont;
        private Font _fontLabelFont;
        private Font _fontScaleSelectedFont;
        private Font _fontScaleUnselectedFont;

        private string _selectedSubject = SlideQueryHelper.AllSubjectsLabel;
        private bool _todayNewSelected;
        private int _todayNewCount;
        private SidebarLayoutMetrics _lastMetrics;
        private bool _layoutInProgress;

        public event EventHandler<string> SubjectSelected;
        public event EventHandler TodayNewSelected;
        public event EventHandler SettingsClicked;
        public event EventHandler ManualClicked;
        public event EventHandler FontScaleToggleClicked;

        public SidebarPanel()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            Dock = DockStyle.Left;
            BackColor = ColorHelper.SidebarBackground;
            ContextMenuStrip = null;

            bool isLarge = AppConfig.IsLargeFontScale(FontManager.CurrentUiScaleName);

            _brandTitleFont = FontManager.CreateHeadingFont(18F, FontStyle.Bold);
            _brandSubFont = FontManager.CreateHeadingFont(15F, FontStyle.Regular);
            _navFont = FontManager.CreateFont(SidebarLayoutHelper.NavFontSizePt, UiFontWeight.Medium);
            _navSelectedFont = FontManager.CreateFont(SidebarLayoutHelper.NavFontSizePt, FontStyle.Bold);
            _badgeFont = FontManager.CreateFont(14F, FontStyle.Bold);
            _settingsFont = FontManager.CreateFont(SidebarLayoutHelper.SettingsButtonFontSizePt, FontStyle.Bold);
            _manualFont = FontManager.CreateFont(SidebarLayoutHelper.ManualButtonFontSizePt, FontStyle.Bold);
            _fontLabelFont = FontManager.CreateFont(14F, UiFontWeight.Medium);
            _fontScaleSelectedFont = FontManager.CreateFont(SidebarLayoutHelper.FontScaleButtonFontSizePt, FontStyle.Bold);
            _fontScaleUnselectedFont = FontManager.CreateFont(SidebarLayoutHelper.FontScaleButtonFontSizePt, FontStyle.Regular);

            _navScrollPanel = new ScrollableNavPanel
            {
                AutoScroll = true,
                BackColor = ColorHelper.SidebarBackground,
                ContextMenuStrip = null
            };
            _navScrollPanel.Resize += OnNavScrollPanelResize;

            AppTheme theme = ThemeManager.Current;
            _settingsButton = CreateSidebarFooterButton(
                "设置",
                theme.UsePillGeometry,
                theme.SettingsCornerRadiusLogical,
                CapsulePrefixIcon.SettingsGear,
                theme.SettingsButtonBorderThicknessLogical,
                theme.SettingsButtonFill,
                theme.SettingsButtonHoverFill,
                theme.SettingsButtonBorder,
                theme.SettingsButtonHoverBorder,
                theme.SettingsButtonText,
                theme.SettingsButtonHoverText,
                _settingsFont);
            _settingsButton.Click += OnSettingsButtonClick;

            _manualButton = CreateSidebarFooterButton(
                "使用说明",
                theme.UsePillGeometry,
                theme.ManualCornerRadiusLogical,
                CapsulePrefixIcon.ManualBook,
                theme.ManualButtonBorderThicknessLogical,
                theme.ManualButtonFill,
                theme.ManualButtonHoverFill,
                theme.ManualButtonBorder,
                theme.ManualButtonHoverBorder,
                theme.ManualButtonText,
                theme.ManualButtonHoverText,
                _manualFont);
            _manualButton.Click += OnManualButtonClick;

            _fontScaleLabel = new Label
            {
                AutoSize = false,
                UseMnemonic = false,
                BackColor = ColorHelper.SidebarBackground,
                ForeColor = ColorHelper.SecondaryText,
                Font = _fontLabelFont,
                Text = "字号",
                TextAlign = ContentAlignment.MiddleLeft
            };

            _standardFontButton = CreateFontScalePill("标准", !isLarge);
            _standardFontButton.Click += OnStandardFontButtonClick;

            _largeFontButton = CreateFontScalePill("大屏", isLarge);
            _largeFontButton.Click += OnLargeFontButtonClick;

            Controls.Add(_navScrollPanel);
            Controls.Add(_settingsButton);
            Controls.Add(_manualButton);
            Controls.Add(_fontScaleLabel);
            Controls.Add(_standardFontButton);
            Controls.Add(_largeFontButton);

            BuildSubjects(null);
            ApplyLayoutMetrics();
        }

        public string SelectedSubject
        {
            get { return _selectedSubject; }
            set
            {
                _selectedSubject = string.IsNullOrWhiteSpace(value)
                    ? SlideQueryHelper.AllSubjectsLabel
                    : value.Trim();
                SyncNavSelection();
            }
        }

        public bool IsTodayNewSelected
        {
            get { return _todayNewSelected; }
            set
            {
                _todayNewSelected = value;
                SyncNavSelection();
            }
        }

        public int TodayNewCount
        {
            get { return _todayNewCount; }
            set
            {
                int normalized = Math.Max(0, value);
                if (_todayNewCount != normalized)
                {
                    _todayNewCount = normalized;
                    for (int i = 0; i < _navButtons.Count; i++)
                    {
                        if (_navButtons[i].IsTodayNew)
                        {
                            _navButtons[i].TodayNewCount = normalized;
                        }
                    }
                }
            }
        }

        public void BuildSubjects(RulesConfig rulesConfig)
        {
            _navScrollPanel.SuspendLayout();
            ClearNavButtons();

            AddNavButton(SlideQueryHelper.AllSubjectsLabel, false);
            AddNavButton(SlideQueryHelper.TodayNewLabel, true);

            var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            added.Add(SlideQueryHelper.AllSubjectsLabel);
            added.Add(SlideQueryHelper.TodayNewLabel);

            if (rulesConfig != null && rulesConfig.Subjects != null)
            {
                for (int i = 0; i < rulesConfig.Subjects.Count; i++)
                {
                    SubjectRule rule = rulesConfig.Subjects[i];
                    if (rule == null || string.IsNullOrWhiteSpace(rule.Name))
                    {
                        continue;
                    }

                    string name = rule.Name.Trim();
                    if (string.Equals(name, ClassifierEngine.UnclassifiedSubject, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (added.Add(name))
                    {
                        AddNavButton(name, false);
                    }
                }
            }

            if (added.Add(ClassifierEngine.UnclassifiedSubject))
            {
                AddNavButton(ClassifierEngine.UnclassifiedSubject, false);
            }

            SyncNavSelection();
            _navScrollPanel.ResumeLayout(true);
            ApplyLayoutMetrics();
        }

        public void SyncFontScaleButtonState(string viewerFontScale)
        {
            bool isLarge = AppConfig.IsLargeFontScale(viewerFontScale);
            if (_standardFontButton.IsSelected == !isLarge && _largeFontButton.IsSelected == isLarge)
            {
                return;
            }

            ApplyFontScaleState(isLarge);
        }

        public void ApplyFontScale(string viewerFontScale)
        {
            bool isLarge = AppConfig.IsLargeFontScale(viewerFontScale);

            Font oldBrandTitle = _brandTitleFont;
            Font oldBrandSub = _brandSubFont;
            Font oldNav = _navFont;
            Font oldNavSel = _navSelectedFont;
            Font oldBadge = _badgeFont;
            Font oldSettings = _settingsFont;
            Font oldManual = _manualFont;
            Font oldFontLabel = _fontLabelFont;
            Font oldScaleSel = _fontScaleSelectedFont;
            Font oldScaleUnsel = _fontScaleUnselectedFont;

            Font nextBrandTitle = FontManager.CreateHeadingFont(18F, FontStyle.Bold);
            Font nextBrandSub = FontManager.CreateHeadingFont(15F, FontStyle.Regular);
            Font nextNav = FontManager.CreateFont(SidebarLayoutHelper.NavFontSizePt, UiFontWeight.Medium);
            Font nextNavSel = FontManager.CreateFont(SidebarLayoutHelper.NavFontSizePt, FontStyle.Bold);
            Font nextBadge = FontManager.CreateFont(14F, FontStyle.Bold);
            Font nextSettings = FontManager.CreateFont(SidebarLayoutHelper.SettingsButtonFontSizePt, FontStyle.Bold);
            Font nextManual = FontManager.CreateFont(SidebarLayoutHelper.ManualButtonFontSizePt, FontStyle.Bold);
            Font nextFontLabel = FontManager.CreateFont(14F, UiFontWeight.Medium);
            Font nextScaleSel = FontManager.CreateFont(SidebarLayoutHelper.FontScaleButtonFontSizePt, FontStyle.Bold);
            Font nextScaleUnsel = FontManager.CreateFont(SidebarLayoutHelper.FontScaleButtonFontSizePt, FontStyle.Regular);

            _brandTitleFont = nextBrandTitle;
            _brandSubFont = nextBrandSub;
            _navFont = nextNav;
            _navSelectedFont = nextNavSel;
            _badgeFont = nextBadge;
            _settingsFont = nextSettings;
            _manualFont = nextManual;
            _fontLabelFont = nextFontLabel;
            _fontScaleSelectedFont = nextScaleSel;
            _fontScaleUnselectedFont = nextScaleUnsel;

            _settingsButton.Font = nextSettings;
            _manualButton.Font = nextManual;
            _fontScaleLabel.Font = nextFontLabel;

            for (int i = 0; i < _navButtons.Count; i++)
            {
                _navButtons[i].UpdateFonts(nextNav, nextNavSel, nextBadge);
            }

            ApplyFontScaleState(isLarge);

            DisposeFontIfDifferent(oldBrandTitle, nextBrandTitle);
            DisposeFontIfDifferent(oldBrandSub, nextBrandSub);
            DisposeFontIfDifferent(oldNav, nextNav);
            DisposeFontIfDifferent(oldNavSel, nextNavSel);
            DisposeFontIfDifferent(oldBadge, nextBadge);
            DisposeFontIfDifferent(oldSettings, nextSettings);
            DisposeFontIfDifferent(oldManual, nextManual);
            DisposeFontIfDifferent(oldFontLabel, nextFontLabel);
            DisposeFontIfDifferent(oldScaleSel, nextScaleSel);
            DisposeFontIfDifferent(oldScaleUnsel, nextScaleUnsel);

            ApplyLayoutMetrics();
        }

        public void ApplyLayoutMetrics()
        {
            if (_layoutInProgress)
            {
                return;
            }

            _layoutInProgress = true;
            try
            {
                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;

                _settingsButton.UpdateAutoMetrics();
                _manualButton.UpdateAutoMetrics();
                _standardFontButton.UpdateAutoMetrics();
                _largeFontButton.UpdateAutoMetrics();

                int fontLabelH = MeasureLineHeight("字号", _fontLabelFont);
                int fontBtnH = Math.Max(_standardFontButton.Height, _largeFontButton.Height);
                int viewHeight = ClientSize.Height > 0
                    ? ClientSize.Height
                    : SidebarLayoutHelper.ScalePx(scale, uiScale, 800);

                SidebarLayoutMetrics metrics = SidebarLayoutHelper.ComputeLayoutMetrics(
                    viewHeight,
                    scale,
                    uiScale,
                    _navButtons.Count,
                    _settingsButton.Height,
                    _manualButton.Height,
                    fontLabelH,
                    fontBtnH);
                _lastMetrics = metrics;

                if (Width != metrics.SidebarWidth)
                {
                    Width = metrics.SidebarWidth;
                }

                _navScrollPanel.SetBounds(
                    metrics.NavViewportRect.X,
                    metrics.NavViewportRect.Y,
                    metrics.NavViewportRect.Width,
                    metrics.NavViewportRect.Height);

                _settingsButton.ApplyUnifiedSize(metrics.SettingsButtonRect.Width, metrics.SettingsButtonRect.Height);
                _settingsButton.SetBounds(
                    metrics.SettingsButtonRect.X,
                    metrics.SettingsButtonRect.Y,
                    metrics.SettingsButtonRect.Width,
                    metrics.SettingsButtonRect.Height);

                _manualButton.ApplyUnifiedSize(metrics.ManualButtonRect.Width, metrics.ManualButtonRect.Height);
                _manualButton.SetBounds(
                    metrics.ManualButtonRect.X,
                    metrics.ManualButtonRect.Y,
                    metrics.ManualButtonRect.Width,
                    metrics.ManualButtonRect.Height);

                _fontScaleLabel.SetBounds(
                    metrics.FontLabelRect.X,
                    metrics.FontLabelRect.Y,
                    metrics.FontLabelRect.Width,
                    metrics.FontLabelRect.Height);

                _standardFontButton.ApplyUnifiedSize(metrics.FontStandardRect.Width, metrics.FontStandardRect.Height);
                _standardFontButton.SetBounds(
                    metrics.FontStandardRect.X,
                    metrics.FontStandardRect.Y,
                    metrics.FontStandardRect.Width,
                    metrics.FontStandardRect.Height);

                _largeFontButton.ApplyUnifiedSize(metrics.FontLargeRect.Width, metrics.FontLargeRect.Height);
                _largeFontButton.SetBounds(
                    metrics.FontLargeRect.X,
                    metrics.FontLargeRect.Y,
                    metrics.FontLargeRect.Width,
                    metrics.FontLargeRect.Height);

                LayoutNavItems(scale, uiScale);
                Invalidate();
            }
            finally
            {
                _layoutInProgress = false;
            }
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
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(ColorHelper.SidebarBackground);

            float scale = DpiHelper.GetScale(this);
            float uiScale = FontManager.UiScaleFactor;

            SidebarLayoutMetrics metrics = _lastMetrics;
            if (metrics.SidebarWidth <= 0)
            {
                metrics = SidebarLayoutHelper.ComputeLayoutMetrics(
                    Math.Max(400, ClientSize.Height),
                    scale,
                    uiScale,
                    _navButtons.Count,
                    _settingsButton.Height,
                    _manualButton.Height,
                    MeasureLineHeight("字号", _fontLabelFont),
                    Math.Max(_standardFontButton.Height, _largeFontButton.Height));
            }

            // 1. 品牌区两行衬线文字（侧边栏内品牌，非顶栏副标题）
            int brandPadX = SidebarLayoutHelper.ScalePx(scale, uiScale, SidebarLayoutHelper.BrandPadXLogical);
            int l1H = MeasureLineHeight("SlideKeeper", _brandTitleFont);
            int l2H = MeasureLineHeight("课件管家", _brandSubFont);
            int lineGap = Math.Max(2, SidebarLayoutHelper.ScalePx(scale, uiScale, 2));
            int brandTextH = l1H + lineGap + l2H;
            int brandTop = metrics.BrandRect.Y + Math.Max(2, (metrics.BrandRect.Height - brandTextH) / 2);
            int brandTextW = Math.Max(40, metrics.BrandRect.Width - brandPadX * 2);

            TextFormatFlags brandFlags = TextFormatFlags.Left
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.NoPrefix
                | TextFormatFlags.NoPadding
                | TextFormatFlags.EndEllipsis;

            TextRenderer.DrawText(
                g,
                "SlideKeeper",
                _brandTitleFont,
                new Rectangle(brandPadX, brandTop, brandTextW, l1H),
                ColorHelper.BrandTitleColor,
                brandFlags);

            TextRenderer.DrawText(
                g,
                "课件管家",
                _brandSubFont,
                new Rectangle(brandPadX, brandTop + l1H + lineGap, brandTextW, l2H),
                ColorHelper.SidebarBrandSubText,
                brandFlags);

            // 2. 分隔线（右 1px #E3DDCC、品牌底线、底部固定区顶线）
            using (var divBrush = new SolidBrush(ColorHelper.SidebarDivider))
            {
                int divW = Math.Max(1, metrics.DividerWidth);
                int hDiv = Math.Max(1, metrics.HorizontalDividerHeight);
                g.FillRectangle(divBrush, Width - divW, 0, divW, Height);
                g.FillRectangle(divBrush, 0, metrics.BrandRect.Bottom, metrics.BrandRect.Width, hDiv);
                g.FillRectangle(divBrush, 0, metrics.FooterRect.Top, metrics.FooterRect.Width, hDiv);
            }

            // 3. 字号分段外框（仅暖纸课堂绘制墨色细描边圆角矩形，蓝绿风格为两颗独立全药丸）
            if (ThemeManager.Current.ShowFontScaleContainerBorder && metrics.FontStandardRect.Width > 0 && metrics.FontLargeRect.Width > 0)
            {
                int segPad = SidebarLayoutHelper.ScalePx(scale, uiScale, 4);
                int segTop = Math.Max(metrics.FontLabelRect.Bottom + 2, metrics.FontStandardRect.Top - segPad);
                int segPadY = Math.Max(1, metrics.FontStandardRect.Top - segTop);
                int segPadX = Math.Min(segPad, Math.Max(1, metrics.FontStandardRect.Left - 2));
                int segX = metrics.FontStandardRect.Left - segPadX;
                int segW = (metrics.FontLargeRect.Right - metrics.FontStandardRect.Left) + segPadX * 2 - 1;
                int segH = Math.Max(metrics.FontStandardRect.Height, metrics.FontLargeRect.Height) + segPadY * 2 - 1;
                var segRect = new Rectangle(segX, segTop, Math.Max(4, segW), Math.Max(4, segH));
                int segRadius = DpiHelper.Scale(scale, ThemeManager.Current.FontScaleContainerCornerRadiusLogical);
                float segBorderW = Math.Max(1.2f, 1.5f * scale);

                using (GraphicsPath segPath = ColorHelper.CreateRoundedRectPath(segRect, segRadius))
                using (var segPen = new Pen(ColorHelper.InkBlack, segBorderW))
                {
                    g.DrawPath(segPen, segPath);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _navScrollPanel.Resize -= OnNavScrollPanelResize;
                ClearNavButtons();
                _navScrollPanel.Dispose();

                _settingsButton.Click -= OnSettingsButtonClick;
                _settingsButton.Dispose();
                _manualButton.Click -= OnManualButtonClick;
                _manualButton.Dispose();
                _fontScaleLabel.Dispose();
                _standardFontButton.Click -= OnStandardFontButtonClick;
                _standardFontButton.Dispose();
                _largeFontButton.Click -= OnLargeFontButtonClick;
                _largeFontButton.Dispose();

                _brandTitleFont.Dispose();
                _brandSubFont.Dispose();
                _navFont.Dispose();
                _navSelectedFont.Dispose();
                _badgeFont.Dispose();
                _settingsFont.Dispose();
                _manualFont.Dispose();
                _fontLabelFont.Dispose();
                _fontScaleSelectedFont.Dispose();
                _fontScaleUnselectedFont.Dispose();
            }

            base.Dispose(disposing);
        }

        internal CapsuleButton ManualButtonForTest => _manualButton;

        private static CapsuleButton CreateSidebarFooterButton(
            string text,
            bool isPill,
            int cornerRadiusLogical,
            CapsulePrefixIcon prefixIcon,
            float borderThicknessLogical,
            Color fill,
            Color hoverFill,
            Color border,
            Color hoverBorder,
            Color textColor,
            Color hoverTextColor,
            Font font)
        {
            return new CapsuleButton
            {
                Text = text,
                IsPill = isPill,
                CornerRadiusLogical = cornerRadiusLogical,
                PrefixIcon = prefixIcon,
                MinHeightLogical = 52,
                HorizontalPaddingLogical = 20,
                BorderThicknessLogical = borderThicknessLogical,
                UnselectedBackColor = fill,
                UnselectedHoverBackColor = hoverFill,
                UnselectedBorderColor = border,
                UnselectedHoverBorderColor = hoverBorder,
                UnselectedForeColor = textColor,
                UnselectedHoverForeColor = hoverTextColor,
                Font = font
            };
        }

        private CapsuleButton CreateFontScalePill(string text, bool selected)
        {
            AppTheme theme = ThemeManager.Current;
            return new CapsuleButton
            {
                Text = text,
                IsPill = theme.UsePillGeometry,
                CornerRadiusLogical = theme.FontScaleCornerRadiusLogical,
                IsSelected = selected,
                PrefixIcon = CapsulePrefixIcon.None,
                MinHeightLogical = 54,
                HorizontalPaddingLogical = 10,
                BorderThicknessLogical = theme.FontScaleUnselectedBorderThicknessLogical,
                SelectedBackColor = theme.FontScaleSelectedFill,
                SelectedHoverBackColor = theme.FontScaleSelectedHoverFill,
                SelectedBorderColor = theme.FontScaleSelectedFill,
                SelectedForeColor = theme.FontScaleSelectedText,
                UnselectedBackColor = theme.FontScaleUnselectedFill,
                UnselectedHoverBackColor = theme.FontScaleUnselectedHoverFill,
                UnselectedBorderColor = theme.FontScaleUnselectedBorder,
                UnselectedHoverBorderColor = theme.FontScaleUnselectedBorder,
                UnselectedForeColor = theme.FontScaleUnselectedText,
                UnselectedHoverForeColor = theme.FontScaleUnselectedHoverText,
                Font = selected ? _fontScaleSelectedFont : _fontScaleUnselectedFont
            };
        }

        private void ApplyFontScaleState(bool isLarge)
        {
            _standardFontButton.IsSelected = !isLarge;
            _standardFontButton.Font = !isLarge ? _fontScaleSelectedFont : _fontScaleUnselectedFont;
            _largeFontButton.IsSelected = isLarge;
            _largeFontButton.Font = isLarge ? _fontScaleSelectedFont : _fontScaleUnselectedFont;
        }

        private void AddNavButton(string label, bool isTodayNew)
        {
            var btn = new SidebarNavItemButton(label, isTodayNew, _navFont, _navSelectedFont, _badgeFont)
            {
                TodayNewCount = _todayNewCount
            };
            btn.ItemClicked += OnNavItemClicked;
            btn.DragScrolled += OnNavItemDragScrolled;
            _navButtons.Add(btn);
            _navScrollPanel.Controls.Add(btn);
        }

        private void ClearNavButtons()
        {
            for (int i = 0; i < _navButtons.Count; i++)
            {
                SidebarNavItemButton btn = _navButtons[i];
                btn.ItemClicked -= OnNavItemClicked;
                btn.DragScrolled -= OnNavItemDragScrolled;
                _navScrollPanel.Controls.Remove(btn);
                btn.Dispose();
            }

            _navButtons.Clear();
        }

        private void SyncNavSelection()
        {
            for (int i = 0; i < _navButtons.Count; i++)
            {
                SidebarNavItemButton btn = _navButtons[i];
                if (_todayNewSelected)
                {
                    btn.IsSelected = btn.IsTodayNew;
                }
                else
                {
                    btn.IsSelected = !btn.IsTodayNew
                        && string.Equals(btn.ItemKey, _selectedSubject, StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        private void LayoutNavItems(float scale, float uiScale)
        {
            if (_navScrollPanel.Width <= 0)
            {
                return;
            }

            int padX = SidebarLayoutHelper.ScalePx(scale, uiScale, SidebarLayoutHelper.NavPadXLogical);
            int padTop = SidebarLayoutHelper.ScalePx(scale, uiScale, SidebarLayoutHelper.NavPadTopLogical);
            int padBottom = SidebarLayoutHelper.ScalePx(scale, uiScale, SidebarLayoutHelper.NavPadBottomLogical);
            int itemH = SidebarLayoutHelper.ScalePx(scale, uiScale, SidebarLayoutHelper.NavItemHeightLogical);
            int itemGap = SidebarLayoutHelper.ScalePx(scale, uiScale, SidebarLayoutHelper.NavItemGapLogical);

            int totalH = padTop
                + (_navButtons.Count > 0 ? _navButtons.Count * itemH + Math.Max(0, _navButtons.Count - 1) * itemGap : 0)
                + padBottom;

            int viewportW = _navScrollPanel.ClientSize.Width;
            if (totalH > _navScrollPanel.ClientSize.Height && !_navScrollPanel.VerticalScroll.Visible)
            {
                int scrollBarW = SystemInformation.VerticalScrollBarWidth + DpiHelper.Scale(scale, 2);
                viewportW = Math.Max(100, _navScrollPanel.Width - scrollBarW);
            }

            int itemW = Math.Max(80, viewportW - padX * 2);
            int scrollOffsetY = _navScrollPanel.AutoScrollPosition.Y;

            _navScrollPanel.SuspendLayout();
            try
            {
                int y = padTop;
                for (int i = 0; i < _navButtons.Count; i++)
                {
                    SidebarNavItemButton btn = _navButtons[i];
                    btn.SetBounds(padX, y + scrollOffsetY, itemW, itemH);
                    y += itemH + itemGap;
                }

                _navScrollPanel.AutoScrollMinSize = new Size(0, totalH);
            }
            finally
            {
                _navScrollPanel.ResumeLayout(true);
            }
        }

        private void OnNavScrollPanelResize(object sender, EventArgs e)
        {
            if (!_layoutInProgress)
            {
                float scale = DpiHelper.GetScale(this);
                LayoutNavItems(scale, FontManager.UiScaleFactor);
            }
        }

        private void OnNavItemClicked(object sender, EventArgs e)
        {
            var btn = sender as SidebarNavItemButton;
            if (btn == null)
            {
                return;
            }

            if (btn.IsTodayNew)
            {
                _todayNewSelected = true;
                SyncNavSelection();
                EventHandler todayHandler = TodayNewSelected;
                if (todayHandler != null)
                {
                    todayHandler(this, EventArgs.Empty);
                }

                return;
            }

            _todayNewSelected = false;
            _selectedSubject = btn.ItemKey;
            SyncNavSelection();
            EventHandler<string> handler = SubjectSelected;
            if (handler != null)
            {
                handler(this, _selectedSubject);
            }
        }

        private void OnNavItemDragScrolled(int deltaY)
        {
            if (deltaY == 0 || !_navScrollPanel.VerticalScroll.Visible)
            {
                return;
            }

            int currentY = -_navScrollPanel.AutoScrollPosition.Y;
            int maxY = Math.Max(0, _navScrollPanel.DisplayRectangle.Height - _navScrollPanel.ClientSize.Height);
            int targetY = Math.Max(0, Math.Min(maxY, currentY + deltaY));
            _navScrollPanel.AutoScrollPosition = new Point(0, targetY);
        }

        private void OnSettingsButtonClick(object sender, EventArgs e)
        {
            EventHandler handler = SettingsClicked;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnManualButtonClick(object sender, EventArgs e)
        {
            EventHandler handler = ManualClicked;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnStandardFontButtonClick(object sender, EventArgs e)
        {
            if (!AppConfig.IsLargeFontScale(FontManager.CurrentUiScaleName))
            {
                return;
            }

            EventHandler handler = FontScaleToggleClicked;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnLargeFontButtonClick(object sender, EventArgs e)
        {
            if (AppConfig.IsLargeFontScale(FontManager.CurrentUiScaleName))
            {
                return;
            }

            EventHandler handler = FontScaleToggleClicked;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private static int MeasureLineHeight(string sample, Font font)
        {
            return TextRenderer.MeasureText(
                string.IsNullOrEmpty(sample) ? " " : sample,
                font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height;
        }

        private static void DisposeFontIfDifferent(Font oldFont, Font newFont)
        {
            if (oldFont != null && !ReferenceEquals(oldFont, newFont))
            {
                oldFont.Dispose();
            }
        }

        private sealed class ScrollableNavPanel : Panel
        {
            public ScrollableNavPanel()
            {
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);
            }

            protected override Point ScrollToControl(Control activeControl)
            {
                return DisplayRectangle.Location;
            }
        }

        private sealed class SidebarNavItemButton : Control
        {
            private readonly string _itemKey;
            private readonly bool _isTodayNew;

            private Font _normalFont;
            private Font _selectedFont;
            private Font _badgeFont;
            private bool _isSelected;
            private int _todayNewCount;
            private bool _isHovered;
            private bool _mouseDown;
            private bool _isDragging;
            private int _dragStartY;
            private int _lastDragY;

            public event EventHandler ItemClicked;
            public event Action<int> DragScrolled;

            public SidebarNavItemButton(string itemKey, bool isTodayNew, Font normalFont, Font selectedFont, Font badgeFont)
            {
                _itemKey = itemKey ?? string.Empty;
                _isTodayNew = isTodayNew;
                _normalFont = normalFont;
                _selectedFont = selectedFont;
                _badgeFont = badgeFont;

                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                    true);
                SetStyle(ControlStyles.StandardDoubleClick, false);

                BackColor = ColorHelper.SidebarBackground;
                Cursor = Cursors.Hand;
                TabStop = true;
            }

            public string ItemKey { get { return _itemKey; } }
            public bool IsTodayNew { get { return _isTodayNew; } }

            public bool IsSelected
            {
                get { return _isSelected; }
                set
                {
                    if (_isSelected != value)
                    {
                        _isSelected = value;
                        Invalidate();
                    }
                }
            }

            public int TodayNewCount
            {
                get { return _todayNewCount; }
                set
                {
                    int normalized = Math.Max(0, value);
                    if (_todayNewCount != normalized)
                    {
                        _todayNewCount = normalized;
                        Invalidate();
                    }
                }
            }

            public void UpdateFonts(Font normalFont, Font selectedFont, Font badgeFont)
            {
                _normalFont = normalFont;
                _selectedFont = selectedFont;
                _badgeFont = badgeFont;
                Invalidate();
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
                _mouseDown = false;
                _isDragging = false;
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
                _dragStartY = screenPt.Y;
                _lastDragY = screenPt.Y;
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
                if (!_isDragging && Math.Abs(screenPt.Y - _dragStartY) > threshold)
                {
                    _isDragging = true;
                }

                if (_isDragging)
                {
                    int deltaY = screenPt.Y - _lastDragY;
                    _lastDragY = screenPt.Y;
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

                if (wasDown && !wasDragging && ClientRectangle.Contains(e.Location))
                {
                    EventHandler handler = ItemClicked;
                    if (handler != null)
                    {
                        handler(this, EventArgs.Empty);
                    }
                }
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if (e != null && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
                {
                    EventHandler handler = ItemClicked;
                    if (handler != null)
                    {
                        handler(this, EventArgs.Empty);
                    }

                    e.Handled = true;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(ColorHelper.SidebarBackground);

                float scale = DpiHelper.GetScale(this);
                float uiScale = FontManager.UiScaleFactor;
                AppTheme theme = ThemeManager.Current;
                var rect = new Rectangle(1, 1, Math.Max(4, Width - 3), Math.Max(4, Height - 3));
                int radius = theme.UsePillGeometry
                    ? Math.Max(4, rect.Height / 2)
                    : DpiHelper.Scale(scale, theme.NavCornerRadiusLogical);

                if (_isSelected)
                {
                    Color fillColor = _isHovered ? theme.NavSelectedHoverFill : theme.NavSelectedFill;
                    using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(rect, radius))
                    using (var fillBrush = new SolidBrush(fillColor))
                    {
                        g.FillPath(fillBrush, path);
                        if (theme.NavSelectedBorder.A > 0 && theme.NavSelectedBorderWidthLogical > 0f)
                        {
                            float strokeW = Math.Max(1.2f, theme.NavSelectedBorderWidthLogical * scale);
                            using (var strokePen = new Pen(theme.NavSelectedBorder, strokeW))
                            {
                                g.DrawPath(strokePen, path);
                            }
                        }
                    }
                }
                else if (_isHovered)
                {
                    using (GraphicsPath path = ColorHelper.CreateRoundedRectPath(rect, radius))
                    using (var fillBrush = new SolidBrush(ColorHelper.SidebarNavHoverBackground))
                    {
                        g.FillPath(fillBrush, path);
                    }
                }

                int padLeft = SidebarLayoutHelper.ScalePx(scale, uiScale, 26);
                int padRight = SidebarLayoutHelper.ScalePx(scale, uiScale, 20);
                int textRight = rect.Right - padRight;

                if (_isTodayNew)
                {
                    string countText = _todayNewCount.ToString(CultureInfo.InvariantCulture);
                    Size badgeTextSize = TextRenderer.MeasureText(
                        g,
                        countText,
                        _badgeFont,
                        new Size(int.MaxValue, rect.Height),
                        TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    int badgeH = SidebarLayoutHelper.ScalePx(scale, uiScale, 36);
                    int badgePadX = SidebarLayoutHelper.ScalePx(scale, uiScale, 10);
                    int badgeW = Math.Max(badgeH, badgeTextSize.Width + badgePadX * 2);
                    int badgeX = Math.Max(rect.X + padLeft + 20, rect.Right - padRight - badgeW);
                    int badgeY = rect.Y + (rect.Height - badgeH) / 2;
                    var badgeRect = new Rectangle(badgeX, badgeY, badgeW, badgeH);
                    int badgeRadius = theme.UsePillGeometry
                        ? Math.Max(4, badgeH / 2)
                        : DpiHelper.Scale(scale, theme.NavBadgeCornerRadiusLogical);

                    Color badgeFill = _isSelected ? theme.NavTodayBadgeSelectedBg : theme.NavTodayBadgeUnselectedBg;
                    Color badgeTextColor = _isSelected ? theme.NavTodayBadgeSelectedFg : theme.NavTodayBadgeUnselectedFg;

                    using (GraphicsPath badgePath = ColorHelper.CreateRoundedRectPath(badgeRect, badgeRadius))
                    using (var badgeBrush = new SolidBrush(badgeFill))
                    {
                        g.FillPath(badgeBrush, badgePath);
                    }

                    TextRenderer.DrawText(
                        g,
                        countText,
                        _badgeFont,
                        badgeRect,
                        badgeTextColor,
                        TextFormatFlags.HorizontalCenter
                        | TextFormatFlags.VerticalCenter
                        | TextFormatFlags.SingleLine
                        | TextFormatFlags.NoPrefix
                        | TextFormatFlags.NoPadding);

                    textRight = badgeRect.Left - SidebarLayoutHelper.ScalePx(scale, uiScale, 10);
                }

                int textLeft = rect.X + padLeft;
                int textW = Math.Max(20, textRight - textLeft);
                var textRect = new Rectangle(textLeft, rect.Y, textW, rect.Height);
                Font activeFont = _isSelected ? _selectedFont : _normalFont;
                Color textColor = _isSelected ? theme.NavSelectedText : ColorHelper.SidebarNavText;

                TextRenderer.DrawText(
                    g,
                    _itemKey,
                    activeFont,
                    textRect,
                    textColor,
                    TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.NoPadding);
            }
        }
    }
}
