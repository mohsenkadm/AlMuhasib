namespace Qaid.Widgets.Models;

public enum WidgetCategory
{
    Financial,
    Inventory,
    Parties,
    Shortcuts
}

public enum WidgetGalleryGroup
{
    FinancialStats,
    SalesPurchases,
    ProfitExpenses,
    Inventory,
    CustomersDebts,
    CashCollections,
    Shortcuts,
    Charts
}

public enum WidgetDisplayStyle
{
    Fluent,
    Compact,
    Emphasis
}

public enum WidgetPeriod
{
    Today,
    Yesterday,
    Last7Days,
    Last30Days
}

public enum WidgetChartKind
{
    None,
    Sparkline,
    Line,
    Bar,
    Donut,
    Progress
}

public enum WidgetKind
{
    Kpi,
    List,
    ProfitLoss,
    Shortcuts
}

public enum WidgetSize
{
    Small,
    Medium,
    Large
}

public enum WidgetGlassMode
{
    Acrylic,
    Transparent
}

public enum WidgetRefreshMode
{
    TwoMinutes,
    FiveMinutes,
    TenMinutes,
    Manual
}

public enum WidgetLayerMode
{
    AboveWindows,
    BehindWindows
}
