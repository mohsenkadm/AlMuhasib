using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Interfaces.Services.Customs;
using AlMuhasib.Core.Interfaces.Services.Gold;
using AlMuhasib.Core.Interfaces.Services.Hotel;
using AlMuhasib.Infrastructure.Data;
using AlMuhasib.Infrastructure.Data.Car;
using AlMuhasib.Infrastructure.Data.CarTrade;
using AlMuhasib.Infrastructure.Data.Customs;
using AlMuhasib.Infrastructure.Data.Gold;
using AlMuhasib.Infrastructure.Data.Hotel;
using AlMuhasib.Infrastructure.Data.RealEstate;
using AlMuhasib.Infrastructure.Repositories;
using AlMuhasib.Infrastructure.Services;
using AlMuhasib.Infrastructure.Services.Car;
using AlMuhasib.Infrastructure.Services.CarTrade;
using AlMuhasib.Infrastructure.Services.Customs;
using AlMuhasib.Infrastructure.Services.Gold;
using AlMuhasib.Infrastructure.Services.Hotel;
using AlMuhasib.Infrastructure.Services.Hotel.Restaurant;
using AlMuhasib.Infrastructure.Services.RealEstate;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AlMuhasib.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        ISystemProfileService systemProfile)
    {
        var networkConnectionService = new NetworkConnectionService();
        services.AddSingleton<INetworkConnectionService>(networkConnectionService);
        services.AddSingleton<IMainServerHostingService, MainServerHostingService>();
        services.AddSingleton<ISqlServerInstanceDiscoveryService, SqlServerInstanceDiscoveryService>();
        services.AddSingleton<IAppSettingsConnectionStore, AppSettingsConnectionStore>();

        var connectionString = SystemConnectionStrings.Build(configuration, systemProfile, networkConnectionService);
        var isBranchClient = systemProfile.IsBranchClient;

        switch (systemProfile.ActiveSystem)
        {
            case ApplicationSystemType.CarContracts:
                RegisterCarInfrastructure(services, connectionString, isBranchClient);
                break;
            case ApplicationSystemType.HotelManagement:
                RegisterHotelInfrastructure(services, connectionString, isBranchClient);
                break;
            case ApplicationSystemType.CarTrading:
                RegisterCarTradeInfrastructure(services, connectionString, isBranchClient);
                break;
            case ApplicationSystemType.RealEstateContracts:
                RegisterRealEstateInfrastructure(services, connectionString, isBranchClient);
                break;
            case ApplicationSystemType.GoldShop:
                RegisterGoldShopInfrastructure(services, connectionString, isBranchClient);
                break;
            case ApplicationSystemType.CustomsClearance:
                RegisterCustomsInfrastructure(services, connectionString, isBranchClient);
                break;
            default:
                RegisterAccountingInfrastructure(services, connectionString, isBranchClient);
                break;
        }

        services.AddSingleton<IBackupService, BackupService>();
        return services;
    }

    private static void RegisterAccountingInfrastructure(IServiceCollection services, string connectionString, bool isBranchClient)
    {
        services.TryAddSingleton<IBranchContext, BranchContext>();

        services.AddDbContextFactory<AppDbContext>(options =>
        {
            options.UseSqlServer(
                connectionString,
                b => b.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName));
            options.ConfigureWarnings(w =>
                w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
        });

        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IBranchService, BranchService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IPricingTypeService, PricingTypeService>();
        services.AddScoped<IPackagingTypeService, PackagingTypeService>();
        services.AddScoped<IProductPriceService, ProductPriceService>();
        services.AddScoped<IBusinessSettingsService, BusinessSettingsService>();
        services.AddSingleton<ISharedFeatureSettingsService, SharedFeatureSettingsService>();
        services.AddScoped<IExchangeRateService, ExchangeRateService>();
        services.AddScoped<IAccountingPeriodLockService, AccountingPeriodLockService>();
        services.AddScoped<ICustomFieldSettingsService, CustomFieldSettingsService>();
        services.AddScoped<LoyaltyService>();
        services.AddScoped<ILoyaltyService>(sp => sp.GetRequiredService<LoyaltyService>());
        services.AddScoped<IProductOfferService, ProductOfferService>();
        services.AddScoped<SalesRepService>();
        services.AddScoped<ISalesRepService>(sp => sp.GetRequiredService<SalesRepService>());
        services.AddScoped<IInvoiceService, InvoiceService>();
        services.AddScoped<IDocumentArchiveService, DocumentArchiveService>();
        services.AddScoped<IInstallmentService, InstallmentService>();
        services.AddScoped<IOpeningPartyBalanceService, OpeningPartyBalanceService>();
        services.AddScoped<ICashBankService, CashBankService>();
        services.AddScoped<ICurrencyExchangeService, CurrencyExchangeService>();
        services.AddScoped<IExpenseService, ExpenseService>();
        services.AddScoped<IOtherIncomeService, OtherIncomeService>();
        services.AddScoped<IMaintenanceService, MaintenanceService>();
        services.AddScoped<IInvestorService, InvestorService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddSingleton<IMonthlyBusinessStoryService, MonthlyBusinessStoryService>();
        services.AddScoped<IProductAnalyticsService, ProductAnalyticsService>();
        services.AddScoped<ISupervisoryReportService, SupervisoryReportService>();
        services.AddScoped<IPersonProfileService, PersonProfileService>();
        services.AddScoped<IUserActivityProfileService, UserActivityProfileService>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<IAccountingValidationService, AccountingValidationService>();
        services.AddScoped<IPrintBrandingService, PrintBrandingService>();
        if (isBranchClient)
            services.AddSingleton<IDatabaseMigrationService, NoOpDatabaseMigrationService>();
        else
            services.AddSingleton<IDatabaseMigrationService, DatabaseMigrationService>();
        services.AddScoped<IGlobalSearchService, GlobalSearchService>();
        services.AddScoped<ISmartAlertService, SmartAlertService>();
        services.AddScoped<ICollectionDashboardService, CollectionDashboardService>();
        services.AddScoped<ICustomerStatementQuickService, CustomerStatementQuickService>();
        services.AddScoped<IPartyQuickDetailService, PartyQuickDetailService>();
        services.AddScoped<IProductQuickDetailService, ProductQuickDetailService>();
        services.AddScoped<ICustomerCreditService, CustomerCreditService>();
        services.AddScoped<ILocalQueryService, LocalQueryService>();
        services.AddScoped<IWarehouseTransferService, WarehouseTransferService>();
        services.AddScoped<IProductUnitService, ProductUnitService>();
        services.AddScoped<IProductBatchService, ProductBatchService>();
        services.AddScoped<IProductSerialService, ProductSerialService>();
        services.AddScoped<IProductSizeService, ProductSizeService>();
        services.AddScoped<IProductColorService, ProductColorService>();
        services.AddScoped<IUserLoginLogService, UserLoginLogService>();
        services.AddScoped<IDataImportService, DataImportService>();
        services.AddScoped<IDemoDataService, DemoDataService>();
        services.AddScoped<IUserTaskService, UserTaskService>();
        services.AddScoped<IUserNoteService, UserNoteService>();
        services.AddSingleton<IInternalChatService, InternalChatService>();
        services.AddSingleton<IInternalChatRealtime, InternalChatRealtimeService>();
        services.AddScoped<ICustomerFollowUpService, CustomerFollowUpService>();
        services.AddScoped<IHrService, HrService>();
        services.AddScoped<ICloudSyncSettingsService, CloudSyncSettingsService<AppDbContext>>();
        services.AddScoped<SyncApiClient>();
        services.AddSingleton<ISyncService, SyncService>();
        services.AddHttpClient("CloudSync");
    }

    private static void RegisterCarInfrastructure(IServiceCollection services, string connectionString, bool isBranchClient)
    {
        services.AddDbContextFactory<CarDbContext>(options =>
        {
            options.UseSqlServer(
                connectionString,
                b => b.MigrationsAssembly(typeof(CarDbContext).Assembly.FullName));
            // لا نوقف تشغيل النظام إذا اختلف النموذج قليلاً عن الـ snapshot —
            // CarSchemaRepair يصلح الأعمدة الناقصة بعد Migrate.
            options.ConfigureWarnings(w =>
                w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
        });

        services.AddScoped<IUnitOfWork, CarUnitOfWork>();
        services.AddScoped<IAuthService, CarAuthService>();
        services.AddScoped<IPrintBrandingService, PrintBrandingService>();
        services.AddScoped<IBranchService, NonAccountingBranchService>();
        if (isBranchClient)
            services.AddSingleton<IDatabaseMigrationService, NoOpDatabaseMigrationService>();
        else
            services.AddSingleton<IDatabaseMigrationService, CarDatabaseMigrationService>();
        services.AddScoped<ICarContractService, CarContractService>();
        services.AddScoped<ICarContractReportService, CarContractReportService>();
        services.AddScoped<IGlobalSearchService, CarGlobalSearchService>();
        services.AddScoped<IAuditLogService, CarAuditLogService>();
        services.AddScoped<IUserLoginLogService, NoOpUserLoginLogService>();
        services.AddScoped<ISmartAlertService, NoOpSmartAlertService>();
        services.AddScoped<IUserTaskService, NoOpUserTaskService>();
        services.AddScoped<IUserNoteService, NoOpUserNoteService>();
        services.AddScoped<ICustomerFollowUpService, NoOpCustomerFollowUpService>();
        services.AddScoped<ICustomerStatementQuickService, NoOpCustomerStatementQuickService>();
        services.AddScoped<IPartyQuickDetailService, NoOpPartyQuickDetailService>();
        services.AddScoped<IProductQuickDetailService, NoOpProductQuickDetailService>();
        services.AddScoped<ICloudSyncSettingsService, CloudSyncSettingsService<CarDbContext>>();
        services.AddScoped<SyncApiClient>();
        services.AddSingleton<ISyncService, CarSyncService>();
        services.AddHttpClient("CloudSync");
    }

    private static void RegisterHotelInfrastructure(IServiceCollection services, string connectionString, bool isBranchClient)
    {
        services.AddDbContextFactory<HotelDbContext>(options =>
            options.UseSqlServer(
                connectionString,
                b => b.MigrationsAssembly(typeof(HotelDbContext).Assembly.FullName)));

        services.AddScoped<IUnitOfWork, HotelUnitOfWork>();
        services.AddScoped<IAuthService, HotelAuthService>();
        services.AddScoped<IPrintBrandingService, PrintBrandingService>();
        services.AddScoped<IBranchService, NonAccountingBranchService>();
        if (isBranchClient)
            services.AddSingleton<IDatabaseMigrationService, NoOpDatabaseMigrationService>();
        else
            services.AddSingleton<IDatabaseMigrationService, HotelDatabaseMigrationService>();
        services.AddScoped<IGlobalSearchService, HotelGlobalSearchService>();
        services.AddScoped<IHotelGlobalSearchService, HotelGlobalSearchService>();
        services.AddScoped<IAuditLogService, HotelAuditLogService>();

        services.AddScoped<IHotelSettingsService, HotelSettingsService>();
        services.AddScoped<IHotelMasterDataService, HotelMasterDataService>();
        services.AddScoped<IGuestService, HotelGuestService>();
        services.AddScoped<IReservationService, HotelReservationService>();
        services.AddScoped<ICheckInOutService, HotelCheckInOutService>();
        services.AddScoped<IReservationPaymentService, HotelReservationPaymentService>();
        services.AddScoped<IHotelCashService, HotelCashService>();
        services.AddScoped<IHotelExpenseService, HotelExpenseService>();
        services.AddScoped<IRatePlanService, HotelRatePlanService>();
        services.AddScoped<IHousekeepingService, HotelHousekeepingService>();
        services.AddScoped<IHotelDashboardService, HotelDashboardService>();
        services.AddScoped<IHotelReportService, HotelReportService>();
        services.AddScoped<IHotelSmartAlertService, HotelSmartAlertService>();

        services.AddScoped<IRestaurantInventoryService, RestaurantInventoryService>();
        services.AddScoped<IRestaurantMenuService, RestaurantMenuService>();
        services.AddScoped<IRestaurantOrderService, RestaurantOrderService>();
        services.AddScoped<IRestaurantTableService, RestaurantTableService>();
        services.AddScoped<IRestaurantReportService, RestaurantReportService>();

        services.AddScoped<IUserLoginLogService, NoOpUserLoginLogService>();
        services.AddScoped<ISmartAlertService, HotelSmartAlertBridge>();
        services.AddScoped<IUserTaskService, NoOpUserTaskService>();
        services.AddScoped<IUserNoteService, NoOpUserNoteService>();
        services.AddScoped<ICustomerFollowUpService, NoOpCustomerFollowUpService>();
        services.AddScoped<ICustomerStatementQuickService, NoOpCustomerStatementQuickService>();
        services.AddScoped<IPartyQuickDetailService, NoOpPartyQuickDetailService>();
        services.AddScoped<IProductQuickDetailService, NoOpProductQuickDetailService>();

        services.AddScoped<ICloudSyncSettingsService, CloudSyncSettingsService<HotelDbContext>>();
        services.AddScoped<SyncApiClient>();
        services.AddSingleton<ISyncService, HotelSyncService>();
        services.AddHttpClient("CloudSync");
    }

    private static void RegisterCarTradeInfrastructure(IServiceCollection services, string connectionString, bool isBranchClient)
    {
        services.AddDbContextFactory<CarTradeDbContext>(options =>
            options.UseSqlServer(
                connectionString,
                b => b.MigrationsAssembly(typeof(CarTradeDbContext).Assembly.FullName)));

        services.AddScoped<IUnitOfWork, CarTradeUnitOfWork>();
        services.AddScoped<IAuthService, CarTradeAuthService>();
        services.AddScoped<IPrintBrandingService, PrintBrandingService>();
        services.AddScoped<IBranchService, NonAccountingBranchService>();
        if (isBranchClient)
            services.AddSingleton<IDatabaseMigrationService, NoOpDatabaseMigrationService>();
        else
            services.AddSingleton<IDatabaseMigrationService, CarTradeDatabaseMigrationService>();
        services.AddScoped<ICarTradeService, CarTradeService>();
        services.AddScoped<ICarTradeReportService, CarTradeReportService>();
        services.AddScoped<IGlobalSearchService, CarTradeGlobalSearchService>();
        services.AddScoped<IAuditLogService, CarTradeAuditLogService>();
        services.AddScoped<IUserLoginLogService, NoOpUserLoginLogService>();
        services.AddScoped<ISmartAlertService, NoOpSmartAlertService>();
        services.AddScoped<IUserTaskService, NoOpUserTaskService>();
        services.AddScoped<IUserNoteService, NoOpUserNoteService>();
        services.AddScoped<ICustomerFollowUpService, NoOpCustomerFollowUpService>();
        services.AddScoped<ICustomerStatementQuickService, NoOpCustomerStatementQuickService>();
        services.AddScoped<IPartyQuickDetailService, NoOpPartyQuickDetailService>();
        services.AddScoped<IProductQuickDetailService, NoOpProductQuickDetailService>();
        services.AddScoped<ICloudSyncSettingsService, CloudSyncSettingsService<CarTradeDbContext>>();
        services.AddScoped<SyncApiClient>();
        services.AddSingleton<ISyncService, CarTradeSyncService>();
        services.AddHttpClient("CloudSync");
    }

    private static void RegisterRealEstateInfrastructure(IServiceCollection services, string connectionString, bool isBranchClient)
    {
        services.AddDbContextFactory<RealEstateDbContext>(options =>
            options.UseSqlServer(
                connectionString,
                b => b.MigrationsAssembly(typeof(RealEstateDbContext).Assembly.FullName)));

        services.AddScoped<IUnitOfWork, RealEstateUnitOfWork>();
        services.AddScoped<IAuthService, RealEstateAuthService>();
        services.AddScoped<IPrintBrandingService, PrintBrandingService>();
        services.AddScoped<IBranchService, NonAccountingBranchService>();
        if (isBranchClient)
            services.AddSingleton<IDatabaseMigrationService, NoOpDatabaseMigrationService>();
        else
            services.AddSingleton<IDatabaseMigrationService, RealEstateDatabaseMigrationService>();
        services.AddScoped<IRealEstateContractService, RealEstateContractService>();
        services.AddScoped<IRealEstateContractReportService, RealEstateContractReportService>();
        services.AddScoped<IRealEstateClauseTemplateService, RealEstateClauseTemplateService>();
        services.AddScoped<IRealEstatePartyService, RealEstatePartyService>();
        services.AddScoped<IRealEstateExpenseService, RealEstateExpenseService>();
        services.AddScoped<IGlobalSearchService, RealEstateGlobalSearchService>();
        services.AddScoped<IAuditLogService, RealEstateAuditLogService>();
        services.AddScoped<IUserLoginLogService, NoOpUserLoginLogService>();
        services.AddScoped<ISmartAlertService, NoOpSmartAlertService>();
        services.AddScoped<IUserTaskService, NoOpUserTaskService>();
        services.AddScoped<IUserNoteService, NoOpUserNoteService>();
        services.AddScoped<ICustomerFollowUpService, NoOpCustomerFollowUpService>();
        services.AddScoped<ICustomerStatementQuickService, NoOpCustomerStatementQuickService>();
        services.AddScoped<IPartyQuickDetailService, NoOpPartyQuickDetailService>();
        services.AddScoped<IProductQuickDetailService, NoOpProductQuickDetailService>();
        services.AddScoped<ICloudSyncSettingsService, CloudSyncSettingsService<RealEstateDbContext>>();
        services.AddScoped<SyncApiClient>();
        services.AddSingleton<ISyncService, RealEstateSyncService>();
        services.AddHttpClient("CloudSync");
    }

    private static void RegisterGoldShopInfrastructure(IServiceCollection services, string connectionString, bool isBranchClient)
    {
        services.AddDbContextFactory<GoldDbContext>(options =>
            options.UseSqlServer(
                connectionString,
                b => b.MigrationsAssembly(typeof(GoldDbContext).Assembly.FullName)));

        services.AddScoped<IUnitOfWork, GoldUnitOfWork>();
        services.AddScoped<IAuthService, GoldAuthService>();
        services.AddScoped<IPrintBrandingService, PrintBrandingService>();
        services.AddScoped<IBranchService, NonAccountingBranchService>();
        if (isBranchClient)
            services.AddSingleton<IDatabaseMigrationService, NoOpDatabaseMigrationService>();
        else
            services.AddSingleton<IDatabaseMigrationService, GoldDatabaseMigrationService>();
        services.AddScoped<IGoldSettingsService, GoldSettingsService>();
        services.AddScoped<IGoldPricingService, GoldPricingService>();
        services.AddScoped<IGoldInventoryService, GoldInventoryService>();
        services.AddScoped<IGoldCustomerService, GoldCustomerService>();
        services.AddScoped<IGoldSupplierService, GoldSupplierService>();
        services.AddScoped<IGoldCategoryService, GoldCategoryService>();
        services.AddScoped<IGoldCashService, GoldCashService>();
        services.AddScoped<IGoldExpenseService, GoldExpenseService>();
        services.AddScoped<IGoldWarehouseService, GoldWarehouseService>();
        services.AddScoped<IGoldSaleService, GoldSaleService>();
        services.AddScoped<IGoldPurchaseService, GoldPurchaseService>();
        services.AddScoped<IGoldExchangeService, GoldExchangeService>();
        services.AddScoped<IGoldOpeningBalanceService, GoldOpeningBalanceService>();
        services.AddScoped<IGoldDashboardService, GoldDashboardService>();
        services.AddScoped<IGoldReportService, GoldReportService>();
        services.AddScoped<IGoldPrintService>(sp =>
            new GoldPrintService(
                sp.GetRequiredService<IExportService>(),
                sp.GetService<IBarcodeLabelService>()));
        services.AddSingleton<IGoldScaleService, GoldScaleService>();
        services.AddScoped<IGoldSmartAlertService, GoldSmartAlertService>();
        services.AddScoped<ISmartAlertService, GoldSmartAlertBridge>();

        services.AddScoped<IGlobalSearchService, GoldGlobalSearchService>();
        services.AddScoped<IAuditLogService, GoldAuditLogService>();
        services.AddScoped<IUserLoginLogService, NoOpUserLoginLogService>();
        services.AddScoped<IUserTaskService, NoOpUserTaskService>();
        services.AddScoped<IUserNoteService, NoOpUserNoteService>();
        services.AddScoped<ICustomerFollowUpService, NoOpCustomerFollowUpService>();
        services.AddScoped<ICustomerStatementQuickService, NoOpCustomerStatementQuickService>();
        services.AddScoped<IPartyQuickDetailService, GoldPartyQuickDetailService>();
        services.AddScoped<IProductQuickDetailService, NoOpProductQuickDetailService>();
        services.AddScoped<ICloudSyncSettingsService, CloudSyncSettingsService<GoldDbContext>>();
        services.AddScoped<SyncApiClient>();
        services.AddSingleton<ISyncService, GoldSyncService>();
        services.AddHttpClient("CloudSync");
    }

    private static void RegisterCustomsInfrastructure(IServiceCollection services, string connectionString, bool isBranchClient)
    {
        services.AddDbContextFactory<CustomsDbContext>(options =>
            options.UseSqlServer(
                connectionString,
                b => b.MigrationsAssembly(typeof(CustomsDbContext).Assembly.FullName)));

        services.AddScoped<IUnitOfWork, CustomsUnitOfWork>();
        services.AddScoped<IAuthService, CustomsAuthService>();
        services.AddScoped<IPrintBrandingService, PrintBrandingService>();
        services.AddScoped<IBranchService, NonAccountingBranchService>();
        if (isBranchClient)
            services.AddSingleton<IDatabaseMigrationService, NoOpDatabaseMigrationService>();
        else
            services.AddSingleton<IDatabaseMigrationService, CustomsDatabaseMigrationService>();

        services.AddScoped<IGlobalSearchService, CustomsGlobalSearchService>();
        services.AddScoped<IAuditLogService, CustomsAuditLogService>();
        services.AddScoped<CustomsPermissionGuard>();
        services.AddScoped<ICustomsDashboardService, CustomsDashboardService>();
        services.AddScoped<ICustomsCustomerService, CustomsCustomerService>();
        services.AddScoped<ICustomsAttachmentService, CustomsAttachmentService>();
        services.AddScoped<ICustomsInvoiceService, CustomsInvoiceService>();
        services.AddScoped<ICustomsReceiptService, CustomsReceiptService>();
        services.AddScoped<ICustomsStatementService, CustomsStatementService>();
        services.AddScoped<ICustomsReportService, CustomsReportService>();
        services.AddScoped<ICustomsPrintService, CustomsPrintService>();
        services.AddScoped<ICustomsExpenseTypeService, CustomsExpenseTypeService>();
        services.AddScoped<IUserLoginLogService, NoOpUserLoginLogService>();
        services.AddScoped<ISmartAlertService, NoOpSmartAlertService>();
        services.AddScoped<IUserTaskService, NoOpUserTaskService>();
        services.AddScoped<IUserNoteService, NoOpUserNoteService>();
        services.AddScoped<ICustomerFollowUpService, NoOpCustomerFollowUpService>();
        services.AddScoped<ICustomerStatementQuickService, NoOpCustomerStatementQuickService>();
        services.AddScoped<IPartyQuickDetailService, NoOpPartyQuickDetailService>();
        services.AddScoped<IProductQuickDetailService, NoOpProductQuickDetailService>();
        services.AddScoped<ICloudSyncSettingsService, CloudSyncSettingsService<CustomsDbContext>>();
        services.AddScoped<SyncApiClient>();
        services.AddSingleton<ISyncService, CustomsSyncService>();
        services.AddHttpClient("CloudSync");
    }
}
