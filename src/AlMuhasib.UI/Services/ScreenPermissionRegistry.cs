using AlMuhasib.Core.Chat;
using AlMuhasib.UI.Modules;
using AlMuhasib.UI.ViewModels;
using AlMuhasib.UI.ViewModels.Car;

namespace AlMuhasib.UI.Services;

/// <summary>
/// Single source of truth for screen permission names and ViewModel mapping.
/// </summary>
public static class ScreenPermissionRegistry
{
    public const string Dashboard = "Dashboard";
    public const string InterfaceExperience = "InterfaceExperience";
    public const string DesktopWidgets = "DesktopWidgets";
    public const string DeveloperSystem = "DeveloperSystem";
    public const string SystemUpdate = "SystemUpdate";
    public const string Reports = "Reports";
    public const string SupervisoryReports = "SupervisoryReports";
    public const string BalanceSheet = "BalanceSheet";
    public const string NetworkConnection = "NetworkConnection";
    public const string MonthlyBusinessStory = "MonthlyBusinessStory";
    public const string BarcodePriceCheck = "BarcodePriceCheck";
    public const string BarcodePrinting = "BarcodePrinting";
    public const string CashierPos = "CashierPos";
    public const string DailyOperationsReport = "DailyOperationsReport";
    public const string BulkProductPriceUpdate = "BulkProductPriceUpdate";
    public const string SalesReturn = "SalesReturn";
    public const string PurchaseReturn = "PurchaseReturn";
    public const string DamageInvoice = "DamageInvoice";
    public const string DamageInvoicesReport = "DamageInvoicesReport";
    public const string Maintenance = "Maintenance";
    public const string MaintenanceReport = "MaintenanceReport";
    public const string PriceQuote = "PriceQuote";
    public const string PriceQuotesReport = "PriceQuotesReport";
    public const string DocumentArchive = "DocumentArchive";
    public const string CustomerFollowUps = "CustomerFollowUps";
    public const string HrShifts = "HrShifts";
    public const string HrAttendance = "HrAttendance";
    public const string HrLeaves = "HrLeaves";
    public const string HrAdjustments = "HrAdjustments";
    public const string HrAdvanceSchedules = "HrAdvanceSchedules";
    public const string HrPayroll = "HrPayroll";
    public const string HrReports = "HrReports";
    public const string PackagingStockReport = "PackagingStockReport";
    public const string MinimumQuantityReport = "MinimumQuantityReport";
    public const string AiAssistant = "AiAssistant";
    public const string AiSales = "AiSales";
    public const string AiPurchases = "AiPurchases";
    public const string AiExpenses = "AiExpenses";
    public const string AiProfit = "AiProfit";
    public const string AiCustomerBalances = "AiCustomerBalances";
    public const string AiSuppliers = "AiSuppliers";
    public const string AiCash = "AiCash";
    public const string AiInventory = "AiInventory";
    public const string AiFinancialReports = "AiFinancialReports";
    public const string InternalChat = InternalChatPolicy.ScreenName;

    private static SystemModuleRegistry? _registry;

    public static void Initialize(SystemModuleRegistry registry) => _registry = registry;

    public static bool IsCarContracts => _registry?.IsCarContracts == true;

    public static bool IsCarTrading => _registry?.IsCarTrading == true;

    public static bool IsHotelManagement => _registry?.IsHotelManagement == true;

    public static bool IsRealEstateContracts => _registry?.IsRealEstateContracts == true;

    public static bool IsGoldShop => _registry?.IsGoldShop == true;

    public static bool IsCustomsClearance => _registry?.IsCustomsClearance == true;

    public static IReadOnlyList<(string Name, string Label)> AllScreens =>
        IsCustomsClearance
            ? CustomsPermissionRegistry.Screens
            : IsGoldShop
            ? GoldShopPermissionRegistry.Screens
            : IsHotelManagement
            ? HotelPermissionRegistryScreens
            : IsCarTrading
                ? CarTradePermissionRegistryScreens
            : IsCarContracts
                ? CarPermissionRegistryScreens
            : IsRealEstateContracts
                ? RealEstatePermissionRegistryScreens
                : AccountingScreens;

    private static IReadOnlyList<(string Name, string Label)> RealEstatePermissionRegistryScreens { get; } =
    [
        (RealEstatePermissionRegistry.Dashboard, "لوحة التحكم"),
        (RealEstatePermissionRegistry.ContractForm, "عقد جديد"),
        (RealEstatePermissionRegistry.Contracts, "العقود"),
        (RealEstatePermissionRegistry.Debts, "كشف المدينين"),
        (RealEstatePermissionRegistry.Parties, "الزبائن"),
        (RealEstatePermissionRegistry.Expenses, "المصاريف"),
        (RealEstatePermissionRegistry.Reports, "التقارير"),
        (RealEstatePermissionRegistry.ProfitReport, "تقرير الأرباح"),
        (RealEstatePermissionRegistry.ClauseTemplates, "بنود العقد"),
        (RealEstatePermissionRegistry.Users, "المستخدمون"),
        (RealEstatePermissionRegistry.Permissions, "الصلاحيات"),
        (RealEstatePermissionRegistry.PrintSettings, "إعدادات الطباعة"),
        (RealEstatePermissionRegistry.Backup, "النسخ الاحتياطي"),
        (RealEstatePermissionRegistry.CloudSync, "المزامنة السحابية"),
        (ScreenPermissionRegistry.NetworkConnection, "ربط الحاسبات"),
        (SystemUpdate, "تحديث النظام")
    ];

    private static IReadOnlyList<(string Name, string Label)> CarPermissionRegistryScreens { get; } =
    [
        (CarPermissionRegistry.Dashboard, "لوحة التحكم"),
        (CarPermissionRegistry.CarContractForm, "عقد جديد"),
        (CarPermissionRegistry.CarContracts, "العقود"),
        (CarPermissionRegistry.CarContractReports, "تقرير العقود"),
        (CarPermissionRegistry.Users, "المستخدمون"),
        (CarPermissionRegistry.Permissions, "الصلاحيات"),
        (CarPermissionRegistry.PrintSettings, "إعدادات الطباعة"),
        (CarPermissionRegistry.Backup, "النسخ الاحتياطي"),
        (CarPermissionRegistry.CloudSync, "المزامنة السحابية"),
        (ScreenPermissionRegistry.NetworkConnection, "ربط الحاسبات"),
        (SystemUpdate, "تحديث النظام")
    ];

    private static IReadOnlyList<(string Name, string Label)> CarTradePermissionRegistryScreens { get; } =
    [
        (CarTradePermissionRegistry.Dashboard, "لوحة التحكم"),
        (CarTradePermissionRegistry.CarTradeForm, "عملية جديدة"),
        (CarTradePermissionRegistry.CarTradeList, "العمليات"),
        (CarTradePermissionRegistry.CarTradeReports, "التقارير"),
        (CarTradePermissionRegistry.CarTradePartyStatement, "كشف حساب طرف"),
        (CarTradePermissionRegistry.Users, "المستخدمون"),
        (CarTradePermissionRegistry.Permissions, "الصلاحيات"),
        (CarTradePermissionRegistry.PrintSettings, "إعدادات الطباعة"),
        (CarTradePermissionRegistry.Backup, "النسخ الاحتياطي"),
        (CarTradePermissionRegistry.CloudSync, "المزامنة السحابية"),
        (ScreenPermissionRegistry.NetworkConnection, "ربط الحاسبات"),
        (SystemUpdate, "تحديث النظام")
    ];

    private static IReadOnlyList<(string Name, string Label)> HotelPermissionRegistryScreens { get; } =
    [
        (HotelPermissionRegistry.Dashboard, "لوحة التحكم"),
        (HotelPermissionRegistry.Reservations, "الحجوزات"),
        (HotelPermissionRegistry.ReservationsCalendar, "تقويم الحجوزات"),
        (HotelPermissionRegistry.ReservationForm, "حجز جديد"),
        (HotelPermissionRegistry.CheckInOut, "تسجيل دخول/خروج"),
        (HotelPermissionRegistry.Rooms, "الغرف"),
        (HotelPermissionRegistry.RoomTypes, "أنواع الغرف"),
        (HotelPermissionRegistry.Floors, "الطوابق"),
        (HotelPermissionRegistry.Guests, "النزلاء"),
        (HotelPermissionRegistry.RatePlans, "خطط الأسعار"),
        (HotelPermissionRegistry.Housekeeping, "النظافة"),
        (HotelPermissionRegistry.RestaurantPos, "كاشير المطعم"),
        (HotelPermissionRegistry.RestaurantMenu, "قائمة المطعم"),
        (HotelPermissionRegistry.RestaurantInventory, "مخزون المطبخ"),
        (HotelPermissionRegistry.RestaurantTables, "طاولات الصالة"),
        (HotelPermissionRegistry.RestaurantReports, "تقارير المطعم"),
        (HotelPermissionRegistry.RestaurantKitchen, "شاشة المطبخ"),
        (HotelPermissionRegistry.HotelCash, "الصندوق"),
        (HotelPermissionRegistry.HotelExpenses, "المصاريف"),
        (HotelPermissionRegistry.HotelReports, "التقارير"),
        (HotelPermissionRegistry.Users, "المستخدمون"),
        (HotelPermissionRegistry.Permissions, "الصلاحيات"),
        (HotelPermissionRegistry.PrintSettings, "إعدادات الطباعة"),
        (HotelPermissionRegistry.Backup, "النسخ الاحتياطي"),
        (HotelPermissionRegistry.CloudSync, "المزامنة السحابية"),
        (ScreenPermissionRegistry.NetworkConnection, "ربط الحاسبات"),
        (SystemUpdate, "تحديث النظام")
    ];

    public static IReadOnlyList<(string Name, string Label)> AccountingScreens { get; } =
    [
        (Dashboard, "لوحة التحكم"),
        (InternalChat, "المحادثات الداخلية"),
        (AiAssistant, "المساعد الذكي"),
        (AiSales, "المساعد: المبيعات"),
        (AiPurchases, "المساعد: المشتريات"),
        (AiExpenses, "المساعد: المصروفات"),
        (AiProfit, "المساعد: الأرباح"),
        (AiCustomerBalances, "المساعد: أرصدة العملاء"),
        (AiSuppliers, "المساعد: الموردون"),
        (AiCash, "المساعد: الصندوق"),
        (AiInventory, "المساعد: المخزون"),
        (AiFinancialReports, "المساعد: التقارير المالية"),
        ("Products", "المنتجات"),
        ("Categories", "تصنيفات المنتجات"),
        (BarcodePrinting, "طباعة الباركودات"),
        ("PackagingTypes", "أنواع التعبئة"),
        ("PricingTypes", "أنواع التسعير"),
        ("ProductPricing", "تسعير منتجات"),
        (BulkProductPriceUpdate, "تعديل أسعار المنتجات"),
        (BarcodePriceCheck, "فحص السعر بالباركود"),
        ("Customers", "العملاء"),
        (CustomerFollowUps, "متابعات الزبائن"),
        ("Drivers", "السواقين"),
        ("Employees", "الموظفون"),
        ("EmployeeStatement", "كشف حساب موظف"),
        (HrShifts, "الشيفتات وأوقات الدوام"),
        (HrAttendance, "الحضور والانصراف"),
        (HrLeaves, "الإجازات"),
        (HrAdjustments, "المكافآت والخصومات والإضافي"),
        (HrAdvanceSchedules, "جدولة السلف والقروض"),
        (HrPayroll, "كشف الرواتب الشهري"),
        (HrReports, "تقارير الموارد البشرية"),
        ("SalesRepresentatives", "المندوبين"),
        ("SalesRepCommissionRules", "قواعد عمولة المندوبين"),
        ("SalesRepTargets", "أهداف المندوبين"),
        ("SalesRepCollections", "تحصيلات المندوبين"),
        ("SalesRepStatement", "كشف حساب المندوب"),
        ("SalesRepPerformance", "أداء المندوبين"),
        ("SalesRepCustomers", "عملاء المندوب"),
        ("Suppliers", "الموردون"),
        ("PersonProfile", "ملف الشخص"),
        (DocumentArchive, "أرشيف المستندات"),
        ("UserActivityProfile", "ملف المستخدم"),
        ("LoyaltySettings", "إعدادات الولاء"),
        ("LoyaltyAccounts", "حسابات ولاء الزبائن"),
        ("LoyaltyLedger", "سجل حركات النقاط"),
        ("LoyaltyReports", "تقارير الولاء"),
        ("ProductOffers", "إدارة العروض"),
        ("PurchaseInvoice", "فاتورة مشتريات"),
        (PurchaseReturn, "مرتجع مشتريات"),
        ("SaleInvoice", "فاتورة مبيعات"),
        (CashierPos, "بيع سريع (POS)"),
        (SalesReturn, "مرتجع مبيعات"),
        (DamageInvoice, "فاتورة تلف"),
        (Maintenance, "صيانة الأجهزة"),
        (MaintenanceReport, "تقرير الصيانة"),
        (PriceQuote, "فاتورة عرض سعر"),
        (PriceQuotesReport, "فواتير عرض السعر"),
        ("InstallmentInvoice", "فاتورة أقساط"),
        ("Installments", "الأقساط ولوحة التحصيل"),
        ("OpeningInstallments", "أرصدة الأقساط الافتتاحية"),
        ("OpeningCustomerBalances", "أرصدة العملاء الافتتاحية"),
        ("OpeningSupplierBalances", "أرصدة الموردين الافتتاحية"),
        ("Vouchers", "السندات"),
        ("Expenses", "المصاريف"),
        ("OtherIncome", "الإيرادات الأخرى"),
        ("CashAndBank", "القاصات والمصرف"),
        ("CurrencyExchange", "صيرفة"),
        ("Investors", "المستثمرون"),
        ("OpeningInvestors", "أرصدة المستثمرين الافتتاحية"),
        ("Warehouses", "المخازن ونقل المخازن"),
        ("OpeningStock", "الأرصدة الافتتاحية"),
        ("StockAdjustment", "تسوية مخزنية"),
        ("Reports", "التقارير"),
        (DailyOperationsReport, "التقرير اليومي"),
        (MonthlyBusinessStory, "قصة الشهر"),
        (DamageInvoicesReport, "تقرير فواتير التلف"),
        (PackagingStockReport, "كميات المخزون حسب التعبئة"),
        (MinimumQuantityReport, "تقرير كميات الحد الأدنى"),
        ("SupervisoryReports", "التقارير الرقابية"),
        ("BalanceSheet", "موازنة يومية"),
        ("Capital", "رأس المال"),
        ("AuditLog", "سجل العمليات"),
        ("Users", "المستخدمون"),
        ("Permissions", "الصلاحيات"),
        (AlMuhasib.Core.Entities.BranchPermissionScreens.Branches, "الفروع"),
        (AlMuhasib.Core.Entities.BranchPermissionScreens.AssignUserBranches, "ربط المستخدمين بالفروع"),
        (AlMuhasib.Core.Entities.BranchPermissionScreens.ViewAllBranches, "عرض كل الفروع"),
        (AlMuhasib.Core.Entities.BranchPermissionScreens.ManageAllBranches, "إدارة كل الفروع"),
        (AlMuhasib.Core.Entities.BranchPermissionScreens.SwitchBranch, "تبديل الفرع"),
        ("DataImport", "معالج النقل / استيراد البيانات"),
        ("BusinessFeatures", "إعدادات الميزات"),
        (DesktopWidgets, "إدارة ودجات سطح المكتب"),
        ("ExchangeRates", "أسعار الصرف"),
        ("CustomFieldSettings", "إعدادات الحقول"),
        ("PrintSettings", "إعدادات الطباعة"),
        ("InvoiceTemplateDesigner", "تصميم فواتير المبيعات"),
        ("Backup", "النسخ الاحتياطي"),
        ("CloudSync", "المزامنة السحابية"),
        (NetworkConnection, "ربط الحاسبات"),
        (SystemUpdate, "تحديث النظام"),
    ];

    public static string GetScreenName(Type viewModelType) =>
        IsCustomsClearance
            ? CustomsPermissionRegistry.GetScreenName(viewModelType)
            : IsGoldShop
            ? GoldShopPermissionRegistry.GetScreenName(viewModelType)
            : IsHotelManagement
            ? HotelPermissionRegistry.GetScreenName(viewModelType)
            : IsCarTrading
                ? CarTradePermissionRegistry.GetScreenName(viewModelType)
            : IsCarContracts
                ? CarPermissionRegistry.GetScreenName(viewModelType)
            : IsRealEstateContracts
                ? RealEstatePermissionRegistry.GetScreenName(viewModelType)
                : GetAccountingScreenName(viewModelType);

    public static string GetAccountingScreenName(Type viewModelType) =>
        ViewModelToScreen.TryGetValue(viewModelType, out var name) ? name : viewModelType.Name;

    public static Type? GetDefaultViewModelType(string screenName) =>
        IsCustomsClearance
            ? CustomsPermissionRegistry.GetDefaultViewModelType(screenName)
            : IsGoldShop
            ? GoldShopPermissionRegistry.GetDefaultViewModelType(screenName)
            : IsHotelManagement
            ? HotelPermissionRegistry.GetDefaultViewModelType(screenName)
            : IsCarTrading
                ? CarTradePermissionRegistry.GetDefaultViewModelType(screenName)
            : IsCarContracts
                ? CarPermissionRegistry.GetDefaultViewModelType(screenName)
            : IsRealEstateContracts
                ? RealEstatePermissionRegistry.GetDefaultViewModelType(screenName)
                : GetAccountingDefaultViewModelType(screenName);

    public static Type? GetAccountingDefaultViewModelType(string screenName) =>
        ScreenToDefaultViewModel.TryGetValue(screenName, out var type) ? type : null;

    public static string GetLabel(string screenName) =>
        IsCustomsClearance
            ? CustomsPermissionRegistry.GetLabel(screenName)
            : IsGoldShop
            ? GoldShopPermissionRegistry.GetLabel(screenName)
            : IsHotelManagement
            ? HotelPermissionRegistry.GetLabel(screenName)
            : IsCarTrading
                ? CarTradePermissionRegistry.GetLabel(screenName)
            : IsCarContracts
                ? CarPermissionRegistry.GetLabel(screenName)
            : IsRealEstateContracts
                ? RealEstatePermissionRegistry.GetLabel(screenName)
                : GetAccountingLabel(screenName);

    public static string GetAccountingLabel(string screenName) =>
        AccountingScreens.FirstOrDefault(s => s.Name == screenName).Label ?? screenName;

    private static readonly Dictionary<Type, string> ViewModelToScreen = new()
    {
        [typeof(DashboardViewModel)] = Dashboard,
        [typeof(InternalChatViewModel)] = InternalChat,
        [typeof(ProductsViewModel)] = "Products",
        [typeof(ProductFormViewModel)] = "Products",
        [typeof(BulkProductsEntryViewModel)] = "Products",
        [typeof(CategoriesViewModel)] = "Categories",
        [typeof(BarcodePrintingViewModel)] = BarcodePrinting,
        [typeof(PackagingTypesViewModel)] = "PackagingTypes",
        [typeof(PricingTypesViewModel)] = "PricingTypes",
        [typeof(ProductPricingViewModel)] = "ProductPricing",
        [typeof(BulkProductPriceUpdateViewModel)] = BulkProductPriceUpdate,
        [typeof(CustomersViewModel)] = "Customers",
        [typeof(CustomerFollowUpsViewModel)] = CustomerFollowUps,
        [typeof(DriversViewModel)] = "Drivers",
        [typeof(EmployeesViewModel)] = "Employees",
        [typeof(EmployeeStatementViewModel)] = "EmployeeStatement",
        [typeof(HrShiftsViewModel)] = HrShifts,
        [typeof(HrAttendanceViewModel)] = HrAttendance,
        [typeof(HrLeavesViewModel)] = HrLeaves,
        [typeof(HrAdjustmentsViewModel)] = HrAdjustments,
        [typeof(HrAdvanceSchedulesViewModel)] = HrAdvanceSchedules,
        [typeof(HrPayrollViewModel)] = HrPayroll,
        [typeof(HrReportsViewModel)] = HrReports,
        [typeof(SalesRepresentativesViewModel)] = "SalesRepresentatives",
        [typeof(SalesRepCommissionRulesViewModel)] = "SalesRepCommissionRules",
        [typeof(SalesRepTargetsViewModel)] = "SalesRepTargets",
        [typeof(SalesRepCollectionsViewModel)] = "SalesRepCollections",
        [typeof(SalesRepStatementViewModel)] = "SalesRepStatement",
        [typeof(SalesRepPerformanceReportViewModel)] = "SalesRepPerformance",
        [typeof(SalesRepCustomersReportViewModel)] = "SalesRepCustomers",
        [typeof(SuppliersViewModel)] = "Suppliers",
        [typeof(PersonProfileViewModel)] = "PersonProfile",
        [typeof(DocumentArchiveViewModel)] = DocumentArchive,
        [typeof(UserActivityProfileViewModel)] = "UserActivityProfile",
        [typeof(LoyaltySettingsViewModel)] = "LoyaltySettings",
        [typeof(LoyaltyAccountsViewModel)] = "LoyaltyAccounts",
        [typeof(LoyaltyLedgerViewModel)] = "LoyaltyLedger",
        [typeof(LoyaltySummaryReportViewModel)] = "LoyaltyReports",
        [typeof(LoyaltyTopCustomersReportViewModel)] = "LoyaltyReports",
        [typeof(ProductOffersViewModel)] = "ProductOffers",
        [typeof(PurchaseInvoiceViewModel)] = "PurchaseInvoice",
        [typeof(SalesInvoiceViewModel)] = "SaleInvoice",
        [typeof(PosQuickSaleViewModel)] = CashierPos,
        [typeof(BarcodePriceCheckViewModel)] = BarcodePriceCheck,
        [typeof(InstallmentInvoiceViewModel)] = "InstallmentInvoice",
        [typeof(CollectionDashboardViewModel)] = "Installments",
        [typeof(InstallmentsViewModel)] = "Installments",
        [typeof(PlatformDeductionSettlementViewModel)] = "Installments",
        [typeof(OpeningInstallmentBalanceViewModel)] = "OpeningInstallments",
        [typeof(OpeningCustomerBalanceViewModel)] = "OpeningCustomerBalances",
        [typeof(OpeningSupplierBalanceViewModel)] = "OpeningSupplierBalances",
        [typeof(VouchersViewModel)] = "Vouchers",
        [typeof(ExpenseViewModel)] = "Expenses",
        [typeof(OtherIncomeViewModel)] = "OtherIncome",
        [typeof(CashBankViewModel)] = "CashAndBank",
        [typeof(CurrencyExchangeViewModel)] = "CurrencyExchange",
        [typeof(InvestorsViewModel)] = "Investors",
        [typeof(OpeningInvestorsViewModel)] = "OpeningInvestors",
        [typeof(WarehousesViewModel)] = "Warehouses",
        [typeof(WarehouseTransferViewModel)] = "Warehouses",
        [typeof(OpeningStockViewModel)] = "OpeningStock",
        [typeof(StockAdjustmentViewModel)] = "StockAdjustment",
        [typeof(MinimumQuantityReportViewModel)] = MinimumQuantityReport,
        [typeof(DamageInvoicesReportViewModel)] = DamageInvoicesReport,
        [typeof(MaintenanceViewModel)] = Maintenance,
        [typeof(MaintenanceReportViewModel)] = MaintenanceReport,
        [typeof(PriceQuotesReportViewModel)] = PriceQuotesReport,
        [typeof(PackagingStockReportViewModel)] = PackagingStockReport,
        [typeof(SalesReportViewModel)] = "Reports",
        [typeof(PurchasesReportViewModel)] = "Reports",
        [typeof(ProfitReportViewModel)] = "Reports",
        [typeof(TopProductsReportViewModel)] = "Reports",
        [typeof(ProductAnalyticsReportViewModel)] = "Reports",
        [typeof(ProductProfitMarginReportViewModel)] = "Reports",
        [typeof(MaterialNetProfitReportViewModel)] = "Reports",
        [typeof(LeastProfitMaterialsReportViewModel)] = "Reports",
        [typeof(CustomerNetProfitReportViewModel)] = "Reports",
        [typeof(LeastProfitCustomersReportViewModel)] = "Reports",
        [typeof(InstallmentAgingReportViewModel)] = "Reports",
        [typeof(InstallmentsReportViewModel)] = "Reports",
        [typeof(InstallmentDetailReportViewModel)] = "Reports",
        [typeof(PaidInstallmentsReportViewModel)] = "Reports",
        [typeof(UnpaidInstallmentsReportViewModel)] = "Reports",
        [typeof(OverdueReportViewModel)] = "Reports",
        [typeof(CustomersOverviewReportViewModel)] = "Reports",
        [typeof(SuppliersOverviewReportViewModel)] = "Reports",
        [typeof(ProfitComparisonReportViewModel)] = "Reports",
        [typeof(ProductMovementReportViewModel)] = "Reports",
        [typeof(CustomerStatementViewModel)] = "Reports",
        [typeof(SupplierStatementViewModel)] = "Reports",
        [typeof(ExpensesReportViewModel)] = "Reports",
        [typeof(IncomeExpenseReportViewModel)] = "Reports",
        [typeof(WarehouseReportViewModel)] = "Reports",
        [typeof(StockHealthReportViewModel)] = "Reports",
        [typeof(ExpiryReportViewModel)] = "Reports",
        [typeof(InventoryReplenishmentReportViewModel)] = "Reports",
        [typeof(InvestorsReportViewModel)] = "Reports",
        [typeof(CashFlowReportViewModel)] = "Reports",
        [typeof(BalanceSheetViewModel)] = "BalanceSheet",
        [typeof(DeletedInvoicesReportViewModel)] = SupervisoryReports,
        [typeof(DeletedVouchersReportViewModel)] = SupervisoryReports,
        [typeof(DeletedProductsReportViewModel)] = SupervisoryReports,
        [typeof(DeletedCustomersReportViewModel)] = SupervisoryReports,
        [typeof(DeletedSuppliersReportViewModel)] = SupervisoryReports,
        [typeof(DeletedExpensesReportViewModel)] = SupervisoryReports,
        [typeof(InvoiceModificationsReportViewModel)] = SupervisoryReports,
        [typeof(ProductModificationsReportViewModel)] = SupervisoryReports,
        [typeof(InvestorProfitDistributionsReportViewModel)] = SupervisoryReports,
        [typeof(CapitalMovementReportViewModel)] = SupervisoryReports,
        [typeof(OpeningInstallmentBalancesReportViewModel)] = "Reports",
        [typeof(CompanyFeeReportViewModel)] = "Reports",
        [typeof(InstallmentScheduleReportViewModel)] = "Reports",
        [typeof(SalesByPaymentMethodReportViewModel)] = "Reports",
        [typeof(DailySalesReportViewModel)] = "Reports",
        [typeof(DailyOperationsReportViewModel)] = DailyOperationsReport,
        [typeof(MonthlyBusinessStoryViewModel)] = MonthlyBusinessStory,
        [typeof(WorkSummaryReportViewModel)] = "Reports",
        [typeof(SalesByWarehouseUserReportViewModel)] = "Reports",
        [typeof(GrossProfitMarginReportViewModel)] = "Reports",
        [typeof(OperatingProfitReportViewModel)] = "Reports",
        [typeof(ReceivablesAgingReportViewModel)] = "Reports",
        [typeof(PayablesAgingReportViewModel)] = "Reports",
        [typeof(CustomerCollectionsReportViewModel)] = "Reports",
        [typeof(OverdueCustomersReportViewModel)] = "Reports",
        [typeof(SupplierPaymentsReportViewModel)] = "Reports",
        [typeof(BankAccountStatementReportViewModel)] = "Reports",
        [typeof(CashBoxMovementReportViewModel)] = "Reports",
        [typeof(CashBalancesSummaryReportViewModel)] = "Reports",
        [typeof(TransfersReportViewModel)] = "Reports",
        [typeof(WarehouseTransfersReportViewModel)] = "Reports",
        [typeof(InventoryValuationReportViewModel)] = "Reports",
        [typeof(WarehouseProductProfitReportViewModel)] = "Reports",
        [typeof(StockTakingReportViewModel)] = "Reports",
        [typeof(CogsReportViewModel)] = "Reports",
        [typeof(FinancialPositionSummaryReportViewModel)] = "Reports",
        [typeof(ExecutiveSummaryReportViewModel)] = "Reports",
        [typeof(ProfitAndLossReportViewModel)] = "Reports",
        [typeof(StatementOfFinancialPositionReportViewModel)] = "Reports",
        [typeof(CapitalAdjustmentViewModel)] = "Capital",
        [typeof(AuditLogViewModel)] = "AuditLog",
        [typeof(UsersViewModel)] = "Users",
        [typeof(BranchesViewModel)] = AlMuhasib.Core.Entities.BranchPermissionScreens.Branches,
        [typeof(PermissionsViewModel)] = "Permissions",
        [typeof(MigrationWizardViewModel)] = "DataImport",
        [typeof(BusinessFeaturesSettingsViewModel)] = "BusinessFeatures",
        [typeof(InterfaceExperienceSettingsViewModel)] = InterfaceExperience,
        [typeof(DesktopWidgetsViewModel)] = DesktopWidgets,
        [typeof(ExchangeRatesViewModel)] = "ExchangeRates",
        [typeof(CustomFieldSettingsViewModel)] = "CustomFieldSettings",
        [typeof(PrintLayoutSettingsViewModel)] = "PrintSettings",
        [typeof(ViewModels.InvoiceDesign.InvoiceTemplateDesignerViewModel)] = "InvoiceTemplateDesigner",
        [typeof(BackupRestoreViewModel)] = "Backup",
        [typeof(CloudSyncSettingsViewModel)] = "CloudSync",
        [typeof(NetworkConnectionSettingsViewModel)] = NetworkConnection,
        [typeof(SystemUpdateViewModel)] = SystemUpdate,
    };

    private static readonly Dictionary<string, Type> ScreenToDefaultViewModel = new()
    {
        [Dashboard] = typeof(DashboardViewModel),
        [InternalChat] = typeof(InternalChatViewModel),
        ["Products"] = typeof(ProductsViewModel),
        ["Categories"] = typeof(CategoriesViewModel),
        [BarcodePrinting] = typeof(BarcodePrintingViewModel),
        ["PackagingTypes"] = typeof(PackagingTypesViewModel),
        ["PricingTypes"] = typeof(PricingTypesViewModel),
        ["ProductPricing"] = typeof(ProductPricingViewModel),
        [BulkProductPriceUpdate] = typeof(BulkProductPriceUpdateViewModel),
        ["Customers"] = typeof(CustomersViewModel),
        [CustomerFollowUps] = typeof(CustomerFollowUpsViewModel),
        ["Drivers"] = typeof(DriversViewModel),
        ["Employees"] = typeof(EmployeesViewModel),
        ["EmployeeStatement"] = typeof(EmployeeStatementViewModel),
        [HrShifts] = typeof(HrShiftsViewModel),
        [HrAttendance] = typeof(HrAttendanceViewModel),
        [HrLeaves] = typeof(HrLeavesViewModel),
        [HrAdjustments] = typeof(HrAdjustmentsViewModel),
        [HrAdvanceSchedules] = typeof(HrAdvanceSchedulesViewModel),
        [HrPayroll] = typeof(HrPayrollViewModel),
        [HrReports] = typeof(HrReportsViewModel),
        ["SalesRepresentatives"] = typeof(SalesRepresentativesViewModel),
        ["SalesRepCommissionRules"] = typeof(SalesRepCommissionRulesViewModel),
        ["SalesRepTargets"] = typeof(SalesRepTargetsViewModel),
        ["SalesRepCollections"] = typeof(SalesRepCollectionsViewModel),
        ["SalesRepStatement"] = typeof(SalesRepStatementViewModel),
        ["SalesRepPerformance"] = typeof(SalesRepPerformanceReportViewModel),
        ["SalesRepCustomers"] = typeof(SalesRepCustomersReportViewModel),
        ["Suppliers"] = typeof(SuppliersViewModel),
        ["PersonProfile"] = typeof(PersonProfileViewModel),
        [DocumentArchive] = typeof(DocumentArchiveViewModel),
        ["UserActivityProfile"] = typeof(UserActivityProfileViewModel),
        ["LoyaltySettings"] = typeof(LoyaltySettingsViewModel),
        ["LoyaltyAccounts"] = typeof(LoyaltyAccountsViewModel),
        ["LoyaltyLedger"] = typeof(LoyaltyLedgerViewModel),
        ["LoyaltyReports"] = typeof(LoyaltySummaryReportViewModel),
        ["ProductOffers"] = typeof(ProductOffersViewModel),
        ["PurchaseInvoice"] = typeof(PurchaseInvoiceViewModel),
        [PurchaseReturn] = typeof(PurchaseInvoiceViewModel),
        ["SaleInvoice"] = typeof(SalesInvoiceViewModel),
        [CashierPos] = typeof(PosQuickSaleViewModel),
        [SalesReturn] = typeof(SalesInvoiceViewModel),
        [DamageInvoice] = typeof(SalesInvoiceViewModel),
        [Maintenance] = typeof(MaintenanceViewModel),
        [MaintenanceReport] = typeof(MaintenanceReportViewModel),
        [PriceQuote] = typeof(SalesInvoiceViewModel),
        [PriceQuotesReport] = typeof(PriceQuotesReportViewModel),
        [BarcodePriceCheck] = typeof(BarcodePriceCheckViewModel),
        ["InstallmentInvoice"] = typeof(InstallmentInvoiceViewModel),
        ["Installments"] = typeof(InstallmentsViewModel),
        ["OpeningInstallments"] = typeof(OpeningInstallmentBalanceViewModel),
        ["OpeningCustomerBalances"] = typeof(OpeningCustomerBalanceViewModel),
        ["OpeningSupplierBalances"] = typeof(OpeningSupplierBalanceViewModel),
        ["Vouchers"] = typeof(VouchersViewModel),
        ["Expenses"] = typeof(ExpenseViewModel),
        ["OtherIncome"] = typeof(OtherIncomeViewModel),
        ["CashAndBank"] = typeof(CashBankViewModel),
        ["CurrencyExchange"] = typeof(CurrencyExchangeViewModel),
        ["Investors"] = typeof(InvestorsViewModel),
        ["OpeningInvestors"] = typeof(OpeningInvestorsViewModel),
        ["Warehouses"] = typeof(WarehousesViewModel),
        ["OpeningStock"] = typeof(OpeningStockViewModel),
        ["StockAdjustment"] = typeof(StockAdjustmentViewModel),
        ["Reports"] = typeof(SalesReportViewModel),
        [DailyOperationsReport] = typeof(DailyOperationsReportViewModel),
        [MonthlyBusinessStory] = typeof(MonthlyBusinessStoryViewModel),
        [DamageInvoicesReport] = typeof(DamageInvoicesReportViewModel),
        [PackagingStockReport] = typeof(PackagingStockReportViewModel),
        [MinimumQuantityReport] = typeof(MinimumQuantityReportViewModel),
        [SupervisoryReports] = typeof(DeletedInvoicesReportViewModel),
        ["BalanceSheet"] = typeof(BalanceSheetViewModel),
        ["Capital"] = typeof(CapitalAdjustmentViewModel),
        ["AuditLog"] = typeof(AuditLogViewModel),
        ["Users"] = typeof(UsersViewModel),
        [AlMuhasib.Core.Entities.BranchPermissionScreens.Branches] = typeof(BranchesViewModel),
        ["Permissions"] = typeof(PermissionsViewModel),
        ["DataImport"] = typeof(MigrationWizardViewModel),
        ["BusinessFeatures"] = typeof(BusinessFeaturesSettingsViewModel),
        [DesktopWidgets] = typeof(DesktopWidgetsViewModel),
        ["ExchangeRates"] = typeof(ExchangeRatesViewModel),
        ["CustomFieldSettings"] = typeof(CustomFieldSettingsViewModel),
        ["PrintSettings"] = typeof(PrintLayoutSettingsViewModel),
        ["InvoiceTemplateDesigner"] = typeof(ViewModels.InvoiceDesign.InvoiceTemplateDesignerViewModel),
        ["Backup"] = typeof(BackupRestoreViewModel),
        ["CloudSync"] = typeof(CloudSyncSettingsViewModel),
        [NetworkConnection] = typeof(NetworkConnectionSettingsViewModel),
        [SystemUpdate] = typeof(SystemUpdateViewModel),
    };
}
