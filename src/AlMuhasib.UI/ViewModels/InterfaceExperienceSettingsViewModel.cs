using System.Collections.ObjectModel;
using System.Windows.Media;
using AlMuhasib.Core.Models.Ux;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MaterialDesignThemes.Wpf;

namespace AlMuhasib.UI.ViewModels;

public partial class InterfaceExperienceSettingsViewModel : ViewModelBase
{
    private readonly InterfaceExperienceController _controller;
    private readonly AppPageCatalog _catalog;
    private readonly CurrentUserService _currentUser;
    private readonly IToastNotificationService _toast;
    private bool _suspend;

    public InterfaceExperienceSettingsViewModel(
        InterfaceExperienceController controller,
        AppPageCatalog catalog,
        CurrentUserService currentUser,
        IToastNotificationService toast)
    {
        _controller = controller;
        _catalog = catalog;
        _currentUser = currentUser;
        _toast = toast;
        PageTitle = "إعدادات الواجهة والميزات";
        Load();
    }

    public ObservableCollection<LauncherPageChoice> PageChoices { get; } = [];
    public ObservableCollection<InterfaceTileEditItem> Tiles { get; } = [];
    public IReadOnlyList<IconChoice> IconChoices { get; } = IconLibrary.All;
    public IReadOnlyList<GradientChoice> GradientChoices { get; } = GradientLibrary.All;

    [ObservableProperty]
    private bool _isSimpleMode;

    [ObservableProperty]
    private bool _isIconPickerOpen;

    public InterfaceTileEditItem? IconTarget { get; private set; }

    partial void OnIsSimpleModeChanged(bool value)
    {
        if (_suspend)
            return;

        _controller.SetMode(CurrentUserId, value
            ? InterfaceExperienceMode.Simple
            : InterfaceExperienceMode.Advanced);
        _toast.ShowSuccess(value
            ? "تم التبديل إلى الواجهة البسيطة"
            : "تم التبديل إلى الواجهة المتقدمة");
    }

    [RelayCommand]
    private void BeginIconPick(InterfaceTileEditItem? tile)
    {
        if (tile is null)
            return;

        IconTarget = tile;
        IsIconPickerOpen = true;
    }

    [RelayCommand]
    private void PickIcon(IconChoice? choice)
    {
        if (IconTarget is null || choice is null)
            return;

        IconTarget.SetIcon(choice.Name);
        IsIconPickerOpen = false;
    }

    [RelayCommand]
    private void ResetTiles()
    {
        if (!BeautifulMessageDialog.ShowConfirm(
                "ستعود مربعات لوحة التحكم إلى الترتيب والأسماء والألوان الافتراضية.",
                "استعادة الافتراضي"))
            return;

        _controller.ResetTiles(CurrentUserId);
        Load();
        _toast.ShowSuccess("تمت استعادة مربعات لوحة التحكم الافتراضية");
    }

    public void MoveTile(int fromSlot, int toSlot)
    {
        if (fromSlot == toSlot)
            return;

        var list = Tiles.ToList();
        var moving = list.FirstOrDefault(t => t.Slot == fromSlot);
        var target = list.FirstOrDefault(t => t.Slot == toSlot);
        if (moving is null || target is null)
            return;

        var fromIndex = list.IndexOf(moving);
        var toIndex = list.IndexOf(target);
        list.RemoveAt(fromIndex);
        list.Insert(toIndex, moving);

        _suspend = true;
        foreach (var tile in list)
            tile.Suspend();

        Tiles.Clear();
        for (var i = 0; i < list.Count; i++)
        {
            list[i].Slot = i;
            list[i].Resume();
            Tiles.Add(list[i]);
        }

        _suspend = false;
        Persist();
    }

    public void Persist()
    {
        if (_suspend)
            return;

        _controller.SaveTiles(CurrentUserId, Tiles.Select(ToPreference).ToList());
    }

    private void Load()
    {
        _suspend = true;
        var profile = _controller.ProfileFor(CurrentUserId);
        IsSimpleMode = profile is { HasChosenInterfaceMode: true, Mode: InterfaceExperienceMode.Simple };

        PageChoices.Clear();
        PageChoices.Add(new LauncherPageChoice { Key = "", Title = "موضع فارغ" });
        foreach (var page in _catalog.Pages
                     .Where(p => p.IsVisible && _currentUser.CanView(p.ScreenName))
                     .OrderBy(p => p.Title, StringComparer.CurrentCulture))
        {
            PageChoices.Add(LauncherPageChoice.From(page));
        }

        var known = _catalog.Pages.Select(p => p.Key).ToList();
        var visible = _catalog.Pages.Where(p => p.IsVisible).Select(p => p.Key).ToList();
        var resolved = InterfaceExperienceLogic.Resolve(profile?.Tiles, known, visible);
        foreach (var slot in resolved.Where(s => !string.IsNullOrWhiteSpace(s.PageKey)))
        {
            if (PageChoices.All(c => !string.Equals(c.Key, slot.PageKey, StringComparison.OrdinalIgnoreCase)))
            {
                var missing = _catalog.Find(slot.PageKey);
                PageChoices.Add(new LauncherPageChoice
                {
                    Key = slot.PageKey,
                    Title = missing?.Title ?? "صفحة غير متاحة",
                    TabTitle = missing?.TabTitle ?? ""
                });
            }
        }

        Tiles.Clear();
        foreach (var slot in resolved)
            Tiles.Add(CreateItem(slot));

        _suspend = false;
    }

    private InterfaceTileEditItem CreateItem(SimpleDashboardTilePreference slot)
    {
        var page = _catalog.Find(slot.PageKey);
        var suggestion = page is null ? "" : InterfaceExperienceLogic.SuggestedDisplayName(page.Key) ?? page.Title;
        var display = slot.IsEmpty
            ? ""
            : string.IsNullOrWhiteSpace(slot.DisplayName) ? suggestion : slot.DisplayName!;
        var colors = InterfaceExperienceLogic.GradientFor(slot.Slot, slot.GradientStart, slot.GradientEnd);
        var item = new InterfaceTileEditItem(Persist, key => _catalog.Find(key))
        {
            Slot = slot.Slot,
            PageKey = slot.IsEmpty ? "" : slot.PageKey,
            DisplayName = display,
            IconKind = TileAppearance.ParseIcon(slot.IconKind, page?.Icon ?? PackIconKind.Apps).ToString(),
            GradientStart = colors.Start,
            GradientEnd = colors.End
        };
        item.RefreshAppearance();
        item.Resume();
        return item;
    }

    private SimpleDashboardTilePreference ToPreference(InterfaceTileEditItem item)
    {
        var page = _catalog.Find(item.PageKey);
        var empty = page is null || string.IsNullOrWhiteSpace(item.PageKey);
        var suggestion = page is null ? null : InterfaceExperienceLogic.SuggestedDisplayName(page.Key) ?? page.Title;
        var typed = item.DisplayName?.Trim();
        return new SimpleDashboardTilePreference
        {
            Slot = item.Slot,
            IsEmpty = empty,
            PageKey = empty ? "" : page!.Key,
            DisplayName = empty || string.IsNullOrWhiteSpace(typed) || typed == suggestion ? null : typed,
            IconKind = empty || item.IconKind == page?.Icon.ToString() ? null : item.IconKind,
            GradientStart = item.GradientStart,
            GradientEnd = item.GradientEnd
        };
    }

    private int CurrentUserId => _currentUser.UserId ?? 0;
}

public sealed class LauncherPageChoice
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string TabTitle { get; init; } = "";

    public static LauncherPageChoice From(AppPageEntry page) => new()
    {
        Key = page.Key,
        Title = page.Title,
        TabTitle = page.TabTitle
    };
}

public sealed record IconChoice(string Name, PackIconKind Kind);

public sealed class GradientChoice
{
    public required string Name { get; init; }
    public required string Start { get; init; }
    public required string End { get; init; }
    public Color StartColor { get; init; }
    public Color EndColor { get; init; }
}

public partial class InterfaceTileEditItem : ObservableObject
{
    private readonly Action _edited;
    private readonly Func<string, AppPageEntry?> _findPage;
    private bool _suspend = true;

    public InterfaceTileEditItem(Action edited, Func<string, AppPageEntry?> findPage)
    {
        _edited = edited;
        _findPage = findPage;
    }

    [ObservableProperty]
    private int _slot;

    [ObservableProperty]
    private string _pageKey = "";

    [ObservableProperty]
    private string _displayName = "";

    [ObservableProperty]
    private string _iconKind = "Apps";

    [ObservableProperty]
    private string _gradientStart = "#1565C0";

    [ObservableProperty]
    private string _gradientEnd = "#42A5F5";

    [ObservableProperty]
    private string _hint = "لن يظهر هذا الموضع في لوحة التحكم";

    [ObservableProperty]
    private Brush _previewBrush = Brushes.Transparent;

    public int Number => Slot + 1;

    public PackIconKind Icon => TileAppearance.ParseIcon(IconKind, PackIconKind.Apps);

    public void Suspend() => _suspend = true;

    public void Resume() => _suspend = false;

    public void SetIcon(string name) => IconKind = name;

    [RelayCommand]
    private void UseGradient(GradientChoice? choice)
    {
        if (choice is null)
            return;

        _suspend = true;
        GradientStart = choice.Start;
        GradientEnd = choice.End;
        _suspend = false;
        RefreshAppearance();
        _edited();
    }

    public void RefreshAppearance()
    {
        var page = string.IsNullOrWhiteSpace(PageKey) ? null : _findPage(PageKey);
        Hint = page is null
            ? "لن يظهر هذا الموضع في لوحة التحكم"
            : $"يفتح صفحة: {page.TabTitle}";
        PreviewBrush = TileAppearance.CreateBrush(GradientStart, GradientEnd);
        OnPropertyChanged(nameof(Icon));
        OnPropertyChanged(nameof(Number));
    }

    partial void OnPageKeyChanged(string value)
    {
        if (_suspend)
            return;

        var page = string.IsNullOrWhiteSpace(value) ? null : _findPage(value);
        var auto = page is null ? "" : InterfaceExperienceLogic.SuggestedDisplayName(page.Key) ?? page.Title;
        _suspend = true;
        DisplayName = auto;
        if (page is not null)
            IconKind = page.Icon.ToString();
        _suspend = false;
        RefreshAppearance();
        _edited();
    }

    partial void OnDisplayNameChanged(string value)
    {
        if (_suspend)
            return;

        _edited();
    }

    partial void OnIconKindChanged(string value)
    {
        OnPropertyChanged(nameof(Icon));
        if (_suspend)
            return;

        _edited();
    }

    partial void OnGradientStartChanged(string value) => OnGradientChanged();

    partial void OnGradientEndChanged(string value) => OnGradientChanged();

    partial void OnSlotChanged(int value) => OnPropertyChanged(nameof(Number));

    private void OnGradientChanged()
    {
        RefreshAppearance();
        if (!_suspend)
            _edited();
    }
}

internal static class IconLibrary
{
    private static readonly string[] Names =
    [
        "CashRegister", "PointOfSale", "CartArrowDown", "CashPlus", "CashMinus",
        "PackageVariantClosed", "AccountGroup", "Factory", "Warehouse", "SwapVertical",
        "ChartBar", "ChartLine", "Bank", "BadgeAccountHorizontal", "FileDocumentOutline",
        "ViewDashboard", "ClipboardTextClock", "ScaleBalance", "TruckDelivery", "AccountTie",
        "CalendarClock", "Barcode", "TagMultiple", "History", "PrinterSettings",
        "CogOutline", "AccountMultiple", "ShieldKey", "DatabaseCog", "CloudSync",
        "CurrencyUsd", "CashMultiple", "TrendingUp", "StarCircle", "ReceiptTextOutline",
        "StoreMarkerOutline", "PackageVariant", "FileChart", "Finance", "HandCoin",
        "NotebookOutline", "BellOutline", "Magnify", "Apps", "ViewGrid"
    ];

    public static IReadOnlyList<IconChoice> All { get; } = Names
        .Select(name => Enum.TryParse(name, out PackIconKind kind) ? new IconChoice(name, kind) : null)
        .Where(choice => choice is not null)
        .Cast<IconChoice>()
        .ToList();
}

internal static class GradientLibrary
{
    public static IReadOnlyList<GradientChoice> All { get; } = InterfaceExperienceLogic.GradientPalette
        .Select(pair => new GradientChoice
        {
            Name = pair.Start,
            Start = pair.Start,
            End = pair.End,
            StartColor = Parse(pair.Start),
            EndColor = Parse(pair.End)
        })
        .ToList();

    private static Color Parse(string hex)
    {
        var color = ColorConverter.ConvertFromString(hex);
        return color is Color parsed ? parsed : Colors.SteelBlue;
    }
}
