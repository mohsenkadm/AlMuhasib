using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Intelligence;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.UI.ViewModels.Hotel;
using AlMuhasib.UI.ViewModels.Gold;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Helpers;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.Modules;
using AlMuhasib.UI.Services;
using AlMuhasib.UI.Services.InvoiceDesign;
using AlMuhasib.UI.Windows;
using AlMuhasib.Core.Models.MonthlyBusinessStory;
using AlMuhasib.Core.Models.Ux;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MaterialDesignThemes.Wpf;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;

namespace AlMuhasib.UI.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    public const int MaxOpenTabs = 8;
    public const int MaxPinnedTabs = 6;

    private readonly INavigationService _navigationService;
    private readonly IServiceProvider _serviceProvider;
    private readonly SystemModuleRegistry _moduleRegistry;
    private readonly CurrentUserService _currentUserService;
    private readonly IBranchContext _branchContext;
    private readonly IAuthService _authService;
    private readonly IBackupService _backupService;
    private readonly IInvestorRefreshService _investorRefresh;
    private readonly IToastNotificationService _toast;
    private readonly ISoundService _sound;
    private readonly IGlobalSearchService _globalSearchService;
    private readonly IUserPreferencesService _userPreferences;
    private readonly ThemeService _themeService;
    private readonly IRecentActivityService _recentActivity;
    private readonly IAuditLogService _auditLogService;
    private readonly IHelpSupportService _helpSupport;
    private readonly IDesktopLicenseService _desktopLicense;
    private bool _investorsLookupDirty;
    private readonly Stack<ClosedTabInfo> _closedTabs = new();
    private const int MaxClosedTabs = 10;

    public bool CanReopenClosedTab => _closedTabs.Count > 0;

    /// <summary>
    /// Raised when the user requests logout. App subscribes to restart the login flow.
    /// </summary>
    public event Action? LogoutRequested;

    [ObservableProperty]
    private ViewModelBase? _currentViewModel;

    [ObservableProperty]
    private string _pageTitle = "لوحة التحكم";

    [ObservableProperty]
    private string _currentGregorianDate = string.Empty;

    [ObservableProperty]
    private string _currentTime = string.Empty;

    [ObservableProperty]
    private string _loggedInUsername = "المسؤول";

    [ObservableProperty]
    private bool _canUseAiAssistant;

    [ObservableProperty]
    private string _loggedInUserRoleLabel = "مستخدم";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCurrentBranch))]
    private string _currentBranchName = string.Empty;

    public bool HasCurrentBranch => !string.IsNullOrWhiteSpace(CurrentBranchName);

    public const double SidebarExpandedMin = 220;
    public const double SidebarExpandedMax = 480;
    public const double SidebarExpandedDefault = 280;
    public const double SidebarCollapsedWidth = 76;

    [ObservableProperty]
    private bool _isSidebarExpanded = true;

    [ObservableProperty]
    private double _sidebarExpandedWidth = SidebarExpandedDefault;

    public double SidebarWidth =>
        IsSidebarExpanded
            ? Math.Clamp(SidebarExpandedWidth, SidebarExpandedMin, SidebarExpandedMax)
            : SidebarCollapsedWidth;

    partial void OnIsSidebarExpandedChanged(bool value) =>
        OnPropertyChanged(nameof(SidebarWidth));

    partial void OnSidebarExpandedWidthChanged(double value) =>
        OnPropertyChanged(nameof(SidebarWidth));

    public void SetSidebarExpandedWidth(double width) =>
        SidebarExpandedWidth = Math.Clamp(width, SidebarExpandedMin, SidebarExpandedMax);

    public void ResetSidebarWidth() =>
        SetSidebarExpandedWidth(SidebarExpandedDefault);

    public void CommitSidebarWidth() =>
        _userPreferences.Update(p => p.SidebarExpandedWidth = SidebarWidthWhenExpanded());

    private double SidebarWidthWhenExpanded() =>
        Math.Clamp(SidebarExpandedWidth, SidebarExpandedMin, SidebarExpandedMax);

    private void LoadSidebarWidthFromPreferences()
    {
        var saved = _userPreferences.Current.SidebarExpandedWidth;
        if (saved >= SidebarExpandedMin && saved <= SidebarExpandedMax)
            SidebarExpandedWidth = saved;
    }

    [ObservableProperty]
    private NavigationMenuItem? _selectedMenuItem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRecentMenuSearches))]
    [NotifyPropertyChangedFor(nameof(IsTitleBarSearchPopupOpen))]
    [NotifyPropertyChangedFor(nameof(IsSidebarSearchPopupOpen))]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSidebarSearchPopupOpen))]
    private bool _isSearchOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRecentMenuSearches))]
    [NotifyPropertyChangedFor(nameof(IsTitleBarSearchPopupOpen))]
    [NotifyPropertyChangedFor(nameof(IsSidebarSearchPopupOpen))]
    private bool _hasSearchResults;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRecentMenuSearches))]
    [NotifyPropertyChangedFor(nameof(IsTitleBarSearchPopupOpen))]
    private bool _isTitleBarSearchFocused;

    public bool ShowRecentMenuSearches =>
        IsTitleBarSearchFocused
        && !HasSearchResults
        && string.IsNullOrWhiteSpace(SearchText)
        && RecentMenuSearches.Count > 0;

    public bool IsTitleBarSearchPopupOpen =>
        IsTitleBarSearchFocused && (HasSearchResults || ShowRecentMenuSearches);

    public bool IsSidebarSearchPopupOpen => IsSearchOpen && HasSearchResults;

    [ObservableProperty]
    private bool _isQuickAssistOpen;

    [ObservableProperty]
    private bool _isTelegramSubscribeDialogOpen;

    [ObservableProperty]
    private bool _isTelegramFabBusy;

    [ObservableProperty]
    private bool _isMobileSubscribeDialogOpen;

    [ObservableProperty]
    private bool _isMobileDownloadDialogOpen;

    [ObservableProperty]
    private bool _isMobileFabBusy;

    [ObservableProperty]
    private DocumentTab? _selectedTab;

    [ObservableProperty]
    private int _tabContentGeneration;

    public ObservableCollection<DocumentTab> OpenTabs { get; } = [];
    public ObservableCollection<NavigationMenuItem> SearchResults { get; } = [];
    public ObservableCollection<string> RecentMenuSearches { get; } = [];

    private const int MaxRecentMenuSearches = 8;

    // ── Exit Dialog ──
    [ObservableProperty]
    private bool _isCheckingForUpdate;

    public string AppVersionLabel => AppInfo.VersionLabel;

    [ObservableProperty]
    private bool _isExitDialogOpen;

    [ObservableProperty]
    private bool _isExitBackupInProgress;

    [ObservableProperty]
    private string _exitBackupStatus = string.Empty;

    [ObservableProperty]
    private string _exitBackupPath = string.Empty;

    public bool IsExitConfirmed { get; set; }

    public ObservableCollection<NavigationMenuItem> MenuItems { get; } = [];

    [ObservableProperty]
    private bool _isReportFlyoutOpen;

    [ObservableProperty]
    private string _activeReportCategoryTitle = string.Empty;

    [ObservableProperty]
    private PackIconKind _activeReportCategoryIcon;

    [ObservableProperty]
    private string _activeReportCategoryAccent = "#1565C0";

    [ObservableProperty]
    private NavigationMenuItem? _activeReportCategory;

    [ObservableProperty]
    private string _activeFlyoutItemLabel = "شاشة";

    public ObservableCollection<ReportMenuEntry> ReportFlyoutItems { get; } = [];

    [ObservableProperty]
    private bool _showTrialBanner;

    [ObservableProperty]
    private string _trialBannerText = string.Empty;

    public MainWindowViewModel(INavigationService navigationService, IServiceProvider serviceProvider,
        SystemModuleRegistry moduleRegistry,
        CurrentUserService currentUserService,
        IBranchContext branchContext,
        IAuthService authService,
        IBackupService backupService, IInvestorRefreshService investorRefresh,
        IToastNotificationService toast,
        ISoundService sound,
        IGlobalSearchService globalSearchService,
        IUserPreferencesService userPreferences,
        ThemeService themeService,
        IRecentActivityService recentActivity,
        IAuditLogService auditLogService,
        ISmartAlertService smartAlertService,
        IHelpSupportService helpSupport,
        INotificationCenterService notificationCenter,
        IUserTaskService userTaskService,
        IUserNoteService userNoteService,
        ICustomerStatementQuickService customerStatementQuick,
        IWhatsAppShareService whatsAppShare,
        IOfflineReminderService offlineReminder,
        IRecentExcelExportService recentExcelExport,
        IVoiceRecognitionService voiceRecognition,
        VoiceCommandCatalog voiceCommandCatalog,
        VoiceCommandMatcher voiceCommandMatcher,
        VoiceCommandExecutor voiceCommandExecutor,
        IDesktopLicenseService desktopLicense,
        AppPageCatalog pageCatalog,
        InterfaceExperienceController interfaceExperience)
    {
        _pageCatalog = pageCatalog;
        _interfaceExperience = interfaceExperience;
        interfaceExperience.Changed += OnInterfaceExperienceChanged;
        _navigationService = navigationService;
        _serviceProvider = serviceProvider;
        _moduleRegistry = moduleRegistry;
        _currentUserService = currentUserService;
        _branchContext = branchContext;
        _authService = authService;
        _backupService = backupService;
        _investorRefresh = investorRefresh;
        _toast = toast;
        _sound = sound;
        _globalSearchService = globalSearchService;
        _userPreferences = userPreferences;
        _themeService = themeService;
        _isSoundEnabled = _userPreferences.Current.SoundEnabled;
        _recentActivity = recentActivity;
        _auditLogService = auditLogService;
        _smartAlertService = smartAlertService;
        _helpSupport = helpSupport;
        _desktopLicense = desktopLicense;
        _notificationCenter = notificationCenter;
        _userTaskService = userTaskService;
        _userNoteService = userNoteService;
        _customerStatementQuick = customerStatementQuick;
        _whatsAppShare = whatsAppShare;
        _recentExcelExport = recentExcelExport;
        _recentExcelExport.ExportsChanged += OnRecentExcelExportsChanged;

        _voiceRecognition = voiceRecognition;
        _voiceCommandCatalog = voiceCommandCatalog;
        _voiceCommandMatcher = voiceCommandMatcher;
        _voiceCommandExecutor = voiceCommandExecutor;
        WireVoiceRecognition();

        offlineReminder.ReminderRaised += OnOfflineReminderRaised;
        offlineReminder.Start();

        _investorRefresh.InvestorsChanged += (_, _) => _investorsLookupDirty = true;

        InitializeMenu();
        _themeService.ApplyFromPreferences();
        LoadMainContentZoomFromPreferences();
        LoadSidebarWidthFromPreferences();
        ApplyMenuVisibilityFromPreferences();
        LoadWorkspaceProfile();
        LoadRecentMenuSearches();
        RefreshLoggedInUserRoleLabel();
        _ = SyncMultiCurrencyFlagFromBusinessSettingsAsync();
        RefreshTrialBanner();
        RefreshCurrentBranchDisplay();
        UpdateDateTime();
        StartClock();
        _ = RefreshRecentActivitiesAsync();
        RefreshRecentExcelExports();

        InvoiceNavigationBridge.CopyToSalesInvoiceAsync = CopyToSalesInvoiceAsync;
        InvoiceNavigationBridge.CopyToPurchaseInvoiceAsync = CopyToPurchaseInvoiceAsync;
        InvoiceNavigationBridge.ReturnSalesInvoiceAsync = ReturnSalesInvoiceAsync;
        InvoiceNavigationBridge.ReturnPurchaseInvoiceAsync = ReturnPurchaseInvoiceAsync;
        InvoiceNavigationBridge.EditSalesInvoiceAsync = EditSalesInvoiceAsync;
        InvoiceNavigationBridge.EditPurchaseInvoiceAsync = EditPurchaseInvoiceAsync;
        InvoiceNavigationBridge.EditInstallmentInvoiceAsync = EditInstallmentInvoiceAsync;
        PrepareInterfaceChooserIfNeeded();
    }

    private async Task CopyToSalesInvoiceAsync(int invoiceId)
    {
        var existing = FindSessionTab(t => t.ViewModelType == typeof(SalesInvoiceViewModel));
        if (existing?.ViewModel is SalesInvoiceViewModel salesVm)
        {
            ActivateTab(existing);
            await salesVm.CopyFromInvoiceAsync(invoiceId);
            return;
        }

        if (OpenTabs.Count >= MaxOpenTabs)
        {
            _toast.ShowWarning($"الحد الأقصى {MaxOpenTabs} تبويبات. أغلِق تبويباً لفتح فاتورة جديدة.");
            return;
        }

        InvoiceNavigationBridge.PendingSalesCopyInvoiceId = invoiceId;
        await OpenTabAsync(typeof(SalesInvoiceViewModel), "فاتورة مبيعات", PackIconKind.CashRegister, activateIfExists: false);
    }

    private async Task CopyToPurchaseInvoiceAsync(int invoiceId)
    {
        var existing = FindSessionTab(t => t.ViewModelType == typeof(PurchaseInvoiceViewModel));
        if (existing?.ViewModel is PurchaseInvoiceViewModel purchaseVm)
        {
            ActivateTab(existing);
            await purchaseVm.CopyFromInvoiceAsync(invoiceId);
            return;
        }

        if (OpenTabs.Count >= MaxOpenTabs)
        {
            _toast.ShowWarning($"الحد الأقصى {MaxOpenTabs} تبويبات. أغلِق تبويباً لفتح فاتورة جديدة.");
            return;
        }

        InvoiceNavigationBridge.PendingPurchaseCopyInvoiceId = invoiceId;
        await OpenTabAsync(typeof(PurchaseInvoiceViewModel), "فاتورة مشتريات", PackIconKind.CartArrowDown, activateIfExists: false);
    }

    private async Task ReturnSalesInvoiceAsync(int invoiceId)
    {
        if (!_userPreferences.Current.FeatureFlags.SalesReturns)
        {
            _toast.ShowWarning("فعّل «مرتجع مبيعات» من إعدادات الميزات أولاً");
            return;
        }

        var existing = FindSessionTab(t => t.ViewModelType == typeof(SalesInvoiceViewModel));
        if (existing?.ViewModel is SalesInvoiceViewModel salesVm)
        {
            ActivateTab(existing);
            await salesVm.LoadAsReturnFromInvoiceAsync(invoiceId);
            return;
        }

        if (OpenTabs.Count >= MaxOpenTabs)
        {
            _toast.ShowWarning($"الحد الأقصى {MaxOpenTabs} تبويبات. أغلِق تبويباً لفتح فاتورة جديدة.");
            return;
        }

        InvoiceNavigationBridge.PendingSalesReturnFromInvoiceId = invoiceId;
        await OpenTabAsync(
            typeof(SalesInvoiceViewModel),
            "مرتجع مبيعات",
            PackIconKind.KeyboardReturn,
            activateIfExists: false,
            permissionScreenName: ScreenPermissionRegistry.SalesReturn);
    }

    private async Task ReturnPurchaseInvoiceAsync(int invoiceId)
    {
        if (!_userPreferences.Current.FeatureFlags.PurchaseReturns)
        {
            _toast.ShowWarning("فعّل «مرتجع مشتريات» من إعدادات الميزات أولاً");
            return;
        }

        var existing = FindSessionTab(t => t.ViewModelType == typeof(PurchaseInvoiceViewModel));
        if (existing?.ViewModel is PurchaseInvoiceViewModel purchaseVm)
        {
            ActivateTab(existing);
            await purchaseVm.LoadAsReturnFromInvoiceAsync(invoiceId);
            return;
        }

        if (OpenTabs.Count >= MaxOpenTabs)
        {
            _toast.ShowWarning($"الحد الأقصى {MaxOpenTabs} تبويبات. أغلِق تبويباً لفتح فاتورة جديدة.");
            return;
        }

        InvoiceNavigationBridge.PendingPurchaseReturnFromInvoiceId = invoiceId;
        await OpenTabAsync(
            typeof(PurchaseInvoiceViewModel),
            "مرتجع مشتريات",
            PackIconKind.KeyboardReturn,
            activateIfExists: false,
            permissionScreenName: ScreenPermissionRegistry.PurchaseReturn);
    }

    private async Task EditInstallmentInvoiceAsync(int invoiceId)
    {
        if (!_userPreferences.Current.FeatureFlags.Installments)
        {
            _toast.ShowWarning("فعّل ميزة الأقساط من إعدادات الميزات");
            return;
        }

        var existing = FindSessionTab(t => t.ViewModelType == typeof(InstallmentInvoiceViewModel));
        if (existing?.ViewModel is InstallmentInvoiceViewModel installmentVm)
        {
            ActivateTab(existing);
            await installmentVm.LoadInvoiceForEditAsync(invoiceId);
            return;
        }

        if (OpenTabs.Count >= MaxOpenTabs)
        {
            _toast.ShowWarning($"الحد الأقصى {MaxOpenTabs} تبويبات. أغلِق تبويباً لفتح فاتورة الأقساط.");
            return;
        }

        InvoiceNavigationBridge.PendingInstallmentEditInvoiceId = invoiceId;
        await OpenTabAsync(typeof(InstallmentInvoiceViewModel), "فاتورة أقساط", PackIconKind.CalendarClock, activateIfExists: false);
    }

    private async Task EditSalesInvoiceAsync(int invoiceId)
    {
        var invoice = await ResolveInvoiceTypeAsync(invoiceId);
        var isReturn = invoice == InvoiceType.SaleReturn;
        var isDamage = invoice == InvoiceType.Damage;
        var isQuote = invoice == InvoiceType.Quote;
        var title = isQuote ? "فاتورة عرض سعر"
            : isDamage ? "فاتورة تلف"
            : isReturn ? "مرتجع مبيعات"
            : "فاتورة مبيعات";
        var icon = isQuote ? PackIconKind.FileDocumentOutline
            : isDamage ? PackIconKind.DeleteAlert
            : isReturn ? PackIconKind.KeyboardReturn
            : PackIconKind.CashRegister;
        var screen = isQuote
            ? ScreenPermissionRegistry.PriceQuote
            : isDamage
                ? ScreenPermissionRegistry.DamageInvoice
                : isReturn
                    ? ScreenPermissionRegistry.SalesReturn
                    : "SaleInvoice";

        // فضّل تبويباً بنفس وضع الشاشة (مبيعات / مرتجع / تلف / عرض سعر) إن وُجد
        var existing = FindSessionTab(t =>
            t.ViewModelType == typeof(SalesInvoiceViewModel)
            && t.ViewModel is SalesInvoiceViewModel svm
            && svm.IsReturnMode == isReturn
            && svm.IsDamageMode == isDamage
            && svm.IsQuoteMode == isQuote);

        if (existing?.ViewModel is SalesInvoiceViewModel salesVm)
        {
            ActivateTab(existing);
            await salesVm.LoadInvoiceForEditAsync(invoiceId);
            return;
        }

        if (OpenTabs.Count >= MaxOpenTabs)
        {
            _toast.ShowWarning($"الحد الأقصى {MaxOpenTabs} تبويبات. أغلِق تبويباً لفتح {title}.");
            return;
        }

        // LoadInvoiceForEditAsync يضبط وضع المرتجع/التلف — لا تضبط Pending*Mode هنا حتى لا تُستبدل عملية التعديل.
        InvoiceNavigationBridge.PendingSalesEditInvoiceId = invoiceId;

        await OpenTabAsync(
            typeof(SalesInvoiceViewModel),
            title,
            icon,
            activateIfExists: false,
            permissionScreenName: screen);
    }

    private async Task EditPurchaseInvoiceAsync(int invoiceId)
    {
        var invoice = await ResolveInvoiceTypeAsync(invoiceId);
        var isReturn = invoice == InvoiceType.PurchaseReturn;
        var title = isReturn ? "مرتجع مشتريات" : "فاتورة مشتريات";
        var icon = isReturn ? PackIconKind.KeyboardReturn : PackIconKind.CartArrowDown;
        var screen = isReturn
            ? ScreenPermissionRegistry.PurchaseReturn
            : "PurchaseInvoice";

        var existing = FindSessionTab(t =>
            t.ViewModelType == typeof(PurchaseInvoiceViewModel)
            && t.ViewModel is PurchaseInvoiceViewModel pvm
            && pvm.IsReturnMode == isReturn);

        if (existing?.ViewModel is PurchaseInvoiceViewModel purchaseVm)
        {
            ActivateTab(existing);
            await purchaseVm.LoadInvoiceForEditAsync(invoiceId);
            return;
        }

        if (OpenTabs.Count >= MaxOpenTabs)
        {
            _toast.ShowWarning($"الحد الأقصى {MaxOpenTabs} تبويبات. أغلِق تبويباً لفتح {title}.");
            return;
        }

        InvoiceNavigationBridge.PendingPurchaseEditInvoiceId = invoiceId;

        await OpenTabAsync(
            typeof(PurchaseInvoiceViewModel),
            title,
            icon,
            activateIfExists: false,
            permissionScreenName: screen);
    }

    private async Task<InvoiceType?> ResolveInvoiceTypeAsync(int invoiceId)
    {
        try
        {
            var invoiceService = _serviceProvider.GetRequiredService<IInvoiceService>();
            var inv = await invoiceService.GetByIdWithDetailsAsync(invoiceId);
            return inv?.InvoiceType;
        }
        catch
        {
            return null;
        }
    }

    private Type ActiveDashboardType => _moduleRegistry.ActiveModule.DashboardViewModelType;

    private void InitializeMenu()
    {
        MenuItems.Clear();
        foreach (var item in _moduleRegistry.ActiveModule.BuildMenuItems())
        {
            if (!_backupService.IsBackupSupported && IsRestrictedForBranchClient(item))
                continue;

            if (item.IsGroupHeader)
            {
                var filtered = new NavigationMenuItem
                {
                    Title = item.Title,
                    Icon = item.Icon,
                    IsGroupHeader = true,
                    IsExpanded = item.IsExpanded,
                    ScreenName = item.ScreenName
                };
                foreach (var child in item.Children)
                {
                    if (!_backupService.IsBackupSupported && IsRestrictedForBranchClient(child))
                        continue;
                    filtered.Children.Add(child);
                }
                if (filtered.Children.Count > 0)
                    MenuItems.Add(filtered);
            }
            else
            {
                MenuItems.Add(item);
            }
        }
    }

    private static bool IsRestrictedForBranchClient(NavigationMenuItem item) =>
        item.ScreenName is "Backup" or "CloudSync";

    private bool _suppressNavigation;
    private bool _isTabSwitchInternal;
    private (Type Type, string Title, PackIconKind Icon)? _pendingTabOpen;

    partial void OnSelectedMenuItemChanged(NavigationMenuItem? value)
    {
        if (value is null) return;
        if (_suppressNavigation) return;
        ApplyMenuSelection(value);
    }

    /// <summary>
    /// Select the dashboard menu item visually and sync SelectedMenuItem without triggering a second navigation.
    /// Call this from App.OnStartup after navigation has already occurred.
    /// </summary>
    public void SyncSelectedMenuItem()
    {
        _suppressNavigation = true;
        SelectedMenuItem = MenuItems[0];
        _suppressNavigation = false;
    }

    private void RefreshTrialBanner()
    {
        var status = _desktopLicense.GetStatus();
        ShowTrialBanner = status.ShowsTrialBanner;
        var days = status.DaysRemaining ?? 0;
        TrialBannerText = status.ShowsTrialBanner
            ? (days == 1 ? "متبقي يوم واحد" : $"متبقي {days} يوم")
            : string.Empty;
    }

    public void RefreshCurrentBranchDisplay()
    {
        if (_branchContext.IsAllBranchesMode)
        {
            CurrentBranchName = "كل الفروع";
            return;
        }

        CurrentBranchName = _branchContext.CurrentBranchName?.Trim() ?? string.Empty;
    }

    [RelayCommand]
    private void OpenDesktopActivation()
    {
        var status = _desktopLicense.GetStatus();
        var window = new DesktopActivationWindow(_desktopLicense, status, allowDismissWhileValid: true)
        {
            Owner = Application.Current.MainWindow
        };
        window.ShowDialog();
        RefreshTrialBanner();
    }

    [RelayCommand]
    private void SelectMenuItem(NavigationMenuItem item)
    {
        NavigateMenuItem(item);
    }

    private void NavigateMenuItem(NavigationMenuItem item)
    {
        if (ReferenceEquals(SelectedMenuItem, item))
            ApplyMenuSelection(item);
        else
            SelectedMenuItem = item;
    }

    private void ApplyMenuSelection(NavigationMenuItem item)
    {
        if (item.IsMenuSectionLabel)
            return;

        if (item.IsReportCategory)
        {
            ToggleReportFlyout(item);
            return;
        }

        // Group header: toggle expand/collapse, don't navigate
        if (item.IsGroupHeader)
        {
            item.IsExpanded = !item.IsExpanded;
            return;
        }

        CloseReportFlyout();

        if (item.ViewModelType is not null && !TryAuthorizeScreen(item.ScreenName, out _))
            return;

        // قصة الشهر: نافذة بملء الشاشة وليست تبويباً.
        if (item.ViewModelType == typeof(MonthlyBusinessStoryViewModel))
        {
            _ = OpenMonthlyBusinessStoryAsync();
            return;
        }

        // Clear selection across all items including children
        foreach (var m in MenuItems)
        {
            m.IsSelected = m == item;
            foreach (var c in m.Children)
                c.IsSelected = c == item;
        }

        PageTitle = item.Title;

        if (item.ViewModelType is not null)
        {
            if (string.Equals(item.ScreenName, "PurchaseReturn", StringComparison.OrdinalIgnoreCase))
                InvoiceNavigationBridge.PendingPurchaseReturnMode = true;
            if (string.Equals(item.ScreenName, "SalesReturn", StringComparison.OrdinalIgnoreCase))
                InvoiceNavigationBridge.PendingSalesReturnMode = true;
            if (string.Equals(item.ScreenName, "DamageInvoice", StringComparison.OrdinalIgnoreCase))
                InvoiceNavigationBridge.PendingDamageMode = true;
            if (string.Equals(item.ScreenName, "PriceQuote", StringComparison.OrdinalIgnoreCase))
                InvoiceNavigationBridge.PendingQuoteMode = true;
            _ = OpenTabAsync(
                item.ViewModelType,
                item.Title,
                item.Icon,
                activateIfExists: true,
                permissionScreenName: item.ScreenName);
        }
    }

    public void ToggleReportFlyout(NavigationMenuItem category)
    {
        if (!category.IsReportCategory || !category.IsVisible)
            return;

        if (IsReportFlyoutOpen && ActiveReportCategory == category)
        {
            CloseReportFlyout();
            return;
        }

        ShowReportFlyout(category);
    }

    private void ShowReportFlyout(NavigationMenuItem category)
    {
        ActiveReportCategory = category;
        ActiveReportCategoryTitle = category.Title;
        ActiveReportCategoryIcon = category.Icon;
        ActiveReportCategoryAccent = category.CategoryAccentColor;
        ActiveFlyoutItemLabel = string.IsNullOrWhiteSpace(category.FlyoutItemLabel)
            ? "شاشة"
            : category.FlyoutItemLabel;

        ReportFlyoutItems.Clear();
        foreach (var entry in ReportMenuCatalog.GetVisibleReports(category))
            ReportFlyoutItems.Add(entry);

        if (ReportFlyoutItems.Count == 0)
            return;

        foreach (var m in MenuItems)
        {
            m.IsSelected = m == category;
            foreach (var c in m.Children)
                c.IsSelected = false;
        }

        IsReportFlyoutOpen = true;
    }

    [RelayCommand]
    private void CloseReportFlyout()
    {
        IsReportFlyoutOpen = false;
        ActiveReportCategory = null;

        foreach (var m in MenuItems.Where(i => i.IsReportCategory))
            m.IsSelected = false;
    }

    [RelayCommand]
    private async Task OpenReportFromFlyoutAsync(ReportMenuEntry? entry)
    {
        if (entry?.ViewModelType is null)
            return;

        if (!TryAuthorizeScreen(entry.ScreenName, out _))
            return;

        if (string.Equals(entry.ScreenName, "PurchaseReturn", StringComparison.OrdinalIgnoreCase))
            InvoiceNavigationBridge.PendingPurchaseReturnMode = true;
        if (string.Equals(entry.ScreenName, "SalesReturn", StringComparison.OrdinalIgnoreCase))
            InvoiceNavigationBridge.PendingSalesReturnMode = true;
        if (string.Equals(entry.ScreenName, "DamageInvoice", StringComparison.OrdinalIgnoreCase))
            InvoiceNavigationBridge.PendingDamageMode = true;
        if (string.Equals(entry.ScreenName, "PriceQuote", StringComparison.OrdinalIgnoreCase))
            InvoiceNavigationBridge.PendingQuoteMode = true;

        CloseReportFlyout();
        PageTitle = entry.Title;
        await OpenTabAsync(
            entry.ViewModelType,
            entry.Title,
            entry.Icon,
            activateIfExists: true,
            permissionScreenName: entry.ScreenName);
    }

    public bool TryAuthorizeScreen(Type viewModelType, out string? deniedMessage)
    {
        if (viewModelType == typeof(SetupWizardViewModel))
        {
            deniedMessage = null;
            return true;
        }

        if (viewModelType == typeof(MigrationWizardViewModel))
        {
            deniedMessage = null;
            return true;
        }

        if (viewModelType == typeof(HotelSetupWizardViewModel))
        {
            deniedMessage = null;
            return true;
        }

        if (viewModelType == typeof(GoldSetupWizardViewModel))
        {
            deniedMessage = null;
            return true;
        }

        if (viewModelType == typeof(DeveloperSystemSwitchViewModel))
        {
            deniedMessage = null;
            return true;
        }

        var screenName = ScreenPermissionRegistry.GetScreenName(viewModelType);
        if (AlMuhasib.Core.Helpers.HrMenuVisibility.IsHrOnlyScreen(screenName)
            && !_userPreferences.Current.FeatureFlags.HrManagement)
        {
            deniedMessage = "ميزة الموارد البشرية غير مفعّلة";
            _toast.ShowWarning(deniedMessage);
            return false;
        }

        if (_currentUserService.CanView(screenName))
        {
            deniedMessage = null;
            return true;
        }

        deniedMessage = $"ليس لديك صلاحية للوصول إلى: {ScreenPermissionRegistry.GetLabel(screenName)}";
        _toast.ShowWarning(deniedMessage);
        return false;
    }

    private bool TryAuthorizeScreen(string screenName, out string? deniedMessage)
    {
        if (AlMuhasib.Core.Helpers.HrMenuVisibility.IsHrOnlyScreen(screenName)
            && !_userPreferences.Current.FeatureFlags.HrManagement)
        {
            deniedMessage = "ميزة الموارد البشرية غير مفعّلة";
            _toast.ShowWarning(deniedMessage);
            return false;
        }

        if (_currentUserService.CanView(screenName))
        {
            deniedMessage = null;
            return true;
        }

        deniedMessage = $"ليس لديك صلاحية للوصول إلى: {ScreenPermissionRegistry.GetLabel(screenName)}";
        _toast.ShowWarning(deniedMessage);
        return false;
    }

    public void RefreshMenuVisibility()
    {
        PruneFeatureGatedHiddenMenus();

        var hidden = _userPreferences.Current.HiddenMenuScreens;
        var flags = _userPreferences.Current.FeatureFlags;

        foreach (var item in FlattenMenuItems())
        {
            if (item.IsMenuSectionLabel)
                continue;

            // أبناء الفلاوت حُسبت رؤيتهم مع الكروب، بما فيها قواعد الموارد البشرية.
            // التمريرة الثانية على FlattenMenuItems تعيد ضبط IsVisible بدون تلك القواعد.
            if (item.IsSubItem)
                continue;

            if (item.IsReportCategory)
            {
                foreach (var child in item.Children)
                {
                    if (child.ViewModelType is null)
                        continue;

                    var childPermitted = child.ViewModelType == typeof(DeveloperSystemSwitchViewModel)
                        || _currentUserService.CanView(child.ScreenName);
                    var childFeatureOk = IsFeatureFlagVisible(child, flags);
                    var childHrOk = AlMuhasib.Core.Helpers.HrMenuVisibility.Allow(item.CategoryKey, child.ScreenName, flags.HrManagement);
                    // شاشات الميزات: العلم فقط. باقي الشاشات: تخصيص القائمة.
                    var childPrefOk = IsControlledByFeatureFlag(child)
                        || !IsCustomizableMenuItem(child)
                        || !hidden.Contains(GetMenuPreferenceKey(child));
                    child.IsVisible = childPermitted && childFeatureOk && childHrOk && childPrefOk;
                }

                item.IsVisible = item.Children.Any(c => c.IsVisible);
                continue;
            }

            if (item.ViewModelType is null)
                continue;

            if (item.ViewModelType == ActiveDashboardType)
            {
                item.IsVisible = true;
                continue;
            }

            if (item.ViewModelType == typeof(DeveloperSystemSwitchViewModel))
            {
                item.IsVisible = true;
                continue;
            }

            var permitted = _currentUserService.CanView(item.ScreenName);
            var featureOk = IsFeatureFlagVisible(item, flags);
            var prefOk = IsControlledByFeatureFlag(item)
                || !IsCustomizableMenuItem(item)
                || !hidden.Contains(GetMenuPreferenceKey(item));
            item.IsVisible = permitted && featureOk && prefOk;
        }

        var reportsSection = MenuItems.FirstOrDefault(i => i.IsMenuSectionLabel && i.ScreenName == ScreenPermissionRegistry.Reports);
        if (reportsSection is not null)
        {
            // لا نخلط كروبات القوائم العادية مع فئات التقارير
            reportsSection.IsVisible = MenuItems.Any(i =>
                i.IsReportCategory
                && i.IsVisible
                && (string.Equals(i.ScreenName, ScreenPermissionRegistry.Reports, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(i.ScreenName, ScreenPermissionRegistry.SupervisoryReports, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(i.ScreenName, ScreenPermissionRegistry.BalanceSheet, StringComparison.OrdinalIgnoreCase)));
        }

        foreach (var group in MenuItems.Where(i => i.IsGroupHeader))
            group.IsVisible = group.Children.Any(c => c.IsVisible);

        ApplyWorkspaceProfile();
        CanUseAiAssistant = _serviceProvider.GetService<IAssistantAccessGuard>()?.CanOpen == true;
        ReloadSimpleTiles();

        if (IsReportFlyoutOpen && ActiveReportCategory is { } openCategory)
        {
            if (!openCategory.IsVisible)
                CloseReportFlyout();
            else
                ShowReportFlyout(openCategory);
        }
    }

    private void ResetMenuVisibilityOnLogout()
    {
        foreach (var item in FlattenMenuItems())
        {
            if (item.IsMenuSectionLabel)
            {
                item.IsVisible = false;
                continue;
            }

            if (item.IsReportCategory)
            {
                item.IsVisible = false;
                foreach (var child in item.Children)
                    child.IsVisible = false;
                continue;
            }

            if (item.ViewModelType is not null && item.ViewModelType != ActiveDashboardType)
                item.IsVisible = false;
        }

        foreach (var group in MenuItems.Where(i => i.IsGroupHeader))
            group.IsVisible = false;

        CloseReportFlyout();

        var dashboard = MenuItems.FirstOrDefault(m => m.ViewModelType == ActiveDashboardType);
        if (dashboard is not null)
            dashboard.IsVisible = true;

        CanUseAiAssistant = false;
    }

    public Task OpenMonthlyBusinessStoryAsync() =>
        OpenMonthlyBusinessStoryAsync(null);

    public async Task OpenMonthlyBusinessStoryAsync(StorySlideKind? startSlide)
    {
        try
        {
            await _serviceProvider.GetRequiredService<IMonthlyBusinessStoryLauncher>()
                .OpenAsync(startSlide: startSlide);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MonthlyStory] open failed: {ex}");
            _toast.ShowError("تعذّر فتح قصة الشهر");
        }
    }

    /// <summary>Opens a tab for startup, wizard, or external callers.</summary>
    public async Task OpenTabAsync(
        Type viewModelType,
        string title,
        PackIconKind icon,
        bool activateIfExists = true,
        string? permissionScreenName = null)
    {
        var authorized = string.IsNullOrWhiteSpace(permissionScreenName)
            ? TryAuthorizeScreen(viewModelType, out _)
            : TryAuthorizeScreen(permissionScreenName, out _);
        if (!authorized)
            return;

        // التخليص الكمركي: كل واجهة في نافذة ويندوز منفصلة بملء الشاشة.
        if (CustomsPermissionRegistry.IsCustomsDocumentViewModel(viewModelType))
        {
            var moduleWindows = _serviceProvider.GetRequiredService<IModuleDocumentWindowService>();
            var opened = await moduleWindows.TryOpenAsync(
                viewModelType, title, icon, activateIfExists, permissionScreenName);
            if (opened)
            {
                var screenName = string.IsNullOrWhiteSpace(permissionScreenName)
                    ? ScreenPermissionRegistry.GetScreenName(viewModelType)
                    : permissionScreenName;
                _recentActivity.Record($"فتح: {title}", screenName, screenName, viewModelType);
            }

            return;
        }

        if (viewModelType == typeof(MonthlyBusinessStoryViewModel))
        {
            await OpenMonthlyBusinessStoryAsync();
            return;
        }

        // مصمم قوالب الفواتير: نافذة مستقلة بملء الشاشة (معرض القوالب ثم المصمم).
        if (viewModelType == typeof(ViewModels.InvoiceDesign.InvoiceTemplateDesignerViewModel))
        {
            var studio = _serviceProvider.GetRequiredService<IInvoiceDesignStudioService>();
            studio.Open();
            var screenName = string.IsNullOrWhiteSpace(permissionScreenName)
                ? ScreenPermissionRegistry.GetScreenName(viewModelType)
                : permissionScreenName;
            _recentActivity.Record($"فتح: {title}", screenName, screenName, viewModelType);
            return;
        }

        if (activateIfExists)
        {
            var existing = FindSessionTab(t => t.ViewModelType == viewModelType);
            if (existing is not null)
            {
                ActivateTab(existing);
                return;
            }
        }

        if (OpenTabs.Count >= MaxOpenTabs)
        {
            _pendingTabOpen = (viewModelType, title, icon);
            _toast.ShowWarning($"الحد الأقصى {MaxOpenTabs} تبويبات. أغلِق تبويباً لفتح شاشة جديدة.");
            return;
        }

        _pendingTabOpen = null;

        var scope = _serviceProvider.CreateScope();
        DocumentTab? tab = null;
        try
        {
            var viewModel = (ViewModelBase)scope.ServiceProvider.GetRequiredService(viewModelType);

            var screenName = string.IsNullOrWhiteSpace(permissionScreenName)
                ? ScreenPermissionRegistry.GetScreenName(viewModelType)
                : permissionScreenName;

            tab = new DocumentTab
            {
                Title = title,
                Icon = icon,
                ViewModelType = viewModelType,
                ViewModel = viewModel,
                Scope = scope,
                PermissionScreenName = screenName
            };

            OpenTabs.Add(tab);
            ActivateTab(tab);
            UpdateTabCloseStates();
            UpdateTabPinStates();

            _recentActivity.Record($"فتح: {title}", screenName, screenName, viewModelType);

            await SafeInitializeTabAsync(viewModel);
        }
        catch (Exception ex)
        {
            if (tab is not null)
            {
                OpenTabs.Remove(tab);
                tab.Dispose();
                UpdateTabCloseStates();
                UpdateTabPinStates();
            }
            else
            {
                scope.Dispose();
            }

            Debug.WriteLine($"[Tabs] OpenTabAsync failed for {viewModelType.Name}: {ex}");
            BeautifulMessageDialog.ShowError(
                $"تعذّر فتح الشاشة «{title}»:\n\n{ex.InnerException?.Message ?? ex.Message}");
        }
    }

    partial void OnSelectedTabChanged(DocumentTab? value)
    {
        if (_isTabSwitchInternal || value is null)
            return;

        ApplyActiveTabState(value);
    }

    private void ActivateTab(DocumentTab tab)
    {
        if (!OpenTabs.Contains(tab))
        {
            TabWindowManager.Instance.TryActivate(tab);
            return;
        }

        _isTabSwitchInternal = true;
        SelectedTab = tab;
        _isTabSwitchInternal = false;
        ApplyActiveTabState(tab);
    }

    /// <summary>Activates a tab on the main strip or, if it was detached, on its window.</summary>
    public void ActivateSessionTab(DocumentTab tab)
    {
        if (OpenTabs.Contains(tab))
            ActivateTab(tab);
        else
            TabWindowManager.Instance.TryActivate(tab);
    }

    private DocumentTab? FindSessionTab(Func<DocumentTab, bool> predicate) =>
        OpenTabs.FirstOrDefault(predicate) ?? TabWindowManager.Instance.Find(predicate);

    private void ApplyActiveTabState(DocumentTab tab)
    {
        var previousPrimaryVm = CurrentViewModel;

        foreach (var t in OpenTabs)
            t.IsSelected = t == tab;

        // Avoid hosting the same view-model instance in both ContentControls.
        if (IsSplitViewActive && SecondaryTab?.Id == tab.Id)
            SecondaryViewModel = null;

        CurrentViewModel = tab.ViewModel;
        PageTitle = tab.Title;
        OnTabViewModelActivated(tab.ViewModel);
        SyncSplitAfterTabChange(tab, previousPrimaryVm);
    }

    private void OnTabViewModelActivated(ViewModelBase viewModel)
    {
        if (_investorsLookupDirty && viewModel is IInvestorLookupHost host)
        {
            _investorsLookupDirty = false;
            _ = RefreshInvestorsLookupSafeAsync(host);
        }

        ConsumePartnerListPendingOpenAdd(viewModel);
        ConsumeCustomsCustomersPendingOpenAdd(viewModel);
    }

    private static void ConsumeCustomsCustomersPendingOpenAdd(ViewModelBase viewModel)
    {
        if (viewModel is not Customs.CustomsCustomersViewModel customers)
            return;
        if (!CustomsCustomersNavigationBridge.TakePendingOpenAdd())
            return;
        if (customers.OpenAddDialogCommand.CanExecute(null))
            customers.OpenAddDialogCommand.Execute(null);
    }

    private static void ConsumePartnerListPendingOpenAdd(ViewModelBase viewModel)
    {
        if (viewModel is CustomersViewModel customers
            && PartnerListNavigationBridge.PendingOpenAddForCustomers)
        {
            PartnerListNavigationBridge.PendingOpenAddForCustomers = false;
            if (customers.OpenAddDialogCommand.CanExecute(null))
                _ = customers.OpenAddDialogCommand.ExecuteAsync(null);
            return;
        }

        if (viewModel is SuppliersViewModel suppliers
            && PartnerListNavigationBridge.PendingOpenAddForSuppliers)
        {
            PartnerListNavigationBridge.PendingOpenAddForSuppliers = false;
            if (suppliers.OpenAddDialogCommand.CanExecute(null))
                _ = suppliers.OpenAddDialogCommand.ExecuteAsync(null);
        }
    }

    [RelayCommand]
    private void SelectTab(DocumentTab? tab)
    {
        if (tab is null || tab == SelectedTab)
            return;

        ActivateTab(tab);
    }

    [RelayCommand]
    private void CloseTab(DocumentTab? tab)
    {
        if (tab is null || !OpenTabs.Contains(tab))
            return;

        if (!ConfirmTabClose(tab))
            return;

        var index = OpenTabs.IndexOf(tab);
        var wasSelected = SelectedTab == tab;
        SyncSplitAfterTabClosed(tab);

        PushClosedTab(tab);
        OpenTabs.Remove(tab);
        DeferTabScopeDispose(tab);

        if (OpenTabs.Count == 0)
        {
            _ = OpenTabAsync(ActiveDashboardType, "لوحة التحكم", PackIconKind.ViewDashboard, activateIfExists: false);
            return;
        }

        if (wasSelected && OpenTabs.Count > 0)
        {
            var nextIndex = Math.Min(index, OpenTabs.Count - 1);
            ActivateTab(OpenTabs[nextIndex]);
        }

        UpdateTabCloseStates();
        UpdateTabPinStates();

        if (_pendingTabOpen is { } pending && OpenTabs.Count < MaxOpenTabs)
        {
            _pendingTabOpen = null;
            _ = OpenTabAsync(pending.Type, pending.Title, pending.Icon);
        }
    }

    /// <summary>Same unsaved-changes prompt used when a tab or its detached window closes.</summary>
    public bool ConfirmTabClose(DocumentTab? tab)
    {
        if (tab is null || !tab.CanClose)
            return false;

        if (!tab.ViewModel.HasUnsavedChanges)
            return true;

        if (tab.ViewModel.SupportsSaveBeforeLeave)
        {
            var choice = BeautifulMessageDialog.ShowSaveDiscardCancel(
                "لديك تغييرات غير محفوظة.\nهل تريد حفظها قبل إغلاق التبويب؟");

            if (choice == UnsavedChangesDialogResult.Cancel)
                return false;

            if (choice == UnsavedChangesDialogResult.Save)
            {
                var saved = UiTaskHelper.WaitWithMessagePump(tab.ViewModel.SavePendingChangesAsync());
                if (!saved)
                    return false;
            }

            return true;
        }

        return BeautifulMessageDialog.ShowConfirm(
            "لديك تغييرات غير محفوظة. هل تريد إغلاق التبويب بدون حفظ؟",
            "إغلاق التبويب");
    }

    public void ReorderOpenTab(DocumentTab tab, int newIndex)
    {
        var oldIndex = OpenTabs.IndexOf(tab);
        if (oldIndex < 0)
            return;

        newIndex = Math.Clamp(newIndex, 0, OpenTabs.Count - 1);
        if (oldIndex == newIndex)
            return;

        OpenTabs.Move(oldIndex, newIndex);
    }

    /// <summary>Drops a tab from the main strip without disposing it, so another window can take the same page.</summary>
    public void RemoveOpenTabForTransfer(DocumentTab tab)
    {
        if (!OpenTabs.Contains(tab))
            return;

        var index = OpenTabs.IndexOf(tab);
        var wasSelected = SelectedTab == tab;
        tab.IsTransferring = true;
        SyncSplitAfterTabClosed(tab);
        OpenTabs.Remove(tab);

        if (OpenTabs.Count == 0)
        {
            _ = OpenTabAsync(ActiveDashboardType, "لوحة التحكم", PackIconKind.ViewDashboard, activateIfExists: false);
        }
        else if (wasSelected)
        {
            ActivateTab(OpenTabs[Math.Min(index, OpenTabs.Count - 1)]);
        }

        UpdateTabCloseStates();
        UpdateTabPinStates();
    }

    /// <summary>Puts an existing tab back on the main strip without creating a new view model.</summary>
    public void AcceptTransferredOpenTab(DocumentTab tab, int index)
    {
        if (OpenTabs.Contains(tab))
        {
            ReorderOpenTab(tab, index);
            tab.IsTransferring = false;
            ActivateTab(tab);
            return;
        }

        OpenTabs.Insert(Math.Clamp(index, 0, OpenTabs.Count), tab);
        tab.IsTransferring = false;
        ActivateTab(tab);
        UpdateTabCloseStates();
        UpdateTabPinStates();
    }

    public void DisposeDetachedTab(DocumentTab tab)
    {
        PushClosedTab(tab);
        DeferTabScopeDispose(tab);
    }

    public void TogglePinFromHost(DocumentTab tab) => TogglePinTab(tab);

    public void UpdatePinStatesFromHost() => UpdateTabPinStates();

    private static void DeferTabScopeDispose(DocumentTab tab)
    {
        tab.ReleaseCachedView();
        var scope = tab.Scope;
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            try { scope.Dispose(); } catch { /* ignore dispose races */ }
            return;
        }

        _ = dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background,
            () =>
            {
                try { scope.Dispose(); }
                catch { /* ignore dispose races */ }
            });
    }

    private void PushClosedTab(DocumentTab tab)
    {
        if (tab.ViewModelType == ActiveDashboardType && OpenTabs.Count <= 1)
            return;

        _closedTabs.Push(new ClosedTabInfo(tab.ViewModelType, tab.Title, tab.Icon, tab.PermissionScreenName));
        if (_closedTabs.Count > MaxClosedTabs)
        {
            var newest = _closedTabs.Take(MaxClosedTabs).Reverse().ToList();
            _closedTabs.Clear();
            foreach (var item in newest)
                _closedTabs.Push(item);
        }

        OnPropertyChanged(nameof(CanReopenClosedTab));
    }

    [RelayCommand]
    private void CloseOtherTabs(DocumentTab? tab)
    {
        if (tab is null) return;
        ActivateTab(tab);
        foreach (var other in OpenTabs.Where(t => t != tab && t.CanClose).ToList())
            CloseTab(other);
    }

    [RelayCommand]
    private void CloseTabsToTheRight(DocumentTab? tab)
    {
        if (tab is null) return;
        var index = OpenTabs.IndexOf(tab);
        if (index < 0) return;

        // RTL: اليمين البصري = فهارس أصغر من التبويب المحدد
        foreach (var other in OpenTabs.Where((_, i) => i < index).Where(t => t.CanClose).ToList())
            CloseTab(other);
    }

    [RelayCommand]
    private void CloseAllClosableTabs()
    {
        foreach (var tab in OpenTabs.Where(t => t.CanClose).ToList())
            CloseTab(tab);

        if (OpenTabs.Count == 0)
            _ = OpenTabAsync(ActiveDashboardType, "لوحة التحكم", PackIconKind.ViewDashboard, activateIfExists: false);
    }

    [RelayCommand]
    private async Task DuplicateTabAsync(DocumentTab? tab)
    {
        if (tab is null) return;
        await OpenTabAsync(tab.ViewModelType, tab.Title, tab.Icon, activateIfExists: false, tab.PermissionScreenName);
    }

    [RelayCommand]
    private async Task OpenTabInNewTabAsync(DocumentTab? tab)
    {
        if (tab is null) return;
        await OpenTabAsync(tab.ViewModelType, tab.Title, tab.Icon, activateIfExists: false, tab.PermissionScreenName);
    }

    [RelayCommand]
    private async Task ReopenClosedTabAsync()
    {
        if (_closedTabs.Count == 0) return;
        var info = _closedTabs.Pop();
        OnPropertyChanged(nameof(CanReopenClosedTab));
        await OpenTabAsync(info.ViewModelType, info.Title, info.Icon, activateIfExists: false, info.PermissionScreenName);
    }

    public void CloseTabForViewModel(ViewModelBase viewModel)
    {
        var moduleWindows = _serviceProvider.GetService<IModuleDocumentWindowService>();
        if (moduleWindows?.TryCloseForViewModel(viewModel) == true)
            return;

        TabWindowManager.Instance.TryCloseForViewModel(viewModel);
    }

    /// <summary>يفتح لوحة التحكم ثم التبويبات المثبتة المحفوظة في التفضيلات.</summary>
    public async Task OpenInitialSessionTabsAsync()
    {
        await EnsureInterfaceChoiceAsync();
        await OpenTabAsync(ActiveDashboardType, "لوحة التحكم", PackIconKind.ViewDashboard, activateIfExists: false);

        foreach (var key in _userPreferences.Current.PinnedMenuScreens)
        {
            var menu = FindMenuItemByPreferenceKey(key);
            if (menu?.ViewModelType is null || menu.ViewModelType == ActiveDashboardType)
                continue;
            if (!menu.IsVisible || !CanMenuBeShownByPermissions(menu))
                continue;

            // شاشات التخليص تُفتح كنوافذ ولا تدخل ضمن حد التبويبات.
            if (!CustomsPermissionRegistry.IsCustomsDocumentViewModel(menu.ViewModelType)
                && OpenTabs.Count >= MaxOpenTabs)
                break;

            await OpenTabAsync(
                menu.ViewModelType,
                menu.Title,
                menu.Icon,
                activateIfExists: false,
                permissionScreenName: menu.ScreenName);
        }

        UpdateTabCloseStates();
        UpdateTabPinStates();
        if (OpenTabs.Count > 0)
            ActivateTab(OpenTabs[0]);
        SyncSelectedMenuItem();
    }

    [RelayCommand]
    private void TogglePinTab(DocumentTab? tab)
    {
        tab ??= SelectedTab;
        if (tab is null || tab.ViewModelType == ActiveDashboardType)
        {
            _toast.ShowWarning("لا يمكن تثبيت لوحة التحكم");
            return;
        }

        var key = tab.ViewModelType.Name;
        var pinned = _userPreferences.Current.PinnedMenuScreens.ToList();

        if (pinned.Contains(key))
        {
            pinned.Remove(key);
            _userPreferences.Update(p => p.PinnedMenuScreens = pinned);
            UpdateTabPinStates();
            _toast.ShowInfo("تم إلغاء تثبيت التبويب");
            return;
        }

        if (pinned.Count >= MaxPinnedTabs)
        {
            _toast.ShowWarning($"الحد الأقصى {MaxPinnedTabs} تبويبات مثبتة");
            return;
        }

        pinned.Add(key);
        _userPreferences.Update(p => p.PinnedMenuScreens = pinned);
        UpdateTabPinStates();
        _toast.ShowSuccess("سيتم فتح هذا التبويب تلقائياً عند تشغيل النظام");
    }

    private void UpdateTabPinStates()
    {
        var pinned = _userPreferences.Current.PinnedMenuScreens;
        foreach (var tab in OpenTabs)
            tab.IsPinned = pinned.Contains(tab.ViewModelType.Name);
        foreach (var tab in TabWindowManager.Instance.DetachedTabs())
            tab.IsPinned = pinned.Contains(tab.ViewModelType.Name);
    }

    private NavigationMenuItem? FindMenuItemByPreferenceKey(string key) =>
        FlattenMenuItems().FirstOrDefault(m => GetMenuPreferenceKey(m) == key && m.IsVisible)
        ?? FlattenMenuItems().FirstOrDefault(m => GetMenuPreferenceKey(m) == key);

    private void UpdateTabCloseStates()
    {
        var onlyDashboard = OpenTabs.Count == 1
                            && OpenTabs[0].ViewModelType == ActiveDashboardType;

        foreach (var tab in OpenTabs)
            tab.CanClose = !onlyDashboard;
    }

    /// <summary>Closes and disposes all tabs (logout).</summary>
    public void CloseAllTabs()
    {
        ExitSplitView();
        TabWindowManager.Instance.ForceCloseAllDetached();
        _serviceProvider.GetService<IModuleDocumentWindowService>()?.ForceCloseAll();
        _serviceProvider.GetService<IInvoiceDesignStudioService>()?.ForceClose();
        foreach (var tab in OpenTabs.ToList())
        {
            OpenTabs.Remove(tab);
            tab.Dispose();
        }

        SelectedTab = null;
        CurrentViewModel = null;
    }

    private static async Task SafeInitializeTabAsync(ViewModelBase viewModel)
    {
        try
        {
            await viewModel.InitializeAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Tabs] InitializeAsync failed for {viewModel.GetType().Name}: {ex}");
            BeautifulMessageDialog.ShowError(
                $"خطأ في تحميل الشاشة:\n\n{ex.InnerException?.Message ?? ex.Message}");
        }
    }

    /// <summary>
    /// Call after login to load permissions and apply menu visibility.
    /// </summary>
    public async Task ApplyPermissionsAsync()
    {
        if (_currentUserService.UserId is int userId)
        {
            var perms = await _authService.GetUserPermissionsAsync(userId);
            var (normalized, shouldSave, infoMessage, warningMessage) =
                PermissionCatalogHelper.NormalizeForLogin(_currentUserService.Role, perms);

            if (shouldSave)
            {
                await _authService.SaveUserPermissionsAsync(userId, normalized);
                perms = normalized;
            }

            _currentUserService.SetPermissions(perms);

            if (!string.IsNullOrEmpty(infoMessage))
                _toast.ShowInfo(infoMessage);

            if (!string.IsNullOrEmpty(warningMessage))
                _toast.ShowWarning(warningMessage);
        }

        RefreshMenuVisibility();
        RefreshInternalChatAvailability();
    }

    private static async Task RefreshInvestorsLookupSafeAsync(IInvestorLookupHost host)
    {
        try
        {
            await host.RefreshInvestorsAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Investors] Refresh lookup failed: {ex}");
        }
    }

    private void UpdateDateTime()
    {
        var now = DateTime.Now;
        CurrentGregorianDate = now.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
        CurrentTime = now.ToString("hh:mm tt", new CultureInfo("ar-IQ"));
    }

    private DispatcherTimer? _clockTimer;

    private void StartClock()
    {
        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => UpdateDateTime();
        _clockTimer.Start();
    }

    private void StopClock()
    {
        _clockTimer?.Stop();
        _clockTimer = null;
    }

    [RelayCommand]
    private void ToggleSearch()
    {
        if (!IsSearchOpen && !IsSidebarExpanded)
            IsSidebarExpanded = true;

        IsSearchOpen = !IsSearchOpen;
        if (!IsSearchOpen)
        {
            SearchText = string.Empty;
            SearchResults.Clear();
            HasSearchResults = false;
        }
    }

    [RelayCommand]
    private void CloseSearch()
    {
        if (!IsSearchOpen) return;
        IsSearchOpen = false;
        SearchText = string.Empty;
        SearchResults.Clear();
        HasSearchResults = false;
    }

    [RelayCommand]
    private void SelectSearchResult(NavigationMenuItem? item)
    {
        if (item is null) return;
        RememberMenuSearch(SearchText);
        IsSearchOpen = false;
        IsTitleBarSearchFocused = false;
        SearchText = string.Empty;
        SearchResults.Clear();
        HasSearchResults = false;
        NavigateMenuItem(item);
    }

    [RelayCommand]
    private void SelectRecentMenuSearch(string? term)
    {
        if (string.IsNullOrWhiteSpace(term)) return;
        SearchText = term.Trim();
        IsTitleBarSearchFocused = true;
        UpdateSearchResults();
    }

    [RelayCommand]
    private void ClearTitleBarSearch()
    {
        SearchText = string.Empty;
        SearchResults.Clear();
        HasSearchResults = false;
        IsTitleBarSearchFocused = true;
        OnPropertyChanged(nameof(ShowRecentMenuSearches));
        OnPropertyChanged(nameof(IsTitleBarSearchPopupOpen));
    }

    [RelayCommand]
    private void ClearRecentMenuSearches()
    {
        RecentMenuSearches.Clear();
        _userPreferences.Update(p => p.RecentMenuSearches = []);
        OnPropertyChanged(nameof(ShowRecentMenuSearches));
        OnPropertyChanged(nameof(IsTitleBarSearchPopupOpen));
    }

    public void SetTitleBarSearchFocused(bool focused)
    {
        IsTitleBarSearchFocused = focused;
    }

    public void RefreshLoggedInUserRoleLabel()
    {
        LoggedInUserRoleLabel = PermissionCatalogHelper.GetRoleHeaderLabel(_currentUserService.Role);
    }

    partial void OnSearchTextChanged(string value) => UpdateSearchResults();

    partial void OnIsSearchOpenChanged(bool value)
    {
        if (value)
            UpdateSearchResults();
        else if (!IsTitleBarSearchFocused)
            HasSearchResults = false;
    }

    partial void OnIsTitleBarSearchFocusedChanged(bool value)
    {
        if (value)
            UpdateSearchResults();
        OnPropertyChanged(nameof(ShowRecentMenuSearches));
        OnPropertyChanged(nameof(IsTitleBarSearchPopupOpen));
    }

    private void UpdateSearchResults()
    {
        SearchResults.Clear();
        HasSearchResults = false;

        var term = SearchText?.Trim();
        if (string.IsNullOrEmpty(term) || term.Length < 1)
        {
            OnPropertyChanged(nameof(ShowRecentMenuSearches));
            OnPropertyChanged(nameof(IsTitleBarSearchPopupOpen));
            OnPropertyChanged(nameof(IsSidebarSearchPopupOpen));
            return;
        }

        foreach (var item in GetSearchableMenuItems())
        {
            if (item.Title.Contains(term, StringComparison.OrdinalIgnoreCase))
                SearchResults.Add(item);
        }

        HasSearchResults = SearchResults.Count > 0;
        OnPropertyChanged(nameof(ShowRecentMenuSearches));
        OnPropertyChanged(nameof(IsTitleBarSearchPopupOpen));
        OnPropertyChanged(nameof(IsSidebarSearchPopupOpen));
    }

    private void LoadRecentMenuSearches()
    {
        RecentMenuSearches.Clear();
        foreach (var term in _userPreferences.Current.RecentMenuSearches
                     .Where(t => !string.IsNullOrWhiteSpace(t))
                     .Take(MaxRecentMenuSearches))
        {
            RecentMenuSearches.Add(term.Trim());
        }
    }

    private void RememberMenuSearch(string? term)
    {
        var cleaned = term?.Trim();
        if (string.IsNullOrWhiteSpace(cleaned) || cleaned.Length < 1)
            return;

        var existing = RecentMenuSearches
            .FirstOrDefault(t => string.Equals(t, cleaned, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            RecentMenuSearches.Remove(existing);

        RecentMenuSearches.Insert(0, cleaned);
        while (RecentMenuSearches.Count > MaxRecentMenuSearches)
            RecentMenuSearches.RemoveAt(RecentMenuSearches.Count - 1);

        _userPreferences.Update(p => p.RecentMenuSearches = RecentMenuSearches.ToList());
        OnPropertyChanged(nameof(ShowRecentMenuSearches));
        OnPropertyChanged(nameof(IsTitleBarSearchPopupOpen));
    }

    private IEnumerable<NavigationMenuItem> GetSearchableMenuItems()
    {
        foreach (var item in MenuItems)
        {
            if (item.IsMenuSectionLabel)
                continue;

            if (item.IsVisible && !item.IsGroupHeader && !item.IsReportCategory && item.ViewModelType is not null)
                yield return item;

            foreach (var child in item.Children)
            {
                if (child.IsVisible && child.ViewModelType is not null)
                    yield return child;
            }
        }
    }

    [RelayCommand]
    private void ToggleSidebar()
    {
        IsSidebarExpanded = !IsSidebarExpanded;
        if (!IsSidebarExpanded)
            CloseReportFlyout();
    }

    [RelayCommand]
    private void ToggleQuickAssist() => IsQuickAssistOpen = !IsQuickAssistOpen;

    [RelayCommand]
    private void CloseQuickAssist() => IsQuickAssistOpen = false;

    [RelayCommand]
    private void OpenHelpWhatsApp() => _helpSupport.OpenWhatsAppSupport();

    private AiChatWindow? _aiChatWindow;

    [RelayCommand]
    private void OpenAiAssistant()
    {
        try
        {
            if (_serviceProvider.GetService<IAssistantAccessGuard>()?.CanOpen != true)
            {
                BeautifulMessageDialog.ShowError("عذراً، لا تمتلك الصلاحية اللازمة لاستخدام المساعد الذكي.");
                return;
            }

            IsQuickAssistOpen = false;

            _aiChatWindow ??= _serviceProvider.GetRequiredService<AiChatWindow>();

            if (_aiChatWindow.Owner is null && Application.Current.MainWindow is { IsLoaded: true } owner)
            {
                _aiChatWindow.Owner = owner;
                owner.Closed -= OnOwnerClosedForAiChat;
                owner.Closed += OnOwnerClosedForAiChat;
            }

            if (!_aiChatWindow.IsVisible && !_aiChatWindow.IsExpanded)
                PositionAiChatWindow(_aiChatWindow);
            _aiChatWindow.Reveal();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذّر فتح المساعد الذكي:\n{ex.Message}");
        }
    }

    private void OnOwnerClosedForAiChat(object? sender, EventArgs e)
    {
        try
        {
            _aiChatWindow?.ForceClose();
        }
        catch
        {
            // ignore during shutdown
        }
        finally
        {
            _aiChatWindow = null;
        }
    }

    private static void PositionAiChatWindow(Window window)
    {
        var owner = window.Owner ?? Application.Current.MainWindow;
        var workArea = owner is not null
            ? SystemParameters.WorkArea
            : SystemParameters.WorkArea;

        if (owner is { IsLoaded: true })
        {
            // Place near the bottom-right of the owner (physical), above the FAB stack.
            var desiredLeft = owner.Left + owner.ActualWidth - window.Width - 28;
            var desiredTop = owner.Top + owner.ActualHeight - window.Height - 96;
            window.Left = Math.Max(workArea.Left + 8, Math.Min(desiredLeft, workArea.Right - window.Width - 8));
            window.Top = Math.Max(workArea.Top + 8, Math.Min(desiredTop, workArea.Bottom - window.Height - 8));
            return;
        }

        window.Left = workArea.Right - window.Width - 24;
        window.Top = workArea.Bottom - window.Height - 24;
    }

    [RelayCommand]
    private async Task OpenTelegramFabAsync()
    {
        if (IsTelegramFabBusy) return;

        try
        {
            IsTelegramFabBusy = true;
            IsQuickAssistOpen = false;

            if (!await HasCloudSyncUserAsync())
            {
                IsTelegramSubscribeDialogOpen = true;
                return;
            }

            _helpSupport.OpenTelegramBot();
        }
        catch
        {
            IsTelegramSubscribeDialogOpen = true;
        }
        finally
        {
            IsTelegramFabBusy = false;
        }
    }

    [RelayCommand]
    private void CloseTelegramSubscribeDialog() => IsTelegramSubscribeDialogOpen = false;

    [RelayCommand]
    private void ConfirmTelegramSubscribe()
    {
        IsTelegramSubscribeDialogOpen = false;
        _helpSupport.OpenWhatsAppTelegramSubscribe();
    }

    [RelayCommand]
    private async Task OpenMobileAppFabAsync()
    {
        if (IsMobileFabBusy) return;

        try
        {
            IsMobileFabBusy = true;
            IsQuickAssistOpen = false;

            if (!await HasCloudSyncUserAsync())
            {
                IsMobileSubscribeDialogOpen = true;
                return;
            }

            IsMobileDownloadDialogOpen = true;
        }
        catch
        {
            IsMobileSubscribeDialogOpen = true;
        }
        finally
        {
            IsMobileFabBusy = false;
        }
    }

    [RelayCommand]
    private void CloseMobileSubscribeDialog() => IsMobileSubscribeDialogOpen = false;

    [RelayCommand]
    private void CloseMobileDownloadDialog() => IsMobileDownloadDialogOpen = false;

    [RelayCommand]
    private void ConfirmMobileSubscribe()
    {
        IsMobileSubscribeDialogOpen = false;
        _helpSupport.OpenWhatsAppMobileSubscribe();
    }

    [RelayCommand]
    private void OpenMobileAppStore()
    {
        _helpSupport.OpenAppStore();
    }

    [RelayCommand]
    private void OpenMobilePlayStore()
    {
        _helpSupport.OpenPlayStore();
    }

    private async Task<bool> HasCloudSyncUserAsync()
    {
        using var scope = _serviceProvider.CreateScope();
        var settingsService = scope.ServiceProvider.GetService<ICloudSyncSettingsService>();
        if (settingsService is null)
            return false;

        var settings = await settingsService.GetAsync();
        return !string.IsNullOrWhiteSpace(settings.Username) &&
               !string.IsNullOrWhiteSpace(settings.Password) &&
               !string.IsNullOrWhiteSpace(settings.ApiBaseUrl);
    }

    [RelayCommand]
    private void OpenHelpVideos()
    {
        IsQuickAssistOpen = false;
        _helpSupport.ShowVideosWindow(Application.Current.MainWindow);
    }

    [RelayCommand]
    private async Task OpenPrintSettings()
    {
        IsQuickAssistOpen = false;
        await OpenTabAsync(typeof(PrintLayoutSettingsViewModel), "إعدادات الطباعة", PackIconKind.PrinterSettings);
    }

    [RelayCommand]
    private async Task OpenUserActivityProfile()
    {
        UserNavigationBridge.PendingActivityUserId = _currentUserService.UserId;
        await OpenTabAsync(typeof(UserActivityProfileViewModel), "ملف المستخدم", PackIconKind.AccountCircle, activateIfExists: false);
    }

    [RelayCommand]
    private async Task OpenSystemUpdate()
    {
        IsQuickAssistOpen = false;
        await OpenTabAsync(typeof(SystemUpdateViewModel), "تحديث النظام", PackIconKind.CloudDownload);
    }

    [RelayCommand]
    private async Task CheckForUpdatesAsync()
    {
        if (IsCheckingForUpdate)
            return;

        try
        {
            IsCheckingForUpdate = true;
            IsQuickAssistOpen = false;
            await AppUpdateCoordinator.CheckAndApplyManuallyAsync(_serviceProvider);
        }
        finally
        {
            IsCheckingForUpdate = false;
        }
    }

    [RelayCommand]
    private void OpenCalculator()
    {
        IsQuickAssistOpen = false;
        try
        {
            Process.Start(new ProcessStartInfo("calc.exe") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذّر فتح الحاسبة:\n{ex.Message}");
        }
    }

    [RelayCommand]
    private void OpenAnyDesk()
    {
        IsQuickAssistOpen = false;
        try
        {
            var candidates = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "AnyDesk", "AnyDesk.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "AnyDesk", "AnyDesk.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnyDesk", "AnyDesk.exe"),
            };

            var exe = candidates.FirstOrDefault(File.Exists);
            if (exe is null)
            {
                BeautifulMessageDialog.ShowError("لم يتم العثور على AnyDesk على هذا الجهاز.\nثبّت البرنامج ثم حاول مرة أخرى.");
                return;
            }

            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذّر فتح AnyDesk:\n{ex.Message}");
        }
    }

    [RelayCommand]
    private void OpenOnScreenKeyboard()
    {
        IsQuickAssistOpen = false;
        try
        {
            var osk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "osk.exe");
            Process.Start(new ProcessStartInfo(osk) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذّر فتح لوحة المفاتيح:\n{ex.Message}");
        }
    }

    [RelayCommand]
    private async void GoToDashboard()
    {
        IsQuickAssistOpen = false;
        await OpenTabAsync(ActiveDashboardType, "لوحة التحكم", PackIconKind.ViewDashboard);
        var dashboard = MenuItems.FirstOrDefault(m => m.ViewModelType == ActiveDashboardType);
        if (dashboard is not null)
        {
            _suppressNavigation = true;
            SelectedMenuItem = dashboard;
            _suppressNavigation = false;
        }
    }

    [RelayCommand]
    private async void GoToBackup()
    {
        IsQuickAssistOpen = false;
        var backup = FlattenMenuItems().FirstOrDefault(m => m.ViewModelType == typeof(BackupRestoreViewModel));
        if (backup is not null)
        {
            _suppressNavigation = true;
            SelectedMenuItem = backup;
            _suppressNavigation = false;
            await OpenTabAsync(backup.ViewModelType!, backup.Title, backup.Icon);
        }
    }

    [RelayCommand]
    private void RequestExit() => IsExitDialogOpen = true;

    private IEnumerable<NavigationMenuItem> FlattenMenuItems()
    {
        foreach (var item in MenuItems)
        {
            yield return item;
            foreach (var child in item.Children)
                yield return child;
        }
    }

    [RelayCommand]
    private void Logout()
    {
        StopClock();
        CloseAllTabs();
        ResetPersonalWorkspaceSession();
        ResetMenuVisibilityOnLogout();
        _serviceProvider.GetService<InternalChatNotifier>()?.Stop();
        _serviceProvider.GetService<AiChatViewModel>()?.ResetForLogout();
        _aiChatWindow?.RequestClose();
        _currentUserService.Clear();
        LogoutRequested?.Invoke();
    }

    /// <summary>
    /// Restarts the clock after a new login session.
    /// </summary>
    public void RestartSession()
    {
        UpdateDateTime();
        StartClock();
        ResetNotificationSession();
        ResetPersonalWorkspaceSession();
        _ = InitializePersonalWorkspaceAsync();
    }

    [RelayCommand]
    private void NavigateBack()
    {
        if (SelectedTab is null || OpenTabs.Count < 2)
            return;

        var index = OpenTabs.IndexOf(SelectedTab);
        if (index > 0)
            ActivateTab(OpenTabs[index - 1]);
    }

    // ── Exit Dialog Commands ──

    [RelayCommand]
    private void ExitApplication() => CompleteApplicationExit();

    [RelayCommand]
    private async Task ExitWithBackup()
    {
        ExitBackupPath = string.Empty;
        ExitBackupStatus = string.Empty;

        var dialog = new SaveFileDialog
        {
            Title = "اختر مكان حفظ النسخة الاحتياطية",
            Filter = "ملف النسخ الاحتياطي (*.bak)|*.bak",
            FileName = $"AlMuhasib_Backup_{DateTime.Now:yyyyMMdd_HHmmss}.bak",
            InitialDirectory = GetBackupDialogInitialDirectory(),
            AddExtension = true,
            DefaultExt = ".bak",
            OverwritePrompt = true
        };

        if (dialog.ShowDialog() != true)
            return;

        IsExitBackupInProgress = true;
        ExitBackupStatus = "جاري إنشاء النسخة الاحتياطية...";

        try
        {
            var fullPath = dialog.FileName;
            await _backupService.BackupDatabaseAsync(fullPath);

            ExitBackupPath = fullPath;
            ExitBackupStatus = "تم إنشاء النسخة بنجاح! سيتم إغلاق البرنامج...";
            OpenBackupInExplorer(fullPath);

            await Task.Delay(1200);
            CompleteApplicationExit();
        }
        catch (Exception ex)
        {
            ExitBackupStatus = $"فشل إنشاء النسخة:\n{ex.Message}";
            IsExitBackupInProgress = false;
            Controls.BeautifulMessageDialog.ShowError($"فشل النسخ الاحتياطي:\n\n{ex.Message}");
        }
    }

    [RelayCommand]
    private void OpenExitBackupFolder()
    {
        if (!string.IsNullOrWhiteSpace(ExitBackupPath) && File.Exists(ExitBackupPath))
            OpenBackupInExplorer(ExitBackupPath);
    }

    private static string GetBackupDialogInitialDirectory()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (Directory.Exists(desktop))
            return desktop;

        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Directory.Exists(documents) ? documents : @"D:\";
    }

    [RelayCommand]
    private void CancelExit()
    {
        IsExitDialogOpen = false;
        IsExitBackupInProgress = false;
        ExitBackupStatus = string.Empty;
        ExitBackupPath = string.Empty;
    }

    private void CompleteApplicationExit()
    {
        if (!TabWindowManager.Instance.TryCloseAllDetachedInteractive())
            return;

        IsExitDialogOpen = false;
        IsExitBackupInProgress = false;
        IsExitConfirmed = true;
        StopClock();
        if (Application.Current is AlMuhasib.UI.App app)
            app.PrepareForShutdown();
        Application.Current.Shutdown();
    }

    private static void OpenBackupInExplorer(string fullPath)
    {
        try
        {
            var explorerPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "explorer.exe");
            Process.Start(new ProcessStartInfo
            {
                FileName = explorerPath,
                Arguments = $"/select,\"{fullPath}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Backup] Could not open explorer: {ex}");
        }
    }
}
