using AlMuhasib.Core;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Infrastructure.Services;

public partial class ReportService : IReportService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;

    public ReportService(IDbContextFactory<AppDbContext> contextFactory) => _contextFactory = contextFactory;

    /// <summary>Normalize "to" date to include the entire day (start of next day).</summary>
    private static DateTime? EndOfDay(DateTime? to) => to?.Date.AddDays(1);

    private static IQueryable<OtherIncome> OtherIncomesForProfit(AppDbContext context, bool foldInUsd) =>
        foldInUsd
            ? context.OtherIncomes.AsQueryable()
            : context.OtherIncomes.Where(i => i.Currency == AccountingCurrency.IQD);

    private static async Task<decimal> SumOtherIncomeAsync(IQueryable<OtherIncome> query, bool foldInUsd)
    {
        var rows = await query.Select(i => new { i.Amount, i.Currency, i.FxRate }).ToListAsync();
        return FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            rows.Select(r => (r.Amount, r.Currency, r.FxRate)), foldInUsd);
    }

    // ══════════════════════════════════════════════════════════════
    // SALES
    // ══════════════════════════════════════════════════════════════

    public async Task<SalesReportResult> GetSalesReportAsync(DateTime? from, DateTime? to, int? customerId, PaymentMethod? method, int? warehouseId = null)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));

        IQueryable<Invoice> BuildSalesQuery(AccountingCurrency currency)
        {
            var query = InvoiceFilters.ForProfitAndSalesTotals(
                    context.Invoices
                        .Include(i => i.Customer)
                        .Include(i => i.Warehouse)
                        .Include(i => i.InstallmentPlans)
                        .Include(i => i.Items),
                    context.InstallmentPlans,
                    currency);

            if (from.HasValue) query = query.Where(i => i.Date >= from.Value);
            if (to.HasValue) query = query.Where(i => i.Date < EndOfDay(to));
            if (customerId.HasValue) query = query.Where(i => i.CustomerId == customerId.Value);
            if (method.HasValue) query = query.Where(i => i.PaymentMethod == method.Value);
            if (warehouseId.HasValue) query = query.Where(i => i.WarehouseId == warehouseId.Value);
            return query;
        }

        var iqdInvoices = await BuildSalesQuery(AccountingCurrency.IQD).OrderByDescending(i => i.Date).ToListAsync();
        var usdInvoices = await BuildSalesQuery(AccountingCurrency.USD).OrderByDescending(i => i.Date).ToListAsync();
        var invoices = iqdInvoices.Concat(usdInvoices).OrderByDescending(i => i.Date).ThenBy(i => i.Currency).ToList();

        decimal Signed(Invoice i) => InvoiceFilters.SignedNetAmount(i);
        decimal ResolveCompanyFee(Invoice i)
        {
            if (i.InvoiceType != InvoiceType.Installment)
                return 0;

            var plan = i.InstallmentPlans.FirstOrDefault();
            if (plan is null || !CompanyFeeHelper.AppliesTo(plan.InstallmentType))
                return 0;

            return plan.CompanyFeeAmount > 0
                ? plan.CompanyFeeAmount
                : CompanyFeeHelper.CalculateAmount(i.NetAmount);
        }

        decimal KpiAmount(Invoice i) =>
            FinancialReportIqdFoldIn.SignedSalesInBaseIqd(i.InvoiceType, i.NetAmount, i.Currency, i.FxRate, foldInUsd);

        var totalSales = foldInUsd ? invoices.Sum(KpiAmount) : iqdInvoices.Sum(Signed);
        var totalSalesUsd = foldInUsd ? 0m : usdInvoices.Sum(Signed);
        var kpiInvoices = foldInUsd ? invoices : iqdInvoices;
        return new SalesReportResult
        {
            TotalSales = totalSales,
            TotalSalesUsd = totalSalesUsd,
            TotalCompanyFees = iqdInvoices.Sum(ResolveCompanyFee),
            CashSales = kpiInvoices.Where(i => i.PaymentMethod == PaymentMethod.Cash).Sum(foldInUsd ? KpiAmount : Signed),
            CreditSales = kpiInvoices.Where(i => i.PaymentMethod == PaymentMethod.Credit).Sum(foldInUsd ? KpiAmount : Signed),
            InstallmentSales = kpiInvoices.Where(i => i.PaymentMethod == PaymentMethod.Installment).Sum(foldInUsd ? KpiAmount : Signed),
            InvoiceCount = invoices.Count,
            AverageInvoice = kpiInvoices.Count > 0 ? totalSales / kpiInvoices.Count : 0,
            TodaySales = kpiInvoices.Where(i => i.Date.Date == DateTime.Today).Sum(foldInUsd ? KpiAmount : Signed),
            TodaySalesUsd = foldInUsd ? 0m : usdInvoices.Where(i => i.Date.Date == DateTime.Today).Sum(Signed),
            DailyChart = kpiInvoices.GroupBy(i => i.Date.Date)
                .Select(g => new DailyAmountPoint { Date = g.Key, Amount = g.Sum(foldInUsd ? KpiAmount : Signed) })
                .OrderBy(d => d.Date).ToList(),
            Rows = invoices.Select(i =>
            {
                var isReturn = i.InvoiceType == InvoiceType.SaleReturn;
                var signed = Signed(i);
                var warrantyEnd = i.Items
                    .Where(it => it.WarrantyEndDate.HasValue)
                    .Select(it => it.WarrantyEndDate!.Value)
                    .DefaultIfEmpty()
                    .Min();
                DateTime? warranty = warrantyEnd == default ? null : warrantyEnd;
                return new SalesReportRow
                {
                    InvoiceId = i.Id,
                    InvoiceNumber = i.InvoiceNumber,
                    Date = i.Date,
                    CustomerName = i.Customer?.Name ?? "\u2014",
                    CustomerFileNumber = i.Customer?.FileNumber,
                    WarehouseName = i.Warehouse?.Name ?? "\u2014",
                    PaymentMethod = i.PaymentMethod switch
                    {
                        Core.Enums.PaymentMethod.Cash => "\u0646\u0642\u062f\u064a",
                        Core.Enums.PaymentMethod.Credit => "\u0622\u062c\u0644",
                        Core.Enums.PaymentMethod.Installment => "\u0623\u0642\u0633\u0627\u0637",
                        _ => "\u2014"
                    },
                    InvoiceType = i.InvoiceType,
                    InvoiceTypeLabel = i.InvoiceType switch
                    {
                        InvoiceType.Installment => "أقساط",
                        InvoiceType.SaleReturn => "مرتجع مبيعات",
                        _ => "مبيعات"
                    },
                    IsReturn = isReturn,
                    TotalAmount = isReturn ? -Math.Abs(i.TotalAmount) : i.TotalAmount,
                    Discount = i.DiscountAmount,
                    NetAmount = signed,
                    CompanyFeeAmount = ResolveCompanyFee(i),
                    CreditDueDate = i.CreditDueDate,
                    PaidAmount = isReturn ? -Math.Abs(i.PaidAmount) : i.PaidAmount,
                    RemainingAmount = isReturn ? 0 : i.RemainingAmount,
                    IsCreditPaid = i.IsCreditPaid,
                    Currency = i.Currency,
                    WarrantyEndDate = warranty,
                    WarrantyStatusLabel = WarrantyStatusHelper.StatusLabel(warranty),
                    WarrantyRemainingLabel = WarrantyStatusHelper.RemainingLabel(warranty)
                };
            }).ToList()
        };
    }

    // ══════════════════════════════════════════════════════════════
    // PURCHASES
    // ══════════════════════════════════════════════════════════════

    public async Task<PurchasesReportResult> GetPurchasesReportAsync(DateTime? from, DateTime? to, int? supplierId, int? warehouseId, PaymentMethod? method = null)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));

        IQueryable<Invoice> BuildPurchasesQuery(AccountingCurrency currency)
        {
            var query = InvoiceFilters.ForPurchasesTotals(
                    context.Invoices
                        .Include(i => i.Supplier)
                        .Include(i => i.Warehouse),
                    currency);

            if (from.HasValue) query = query.Where(i => i.Date >= from.Value);
            if (to.HasValue) query = query.Where(i => i.Date < EndOfDay(to));
            if (supplierId.HasValue) query = query.Where(i => i.SupplierId == supplierId.Value);
            if (warehouseId.HasValue) query = query.Where(i => i.WarehouseId == warehouseId.Value);
            if (method.HasValue) query = query.Where(i => i.PaymentMethod == method.Value);
            return query;
        }

        var iqdInvoices = await BuildPurchasesQuery(AccountingCurrency.IQD).OrderByDescending(i => i.Date).ToListAsync();
        var usdInvoices = await BuildPurchasesQuery(AccountingCurrency.USD).OrderByDescending(i => i.Date).ToListAsync();
        var invoices = iqdInvoices.Concat(usdInvoices).OrderByDescending(i => i.Date).ThenBy(i => i.Currency).ToList();
        decimal Signed(Invoice i) => InvoiceFilters.SignedNetAmount(i);
        decimal KpiAmount(Invoice i) =>
            FinancialReportIqdFoldIn.AmountInBaseIqd(Signed(i), i.Currency, i.FxRate, foldInUsd);

        var totalPurchases = foldInUsd ? invoices.Sum(KpiAmount) : iqdInvoices.Sum(Signed);
        var totalPurchasesUsd = foldInUsd ? 0m : usdInvoices.Sum(Signed);
        var kpiInvoices = foldInUsd ? invoices : iqdInvoices;

        var dailySource = foldInUsd
            ? invoices
            : iqdInvoices.Count > 0 ? iqdInvoices : usdInvoices;
        var dailyCurrency = foldInUsd || iqdInvoices.Count > 0
            ? AccountingCurrency.IQD
            : AccountingCurrency.USD;
        var supplierSource = foldInUsd
            ? invoices
            : iqdInvoices.Count > 0 ? iqdInvoices : usdInvoices;

        return new PurchasesReportResult
        {
            TotalPurchases = totalPurchases,
            TotalPurchasesUsd = totalPurchasesUsd,
            InvoiceCount = invoices.Count,
            AverageInvoice = kpiInvoices.Count > 0 ? totalPurchases / kpiInvoices.Count : 0,
            TodayPurchases = kpiInvoices.Where(i => i.Date.Date == DateTime.Today).Sum(foldInUsd ? KpiAmount : Signed),
            TodayPurchasesUsd = foldInUsd ? 0m : usdInvoices.Where(i => i.Date.Date == DateTime.Today).Sum(Signed),
            DailyChartCurrency = dailyCurrency,
            DailyChart = BuildFilledDailyChart(dailySource, from, to, foldInUsd ? KpiAmount : Signed),
            BySupplierChart = supplierSource.GroupBy(i => i.Supplier?.Name ?? "\u0623\u062e\u0631\u0649")
                .Select(g => new NameAmountPoint { Name = g.Key, Amount = g.Sum(foldInUsd ? KpiAmount : Signed) })
                .OrderByDescending(x => x.Amount).Take(6).ToList(),
            Rows = invoices.Select(i =>
            {
                var isReturn = i.InvoiceType == InvoiceType.PurchaseReturn;
                var signed = Signed(i);
                return new PurchasesReportRow
                {
                    InvoiceId = i.Id,
                    InvoiceNumber = i.InvoiceNumber,
                    Date = i.Date,
                    SupplierName = i.Supplier?.Name ?? "\u2014",
                    WarehouseName = i.Warehouse?.Name ?? "\u2014",
                    PaymentMethod = i.PaymentMethod switch
                    {
                        Core.Enums.PaymentMethod.Cash => "\u0646\u0642\u062f\u064a",
                        Core.Enums.PaymentMethod.Credit => "\u0622\u062c\u0644",
                        _ => "\u2014"
                    },
                    InvoiceType = i.InvoiceType,
                    InvoiceTypeLabel = isReturn ? "مرتجع مشتريات" : "مشتريات",
                    IsReturn = isReturn,
                    TotalAmount = isReturn ? -Math.Abs(i.TotalAmount) : i.TotalAmount,
                    Discount = i.DiscountAmount,
                    NetAmount = signed,
                    PaidAmount = isReturn ? -Math.Abs(i.PaidAmount) : i.PaidAmount,
                    RemainingAmount = isReturn ? 0 : i.RemainingAmount,
                    IsCreditPaid = i.IsCreditPaid,
                    Currency = i.Currency
                };
            }).ToList()
        };
    }

    /// <summary>يملأ أيام الفترة (أو أيام النشاط) حتى يظهر المخطط حتى بنقطة واحدة.</summary>
    private static List<DailyAmountPoint> BuildFilledDailyChart(
        IReadOnlyList<Invoice> invoices,
        DateTime? from,
        DateTime? to,
        Func<Invoice, decimal> signed)
    {
        if (invoices.Count == 0)
            return [];

        var byDay = invoices
            .GroupBy(i => i.Date.Date)
            .ToDictionary(g => g.Key, g => g.Sum(signed));

        var start = from?.Date ?? byDay.Keys.Min();
        var end = to?.Date ?? byDay.Keys.Max();
        if (end < start)
            (start, end) = (end, start);

        // إن تجاوزت الفترة 90 يوماً نعرض أيام النشاط فقط لتفادي ازدحام المحور
        var spanDays = (end - start).TotalDays;
        if (spanDays > 90)
            return byDay.OrderBy(kv => kv.Key)
                .Select(kv => new DailyAmountPoint { Date = kv.Key, Amount = kv.Value })
                .ToList();

        var list = new List<DailyAmountPoint>((int)spanDays + 1);
        for (var d = start; d <= end; d = d.AddDays(1))
            list.Add(new DailyAmountPoint { Date = d, Amount = byDay.GetValueOrDefault(d) });
        return list;
    }

    // ══════════════════════════════════════════════════════════════
    // PROFIT
    // ══════════════════════════════════════════════════════════════

    public async Task<ProfitReportResult> GetProfitReportAsync(DateTime? from, DateTime? to)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));

        var salesBaseQ = foldInUsd
            ? InvoiceFilters.ForProfitAndSalesTotals(context.Invoices, context.InstallmentPlans, ReportCurrencyScope.All)
            : InvoiceFilters.ForProfitAndSalesTotals(context.Invoices, context.InstallmentPlans);
        var salesUsdQ = InvoiceFilters.ForProfitAndSalesTotals(
            context.Invoices, context.InstallmentPlans, AccountingCurrency.USD);
        var expBaseQ = foldInUsd
            ? context.Expenses.AsQueryable()
            : context.Expenses.Where(e => e.Currency == AccountingCurrency.IQD);
        var expUsdQ = context.Expenses.Where(e => e.Currency == AccountingCurrency.USD);
        var bankBaseQ = foldInUsd
            ? context.Vouchers.Where(v => v.VoucherType == VoucherType.BankReceipt)
            : context.Vouchers.Where(v => v.VoucherType == VoucherType.BankReceipt && v.Currency == AccountingCurrency.IQD);
        var distQ = context.ProfitDistributions.AsQueryable();

        if (from.HasValue)
        {
            salesBaseQ = salesBaseQ.Where(i => i.Date >= from.Value);
            salesUsdQ = salesUsdQ.Where(i => i.Date >= from.Value);
            expBaseQ = expBaseQ.Where(e => e.Date >= from.Value);
            expUsdQ = expUsdQ.Where(e => e.Date >= from.Value);
            bankBaseQ = bankBaseQ.Where(v => v.Date >= from.Value);
            distQ = distQ.Where(p => p.Date >= from.Value);
        }
        if (to.HasValue)
        {
            salesBaseQ = salesBaseQ.Where(i => i.Date < EndOfDay(to));
            salesUsdQ = salesUsdQ.Where(i => i.Date < EndOfDay(to));
            expBaseQ = expBaseQ.Where(e => e.Date < EndOfDay(to));
            expUsdQ = expUsdQ.Where(e => e.Date < EndOfDay(to));
            bankBaseQ = bankBaseQ.Where(v => v.Date < EndOfDay(to));
            distQ = distQ.Where(p => p.Date < EndOfDay(to));
        }

        var salesRows = await salesBaseQ
            .Select(i => new { i.InvoiceType, i.NetAmount, i.Currency, i.FxRate })
            .ToListAsync();
        var totalSales = FinancialReportIqdFoldIn.SumSignedSalesInBaseIqd(
            salesRows.Select(r => (r.InvoiceType, r.NetAmount, r.Currency, r.FxRate)), foldInUsd);
        var totalSalesUsd = foldInUsd ? 0m : await InvoiceSignedSums.SumSignedNetAsync(salesUsdQ);
        var cogs = await CalculateCogsAsync(context, from, EndOfDay(to));
        var expenseRows = await expBaseQ
            .Select(e => new { e.Amount, e.Currency, e.FxRate })
            .ToListAsync();
        var totalExpenses = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            expenseRows.Select(r => (r.Amount, r.Currency, r.FxRate)), foldInUsd);
        var totalExpensesUsd = foldInUsd ? 0m : await expUsdQ.SumAsync(e => (decimal?)e.Amount) ?? 0;
        var bankRows = await bankBaseQ
            .Select(v => new { v.BankFees, v.Currency, v.FxRate })
            .ToListAsync();
        var totalBankFees = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            bankRows.Select(r => (r.BankFees, r.Currency, r.FxRate)), foldInUsd);
        var distributed = await distQ.SumAsync(p => (decimal?)p.DistributedAmount) ?? 0;
        var maintenanceQ = foldInUsd
            ? context.MaintenanceRecords.AsQueryable()
            : context.MaintenanceRecords.Where(m => m.Currency == AccountingCurrency.IQD);
        if (from.HasValue) maintenanceQ = maintenanceQ.Where(m => m.Date >= from.Value);
        if (to.HasValue) maintenanceQ = maintenanceQ.Where(m => m.Date < EndOfDay(to));
        var maintenanceRows = await maintenanceQ
            .Select(m => new { m.CostAmount, m.Currency, m.FxRate })
            .ToListAsync();
        var maintenanceProfit = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            maintenanceRows.Select(r => (r.CostAmount, r.Currency, r.FxRate)), foldInUsd);
        var otherQ = OtherIncomesForProfit(context, foldInUsd);
        if (from.HasValue) otherQ = otherQ.Where(i => i.Date >= from.Value);
        if (to.HasValue) otherQ = otherQ.Where(i => i.Date < EndOfDay(to));
        var otherIncome = await SumOtherIncomeAsync(otherQ, foldInUsd);
        var otherIncomeUsd = foldInUsd
            ? 0m
            : await context.OtherIncomes
                .Where(i => i.Currency == AccountingCurrency.USD)
                .Where(i => !from.HasValue || i.Date >= from.Value)
                .Where(i => !to.HasValue || i.Date < EndOfDay(to))
                .SumAsync(i => (decimal?)i.Amount) ?? 0;
        var grossProfit = totalSales - cogs + maintenanceProfit;
        var profitOpening = await ProductCostHelper.GetProfitOpeningBalanceAsync(context, to);
        var netProfit = CompanyProfitMath.FullNet(
            grossProfit, otherIncome, totalExpenses, totalBankFees, distributed, profitOpening);

        return new ProfitReportResult
        {
            TotalSales = totalSales,
            TotalSalesUsd = totalSalesUsd,
            TotalPurchases = cogs,
            GrossProfit = grossProfit,
            OtherIncome = otherIncome,
            OtherIncomeUsd = otherIncomeUsd,
            TotalExpenses = totalExpenses,
            TotalExpensesUsd = totalExpensesUsd,
            TotalBankFees = totalBankFees,
            DistributedProfits = distributed,
            ProfitOpeningBalance = profitOpening,
            NetProfit = netProfit,
            ProfitMargin = totalSales > 0 ? Math.Round(grossProfit / totalSales * 100, 1) : 0
        };
    }

    public async Task<List<MonthlyProfitRow>> GetMonthlyProfitAsync(DateTime? from, DateTime? to)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));
        var rangeStart = (from ?? DateTime.Today.AddMonths(-12)).Date;
        var rangeEndExclusive = EndOfDay(to ?? DateTime.Today);
        if (!rangeEndExclusive.HasValue)
            return [];

        if (rangeEndExclusive.Value <= rangeStart)
            return [];

        var lastMonthStart = new DateTime((to ?? DateTime.Today).Year, (to ?? DateTime.Today).Month, 1);
        var result = new List<MonthlyProfitRow>();

        for (var cursor = new DateTime(rangeStart.Year, rangeStart.Month, 1);
             cursor <= lastMonthStart;
             cursor = cursor.AddMonths(1))
        {
            var monthStart = cursor;
            var monthEndExclusive = monthStart.AddMonths(1);
            var effectiveFrom = rangeStart > monthStart ? rangeStart : monthStart;
            var effectiveToExclusive = rangeEndExclusive.Value < monthEndExclusive
                ? rangeEndExclusive.Value
                : monthEndExclusive;

            if (effectiveFrom >= effectiveToExclusive)
                continue;

            var salesQ = foldInUsd
                ? InvoiceFilters.ForProfitAndSalesTotals(context.Invoices, context.InstallmentPlans, ReportCurrencyScope.All)
                : InvoiceFilters.ForProfitAndSalesTotals(context.Invoices, context.InstallmentPlans);
            salesQ = salesQ.Where(i => i.Date >= effectiveFrom && i.Date < effectiveToExclusive);
            var salesRows = await salesQ
                .Select(i => new { i.InvoiceType, i.NetAmount, i.Currency, i.FxRate })
                .ToListAsync();
            var sales = FinancialReportIqdFoldIn.SumSignedSalesInBaseIqd(
                salesRows.Select(r => (r.InvoiceType, r.NetAmount, r.Currency, r.FxRate)), foldInUsd);

            var purchases = await CalculateCogsAsync(context, effectiveFrom, effectiveToExclusive);
            var expenseQ = foldInUsd
                ? context.Expenses.AsQueryable()
                : context.Expenses.Where(e => e.Currency == AccountingCurrency.IQD);
            var expenseRows = await expenseQ
                .Where(e => e.Date >= effectiveFrom && e.Date < effectiveToExclusive)
                .Select(e => new { e.Amount, e.Currency, e.FxRate })
                .ToListAsync();
            var expenses = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                expenseRows.Select(r => (r.Amount, r.Currency, r.FxRate)), foldInUsd);
            var otherIncome = await SumOtherIncomeAsync(
                OtherIncomesForProfit(context, foldInUsd)
                    .Where(i => i.Date >= effectiveFrom && i.Date < effectiveToExclusive),
                foldInUsd);

            var gross = sales - purchases;
            var net = CompanyProfitMath.CardNet(gross, otherIncome, expenses);
            result.Add(new MonthlyProfitRow
            {
                Month = $"{cursor.Year}/{cursor.Month:D2}",
                Sales = sales,
                Purchases = purchases,
                GrossProfit = gross,
                OtherIncome = otherIncome,
                Expenses = expenses,
                NetProfit = net,
                ProfitMargin = sales > 0 ? Math.Round(gross / sales * 100, 1) : 0
            });
        }

        return result;
    }

    private static async Task<decimal> CalculateCogsAsync(AppDbContext context, DateTime? fromInclusive, DateTime? toExclusive)
        => await ProductCostHelper.CalculateCogsAsync(context, fromInclusive, toExclusive);

    public async Task<List<ProfitInvoiceDetailRow>> GetProfitInvoiceDetailsAsync(DateTime? from, DateTime? to)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));

        var invoicesQ = foldInUsd
            ? InvoiceFilters.ForProfitAndSalesTotals(context.Invoices, context.InstallmentPlans, ReportCurrencyScope.All)
            : InvoiceFilters.ForProfitAndSalesTotals(context.Invoices, context.InstallmentPlans);

        if (from.HasValue)
            invoicesQ = invoicesQ.Where(i => i.Date >= from.Value);
        if (to.HasValue)
            invoicesQ = invoicesQ.Where(i => i.Date < EndOfDay(to));

        var invoices = await invoicesQ
            .Include(i => i.Customer)
            .Include(i => i.Items)
            .OrderByDescending(i => i.Date)
            .ToListAsync();
        if (invoices.Count == 0)
            return [];

        var soldItems = invoices
            .SelectMany(i => i.Items.Where(ii => ii.ProductId != null))
            .ToList();

        var productIds = soldItems.Select(ii => ii.ProductId!.Value).Distinct().ToList();
        var stocks = await context.WarehouseStocks
            .Where(ws => productIds.Contains(ws.ProductId))
            .ToListAsync();

        var purchasesByProduct = await ProductCostHelper.GetPurchaseItemsByProductAsync(context, productIds);
        if (to.HasValue)
        {
            var end = EndOfDay(to);
            purchasesByProduct = purchasesByProduct.ToDictionary(
                kv => kv.Key,
                kv => kv.Value
                    .Where(ii => ii.Invoice == null || !end.HasValue || ii.Invoice.Date < end.Value)
                    .ToList());
        }

        var rows = new List<ProfitInvoiceDetailRow>();
        foreach (var invoice in invoices)
        {
            decimal cost = 0;
            var lineItems = invoice.Items.Where(ii => ii.ProductId != null).ToList();
            var isReturn = invoice.InvoiceType == InvoiceType.SaleReturn;
            foreach (var item in lineItems)
            {
                var productId = item.ProductId!.Value;
                var productPurchases = purchasesByProduct.GetValueOrDefault(productId) ?? [];
                var avgCost = ProductCostHelper.ComputeAverageUnitCostForProduct(productPurchases, stocks, productId);
                var qty = isReturn ? -Math.Abs(item.Quantity) : item.Quantity;
                cost += Math.Round(qty * avgCost, 0);
            }

            var revenue = FinancialReportIqdFoldIn.AmountInBaseIqd(
                InvoiceFilters.SignedNetAmount(invoice), invoice.Currency, invoice.FxRate, foldInUsd);
            var profit = revenue - cost;
            rows.Add(new ProfitInvoiceDetailRow
            {
                InvoiceId = invoice.Id,
                InvoiceNumber = invoice.InvoiceNumber,
                Date = invoice.Date,
                CustomerName = invoice.Customer?.Name ?? "—",
                CustomerFileNumber = invoice.Customer?.FileNumber,
                InvoiceTypeLabel = invoice.InvoiceType switch
                {
                    InvoiceType.Installment => "أقساط",
                    InvoiceType.SaleReturn => "مرتجع مبيعات",
                    _ => "مبيعات"
                },
                ItemCount = lineItems.Count,
                Revenue = revenue,
                Cost = cost,
                GrossProfit = profit,
                MarginPercent = revenue != 0 ? Math.Round(profit / revenue * 100, 1) : 0
            });
        }

        return rows;
    }

    // ══════════════════════════════════════════════════════════════
    // INSTALLMENTS
    // ══════════════════════════════════════════════════════════════

    public async Task<InstallmentsSummaryResult> GetInstallmentsSummaryAsync(DateTime? from, DateTime? to, int? customerId, string? status)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));
        var plansQ = context.InstallmentPlans.Include(p => p.Customer).Include(p => p.Installments).Include(p => p.Invoice)
            .Where(p => foldInUsd || p.Invoice!.Currency == AccountingCurrency.IQD);
        if (customerId.HasValue) plansQ = plansQ.Where(p => p.CustomerId == customerId.Value);
        var plans = await plansQ.ToListAsync();

        var rows = new List<InstallmentSummaryRow>();
        foreach (var plan in plans)
        {
            var inv = plan.Invoice!;
            decimal InBase(decimal amount) =>
                FinancialReportIqdFoldIn.AmountInBaseIqd(amount, inv.Currency, inv.FxRate, foldInUsd);

            var insts = plan.Installments.Where(i => !i.IsDeleted).ToList();
            if (from.HasValue) insts = insts.Where(i => i.DueDate >= from.Value).ToList();
            if (to.HasValue) insts = insts.Where(i => i.DueDate < EndOfDay(to)).ToList();
            if (insts.Count == 0) continue;

            var total = insts.Sum(i => InBase(i.Amount));
            var paid = insts.Sum(i => InBase(i.PaidAmount));
            var remaining = insts.Sum(i => InBase(i.RemainingAmount));
            var hasOverdue = insts.Any(i => i.Status == InstallmentStatus.Overdue);
            var allPaid = insts.All(i => i.Status == InstallmentStatus.Paid);
            var statusText = allPaid ? "\u0645\u0633\u062f\u062f" : hasOverdue ? "\u0645\u062a\u0623\u062e\u0631" : "\u0642\u064a\u062f \u0627\u0644\u062a\u0633\u062f\u064a\u062f";

            if (!string.IsNullOrEmpty(status) && status != "\u0627\u0644\u0643\u0644" && statusText != status) continue;

            rows.Add(new InstallmentSummaryRow
            {
                CustomerName = plan.Customer?.Name ?? "\u2014",
                CustomerFileNumber = plan.Customer?.FileNumber,
                PlanNumber = plan.Id.ToString(),
                TotalAmount = total, PaidAmount = paid, RemainingAmount = remaining,
                Currency = inv.Currency,
                InstallmentCount = insts.Count, Status = statusText
            });
        }

        var allInsts = plans.SelectMany(p => p.Installments.Where(i => !i.IsDeleted)
            .Select(i => new { Inst = i, Inv = p.Invoice! })).ToList();
        var paidInsts = allInsts.Where(x => x.Inst.Status == InstallmentStatus.Paid);
        var overdueInsts = allInsts.Where(x => x.Inst.Status == InstallmentStatus.Overdue);
        var unpaidInsts = allInsts.Where(x => x.Inst.Status != InstallmentStatus.Paid);
        decimal InBaseAll(decimal amount, Invoice inv) =>
            FinancialReportIqdFoldIn.AmountInBaseIqd(amount, inv.Currency, inv.FxRate, foldInUsd);

        return new InstallmentsSummaryResult
        {
            TotalAmount = allInsts.Sum(x => InBaseAll(x.Inst.Amount, x.Inv)),
            PaidAmount = allInsts.Sum(x => InBaseAll(x.Inst.PaidAmount, x.Inv)),
            UnpaidAmount = unpaidInsts.Sum(x => InBaseAll(x.Inst.RemainingAmount, x.Inv)),
            OverdueAmount = overdueInsts.Sum(x => InBaseAll(x.Inst.RemainingAmount, x.Inv)),
            TotalCount = allInsts.Count, PaidCount = paidInsts.Count(),
            UnpaidCount = unpaidInsts.Count(), OverdueCount = overdueInsts.Count(),
            Rows = rows,
            StatusChart =
            [
                new() { Name = "مسدد", Amount = paidInsts.Count() },
                new() { Name = "جزئي", Amount = allInsts.Count(x => x.Inst.Status == InstallmentStatus.PartiallyPaid) },
                new() { Name = "معلق", Amount = allInsts.Count(x => x.Inst.Status == InstallmentStatus.Pending) },
                new() { Name = "متأخر", Amount = overdueInsts.Count() }
            ],
            MonthlyCollectionChart = allInsts.Where(x => x.Inst.PaymentDate.HasValue)
                .GroupBy(x => new DateTime(x.Inst.PaymentDate!.Value.Year, x.Inst.PaymentDate.Value.Month, 1))
                .Select(g => new DailyAmountPoint { Date = g.Key, Amount = g.Sum(x => InBaseAll(x.Inst.PaidAmount, x.Inv)) })
                .OrderBy(d => d.Date).ToList()
        };
    }

    public async Task<InstallmentDetailResult> GetInstallmentDetailAsync(int customerId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));
        var plans = await context.InstallmentPlans
            .Include(p => p.Customer).Include(p => p.Installments).Include(p => p.Invoice)
            .Where(p => p.CustomerId == customerId
                        && (foldInUsd || p.Invoice!.Currency == AccountingCurrency.IQD)).ToListAsync();

        var allInsts = plans.SelectMany(p => p.Installments.Where(i => !i.IsDeleted)
            .Select(i => new { Inst = i, Inv = p.Invoice! })).ToList();
        decimal InBase(decimal amount, Invoice inv) =>
            FinancialReportIqdFoldIn.AmountInBaseIqd(amount, inv.Currency, inv.FxRate, foldInUsd);
        var totalAmt = allInsts.Sum(x => InBase(x.Inst.Amount, x.Inv));
        var paidAmt = allInsts.Sum(x => InBase(x.Inst.PaidAmount, x.Inv));

        return new InstallmentDetailResult
        {
            CustomerName = plans.FirstOrDefault()?.Customer?.Name ?? "\u2014",
            CustomerFileNumber = plans.FirstOrDefault()?.Customer?.FileNumber,
            PlanCount = plans.Count, TotalAmount = totalAmt,
            CollectionRate = totalAmt > 0 ? Math.Round(paidAmt / totalAmt * 100, 1) : 0,
            AverageInstallment = allInsts.Count > 0 ? totalAmt / allInsts.Count : 0,
            Rows = allInsts.OrderBy(x => x.Inst.DueDate).Select(x => new InstallmentDetailRow
            {
                DueDate = x.Inst.DueDate,
                Amount = InBase(x.Inst.Amount, x.Inv),
                PaidAmount = InBase(x.Inst.PaidAmount, x.Inv),
                RemainingAmount = InBase(x.Inst.RemainingAmount, x.Inv),
                PaymentDate = x.Inst.PaymentDate,
                PlanNumber = x.Inst.InstallmentPlanId.ToString(),
                Status = x.Inst.Status switch
                {
                    InstallmentStatus.Paid => "\u0645\u0633\u062f\u062f",
                    InstallmentStatus.PartiallyPaid => "\u062c\u0632\u0626\u064a",
                    InstallmentStatus.Overdue => "\u0645\u062a\u0623\u062e\u0631",
                    _ => "\u0645\u0639\u0644\u0642"
                }
            }).ToList(),
            MonthlyDueChart = allInsts.GroupBy(x => new DateTime(x.Inst.DueDate.Year, x.Inst.DueDate.Month, 1))
                .Select(g => new DailyAmountPoint { Date = g.Key, Amount = g.Sum(x => InBase(x.Inst.Amount, x.Inv)) })
                .OrderBy(d => d.Date).ToList()
        };
    }

    public async Task<PaidInstallmentsResult> GetPaidInstallmentsAsync(DateTime? from, DateTime? to, int? customerId, int? cashBoxId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));
        var query = context.Installments
            .Include(i => i.InstallmentPlan).ThenInclude(p => p.Customer)
            .Include(i => i.InstallmentPlan).ThenInclude(p => p!.Invoice)
            .Include(i => i.CashBox)
            .Where(i => i.Status == InstallmentStatus.Paid
                        && (foldInUsd || i.InstallmentPlan!.Invoice!.Currency == AccountingCurrency.IQD));

        if (from.HasValue) query = query.Where(i => i.PaymentDate >= from.Value);
        if (to.HasValue) query = query.Where(i => i.PaymentDate < EndOfDay(to));
        if (customerId.HasValue) query = query.Where(i => i.InstallmentPlan.CustomerId == customerId.Value);
        if (cashBoxId.HasValue) query = query.Where(i => i.CashBoxId == cashBoxId.Value);

        var insts = await query.OrderByDescending(i => i.PaymentDate).ToListAsync();
        decimal PaidInBase(Installment i)
        {
            var inv = i.InstallmentPlan!.Invoice!;
            return FinancialReportIqdFoldIn.AmountInBaseIqd(i.PaidAmount, inv.Currency, inv.FxRate, foldInUsd);
        }

        return new PaidInstallmentsResult
        {
            TotalPaid = insts.Sum(PaidInBase),
            PaidCount = insts.Count,
            MaxPaid = insts.Count > 0 ? insts.Max(PaidInBase) : 0,
            AveragePaymentDays = insts.Count > 0 ? (decimal)Math.Round(insts.Where(i => i.PaymentDate.HasValue).Average(i => (i.PaymentDate!.Value - i.DueDate).TotalDays), 0) : 0,
            Rows = insts.Select(i => new PaidInstallmentRow
            {
                CustomerName = i.InstallmentPlan?.Customer?.Name ?? "\u2014",
                CustomerFileNumber = i.InstallmentPlan?.Customer?.FileNumber,
                PlanNumber = i.InstallmentPlanId.ToString(),
                Amount = PaidInBase(i),
                OriginalAmount = i.PaidAmount,
                Currency = i.InstallmentPlan!.Invoice!.Currency,
                PaymentDate = i.PaymentDate ?? i.DueDate,
                CashBoxName = i.CashBox?.Name ?? "\u2014"
            }).ToList(),
            MonthlyChart = insts.Where(i => i.PaymentDate.HasValue)
                .GroupBy(i => new DateTime(i.PaymentDate!.Value.Year, i.PaymentDate.Value.Month, 1))
                .Select(g => new DailyAmountPoint { Date = g.Key, Amount = g.Sum(PaidInBase) })
                .OrderBy(d => d.Date).ToList(),
            ByCashBoxChart = insts.GroupBy(i => i.CashBox?.Name ?? "\u063a\u064a\u0631 \u0645\u062d\u062f\u062f")
                .Select(g => new NameAmountPoint { Name = g.Key, Amount = g.Sum(i => PaidInBase(i)) }).ToList()
        };
    }

    public async Task<UnpaidInstallmentsResult> GetUnpaidInstallmentsAsync(DateTime? from, DateTime? to, int? customerId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));
        var query = context.Installments
            .Include(i => i.InstallmentPlan).ThenInclude(p => p.Customer)
            .Include(i => i.InstallmentPlan).ThenInclude(p => p!.Invoice)
            .Where(i => i.Status != InstallmentStatus.Paid
                        && (foldInUsd || i.InstallmentPlan!.Invoice!.Currency == AccountingCurrency.IQD));

        if (from.HasValue) query = query.Where(i => i.DueDate >= from.Value);
        if (to.HasValue) query = query.Where(i => i.DueDate < EndOfDay(to));
        if (customerId.HasValue) query = query.Where(i => i.InstallmentPlan.CustomerId == customerId.Value);

        var insts = await query.OrderBy(i => i.DueDate).ToListAsync();
        var today = DateTime.Today;
        decimal RemainingInBase(Installment i)
        {
            var inv = i.InstallmentPlan!.Invoice!;
            return FinancialReportIqdFoldIn.AmountInBaseIqd(i.RemainingAmount, inv.Currency, inv.FxRate, foldInUsd);
        }

        return new UnpaidInstallmentsResult
        {
            TotalUnpaid = insts.Sum(RemainingInBase),
            UnpaidCount = insts.Count,
            CustomerCount = insts.Select(i => i.InstallmentPlan?.CustomerId).Distinct().Count(),
            OldestOverdueDays = insts.Where(i => i.DueDate < today).Select(i => (today - i.DueDate).Days).DefaultIfEmpty(0).Max(),
            Rows = insts.Select(i => new UnpaidInstallmentRow
            {
                InstallmentId = i.Id,
                InvoiceId = i.InstallmentPlan?.InvoiceId ?? 0,
                CustomerName = i.InstallmentPlan?.Customer?.Name ?? "\u2014",
                CustomerFileNumber = i.InstallmentPlan?.Customer?.FileNumber,
                PlanNumber = i.InstallmentPlanId.ToString(),
                DueDate = i.DueDate,
                Amount = RemainingInBase(i),
                RemainingAmount = RemainingInBase(i),
                OriginalRemainingAmount = i.RemainingAmount,
                Currency = i.InstallmentPlan!.Invoice!.Currency,
                OverdueDays = i.DueDate < today ? (today - i.DueDate).Days : 0
            }).ToList(),
            ByCustomerChart = insts.GroupBy(i => i.InstallmentPlan?.Customer?.Name ?? "\u2014")
                .Select(g => new NameAmountPoint { Name = g.Key, Amount = g.Sum(i => RemainingInBase(i)) })
                .OrderByDescending(x => x.Amount).Take(10).ToList()
        };
    }

    public async Task<OverdueResult> GetOverdueReportAsync(DateTime asOfDate, int? minDaysOverdue, int? customerId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));

        // ── 1. Overdue installments ────────────────────────────────
        var instQuery = context.Installments
            .Include(i => i.InstallmentPlan).ThenInclude(p => p.Customer)
            .Include(i => i.InstallmentPlan).ThenInclude(p => p!.Invoice)
            .Where(i => i.Status != InstallmentStatus.Paid
                        && i.DueDate < asOfDate
                        && (foldInUsd || i.InstallmentPlan!.Invoice!.Currency == AccountingCurrency.IQD));

        if (customerId.HasValue) instQuery = instQuery.Where(i => i.InstallmentPlan.CustomerId == customerId.Value);

        var insts = await instQuery.OrderBy(i => i.DueDate).ToListAsync();
        if (minDaysOverdue.HasValue)
            insts = insts.Where(i => (asOfDate - i.DueDate).Days >= minDaysOverdue.Value).ToList();

        var rows = insts.Select(i =>
        {
            var inv = i.InstallmentPlan!.Invoice!;
            var overdue = FinancialReportIqdFoldIn.AmountInBaseIqd(i.RemainingAmount, inv.Currency, inv.FxRate, foldInUsd);
            return new OverdueRow
            {
                InstallmentId = i.Id,
                InvoiceId = i.InstallmentPlan?.InvoiceId ?? 0,
                CustomerName = i.InstallmentPlan?.Customer?.Name ?? "\u2014",
                CustomerFileNumber = i.InstallmentPlan?.Customer?.FileNumber,
                Phone = i.InstallmentPlan?.Customer?.Phone ?? "\u2014",
                PlanNumber = i.InstallmentPlanId.ToString(),
                OverdueAmount = overdue,
                OverdueDays = (asOfDate - i.DueDate).Days,
                LastPaymentDate = i.PaymentDate,
                DueDate = i.DueDate
            };
        }).ToList();

        // ── 2. Overdue credit invoices (آجل) ──────────────────────
        var creditQuery = context.Invoices
            .Include(i => i.Customer)
            .Where(i => i.PaymentMethod == PaymentMethod.Credit
                        && (foldInUsd || i.Currency == AccountingCurrency.IQD)
                        && i.CreditDueDate.HasValue
                        && i.CreditDueDate.Value.Date < asOfDate.Date
                        && (i.InvoiceType == InvoiceType.Sale || i.InvoiceType == InvoiceType.Installment));

        if (customerId.HasValue) creditQuery = creditQuery.Where(i => i.CustomerId == customerId.Value);

        var creditInvoices = await creditQuery.OrderBy(i => i.CreditDueDate).ToListAsync();
        if (minDaysOverdue.HasValue)
            creditInvoices = creditInvoices.Where(i => (asOfDate - i.CreditDueDate!.Value.Date).Days >= minDaysOverdue.Value).ToList();

        var creditRows = creditInvoices.Select(i =>
        {
            var raw = i.RemainingAmount > 0 ? i.RemainingAmount : i.NetAmount;
            var overdue = FinancialReportIqdFoldIn.AmountInBaseIqd(raw, i.Currency, i.FxRate, foldInUsd);
            return new OverdueRow
            {
                InstallmentId = 0,
                InvoiceId = i.Id,
                CustomerName = i.Customer?.Name ?? "\u2014",
                CustomerFileNumber = i.Customer?.FileNumber,
                Phone = i.Customer?.Phone ?? "\u2014",
                PlanNumber = i.InvoiceNumber,
                OverdueAmount = overdue,
                OverdueDays = (asOfDate.Date - i.CreditDueDate!.Value.Date).Days,
                LastPaymentDate = null,
                DueDate = i.CreditDueDate!.Value
            };
        }).ToList();

        rows.AddRange(creditRows);
        rows = rows.OrderByDescending(r => r.OverdueDays).ToList();

        var topCustomers = rows.GroupBy(r => r.CustomerName)
            .Select(g => new NameAmountPoint { Name = g.Key, Amount = g.Sum(r => r.OverdueAmount) })
            .OrderByDescending(x => x.Amount).Take(10).ToList();

        var buckets = new List<NameAmountPoint>
        {
            new() { Name = "1-30 \u064a\u0648\u0645", Amount = rows.Where(r => r.OverdueDays is >= 1 and <= 30).Sum(r => r.OverdueAmount) },
            new() { Name = "31-60 \u064a\u0648\u0645", Amount = rows.Where(r => r.OverdueDays is >= 31 and <= 60).Sum(r => r.OverdueAmount) },
            new() { Name = "61-90 \u064a\u0648\u0645", Amount = rows.Where(r => r.OverdueDays is >= 61 and <= 90).Sum(r => r.OverdueAmount) },
            new() { Name = "+90 \u064a\u0648\u0645", Amount = rows.Where(r => r.OverdueDays > 90).Sum(r => r.OverdueAmount) }
        };

        return new OverdueResult
        {
            OverdueCustomerCount = rows.Select(r => r.CustomerName).Distinct().Count(),
            TotalOverdueAmount = rows.Sum(r => r.OverdueAmount),
            TopOverdueCustomer = topCustomers.FirstOrDefault()?.Name ?? "\u2014",
            AverageOverdueDays = rows.Count > 0 ? (int)rows.Average(r => r.OverdueDays) : 0,
            Rows = rows, TopCustomersChart = topCustomers, OverdueBucketChart = buckets
        };
    }

    // ══════════════════════════════════════════════════════════════
    // CUSTOMER STATEMENT
    // ══════════════════════════════════════════════════════════════

    public async Task<CustomerStatementResult> GetCustomerStatementAsync(int customerId, DateTime? from = null, DateTime? to = null)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var customer = await context.Customers.FirstOrDefaultAsync(c => c.Id == customerId);
        if (customer is null) return new CustomerStatementResult { CustomerName = "\u2014" };

        // إصلاح سندات قبض الدين القديمة التي لم تُطبَّق على الفواتير الآجلة
        await EnsureDebtReceiptsAppliedAsync(context, customerId);

        var invQ = context.Invoices.AsNoTracking()
            .Where(i => i.CustomerId == customerId &&
                        ((i.InvoiceType == InvoiceType.Sale || i.InvoiceType == InvoiceType.Installment) &&
                         (i.PaymentMethod == PaymentMethod.Credit || i.PaymentMethod == PaymentMethod.Installment)
                         || (i.InvoiceType == InvoiceType.SaleReturn && i.PaymentMethod == PaymentMethod.Credit)));
        if (from.HasValue) invQ = invQ.Where(i => i.Date >= from.Value);
        if (to.HasValue) invQ = invQ.Where(i => i.Date < EndOfDay(to));
        var invoices = await invQ.OrderBy(i => i.Date).ToListAsync();

        var vQ = context.Vouchers.AsNoTracking()
            .Where(v => v.CustomerId == customerId &&
                        (v.VoucherType == VoucherType.Receipt || v.VoucherType == VoucherType.DebtReceipt ||
                         v.VoucherType == VoucherType.Payment));
        if (from.HasValue) vQ = vQ.Where(v => v.Date >= from.Value);
        if (to.HasValue) vQ = vQ.Where(v => v.Date < EndOfDay(to));
        var vouchers = await vQ.OrderBy(v => v.Date).ToListAsync();

        var planIds = await context.InstallmentPlans.AsNoTracking()
            .Where(p => p.CustomerId == customerId)
            .Select(p => p.Id)
            .ToListAsync();

        var installmentPayments = new List<Installment>();
        if (planIds.Count > 0)
        {
            var instQ = context.Installments.AsNoTracking()
                .Include(i => i.InstallmentPlan!).ThenInclude(p => p.Invoice)
                .Where(i => planIds.Contains(i.InstallmentPlanId) && i.PaidAmount > 0);
            if (from.HasValue) instQ = instQ.Where(i => (i.PaymentDate ?? i.DueDate) >= from.Value);
            if (to.HasValue) instQ = instQ.Where(i => (i.PaymentDate ?? i.DueDate) < EndOfDay(to));
            installmentPayments = await instQ.OrderBy(i => i.PaymentDate).ToListAsync();
        }

        // رصيد مستحق حالي (كل الفترة) — لكل عملة على حدة
        var allCreditRows = await context.Invoices.AsNoTracking()
            .Where(i => i.CustomerId == customerId &&
                        (i.InvoiceType == InvoiceType.Sale || i.InvoiceType == InvoiceType.Installment) &&
                        i.PaymentMethod == PaymentMethod.Credit)
            .Select(i => new { i.Currency, i.RemainingAmount })
            .ToListAsync();
        var allReturnCreditRows = await context.Invoices.AsNoTracking()
            .Where(i => i.CustomerId == customerId &&
                        i.InvoiceType == InvoiceType.SaleReturn &&
                        i.PaymentMethod == PaymentMethod.Credit)
            .Select(i => new { i.Currency, i.RemainingAmount })
            .ToListAsync();
        var customerVoucherRows = await context.Vouchers.AsNoTracking()
            .Where(v => v.CustomerId == customerId &&
                        (v.VoucherType == VoucherType.Receipt || v.VoucherType == VoucherType.DebtReceipt ||
                         v.VoucherType == VoucherType.Payment))
            .Select(v => new CustomerBalanceVoucherRow
            {
                VoucherType = v.VoucherType,
                Amount = v.Amount,
                Notes = v.Notes,
                Currency = v.Currency,
                SettlementCurrency = v.SettlementCurrency,
                SettlementAmount = v.SettlementAmount,
                AppliedAmount = v.AppliedAmount,
                HasCustomer = true,
                HasSupplier = v.SupplierId != null,
                HasEmployee = v.EmployeeId != null
            })
            .ToListAsync();
        var customerEffects = customerVoucherRows
            .Select(v => VoucherSettlementMath.Describe(v.ToBalanceInput()))
            .ToList();
        var allReceiptRows = customerEffects
            .Where(e => e.UnappliedCredit > 0)
            .Select(e => new { e.Currency, Amount = e.UnappliedCredit })
            .ToList();
        var customerDebitRows = customerEffects
            .Where(e => e.CustomerDebit > 0)
            .Select(e => (e.Currency, e.CustomerDebit))
            .ToList();

        var installmentRemainingByCurrency = planIds.Count == 0
            ? new List<(AccountingCurrency Currency, decimal Amount)>()
            : (await context.Installments.AsNoTracking()
                .Where(i => planIds.Contains(i.InstallmentPlanId) && i.Status != InstallmentStatus.Paid)
                .Select(i => new { InvoiceCurrency = i.InstallmentPlan!.Invoice!.Currency, i.RemainingAmount })
                .ToListAsync())
                .Select(x => (Currency: x.InvoiceCurrency, Amount: x.RemainingAmount))
                .ToList();

        var receiptAdvancesWithReturns = allReceiptRows
            .Select(r => (r.Currency, r.Amount))
            .Concat(allReturnCreditRows.Select(r => (r.Currency, r.RemainingAmount)));

        var dualBalance = CustomerBalanceHelper.ComputeOutstandingBalances(
            allCreditRows.Select(r => (r.Currency, r.RemainingAmount)),
            installmentRemainingByCurrency,
            [],
            receiptAdvancesWithReturns,
            customerDebitRows);

        var unpaidInstallmentIqd = installmentRemainingByCurrency
            .Where(x => x.Currency == AccountingCurrency.IQD)
            .Sum(x => x.Amount);
        var unpaidInstallmentUsd = installmentRemainingByCurrency
            .Where(x => x.Currency == AccountingCurrency.USD)
            .Sum(x => x.Amount);

        var (ledgerRows, _) = CustomerBalanceHelper.BuildDualCustomerStatementLedger(
            invoices.Select(i => new CustomerBalanceInvoiceRow
            {
                Id = i.Id,
                Date = i.Date,
                InvoiceNumber = i.InvoiceNumber,
                InvoiceType = i.InvoiceType,
                PaymentMethod = i.PaymentMethod,
                NetAmount = i.NetAmount,
                PaidAmount = i.PaidAmount,
                RemainingAmount = i.RemainingAmount,
                Currency = i.Currency
            }),
            vouchers.Select(v => new CustomerBalanceVoucherRow
            {
                Id = v.Id,
                Date = v.Date,
                VoucherNumber = v.VoucherNumber,
                VoucherType = v.VoucherType,
                Amount = v.Amount,
                Notes = v.Notes,
                Currency = v.Currency,
                SettlementCurrency = v.SettlementCurrency,
                SettlementAmount = v.SettlementAmount,
                AppliedAmount = v.AppliedAmount,
                HasCustomer = true,
                HasSupplier = v.SupplierId != null,
                HasEmployee = v.EmployeeId != null
            }),
            installmentPayments.Select(i => new CustomerBalanceInstallmentPaymentRow
            {
                Id = i.Id,
                Date = i.PaymentDate ?? i.DueDate,
                PaidAmount = i.PaidAmount,
                Currency = i.InstallmentPlan?.Invoice?.Currency ?? AccountingCurrency.IQD
            }),
            new DualCurrencyBalance(unpaidInstallmentIqd, unpaidInstallmentUsd));

        var rows = ledgerRows.Select(r => new CustomerStatementRow
        {
            Date = r.Date,
            Description = r.Description,
            Debit = r.Debit,
            Credit = r.Credit,
            RunningBalance = r.RunningBalance,
            Currency = r.Currency,
            SourceKind = r.SourceKind,
            DocumentId = r.DocumentId
        }).ToList();

        return new CustomerStatementResult
        {
            CustomerName = customer.Name,
            CustomerFileNumber = customer.FileNumber,
            TotalDebit = rows.Where(r => r.Currency == AccountingCurrency.IQD).Sum(r => r.Debit),
            TotalCredit = rows.Where(r => r.Currency == AccountingCurrency.IQD).Sum(r => r.Credit),
            TotalDebitUsd = rows.Where(r => r.Currency == AccountingCurrency.USD).Sum(r => r.Debit),
            TotalCreditUsd = rows.Where(r => r.Currency == AccountingCurrency.USD).Sum(r => r.Credit),
            Balance = dualBalance.Iqd,
            BalanceUsd = dualBalance.Usd,
            TransactionCount = rows.Count,
            Rows = rows
        };
    }

    /// <summary>يطبق سندات قبض الدين غير المعلّمة على الفواتير الآجلة (إصلاح بيانات قديمة).</summary>
    private static async Task EnsureDebtReceiptsAppliedAsync(AppDbContext context, int customerId)
    {
        var pending = await context.Vouchers
            .Where(v => v.CustomerId == customerId &&
                        v.VoucherType == VoucherType.DebtReceipt &&
                        (v.Notes == null || !v.Notes.Contains(CustomerBalanceHelper.DebtReceiptAppliedMarker)))
            .OrderBy(v => v.Date)
            .ThenBy(v => v.Id)
            .ToListAsync();

        if (pending.Count == 0)
            return;

        var creditInvoices = await context.Invoices
            .Where(i => i.CustomerId == customerId &&
                        i.PaymentMethod == PaymentMethod.Credit &&
                        i.RemainingAmount > 0)
            .OrderBy(i => i.Date)
            .ThenBy(i => i.Id)
            .ToListAsync();

        foreach (var voucher in pending)
        {
            if (!VoucherSettlementMath.ShouldRepairLegacyUnmarked(voucher.Notes, voucher.AppliedAmount))
                continue;
            if (voucher.InvoiceId is int linkedId && creditInvoices.All(i => i.Id != linkedId))
                continue;

            var openDocs = creditInvoices
                .Where(i => voucher.InvoiceId is not int only || i.Id == only)
                .Select(i => new SettlementOpenDocument
                {
                    Id = i.Id,
                    Date = i.Date,
                    NetAmount = i.NetAmount,
                    PaidAmount = i.PaidAmount,
                    RemainingAmount = i.RemainingAmount,
                    Currency = i.Currency
                })
                .ToList();

            var plan = VoucherSettlementMath.Build(new VoucherSettlementRequest
            {
                VoucherType = voucher.VoucherType,
                CashCurrency = voucher.Currency,
                CashAmount = voucher.Amount,
                FxRate = voucher.Currency == AccountingCurrency.IQD ? 1m : voucher.FxRate,
                SettlementCurrency = voucher.Currency,
                HasCustomer = true,
                LinkedInvoiceId = voucher.InvoiceId,
                Invoices = openDocs
            });

            foreach (var slice in plan.Slices)
            {
                var inv = creditInvoices.First(i => i.Id == slice.TargetId);
                inv.PaidAmount += slice.Amount;
                inv.RemainingAmount = Math.Max(0, inv.NetAmount - inv.PaidAmount);
                inv.IsCreditPaid = inv.RemainingAmount <= 0;
                inv.UpdatedAt = DateTime.UtcNow;
                inv.UpdatedBy = "balance-repair";
            }

            voucher.SettlementCurrency = plan.SettlementCurrency;
            voucher.SettlementAmount = plan.SettlementAmount;
            voucher.AppliedAmount = plan.AppliedAmount;
            voucher.AllocationJson = VoucherSettlementMath.SerializeSlices(plan.Slices);
            voucher.Notes = VoucherSettlementMath.StampNotes(voucher.Notes, plan, voucher.Currency);
            voucher.UpdatedAt = DateTime.UtcNow;
            voucher.UpdatedBy = "balance-repair";
        }

        await context.SaveChangesAsync();
    }

    // ══════════════════════════════════════════════════════════════
    // SUPPLIER STATEMENT
    // ══════════════════════════════════════════════════════════════

    public async Task<SupplierStatementResult> GetSupplierStatementAsync(int supplierId, DateTime? from = null, DateTime? to = null)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var supplier = await context.Suppliers.FirstOrDefaultAsync(s => s.Id == supplierId);
        if (supplier is null) return new SupplierStatementResult { SupplierName = "\u2014" };

        await EnsureSupplierPaymentsAppliedAsync(context, supplierId);

        var rows = new List<SupplierStatementRow>();
        foreach (var currency in new[] { AccountingCurrency.IQD, AccountingCurrency.USD })
        {
            var currencyRows = new List<SupplierStatementRow>();
            var invQ = context.Invoices
                .Where(i => i.SupplierId == supplierId &&
                            i.InvoiceType == InvoiceType.Purchase &&
                            i.PaymentMethod == PaymentMethod.Credit &&
                            i.Currency == currency);
            if (from.HasValue) invQ = invQ.Where(i => i.Date >= from.Value);
            if (to.HasValue) invQ = invQ.Where(i => i.Date < EndOfDay(to));
            foreach (var inv in await invQ.OrderBy(i => i.Date).ToListAsync())
            {
                currencyRows.Add(new SupplierStatementRow
                {
                    Date = inv.Date,
                    Description = $"فاتورة مشتريات {inv.InvoiceNumber}",
                    Credit = inv.NetAmount,
                    Currency = currency
                });
                if (inv.PaidAmount > 0)
                {
                    currencyRows.Add(new SupplierStatementRow
                    {
                        Date = inv.Date,
                        Description = $"تسديد فاتورة مشتريات آجلة {inv.InvoiceNumber}",
                        Debit = inv.PaidAmount,
                        Currency = currency
                    });
                }
            }

            var returnQ = context.Invoices
                .Where(i => i.SupplierId == supplierId &&
                            i.InvoiceType == InvoiceType.PurchaseReturn &&
                            i.PaymentMethod == PaymentMethod.Credit &&
                            i.Currency == currency &&
                            i.RemainingAmount > 0);
            if (from.HasValue) returnQ = returnQ.Where(i => i.Date >= from.Value);
            if (to.HasValue) returnQ = returnQ.Where(i => i.Date < EndOfDay(to));
            foreach (var inv in await returnQ.OrderBy(i => i.Date).ToListAsync())
            {
                currencyRows.Add(new SupplierStatementRow
                {
                    Date = inv.Date,
                    Description = $"رصيد دائن مرتجع مشتريات {inv.InvoiceNumber}",
                    Debit = inv.RemainingAmount,
                    Currency = currency
                });
            }

            var vQ = context.Vouchers.AsNoTracking().Where(v => v.SupplierId == supplierId &&
                                                v.VoucherType == VoucherType.Payment);
            if (from.HasValue) vQ = vQ.Where(v => v.Date >= from.Value);
            if (to.HasValue) vQ = vQ.Where(v => v.Date < EndOfDay(to));
            foreach (var v in await vQ.OrderBy(v => v.Date).ToListAsync())
            {
                if (v.AppliedAmount is null && v.InvoiceId.HasValue)
                    continue;
                var effect = VoucherSettlementMath.Describe(new VoucherBalanceInput(
                    v.VoucherType, v.Currency, v.Amount, v.Notes,
                    v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                    v.CustomerId.HasValue, true, v.EmployeeId.HasValue));
                if (effect.Currency != currency || effect.UnappliedCredit <= 0)
                    continue;
                currencyRows.Add(new SupplierStatementRow
                {
                    Date = v.Date,
                    Description = $"سند صرف {v.VoucherNumber}",
                    Debit = effect.UnappliedCredit,
                    Currency = currency
                });
            }

            currencyRows = currencyRows.OrderBy(r => r.Date).ToList();
            decimal bal = 0;
            foreach (var r in currencyRows)
            {
                bal += r.Credit - r.Debit;
                r.RunningBalance = bal;
            }
            rows.AddRange(currencyRows);
        }

        rows = rows.OrderBy(r => r.Date).ThenBy(r => r.Currency).ToList();
        var iqdRows = rows.Where(r => r.Currency == AccountingCurrency.IQD).ToList();
        var usdRows = rows.Where(r => r.Currency == AccountingCurrency.USD).ToList();

        // الرصيد المعتمد = متبقي المشتريات الآجلة − سندات الصرف غير المطبّقة − أرصدة مرتجعات الآجل
        // (لا يعتمد فقط على آخر RunningBalance لتفادي أي لبس في إشارة المرتجع)
        var creditRemainingIqd = await context.Invoices.AsNoTracking()
            .Where(i => i.SupplierId == supplierId &&
                        i.InvoiceType == InvoiceType.Purchase &&
                        i.PaymentMethod == PaymentMethod.Credit &&
                        i.Currency == AccountingCurrency.IQD &&
                        i.RemainingAmount > 0)
            .SumAsync(i => (decimal?)i.RemainingAmount) ?? 0m;
        var returnCreditsIqd = await context.Invoices.AsNoTracking()
            .Where(i => i.SupplierId == supplierId &&
                        i.InvoiceType == InvoiceType.PurchaseReturn &&
                        i.PaymentMethod == PaymentMethod.Credit &&
                        i.Currency == AccountingCurrency.IQD &&
                        i.RemainingAmount > 0)
            .SumAsync(i => (decimal?)i.RemainingAmount) ?? 0m;
        var supplierPayments = await context.Vouchers.AsNoTracking()
            .Where(v => v.SupplierId == supplierId && v.VoucherType == VoucherType.Payment)
            .Select(v => new
            {
                v.VoucherType, v.Currency, v.Amount, v.Notes, v.SettlementCurrency,
                v.SettlementAmount, v.AppliedAmount, v.CustomerId, v.EmployeeId, v.InvoiceId
            })
            .ToListAsync();
        decimal UnappliedFor(AccountingCurrency currency) => supplierPayments
            .Where(v => !(v.AppliedAmount is null && v.InvoiceId.HasValue))
            .Select(v => VoucherSettlementMath.Describe(new VoucherBalanceInput(
                v.VoucherType, v.Currency, v.Amount, v.Notes,
                v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                v.CustomerId.HasValue, true, v.EmployeeId.HasValue)))
            .Where(e => e.Currency == currency)
            .Sum(e => e.UnappliedCredit);
        var unappliedIqd = UnappliedFor(AccountingCurrency.IQD);

        var creditRemainingUsd = await context.Invoices.AsNoTracking()
            .Where(i => i.SupplierId == supplierId &&
                        i.InvoiceType == InvoiceType.Purchase &&
                        i.PaymentMethod == PaymentMethod.Credit &&
                        i.Currency == AccountingCurrency.USD &&
                        i.RemainingAmount > 0)
            .SumAsync(i => (decimal?)i.RemainingAmount) ?? 0m;
        var returnCreditsUsd = await context.Invoices.AsNoTracking()
            .Where(i => i.SupplierId == supplierId &&
                        i.InvoiceType == InvoiceType.PurchaseReturn &&
                        i.PaymentMethod == PaymentMethod.Credit &&
                        i.Currency == AccountingCurrency.USD &&
                        i.RemainingAmount > 0)
            .SumAsync(i => (decimal?)i.RemainingAmount) ?? 0m;
        var unappliedUsd = UnappliedFor(AccountingCurrency.USD);

        var balanceIqd = SupplierBalanceHelper.ComputeSignedPayables(
            creditRemainingIqd, unappliedIqd + returnCreditsIqd);
        var balanceUsd = SupplierBalanceHelper.ComputeSignedPayables(
            creditRemainingUsd, unappliedUsd + returnCreditsUsd);

        if (iqdRows.Count > 0 && Math.Abs(iqdRows[^1].RunningBalance - balanceIqd) >= 0.01m)
            iqdRows[^1].RunningBalance = balanceIqd;
        if (usdRows.Count > 0 && Math.Abs(usdRows[^1].RunningBalance - balanceUsd) >= 0.01m)
            usdRows[^1].RunningBalance = balanceUsd;

        return new SupplierStatementResult
        {
            SupplierName = supplier.Name,
            TotalDebit = iqdRows.Sum(r => r.Debit),
            TotalCredit = iqdRows.Sum(r => r.Credit),
            Balance = balanceIqd,
            BalanceUsd = balanceUsd,
            InvoiceCount = rows.Count(r => r.Credit > 0),
            Rows = rows
        };
    }

    private static async Task EnsureSupplierPaymentsAppliedAsync(AppDbContext context, int supplierId)
    {
        var pending = await context.Vouchers
            .Where(v => v.SupplierId == supplierId &&
                        v.VoucherType == VoucherType.Payment &&
                        !v.InvoiceId.HasValue &&
                        (v.Notes == null || !v.Notes.Contains(SupplierBalanceHelper.PaymentAppliedMarker)))
            .OrderBy(v => v.Date)
            .ThenBy(v => v.Id)
            .ToListAsync();

        if (pending.Count == 0)
            return;

        var creditInvoices = await context.Invoices
            .Where(i => i.SupplierId == supplierId &&
                        i.InvoiceType == InvoiceType.Purchase &&
                        i.PaymentMethod == PaymentMethod.Credit &&
                        i.RemainingAmount > 0)
            .OrderBy(i => i.Date)
            .ThenBy(i => i.Id)
            .ToListAsync();

        foreach (var voucher in pending)
        {
            if (!VoucherSettlementMath.ShouldRepairLegacyUnmarked(voucher.Notes, voucher.AppliedAmount))
                continue;

            var openDocs = creditInvoices
                .Select(i => new SettlementOpenDocument
                {
                    Id = i.Id,
                    Date = i.Date,
                    NetAmount = i.NetAmount,
                    PaidAmount = i.PaidAmount,
                    RemainingAmount = i.RemainingAmount,
                    Currency = i.Currency
                })
                .ToList();

            var plan = VoucherSettlementMath.Build(new VoucherSettlementRequest
            {
                VoucherType = voucher.VoucherType,
                CashCurrency = voucher.Currency,
                CashAmount = voucher.Amount,
                FxRate = voucher.Currency == AccountingCurrency.IQD ? 1m : voucher.FxRate,
                SettlementCurrency = voucher.Currency,
                HasSupplier = true,
                Invoices = openDocs
            });

            foreach (var slice in plan.Slices)
            {
                var inv = creditInvoices.First(i => i.Id == slice.TargetId);
                inv.PaidAmount += slice.Amount;
                inv.RemainingAmount = Math.Max(0, inv.NetAmount - inv.PaidAmount);
                inv.IsCreditPaid = inv.RemainingAmount <= 0;
                inv.UpdatedAt = DateTime.UtcNow;
                inv.UpdatedBy = "balance-repair";
            }

            voucher.SettlementCurrency = plan.SettlementCurrency;
            voucher.SettlementAmount = plan.SettlementAmount;
            voucher.AppliedAmount = plan.AppliedAmount;
            voucher.AllocationJson = VoucherSettlementMath.SerializeSlices(plan.Slices);
            voucher.Notes = VoucherSettlementMath.StampNotes(voucher.Notes, plan, voucher.Currency);
            voucher.UpdatedAt = DateTime.UtcNow;
            voucher.UpdatedBy = "balance-repair";
        }

        await context.SaveChangesAsync();
    }

    public async Task<InvestorStatementResult> GetInvestorStatementAsync(int investorId, DateTime? from = null, DateTime? to = null)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var investor = await context.Investors.FirstOrDefaultAsync(i => i.Id == investorId);
        if (investor is null) return new InvestorStatementResult { InvestorName = "\u2014" };

        var rows = new List<InvestorStatementRow>();

        if (investor.OpeningBalance > 0 && (!from.HasValue || from.Value <= investor.CreatedAt))
        {
            rows.Add(new InvestorStatementRow
            {
                Date = investor.CreatedAt,
                Description = "رصيد افتتاحي",
                Credit = investor.OpeningBalance
            });
        }

        var txQ = context.InvestorTransactions.Where(t => t.InvestorId == investorId);
        if (from.HasValue) txQ = txQ.Where(t => t.Date >= from.Value);
        if (to.HasValue) txQ = txQ.Where(t => t.Date < EndOfDay(to));
        foreach (var tx in await txQ.OrderBy(t => t.Date).ToListAsync())
        {
            rows.Add(new InvestorStatementRow
            {
                Date = tx.Date,
                Description = tx.Type == InvestorTransactionType.Deposit ? "إيداع" : "سحب",
                Credit = tx.Type == InvestorTransactionType.Deposit ? tx.Amount : 0,
                Debit = tx.Type == InvestorTransactionType.Withdrawal ? tx.Amount : 0
            });
        }

        var distQ = context.ProfitDistributionDetails
            .Include(d => d.ProfitDistribution)
            .Where(d => d.InvestorId == investorId);
        if (from.HasValue) distQ = distQ.Where(d => d.ProfitDistribution.Date >= from.Value);
        if (to.HasValue) distQ = distQ.Where(d => d.ProfitDistribution.Date < EndOfDay(to));
        foreach (var dist in await distQ.OrderBy(d => d.ProfitDistribution.Date).ToListAsync())
        {
            rows.Add(new InvestorStatementRow
            {
                Date = dist.ProfitDistribution.Date,
                Description = "توزيع أرباح",
                Credit = dist.Amount
            });
        }

        rows = rows.OrderBy(r => r.Date).ToList();
        decimal balance = 0;
        foreach (var r in rows)
        {
            balance += r.Credit - r.Debit;
            r.RunningBalance = balance;
        }

        return new InvestorStatementResult
        {
            InvestorName = investor.Name,
            TotalDebit = rows.Sum(r => r.Debit),
            TotalCredit = rows.Sum(r => r.Credit),
            Balance = balance,
            TransactionCount = rows.Count,
            Rows = rows
        };
    }

    // ══════════════════════════════════════════════════════════════
    // EXPENSES
    // ══════════════════════════════════════════════════════════════

    public async Task<ExpensesReportResult> GetExpensesReportAsync(DateTime? from, DateTime? to, int? expenseTypeId, int? cashBoxId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));
        var reportCurrency = AccountingCurrency.IQD;
        if (cashBoxId.HasValue)
        {
            reportCurrency = await context.CashBoxes.AsNoTracking()
                .Where(c => c.Id == cashBoxId.Value)
                .Select(c => c.Currency)
                .FirstOrDefaultAsync();
            foldInUsd = false;
        }

        var query = context.Expenses.Include(e => e.ExpenseType).Include(e => e.CashBox).AsQueryable();
        if (cashBoxId.HasValue || !foldInUsd)
            query = query.Where(e => e.Currency == reportCurrency);
        if (from.HasValue) query = query.Where(e => e.Date >= from.Value);
        if (to.HasValue) query = query.Where(e => e.Date < EndOfDay(to));
        if (expenseTypeId.HasValue) query = query.Where(e => e.ExpenseTypeId == expenseTypeId.Value);
        if (cashBoxId.HasValue) query = query.Where(e => e.CashBoxId == cashBoxId.Value);

        var expenses = await query.OrderByDescending(e => e.Date).ToListAsync();
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        decimal AmountOf(Expense e) =>
            FinancialReportIqdFoldIn.AmountInBaseIqd(e.Amount, e.Currency, e.FxRate, foldInUsd);

        return new ExpensesReportResult
        {
            TotalExpenses = expenses.Sum(AmountOf),
            TodayExpenses = expenses.Where(e => e.Date.Date == today).Sum(AmountOf),
            MonthExpenses = expenses.Where(e => e.Date >= monthStart).Sum(AmountOf),
            TopExpenseType = expenses.GroupBy(e => e.ExpenseType?.Name ?? "\u0623\u062e\u0631\u0649")
                .OrderByDescending(g => g.Sum(AmountOf)).FirstOrDefault()?.Key ?? "\u2014",
            Currency = reportCurrency,
            Rows = expenses.Select(e => new ExpenseReportRow
            {
                Date = e.Date, ExpenseTypeName = e.ExpenseType?.Name ?? "\u2014",
                Amount = AmountOf(e), CashBoxName = e.CashBox?.Name ?? "\u2014",
                Notes = e.Notes ?? "", CreatedBy = e.CreatedBy ?? "\u2014"
            }).ToList(),
            ByTypeChart = expenses.GroupBy(e => e.ExpenseType?.Name ?? "\u0623\u062e\u0631\u0649")
                .Select(g => new NameAmountPoint { Name = g.Key, Amount = g.Sum(AmountOf) }).ToList(),
            DailyChart = expenses.GroupBy(e => e.Date.Date)
                .Select(g => new DailyAmountPoint { Date = g.Key, Amount = g.Sum(AmountOf) })
                .OrderBy(d => d.Date).ToList()
        };
    }

    // ══════════════════════════════════════════════════════════════
    // INCOME & EXPENSE
    // ══════════════════════════════════════════════════════════════

    public async Task<IncomeExpenseResult> GetIncomeExpenseReportAsync(DateTime? from, DateTime? to)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var rows = new List<IncomeExpenseRow>();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));

        var salesQ = foldInUsd
            ? InvoiceFilters.ForProfitAndSalesTotals(context.Invoices, context.InstallmentPlans, ReportCurrencyScope.All)
            : InvoiceFilters.ForProfitAndSalesTotals(context.Invoices, context.InstallmentPlans, AccountingCurrency.IQD);
        var expQ = foldInUsd
            ? context.Expenses.Include(e => e.ExpenseType).AsQueryable()
            : context.Expenses.Include(e => e.ExpenseType).Where(e => e.Currency == AccountingCurrency.IQD);
        if (from.HasValue) { salesQ = salesQ.Where(i => i.Date >= from.Value); expQ = expQ.Where(e => e.Date >= from.Value); }
        if (to.HasValue) { salesQ = salesQ.Where(i => i.Date < EndOfDay(to)); expQ = expQ.Where(e => e.Date < EndOfDay(to)); }

        var salesRows = await salesQ
            .Select(i => new { i.InvoiceType, i.NetAmount, i.Currency, i.FxRate })
            .ToListAsync();
        var totalSales = FinancialReportIqdFoldIn.SumSignedSalesInBaseIqd(
            salesRows.Select(r => (r.InvoiceType, r.NetAmount, r.Currency, r.FxRate)), foldInUsd);

        var instQ = context.Installments.Where(i => i.PaidAmount > 0
                        && (foldInUsd || i.InstallmentPlan!.Invoice!.Currency == AccountingCurrency.IQD));
        if (from.HasValue) instQ = instQ.Where(i => i.PaymentDate >= from.Value);
        if (to.HasValue) instQ = instQ.Where(i => i.PaymentDate < EndOfDay(to));
        var instRows = await instQ
            .Select(i => new
            {
                i.PaidAmount,
                Currency = i.InstallmentPlan!.Invoice!.Currency,
                FxRate = i.InstallmentPlan!.Invoice!.FxRate
            })
            .ToListAsync();
        var instCollections = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            instRows.Select(r => (r.PaidAmount, r.Currency, r.FxRate)), foldInUsd);

        var recQ = context.Vouchers.Where(v =>
            (v.VoucherType == VoucherType.Receipt || v.VoucherType == VoucherType.DebtReceipt)
            && (foldInUsd || v.Currency == AccountingCurrency.IQD));
        if (from.HasValue) recQ = recQ.Where(v => v.Date >= from.Value);
        if (to.HasValue) recQ = recQ.Where(v => v.Date < EndOfDay(to));
        var receiptRows = await recQ
            .Select(v => new { v.Amount, v.Currency, v.FxRate })
            .ToListAsync();
        var receipts = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            receiptRows.Select(r => (r.Amount, r.Currency, r.FxRate)), foldInUsd);
        var otherIncomeQ = OtherIncomesForProfit(context, foldInUsd);
        if (from.HasValue) otherIncomeQ = otherIncomeQ.Where(i => i.Date >= from.Value);
        if (to.HasValue) otherIncomeQ = otherIncomeQ.Where(i => i.Date < EndOfDay(to));
        var otherIncome = await SumOtherIncomeAsync(otherIncomeQ, foldInUsd);

        var totalIncome = totalSales + instCollections + receipts + otherIncome;
        rows.Add(new IncomeExpenseRow { Section = "\u0627\u0644\u0648\u0627\u0631\u062f\u0627\u062a", Type = "\u0625\u064a\u0631\u0627\u062f", Description = "\u0645\u0628\u064a\u0639\u0627\u062a \u0646\u0642\u062f\u064a\u0629", Amount = totalSales });
        rows.Add(new IncomeExpenseRow { Section = "\u0627\u0644\u0648\u0627\u0631\u062f\u0627\u062a", Type = "\u0625\u064a\u0631\u0627\u062f", Description = "\u062a\u062d\u0635\u064a\u0644 \u0623\u0642\u0633\u0627\u0637", Amount = instCollections });
        rows.Add(new IncomeExpenseRow { Section = "\u0627\u0644\u0648\u0627\u0631\u062f\u0627\u062a", Type = "\u0625\u064a\u0631\u0627\u062f", Description = "\u0633\u0646\u062f\u0627\u062a \u0642\u0628\u0636", Amount = receipts });
        rows.Add(new IncomeExpenseRow { Section = "\u0627\u0644\u0648\u0627\u0631\u062f\u0627\u062a", Type = "\u0625\u064a\u0631\u0627\u062f \u0622\u062e\u0631", Description = "\u0625\u064a\u0631\u0627\u062f\u0627\u062a \u0623\u062e\u0631\u0649", Amount = otherIncome });

        var expenses = await expQ.ToListAsync();
        var grouped = expenses.GroupBy(e => e.ExpenseType?.Name ?? "\u0623\u062e\u0631\u0649");
        foreach (var g in grouped)
        {
            var amount = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                g.Select(e => (e.Amount, e.Currency, e.FxRate)), foldInUsd);
            rows.Add(new IncomeExpenseRow { Section = "\u0627\u0644\u0645\u0635\u0631\u0648\u0641\u0627\u062a", Type = "\u0645\u0635\u0631\u0648\u0641", Description = g.Key, Amount = amount });
        }

        var totalExpenses = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            expenses.Select(e => (e.Amount, e.Currency, e.FxRate)), foldInUsd);
        var net = totalIncome - totalExpenses;

        var f = from?.Date ?? DateTime.Today.AddMonths(-12);
        var tExclusive = EndOfDay(to ?? DateTime.Today) ?? DateTime.Today.AddDays(1);
        var tInclusive = tExclusive.AddTicks(-1);

        // المخطط الشهري: نفس مكوّنات الواردات (مبيعات + أقساط + سندات) وحتى نهاية يوم «إلى»
        var monthlySalesQ = foldInUsd
            ? InvoiceFilters.ForProfitAndSalesTotals(context.Invoices, context.InstallmentPlans, ReportCurrencyScope.All)
            : InvoiceFilters.ForProfitAndSalesTotals(context.Invoices, context.InstallmentPlans, AccountingCurrency.IQD);
        var monthlyIncomeRaw = await monthlySalesQ
            .Where(i => i.Date >= f && i.Date < tExclusive)
            .Select(i => new { i.Date, i.InvoiceType, i.NetAmount, i.Currency, i.FxRate })
            .ToListAsync();
        var monthlyByMonth = monthlyIncomeRaw
            .GroupBy(i => new { i.Date.Year, i.Date.Month })
            .ToDictionary(
                g => (g.Key.Year, g.Key.Month),
                g => FinancialReportIqdFoldIn.SumSignedSalesInBaseIqd(
                    g.Select(i => (i.InvoiceType, i.NetAmount, i.Currency, i.FxRate)), foldInUsd));

        // تحصيل أقساط وسندات ضمن نطاق المخطط
        var chartInstQ = context.Installments.Where(i => i.PaidAmount > 0
                        && i.PaymentDate != null
                        && i.PaymentDate >= f && i.PaymentDate < tExclusive
                        && (foldInUsd || i.InstallmentPlan!.Invoice!.Currency == AccountingCurrency.IQD));
        var chartInstRows = await chartInstQ
            .Select(i => new
            {
                Date = i.PaymentDate!.Value,
                i.PaidAmount,
                Currency = i.InstallmentPlan!.Invoice!.Currency,
                FxRate = i.InstallmentPlan!.Invoice!.FxRate
            })
            .ToListAsync();
        foreach (var g in chartInstRows.GroupBy(i => new { i.Date.Year, i.Date.Month }))
        {
            var key = (g.Key.Year, g.Key.Month);
            var add = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                g.Select(x => (x.PaidAmount, x.Currency, x.FxRate)), foldInUsd);
            monthlyByMonth[key] = monthlyByMonth.GetValueOrDefault(key) + add;
        }

        var chartRecQ = context.Vouchers.Where(v =>
            (v.VoucherType == VoucherType.Receipt || v.VoucherType == VoucherType.DebtReceipt)
            && v.Date >= f && v.Date < tExclusive
            && (foldInUsd || v.Currency == AccountingCurrency.IQD));
        var chartRecRows = await chartRecQ
            .Select(v => new { v.Date, v.Amount, v.Currency, v.FxRate })
            .ToListAsync();
        foreach (var g in chartRecRows.GroupBy(v => new { v.Date.Year, v.Date.Month }))
        {
            var key = (g.Key.Year, g.Key.Month);
            var add = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                g.Select(x => (x.Amount, x.Currency, x.FxRate)), foldInUsd);
            monthlyByMonth[key] = monthlyByMonth.GetValueOrDefault(key) + add;
        }

        var chartOtherQ = OtherIncomesForProfit(context, foldInUsd)
            .Where(i => i.Date >= f && i.Date < tExclusive);
        var chartOtherRows = await chartOtherQ
            .Select(i => new { i.Date, i.Amount, i.Currency, i.FxRate })
            .ToListAsync();
        foreach (var g in chartOtherRows.GroupBy(i => new { i.Date.Year, i.Date.Month }))
        {
            var key = (g.Key.Year, g.Key.Month);
            var add = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                g.Select(x => (x.Amount, x.Currency, x.FxRate)), foldInUsd);
            monthlyByMonth[key] = monthlyByMonth.GetValueOrDefault(key) + add;
        }

        var monthlyExpQ = foldInUsd
            ? context.Expenses.Where(e => e.Date >= f && e.Date < tExclusive)
            : context.Expenses.Where(e => e.Currency == AccountingCurrency.IQD && e.Date >= f && e.Date < tExclusive);
        var monthlyExpRaw = await monthlyExpQ
            .Select(e => new { e.Date, e.Amount, e.Currency, e.FxRate })
            .ToListAsync();
        var monthlyExp = monthlyExpRaw
            .GroupBy(e => new { e.Date.Year, e.Date.Month })
            .ToDictionary(
                g => (g.Key.Year, g.Key.Month),
                g => FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                    g.Select(e => (e.Amount, e.Currency, e.FxRate)), foldInUsd));

        var monthlyChart = new List<MonthlyIncomeExpensePoint>();
        for (var d = new DateTime(f.Year, f.Month, 1); d <= tInclusive; d = d.AddMonths(1))
        {
            var key = (d.Year, d.Month);
            monthlyChart.Add(new MonthlyIncomeExpensePoint
            {
                Month = $"{d.Year}/{d.Month:D2}",
                Income = monthlyByMonth.GetValueOrDefault(key),
                Expense = monthlyExp.GetValueOrDefault(key)
            });
        }

        return new IncomeExpenseResult
        {
            TotalIncome = totalIncome, TotalExpenses = totalExpenses, NetResult = net,
            ExpenseRate = totalIncome > 0 ? Math.Round(totalExpenses / totalIncome * 100, 1) : 0,
            Rows = rows, MonthlyChart = monthlyChart
        };
    }

    // ══════════════════════════════════════════════════════════════
    // WAREHOUSE
    // ══════════════════════════════════════════════════════════════

    public async Task<List<WarehouseStockRow>> GetWarehouseReportAsync(int? warehouseId, bool includeZero = false)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var query = context.WarehouseStocks.Include(ws => ws.Product).Include(ws => ws.Warehouse).AsQueryable();
        if (warehouseId.HasValue) query = query.Where(ws => ws.WarehouseId == warehouseId.Value);
        if (!includeZero) query = query.Where(ws => ws.Quantity > 0);

        var stocks = await query.OrderBy(ws => ws.Warehouse!.Name).ThenBy(ws => ws.Product!.Name).ToListAsync();
        var productIds = stocks.Select(s => s.ProductId).Distinct().ToList();
        var purchasesByProduct = await ProductCostHelper.GetPurchaseItemsByProductAsync(context, productIds);
        var damageItems = await context.InvoiceItems
            .Include(ii => ii.Invoice)
            .Where(ii => ii.ProductId != null
                         && ii.Product != null
                         && ii.Invoice != null
                         && ii.Invoice.InvoiceType == InvoiceType.Damage
                         && productIds.Contains(ii.ProductId!.Value))
            .ToListAsync();

        var result = new List<WarehouseStockRow>();
        foreach (var s in stocks)
        {
            if (s.Product is null) continue;
            var pi = purchasesByProduct.GetValueOrDefault(s.ProductId) ?? [];
            var avgCost = ProductCostHelper.ComputeAverageUnitCost(pi, s.OpeningQuantity, s.UnitCost);
            var damagedQty = damageItems
                .Where(ii => ii.ProductId == s.ProductId && ii.Invoice!.WarehouseId == s.WarehouseId)
                .Sum(ii => ii.Quantity);

            result.Add(new WarehouseStockRow
            {
                ProductName = s.Product.Name,
                Barcode = s.Product.Barcode,
                WarehouseName = s.Warehouse?.Name ?? "—",
                Quantity = s.Quantity,
                AverageCost = Math.Round(avgCost, 0),
                TotalValue = Math.Round(s.Quantity * avgCost, 0),
                DamagedQuantity = damagedQty,
                DamagedCost = Math.Round(damagedQty * avgCost, 0)
            });
        }
        return result;
    }

    public async Task<PriceQuotesReportResult> GetPriceQuotesReportAsync(
        DateTime? from, DateTime? to, int? customerId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var query = context.Invoices
            .AsNoTracking()
            .Include(i => i.Customer)
            .Where(i => i.InvoiceType == InvoiceType.Quote);

        if (from.HasValue) query = query.Where(i => i.Date >= from.Value);
        if (to.HasValue) query = query.Where(i => i.Date < EndOfDay(to));
        if (customerId.HasValue) query = query.Where(i => i.CustomerId == customerId.Value);

        var invoices = await query.OrderByDescending(i => i.Date).ToListAsync();
        var iqd = invoices.Where(i => i.Currency == AccountingCurrency.IQD).ToList();
        var usd = invoices.Where(i => i.Currency == AccountingCurrency.USD).ToList();
        var totalIqd = iqd.Sum(i => i.NetAmount);

        return new PriceQuotesReportResult
        {
            TotalAmount = totalIqd,
            TotalAmountUsd = usd.Sum(i => i.NetAmount),
            InvoiceCount = invoices.Count,
            AverageInvoice = iqd.Count > 0 ? totalIqd / iqd.Count : 0,
            Rows = invoices.Select(i => new PriceQuoteReportRow
            {
                InvoiceId = i.Id,
                InvoiceNumber = i.InvoiceNumber,
                Date = i.Date,
                CustomerName = i.Customer?.Name ?? "—",
                CustomerFileNumber = i.Customer?.FileNumber,
                NetAmount = i.NetAmount,
                Currency = i.Currency,
                Notes = i.Notes
            }).ToList()
        };
    }

    public async Task<DamageInvoicesReportResult> GetDamageInvoicesReportAsync(
        DateTime? from, DateTime? to, int? warehouseId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var query = context.InvoiceItems
            .AsNoTracking()
            .Include(ii => ii.Product)
            .Include(ii => ii.Invoice!).ThenInclude(i => i.Warehouse)
            .Where(ii => ii.Invoice != null
                         && ii.Invoice.InvoiceType == InvoiceType.Damage
                         && ii.ProductId != null
                         && ii.Product != null);

        if (from.HasValue) query = query.Where(ii => ii.Invoice!.Date >= from.Value);
        if (to.HasValue) query = query.Where(ii => ii.Invoice!.Date < EndOfDay(to));
        if (warehouseId.HasValue) query = query.Where(ii => ii.Invoice!.WarehouseId == warehouseId.Value);

        var items = await query.OrderByDescending(ii => ii.Invoice!.Date).ToListAsync();
        var productIds = items.Select(i => i.ProductId!.Value).Distinct().ToList();
        var stocks = await context.WarehouseStocks
            .Where(ws => productIds.Contains(ws.ProductId))
            .ToListAsync();
        var purchasesByProduct = await ProductCostHelper.GetPurchaseItemsByProductAsync(context, productIds);

        var rows = new List<DamageInvoiceReportRow>();
        foreach (var item in items)
        {
            var avgCost = ProductCostHelper.ComputeAverageUnitCostForProduct(
                purchasesByProduct.GetValueOrDefault(item.ProductId!.Value) ?? [], stocks, item.ProductId.Value);
            rows.Add(new DamageInvoiceReportRow
            {
                InvoiceNumber = item.Invoice!.InvoiceNumber,
                Date = item.Invoice.Date,
                WarehouseName = item.Invoice.Warehouse?.Name ?? "—",
                ProductName = item.Product!.Name,
                Quantity = item.Quantity,
                UnitCost = Math.Round(avgCost, 0),
                TotalCost = Math.Round(item.Quantity * avgCost, 0),
                Notes = item.Invoice.Notes
            });
        }

        return new DamageInvoicesReportResult
        {
            TotalDamagedQuantity = rows.Sum(r => r.Quantity),
            TotalDamagedCost = rows.Sum(r => r.TotalCost),
            InvoiceCount = rows.Select(r => r.InvoiceNumber).Distinct().Count(),
            LineCount = rows.Count,
            Rows = rows
        };
    }

    public async Task<MaintenanceReportResult> GetMaintenanceReportAsync(
        DateTime? from,
        DateTime? to,
        int? customerId = null,
        MaintenanceStatus? status = null,
        string? productName = null,
        string? serialNumber = null)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var query = context.MaintenanceRecords
            .AsNoTracking()
            .Include(m => m.Customer)
            .AsQueryable();

        if (from.HasValue) query = query.Where(m => m.Date >= from.Value);
        if (to.HasValue) query = query.Where(m => m.Date < EndOfDay(to));
        if (customerId.HasValue) query = query.Where(m => m.CustomerId == customerId.Value);
        if (status.HasValue) query = query.Where(m => m.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(productName))
        {
            var term = productName.Trim();
            query = query.Where(m => m.ProductName.Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(serialNumber))
        {
            var serial = serialNumber.Trim();
            query = query.Where(m =>
                m.SerialNumber.Contains(serial)
                || (m.PreviousSerialNumber != null && m.PreviousSerialNumber.Contains(serial)));
        }

        var records = await query.OrderByDescending(m => m.Date).ThenByDescending(m => m.Id).ToListAsync();
        var rows = records.Select(m => new MaintenanceReportRow
        {
            Id = m.Id,
            RecordNumber = m.RecordNumber,
            Date = m.Date,
            CustomerName = m.Customer?.Name ?? "—",
            ProductName = m.ProductName,
            SerialNumber = m.SerialNumber,
            PreviousSerialNumber = m.PreviousSerialNumber,
            CostAmount = m.CostAmount,
            Status = m.Status,
            StatusLabel = MaintenanceStatusHelper.ToArabic(m.Status),
            WarrantyEndDate = m.WarrantyEndDate,
            WarrantyStatusLabel = WarrantyStatusHelper.StatusLabel(m.WarrantyEndDate),
            WarrantyRemainingLabel = WarrantyStatusHelper.RemainingLabel(m.WarrantyEndDate),
            Notes = m.Notes,
            Currency = m.Currency
        }).ToList();

        var totalCost = rows.Sum(r => r.CostAmount);
        return new MaintenanceReportResult
        {
            TotalCount = rows.Count,
            WorkingCount = rows.Count(r => r.Status == MaintenanceStatus.Working),
            NotWorkingCount = rows.Count(r => r.Status == MaintenanceStatus.NotWorking),
            UnderRepairCount = rows.Count(r => r.Status == MaintenanceStatus.UnderRepair),
            DeliveredCount = rows.Count(r => r.Status == MaintenanceStatus.Delivered),
            TotalCostAmount = totalCost,
            TotalProfit = totalCost,
            Rows = rows,
            DailyChart = rows.GroupBy(r => r.Date.Date)
                .Select(g => new DailyAmountPoint { Date = g.Key, Amount = g.Sum(x => x.CostAmount) })
                .OrderBy(d => d.Date)
                .ToList(),
            StatusChart =
            [
                new NameAmountPoint { Name = "يعمل", Amount = rows.Count(r => r.Status == MaintenanceStatus.Working) },
                new NameAmountPoint { Name = "لا يعمل", Amount = rows.Count(r => r.Status == MaintenanceStatus.NotWorking) },
                new NameAmountPoint { Name = "تحت الصيانة", Amount = rows.Count(r => r.Status == MaintenanceStatus.UnderRepair) },
                new NameAmountPoint { Name = "تم التسليم", Amount = rows.Count(r => r.Status == MaintenanceStatus.Delivered) }
            ]
        };
    }

    public async Task<PackagingStockReportResult> GetPackagingStockReportAsync(int? warehouseId, int? productId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var stockQ = context.WarehouseStocks.AsNoTracking()
            .Include(ws => ws.Product)
            .Include(ws => ws.Warehouse)
            .Where(ws => ws.Product != null && ws.Warehouse != null);
        if (warehouseId.HasValue)
            stockQ = stockQ.Where(ws => ws.WarehouseId == warehouseId.Value);
        if (productId.HasValue)
            stockQ = stockQ.Where(ws => ws.ProductId == productId.Value);

        var stocks = await stockQ.ToListAsync();
        var productIds = stocks.Select(s => s.ProductId).Distinct().ToList();
        var units = await context.ProductUnits.AsNoTracking()
            .Include(u => u.PackagingType)
            .Where(u => productIds.Contains(u.ProductId))
            .ToListAsync();

        var rows = new List<PackagingStockReportRow>();
        foreach (var stock in stocks)
        {
            var productUnits = units.Where(u => u.ProductId == stock.ProductId).ToList();
            if (productUnits.Count == 0)
            {
                rows.Add(new PackagingStockReportRow
                {
                    ProductName = stock.Product!.Name,
                    WarehouseName = stock.Warehouse!.Name,
                    BaseQuantity = stock.Quantity,
                    PackagingTypeName = "وحدة أساسية",
                    ConversionFactor = 1m,
                    EquivalentPackQuantity = stock.Quantity
                });
                continue;
            }

            foreach (var unit in productUnits.OrderBy(u => u.ConversionFactor))
            {
                var factor = unit.ConversionFactor <= 0 ? 1m : unit.ConversionFactor;
                rows.Add(new PackagingStockReportRow
                {
                    ProductName = stock.Product!.Name,
                    WarehouseName = stock.Warehouse!.Name,
                    BaseQuantity = stock.Quantity,
                    PackagingTypeName = unit.PackagingType?.Name ?? unit.UnitName,
                    ConversionFactor = factor,
                    EquivalentPackQuantity = Math.Round(stock.Quantity / factor, 3)
                });
            }
        }

        rows = rows
            .OrderBy(r => r.ProductName)
            .ThenBy(r => r.WarehouseName)
            .ThenBy(r => r.ConversionFactor)
            .ToList();

        return new PackagingStockReportResult
        {
            TotalBaseQuantity = stocks.Sum(s => s.Quantity),
            ProductCount = stocks.Select(s => s.ProductId).Distinct().Count(),
            RowCount = rows.Count,
            Rows = rows
        };
    }

    // ══════════════════════════════════════════════════════════════
    // INVESTORS
    // ══════════════════════════════════════════════════════════════

    public async Task<InvestorsReportResult> GetInvestorsReportAsync(int? investorId, DateTime? from, DateTime? to)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var invQ = context.Investors.Include(i => i.Transactions).AsQueryable();
        if (investorId.HasValue) invQ = invQ.Where(i => i.Id == investorId.Value);
        var investors = await invQ.ToListAsync();

        var distQ = context.ProfitDistributionDetails.Include(d => d.Investor).AsQueryable();
        var dists = await distQ.ToListAsync();
        var lastDist = await context.ProfitDistributions.OrderByDescending(p => p.Date).FirstOrDefaultAsync();

        var rows = investors.Select(inv =>
        {
            var deposits = inv.Transactions.Where(t => t.Type == InvestorTransactionType.Deposit).Sum(t => t.Amount);
            var withdrawals = inv.Transactions.Where(t => t.Type == InvestorTransactionType.Withdrawal).Sum(t => t.Amount);
            var distributed = dists.Where(d => d.InvestorId == inv.Id).Sum(d => d.Amount);
            var lastW = inv.Transactions.Where(t => t.Type == InvestorTransactionType.Withdrawal).OrderByDescending(t => t.Date).FirstOrDefault();

            return new InvestorReportRow
            {
                InvestorName = inv.Name, TotalDeposit = deposits,
                EligibleDeposit = inv.TotalDeposit, ProfitPercentage = inv.ProfitPercentage,
                TotalDistributed = distributed, LastWithdrawal = lastW?.Date
            };
        }).ToList();

        return new InvestorsReportResult
        {
            TotalInvestments = rows.Sum(r => r.TotalDeposit),
            TotalDistributed = rows.Sum(r => r.TotalDistributed),
            InvestorCount = rows.Count,
            LastDistributionDate = lastDist?.Date,
            Rows = rows,
            SharesChart = rows.Select(r => new NameAmountPoint { Name = r.InvestorName, Amount = r.TotalDeposit }).ToList(),
            DistributedChart = rows.Select(r => new NameAmountPoint { Name = r.InvestorName, Amount = r.TotalDistributed }).ToList()
        };
    }

    // ══════════════════════════════════════════════════════════════
    // CASH FLOW
    // ══════════════════════════════════════════════════════════════

    public async Task<CashFlowResult> GetCashFlowReportAsync(int? cashBoxId, DateTime? from, DateTime? to)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var rows = new List<CashFlowRow>();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));

        // بدون MultiCurrency: قاصة محددة → عملتها؛ بدون اختيار → دينار فقط
        // مع MultiCurrency: النتيجة بالدينار بعد طيّ الدولار بسعر المستند
        AccountingCurrency? currencyFilter = null;
        var reportCurrency = AccountingCurrency.IQD;
        if (cashBoxId.HasValue)
        {
            reportCurrency = await context.CashBoxes.AsNoTracking()
                .Where(c => c.Id == cashBoxId.Value)
                .Select(c => c.Currency)
                .FirstOrDefaultAsync();
            if (!foldInUsd)
                currencyFilter = reportCurrency;
        }
        else if (!foldInUsd)
        {
            currencyFilter = AccountingCurrency.IQD;
        }

        if (foldInUsd)
            reportCurrency = AccountingCurrency.IQD;

        decimal ToIqd(decimal amount, AccountingCurrency currency, decimal fxRate) =>
            foldInUsd
                ? FinancialReportIqdFoldIn.AmountInBaseIqd(amount, currency, fxRate, true)
                : amount;

        var salesQ = context.Invoices.Include(i => i.CashBox)
            .Where(i => (i.InvoiceType == InvoiceType.Sale || i.InvoiceType == InvoiceType.Installment)
                        && i.PaymentMethod == PaymentMethod.Cash);
        if (currencyFilter.HasValue) salesQ = salesQ.Where(i => i.Currency == currencyFilter.Value);
        if (cashBoxId.HasValue) salesQ = salesQ.Where(i => i.CashBoxId == cashBoxId.Value);
        if (from.HasValue) salesQ = salesQ.Where(i => i.Date >= from.Value);
        if (to.HasValue) salesQ = salesQ.Where(i => i.Date < EndOfDay(to));
        foreach (var inv in await salesQ.ToListAsync())
            rows.Add(new CashFlowRow
            {
                Date = inv.Date,
                Type = "\u0645\u0628\u064a\u0639\u0627\u062a",
                Description = $"\u0641\u0627\u062a\u0648\u0631\u0629 {inv.InvoiceNumber}",
                Incoming = ToIqd(inv.NetAmount, inv.Currency, inv.FxRate),
                AccountName = inv.CashBox?.Name ?? "\u2014"
            });

        var saleReturnQ = context.Invoices.Include(i => i.CashBox)
            .Where(i => i.InvoiceType == InvoiceType.SaleReturn
                        && i.PaymentMethod == PaymentMethod.Cash);
        if (currencyFilter.HasValue) saleReturnQ = saleReturnQ.Where(i => i.Currency == currencyFilter.Value);
        if (cashBoxId.HasValue) saleReturnQ = saleReturnQ.Where(i => i.CashBoxId == cashBoxId.Value);
        if (from.HasValue) saleReturnQ = saleReturnQ.Where(i => i.Date >= from.Value);
        if (to.HasValue) saleReturnQ = saleReturnQ.Where(i => i.Date < EndOfDay(to));
        foreach (var inv in await saleReturnQ.ToListAsync())
            rows.Add(new CashFlowRow
            {
                Date = inv.Date,
                Type = "مرتجع مبيعات",
                Description = $"فاتورة {inv.InvoiceNumber}",
                Outgoing = ToIqd(inv.NetAmount, inv.Currency, inv.FxRate),
                AccountName = inv.CashBox?.Name ?? "\u2014"
            });

        var purchQ = context.Invoices.Include(i => i.CashBox)
            .Where(i => i.InvoiceType == InvoiceType.Purchase
                        && i.PaymentMethod == PaymentMethod.Cash);
        if (currencyFilter.HasValue) purchQ = purchQ.Where(i => i.Currency == currencyFilter.Value);
        if (cashBoxId.HasValue) purchQ = purchQ.Where(i => i.CashBoxId == cashBoxId.Value);
        if (from.HasValue) purchQ = purchQ.Where(i => i.Date >= from.Value);
        if (to.HasValue) purchQ = purchQ.Where(i => i.Date < EndOfDay(to));
        foreach (var inv in await purchQ.ToListAsync())
            rows.Add(new CashFlowRow
            {
                Date = inv.Date,
                Type = "\u0645\u0634\u062a\u0631\u064a\u0627\u062a",
                Description = $"\u0641\u0627\u062a\u0648\u0631\u0629 {inv.InvoiceNumber}",
                Outgoing = ToIqd(inv.NetAmount, inv.Currency, inv.FxRate),
                AccountName = inv.CashBox?.Name ?? "\u2014"
            });

        var purchaseReturnQ = context.Invoices.Include(i => i.CashBox)
            .Where(i => i.InvoiceType == InvoiceType.PurchaseReturn
                        && i.PaymentMethod == PaymentMethod.Cash);
        if (currencyFilter.HasValue) purchaseReturnQ = purchaseReturnQ.Where(i => i.Currency == currencyFilter.Value);
        if (cashBoxId.HasValue) purchaseReturnQ = purchaseReturnQ.Where(i => i.CashBoxId == cashBoxId.Value);
        if (from.HasValue) purchaseReturnQ = purchaseReturnQ.Where(i => i.Date >= from.Value);
        if (to.HasValue) purchaseReturnQ = purchaseReturnQ.Where(i => i.Date < EndOfDay(to));
        foreach (var inv in await purchaseReturnQ.ToListAsync())
            rows.Add(new CashFlowRow
            {
                Date = inv.Date,
                Type = "مرتجع مشتريات",
                Description = $"فاتورة {inv.InvoiceNumber}",
                Incoming = ToIqd(inv.NetAmount, inv.Currency, inv.FxRate),
                AccountName = inv.CashBox?.Name ?? "\u2014"
            });

        var vouchQ = context.Vouchers.Include(v => v.CashBox).AsQueryable();
        if (currencyFilter.HasValue) vouchQ = vouchQ.Where(v => v.Currency == currencyFilter.Value);
        if (cashBoxId.HasValue) vouchQ = vouchQ.Where(v => v.CashBoxId == cashBoxId.Value);
        if (from.HasValue) vouchQ = vouchQ.Where(v => v.Date >= from.Value);
        if (to.HasValue) vouchQ = vouchQ.Where(v => v.Date < EndOfDay(to));
        foreach (var v in await vouchQ.ToListAsync())
        {
            bool isIncoming = v.VoucherType is VoucherType.Receipt or VoucherType.DebtReceipt or VoucherType.InvestorDeposit or VoucherType.BankReceipt;
            var amount = ToIqd(v.Amount, v.Currency, v.FxRate);
            rows.Add(new CashFlowRow
            {
                Date = v.Date,
                Type = v.VoucherType switch { VoucherType.Receipt => "\u0633\u0646\u062f \u0642\u0628\u0636", VoucherType.Payment => "\u0633\u0646\u062f \u0635\u0631\u0641", VoucherType.DebtReceipt => "\u062a\u0633\u062f\u064a\u062f \u062f\u064a\u0646", VoucherType.BankReceipt => "\u0642\u0628\u0636 \u0628\u0646\u0643\u064a", VoucherType.InvestorDeposit => "\u0625\u064a\u062f\u0627\u0639 \u0645\u0633\u062a\u062b\u0645\u0631", VoucherType.InvestorWithdrawal => "\u0633\u062d\u0628 \u0645\u0633\u062a\u062b\u0645\u0631", _ => "\u0633\u0646\u062f" },
                Description = v.VoucherNumber,
                Incoming = isIncoming ? amount : 0,
                Outgoing = !isIncoming ? amount : 0,
                AccountName = v.CashBox?.Name ?? "\u2014"
            });
        }

        var expQ = context.Expenses.Include(e => e.CashBox).Include(e => e.ExpenseType).AsQueryable();
        if (currencyFilter.HasValue) expQ = expQ.Where(e => e.Currency == currencyFilter.Value);
        if (cashBoxId.HasValue) expQ = expQ.Where(e => e.CashBoxId == cashBoxId.Value);
        if (from.HasValue) expQ = expQ.Where(e => e.Date >= from.Value);
        if (to.HasValue) expQ = expQ.Where(e => e.Date < EndOfDay(to));
        foreach (var e in await expQ.ToListAsync())
            rows.Add(new CashFlowRow
            {
                Date = e.Date,
                Type = "\u0645\u0635\u0631\u0648\u0641",
                Description = e.ExpenseType?.Name ?? "\u0645\u0635\u0631\u0648\u0641",
                Outgoing = ToIqd(e.Amount, e.Currency, e.FxRate),
                AccountName = e.CashBox?.Name ?? "\u2014"
            });

        var otherQ = context.OtherIncomes.Include(i => i.CashBox).Include(i => i.OtherIncomeType).AsQueryable();
        if (currencyFilter.HasValue) otherQ = otherQ.Where(i => i.Currency == currencyFilter.Value);
        if (cashBoxId.HasValue) otherQ = otherQ.Where(i => i.CashBoxId == cashBoxId.Value);
        if (from.HasValue) otherQ = otherQ.Where(i => i.Date >= from.Value);
        if (to.HasValue) otherQ = otherQ.Where(i => i.Date < EndOfDay(to));
        foreach (var income in await otherQ.ToListAsync())
            rows.Add(new CashFlowRow
            {
                Date = income.Date,
                Type = "إيراد آخر",
                Description = $"{income.IncomeNumber} — {income.OtherIncomeType?.Name}",
                Incoming = ToIqd(income.Amount, income.Currency, income.FxRate),
                AccountName = income.CashBox?.Name ?? "—"
            });

        rows = rows.OrderBy(r => r.Date).ToList();
        decimal bal = 0;
        foreach (var r in rows) { bal += r.Incoming - r.Outgoing; r.Balance = bal; }

        var totalIn = rows.Sum(r => r.Incoming);
        var totalOut = rows.Sum(r => r.Outgoing);

        decimal currentBal;
        if (cashBoxId.HasValue)
        {
            var box = await context.CashBoxes.AsNoTracking()
                .Where(c => c.Id == cashBoxId.Value)
                .Select(c => new { c.Balance, c.Currency })
                .FirstOrDefaultAsync();
            if (box is null)
                currentBal = 0;
            else if (foldInUsd)
            {
                var asOf = await GetAsOfUsdToIqdRateAsync(context, to ?? DateTime.Today);
                currentBal = FinancialReportIqdFoldIn.CashOrBankInBaseIqd(
                    box.Balance, box.Currency, asOf, true);
            }
            else
                currentBal = box.Balance;
        }
        else if (foldInUsd)
        {
            var asOf = await GetAsOfUsdToIqdRateAsync(context, to ?? DateTime.Today);
            var boxes = await context.CashBoxes.AsNoTracking()
                .Select(c => new { c.Balance, c.Currency })
                .ToListAsync();
            currentBal = FinancialReportIqdFoldIn.SumCashOrBankInBaseIqd(
                boxes.Select(c => (c.Balance, c.Currency)), asOf, true);
        }
        else
        {
            currentBal = await context.CashBoxes
                .Where(c => c.Currency == AccountingCurrency.IQD)
                .SumAsync(c => (decimal?)c.Balance) ?? 0;
        }

        return new CashFlowResult
        {
            TotalIncoming = totalIn, TotalOutgoing = totalOut,
            NetFlow = totalIn - totalOut, CurrentBalance = currentBal,
            Currency = reportCurrency,
            Rows = rows,
            DailyIncomingChart = rows.Where(r => r.Incoming > 0).GroupBy(r => r.Date.Date)
                .Select(g => new DailyAmountPoint { Date = g.Key, Amount = g.Sum(r => r.Incoming) }).OrderBy(d => d.Date).ToList(),
            DailyOutgoingChart = rows.Where(r => r.Outgoing > 0).GroupBy(r => r.Date.Date)
                .Select(g => new DailyAmountPoint { Date = g.Key, Amount = g.Sum(r => r.Outgoing) }).OrderBy(d => d.Date).ToList()
        };
    }

    // ══════════════════════════════════════════════════════════════
    // BALANCE SHEET
    // ══════════════════════════════════════════════════════════════

    public async Task<BalanceSheetResult> GetBalanceSheetAsync(DateTime date)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var endOfDay = date.Date.AddDays(1).AddTicks(-1);
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));
        var asOfUsdToIqd = foldInUsd
            ? await GetAsOfUsdToIqdRateAsync(context, date)
            : 0m;

        decimal capital = await context.CapitalEntries
            .Where(c => c.Type == CapitalEntryType.Initial && c.Date <= endOfDay)
            .SumAsync(c => c.Amount);

        decimal adjustments = await context.CapitalEntries
            .Where(c => c.Type == CapitalEntryType.Adjustment && c.Date <= endOfDay)
            .SumAsync(c => c.Amount);

        decimal profitOpening = await ProductCostHelper.GetProfitOpeningBalanceAsync(context, endOfDay);

        var salesBaseQ = foldInUsd
            ? InvoiceFilters.ForProfitAndSalesTotals(context.Invoices, context.InstallmentPlans, ReportCurrencyScope.All)
            : InvoiceFilters.ForProfitAndSalesTotals(context.Invoices, context.InstallmentPlans, AccountingCurrency.IQD);
        var salesRows = await salesBaseQ.Where(i => i.Date <= endOfDay)
            .Select(i => new { i.InvoiceType, i.NetAmount, i.Currency, i.FxRate })
            .ToListAsync();
        decimal totalSales = FinancialReportIqdFoldIn.SumSignedSalesInBaseIqd(
            salesRows.Select(r => (r.InvoiceType, r.NetAmount, r.Currency, r.FxRate)), foldInUsd);
        decimal costOfSales = await CalculateCogsAsync(context, null, endOfDay.AddTicks(1));
        var expenseQ = foldInUsd
            ? context.Expenses.Where(e => e.Date <= endOfDay)
            : context.Expenses.Where(e => e.Currency == AccountingCurrency.IQD && e.Date <= endOfDay);
        var expenseRows = await expenseQ.Select(e => new { e.Amount, e.Currency, e.FxRate }).ToListAsync();
        decimal totalExpenses = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            expenseRows.Select(r => (r.Amount, r.Currency, r.FxRate)), foldInUsd);
        var otherIncome = await SumOtherIncomeAsync(
            OtherIncomesForProfit(context, foldInUsd).Where(i => i.Date <= endOfDay), foldInUsd);

        decimal salesProfit = totalSales - costOfSales;
        decimal accumulatedProfits = profitOpening + salesProfit + otherIncome - totalExpenses;
        decimal equityTotal = capital + adjustments + accumulatedProfits;

        var supplierCreditQ = context.Invoices.Where(i =>
            i.SupplierId != null &&
            i.InvoiceType == InvoiceType.Purchase &&
            i.PaymentMethod == PaymentMethod.Credit &&
            i.Date <= endOfDay &&
            (foldInUsd || i.Currency == AccountingCurrency.IQD));
        var supplierCreditRemaining = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            (await supplierCreditQ.Select(i => new { i.RemainingAmount, i.Currency, i.FxRate }).ToListAsync())
            .Select(r => (r.RemainingAmount, r.Currency, r.FxRate)), foldInUsd);
        var supplierReturnQ = context.Invoices.Where(i =>
            i.SupplierId != null &&
            i.InvoiceType == InvoiceType.PurchaseReturn &&
            i.PaymentMethod == PaymentMethod.Credit &&
            i.Date <= endOfDay &&
            (foldInUsd || i.Currency == AccountingCurrency.IQD));
        var supplierReturnCredits = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            (await supplierReturnQ.Select(i => new { i.RemainingAmount, i.Currency, i.FxRate }).ToListAsync())
            .Select(r => (r.RemainingAmount, r.Currency, r.FxRate)), foldInUsd);
        var supplierSheetRows = await context.Vouchers.AsNoTracking()
            .Where(v => v.SupplierId != null && v.VoucherType == VoucherType.Payment && v.Date <= endOfDay)
            .Select(v => new
            {
                v.VoucherType, v.Currency, v.Amount, v.FxRate, v.Notes,
                v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                v.CustomerId, v.EmployeeId, v.InvoiceId
            })
            .ToListAsync();
        var unappliedSupplierPayments = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            supplierSheetRows
                .Select(v => (
                    Effect: VoucherSettlementMath.DescribeForReport(new VoucherBalanceInput(
                        v.VoucherType, v.Currency, v.Amount, v.Notes,
                        v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                        v.CustomerId != null, true, v.EmployeeId != null),
                        v.InvoiceId.HasValue),
                    v.FxRate))
                .Where(x => foldInUsd || x.Effect.Currency == AccountingCurrency.IQD)
                .Select(x => (x.Effect.UnappliedCredit, x.Effect.Currency, x.FxRate)),
            foldInUsd);
        decimal supplierPayables = SupplierBalanceHelper.ComputeOutstandingPayables(
            supplierCreditRemaining, unappliedSupplierPayments + supplierReturnCredits);

        decimal investorDeposits = await context.InvestorTransactions
            .Where(t => t.Type == InvestorTransactionType.Deposit && t.Date <= endOfDay)
            .SumAsync(t => (decimal?)t.Amount) ?? 0;
        decimal investorWithdrawals = await context.InvestorTransactions
            .Where(t => t.Type == InvestorTransactionType.Withdrawal && t.Date <= endOfDay)
            .SumAsync(t => (decimal?)t.Amount) ?? 0;
        investorDeposits = Math.Max(0, investorDeposits - investorWithdrawals);

        decimal liabilitiesTotal = supplierPayables + investorDeposits;
        decimal equityAndLiabilitiesTotal = equityTotal + liabilitiesTotal;

        var cashBoxes = await context.CashBoxes.ToListAsync();
        var cashBoxRows = cashBoxes
            .Where(c => foldInUsd || c.Currency == AccountingCurrency.IQD)
            .Select(c => new BalanceSheetCashBoxRow
            {
                Name = c.Name,
                Balance = FinancialReportIqdFoldIn.CashOrBankInBaseIqd(
                    c.Balance, c.Currency, asOfUsdToIqd, foldInUsd)
            }).ToList();
        decimal cashBoxesTotal = cashBoxRows.Sum(c => c.Balance);

        var banks = await context.BankAccounts.ToListAsync();
        var bankRows = banks
            .Where(b => foldInUsd || b.Currency == AccountingCurrency.IQD)
            .Select(b => new BalanceSheetBankRow
            {
                Name = b.Name,
                Balance = FinancialReportIqdFoldIn.CashOrBankInBaseIqd(
                    b.Balance, b.Currency, asOfUsdToIqd, foldInUsd)
            }).ToList();
        decimal banksTotal = bankRows.Sum(b => b.Balance);

        var creditInvQ = context.Invoices.Where(i =>
            i.CustomerId != null &&
            (i.InvoiceType == InvoiceType.Sale || i.InvoiceType == InvoiceType.Installment) &&
            i.PaymentMethod == PaymentMethod.Credit &&
            i.Date <= endOfDay &&
            (foldInUsd || i.Currency == AccountingCurrency.IQD));
        var creditRemaining = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            (await creditInvQ.Select(i => new { i.RemainingAmount, i.Currency, i.FxRate }).ToListAsync())
            .Select(r => (r.RemainingAmount, r.Currency, r.FxRate)), foldInUsd);
        var saleReturnQ = context.Invoices.Where(i =>
            i.CustomerId != null &&
            i.InvoiceType == InvoiceType.SaleReturn &&
            i.PaymentMethod == PaymentMethod.Credit &&
            i.Date <= endOfDay &&
            (foldInUsd || i.Currency == AccountingCurrency.IQD));
        var saleReturnCredits = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            (await saleReturnQ.Select(i => new { i.RemainingAmount, i.Currency, i.FxRate }).ToListAsync())
            .Select(r => (r.RemainingAmount, r.Currency, r.FxRate)), foldInUsd);
        var customerSheetRows = await context.Vouchers.AsNoTracking()
            .Where(v => v.CustomerId != null &&
                        (v.VoucherType == VoucherType.Receipt || v.VoucherType == VoucherType.DebtReceipt ||
                         v.VoucherType == VoucherType.Payment) &&
                        v.Date <= endOfDay)
            .Select(v => new
            {
                v.VoucherType, v.Currency, v.Amount, v.FxRate, v.Notes,
                v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                v.SupplierId, v.EmployeeId, v.InvoiceId, v.InstallmentId
            })
            .ToListAsync();
        var customerSheetEffects = customerSheetRows.Select(v => (
            Effect: VoucherSettlementMath.DescribeForReport(new VoucherBalanceInput(
                v.VoucherType, v.Currency, v.Amount, v.Notes,
                v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                true, v.SupplierId != null, v.EmployeeId != null),
                v.InvoiceId.HasValue || v.InstallmentId.HasValue),
            v.FxRate)).ToList();
        var unappliedCustomer = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            customerSheetEffects
                .Where(x => foldInUsd || x.Effect.Currency == AccountingCurrency.IQD)
                .Select(x => (x.Effect.UnappliedCredit, x.Effect.Currency, x.FxRate)),
            foldInUsd);
        var customerPaymentDebits = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            customerSheetEffects
                .Where(x => foldInUsd || x.Effect.Currency == AccountingCurrency.IQD)
                .Select(x => (x.Effect.CustomerDebit, x.Effect.Currency, x.FxRate)),
            foldInUsd);
        decimal customerDebts = CustomerBalanceHelper.ComputeOutstandingBalance(
            creditRemaining, 0, 0, unappliedCustomer + saleReturnCredits, customerPaymentDebits);

        var stocks = await context.WarehouseStocks
            .Include(ws => ws.Product)
            .ToListAsync();
        var inventoryProductIds = stocks.Where(s => s.Quantity > 0).Select(s => s.ProductId).Distinct().ToList();
        var inventoryPurchases = await ProductCostHelper.GetPurchaseItemsByProductAsync(context, inventoryProductIds);
        decimal inventoryValue = 0;
        foreach (var s in stocks)
        {
            if (s.Quantity <= 0) continue;

            var purchaseItems = inventoryPurchases.GetValueOrDefault(s.ProductId) ?? [];
            var avgCost = ProductCostHelper.ComputeAverageUnitCost(purchaseItems, s.OpeningQuantity, s.UnitCost);
            if (avgCost > 0)
                inventoryValue += Math.Round(s.Quantity * avgCost, 0);
        }

        var installmentRows = await context.Installments
            .Where(i => i.RemainingAmount > 0 &&
                        (foldInUsd || i.InstallmentPlan!.Invoice!.Currency == AccountingCurrency.IQD))
            .Select(i => new
            {
                i.RemainingAmount,
                Currency = i.InstallmentPlan!.Invoice!.Currency,
                FxRate = i.InstallmentPlan!.Invoice!.FxRate
            })
            .ToListAsync();
        decimal installmentReceivables = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
            installmentRows.Select(r => (r.RemainingAmount, r.Currency, r.FxRate)), foldInUsd);

        var employees = await context.Employees.AsNoTracking()
            .Where(e => !e.IsDeleted)
            .Select(e => new { e.Id, e.OpeningBalance, e.OpeningBalanceCurrency })
            .ToListAsync();
        var employeeIds = employees.Select(e => e.Id).ToList();
        var employeeVoucherRows = employeeIds.Count == 0
            ? new List<(int EmployeeId, AccountingCurrency Currency, VoucherType Type, decimal Amount, decimal FxRate)>()
            : (await context.Vouchers.AsNoTracking()
                .Where(v => v.EmployeeId != null &&
                            employeeIds.Contains(v.EmployeeId.Value) &&
                            v.Date <= endOfDay)
                .Select(v => new
                {
                    EmployeeId = v.EmployeeId!.Value, v.Currency, v.VoucherType, v.Amount, v.FxRate,
                    v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount
                })
                .ToListAsync())
              .Select(v =>
              {
                  var ledger = VoucherSettlementMath.EmployeeLedgerAmount(
                      v.Currency, v.Amount, v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount);
                  return (v.EmployeeId, ledger.Currency, Type: v.VoucherType, ledger.Amount, v.FxRate);
              })
              .ToList();

        decimal employeeAdvances = 0m;
        foreach (var emp in employees)
        {
            var empVouchers = employeeVoucherRows.Where(v => v.EmployeeId == emp.Id).ToList();
            if (foldInUsd)
            {
                var opening = FinancialReportIqdFoldIn.CashOrBankInBaseIqd(
                    emp.OpeningBalance, emp.OpeningBalanceCurrency, asOfUsdToIqd, true);
                var payments = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                    empVouchers.Where(v => EmployeeBalanceHelper.IsEmployeePayment(v.Type))
                        .Select(v => (v.Amount, v.Currency, v.FxRate)), true);
                var receipts = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                    empVouchers.Where(v => EmployeeBalanceHelper.IsEmployeeReceipt(v.Type))
                        .Select(v => (v.Amount, v.Currency, v.FxRate)), true);
                employeeAdvances += EmployeeBalanceHelper.ComputeAdvanceBalance(opening, payments, receipts);
            }
            else
            {
                var dual = EmployeeBalanceHelper.ComputeAdvanceBalances(
                    emp.OpeningBalance,
                    emp.OpeningBalanceCurrency,
                    empVouchers.Select(v => (v.Currency, v.Type, v.Amount)));
                employeeAdvances += dual.Iqd;
            }
        }
        employeeAdvances = Math.Max(0m, employeeAdvances);

        decimal assetsTotal = cashBoxesTotal + banksTotal + customerDebts + inventoryValue
                              + installmentReceivables + employeeAdvances;

        decimal difference = equityAndLiabilitiesTotal - assetsTotal;

        return new BalanceSheetResult
        {
            Capital = capital,
            Adjustments = adjustments,
            AccumulatedProfits = accumulatedProfits,
            EquityTotal = equityTotal,
            ProfitOpeningBalance = profitOpening,
            SalesTotal = totalSales,
            CostOfSales = costOfSales,
            SalesProfit = salesProfit,
            ExpensesTotal = totalExpenses,
            SupplierPayables = supplierPayables,
            InvestorDeposits = investorDeposits,
            LiabilitiesTotal = liabilitiesTotal,
            EquityAndLiabilitiesTotal = equityAndLiabilitiesTotal,
            CashBoxesTotal = cashBoxesTotal,
            CashBoxes = cashBoxRows,
            BanksTotal = banksTotal,
            Banks = bankRows,
            CashBoxesTotalUsd = 0,
            BanksTotalUsd = 0,
            CustomerDebtsUsd = 0,
            SupplierPayablesUsd = 0,
            CustomerDebts = customerDebts,
            InventoryValue = inventoryValue,
            InstallmentReceivables = installmentReceivables,
            EmployeeAdvances = employeeAdvances,
            EmployeeAdvancesUsd = 0,
            AssetsTotal = assetsTotal,
            Difference = difference,
            IsBalanced = Math.Abs(difference) < 1m
        };
    }

    // ══════════════════════════════════════════════════════════════
    // TOP PRODUCTS & PROFIT MARGIN
    // ══════════════════════════════════════════════════════════════

    public async Task<TopProductsReportResult> GetTopProductsReportAsync(
        DateTime? from, DateTime? to, int? warehouseId, int topCount = 30, bool sortByRevenueDescending = true)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));
        var query = context.InvoiceItems
            .Include(ii => ii.Product)
            .Include(ii => ii.Invoice)
            .Where(ii => ii.ProductId != null
                         && ii.Product != null
                         && ii.Invoice != null
                         && (ii.Invoice.InvoiceType == InvoiceType.Sale || ii.Invoice.InvoiceType == InvoiceType.Installment || ii.Invoice.InvoiceType == InvoiceType.SaleReturn)
                         && (foldInUsd || ii.Invoice.Currency == AccountingCurrency.IQD));

        if (from.HasValue) query = query.Where(ii => ii.Invoice!.Date >= from.Value);
        if (to.HasValue) query = query.Where(ii => ii.Invoice!.Date < EndOfDay(to));
        if (warehouseId.HasValue) query = query.Where(ii => ii.Invoice!.WarehouseId == warehouseId.Value);

        var items = await query.ToListAsync();
        decimal LineRevenue(InvoiceItem x)
        {
            var signed = InvoiceFilters.SignedSaleLineAmount(x.Invoice!.InvoiceType, x.TotalPrice);
            return FinancialReportIqdFoldIn.AmountInBaseIqd(signed, x.Invoice.Currency, x.Invoice.FxRate, foldInUsd);
        }

        var grouped = items
            .GroupBy(ii => ii.ProductId!.Value)
            .Select(g => new TopProductRow
            {
                ProductId = g.Key,
                ProductName = g.First().Product!.Name,
                QuantitySold = g.Sum(x => InvoiceFilters.SignedSaleLineQuantity(x.Invoice!.InvoiceType, x.Quantity)),
                Revenue = g.Sum(LineRevenue)
            })
            .ToList();

        var ordered = sortByRevenueDescending
            ? grouped.OrderByDescending(r => r.Revenue).ThenByDescending(r => r.QuantitySold)
            : grouped.OrderBy(r => r.Revenue).ThenBy(r => r.QuantitySold);

        var top = ordered.Take(Math.Max(1, topCount)).ToList();
        var totalRevenue = grouped.Sum(r => r.Revenue);

        for (var i = 0; i < top.Count; i++)
        {
            top[i].Rank = i + 1;
            top[i].SharePercent = totalRevenue > 0 ? Math.Round(top[i].Revenue / totalRevenue * 100, 1) : 0;
        }

        return new TopProductsReportResult
        {
            TotalRevenue = totalRevenue,
            TotalQuantity = grouped.Sum(r => r.QuantitySold),
            ProductCount = grouped.Count,
            Rows = top,
            Chart = top.Take(10).Select(r => new NameAmountPoint { Name = r.ProductName, Amount = r.Revenue }).ToList()
        };
    }

    public async Task<ProductProfitMarginReportResult> GetProductProfitMarginReportAsync(
        DateTime? from, DateTime? to, int? warehouseId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));
        var query = context.InvoiceItems
            .Include(ii => ii.Product)
            .Include(ii => ii.Invoice)
            .Where(ii => ii.ProductId != null
                         && ii.Product != null
                         && ii.Invoice != null
                         && (ii.Invoice.InvoiceType == InvoiceType.Sale || ii.Invoice.InvoiceType == InvoiceType.Installment || ii.Invoice.InvoiceType == InvoiceType.SaleReturn)
                         && (foldInUsd || ii.Invoice.Currency == AccountingCurrency.IQD));

        if (from.HasValue) query = query.Where(ii => ii.Invoice!.Date >= from.Value);
        if (to.HasValue) query = query.Where(ii => ii.Invoice!.Date < EndOfDay(to));
        if (warehouseId.HasValue) query = query.Where(ii => ii.Invoice!.WarehouseId == warehouseId.Value);

        var soldItems = await query.ToListAsync();
        if (soldItems.Count == 0)
        {
            return new ProductProfitMarginReportResult();
        }

        var productIds = soldItems.Select(ii => ii.ProductId!.Value).Distinct().ToList();
        var stocks = await context.WarehouseStocks
            .Where(ws => productIds.Contains(ws.ProductId))
            .ToListAsync();
        var purchasesByProduct = await ProductCostHelper.GetPurchaseItemsByProductAsync(context, productIds);

        decimal LineRevenue(InvoiceItem x)
        {
            var signed = InvoiceFilters.SignedSaleLineAmount(x.Invoice!.InvoiceType, x.TotalPrice);
            return FinancialReportIqdFoldIn.AmountInBaseIqd(signed, x.Invoice.Currency, x.Invoice.FxRate, foldInUsd);
        }

        var rows = new List<ProductProfitMarginRow>();
        foreach (var g in soldItems.GroupBy(ii => ii.ProductId!.Value))
        {
            var revenue = g.Sum(LineRevenue);
            var qty = g.Sum(x => InvoiceFilters.SignedSaleLineQuantity(x.Invoice!.InvoiceType, x.Quantity));
            var avgCost = ProductCostHelper.ComputeAverageUnitCostForProduct(
                purchasesByProduct.GetValueOrDefault(g.Key) ?? [], stocks, g.Key);
            var cost = Math.Round(qty * avgCost, 0);
            var profit = revenue - cost;
            rows.Add(new ProductProfitMarginRow
            {
                ProductId = g.Key,
                ProductName = g.First().Product!.Name,
                QuantitySold = qty,
                Revenue = revenue,
                Cost = cost,
                GrossProfit = profit,
                MarginPercent = revenue > 0 ? Math.Round(profit / revenue * 100, 1) : 0
            });
        }

        rows = rows.OrderByDescending(r => r.GrossProfit).ToList();
        var totalRevenue = rows.Sum(r => r.Revenue);
        var totalCost = rows.Sum(r => r.Cost);
        var totalProfit = rows.Sum(r => r.GrossProfit);

        return new ProductProfitMarginReportResult
        {
            TotalRevenue = totalRevenue,
            TotalCost = totalCost,
            TotalGrossProfit = totalProfit,
            AverageMarginPercent = totalRevenue > 0 ? Math.Round(totalProfit / totalRevenue * 100, 1) : 0,
            Rows = rows
        };
    }

    public async Task<MaterialNetProfitReportResult> GetMaterialNetProfitReportAsync(
        DateTime? from, DateTime? to, int? warehouseId, bool ascending = false, int? topN = null)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));
        var query = context.InvoiceItems
            .Include(ii => ii.Product)
            .Include(ii => ii.Invoice)
            .Where(ii => ii.ProductId != null
                         && ii.Product != null
                         && ii.Invoice != null
                         && (ii.Invoice.InvoiceType == InvoiceType.Sale || ii.Invoice.InvoiceType == InvoiceType.Installment || ii.Invoice.InvoiceType == InvoiceType.SaleReturn)
                         && (foldInUsd || ii.Invoice.Currency == AccountingCurrency.IQD));

        if (from.HasValue) query = query.Where(ii => ii.Invoice!.Date >= from.Value);
        if (to.HasValue) query = query.Where(ii => ii.Invoice!.Date < EndOfDay(to));
        if (warehouseId.HasValue) query = query.Where(ii => ii.Invoice!.WarehouseId == warehouseId.Value);

        var soldItems = await query.ToListAsync();
        if (soldItems.Count == 0)
            return new MaterialNetProfitReportResult();

        var productIds = soldItems.Select(ii => ii.ProductId!.Value).Distinct().ToList();
        var stockQuery = context.WarehouseStocks.Where(ws => productIds.Contains(ws.ProductId));
        if (warehouseId.HasValue)
            stockQuery = stockQuery.Where(ws => ws.WarehouseId == warehouseId.Value);
        var stocks = await stockQuery.ToListAsync();
        // Cost basis uses all warehouses' opening stock for the product
        var allStocksForCost = await context.WarehouseStocks
            .Where(ws => productIds.Contains(ws.ProductId))
            .ToListAsync();
        var purchasesByProduct = await ProductCostHelper.GetPurchaseItemsByProductAsync(context, productIds);

        var purchaseQtyQuery = context.InvoiceItems
            .Include(ii => ii.Invoice)
            .Where(ii => ii.ProductId != null
                         && ii.Product != null
                         && ii.Invoice != null
                         && (ii.Invoice.InvoiceType == InvoiceType.Purchase
                             || ii.Invoice.InvoiceType == InvoiceType.PurchaseReturn)
                         && productIds.Contains(ii.ProductId!.Value));
        if (from.HasValue) purchaseQtyQuery = purchaseQtyQuery.Where(ii => ii.Invoice!.Date >= from.Value);
        if (to.HasValue) purchaseQtyQuery = purchaseQtyQuery.Where(ii => ii.Invoice!.Date < EndOfDay(to));
        if (warehouseId.HasValue) purchaseQtyQuery = purchaseQtyQuery.Where(ii => ii.Invoice!.WarehouseId == warehouseId.Value);
        var purchaseItems = await purchaseQtyQuery.ToListAsync();
        var purchaseQtyByProduct = purchaseItems
            .GroupBy(ii => ii.ProductId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(x =>
                x.Invoice!.InvoiceType == InvoiceType.PurchaseReturn ? -Math.Abs(x.Quantity) : x.Quantity));

        var damageQtyQuery = context.InvoiceItems
            .Include(ii => ii.Invoice)
            .Where(ii => ii.ProductId != null
                         && ii.Product != null
                         && ii.Invoice != null
                         && ii.Invoice.InvoiceType == InvoiceType.Damage
                         && productIds.Contains(ii.ProductId!.Value));
        if (from.HasValue) damageQtyQuery = damageQtyQuery.Where(ii => ii.Invoice!.Date >= from.Value);
        if (to.HasValue) damageQtyQuery = damageQtyQuery.Where(ii => ii.Invoice!.Date < EndOfDay(to));
        if (warehouseId.HasValue) damageQtyQuery = damageQtyQuery.Where(ii => ii.Invoice!.WarehouseId == warehouseId.Value);
        var damageItems = await damageQtyQuery.ToListAsync();
        var damageQtyByProduct = damageItems
            .GroupBy(ii => ii.ProductId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

        decimal LineRevenue(InvoiceItem x)
        {
            var signed = InvoiceFilters.SignedSaleLineAmount(x.Invoice!.InvoiceType, x.TotalPrice);
            return FinancialReportIqdFoldIn.AmountInBaseIqd(signed, x.Invoice.Currency, x.Invoice.FxRate, foldInUsd);
        }

        var rows = new List<MaterialNetProfitRow>();
        foreach (var g in soldItems.GroupBy(ii => ii.ProductId!.Value))
        {
            var revenue = g.Sum(LineRevenue);
            var qty = g.Sum(x => InvoiceFilters.SignedSaleLineQuantity(x.Invoice!.InvoiceType, x.Quantity));
            var avgCost = ProductCostHelper.ComputeAverageUnitCostForProduct(
                purchasesByProduct.GetValueOrDefault(g.Key) ?? [], allStocksForCost, g.Key);
            var cost = Math.Round(qty * avgCost, 0);
            var profit = revenue - cost;
            var productStocks = stocks.Where(s => s.ProductId == g.Key).ToList();
            var stockQty = productStocks.Sum(s => s.Quantity);
            var stockValue = Math.Round(stockQty * avgCost, 0);
            var openingQty = productStocks.Sum(s => s.OpeningQuantity);
            var purchasedQty = purchaseQtyByProduct.GetValueOrDefault(g.Key);
            var totalImported = openingQty + purchasedQty;
            var damagedQty = damageQtyByProduct.GetValueOrDefault(g.Key);

            rows.Add(new MaterialNetProfitRow
            {
                ProductId = g.Key,
                ProductName = g.First().Product!.Name,
                StockQuantity = stockQty,
                StockValue = stockValue,
                TotalImportedQuantity = totalImported,
                DamagedQuantity = damagedQty,
                DamagedCost = Math.Round(damagedQty * avgCost, 0),
                QuantitySold = qty,
                Revenue = revenue,
                Cost = cost,
                NetProfit = profit,
                MarginPercent = revenue > 0 ? Math.Round(profit / revenue * 100, 1) : 0
            });
        }

        rows = ascending
            ? rows.OrderBy(r => r.NetProfit).ToList()
            : rows.OrderByDescending(r => r.NetProfit).ToList();

        if (topN is > 0)
            rows = rows.Take(topN.Value).ToList();

        for (var i = 0; i < rows.Count; i++)
            rows[i].Rank = i + 1;

        var totalRevenue = rows.Sum(r => r.Revenue);
        var totalProfit = rows.Sum(r => r.NetProfit);

        return new MaterialNetProfitReportResult
        {
            TotalNetProfit = totalProfit,
            TotalStockValue = rows.Sum(r => r.StockValue),
            ProductCount = rows.Count,
            AverageMarginPercent = totalRevenue > 0 ? Math.Round(totalProfit / totalRevenue * 100, 1) : 0,
            Rows = rows,
            Chart = rows.Take(10)
                .Select(r => new NameAmountPoint { Name = TruncateChartLabel(r.ProductName), Amount = r.NetProfit })
                .ToList()
        };
    }

    public async Task<CustomerNetProfitReportResult> GetCustomerNetProfitReportAsync(
        DateTime? from, DateTime? to, bool ascending = false, int? topN = null)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));

        var query = context.InvoiceItems
            .Include(ii => ii.Product)
            .Include(ii => ii.Invoice!).ThenInclude(i => i.Customer)
            .Where(ii => ii.Invoice != null
                         && ii.Invoice.CustomerId != null
                         && (foldInUsd || ii.Invoice.Currency == AccountingCurrency.IQD)
                         && (ii.Invoice.InvoiceType == InvoiceType.Sale || ii.Invoice.InvoiceType == InvoiceType.Installment || ii.Invoice.InvoiceType == InvoiceType.SaleReturn));

        if (from.HasValue) query = query.Where(ii => ii.Invoice!.Date >= from.Value);
        if (to.HasValue) query = query.Where(ii => ii.Invoice!.Date < EndOfDay(to));

        var soldItems = await query.ToListAsync();
        if (soldItems.Count == 0)
            return new CustomerNetProfitReportResult();

        var productIds = soldItems
            .Where(ii => ii.ProductId != null)
            .Select(ii => ii.ProductId!.Value)
            .Distinct()
            .ToList();
        var stocks = productIds.Count > 0
            ? await context.WarehouseStocks.Where(ws => productIds.Contains(ws.ProductId)).ToListAsync()
            : [];
        var purchasesByProduct = productIds.Count > 0
            ? await ProductCostHelper.GetPurchaseItemsByProductAsync(context, productIds)
            : new Dictionary<int, List<InvoiceItem>>();

        var avgCostByProduct = productIds.ToDictionary(
            id => id,
            id => ProductCostHelper.ComputeAverageUnitCostForProduct(
                purchasesByProduct.GetValueOrDefault(id) ?? [], stocks, id));

        var customerIds = soldItems.Select(ii => ii.Invoice!.CustomerId!.Value).Distinct().ToList();
        var outstandingRows = await context.Invoices.AsNoTracking()
            .Where(i => i.CustomerId != null
                        && customerIds.Contains(i.CustomerId.Value)
                        && i.RemainingAmount > 0
                        && (foldInUsd || i.Currency == AccountingCurrency.IQD))
            .Select(i => new { CustomerId = i.CustomerId!.Value, i.RemainingAmount, i.Currency, i.FxRate })
            .ToListAsync();
        var outstandingByCustomer = outstandingRows
            .GroupBy(x => x.CustomerId)
            .ToDictionary(
                g => g.Key,
                g => FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                    g.Select(r => (r.RemainingAmount, r.Currency, r.FxRate)), foldInUsd));

        decimal LineSalesInBaseIqd(InvoiceItem x)
        {
            var signed = InvoiceFilters.SignedSaleLineAmount(x.Invoice!.InvoiceType, x.TotalPrice);
            return FinancialReportIqdFoldIn.AmountInBaseIqd(signed, x.Invoice.Currency, x.Invoice.FxRate, foldInUsd);
        }

        var rows = new List<CustomerNetProfitRow>();
        foreach (var g in soldItems.GroupBy(ii => ii.Invoice!.CustomerId!.Value))
        {
            var invoiceIds = g.Select(x => x.InvoiceId).Distinct().Count();
            var sales = g.Sum(LineSalesInBaseIqd);
            var cost = Math.Round(g.Sum(x =>
            {
                if (x.ProductId is null) return 0m;
                var avg = avgCostByProduct.GetValueOrDefault(x.ProductId.Value);
                return InvoiceFilters.SignedSaleLineQuantity(x.Invoice!.InvoiceType, x.Quantity) * avg;
            }), 0);
            var profit = sales - cost;
            var customer = g.First().Invoice!.Customer;

            rows.Add(new CustomerNetProfitRow
            {
                CustomerId = g.Key,
                CustomerName = customer?.Name ?? "—",
                CustomerFileNumber = customer?.FileNumber,
                Phone = customer?.Phone ?? "—",
                InvoiceCount = invoiceIds,
                SalesAmount = sales,
                Cost = cost,
                NetProfit = profit,
                MarginPercent = sales > 0 ? Math.Round(profit / sales * 100, 1) : 0,
                OutstandingBalance = outstandingByCustomer.GetValueOrDefault(g.Key)
            });
        }

        rows = ascending
            ? rows.OrderBy(r => r.NetProfit).ToList()
            : rows.OrderByDescending(r => r.NetProfit).ToList();

        if (topN is > 0)
            rows = rows.Take(topN.Value).ToList();

        for (var i = 0; i < rows.Count; i++)
            rows[i].Rank = i + 1;

        var totalSales = rows.Sum(r => r.SalesAmount);
        var totalProfit = rows.Sum(r => r.NetProfit);

        return new CustomerNetProfitReportResult
        {
            TotalNetProfit = totalProfit,
            TotalOutstanding = rows.Sum(r => r.OutstandingBalance),
            CustomerCount = rows.Count,
            AverageMarginPercent = totalSales > 0 ? Math.Round(totalProfit / totalSales * 100, 1) : 0,
            Rows = rows,
            Chart = rows.Take(10)
                .Select(r => new NameAmountPoint { Name = TruncateChartLabel(r.CustomerName), Amount = r.NetProfit })
                .ToList()
        };
    }

    public async Task<InstallmentAgingReportResult> GetInstallmentAgingReportAsync(DateTime asOfDate, int? customerId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var query = context.Installments
            .Include(i => i.InstallmentPlan).ThenInclude(p => p.Customer)
            .Include(i => i.InstallmentPlan).ThenInclude(p => p!.Invoice)
            .Where(i => i.Status != InstallmentStatus.Paid
                        && i.RemainingAmount > 0);

        if (customerId.HasValue)
            query = query.Where(i => i.InstallmentPlan.CustomerId == customerId.Value);

        var insts = await query.OrderBy(i => i.DueDate).ToListAsync();
        var asOf = asOfDate.Date;

        static string ResolveBucket(DateTime dueDate, DateTime asOfDate)
        {
            if (dueDate.Date >= asOfDate)
                return "غير مستحق";

            var days = (asOfDate - dueDate.Date).Days;
            return days switch
            {
                <= 30 => "1-30 يوم",
                <= 60 => "31-60 يوم",
                <= 90 => "61-90 يوم",
                _ => "+90 يوم"
            };
        }

        var rows = insts.Select(i =>
        {
            var days = i.DueDate.Date < asOf ? (asOf - i.DueDate.Date).Days : 0;
            var currency = i.InstallmentPlan?.Invoice?.Currency ?? AccountingCurrency.IQD;
            return new InstallmentAgingRow
            {
                InstallmentId = i.Id,
                InvoiceId = i.InstallmentPlan?.InvoiceId ?? 0,
                CustomerName = i.InstallmentPlan?.Customer?.Name ?? "\u2014",
                CustomerFileNumber = i.InstallmentPlan?.Customer?.FileNumber,
                Phone = i.InstallmentPlan?.Customer?.Phone ?? "\u2014",
                PlanNumber = i.InstallmentPlanId.ToString(),
                DueDate = i.DueDate,
                Amount = i.Amount,
                RemainingAmount = i.RemainingAmount,
                DaysOverdue = days,
                AgingBucket = ResolveBucket(i.DueDate.Date, asOf),
                Currency = currency
            };
        }).OrderByDescending(r => r.DaysOverdue).ThenBy(r => r.DueDate).ToList();

        var iqdRows = rows.Where(r => r.Currency == AccountingCurrency.IQD).ToList();
        var usdRows = rows.Where(r => r.Currency == AccountingCurrency.USD).ToList();
        var bucketOrder = new[] { "غير مستحق", "1-30 يوم", "31-60 يوم", "61-90 يوم", "+90 يوم" };
        var buckets = bucketOrder.Select(name => new InstallmentAgingBucketSummary
        {
            BucketName = name,
            Count = rows.Count(r => r.AgingBucket == name),
            Amount = iqdRows.Where(r => r.AgingBucket == name).Sum(r => r.RemainingAmount),
            AmountUsd = usdRows.Where(r => r.AgingBucket == name).Sum(r => r.RemainingAmount)
        }).ToList();

        return new InstallmentAgingReportResult
        {
            TotalOutstanding = iqdRows.Sum(r => r.RemainingAmount),
            TotalOutstandingUsd = usdRows.Sum(r => r.RemainingAmount),
            InstallmentCount = rows.Count,
            CustomerCount = rows.Select(r => r.CustomerName).Distinct().Count(),
            Buckets = buckets,
            Rows = rows
        };
    }

    public async Task<CustomersOverviewReportResult> GetCustomersOverviewReportAsync(DateTime? from, DateTime? to)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));
        var customers = await context.Customers.AsNoTracking().OrderBy(c => c.Name).ToListAsync();
        var rows = new List<CustomerOverviewRow>();

        foreach (var customer in customers)
        {
            var invQ = context.Invoices.AsNoTracking()
                .Where(i => i.CustomerId == customer.Id &&
                            (foldInUsd || i.Currency == AccountingCurrency.IQD) &&
                            (i.InvoiceType == InvoiceType.Sale
                             || i.InvoiceType == InvoiceType.Installment
                             || i.InvoiceType == InvoiceType.SaleReturn));
            if (from.HasValue) invQ = invQ.Where(i => i.Date >= from.Value);
            if (to.HasValue) invQ = invQ.Where(i => i.Date < EndOfDay(to));

            var invoices = await invQ
                .Select(i => new { i.InvoiceType, i.NetAmount, i.Currency, i.FxRate })
                .ToListAsync();
            var invoiceCount = invoices.Count;
            var salesAmount = FinancialReportIqdFoldIn.SumSignedSalesInBaseIqd(
                invoices.Select(i => (i.InvoiceType, i.NetAmount, i.Currency, i.FxRate)), foldInUsd);

            var voucherQ = context.Vouchers.AsNoTracking()
                .Where(v => v.CustomerId == customer.Id &&
                            (foldInUsd || v.Currency == AccountingCurrency.IQD) &&
                            (v.VoucherType == VoucherType.Receipt || v.VoucherType == VoucherType.DebtReceipt));
            if (from.HasValue) voucherQ = voucherQ.Where(v => v.Date >= from.Value);
            if (to.HasValue) voucherQ = voucherQ.Where(v => v.Date < EndOfDay(to));
            var voucherRows = await voucherQ
                .Select(v => new { v.Amount, v.Currency, v.FxRate })
                .ToListAsync();
            var collected = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                voucherRows.Select(v => (v.Amount, v.Currency, v.FxRate)), foldInUsd);

            var planIds = await context.InstallmentPlans.AsNoTracking()
                .Where(p => p.CustomerId == customer.Id)
                .Select(p => p.Id)
                .ToListAsync();
            if (planIds.Count > 0)
            {
                var instQ = context.Installments.AsNoTracking()
                    .Where(i => planIds.Contains(i.InstallmentPlanId)
                                && i.PaidAmount > 0
                                && (foldInUsd || i.InstallmentPlan!.Invoice!.Currency == AccountingCurrency.IQD));
                if (from.HasValue) instQ = instQ.Where(i => (i.PaymentDate ?? i.DueDate) >= from.Value);
                if (to.HasValue) instQ = instQ.Where(i => (i.PaymentDate ?? i.DueDate) < EndOfDay(to));
                var instRows = await instQ
                    .Select(i => new
                    {
                        i.PaidAmount,
                        Currency = i.InstallmentPlan!.Invoice!.Currency,
                        FxRate = i.InstallmentPlan!.Invoice!.FxRate
                    })
                    .ToListAsync();
                collected += FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                    instRows.Select(i => (i.PaidAmount, i.Currency, i.FxRate)), foldInUsd);
            }

            var creditInvQ = context.Invoices.AsNoTracking()
                .Where(i => i.CustomerId == customer.Id &&
                            i.PaymentMethod == PaymentMethod.Credit &&
                            (foldInUsd || i.Currency == AccountingCurrency.IQD));
            var outstandingCredit = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                (await creditInvQ.Select(i => new { i.RemainingAmount, i.Currency, i.FxRate }).ToListAsync())
                .Select(r => (r.RemainingAmount, r.Currency, r.FxRate)), foldInUsd);

            var outstandingInstallments = 0m;
            if (planIds.Count > 0)
            {
                var outInstQ = context.Installments.AsNoTracking()
                    .Where(i => planIds.Contains(i.InstallmentPlanId) &&
                                i.Status != InstallmentStatus.Paid &&
                                (foldInUsd || i.InstallmentPlan!.Invoice!.Currency == AccountingCurrency.IQD));
                outstandingInstallments = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                    (await outInstQ.Select(i => new
                    {
                        i.RemainingAmount,
                        Currency = i.InstallmentPlan!.Invoice!.Currency,
                        FxRate = i.InstallmentPlan!.Invoice!.FxRate
                    }).ToListAsync())
                    .Select(r => (r.RemainingAmount, r.Currency, r.FxRate)), foldInUsd);
            }

            var customerEffectRows = await context.Vouchers.AsNoTracking()
                .Where(v => v.CustomerId == customer.Id &&
                            (v.VoucherType == VoucherType.Receipt || v.VoucherType == VoucherType.DebtReceipt ||
                             v.VoucherType == VoucherType.Payment))
                .Select(v => new
                {
                    v.VoucherType, v.Currency, v.Amount, v.FxRate, v.Notes,
                    v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                    v.SupplierId, v.EmployeeId, v.InvoiceId, v.InstallmentId
                })
                .ToListAsync();
            var customerEffects = customerEffectRows.Select(v => (
                Effect: VoucherSettlementMath.DescribeForReport(new VoucherBalanceInput(
                    v.VoucherType, v.Currency, v.Amount, v.Notes,
                    v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                    true, v.SupplierId != null, v.EmployeeId != null),
                    v.InvoiceId.HasValue || v.InstallmentId.HasValue),
                v.FxRate)).ToList();

            var unappliedFolded = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                customerEffects
                    .Where(x => foldInUsd || x.Effect.Currency == AccountingCurrency.IQD)
                    .Select(x => (x.Effect.UnappliedCredit, x.Effect.Currency, x.FxRate)),
                foldInUsd);
            var debitsFolded = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                customerEffects
                    .Where(x => foldInUsd || x.Effect.Currency == AccountingCurrency.IQD)
                    .Select(x => (x.Effect.CustomerDebit, x.Effect.Currency, x.FxRate)),
                foldInUsd);

            var outstanding = CustomerBalanceHelper.ComputeOutstandingBalance(
                outstandingCredit, outstandingInstallments, 0, unappliedFolded, debitsFolded);

            var outstandingUsd = 0m;
            if (!foldInUsd)
            {
                var outstandingCreditUsd = await context.Invoices.AsNoTracking()
                    .Where(i => i.CustomerId == customer.Id &&
                                i.PaymentMethod == PaymentMethod.Credit &&
                                i.Currency == AccountingCurrency.USD)
                    .SumAsync(i => (decimal?)i.RemainingAmount) ?? 0m;
                var outstandingInstallmentsUsd = 0m;
                if (planIds.Count > 0)
                {
                    outstandingInstallmentsUsd = await context.Installments.AsNoTracking()
                        .Where(i => planIds.Contains(i.InstallmentPlanId) &&
                                    i.Status != InstallmentStatus.Paid &&
                                    i.InstallmentPlan!.Invoice!.Currency == AccountingCurrency.USD)
                        .SumAsync(i => (decimal?)i.RemainingAmount) ?? 0m;
                }
                var unappliedUsd = customerEffects.Where(x => x.Effect.Currency == AccountingCurrency.USD).Sum(x => x.Effect.UnappliedCredit);
                var debitsUsd = customerEffects.Where(x => x.Effect.Currency == AccountingCurrency.USD).Sum(x => x.Effect.CustomerDebit);
                outstandingUsd = CustomerBalanceHelper.ComputeOutstandingBalance(
                    outstandingCreditUsd, outstandingInstallmentsUsd, 0, unappliedUsd, debitsUsd);
            }

            if (invoiceCount == 0 && collected == 0 && outstanding == 0 && outstandingUsd == 0)
                continue;

            rows.Add(new CustomerOverviewRow
            {
                CustomerId = customer.Id,
                CustomerName = customer.Name,
                CustomerFileNumber = customer.FileNumber,
                Phone = customer.Phone ?? "—",
                InvoiceCount = invoiceCount,
                SalesAmount = salesAmount,
                CollectedAmount = collected,
                OutstandingBalance = outstanding,
                OutstandingBalanceUsd = outstandingUsd
            });
        }

        return new CustomersOverviewReportResult
        {
            TotalSales = rows.Sum(r => r.SalesAmount),
            TotalCollected = rows.Sum(r => r.CollectedAmount),
            TotalOutstanding = rows.Sum(r => r.OutstandingBalance),
            TotalOutstandingUsd = rows.Sum(r => r.OutstandingBalanceUsd),
            CustomerCount = rows.Count,
            Rows = rows.OrderByDescending(r => r.OutstandingBalance).ThenByDescending(r => r.SalesAmount).ToList()
        };
    }

    public async Task<SuppliersOverviewReportResult> GetSuppliersOverviewReportAsync(DateTime? from, DateTime? to)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var foldInUsd = FinancialReportIqdFoldIn.ShouldFoldUsdIntoIqd(
            await MultiCurrencyFeatureGate.IsEnabledAsync(context));
        var suppliers = await context.Suppliers.AsNoTracking().OrderBy(s => s.Name).ToListAsync();
        var rows = new List<SupplierOverviewRow>();

        foreach (var supplier in suppliers)
        {
            var invQ = foldInUsd
                ? InvoiceFilters.ForPurchasesTotals(
                    context.Invoices.AsNoTracking().Where(i => i.SupplierId == supplier.Id),
                    ReportCurrencyScope.All)
                : InvoiceFilters.ForPurchasesTotals(
                    context.Invoices.AsNoTracking().Where(i => i.SupplierId == supplier.Id));
            if (from.HasValue) invQ = invQ.Where(i => i.Date >= from.Value);
            if (to.HasValue) invQ = invQ.Where(i => i.Date < EndOfDay(to));

            var invoices = await invQ
                .Select(i => new { i.InvoiceType, i.NetAmount, i.Currency, i.FxRate, i.PaymentMethod })
                .ToListAsync();
            var invoiceCount = invoices.Count;
            var purchaseAmount = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                invoices.Select(i => (InvoiceFilters.SignedNetAmount(i.InvoiceType, i.NetAmount), i.Currency, i.FxRate)),
                foldInUsd);

            var voucherQ = context.Vouchers.AsNoTracking()
                .Where(v => v.SupplierId == supplier.Id
                            && v.VoucherType == VoucherType.Payment
                            && (foldInUsd || v.Currency == AccountingCurrency.IQD));
            if (from.HasValue) voucherQ = voucherQ.Where(v => v.Date >= from.Value);
            if (to.HasValue) voucherQ = voucherQ.Where(v => v.Date < EndOfDay(to));
            var voucherRows = await voucherQ
                .Select(v => new { v.Amount, v.Currency, v.FxRate })
                .ToListAsync();
            var paid = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                voucherRows.Select(v => (v.Amount, v.Currency, v.FxRate)), foldInUsd);

            // صافي المدفوع نقداً عبر الفواتير = مشتريات نقدية − مرتجعات مشتريات نقدية
            paid += FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                invoices.Where(i => i.PaymentMethod == PaymentMethod.Cash)
                    .Select(i => (InvoiceFilters.SignedNetAmount(i.InvoiceType, i.NetAmount), i.Currency, i.FxRate)),
                foldInUsd);

            var creditRemaining = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                (await context.Invoices.AsNoTracking()
                    .Where(i => i.SupplierId == supplier.Id &&
                                i.InvoiceType == InvoiceType.Purchase &&
                                i.PaymentMethod == PaymentMethod.Credit &&
                                (foldInUsd || i.Currency == AccountingCurrency.IQD) &&
                                i.RemainingAmount > 0)
                    .Select(i => new { i.RemainingAmount, i.Currency, i.FxRate })
                    .ToListAsync())
                .Select(r => (r.RemainingAmount, r.Currency, r.FxRate)), foldInUsd);

            var supplierEffectRows = await context.Vouchers.AsNoTracking()
                .Where(v => v.SupplierId == supplier.Id && v.VoucherType == VoucherType.Payment)
                .Select(v => new
                {
                    v.VoucherType, v.Currency, v.Amount, v.FxRate, v.Notes,
                    v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                    v.CustomerId, v.EmployeeId, v.InvoiceId
                })
                .ToListAsync();
            var supplierEffects = supplierEffectRows.Select(v => (
                Effect: VoucherSettlementMath.DescribeForReport(new VoucherBalanceInput(
                    v.VoucherType, v.Currency, v.Amount, v.Notes,
                    v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                    v.CustomerId != null, true, v.EmployeeId != null),
                    v.InvoiceId.HasValue),
                v.FxRate)).ToList();
            var unappliedPayments = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                supplierEffects
                    .Where(x => foldInUsd || x.Effect.Currency == AccountingCurrency.IQD)
                    .Select(x => (x.Effect.UnappliedCredit, x.Effect.Currency, x.FxRate)),
                foldInUsd);

            var returnCredits = FinancialReportIqdFoldIn.SumAmountsInBaseIqd(
                (await context.Invoices.AsNoTracking()
                    .Where(i => i.SupplierId == supplier.Id &&
                                i.InvoiceType == InvoiceType.PurchaseReturn &&
                                i.PaymentMethod == PaymentMethod.Credit &&
                                (foldInUsd || i.Currency == AccountingCurrency.IQD) &&
                                i.RemainingAmount > 0)
                    .Select(i => new { i.RemainingAmount, i.Currency, i.FxRate })
                    .ToListAsync())
                .Select(r => (r.RemainingAmount, r.Currency, r.FxRate)), foldInUsd);

            var outstanding = SupplierBalanceHelper.ComputeOutstandingPayables(
                creditRemaining, unappliedPayments + returnCredits);

            // بدون MultiCurrency: إفصاح دولار منفصل؛ مع الطيّ يُدمج في المستحق بالدينار
            var outstandingUsd = 0m;
            if (!foldInUsd)
            {
                var creditRemainingUsd = await context.Invoices.AsNoTracking()
                    .Where(i => i.SupplierId == supplier.Id &&
                                i.InvoiceType == InvoiceType.Purchase &&
                                i.PaymentMethod == PaymentMethod.Credit &&
                                i.Currency == AccountingCurrency.USD &&
                                i.RemainingAmount > 0)
                    .SumAsync(i => (decimal?)i.RemainingAmount) ?? 0m;
                var unappliedPaymentsUsd = supplierEffects
                    .Where(x => x.Effect.Currency == AccountingCurrency.USD)
                    .Sum(x => x.Effect.UnappliedCredit);
                var returnCreditsUsd = await context.Invoices.AsNoTracking()
                    .Where(i => i.SupplierId == supplier.Id &&
                                i.InvoiceType == InvoiceType.PurchaseReturn &&
                                i.PaymentMethod == PaymentMethod.Credit &&
                                i.Currency == AccountingCurrency.USD &&
                                i.RemainingAmount > 0)
                    .SumAsync(i => (decimal?)i.RemainingAmount) ?? 0m;
                outstandingUsd = SupplierBalanceHelper.ComputeOutstandingPayables(
                    creditRemainingUsd, unappliedPaymentsUsd + returnCreditsUsd);
            }

            if (invoiceCount == 0 && paid == 0 && outstanding == 0 && outstandingUsd == 0)
                continue;

            rows.Add(new SupplierOverviewRow
            {
                SupplierId = supplier.Id,
                SupplierName = supplier.Name,
                Phone = supplier.Phone ?? "—",
                InvoiceCount = invoiceCount,
                PurchaseAmount = purchaseAmount,
                PaidAmount = paid,
                OutstandingBalance = outstanding,
                OutstandingBalanceUsd = outstandingUsd
            });
        }

        return new SuppliersOverviewReportResult
        {
            TotalPurchases = rows.Sum(r => r.PurchaseAmount),
            TotalPaid = rows.Sum(r => r.PaidAmount),
            TotalOutstanding = rows.Sum(r => r.OutstandingBalance),
            TotalOutstandingUsd = rows.Sum(r => r.OutstandingBalanceUsd),
            SupplierCount = rows.Count,
            Rows = rows.OrderByDescending(r => r.OutstandingBalance).ThenByDescending(r => r.PurchaseAmount).ToList()
        };
    }

    public async Task<ProfitComparisonResult> GetProfitComparisonAsync(DateTime? from, DateTime? to)
    {
        var currentTo = to?.Date ?? DateTime.Today;
        var currentFrom = from?.Date ?? currentTo.AddMonths(-1);
        if (currentFrom > currentTo)
            (currentFrom, currentTo) = (currentTo, currentFrom);

        var spanDays = Math.Max(1, (currentTo - currentFrom).Days + 1);
        var previousTo = currentFrom.AddDays(-1);
        var previousFrom = previousTo.AddDays(-(spanDays - 1));

        var current = await GetProfitReportAsync(currentFrom, currentTo);
        var previous = await GetProfitReportAsync(previousFrom, previousTo);

        return new ProfitComparisonResult
        {
            CurrentFrom = currentFrom,
            CurrentTo = currentTo,
            PreviousFrom = previousFrom,
            PreviousTo = previousTo,
            Current = current,
            Previous = previous,
            SalesChangePercent = PercentChange(previous.TotalSales, current.TotalSales),
            GrossProfitChangePercent = PercentChange(previous.GrossProfit, current.GrossProfit),
            NetProfitChangePercent = PercentChange(previous.NetProfit, current.NetProfit)
        };
    }

    public async Task<ProductMovementReportResult> GetProductMovementReportAsync(
        DateTime? from, DateTime? to, int? warehouseId, int? productId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        var movements =
            from ii in context.InvoiceItems.AsNoTracking()
            join inv in context.Invoices.AsNoTracking() on ii.InvoiceId equals inv.Id
            where ii.ProductId != null && ii.Product != null
            where inv.InvoiceType == InvoiceType.Purchase
                  || inv.InvoiceType == InvoiceType.PurchaseReturn
                  || inv.InvoiceType == InvoiceType.Sale
                  || inv.InvoiceType == InvoiceType.Installment
                  || inv.InvoiceType == InvoiceType.SaleReturn
                  || inv.InvoiceType == InvoiceType.Damage
            select new
            {
                ProductId = ii.ProductId!.Value,
                ii.Quantity,
                inv.InvoiceType,
                inv.Date,
                inv.WarehouseId
            };

        if (productId.HasValue)
            movements = movements.Where(x => x.ProductId == productId.Value);
        if (from.HasValue)
            movements = movements.Where(x => x.Date >= from.Value);
        if (to.HasValue)
            movements = movements.Where(x => x.Date < EndOfDay(to));
        if (warehouseId.HasValue)
            movements = movements.Where(x => x.WarehouseId == warehouseId.Value);

        var movementSums = await movements
            .GroupBy(x => new { x.ProductId, x.InvoiceType })
            .Select(g => new
            {
                g.Key.ProductId,
                g.Key.InvoiceType,
                Qty = g.Sum(x => x.Quantity),
                AbsQty = g.Sum(x => x.Quantity < 0 ? -x.Quantity : x.Quantity)
            })
            .ToListAsync();

        var totals = new Dictionary<int, (decimal In, decimal Out)>();
        foreach (var row in movementSums)
        {
            totals.TryGetValue(row.ProductId, out var current);
            var qtyIn = current.In;
            var qtyOut = current.Out;
            switch (row.InvoiceType)
            {
                case InvoiceType.Purchase:
                    qtyIn += row.Qty;
                    break;
                case InvoiceType.PurchaseReturn:
                    qtyIn -= row.AbsQty;
                    break;
                case InvoiceType.Sale:
                case InvoiceType.Installment:
                case InvoiceType.Damage:
                    qtyOut += row.Qty;
                    break;
                case InvoiceType.SaleReturn:
                    qtyOut -= row.AbsQty;
                    break;
            }

            totals[row.ProductId] = (qtyIn, qtyOut);
        }

        var openingQuery = context.WarehouseStocks.AsNoTracking()
            .Where(ws => ws.Product != null);
        if (productId.HasValue)
            openingQuery = openingQuery.Where(ws => ws.ProductId == productId.Value);
        if (warehouseId.HasValue)
            openingQuery = openingQuery.Where(ws => ws.WarehouseId == warehouseId.Value);

        var openings = await openingQuery
            .GroupBy(ws => ws.ProductId)
            .Select(g => new { ProductId = g.Key, Opening = g.Sum(x => x.OpeningQuantity) })
            .Where(x => x.Opening != 0)
            .ToListAsync();

        foreach (var opening in openings)
        {
            totals.TryGetValue(opening.ProductId, out var current);
            totals[opening.ProductId] = (current.In + opening.Opening, current.Out);
        }

        var rows = totals
            .Where(x => x.Value.In != 0 || x.Value.Out != 0)
            .Select(x => new ProductMovementRow
            {
                ProductId = x.Key,
                QuantityIn = x.Value.In,
                QuantityOut = x.Value.Out
            })
            .OrderByDescending(r => r.QuantityOut + r.QuantityIn)
            .ToList();

        if (rows.Count > 0)
        {
            var names = new Dictionary<int, string>();
            var ids = rows.Select(r => r.ProductId).ToList();
            const int chunkSize = 800;
            for (var offset = 0; offset < ids.Count; offset += chunkSize)
            {
                var chunk = ids.Skip(offset).Take(chunkSize).ToList();
                var part = await context.Products.AsNoTracking()
                    .Where(p => chunk.Contains(p.Id))
                    .Select(p => new { p.Id, p.Name })
                    .ToListAsync();
                foreach (var product in part)
                    names[product.Id] = product.Name;
            }

            foreach (var row in rows)
                row.ProductName = names.GetValueOrDefault(row.ProductId) ?? $"#{row.ProductId}";
        }

        return new ProductMovementReportResult
        {
            TotalQuantityIn = rows.Sum(r => r.QuantityIn),
            TotalQuantityOut = rows.Sum(r => r.QuantityOut),
            ProductCount = rows.Count,
            Rows = rows
        };
    }

    public async Task<StockHealthReportResult> GetStockHealthReportAsync(
        int? warehouseId, decimal lowStockThreshold, int deadStockDays, StockHealthFilter filter = StockHealthFilter.All)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var threshold = Math.Max(0, lowStockThreshold);
        var deadDays = Math.Max(1, deadStockDays);
        var asOf = DateTime.Today;
        var deadCutoff = asOf.AddDays(-deadDays);

        var stockQ = context.WarehouseStocks.AsNoTracking()
            .Include(ws => ws.Product)
            .Include(ws => ws.Warehouse)
            .Where(ws => ws.Quantity > 0);
        if (warehouseId.HasValue)
            stockQ = stockQ.Where(ws => ws.WarehouseId == warehouseId.Value);

        var stocks = await stockQ.ToListAsync();
        var stockProductIds = stocks.Select(s => s.ProductId).Distinct().ToList();
        var purchasesByProduct = await ProductCostHelper.GetPurchaseItemsByProductAsync(context, stockProductIds);

        var lastSaleByProduct = await (
            from ii in context.InvoiceItems.AsNoTracking()
            join inv in context.Invoices.AsNoTracking() on ii.InvoiceId equals inv.Id
            where ii.ProductId != null &&
                  (inv.InvoiceType == InvoiceType.Sale || inv.InvoiceType == InvoiceType.Installment)
            group inv.Date by ii.ProductId into g
            select new { ProductId = g.Key!.Value, LastSale = g.Max(d => d) }
        ).ToDictionaryAsync(x => x.ProductId, x => x.LastSale);

        var rows = new List<StockHealthRow>();
        foreach (var s in stocks)
        {
            var productId = s.ProductId;
            lastSaleByProduct.TryGetValue(productId, out var lastSale);
            var isDead = !lastSaleByProduct.ContainsKey(productId) || lastSale < deadCutoff;
            var isLow = s.Quantity <= threshold;

            if (!isDead && !isLow)
                continue;

            var status = isDead ? StockHealthStatus.DeadStock : StockHealthStatus.LowStock;
            if (filter == StockHealthFilter.LowStockOnly && status != StockHealthStatus.LowStock)
                continue;
            if (filter == StockHealthFilter.DeadStockOnly && status != StockHealthStatus.DeadStock)
                continue;

            var pi = purchasesByProduct.GetValueOrDefault(productId) ?? [];
            var avgCost = ProductCostHelper.ComputeAverageUnitCost(pi, s.OpeningQuantity, s.UnitCost);
            var stockValue = Math.Round(s.Quantity * avgCost, 0);

            int? daysSince = lastSaleByProduct.ContainsKey(productId)
                ? Math.Max(0, (asOf - lastSale).Days)
                : null;

            rows.Add(new StockHealthRow
            {
                ProductId = productId,
                ProductName = s.Product?.Name ?? "—",
                WarehouseName = s.Warehouse?.Name ?? "—",
                Quantity = s.Quantity,
                AverageCost = Math.Round(avgCost, 0),
                StockValue = stockValue,
                Status = status,
                LastSaleDate = lastSaleByProduct.ContainsKey(productId) ? lastSale : null,
                DaysSinceLastSale = daysSince
            });
        }

        var deadRows = rows.Where(r => r.Status == StockHealthStatus.DeadStock).ToList();
        return new StockHealthReportResult
        {
            LowStockCount = rows.Count(r => r.Status == StockHealthStatus.LowStock),
            DeadStockCount = deadRows.Count,
            TotalDeadStockValue = deadRows.Sum(r => r.StockValue),
            Rows = rows.OrderByDescending(r => r.Status == StockHealthStatus.DeadStock)
                .ThenByDescending(r => r.StockValue)
                .ThenBy(r => r.ProductName)
                .ToList()
        };
    }

    public async Task<InventoryReplenishmentReportResult> GetInventoryReplenishmentReportAsync(
        DateTime? from,
        DateTime? to,
        int? warehouseId,
        decimal minimumStock,
        InventoryReplenishmentFilter filter = InventoryReplenishmentFilter.All)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var minStock = Math.Max(0, minimumStock);

        var stockQ = context.WarehouseStocks.AsNoTracking()
            .Include(ws => ws.Product).ThenInclude(p => p!.Category)
            .Include(ws => ws.Warehouse)
            .AsQueryable();
        if (warehouseId.HasValue)
            stockQ = stockQ.Where(ws => ws.WarehouseId == warehouseId.Value);

        var stocks = await stockQ.ToListAsync();

        var salesQ = context.InvoiceItems.AsNoTracking()
            .Include(ii => ii.Invoice)
            .Where(ii => ii.ProductId != null
                         && ii.Invoice != null
                         && (ii.Invoice.InvoiceType == InvoiceType.Sale
                             || ii.Invoice.InvoiceType == InvoiceType.Installment
                             || ii.Invoice.InvoiceType == InvoiceType.SaleReturn));
        if (from.HasValue) salesQ = salesQ.Where(ii => ii.Invoice!.Date >= from.Value);
        if (to.HasValue) salesQ = salesQ.Where(ii => ii.Invoice!.Date < EndOfDay(to));
        if (warehouseId.HasValue) salesQ = salesQ.Where(ii => ii.Invoice!.WarehouseId == warehouseId.Value);

        var salesItems = await salesQ.ToListAsync();
        var soldByKey = salesItems
            .GroupBy(ii => (ProductId: ii.ProductId!.Value, WarehouseId: ii.Invoice!.WarehouseId))
            .ToDictionary(
                g => g.Key,
                g => g.Sum(x => InvoiceFilters.SignedSaleLineQuantity(x.Invoice!.InvoiceType, x.Quantity)));

        var warehouses = await context.Warehouses.AsNoTracking().ToDictionaryAsync(w => w.Id, w => w.Name);
        var products = await context.Products.AsNoTracking()
            .Include(p => p.Category)
            .ToDictionaryAsync(p => p.Id);

        var replenishmentProductIds = stocks.Select(s => s.ProductId)
            .Concat(soldByKey.Keys.Select(k => k.ProductId))
            .Distinct()
            .ToList();
        var purchasesByProduct = await ProductCostHelper.GetPurchaseItemsByProductAsync(context, replenishmentProductIds);

        var rows = new List<InventoryReplenishmentRow>();
        var processedKeys = new HashSet<(int ProductId, int WarehouseId)>();

        foreach (var s in stocks)
        {
            var key = (s.ProductId, s.WarehouseId);
            processedKeys.Add(key);
            soldByKey.TryGetValue(key, out var soldQty);
            var row = BuildReplenishmentRow(
                s.ProductId, s.WarehouseId,
                s.Product?.Name, s.Warehouse?.Name, s.Product?.Category?.Name,
                s.Quantity, soldQty, minStock, s.OpeningQuantity, s.UnitCost, filter,
                purchasesByProduct.GetValueOrDefault(s.ProductId) ?? []);
            if (row is not null)
                rows.Add(row);
        }

        foreach (var sale in soldByKey)
        {
            if (processedKeys.Contains(sale.Key))
                continue;

            products.TryGetValue(sale.Key.ProductId, out var product);
            warehouses.TryGetValue(sale.Key.WarehouseId, out var warehouseName);
            var row = BuildReplenishmentRow(
                sale.Key.ProductId, sale.Key.WarehouseId,
                product?.Name, warehouseName, product?.Category?.Name,
                0, sale.Value, minStock, 0, 0, filter,
                purchasesByProduct.GetValueOrDefault(sale.Key.ProductId) ?? []);
            if (row is not null)
                rows.Add(row);
        }

        var needs = rows.Where(r => r.Status != InventoryReplenishmentStatus.Sufficient).ToList();
        var sufficientCount = rows.Count - needs.Count;

        return new InventoryReplenishmentReportResult
        {
            TotalProducts = rows.Count,
            TotalCurrentQuantity = rows.Sum(r => r.CurrentQuantity),
            TotalSoldQuantity = rows.Sum(r => r.QuantitySold),
            TotalSuggestedOrderQuantity = rows.Sum(r => r.SuggestedOrderQuantity),
            ItemsNeedingReplenishment = needs.Count,
            TotalStockValue = rows.Sum(r => r.StockValue),
            EstimatedOrderValue = rows.Sum(r => r.EstimatedOrderValue),
            Rows = rows
                .OrderByDescending(r => r.SuggestedOrderQuantity)
                .ThenBy(r => r.CurrentQuantity)
                .ThenBy(r => r.ProductName)
                .ToList(),
            StatusChart =
            [
                new NameAmountPoint { Name = "يحتاج توريد", Amount = needs.Count },
                new NameAmountPoint { Name = "كافٍ", Amount = Math.Max(0, sufficientCount) }
            ],
            ReorderChart = rows
                .Where(r => r.SuggestedOrderQuantity > 0)
                .OrderByDescending(r => r.SuggestedOrderQuantity)
                .Take(10)
                .Select(r => new NameAmountPoint { Name = TruncateChartLabel(r.ProductName), Amount = r.SuggestedOrderQuantity })
                .ToList(),
            StockVsSoldChart = rows
                .OrderByDescending(r => r.QuantitySold)
                .ThenByDescending(r => r.CurrentQuantity)
                .Take(8)
                .ToList()
        };
    }

    public async Task<ExpiryReportResult> GetExpiryReportAsync(
        int? warehouseId = null,
        int? productId = null,
        string? productSearch = null,
        DateTime? expiryFrom = null,
        DateTime? expiryTo = null,
        ExpiryStatusFilter statusFilter = ExpiryStatusFilter.All,
        bool hideZeroQuantity = true,
        int nearExpiryCriticalDays = 30,
        int nearExpiryWarningDays = 90)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var today = DateTime.Today;
        var criticalDays = Math.Max(1, nearExpiryCriticalDays);
        var warningDays = Math.Max(criticalDays, nearExpiryWarningDays);
        var criticalCutoff = today.AddDays(criticalDays);
        var warningCutoff = today.AddDays(warningDays);

        var q = context.ProductBatches.AsNoTracking().AsQueryable();

        if (hideZeroQuantity)
            q = q.Where(b => b.Quantity > 0);

        if (warehouseId.HasValue)
            q = q.Where(b => b.WarehouseId == warehouseId.Value);

        if (productId.HasValue)
            q = q.Where(b => b.ProductId == productId.Value);

        if (!string.IsNullOrWhiteSpace(productSearch))
        {
            var term = productSearch.Trim();
            q = q.Where(b =>
                (b.Product != null && b.Product.Name.Contains(term))
                || (b.Product != null && b.Product.Barcode != null && b.Product.Barcode.Contains(term))
                || (b.Product != null && b.Product.ScientificName != null && b.Product.ScientificName.Contains(term))
                || (b.BatchNumber != null && b.BatchNumber.Contains(term)));
        }

        if (expiryFrom.HasValue)
            q = q.Where(b => b.ExpiryDate != null && b.ExpiryDate >= expiryFrom.Value.Date);

        if (expiryTo.HasValue)
            q = q.Where(b => b.ExpiryDate != null && b.ExpiryDate <= expiryTo.Value.Date);

        q = statusFilter switch
        {
            ExpiryStatusFilter.Expired => q.Where(b => b.ExpiryDate != null && b.ExpiryDate.Value.Date < today),
            ExpiryStatusFilter.Within30Days => q.Where(b =>
                b.ExpiryDate != null && b.ExpiryDate.Value.Date >= today && b.ExpiryDate.Value.Date <= criticalCutoff),
            ExpiryStatusFilter.Within90Days => q.Where(b =>
                b.ExpiryDate != null && b.ExpiryDate.Value.Date >= today && b.ExpiryDate.Value.Date <= warningCutoff),
            ExpiryStatusFilter.Valid => q.Where(b =>
                b.ExpiryDate == null || b.ExpiryDate.Value.Date > warningCutoff),
            _ => q
        };

        var batches = await q
            .OrderBy(b => b.ExpiryDate == null)
            .ThenBy(b => b.ExpiryDate)
            .ThenBy(b => b.Product != null ? b.Product.Name : "")
            .ThenBy(b => b.BatchNumber)
            .Select(b => new
            {
                b.ProductId,
                ProductName = b.Product != null ? b.Product.Name : null,
                ProductBarcode = b.Product != null ? b.Product.Barcode : null,
                WarehouseName = b.Warehouse != null ? b.Warehouse.Name : null,
                b.BatchNumber,
                b.ExpiryDate,
                b.Quantity
            })
            .ToListAsync();

        var rows = new List<ExpiryReportRow>(batches.Count);
        foreach (var batch in batches)
        {
            var status = ResolveExpiryStatus(batch.ExpiryDate, today, criticalCutoff, warningCutoff);
            int? daysRemaining = batch.ExpiryDate.HasValue
                ? (batch.ExpiryDate.Value.Date - today).Days
                : null;

            rows.Add(new ExpiryReportRow
            {
                ProductId = batch.ProductId,
                ProductName = batch.ProductName ?? "—",
                ProductBarcode = batch.ProductBarcode,
                WarehouseName = batch.WarehouseName ?? "—",
                BatchNumber = batch.BatchNumber,
                ExpiryDate = batch.ExpiryDate,
                Quantity = batch.Quantity,
                DaysRemaining = daysRemaining,
                Status = status
            });
        }

        var expired = rows.Where(r => r.Status == ExpiryBatchStatus.Expired).ToList();
        var critical = rows.Where(r => r.Status == ExpiryBatchStatus.Critical).ToList();
        var warning = rows.Where(r => r.Status == ExpiryBatchStatus.Warning).ToList();

        return new ExpiryReportResult
        {
            ExpiredCount = expired.Count,
            CriticalCount = critical.Count,
            WarningCount = warning.Count,
            AffectedQuantity = expired.Sum(r => r.Quantity)
                               + critical.Sum(r => r.Quantity)
                               + warning.Sum(r => r.Quantity),
            Rows = rows
        };
    }

    private static ExpiryBatchStatus ResolveExpiryStatus(
        DateTime? expiryDate,
        DateTime today,
        DateTime criticalCutoff,
        DateTime warningCutoff)
    {
        if (!expiryDate.HasValue)
            return ExpiryBatchStatus.NoExpiry;

        var date = expiryDate.Value.Date;
        if (date < today)
            return ExpiryBatchStatus.Expired;
        if (date <= criticalCutoff)
            return ExpiryBatchStatus.Critical;
        if (date <= warningCutoff)
            return ExpiryBatchStatus.Warning;
        return ExpiryBatchStatus.Valid;
    }

    private static InventoryReplenishmentRow? BuildReplenishmentRow(
        int productId,
        int warehouseId,
        string? productName,
        string? warehouseName,
        string? categoryName,
        decimal currentQty,
        decimal soldQty,
        decimal minStock,
        decimal openingQty,
        decimal unitCost,
        InventoryReplenishmentFilter filter,
        IReadOnlyList<InvoiceItem> purchaseItems)
    {
        var targetStock = minStock + soldQty;
        var suggested = Math.Max(0, targetStock - currentQty);
        var status = currentQty <= 0
            ? InventoryReplenishmentStatus.Critical
            : suggested > 0
                ? InventoryReplenishmentStatus.NeedsReorder
                : InventoryReplenishmentStatus.Sufficient;

        if (filter == InventoryReplenishmentFilter.NeedsReplenishmentOnly
            && status == InventoryReplenishmentStatus.Sufficient)
            return null;

        var avgCost = ProductCostHelper.ComputeAverageUnitCost(purchaseItems, openingQty, unitCost);

        return new InventoryReplenishmentRow
        {
            ProductId = productId,
            ProductName = productName ?? "—",
            WarehouseName = warehouseName ?? "—",
            CategoryName = categoryName ?? "—",
            CurrentQuantity = currentQty,
            QuantitySold = soldQty,
            MinimumStock = minStock,
            SuggestedOrderQuantity = suggested,
            AverageCost = Math.Round(avgCost, 0),
            StockValue = Math.Round(currentQty * avgCost, 0),
            EstimatedOrderValue = Math.Round(suggested * avgCost, 0),
            Status = status
        };
    }

    public async Task<MinimumQuantityReportResult> GetMinimumQuantityReportAsync(
        int? warehouseId,
        int? categoryId,
        MinimumQuantityFilter filter = MinimumQuantityFilter.All,
        string? search = null)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        var query = context.WarehouseStocks.AsNoTracking()
            .Include(ws => ws.Product)!.ThenInclude(p => p!.Category)
            .Include(ws => ws.Warehouse)
            .Where(ws => ws.MinQuantity > 0);

        if (warehouseId.HasValue)
            query = query.Where(ws => ws.WarehouseId == warehouseId.Value);
        if (categoryId.HasValue)
            query = query.Where(ws => ws.Product!.CategoryId == categoryId.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(ws =>
                ws.Product!.Name.Contains(term) ||
                (ws.Product.Barcode != null && ws.Product.Barcode.Contains(term)) ||
                (ws.Product.Category != null && ws.Product.Category.Name.Contains(term)) ||
                (ws.Warehouse != null && ws.Warehouse.Name.Contains(term)));
        }

        var stocks = await query.ToListAsync();
        var rows = new List<MinimumQuantityRow>();

        foreach (var s in stocks)
        {
            var difference = s.Quantity - s.MinQuantity;
            var status = difference < 0
                ? MinimumQuantityStatus.BelowMinimum
                : difference == 0
                    ? MinimumQuantityStatus.AtMinimum
                    : MinimumQuantityStatus.AboveMinimum;

            if (filter == MinimumQuantityFilter.BelowMinimum && status != MinimumQuantityStatus.BelowMinimum)
                continue;
            if (filter == MinimumQuantityFilter.AtMinimum && status != MinimumQuantityStatus.AtMinimum)
                continue;
            if (filter == MinimumQuantityFilter.AboveMinimum && status != MinimumQuantityStatus.AboveMinimum)
                continue;

            rows.Add(new MinimumQuantityRow
            {
                ProductId = s.ProductId,
                ProductName = s.Product?.Name ?? "—",
                Barcode = s.Product?.Barcode,
                Description = s.Product?.Description,
                CategoryId = s.Product?.CategoryId ?? 0,
                CategoryName = s.Product?.Category?.Name ?? "—",
                WarehouseId = s.WarehouseId,
                WarehouseName = s.Warehouse?.Name ?? "—",
                CurrentQuantity = s.Quantity,
                MinQuantity = s.MinQuantity,
                Status = status
            });
        }

        rows = rows
            .OrderBy(r => r.Status == MinimumQuantityStatus.BelowMinimum ? 0 : r.Status == MinimumQuantityStatus.AtMinimum ? 1 : 2)
            .ThenBy(r => r.Difference)
            .ThenBy(r => r.ProductName)
            .ThenBy(r => r.WarehouseName)
            .ToList();

        var below = rows.Where(r => r.Status == MinimumQuantityStatus.BelowMinimum).ToList();
        return new MinimumQuantityReportResult
        {
            TotalItems = rows.Count,
            BelowMinimumCount = below.Count,
            AtMinimumCount = rows.Count(r => r.Status == MinimumQuantityStatus.AtMinimum),
            AboveMinimumCount = rows.Count(r => r.Status == MinimumQuantityStatus.AboveMinimum),
            TotalShortage = below.Sum(r => Math.Abs(r.Difference)),
            Rows = rows
        };
    }

    private static string TruncateChartLabel(string name) =>
        name.Length <= 18 ? name : string.Concat(name.AsSpan(0, 15), "...");

    private static decimal PercentChange(decimal previous, decimal current) =>
        previous == 0 ? (current == 0 ? 0 : 100) : Math.Round((current - previous) / previous * 100, 1);
}
