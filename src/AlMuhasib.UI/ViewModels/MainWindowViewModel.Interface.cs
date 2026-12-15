using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Models.Ux;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MaterialDesignThemes.Wpf;

namespace AlMuhasib.UI.ViewModels;

public partial class MainWindowViewModel
{
    private readonly AppPageCatalog _pageCatalog;
    private readonly InterfaceExperienceController _interfaceExperience;
    private TaskCompletionSource? _interfaceChoice;

    [ObservableProperty]
    private bool _isSimpleInterface;

    [ObservableProperty]
    private bool _isInterfaceChooserOpen;

    public ObservableCollection<SimpleLauncherTile> SimpleTiles { get; } = [];

    public bool HasSimpleLauncherTiles => SimpleTiles.Count > 0;

    public bool IsAdvancedInterface => !IsSimpleInterface;

    partial void OnIsSimpleInterfaceChanged(bool value)
    {
        OnPropertyChanged(nameof(IsAdvancedInterface));
        if (!value)
            return;

        IsQuickAssistOpen = false;
        IsHeaderOptionsOpen = false;
        IsTitleBarSearchFocused = false;
        IsSearchOpen = false;
    }

    /// <summary>يُستدعى قبل إظهار النافذة حتى تظهر شاشة الاختيار فوراً عند أول تشغيل لهذا المستخدم.</summary>
    public void PrepareInterfaceChooserIfNeeded()
    {
        ApplyInterfaceFromProfile();
        var userId = CurrentInterfaceUserId;
        if (!InterfaceExperienceLogic.NeedsChoice(_userPreferences.Current, userId))
        {
            IsInterfaceChooserOpen = false;
            return;
        }

        IsInterfaceChooserOpen = true;
        if (_interfaceChoice is null || _interfaceChoice.Task.IsCompleted)
        {
            _interfaceChoice = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public Task EnsureInterfaceChoiceAsync()
    {
        PrepareInterfaceChooserIfNeeded();
        return IsInterfaceChooserOpen
            ? _interfaceChoice?.Task ?? Task.CompletedTask
            : Task.CompletedTask;
    }

    [RelayCommand]
    private void ChooseInterfaceMode(string? mode)
    {
        var selected = string.Equals(mode, "Simple", StringComparison.OrdinalIgnoreCase)
            ? InterfaceExperienceMode.Simple
            : InterfaceExperienceMode.Advanced;

        _interfaceExperience.Choose(CurrentInterfaceUserId, selected);
        ApplyInterfaceFromProfile();
        IsInterfaceChooserOpen = false;
        _interfaceChoice?.TrySetResult();
    }

    [RelayCommand]
    private async Task OpenInterfaceExperienceSettingsAsync()
    {
        IsHeaderOptionsOpen = false;
        await OpenTabAsync(
            typeof(InterfaceExperienceSettingsViewModel),
            "إعدادات الواجهة والميزات",
            PackIconKind.ViewDashboardVariant,
            activateIfExists: true,
            permissionScreenName: ScreenPermissionRegistry.InterfaceExperience);
    }

    [RelayCommand]
    private async Task OpenSimpleTileAsync(SimpleLauncherTile? tile)
    {
        if (tile is null || !tile.CanOpen)
            return;

        var page = _pageCatalog.Find(tile.PageKey);
        if (page is null)
        {
            _toast.ShowWarning("هذه الصفحة لم تعد متاحة في النظام الحالي");
            return;
        }

        if (!string.IsNullOrWhiteSpace(page.Variant))
        {
            var existing = FindSessionTab(t => t.ViewModelType == page.ViewModelType);
            if (existing is not null)
            {
                if (existing.ViewModel is VouchersViewModel vouchers
                    && Enum.TryParse(page.Variant, out VoucherType voucherType))
                {
                    vouchers.SelectedVoucherType = voucherType;
                }

                ActivateTab(existing);
                PageTitle = page.TabTitle;
                return;
            }

            if (Enum.TryParse(page.Variant, out VoucherType pendingType))
                VouchersViewModel.PendingInitialType = pendingType;
        }

        ArmInvoiceNavigation(page.ScreenName);
        await OpenTabAsync(
            page.ViewModelType,
            page.TabTitle,
            page.Icon,
            activateIfExists: true,
            permissionScreenName: page.ScreenName);
    }

    private void OnInterfaceExperienceChanged(object? sender, EventArgs e)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
            ApplyInterfaceFromProfile();
        else
            _ = dispatcher.InvokeAsync(ApplyInterfaceFromProfile);
    }

    private void ApplyInterfaceFromProfile()
    {
        var profile = InterfaceExperienceLogic.Find(_userPreferences.Current, CurrentInterfaceUserId);
        var simple = profile is { HasChosenInterfaceMode: true, Mode: InterfaceExperienceMode.Simple };
        if (IsSimpleInterface != simple)
            IsSimpleInterface = simple;
        else
            OnPropertyChanged(nameof(IsAdvancedInterface));

        ReloadSimpleTiles();
    }

    private void ReloadSimpleTiles()
    {
        _pageCatalog.Rebuild(FlattenMenuItems());
        var profile = InterfaceExperienceLogic.Find(_userPreferences.Current, CurrentInterfaceUserId);
        var known = _pageCatalog.Pages.Select(p => p.Key).ToList();
        var visible = _pageCatalog.Pages.Where(p => p.IsVisible).Select(p => p.Key).ToList();
        var resolved = InterfaceExperienceLogic.Resolve(profile?.Tiles, known, visible);

        SimpleTiles.Clear();
        foreach (var pref in resolved)
        {
            if (pref.IsEmpty || string.IsNullOrWhiteSpace(pref.PageKey))
                continue;

            var page = _pageCatalog.Find(pref.PageKey);
            if (page is null)
                continue;

            var suggestion = InterfaceExperienceLogic.SuggestedDisplayName(page.Key);
            var title = string.IsNullOrWhiteSpace(pref.DisplayName)
                ? suggestion ?? page.Title
                : pref.DisplayName;
            var colors = InterfaceExperienceLogic.GradientFor(pref.Slot, pref.GradientStart, pref.GradientEnd);
            var canOpen = _currentUserService.CanView(page.ScreenName);
            var sameName = string.Equals(title, page.TabTitle, StringComparison.Ordinal);
            SimpleTiles.Add(new SimpleLauncherTile
            {
                PageKey = page.Key,
                Title = title,
                ToolTip = canOpen
                    ? sameName ? title : $"يفتح: {page.TabTitle}"
                    : "ليس لديك صلاحية لفتح هذه الصفحة",
                Icon = TileAppearance.ParseIcon(pref.IconKind, page.Icon),
                Background = TileAppearance.CreateBrush(colors.Start, colors.End),
                CanOpen = canOpen
            });
        }

        OnPropertyChanged(nameof(HasSimpleLauncherTiles));
    }

    private int CurrentInterfaceUserId => _currentUserService.UserId ?? 0;

    private static void ArmInvoiceNavigation(string screenName)
    {
        if (screenName.Equals("PurchaseReturn", StringComparison.OrdinalIgnoreCase))
            InvoiceNavigationBridge.PendingPurchaseReturnMode = true;
        else if (screenName.Equals("SalesReturn", StringComparison.OrdinalIgnoreCase))
            InvoiceNavigationBridge.PendingSalesReturnMode = true;
        else if (screenName.Equals("DamageInvoice", StringComparison.OrdinalIgnoreCase))
            InvoiceNavigationBridge.PendingDamageMode = true;
        else if (screenName.Equals("PriceQuote", StringComparison.OrdinalIgnoreCase))
            InvoiceNavigationBridge.PendingQuoteMode = true;
    }
}
