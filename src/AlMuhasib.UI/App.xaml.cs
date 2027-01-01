using System.IO;
using System.Windows;
using System.Windows.Threading;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Interfaces.Services.Gold;
using AlMuhasib.Core.Interfaces.Services.Hotel;
using AlMuhasib.Infrastructure;
using AlMuhasib.Infrastructure.Data;
using AlMuhasib.Infrastructure.Services;
using AlMuhasib.UI.Charts;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Helpers;
using AlMuhasib.UI.Services;
using AlMuhasib.UI.ViewModels;
using AlMuhasib.UI.ViewModels.Car;
using AlMuhasib.UI.ViewModels.CarTrade;
using AlMuhasib.UI.ViewModels.Hotel;
using AlMuhasib.UI.ViewModels.RealEstate;
using AlMuhasib.UI.ViewModels.Gold;
using AlMuhasib.UI.ViewModels.Customs;
using AlMuhasib.UI.Modules;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Intelligence;
using AlMuhasib.Infrastructure.Intelligence;
using AlMuhasib.UI.Windows;
using MaterialDesignThemes.Wpf;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using AlMuhasib.Core.Models.Updates;
using AlMuhasib.Core.Models.Ux;

namespace AlMuhasib.UI;

public partial class App : Application
{
    private static readonly string LogFilePath =
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "error.log");

    private readonly SystemProfileService _systemProfile = new();
    private readonly DesktopLicenseService _desktopLicense = new();
    private ServiceProvider? _serviceProvider;
    public IServiceProvider Services => _serviceProvider ?? throw new InvalidOperationException("Application is not initialized.");
    private bool _isLoggingOut;
    private bool _isShuttingDown;
    private string? _pendingOpenScreen;

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void EnsureServiceProvider()
    {
        if (_serviceProvider is not null)
            return;

        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();
        ScreenPermissionRegistry.Initialize(_serviceProvider.GetRequiredService<SystemModuleRegistry>());

        // Apply as soon as DI exists so Login/Main never flash light-then-dark.
        ApplyPersistedTheme();
    }

    /// <summary>
    /// Restores dark/light from user-preferences.json before any window paints.
    /// Safe to call multiple times (pre-DI and post-DI).
    /// </summary>
    private void ApplyPersistedTheme()
    {
        try
        {
            if (_serviceProvider is not null)
            {
                var prefs = _serviceProvider.GetRequiredService<IUserPreferencesService>();
                _serviceProvider.GetRequiredService<ThemeService>().ApplyFromPreferences();
                AppFontBootstrap.ApplyUiFont(prefs.Current.UiFontFamily);
                return;
            }

            // Pre-DI path (setup wizard / activation windows)
            var earlyPrefs = new UserPreferencesService();
            var theme = new ThemeService(earlyPrefs, _systemProfile);
            theme.ApplyFromPreferences();
            AppFontBootstrap.ApplyUiFont(earlyPrefs.Current.UiFontFamily);
        }
        catch (Exception ex)
        {
            LogException("ApplyPersistedTheme", ex);
        }
    }

    private static void LogException(string context, Exception ex)
    {
        try
        {
            var entry =
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}{Environment.NewLine}" +
                $"{ex}{Environment.NewLine}" +
                new string('-', 80) + Environment.NewLine;
            File.AppendAllText(LogFilePath, entry);
        }
        catch
        {
            // ignore logging failures
        }
    }

    private static void ShowFatalError(string title, Exception ex)
    {
        LogException(title, ex);

        var message =
            $"{title}:\n\n" +
            $"{ex.GetType().Name}: {ex.Message}\n\n" +
            (ex.InnerException is { } inner ? $"السبب الداخلي: {inner.Message}\n\n" : string.Empty) +
            $"تم حفظ التفاصيل في:\n{LogFilePath}";

        // Use native MessageBox – does not depend on any WPF resources/themes.
        System.Windows.MessageBox.Show(
            message,
            "قيد - خطأ",
            System.Windows.MessageBoxButton.OK,
            System.Windows.MessageBoxImage.Error);
    }

    private static DateTime _lastUnhandledDialogUtc = DateTime.MinValue;
    private static string? _lastUnhandledDialogMessage;

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogException("DispatcherUnhandledException", e.Exception);
        e.Handled = true;

        // Binding/layout storms (e.g. chart remeasure while opening a flyout) must not
        // show a modal dialog on every frame — that freezes the UI.
        var msg = e.Exception.Message ?? string.Empty;
        var now = DateTime.UtcNow;
        if (now - _lastUnhandledDialogUtc < TimeSpan.FromSeconds(3)
            && string.Equals(_lastUnhandledDialogMessage, msg, StringComparison.Ordinal))
            return;

        _lastUnhandledDialogUtc = now;
        _lastUnhandledDialogMessage = msg;

        try
        {
            BeautifulMessageDialog.ShowError(
                $"حدث خطأ غير متوقع:\n\n{e.Exception.Message}\n\n{e.Exception.InnerException?.Message}");
        }
        catch
        {
            ShowFatalError("حدث خطأ غير متوقع", e.Exception);
        }
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            ShowFatalError("حدث خطأ فادح", ex);
        }
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogException("UnobservedTaskException", e.Exception);
        e.SetObserved();
        Current?.Dispatcher.BeginInvoke(() =>
        {
            try
            {
                BeautifulMessageDialog.ShowWarning(
                    $"حدث خطأ في مهمة خلفية:\n\n{e.Exception.InnerException?.Message ?? e.Exception.Message}");
            }
            catch
            {
                ShowFatalError("حدث خطأ في مهمة خلفية", e.Exception);
            }
        });
    }

    private void ConfigureServices(IServiceCollection services)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppDomain.CurrentDomain.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
            .Build();

        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<ISystemProfileService>(_systemProfile);
        services.AddSingleton<IDesktopLicenseService>(_desktopLicense);
        services.AddSingleton<SystemModuleRegistry>();

        services.Configure<AppUpdateOptions>(configuration.GetSection(AppUpdateOptions.SectionName));
        services.AddHttpClient();
        services.AddSingleton<IAppUpdateService, AppUpdateService>();

        services.AddInfrastructure(configuration, _systemProfile);

        // Services
        var currentUserService = new CurrentUserService();
        services.AddSingleton<CurrentUserService>(currentUserService);
        services.AddSingleton<ICurrentUserService>(currentUserService);
        var branchContext = new AlMuhasib.Infrastructure.Services.BranchContext();
        services.AddSingleton(branchContext);
        services.AddSingleton<AlMuhasib.Core.Interfaces.IBranchContext>(branchContext);
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IInvestorRefreshService, InvestorRefreshService>();
        services.AddSingleton<IUserPreferencesService, UserPreferencesService>();
        services.AddSingleton<AppPageCatalog>();
        services.AddSingleton<InterfaceExperienceController>();
        services.AddSingleton<ISessionActivityService, SessionActivityService>();
        services.AddSingleton<IFeatureFlagService, FeatureFlagService>();
        services.AddSingleton<AlMuhasib.UI.Services.SharedFeatureSettingsPoller>();
        services.AddSingleton<ISoundService, SoundService>();
        services.AddSingleton<IToastNotificationService, ToastNotificationService>();
        services.AddSingleton<IDeveloperAccessService, DeveloperAccessService>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<IInvoiceDraftService, InvoiceDraftService>();
        services.AddSingleton<IInvoiceTemplateService, InvoiceTemplateService>();
        services.AddSingleton<IInvoiceQueueService, InvoiceQueueService>();
        services.AddSingleton<INotificationCenterService, NotificationCenterService>();
        services.AddSingleton<IRecentActivityService, RecentActivityService>();
        services.AddSingleton<IRecentExcelExportService, RecentExcelExportService>();
        services.AddSingleton<IFavoriteProductsService, FavoriteProductsService>();
        services.AddSingleton<IOfflineReminderService, OfflineReminderService>();
        services.AddSingleton<InternalChatNotifier>();
        services.AddSingleton<BackupSchedulerService>();
        services.AddSingleton<IVoiceRecognitionService, QaydVoiceRecognitionService>();
        services.AddSingleton<VoiceCommandCatalog>();
        services.AddSingleton<VoiceCommandMatcher>();
        services.AddSingleton<VoiceCommandExecutor>();

        // Export service (Shared project) — wrapped to track Excel paths for Open Recent
        services.AddSingleton<AlMuhasib.Shared.Services.ExcelExportService>();
        services.AddSingleton<IExportService>(sp => new TrackingExportService(
            sp.GetRequiredService<AlMuhasib.Shared.Services.ExcelExportService>(),
            sp.GetRequiredService<IRecentExcelExportService>(),
            sp.GetRequiredService<AlMuhasib.UI.Services.InvoiceDesign.InvoiceDesignLivePrintService>()));
        services.AddSingleton<WhatsAppApiClient>();
        services.AddSingleton<IWhatsAppShareService, WhatsAppShareService>();
        services.AddSingleton<IHelpSupportService, HelpSupportService>();
        services.AddSingleton<IPosFullscreenService, PosFullscreenService>();
        services.AddSingleton<IMonthlyBusinessStoryLauncher, MonthlyBusinessStoryLauncher>();
        services.AddSingleton<MonthlyBusinessStoryExportService>();
        services.AddSingleton<IModuleDocumentWindowService, ModuleDocumentWindowService>();
        services.AddSingleton<IOpeningInstallmentExcelService, AlMuhasib.Shared.Services.OpeningInstallmentExcelService>();
        services.AddSingleton<IOpeningStockExcelService, AlMuhasib.Shared.Services.OpeningStockExcelService>();
        services.AddSingleton<IGoldItemsExcelService, AlMuhasib.Shared.Services.Gold.GoldItemsExcelService>();
        services.AddSingleton<IOpeningCustomerBalanceExcelService, AlMuhasib.Shared.Services.OpeningCustomerBalanceExcelService>();
        services.AddSingleton<IOpeningSupplierBalanceExcelService, AlMuhasib.Shared.Services.OpeningSupplierBalanceExcelService>();
        services.AddSingleton<IPlatformDeductionExcelService, AlMuhasib.Shared.Services.PlatformDeductionExcelService>();
        services.AddSingleton<IBarcodeLabelService, AlMuhasib.Shared.Services.BarcodeLabelService>();

        // ViewModels
        services.AddTransient<LoginViewModel>();
        services.AddTransient<DashboardViewModel>();
        services.AddTransient<ProductsViewModel>();
        services.AddTransient<ProductFormViewModel>();
        services.AddTransient<BulkProductsEntryViewModel>();
        services.AddTransient<CategoriesViewModel>();
        services.AddTransient<BarcodePrintingViewModel>();
        services.AddTransient<PricingTypesViewModel>();
        services.AddTransient<PackagingTypesViewModel>();
        services.AddTransient<ProductPricingViewModel>();
        services.AddTransient<BulkProductPriceUpdateViewModel>();
        services.AddTransient<CustomersViewModel>();
        services.AddTransient<DocumentArchiveViewModel>();
        services.AddTransient<CustomerFollowUpsViewModel>();
        services.AddTransient<DriversViewModel>();
        services.AddTransient<EmployeesViewModel>();
        services.AddTransient<EmployeeStatementViewModel>();
        services.AddTransient<HrShiftsViewModel>();
        services.AddTransient<HrAttendanceViewModel>();
        services.AddTransient<HrLeavesViewModel>();
        services.AddTransient<HrAdjustmentsViewModel>();
        services.AddTransient<HrAdvanceSchedulesViewModel>();
        services.AddTransient<HrPayrollViewModel>();
        services.AddTransient<HrReportsViewModel>();
        services.AddTransient<SalesRepresentativesViewModel>();
        services.AddTransient<SalesRepCommissionRulesViewModel>();
        services.AddTransient<SalesRepTargetsViewModel>();
        services.AddTransient<SalesRepCollectionsViewModel>();
        services.AddTransient<SalesRepStatementViewModel>();
        services.AddTransient<SalesRepPerformanceReportViewModel>();
        services.AddTransient<SalesRepCustomersReportViewModel>();
        services.AddTransient<SuppliersViewModel>();
        services.AddTransient<PersonProfileViewModel>();
        services.AddTransient<UserActivityProfileViewModel>();
        services.AddTransient<LoyaltySettingsViewModel>();
        services.AddTransient<LoyaltyAccountsViewModel>();
        services.AddTransient<ProductOffersViewModel>();
        services.AddTransient<LoyaltyLedgerViewModel>();
        services.AddTransient<LoyaltySummaryReportViewModel>();
        services.AddTransient<LoyaltyTopCustomersReportViewModel>();
        services.AddTransient<PurchaseInvoiceViewModel>();
        services.AddTransient<SalesInvoiceViewModel>();
        services.AddTransient<MaintenanceViewModel>();
        services.AddTransient<MaintenanceReportViewModel>();
        services.AddTransient<PosQuickSaleViewModel>();
        services.AddTransient<BarcodePriceCheckViewModel>();
        services.AddTransient<InstallmentInvoiceViewModel>();
        services.AddTransient<InstallmentsViewModel>();
        services.AddTransient<OpeningInstallmentBalanceViewModel>();
        services.AddTransient<OpeningCustomerBalanceViewModel>();
        services.AddTransient<OpeningSupplierBalanceViewModel>();
        services.AddTransient<PlatformDeductionSettlementViewModel>();
        services.AddTransient<CashBankViewModel>();
        services.AddTransient<CurrencyExchangeViewModel>();
        services.AddTransient<WarehousesViewModel>();
        services.AddTransient<OpeningStockViewModel>();
        services.AddTransient<StockAdjustmentViewModel>();
        services.AddTransient<VouchersViewModel>();
        services.AddTransient<ExpenseViewModel>();
        services.AddTransient<OtherIncomeViewModel>();
        services.AddTransient<InvestorsViewModel>();
        services.AddTransient<OpeningInvestorsViewModel>();
        services.AddTransient<SalesReportViewModel>();
        services.AddTransient<PurchasesReportViewModel>();
        services.AddTransient<ProfitReportViewModel>();
        services.AddTransient<InstallmentsReportViewModel>();
        services.AddTransient<InstallmentDetailReportViewModel>();
        services.AddTransient<PaidInstallmentsReportViewModel>();
        services.AddTransient<UnpaidInstallmentsReportViewModel>();
        services.AddTransient<OverdueReportViewModel>();
        services.AddTransient<CustomerStatementViewModel>();
        services.AddTransient<SupplierStatementViewModel>();
        services.AddTransient<ExpensesReportViewModel>();
        services.AddTransient<IncomeExpenseReportViewModel>();
        services.AddTransient<WarehouseReportViewModel>();
        services.AddTransient<InvestorsReportViewModel>();
        services.AddTransient<CashFlowReportViewModel>();
        services.AddTransient<BalanceSheetViewModel>();
        services.AddTransient<TopProductsReportViewModel>();
        services.AddTransient<ProductAnalyticsReportViewModel>();
        services.AddTransient<ProductProfitMarginReportViewModel>();
        services.AddTransient<MaterialNetProfitReportViewModel>();
        services.AddTransient<LeastProfitMaterialsReportViewModel>();
        services.AddTransient<CustomerNetProfitReportViewModel>();
        services.AddTransient<LeastProfitCustomersReportViewModel>();
        services.AddTransient<InstallmentAgingReportViewModel>();
        services.AddTransient<CustomersOverviewReportViewModel>();
        services.AddTransient<SuppliersOverviewReportViewModel>();
        services.AddTransient<ProfitComparisonReportViewModel>();
        services.AddTransient<ProductMovementReportViewModel>();
        services.AddTransient<StockHealthReportViewModel>();
        services.AddTransient<MinimumQuantityReportViewModel>();
        services.AddTransient<ExpiryReportViewModel>();
        services.AddTransient<InventoryReplenishmentReportViewModel>();
        services.AddTransient<DeletedInvoicesReportViewModel>();
        services.AddTransient<DeletedVouchersReportViewModel>();
        services.AddTransient<DeletedProductsReportViewModel>();
        services.AddTransient<DeletedCustomersReportViewModel>();
        services.AddTransient<DeletedSuppliersReportViewModel>();
        services.AddTransient<DeletedExpensesReportViewModel>();
        services.AddTransient<InvoiceModificationsReportViewModel>();
        services.AddTransient<ProductModificationsReportViewModel>();
        services.AddTransient<InvestorProfitDistributionsReportViewModel>();
        services.AddTransient<CapitalMovementReportViewModel>();
        services.AddTransient<OpeningInstallmentBalancesReportViewModel>();
        services.AddTransient<CompanyFeeReportViewModel>();
        services.AddTransient<InstallmentScheduleReportViewModel>();
        services.AddTransient<SalesByPaymentMethodReportViewModel>();
        services.AddTransient<DailySalesReportViewModel>();
        services.AddTransient<DailyOperationsReportViewModel>();
        services.AddTransient<WorkSummaryReportViewModel>();
        services.AddTransient<SalesByWarehouseUserReportViewModel>();
        services.AddTransient<GrossProfitMarginReportViewModel>();
        services.AddTransient<OperatingProfitReportViewModel>();
        services.AddTransient<ReceivablesAgingReportViewModel>();
        services.AddTransient<PayablesAgingReportViewModel>();
        services.AddTransient<CustomerCollectionsReportViewModel>();
        services.AddTransient<OverdueCustomersReportViewModel>();
        services.AddTransient<SupplierPaymentsReportViewModel>();
        services.AddTransient<BankAccountStatementReportViewModel>();
        services.AddTransient<CashBoxMovementReportViewModel>();
        services.AddTransient<CashBalancesSummaryReportViewModel>();
        services.AddTransient<TransfersReportViewModel>();
        services.AddTransient<WarehouseTransfersReportViewModel>();
        services.AddTransient<InventoryValuationReportViewModel>();
        services.AddTransient<WarehouseProductProfitReportViewModel>();
        services.AddTransient<StockTakingReportViewModel>();
        services.AddTransient<DamageInvoicesReportViewModel>();
        services.AddTransient<PriceQuotesReportViewModel>();
        services.AddTransient<MonthlyBusinessStoryViewModel>();
        services.AddTransient<PackagingStockReportViewModel>();
        services.AddTransient<CogsReportViewModel>();
        services.AddTransient<FinancialPositionSummaryReportViewModel>();
        services.AddTransient<ExecutiveSummaryReportViewModel>();
        services.AddTransient<ProfitAndLossReportViewModel>();
        services.AddTransient<StatementOfFinancialPositionReportViewModel>();
        services.AddTransient<UsersViewModel>();
        services.AddTransient<InternalChatViewModel>();
        services.AddTransient<BranchesViewModel>();
        services.AddTransient<PermissionsViewModel>();
        services.AddTransient<AuditLogViewModel>();
        services.AddTransient<SetupWizardViewModel>();
        services.AddTransient<CapitalAdjustmentViewModel>();
        services.AddTransient<BackupRestoreViewModel>();
        services.AddTransient<CollectionDashboardViewModel>();
        services.AddTransient<BusinessFeaturesSettingsViewModel>();
        services.AddTransient<InterfaceExperienceSettingsViewModel>();
        services.AddTransient<DesktopWidgetsViewModel>();
        services.AddSingleton<DesktopWidgetCoordinator>();
        services.AddSingleton<QaidWidgetIpcServer>();
        services.AddTransient<ExchangeRatesViewModel>();
        services.AddTransient<CustomFieldSettingsViewModel>();
        services.AddTransient<MigrationWizardViewModel>();
        services.AddTransient<WarehouseTransferViewModel>();
        services.AddTransient<PrintLayoutSettingsViewModel>();
        services.AddSingleton<AlMuhasib.UI.Services.InvoiceDesign.IInvoiceDesignTemplateStore, AlMuhasib.UI.Services.InvoiceDesign.InvoiceDesignTemplateStore>();
        services.AddSingleton<AlMuhasib.UI.Services.InvoiceDesign.InvoiceDesignExportService>();
        services.AddSingleton<AlMuhasib.UI.Services.InvoiceDesign.InvoiceDesignLivePrintService>();
        services.AddSingleton<AlMuhasib.UI.Services.InvoiceDesign.IInvoiceDesignStudioService, AlMuhasib.UI.Services.InvoiceDesign.InvoiceDesignStudioService>();
        services.AddTransient<AlMuhasib.UI.ViewModels.InvoiceDesign.InvoiceTemplateDesignerViewModel>();
        services.AddTransient<AlMuhasib.UI.ViewModels.InvoiceDesign.InvoiceTemplateGalleryViewModel>();
        services.AddTransient<CloudSyncSettingsViewModel>();
        services.AddTransient<NetworkConnectionSettingsViewModel>();
        services.AddTransient<SystemUpdateViewModel>();
        services.AddTransient<DeveloperSystemSwitchViewModel>();
        services.AddTransient<HelpVideosViewModel>();

        services.AddTransient<CarDashboardViewModel>();
        services.AddTransient<CarContractFormViewModel>();
        services.AddTransient<CarContractsViewModel>();
        services.AddTransient<CarContractsReportViewModel>();

        services.AddTransient<RealEstateDashboardViewModel>();
        services.AddTransient<RealEstateContractFormViewModel>();
        services.AddTransient<RealEstateContractsViewModel>();
        services.AddTransient<RealEstateDebtsViewModel>();
        services.AddTransient<RealEstatePartiesViewModel>();
        services.AddTransient<RealEstateContractsReportViewModel>();
        services.AddTransient<RealEstateExpensesViewModel>();
        services.AddTransient<RealEstateProfitReportViewModel>();
        services.AddTransient<RealEstateClauseTemplatesViewModel>();

        services.AddTransient<CarTradeDashboardViewModel>();
        services.AddTransient<CarTradeFormViewModel>();
        services.AddTransient<CarTradeListViewModel>();
        services.AddTransient<CarTradeReportsViewModel>();
        services.AddTransient<CarTradePartyStatementViewModel>();

        services.AddTransient<HotelDashboardViewModel>();
        services.AddTransient<HotelReservationsViewModel>();
        services.AddTransient<HotelReservationsCalendarViewModel>();
        services.AddTransient<HotelReservationFormViewModel>();
        services.AddTransient<HotelCheckInOutViewModel>();
        services.AddTransient<HotelRoomsViewModel>();
        services.AddTransient<HotelRoomTypesViewModel>();
        services.AddTransient<HotelFloorsViewModel>();
        services.AddTransient<HotelGuestsViewModel>();
        services.AddTransient<HotelRatePlansViewModel>();
        services.AddTransient<HotelHousekeepingViewModel>();
        services.AddTransient<HotelCashViewModel>();
        services.AddTransient<HotelExpensesViewModel>();
        services.AddTransient<HotelReportsViewModel>();
        services.AddTransient<RestaurantPosViewModel>();
        services.AddTransient<RestaurantMenuViewModel>();
        services.AddTransient<RestaurantInventoryViewModel>();
        services.AddTransient<RestaurantTablesViewModel>();
        services.AddTransient<RestaurantReportsViewModel>();
        services.AddTransient<RestaurantKitchenViewModel>();
        services.AddTransient<HotelSetupWizardViewModel>();
        services.AddSingleton<ICarContractPrintService, CarContractPrintService>();
        services.AddSingleton<IShowroomSaleContractPrintService, ShowroomSaleContractPrintService>();
        services.AddSingleton<IRealEstateContractPrintService, RealEstateContractPrintService>();
        services.AddSingleton<ICarTradePrintService, CarTradePrintService>();
        services.AddSingleton<IHotelInvoicePrintService, HotelInvoicePrintService>();

        services.AddTransient<GoldSetupWizardViewModel>();
        services.AddTransient<GoldDashboardViewModel>();
        services.AddTransient<GoldMithqalPricesViewModel>();
        services.AddTransient<GoldFxRatesViewModel>();
        services.AddTransient<GoldItemsViewModel>();
        services.AddTransient<GoldStockViewModel>();
        services.AddTransient<GoldStockAdjustmentViewModel>();
        services.AddTransient<GoldWarehousesViewModel>();
        services.AddTransient<GoldWarehouseTransferViewModel>();
        services.AddTransient<GoldSaleInvoiceViewModel>();
        services.AddTransient<GoldSaleReturnViewModel>();
        services.AddTransient<GoldCreditSalesViewModel>();
        services.AddTransient<GoldCollectionViewModel>();
        services.AddTransient<GoldExchangeInvoiceViewModel>();
        services.AddTransient<GoldPurchaseInvoiceViewModel>();
        services.AddTransient<GoldSuppliersViewModel>();
        services.AddTransient<GoldSupplierStatementViewModel>();
        services.AddTransient<GoldSupplierPaymentViewModel>();
        services.AddTransient<GoldCustomersViewModel>();
        services.AddTransient<GoldCustomerStatementViewModel>();
        services.AddTransient<GoldOpeningStockViewModel>();
        services.AddTransient<GoldOpeningCustomerBalanceViewModel>();
        services.AddTransient<GoldOpeningSupplierBalanceViewModel>();
        services.AddTransient<GoldCashBoxesViewModel>();
        services.AddTransient<GoldVouchersViewModel>();
        services.AddTransient<GoldExpensesViewModel>();
        services.AddTransient<GoldExpenseTypesViewModel>();
        services.AddTransient<GoldCategoriesViewModel>();
        services.AddTransient<GoldNotificationsViewModel>();
        services.AddTransient<GoldSettingsViewModel>();
        services.AddTransient<GoldStockReportViewModel>();
        services.AddTransient<GoldSalesReportViewModel>();
        services.AddTransient<GoldCreditReportViewModel>();
        services.AddTransient<GoldAgingReportViewModel>();
        services.AddTransient<GoldKaratMovementReportViewModel>();
        services.AddTransient<GoldProfitabilityReportViewModel>();
        services.AddTransient<GoldAuditReportViewModel>();
        services.AddTransient<GoldPurchasesReportViewModel>();
        services.AddTransient<GoldCashBoxMovementReportViewModel>();
        services.AddTransient<GoldUserPerformanceReportViewModel>();
        services.AddTransient<GoldDeletedInvoicesReportViewModel>();
        services.AddTransient<GoldExchangeReportViewModel>();
        services.AddTransient<GoldSaleReturnsReportViewModel>();

        services.AddTransient<CustomsDashboardViewModel>();
        services.AddTransient<CustomsCustomersViewModel>();
        services.AddTransient<CustomsCustomerFileViewModel>();
        services.AddTransient<CustomsInvoiceListViewModel>();
        services.AddTransient<CustomsInvoiceFormViewModel>();
        services.AddTransient<CustomsReceiptListViewModel>();
        services.AddTransient<CustomsReceiptFormViewModel>();
        services.AddTransient<CustomsStatementViewModel>();
        services.AddTransient<CustomsDailyReportViewModel>();
        services.AddTransient<CustomsMonthlyReportViewModel>();
        services.AddTransient<CustomsCustomerReportViewModel>();
        services.AddTransient<CustomsInvoiceReportViewModel>();
        services.AddTransient<CustomsVehiclesReportViewModel>();
        services.AddTransient<CustomsDebtsReportViewModel>();
        services.AddTransient<CustomsProfitReportViewModel>();

        services.AddSingleton<MainWindowViewModel>();

        services.AddSingleton<ConversationContextService>();
        services.AddSingleton<IAssistantAccessGuard, AssistantAccessGuard>();
        services.AddSingleton<IQaidIntelligenceEngine, QaidIntelligenceEngine>();
        services.AddSingleton<AssistantHistoryStore>();
        services.AddSingleton<IAssistantService, QaidAssistantService>();
        services.AddSingleton<AiChatViewModel>();
        services.AddSingleton<AiChatWindow>();

        // Views
        services.AddTransient<LoginWindow>();
        services.AddTransient<MainWindow>();
        services.AddTransient<HelpVideosWindow>();
        services.AddTransient<PosFullscreenWindow>();
        services.AddTransient<MonthlyBusinessStoryWindow>();
        services.AddTransient<ModuleDocumentWindow>();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        SplashWindow? splash = null;

        try
        {
            base.OnStartup(e);

            _pendingOpenScreen = WindowsExplorerNewLaunch.ParseScreen(e.Args);
            WindowsExplorerNewLaunch.TryDeletePlaceholderFiles(e.Args);
            if (!string.IsNullOrWhiteSpace(_pendingOpenScreen)
                && await Qaid.Widgets.Ipc.QaidScreenIpc.TryHandoffToRunningAppAsync(_pendingOpenScreen))
            {
                Shutdown();
                return;
            }

            // Register bundled Cairo Arabic font (in-process + per-user) before any window paints.
            AppFontBootstrap.Apply();

            // Apply saved dark/light immediately after WPF resources exist,
            // before splash / login / main window (avoids light-mode flash).
            ApplyPersistedTheme();

            if (_systemProfile.IsFirstRun)
            {
                var wizard = new SetupWizardHostWindow();
                if (wizard.ShowDialog() != true || wizard.SelectedSystem is null)
                {
                    Shutdown();
                    return;
                }

                _systemProfile.SaveSelection(
                    wizard.SelectedSystem.Value,
                    wizard.SelectedDeploymentMode,
                    wizard.BranchDisplayName,
                    wizard.IsDuhokBranchActivated);

                if (wizard.IsDuhokBranchActivated)
                    DesktopShortcutBranding.ApplyExpressShortcutsIfNeeded(isDuhokBranch: true);

                // New installs only: start the desktop trial after first successful setup.
                _desktopLicense.StartTrial();
            }
            else
            {
                // Existing configured installs without a license file become Grandfathered (lifetime).
                _desktopLicense.EnsureInitialized(profileIsConfigured: true);
            }

            // Apply product branding (Qayd vs Express) before Splash/Login/Main open.
            ProductBranding.Apply(_systemProfile.Current.IsDuhokBranch);

            // Add قيد actions to the Windows Explorer New menu for accounting installs.
            WindowsExplorerNewMenu.ApplyForCurrentUser(
                _systemProfile.ActiveSystem == ApplicationSystemType.Accounting);

            var licenseStatus = _desktopLicense.GetStatus();
            if (!licenseStatus.IsUsable)
            {
                var activation = new DesktopActivationWindow(_desktopLicense, licenseStatus, allowDismissWhileValid: false);
                if (activation.ShowDialog() != true || !_desktopLicense.IsUsable)
                {
                    Shutdown();
                    return;
                }
            }

            EnsureServiceProvider();

            PrintPreferences.Load();

            // Re-apply via DI singleton (same prefs file) before splash paints.
            ApplyPersistedTheme();

            splash = new SplashWindow();
            splash.Show();
            splash.SetProgress(0.08);

            var minimumDisplay = Task.Delay(TimeSpan.FromMilliseconds(2600));
            Exception? startupError = null;

            var loadTask = RunStartupLoadAsync(splash, ex => startupError = ex);

            await Task.WhenAll(minimumDisplay, loadTask);

            if (startupError is UpdateShutdownException)
            {
                if (splash is not null)
                {
                    try { await splash.CloseAnimatedAsync(); } catch { /* ignore */ }
                }
                Shutdown();
                return;
            }

            if (startupError is not null)
            {
                await splash.CloseAnimatedAsync();
                ShowFatalError("خطأ في الاتصال بقاعدة البيانات", startupError);
                Shutdown();
                return;
            }

            splash.SetProgress(1);
            await splash.CloseAnimatedAsync();
            splash = null;

            await ShowLoginAndMainWindowAsync();
        }
        catch (Exception ex)
        {
            if (splash is not null)
            {
                try { splash.Close(); } catch { /* ignore */ }
            }

            ShowFatalError("فشل بدء تشغيل التطبيق", ex);
            Shutdown();
        }
    }

    private async Task RunStartupLoadAsync(SplashWindow splash, Action<Exception> onError)
    {
        try
        {
            splash.SetStatus("جاري التحقق من التحديثات...");
            splash.SetProgress(0.12);
            await Task.Yield();

            var updateApplied = await AppUpdateCoordinator.TryStartupUpdateAsync(
                _serviceProvider,
                splash.SetStatus);
            if (updateApplied)
            {
                onError(new UpdateShutdownException());
                return;
            }

            splash.SetStatus("جاري تهيئة الواجهة...");
            splash.SetProgress(0.2);
            await Task.Yield();

            try
            {
                // Theme must already be applied; keep chart hooks in sync with current palette.
                ApplyPersistedTheme();
                ChartThemeConfig.Apply();
                ChartThemeHooks.Initialize();
            }
            catch (Exception ex)
            {
                LogException("ChartTheme", ex);
            }

            splash.SetStatus("جاري الاتصال بقاعدة البيانات...");
            splash.SetProgress(0.45);

            var isBranchClient = _systemProfile.IsBranchClient;
            var configuration = _serviceProvider!.GetRequiredService<IConfiguration>();
            var defaultConnection = configuration.GetConnectionString("DefaultConnection");

            await Task.Run(async () =>
            {
                if (isBranchClient)
                {
                    var networkService = new AlMuhasib.Infrastructure.Services.NetworkConnectionService();
                    var test = await networkService.TestCurrentConnectionAsync();
                    if (!test.Success)
                        throw new InvalidOperationException(test.Message);
                }
                else if (LocalDbInstanceBootstrapper.UsesLocalDb(defaultConnection))
                {
                    // Fresh LocalDB installs often need an explicit create/start before first connect.
                    // Skipped entirely for Express / full SQL customers.
                    splash.SetStatus("جاري تجهيز SQL LocalDB...");
                    var bootstrap = LocalDbInstanceBootstrapper.EnsureRunning(defaultConnection);
                    if (!bootstrap.Success && !bootstrap.WasSkipped)
                    {
                        throw new InvalidOperationException(
                            bootstrap.Message
                            ?? "تعذر تجهيز SQL LocalDB. أعد تشغيل الجهاز ثم حاول مرة أخرى.");
                    }

                    // Ensure data folder exists before AttachDbFilename connections.
                    LocalDatabasePathResolver.EnsureDataDirectory();
                }

                using var scope = _serviceProvider.CreateScope();
                var migrationService = scope.ServiceProvider.GetRequiredService<IDatabaseMigrationService>();

                if (!isBranchClient)
                {
                    async Task ApplyMigrationsWithStatusAsync()
                    {
                        var pendingMigrations = await migrationService.GetPendingMigrationsAsync();
                        if (pendingMigrations.Count > 0)
                        {
                            splash.SetStatus(
                                pendingMigrations.Count == 1
                                    ? "جاري تطبيق تحديث قاعدة البيانات..."
                                    : $"جاري تطبيق {pendingMigrations.Count} تحديثات على قاعدة البيانات...");
                            splash.SetProgress(0.52);
                        }

                        var applied = await migrationService.ApplyPendingMigrationsAsync();
                        if (applied.Count > 0)
                        {
                            System.Diagnostics.Debug.WriteLine(
                                $"[Startup] Applied migrations: {string.Join(", ", applied)}");
                        }
                    }

                    try
                    {
                        await ApplyMigrationsWithStatusAsync();
                    }
                    catch (Exception) when (LocalDbInstanceBootstrapper.UsesLocalDb(defaultConnection))
                    {
                        // One recovery pass for brand-new LocalDB after installer (instance race).
                        var retryBootstrap = LocalDbInstanceBootstrapper.EnsureRunning(defaultConnection);
                        await Task.Delay(1200);
                        try
                        {
                            await ApplyMigrationsWithStatusAsync();
                        }
                        catch (Exception retryEx)
                        {
                            var bootstrapHint = retryBootstrap.Success
                                ? string.Empty
                                : $"\nتفاصيل LocalDB: {retryBootstrap.Message}";
                            throw new InvalidOperationException(
                                $"تعذر الاتصال بقاعدة البيانات عبر LocalDB.\n{retryEx.Message}{bootstrapHint}\n\n" +
                                "أعد تشغيل الجهاز، أو أعد تثبيت قيد (سيصلح LocalDB التالف)، أو اختر سيرفر SQL من معالج الإعداد.",
                                retryEx);
                        }
                    }

                    splash.SetStatus("جاري تهيئة الحسابات والإعدادات...");
                    splash.SetProgress(0.62);

                    // Multi-branch: bind MAIN before any seed writes (print branding, settings…).
                    await BindStartupBranchContextAsync(scope.ServiceProvider);

                    var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();
                    await authService.EnsureAdminAccountAsync();

                    if (_systemProfile.ActiveSystem == ApplicationSystemType.GoldShop)
                    {
                        splash.SetStatus("جاري تحديث قاعدة بيانات الذهب...");
                        splash.SetProgress(0.58);
                        var goldSettings = scope.ServiceProvider.GetRequiredService<IGoldSettingsService>();
                        await goldSettings.EnsureDefaultsAsync();
                    }
                }
                else
                {
                    splash.SetStatus("تم التحقق من الاتصال بالحاسبة الرئيسية...");
                    splash.SetProgress(0.62);

                    if (_systemProfile.ActiveSystem == ApplicationSystemType.Accounting)
                    {
                        splash.SetStatus("جاري التحقق من قاعدة البيانات...");
                        var branchFactory = scope.ServiceProvider.GetRequiredService<
                            Microsoft.EntityFrameworkCore.IDbContextFactory<
                                AlMuhasib.Infrastructure.Data.AppDbContext>>();
                        await using var branchDb = await branchFactory.CreateDbContextAsync();
                        if (!await AlMuhasib.Infrastructure.Services.AccountingSchemaRepair
                                .IsVoucherSchemaReadyAsync(branchDb))
                        {
                            throw new InvalidOperationException(
                                AlMuhasib.Infrastructure.Services.AccountingSchemaRepair.BranchSchemaOutdatedMessage);
                        }

                        await BindStartupBranchContextAsync(scope.ServiceProvider);
                    }
                    else if (_systemProfile.ActiveSystem == ApplicationSystemType.CarContracts)
                    {
                        splash.SetStatus("جاري التحقق من قاعدة بيانات عقود السيارات...");
                        var branchFactory = scope.ServiceProvider.GetRequiredService<
                            Microsoft.EntityFrameworkCore.IDbContextFactory<
                                AlMuhasib.Infrastructure.Data.Car.CarDbContext>>();
                        await using var branchDb = await branchFactory.CreateDbContextAsync();
                        if (!await AlMuhasib.Infrastructure.Services.CarSchemaRepair
                                .IsSchemaReadyAsync(branchDb))
                        {
                            throw new InvalidOperationException(
                                AlMuhasib.Infrastructure.Services.CarSchemaRepair.BranchSchemaOutdatedMessage);
                        }
                    }
                }

                try
                {
                    var brandingService = scope.ServiceProvider.GetRequiredService<IPrintBrandingService>();
                    await brandingService.RefreshProviderAsync();
                }
                catch (Exception brandingEx)
                {
                    // Non-fatal: login must still work if branding seed fails.
                    LogException("PrintBrandingStartup", brandingEx);
                }

                try
                {
                    // إعدادات الميزات المشتركة: قاعدة البيانات هي المصدر؛ الملف المحلي seed لمرة واحدة فقط.
                    var prefs = scope.ServiceProvider.GetRequiredService<IUserPreferencesService>();
                    var sharedFeatures = scope.ServiceProvider.GetRequiredService<ISharedFeatureSettingsService>();
                    var seed = SharedFeatureSettingsPayload.FromLocal(
                        prefs.Current.FeatureFlags,
                        prefs.Current.PosMinInstallmentAmount,
                        prefs.Current.Reminders.InstallmentRemindersEnabled,
                        prefs.Current.WhatsAppApi);
                    await sharedFeatures.EnsureLoadedAsync(seed);

                    // حدّث المرآة المحلية من القاعدة بعد التحميل
                    var loaded = sharedFeatures.Current;
                    prefs.Update(p =>
                    {
                        p.FeatureFlags = loaded.Flags;
                        p.PosMinInstallmentAmount = loaded.PosMinInstallmentAmount;
                        p.Reminders.InstallmentRemindersEnabled = loaded.InstallmentRemindersEnabled;
                        p.WhatsAppApi = loaded.WhatsAppApi;
                    });
                    scope.ServiceProvider.GetRequiredService<IFeatureFlagService>().NotifyFlagsChanged();
                    scope.ServiceProvider.GetRequiredService<SharedFeatureSettingsPoller>().Start();
                }
                catch (Exception sharedEx)
                {
                    LogException("SharedFeatureSettingsStartup", sharedEx);
                }
                finally
                {
                    // Do not leave a system branch attached before the login flow.
                    scope.ServiceProvider.GetService<IBranchContext>()?.Clear();
                }
            });

            splash.SetStatus("جاري إعداد النظام...");
            splash.SetProgress(0.85);
            await Task.Delay(200);

            splash.SetStatus("اكتمل التحميل");
            splash.SetProgress(0.95);
        }
        catch (Exception ex)
        {
            onError(ex);
        }
    }

    private sealed class UpdateShutdownException : Exception;

    /// <summary>
    /// After migrations, bind the MAIN branch so seed writes (print branding, settings)
    /// satisfy AppDbContext branch write guards before the user logs in.
    /// </summary>
    private static async Task BindStartupBranchContextAsync(IServiceProvider sp)
    {
        var branchService = sp.GetService<IBranchService>();
        var branchContext = sp.GetService<IBranchContext>();
        if (branchService is null || branchContext is null)
            return;

        if (branchContext.HasWriteBranchContext)
            return;

        try
        {
            var main = await branchService.GetMainBranchAsync();
            // Seed/startup writes (print branding, settings…) need an allowed write branch
            // before any user session exists — otherwise ApplyBranchWriteGuards rejects.
            branchContext.SetAllowedBranches([main.Id], canViewAll: true, canManageAll: true);
            branchContext.SetCurrentBranch(main.Id, main.Name, main.Code);
        }
        catch (Exception ex)
        {
            LogException("BindStartupBranchContext", ex);
        }
    }

    /// <summary>
    /// Shows the login dialog. On success, creates and shows the main window
    /// with the dashboard (or setup wizard) and subscribes to logout so the
    /// cycle can restart.
    /// </summary>
    private async Task ShowLoginAndMainWindowAsync()
    {
        // Ensure dark preference is active before Login / Main paint.
        ApplyPersistedTheme();

        // Show login window
        var loginWindow = _serviceProvider!.GetRequiredService<LoginWindow>();
        var result = loginWindow.ShowDialog();

        if (result != true)
        {
            Shutdown();
            return;
        }

        // ── Post-login: create and show main window FIRST ───────
        MainWindow mainWindow;
        try
        {
            mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(
                $"خطأ في إنشاء النافذة الرئيسية:\n\n{ex.InnerException?.Message ?? ex.Message}");
            Shutdown();
            return;
        }

        // Set and show main window immediately so the user sees something
        var mainVm = _serviceProvider.GetRequiredService<MainWindowViewModel>();
        mainVm.PrepareInterfaceChooserIfNeeded();
        MainWindow = mainWindow;
        mainWindow.WindowState = WindowState.Maximized;
        mainWindow.Closed += OnMainWindowClosed;
        mainWindow.Show();

        // Now safely load permissions, check setup, and navigate
        var currentUser = _serviceProvider.GetRequiredService<CurrentUserService>();
        mainVm.LoggedInUsername = currentUser.Username;
        mainVm.RefreshLoggedInUserRoleLabel();
        mainVm.RefreshCurrentBranchDisplay();

        try
        {
            if (currentUser.UserId is int uid)
            {
                using var logScope = _serviceProvider.CreateScope();
                var loginLog = logScope.ServiceProvider.GetRequiredService<IUserLoginLogService>();
                await loginLog.LogLoginAsync(uid, currentUser.Username);
            }
        }
        catch { /* ignore login log failures */ }

        // Unsubscribe first to avoid duplicate handlers on re-login
        mainVm.LogoutRequested -= OnLogoutRequested;
        mainVm.LogoutRequested += OnLogoutRequested;

        // Restart the clock (stopped during logout, only started once in constructor)
        mainVm.RestartSession();

        try
        {
            await mainVm.ApplyPermissionsAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Startup] ApplyPermissions error: {ex}");
            BeautifulMessageDialog.ShowWarning(
                $"خطأ في تحميل الصلاحيات:\n\n{ex.InnerException?.Message ?? ex.Message}");
        }

        try
        {
            mainVm.CloseAllTabs();

            // Check if initial setup is needed
            bool needsSetup = false;
            try
            {
                if (!_systemProfile.IsBranchClient && _systemProfile.ActiveSystem == ApplicationSystemType.Accounting)
                {
                    using var scope = _serviceProvider!.CreateScope();
                    var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                    needsSetup = currentUser.IsAdmin && !await uow.CapitalEntries.AnyAsync();
                }
                else if (!_systemProfile.IsBranchClient && _systemProfile.ActiveSystem == ApplicationSystemType.HotelManagement)
                {
                    using var scope = _serviceProvider!.CreateScope();
                    var hotelSettings = scope.ServiceProvider.GetRequiredService<IHotelSettingsService>();
                    needsSetup = currentUser.IsAdmin && !await hotelSettings.IsConfiguredAsync();
                }
                else if (!_systemProfile.IsBranchClient && _systemProfile.ActiveSystem == ApplicationSystemType.GoldShop)
                {
                    using var scope = _serviceProvider!.CreateScope();
                    var goldSettings = scope.ServiceProvider.GetRequiredService<IGoldSettingsService>();
                    needsSetup = currentUser.IsAdmin && !await goldSettings.IsConfiguredAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Startup] Setup check error: {ex}");
            }

            if (needsSetup && _systemProfile.ActiveSystem == ApplicationSystemType.Accounting)
            {
                await mainVm.OpenTabAsync(typeof(SetupWizardViewModel), "إعداد النظام", PackIconKind.CogOutline, activateIfExists: false);
                if (mainVm.CurrentViewModel is SetupWizardViewModel wizardVm)
                {
                    wizardVm.SetupCompleted += async () =>
                    {
                        mainVm.CloseAllTabs();
                        await mainVm.OpenInitialSessionTabsAsync();
                        mainVm.TryStartFeatureTour();
                        _ = mainVm.InitializeNotificationCenterAsync();
                        _ = mainVm.InitializePersonalWorkspaceAsync();
                    };
                }
            }
            else if (needsSetup && _systemProfile.ActiveSystem == ApplicationSystemType.HotelManagement)
            {
                await mainVm.OpenTabAsync(typeof(HotelSetupWizardViewModel), "إعداد الفندق", PackIconKind.Hotel, activateIfExists: false);
                if (mainVm.CurrentViewModel is not HotelSetupWizardViewModel)
                {
                    await mainVm.OpenInitialSessionTabsAsync();
                }
                else if (mainVm.CurrentViewModel is HotelSetupWizardViewModel hotelWizardVm)
                {
                    hotelWizardVm.SetupCompleted += async () =>
                    {
                        mainVm.CloseAllTabs();
                        await mainVm.OpenInitialSessionTabsAsync();
                        mainVm.TryStartFeatureTour();
                        _ = mainVm.InitializeNotificationCenterAsync();
                        _ = mainVm.InitializePersonalWorkspaceAsync();
                    };
                }
            }
            else if (needsSetup && _systemProfile.ActiveSystem == ApplicationSystemType.GoldShop)
            {
                await mainVm.OpenTabAsync(typeof(GoldSetupWizardViewModel), "إعداد نظام الذهب", PackIconKind.Gold, activateIfExists: false);
                if (mainVm.CurrentViewModel is not GoldSetupWizardViewModel)
                {
                    await mainVm.OpenInitialSessionTabsAsync();
                }
                else if (mainVm.CurrentViewModel is GoldSetupWizardViewModel goldWizardVm)
                {
                    goldWizardVm.SetupCompleted += async () =>
                    {
                        mainVm.CloseAllTabs();
                        await mainVm.OpenInitialSessionTabsAsync();
                        mainVm.TryStartFeatureTour();
                        _ = mainVm.InitializeNotificationCenterAsync();
                        _ = mainVm.InitializePersonalWorkspaceAsync();
                    };
                }
            }
            else
            {
                await mainVm.OpenInitialSessionTabsAsync();
                mainVm.TryStartFeatureTour();
            }

            _serviceProvider.GetRequiredService<BackupSchedulerService>().Start();

            if (_systemProfile.IsMainServer)
            {
                try
                {
                    var hosting = _serviceProvider.GetRequiredService<IMainServerHostingService>();
                    await hosting.StartDiscoveryResponderAsync(
                        _systemProfile.ActiveSystem,
                        _systemProfile.ActiveDatabaseName);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Startup] Discovery responder error: {ex}");
                }
            }

            _ = mainVm.InitializeNotificationCenterAsync();
            _ = mainVm.InitializePersonalWorkspaceAsync();

            try
            {
                var ipc = _serviceProvider!.GetRequiredService<QaidWidgetIpcServer>();
                ipc.Start();
                if (!string.IsNullOrWhiteSpace(_pendingOpenScreen))
                {
                    await ipc.OpenScreenAsync(_pendingOpenScreen);
                    _pendingOpenScreen = null;
                }
            }
            catch (Exception ipcEx)
            {
                System.Diagnostics.Debug.WriteLine($"[Startup] Screen IPC error: {ipcEx}");
            }

            if (_systemProfile.ActiveSystem == ApplicationSystemType.Accounting)
            {
                try
                {
                    var widgets = _serviceProvider!.GetRequiredService<DesktopWidgetCoordinator>();
                    widgets.PersistSession();
                    var layout = widgets.LoadCurrentLayout();
                    if (layout.Settings.Enabled && layout.Widgets.Any(w => w.Enabled && !w.Hidden))
                        Qaid.Widgets.Hosting.WidgetHostProcess.TryStart();
                }
                catch (Exception widgetEx)
                {
                    System.Diagnostics.Debug.WriteLine($"[Startup] Desktop widgets error: {widgetEx}");
                }

                _ = TryAutoShowMonthlyStoryAsync();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Startup] Navigation error: {ex}");
            BeautifulMessageDialog.ShowWarning(
                $"خطأ في التنقل إلى لوحة التحكم:\n\n{ex.InnerException?.Message ?? ex.Message}");

            try
            {
                await mainVm.OpenInitialSessionTabsAsync();
                _ = mainVm.InitializeNotificationCenterAsync();
                _ = mainVm.InitializePersonalWorkspaceAsync();
                var ipc = _serviceProvider!.GetRequiredService<QaidWidgetIpcServer>();
                ipc.Start();
                if (!string.IsNullOrWhiteSpace(_pendingOpenScreen))
                {
                    await ipc.OpenScreenAsync(_pendingOpenScreen);
                    _pendingOpenScreen = null;
                }
            }
            catch { }
        }
    }

    /// <summary>عرض قصة الشهر السابق تلقائياً (إن فُعّلت وللمخوَّل فقط) — لا تعطّل الإقلاع أبداً.</summary>
    private async Task TryAutoShowMonthlyStoryAsync()
    {
        try
        {
            // نمنح الواجهة والإعدادات المشتركة لحظة للاستقرار قبل عرض نافذة بملء الشاشة.
            await Task.Delay(1500);
            if (_serviceProvider is null || MainWindow is null || _isLoggingOut)
                return;

            var launcher = _serviceProvider.GetRequiredService<IMonthlyBusinessStoryLauncher>();
            await Dispatcher.InvokeAsync(() => launcher.TryAutoShowAfterLoginAsync()).Task.Unwrap();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Startup] Monthly story auto-show error: {ex}");
        }
    }

    private async void OnLogoutRequested()
    {
        _isLoggingOut = true;
        _serviceProvider.GetRequiredService<AlMuhasib.Core.Interfaces.IBranchContext>().Clear();

        // Mark exit confirmed so close dialog doesn't appear during logout
        var mainVm = _serviceProvider.GetRequiredService<MainWindowViewModel>();
        mainVm.IsExitConfirmed = true;

        // Close current main window
        MainWindow?.Close();
        MainWindow = null;

        _isLoggingOut = false;
        mainVm.IsExitConfirmed = false;

        // Restart the login → dashboard cycle
        await ShowLoginAndMainWindowAsync();
    }

    private void OnMainWindowClosed(object? sender, EventArgs e)
    {
        if (sender is Window w)
            w.Closed -= OnMainWindowClosed;

        // If not logging out, the user closed the window normally → exit app
        if (!_isLoggingOut)
            Shutdown();
    }

    /// <summary>
    /// يوقف الخدمات الخلفية قبل إغلاق العملية حتى لا تبقى في Task Manager.
    /// </summary>
    internal void PrepareForShutdown()
    {
        if (_serviceProvider is null)
            return;

        TryStop(() => _serviceProvider.GetService<IOfflineReminderService>()?.Stop());
        TryStop(() => _serviceProvider.GetService<BackupSchedulerService>()?.Stop());
        TryStop(() => _serviceProvider.GetService<IPosFullscreenService>()?.Close());
        TryStop(() => _serviceProvider.GetService<IMonthlyBusinessStoryLauncher>()?.Close());
        TryStop(() => _serviceProvider.GetService<IModuleDocumentWindowService>()?.ForceCloseAll());
        TryStop(() => _serviceProvider.GetService<AlMuhasib.UI.Services.InvoiceDesign.IInvoiceDesignStudioService>()?.ForceClose());
        TryStop(() => (_serviceProvider.GetService<SharedFeatureSettingsPoller>() as IDisposable)?.Dispose());
        TryStop(() => _serviceProvider.GetService<InternalChatNotifier>()?.Stop());
        TryStop(() => TabWindowManager.Instance.ForceCloseAllDetached());
        TryStop(() => _serviceProvider.GetService<IVoiceRecognitionService>()?.StopListening());
        TryStop(() => _serviceProvider.GetService<QaidWidgetIpcServer>()?.Dispose());
        TryStop(() => _serviceProvider.GetService<ISyncService>()?.StopAutoSync());
        TryStop(() => (_serviceProvider.GetService<IGoldScaleService>() as IDisposable)?.Dispose());
        TryStop(() => (_serviceProvider.GetService<ISoundService>() as IDisposable)?.Dispose());

        try
        {
            var hosting = _serviceProvider.GetService<IMainServerHostingService>();
            hosting?.StopDiscoveryResponderAsync().Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // ignore discovery stop failures during exit
        }
    }

    private static void TryStop(Action action)
    {
        try { action(); }
        catch { /* ignore during shutdown */ }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_isShuttingDown)
        {
            base.OnExit(e);
            return;
        }

        _isShuttingDown = true;

        try
        {
            PrepareForShutdown();

            // Prefer DisposeAsync: MainServerHostingService (and similar) only implement IAsyncDisposable.
            if (_serviceProvider is IAsyncDisposable asyncDisposable)
            {
                var disposeTask = asyncDisposable.DisposeAsync().AsTask();
                if (!disposeTask.Wait(TimeSpan.FromSeconds(5)))
                    System.Diagnostics.Debug.WriteLine("[Exit] ServiceProvider dispose timed out.");
            }
            else
            {
                _serviceProvider?.Dispose();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Exit] Cleanup error: {ex}");
        }
        finally
        {
            _serviceProvider = null;
            try { base.OnExit(e); } catch { /* ignore */ }

            // ضمان خروج العملية بالكامل من Task Manager بعد إغلاق الواجهة
            Environment.Exit(e.ApplicationExitCode);
        }
    }
}
