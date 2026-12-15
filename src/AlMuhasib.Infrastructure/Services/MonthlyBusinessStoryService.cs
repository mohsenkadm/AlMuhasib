using System.Collections.Concurrent;
using System.Diagnostics;
using AlMuhasib.Core;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.MonthlyBusinessStory;
using AlMuhasib.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AlMuhasib.Infrastructure.Services;

public sealed class MonthlyBusinessStoryService : IMonthlyBusinessStoryService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(8);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ConcurrentDictionary<StoryCacheKey, CacheEntry> _cache = new();

    public MonthlyBusinessStoryService(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
        MonthlyBusinessStoryCacheHub.Invalidate = InvalidateCache;
    }

    public async Task<MonthlyBusinessStoryResult> GetStoryAsync(
        MonthlyBusinessStoryQuery query,
        CancellationToken cancellationToken = default,
        IProgress<MonthlyBusinessStoryResult>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        var range = MonthlyBusinessStoryPeriodHelper.Resolve(query.PeriodKind, query.AnchorDate);
        var previous = MonthlyBusinessStoryPeriodHelper.Previous(range);
        var key = new StoryCacheKey(
            query.PeriodKind, range.From, range.To, query.IncludeProfitAccess);

        if (_cache.TryGetValue(key, out var cached)
            && DateTimeOffset.UtcNow - cached.CreatedAt < CacheDuration)
        {
            cached.Result.Timings.FromCache = true;
            return CloneResult(cached.Result, fromCache: true);
        }

        var stopwatch = Stopwatch.StartNew();
        var branding = PrintBrandingProvider.Current;
        var companyName = branding.CompanyName ?? string.Empty;
        var logo = branding.HasThermalLogo
            ? branding.ThermalLogoData
            : branding.ShowHeaderImage ? branding.HeaderImageData : null;

        // ── الموجة السريعة: كافية لفتح القصة فوراً ──
        var currentDailyTask = RunReport(
            r => r.GetDailySalesReportAsync(range.From, range.To, null, null), cancellationToken);
        var previousDailyTask = RunReport(
            r => r.GetDailySalesReportAsync(previous.From, previous.To, null, null), cancellationToken);
        var topProductsTask = RunReport(
            r => r.GetTopProductsReportAsync(range.From, range.To, null, 3, true), cancellationToken);
        var workSummaryTask = RunReport(
            r => r.GetWorkSummaryAsync(range.From, range.To), cancellationToken);
        var minimumQuantityTask = RunReport(
            r => r.GetMinimumQuantityReportAsync(null, null, MinimumQuantityFilter.BelowMinimum),
            cancellationToken);
        var debtsTask = LoadDebtsSnapshotAsync(range.To, previous.To, range.From, range.To, cancellationToken);

        await Task.WhenAll(
            currentDailyTask,
            previousDailyTask,
            topProductsTask,
            workSummaryTask,
            minimumQuantityTask,
            debtsTask).WaitAsync(cancellationToken);

        var currentDaily = await currentDailyTask;
        var previousDaily = await previousDailyTask;
        var topProducts = await topProductsTask;
        var workSummary = await workSummaryTask;
        var minimumQuantity = await minimumQuantityTask;
        var debts = await debtsTask;

        var aggregates = BuildBaseAggregates(
            companyName,
            logo,
            query.PeriodKind,
            range,
            currentDaily,
            previousDaily,
            topProducts,
            workSummary,
            minimumQuantity,
            debts);

        // إثراء خفيف من نفس تقارير الموجة السريعة (بدون استعلامات إضافية ثقيلة).
        ApplyPaymentMixFromDaily(aggregates, currentDaily);
        ApplyPeakHours(aggregates, workSummary);

        var partial = BuildResult(query, range, previous, aggregates, stopwatch.ElapsedMilliseconds);
        progress?.Report(CloneResult(partial, fromCache: false));

        // ── الموجة الثقيلة: ربح / مشتريات / مصروفات / صندوق ──
        if (query.IncludeProfitAccess)
        {
            var currentProfitTask = RunReport(
                r => r.GetProfitReportAsync(range.From, range.To), cancellationToken);
            var previousProfitTask = RunReport(
                r => r.GetProfitReportAsync(previous.From, previous.To), cancellationToken);
            var purchasesTask = RunReport(
                r => r.GetPurchasesReportAsync(range.From, range.To, null, null), cancellationToken);
            var expensesTask = RunReport(
                r => r.GetExpensesReportAsync(range.From, range.To, null, null), cancellationToken);
            var cashTask = LoadCashFlowTotalsAsync(range.From, range.To, cancellationToken);

            await Task.WhenAll(
                currentProfitTask,
                previousProfitTask,
                purchasesTask,
                expensesTask,
                cashTask).WaitAsync(cancellationToken);

            ApplyFinancialWave(
                aggregates,
                await currentProfitTask,
                await previousProfitTask,
                await purchasesTask,
                await expensesTask,
                await cashTask);
        }

        var result = BuildResult(query, range, previous, aggregates, stopwatch.ElapsedMilliseconds);
        _cache[key] = new CacheEntry(DateTimeOffset.UtcNow, result);
        RemoveExpiredEntries();
        return CloneResult(result, fromCache: false);
    }

    public void InvalidateCache() => _cache.Clear();

    private static MonthlyBusinessStoryAggregates BuildBaseAggregates(
        string companyName,
        byte[]? logo,
        StoryPeriodKind periodKind,
        StoryPeriodRange range,
        DailySalesReportResult? currentDaily,
        DailySalesReportResult? previousDaily,
        TopProductsReportResult? topProducts,
        WorkSummaryReportResult? workSummary,
        MinimumQuantityReportResult? minimumQuantity,
        DebtsSnapshot debts)
    {
        var goldenCustomer = workSummary?.TopCustomersChart.FirstOrDefault();

        return new MonthlyBusinessStoryAggregates
        {
            CompanyName = companyName,
            LogoBytes = logo,
            Title = MonthlyBusinessStoryPeriodHelper.Title(periodKind, range),
            Subtitle = $"{range.From:yyyy/MM/dd} — {range.To:yyyy/MM/dd}",
            NetSalesIqd = currentDaily?.TotalSales ?? 0,
            NetSalesUsd = currentDaily?.TotalSalesUsd ?? 0,
            PreviousNetSalesIqd = previousDaily?.TotalSales ?? 0,
            InvoiceCount = currentDaily?.InvoiceCount ?? 0,
            DailySales = currentDaily?.DailyChart
                .Select(x => new DailyPoint { Date = x.Date, Amount = x.Amount })
                .ToList() ?? [],
            PreviousDailySales = previousDaily is null || previousDaily.DailyChart.Count == 0
                ? null
                : previousDaily.DailyChart
                    .Select(x => new DailyPoint { Date = x.Date, Amount = x.Amount })
                    .ToList(),
            TopProducts = topProducts?.Rows
                .Take(3)
                .Select(x => new ProductStoryItem
                {
                    Name = x.ProductName,
                    Quantity = x.QuantitySold,
                    Revenue = x.Revenue,
                    SharePercent = x.SharePercent
                })
                .ToList() ?? [],
            GoldenCustomerName = goldenCustomer?.Name,
            GoldenCustomerInvoiceCount = 0,
            GoldenCustomerPurchases = goldenCustomer?.Amount ?? 0,
            CurrentReceivables = debts.CurrentReceivables,
            CollectedInPeriod = debts.CollectedInPeriod,
            CreditSalesInPeriod = debts.CreditSalesInPeriod,
            PreviousReceivables = debts.PreviousReceivables,
            HasPreviousReceivablesComparison = debts.HasPreviousComparison,
            LowStockItems = minimumQuantity?.Rows
                .Select(x => new LowStockItem
                {
                    Name = x.ProductName,
                    Qty = x.CurrentQuantity,
                    MinQty = x.MinQuantity,
                    IsCritical = x.CurrentQuantity <= 0
                        || x.CurrentQuantity <= x.MinQuantity / 2m
                })
                .ToList() ?? [],
            AllowBestHistoricalProfit = false,
            ActiveCustomers = debts.ActiveCustomers
        };
    }

    private static void ApplyPaymentMixFromDaily(
        MonthlyBusinessStoryAggregates aggregates,
        DailySalesReportResult? daily)
    {
        if (daily is null || daily.Rows.Count == 0)
            return;

        var cash = daily.Rows.Sum(r => r.CashSales);
        var credit = daily.Rows.Sum(r => r.CreditSales);
        var installment = daily.Rows.Sum(r => r.InstallmentSales);
        var total = cash + credit + installment;
        if (total == 0 && daily.TotalSales == 0)
            return;

        aggregates.PaymentTotalSales = total != 0 ? total : daily.TotalSales;
        aggregates.PaymentCashSales = cash;
        aggregates.PaymentCreditSales = credit;
        aggregates.PaymentInstallmentSales = installment;
        aggregates.CreditSalesInPeriod = aggregates.CreditSalesInPeriod == 0
            ? credit
            : aggregates.CreditSalesInPeriod;

        static NameAmountStoryItem Method(string name, decimal amount, decimal total) => new()
        {
            Name = name,
            Amount = amount,
            SharePercent = total == 0 ? 0 : Math.Round(amount / total * 100m, 1)
        };

        var denom = aggregates.PaymentTotalSales;
        aggregates.PaymentMethods =
        [
            Method("نقدي", cash, denom),
            Method("آجل", credit, denom),
            Method("أقساط", installment, denom)
        ];
    }

    private static void ApplyPeakHours(
        MonthlyBusinessStoryAggregates aggregates,
        WorkSummaryReportResult? workSummary)
    {
        aggregates.PeakHours = workSummary?.BusiestHoursChart
            .Where(x => x.Amount != 0 || !string.IsNullOrWhiteSpace(x.Name))
            .OrderByDescending(x => x.Amount)
            .Take(8)
            .Select(x => new NameAmountStoryItem
            {
                Name = x.Name,
                Amount = x.Amount
            })
            .ToList() ?? [];
    }

    private static void ApplyFinancialWave(
        MonthlyBusinessStoryAggregates aggregates,
        ProfitReportResult? currentProfit,
        ProfitReportResult? previousProfit,
        PurchasesReportResult? purchases,
        ExpensesReportResult? expenses,
        CashFlowTotals cash)
    {
        aggregates.HasProfitData = currentProfit is not null
            && (currentProfit.NetProfit != 0
                || currentProfit.TotalSales != 0
                || currentProfit.TotalExpenses != 0
                || previousProfit?.NetProfit != 0);
        aggregates.NetProfit = currentProfit?.NetProfit ?? 0;
        aggregates.ProfitMargin = currentProfit?.ProfitMargin ?? 0;
        aggregates.PreviousNetProfit = previousProfit?.NetProfit ?? 0;

        aggregates.TotalPurchasesIqd = purchases?.TotalPurchases ?? 0;
        aggregates.TotalPurchasesUsd = purchases?.TotalPurchasesUsd ?? 0;
        aggregates.PurchaseInvoiceCount = purchases?.InvoiceCount ?? 0;
        aggregates.AveragePurchaseInvoice = purchases?.AverageInvoice ?? 0;
        aggregates.TopSuppliers = purchases?.BySupplierChart
            .Take(3)
            .Select(x => new NameAmountStoryItem
            {
                Name = x.Name,
                Amount = x.Amount,
                SharePercent = purchases.TotalPurchases == 0
                    ? 0
                    : Math.Round(x.Amount / purchases.TotalPurchases * 100m, 1)
            })
            .ToList() ?? [];

        aggregates.TotalExpenses = expenses?.TotalExpenses ?? 0;
        aggregates.TopExpenseType = expenses?.TopExpenseType ?? string.Empty;
        aggregates.ExpensesByType = expenses?.ByTypeChart
            .Take(5)
            .Select(x => new NameAmountStoryItem
            {
                Name = x.Name,
                Amount = x.Amount,
                SharePercent = expenses.TotalExpenses == 0
                    ? 0
                    : Math.Round(x.Amount / expenses.TotalExpenses * 100m, 1)
            })
            .ToList() ?? [];

        aggregates.CashIncoming = cash.Incoming;
        aggregates.CashOutgoing = cash.Outgoing;
        aggregates.CashNetFlow = cash.NetFlow;
        aggregates.CashCurrentBalance = cash.CurrentBalance;
        aggregates.HasCashFlowData = cash.Incoming != 0
            || cash.Outgoing != 0
            || cash.NetFlow != 0
            || cash.CurrentBalance != 0;
    }

    private MonthlyBusinessStoryResult BuildResult(
        MonthlyBusinessStoryQuery query,
        StoryPeriodRange range,
        StoryPeriodRange previous,
        MonthlyBusinessStoryAggregates aggregates,
        long elapsedMs)
    {
        var slides = MonthlyBusinessStorySlidePlanner.Plan(aggregates, query.IncludeProfitAccess);
        if (slides.Count < 2)
        {
            slides =
            [
                new OpeningSlide
                {
                    CompanyName = aggregates.CompanyName,
                    LogoBytes = aggregates.LogoBytes,
                    Title = aggregates.Title,
                    Subtitle = aggregates.Subtitle
                },
                new ClosingSlide
                {
                    NetSales = aggregates.NetSalesIqd,
                    InvoiceCount = aggregates.InvoiceCount,
                    NetProfitNullable = query.IncludeProfitAccess && aggregates.HasProfitData
                        ? aggregates.NetProfit
                        : null,
                    ActiveCustomersNullable = aggregates.ActiveCustomers,
                    CanViewProfit = query.IncludeProfitAccess
                }
            ];
        }

        return new MonthlyBusinessStoryResult
        {
            CompanyName = aggregates.CompanyName,
            LogoBytes = aggregates.LogoBytes,
            PeriodKind = query.PeriodKind,
            From = range.From,
            To = range.To,
            TitleArabic = aggregates.Title,
            PreviousFrom = previous.From,
            PreviousTo = previous.To,
            Slides = slides,
            Timings = new MonthlyBusinessStoryTimings
            {
                LoadMilliseconds = elapsedMs
            }
        };
    }

    private async Task<DebtsSnapshot> LoadDebtsSnapshotAsync(
        DateTime currentAsOf,
        DateTime previousAsOf,
        DateTime periodFrom,
        DateTime periodTo,
        CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
            await using var context = await dbFactory.CreateDbContextAsync(cancellationToken);
            var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
                await MultiCurrencyFeatureGate.IsEnabledAsync(context));

            var currentTask = ComputeReceivablesAsync(context, currentAsOf, foldInUsd, cancellationToken);
            var previousTask = ComputeReceivablesAsync(context, previousAsOf, foldInUsd, cancellationToken);
            var collectedTask = ComputeCollectedInPeriodAsync(context, periodFrom, periodTo, foldInUsd, cancellationToken);
            var creditSalesTask = ComputeCreditSalesAsync(context, periodFrom, periodTo, foldInUsd, cancellationToken);
            var activeTask = CountActiveCustomersAsync(context, periodFrom, periodTo, foldInUsd, cancellationToken);

            await Task.WhenAll(currentTask, previousTask, collectedTask, creditSalesTask, activeTask)
                .WaitAsync(cancellationToken);

            return new DebtsSnapshot(
                await currentTask,
                await previousTask,
                await collectedTask,
                await creditSalesTask,
                await activeTask,
                HasPreviousComparison: true);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MonthlyStory] debts snapshot skipped: {ex.Message}");
            return DebtsSnapshot.Empty;
        }
    }

    private static async Task<decimal> ComputeReceivablesAsync(
        AppDbContext context,
        DateTime asOf,
        bool foldInUsd,
        CancellationToken cancellationToken)
    {
        var endOfDay = asOf.Date.AddDays(1).AddTicks(-1);

        var creditQ = context.Invoices.AsNoTracking()
            .Where(i => i.PaymentMethod == PaymentMethod.Credit
                        && i.Date <= endOfDay
                        && (foldInUsd || i.Currency == AccountingCurrency.IQD));
        var creditRemaining = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            (await creditQ.Select(i => new { i.RemainingAmount, i.Currency, i.FxRate })
                .ToListAsync(cancellationToken))
            .Select(r => (r.RemainingAmount, r.Currency, r.FxRate)), foldInUsd);

        var installmentRows = await context.Installments.AsNoTracking()
            .Where(i => i.RemainingAmount > 0
                        && (foldInUsd || i.InstallmentPlan!.Invoice!.Currency == AccountingCurrency.IQD))
            .Select(i => new
            {
                i.RemainingAmount,
                Currency = i.InstallmentPlan!.Invoice!.Currency,
                FxRate = i.InstallmentPlan!.Invoice!.FxRate
            })
            .ToListAsync(cancellationToken);
        var installmentAr = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            installmentRows.Select(r => (r.RemainingAmount, r.Currency, r.FxRate)), foldInUsd);

        var storyVoucherRows = await context.Vouchers.AsNoTracking()
            .Where(v => v.CustomerId != null
                        && (v.VoucherType == VoucherType.Receipt || v.VoucherType == VoucherType.DebtReceipt ||
                            v.VoucherType == VoucherType.Payment)
                        && v.Date <= endOfDay)
            .Select(v => new
            {
                v.VoucherType, v.Currency, v.Amount, v.FxRate, v.Notes,
                v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                v.SupplierId, v.EmployeeId, v.InvoiceId, v.InstallmentId
            })
            .ToListAsync(cancellationToken);
        var storyEffects = storyVoucherRows.Select(v => (
            v.FxRate,
            Effect: VoucherSettlementMath.DescribeForReport(new VoucherBalanceInput(
                v.VoucherType, v.Currency, v.Amount, v.Notes,
                v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                true, v.SupplierId != null, v.EmployeeId != null),
                v.InvoiceId.HasValue || v.InstallmentId.HasValue))).ToList();
        var unappliedCredits = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            storyEffects
                .Where(x => foldInUsd || x.Effect.Currency == AccountingCurrency.IQD)
                .Select(x => (x.Effect.UnappliedCredit, x.Effect.Currency, x.FxRate)),
            foldInUsd);
        var customerPaymentDebits = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            storyEffects
                .Where(x => foldInUsd || x.Effect.Currency == AccountingCurrency.IQD)
                .Select(x => (x.Effect.CustomerDebit, x.Effect.Currency, x.FxRate)),
            foldInUsd);

        var saleReturnQ = context.Invoices.AsNoTracking()
            .Where(i => i.InvoiceType == InvoiceType.SaleReturn
                        && i.PaymentMethod == PaymentMethod.Credit
                        && i.Date <= endOfDay
                        && (foldInUsd || i.Currency == AccountingCurrency.IQD));
        var saleReturnCredits = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            (await saleReturnQ.Select(i => new { i.RemainingAmount, i.Currency, i.FxRate })
                .ToListAsync(cancellationToken))
            .Select(r => (r.RemainingAmount, r.Currency, r.FxRate)), foldInUsd);

        var creditAr = CustomerBalanceHelper.ComputeOutstandingBalance(
            creditRemaining, 0, 0, unappliedCredits + saleReturnCredits, customerPaymentDebits);
        return creditAr + installmentAr;
    }

    private static async Task<decimal> ComputeCollectedInPeriodAsync(
        AppDbContext context,
        DateTime from,
        DateTime to,
        bool foldInUsd,
        CancellationToken cancellationToken)
    {
        var endExclusive = to.Date.AddDays(1);
        var voucherQ = context.Vouchers.AsNoTracking()
            .Where(v => v.CustomerId != null
                        && (v.VoucherType == VoucherType.Receipt || v.VoucherType == VoucherType.DebtReceipt)
                        && v.Date >= from
                        && v.Date < endExclusive
                        && (foldInUsd || v.Currency == AccountingCurrency.IQD));
        var voucherRows = await voucherQ
            .Select(v => new { v.Amount, v.Currency, v.FxRate })
            .ToListAsync(cancellationToken);
        var collected = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            voucherRows.Select(v => (v.Amount, v.Currency, v.FxRate)), foldInUsd);

        var instQ = context.Installments.AsNoTracking()
            .Where(i => i.PaidAmount > 0
                        && (i.PaymentDate ?? i.DueDate) >= from
                        && (i.PaymentDate ?? i.DueDate) < endExclusive
                        && (foldInUsd || i.InstallmentPlan!.Invoice!.Currency == AccountingCurrency.IQD));
        var instRows = await instQ
            .Select(i => new
            {
                i.PaidAmount,
                Currency = i.InstallmentPlan!.Invoice!.Currency,
                FxRate = i.InstallmentPlan!.Invoice!.FxRate
            })
            .ToListAsync(cancellationToken);
        collected += FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            instRows.Select(i => (i.PaidAmount, i.Currency, i.FxRate)), foldInUsd);
        return collected;
    }

    private static async Task<decimal> ComputeCreditSalesAsync(
        AppDbContext context,
        DateTime from,
        DateTime to,
        bool foldInUsd,
        CancellationToken cancellationToken)
    {
        var endExclusive = to.Date.AddDays(1);
        var q = InvoiceFilters.ForProfitAndSalesTotals(
                context.Invoices.AsNoTracking(),
                context.InstallmentPlans,
                foldInUsd ? ReportCurrencyScope.All : ReportCurrencyScope.Iqd)
            .Where(i => i.PaymentMethod == PaymentMethod.Credit
                        && i.Date >= from
                        && i.Date < endExclusive);
        var rows = await q
            .Select(i => new { i.InvoiceType, i.NetAmount, i.Currency, i.FxRate })
            .ToListAsync(cancellationToken);
        return FinancialReportIqdFoldIn.SumSignedSalesInBaseIqd(
            rows.Select(r => (r.InvoiceType, r.NetAmount, r.Currency, r.FxRate)), foldInUsd);
    }

    private static async Task<int> CountActiveCustomersAsync(
        AppDbContext context,
        DateTime from,
        DateTime to,
        bool foldInUsd,
        CancellationToken cancellationToken)
    {
        var endExclusive = to.Date.AddDays(1);
        var q = InvoiceFilters.ForProfitAndSalesTotals(
                context.Invoices.AsNoTracking(),
                context.InstallmentPlans,
                foldInUsd ? ReportCurrencyScope.All : ReportCurrencyScope.Iqd)
            .Where(i => i.CustomerId != null
                        && i.Date >= from
                        && i.Date < endExclusive);
        return await q.Select(i => i.CustomerId!.Value).Distinct().CountAsync(cancellationToken);
    }

    private async Task<CashFlowTotals> LoadCashFlowTotalsAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
            await using var context = await dbFactory.CreateDbContextAsync(cancellationToken);
            var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
                await MultiCurrencyFeatureGate.IsEnabledAsync(context));
            var endExclusive = to.Date.AddDays(1);

            // وارد: مبيعات نقدية + سندات قبض
            var cashSalesQ = context.Invoices.AsNoTracking()
                .Where(i => (i.InvoiceType == InvoiceType.Sale || i.InvoiceType == InvoiceType.Installment)
                            && i.PaymentMethod == PaymentMethod.Cash
                            && i.Date >= from && i.Date < endExclusive
                            && (foldInUsd || i.Currency == AccountingCurrency.IQD));
            var cashSales = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                (await cashSalesQ.Select(i => new { i.NetAmount, i.Currency, i.FxRate })
                    .ToListAsync(cancellationToken))
                .Select(r => (r.NetAmount, r.Currency, r.FxRate)), foldInUsd);

            var receiptQ = context.Vouchers.AsNoTracking()
                .Where(v => (v.VoucherType == VoucherType.Receipt || v.VoucherType == VoucherType.DebtReceipt)
                            && v.Date >= from && v.Date < endExclusive
                            && (foldInUsd || v.Currency == AccountingCurrency.IQD));
            var receipts = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                (await receiptQ.Select(v => new { v.Amount, v.Currency, v.FxRate })
                    .ToListAsync(cancellationToken))
                .Select(r => (r.Amount, r.Currency, r.FxRate)), foldInUsd);

            var otherInQ = context.OtherIncomes.AsNoTracking()
                .Where(o => o.Date >= from && o.Date < endExclusive
                            && (foldInUsd || o.Currency == AccountingCurrency.IQD));
            var otherIn = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                (await otherInQ.Select(o => new { o.Amount, o.Currency, o.FxRate })
                    .ToListAsync(cancellationToken))
                .Select(r => (r.Amount, r.Currency, r.FxRate)), foldInUsd);

            // صادر: مشتريات نقدية + مصروفات + سندات صرف
            var cashPurchQ = context.Invoices.AsNoTracking()
                .Where(i => i.InvoiceType == InvoiceType.Purchase
                            && i.PaymentMethod == PaymentMethod.Cash
                            && i.Date >= from && i.Date < endExclusive
                            && (foldInUsd || i.Currency == AccountingCurrency.IQD));
            var cashPurch = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                (await cashPurchQ.Select(i => new { i.NetAmount, i.Currency, i.FxRate })
                    .ToListAsync(cancellationToken))
                .Select(r => (r.NetAmount, r.Currency, r.FxRate)), foldInUsd);

            var expQ = context.Expenses.AsNoTracking()
                .Where(e => e.Date >= from && e.Date < endExclusive
                            && (foldInUsd || e.Currency == AccountingCurrency.IQD));
            var expenses = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                (await expQ.Select(e => new { e.Amount, e.Currency, e.FxRate })
                    .ToListAsync(cancellationToken))
                .Select(r => (r.Amount, r.Currency, r.FxRate)), foldInUsd);

            var paymentQ = context.Vouchers.AsNoTracking()
                .Where(v => v.VoucherType == VoucherType.Payment
                            && v.Date >= from && v.Date < endExclusive
                            && (foldInUsd || v.Currency == AccountingCurrency.IQD));
            var payments = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                (await paymentQ.Select(v => new { v.Amount, v.Currency, v.FxRate })
                    .ToListAsync(cancellationToken))
                .Select(r => (r.Amount, r.Currency, r.FxRate)), foldInUsd);

            var saleReturnQ = context.Invoices.AsNoTracking()
                .Where(i => i.InvoiceType == InvoiceType.SaleReturn
                            && i.PaymentMethod == PaymentMethod.Cash
                            && i.Date >= from && i.Date < endExclusive
                            && (foldInUsd || i.Currency == AccountingCurrency.IQD));
            var saleReturns = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                (await saleReturnQ.Select(i => new { i.NetAmount, i.Currency, i.FxRate })
                    .ToListAsync(cancellationToken))
                .Select(r => (r.NetAmount, r.Currency, r.FxRate)), foldInUsd);

            var incoming = cashSales + receipts + otherIn;
            var outgoing = cashPurch + expenses + payments + saleReturns;

            var boxes = await context.CashBoxes.AsNoTracking()
                .Where(c => foldInUsd || c.Currency == AccountingCurrency.IQD)
                .Select(c => c.Balance)
                .ToListAsync(cancellationToken);
            // الرصيد الحالي للقاصات بالدينار (بدون طيّ معقّد لسعر الصرف هنا — نفس عملة التقرير).
            var balance = boxes.Sum();

            return new CashFlowTotals(incoming, outgoing, incoming - outgoing, balance);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MonthlyStory] cash totals skipped: {ex.Message}");
            return CashFlowTotals.Empty;
        }
    }

    private async Task<T?> RunReport<T>(
        Func<IReportService, Task<T>> action,
        CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var scope = _scopeFactory.CreateScope();
            var reports = scope.ServiceProvider.GetRequiredService<IReportService>();
            return await action(reports).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MonthlyStory] report skipped: {typeof(T).Name}: {ex.Message}");
            return null;
        }
    }

    private static MonthlyBusinessStoryResult CloneResult(
        MonthlyBusinessStoryResult source,
        bool fromCache) =>
        new()
        {
            CompanyName = source.CompanyName,
            LogoBytes = source.LogoBytes,
            PeriodKind = source.PeriodKind,
            From = source.From,
            To = source.To,
            TitleArabic = source.TitleArabic,
            PreviousFrom = source.PreviousFrom,
            PreviousTo = source.PreviousTo,
            Slides = source.Slides.ToList(),
            Timings = new MonthlyBusinessStoryTimings
            {
                LoadMilliseconds = source.Timings.LoadMilliseconds,
                FromCache = fromCache
            }
        };

    private void RemoveExpiredEntries()
    {
        var cutoff = DateTimeOffset.UtcNow - CacheDuration;
        foreach (var entry in _cache)
        {
            if (entry.Value.CreatedAt < cutoff)
                _cache.TryRemove(entry.Key, out _);
        }
    }

    private readonly record struct StoryCacheKey(
        StoryPeriodKind PeriodKind,
        DateTime From,
        DateTime To,
        bool IncludeProfitAccess);

    private sealed record CacheEntry(
        DateTimeOffset CreatedAt,
        MonthlyBusinessStoryResult Result);

    private readonly record struct DebtsSnapshot(
        decimal CurrentReceivables,
        decimal PreviousReceivables,
        decimal CollectedInPeriod,
        decimal CreditSalesInPeriod,
        int ActiveCustomers,
        bool HasPreviousComparison)
    {
        public static DebtsSnapshot Empty { get; } = new(0, 0, 0, 0, 0, false);
    }

    private readonly record struct CashFlowTotals(
        decimal Incoming,
        decimal Outgoing,
        decimal NetFlow,
        decimal CurrentBalance)
    {
        public static CashFlowTotals Empty { get; } = new(0, 0, 0, 0);
    }
}
