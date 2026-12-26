using AlMuhasib.Core;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Infrastructure.Data;
using AlMuhasib.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Qaid.Widgets.Catalog;
using Qaid.Widgets.Models;
using Qaid.Widgets.Permissions;

namespace Qaid.Widgets.Data;

public sealed class WidgetDataService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;
    private readonly IReportService _reports;
    private readonly Dictionary<string, (DateTime At, WidgetSnapshot Snapshot)> _memory = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public WidgetDataService(IDbContextFactory<AppDbContext> contextFactory, IReportService reports)
    {
        _contextFactory = contextFactory;
        _reports = reports;
    }

    public async Task<WidgetSnapshot> GetAsync(
        string widgetId,
        WidgetPermissionGate permissions,
        bool forceRefresh = false,
        CancellationToken ct = default)
    {
        var def = WidgetCatalog.Find(widgetId);
        if (def is null)
        {
            return Error(widgetId, "ودجت غير معروفة");
        }

        if (!permissions.CanAccess(def))
        {
            return new WidgetSnapshot
            {
                WidgetId = widgetId,
                Title = def.Title,
                PrimaryText = "غير مصرح",
                SecondaryText = "ليست لديك صلاحية عرض هذه البيانات",
                AccessDenied = true,
                TargetScreen = def.TargetScreen
            };
        }

        if (def.Kind == WidgetKind.Shortcuts)
        {
            return new WidgetSnapshot
            {
                WidgetId = widgetId,
                Title = def.Title,
                PrimaryText = def.Title,
                SecondaryText = def.Description,
                TargetScreen = def.TargetScreen,
                UpdatedAt = DateTime.Now
            };
        }

        if (!forceRefresh && _memory.TryGetValue(widgetId, out var cached) && DateTime.Now - cached.At < TimeSpan.FromSeconds(20))
            return cached.Snapshot;

        await _gate.WaitAsync(ct);
        try
        {
            if (!forceRefresh && _memory.TryGetValue(widgetId, out cached) && DateTime.Now - cached.At < TimeSpan.FromSeconds(20))
                return cached.Snapshot;

            var snapshot = await QueryAsync(def, ct);
            _memory[widgetId] = (DateTime.Now, snapshot);
            return snapshot;
        }
        catch (Exception ex)
        {
            return Error(widgetId, "تعذر الاتصال بقاعدة البيانات", ex.Message, def.Title, def.TargetScreen);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<WidgetSnapshot> QueryAsync(WidgetDefinition def, CancellationToken ct)
    {
        var today = DateTime.Today;
        var tomorrow = today.AddDays(1);
        var yesterday = today.AddDays(-1);

        return def.Id switch
        {
            WidgetIds.TodaySales => await TodaySalesAsync(def, today, tomorrow, yesterday, ct),
            WidgetIds.TodayNetProfit => await TodayProfitAsync(def, today, ct),
            WidgetIds.Receivables => await ReceivablesAsync(def, ct),
            WidgetIds.CashBoxes => await CashBoxesAsync(def, ct),
            WidgetIds.SalesInvoiceCount => await InvoiceCountAsync(def, sales: true, today, tomorrow, yesterday, ct),
            WidgetIds.PurchaseInvoiceCount => await InvoiceCountAsync(def, sales: false, today, tomorrow, yesterday, ct),
            WidgetIds.TodayCollections => await TodayCollectionsAsync(def, today, ct),
            WidgetIds.OtherIncome => await DailyAmountAsync(def, today, tomorrow, yesterday, otherIncome: true, ct),
            WidgetIds.DailyExpenses => await DailyAmountAsync(def, today, tomorrow, yesterday, otherIncome: false, ct),
            WidgetIds.ProfitLossSummary => await ProfitLossAsync(def, today, ct),
            WidgetIds.ProductCount => await ProductCountAsync(def, ct),
            WidgetIds.LowStock => await LowStockAsync(def, nearOut: false, ct),
            WidgetIds.NearOutOfStock => await LowStockAsync(def, nearOut: true, ct),
            WidgetIds.LastStockMovements => await LastMovementsAsync(def, ct),
            WidgetIds.InventoryValue => await InventoryValueAsync(def, ct),
            WidgetIds.CustomerDebts => await CustomerDebtsAsync(def, ct),
            WidgetIds.SupplierPayables => await SupplierPayablesAsync(def, ct),
            WidgetIds.TopCustomers => await TopCustomersAsync(def, today, ct),
            WidgetIds.LastCollections => await LastCollectionsAsync(def, ct),
            WidgetIds.DueFollowUps => await DueFollowUpsAsync(def, ct),
            _ => Error(def.Id, "لا يوجد مصدر بيانات", title: def.Title)
        };
    }

    private async Task<WidgetSnapshot> TodaySalesAsync(WidgetDefinition def, DateTime today, DateTime tomorrow, DateTime yesterday, CancellationToken ct)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var todaySales = await SumSalesAsync(db, today, tomorrow);
        var yesterdaySales = await SumSalesAsync(db, yesterday, today);
        var spark = await DailySalesSparkAsync(db, today, 7);
        var pct = WidgetFormat.PercentChange(todaySales, yesterdaySales);
        return Ok(def, WidgetFormat.Money(todaySales), "مبيعات اليوم بعد خصم المرتجعات", WidgetFormat.ComparisonLabel(pct), pct, spark);
    }

    private async Task<WidgetSnapshot> TodayProfitAsync(WidgetDefinition def, DateTime today, CancellationToken ct)
    {
        var report = await _reports.GetProfitAndLossReportAsync(today, today);
        var spark = report.MonthlyChart.Select(p => (double)p.Amount).TakeLast(7).ToList();
        return Ok(def, WidgetFormat.Money(report.NetProfit), $"تشغيلي: {WidgetFormat.Money(report.OperatingProfit)}", "حسب قائمة الدخل", null, spark);
    }

    private async Task<WidgetSnapshot> ReceivablesAsync(WidgetDefinition def, CancellationToken ct)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var customer = await ComputeCustomerCreditAsync(db);
        var installments = await db.Installments
            .Where(i => i.Status != InstallmentStatus.Paid && i.InstallmentPlan!.Invoice!.Currency == AccountingCurrency.IQD)
            .SumAsync(i => (decimal?)i.RemainingAmount, ct) ?? 0;
        var total = customer + installments;
        return Ok(def, WidgetFormat.Money(total), $"آجل {WidgetFormat.Money(customer)} · أقساط {WidgetFormat.Money(installments)}", "المستحقات الحالية");
    }

    private async Task<WidgetSnapshot> CashBoxesAsync(WidgetDefinition def, CancellationToken ct)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var boxes = await db.CashBoxes.AsNoTracking()
            .Where(c => c.Currency == AccountingCurrency.IQD)
            .Select(c => new { c.Name, c.Balance })
            .ToListAsync(ct);
        var total = boxes.Sum(b => b.Balance);
        var snap = Ok(def, WidgetFormat.Money(total), $"{boxes.Count} صندوق", "أرصدة القاصات الحالية");
        snap.Items = boxes.OrderByDescending(b => b.Balance).Take(6)
            .Select(b => new WidgetListItem { Title = b.Name, Value = WidgetFormat.Money(b.Balance) })
            .ToList();
        return snap;
    }

    private async Task<WidgetSnapshot> InvoiceCountAsync(WidgetDefinition def, bool sales, DateTime today, DateTime tomorrow, DateTime yesterday, CancellationToken ct)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var todayCount = await CountInvoicesAsync(db, sales, today, tomorrow);
        var yesterdayCount = await CountInvoicesAsync(db, sales, yesterday, today);
        var pct = WidgetFormat.PercentChange(todayCount, yesterdayCount);
        return Ok(def, WidgetFormat.Integer(todayCount), sales ? "فواتير مبيعات اليوم" : "فواتير مشتريات اليوم", WidgetFormat.ComparisonLabel(pct), pct);
    }

    private async Task<WidgetSnapshot> TodayCollectionsAsync(WidgetDefinition def, DateTime today, CancellationToken ct)
    {
        var report = await _reports.GetCustomerCollectionsReportAsync(today, today, null, null);
        return Ok(def, WidgetFormat.Money(report.TotalCollected),
            $"سندات {WidgetFormat.Money(report.VoucherCollections)} · أقساط {WidgetFormat.Money(report.InstallmentCollections)}",
            "تحصيل اليوم");
    }

    private async Task<WidgetSnapshot> DailyAmountAsync(WidgetDefinition def, DateTime today, DateTime tomorrow, DateTime yesterday, bool otherIncome, CancellationToken ct)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        decimal todayAmount;
        decimal yesterdayAmount;
        if (otherIncome)
        {
            todayAmount = await db.OtherIncomes.Where(i => i.Currency == AccountingCurrency.IQD && i.Date >= today && i.Date < tomorrow).SumAsync(i => (decimal?)i.Amount, ct) ?? 0;
            yesterdayAmount = await db.OtherIncomes.Where(i => i.Currency == AccountingCurrency.IQD && i.Date >= yesterday && i.Date < today).SumAsync(i => (decimal?)i.Amount, ct) ?? 0;
        }
        else
        {
            todayAmount = await db.Expenses.Where(i => i.Currency == AccountingCurrency.IQD && i.Date >= today && i.Date < tomorrow).SumAsync(i => (decimal?)i.Amount, ct) ?? 0;
            yesterdayAmount = await db.Expenses.Where(i => i.Currency == AccountingCurrency.IQD && i.Date >= yesterday && i.Date < today).SumAsync(i => (decimal?)i.Amount, ct) ?? 0;
        }

        var pct = WidgetFormat.PercentChange(todayAmount, yesterdayAmount);
        var snap = Ok(def, WidgetFormat.Money(todayAmount), otherIncome ? "إيرادات أخرى اليوم" : "مصروفات اليوم", WidgetFormat.ComparisonLabel(pct), pct);
        snap.ComparisonPositiveIsGood = otherIncome;
        return snap;
    }

    private async Task<WidgetSnapshot> ProfitLossAsync(WidgetDefinition def, DateTime today, CancellationToken ct)
    {
        var report = await _reports.GetProfitAndLossReportAsync(today, today);
        var snap = Ok(def, WidgetFormat.Money(report.NetProfit), "صافي ربح اليوم", "قائمة الدخل");
        snap.Items =
        [
            new() { Title = "المبيعات", Value = WidgetFormat.Money(report.TotalSales) },
            new() { Title = "تكلفة البضاعة", Value = WidgetFormat.Money(report.CostOfGoodsSold) },
            new() { Title = "مجمل الربح", Value = WidgetFormat.Money(report.GrossProfit) },
            new() { Title = "إيرادات أخرى", Value = WidgetFormat.Money(report.OtherIncome) },
            new() { Title = "المصروفات", Value = WidgetFormat.Money(report.TotalExpenses) },
            new() { Title = "صافي الربح", Value = WidgetFormat.Money(report.NetProfit) }
        ];
        return snap;
    }

    private async Task<WidgetSnapshot> ProductCountAsync(WidgetDefinition def, CancellationToken ct)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var count = await db.WarehouseStocks.AsNoTracking().Select(s => s.ProductId).Distinct().CountAsync(ct);
        var qty = await db.WarehouseStocks.AsNoTracking().SumAsync(s => (decimal?)s.Quantity, ct) ?? 0;
        return Ok(def, WidgetFormat.Integer(count), $"إجمالي الكميات {WidgetFormat.Number(qty)}", "أصناف لها سجل مخزون");
    }

    private async Task<WidgetSnapshot> LowStockAsync(WidgetDefinition def, bool nearOut, CancellationToken ct)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var query = db.WarehouseStocks.AsNoTracking().Include(s => s.Product).AsQueryable();
        query = nearOut
            ? query.Where(s => s.Quantity > 0 && s.Quantity <= 5 && (s.MinQuantity <= 0 || s.Quantity > s.MinQuantity))
            : query.Where(s => s.MinQuantity > 0 && s.Quantity <= s.MinQuantity);

        var rows = await query
            .OrderBy(s => s.Quantity)
            .Take(8)
            .Select(s => new { Name = s.Product!.Name, s.Quantity, s.MinQuantity })
            .ToListAsync(ct);
        var count = await query.CountAsync(ct);
        var snap = Ok(def, WidgetFormat.Integer(count), nearOut ? "أصناف قريبة من النفاد" : "أصناف عند حد التنبيه", "حسب رصيد المخزن");
        snap.Items = rows.Select(r => new WidgetListItem
        {
            Title = r.Name,
            Subtitle = nearOut ? "كمية منخفضة" : $"الحد {WidgetFormat.Number(r.MinQuantity)}",
            Value = WidgetFormat.Number(r.Quantity)
        }).ToList();
        return snap;
    }

    private async Task<WidgetSnapshot> LastMovementsAsync(WidgetDefinition def, CancellationToken ct)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var invoiceMoves = await (
            from ii in db.InvoiceItems.AsNoTracking()
            join inv in db.Invoices.AsNoTracking() on ii.InvoiceId equals inv.Id
            where ii.ProductId != null &&
                  (inv.InvoiceType == InvoiceType.Purchase
                   || inv.InvoiceType == InvoiceType.PurchaseReturn
                   || inv.InvoiceType == InvoiceType.Sale
                   || inv.InvoiceType == InvoiceType.Installment
                   || inv.InvoiceType == InvoiceType.SaleReturn
                   || inv.InvoiceType == InvoiceType.Damage)
            orderby inv.Date descending, inv.Id descending
            select new { inv.Date, inv.InvoiceType, Name = ii.ItemName, ii.Quantity }
        ).Take(8).ToListAsync(ct);

        var transfers = await db.WarehouseTransfers.AsNoTracking()
            .OrderByDescending(t => t.Date)
            .Take(4)
            .Select(t => new { t.Date, t.TransferNumber })
            .ToListAsync(ct);

        var items = invoiceMoves.Select(m => new WidgetListItem
        {
            Title = string.IsNullOrWhiteSpace(m.Name) ? "صنف" : m.Name,
            Subtitle = MovementLabel(m.InvoiceType) + " · " + m.Date.ToString("MM/dd HH:mm"),
            Value = WidgetFormat.Number(m.Quantity)
        }).ToList();

        items.AddRange(transfers.Select(t => new WidgetListItem
        {
            Title = "تحويل مخزني",
            Subtitle = t.TransferNumber + " · " + t.Date.ToString("MM/dd"),
            Value = "نقل"
        }));

        var snap = Ok(def, items.Count.ToString(), "آخر الحركات", "فواتير وتحويلات");
        snap.Items = items.Take(8).ToList();
        return snap;
    }

    private async Task<WidgetSnapshot> InventoryValueAsync(WidgetDefinition def, CancellationToken ct)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var stockValues = await db.WarehouseStocks
            .GroupBy(ws => ws.ProductId)
            .Select(g => new { TotalQty = g.Sum(ws => ws.Quantity), ProductId = g.Key })
            .ToListAsync(ct);

        decimal total = 0;
        if (stockValues.Count > 0)
        {
            var productIds = stockValues.Select(s => s.ProductId).ToList();
            var allStocks = await db.WarehouseStocks.Where(ws => productIds.Contains(ws.ProductId)).ToListAsync(ct);
            var purchases = await ProductCostHelper.GetPurchaseItemsByProductAsync(db, productIds);
            foreach (var s in stockValues)
            {
                var avg = ProductCostHelper.ComputeAverageUnitCostForProduct(
                    purchases.GetValueOrDefault(s.ProductId) ?? [],
                    allStocks,
                    s.ProductId);
                total += Math.Round(s.TotalQty * avg, 0, MidpointRounding.AwayFromZero);
            }
        }

        return Ok(def, WidgetFormat.Money(total), "قيمة المخزون الحالية", "نفس معادلة لوحة التحكم");
    }

    private async Task<WidgetSnapshot> CustomerDebtsAsync(WidgetDefinition def, CancellationToken ct)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var total = await ComputeCustomerCreditAsync(db);
        return Ok(def, WidgetFormat.Money(total), "ديون العملاء الآجلة", "مطابق للوحة التحكم");
    }

    private async Task<WidgetSnapshot> SupplierPayablesAsync(WidgetDefinition def, CancellationToken ct)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var remaining = await db.Invoices
            .Where(i => i.InvoiceType == InvoiceType.Purchase && i.PaymentMethod == PaymentMethod.Credit && !i.IsCreditPaid && i.Currency == AccountingCurrency.IQD)
            .SumAsync(i => (decimal?)i.RemainingAmount, ct) ?? 0;
        var returns = await db.Invoices
            .Where(i => i.InvoiceType == InvoiceType.PurchaseReturn && i.PaymentMethod == PaymentMethod.Credit && i.Currency == AccountingCurrency.IQD && i.RemainingAmount > 0)
            .SumAsync(i => (decimal?)i.RemainingAmount, ct) ?? 0;
        var vouchers = await db.Vouchers.AsNoTracking()
            .Where(v => v.VoucherType == VoucherType.Payment && v.SupplierId != null)
            .Select(v => new { v.VoucherType, v.Currency, v.Amount, v.Notes, v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount, v.CustomerId, v.EmployeeId, v.InvoiceId })
            .ToListAsync(ct);
        var unapplied = vouchers.Select(v => VoucherSettlementMath.DescribeForReport(
                new VoucherBalanceInput(v.VoucherType, v.Currency, v.Amount, v.Notes, v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount, v.CustomerId != null, true, v.EmployeeId != null),
                v.InvoiceId.HasValue))
            .Where(e => e.Currency == AccountingCurrency.IQD)
            .Sum(e => e.UnappliedCredit);
        var total = Math.Max(0, remaining - unapplied - returns);
        return Ok(def, WidgetFormat.Money(total), "مستحقات الموردين", "مطابق للوحة التحكم");
    }

    private async Task<WidgetSnapshot> TopCustomersAsync(WidgetDefinition def, DateTime today, CancellationToken ct)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var from = today.AddDays(-29);
        var tomorrow = today.AddDays(1);
        var rows = await InvoiceFilters.ForProfitAndSalesTotals(db.Invoices, db.InstallmentPlans)
            .Where(i => i.CustomerId != null && i.Date >= from && i.Date < tomorrow)
            .GroupBy(i => new { i.CustomerId, Name = i.Customer!.Name })
            .Select(g => new
            {
                g.Key.Name,
                Amount = g.Sum(i => i.InvoiceType == InvoiceType.SaleReturn ? -i.NetAmount : i.NetAmount)
            })
            .OrderByDescending(x => x.Amount)
            .Take(5)
            .ToListAsync(ct);

        var snap = Ok(def, rows.Count == 0 ? "—" : rows[0].Name, "أعلى مبيعات آخر 30 يوماً", "عملاء");
        snap.Items = rows.Select(r => new WidgetListItem { Title = r.Name, Value = WidgetFormat.Money(r.Amount) }).ToList();
        return snap;
    }

    private async Task<WidgetSnapshot> LastCollectionsAsync(WidgetDefinition def, CancellationToken ct)
    {
        var report = await _reports.GetCustomerCollectionsReportAsync(DateTime.Today.AddDays(-30), DateTime.Today, null, null);
        var rows = report.Rows.OrderByDescending(r => r.Date).Take(6).ToList();
        var snap = Ok(def, rows.Count == 0 ? "—" : WidgetFormat.Money(rows[0].Amount), "آخر عمليات التحصيل", "آخر 30 يوماً");
        snap.Items = rows.Select(r => new WidgetListItem
        {
            Title = r.CustomerName,
            Subtitle = r.SourceType + " · " + r.Date.ToString("MM/dd"),
            Value = WidgetFormat.Money(r.Amount)
        }).ToList();
        return snap;
    }

    private async Task<WidgetSnapshot> DueFollowUpsAsync(WidgetDefinition def, CancellationToken ct)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var now = DateTime.Now;
        var query = db.CustomerFollowUps.AsNoTracking()
            .Where(f => (f.Status == CustomerFollowUpStatus.Open || f.Status == CustomerFollowUpStatus.Postponed)
                        && f.ReminderAt != null && f.ReminderAt <= now);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderBy(f => f.ReminderAt).Take(6)
            .Select(f => new { Name = f.Customer!.Name, f.ReminderAt, f.Body })
            .ToListAsync(ct);
        var snap = Ok(def, WidgetFormat.Integer(count), "متابعات مستحقة", "مفتوحة أو مؤجلة");
        snap.Items = rows.Select(r => new WidgetListItem
        {
            Title = r.Name,
            Subtitle = r.ReminderAt?.ToString("MM/dd HH:mm") ?? "",
            Value = string.IsNullOrWhiteSpace(r.Body) ? "متابعة" : (r.Body.Length > 24 ? r.Body[..24] : r.Body)
        }).ToList();
        return snap;
    }

    private static async Task<decimal> SumSalesAsync(AppDbContext db, DateTime from, DateTime to) =>
        await InvoiceSignedSums.SumSignedNetAsync(
            InvoiceFilters.ForProfitAndSalesTotals(db.Invoices, db.InstallmentPlans)
                .Where(i => i.Date >= from && i.Date < to));

    private static async Task<int> CountInvoicesAsync(AppDbContext db, bool sales, DateTime from, DateTime to)
    {
        var q = sales
            ? InvoiceFilters.ForProfitAndSalesTotals(db.Invoices, db.InstallmentPlans)
            : InvoiceFilters.ForPurchasesTotals(db.Invoices);
        return await q.Where(i => i.Date >= from && i.Date < to).CountAsync();
    }

    private static async Task<List<double>> DailySalesSparkAsync(AppDbContext db, DateTime today, int days)
    {
        var from = today.AddDays(1 - days);
        var tomorrow = today.AddDays(1);
        var raw = await InvoiceFilters.ForProfitAndSalesTotals(db.Invoices, db.InstallmentPlans)
            .Where(i => i.Date >= from && i.Date < tomorrow)
            .Select(i => new { i.Date, i.InvoiceType, i.NetAmount })
            .ToListAsync();
        var points = new List<double>();
        for (var d = 0; d < days; d++)
        {
            var day = from.AddDays(d);
            var amount = raw.Where(x => x.Date.Date == day)
                .Sum(x => x.InvoiceType == InvoiceType.SaleReturn ? -x.NetAmount : x.NetAmount);
            points.Add((double)amount);
        }
        return points;
    }

    private static async Task<decimal> ComputeCustomerCreditAsync(AppDbContext db)
    {
        var creditRemaining = await db.Invoices
            .Where(i => (i.InvoiceType == InvoiceType.Sale || i.InvoiceType == InvoiceType.Installment) &&
                        i.PaymentMethod == PaymentMethod.Credit && !i.IsCreditPaid &&
                        i.Currency == AccountingCurrency.IQD)
            .SumAsync(i => (decimal?)i.RemainingAmount) ?? 0;
        var returnCreditNotes = await db.Invoices
            .Where(i => i.InvoiceType == InvoiceType.SaleReturn &&
                        i.PaymentMethod == PaymentMethod.Credit &&
                        i.Currency == AccountingCurrency.IQD &&
                        i.RemainingAmount > 0)
            .SumAsync(i => (decimal?)i.RemainingAmount) ?? 0;
        var vouchers = await db.Vouchers.AsNoTracking()
            .Where(v => v.CustomerId != null &&
                        (v.VoucherType == VoucherType.Receipt || v.VoucherType == VoucherType.DebtReceipt ||
                         v.VoucherType == VoucherType.Payment))
            .Select(v => new { v.VoucherType, v.Currency, v.Amount, v.Notes, v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount, v.SupplierId, v.EmployeeId, v.InvoiceId, v.InstallmentId })
            .ToListAsync();
        var effects = vouchers.Select(v => (
            v.VoucherType,
            Effect: VoucherSettlementMath.DescribeForReport(
                new VoucherBalanceInput(v.VoucherType, v.Currency, v.Amount, v.Notes, v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount, true, v.SupplierId != null, v.EmployeeId != null),
                v.InvoiceId.HasValue || v.InstallmentId.HasValue))).ToList();
        var unappliedDebt = effects.Where(x => x.VoucherType == VoucherType.DebtReceipt && x.Effect.Currency == AccountingCurrency.IQD).Sum(x => x.Effect.UnappliedCredit);
        var unappliedReceipts = effects.Where(x => x.VoucherType == VoucherType.Receipt && x.Effect.Currency == AccountingCurrency.IQD).Sum(x => x.Effect.UnappliedCredit);
        var customerPaymentDebits = effects.Where(x => x.Effect.Currency == AccountingCurrency.IQD).Sum(x => x.Effect.CustomerDebit);
        return Math.Max(0, creditRemaining + customerPaymentDebits - unappliedDebt - unappliedReceipts - returnCreditNotes);
    }

    private static string MovementLabel(InvoiceType type) => type switch
    {
        InvoiceType.Purchase => "شراء",
        InvoiceType.PurchaseReturn => "مرتجع شراء",
        InvoiceType.Sale => "بيع",
        InvoiceType.Installment => "أقساط",
        InvoiceType.SaleReturn => "مرتجع بيع",
        InvoiceType.Damage => "تلف",
        _ => type.ToString()
    };

    private static WidgetSnapshot Ok(
        WidgetDefinition def, string primary, string secondary, string comparison,
        decimal? pct = null, List<double>? spark = null) => new()
    {
        WidgetId = def.Id,
        Title = def.Title,
        PrimaryText = primary,
        SecondaryText = secondary,
        ComparisonText = comparison,
        ComparisonPercent = pct,
        Sparkline = spark ?? [],
        TargetScreen = def.TargetScreen,
        UpdatedAt = DateTime.Now
    };

    private static WidgetSnapshot Error(string id, string message, string? detail = null, string? title = null, string? target = null) => new()
    {
        WidgetId = id,
        Title = title ?? id,
        PrimaryText = "—",
        SecondaryText = message,
        HasError = true,
        ErrorMessage = detail ?? message,
        TargetScreen = target,
        UpdatedAt = DateTime.Now
    };
}
