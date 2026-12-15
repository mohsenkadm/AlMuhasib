using AlMuhasib.Core;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Infrastructure.Services;

public class InvoiceService : IInvoiceService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;
    private readonly ICurrentUserService _currentUserService;
    private readonly LoyaltyService _loyaltyService;
    private readonly IAccountingPeriodLockService _periodLockService;
    private readonly IBranchContext _branchContext;
    private readonly IFeatureFlagService? _featureFlags;

    public InvoiceService(
        IDbContextFactory<AppDbContext> contextFactory,
        ICurrentUserService currentUserService,
        LoyaltyService loyaltyService,
        IAccountingPeriodLockService periodLockService,
        IBranchContext branchContext,
        IFeatureFlagService? featureFlags = null)
    {
        _contextFactory = contextFactory;
        _currentUserService = currentUserService;
        _loyaltyService = loyaltyService;
        _periodLockService = periodLockService;
        _branchContext = branchContext;
        _featureFlags = featureFlags;
    }

    private bool AllowNegativeStockSales => _featureFlags?.AllowNegativeStockSales == true;

    /// <summary>أنواع تنقص المخزن ويُسمح لها بالسالب عند تفعيل الميزة.</summary>
    private static bool IsNegativeStockEligibleDecrease(InvoiceType type)
        => type is InvoiceType.Sale or InvoiceType.Installment;

    public async Task<Invoice> CreateInvoiceAsync(
        Invoice invoice,
        IEnumerable<InvoiceItem> items,
        bool skipStockUpdate = false,
        int loyaltyRedeemPoints = 0,
        bool applyLoyalty = false,
        bool preserveProvidedNumber = false)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        try
        {
            await _periodLockService.EnsureDateAllowedAsync(invoice.Date);

            var username = _currentUserService.Username;
            var writeBranchId = _branchContext.RequireWriteBranchId();
            invoice.BranchId = writeBranchId;
            invoice.CreatedBy = username;
            invoice.CreatedAt = DateTime.UtcNow;

            (invoice.Currency, invoice.FxRate) = await MultiCurrencyFeatureGate.ApplyForWriteAsync(
                context, invoice.Currency, invoice.FxRate, "فاتورة");

            // Branch-scoped FK integrity (query filter already scopes sets to write branch).
            if (!await context.Warehouses.AnyAsync(w => w.Id == invoice.WarehouseId))
                throw new InvalidOperationException("المخزن غير موجود في الفرع الحالي");
            if (invoice.CustomerId is > 0
                && !await context.Customers.AnyAsync(c => c.Id == invoice.CustomerId.Value))
                throw new InvalidOperationException("العميل غير موجود في الفرع الحالي");
            if (invoice.SupplierId is > 0
                && !await context.Suppliers.AnyAsync(s => s.Id == invoice.SupplierId.Value))
                throw new InvalidOperationException("المورد غير موجود في الفرع الحالي");

            if (invoice.CashBoxId.HasValue)
            {
                var cashBoxCurrency = await context.CashBoxes.AsNoTracking()
                    .Where(c => c.Id == invoice.CashBoxId.Value)
                    .Select(c => (AccountingCurrency?)c.Currency)
                    .FirstOrDefaultAsync();
                if (cashBoxCurrency is null)
                    throw new InvalidOperationException("القاصة غير موجودة");
                AccountingCurrencyRules.EnsureSameCurrency(
                    invoice.Currency, cashBoxCurrency.Value, "الفاتورة", "القاصة");
            }

            var itemsList = items.ToList();
            decimal subtotal = 0m;
            foreach (var item in itemsList)
            {
                item.UnitPrice = AccountingCurrencyHelper.NormalizeAmount(item.UnitPrice, invoice.Currency);
                if (item.DiscountAmount < 0m)
                    item.DiscountAmount = 0m;

                var gross = item.Quantity * item.UnitPrice;
                var maxDiscount = Math.Abs(gross);
                if (item.DiscountAmount > maxDiscount)
                    item.DiscountAmount = maxDiscount;
                item.DiscountAmount = AccountingCurrencyHelper.NormalizeAmount(
                    item.DiscountAmount, invoice.Currency);

                item.TotalPrice = AccountingCurrencyHelper.NormalizeAmount(
                    ProductDiscountHelper.CalculateLineTotal(
                        item.Quantity, item.UnitPrice, item.DiscountAmount),
                    invoice.Currency);
                item.CreatedBy = username;
                item.CreatedAt = DateTime.UtcNow;
                subtotal += item.TotalPrice;
            }

            subtotal = AccountingCurrencyHelper.NormalizeAmount(subtotal, invoice.Currency);
            invoice.TotalAmount = subtotal;
            if (invoice.LoyaltyRedeemDiscountAmount < 0m)
                invoice.LoyaltyRedeemDiscountAmount = 0m;
            if (invoice.DiscountAmount < 0m)
                invoice.DiscountAmount = 0m;
            invoice.DiscountAmount = AccountingCurrencyHelper.NormalizeAmount(
                invoice.DiscountAmount, invoice.Currency);
            invoice.LoyaltyRedeemDiscountAmount = AccountingCurrencyHelper.NormalizeAmount(
                invoice.LoyaltyRedeemDiscountAmount, invoice.Currency);

            // دمج/التحقق من خصم الولاء قبل احتساب الصافي والقاصة
            if (applyLoyalty && (loyaltyRedeemPoints > 0 || invoice.LoyaltyRedeemDiscountAmount > 0m))
            {
                await _loyaltyService.PrepareInvoiceRedeemDiscountAsync(
                    context, invoice, loyaltyRedeemPoints, CancellationToken.None);
                invoice.DiscountAmount = AccountingCurrencyHelper.NormalizeAmount(
                    invoice.DiscountAmount, invoice.Currency);
                invoice.LoyaltyRedeemDiscountAmount = AccountingCurrencyHelper.NormalizeAmount(
                    invoice.LoyaltyRedeemDiscountAmount, invoice.Currency);
            }
            else if (!applyLoyalty)
            {
                invoice.LoyaltyPointsEarned = 0;
                invoice.LoyaltyPointsRedeemed = 0;
                invoice.LoyaltyRedeemDiscountAmount = 0m;
            }

            if (invoice.DiscountAmount > Math.Max(0m, subtotal))
                invoice.DiscountAmount = Math.Max(0m, subtotal);
            if (invoice.TransportFeeAmount < 0m)
                invoice.TransportFeeAmount = 0m;
            if (invoice.PurchaseExpenseAmount < 0m)
                invoice.PurchaseExpenseAmount = 0m;
            if (invoice.InvoiceType is not (InvoiceType.Purchase or InvoiceType.PurchaseReturn))
                invoice.PurchaseExpenseAmount = 0m;
            invoice.TransportFeeAmount = AccountingCurrencyHelper.NormalizeAmount(
                invoice.TransportFeeAmount, invoice.Currency);
            invoice.PurchaseExpenseAmount = AccountingCurrencyHelper.NormalizeAmount(
                invoice.PurchaseExpenseAmount, invoice.Currency);
            decimal netAmount = AccountingCurrencyHelper.NormalizeAmount(
                subtotal - invoice.DiscountAmount, invoice.Currency);

            decimal roundingAmount = CalculateRounding(netAmount, invoice.InvoiceType, invoice.Currency);
            invoice.RoundingAmount = roundingAmount;
            invoice.RoundingType = invoice.InvoiceType is InvoiceType.Purchase or InvoiceType.PurchaseReturn
                ? RoundingType.RoundUp
                : RoundingType.RoundDown;
            invoice.NetAmount = AccountingCurrencyHelper.NormalizeAmount(
                netAmount + roundingAmount + invoice.TransportFeeAmount + invoice.PurchaseExpenseAmount,
                invoice.Currency);

            // Initialize credit payment tracking (supports down-payment on credit)
            if (invoice.PaymentMethod == PaymentMethod.Credit)
            {
                var downPayment = Math.Clamp(invoice.PaidAmount, 0m, invoice.NetAmount);
                invoice.PaidAmount = downPayment;
                invoice.RemainingAmount = invoice.NetAmount - downPayment;
                invoice.IsCreditPaid = invoice.RemainingAmount <= 0;
            }
            else
            {
                invoice.PaidAmount = invoice.NetAmount;
                invoice.RemainingAmount = 0;
                invoice.IsCreditPaid = true;
            }

            // المرتجع يُطبَّق على فواتير الآجل بعد الحفظ (انظر ApplyReturnCreditImpactAsync).
            decimal? returnCashMovement = null;

            if (!preserveProvidedNumber || string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
            {
                // Always assign server-side for new invoices to avoid stale UI numbers
                // colliding after soft-delete renames (…-D{id}).
                invoice.InvoiceNumber = await GenerateInvoiceNumberAsync(context, invoice.InvoiceType);
            }
            else
            {
                // عند الاستبدال (تعديل) يجب الإبقاء على نفس الرقم — لا تُحتسب الفواتير المحذوفة ناعماً.
                var requested = invoice.InvoiceNumber.Trim();
                var taken = await context.Invoices
                    .IgnoreQueryFilters()
                    .AnyAsync(i => i.InvoiceNumber == requested && !i.IsDeleted);
                invoice.InvoiceNumber = taken
                    ? await GenerateInvoiceNumberAsync(context, invoice.InvoiceType)
                    : requested;
            }

            await context.Invoices.AddAsync(invoice);
            await context.SaveChangesAsync();

            if (InvoiceReturnCreditHelper.IsCreditReturnType(invoice.InvoiceType))
            {
                returnCashMovement = await ApplyReturnCreditImpactAsync(context, invoice, username);
                await context.SaveChangesAsync();
            }

            foreach (var item in itemsList)
            {
                item.InvoiceId = invoice.Id;
                await context.InvoiceItems.AddAsync(item);
            }
            await context.SaveChangesAsync();

            if (!skipStockUpdate && invoice.InvoiceType is InvoiceType.Purchase or InvoiceType.PurchaseReturn
                or InvoiceType.Sale or InvoiceType.SaleReturn or InvoiceType.Installment
                or InvoiceType.Damage)
            {
                foreach (var item in itemsList.Where(i => i.ProductId.HasValue))
                {
                    var warehouseId = item.WarehouseId ?? invoice.WarehouseId;
                    var stock = await context.WarehouseStocks
                        .FirstOrDefaultAsync(s =>
                            s.WarehouseId == warehouseId &&
                            s.ProductId == item.ProductId!.Value);

                    if (invoice.InvoiceType is InvoiceType.Purchase or InvoiceType.SaleReturn)
                    {
                        if (stock is not null)
                        {
                            stock.Quantity += item.Quantity;
                            stock.UpdatedBy = username;
                            stock.UpdatedAt = DateTime.UtcNow;
                        }
                        else
                        {
                            await context.WarehouseStocks.AddAsync(new WarehouseStock
                            {
                                WarehouseId = warehouseId,
                                ProductId = item.ProductId!.Value,
                                Quantity = item.Quantity,
                                CreatedBy = username,
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                    }
                    else
                    {
                        // Sale / Installment / Damage / PurchaseReturn: decrease stock
                        await DecreaseWarehouseStockAsync(
                            context,
                            invoice.InvoiceType,
                            warehouseId,
                            item.ProductId!.Value,
                            item.Quantity,
                            item.ItemName,
                            username);
                    }
                }
                await context.SaveChangesAsync();
            }

            if (invoice.CashBoxId.HasValue)
            {
                var cashAmount = returnCashMovement
                    ?? (invoice.PaymentMethod == PaymentMethod.Credit
                        ? invoice.PaidAmount
                        : invoice.NetAmount);

                if (cashAmount > 0 &&
                    (invoice.PaymentMethod == PaymentMethod.Cash
                     || invoice.PaymentMethod == PaymentMethod.Credit))
                {
                    var cashBox = await context.CashBoxes.FindAsync(invoice.CashBoxId.Value);
                    if (cashBox is not null)
                    {
                        if (invoice.InvoiceType == InvoiceType.Purchase || invoice.InvoiceType == InvoiceType.SaleReturn)
                            cashBox.Balance -= cashAmount; // شراء أو استرداد نقد للعميل
                        else if (invoice.InvoiceType == InvoiceType.PurchaseReturn)
                            cashBox.Balance += cashAmount; // استرداد نقد من المورد (المتبقي غير المطبّق على الآجل)
                        else
                            cashBox.Balance += cashAmount;

                        cashBox.UpdatedBy = username;
                        cashBox.UpdatedAt = DateTime.UtcNow;
                        await context.SaveChangesAsync();
                    }

                    // سند حركة للصندوق عند دفعة نقدية على فاتورة/مرتجع آجل
                    if (invoice.PaymentMethod == PaymentMethod.Credit && cashAmount > 0)
                    {
                        await AddCreditDownPaymentVoucherAsync(
                            context, invoice, cashAmount, invoice.CashBoxId.Value, username);
                        await context.SaveChangesAsync();
                    }
                }
            }

            // سجل كسب/استبدال نقاط الولاء ضمن نفس المعاملة
            if (applyLoyalty)
            {
                await _loyaltyService.ApplyInvoiceLoyaltyAsync(
                    context,
                    invoice,
                    loyaltyRedeemPoints,
                    username,
                    _currentUserService.UserId,
                    CancellationToken.None);
            }

            if (_currentUserService.UserId.HasValue)
            {
                await context.AuditLogs.AddAsync(new AuditLog
                {
                    UserId = _currentUserService.UserId.Value,
                    Action = AuditAction.Add,
                    EntityName = "Invoice",
                    EntityId = invoice.Id,
                    NewValues = $"رقم الفاتورة: {invoice.InvoiceNumber}, المبلغ: {invoice.NetAmount}, النوع: {invoice.InvoiceType}",
                    Timestamp = DateTime.UtcNow,
                    CreatedBy = username,
                    CreatedAt = DateTime.UtcNow
                });
                await context.SaveChangesAsync();
            }

            await transaction.CommitAsync();
            MonthlyBusinessStoryCacheHub.Invalidate?.Invoke();
            return invoice;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<Invoice?> GetByIdAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.Invoices
            .Include(i => i.Items)
            .Include(i => i.Customer)
            .Include(i => i.Supplier)
            .Include(i => i.Driver)
            .Include(i => i.Warehouse)
            .Include(i => i.CashBox)
            .FirstOrDefaultAsync(i => i.Id == id);
    }

    public async Task<Invoice?> GetByIdWithDetailsAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.Invoices
            .Include(i => i.Items)
                .ThenInclude(item => item.Product)
            .Include(i => i.Customer)
            .Include(i => i.Supplier)
            .Include(i => i.Driver)
            .Include(i => i.SalesRepresentative)
            .Include(i => i.Warehouse)
            .Include(i => i.CashBox)
            .Include(i => i.InstallmentPlans)
                .ThenInclude(p => p.Installments)
            .FirstOrDefaultAsync(i => i.Id == id);
    }

    public async Task<SaleReturnBarcodeMatch?> FindSaleForReturnByNumberAsync(
        string invoiceNumber,
        int? excludeReturnInvoiceId = null,
        CancellationToken cancellationToken = default)
    {
        var number = SalesInvoiceBarcode.Normalize(invoiceNumber);
        if (!SalesInvoiceBarcode.CanEncode(number))
            return null;

        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var sale = await SaleForReturnQuery(context)
            .FirstOrDefaultAsync(
                i => i.InvoiceType == InvoiceType.Sale && i.InvoiceNumber.ToUpper() == number,
                cancellationToken);
        return sale is null
            ? null
            : await BuildSaleReturnMatchAsync(context, sale, excludeReturnInvoiceId, cancellationToken);
    }

    public async Task<SaleReturnBarcodeMatch?> FindSaleForReturnByIdAsync(
        int saleInvoiceId,
        int? excludeReturnInvoiceId = null,
        CancellationToken cancellationToken = default)
    {
        if (saleInvoiceId <= 0)
            return null;

        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var sale = await SaleForReturnQuery(context)
            .FirstOrDefaultAsync(
                i => i.Id == saleInvoiceId && i.InvoiceType == InvoiceType.Sale,
                cancellationToken);
        return sale is null
            ? null
            : await BuildSaleReturnMatchAsync(context, sale, excludeReturnInvoiceId, cancellationToken);
    }

    private static IQueryable<Invoice> SaleForReturnQuery(AppDbContext context) =>
        context.Invoices
            .AsNoTracking()
            .Include(i => i.Items)
            .Include(i => i.Customer)
            .Include(i => i.Driver)
            .Include(i => i.SalesRepresentative)
            .Include(i => i.Warehouse)
            .Include(i => i.CashBox);

    private static async Task<SaleReturnBarcodeMatch> BuildSaleReturnMatchAsync(
        AppDbContext context,
        Invoice sale,
        int? excludeReturnInvoiceId,
        CancellationToken cancellationToken)
    {
        var returns = context.Invoices
            .AsNoTracking()
            .Where(i => i.InvoiceType == InvoiceType.SaleReturn && i.RelatedInvoiceId == sale.Id);
        if (excludeReturnInvoiceId is int excludeId && excludeId > 0)
            returns = returns.Where(i => i.Id != excludeId);

        var returnedItems = await returns
            .SelectMany(i => i.Items)
            .Select(i => new { i.ProductId, i.ItemName, i.UnitPrice, i.Quantity })
            .ToListAsync(cancellationToken);

        var original = sale.Items
            .OrderBy(i => i.Id)
            .Select(i => new SaleReturnQuantityGuard.Line(i.Id, i.ProductId, i.ItemName, i.UnitPrice, i.Quantity))
            .ToList();
        var alreadyReturned = returnedItems
            .Select((item, index) => new SaleReturnQuantityGuard.Line(
                index + 1,
                item.ProductId,
                item.ItemName,
                item.UnitPrice,
                item.Quantity))
            .ToList();

        return new SaleReturnBarcodeMatch
        {
            Sale = sale,
            RemainingQuantityByItemId = SaleReturnQuantityGuard.Remaining(original, alreadyReturned)
        };
    }

    public async Task<(IEnumerable<Invoice> Items, int TotalCount)> GetPagedAsync(
        int page, int pageSize, InvoiceType? type = null, DateTime? fromDate = null, DateTime? toDate = null)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var query = context.Invoices
            .Include(i => i.Customer)
            .Include(i => i.Supplier)
            .Include(i => i.Warehouse)
            .AsQueryable();

        if (type.HasValue) query = query.Where(i => i.InvoiceType == type.Value);
        if (fromDate.HasValue) query = query.Where(i => i.Date >= fromDate.Value);
        if (toDate.HasValue) query = query.Where(i => i.Date <= toDate.Value);

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderByDescending(i => i.Date)
            .ThenByDescending(i => i.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }

    public async Task<string> GenerateInvoiceNumberAsync(InvoiceType type)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await GenerateInvoiceNumberAsync(context, type);
    }

    private static Task<string> GenerateInvoiceNumberAsync(AppDbContext context, InvoiceType type)
        => InvoiceNumberHelper.GenerateNextAsync(context, type);

    public decimal CalculateRounding(decimal netAmount, InvoiceType invoiceType, AccountingCurrency currency = AccountingCurrency.IQD)
    {
        // تقريب 250 د.ع خاص بالدينار النقدي فقط — لا يُطبَّق على الدولار.
        if (currency == AccountingCurrency.USD)
            return 0m;

        const decimal roundingStep = 250m;
        decimal remainder = netAmount % roundingStep;
        if (remainder == 0) return 0m;

        if (invoiceType is InvoiceType.Purchase or InvoiceType.PurchaseReturn)
            return roundingStep - remainder;
        else
            return -remainder;
    }

    public async Task<IReadOnlyList<Invoice>> SearchAsync(
        InvoiceType invoiceType,
        string? searchText,
        bool newestFirst,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var query = context.Invoices
            .AsNoTracking()
            .Include(i => i.Customer)
            .Include(i => i.Supplier)
            .Where(i => i.InvoiceType == invoiceType);

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = searchText.Trim();
            query = invoiceType switch
            {
                InvoiceType.Purchase => query.Where(i =>
                    EF.Functions.Like(i.InvoiceNumber, $"%{term}%") ||
                    (i.Supplier != null && EF.Functions.Like(i.Supplier.Name, $"%{term}%"))),
                _ => query.Where(i =>
                    EF.Functions.Like(i.InvoiceNumber, $"%{term}%") ||
                    (i.Customer != null && EF.Functions.Like(i.Customer.Name, $"%{term}%")) ||
                    (i.Customer != null && i.Customer.FileNumber != null && EF.Functions.Like(i.Customer.FileNumber, $"%{term}%")))
            };
        }

        query = newestFirst
            ? query.OrderByDescending(i => i.Date).ThenByDescending(i => i.Id)
            : query.OrderBy(i => i.Date).ThenBy(i => i.Id);

        return await query.Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<Invoice> ReplaceInvoiceAsync(
        int existingId,
        Invoice invoice,
        IEnumerable<InvoiceItem> items,
        bool skipStockUpdate = false)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var existing = await context.Invoices
            .AsNoTracking()
            .Include(i => i.Customer)
            .Include(i => i.Supplier)
            .Include(i => i.Warehouse)
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == existingId);

        var preservedNumber = !string.IsNullOrWhiteSpace(invoice.InvoiceNumber)
            ? invoice.InvoiceNumber
            : existing?.InvoiceNumber ?? string.Empty;

        decimal preservedPaidAmount = 0;
        decimal preservedRemainingAmount = 0;
        bool preservedIsCreditPaid = false;
        var preserveCreditState = existing?.PaymentMethod == PaymentMethod.Credit
                                  && invoice.PaymentMethod == PaymentMethod.Credit
                                  && existing.Currency == invoice.Currency;
        if (preserveCreditState && existing is not null)
        {
            preservedPaidAmount = existing.PaidAmount;
            preservedRemainingAmount = existing.RemainingAmount;
            preservedIsCreditPaid = existing.IsCreditPaid;
        }

        var itemsList = items.ToList();
        var oldSnapshot = existing is null ? null : BuildInvoiceRevisionSnapshot(existing, existing.Items);
        var newSnapshotPreview = BuildInvoiceRevisionPreview(invoice, itemsList, preservedNumber, existing);

        await DeleteInvoiceAsync(existingId);

        invoice.InvoiceNumber = preservedNumber;
        invoice.Id = 0;
        var created = await CreateInvoiceAsync(
            invoice, itemsList, skipStockUpdate, preserveProvidedNumber: true);

        if (preserveCreditState)
        {
            await using var updateContext = await _contextFactory.CreateDbContextAsync();
            var updated = await updateContext.Invoices.FirstOrDefaultAsync(i => i.Id == created.Id);
            if (updated is not null)
            {
                updated.PaidAmount = Math.Min(preservedPaidAmount, updated.NetAmount);
                updated.RemainingAmount = Math.Max(0, updated.NetAmount - updated.PaidAmount);
                updated.IsCreditPaid = updated.RemainingAmount <= 0;
                await updateContext.SaveChangesAsync();
                created = updated;
            }
        }

        await WriteInvoiceRevisionAuditAsync(created.Id, preservedNumber, oldSnapshot, newSnapshotPreview, created, existing);
        return created;
    }

    private async Task WriteInvoiceRevisionAuditAsync(
        int newInvoiceId,
        string invoiceNumber,
        Dictionary<string, object?>? oldSnapshot,
        Dictionary<string, object?> newSnapshotPreview,
        Invoice created,
        Invoice? existingBefore)
    {
        if (!_currentUserService.UserId.HasValue)
            return;

        newSnapshotPreview["InvoiceNumber"] = invoiceNumber;
        newSnapshotPreview["NetAmount"] = created.NetAmount;
        newSnapshotPreview["TotalAmount"] = created.TotalAmount;
        newSnapshotPreview["DiscountAmount"] = created.DiscountAmount;
        newSnapshotPreview["ItemsCount"] = created.Items?.Count
            ?? (newSnapshotPreview.TryGetValue("ItemsCount", out var c) ? c : 0);

        await using var context = await _contextFactory.CreateDbContextAsync();
        string? partyName = null;
        if (created.CustomerId.HasValue)
            partyName = await context.Customers.Where(c => c.Id == created.CustomerId).Select(c => c.Name).FirstOrDefaultAsync();
        else if (created.SupplierId.HasValue)
            partyName = await context.Suppliers.Where(s => s.Id == created.SupplierId).Select(s => s.Name).FirstOrDefaultAsync();

        var warehouseName = await context.Warehouses
            .Where(w => w.Id == created.WarehouseId)
            .Select(w => w.Name)
            .FirstOrDefaultAsync();

        newSnapshotPreview["PartyName"] = partyName ?? existingBefore?.Customer?.Name ?? existingBefore?.Supplier?.Name;
        newSnapshotPreview["WarehouseName"] = warehouseName ?? existingBefore?.Warehouse?.Name;
        newSnapshotPreview["Summary"] =
            $"تعديل فاتورة {invoiceNumber} | الطرف: {newSnapshotPreview["PartyName"] ?? "—"} | الصافي قبل: {FormatSnapshotAmount(oldSnapshot)} ← بعد: {created.NetAmount:N0}";

        await context.AuditLogs.AddAsync(new AuditLog
        {
            UserId = _currentUserService.UserId.Value,
            Action = AuditAction.Edit,
            EntityName = "InvoiceRevision",
            EntityId = newInvoiceId,
            OldValues = oldSnapshot is null ? null : System.Text.Json.JsonSerializer.Serialize(oldSnapshot, AuditJsonOptions),
            NewValues = System.Text.Json.JsonSerializer.Serialize(newSnapshotPreview, AuditJsonOptions),
            Timestamp = DateTime.UtcNow,
            CreatedBy = _currentUserService.Username,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();
    }

    private static readonly System.Text.Json.JsonSerializerOptions AuditJsonOptions = new()
    {
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static string FormatSnapshotAmount(Dictionary<string, object?>? snapshot)
    {
        if (snapshot is null || !snapshot.TryGetValue("NetAmount", out var value) || value is null)
            return "—";
        return value is decimal d ? d.ToString("N0") : value.ToString() ?? "—";
    }

    private static Dictionary<string, object?> BuildInvoiceRevisionSnapshot(Invoice invoice, IEnumerable<InvoiceItem> items)
    {
        var itemsList = items.ToList();
        return new Dictionary<string, object?>
        {
            ["InvoiceNumber"] = StripDeleteSuffix(invoice.InvoiceNumber),
            ["InvoiceType"] = invoice.InvoiceType.ToString(),
            ["InvoiceTypeDisplay"] = InvoiceTypeArabic(invoice.InvoiceType),
            ["PartyName"] = invoice.Customer?.Name ?? invoice.Supplier?.Name,
            ["CustomerId"] = invoice.CustomerId,
            ["SupplierId"] = invoice.SupplierId,
            ["WarehouseId"] = invoice.WarehouseId,
            ["WarehouseName"] = invoice.Warehouse?.Name,
            ["PaymentMethod"] = invoice.PaymentMethod.ToString(),
            ["TotalAmount"] = invoice.TotalAmount,
            ["DiscountAmount"] = invoice.DiscountAmount,
            ["NetAmount"] = invoice.NetAmount,
            ["Date"] = invoice.Date,
            ["Notes"] = invoice.Notes,
            ["ItemsCount"] = itemsList.Count,
            ["ItemsSummary"] = string.Join("؛ ", itemsList.Select(i =>
                $"{(string.IsNullOrWhiteSpace(i.ItemName) ? ("#" + i.ProductId) : i.ItemName)} × {i.Quantity:N0} @ {i.UnitPrice:N0}"))
        };
    }

    private static Dictionary<string, object?> BuildInvoiceRevisionPreview(
        Invoice invoice, IReadOnlyList<InvoiceItem> items, string invoiceNumber, Invoice? existing)
    {
        return new Dictionary<string, object?>
        {
            ["InvoiceNumber"] = invoiceNumber,
            ["InvoiceType"] = invoice.InvoiceType.ToString(),
            ["InvoiceTypeDisplay"] = InvoiceTypeArabic(invoice.InvoiceType),
            ["PartyName"] = null,
            ["CustomerId"] = invoice.CustomerId,
            ["SupplierId"] = invoice.SupplierId,
            ["WarehouseId"] = invoice.WarehouseId,
            ["WarehouseName"] = existing?.Warehouse?.Name,
            ["PaymentMethod"] = invoice.PaymentMethod.ToString(),
            ["TotalAmount"] = items.Sum(i => i.Quantity * i.UnitPrice),
            ["DiscountAmount"] = invoice.DiscountAmount,
            ["NetAmount"] = invoice.NetAmount,
            ["Date"] = invoice.Date,
            ["Notes"] = invoice.Notes,
            ["ItemsCount"] = items.Count,
            ["ItemsSummary"] = string.Join("؛ ", items.Select(i =>
                $"{(string.IsNullOrWhiteSpace(i.ItemName) ? ("#" + i.ProductId) : i.ItemName)} × {i.Quantity:N0} @ {i.UnitPrice:N0}"))
        };
    }

    private static string StripDeleteSuffix(string invoiceNumber)
    {
        var idx = invoiceNumber.LastIndexOf("-D", StringComparison.Ordinal);
        if (idx <= 0) return invoiceNumber;
        var suffix = invoiceNumber[(idx + 2)..];
        return int.TryParse(suffix, out _) ? invoiceNumber[..idx] : invoiceNumber;
    }

    private static string InvoiceTypeArabic(InvoiceType type) => type switch
    {
        InvoiceType.Sale => "مبيعات",
        InvoiceType.SaleReturn => "مرتجع مبيعات",
        InvoiceType.Purchase => "مشتريات",
        InvoiceType.Installment => "أقساط",
        InvoiceType.PurchaseReturn => "مرتجع مشتريات",
        InvoiceType.Damage => "تلف",
        InvoiceType.Quote => "عرض سعر",
        _ => type.ToString()
    };

    public async Task DeleteInvoiceAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var invoice = await context.Invoices
            .Include(i => i.Items)
            .Include(i => i.InstallmentPlans)
                .ThenInclude(p => p.Installments)
            .FirstOrDefaultAsync(i => i.Id == id);
        if (invoice is null) return;

        await _periodLockService.EnsureDateAllowedAsync(invoice.Date);

        var username = _currentUserService.Username;
        var originalInvoiceNumber = invoice.InvoiceNumber;

        await using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            var linkedVouchers = await context.Vouchers
                .Where(v => v.InvoiceId == invoice.Id && !v.IsDeleted)
                .ToListAsync();
            var reportOnlyDownPayments = linkedVouchers
                .Where(IsReportOnlyDownPaymentVoucher)
                .ToList();
            var independentVouchers = linkedVouchers
                .Where(v => !IsReportOnlyDownPaymentVoucher(v))
                .ToList();

            if (invoice.CashBoxId.HasValue &&
                (invoice.PaymentMethod == PaymentMethod.Cash
                 || (invoice.PaymentMethod == PaymentMethod.Credit && invoice.PaidAmount > 0)))
            {
                var cashBox = await context.CashBoxes.FindAsync(invoice.CashBoxId.Value);
                if (cashBox is not null)
                {
                    decimal cashAmount;
                    if (InvoiceReturnCreditHelper.IsCreditReturnType(invoice.InvoiceType))
                    {
                        cashAmount = InvoiceReturnCreditHelper.ResolveStoredReturnCashMovement(
                            invoice.PaymentMethod,
                            invoice.NetAmount,
                            invoice.PaidAmount,
                            invoice.Notes);
                    }
                    else if (invoice.PaymentMethod == PaymentMethod.Credit)
                    {
                        // عكس دفعة الإنشاء فقط — لا تُحسب سندات التسديد المستقلة هنا
                        var downPayment = reportOnlyDownPayments.Sum(v => v.Amount);
                        cashAmount = downPayment > 0
                            ? Math.Min(invoice.PaidAmount, downPayment)
                            : invoice.PaidAmount;
                    }
                    else
                    {
                        cashAmount = invoice.NetAmount;
                    }

                    if (cashAmount > 0)
                    {
                        if (invoice.InvoiceType == InvoiceType.Purchase || invoice.InvoiceType == InvoiceType.SaleReturn)
                            cashBox.Balance += cashAmount;
                        else if (invoice.InvoiceType == InvoiceType.PurchaseReturn)
                            cashBox.Balance -= cashAmount;
                        else
                            cashBox.Balance -= cashAmount;

                        cashBox.UpdatedBy = username;
                        cashBox.UpdatedAt = DateTime.UtcNow;
                    }
                }
            }

            // سندات التسديد المستقلة حرّكت الصندوق — عكس أثرها قبل الإخفاء.
            foreach (var voucher in independentVouchers)
                await ReverseLinkedVoucherCashAsync(context, voucher, username);

            foreach (var voucher in linkedVouchers)
                voucher.MarkSoftDeleted(username);

            if (InvoiceReturnCreditHelper.IsCreditReturnType(invoice.InvoiceType))
                await ReverseReturnCreditImpactAsync(context, invoice, username);

            // عكس المخزون فقط لأنواع أثّرت عليه عند الإنشاء — عرض السعر لا يمس المخزن.
            if (invoice.InvoiceType is not InvoiceType.Quote)
            {
                foreach (var item in invoice.Items.Where(i => i.ProductId.HasValue))
                {
                    var warehouseId = item.WarehouseId ?? invoice.WarehouseId;
                    var stock = await context.WarehouseStocks
                        .FirstOrDefaultAsync(s =>
                            s.WarehouseId == warehouseId &&
                            s.ProductId == item.ProductId!.Value);

                    if (stock is not null)
                    {
                        if (invoice.InvoiceType is InvoiceType.Purchase or InvoiceType.SaleReturn)
                            stock.Quantity -= item.Quantity;
                        else if (invoice.InvoiceType == InvoiceType.PurchaseReturn)
                            stock.Quantity += item.Quantity;
                        else
                            stock.Quantity += item.Quantity;

                        stock.UpdatedBy = username;
                        stock.UpdatedAt = DateTime.UtcNow;
                    }
                }
            }

            ReleaseInvoiceNumberForSoftDelete(invoice);
            invoice.MarkSoftDeleted(username);

            foreach (var item in invoice.Items)
                item.MarkSoftDeleted(username);

            // أقساط سُددت مباشرة عبر PayInstallmentAsync (بدون سند) — عكس أثرها النقدي قبل الحذف
            foreach (var plan in invoice.InstallmentPlans)
            {
                foreach (var installment in plan.Installments.Where(i => i.PaidAmount > 0 && i.CashBoxId.HasValue))
                {
                    var hasVoucher = await context.Vouchers
                        .AnyAsync(v => v.InstallmentId == installment.Id && !v.IsDeleted);
                    if (hasVoucher)
                        continue; // عُكس عبر مسار السندات أعلاه أو سيُعكس معها

                    var box = await context.CashBoxes.FindAsync(installment.CashBoxId!.Value);
                    if (box is null)
                        continue;
                    if (box.Balance < installment.PaidAmount)
                        throw new InvalidOperationException(
                            $"رصيد القاصة '{box.Name}' غير كافٍ لعكس تسديد قسط عند حذف الفاتورة");
                    box.Balance -= installment.PaidAmount;
                    box.UpdatedBy = username;
                    box.UpdatedAt = DateTime.UtcNow;
                }

                plan.MarkSoftDeleted(username);
                foreach (var installment in plan.Installments)
                    installment.MarkSoftDeleted(username);
            }

            await context.SaveChangesAsync();

            if (_currentUserService.UserId.HasValue)
            {
                await context.AuditLogs.AddAsync(new AuditLog
                {
                    UserId = _currentUserService.UserId.Value,
                    Action = AuditAction.Delete,
                    EntityName = "Invoice",
                    EntityId = invoice.Id,
                    OldValues = $"رقم الفاتورة: {originalInvoiceNumber}, المبلغ: {invoice.NetAmount}, النوع: {invoice.InvoiceType}",
                    Timestamp = DateTime.UtcNow,
                    CreatedBy = username,
                    CreatedAt = DateTime.UtcNow
                });
                await context.SaveChangesAsync();
            }

            await transaction.CommitAsync();
            MonthlyBusinessStoryCacheHub.Invalidate?.Invoke();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task RestoreInvoiceAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var writeBranchId = _branchContext.RequireWriteBranchId();
        var invoice = await context.Invoices
            .IgnoreQueryFilters()
            .Include(i => i.Items)
            .Include(i => i.InstallmentPlans)
                .ThenInclude(p => p.Installments)
            .FirstOrDefaultAsync(i => i.Id == id && i.BranchId == writeBranchId);

        if (invoice is null)
            throw new InvalidOperationException("الفاتورة غير موجودة");
        if (!invoice.IsDeleted)
            throw new InvalidOperationException("الفاتورة ليست محذوفة");

        // Ensure soft-deleted children are present even if navigation filters apply.
        if (invoice.Items.Count == 0)
        {
            await context.Entry(invoice).Collection(i => i.Items).Query()
                .IgnoreQueryFilters().LoadAsync();
        }
        if (invoice.InstallmentPlans.Count == 0)
        {
            await context.Entry(invoice).Collection(i => i.InstallmentPlans).Query()
                .IgnoreQueryFilters()
                .Include(p => p.Installments)
                .LoadAsync();
        }

        await _periodLockService.EnsureDateAllowedAsync(invoice.Date);

        var username = _currentUserService.Username;
        var restoredNumber = RestoreInvoiceNumberFromSoftDelete(invoice.InvoiceNumber, invoice.Id);

        var numberTaken = await context.Invoices
            .IgnoreQueryFilters()
            .AnyAsync(i => i.Id != invoice.Id
                           && i.BranchId == writeBranchId
                           && i.InvoiceNumber == restoredNumber
                           && !i.IsDeleted);
        if (numberTaken)
            throw new InvalidOperationException(
                $"لا يمكن استرجاع الفاتورة لأن رقمها ({restoredNumber}) مستخدم حالياً في فاتورة أخرى.");

        await using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            var linkedVouchersForRestore = await context.Vouchers
                .IgnoreQueryFilters()
                .Where(v => v.InvoiceId == invoice.Id && v.IsDeleted)
                .ToListAsync();
            var reportOnlyDownPayments = linkedVouchersForRestore
                .Where(IsReportOnlyDownPaymentVoucher)
                .ToList();
            var independentVouchers = linkedVouchersForRestore
                .Where(v => !IsReportOnlyDownPaymentVoucher(v))
                .ToList();

            // Re-apply cash effects (opposite of delete)
            if (invoice.CashBoxId.HasValue &&
                (invoice.PaymentMethod == PaymentMethod.Cash
                 || (invoice.PaymentMethod == PaymentMethod.Credit && invoice.PaidAmount > 0)))
            {
                var cashBox = await context.CashBoxes.FindAsync(invoice.CashBoxId.Value);
                if (cashBox is not null)
                {
                    decimal cashAmount;
                    if (InvoiceReturnCreditHelper.IsCreditReturnType(invoice.InvoiceType))
                    {
                        cashAmount = InvoiceReturnCreditHelper.ResolveStoredReturnCashMovement(
                            invoice.PaymentMethod,
                            invoice.NetAmount,
                            invoice.PaidAmount,
                            invoice.Notes);
                    }
                    else if (invoice.PaymentMethod == PaymentMethod.Credit)
                    {
                        var downPayment = reportOnlyDownPayments.Sum(v => v.Amount);
                        cashAmount = downPayment > 0
                            ? Math.Min(invoice.PaidAmount, downPayment)
                            : invoice.PaidAmount;
                    }
                    else
                    {
                        cashAmount = invoice.NetAmount;
                    }

                    if (cashAmount > 0)
                    {
                        if (invoice.InvoiceType == InvoiceType.Purchase || invoice.InvoiceType == InvoiceType.SaleReturn)
                            cashBox.Balance -= cashAmount;
                        else if (invoice.InvoiceType == InvoiceType.PurchaseReturn)
                            cashBox.Balance += cashAmount;
                        else
                            cashBox.Balance += cashAmount;

                        cashBox.UpdatedBy = username;
                        cashBox.UpdatedAt = DateTime.UtcNow;
                    }
                }
            }

            // Re-apply stock effects (opposite of delete)
            foreach (var item in invoice.Items.Where(i => i.ProductId.HasValue))
            {
                var warehouseId = item.WarehouseId ?? invoice.WarehouseId;
                var stock = await context.WarehouseStocks
                    .FirstOrDefaultAsync(s =>
                        s.WarehouseId == warehouseId &&
                        s.ProductId == item.ProductId!.Value);

                if (stock is null)
                {
                    stock = new WarehouseStock
                    {
                        WarehouseId = warehouseId,
                        ProductId = item.ProductId!.Value,
                        Quantity = 0,
                        CreatedBy = username,
                        CreatedAt = DateTime.UtcNow
                    };
                    await context.WarehouseStocks.AddAsync(stock);
                }

                if (invoice.InvoiceType is InvoiceType.Purchase or InvoiceType.SaleReturn)
                    stock.Quantity += item.Quantity;
                else if (invoice.InvoiceType == InvoiceType.PurchaseReturn)
                    stock.Quantity -= item.Quantity;
                else
                    stock.Quantity -= item.Quantity;

                stock.UpdatedBy = username;
                stock.UpdatedAt = DateTime.UtcNow;
            }

            invoice.InvoiceNumber = restoredNumber;
            invoice.RestoreFromSoftDelete(username);

            foreach (var item in invoice.Items)
                item.RestoreFromSoftDelete(username);

            foreach (var plan in invoice.InstallmentPlans)
            {
                plan.RestoreFromSoftDelete(username);
                foreach (var installment in plan.Installments)
                {
                    installment.RestoreFromSoftDelete(username);

                    // إعادة تطبيق نقد الأقساط المسددة مباشرة (بدون سند)
                    if (installment.PaidAmount > 0 && installment.CashBoxId.HasValue)
                    {
                        var hasVoucher = await context.Vouchers
                            .IgnoreQueryFilters()
                            .AnyAsync(v => v.InstallmentId == installment.Id);
                        if (!hasVoucher)
                        {
                            var box = await context.CashBoxes.FindAsync(installment.CashBoxId.Value);
                            if (box is not null)
                            {
                                box.Balance += installment.PaidAmount;
                                box.UpdatedBy = username;
                                box.UpdatedAt = DateTime.UtcNow;
                            }
                        }
                    }
                }
            }

            foreach (var voucher in linkedVouchersForRestore)
                voucher.RestoreFromSoftDelete(username);

            foreach (var voucher in independentVouchers)
                await ApplyLinkedVoucherCashAsync(context, voucher, username);

            if (InvoiceReturnCreditHelper.IsCreditReturnType(invoice.InvoiceType) &&
                !InvoiceReturnCreditHelper.IsReturnApplied(invoice.Notes))
            {
                await ApplyReturnCreditImpactAsync(context, invoice, username);
            }

            await context.SaveChangesAsync();

            if (_currentUserService.UserId.HasValue)
            {
                await context.AuditLogs.AddAsync(new AuditLog
                {
                    UserId = _currentUserService.UserId.Value,
                    Action = AuditAction.Edit,
                    EntityName = "Invoice",
                    EntityId = invoice.Id,
                    OldValues = $"استرجاع فاتورة محذوفة رقم: {restoredNumber}, المبلغ: {invoice.NetAmount}, النوع: {invoice.InvoiceType}",
                    NewValues = "تم الاسترجاع مع إعادة تطبيق المخزون والصندوق",
                    Timestamp = DateTime.UtcNow,
                    CreatedBy = username,
                    CreatedAt = DateTime.UtcNow
                });
                await context.SaveChangesAsync();
            }

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task PayCreditInvoiceAsync(int invoiceId, decimal amount, int cashBoxId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            var username = _currentUserService.Username;
            var invoice = await context.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId)
                ?? throw new InvalidOperationException("الفاتورة غير موجودة");

            if (invoice.PaymentMethod != PaymentMethod.Credit)
                throw new InvalidOperationException("هذه الفاتورة ليست آجلة");

            if (invoice.IsCreditPaid)
                throw new InvalidOperationException("تم تسديد هذه الفاتورة بالكامل مسبقاً");

            if (amount <= 0)
                throw new InvalidOperationException("مبلغ الدفع يجب أن يكون أكبر من صفر");

            if (amount > invoice.RemainingAmount)
                throw new InvalidOperationException($"مبلغ الدفع ({amount:N0}) أكبر من المتبقي ({invoice.RemainingAmount:N0})");

            // Update CashBox balance
            var cashBox = await context.CashBoxes.FindAsync(cashBoxId)
                ?? throw new InvalidOperationException("القاصة غير موجودة");
            AccountingCurrencyRules.EnsureSameCurrency(
                invoice.Currency, cashBox.Currency, "الفاتورة", "القاصة");

            invoice.PaidAmount += amount;
            invoice.RemainingAmount = invoice.NetAmount - invoice.PaidAmount;
            invoice.IsCreditPaid = invoice.RemainingAmount <= 0;
            invoice.CashBoxId = cashBoxId;
            invoice.UpdatedBy = username;
            invoice.UpdatedAt = DateTime.UtcNow;

            if (invoice.InvoiceType == InvoiceType.Purchase)
                cashBox.Balance -= amount;
            else
                cashBox.Balance += amount;

            cashBox.UpdatedBy = username;
            cashBox.UpdatedAt = DateTime.UtcNow;

            // إنشاء سند قبض دين للمزامنة وكشف الحساب (معلّم كمطبّق لأن الفاتورة حُدّثت أعلاه)
            if (invoice.CustomerId.HasValue && invoice.InvoiceType != InvoiceType.Purchase)
            {
                await AddCreditDownPaymentVoucherAsync(
                    context, invoice, amount, cashBoxId, username,
                    $"تسديد فاتورة آجلة {invoice.InvoiceNumber}");
            }
            else if (invoice.SupplierId.HasValue && invoice.InvoiceType == InvoiceType.Purchase)
            {
                await AddCreditDownPaymentVoucherAsync(
                    context, invoice, amount, cashBoxId, username,
                    $"تسديد فاتورة مشتريات آجلة {invoice.InvoiceNumber}");
            }

            await context.SaveChangesAsync();

            if (_currentUserService.UserId.HasValue)
            {
                await context.AuditLogs.AddAsync(new AuditLog
                {
                    UserId = _currentUserService.UserId.Value,
                    Action = AuditAction.Edit,
                    EntityName = "Invoice",
                    EntityId = invoice.Id,
                    NewValues = $"تسديد فاتورة آجلة: {amount:N0} د.ع, المتبقي: {invoice.RemainingAmount:N0}",
                    Timestamp = DateTime.UtcNow,
                    CreatedBy = username,
                    CreatedAt = DateTime.UtcNow
                });
                await context.SaveChangesAsync();
            }

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    /// <summary>
    /// يطبّق مبلغ المرتجع على فواتير الآجل الأصلية (المرتبطة ثم FIFO)، ويترك المتبقي كرصيد دائن على المرتجع الآجل.
    /// يُرجع مبلغ حركة الصندوق الصحيح (لا يُستخدم PaidAmount بعد التوزيع كبديل عنه).
    /// </summary>
    private static async Task<decimal> ApplyReturnCreditImpactAsync(
        AppDbContext context,
        Invoice returnInvoice,
        string username)
    {
        if (InvoiceReturnCreditHelper.IsReturnApplied(returnInvoice.Notes))
        {
            return InvoiceReturnCreditHelper.ResolveStoredReturnCashMovement(
                returnInvoice.PaymentMethod,
                returnInvoice.NetAmount,
                returnInvoice.PaidAmount,
                returnInvoice.Notes);
        }

        var originalType = InvoiceReturnCreditHelper.GetOriginalInvoiceType(returnInvoice.InvoiceType);
        if (originalType is null)
            return 0;

        // قبل إعادة كتابة PaidAmount: الدفعة النقدية التي طلبها المستخدم على المرتجع الآجل
        var requestedCashPortion = returnInvoice.PaymentMethod == PaymentMethod.Credit
            ? Math.Clamp(returnInvoice.PaidAmount, 0m, returnInvoice.NetAmount)
            : returnInvoice.NetAmount;

        var amountToApply = Math.Abs(returnInvoice.NetAmount);
        if (amountToApply <= 0)
        {
            var empty = InvoiceReturnCreditHelper.ResolveReturnSettlement(
                returnInvoice.PaymentMethod, 0, 0, requestedCashPortion);
            returnInvoice.PaidAmount = empty.PaidAmount;
            returnInvoice.RemainingAmount = empty.RemainingAmount;
            returnInvoice.IsCreditPaid = empty.IsCreditPaid;
            returnInvoice.Notes = InvoiceReturnCreditHelper.MarkApplied(returnInvoice.Notes, []);
            return empty.CashMovement;
        }

        IQueryable<Invoice> openQuery = context.Invoices
            .Where(i => i.InvoiceType == originalType &&
                        i.PaymentMethod == PaymentMethod.Credit &&
                        i.Currency == returnInvoice.Currency &&
                        i.RemainingAmount > 0);

        if (returnInvoice.InvoiceType == InvoiceType.PurchaseReturn)
        {
            if (!returnInvoice.SupplierId.HasValue)
                throw new InvalidOperationException("مرتجع المشتريات يتطلب مورداً");
            openQuery = openQuery.Where(i => i.SupplierId == returnInvoice.SupplierId);
        }
        else
        {
            if (!returnInvoice.CustomerId.HasValue)
                throw new InvalidOperationException("مرتجع المبيعات يتطلب عميلاً");
            openQuery = openQuery.Where(i => i.CustomerId == returnInvoice.CustomerId);
        }

        var openInvoices = await openQuery
            .OrderBy(i => i.Date)
            .ThenBy(i => i.Id)
            .Select(i => new { i.Id, i.Date, i.NetAmount, i.PaidAmount, i.RemainingAmount })
            .ToListAsync();

        // ضمان إدراج الفاتورة المرتبطة حتى لو تغيّر الترتيب/الفلتر
        if (returnInvoice.RelatedInvoiceId is int relatedId
            && relatedId > 0
            && openInvoices.All(i => i.Id != relatedId))
        {
            var related = await context.Invoices
                .Where(i => i.Id == relatedId &&
                            i.InvoiceType == originalType &&
                            i.PaymentMethod == PaymentMethod.Credit &&
                            i.Currency == returnInvoice.Currency &&
                            i.RemainingAmount > 0)
                .Select(i => new { i.Id, i.Date, i.NetAmount, i.PaidAmount, i.RemainingAmount, i.SupplierId, i.CustomerId })
                .FirstOrDefaultAsync();
            if (related is not null)
            {
                var partyOk = returnInvoice.InvoiceType == InvoiceType.PurchaseReturn
                    ? related.SupplierId == returnInvoice.SupplierId
                    : related.CustomerId == returnInvoice.CustomerId;
                if (partyOk)
                    openInvoices.Insert(0, new { related.Id, related.Date, related.NetAmount, related.PaidAmount, related.RemainingAmount });
            }
        }

        var updates = InvoiceReturnCreditHelper.AllocateReturnToCreditInvoices(
            openInvoices.Select(i => (i.Id, i.Date, i.NetAmount, i.PaidAmount, i.RemainingAmount)),
            amountToApply,
            returnInvoice.RelatedInvoiceId);

        var appliedTotal = 0m;
        var allocationMarks = new List<(int InvoiceId, decimal Amount)>();
        if (updates.Count > 0)
        {
            var ids = updates.Select(u => u.Id).ToList();
            var entities = await context.Invoices.Where(i => ids.Contains(i.Id)).ToListAsync();
            foreach (var u in updates)
            {
                var entity = entities.FirstOrDefault(e => e.Id == u.Id);
                if (entity is null)
                    continue;
                entity.PaidAmount = u.PaidAmount;
                entity.RemainingAmount = u.RemainingAmount;
                entity.IsCreditPaid = u.IsCreditPaid;
                entity.UpdatedBy = username;
                entity.UpdatedAt = DateTime.UtcNow;
                appliedTotal += u.Applied;
                allocationMarks.Add((u.Id, u.Applied));
            }
        }

        var settlement = InvoiceReturnCreditHelper.ResolveReturnSettlement(
            returnInvoice.PaymentMethod,
            returnInvoice.NetAmount,
            appliedTotal,
            requestedCashPortion);

        returnInvoice.PaidAmount = settlement.PaidAmount;
        returnInvoice.RemainingAmount = settlement.RemainingAmount;
        returnInvoice.IsCreditPaid = settlement.IsCreditPaid;
        returnInvoice.Notes = InvoiceReturnCreditHelper.MarkApplied(returnInvoice.Notes, allocationMarks);
        returnInvoice.UpdatedBy = username;
        returnInvoice.UpdatedAt = DateTime.UtcNow;
        return settlement.CashMovement;
    }

    private static async Task ReverseReturnCreditImpactAsync(
        AppDbContext context,
        Invoice returnInvoice,
        string username)
    {
        var allocations = InvoiceReturnCreditHelper.ParseAllocations(returnInvoice.Notes);
        if (allocations.Count > 0)
        {
            var ids = allocations.Select(a => a.InvoiceId).Distinct().ToList();
            var entities = await context.Invoices.Where(i => ids.Contains(i.Id)).ToListAsync();
            foreach (var (invoiceId, amount) in allocations)
            {
                var entity = entities.FirstOrDefault(e => e.Id == invoiceId);
                if (entity is null || amount <= 0)
                    continue;

                entity.PaidAmount = Math.Max(0, entity.PaidAmount - amount);
                entity.RemainingAmount = Math.Max(0, entity.NetAmount - entity.PaidAmount);
                entity.IsCreditPaid = entity.RemainingAmount <= 0;
                entity.UpdatedBy = username;
                entity.UpdatedAt = DateTime.UtcNow;
            }
        }

        // إزالة علامات التطبيق من الملاحظات
        if (!string.IsNullOrEmpty(returnInvoice.Notes))
        {
            var notes = returnInvoice.Notes;
            notes = StripMarker(notes, InvoiceReturnCreditHelper.AppliedMarkerPrefix);
            notes = StripMarker(notes, InvoiceReturnCreditHelper.AdvanceMarkerPrefix);
            returnInvoice.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        }

        returnInvoice.UpdatedBy = username;
        returnInvoice.UpdatedAt = DateTime.UtcNow;
    }

    private static string StripMarker(string notes, string prefix)
    {
        var start = notes.IndexOf(prefix, StringComparison.Ordinal);
        if (start < 0)
            return notes;
        var end = notes.IndexOf(']', start);
        if (end < 0)
            return notes;
        var before = notes[..start].TrimEnd();
        var after = end + 1 < notes.Length ? notes[(end + 1)..].TrimStart() : string.Empty;
        return $"{before} {after}".Trim();
    }

    /// <summary>لم يعد يُعاد تطبيق المرتجعات تلقائياً — التطبيق يتم عند الحفظ فقط.</summary>
    public Task<int> RepairUnappliedReturnCreditsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(0);

    private async Task AddCreditDownPaymentVoucherAsync(
        AppDbContext context,
        Invoice invoice,
        decimal amount,
        int cashBoxId,
        string username,
        string? notesOverride = null,
        DateTime? voucherDate = null)
    {
        if (amount <= 0)
            return;

        var date = (voucherDate ?? invoice.Date).Date;
        if (date == default)
            date = DateTime.Today;

        if (invoice.InvoiceType == InvoiceType.Purchase && invoice.SupplierId.HasValue)
        {
            var voucherNumber = await GetNextPaymentVoucherNumberAsync(context);
            await context.Vouchers.AddAsync(new Voucher
            {
                VoucherNumber = voucherNumber,
                VoucherType = VoucherType.Payment,
                Amount = amount,
                Currency = invoice.Currency,
                FxRate = AccountingCurrencyRules.RequireFxRateOrThrow(invoice.Currency, invoice.FxRate, "سند دفعة مقدمة"),
                SupplierId = invoice.SupplierId,
                InvoiceId = invoice.Id,
                CashBoxId = cashBoxId,
                Date = date,
                Notes = SupplierBalanceHelper.MarkPaymentApplied(
                    notesOverride ?? $"دفعة مقدمة فاتورة مشتريات آجلة {invoice.InvoiceNumber}"),
                CreatedBy = username,
                CreatedAt = DateTime.UtcNow
            });
            return;
        }

        if (invoice.InvoiceType == InvoiceType.PurchaseReturn && invoice.SupplierId.HasValue)
        {
            var voucherNumber = await GetNextReceiptVoucherNumberAsync(context);
            await context.Vouchers.AddAsync(new Voucher
            {
                VoucherNumber = voucherNumber,
                VoucherType = VoucherType.Receipt,
                Amount = amount,
                Currency = invoice.Currency,
                FxRate = AccountingCurrencyRules.RequireFxRateOrThrow(invoice.Currency, invoice.FxRate, "سند استرداد مرتجع مشتريات"),
                SupplierId = invoice.SupplierId,
                InvoiceId = invoice.Id,
                CashBoxId = cashBoxId,
                Date = date,
                Notes = SupplierBalanceHelper.MarkPaymentApplied(
                    notesOverride ?? $"استرداد نقدي مرتجع مشتريات {invoice.InvoiceNumber}"),
                CreatedBy = username,
                CreatedAt = DateTime.UtcNow
            });
            return;
        }

        if (invoice.CustomerId.HasValue &&
            invoice.InvoiceType is InvoiceType.Sale or InvoiceType.Installment or InvoiceType.SaleReturn)
        {
            var voucherNumber = await GetNextDebtReceiptNumberAsync(context);
            var defaultNote = invoice.InvoiceType == InvoiceType.SaleReturn
                ? $"استرداد دفعة فاتورة مرتجع {invoice.InvoiceNumber}"
                : $"دفعة مقدمة فاتورة آجلة {invoice.InvoiceNumber}";
            await context.Vouchers.AddAsync(new Voucher
            {
                VoucherNumber = voucherNumber,
                VoucherType = VoucherType.DebtReceipt,
                Amount = amount,
                Currency = invoice.Currency,
                FxRate = AccountingCurrencyRules.RequireFxRateOrThrow(invoice.Currency, invoice.FxRate, "سند دفعة مقدمة"),
                CustomerId = invoice.CustomerId,
                InvoiceId = invoice.Id,
                CashBoxId = cashBoxId,
                Date = date,
                Notes = CustomerBalanceHelper.MarkDebtReceiptApplied(notesOverride ?? defaultNote),
                CreatedBy = username,
                CreatedAt = DateTime.UtcNow
            });
        }
    }

    /// <summary>
    /// سند دفعة مقدمة يُنشأ مع الفاتورة الآجلة للتقارير فقط — لا يحرّك الصندوق (الأثر على الفاتورة).
    /// </summary>
    private static bool IsReportOnlyDownPaymentVoucher(Voucher voucher)
    {
        if (string.IsNullOrEmpty(voucher.Notes))
            return false;

        return voucher.Notes.Contains("دفعة مقدمة", StringComparison.Ordinal)
               || voucher.Notes.Contains("استرداد دفعة", StringComparison.Ordinal)
               || voucher.Notes.Contains("استرداد نقدي مرتجع", StringComparison.Ordinal);
    }

    /// <summary>عكس أثر سند مرتبط على الصندوق/المصرف عند حذف الفاتورة (سندات حرّكت النقد فعلياً).</summary>
    private static async Task ReverseLinkedVoucherCashAsync(
        AppDbContext context, Voucher voucher, string username)
    {
        switch (voucher.VoucherType)
        {
            case VoucherType.Receipt:
            case VoucherType.DebtReceipt:
            {
                var cashBox = await context.CashBoxes.FindAsync(voucher.CashBoxId)
                    ?? throw new InvalidOperationException("القاصة المرتبطة بالسند غير موجودة");
                if (cashBox.Balance < voucher.Amount)
                    throw new InvalidOperationException(
                        $"رصيد القاصة '{cashBox.Name}' غير كافٍ لعكس سند {voucher.VoucherNumber}");
                cashBox.Balance -= voucher.Amount;
                cashBox.UpdatedBy = username;
                cashBox.UpdatedAt = DateTime.UtcNow;
                break;
            }
            case VoucherType.Payment:
            {
                var cashBox = await context.CashBoxes.FindAsync(voucher.CashBoxId)
                    ?? throw new InvalidOperationException("القاصة المرتبطة بالسند غير موجودة");
                cashBox.Balance += voucher.Amount;
                cashBox.UpdatedBy = username;
                cashBox.UpdatedAt = DateTime.UtcNow;
                break;
            }
            case VoucherType.BankReceipt:
            {
                if (!voucher.BankAccountId.HasValue)
                    throw new InvalidOperationException("السند المصرفي بدون مصرف مرتبط");
                var net = voucher.Amount - voucher.BankFees;
                var cashBox = await context.CashBoxes.FindAsync(voucher.CashBoxId)
                    ?? throw new InvalidOperationException("القاصة المرتبطة بالسند غير موجودة");
                if (cashBox.Balance < net)
                    throw new InvalidOperationException(
                        $"رصيد القاصة '{cashBox.Name}' غير كافٍ لعكس سند {voucher.VoucherNumber}");
                cashBox.Balance -= net;
                cashBox.UpdatedBy = username;
                cashBox.UpdatedAt = DateTime.UtcNow;
                var bank = await context.BankAccounts.FindAsync(voucher.BankAccountId.Value)
                    ?? throw new InvalidOperationException("المصرف المرتبط بالسند غير موجود");
                bank.Balance += voucher.Amount;
                bank.UpdatedBy = username;
                bank.UpdatedAt = DateTime.UtcNow;
                break;
            }
        }
    }

    /// <summary>إعادة تطبيق أثر سند مرتبط على الصندوق/المصرف عند استرجاع الفاتورة.</summary>
    private static async Task ApplyLinkedVoucherCashAsync(
        AppDbContext context, Voucher voucher, string username)
    {
        switch (voucher.VoucherType)
        {
            case VoucherType.Receipt:
            case VoucherType.DebtReceipt:
            {
                var cashBox = await context.CashBoxes.FindAsync(voucher.CashBoxId)
                    ?? throw new InvalidOperationException("القاصة المرتبطة بالسند غير موجودة");
                cashBox.Balance += voucher.Amount;
                cashBox.UpdatedBy = username;
                cashBox.UpdatedAt = DateTime.UtcNow;
                break;
            }
            case VoucherType.Payment:
            {
                var cashBox = await context.CashBoxes.FindAsync(voucher.CashBoxId)
                    ?? throw new InvalidOperationException("القاصة المرتبطة بالسند غير موجودة");
                if (cashBox.Balance < voucher.Amount)
                    throw new InvalidOperationException(
                        $"رصيد القاصة '{cashBox.Name}' غير كافٍ لاسترجاع سند {voucher.VoucherNumber}");
                cashBox.Balance -= voucher.Amount;
                cashBox.UpdatedBy = username;
                cashBox.UpdatedAt = DateTime.UtcNow;
                break;
            }
            case VoucherType.BankReceipt:
            {
                if (!voucher.BankAccountId.HasValue)
                    throw new InvalidOperationException("السند المصرفي بدون مصرف مرتبط");
                var net = voucher.Amount - voucher.BankFees;
                var cashBox = await context.CashBoxes.FindAsync(voucher.CashBoxId)
                    ?? throw new InvalidOperationException("القاصة المرتبطة بالسند غير موجودة");
                cashBox.Balance += net;
                cashBox.UpdatedBy = username;
                cashBox.UpdatedAt = DateTime.UtcNow;
                var bank = await context.BankAccounts.FindAsync(voucher.BankAccountId.Value)
                    ?? throw new InvalidOperationException("المصرف المرتبط بالسند غير موجود");
                if (bank.Balance < voucher.Amount)
                    throw new InvalidOperationException(
                        $"رصيد المصرف غير كافٍ لاسترجاع سند {voucher.VoucherNumber}");
                bank.Balance -= voucher.Amount;
                bank.UpdatedBy = username;
                bank.UpdatedAt = DateTime.UtcNow;
                break;
            }
        }
    }

    private async Task<string> GetNextDebtReceiptNumberAsync(AppDbContext context)
    {
        var branchId = _branchContext.RequireWriteBranchId();
        var lastVoucher = await context.Vouchers
            .IgnoreQueryFilters()
            .Where(v => v.BranchId == branchId && v.VoucherType == VoucherType.DebtReceipt)
            .OrderByDescending(v => v.Id)
            .FirstOrDefaultAsync();

        var nextNum = 1;
        if (lastVoucher?.VoucherNumber is { Length: > 3 } number &&
            int.TryParse(number.AsSpan(3), out var parsed))
            nextNum = parsed + 1;

        return $"DRC{nextNum:D6}";
    }

    private async Task<string> GetNextPaymentVoucherNumberAsync(AppDbContext context)
    {
        var branchId = _branchContext.RequireWriteBranchId();
        var lastVoucher = await context.Vouchers
            .IgnoreQueryFilters()
            .Where(v => v.BranchId == branchId && v.VoucherType == VoucherType.Payment)
            .OrderByDescending(v => v.Id)
            .FirstOrDefaultAsync();

        var nextNum = 1;
        if (lastVoucher?.VoucherNumber is { Length: > 3 } number &&
            int.TryParse(number.AsSpan(3), out var parsed))
            nextNum = parsed + 1;

        return $"PAY{nextNum:D6}";
    }

    private async Task<string> GetNextReceiptVoucherNumberAsync(AppDbContext context)
    {
        var branchId = _branchContext.RequireWriteBranchId();
        var lastVoucher = await context.Vouchers
            .IgnoreQueryFilters()
            .Where(v => v.BranchId == branchId && v.VoucherType == VoucherType.Receipt)
            .OrderByDescending(v => v.Id)
            .FirstOrDefaultAsync();

        var nextNum = 1;
        if (lastVoucher?.VoucherNumber is { Length: > 3 } number &&
            int.TryParse(number.AsSpan(3), out var parsed))
            nextNum = parsed + 1;

        return $"RCV{nextNum:D6}";
    }

    /// <summary>
    /// Frees the unique invoice number slot when soft-deleting so a replacement invoice can reuse the number.
    /// </summary>
    private static void ReleaseInvoiceNumberForSoftDelete(Invoice invoice)
    {
        const int maxLength = 50;
        var suffix = $"-D{invoice.Id}";
        var number = invoice.InvoiceNumber;

        if (number.EndsWith(suffix, StringComparison.Ordinal))
            return;

        var maxBaseLength = maxLength - suffix.Length;
        if (number.Length > maxBaseLength)
            number = number[..maxBaseLength];

        invoice.InvoiceNumber = number + suffix;
    }

    private static string RestoreInvoiceNumberFromSoftDelete(string invoiceNumber, int invoiceId)
    {
        var suffix = $"-D{invoiceId}";
        if (invoiceNumber.EndsWith(suffix, StringComparison.Ordinal))
            return invoiceNumber[..^suffix.Length];

        var idx = invoiceNumber.LastIndexOf("-D", StringComparison.Ordinal);
        if (idx <= 0) return invoiceNumber;
        var maybeId = invoiceNumber[(idx + 2)..];
        return int.TryParse(maybeId, out var parsed) && parsed == invoiceId
            ? invoiceNumber[..idx]
            : invoiceNumber;
    }

    /// <summary>
    /// خصم مخزون للبيع/الأقساط/التلف/مرتجع المشتريات مع احترام AllowNegativeStockSales.
    /// </summary>
    private async Task DecreaseWarehouseStockAsync(
        AppDbContext context,
        InvoiceType invoiceType,
        int warehouseId,
        int productId,
        decimal quantity,
        string? itemName,
        string username)
    {
        if (quantity <= 0)
            return;

        var stock = await context.WarehouseStocks
            .FirstOrDefaultAsync(s =>
                s.WarehouseId == warehouseId &&
                s.ProductId == productId);

        var label = string.IsNullOrWhiteSpace(itemName) ? $"#{productId}" : itemName.Trim();

        if (stock is not null)
        {
            var next = stock.Quantity - quantity;
            if (next < 0
                && IsNegativeStockEligibleDecrease(invoiceType)
                && !AllowNegativeStockSales)
            {
                throw new InvalidOperationException(
                    $"الكمية المطلوبة من «{label}» تتجاوز الرصيد المتاح ({stock.Quantity:N0}) في المخزن");
            }

            stock.Quantity = next;
            stock.UpdatedBy = username;
            stock.UpdatedAt = DateTime.UtcNow;
            return;
        }

        if (invoiceType == InvoiceType.PurchaseReturn)
        {
            throw new InvalidOperationException(
                $"لا يوجد رصيد كافٍ لإرجاع المنتج ({label}) من المخزن");
        }

        if (IsNegativeStockEligibleDecrease(invoiceType))
        {
            if (!AllowNegativeStockSales)
            {
                throw new InvalidOperationException(
                    $"لا يوجد رصيد للمنتج «{label}» في المخزن");
            }

            var unitCost = await ResolveUnitCostForNewStockAsync(context, productId);
            await context.WarehouseStocks.AddAsync(new WarehouseStock
            {
                WarehouseId = warehouseId,
                ProductId = productId,
                Quantity = -quantity,
                UnitCost = unitCost,
                CreatedBy = username,
                CreatedAt = DateTime.UtcNow
            });
        }

        // Damage بدون صف مخزون: الإبقاء على السلوك السابق (لا إنشاء صامت)
    }

    private static async Task<decimal> ResolveUnitCostForNewStockAsync(AppDbContext context, int productId)
    {
        var fromStock = await context.WarehouseStocks.AsNoTracking()
            .Where(s => s.ProductId == productId && s.UnitCost > 0)
            .OrderByDescending(s => s.UpdatedAt ?? s.CreatedAt)
            .Select(s => (decimal?)s.UnitCost)
            .FirstOrDefaultAsync();
        if (fromStock is > 0)
            return fromStock.Value;

        var fromPrice = await context.ProductPrices.AsNoTracking()
            .Where(p => p.ProductId == productId && p.PurchasePrice > 0)
            .OrderByDescending(p => p.UpdatedAt ?? p.CreatedAt)
            .Select(p => (decimal?)p.PurchasePrice)
            .FirstOrDefaultAsync();
        return fromPrice ?? 0m;
    }

    public async Task<IReadOnlyDictionary<int, decimal>> GetLastPositiveUnitPricesAsync(CancellationToken ct = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        var rows = await context.InvoiceItems
            .AsNoTracking()
            .Where(i => i.ProductId != null && i.UnitPrice > 0)
            .GroupBy(i => i.ProductId!.Value)
            .Select(g => new
            {
                ProductId = g.Key,
                UnitPrice = g.OrderByDescending(i => i.Id).Select(i => i.UnitPrice).FirstOrDefault()
            })
            .ToListAsync(ct);

        return rows.ToDictionary(r => r.ProductId, r => r.UnitPrice);
    }

    public async Task<IReadOnlyList<Invoice>> GetRecentSalesAsync(int take, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 50);
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        return await context.Invoices
            .AsNoTracking()
            .Where(i => i.InvoiceType == InvoiceType.Sale && i.HoldStatus != InvoiceHoldStatus.Held)
            .OrderByDescending(i => i.Date)
            .ThenByDescending(i => i.Id)
            .Take(take)
            .ToListAsync(ct);
    }
}
