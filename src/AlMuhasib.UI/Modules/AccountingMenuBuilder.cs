using AlMuhasib.Core.Entities;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.Services;
using AlMuhasib.UI.ViewModels;
using MaterialDesignThemes.Wpf;

namespace AlMuhasib.UI.Modules;

public static class AccountingMenuBuilder
{
    public static List<NavigationMenuItem> Build()
    {
        var items = new List<NavigationMenuItem>
        {
            // شاشات مباشرة (ليست داخل كروب)
            Item("لوحة التحكم", PackIconKind.ViewDashboard, typeof(DashboardViewModel), ScreenPermissionRegistry.Dashboard),
            Item("فاتورة مبيعات", PackIconKind.CashRegister, typeof(SalesInvoiceViewModel), "SaleInvoice"),
            Item("بيع سريع (POS)", PackIconKind.PointOfSale, typeof(PosQuickSaleViewModel), ScreenPermissionRegistry.CashierPos),
            // قصة الشهر تُفتح من حلقة Stories أعلى لوحة التحكم (ليست عنصر قائمة).
            Item("صيانة الأجهزة", PackIconKind.CellphoneCog, typeof(MaintenanceViewModel), ScreenPermissionRegistry.Maintenance),

            // كروبات تفتح نافذة جانبية مثل التقارير
            FlyoutGroup(
                key: "sales-tools",
                title: "مرتجعات وتلف وعرض السعر",
                icon: PackIconKind.ClipboardListOutline,
                accent: "#AD1457",
                accentLight: "#FCE4EC",
                [
                    ("مرتجع مبيعات", PackIconKind.KeyboardReturn, typeof(SalesInvoiceViewModel), ScreenPermissionRegistry.SalesReturn),
                    ("فاتورة تلف", PackIconKind.DeleteAlert, typeof(SalesInvoiceViewModel), ScreenPermissionRegistry.DamageInvoice),
                    ("فاتورة عرض سعر", PackIconKind.FileDocumentOutline, typeof(SalesInvoiceViewModel), ScreenPermissionRegistry.PriceQuote),
                    ("فواتير عرض السعر", PackIconKind.FileDocumentMultipleOutline, typeof(PriceQuotesReportViewModel), ScreenPermissionRegistry.PriceQuotesReport),
                    ("فحص السعر بالباركود", PackIconKind.BarcodeScan, typeof(BarcodePriceCheckViewModel), ScreenPermissionRegistry.BarcodePriceCheck),
                ]),
            FlyoutGroup(
                key: "inventory",
                title: "المنتجات والمخزون",
                icon: PackIconKind.PackageVariantClosed,
                accent: "#2E7D32",
                accentLight: "#E8F5E9",
                [
                    ("المنتجات", PackIconKind.PackageVariantClosed, typeof(ProductsViewModel), "Products"),
                    ("تصنيفات المنتجات", PackIconKind.TagMultiple, typeof(CategoriesViewModel), "Categories"),
                    ("طباعة الباركودات", PackIconKind.Barcode, typeof(BarcodePrintingViewModel), ScreenPermissionRegistry.BarcodePrinting),
                    ("أنواع التعبئة", PackIconKind.PackageVariant, typeof(PackagingTypesViewModel), "PackagingTypes"),
                    ("أنواع التسعير", PackIconKind.CashMultiple, typeof(PricingTypesViewModel), "PricingTypes"),
                    ("تسعير منتجات", PackIconKind.TagTextOutline, typeof(ProductPricingViewModel), "ProductPricing"),
                    ("تعديل أسعار المنتجات", PackIconKind.TagPlus, typeof(BulkProductPriceUpdateViewModel), ScreenPermissionRegistry.BulkProductPriceUpdate),
                    ("المخازن", PackIconKind.Warehouse, typeof(WarehousesViewModel), "Warehouses"),
                    ("الأرصدة الافتتاحية", PackIconKind.PackageVariantClosedPlus, typeof(OpeningStockViewModel), "OpeningStock"),
                    ("تسوية مخزنية", PackIconKind.TuneVerticalVariant, typeof(StockAdjustmentViewModel), "StockAdjustment"),
                    ("نقل مخازن", PackIconKind.TruckDelivery, typeof(WarehouseTransferViewModel), "Warehouses"),
                ]),
            FlyoutGroup(
                key: "partners",
                title: "العملاء والموردين",
                icon: PackIconKind.AccountGroup,
                accent: "#0277BD",
                accentLight: "#E1F5FE",
                [
                    ("العملاء", PackIconKind.AccountGroup, typeof(CustomersViewModel), "Customers"),
                    ("متابعات الزبائن", PackIconKind.BellRingOutline, typeof(CustomerFollowUpsViewModel), ScreenPermissionRegistry.CustomerFollowUps),
                    ("السواقين", PackIconKind.AccountHardHat, typeof(DriversViewModel), "Drivers"),
                    ("الموظفون", PackIconKind.BadgeAccountHorizontal, typeof(EmployeesViewModel), "Employees"),
                    ("كشف حساب موظف", PackIconKind.FileAccount, typeof(EmployeeStatementViewModel), "EmployeeStatement"),
                    ("الموردون", PackIconKind.Factory, typeof(SuppliersViewModel), "Suppliers"),
                    ("أرصدة العملاء الافتتاحية", PackIconKind.AccountCash, typeof(OpeningCustomerBalanceViewModel), "OpeningCustomerBalances"),
                    ("أرصدة الموردين الافتتاحية", PackIconKind.CashRefund, typeof(OpeningSupplierBalanceViewModel), "OpeningSupplierBalances"),
                    ("ملف الشخص", PackIconKind.AccountDetails, typeof(PersonProfileViewModel), "PersonProfile"),
                    ("أرشيف المستندات", PackIconKind.ArchiveOutline, typeof(DocumentArchiveViewModel), ScreenPermissionRegistry.DocumentArchive),
                ]),
            FlyoutGroup(
                key: "hr",
                title: "الموارد البشرية",
                icon: PackIconKind.AccountGroupOutline,
                accent: "#00695C",
                accentLight: "#E0F2F1",
                [
                    ("الموظفون", PackIconKind.BadgeAccountHorizontal, typeof(EmployeesViewModel), "Employees"),
                    ("كشف حساب موظف", PackIconKind.FileAccount, typeof(EmployeeStatementViewModel), "EmployeeStatement"),
                    ("الشيفتات وأوقات الدوام", PackIconKind.ClockOutline, typeof(HrShiftsViewModel), ScreenPermissionRegistry.HrShifts),
                    ("الحضور والانصراف", PackIconKind.Fingerprint, typeof(HrAttendanceViewModel), ScreenPermissionRegistry.HrAttendance),
                    ("الإجازات", PackIconKind.Beach, typeof(HrLeavesViewModel), ScreenPermissionRegistry.HrLeaves),
                    ("المكافآت والخصومات والإضافي", PackIconKind.PlusMinus, typeof(HrAdjustmentsViewModel), ScreenPermissionRegistry.HrAdjustments),
                    ("جدولة السلف والقروض", PackIconKind.CashClock, typeof(HrAdvanceSchedulesViewModel), ScreenPermissionRegistry.HrAdvanceSchedules),
                    ("كشف الرواتب الشهري", PackIconKind.CashMultiple, typeof(HrPayrollViewModel), ScreenPermissionRegistry.HrPayroll),
                    ("تقارير الموارد البشرية", PackIconKind.ChartBoxOutline, typeof(HrReportsViewModel), ScreenPermissionRegistry.HrReports),
                ]),
            FlyoutGroup(
                key: "product-offers",
                title: "عروض المنتجات",
                icon: PackIconKind.Sale,
                accent: "#E65100",
                accentLight: "#FFF8E1",
                [
                    ("إدارة العروض", PackIconKind.TagMultiple, typeof(ProductOffersViewModel), "ProductOffers"),
                ]),
            FlyoutGroup(
                key: "loyalty",
                title: "نظام الولاء",
                icon: PackIconKind.GiftOutline,
                accent: "#C62828",
                accentLight: "#FFEBEE",
                [
                    ("إعدادات الولاء", PackIconKind.TuneVariant, typeof(LoyaltySettingsViewModel), "LoyaltySettings"),
                    ("حسابات ولاء الزبائن", PackIconKind.AccountStar, typeof(LoyaltyAccountsViewModel), "LoyaltyAccounts"),
                    ("سجل حركات النقاط", PackIconKind.SwapVertical, typeof(LoyaltyLedgerViewModel), "LoyaltyLedger"),
                    ("تقرير ملخص الولاء", PackIconKind.ChartPie, typeof(LoyaltySummaryReportViewModel), "LoyaltyReports"),
                    ("أكثر الزبائن ولاءً", PackIconKind.Trophy, typeof(LoyaltyTopCustomersReportViewModel), "LoyaltyReports"),
                ]),
            FlyoutGroup(
                key: "sales-reps",
                title: "المندوبين",
                icon: PackIconKind.AccountTie,
                accent: "#1565C0",
                accentLight: "#E3F2FD",
                [
                    ("ملفات المندوبين", PackIconKind.AccountTie, typeof(SalesRepresentativesViewModel), "SalesRepresentatives"),
                    ("قواعد العمولة", PackIconKind.Percent, typeof(SalesRepCommissionRulesViewModel), "SalesRepCommissionRules"),
                    ("أهداف المندوبين", PackIconKind.Target, typeof(SalesRepTargetsViewModel), "SalesRepTargets"),
                    ("تحصيلات المندوبين", PackIconKind.CashMultiple, typeof(SalesRepCollectionsViewModel), "SalesRepCollections"),
                    ("كشف حساب المندوب", PackIconKind.FileDocumentOutline, typeof(SalesRepStatementViewModel), "SalesRepStatement"),
                    ("أداء المندوبين", PackIconKind.ChartBar, typeof(SalesRepPerformanceReportViewModel), "SalesRepPerformance"),
                    ("عملاء المندوب", PackIconKind.AccountGroup, typeof(SalesRepCustomersReportViewModel), "SalesRepCustomers"),
                ]),
            FlyoutGroup(
                key: "purchases",
                title: "المشتريات",
                icon: PackIconKind.CartArrowDown,
                accent: "#EF6C00",
                accentLight: "#FFF3E0",
                [
                    ("فاتورة مشتريات", PackIconKind.CartArrowDown, typeof(PurchaseInvoiceViewModel), "PurchaseInvoice"),
                    ("مرتجع مشتريات", PackIconKind.KeyboardReturn, typeof(PurchaseInvoiceViewModel), ScreenPermissionRegistry.PurchaseReturn),
                ]),
            FlyoutGroup(
                key: "installments",
                title: "الأقساط والتحصيل",
                icon: PackIconKind.CalendarMultipleCheck,
                accent: "#6A1B9A",
                accentLight: "#F3E5F5",
                [
                    ("فاتورة أقساط", PackIconKind.CalendarClock, typeof(InstallmentInvoiceViewModel), "InstallmentInvoice"),
                    ("لوحة التحصيل", PackIconKind.CashMultiple, typeof(CollectionDashboardViewModel), "Installments"),
                    ("الأقساط", PackIconKind.CalendarMultipleCheck, typeof(InstallmentsViewModel), "Installments"),
                    ("تسديد استقطاع المنصة", PackIconKind.FileExcel, typeof(PlatformDeductionSettlementViewModel), "Installments"),
                    ("أرصدة الأقساط الافتتاحية", PackIconKind.History, typeof(OpeningInstallmentBalanceViewModel), "OpeningInstallments"),
                ]),
            FlyoutGroup(
                key: "finance",
                title: "المالية والخزينة",
                icon: PackIconKind.Bank,
                accent: "#00838F",
                accentLight: "#E0F7FA",
                [
                    ("السندات", PackIconKind.FileDocumentOutline, typeof(VouchersViewModel), "Vouchers"),
                    ("المصاريف", PackIconKind.CashMinus, typeof(ExpenseViewModel), "Expenses"),
                    ("الإيرادات الأخرى", PackIconKind.CashPlus, typeof(OtherIncomeViewModel), "OtherIncome"),
                    ("القاصات والمصرف", PackIconKind.Bank, typeof(CashBankViewModel), "CashAndBank"),
                    ("صيرفة", PackIconKind.CurrencyUsd, typeof(CurrencyExchangeViewModel), "CurrencyExchange"),
                    ("رأس المال", PackIconKind.Cash, typeof(CapitalAdjustmentViewModel), "Capital"),
                ]),
            FlyoutGroup(
                key: "investors",
                title: "المستثمرون",
                icon: PackIconKind.TrendingUp,
                accent: "#558B2F",
                accentLight: "#F1F8E9",
                [
                    ("المستثمرون", PackIconKind.TrendingUp, typeof(InvestorsViewModel), "Investors"),
                    ("أرصدة المستثمرين الافتتاحية", PackIconKind.AccountCashOutline, typeof(OpeningInvestorsViewModel), "OpeningInvestors"),
                ]),

            new NavigationMenuItem
            {
                Title = "التقارير",
                IsMenuSectionLabel = true,
                ScreenName = ScreenPermissionRegistry.Reports
            }
        };

        items.AddRange(ReportMenuCatalog.CreateCategoryMenuItems());

        items.Add(FlyoutGroup(
            key: "system",
            title: "النظام والإعدادات",
            icon: PackIconKind.CogOutline,
            accent: "#455A64",
            accentLight: "#ECEFF1",
            [
                ("سجل العمليات", PackIconKind.History, typeof(AuditLogViewModel), "AuditLog"),
                ("المستخدمون", PackIconKind.AccountMultiple, typeof(UsersViewModel), "Users"),
                ("الفروع", PackIconKind.SourceBranch, typeof(BranchesViewModel), BranchPermissionScreens.Branches),
                ("الصلاحيات", PackIconKind.ShieldKey, typeof(PermissionsViewModel), "Permissions"),
                ("معالج النقل", PackIconKind.DatabaseImport, typeof(MigrationWizardViewModel), "DataImport"),
                ("إعدادات الميزات", PackIconKind.TuneVariant, typeof(BusinessFeaturesSettingsViewModel), "BusinessFeatures"),
                ("إعدادات الواجهة والميزات", PackIconKind.ViewDashboardVariant, typeof(InterfaceExperienceSettingsViewModel), ScreenPermissionRegistry.InterfaceExperience),
                ("إدارة ودجات سطح المكتب", PackIconKind.Widgets, typeof(DesktopWidgetsViewModel), ScreenPermissionRegistry.DesktopWidgets),
                ("أسعار الصرف", PackIconKind.CurrencyUsd, typeof(ExchangeRatesViewModel), "ExchangeRates"),
                ("إعدادات الحقول", PackIconKind.FormSelect, typeof(CustomFieldSettingsViewModel), "CustomFieldSettings"),
                ("إعدادات الطباعة", PackIconKind.PrinterSettings, typeof(PrintLayoutSettingsViewModel), "PrintSettings"),
                ("تصميم فواتير المبيعات", PackIconKind.FileDocumentEditOutline, typeof(ViewModels.InvoiceDesign.InvoiceTemplateDesignerViewModel), "InvoiceTemplateDesigner"),
                ("النسخ الاحتياطي", PackIconKind.DatabaseCog, typeof(BackupRestoreViewModel), "Backup"),
                ("ربط الحاسبات", PackIconKind.LanConnect, typeof(NetworkConnectionSettingsViewModel), ScreenPermissionRegistry.NetworkConnection),
                ("المزامنة السحابية", PackIconKind.CloudSync, typeof(CloudSyncSettingsViewModel), "CloudSync"),
                ("تحديث النظام", PackIconKind.CloudDownload, typeof(SystemUpdateViewModel), ScreenPermissionRegistry.SystemUpdate),
                ("تبديل النظام (مطور)", PackIconKind.DeveloperBoard, typeof(DeveloperSystemSwitchViewModel), ScreenPermissionRegistry.DeveloperSystem),
            ]));

        if (items.Count > 0)
            items[0].IsSelected = true;

        return items;
    }

    private static NavigationMenuItem Item(string title, PackIconKind icon, Type viewModelType, string screenName) =>
        new()
        {
            Title = title,
            Icon = icon,
            ViewModelType = viewModelType,
            ScreenName = screenName
        };

    private static NavigationMenuItem FlyoutGroup(
        string key,
        string title,
        PackIconKind icon,
        string accent,
        string accentLight,
        (string Title, PackIconKind Icon, Type Vm, string Screen)[] children)
    {
        var group = new NavigationMenuItem
        {
            Title = title,
            Icon = icon,
            IsReportCategory = true,
            CategoryKey = key,
            ScreenName = $"MenuGroup:{key}",
            CategoryAccentColor = accent,
            CategoryAccentLightColor = accentLight,
            FlyoutItemLabel = "شاشة"
        };

        foreach (var child in children)
        {
            group.Children.Add(new NavigationMenuItem
            {
                Title = child.Title,
                Icon = child.Icon,
                ViewModelType = child.Vm,
                ScreenName = child.Screen,
                IsSubItem = true
            });
        }

        return group;
    }
}
