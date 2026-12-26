using System.Windows;
using System.Windows.Media;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.UI.Controls;
using MaterialDesignThemes.Wpf;

namespace AlMuhasib.UI.Services;

public sealed class ThemeService
{
    /// <summary>Fired after palette, brushes, and chart theme are updated.</summary>
    public static event EventHandler? ThemeChanged;

    // Classic blue-dark — matched to SmarterASP V5 navy (#0A1136 family)
    private const string DarkBg = "#0A1136";
    private const string DarkCard = "#121B42";
    private const string DarkTopBar = "#0E1538";
    private const string DarkBorder = "#2A3558";
    private const string DarkText = "#FFFFFF";
    private const string DarkTextSecondary = "#A8B0C4";
    private const string DarkHint = "#8890A8";
    private const string DarkMutedIcon = "#1A2448";
    private const string DarkAlt = "#161F46";
    private const string DarkHover = "#1E2A52";
    private const string DarkSelected = "#1A3A6C";
    private const string DarkHighlight = "#5BA3D9";
    private const string DarkHighlightLight = "#163A6C";
    private const string DarkHighlightBorder = "#337AB7";
    private const string DarkAccent = "#337AB7";
    private const string DarkAccentLight = "#143A5C";
    private const string DarkAccentDark = "#286090";
    private const string DarkChromeInactive = "#1A2448";
    private const string DarkChromeHover = "#1E2A52";
    private const string DarkSearchBorder = "#3A4570";
    // Soft inset that sits inside cards (not a darker “hole”)
    private const string DarkChartWell = "#161F46";

    private readonly IUserPreferencesService _preferences;
    private readonly ISystemProfileService _systemProfile;

    public ThemeService(IUserPreferencesService preferences, ISystemProfileService systemProfile)
    {
        _preferences = preferences;
        _systemProfile = systemProfile;
    }

    public void ApplyFromPreferences()
    {
        ApplyTheme(_preferences.Current.IsDarkTheme, _preferences.Current.FontScale);
    }

    public void ToggleTheme()
    {
        _preferences.Update(p => p.IsDarkTheme = !p.IsDarkTheme);
        ApplyFromPreferences();
    }

    public void SetFontScale(double scale)
    {
        var clamped = Math.Clamp(scale, 0.9, 1.35);
        _preferences.Update(p => p.FontScale = clamped);
        ApplyFromPreferences();
    }

    public void ApplyTheme(bool isDark, double fontScale)
    {
        var isGold = _systemProfile.ActiveSystem == ApplicationSystemType.GoldShop;
        var palette = new PaletteHelper();
        var theme = palette.GetTheme();
        theme.SetBaseTheme(isDark ? BaseTheme.Dark : BaseTheme.Light);
        if (isGold)
        {
            theme.SetPrimaryColor((Color)ColorConverter.ConvertFromString("#B8860B")!);
            // Soft gold accent — avoid bright yellow ripple/highlight on menus.
            theme.SetSecondaryColor((Color)ColorConverter.ConvertFromString("#C9A227")!);
        }
        else
        {
            theme.SetPrimaryColor((Color)ColorConverter.ConvertFromString("#1565C0")!);
            theme.SetSecondaryColor((Color)ColorConverter.ConvertFromString("#1976D2")!);
        }

        palette.SetTheme(theme);

        if (Application.Current is null) return;

        var res = Application.Current.Resources;

        SetBrush(res, "BackgroundBrush", isDark ? DarkBg : "#F5F7FA");
        SetBrush(res, "CardBrush", isDark ? DarkCard : "#FFFFFF");
        SetBrush(res, "ContentBackground", isDark ? DarkBg : "#F5F7FA");
        SetBrush(res, "TopBarBackground", isDark ? DarkTopBar : "#FFFFFF");
        // Title bar only — cool blue chrome (not plain white) / elevated navy
        SetBrush(res, "AppTitleBarBackground", isDark ? "#1A2550" : "#DCE6F5");
        SetBrush(res, "AppTitleBarAccentLineBrush", isDark ? "#5BA3D9" : "#5B9BD5");
        SetBrush(res, "TitleBarIconBrush", isDark ? "#C5D0E8" : "#1E3A5F");
        SetBrush(res, "TitleBarIconAccentBrush", isDark ? "#64B5F6" : "#1565C0");
        SetBrush(res, "TitleBarIconTealBrush", isDark ? "#4DB6AC" : "#00796B");
        SetBrush(res, "TitleBarIconGreenBrush", isDark ? "#81C784" : "#2E7D32");
        SetBrush(res, "TitleBarIconAmberBrush", isDark ? "#64B5F6" : "#1565C0");
        SetBrush(res, "TitleBarIconBadgeBlueBg", isDark ? "#1A3048" : "#E3F2FD");
        SetBrush(res, "TitleBarIconBadgeBlueFg", isDark ? "#64B5F6" : "#1565C0");
        SetBrush(res, "TitleBarIconBadgeGreenBg", isDark ? "#1B3324" : "#E8F5E9");
        SetBrush(res, "TitleBarIconBadgeGreenFg", isDark ? "#81C784" : "#2E7D32");
        SetBrush(res, "TitleBarIconBadgeAmberBg", isDark ? "#1A3048" : "#E3F2FD");
        SetBrush(res, "TitleBarIconBadgeAmberFg", isDark ? "#64B5F6" : "#1565C0");
        SetBrush(res, "TitleBarIconBadgeTealBg", isDark ? "#1A3330" : "#E0F2F1");
        SetBrush(res, "TitleBarIconBadgeTealFg", isDark ? "#4DB6AC" : "#00796B");
        SetBrush(res, "TitleBarIconBadgeNeutralBg", isDark ? "#243056" : "#ECEFF1");
        SetBrush(res, "TitleBarIconBadgeNeutralFg", isDark ? "#C5D0E8" : "#455A64");
        SetBrush(res, "TitleBarIconBadgeWhatsAppBg", isDark ? "#1B3324" : "#E8F5E9");
        SetBrush(res, "TitleBarIconBadgeWhatsAppFg", isDark ? "#69F0AE" : "#25D366");
        SetBrush(res, "TitleBarIconBadgeRedBg", isDark ? "#3D2226" : "#FFEBEE");
        SetBrush(res, "TitleBarIconBadgeRedFg", isDark ? "#EF5350" : "#C62828");
        SetBrush(res, "TitleBarSearchFieldBackground", isDark ? "#243056" : "#F0F4FA");
        SetBrush(res, "TitleBarSearchFieldFocusBackground", isDark ? "#2C3A62" : "#E8EEF8");
        SetBrush(res, "TitleBarSearchFieldForeground", isDark ? "#E8EEF4" : "#1E3A5F");
        SetBrush(res, "TitleBarSearchFieldHintBrush", isDark ? "#8FA8C4" : "#90A4AE");
        SetBrush(res, "TitleBarSearchFieldIconBrush", isDark ? "#64B5F6" : "#1565C0");
        SetBrush(res, "TitleBarDatePillBackground", isDark ? "#243056" : "#F2F6FC");
        SetBrush(res, "TitleBarDatePillBorder", isDark ? "#3A4870" : "#B8C9E0");
        SetBrush(res, "TitleBarClockPillBackground", isDark ? "#1B3D2A" : "#E8F5E9");
        SetBrush(res, "TitleBarClockPillBorder", isDark ? "#4CAF50" : "#A5D6A7");
        SetBrush(res, "TitleBarClockPillForeground", isDark ? "#A5D6A5" : "#1B5E20");
        SetBrush(res, "TrialChipBackgroundBrush", isDark ? "#3A2A14" : "#FFF4E5");
        SetBrush(res, "TrialChipBorderBrush", isDark ? "#FFB74D" : "#FFB74D");
        SetBrush(res, "TrialChipForegroundBrush", isDark ? "#FFCC80" : "#E65100");
        SetBrush(res, "TrialChipIconBrush", isDark ? "#64B5F6" : "#1565C0");
        SetBrush(res, "TitleBarBranchBadgeBackground", isDark ? "#1A3330" : "#E0F2F1");
        SetBrush(res, "TitleBarBranchBadgeBorder", isDark ? "#2A9D8F" : "#26A69A");
        SetBrush(res, "TitleBarBranchBadgeForeground", isDark ? "#80CBC4" : "#00695C");
        SetBrush(res, "TitleBarBranchBadgeIcon", isDark ? "#4DB6AC" : "#00897B");
        SetBrush(res, "SubtleBorderBrush", isDark ? DarkBorder : "#E8EDF2");
        SetBrush(res, "TextSecondaryBrush", isDark ? DarkTextSecondary : "#757575");
        SetBrush(res, "TextPrimaryBrush", isDark ? DarkText : "#212121");
        SetBrush(res, "HintForegroundBrush", isDark ? DarkHint : "#9E9E9E");
        SetBrush(res, "CardBorderBrush", isDark ? DarkBorder : "#E8EEF5");
        SetBrush(res, "MutedIconBackgroundBrush", isDark ? DarkMutedIcon : "#ECEFF1");
        SetBrush(res, "ChartEmptyIconBrush", isDark ? "#5A7390" : "#BDBDBD");

        // AI Chat surfaces
        SetBrush(res, "AiChatBodyBrush", isDark ? DarkBg : "#F5F7FA");
        SetBrush(res, "AiUserBubbleBrush", isDark ? "#3D7AE0" : "#1565C0");
        SetBrush(res, "AiAssistantBubbleBrush", isDark ? "#1A2550" : "#EEF2F8");
        SetBrush(res, "AiAssistantBubbleBorderBrush", isDark ? "#3A4870" : "#D8E0EC");
        SetBrush(res, "AiAssistantBubbleForegroundBrush", isDark ? DarkText : "#212121");
        SetBrush(res, "AiErrorBubbleBrush", isDark ? "#3D2226" : "#FFEBEE");
        SetBrush(res, "AiErrorBubbleBorderBrush", isDark ? "#EF9A9A" : "#E57373");
        SetBrush(res, "AiComposerFieldBrush", isDark ? "#161F46" : "#F0F4F9");
        SetBrush(res, "AiComposerFieldBorderBrush", isDark ? "#3A4570" : "#D5DEEA");
        SetBrush(res, "AiSuggestionHoverBorderBrush", isDark ? "#5BA3D9" : "#90CAF9");

        // Accent / warning — classic blue in dark (replace cyan/purple)
        SetBrush(res, "AccentBrush", isDark ? DarkAccent : "#00ACC1");
        SetBrush(res, "AccentLightBrush", isDark ? DarkAccentLight : "#E0F7FA");
        SetBrush(res, "AccentDarkBrush", isDark ? DarkAccentDark : "#00838F");
        SetBrush(res, "WarningBrush", isDark ? DarkHighlight : "#7E57C2");

        // Semantic badge surfaces (Paid / Overdue / Pending)
        SetBrush(res, "BadgePaidBackgroundBrush", isDark ? "#1A3328" : "#E8F5E9");
        SetBrush(res, "BadgePaidForegroundBrush", isDark ? "#81C784" : "#2E7D32");
        SetBrush(res, "BadgeOverdueBackgroundBrush", isDark ? "#3D2226" : "#FFEBEE");
        SetBrush(res, "BadgeOverdueForegroundBrush", isDark ? "#EF9A9A" : "#C62828");
        SetBrush(res, "BadgePendingBackgroundBrush", isDark ? DarkMutedIcon : "#F5F5F5");
        SetBrush(res, "BadgePendingForegroundBrush", isDark ? DarkTextSecondary : "#616161");
        SetBrush(res, "TaskColumnNewBrush", isDark ? "#3D2A14" : "#FFF8E1");
        SetBrush(res, "TaskColumnNewForegroundBrush", isDark ? "#FFB74D" : "#F9A825");
        SetBrush(res, "TaskColumnProgressBrush", isDark ? "#163A6C" : "#E3F2FD");
        SetBrush(res, "TaskColumnProgressForegroundBrush", isDark ? "#90CAF9" : "#1565C0");
        SetBrush(res, "TaskColumnDoneBrush", isDark ? "#1A3328" : "#E8F5E9");
        SetBrush(res, "TaskColumnDoneForegroundBrush", isDark ? "#81C784" : "#2E7D32");
        SetBrush(res, "TaskColumnLateBrush", isDark ? "#3D2226" : "#FFEBEE");
        SetBrush(res, "TaskColumnLateForegroundBrush", isDark ? "#EF9A9A" : "#C62828");
        SetBrush(res, "TaskColumnCancelBrush", isDark ? "#243056" : "#ECEFF1");
        SetBrush(res, "TaskColumnCancelForegroundBrush", isDark ? "#B0B8C8" : "#546E7A");

        // Glass / notepad paper
        SetBrush(res, "GlassCardBrush", isDark ? "#33132338" : "#EEFFFFFF");
        SetBrush(res, "ToastSurfaceBrush", isDark ? "#E6121B42" : "#F4FFFFFF");
        SetBrush(res, "NotepadPaperBrush", isDark ? "#1A2A3C" : "#FFF8E1");
        SetBrush(res, "TitleBarButtonHoverBrush", isDark ? "#243056" : "#C5D4E8");

        // Secondary flyout menu surfaces
        SetBrush(res, "FlyoutPanelBrush", isDark ? DarkTopBar : "#F5F7FA");
        SetBrush(res, "FlyoutCardBrush", isDark ? DarkCard : "#FFFFFF");
        SetBrush(res, "FlyoutCardHoverBrush", isDark ? DarkHover : "#E3F2FD");

        // Primary sidebar menu hover/selection (over dark sidebar chrome)
        if (isGold)
        {
            SetBrush(res, "SidebarItemHoverBrush", isDark ? "#2A2416" : "#243018");
            SetBrush(res, "SidebarItemSelectedBrush", isDark ? "#3D3218" : "#3A3014");
            SetBrush(res, "SidebarItemGroupExpandedBrush", isDark ? "#241E12" : "#1E1A10");
            SetBrush(res, "SidebarItemChildHoverBrush", isDark ? "#322A16" : "#2A2414");
            SetBrush(res, "SidebarNavRippleBrush", "#40C9A227");
            res["SidebarNavSelectedBrush"] = CreateSidebarSelectedBrush("#B8860B", "#8A6A08", "#3D2E14");
        }
        else
        {
            SetBrush(res, "SidebarItemHoverBrush", isDark ? "#1A2F4A" : "#1A2F4A");
            SetBrush(res, "SidebarItemSelectedBrush", isDark ? "#1A4D82" : "#1A4D82");
            SetBrush(res, "SidebarItemGroupExpandedBrush", isDark ? "#16233F" : "#152E48");
            SetBrush(res, "SidebarItemChildHoverBrush", isDark ? "#1A2748" : "#173552");
            SetBrush(res, "SidebarNavRippleBrush", "#401A4D82");
            res["SidebarNavSelectedBrush"] = CreateSidebarSelectedBrush("#1A4D82", "#1E5A94", "#163D6B");
        }

        if (isGold)
        {
            SetBrush(res, "PrimaryHueMidBrush", isDark ? "#D4AF37" : "#B8860B");
            SetBrush(res, "PrimaryHueMidForegroundBrush", "#FFFFFF");
            SetBrush(res, "PrimaryHueLightBrush", isDark ? "#3D2E14" : "#FFF8E1");
            SetBrush(res, "PrimaryHueLightForegroundBrush", isDark ? DarkText : "#212121");
            SetBrush(res, "PrimaryHueDarkBrush", isDark ? "#FFF8E1" : "#6D4C00");
            SetBrush(res, "PrimaryHueDarkForegroundBrush", isDark ? "#212121" : "#FFFFFF");
            SetBrush(res, "ChromeTabSelectedBorderBrush", isDark ? "#D4AF37" : "#C9A227");
            SetBrush(res, "ChromeTabSelectedForegroundBrush", isDark ? "#FFF8E1" : "#6D4C00");
            ApplyGoldInvoiceTotalsBrushes(res, isDark);
        }
        else
        {
            SetBrush(res, "PrimaryHueLightBrush", isDark ? DarkHighlightLight : "#E3F2FD");
            SetBrush(res, "PrimaryHueLightForegroundBrush", isDark ? DarkText : "#212121");
            SetBrush(res, "PrimaryHueDarkBrush", isDark ? "#BBDEFB" : "#0D47A1");
            SetBrush(res, "ChromeTabSelectedBorderBrush", isDark ? DarkHighlight : "#90CAF9");
            SetBrush(res, "ChromeTabSelectedForegroundBrush", isDark ? "#BBDEFB" : "#1565C0");
        }

        SetBrush(res, "SearchPanelBackgroundBrush", isDark ? DarkCard : "#FAFCFE");
        SetBrush(res, "SearchPanelBorderBrush", isDark ? DarkSearchBorder : "#D5E3F0");
        SetBrush(res, "SearchResultHoverBrush", isDark ? DarkHover : "#E8F4FD");
        SetBrush(res, "SearchResultTitleBrush", isDark ? DarkText : "#263238");
        SetBrush(res, "SearchResultSubtitleBrush", isDark ? DarkHint : "#757575");
        ApplyProductSuggestionBrushes(res, isDark, isGold);

        res["ChromeTabStripBackground"] = CreateChromeTabStripBrush(isDark);
        ApplyLiquidGlassPalette(res, isDark, isGold);

        // Chrome tabs
        SetBrush(res, "ChromeTabInactiveBrush", isDark ? DarkChromeInactive : "#D5E0EC");
        SetBrush(res, "ChromeTabInactiveBorderBrush", isDark ? DarkSearchBorder : "#B8C9DB");
        SetBrush(res, "ChromeTabHoverBrush", isDark ? DarkChromeHover : "#EBF4FC");
        SetBrush(res, "ChromeTabSelectedBrush", isDark ? DarkCard : "#FFFFFF");
        SetBrush(res, "ChromeTabForegroundBrush", isDark ? "#C5D4E4" : "#37474F");

        // DataGrids
        SetBrush(res, "DataGridBackgroundBrush", isDark ? DarkCard : "#FFFFFF");
        SetBrush(res, "DataGridRowBrush", isDark ? DarkCard : "#FFFFFF");
        SetBrush(res, "DataGridRowAltBrush", isDark ? DarkAlt : "#F7F9FC");
        SetBrush(res, "DataGridRowHoverBrush", isDark ? DarkHover : "#E8F4FD");
        SetBrush(res, "DataGridRowSelectedBrush", isDark ? DarkSelected : "#D6EBFC");
        SetBrush(res, "DataGridHeaderBackgroundBrush", isDark ? DarkAlt : "#EEF3F8");
        SetBrush(res, "DataGridHeaderHoverBrush", isDark ? DarkHover : "#E3F2FD");
        SetBrush(res, "DataGridHeaderForegroundBrush", isDark ? DarkTextSecondary : "#37474F");
        SetBrush(res, "DataGridCellForegroundBrush", isDark ? DarkText : "#263238");
        SetBrush(res, "DataGridGridLineBrush", isDark ? DarkBorder : "#ECEFF1");

        ApplyTableActionBrushes(res, isDark);
        ApplyPanelChromeBrushes(res, isDark);
        ApplyDashboardBrushes(res, isDark);
        ApplyPosBrushes(res, isDark);

        if (!isGold)
            SetBrush(res, "PrimaryHueDarkBrush", isDark ? "#BBDEFB" : "#0D47A1");

        // Highlight — classic blue (not purple)
        SetBrush(res, "HighlightLightBrush", isDark ? DarkHighlightLight : "#E3F2FD");
        SetBrush(res, "HighlightBorderBrush", isDark ? DarkHighlightBorder : "#90CAF9");
        SetBrush(res, "HighlightBrush", isDark ? DarkHighlight : "#1565C0");

        ApplyMaterialDesignCompatBrushes(res, isDark);

        res["NormalFontSize"] = 14.0 * fontScale;
        res["SmallFontSize"] = 12.0 * fontScale;
        res["LargeFontSize"] = 16.0 * fontScale;

        Charts.ChartThemeConfig.ApplyTheme(isDark);
        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Force MaterialDesign legacy/compat brushes to follow classic blue-dark so
    /// cards, paper surfaces, and body text never stay white/black after toggle.
    /// </summary>
    private static void ApplyMaterialDesignCompatBrushes(ResourceDictionary res, bool isDark)
    {
        SetBrush(res, "MaterialDesignPaper", isDark ? DarkCard : "#FFFFFF");
        SetBrush(res, "MaterialDesignBody", isDark ? DarkText : "#212121");
        SetBrush(res, "MaterialDesignBodyLight", isDark ? DarkTextSecondary : "#757575");
        SetBrush(res, "MaterialDesignDivider", isDark ? DarkBorder : "#E0E0E0");
        SetBrush(res, "MaterialDesignToolBarBackground", isDark ? DarkTopBar : "#FFFFFF");

        // MaterialDesignThemes 5 resource keys
        SetBrush(res, "MaterialDesign.Brush.Background", isDark ? DarkBg : "#F5F7FA");
        SetBrush(res, "MaterialDesign.Brush.CardBackground", isDark ? DarkCard : "#FFFFFF");
        SetBrush(res, "MaterialDesign.Brush.Foreground", isDark ? DarkText : "#212121");
        SetBrush(res, "MaterialDesign.Brush.Foreground.Light", isDark ? DarkTextSecondary : "#757575");
        SetBrush(res, "MaterialDesign.Brush.Chip.Background", isDark ? DarkMutedIcon : "#ECEFF1");
        SetBrush(res, "MaterialDesign.Brush.Chip.Background.Outline", isDark ? DarkMutedIcon : "#FFFFFF");
        SetBrush(res, "MaterialDesign.Brush.TextBox.HoverBackground", isDark ? DarkHover : "#EEEEEE");
        SetBrush(res, "MaterialDesign.Brush.TextBox.OutlineInactive", isDark ? DarkBorder : "#89000000");
        SetBrush(res, "MaterialDesign.Brush.CheckBox", isDark ? DarkHighlight : "#89000000");
    }

    private static void SetBrush(ResourceDictionary res, string key, string colorHex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colorHex)!);
        if (brush.CanFreeze)
            brush.Freeze();
        res[key] = brush;
    }

    /// <summary>ألوان بطاقة اقتراحات المواد: نفس التصميم، بدرجات مقروءة في الوضعين.</summary>
    private static void ApplyProductSuggestionBrushes(ResourceDictionary res, bool isDark, bool isGold)
    {
        if (!isDark)
        {
            SetBrush(res, "ProductSuggestionItemBackgroundBrush", "#FAFCFE");
            SetBrush(res, "ProductSuggestionItemBorderBrush", "#E3ECF5");
            SetBrush(res, "ProductSuggestionItemHoverBrush", "#EEF5FF");
            SetBrush(res, "ProductSuggestionNameBrush", "#1A237E");
            SetBrush(res, "ProductSuggestionScientificBrush", "#607D8B");
            SetBrush(res, "ProductSuggestionChassisBrush", "#5D4037");
            SetBrush(res, "ProductSuggestionStockBackgroundBrush", isGold ? "#FFF8E1" : "#E3F2FD");
            SetBrush(res, "ProductSuggestionStockForegroundBrush", "#1565C0");
            SetBrush(res, "ProductSuggestionPriceBackgroundBrush", "#FFF8E1");
            SetBrush(res, "ProductSuggestionPriceForegroundBrush", "#F57F17");
            return;
        }

        SetBrush(res, "ProductSuggestionItemBackgroundBrush", "#1A2448");
        SetBrush(res, "ProductSuggestionItemBorderBrush", DarkSearchBorder);
        SetBrush(res, "ProductSuggestionItemHoverBrush", "#243056");
        SetBrush(res, "ProductSuggestionNameBrush", isGold ? "#FFE082" : "#C5D0FF");
        SetBrush(res, "ProductSuggestionScientificBrush", "#B0BEC5");
        SetBrush(res, "ProductSuggestionChassisBrush", "#E6D3C4");
        SetBrush(res, "ProductSuggestionStockBackgroundBrush", isGold ? "#3D2E14" : DarkHighlightLight);
        SetBrush(res, "ProductSuggestionStockForegroundBrush", isGold ? "#FFE082" : "#90CAF9");
        SetBrush(res, "ProductSuggestionPriceBackgroundBrush", "#3D2A14");
        SetBrush(res, "ProductSuggestionPriceForegroundBrush", "#FFB74D");
    }

    /// <summary>
    /// مادة الزجاج السائل الموحّدة للأسطح الثلاثة: أزرار الشريط تحت التبويبات، أزرار الكارد الأزرق، وإشعار الأسفل.
    /// ألوان المادة نفسها معرّفة في <see cref="LiquidGlassPalettes"/>؛ هنا تُنشر للوضع الحالي مع ألوان المحتوى فوقها.
    /// </summary>
    private static void ApplyLiquidGlassPalette(ResourceDictionary res, bool isDark, bool isGold)
    {
        res[LiquidGlassChrome.StandardPaletteKey] = LiquidGlassPalettes.Create(LiquidGlassTone.Standard, isDark, isGold);
        res[LiquidGlassChrome.OnBluePaletteKey] = LiquidGlassPalettes.Create(LiquidGlassTone.OnBlue, isDark, isGold);
        res[LiquidGlassChrome.NotificationPaletteKey] = LiquidGlassPalettes.Create(LiquidGlassTone.Notification, isDark, isGold);
        res[LiquidGlassChrome.HeaderPaletteKey] = LiquidGlassPalettes.Create(LiquidGlassTone.Header, isDark, isGold);

        SetBrush(res, "QuickDockForegroundBrush", isDark ? "#F4F7FC" : isGold ? "#4A3410" : "#1C2B40");
        SetBrush(res, "QuickDockSeparatorBrush", isDark ? "#33FFFFFF" : isGold ? "#44907848" : "#335C7590");

        SetBrush(res, "NotificationIconFillBrush", isDark ? "#33E2B06A" : isGold ? "#33C9A24A" : "#33D4A056");
        SetBrush(res, "NotificationIconForegroundBrush", isDark ? "#F0C48A" : isGold ? "#8A6420" : "#B8742A");
        SetBrush(res, "NotificationActionForegroundBrush", isDark ? "#D6E8FF" : isGold ? "#6D4C00" : "#1E5A96");
        SetBrush(res, "NotificationCloseForegroundBrush", isDark ? "#D5DEE8" : "#5C6B7A");
        SetBrush(res, "NotificationCloseHoverBrush", isDark ? "#22FFFFFF" : "#14000000");

        // جو ملوّن خلف زجاج رأس الجداول — في الفاتح لون أزرق رمادي واضح حتى تظهر الشفافية.
        res["ListHeaderGlassAtmosphereBrush"] = CreateListHeaderAtmosphereBrush(isDark, isGold);
        SetBrush(res, "ListHeaderGlassOrbPrimaryBrush", isDark ? "#282196F3" : isGold ? "#38C9A24A" : "#402196F3");
        SetBrush(res, "ListHeaderGlassOrbSecondaryBrush", isDark ? "#2226A69A" : isGold ? "#30E8C878" : "#3226A69A");
    }

    private static LinearGradientBrush CreateListHeaderAtmosphereBrush(bool isDark, bool isGold)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        if (isDark)
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#B0121B42")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#90182038")!, 0.55));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#A01E3A58")!, 1));
        }
        else if (isGold)
        {
            // شامبانيا دافئ تحت الزجاج — يختلف عن خلفية الصفحة البيضاء.
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#E8F3E4C2")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#D8E8D4A0")!, 0.5));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#C8DCC090")!, 1));
        }
        else
        {
            // أزرق رمادي صريح تحت الصقيع — الزجاج يُقرأ شفافاً في الوايت مود.
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#E6C5D8EE")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#D4A8C4E0")!, 0.48));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#C8B0D0EC")!, 1));
        }

        if (brush.CanFreeze)
            brush.Freeze();
        return brush;
    }

    private static void ApplyGoldInvoiceTotalsBrushes(ResourceDictionary res, bool isDark)
    {
        res["GoldInvoiceTotalsBackgroundBrush"] = CreateGoldInvoiceTotalsBrush(isDark);
        SetBrush(res, "GoldInvoiceTotalsTextBrush", isDark ? DarkText : "#5D4037");
        SetBrush(res, "GoldInvoiceTotalsAccentBrush", isDark ? "#D4AF37" : "#8B6914");
        SetBrush(res, "GoldInvoiceTotalsMutedBrush", isDark ? "#BCAAA4" : "#8D6E63");
    }

    private static T FreezeBrush<T>(T brush) where T : Freezable
    {
        if (brush.CanFreeze)
            brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush CreateGoldInvoiceTotalsBrush(bool isDark)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        if (isDark)
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#2A2418")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1A160E")!, 1));
        }
        else
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FFF8E7")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#F5E6C8")!, 1));
        }

        return FreezeBrush(brush);
    }

    private static LinearGradientBrush CreateChromeTabStripBrush(bool isDark)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        if (isDark)
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(DarkCard)!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(DarkTopBar)!, 1));
        }
        else
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#EEF3F9")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#E3EBF4")!, 1));
        }
        return FreezeBrush(brush);
    }

    private static void ApplyTableActionBrushes(ResourceDictionary res, bool isDark)
    {
        if (isDark)
        {
            SetBrush(res, "TableEditIconBackgroundBrush", "#1E3A5F");
            SetBrush(res, "TableEditIconBorderBrush", "#42A5F6");
            SetBrush(res, "TableEditIconForegroundBrush", "#90CAF9");
            SetBrush(res, "TableEditIconHoverBackgroundBrush", "#254775");

            SetBrush(res, "TableDeleteIconBackgroundBrush", "#3D2226");
            SetBrush(res, "TableDeleteIconBorderBrush", "#EF5350");
            SetBrush(res, "TableDeleteIconForegroundBrush", "#FFAB91");
            SetBrush(res, "TableDeleteIconHoverBackgroundBrush", "#4D2A30");

            SetBrush(res, "TableViewIconBackgroundBrush", "#1A3D38");
            SetBrush(res, "TableViewIconBorderBrush", "#4DB6AC");
            SetBrush(res, "TableViewIconForegroundBrush", "#80CBC4");
            SetBrush(res, "TableViewIconHoverBackgroundBrush", "#234A45");

            SetBrush(res, "TablePrintIconBackgroundBrush", "#1A3048");
            SetBrush(res, "TablePrintIconBorderBrush", "#64B5F6");
            SetBrush(res, "TablePrintIconForegroundBrush", "#90CAF9");
            SetBrush(res, "TablePrintIconHoverBackgroundBrush", "#254775");

            SetBrush(res, "TableSecondaryIconBackgroundBrush", DarkMutedIcon);
            SetBrush(res, "TableSecondaryIconBorderBrush", "#78909C");
            SetBrush(res, "TableSecondaryIconForegroundBrush", DarkTextSecondary);
            SetBrush(res, "TableSecondaryIconHoverBackgroundBrush", DarkHover);

            SetBrush(res, "TableAttachIconBackgroundBrush", "#1A3048");
            SetBrush(res, "TableAttachIconBorderBrush", "#64B5F6");
            SetBrush(res, "TableAttachIconForegroundBrush", "#90CAF9");
            SetBrush(res, "TableAttachIconHoverBackgroundBrush", DarkHover);
        }
        else
        {
            SetBrush(res, "TableEditIconBackgroundBrush", "#E3F2FD");
            SetBrush(res, "TableEditIconBorderBrush", "#90CAF9");
            SetBrush(res, "TableEditIconForegroundBrush", "#1565C0");
            SetBrush(res, "TableEditIconHoverBackgroundBrush", "#BBDEFB");

            SetBrush(res, "TableDeleteIconBackgroundBrush", "#FFEBEE");
            SetBrush(res, "TableDeleteIconBorderBrush", "#EF9A9A");
            SetBrush(res, "TableDeleteIconForegroundBrush", "#C62828");
            SetBrush(res, "TableDeleteIconHoverBackgroundBrush", "#FFCDD2");

            SetBrush(res, "TableViewIconBackgroundBrush", "#E0F2F1");
            SetBrush(res, "TableViewIconBorderBrush", "#80CBC4");
            SetBrush(res, "TableViewIconForegroundBrush", "#00695C");
            SetBrush(res, "TableViewIconHoverBackgroundBrush", "#B2DFDB");

            SetBrush(res, "TablePrintIconBackgroundBrush", "#E3F2FD");
            SetBrush(res, "TablePrintIconBorderBrush", "#90CAF9");
            SetBrush(res, "TablePrintIconForegroundBrush", "#1565C0");
            SetBrush(res, "TablePrintIconHoverBackgroundBrush", "#BBDEFB");

            SetBrush(res, "TableSecondaryIconBackgroundBrush", "#ECEFF1");
            SetBrush(res, "TableSecondaryIconBorderBrush", "#B0BEC5");
            SetBrush(res, "TableSecondaryIconForegroundBrush", "#455A64");
            SetBrush(res, "TableSecondaryIconHoverBackgroundBrush", "#CFD8DC");

            SetBrush(res, "TableAttachIconBackgroundBrush", "#E3F2FD");
            SetBrush(res, "TableAttachIconBorderBrush", "#90CAF9");
            SetBrush(res, "TableAttachIconForegroundBrush", "#1565C0");
            SetBrush(res, "TableAttachIconHoverBackgroundBrush", "#BBDEFB");
        }
    }

    private static void ApplyPanelChromeBrushes(ResourceDictionary res, bool isDark)
    {
        SetBrush(res, "PanelCloseForegroundBrush", isDark ? DarkTextSecondary : "#90A4AE");
        SetBrush(res, "PanelCloseBorderBrush", isDark ? DarkSearchBorder : "#E0E0E0");
        SetBrush(res, "PanelCloseHoverBackgroundBrush", isDark ? "#3D2226" : "#FFEBEE");
        SetBrush(res, "PanelCloseHoverBorderBrush", isDark ? "#EF5350" : "#EF9A9A");
        SetBrush(res, "PanelCloseHoverForegroundBrush", "#C62828");
        SetBrush(res, "PanelClosePressedBackgroundBrush", isDark ? "#4D2A30" : "#FFCDD2");
    }

    private static void ApplyPosBrushes(ResourceDictionary res, bool isDark)
    {
        // Retail POS surfaces — readable in light and dark without pastel-on-dark clash.
        SetBrush(res, "PosProductCardBackgroundBrush", isDark ? "#1A2744" : "#F5F9FF");
        SetBrush(res, "PosProductCardHoverBackgroundBrush", isDark ? "#223356" : "#EEF5FF");
        SetBrush(res, "PosProductCardBorderBrush", isDark ? "#2F4570" : "#D7E6F7");
        SetBrush(res, "PosProductCardBorderHoverBrush", isDark ? "#5BA3D9" : "#90CAF9");

        SetBrush(res, "PosAccentBrush", isDark ? "#64B5F6" : "#1565C0");
        SetBrush(res, "PosAccentDarkBrush", isDark ? "#BBDEFB" : "#0D47A1");
        SetBrush(res, "PosAccentSurfaceBrush", isDark ? "#1A3048" : "#E3F2FD");
        SetBrush(res, "PosAccentSurfaceBorderBrush", isDark ? "#2F4570" : "#BBDEFB");

        SetBrush(res, "PosSuccessBrush", isDark ? "#81C784" : "#2E7D32");
        SetBrush(res, "PosSuccessDarkBrush", isDark ? "#A5D6A7" : "#1B5E20");
        SetBrush(res, "PosSuccessSurfaceBrush", isDark ? "#1B3324" : "#E8F5E9");
        SetBrush(res, "PosWarningBrush", isDark ? "#FFB74D" : "#EF6C00");
        SetBrush(res, "PosWarningDarkBrush", isDark ? "#FFCC80" : "#E65100");
        SetBrush(res, "PosWarningSurfaceBrush", isDark ? "#3D2A14" : "#FFF3E0");
        SetBrush(res, "PosDangerBrush", isDark ? "#EF5350" : "#C62828");
        SetBrush(res, "PosDangerSurfaceBrush", isDark ? "#3D2226" : "#FFEBEE");
        SetBrush(res, "PosMutedTextBrush", isDark ? DarkTextSecondary : "#78909C");

        SetBrush(res, "PosChipSelectedBackgroundBrush", isDark ? "#1565C0" : "#1565C0");
        SetBrush(res, "PosChipSelectedBorderBrush", isDark ? "#42A5F5" : "#0D47A1");
        SetBrush(res, "PosChipSelectedForegroundBrush", "#FFFFFF");

        SetBrush(res, "PosActionPayBrush", isDark ? "#388E3C" : "#2E7D32");
        SetBrush(res, "PosActionPayHoverBrush", isDark ? "#2E7D32" : "#1B5E20");
        SetBrush(res, "PosActionHoldBrush", isDark ? "#1E88E5" : "#1565C0");
        SetBrush(res, "PosActionHoldHoverBrush", isDark ? "#1565C0" : "#0D47A1");
        SetBrush(res, "PosActionClearBrush", isDark ? "#FB8C00" : "#EF6C00");
        SetBrush(res, "PosActionClearHoverBrush", isDark ? "#EF6C00" : "#E65100");
        SetBrush(res, "PosActionAddBrush", isDark ? "#1E88E5" : "#1565C0");
        SetBrush(res, "PosActionAddHoverBrush", isDark ? "#1565C0" : "#0D47A1");
        SetBrush(res, "PosActionForegroundBrush", "#FFFFFF");
    }

    private static void ApplyDashboardBrushes(ResourceDictionary res, bool isDark)
    {
        res["DashboardAmbientBrush"] = CreateDashboardAmbientBrush(isDark);
        res["DashboardHeroBrush"] = CreateDashboardHeroBrush(isDark);
        res["DashboardGlassChipBrush"] = CreateDashboardGlassChipBrush(isDark);

        SetBrush(res, "DashboardTasksPanelBrush", isDark ? "#152A40" : "#F8FAFC");
        SetBrush(res, "DashboardTasksPanelBorderBrush", isDark ? DarkBorder : "#E2E8F0");
        SetBrush(res, "DashboardAlertsPanelBrush", isDark ? "#2A2218" : "#FFFBF0");
        SetBrush(res, "DashboardAlertsPanelBorderBrush", isDark ? "#4A3A22" : "#FFE0B2");
        SetBrush(res, "DashboardItemBrush", isDark ? DarkCard : "#FFFFFF");
        SetBrush(res, "DashboardItemBorderBrush", isDark ? DarkBorder : "#E2E8F0");
        SetBrush(res, "DashboardItemHoverBrush", isDark ? DarkHover : "#F1F5F9");
        SetBrush(res, "DashboardChartWellBrush", isDark ? DarkChartWell : "#F8FAFC");
        SetBrush(res, "DashboardChartWellBorderBrush", isDark ? "#243056" : "#EEF2F7");
        SetBrush(res, "DashboardChartCardBrush", isDark ? DarkCard : "#FFFFFF");
        SetBrush(res, "DashboardChartHeaderBrush", isDark ? DarkCard : "#FFFFFF");
        SetBrush(res, "DashboardSuccessPanelBrush", isDark ? "#1A2E22" : "#E8F5E9");
        SetBrush(res, "DashboardSuccessPanelBorderBrush", isDark ? "#2E4D38" : "#C8E6C9");
        SetBrush(res, "DashboardSuccessForegroundBrush", isDark ? "#81C784" : "#2E7D32");
        // Glass on hero: translucent dark navy in dark (not near-white).
        SetBrush(res, "DashboardQuickActionBrush", isDark ? "#D0121B42" : "#F5FFFFFF");
        SetBrush(res, "DashboardQuickActionBorderBrush", isDark ? "#40FFFFFF" : "#22000000");
        // مادة الأزرار نفسها تأتي من LiquidGlassOnBluePalette؛ هنا ألوان المحتوى فقط.
        SetBrush(res, "DashboardHeroActionForegroundBrush", "#FFFFFFFF");
        SetBrush(res, "DashboardHeroActionIconWellBrush", isDark ? "#26FFFFFF" : "#30FFFFFF");
        SetBrush(res, "DashboardQuickActionTitleBrush", isDark ? DarkText : "#212121");
        SetBrush(res, "DashboardQuickActionSubtitleBrush", isDark ? DarkTextSecondary : "#616161");
        SetBrush(res, "DashboardAlertTitleBrush", isDark ? "#FFB74D" : "#E65100");
        SetBrush(res, "DashboardAlertBodyBrush", isDark ? "#BCAAA4" : "#6D4C41");
        SetBrush(res, "DashboardAlertItemBorderBrush", isDark ? "#5D4037" : "#FFE082");

        // Invoice / price-check surfaces that were hardcoded pastel/white.
        res["InvoiceSalesHeaderBrush"] = CreateInvoiceSalesHeaderBrush(isDark);
        res["InvoiceSalesTotalsBrush"] = CreateInvoiceSalesTotalsBrush(isDark);
        res["InvoicePurchaseHeaderBrush"] = CreateInvoicePurchaseHeaderBrush(isDark);
        res["InvoicePurchaseTotalsBrush"] = CreateInvoicePurchaseTotalsBrush(isDark);
        SetBrush(res, "PriceCheckSurfaceBrush", isDark ? "#152A22" : "#F1F8E9");
        SetBrush(res, "PriceCheckTitleBrush", isDark ? "#A5D6A7" : "#33691E");
        SetBrush(res, "PriceCheckBodyBrush", isDark ? "#81C784" : "#558B2F");
        SetBrush(res, "PriceCheckProductBrush", isDark ? DarkText : "#1B5E20");
        SetBrush(res, "HelpListItemHoverBrush", isDark ? DarkHover : "#F5FAFF");
        SetBrush(res, "HelpListItemSelectedBrush", isDark ? DarkSelected : "#E3F2FD");
        SetBrush(res, "HelpVideoTitleBrush", isDark ? DarkHighlight : "#1A237E");

        SetBrush(res, "DashboardKpiGreenBrush", isDark ? "#81C784" : "#2E7D32");
        SetBrush(res, "DashboardKpiGreenLightBrush", isDark ? "#1B3324" : "#E8F5E9");
        SetBrush(res, "DashboardKpiOrangeBrush", isDark ? "#FFB74D" : "#EF6C00");
        SetBrush(res, "DashboardKpiOrangeLightBrush", isDark ? "#3D2A14" : "#FFF3E0");
        SetBrush(res, "DashboardKpiBlueBrush", isDark ? "#64B5F6" : "#1565C0");
        SetBrush(res, "DashboardKpiBlueLightBrush", isDark ? DarkHighlightLight : "#E3F2FD");
        SetBrush(res, "DashboardKpiRedBrush", isDark ? "#EF5350" : "#C62828");
        SetBrush(res, "DashboardKpiRedLightBrush", isDark ? "#3D2226" : "#FFEBEE");
        SetBrush(res, "DashboardKpiIndigoBrush", isDark ? "#90CAF9" : "#1565C0");
        SetBrush(res, "DashboardKpiIndigoLightBrush", isDark ? "#1A3048" : "#E3F2FD");
        SetBrush(res, "DashboardKpiPinkBrush", isDark ? "#F48FB1" : "#AD1457");
        SetBrush(res, "DashboardKpiPinkLightBrush", isDark ? "#3D2230" : "#FCE4EC");
        SetBrush(res, "DashboardKpiTealBrush", isDark ? "#4DB6AC" : "#00695C");
        SetBrush(res, "DashboardKpiTealLightBrush", isDark ? "#1A3330" : "#E0F2F1");
        SetBrush(res, "DashboardKpiPurpleBrush", isDark ? "#CE93D8" : "#6A1B9A");
        SetBrush(res, "DashboardKpiPurpleLightBrush", isDark ? "#2E1A36" : "#F3E5F5");

        SetBrush(res, "DashboardPriorityHighBrush", isDark ? "#EF5350" : "#C62828");
        SetBrush(res, "DashboardPriorityHighLightBrush", isDark ? "#3D2226" : "#FFEBEE");
        SetBrush(res, "DashboardPriorityMediumBrush", isDark ? "#FFB74D" : "#EF6C00");
        SetBrush(res, "DashboardPriorityMediumLightBrush", isDark ? "#3D2A14" : "#FFF3E0");
        SetBrush(res, "DashboardPriorityLowBrush", isDark ? "#64B5F6" : "#1565C0");
        SetBrush(res, "DashboardPriorityLowLightBrush", isDark ? DarkHighlightLight : "#E3F2FD");

        SetBrush(res, "DashboardIconBadgeBlueBrush", isDark ? DarkHighlightLight : "#E3F2FD");
        SetBrush(res, "DashboardIconBadgeRedBrush", isDark ? "#3D2226" : "#FFEBEE");
        SetBrush(res, "DashboardIconBadgeCyanBrush", isDark ? "#143A5C" : "#E0F7FA");
        SetBrush(res, "DashboardIconBadgeAccentBrush", isDark ? "#143A5C" : "#E0F7FA");

        res["NotificationDrawerHeaderBrush"] = CreateNotificationDrawerHeaderBrush(isDark);
    }

    private static LinearGradientBrush CreateNotificationDrawerHeaderBrush(bool isDark)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        if (isDark)
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#123A5C")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1A4F7A")!, 0.55));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#286090")!, 1));
        }
        else
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1565C0")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1E88E5")!, 1));
        }

        return FreezeBrush(brush);
    }

    private static LinearGradientBrush CreateDashboardAmbientBrush(bool isDark)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        if (isDark)
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0A1136")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0C1234")!, 0.55));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0E1538")!, 1));
        }
        else
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#EEF2F9")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#E6ECF6")!, 0.55));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#F3F6FB")!, 1));
        }

        return FreezeBrush(brush);
    }

    private static LinearGradientBrush CreateDashboardHeroBrush(bool isDark)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        if (isDark)
        {
            // Classic navy → SmarterASP blue accent
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0A1136")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#123A5C")!, 0.45));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#286090")!, 0.82));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#337AB7")!, 1));
        }
        else
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0A3D7A")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1565C0")!, 0.45));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1E88E5")!, 0.82));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#26A69A")!, 1));
        }

        return FreezeBrush(brush);
    }

    private static LinearGradientBrush CreateDashboardGlassChipBrush(bool isDark)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        if (isDark)
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#33FFFFFF")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#18FFFFFF")!, 1));
        }
        else
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#40FFFFFF")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#24FFFFFF")!, 1));
        }

        return FreezeBrush(brush);
    }

    private static LinearGradientBrush CreateSidebarSelectedBrush(string start, string mid, string end)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(start)!, 0));
        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(mid)!, 0.55));
        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(end)!, 1));
        return FreezeBrush(brush);
    }

    private static LinearGradientBrush CreateInvoiceSalesHeaderBrush(bool isDark)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        if (isDark)
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1A2E22")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(DarkCard)!, 1));
        }
        else
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#F1F8F4")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FFFFFF")!, 1));
        }

        return FreezeBrush(brush);
    }

    private static LinearGradientBrush CreateInvoiceSalesTotalsBrush(bool isDark)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        if (isDark)
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1A2E22")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#243D2E")!, 1));
        }
        else
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#E8F5E9")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#C8E6C9")!, 1));
        }

        return FreezeBrush(brush);
    }

    private static LinearGradientBrush CreateInvoicePurchaseHeaderBrush(bool isDark)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        if (isDark)
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(DarkHighlightLight)!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(DarkCard)!, 1));
        }
        else
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#E3F2FD")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FFFFFF")!, 1));
        }

        return FreezeBrush(brush);
    }

    private static LinearGradientBrush CreateInvoicePurchaseTotalsBrush(bool isDark)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        if (isDark)
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(DarkHighlightLight)!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1A3048")!, 1));
        }
        else
        {
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#E3F2FD")!, 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#BBDEFB")!, 1));
        }

        return FreezeBrush(brush);
    }
}
