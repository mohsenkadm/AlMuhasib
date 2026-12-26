using Qaid.Widgets.Models;

namespace Qaid.Widgets.Catalog;

/// <summary>كتالوج الودجات المتاحة. إضافة ودجت جديدة تتم هنا ثم في مزوّد البيانات.</summary>
public static class WidgetCatalog
{
    public static IReadOnlyList<WidgetDefinition> All { get; } =
    [
        Def(WidgetIds.TodaySales, "مبيعات اليوم", "إجمالي مبيعات اليوم مع مقارنة بالأمس.", WidgetCategory.Financial, WidgetKind.Kpi, "CashRegister", "#2E7D32", ["Reports", "SaleInvoice", "CashierPos", "DailyOperationsReport"], "Reports", "1,250,000", "مقابل أمس", group: WidgetGalleryGroup.SalesPurchases, chart: WidgetChartKind.Line, period: true),
        Def(WidgetIds.TodayNetProfit, "صافي أرباح اليوم", "صافي الربح حسب قائمة الدخل لليوم.", WidgetCategory.Financial, WidgetKind.Kpi, "ChartLine", "#1565C0", ["Reports"], "Reports", "320,000", "قائمة الدخل", group: WidgetGalleryGroup.ProfitExpenses, chart: WidgetChartKind.Sparkline),
        Def(WidgetIds.Receivables, "المستحقات والديون", "ديون العملاء الآجلة وأرصدة الأقساط غير المسددة.", WidgetCategory.Financial, WidgetKind.Kpi, "AccountCash", "#C62828", ["Reports", "Customers", "Installments"], "Customers", "4,800,000", "عملاء + أقساط", group: WidgetGalleryGroup.CustomersDebts),
        Def(WidgetIds.CashBoxes, "النقد في الصناديق", "مجموع أرصدة القاصات بالدينار.", WidgetCategory.Financial, WidgetKind.Kpi, "Safe", "#00796B", ["CashAndBank", "Reports"], "CashAndBank", "2,150,000", "كل الصناديق", group: WidgetGalleryGroup.CashCollections, chart: WidgetChartKind.Donut),
        Def(WidgetIds.SalesInvoiceCount, "فواتير المبيعات اليوم", "عدد فواتير المبيعات والأقساط والمرتجعات التشغيلية لليوم.", WidgetCategory.Financial, WidgetKind.Kpi, "FileDocument", "#1565C0", ["Reports", "SaleInvoice", "CashierPos"], "SaleInvoice", "18", "فاتورة", group: WidgetGalleryGroup.SalesPurchases, period: true),
        Def(WidgetIds.PurchaseInvoiceCount, "فواتير المشتريات اليوم", "عدد فواتير المشتريات ومرتجعاتها لليوم.", WidgetCategory.Financial, WidgetKind.Kpi, "CartArrowDown", "#6A1B9A", ["Reports", "PurchaseInvoice"], "PurchaseInvoice", "6", "فاتورة", group: WidgetGalleryGroup.SalesPurchases, period: true),
        Def(WidgetIds.TodayCollections, "المبالغ المحصّلة اليوم", "سندات القبض وتسديد الديون وتحصيل الأقساط لليوم.", WidgetCategory.Financial, WidgetKind.Kpi, "CashPlus", "#2E7D32", ["Reports", "Vouchers"], "Vouchers", "890,000", "تحصيل اليوم", group: WidgetGalleryGroup.CashCollections),
        Def(WidgetIds.OtherIncome, "الإيرادات الأخرى", "مجموع الإيرادات الأخرى المسجّلة اليوم.", WidgetCategory.Financial, WidgetKind.Kpi, "CashMultiple", "#00838F", ["OtherIncome", "Reports"], "OtherIncome", "75,000", "اليوم", group: WidgetGalleryGroup.ProfitExpenses, period: true),
        Def(WidgetIds.DailyExpenses, "المصروفات اليومية", "مجموع المصاريف المسجّلة اليوم.", WidgetCategory.Financial, WidgetKind.Kpi, "CashMinus", "#C2410C", ["Expenses", "Reports"], "Expenses", "120,000", "اليوم", group: WidgetGalleryGroup.ProfitExpenses, period: true),
        Def(WidgetIds.ProfitLossSummary, "ملخص الأرباح والخسائر", "مبيعات، تكلفة البضاعة، المصاريف، وصافي الربح لليوم.", WidgetCategory.Financial, WidgetKind.ProfitLoss, "ScaleBalance", "#1565C0", ["Reports"], "Reports", "صافي", "اليوم", WidgetSize.Large, WidgetGalleryGroup.Charts, WidgetChartKind.Donut),

        Def(WidgetIds.ProductCount, "أصناف المخازن", "عدد الأصناف التي لها رصيد في المخازن.", WidgetCategory.Inventory, WidgetKind.Kpi, "PackageVariant", "#1565C0", ["Warehouses", "Reports", "Products"], "Warehouses", "246", "صنف", group: WidgetGalleryGroup.Inventory),
        Def(WidgetIds.LowStock, "حد التنبيه", "الأصناف التي وصلت أو تجاوزت الحد الأدنى للمخزون.", WidgetCategory.Inventory, WidgetKind.List, "Alert", "#C62828", ["Warehouses", "Reports", "MinimumQuantityReport"], "MinimumQuantityReport", "12", "صنف", group: WidgetGalleryGroup.Inventory, chart: WidgetChartKind.Progress),
        Def(WidgetIds.NearOutOfStock, "قريبة من النفاد", "أصناف برصيد موجب ومنخفض وقريبة من النفاد.", WidgetCategory.Inventory, WidgetKind.List, "PackageDown", "#C2410C", ["Warehouses", "Reports"], "Warehouses", "7", "صنف", group: WidgetGalleryGroup.Inventory, chart: WidgetChartKind.Progress),
        Def(WidgetIds.LastStockMovements, "آخر حركات المخزون", "آخر حركات البيع والشراء والتلف والتحويل.", WidgetCategory.Inventory, WidgetKind.List, "SwapHorizontal", "#455A64", ["Warehouses", "Reports"], "Warehouses", "حركة", "آخر العمليات", WidgetSize.Large, WidgetGalleryGroup.Inventory),
        Def(WidgetIds.InventoryValue, "قيمة المخزون", "قيمة المخزون الحالية بنفس معادلة لوحة التحكم.", WidgetCategory.Inventory, WidgetKind.Kpi, "Warehouse", "#00695C", ["Warehouses", "Reports"], "Warehouses", "18,400,000", "قيمة حالية", group: WidgetGalleryGroup.Inventory),

        Def(WidgetIds.CustomerDebts, "ديون العملاء", "إجمالي ديون العملاء الآجلة وفق لوحة التحكم.", WidgetCategory.Parties, WidgetKind.Kpi, "AccountAlert", "#C62828", ["Customers", "Reports"], "Customers", "3,200,000", "آجل", group: WidgetGalleryGroup.CustomersDebts),
        Def(WidgetIds.SupplierPayables, "مستحقات الموردين", "إجمالي المبالغ المستحقة للموردين.", WidgetCategory.Parties, WidgetKind.Kpi, "Truck", "#6A1B9A", ["Suppliers", "Reports"], "Suppliers", "1,740,000", "مستحق", group: WidgetGalleryGroup.CustomersDebts),
        Def(WidgetIds.TopCustomers, "أفضل العملاء", "أعلى العملاء مبيعاً خلال آخر 30 يوماً.", WidgetCategory.Parties, WidgetKind.List, "AccountStar", "#1565C0", ["Reports", "Customers"], "Reports", "عملاء", "آخر 30 يوماً", group: WidgetGalleryGroup.Charts, chart: WidgetChartKind.Bar),
        Def(WidgetIds.LastCollections, "آخر عمليات التحصيل", "أحدث سندات القبض وتسديد الديون.", WidgetCategory.Parties, WidgetKind.List, "CashCheck", "#2E7D32", ["Vouchers", "Reports"], "Vouchers", "تحصيل", "آخر العمليات", group: WidgetGalleryGroup.CashCollections),
        Def(WidgetIds.DueFollowUps, "متابعات مستحقة", "العملاء الذين لديهم مواعيد متابعة مستحقة أو متأخرة.", WidgetCategory.Parties, WidgetKind.List, "CalendarAlert", "#AD1457", ["CustomerFollowUps"], "CustomerFollowUps", "5", "متابعة", group: WidgetGalleryGroup.CustomersDebts),

        Shortcut(WidgetIds.ShortcutPos, "الكاشير", "فتح شاشة البيع السريع.", "PointOfSale", "#1565C0", "CashierPos"),
        Shortcut(WidgetIds.ShortcutSaleInvoice, "فاتورة مبيعات", "فتح فاتورة مبيعات جديدة.", "CashRegister", "#2E7D32", "SaleInvoice"),
        Shortcut(WidgetIds.ShortcutPurchaseInvoice, "فاتورة مشتريات", "فتح فاتورة مشتريات جديدة.", "CartArrowDown", "#6A1B9A", "PurchaseInvoice"),
        Shortcut(WidgetIds.ShortcutAddProduct, "إضافة صنف", "فتح شاشة المنتجات.", "PackageVariantPlus", "#00838F", "Products"),
        Shortcut(WidgetIds.ShortcutAddCustomer, "إضافة زبون", "فتح شاشة العملاء.", "AccountPlus", "#1565C0", "Customers"),
        Shortcut(WidgetIds.ShortcutReceipt, "سند قبض", "فتح شاشة السندات.", "CashPlus", "#2E7D32", "Vouchers"),
        Shortcut(WidgetIds.ShortcutPayment, "سند صرف", "فتح شاشة السندات.", "CashMinus", "#C62828", "Vouchers"),
        Shortcut(WidgetIds.ShortcutReports, "التقارير", "فتح شاشة التقارير.", "ChartBox", "#455A64", "Reports"),
        Shortcut(WidgetIds.ShortcutWarehouses, "المخازن", "فتح شاشة المخازن.", "Warehouse", "#00695C", "Warehouses"),
        Shortcut(WidgetIds.ShortcutDashboard, "لوحة التحكم", "فتح لوحة التحكم.", "ViewDashboard", "#1565C0", "Dashboard"),
        Shortcut(WidgetIds.ShortcutSalesReturn, "مرتجع مبيعات", "فتح مرتجع مبيعات.", "KeyboardReturn", "#C62828", "SalesReturn"),
        Shortcut(WidgetIds.ShortcutPurchaseReturn, "مرتجع مشتريات", "فتح مرتجع مشتريات.", "KeyboardReturn", "#EF6C00", "PurchaseReturn"),
        Shortcut(WidgetIds.ShortcutPriceQuote, "عرض سعر", "فتح فاتورة عرض سعر.", "FileDocument", "#6A1B9A", "PriceQuote"),
        Shortcut(WidgetIds.ShortcutSuppliers, "الموردون", "فتح شاشة الموردين.", "Factory", "#6A1B9A", "Suppliers"),
        Shortcut(WidgetIds.ShortcutInstallments, "الأقساط", "فتح الأقساط ولوحة التحصيل.", "CalendarClock", "#6A1B9A", "Installments"),
        Shortcut(WidgetIds.ShortcutInstallmentInvoice, "فاتورة أقساط", "فتح فاتورة أقساط جديدة.", "CalendarClock", "#4527A0", "InstallmentInvoice"),
        Shortcut(WidgetIds.ShortcutExpenses, "المصاريف", "فتح شاشة المصاريف.", "CashMinus", "#C2410C", "Expenses"),
        Shortcut(WidgetIds.ShortcutCashBank, "القاصات", "فتح القاصات والمصرف.", "Bank", "#00796B", "CashAndBank"),
        Shortcut(WidgetIds.ShortcutOtherIncome, "إيرادات أخرى", "فتح الإيرادات الأخرى.", "CashPlus", "#00838F", "OtherIncome"),
        Shortcut(WidgetIds.ShortcutFollowUps, "المتابعات", "فتح متابعات الزبائن.", "Bell", "#AD1457", "CustomerFollowUps"),
        Shortcut(WidgetIds.ShortcutStockAdjustment, "تسوية مخزن", "فتح التسوية المخزنية.", "Tune", "#455A64", "StockAdjustment"),
        Shortcut(WidgetIds.ShortcutBarcodePrint, "طباعة باركود", "فتح طباعة الباركودات.", "Barcode", "#1565C0", "BarcodePrinting"),
        Shortcut(WidgetIds.ShortcutPriceCheck, "فحص السعر", "فتح فحص السعر بالباركود.", "BarcodeScan", "#00838F", "BarcodePriceCheck"),
        Shortcut(WidgetIds.ShortcutSalesReport, "تقرير المبيعات", "فتح تقرير المبيعات.", "ChartLine", "#2E7D32", "SalesReport", "Reports"),
        Shortcut(WidgetIds.ShortcutProfitReport, "تقرير الأرباح", "فتح تقرير الأرباح.", "TrendingUp", "#1565C0", "ProfitReport", "Reports"),
        Shortcut(WidgetIds.ShortcutCustomerStatement, "كشف عميل", "فتح كشف حساب عميل.", "AccountCash", "#0277BD", "CustomerStatement", "Reports"),
        Shortcut(WidgetIds.ShortcutDailyReport, "التقرير اليومي", "فتح التقرير اليومي.", "Clipboard", "#455A64", "DailyOperationsReport"),
        Shortcut(WidgetIds.ShortcutProfitLoss, "أرباح وخسائر", "فتح تقرير الأرباح والخسائر.", "ScaleBalance", "#1565C0", "ProfitAndLossReport", "Reports"),
        Shortcut(WidgetIds.ShortcutMaintenance, "الصيانة", "فتح صيانة الأجهزة.", "Repair", "#455A64", "Maintenance"),
        Shortcut(WidgetIds.ShortcutEmployees, "الموظفون", "فتح شاشة الموظفين.", "People", "#0277BD", "Employees"),
        Shortcut(WidgetIds.ShortcutMinimumQuantity, "حد التنبيه", "فتح تقرير كميات الحد الأدنى.", "Alert", "#C62828", "MinimumQuantityReport"),
    ];

    public static WidgetDefinition? Find(string id) =>
        All.FirstOrDefault(w => string.Equals(w.Id, id, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<WidgetGalleryGroup> GalleryGroups { get; } =
    [
        WidgetGalleryGroup.FinancialStats,
        WidgetGalleryGroup.SalesPurchases,
        WidgetGalleryGroup.ProfitExpenses,
        WidgetGalleryGroup.Inventory,
        WidgetGalleryGroup.CustomersDebts,
        WidgetGalleryGroup.CashCollections,
        WidgetGalleryGroup.Shortcuts,
        WidgetGalleryGroup.Charts
    ];

    public static string CategoryLabel(WidgetCategory category) => category switch
    {
        WidgetCategory.Financial => "مالية وإحصائية",
        WidgetCategory.Inventory => "المخازن",
        WidgetCategory.Parties => "العملاء والموردون",
        WidgetCategory.Shortcuts => "اختصارات سريعة",
        _ => category.ToString()
    };

    public static string GalleryGroupLabel(WidgetGalleryGroup group) => group switch
    {
        WidgetGalleryGroup.FinancialStats => "الإحصائيات المالية",
        WidgetGalleryGroup.SalesPurchases => "المبيعات والمشتريات",
        WidgetGalleryGroup.ProfitExpenses => "الأرباح والمصروفات",
        WidgetGalleryGroup.Inventory => "المخازن والأصناف",
        WidgetGalleryGroup.CustomersDebts => "العملاء والديون",
        WidgetGalleryGroup.CashCollections => "الصناديق والتحصيل",
        WidgetGalleryGroup.Shortcuts => "الاختصارات السريعة",
        WidgetGalleryGroup.Charts => "الرسوم البيانية",
        _ => group.ToString()
    };

    public static string PeriodLabel(WidgetPeriod period) => period switch
    {
        WidgetPeriod.Yesterday => "أمس",
        WidgetPeriod.Last7Days => "آخر 7 أيام",
        WidgetPeriod.Last30Days => "آخر 30 يوماً",
        _ => "اليوم"
    };

    public static bool MatchesGalleryGroup(WidgetDefinition def, WidgetGalleryGroup? group)
    {
        if (group is null)
            return true;
        if (group == WidgetGalleryGroup.Charts)
            return def.ChartKind != WidgetChartKind.None || def.GalleryGroup == WidgetGalleryGroup.Charts;
        if (group == WidgetGalleryGroup.FinancialStats)
            return def.Category == WidgetCategory.Financial || def.GalleryGroup == WidgetGalleryGroup.FinancialStats;
        return def.GalleryGroup == group;
    }

    private static WidgetDefinition Def(
        string id, string title, string description, WidgetCategory category, WidgetKind kind,
        string icon, string accent, string[] screens, string? target, string preview, string hint,
        WidgetSize size = WidgetSize.Medium,
        WidgetGalleryGroup group = WidgetGalleryGroup.FinancialStats,
        WidgetChartKind chart = WidgetChartKind.None,
        bool period = false) => new()
    {
        Id = id,
        Title = title,
        Description = description,
        Category = category,
        GalleryGroup = group,
        Kind = kind,
        ChartKind = chart,
        SupportsPeriod = period,
        Icon = icon,
        Accent = accent,
        RequiredScreens = screens,
        TargetScreen = target,
        PreviewValue = preview,
        PreviewHint = hint,
        DefaultSize = size
    };

    private static WidgetDefinition Shortcut(string id, string title, string description, string icon, string accent, string screen, string? permission = null) => new()
    {
        Id = id,
        Title = title,
        Description = description,
        Category = WidgetCategory.Shortcuts,
        GalleryGroup = WidgetGalleryGroup.Shortcuts,
        Kind = WidgetKind.Shortcuts,
        Icon = icon,
        Accent = accent,
        RequiredScreens = [permission ?? screen],
        TargetScreen = screen,
        PreviewValue = title,
        PreviewHint = "اختصار",
        DefaultSize = WidgetSize.Small,
        AllowedSizes = [WidgetSize.Small, WidgetSize.Medium]
    };
}
