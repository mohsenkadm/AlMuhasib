using System.Text.Json.Serialization;

namespace AlMuhasib.Core.Models.MonthlyBusinessStory;

public enum StoryPeriodKind
{
    Week,
    Month,
    Year
}

public enum StorySlideKind
{
    Opening,
    TotalSales,
    DailySales,
    TopProducts,
    GoldenCustomer,
    Debts,
    Purchases,
    Expenses,
    CashFlow,
    PaymentMix,
    PeakHours,
    Inventory,
    NetProfit,
    Closing
}

public sealed class MonthlyBusinessStoryOptions
{
    private int _slideDurationSeconds = 5;

    public bool AutoPlay { get; set; } = true;
    public bool ReduceMotion { get; set; }
    public int SlideDurationSeconds
    {
        get => _slideDurationSeconds;
        set => _slideDurationSeconds = Math.Clamp(value, 3, 12);
    }

    public bool AllowExport { get; set; } = true;
    public bool AutoShowOnMonthStart { get; set; }

    public MonthlyBusinessStoryOptions Clone() => new()
    {
        AutoPlay = AutoPlay,
        ReduceMotion = ReduceMotion,
        SlideDurationSeconds = SlideDurationSeconds,
        AllowExport = AllowExport,
        AutoShowOnMonthStart = AutoShowOnMonthStart
    };
}

public sealed class MonthlyBusinessStoryQuery
{
    public StoryPeriodKind PeriodKind { get; set; } = StoryPeriodKind.Month;
    public DateTime? AnchorDate { get; set; }
    public bool IncludeProfitAccess { get; set; }
}

public sealed class MonthlyBusinessStoryResult
{
    public string CompanyName { get; set; } = string.Empty;
    public byte[]? LogoBytes { get; set; }
    public StoryPeriodKind PeriodKind { get; set; }
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public string TitleArabic { get; set; } = string.Empty;
    public DateTime PreviousFrom { get; set; }
    public DateTime PreviousTo { get; set; }
    public List<StorySlide> Slides { get; set; } = [];
    public MonthlyBusinessStoryTimings Timings { get; set; } = new();
}

public sealed class MonthlyBusinessStoryTimings
{
    public long LoadMilliseconds { get; set; }
    public bool FromCache { get; set; }
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$slide")]
[JsonDerivedType(typeof(OpeningSlide), "opening")]
[JsonDerivedType(typeof(TotalSalesSlide), "totalSales")]
[JsonDerivedType(typeof(DailySalesSlide), "dailySales")]
[JsonDerivedType(typeof(TopProductsSlide), "topProducts")]
[JsonDerivedType(typeof(GoldenCustomerSlide), "goldenCustomer")]
[JsonDerivedType(typeof(DebtsSlide), "debts")]
[JsonDerivedType(typeof(PurchasesSlide), "purchases")]
[JsonDerivedType(typeof(ExpensesSlide), "expenses")]
[JsonDerivedType(typeof(CashFlowSlide), "cashFlow")]
[JsonDerivedType(typeof(PaymentMixSlide), "paymentMix")]
[JsonDerivedType(typeof(PeakHoursSlide), "peakHours")]
[JsonDerivedType(typeof(InventorySlide), "inventory")]
[JsonDerivedType(typeof(NetProfitSlide), "netProfit")]
[JsonDerivedType(typeof(ClosingSlide), "closing")]
public abstract class StorySlide
{
    public abstract StorySlideKind Kind { get; }
}

public sealed class OpeningSlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.Opening;
    public string CompanyName { get; set; } = string.Empty;
    public byte[]? LogoBytes { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
}

public sealed class TotalSalesSlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.TotalSales;
    public decimal NetSalesIqd { get; set; }
    public decimal NetSalesUsd { get; set; }
    public decimal PreviousNetSalesIqd { get; set; }
    public decimal? ChangePercent { get; set; }
    public int InvoiceCount { get; set; }
    public bool HasUsd { get; set; }
}

public sealed class DailySalesSlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.DailySales;
    public List<DailyPoint> Daily { get; set; } = [];
    public DateTime? BestDay { get; set; }
    public decimal BestAmount { get; set; }
    public List<DailyPoint>? PreviousDaily { get; set; }
}

public sealed class DailyPoint
{
    public DateTime Date { get; set; }
    public decimal Amount { get; set; }
}

public sealed class TopProductsSlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.TopProducts;
    public List<ProductStoryItem> Products { get; set; } = [];
}

public sealed class ProductStoryItem
{
    public string Name { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal Revenue { get; set; }
    public decimal SharePercent { get; set; }
    public byte[]? ImageBytes { get; set; }
}

public sealed class GoldenCustomerSlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.GoldenCustomer;
    public string Name { get; set; } = string.Empty;
    public string Initials { get; set; } = string.Empty;
    public int InvoiceCount { get; set; }
    public decimal TotalPurchases { get; set; }
    public byte[]? ImageBytes { get; set; }
}

public sealed class DebtsSlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.Debts;
    public decimal CurrentReceivables { get; set; }
    public decimal CollectedInPeriod { get; set; }
    public decimal CreditSalesInPeriod { get; set; }
    public decimal PreviousReceivables { get; set; }
    public decimal? ChangePercent { get; set; }
    public string PositiveMessage { get; set; } = string.Empty;
}

public sealed class PurchasesSlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.Purchases;
    public decimal TotalPurchasesIqd { get; set; }
    public decimal TotalPurchasesUsd { get; set; }
    public int InvoiceCount { get; set; }
    public decimal AverageInvoice { get; set; }
    public bool HasUsd { get; set; }
    public List<NameAmountStoryItem> TopSuppliers { get; set; } = [];
}

public sealed class ExpensesSlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.Expenses;
    public decimal TotalExpenses { get; set; }
    public string TopExpenseType { get; set; } = string.Empty;
    public List<NameAmountStoryItem> ByType { get; set; } = [];
}

public sealed class CashFlowSlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.CashFlow;
    public decimal TotalIncoming { get; set; }
    public decimal TotalOutgoing { get; set; }
    public decimal NetFlow { get; set; }
    public decimal CurrentBalance { get; set; }
}

public sealed class PaymentMixSlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.PaymentMix;
    public decimal TotalSales { get; set; }
    public decimal CashSales { get; set; }
    public decimal CreditSales { get; set; }
    public decimal InstallmentSales { get; set; }
    public List<NameAmountStoryItem> Methods { get; set; } = [];
}

public sealed class PeakHoursSlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.PeakHours;
    public List<NameAmountStoryItem> Hours { get; set; } = [];
    public string? BusiestHour { get; set; }
    public decimal BusiestAmount { get; set; }
}

public sealed class NameAmountStoryItem
{
    public string Name { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal SharePercent { get; set; }
}

public sealed class InventorySlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.Inventory;
    public List<LowStockItem> Items { get; set; } = [];
    public bool IsHealthy { get; set; }
}

public sealed class LowStockItem
{
    public string Name { get; set; } = string.Empty;
    public decimal Qty { get; set; }
    public decimal MinQty { get; set; }
    public bool IsCritical { get; set; }
}

public sealed class NetProfitSlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.NetProfit;
    public decimal NetProfit { get; set; }
    public decimal ProfitMargin { get; set; }
    public decimal PreviousNetProfit { get; set; }
    public decimal? ChangePercent { get; set; }
    public bool IsBestHistorical { get; set; }
}

public sealed class ClosingSlide : StorySlide
{
    public override StorySlideKind Kind => StorySlideKind.Closing;
    public decimal NetSales { get; set; }
    public int InvoiceCount { get; set; }
    public decimal? NetProfitNullable { get; set; }
    public int? ActiveCustomersNullable { get; set; }
    public bool CanViewProfit { get; set; }
}

public readonly record struct StoryPeriodRange(DateTime From, DateTime To);

public static class MonthlyBusinessStoryPeriodHelper
{
    private static readonly string[] IraqiMonthNames =
    [
        "كانون الثاني", "شباط", "آذار", "نيسان", "أيار", "حزيران",
        "تموز", "آب", "أيلول", "تشرين الأول", "تشرين الثاني", "كانون الأول"
    ];

    public static StoryPeriodRange Resolve(StoryPeriodKind kind, DateTime? anchorDate = null)
    {
        var anchor = (anchorDate ?? DateTime.Today).Date;
        return kind switch
        {
            StoryPeriodKind.Week => ResolveWeek(anchor),
            StoryPeriodKind.Year => new StoryPeriodRange(
                new DateTime(anchor.Year, 1, 1),
                new DateTime(anchor.Year, 12, 31)),
            _ => new StoryPeriodRange(
                new DateTime(anchor.Year, anchor.Month, 1),
                new DateTime(anchor.Year, anchor.Month, DateTime.DaysInMonth(anchor.Year, anchor.Month)))
        };
    }

    public static StoryPeriodRange Previous(StoryPeriodRange current)
    {
        var previousTo = current.From.AddDays(-1);
        return new StoryPeriodRange(previousTo - (current.To - current.From), previousTo);
    }

    public static string ArabicMonthName(int month) =>
        month is >= 1 and <= 12 ? IraqiMonthNames[month - 1] : string.Empty;

    public static string Title(StoryPeriodKind kind, StoryPeriodRange range) => kind switch
    {
        StoryPeriodKind.Year => "حصاد السنة",
        StoryPeriodKind.Week => "أسبوع بالأرقام",
        _ => $"شهر {ArabicMonthName(range.From.Month)} بالأرقام"
    };

    private static StoryPeriodRange ResolveWeek(DateTime anchor)
    {
        // الأسبوع العراقي يبدأ يوم السبت.
        var daysSinceSaturday = ((int)anchor.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7;
        var from = anchor.AddDays(-daysSinceSaturday);
        return new StoryPeriodRange(from, from.AddDays(6));
    }
}

public sealed class MonthlyBusinessStoryAggregates
{
    public string CompanyName { get; set; } = string.Empty;
    public byte[]? LogoBytes { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public decimal NetSalesIqd { get; set; }
    public decimal NetSalesUsd { get; set; }
    public decimal PreviousNetSalesIqd { get; set; }
    public int InvoiceCount { get; set; }
    public List<DailyPoint> DailySales { get; set; } = [];
    public List<DailyPoint>? PreviousDailySales { get; set; }
    public List<ProductStoryItem> TopProducts { get; set; } = [];
    public string? GoldenCustomerName { get; set; }
    public int GoldenCustomerInvoiceCount { get; set; }
    public decimal GoldenCustomerPurchases { get; set; }
    public byte[]? GoldenCustomerImageBytes { get; set; }
    public decimal CurrentReceivables { get; set; }
    public decimal CollectedInPeriod { get; set; }
    public decimal CreditSalesInPeriod { get; set; }
    public decimal PreviousReceivables { get; set; }
    public bool HasPreviousReceivablesComparison { get; set; }
    public List<LowStockItem> LowStockItems { get; set; } = [];
    public bool HasProfitData { get; set; }
    public decimal NetProfit { get; set; }
    public decimal ProfitMargin { get; set; }
    public decimal PreviousNetProfit { get; set; }
    public List<decimal> CompleteHistoricalMonthlyProfits { get; set; } = [];
    /// <summary>يُفعّل إعلان أفضل ربح تاريخي لفترات الشهر المكتملة فقط.</summary>
    public bool AllowBestHistoricalProfit { get; set; }
    public int? ActiveCustomers { get; set; }

    public decimal TotalPurchasesIqd { get; set; }
    public decimal TotalPurchasesUsd { get; set; }
    public int PurchaseInvoiceCount { get; set; }
    public decimal AveragePurchaseInvoice { get; set; }
    public List<NameAmountStoryItem> TopSuppliers { get; set; } = [];

    public decimal TotalExpenses { get; set; }
    public string TopExpenseType { get; set; } = string.Empty;
    public List<NameAmountStoryItem> ExpensesByType { get; set; } = [];

    public decimal CashIncoming { get; set; }
    public decimal CashOutgoing { get; set; }
    public decimal CashNetFlow { get; set; }
    public decimal CashCurrentBalance { get; set; }
    public bool HasCashFlowData { get; set; }

    public decimal PaymentTotalSales { get; set; }
    public decimal PaymentCashSales { get; set; }
    public decimal PaymentCreditSales { get; set; }
    public decimal PaymentInstallmentSales { get; set; }
    public List<NameAmountStoryItem> PaymentMethods { get; set; } = [];

    public List<NameAmountStoryItem> PeakHours { get; set; } = [];
}

public static class MonthlyStorySeenKeys
{
    public static string Build(int userId, StoryPeriodKind periodKind, DateTime anchorFrom, StorySlideKind slideKind) =>
        $"{userId}:{periodKind}:{anchorFrom:yyyy-MM}:{slideKind}";
}

public static class MonthlyBusinessStorySlidePlanner
{
    /// <summary>
    /// هيكل شرائح كامل أثناء التحميل حتى يعمل التنقل وشريط التقدّم من أول إطار.
    /// </summary>
    public static List<StorySlide> CreateLoadingSkeleton(
        string companyName,
        byte[]? logoBytes,
        string title,
        string subtitle,
        bool includeProfitAccess)
    {
        var slides = new List<StorySlide>
        {
            new OpeningSlide
            {
                CompanyName = companyName,
                LogoBytes = logoBytes,
                Title = title,
                Subtitle = subtitle
            },
            new TotalSalesSlide(),
            new DailySalesSlide(),
            new TopProductsSlide(),
            new GoldenCustomerSlide { Name = "…", Initials = "…" },
            new DebtsSlide()
        };

        if (includeProfitAccess)
        {
            slides.Add(new PurchasesSlide());
            slides.Add(new ExpensesSlide());
            slides.Add(new CashFlowSlide());
            slides.Add(new PaymentMixSlide());
        }

        slides.Add(new PeakHoursSlide());
        slides.Add(new InventorySlide { IsHealthy = true });

        if (includeProfitAccess)
            slides.Add(new NetProfitSlide());

        slides.Add(new ClosingSlide { CanViewProfit = includeProfitAccess });
        return slides;
    }

    public static List<StorySlide> Plan(
        MonthlyBusinessStoryAggregates data,
        bool includeProfitAccess)
    {
        ArgumentNullException.ThrowIfNull(data);

        var slides = new List<StorySlide>
        {
            new OpeningSlide
            {
                CompanyName = data.CompanyName,
                LogoBytes = data.LogoBytes,
                Title = data.Title,
                Subtitle = data.Subtitle
            }
        };

        if (data.NetSalesIqd != 0 || data.NetSalesUsd != 0 || data.InvoiceCount != 0)
        {
            slides.Add(new TotalSalesSlide
            {
                NetSalesIqd = data.NetSalesIqd,
                NetSalesUsd = data.NetSalesUsd,
                PreviousNetSalesIqd = data.PreviousNetSalesIqd,
                ChangePercent = PercentChange.Calculate(data.NetSalesIqd, data.PreviousNetSalesIqd),
                InvoiceCount = data.InvoiceCount,
                HasUsd = data.NetSalesUsd != 0
            });
        }

        if (data.DailySales.Count > 0)
        {
            var best = data.DailySales.OrderByDescending(x => x.Amount).First();
            slides.Add(new DailySalesSlide
            {
                Daily = data.DailySales,
                BestDay = best.Date,
                BestAmount = best.Amount,
                PreviousDaily = data.PreviousDailySales
            });
        }

        if (data.TopProducts.Count > 0)
            slides.Add(new TopProductsSlide { Products = data.TopProducts.Take(3).ToList() });

        if (!string.IsNullOrWhiteSpace(data.GoldenCustomerName))
        {
            slides.Add(new GoldenCustomerSlide
            {
                Name = data.GoldenCustomerName,
                Initials = Initials(data.GoldenCustomerName),
                InvoiceCount = data.GoldenCustomerInvoiceCount,
                TotalPurchases = data.GoldenCustomerPurchases,
                ImageBytes = data.GoldenCustomerImageBytes
            });
        }

        if (data.CurrentReceivables != 0
            || data.CollectedInPeriod != 0
            || data.CreditSalesInPeriod != 0
            || data.HasPreviousReceivablesComparison)
        {
            var change = PercentChange.Calculate(data.CurrentReceivables, data.PreviousReceivables);
            slides.Add(new DebtsSlide
            {
                CurrentReceivables = data.CurrentReceivables,
                CollectedInPeriod = data.CollectedInPeriod,
                CreditSalesInPeriod = data.CreditSalesInPeriod,
                PreviousReceivables = data.PreviousReceivables,
                ChangePercent = change,
                PositiveMessage = BuildDebtsMessage(change, data.CollectedInPeriod)
            });
        }

        if (includeProfitAccess
            && (data.TotalPurchasesIqd != 0 || data.TotalPurchasesUsd != 0 || data.PurchaseInvoiceCount != 0))
        {
            slides.Add(new PurchasesSlide
            {
                TotalPurchasesIqd = data.TotalPurchasesIqd,
                TotalPurchasesUsd = data.TotalPurchasesUsd,
                InvoiceCount = data.PurchaseInvoiceCount,
                AverageInvoice = data.AveragePurchaseInvoice,
                HasUsd = data.TotalPurchasesUsd != 0,
                TopSuppliers = data.TopSuppliers.Take(3).ToList()
            });
        }

        if (includeProfitAccess && (data.TotalExpenses != 0 || data.ExpensesByType.Count > 0))
        {
            slides.Add(new ExpensesSlide
            {
                TotalExpenses = data.TotalExpenses,
                TopExpenseType = data.TopExpenseType,
                ByType = data.ExpensesByType.Take(5).ToList()
            });
        }

        if (includeProfitAccess && data.HasCashFlowData)
        {
            slides.Add(new CashFlowSlide
            {
                TotalIncoming = data.CashIncoming,
                TotalOutgoing = data.CashOutgoing,
                NetFlow = data.CashNetFlow,
                CurrentBalance = data.CashCurrentBalance
            });
        }

        if (includeProfitAccess
            && (data.PaymentMethods.Count > 0
                || data.PaymentCashSales != 0
                || data.PaymentCreditSales != 0
                || data.PaymentInstallmentSales != 0))
        {
            slides.Add(new PaymentMixSlide
            {
                TotalSales = data.PaymentTotalSales,
                CashSales = data.PaymentCashSales,
                CreditSales = data.PaymentCreditSales,
                InstallmentSales = data.PaymentInstallmentSales,
                Methods = data.PaymentMethods.Take(5).ToList()
            });
        }

        if (data.PeakHours.Count > 0)
        {
            var busiest = data.PeakHours.OrderByDescending(x => x.Amount).First();
            slides.Add(new PeakHoursSlide
            {
                Hours = data.PeakHours.Take(6).ToList(),
                BusiestHour = busiest.Name,
                BusiestAmount = busiest.Amount
            });
        }

        slides.Add(new InventorySlide
        {
            Items = data.LowStockItems,
            IsHealthy = data.LowStockItems.Count == 0
        });

        if (includeProfitAccess && data.HasProfitData)
        {
            var historical = data.CompleteHistoricalMonthlyProfits;
            slides.Add(new NetProfitSlide
            {
                NetProfit = data.NetProfit,
                ProfitMargin = data.ProfitMargin,
                PreviousNetProfit = data.PreviousNetProfit,
                ChangePercent = PercentChange.Calculate(data.NetProfit, data.PreviousNetProfit),
                IsBestHistorical = data.AllowBestHistoricalProfit
                    && historical.Count >= 3
                    && data.NetProfit > historical.Max()
            });
        }

        slides.Add(new ClosingSlide
        {
            NetSales = data.NetSalesIqd,
            InvoiceCount = data.InvoiceCount,
            NetProfitNullable = includeProfitAccess && data.HasProfitData ? data.NetProfit : null,
            ActiveCustomersNullable = data.ActiveCustomers,
            CanViewProfit = includeProfitAccess
        });

        return slides;
    }

    private static string BuildDebtsMessage(decimal? change, decimal collected) =>
        change < 0
            ? "انخفضت مستحقات العملاء مقارنة بالفترة السابقة — أداء تحصيل ممتاز"
            : change > 0
                ? "ارتفعت المستحقات قليلاً — راقب التحصيل بهدوء دون قلق"
                : collected > 0
                    ? "تحصيلات العملاء مستمرة"
                    : string.Empty;

    private static string Initials(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Concat(words.Take(2).Select(x => char.ToUpperInvariant(x[0])));
    }
}

public static class PercentChange
{
    public static decimal? Calculate(decimal current, decimal previous) =>
        previous == 0 ? null : (current - previous) / Math.Abs(previous) * 100m;
}
