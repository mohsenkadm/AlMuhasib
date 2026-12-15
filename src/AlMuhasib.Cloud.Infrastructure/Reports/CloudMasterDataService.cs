using AlMuhasib.Cloud.Application.Abstractions;
using AlMuhasib.Cloud.Application.Models;
using AlMuhasib.Cloud.Core.Entities;
using AlMuhasib.Cloud.Core.Interfaces;
using AlMuhasib.Cloud.Infrastructure.Data;
using AlMuhasib.Core;
using AlMuhasib.Core.Enums;
using AlMuhasib.Sync;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Cloud.Infrastructure.Reports;

public sealed class CloudMasterDataService : ICloudMasterDataService
{
    private readonly CloudDbContext _db;
    private readonly ITenantContext _tenantContext;

    public CloudMasterDataService(CloudDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    private int RequireTenantId()
    {
        var tid = _tenantContext.TenantId;
        if (tid is null || tid.Value <= 0)
            throw new InvalidOperationException("Tenant context is required");
        return tid.Value;
    }

    private IQueryable<T> Scoped<T>() where T : CloudBaseEntity =>
        _db.Set<T>().AsNoTracking().ForTenant(RequireTenantId());

    public async Task<MasterDataBundle> GetAllAsync(CancellationToken ct = default) => new()
    {
        Categories = await GetCategoriesAsync(ct: ct),
        Products = await GetProductsAsync(ct: ct),
        PricingTypes = await GetPricingTypesAsync(ct: ct),
        Customers = await GetCustomersAsync(ct: ct),
        Suppliers = await GetSuppliersAsync(ct: ct),
        Warehouses = await GetWarehousesAsync(ct: ct),
        CashBoxes = await GetCashBoxesAsync(ct: ct),
        BankAccounts = await GetBankAccountsAsync(ct: ct),
        ExpenseTypes = await GetExpenseTypesAsync(ct: ct),
        Investors = await GetInvestorsAsync(ct: ct),
        BusinessSettings = await GetBusinessSettingsAsync(ct)
    };

    public Task<List<LookupItem>> GetCategoriesAsync(string? search = null, CancellationToken ct = default)
    {
        var query = Scoped<CloudCategory>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(c => EF.Functions.Like(c.Name, term));
        }

        return query.OrderBy(c => c.Name)
            .Select(c => new LookupItem { Id = c.Id, SyncId = c.SyncId, Name = c.Name })
            .ToListAsync(ct);
    }

    public async Task<List<ProductLookupItem>> GetProductsAsync(
        string? search = null, Guid? categorySyncId = null, string? barcode = null, CancellationToken ct = default)
    {
        var query = Scoped<CloudProduct>();
        if (categorySyncId.HasValue)
            query = query.Where(p => p.Category.SyncId == categorySyncId.Value);
        if (!string.IsNullOrWhiteSpace(barcode))
        {
            var code = barcode.Trim();
            var prefix = code + "|";
            var suffix = "|" + code;
            var middle = "|" + code + "|";
            query = query.Where(p => p.Barcode != null && (
                p.Barcode == code
                || p.Barcode.StartsWith(prefix)
                || p.Barcode.EndsWith(suffix)
                || p.Barcode.Contains(middle)));
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(p =>
                EF.Functions.Like(p.Name, term) ||
                (p.Barcode != null && EF.Functions.Like(p.Barcode, term)) ||
                (p.ScientificName != null && EF.Functions.Like(p.ScientificName, term)));
        }

        // Single-branch: visible if linked to branch OR has no ProductBranch rows (legacy = all branches).
        if (_tenantContext is { IsAllBranchesMode: false, BranchId: > 0 } branchCtx)
        {
            var branchId = branchCtx.BranchId!.Value;
            var tid = _tenantContext.TenantId!.Value;
            query = query.Where(p =>
                _db.ProductBranches.Any(pb => pb.TenantId == tid && pb.ProductId == p.Id && pb.BranchId == branchId)
                || !_db.ProductBranches.Any(pb => pb.TenantId == tid && pb.ProductId == p.Id));
        }

        var products = await query.OrderBy(p => p.Name)
            .Select(p => new ProductLookupItem
            {
                Id = p.Id,
                SyncId = p.SyncId,
                Name = p.Name,
                Barcode = p.Barcode,
                ScientificName = p.ScientificName,
                UsageInstructions = p.UsageInstructions,
                CategorySyncId = p.Category.SyncId,
                CategoryName = p.Category.Name
            })
            .ToListAsync(ct);

        if (products.Count == 0)
            return products;

        var productIds = products.Select(p => p.Id).ToHashSet();
        var prices = await Scoped<CloudProductPrice>()
            .Where(p => productIds.Contains(p.ProductId))
            .Select(p => new
            {
                p.ProductId,
                Item = new ProductPriceLookupItem
                {
                    SyncId = p.SyncId,
                    ProductSyncId = p.Product.SyncId,
                    ProductName = p.Product.Name,
                    PricingTypeSyncId = p.PricingType.SyncId,
                    PricingTypeName = p.PricingType.Name,
                    IsDefaultPricingType = p.PricingType.IsDefault,
                    SalePrice = p.SalePrice,
                    SalePriceUsd = p.SalePriceUsd,
                    PurchasePrice = p.PurchasePrice,
                    PurchasePriceUsd = p.PurchasePriceUsd
                }
            })
            .ToListAsync(ct);

        var byProduct = prices.GroupBy(p => p.ProductId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Item).OrderByDescending(x => x.IsDefaultPricingType).ThenBy(x => x.PricingTypeName).ToList());

        foreach (var product in products)
            product.Prices = byProduct.GetValueOrDefault(product.Id) ?? [];

        return products;
    }

    public async Task<List<PricingTypeLookupItem>> GetPricingTypesAsync(string? search = null, CancellationToken ct = default)
    {
        await EnsureDefaultPricingDataAsync(ct);

        var query = Scoped<CloudPricingType>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(t => EF.Functions.Like(t.Name, term));
        }

        return await query.OrderByDescending(t => t.IsDefault).ThenBy(t => t.Name)
            .Select(t => new PricingTypeLookupItem
            {
                Id = t.Id,
                SyncId = t.SyncId,
                Name = t.Name,
                IsDefault = t.IsDefault,
                IsActive = t.IsActive
            })
            .ToListAsync(ct);
    }

    public async Task<List<ProductPriceLookupItem>> GetProductPricesAsync(
        Guid? productSyncId = null, Guid? pricingTypeSyncId = null, CancellationToken ct = default)
    {
        var query = Scoped<CloudProductPrice>();
        if (productSyncId.HasValue)
            query = query.Where(p => p.Product.SyncId == productSyncId.Value);
        if (pricingTypeSyncId.HasValue)
            query = query.Where(p => p.PricingType.SyncId == pricingTypeSyncId.Value);

        return await query
            .OrderBy(p => p.Product.Name)
            .ThenByDescending(p => p.PricingType.IsDefault)
            .ThenBy(p => p.PricingType.Name)
            .Select(p => new ProductPriceLookupItem
            {
                SyncId = p.SyncId,
                ProductSyncId = p.Product.SyncId,
                ProductName = p.Product.Name,
                PricingTypeSyncId = p.PricingType.SyncId,
                PricingTypeName = p.PricingType.Name,
                IsDefaultPricingType = p.PricingType.IsDefault,
                SalePrice = p.SalePrice,
                SalePriceUsd = p.SalePriceUsd,
                PurchasePrice = p.PurchasePrice,
                PurchasePriceUsd = p.PurchasePriceUsd
            })
            .ToListAsync(ct);
    }

    public async Task<BusinessSettingsDto> GetBusinessSettingsAsync(CancellationToken ct = default)
    {
        var settings = await EnsureBusinessSettingsAsync(ct);
        return new BusinessSettingsDto
        {
            SyncId = settings.SyncId,
            ProductPricingEnabled = settings.ProductPricingEnabled,
            UpdateProductPriceOnPurchase = settings.UpdateProductPriceOnPurchase,
            PeriodLockEnabled = settings.PeriodLockEnabled,
            LockedThroughDate = settings.LockedThroughDate,
            MultiCurrencyEnabled = settings.MultiCurrencyEnabled
        };
    }

    public async Task<List<LookupItem>> GetCustomersAsync(string? search = null, CancellationToken ct = default)
    {
        var query = Scoped<CloudCustomer>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(c =>
                EF.Functions.Like(c.Name, term) ||
                (c.Phone != null && EF.Functions.Like(c.Phone, term)) ||
                (c.FileNumber != null && EF.Functions.Like(c.FileNumber, term)));
        }

        var customers = await query.OrderBy(c => c.Name)
            .Select(c => new LookupItem
            {
                Id = c.Id,
                SyncId = c.SyncId,
                Name = c.Name,
                Extra = c.Phone,
                FileNumber = c.FileNumber,
                MaxCreditLimit = c.MaxCreditLimit
            })
            .ToListAsync(ct);

        if (customers.Count == 0)
            return customers;

        var customerIds = customers.Select(c => c.Id).ToList();

        var creditRows = await Scoped<CloudInvoice>()
            .Where(i => i.CustomerId != null && customerIds.Contains(i.CustomerId.Value) &&
                        i.PaymentMethod == PaymentMethod.Credit)
            .GroupBy(i => new { CustomerId = i.CustomerId!.Value, i.Currency })
            .Select(g => new { g.Key.CustomerId, g.Key.Currency, Remaining = g.Sum(i => i.RemainingAmount) })
            .ToListAsync(ct);

        var planRows = await Scoped<CloudInstallmentPlan>()
            .Where(p => customerIds.Contains(p.CustomerId))
            .Select(p => new { p.Id, p.CustomerId })
            .ToListAsync(ct);
        var planIds = planRows.Select(p => p.Id).ToList();
        var installmentRows = planIds.Count == 0
            ? []
            : await Scoped<CloudInstallment>()
                .Where(i => planIds.Contains(i.InstallmentPlanId) &&
                            i.Status != InstallmentStatus.Paid)
                .GroupBy(i => new { i.InstallmentPlanId, Currency = i.InstallmentPlan!.Invoice!.Currency })
                .Select(g => new { PlanId = g.Key.InstallmentPlanId, g.Key.Currency, Remaining = g.Sum(i => i.RemainingAmount) })
                .ToListAsync(ct);

        var installmentByCustomerCurrency = planRows
            .SelectMany(p => installmentRows
                .Where(x => x.PlanId == p.Id)
                .Select(x => new { p.CustomerId, x.Currency, x.Remaining }))
            .GroupBy(x => (x.CustomerId, x.Currency))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Remaining));

        var voucherRows = await Scoped<CloudVoucher>()
            .Where(v => v.CustomerId != null && customerIds.Contains(v.CustomerId.Value) &&
                        (v.VoucherType == VoucherType.Receipt || v.VoucherType == VoucherType.DebtReceipt ||
                         v.VoucherType == VoucherType.Payment))
            .Select(v => new
            {
                CustomerId = v.CustomerId!.Value,
                v.VoucherType, v.Currency, v.Amount, v.Notes,
                v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                v.SupplierId, v.InvoiceId, v.InstallmentId
            })
            .ToListAsync(ct);
        var voucherEffects = voucherRows.Select(v =>
        {
            var effect = VoucherSettlementMath.DescribeForReport(new VoucherBalanceInput(
                v.VoucherType, v.Currency, v.Amount, v.Notes,
                v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount,
                true, v.SupplierId != null, false),
                v.InvoiceId.HasValue || v.InstallmentId.HasValue);
            return (v.CustomerId, effect.Currency, effect.UnappliedCredit, effect.CustomerDebit);
        }).ToList();

        var creditByKey = creditRows.ToDictionary(x => (x.CustomerId, x.Currency), x => x.Remaining);
        var unappliedByKey = voucherEffects
            .GroupBy(x => (x.CustomerId, x.Currency))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.UnappliedCredit));
        var debitByKey = voucherEffects
            .GroupBy(x => (x.CustomerId, x.Currency))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.CustomerDebit));

        decimal BalanceFor(int customerId, AccountingCurrency currency)
        {
            creditByKey.TryGetValue((customerId, currency), out var credit);
            installmentByCustomerCurrency.TryGetValue((customerId, currency), out var inst);
            unappliedByKey.TryGetValue((customerId, currency), out var unapplied);
            debitByKey.TryGetValue((customerId, currency), out var debit);
            return CustomerBalanceHelper.ComputeOutstandingBalance(credit, inst, 0, unapplied, debit);
        }

        foreach (var customer in customers)
        {
            var balanceIqd = BalanceFor(customer.Id, AccountingCurrency.IQD);
            var balanceUsd = BalanceFor(customer.Id, AccountingCurrency.USD);
            customer.BalanceIqd = balanceIqd;
            customer.BalanceUsd = balanceUsd;
            // Backward compatible: Balance remains IQD.
            customer.Balance = balanceIqd;
        }

        return customers;
    }

    public Task<List<LookupItem>> GetSuppliersAsync(string? search = null, CancellationToken ct = default)
    {
        var query = Scoped<CloudSupplier>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(s =>
                EF.Functions.Like(s.Name, term) ||
                (s.Phone != null && EF.Functions.Like(s.Phone, term)));
        }

        return query.OrderBy(s => s.Name)
            .Select(s => new LookupItem { Id = s.Id, SyncId = s.SyncId, Name = s.Name, Extra = s.Phone })
            .ToListAsync(ct);
    }

    public Task<List<LookupItem>> GetWarehousesAsync(string? search = null, CancellationToken ct = default)
    {
        var query = Scoped<CloudWarehouse>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(w => EF.Functions.Like(w.Name, term));
        }

        return query.OrderBy(w => w.Name)
            .Select(w => new LookupItem { Id = w.Id, SyncId = w.SyncId, Name = w.Name })
            .ToListAsync(ct);
    }

    public Task<List<LookupItem>> GetCashBoxesAsync(string? search = null, CancellationToken ct = default)
    {
        var query = Scoped<CloudCashBox>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(c => EF.Functions.Like(c.Name, term));
        }

        return query.OrderBy(c => c.Name)
            .Select(c => new LookupItem
            {
                Id = c.Id,
                SyncId = c.SyncId,
                Name = c.Name,
                Extra = c.Currency.ToString(),
                Balance = c.Balance
            })
            .ToListAsync(ct);
    }

    public Task<List<LookupItem>> GetBankAccountsAsync(string? search = null, CancellationToken ct = default)
    {
        var query = Scoped<CloudBankAccount>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(b => EF.Functions.Like(b.Name, term));
        }

        return query.OrderBy(b => b.Name)
            .Select(b => new LookupItem
            {
                Id = b.Id,
                SyncId = b.SyncId,
                Name = b.Name,
                Extra = b.Currency.ToString(),
                Balance = b.Balance
            })
            .ToListAsync(ct);
    }

    public Task<List<LookupItem>> GetExpenseTypesAsync(string? search = null, CancellationToken ct = default)
    {
        var query = Scoped<CloudExpenseType>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(e => EF.Functions.Like(e.Name, term));
        }

        return query.OrderBy(e => e.Name)
            .Select(e => new LookupItem { Id = e.Id, SyncId = e.SyncId, Name = e.Name })
            .ToListAsync(ct);
    }

    public Task<List<LookupItem>> GetInvestorsAsync(string? search = null, CancellationToken ct = default)
    {
        var query = Scoped<CloudInvestor>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(i =>
                EF.Functions.Like(i.Name, term) ||
                (i.Phone != null && EF.Functions.Like(i.Phone, term)));
        }

        return query.OrderBy(i => i.Name)
            .Select(i => new LookupItem { Id = i.Id, SyncId = i.SyncId, Name = i.Name })
            .ToListAsync(ct);
    }

    public Task<int?> ResolveIdBySyncIdAsync(string entityType, Guid syncId, CancellationToken ct = default) =>
        entityType.ToLowerInvariant() switch
        {
            "category" => ResolveAsync(_db.Categories, syncId, ct),
            "product" => ResolveAsync(_db.Products, syncId, ct),
            "pricingtype" => ResolveAsync(_db.PricingTypes, syncId, ct),
            "productprice" => ResolveAsync(_db.ProductPrices, syncId, ct),
            "customer" => ResolveAsync(_db.Customers, syncId, ct),
            "supplier" => ResolveAsync(_db.Suppliers, syncId, ct),
            "warehouse" => ResolveAsync(_db.Warehouses, syncId, ct),
            "cashbox" => ResolveAsync(_db.CashBoxes, syncId, ct),
            "bankaccount" => ResolveAsync(_db.BankAccounts, syncId, ct),
            "expensetype" => ResolveAsync(_db.ExpenseTypes, syncId, ct),
            "investor" => ResolveAsync(_db.Investors, syncId, ct),
            _ => Task.FromResult<int?>(null)
        };

    public Task<Guid?> ResolveSyncIdByIdAsync(string entityType, int id, CancellationToken ct = default) =>
        entityType.ToLowerInvariant() switch
        {
            "category" => ResolveSyncAsync(_db.Categories, id, ct),
            "product" => ResolveSyncAsync(_db.Products, id, ct),
            "pricingtype" => ResolveSyncAsync(_db.PricingTypes, id, ct),
            "productprice" => ResolveSyncAsync(_db.ProductPrices, id, ct),
            "customer" => ResolveSyncAsync(_db.Customers, id, ct),
            "supplier" => ResolveSyncAsync(_db.Suppliers, id, ct),
            "warehouse" => ResolveSyncAsync(_db.Warehouses, id, ct),
            "cashbox" => ResolveSyncAsync(_db.CashBoxes, id, ct),
            "bankaccount" => ResolveSyncAsync(_db.BankAccounts, id, ct),
            "expensetype" => ResolveSyncAsync(_db.ExpenseTypes, id, ct),
            "investor" => ResolveSyncAsync(_db.Investors, id, ct),
            _ => Task.FromResult<Guid?>(null)
        };

    private int? TryWriteBranchId() =>
        _tenantContext is { IsAllBranchesMode: false, BranchId: > 0 }
            ? _tenantContext.BranchId
            : null;

    private async Task EnsureDefaultPricingDataAsync(CancellationToken ct)
    {
        await EnsureBusinessSettingsAsync(ct);

        var tenantId = RequireTenantId();
        var branchId = TryWriteBranchId();
        // AllBranches / unbound: do not mutate another branch's pricing defaults.
        if (branchId is not > 0)
            return;

        var hasDefault = await _db.PricingTypes.IgnoreQueryFilters()
            .AnyAsync(t => t.TenantId == tenantId && t.BranchId == branchId && !t.IsDeleted && t.IsDefault, ct);
        if (hasDefault)
            return;

        var bySync = await _db.PricingTypes.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t =>
                t.TenantId == tenantId && t.BranchId == branchId && !t.IsDeleted
                && t.SyncId == ProductPricingSyncIds.DefaultPricingType, ct);
        if (bySync is not null)
        {
            bySync.IsDefault = true;
            bySync.IsActive = true;
            await _db.SaveChangesAsync(ct);
            return;
        }

        var byName = await _db.PricingTypes.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t =>
                t.TenantId == tenantId && t.BranchId == branchId && !t.IsDeleted && t.Name == "سعر مفرد", ct);
        if (byName is not null)
        {
            byName.IsDefault = true;
            byName.IsActive = true;
            await _db.SaveChangesAsync(ct);
            return;
        }

        _db.PricingTypes.Add(new CloudPricingType
        {
            TenantId = tenantId,
            BranchId = branchId.Value,
            SyncId = ProductPricingSyncIds.DefaultPricingType,
            Name = "سعر مفرد",
            IsDefault = true,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = "System"
        });
        await _db.SaveChangesAsync(ct);
    }

    private async Task<CloudBusinessSettings> EnsureBusinessSettingsAsync(CancellationToken ct)
    {
        var tenantId = RequireTenantId();
        var branchId = TryWriteBranchId();
        if (branchId is not > 0)
        {
            // Read path under AllBranches: return first allowed-branch settings via filtered query.
            var scoped = await _db.BusinessSettings.AsNoTracking()
                .ForTenant(tenantId)
                .OrderBy(s => s.Id)
                .FirstOrDefaultAsync(ct);
            if (scoped is not null)
                return scoped;
            throw new InvalidOperationException("Branch context is required to create business settings.");
        }

        var existing = await _db.BusinessSettings
            .IgnoreQueryFilters()
            .Where(s => !s.IsDeleted && s.TenantId == tenantId && s.BranchId == branchId)
            .OrderBy(s => s.Id)
            .FirstOrDefaultAsync(ct);
        if (existing is not null)
            return existing;

        var settings = new CloudBusinessSettings
        {
            TenantId = tenantId,
            BranchId = branchId.Value,
            SyncId = ProductPricingSyncIds.BusinessSettings,
            ProductPricingEnabled = true,
            UpdateProductPriceOnPurchase = false,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = "System"
        };
        _db.BusinessSettings.Add(settings);
        await _db.SaveChangesAsync(ct);
        return settings;
    }

    private async Task<int?> ResolveAsync<T>(DbSet<T> set, Guid syncId, CancellationToken ct)
        where T : CloudBaseEntity
    {
        var tenantId = RequireTenantId();
        return await set.AsNoTracking()
            .ForTenant(tenantId)
            .Where(e => e.SyncId == syncId)
            .Select(e => (int?)e.Id)
            .FirstOrDefaultAsync(ct);
    }

    private async Task<Guid?> ResolveSyncAsync<T>(DbSet<T> set, int id, CancellationToken ct)
        where T : CloudBaseEntity
    {
        var tenantId = RequireTenantId();
        return await set.AsNoTracking()
            .ForTenant(tenantId)
            .Where(e => e.Id == id)
            .Select(e => (Guid?)e.SyncId)
            .FirstOrDefaultAsync(ct);
    }
}
