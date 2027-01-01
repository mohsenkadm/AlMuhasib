using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.MonthlyBusinessStory;
using AlMuhasib.Core.Models.Ux;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace AlMuhasib.UI.ViewModels;

public partial class BusinessFeaturesSettingsViewModel : ViewModelBase
{
    private readonly IUserPreferencesService _preferences;
    private readonly IFeatureFlagService _featureFlags;
    private readonly ISharedFeatureSettingsService _sharedFeatures;
    private readonly IBackupService _backupService;
    private readonly IBusinessSettingsService _businessSettingsService;
    private readonly IPricingTypeService _pricingTypeService;
    private readonly IPackagingTypeService _packagingTypeService;
    private readonly IServiceProvider _services;
    private readonly ICurrentUserService _currentUser;
    private readonly InterfaceExperienceController _interfaceExperience;
    private bool _suppressInterfaceMode;

    [ObservableProperty] private bool _installmentRemindersEnabled = true;
    [ObservableProperty] private bool _reminderPlaySound = true;
    [ObservableProperty] private bool _reminderShowBanner = true;

    [ObservableProperty] private bool _autoBackupEnabled;
    [ObservableProperty] private BackupSchedule _backupSchedule = BackupSchedule.Daily;
    [ObservableProperty] private string? _backupFolderPath;
    [ObservableProperty] private int _backupRetainCount = 7;

    /// <summary>نظام الأقساط — مفعّل افتراضياً.</summary>
    [ObservableProperty] private bool _installments = true;

    [ObservableProperty] private bool _purchaseReturns;
    [ObservableProperty] private bool _salesReturns;
    [ObservableProperty] private bool _warehouseTransfers;
    [ObservableProperty] private bool _unitsOfMeasure;
    [ObservableProperty] private bool _transportFees;
    [ObservableProperty] private bool _multiCurrency;
    [ObservableProperty] private bool _warehouseInvoiceAndDriver;
    [ObservableProperty] private bool _menuWeight;
    [ObservableProperty] private bool _expiryTracking;
    [ObservableProperty] private bool _serialNumbers;
    /// <summary>عرض سعر المنتجات — مفعّل افتراضياً.</summary>
    [ObservableProperty] private bool _productPricingEnabled = true;
    [ObservableProperty] private bool _updateProductPriceOnPurchase;
    [ObservableProperty] private bool _updateSalePriceOnPurchase;
    [ObservableProperty] private bool _addMissingProductsOnPurchase;
    [ObservableProperty] private bool _purchaseExpenses;
    [ObservableProperty] private bool _allocatePurchaseExpensesToProducts;
    [ObservableProperty] private bool _whatsAppApiMessaging;
    [ObservableProperty] private WhatsAppApiProvider _whatsAppApiProvider = WhatsAppApiProvider.UltraMsg;
    [ObservableProperty] private string _whatsAppApiBaseUrl = string.Empty;
    [ObservableProperty] private string _whatsAppApiKey = string.Empty;
    [ObservableProperty] private string _whatsAppApiInstanceId = string.Empty;
    [ObservableProperty] private string _whatsAppApiSenderId = string.Empty;
    [ObservableProperty] private bool _productDiscountEnabled;
    [ObservableProperty] private bool _loyaltySystem;
    [ObservableProperty] private bool _productOffers;
    [ObservableProperty] private bool _salesRepresentatives;
    [ObservableProperty] private bool _damageInvoices;
    [ObservableProperty] private bool _priceQuotes;

    public WhatsAppApiProvider[] WhatsAppApiProviders { get; } =
        [WhatsAppApiProvider.UltraMsg, WhatsAppApiProvider.MetaCloud, WhatsAppApiProvider.CustomWebhook];

    [ObservableProperty] private bool _templateMobileShop;
    [ObservableProperty] private bool _templateClothing;
    [ObservableProperty] private bool _templateConstruction;
    [ObservableProperty] private bool _templatePharmacy;
    [ObservableProperty] private bool _carShowroom;

    /// <summary>تسديد الفواتير الآجلة من تقارير المبيعات/المشتريات — مفعّل افتراضياً.</summary>
    [ObservableProperty] private bool _settleCreditInvoicesInReports = true;

    /// <summary>توزيع أرباح المستثمرين بعد 15 يوماً — مفعّل افتراضياً.</summary>
    [ObservableProperty] private bool _investorProfitEligibility15Days = true;

    /// <summary>يجوز البيع بكميات بالسالب — معطّل افتراضياً.</summary>
    [ObservableProperty] private bool _allowNegativeStockSales;

    [ObservableProperty] private bool _monthlyBusinessStory;
    [ObservableProperty] private bool _hrManagement;
    [ObservableProperty] private bool _storyAutoPlay = true;
    [ObservableProperty] private bool _storyReduceMotion;
    [ObservableProperty] private int _storySlideDurationSeconds = 5;
    [ObservableProperty] private bool _storyAllowExport = true;
    [ObservableProperty] private bool _storyAutoShowOnMonthStart;

    /// <summary>الواجهة البسيطة. عند الإيقاف تبقى الواجهة المتقدمة الحالية.</summary>
    [ObservableProperty] private bool _isSimpleInterface;

    [ObservableProperty] private int _idleLockMinutes;
    [ObservableProperty] private decimal _posMinInstallmentAmount = 50_000m;

    [ObservableProperty] private bool _periodLockEnabled;
    [ObservableProperty] private DateTime? _lockedThroughDate;

    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _saveSuccessPulse;

    [ObservableProperty] private string _selectedUiFontFamily = AppFontBootstrap.DefaultFamilyName;

    public IReadOnlyList<UiFontChoice> AvailableFonts { get; private set; } = [];

    public int EnabledFeaturesCount =>
        CountEnabled(InstallmentRemindersEnabled, ReminderPlaySound, ReminderShowBanner,
            AutoBackupEnabled, Installments, PurchaseReturns, SalesReturns, WarehouseTransfers, UnitsOfMeasure, TransportFees,
            MultiCurrency, WarehouseInvoiceAndDriver, MenuWeight,
            ExpiryTracking, SerialNumbers, ProductPricingEnabled, UpdateProductPriceOnPurchase,
            UpdateSalePriceOnPurchase, AddMissingProductsOnPurchase, PurchaseExpenses,
            AllocatePurchaseExpensesToProducts, WhatsAppApiMessaging,
            ProductDiscountEnabled, LoyaltySystem, ProductOffers, SalesRepresentatives,
            DamageInvoices, PriceQuotes, AllowNegativeStockSales,
            MonthlyBusinessStory,
            HrManagement,
            TemplateMobileShop, TemplateClothing,
            TemplateConstruction, TemplatePharmacy, CarShowroom, SettleCreditInvoicesInReports,
            InvestorProfitEligibility15Days);

    public BusinessFeaturesSettingsViewModel(
        IUserPreferencesService preferences,
        IFeatureFlagService featureFlags,
        ISharedFeatureSettingsService sharedFeatures,
        IBackupService backupService,
        ICurrentUserService currentUserService,
        IBusinessSettingsService businessSettingsService,
        IPricingTypeService pricingTypeService,
        IPackagingTypeService packagingTypeService,
        IServiceProvider services,
        InterfaceExperienceController interfaceExperience)
    {
        _preferences = preferences;
        _featureFlags = featureFlags;
        _sharedFeatures = sharedFeatures;
        _backupService = backupService;
        _currentUser = currentUserService;
        _interfaceExperience = interfaceExperience;
        _businessSettingsService = businessSettingsService;
        _pricingTypeService = pricingTypeService;
        _packagingTypeService = packagingTypeService;
        _services = services;
        PageTitle = "إعدادات الميزات";
        LoadPermissions(currentUserService, "BusinessFeatures");
        EnsureFontCatalog();
    }

    private void RefreshFeatureUi()
    {
        _featureFlags.NotifyFlagsChanged();
        if (_services.GetService(typeof(MainWindowViewModel)) is MainWindowViewModel main)
            main.RefreshMenuVisibility();
    }

    public override async Task InitializeAsync()
    {
        // إعدادات الجهاز المحلية (نسخ احتياطي، صوت، قفل خمول، خط، واجهة)
        LoadLocalOnlyFromPreferences();

        try
        {
            if (!_sharedFeatures.IsReady)
            {
                var seed = SharedFeatureSettingsPayload.FromLocal(
                    _preferences.Current.FeatureFlags,
                    _preferences.Current.PosMinInstallmentAmount,
                    _preferences.Current.Reminders.InstallmentRemindersEnabled,
                    _preferences.Current.WhatsAppApi);
                await _sharedFeatures.EnsureLoadedAsync(seed);
            }

            ApplySharedPayload(_sharedFeatures.Current);

            var settings = await _businessSettingsService.GetOrCreateAsync();
            // قفل الفترة يبقى في BusinessSettings
            PeriodLockEnabled = settings.PeriodLockEnabled;
            LockedThroughDate = settings.LockedThroughDate;

            // مواءمة الحقول المتداخلة مع BusinessSettings (مصدر قديم متوافق)
            if (settings.MultiCurrencyEnabled != MultiCurrency ||
                settings.ProductPricingEnabled != ProductPricingEnabled ||
                settings.UpdateProductPriceOnPurchase != UpdateProductPriceOnPurchase)
            {
                MultiCurrency = settings.MultiCurrencyEnabled;
                ProductPricingEnabled = settings.ProductPricingEnabled || ProductPricingEnabled;
                UpdateProductPriceOnPurchase = settings.UpdateProductPriceOnPurchase || UpdateProductPriceOnPurchase;
            }

            NotifyFeaturesCount();
        }
        catch
        {
            // قاعدة البيانات قد لا تكون جاهزة بعد؛ نبقى على التفضيلات المحلية كـ fallback
            ApplySharedPayload(SharedFeatureSettingsPayload.FromLocal(
                _preferences.Current.FeatureFlags,
                _preferences.Current.PosMinInstallmentAmount,
                _preferences.Current.Reminders.InstallmentRemindersEnabled,
                _preferences.Current.WhatsAppApi));
        }
    }

    private void LoadLocalOnlyFromPreferences()
    {
        var p = _preferences.Current;
        ReminderPlaySound = p.Reminders.PlaySound;
        ReminderShowBanner = p.Reminders.ShowInAppBanner;

        AutoBackupEnabled = p.Backup.AutoBackupEnabled;
        BackupSchedule = p.Backup.Schedule;
        BackupFolderPath = p.Backup.BackupFolderPath ?? _backupService.GetDefaultBackupDirectory();
        BackupRetainCount = p.Backup.RetainCount;
        IdleLockMinutes = p.IdleLockMinutes;

        EnsureFontCatalog();
        var savedFont = string.IsNullOrWhiteSpace(p.UiFontFamily)
            ? AppFontBootstrap.DefaultFamilyName
            : p.UiFontFamily.Trim();
        SelectedUiFontFamily = AvailableFonts.Any(f => string.Equals(f.Name, savedFont, StringComparison.OrdinalIgnoreCase))
            ? savedFont
            : AppFontBootstrap.DefaultFamilyName;

        _suppressInterfaceMode = true;
        var interfaceProfile = _interfaceExperience.ProfileFor(_currentUser.UserId ?? 0);
        IsSimpleInterface = interfaceProfile is { HasChosenInterfaceMode: true, Mode: InterfaceExperienceMode.Simple };
        _suppressInterfaceMode = false;
    }

    private void ApplySharedPayload(SharedFeatureSettingsPayload shared)
    {
        var f = shared.Flags;
        InstallmentRemindersEnabled = shared.InstallmentRemindersEnabled;
        Installments = f.Installments;
        PurchaseReturns = f.PurchaseReturns;
        SalesReturns = f.SalesReturns;
        WarehouseTransfers = f.WarehouseTransfers;
        UnitsOfMeasure = f.UnitsOfMeasure;
        TransportFees = f.TransportFees;
        MultiCurrency = f.MultiCurrency;
        WarehouseInvoiceAndDriver = f.WarehouseInvoiceAndDriver;
        MenuWeight = f.MenuWeight;
        ExpiryTracking = f.ExpiryTracking;
        SerialNumbers = f.SerialNumbers;
        ProductPricingEnabled = f.ProductPricingEnabled;
        UpdateProductPriceOnPurchase = f.UpdateProductPriceOnPurchase;
        UpdateSalePriceOnPurchase = f.UpdateSalePriceOnPurchase;
        AddMissingProductsOnPurchase = f.AddMissingProductsOnPurchase;
        PurchaseExpenses = f.PurchaseExpenses;
        AllocatePurchaseExpensesToProducts = f.AllocatePurchaseExpensesToProducts && PurchaseExpenses;
        WhatsAppApiMessaging = f.WhatsAppApiMessaging;
        WhatsAppApiProvider = shared.WhatsAppApi.Provider;
        WhatsAppApiBaseUrl = shared.WhatsAppApi.BaseUrl ?? string.Empty;
        WhatsAppApiKey = shared.WhatsAppApi.ApiKey ?? string.Empty;
        WhatsAppApiInstanceId = shared.WhatsAppApi.InstanceId ?? string.Empty;
        WhatsAppApiSenderId = shared.WhatsAppApi.SenderId ?? string.Empty;
        ProductDiscountEnabled = f.ProductDiscountEnabled;
        LoyaltySystem = f.LoyaltySystem;
        ProductOffers = f.ProductOffers;
        SalesRepresentatives = f.SalesRepresentatives;
        DamageInvoices = f.DamageInvoices;
        PriceQuotes = f.PriceQuotes;

        TemplateMobileShop = f.TemplateMobileShop;
        TemplateClothing = f.TemplateClothing;
        TemplateConstruction = f.TemplateConstruction;
        TemplatePharmacy = f.TemplatePharmacy;
        CarShowroom = f.CarShowroom;
        SettleCreditInvoicesInReports = f.SettleCreditInvoicesInReports;
        InvestorProfitEligibility15Days = f.InvestorProfitEligibility15Days;
        AllowNegativeStockSales = f.AllowNegativeStockSales;
        MonthlyBusinessStory = f.MonthlyBusinessStory;
        HrManagement = f.HrManagement;
        var story = shared.Story ?? new MonthlyBusinessStoryOptions();
        StoryAutoPlay = story.AutoPlay;
        StoryReduceMotion = story.ReduceMotion;
        StorySlideDurationSeconds = story.SlideDurationSeconds;
        StoryAllowExport = story.AllowExport;
        StoryAutoShowOnMonthStart = story.AutoShowOnMonthStart;
        PosMinInstallmentAmount = shared.PosMinInstallmentAmount;
    }

    private void LoadFromPreferences()
    {
        LoadLocalOnlyFromPreferences();
        ApplySharedPayload(SharedFeatureSettingsPayload.FromLocal(
            _preferences.Current.FeatureFlags,
            _preferences.Current.PosMinInstallmentAmount,
            _preferences.Current.Reminders.InstallmentRemindersEnabled,
            _preferences.Current.WhatsAppApi));
        NotifyFeaturesCount();
    }

    partial void OnIsSimpleInterfaceChanged(bool value)
    {
        if (_suppressInterfaceMode)
            return;

        _interfaceExperience.SetMode(
            _currentUser.UserId ?? 0,
            value ? InterfaceExperienceMode.Simple : InterfaceExperienceMode.Advanced);
    }

    [RelayCommand]
    private async Task OpenInterfaceTilesAsync()
    {
        if (_services.GetService(typeof(MainWindowViewModel)) is MainWindowViewModel main)
            await main.OpenInterfaceExperienceSettingsCommand.ExecuteAsync(null);
    }

    private void EnsureFontCatalog()
    {
        if (AvailableFonts.Count > 0)
            return;

        AvailableFonts = AppFontBootstrap.ListInstalledFonts();
    }

    private static int CountEnabled(params bool[] flags) => flags.Count(f => f);

    private void NotifyFeaturesCount() => OnPropertyChanged(nameof(EnabledFeaturesCount));

    partial void OnInstallmentRemindersEnabledChanged(bool value) => NotifyFeaturesCount();
    partial void OnReminderPlaySoundChanged(bool value) => NotifyFeaturesCount();
    partial void OnReminderShowBannerChanged(bool value) => NotifyFeaturesCount();
    partial void OnAutoBackupEnabledChanged(bool value) => NotifyFeaturesCount();
    partial void OnInstallmentsChanged(bool value) => NotifyFeaturesCount();
    partial void OnPurchaseReturnsChanged(bool value) => NotifyFeaturesCount();
    partial void OnSalesReturnsChanged(bool value) => NotifyFeaturesCount();
    partial void OnWarehouseTransfersChanged(bool value) => NotifyFeaturesCount();
    partial void OnUnitsOfMeasureChanged(bool value) => NotifyFeaturesCount();
    partial void OnTransportFeesChanged(bool value) => NotifyFeaturesCount();
    partial void OnMultiCurrencyChanged(bool value) => NotifyFeaturesCount();
    partial void OnWarehouseInvoiceAndDriverChanged(bool value) => NotifyFeaturesCount();
    partial void OnMenuWeightChanged(bool value) => NotifyFeaturesCount();
    partial void OnExpiryTrackingChanged(bool value) => NotifyFeaturesCount();
    partial void OnSerialNumbersChanged(bool value) => NotifyFeaturesCount();
    partial void OnProductPricingEnabledChanged(bool value) => NotifyFeaturesCount();
    partial void OnUpdateProductPriceOnPurchaseChanged(bool value) => NotifyFeaturesCount();
    partial void OnUpdateSalePriceOnPurchaseChanged(bool value) => NotifyFeaturesCount();
    partial void OnAddMissingProductsOnPurchaseChanged(bool value) => NotifyFeaturesCount();
    partial void OnPurchaseExpensesChanged(bool value)
    {
        if (!value)
            AllocatePurchaseExpensesToProducts = false;
        NotifyFeaturesCount();
    }
    partial void OnAllocatePurchaseExpensesToProductsChanged(bool value) => NotifyFeaturesCount();
    partial void OnWhatsAppApiMessagingChanged(bool value) => NotifyFeaturesCount();
    partial void OnProductDiscountEnabledChanged(bool value) => NotifyFeaturesCount();
    partial void OnLoyaltySystemChanged(bool value) => NotifyFeaturesCount();
    partial void OnProductOffersChanged(bool value) => NotifyFeaturesCount();
    partial void OnSalesRepresentativesChanged(bool value) => NotifyFeaturesCount();
    partial void OnDamageInvoicesChanged(bool value) => NotifyFeaturesCount();
    partial void OnPriceQuotesChanged(bool value) => NotifyFeaturesCount();
    partial void OnTemplateMobileShopChanged(bool value) => NotifyFeaturesCount();
    partial void OnTemplateClothingChanged(bool value) => NotifyFeaturesCount();
    partial void OnTemplateConstructionChanged(bool value) => NotifyFeaturesCount();
    partial void OnTemplatePharmacyChanged(bool value) => NotifyFeaturesCount();
    partial void OnCarShowroomChanged(bool value) => NotifyFeaturesCount();
    partial void OnSettleCreditInvoicesInReportsChanged(bool value) => NotifyFeaturesCount();
    partial void OnInvestorProfitEligibility15DaysChanged(bool value) => NotifyFeaturesCount();
    partial void OnAllowNegativeStockSalesChanged(bool value) => NotifyFeaturesCount();
    partial void OnMonthlyBusinessStoryChanged(bool value) => NotifyFeaturesCount();
    partial void OnHrManagementChanged(bool value) => NotifyFeaturesCount();
    partial void OnStorySlideDurationSecondsChanged(int value)
    {
        var clamped = Math.Clamp(value, 3, 12);
        if (value != clamped)
            StorySlideDurationSeconds = clamped;
    }

    [RelayCommand]
    private void BrowseBackupFolder()
    {
        var dlg = new OpenFolderDialog
        {
            Title = "اختر مجلد النسخ الاحتياطي",
            InitialDirectory = BackupFolderPath ?? _backupService.GetDefaultBackupDirectory()
        };
        if (dlg.ShowDialog() == true)
            BackupFolderPath = dlg.FolderName;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        // 1) إعدادات الجهاز تبقى محلية فقط
        _preferences.Update(p =>
        {
            p.Reminders.PlaySound = ReminderPlaySound;
            p.Reminders.ShowInAppBanner = ReminderShowBanner;
            p.Backup.AutoBackupEnabled = AutoBackupEnabled;
            p.Backup.Schedule = BackupSchedule;
            p.Backup.BackupFolderPath = BackupFolderPath;
            p.Backup.RetainCount = Math.Max(1, BackupRetainCount);
            p.IdleLockMinutes = Math.Max(0, IdleLockMinutes);
            InterfaceExperienceLogic.Choose(
                p,
                _currentUser.UserId ?? 0,
                IsSimpleInterface ? InterfaceExperienceMode.Simple : InterfaceExperienceMode.Advanced);
            p.UiFontFamily = AppFontBootstrap.NormalizeStored(SelectedUiFontFamily);
        });

        AppFontBootstrap.ApplyUiFont(_preferences.Current.UiFontFamily);

        // 2) إعدادات الميزات المشتركة → قاعدة البيانات المركزية
        var flags = new BusinessFeatureFlags
        {
            Installments = Installments,
            PurchaseReturns = PurchaseReturns,
            SalesReturns = SalesReturns,
            WarehouseTransfers = WarehouseTransfers,
            UnitsOfMeasure = UnitsOfMeasure,
            TransportFees = TransportFees,
            MultiCurrency = MultiCurrency,
            WarehouseInvoiceAndDriver = WarehouseInvoiceAndDriver,
            MenuWeight = MenuWeight,
            ExpiryTracking = ExpiryTracking,
            SerialNumbers = SerialNumbers,
            ProductPricingEnabled = ProductPricingEnabled,
            UpdateProductPriceOnPurchase = UpdateProductPriceOnPurchase,
            UpdateSalePriceOnPurchase = UpdateSalePriceOnPurchase,
            AddMissingProductsOnPurchase = AddMissingProductsOnPurchase,
            PurchaseExpenses = PurchaseExpenses,
            AllocatePurchaseExpensesToProducts = PurchaseExpenses && AllocatePurchaseExpensesToProducts,
            WhatsAppApiMessaging = WhatsAppApiMessaging,
            ProductDiscountEnabled = ProductDiscountEnabled,
            LoyaltySystem = LoyaltySystem,
            ProductOffers = ProductOffers,
            SalesRepresentatives = SalesRepresentatives,
            DamageInvoices = DamageInvoices,
            PriceQuotes = PriceQuotes,
            TemplateMobileShop = TemplateMobileShop,
            TemplateClothing = TemplateClothing,
            TemplateConstruction = TemplateConstruction,
            TemplatePharmacy = TemplatePharmacy,
            CarShowroom = CarShowroom,
            SettleCreditInvoicesInReports = SettleCreditInvoicesInReports,
            InvestorProfitEligibility15Days = InvestorProfitEligibility15Days,
            AllowNegativeStockSales = AllowNegativeStockSales,
            MonthlyBusinessStory = MonthlyBusinessStory,
            HrManagement = HrManagement
        };

        var whatsApp = new WhatsAppApiSettings
        {
            Provider = WhatsAppApiProvider,
            BaseUrl = string.IsNullOrWhiteSpace(WhatsAppApiBaseUrl) ? null : WhatsAppApiBaseUrl.Trim(),
            ApiKey = string.IsNullOrWhiteSpace(WhatsAppApiKey) ? null : WhatsAppApiKey.Trim(),
            InstanceId = string.IsNullOrWhiteSpace(WhatsAppApiInstanceId) ? null : WhatsAppApiInstanceId.Trim(),
            SenderId = string.IsNullOrWhiteSpace(WhatsAppApiSenderId) ? null : WhatsAppApiSenderId.Trim()
        };

        var payload = SharedFeatureSettingsPayload.FromLocal(
            flags,
            Math.Max(0, PosMinInstallmentAmount),
            InstallmentRemindersEnabled,
            whatsApp,
            new MonthlyBusinessStoryOptions
            {
                AutoPlay = StoryAutoPlay,
                ReduceMotion = StoryReduceMotion,
                SlideDurationSeconds = StorySlideDurationSeconds,
                AllowExport = StoryAllowExport,
                AutoShowOnMonthStart = StoryAutoShowOnMonthStart
            });

        try
        {
            var saveResult = await _sharedFeatures.SaveAsync(payload);
            if (!saveResult.Succeeded)
            {
                if (saveResult.HadConflict)
                {
                    ApplySharedPayload(_sharedFeatures.Current);
                    NotifyFeaturesCount();
                    BeautifulMessageDialog.ShowWarning(saveResult.Message ?? "تعارض تعديل متزامن — أُعيد تحميل أحدث الإعدادات.");
                }
                else
                {
                    BeautifulMessageDialog.ShowError(saveResult.Message ?? "تعذر حفظ إعدادات الميزات المشتركة.");
                }

                return;
            }

            // مرآة Cache محلية فقط (ليست المصدر)
            _preferences.Update(p =>
            {
                p.FeatureFlags = flags;
                p.PosMinInstallmentAmount = payload.PosMinInstallmentAmount;
                p.Reminders.InstallmentRemindersEnabled = InstallmentRemindersEnabled;
                p.WhatsAppApi = whatsApp;
            });

            await _businessSettingsService.SaveAsync(
                ProductPricingEnabled,
                UpdateProductPriceOnPurchase,
                PeriodLockEnabled,
                LockedThroughDate,
                MultiCurrency);
            if (ProductPricingEnabled)
                await _pricingTypeService.EnsureDefaultExistsAsync();
            if (UnitsOfMeasure)
                await _packagingTypeService.EnsureDefaultExistsAsync();
        }
        catch (Exception ex)
        {
            RefreshFeatureUi();
            StatusMessage = $"تعذّر حفظ الإعدادات المشتركة: {ex.Message}";
            BeautifulMessageDialog.ShowError($"تعذر تحديث قاعدة البيانات: {ex.Message}");
            SaveSuccessPulse = true;
            await Task.Delay(1200);
            SaveSuccessPulse = false;
            return;
        }

        RefreshFeatureUi();
        StatusMessage = "تم حفظ إعدادات الميزات ومزامنتها مع قاعدة البيانات المشتركة";
        SaveSuccessPulse = true;
        BeautifulMessageDialog.ShowSuccess("تم حفظ إعدادات الميزات — ستظهر على جميع الحاسبات المتصلة بنفس قاعدة البيانات");
        await Task.Delay(1200);
        SaveSuccessPulse = false;
    }
}
