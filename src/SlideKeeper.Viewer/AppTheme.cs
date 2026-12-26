using System.Drawing;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    internal sealed class AppTheme
    {
        public static readonly AppTheme Teal = CreateTealTheme();
        public static readonly AppTheme WarmPaper = CreateWarmPaperTheme();

        public string Name { get; private set; }
        public string DisplayName { get; private set; }
        public bool UseSerifForHeadings { get; private set; }
        public bool UsePillGeometry { get; private set; }

        public Color PageBackground { get; private set; }
        public Color SidebarBackground { get; private set; }
        public Color SurfaceBackground { get; private set; }
        public Color HeaderBackground { get; private set; }
        public Color BorderColor { get; private set; }
        public Color SidebarDivider { get; private set; }
        public Color TopStripDivider { get; private set; }

        public Color InkBlack { get; private set; }
        public Color InkBlackHover { get; private set; }
        public Color InkBlackPressed { get; private set; }

        public Color AccentClay { get; private set; }
        public Color AccentClayDark { get; private set; }
        public Color AccentClayLight { get; private set; }
        public Color AccentClayLightHover { get; private set; }

        public Color PrimaryText { get; private set; }
        public Color BrandTitleColor { get; private set; }
        public Color SidebarBrandSubText { get; private set; }
        public Color SidebarNavText { get; private set; }
        public Color SidebarNavHoverBackground { get; private set; }
        public Color SecondaryText { get; private set; }
        public Color MutedGrayText { get; private set; }
        public Color MutedText { get; private set; }

        public Color ClockBoxBackground { get; private set; }
        public Color ClockBoxBorder { get; private set; }
        public Color ClockTimeTextColor { get; private set; }
        public Color SwitchOffTrack { get; private set; }
        public Color SwitchOnTrack { get; private set; }

        public Color CardBackground { get; private set; }
        public Color CardHoverBackground { get; private set; }
        public Color CardPressedBackground { get; private set; }
        public Color CardBorder { get; private set; }
        public Color CardHoverBorder { get; private set; }

        public Color SearchPillBackground { get; private set; }
        public Color SearchBoxBackground { get; private set; }
        public Color SearchBoxBorder { get; private set; }
        public Color SearchBoxFocusBorder { get; private set; }
        public float SearchBoxBorderWidthLogical { get; private set; }

        public Color SubjectBadgeBackground { get; private set; }
        public Color SubjectBadgeText { get; private set; }
        public Color SubjectBadgeBorder { get; private set; }
        public Color AnswerBadgeBackground { get; private set; }
        public Color AnswerBadgeText { get; private set; }

        public Color SuccessColor { get; private set; }
        public Color SuccessBackground { get; private set; }
        public Color ErrorColor { get; private set; }
        public Color ErrorBackground { get; private set; }

        public Color HintBarBackground { get; private set; }
        public Color HintBarBorder { get; private set; }
        public Color HintBarText { get; private set; }

        public Color FormatTagPptColor { get; private set; }
        public Color FormatTagPptBackground { get; private set; }
        public Color FormatTagPdfColor { get; private set; }
        public Color FormatTagPdfBackground { get; private set; }
        public Color FormatTagOtherColor { get; private set; }
        public Color FormatTagOtherBackground { get; private set; }

        public Color OverlayBackdrop { get; private set; }
        public Color UnclassifiedColor { get; private set; }

        // 交互角色与圆角几何属性
        public int SearchCornerRadiusLogical { get; private set; }
        public int NavCornerRadiusLogical { get; private set; }
        public int NavBadgeCornerRadiusLogical { get; private set; }
        public int SettingsCornerRadiusLogical { get; private set; }
        public int ManualCornerRadiusLogical { get; private set; }
        public int FontScaleContainerCornerRadiusLogical { get; private set; }
        public int FontScaleCornerRadiusLogical { get; private set; }
        public int ChipCornerRadiusLogical { get; private set; }
        public int RowButtonCornerRadiusLogical { get; private set; }
        public int BadgeCornerRadiusLogical { get; private set; }
        public int SwitchTrackCornerRadiusLogical { get; private set; }
        public int SwitchKnobCornerRadiusLogical { get; private set; }
        public int ClockCornerRadiusLogical { get; private set; }
        public int HintBarCornerRadiusLogical { get; private set; }
        public int CardCornerRadiusLogical { get; private set; }

        public Color NavSelectedFill { get; private set; }
        public Color NavSelectedHoverFill { get; private set; }
        public Color NavSelectedBorder { get; private set; }
        public float NavSelectedBorderWidthLogical { get; private set; }
        public Color NavSelectedText { get; private set; }
        public Color NavTodayBadgeUnselectedBg { get; private set; }
        public Color NavTodayBadgeUnselectedFg { get; private set; }
        public Color NavTodayBadgeSelectedBg { get; private set; }
        public Color NavTodayBadgeSelectedFg { get; private set; }

        public Color SettingsButtonFill { get; private set; }
        public Color SettingsButtonHoverFill { get; private set; }
        public Color SettingsButtonBorder { get; private set; }
        public Color SettingsButtonHoverBorder { get; private set; }
        public float SettingsButtonBorderThicknessLogical { get; private set; }
        public Color SettingsButtonText { get; private set; }
        public Color SettingsButtonHoverText { get; private set; }

        public Color ManualButtonFill { get; private set; }
        public Color ManualButtonHoverFill { get; private set; }
        public Color ManualButtonBorder { get; private set; }
        public Color ManualButtonHoverBorder { get; private set; }
        public float ManualButtonBorderThicknessLogical { get; private set; }
        public Color ManualButtonText { get; private set; }
        public Color ManualButtonHoverText { get; private set; }

        public bool ShowFontScaleContainerBorder { get; private set; }
        public Color FontScaleSelectedFill { get; private set; }
        public Color FontScaleSelectedHoverFill { get; private set; }
        public Color FontScaleSelectedText { get; private set; }
        public Color FontScaleUnselectedFill { get; private set; }
        public Color FontScaleUnselectedHoverFill { get; private set; }
        public Color FontScaleUnselectedBorder { get; private set; }
        public float FontScaleUnselectedBorderThicknessLogical { get; private set; }
        public Color FontScaleUnselectedText { get; private set; }
        public Color FontScaleUnselectedHoverText { get; private set; }

        public Color ChipSelectedFill { get; private set; }
        public Color ChipSelectedHoverFill { get; private set; }
        public Color ChipSelectedBorder { get; private set; }
        public Color ChipSelectedText { get; private set; }
        public Color ChipUnselectedFill { get; private set; }
        public Color ChipUnselectedHoverFill { get; private set; }
        public Color ChipUnselectedBorder { get; private set; }
        public Color ChipUnselectedHoverBorder { get; private set; }
        public Color ChipUnselectedText { get; private set; }
        public Color ChipUnselectedHoverText { get; private set; }
        public float ChipBorderThicknessLogical { get; private set; }

        public Color RowSecondaryButtonFill { get; private set; }
        public Color RowSecondaryButtonHoverFill { get; private set; }
        public Color RowSecondaryButtonBorder { get; private set; }
        public Color RowSecondaryButtonHoverBorder { get; private set; }
        public Color RowSecondaryButtonText { get; private set; }
        public Color RowSecondaryButtonHoverText { get; private set; }
        public float RowSecondaryButtonBorderThicknessLogical { get; private set; }

        public Color RowPlayButtonFill { get; private set; }
        public Color RowPlayButtonHoverFill { get; private set; }
        public Color RowPlayButtonText { get; private set; }

        // AI 解答双皮肤语义色板
#if !SLIDEKEEPER_NOAI
        public Color AiRowButtonFill { get; private set; }
        public Color AiRowButtonHoverFill { get; private set; }
        public Color AiRowButtonBorder { get; private set; }
        public Color AiRowButtonHoverBorder { get; private set; }
        public Color AiRowButtonText { get; private set; }
        public Color AiRowButtonHoverText { get; private set; }

        public Color AiSelectionBarBackground { get; private set; }
        public Color AiSelectionBarText { get; private set; }
        public Color AiPrimaryButtonFill { get; private set; }
        public Color AiPrimaryButtonHoverFill { get; private set; }
        public Color AiPrimaryButtonText { get; private set; }

        public Color AiPanelBackground { get; private set; }
        public Color AiAttitudeBarBackground { get; private set; }
        public Color AiScopeRowBackground { get; private set; }
        public Color AiDividerColor { get; private set; }
        public Color AiBodyText { get; private set; }

        public Color AiCardBackground { get; private set; }
        public Color AiCardHoverBackground { get; private set; }
        public Color AiCardPressedBackground { get; private set; }
        public Color AiCardBorder { get; private set; }
        public Color AiCardHoverBorder { get; private set; }

        public Color AiIconTileBackground { get; private set; }
        public Color AiIconTileText { get; private set; }
        public Color AiBadgeBackground { get; private set; }
        public Color AiBadgeText { get; private set; }

        public Color AiActionDisabledBackground { get; private set; }
        public Color AiActionDisabledBorder { get; private set; }
        public Color AiActionDisabledText { get; private set; }
        public Color AiActionDisabledBadgeBackground { get; private set; }

        public Color AiPageNumberBackground { get; private set; }
        public Color AiPageNumberText { get; private set; }
        public Color AiPageSelectedRowBackground { get; private set; }
        public Color AiPageSelectedNumberBackground { get; private set; }
        public Color AiPageSelectedNumberText { get; private set; }

        public Color AiPillButtonFill { get; private set; }
        public Color AiPillButtonHoverFill { get; private set; }
        public Color AiPillButtonBorder { get; private set; }
        public Color AiPillButtonText { get; private set; }

        public Color AiCollapseButtonFill { get; private set; }
        public Color AiCollapseButtonHoverFill { get; private set; }
        public Color AiCollapseButtonBorder { get; private set; }
        public Color AiCollapseButtonText { get; private set; }

        // 单4 结果卡与五状态语义色板（双皮肤）
        public Color AiCacheBadgeBackground { get; private set; }
        public Color AiCacheBadgeText { get; private set; }
        public Color AiFollowUpLabelText { get; private set; }
        public Color AiStatusIconColor { get; private set; }

        public Color AiHintLayer1Background { get; private set; }
        public Color AiHintLayer1Stripe { get; private set; }
        public Color AiHintLayer2Background { get; private set; }
        public Color AiHintLayer2Stripe { get; private set; }
        public Color AiHintLayer3Background { get; private set; }
        public Color AiHintLayer3Stripe { get; private set; }
        public Color AiHintLayer3Text { get; private set; }
        public Color AiHintToggleBackground { get; private set; }
        public Color AiHintToggleHoverBackground { get; private set; }
        public Color AiHintToggleBorder { get; private set; }

        public Color AiQuizCorrectBackground { get; private set; }
        public Color AiQuizCorrectBorder { get; private set; }
        public Color AiQuizCorrectText { get; private set; }
        public Color AiQuizWrongBackground { get; private set; }
        public Color AiQuizWrongBorder { get; private set; }
        public Color AiQuizWrongText { get; private set; }
        public Color AiQuizWrongFeedbackText { get; private set; }
        public Color AiQuizDimBackground { get; private set; }
        public Color AiQuizDimBorder { get; private set; }
        public Color AiQuizDimText { get; private set; }
        public Color AiQuizExplainBackground { get; private set; }

        public Color AiKeyPointBadgeBackground { get; private set; }
        public Color AiKeyPointBadgeText { get; private set; }
        public Color AiWarnBoxBackground { get; private set; }
        public Color AiWarnBoxBorder { get; private set; }
        public Color AiWarnBoxTitleText { get; private set; }
        public Color AiWarnBoxBodyText { get; private set; }

        // v2.1 单B 问条与多轮卡片流色板（双皮肤）
        public Color AiAskStripBackground { get; private set; }
        public Color AiAskStripBorder { get; private set; }
        public Color AiAskBadgeBackground { get; private set; }
        public Color AiAskBadgeText { get; private set; }

        // 缩略图选页器三件套语义色板（双皮肤）
        public Color AiThumbPickerBackground { get; private set; }
        public Color AiThumbPickerTopBarBackground { get; private set; }
        public Color AiThumbPickerBottomBarBackground { get; private set; }
        public Color AiThumbPickerDivider { get; private set; }
        public Color AiThumbCellBackground { get; private set; }
        public Color AiThumbCellHoverBackground { get; private set; }
        public Color AiThumbCellBorder { get; private set; }
        public Color AiThumbCurrentBackground { get; private set; }
        public Color AiThumbCurrentBorder { get; private set; }
        public Color AiThumbPageBadgeBackground { get; private set; }
        public Color AiThumbPageBadgeText { get; private set; }
        public Color AiThumbCurrentBadgeBackground { get; private set; }
        public Color AiThumbCurrentBadgeText { get; private set; }
        public Color AiThumbCurrentTagBackground { get; private set; }
        public Color AiThumbCurrentTagText { get; private set; }
        public Color AiThumbPlaceholderBackground { get; private set; }
        public Color AiThumbPlaceholderBorder { get; private set; }
        public Color AiThumbPlaceholderTitleText { get; private set; }
        public Color AiThumbPlaceholderSubText { get; private set; }
        public Color AiThumbImageBackground { get; private set; }
        public Color AiThumbPreviewBorder { get; private set; }
        public Color AiThumbPreviewTextPaneBackground { get; private set; }
        public Color AiThumbProgressText { get; private set; }
        public Color AiThumbProgressCompletedText { get; private set; }
        public Color AiThumbSecondaryButtonFill { get; private set; }
        public Color AiThumbSecondaryButtonHoverFill { get; private set; }
        public Color AiThumbSecondaryButtonBorder { get; private set; }
        public Color AiThumbSecondaryButtonText { get; private set; }
        public Color AiThumbSwitchButtonFill { get; private set; }
        public Color AiThumbSwitchButtonHoverFill { get; private set; }
        public Color AiThumbSwitchButtonBorder { get; private set; }
        public Color AiThumbSwitchButtonText { get; private set; }
#endif

        private static AppTheme CreateTealTheme()
        {
            Color pageBg = Color.FromArgb(0xF3, 0xF6, 0xF8);
            Color sidebarBg = Color.FromArgb(0xF7, 0xFA, 0xFA);
            Color surfaceBg = Color.FromArgb(0xFF, 0xFF, 0xFF);
            Color border = Color.FromArgb(0xE3, 0xE9, 0xEA);
            Color ink = Color.FromArgb(0x16, 0x2B, 0x2B);
            Color teal = Color.FromArgb(0x0E, 0xA5, 0xA3);
            Color tealDark = Color.FromArgb(0x0B, 0x86, 0x83);
            Color tealLight = Color.FromArgb(0xE3, 0xFB, 0xF9);
            Color tealLightHover = Color.FromArgb(0xCD, 0xF6, 0xF2);
            Color coral = Color.FromArgb(0xFF, 0x6B, 0x4A);
            Color coralHover = Color.FromArgb(0xE8, 0x5A, 0x3A);
            Color secondary = Color.FromArgb(0x5B, 0x6B, 0x6B);

            return new AppTheme
            {
                Name = AppConfig.SkinThemeTeal,
                DisplayName = "蓝绿",
                UseSerifForHeadings = false,
                UsePillGeometry = true,

                PageBackground = pageBg,
                SidebarBackground = sidebarBg,
                SurfaceBackground = surfaceBg,
                HeaderBackground = surfaceBg,
                BorderColor = border,
                SidebarDivider = Color.FromArgb(0xE3, 0xEC, 0xEC),
                TopStripDivider = Color.FromArgb(0xED, 0xF1, 0xF1),

                InkBlack = ink,
                InkBlackHover = Color.FromArgb(0x24, 0x42, 0x42),
                InkBlackPressed = Color.FromArgb(0x0E, 0x1C, 0x1C),

                AccentClay = teal,
                AccentClayDark = tealDark,
                AccentClayLight = tealLight,
                AccentClayLightHover = tealLightHover,

                PrimaryText = ink,
                BrandTitleColor = Color.FromArgb(0x0B, 0x7D, 0x7B),
                SidebarBrandSubText = Color.FromArgb(0x2B, 0x33, 0x33),
                SidebarNavText = Color.FromArgb(0x4A, 0x55, 0x55),
                SidebarNavHoverBackground = Color.FromArgb(0xEB, 0xF5, 0xF5),
                SecondaryText = secondary,
                MutedGrayText = Color.FromArgb(0x8F, 0xA0, 0xA0),
                MutedText = Color.FromArgb(0x8F, 0xA0, 0xA0),

                ClockBoxBackground = tealLight,
                ClockBoxBorder = Color.Transparent,
                ClockTimeTextColor = tealDark,
                SwitchOffTrack = Color.FromArgb(0xD7, 0xDE, 0xDE),
                SwitchOnTrack = coral,

                CardBackground = surfaceBg,
                CardHoverBackground = Color.FromArgb(0xF8, 0xFC, 0xFC),
                CardPressedBackground = Color.FromArgb(0xEF, 0xF9, 0xF9),
                CardBorder = border,
                CardHoverBorder = teal,

                SearchPillBackground = Color.FromArgb(0xF2, 0xFA, 0xF9),
                SearchBoxBackground = Color.FromArgb(0xF2, 0xFA, 0xF9),
                SearchBoxBorder = teal,
                SearchBoxFocusBorder = teal,
                SearchBoxBorderWidthLogical = 3.0f,

                SubjectBadgeBackground = tealLight,
                SubjectBadgeText = tealDark,
                SubjectBadgeBorder = Color.Transparent,
                AnswerBadgeBackground = Color.FromArgb(0xFF, 0xE8, 0xE1),
                AnswerBadgeText = coral,

                SuccessColor = tealDark,
                SuccessBackground = tealLight,
                ErrorColor = Color.FromArgb(0xEB, 0x57, 0x57),
                ErrorBackground = Color.FromArgb(0xFD, 0xE8, 0xE8),

                HintBarBackground = tealLight,
                HintBarBorder = Color.FromArgb(0xB8, 0xEF, 0xEA),
                HintBarText = tealDark,

                FormatTagPptColor = Color.FromArgb(0xF2, 0x99, 0x4A),
                FormatTagPptBackground = Color.FromArgb(0xFF, 0xF2, 0xE2),
                FormatTagPdfColor = Color.FromArgb(0xEB, 0x57, 0x57),
                FormatTagPdfBackground = Color.FromArgb(0xFD, 0xE8, 0xE8),
                FormatTagOtherColor = secondary,
                FormatTagOtherBackground = Color.FromArgb(0xED, 0xF2, 0xF4),

                OverlayBackdrop = Color.FromArgb(0x16, 0x2B, 0x2B),
                UnclassifiedColor = teal,

                SearchCornerRadiusLogical = 28,
                NavCornerRadiusLogical = 28,
                NavBadgeCornerRadiusLogical = 18,
                SettingsCornerRadiusLogical = 26,
                ManualCornerRadiusLogical = 26,
                FontScaleContainerCornerRadiusLogical = 24,
                FontScaleCornerRadiusLogical = 24,
                ChipCornerRadiusLogical = 24,
                RowButtonCornerRadiusLogical = 24,
                BadgeCornerRadiusLogical = 14,
                SwitchTrackCornerRadiusLogical = 20,
                SwitchKnobCornerRadiusLogical = 14,
                ClockCornerRadiusLogical = 16,
                HintBarCornerRadiusLogical = 16,
                CardCornerRadiusLogical = 18,

                NavSelectedFill = teal,
                NavSelectedHoverFill = tealDark,
                NavSelectedBorder = Color.Transparent,
                NavSelectedBorderWidthLogical = 0f,
                NavSelectedText = Color.White,
                NavTodayBadgeUnselectedBg = coral,
                NavTodayBadgeUnselectedFg = Color.White,
                NavTodayBadgeSelectedBg = Color.White,
                NavTodayBadgeSelectedFg = coral,

                SettingsButtonFill = surfaceBg,
                SettingsButtonHoverFill = Color.FromArgb(0xEB, 0xF5, 0xF5),
                SettingsButtonBorder = border,
                SettingsButtonHoverBorder = teal,
                SettingsButtonBorderThicknessLogical = 1.5f,
                SettingsButtonText = Color.FromArgb(0x2B, 0x33, 0x33),
                SettingsButtonHoverText = Color.FromArgb(0x0B, 0x7D, 0x7B),

                ManualButtonFill = tealLight,
                ManualButtonHoverFill = tealLightHover,
                ManualButtonBorder = Color.FromArgb(0xB8, 0xEF, 0xEA),
                ManualButtonHoverBorder = teal,
                ManualButtonBorderThicknessLogical = 1.5f,
                ManualButtonText = tealDark,
                ManualButtonHoverText = Color.FromArgb(0x0B, 0x7D, 0x7B),

                ShowFontScaleContainerBorder = false,
                FontScaleSelectedFill = teal,
                FontScaleSelectedHoverFill = tealDark,
                FontScaleSelectedText = Color.White,
                FontScaleUnselectedFill = surfaceBg,
                FontScaleUnselectedHoverFill = tealLight,
                FontScaleUnselectedBorder = teal,
                FontScaleUnselectedBorderThicknessLogical = 1.5f,
                FontScaleUnselectedText = teal,
                FontScaleUnselectedHoverText = tealDark,

                ChipSelectedFill = coral,
                ChipSelectedHoverFill = coralHover,
                ChipSelectedBorder = coral,
                ChipSelectedText = Color.White,
                ChipUnselectedFill = surfaceBg,
                ChipUnselectedHoverFill = tealLight,
                ChipUnselectedBorder = border,
                ChipUnselectedHoverBorder = teal,
                ChipUnselectedText = secondary,
                ChipUnselectedHoverText = tealDark,
                ChipBorderThicknessLogical = 1.5f,

                RowSecondaryButtonFill = pageBg,
                RowSecondaryButtonHoverFill = tealLight,
                RowSecondaryButtonBorder = border,
                RowSecondaryButtonHoverBorder = teal,
                RowSecondaryButtonText = secondary,
                RowSecondaryButtonHoverText = tealDark,
                RowSecondaryButtonBorderThicknessLogical = 1.2f,

                RowPlayButtonFill = teal,
                RowPlayButtonHoverFill = tealDark,
                RowPlayButtonText = Color.White,

#if !SLIDEKEEPER_NOAI
                AiRowButtonFill = surfaceBg,
                AiRowButtonHoverFill = tealLight,
                AiRowButtonBorder = teal,
                AiRowButtonHoverBorder = tealDark,
                AiRowButtonText = teal,
                AiRowButtonHoverText = tealDark,

                AiSelectionBarBackground = Color.FromArgb(0xEA, 0xF6, 0xF6),
                AiSelectionBarText = secondary,
                AiPrimaryButtonFill = teal,
                AiPrimaryButtonHoverFill = tealDark,
                AiPrimaryButtonText = Color.White,

                AiPanelBackground = Color.FromArgb(0xF4, 0xFB, 0xFB),
                AiAttitudeBarBackground = Color.FromArgb(0xDC, 0xEE, 0xEE),
                AiScopeRowBackground = Color.FromArgb(0xEA, 0xF6, 0xF6),
                AiDividerColor = Color.FromArgb(0xCD, 0xE4, 0xE4),
                AiBodyText = Color.FromArgb(0x2C, 0x4A, 0x4D),

                AiCardBackground = surfaceBg,
                AiCardHoverBackground = Color.FromArgb(0xF8, 0xFC, 0xFC),
                AiCardPressedBackground = Color.FromArgb(0xDC, 0xEE, 0xEE),
                AiCardBorder = Color.FromArgb(0xCD, 0xE4, 0xE4),
                AiCardHoverBorder = teal,

                AiIconTileBackground = tealLight,
                AiIconTileText = tealDark,
                AiBadgeBackground = Color.FromArgb(0xE8, 0xF0, 0xF0),
                AiBadgeText = Color.FromArgb(0x6E, 0x8C, 0x8E),

                AiActionDisabledBackground = Color.FromArgb(0xED, 0xF3, 0xF3),
                AiActionDisabledBorder = Color.FromArgb(0xDC, 0xE5, 0xE5),
                AiActionDisabledText = Color.FromArgb(0x9A, 0xB0, 0xB0),
                AiActionDisabledBadgeBackground = Color.FromArgb(0xE4, 0xEC, 0xEC),

                AiPageNumberBackground = Color.FromArgb(0xE3, 0xF0, 0xF0),
                AiPageNumberText = tealDark,
                AiPageSelectedRowBackground = Color.FromArgb(0xEA, 0xF6, 0xF6),
                AiPageSelectedNumberBackground = teal,
                AiPageSelectedNumberText = Color.White,

                AiPillButtonFill = surfaceBg,
                AiPillButtonHoverFill = tealLight,
                AiPillButtonBorder = teal,
                AiPillButtonText = tealDark,

                AiCollapseButtonFill = surfaceBg,
                AiCollapseButtonHoverFill = Color.FromArgb(0xDC, 0xEE, 0xEE),
                AiCollapseButtonBorder = Color.FromArgb(0xCD, 0xE4, 0xE4),
                AiCollapseButtonText = secondary,

                AiCacheBadgeBackground = Color.FromArgb(0xDC, 0xEE, 0xEE),
                AiCacheBadgeText = tealDark,
                AiFollowUpLabelText = Color.FromArgb(0x6E, 0x8C, 0x8E),
                AiStatusIconColor = Color.FromArgb(0x6E, 0x8C, 0x8E),

                AiHintLayer1Background = surfaceBg,
                AiHintLayer1Stripe = teal,
                AiHintLayer2Background = Color.FromArgb(0xEC, 0xF7, 0xF7),
                AiHintLayer2Stripe = Color.FromArgb(0x6F, 0xAE, 0xB8),
                AiHintLayer3Background = Color.FromArgb(0xF6, 0xFB, 0xFB),
                AiHintLayer3Stripe = Color.FromArgb(0xBF, 0xDC, 0xDC),
                AiHintLayer3Text = Color.FromArgb(0x5E, 0x7A, 0x7D),
                AiHintToggleBackground = Color.FromArgb(0xE3, 0xF0, 0xF0),
                AiHintToggleHoverBackground = Color.FromArgb(0xD5, 0xE9, 0xE9),
                AiHintToggleBorder = Color.FromArgb(0xCD, 0xE4, 0xE4),

                AiQuizCorrectBackground = Color.FromArgb(0xEA, 0xF7, 0xEE),
                AiQuizCorrectBorder = Color.FromArgb(0x3F, 0xA6, 0x6B),
                AiQuizCorrectText = Color.FromArgb(0x25, 0x7A, 0x4B),
                AiQuizWrongBackground = Color.FromArgb(0xE0, 0x8A, 0x4C),
                AiQuizWrongBorder = Color.FromArgb(0xCC, 0x76, 0x38),
                AiQuizWrongText = Color.White,
                AiQuizWrongFeedbackText = Color.FromArgb(0xC9, 0x6A, 0x2E),
                AiQuizDimBackground = Color.FromArgb(0xED, 0xF3, 0xF3),
                AiQuizDimBorder = Color.FromArgb(0xDC, 0xE5, 0xE5),
                AiQuizDimText = Color.FromArgb(0x8B, 0xA1, 0xA2),
                AiQuizExplainBackground = Color.FromArgb(0xEB, 0xF5, 0xF5),

                AiKeyPointBadgeBackground = teal,
                AiKeyPointBadgeText = Color.White,
                AiWarnBoxBackground = Color.FromArgb(0xFF, 0xF3, 0xDC),
                AiWarnBoxBorder = Color.FromArgb(0xF0, 0xDC, 0xB2),
                AiWarnBoxTitleText = Color.FromArgb(0x7A, 0x5A, 0x1E),
                AiWarnBoxBodyText = Color.FromArgb(0x7A, 0x5A, 0x1E),

                AiAskStripBackground = Color.FromArgb(0xEA, 0xF6, 0xF6),
                AiAskStripBorder = Color.FromArgb(0xCD, 0xE4, 0xE4),
                AiAskBadgeBackground = Color.FromArgb(0xD3, 0xEC, 0xEC),
                AiAskBadgeText = tealDark,

                AiThumbPickerBackground = pageBg,
                AiThumbPickerTopBarBackground = surfaceBg,
                AiThumbPickerBottomBarBackground = surfaceBg,
                AiThumbPickerDivider = Color.FromArgb(0xCD, 0xE4, 0xE4),
                AiThumbCellBackground = surfaceBg,
                AiThumbCellHoverBackground = Color.FromArgb(0xF8, 0xFC, 0xFC),
                AiThumbCellBorder = border,
                AiThumbCurrentBackground = Color.FromArgb(0xEA, 0xF6, 0xF6),
                AiThumbCurrentBorder = teal,
                AiThumbPageBadgeBackground = Color.FromArgb(0x24, 0x42, 0x42),
                AiThumbPageBadgeText = Color.White,
                AiThumbCurrentBadgeBackground = teal,
                AiThumbCurrentBadgeText = Color.White,
                AiThumbCurrentTagBackground = teal,
                AiThumbCurrentTagText = Color.White,
                AiThumbPlaceholderBackground = Color.FromArgb(0xEB, 0xF3, 0xF4),
                AiThumbPlaceholderBorder = Color.FromArgb(0xC5, 0xD8, 0xDA),
                AiThumbPlaceholderTitleText = secondary,
                AiThumbPlaceholderSubText = Color.FromArgb(0x7A, 0x8F, 0x91),
                AiThumbImageBackground = Color.White,
                AiThumbPreviewBorder = Color.FromArgb(0xCD, 0xE4, 0xE4),
                AiThumbPreviewTextPaneBackground = surfaceBg,
                AiThumbProgressText = tealDark,
                AiThumbProgressCompletedText = tealDark,
                AiThumbSecondaryButtonFill = surfaceBg,
                AiThumbSecondaryButtonHoverFill = tealLight,
                AiThumbSecondaryButtonBorder = border,
                AiThumbSecondaryButtonText = ink,
                AiThumbSwitchButtonFill = tealLight,
                AiThumbSwitchButtonHoverFill = tealLightHover,
                AiThumbSwitchButtonBorder = Color.FromArgb(0xB8, 0xEF, 0xEA),
                AiThumbSwitchButtonText = tealDark
#endif
            };
        }

        private static AppTheme CreateWarmPaperTheme()
        {
            Color pageBg = Color.FromArgb(0xF7, 0xF4, 0xEC);
            Color sidebarBg = Color.FromArgb(0xEF, 0xEB, 0xE0);
            Color surfaceBg = Color.FromArgb(0xFF, 0xFD, 0xF8);
            Color border = Color.FromArgb(0xE3, 0xDD, 0xCC);
            Color ink = Color.FromArgb(0x1F, 0x1E, 0x1B);
            Color inkHover = Color.FromArgb(0x35, 0x33, 0x2E);
            Color inkPressed = Color.FromArgb(0x14, 0x13, 0x11);
            Color clay = Color.FromArgb(0xC9, 0x64, 0x42);
            Color clayDark = Color.FromArgb(0xB2, 0x55, 0x3A);
            Color clayLight = Color.FromArgb(0xF3, 0xE4, 0xDC);
            Color clayLightHover = Color.FromArgb(0xEB, 0xD5, 0xCA);
            Color secondary = Color.FromArgb(0x6B, 0x65, 0x59);

            return new AppTheme
            {
                Name = AppConfig.SkinThemeWarmPaper,
                DisplayName = "暖纸课堂",
                UseSerifForHeadings = true,
                UsePillGeometry = false,

                PageBackground = pageBg,
                SidebarBackground = sidebarBg,
                SurfaceBackground = surfaceBg,
                HeaderBackground = pageBg,
                BorderColor = border,
                SidebarDivider = border,
                TopStripDivider = border,

                InkBlack = ink,
                InkBlackHover = inkHover,
                InkBlackPressed = inkPressed,

                AccentClay = clay,
                AccentClayDark = clayDark,
                AccentClayLight = clayLight,
                AccentClayLightHover = clayLightHover,

                PrimaryText = ink,
                BrandTitleColor = ink,
                SidebarBrandSubText = secondary,
                SidebarNavText = ink,
                SidebarNavHoverBackground = Color.FromArgb(0xE5, 0xDF, 0xD2),
                SecondaryText = secondary,
                MutedGrayText = secondary,
                MutedText = secondary,

                ClockBoxBackground = sidebarBg,
                ClockBoxBorder = Color.FromArgb(0xA7, 0x9E, 0x88),
                ClockTimeTextColor = ink,
                SwitchOffTrack = Color.FromArgb(0xD8, 0xD2, 0xC2),
                SwitchOnTrack = clay,

                CardBackground = surfaceBg,
                CardHoverBackground = Color.FromArgb(0xFB, 0xF7, 0xEE),
                CardPressedBackground = Color.FromArgb(0xF7, 0xF1, 0xE3),
                CardBorder = border,
                CardHoverBorder = clay,

                SearchPillBackground = surfaceBg,
                SearchBoxBackground = surfaceBg,
                SearchBoxBorder = ink,
                SearchBoxFocusBorder = clay,
                SearchBoxBorderWidthLogical = 2.0f,

                SubjectBadgeBackground = Color.FromArgb(0xDC, 0xEA, 0xE8),
                SubjectBadgeText = Color.FromArgb(0x2F, 0x6F, 0x6A),
                SubjectBadgeBorder = Color.FromArgb(0x9D, 0xBE, 0xBA),
                AnswerBadgeBackground = clay,
                AnswerBadgeText = Color.White,

                SuccessColor = Color.FromArgb(0x5A, 0x7D, 0x5A),
                SuccessBackground = Color.FromArgb(0xEA, 0xF0, 0xE6),
                ErrorColor = Color.FromArgb(0xB2, 0x50, 0x3F),
                ErrorBackground = Color.FromArgb(0xF5, 0xE6, 0xE1),

                HintBarBackground = sidebarBg,
                HintBarBorder = border,
                HintBarText = secondary,

                FormatTagPptColor = Color.White,
                FormatTagPptBackground = Color.FromArgb(0xD9, 0x7B, 0x4F),
                FormatTagPdfColor = Color.White,
                FormatTagPdfBackground = Color.FromArgb(0x5B, 0x6B, 0x7A),
                FormatTagOtherColor = Color.White,
                FormatTagOtherBackground = Color.FromArgb(0x73, 0x6C, 0x60),

                OverlayBackdrop = ink,
                UnclassifiedColor = clay,

                SearchCornerRadiusLogical = 16,
                NavCornerRadiusLogical = 12,
                NavBadgeCornerRadiusLogical = 8,
                SettingsCornerRadiusLogical = 14,
                ManualCornerRadiusLogical = 14,
                FontScaleContainerCornerRadiusLogical = 12,
                FontScaleCornerRadiusLogical = 9,
                ChipCornerRadiusLogical = 12,
                RowButtonCornerRadiusLogical = 12,
                BadgeCornerRadiusLogical = 7,
                SwitchTrackCornerRadiusLogical = 10,
                SwitchKnobCornerRadiusLogical = 7,
                ClockCornerRadiusLogical = 14,
                HintBarCornerRadiusLogical = 12,
                CardCornerRadiusLogical = 16,

                NavSelectedFill = clayLight,
                NavSelectedHoverFill = clayLightHover,
                NavSelectedBorder = clay,
                NavSelectedBorderWidthLogical = 1.5f,
                NavSelectedText = clay,
                NavTodayBadgeUnselectedBg = clay,
                NavTodayBadgeUnselectedFg = Color.White,
                NavTodayBadgeSelectedBg = clay,
                NavTodayBadgeSelectedFg = Color.White,

                SettingsButtonFill = ink,
                SettingsButtonHoverFill = inkHover,
                SettingsButtonBorder = ink,
                SettingsButtonHoverBorder = inkHover,
                SettingsButtonBorderThicknessLogical = 0f,
                SettingsButtonText = Color.White,
                SettingsButtonHoverText = Color.White,

                ManualButtonFill = surfaceBg,
                ManualButtonHoverFill = Color.FromArgb(0xE5, 0xDF, 0xD2),
                ManualButtonBorder = Color.FromArgb(0xA7, 0x9E, 0x88),
                ManualButtonHoverBorder = ink,
                ManualButtonBorderThicknessLogical = 1.5f,
                ManualButtonText = ink,
                ManualButtonHoverText = ink,

                ShowFontScaleContainerBorder = true,
                FontScaleSelectedFill = ink,
                FontScaleSelectedHoverFill = inkHover,
                FontScaleSelectedText = Color.White,
                FontScaleUnselectedFill = sidebarBg,
                FontScaleUnselectedHoverFill = Color.FromArgb(0xE5, 0xDF, 0xD2),
                FontScaleUnselectedBorder = Color.Empty,
                FontScaleUnselectedBorderThicknessLogical = 0f,
                FontScaleUnselectedText = ink,
                FontScaleUnselectedHoverText = ink,

                ChipSelectedFill = clayLight,
                ChipSelectedHoverFill = clayLightHover,
                ChipSelectedBorder = clay,
                ChipSelectedText = clay,
                ChipUnselectedFill = ink,
                ChipUnselectedHoverFill = inkHover,
                ChipUnselectedBorder = ink,
                ChipUnselectedHoverBorder = inkHover,
                ChipUnselectedText = Color.White,
                ChipUnselectedHoverText = Color.White,
                ChipBorderThicknessLogical = 1.5f,

                RowSecondaryButtonFill = ink,
                RowSecondaryButtonHoverFill = inkHover,
                RowSecondaryButtonBorder = ink,
                RowSecondaryButtonHoverBorder = inkHover,
                RowSecondaryButtonText = Color.White,
                RowSecondaryButtonHoverText = Color.White,
                RowSecondaryButtonBorderThicknessLogical = 0f,

                RowPlayButtonFill = clay,
                RowPlayButtonHoverFill = clayDark,
                RowPlayButtonText = Color.White,

#if !SLIDEKEEPER_NOAI
                AiRowButtonFill = surfaceBg,
                AiRowButtonHoverFill = clayLight,
                AiRowButtonBorder = clay,
                AiRowButtonHoverBorder = clayDark,
                AiRowButtonText = clay,
                AiRowButtonHoverText = clayDark,

                AiSelectionBarBackground = Color.FromArgb(0xF3, 0xE8, 0xD8),
                AiSelectionBarText = Color.FromArgb(0x6B, 0x5A, 0x47),
                AiPrimaryButtonFill = clay,
                AiPrimaryButtonHoverFill = clayDark,
                AiPrimaryButtonText = Color.FromArgb(0xFF, 0xF8, 0xEE),

                AiPanelBackground = Color.FromArgb(0xFA, 0xF1, 0xE3),
                AiAttitudeBarBackground = Color.FromArgb(0xF0, 0xE2, 0xCC),
                AiScopeRowBackground = Color.FromArgb(0xF3, 0xE8, 0xD8),
                AiDividerColor = Color.FromArgb(0xE0, 0xCB, 0xA8),
                AiBodyText = Color.FromArgb(0x5A, 0x48, 0x34),

                AiCardBackground = Color.FromArgb(0xFF, 0xFC, 0xF5),
                AiCardHoverBackground = Color.FromArgb(0xFB, 0xF7, 0xEE),
                AiCardPressedBackground = Color.FromArgb(0xF0, 0xE2, 0xCC),
                AiCardBorder = Color.FromArgb(0xE0, 0xCB, 0xA8),
                AiCardHoverBorder = clay,

                AiIconTileBackground = clayLight,
                AiIconTileText = clay,
                AiBadgeBackground = Color.FromArgb(0xEF, 0xE4, 0xD2),
                AiBadgeText = Color.FromArgb(0x9C, 0x85, 0x68),

                AiActionDisabledBackground = Color.FromArgb(0xF2, 0xEC, 0xE0),
                AiActionDisabledBorder = border,
                AiActionDisabledText = Color.FromArgb(0xA8, 0x9C, 0x89),
                AiActionDisabledBadgeBackground = Color.FromArgb(0xEA, 0xE1, 0xD2),

                AiPageNumberBackground = Color.FromArgb(0xEF, 0xE0, 0xC6),
                AiPageNumberText = clay,
                AiPageSelectedRowBackground = Color.FromArgb(0xF3, 0xE8, 0xD8),
                AiPageSelectedNumberBackground = clay,
                AiPageSelectedNumberText = Color.FromArgb(0xFF, 0xF8, 0xEE),

                AiPillButtonFill = Color.FromArgb(0xFF, 0xFC, 0xF5),
                AiPillButtonHoverFill = clayLight,
                AiPillButtonBorder = clay,
                AiPillButtonText = clay,

                AiCollapseButtonFill = Color.FromArgb(0xFF, 0xFC, 0xF5),
                AiCollapseButtonHoverFill = Color.FromArgb(0xF0, 0xE2, 0xCC),
                AiCollapseButtonBorder = Color.FromArgb(0xE0, 0xCB, 0xA8),
                AiCollapseButtonText = Color.FromArgb(0x6B, 0x5A, 0x47),

                AiCacheBadgeBackground = Color.FromArgb(0xF0, 0xE2, 0xCC),
                AiCacheBadgeText = clay,
                AiFollowUpLabelText = Color.FromArgb(0x9C, 0x85, 0x68),
                AiStatusIconColor = Color.FromArgb(0x9C, 0x85, 0x68),

                AiHintLayer1Background = Color.FromArgb(0xFF, 0xFC, 0xF5),
                AiHintLayer1Stripe = clay,
                AiHintLayer2Background = Color.FromArgb(0xF6, 0xEB, 0xD9),
                AiHintLayer2Stripe = Color.FromArgb(0xD9, 0xA6, 0x70),
                AiHintLayer3Background = Color.FromArgb(0xFA, 0xF2, 0xE5),
                AiHintLayer3Stripe = Color.FromArgb(0xE6, 0xD1, 0xB1),
                AiHintLayer3Text = Color.FromArgb(0x7C, 0x6A, 0x54),
                AiHintToggleBackground = Color.FromArgb(0xEF, 0xE0, 0xC6),
                AiHintToggleHoverBackground = Color.FromArgb(0xE6, 0xD3, 0xB4),
                AiHintToggleBorder = Color.FromArgb(0xE0, 0xCB, 0xA8),

                AiQuizCorrectBackground = Color.FromArgb(0xF1, 0xF5, 0xE8),
                AiQuizCorrectBorder = Color.FromArgb(0x5E, 0x8C, 0x3E),
                AiQuizCorrectText = Color.FromArgb(0x45, 0x6B, 0x2B),
                AiQuizWrongBackground = Color.FromArgb(0xC9, 0x7A, 0x3D),
                AiQuizWrongBorder = Color.FromArgb(0xB2, 0x5E, 0x28),
                AiQuizWrongText = Color.FromArgb(0xFF, 0xF8, 0xEE),
                AiQuizWrongFeedbackText = Color.FromArgb(0xB5, 0x5E, 0x29),
                AiQuizDimBackground = Color.FromArgb(0xEF, 0xE9, 0xDC),
                AiQuizDimBorder = Color.FromArgb(0xDF, 0xD7, 0xC6),
                AiQuizDimText = Color.FromArgb(0x9A, 0x8C, 0x78),
                AiQuizExplainBackground = Color.FromArgb(0xF5, 0xEB, 0xDC),

                AiKeyPointBadgeBackground = clay,
                AiKeyPointBadgeText = Color.FromArgb(0xFF, 0xF8, 0xEE),
                AiWarnBoxBackground = Color.FromArgb(0xF5, 0xE6, 0xC8),
                AiWarnBoxBorder = Color.FromArgb(0xE2, 0xCB, 0x9E),
                AiWarnBoxTitleText = Color.FromArgb(0x7A, 0x5A, 0x1E),
                AiWarnBoxBodyText = Color.FromArgb(0x7A, 0x5A, 0x1E),

                AiAskStripBackground = Color.FromArgb(0xF5, 0xEC, 0xDC),
                AiAskStripBorder = Color.FromArgb(0xE0, 0xCB, 0xA8),
                AiAskBadgeBackground = Color.FromArgb(0xE8, 0xD6, 0xBC),
                AiAskBadgeText = clayDark,

                AiThumbPickerBackground = pageBg,
                AiThumbPickerTopBarBackground = pageBg,
                AiThumbPickerBottomBarBackground = surfaceBg,
                AiThumbPickerDivider = border,
                AiThumbCellBackground = surfaceBg,
                AiThumbCellHoverBackground = Color.FromArgb(0xFB, 0xF7, 0xEE),
                AiThumbCellBorder = border,
                AiThumbCurrentBackground = Color.FromArgb(0xFB, 0xF3, 0xEC),
                AiThumbCurrentBorder = clay,
                AiThumbPageBadgeBackground = Color.FromArgb(0x3A, 0x2E, 0x20),
                AiThumbPageBadgeText = Color.White,
                AiThumbCurrentBadgeBackground = clay,
                AiThumbCurrentBadgeText = Color.White,
                AiThumbCurrentTagBackground = clay,
                AiThumbCurrentTagText = Color.White,
                AiThumbPlaceholderBackground = Color.FromArgb(0xF1, 0xED, 0xE1),
                AiThumbPlaceholderBorder = Color.FromArgb(0xD8, 0xD2, 0xC2),
                AiThumbPlaceholderTitleText = secondary,
                AiThumbPlaceholderSubText = Color.FromArgb(0x8D, 0x84, 0x70),
                AiThumbImageBackground = Color.White,
                AiThumbPreviewBorder = border,
                AiThumbPreviewTextPaneBackground = surfaceBg,
                AiThumbProgressText = clayDark,
                AiThumbProgressCompletedText = Color.FromArgb(0x5A, 0x7D, 0x5A),
                AiThumbSecondaryButtonFill = Color.White,
                AiThumbSecondaryButtonHoverFill = sidebarBg,
                AiThumbSecondaryButtonBorder = Color.FromArgb(0xD8, 0xD2, 0xC2),
                AiThumbSecondaryButtonText = ink,
                AiThumbSwitchButtonFill = sidebarBg,
                AiThumbSwitchButtonHoverFill = Color.FromArgb(0xE5, 0xDF, 0xD2),
                AiThumbSwitchButtonBorder = Color.FromArgb(0xD8, 0xD2, 0xC2),
                AiThumbSwitchButtonText = ink
#endif
            };
        }
    }

    internal static class ThemeManager
    {
        private static readonly object SyncRoot = new object();
        private static AppTheme _current = AppTheme.Teal;

        static ThemeManager()
        {
            ApplyTheme(AppConfig.DefaultSkinTheme);
        }

        public static AppTheme Current
        {
            get
            {
                lock (SyncRoot)
                {
                    return _current;
                }
            }
        }

        public static bool IsTeal => string.Equals(Current.Name, AppConfig.SkinThemeTeal, System.StringComparison.Ordinal);

        public static bool IsWarmPaper => string.Equals(Current.Name, AppConfig.SkinThemeWarmPaper, System.StringComparison.Ordinal);

        public static AppTheme ApplyTheme(string skinThemeName)
        {
            string normalized = AppConfig.NormalizeSkinTheme(skinThemeName);
            AppTheme next = string.Equals(normalized, AppConfig.SkinThemeWarmPaper, System.StringComparison.Ordinal)
                ? AppTheme.WarmPaper
                : AppTheme.Teal;

            lock (SyncRoot)
            {
                _current = next;
                ColorHelper.ApplyTheme(next);
                SubjectColorPalette.SetSkinTheme(next.Name);
                SlideDisplayHelper.SetSkinTheme(next.Name);
            }

            return next;
        }
    }
}
