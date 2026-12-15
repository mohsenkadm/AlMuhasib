using AlMuhasib.Cloud.Core.Entities;
using AlMuhasib.Cloud.Core.Interfaces;
using AlMuhasib.Cloud.Infrastructure.Data;
using AlMuhasib.Cloud.Infrastructure.Mobile;
using AlMuhasib.Core;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Sync.Dtos;
using AlMuhasib.Sync.Requests;
using AlMuhasib.Sync.Responses;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Cloud.Infrastructure.Services;

public sealed partial class SyncEngine : ISyncEngine
{
    private readonly CloudDbContext _db;
    private readonly ITenantContext? _tenantContext;
    private readonly Dictionary<Guid, int> _branchSyncCache = new();
    private int _mainBranchId;
    private HashSet<int> _allowedBranchIds = [];

    public SyncEngine(CloudDbContext db, ITenantContext? tenantContext = null)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    public async Task<SyncPushResponse> PushAsync(int tenantId, SyncPushRequest request, CancellationToken ct = default)
    {
        // Sync maps Branch via SyncId; bypass EF filter but still enforce AllowedBranchIds in Resolve/Pull.
        _db.BypassBranchFilter = true;
        try
        {
        var tenantType = await _db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.ApplicationSystemType)
            .FirstOrDefaultAsync(ct);

        // Non-accounting verticals also inherit CloudBaseEntity.BranchId — must resolve Main
        // before upserts. Desktop car/hotel/… clients do not send BranchSyncId.
        await EnsureBranchScopeAsync(tenantId, tenantType, ct);

        if (tenantType == (int)ApplicationSystemType.HotelManagement)
            return await PushHotelAsync(tenantId, request, ct);
        if (tenantType == (int)ApplicationSystemType.CarContracts)
            return await PushCarAsync(tenantId, request, ct);
        if (tenantType == (int)ApplicationSystemType.CarTrading)
            return await PushCarTradeAsync(tenantId, request, ct);
        if (tenantType == (int)ApplicationSystemType.RealEstateContracts)
            return await PushRealEstateAsync(tenantId, request, ct);
        if (tenantType == (int)ApplicationSystemType.GoldShop)
            return await PushGoldShopAsync(tenantId, request, ct);

        var resolver = new SyncIdResolver(_db, tenantId, _allowedBranchIds);
        var response = new SyncPushResponse { ServerTime = DateTime.UtcNow };
        var accepted = 0;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            // Branches first — other entities resolve BranchSyncId against this cache.
            foreach (var dto in request.Data.Branches)
                accepted += await UpsertBranchAsync(tenantId, dto, response, ct);
            await _db.SaveChangesAsync(ct);
            await EnsureBranchCacheAsync(tenantId, ct);
            await RefreshAllowedBranchesAsync(tenantId, ct);

            foreach (var dto in request.Data.Categories)
                accepted += await UpsertCategoryAsync(tenantId, dto, response, ct);
            await _db.SaveChangesAsync(ct);
            await ApplyCategoryVisibleBranchesAsync(tenantId, request.Data.Categories, response, ct);
            await _db.SaveChangesAsync(ct);

            foreach (var dto in request.Data.Products)
            {
                var categoryId = await resolver.ResolveCategoryAsync(dto.CategorySyncId, ct);
                if (categoryId is null) { AddConflict(response, "Product", dto.SyncId, "Category not found"); continue; }
                accepted += await UpsertProductAsync(tenantId, dto, categoryId.Value, response, ct);
            }
            await FlushAndCacheAsync(_db.Products, tenantId, request.Data.Products.Select(p => p.SyncId), resolver, ct);
            await ApplyProductVisibleBranchesAsync(tenantId, request.Data.Products, response, ct);
            await _db.SaveChangesAsync(ct);

            foreach (var dto in request.Data.PricingTypes)
                accepted += await UpsertPricingTypeAsync(tenantId, dto, response, ct);
            await FlushAndCacheAsync(_db.PricingTypes, tenantId, request.Data.PricingTypes.Select(p => p.SyncId), resolver, ct);

            foreach (var dto in request.Data.ProductPrices)
            {
                var productId = await resolver.ResolveProductAsync(dto.ProductSyncId, ct);
                var pricingTypeId = await resolver.ResolvePricingTypeAsync(dto.PricingTypeSyncId, ct);
                if (productId is null || pricingTypeId is null) { AddConflict(response, "ProductPrice", dto.SyncId, "FK not found"); continue; }
                accepted += await UpsertProductPriceAsync(tenantId, dto, productId.Value, pricingTypeId.Value, response, ct);
            }

            foreach (var dto in request.Data.BusinessSettings)
                accepted += await UpsertBusinessSettingsAsync(tenantId, dto, response, ct);
            foreach (var dto in request.Data.ExchangeRates)
                accepted += await UpsertExchangeRateAsync(tenantId, dto, response, ct);

            foreach (var dto in request.Data.Warehouses)
                accepted += await UpsertWarehouseAsync(tenantId, dto, response, ct);

            foreach (var dto in request.Data.Customers)
                accepted += await UpsertCustomerAsync(tenantId, dto, response, ct);

            foreach (var dto in request.Data.Suppliers)
                accepted += await UpsertSupplierAsync(tenantId, dto, response, ct);

            foreach (var dto in request.Data.CashBoxes)
                accepted += await UpsertCashBoxAsync(tenantId, dto, response, ct);

            foreach (var dto in request.Data.BankAccounts)
                accepted += await UpsertBankAccountAsync(tenantId, dto, response, ct);

            foreach (var dto in request.Data.Investors)
                accepted += await UpsertInvestorAsync(tenantId, dto, response, ct);

            foreach (var dto in request.Data.ExpenseTypes)
                accepted += await UpsertExpenseTypeAsync(tenantId, dto, response, ct);

            foreach (var dto in request.Data.PrintBrandingSettings)
                accepted += await UpsertPrintBrandingAsync(tenantId, dto, response, ct);

            await _db.SaveChangesAsync(ct);
            await FlushAndCacheAsync(_db.Warehouses, tenantId, request.Data.Warehouses.Select(w => w.SyncId), resolver, ct);
            await FlushAndCacheAsync(_db.Customers, tenantId, request.Data.Customers.Select(c => c.SyncId), resolver, ct);
            await FlushAndCacheAsync(_db.Suppliers, tenantId, request.Data.Suppliers.Select(s => s.SyncId), resolver, ct);
            await FlushAndCacheAsync(_db.CashBoxes, tenantId, request.Data.CashBoxes.Select(c => c.SyncId), resolver, ct);
            await FlushAndCacheAsync(_db.BankAccounts, tenantId, request.Data.BankAccounts.Select(b => b.SyncId), resolver, ct);
            await FlushAndCacheAsync(_db.Investors, tenantId, request.Data.Investors.Select(i => i.SyncId), resolver, ct);
            await FlushAndCacheAsync(_db.ExpenseTypes, tenantId, request.Data.ExpenseTypes.Select(e => e.SyncId), resolver, ct);

            foreach (var dto in request.Data.WarehouseStocks)
            {
                var warehouseId = await resolver.ResolveWarehouseAsync(dto.WarehouseSyncId, ct);
                var productId = await resolver.ResolveProductAsync(dto.ProductSyncId, ct);
                if (warehouseId is null || productId is null) { AddConflict(response, "WarehouseStock", dto.SyncId, "FK not found"); continue; }
                accepted += await UpsertWarehouseStockAsync(tenantId, dto, warehouseId.Value, productId.Value, response, ct);
            }

            foreach (var dto in request.Data.WarehouseTransfers)
            {
                var fromWarehouseId = await resolver.ResolveWarehouseAsync(dto.FromWarehouseSyncId, ct);
                var toWarehouseId = await resolver.ResolveWarehouseAsync(dto.ToWarehouseSyncId, ct);
                if (fromWarehouseId is null || toWarehouseId is null) { AddConflict(response, "WarehouseTransfer", dto.SyncId, "FK not found"); continue; }
                accepted += await UpsertWarehouseTransferAsync(tenantId, dto, fromWarehouseId.Value, toWarehouseId.Value, response, ct);
            }
            await FlushAndCacheAsync(_db.WarehouseTransfers, tenantId, request.Data.WarehouseTransfers.Select(t => t.SyncId), resolver, ct);

            foreach (var dto in request.Data.WarehouseTransferItems)
            {
                var transferId = await resolver.ResolveWarehouseTransferAsync(dto.WarehouseTransferSyncId, ct);
                if (transferId is null) { AddConflict(response, "WarehouseTransferItem", dto.SyncId, "WarehouseTransfer not found"); continue; }
                var productId = await resolver.ResolveProductAsync(dto.ProductSyncId, ct);
                if (productId is null) { AddConflict(response, "WarehouseTransferItem", dto.SyncId, "FK not found"); continue; }
                accepted += await UpsertWarehouseTransferItemAsync(tenantId, dto, transferId.Value, productId.Value, response, ct);
            }

            foreach (var dto in request.Data.Invoices)
            {
                var warehouseId = await resolver.ResolveWarehouseAsync(dto.WarehouseSyncId, ct);
                if (warehouseId is null) { AddConflict(response, "Invoice", dto.SyncId, "Warehouse not found"); continue; }
                var customerId = await resolver.ResolveCustomerAsync(dto.CustomerSyncId, ct);
                var supplierId = await resolver.ResolveSupplierAsync(dto.SupplierSyncId, ct);
                var cashBoxId = await resolver.ResolveCashBoxAsync(dto.CashBoxSyncId, ct);
                accepted += await UpsertInvoiceAsync(tenantId, dto, warehouseId.Value, customerId, supplierId, cashBoxId, response, ct);
            }
            await FlushAndCacheAsync(_db.Invoices, tenantId, request.Data.Invoices.Select(i => i.SyncId), resolver, ct);

            foreach (var dto in request.Data.InvoiceItems)
            {
                var invoiceId = await resolver.ResolveInvoiceAsync(dto.InvoiceSyncId, ct);
                if (invoiceId is null) { AddConflict(response, "InvoiceItem", dto.SyncId, "Invoice not found"); continue; }
                var productId = await resolver.ResolveProductAsync(dto.ProductSyncId, ct);
                var pricingTypeId = await resolver.ResolvePricingTypeAsync(dto.PricingTypeSyncId, ct);
                accepted += await UpsertInvoiceItemAsync(tenantId, dto, invoiceId.Value, productId, pricingTypeId, response, ct);
            }

            foreach (var dto in request.Data.InstallmentPlans)
            {
                var invoiceId = await resolver.ResolveInvoiceAsync(dto.InvoiceSyncId, ct);
                var customerId = await resolver.ResolveCustomerAsync(dto.CustomerSyncId, ct);
                if (invoiceId is null || customerId is null) { AddConflict(response, "InstallmentPlan", dto.SyncId, "FK not found"); continue; }
                accepted += await UpsertInstallmentPlanAsync(tenantId, dto, invoiceId.Value, customerId.Value, response, ct);
            }
            await FlushAndCacheAsync(_db.InstallmentPlans, tenantId, request.Data.InstallmentPlans.Select(p => p.SyncId), resolver, ct);

            foreach (var dto in request.Data.Installments)
            {
                var planId = await resolver.ResolveInstallmentPlanAsync(dto.InstallmentPlanSyncId, ct);
                if (planId is null)
                {
                    AddConflict(response, "Installment", dto.SyncId,
                        dto.InstallmentPlanSyncId == Guid.Empty
                            ? "Plan not found (InstallmentPlanSyncId is empty)"
                            : $"Plan not found (InstallmentPlanSyncId={dto.InstallmentPlanSyncId:D})");
                    continue;
                }
                var cashBoxId = await resolver.ResolveCashBoxAsync(dto.CashBoxSyncId, ct);
                accepted += await UpsertInstallmentAsync(tenantId, dto, planId.Value, cashBoxId, response, ct);
            }

            foreach (var dto in request.Data.Vouchers)
            {
                var cashBoxId = await resolver.ResolveCashBoxAsync(dto.CashBoxSyncId, ct);
                if (cashBoxId is null) { AddConflict(response, "Voucher", dto.SyncId, "CashBox not found"); continue; }
                var customerId = await resolver.ResolveCustomerAsync(dto.CustomerSyncId, ct);
                var supplierId = await resolver.ResolveSupplierAsync(dto.SupplierSyncId, ct);
                var investorId = await resolver.ResolveInvestorAsync(dto.InvestorSyncId, ct);
                var bankId = await resolver.ResolveBankAccountAsync(dto.BankAccountSyncId, ct);
                var linkedInvoiceId = await resolver.ResolveInvoiceAsync(dto.InvoiceSyncId, ct);
                var linkedInstallmentId = await resolver.ResolveInstallmentAsync(dto.InstallmentSyncId, ct);
                accepted += await UpsertVoucherAsync(
                    tenantId, dto, cashBoxId.Value, customerId, supplierId, investorId, bankId,
                    linkedInvoiceId, linkedInstallmentId, response, ct);
            }

            foreach (var dto in request.Data.Expenses)
            {
                var typeId = await resolver.ResolveExpenseTypeAsync(dto.ExpenseTypeSyncId, ct);
                var cashBoxId = await resolver.ResolveCashBoxAsync(dto.CashBoxSyncId, ct);
                if (typeId is null || cashBoxId is null) { AddConflict(response, "Expense", dto.SyncId, "FK not found"); continue; }
                accepted += await UpsertExpenseAsync(tenantId, dto, typeId.Value, cashBoxId.Value, response, ct);
            }

            foreach (var dto in request.Data.Transfers)
            {
                var fromId = await resolver.ResolveTransferAccountAsync(dto.FromType, dto.FromSyncId, ct);
                var toId = await resolver.ResolveTransferAccountAsync(dto.ToType, dto.ToSyncId, ct);
                if (fromId == 0 || toId == 0) { AddConflict(response, "Transfer", dto.SyncId, "Account not found"); continue; }
                accepted += await UpsertTransferAsync(tenantId, dto, fromId, toId, response, ct);
            }

            foreach (var dto in request.Data.CurrencyExchanges)
            {
                var fromId = await resolver.ResolveCashBoxAsync(dto.FromCashBoxSyncId, ct);
                var toId = await resolver.ResolveCashBoxAsync(dto.ToCashBoxSyncId, ct);
                if (fromId is null || toId is null) { AddConflict(response, "CurrencyExchange", dto.SyncId, "CashBox not found"); continue; }
                accepted += await UpsertCurrencyExchangeAsync(tenantId, dto, fromId.Value, toId.Value, response, ct);
            }

            foreach (var dto in request.Data.InvestorTransactions)
            {
                var investorId = await resolver.ResolveInvestorAsync(dto.InvestorSyncId, ct);
                if (investorId is null) { AddConflict(response, "InvestorTransaction", dto.SyncId, "Investor not found"); continue; }
                accepted += await UpsertInvestorTransactionAsync(tenantId, dto, investorId.Value, response, ct);
            }

            foreach (var dto in request.Data.ProfitDistributions)
                accepted += await UpsertProfitDistributionAsync(tenantId, dto, response, ct);
            await FlushAndCacheAsync(_db.ProfitDistributions, tenantId, request.Data.ProfitDistributions.Select(d => d.SyncId), resolver, ct);

            foreach (var dto in request.Data.ProfitDistributionDetails)
            {
                var distId = await resolver.ResolveProfitDistributionAsync(dto.ProfitDistributionSyncId, ct);
                var investorId = await resolver.ResolveInvestorAsync(dto.InvestorSyncId, ct);
                if (distId is null || investorId is null) { AddConflict(response, "ProfitDistributionDetail", dto.SyncId, "FK not found"); continue; }
                accepted += await UpsertProfitDistributionDetailAsync(tenantId, dto, distId.Value, investorId.Value, response, ct);
            }

            foreach (var dto in request.Data.CapitalEntries)
                accepted += await UpsertCapitalEntryAsync(tenantId, dto, response, ct);

            foreach (var dto in request.Data.CustomerAttachments)
            {
                var customerId = await resolver.ResolveCustomerAsync(dto.CustomerSyncId, ct);
                if (customerId is null) { AddConflict(response, "CustomerAttachment", dto.SyncId, "Customer not found"); continue; }
                accepted += await UpsertCustomerAttachmentAsync(tenantId, dto, customerId.Value, response, ct);
            }

            var tenant = await _db.Tenants.FindAsync([tenantId], ct);
            if (tenant is not null)
                tenant.LastSyncAt = DateTime.UtcNow;

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            response.AcceptedCount = accepted;
            response.RejectedCount = response.Conflicts.Count;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }

        return response;
        }
        finally
        {
            _db.BypassBranchFilter = false;
        }
    }

    public async Task<SyncPullResponse> PullAsync(int tenantId, SyncPullRequest request, CancellationToken ct = default)
    {
        _db.BypassBranchFilter = true;
        try
        {
        var tenantType = await _db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.ApplicationSystemType)
            .FirstOrDefaultAsync(ct);

        await EnsureBranchScopeAsync(tenantId, tenantType, ct);

        if (tenantType == (int)ApplicationSystemType.HotelManagement)
            return await PullHotelAsync(tenantId, request, ct);
        if (tenantType == (int)ApplicationSystemType.CarContracts)
            return await PullCarAsync(tenantId, request, ct);
        if (tenantType == (int)ApplicationSystemType.CarTrading)
            return await PullCarTradeAsync(tenantId, request, ct);
        if (tenantType == (int)ApplicationSystemType.RealEstateContracts)
            return await PullRealEstateAsync(tenantId, request, ct);
        if (tenantType == (int)ApplicationSystemType.GoldShop)
            return await PullGoldShopAsync(tenantId, request, ct);

        var since = request.Since ?? DateTime.MinValue;
        var bundle = new SyncDataBundle();

        bundle.Branches = await PullBranchesAsync(tenantId, since, ct);
        bundle.Categories = await PullCategoriesAsync(tenantId, since, ct);
        bundle.Products = await PullProductsAsync(tenantId, since, ct);
        bundle.PricingTypes = await PullEntitiesAsync(_db.PricingTypes, tenantId, since, MapPricingType, ct);
        bundle.ProductPrices = await PullProductPricesAsync(tenantId, since, ct);
        bundle.BusinessSettings = await PullEntitiesAsync(_db.BusinessSettings, tenantId, since, MapBusinessSettings, ct);
        bundle.ExchangeRates = await PullEntitiesAsync(_db.ExchangeRates, tenantId, since, MapExchangeRate, ct);
        bundle.Warehouses = await PullEntitiesAsync(_db.Warehouses, tenantId, since, MapWarehouse, ct);
        bundle.Customers = await PullEntitiesAsync(_db.Customers, tenantId, since, MapCustomer, ct);
        bundle.Suppliers = await PullEntitiesAsync(_db.Suppliers, tenantId, since, MapSupplier, ct);
        bundle.CashBoxes = await PullEntitiesAsync(_db.CashBoxes, tenantId, since, MapCashBox, ct);
        bundle.BankAccounts = await PullEntitiesAsync(_db.BankAccounts, tenantId, since, MapBankAccount, ct);
        bundle.Investors = await PullEntitiesAsync(_db.Investors, tenantId, since, MapInvestor, ct);
        bundle.ExpenseTypes = await PullEntitiesAsync(_db.ExpenseTypes, tenantId, since, MapExpenseType, ct);
        bundle.PrintBrandingSettings = await PullEntitiesAsync(_db.PrintBrandingSettings, tenantId, since, MapPrintBranding, ct);
        bundle.WarehouseStocks = await PullWarehouseStocksAsync(tenantId, since, ct);
        bundle.WarehouseTransfers = await PullWarehouseTransfersAsync(tenantId, since, ct);
        bundle.WarehouseTransferItems = await PullWarehouseTransferItemsAsync(tenantId, since, ct);
        bundle.Invoices = await PullInvoicesAsync(tenantId, since, ct);
        bundle.InvoiceItems = await PullInvoiceItemsAsync(tenantId, since, ct);
        bundle.InstallmentPlans = await PullInstallmentPlansAsync(tenantId, since, ct);
        bundle.Installments = await PullInstallmentsAsync(tenantId, since, ct);
        bundle.Vouchers = await PullVouchersAsync(tenantId, since, ct);
        bundle.Expenses = await PullExpensesAsync(tenantId, since, ct);
        bundle.Transfers = await PullTransfersAsync(tenantId, since, ct);
        bundle.CurrencyExchanges = await PullCurrencyExchangesAsync(tenantId, since, ct);
        bundle.InvestorTransactions = await PullInvestorTransactionsAsync(tenantId, since, ct);
        bundle.ProfitDistributions = await PullEntitiesAsync(_db.ProfitDistributions, tenantId, since, MapProfitDistribution, ct);
        bundle.ProfitDistributionDetails = await PullProfitDistributionDetailsAsync(tenantId, since, ct);
        bundle.CapitalEntries = await PullEntitiesAsync(_db.CapitalEntries, tenantId, since, MapCapitalEntry, ct);
        bundle.CustomerAttachments = await PullCustomerAttachmentsAsync(tenantId, since, ct);

        var serverTime = DateTime.UtcNow;
        return new SyncPullResponse
        {
            Data = bundle,
            Cursor = serverTime.Ticks.ToString(),
            ServerTime = serverTime,
            HasMore = false
        };
        }
        finally
        {
            _db.BypassBranchFilter = false;
        }
    }

    public async Task<SyncStatusResponse> GetStatusAsync(int tenantId, CancellationToken ct = default)
    {
        var tenant = await _db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        return new SyncStatusResponse
        {
            LastSyncAt = tenant?.LastSyncAt,
            IsLicensed = tenant?.IsActive == true && tenant.IsMobileEnabled,
            LicenseMessage = tenant?.IsMobileEnabled == true ? null : "المزامنة غير مفعّلة"
        };
    }

    #region Upsert helpers

    private static bool ShouldRejectBranch(CloudBranch? existing, SyncDtoBase incoming)
    {
        if (existing is null) return false;
        if (incoming.UpdatedAt.HasValue && existing.UpdatedAt.HasValue &&
            incoming.UpdatedAt.Value < existing.UpdatedAt.Value)
            return true;
        return false;
    }

    private async Task<int> UpsertBranchAsync(int tenantId, BranchSyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        if (dto.SyncId == Guid.Empty)
        {
            AddConflict(response, "Branch", dto.SyncId, "SyncId فارغ — حدّث التطبيق المحلي وأعد المزامنة");
            return 0;
        }

        var code = (dto.Code ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code))
        {
            AddConflict(response, "Branch", dto.SyncId, "رمز الفرع مطلوب");
            return 0;
        }

        var name = (dto.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            AddConflict(response, "Branch", dto.SyncId, "اسم الفرع مطلوب");
            return 0;
        }

        var existing = await _db.Branches.IgnoreQueryFilters()
            .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.SyncId == dto.SyncId, ct);

        // Relink Desktop MAIN SyncId onto the cloud MAIN row when codes match but SyncIds differ.
        if (existing is null && (dto.IsMain || code == CloudBranch.MainBranchCode))
        {
            existing = await _db.Branches.IgnoreQueryFilters()
                .FirstOrDefaultAsync(b => b.TenantId == tenantId && !b.IsDeleted
                                          && (b.IsMain || b.Code == CloudBranch.MainBranchCode), ct);
            if (existing is not null)
                existing.SyncId = dto.SyncId;
        }

        if (ShouldRejectBranch(existing, dto))
        {
            AddConflict(response, "Branch", dto.SyncId, "Server version is newer");
            return 0;
        }

        var isNew = existing is null;
        if (isNew)
        {
            existing = new CloudBranch
            {
                TenantId = tenantId,
                SyncId = dto.SyncId,
                CreatedAt = dto.CreatedAt == default ? DateTime.UtcNow : dto.CreatedAt
            };
            _db.Branches.Add(existing);
        }

        // Protect MAIN from deactivation / demotion.
        if (existing!.IsMain || existing.Code == CloudBranch.MainBranchCode)
        {
            if (dto.IsDeleted || !dto.IsActive)
            {
                AddConflict(response, "Branch", dto.SyncId, "لا يمكن تعطيل أو حذف الفرع الرئيسي");
                return 0;
            }
            if (!dto.IsMain && code != CloudBranch.MainBranchCode)
            {
                AddConflict(response, "Branch", dto.SyncId, "لا يمكن إلغاء صفة الفرع الرئيسي");
                return 0;
            }
        }

        var duplicateCode = await _db.Branches.IgnoreQueryFilters()
            .AnyAsync(b => b.TenantId == tenantId && !b.IsDeleted && b.Code == code
                           && b.SyncId != dto.SyncId, ct);
        if (duplicateCode)
        {
            AddConflict(response, "Branch", dto.SyncId, $"رمز الفرع مستخدم مسبقاً: {code}");
            return 0;
        }

        if (dto.IsMain)
        {
            var otherMain = await _db.Branches.IgnoreQueryFilters()
                .Where(b => b.TenantId == tenantId && !b.IsDeleted && b.IsMain && b.SyncId != dto.SyncId)
                .ToListAsync(ct);
            foreach (var m in otherMain)
                m.IsMain = false;
        }

        existing.Name = name;
        existing.Code = code;
        existing.IsActive = dto.IsActive;
        existing.IsMain = dto.IsMain || code == CloudBranch.MainBranchCode;
        existing.UpdatedAt = dto.UpdatedAt ?? dto.CreatedAt;
        existing.IsDeleted = dto.IsDeleted;
        if (dto.IsDeleted && existing.IsMain)
        {
            AddConflict(response, "Branch", dto.SyncId, "لا يمكن حذف الفرع الرئيسي");
            return 0;
        }

        // Ensure Id is available for assignment / cache before later entities in this push.
        if (isNew)
            await _db.SaveChangesAsync(ct);

        _branchSyncCache[existing.SyncId] = existing.Id;
        if (existing.IsMain)
            _mainBranchId = existing.Id;

        // New branches: assign every active tenant account so all mobile users see it in Login.
        if (isNew && !existing.IsDeleted)
        {
            var activeAccountIds = await _db.TenantAccounts.AsNoTracking()
                .Where(a => a.TenantId == tenantId && a.IsActive)
                .Select(a => a.Id)
                .ToListAsync(ct);
            var alreadyAssigned = await _db.TenantAccountBranches
                .Where(x => x.TenantId == tenantId && x.BranchId == existing.Id)
                .Select(x => x.TenantAccountId)
                .ToListAsync(ct);
            var assignedSet = alreadyAssigned.ToHashSet();
            foreach (var accId in activeAccountIds)
            {
                if (assignedSet.Contains(accId)) continue;
                _db.TenantAccountBranches.Add(new TenantAccountBranch
                {
                    TenantId = tenantId,
                    TenantAccountId = accId,
                    BranchId = existing.Id,
                    IsDefault = existing.IsMain,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }
        else if (_tenantContext?.TenantAccountId is int accountId and > 0)
        {
            // Existing branch touch: ensure syncing account still has access.
            var hasAssignment = await _db.TenantAccountBranches
                .AnyAsync(x => x.TenantId == tenantId
                               && x.TenantAccountId == accountId
                               && x.BranchId == existing.Id, ct);
            if (!hasAssignment)
            {
                _db.TenantAccountBranches.Add(new TenantAccountBranch
                {
                    TenantId = tenantId,
                    TenantAccountId = accountId,
                    BranchId = existing.Id,
                    IsDefault = existing.IsMain,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        _allowedBranchIds.Add(existing.Id);

        return 1;
    }

    private async Task<List<BranchSyncDto>> PullBranchesAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var query = _db.Branches.IgnoreQueryFilters()
            .Where(b => b.TenantId == tenantId && (b.UpdatedAt ?? b.CreatedAt) >= since);

        if (_tenantContext?.CanViewAllBranches == true)
        {
            // Admin: all tenant branches
        }
        else if (_allowedBranchIds.Count > 0)
        {
            var allowed = _allowedBranchIds;
            query = query.Where(b => allowed.Contains(b.Id) || b.IsMain);
        }
        else
        {
            query = query.Where(b => b.IsMain);
        }

        var rows = await query.ToListAsync(ct);
        return rows.Select(b => new BranchSyncDto
        {
            SyncId = b.SyncId,
            BranchSyncId = Guid.Empty,
            CreatedAt = b.CreatedAt,
            UpdatedAt = b.UpdatedAt,
            IsDeleted = b.IsDeleted,
            Name = b.Name,
            Code = b.Code,
            IsActive = b.IsActive,
            IsMain = b.IsMain
        }).ToList();
    }

    private static void AddConflict(SyncPushResponse response, string entityType, Guid syncId, string reason, CloudBaseEntity? serverEntity = null) =>
        response.Conflicts.Add(new SyncConflict
        {
            EntityType = entityType,
            SyncId = syncId,
            Reason = reason,
            ServerVersion = serverEntity is null ? null : new CategorySyncDto
            {
                SyncId = serverEntity.SyncId,
                UpdatedAt = serverEntity.UpdatedAt,
                RowVersion = serverEntity.RowVersion
            }
        });

    /// <summary>
    /// فرض MultiCurrency على مزامنة الكتابة.
    /// يسمح بتحديث سجل USD موجود مسبقاً (إعادة مزامنة تاريخية) حتى لو الميزة OFF؛
    /// يرفض إنشاء/تحويل إلى USD عندما تكون الميزة OFF.
    /// </summary>
    private async Task<(bool Ok, AccountingCurrency Currency, decimal FxRate)> TryGateCurrencyForSyncAsync(
        int tenantId,
        AccountingCurrency incomingCurrency,
        decimal incomingFxRate,
        AccountingCurrency? existingCurrency,
        bool isNew,
        string entityType,
        Guid syncId,
        string contextLabel,
        SyncPushResponse response,
        CancellationToken ct)
    {
        var historicalUsdReplay = !isNew
            && existingCurrency == AccountingCurrency.USD
            && incomingCurrency == AccountingCurrency.USD;

        if (historicalUsdReplay)
        {
            try
            {
                var fx = AccountingCurrencyRules.RequireFxRateOrThrow(incomingCurrency, incomingFxRate, contextLabel);
                return (true, incomingCurrency, fx);
            }
            catch (InvalidOperationException ex)
            {
                AddConflict(response, entityType, syncId, ex.Message);
                return (false, incomingCurrency, incomingFxRate);
            }
        }

        try
        {
            var gated = await CloudMultiCurrencyFeatureGate.ApplyForWriteAsync(
                _db, tenantId, incomingCurrency, incomingFxRate, contextLabel, ct);
            return (true, gated.Currency, gated.FxRate);
        }
        catch (InvalidOperationException ex)
        {
            AddConflict(response, entityType, syncId, ex.Message);
            return (false, incomingCurrency, incomingFxRate);
        }
    }

    private static bool ShouldReject<T>(T? existing, SyncDtoBase incoming) where T : CloudBaseEntity
    {
        if (existing is null) return false;
        if (incoming.UpdatedAt.HasValue && existing.UpdatedAt.HasValue &&
            incoming.UpdatedAt.Value < existing.UpdatedAt.Value)
            return true;
        return false;
    }

    private static void ApplyAudit(CloudBaseEntity entity, SyncDtoBase dto)
    {
        entity.SyncId = dto.SyncId;
        entity.CreatedAt = dto.CreatedAt;
        entity.CreatedBy = dto.CreatedBy;
        entity.UpdatedAt = dto.UpdatedAt ?? dto.CreatedAt;
        entity.UpdatedBy = dto.UpdatedBy;
        entity.IsDeleted = dto.IsDeleted;
        entity.DeletedAt = dto.DeletedAt;
        entity.DeletedBy = dto.DeletedBy;
    }

    /// <summary>
    /// Loads branch cache + allowed scope. Non-accounting systems have no multi-branch UX;
    /// when assignments are empty they sync against the tenant Main branch.
    /// </summary>
    private async Task EnsureBranchScopeAsync(int tenantId, int tenantType, CancellationToken ct)
    {
        await EnsureBranchCacheAsync(tenantId, ct);
        await RefreshAllowedBranchesAsync(tenantId, ct);

        if (_allowedBranchIds.Count == 0
            && _mainBranchId > 0
            && tenantType != (int)ApplicationSystemType.Accounting)
        {
            _allowedBranchIds = [_mainBranchId];
        }
    }

    private async Task EnsureBranchCacheAsync(int tenantId, CancellationToken ct)
    {
        _branchSyncCache.Clear();
        var branches = await _db.Branches.IgnoreQueryFilters().AsNoTracking()
            .Where(b => b.TenantId == tenantId && !b.IsDeleted)
            .Select(b => new { b.Id, b.SyncId, b.IsMain })
            .ToListAsync(ct);

        if (branches.Count == 0)
        {
            var main = new CloudBranch
            {
                TenantId = tenantId,
                Name = "الفرع الرئيسي",
                Code = CloudBranch.MainBranchCode,
                IsActive = true,
                IsMain = true,
                SyncId = Guid.NewGuid(),
                CreatedAt = DateTime.UtcNow
            };
            _db.Branches.Add(main);
            await _db.SaveChangesAsync(ct);
            _mainBranchId = main.Id;
            _branchSyncCache[main.SyncId] = main.Id;
            return;
        }

        foreach (var b in branches)
            _branchSyncCache[b.SyncId] = b.Id;
        _mainBranchId = branches.FirstOrDefault(b => b.IsMain)?.Id ?? branches[0].Id;
    }

    private async Task RefreshAllowedBranchesAsync(int tenantId, CancellationToken ct)
    {
        if (_tenantContext?.AllowedBranchIds.Count > 0)
        {
            _allowedBranchIds = _tenantContext.AllowedBranchIds.ToHashSet();
            return;
        }

        if (_tenantContext?.TenantAccountId is > 0)
        {
            var ids = await _db.TenantAccountBranches.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.TenantAccountId == _tenantContext.TenantAccountId.Value)
                .Select(x => x.BranchId)
                .ToListAsync(ct);
            _allowedBranchIds = ids.ToHashSet();
            return;
        }

        // Fail-closed: no account context → no branch sync scope.
        _allowedBranchIds = [];
    }

    private bool IsBranchSyncAllowed(int branchId) =>
        branchId > 0
        && (_allowedBranchIds.Count == 0
            ? false
            : _allowedBranchIds.Contains(branchId)
              || (_tenantContext?.CanViewAllBranches == true));


    private IQueryable<T> QueryTenantBranchSince<T>(DbSet<T> set, int tenantId, DateTime since)
        where T : CloudBaseEntity
    {
        var allowed = _allowedBranchIds;
        if (allowed.Count == 0)
            return set.AsQueryable().Where(_ => false);
        return set.IgnoreQueryFilters()
            .Where(e => e.TenantId == tenantId
                        && allowed.Contains(e.BranchId)
                        && (e.UpdatedAt ?? e.CreatedAt) >= since);
    }

    private IQueryable<T> QueryTenantBranch<T>(DbSet<T> set, int tenantId)
        where T : CloudBaseEntity
    {
        var allowed = _allowedBranchIds;
        if (allowed.Count == 0)
            return set.AsQueryable().Where(_ => false);
        return set.IgnoreQueryFilters()
            .Where(e => e.TenantId == tenantId && allowed.Contains(e.BranchId));
    }

    /// <summary>
    /// Resolves BranchSyncId. Empty/unknown → conflict (never silently remap to Main for multi-branch).
    /// Single-branch tenants may omit BranchSyncId and default to Main when it is the only allowed branch.
    /// </summary>
    private bool TryResolveBranchId(Guid branchSyncId, out int branchId, out string? error)
    {
        branchId = 0;
        error = null;

        if (branchSyncId != Guid.Empty)
        {
            if (!_branchSyncCache.TryGetValue(branchSyncId, out branchId))
            {
                error = "BranchSyncId غير معروف لهذا المستأجر";
                return false;
            }
        }
        else if (_tenantContext?.BranchId is > 0)
        {
            branchId = _tenantContext.BranchId.Value;
        }
        else if (_allowedBranchIds.Count == 1)
        {
            branchId = _allowedBranchIds.First();
        }
        else if (_allowedBranchIds.Count == 0 && _mainBranchId > 0)
        {
            // Legacy: no assignments loaded — refuse rather than dump into Main for multi-branch.
            error = "BranchSyncId مطلوب — لا توجد فروع مسموحة";
            return false;
        }
        else
        {
            error = "BranchSyncId مطلوب عند وجود أكثر من فرع";
            return false;
        }

        if (!IsBranchSyncAllowed(branchId))
        {
            error = "لا تملك صلاحية المزامنة إلى هذا الفرع";
            return false;
        }

        return true;
    }

    private Guid ResolveBranchSyncId(int branchId)
    {
        foreach (var kv in _branchSyncCache)
        {
            if (kv.Value == branchId)
                return kv.Key;
        }
        return _branchSyncCache.FirstOrDefault(kv => kv.Value == _mainBranchId).Key;
    }

    private static string GetEntityTypeName(CloudBaseEntity entity) =>
        entity.GetType().Name.Replace("Cloud", "", StringComparison.Ordinal);

    private bool TryApplyAudit(CloudBaseEntity entity, SyncDtoBase dto, string entityType, SyncPushResponse response)
    {
        if (dto.SyncId == Guid.Empty)
        {
            AddConflict(response, entityType, dto.SyncId, "SyncId فارغ — حدّث التطبيق المحلي وأعد المزامنة");
            return false;
        }

        if (!TryResolveBranchId(dto.BranchSyncId, out var branchId, out var branchError))
        {
            AddConflict(response, entityType, dto.SyncId, branchError ?? "فرع غير مسموح");
            return false;
        }

        // Prevent relocating an existing row into another branch via empty/wrong BranchSyncId.
        if (entity.Id > 0 && entity.BranchId > 0 && entity.BranchId != branchId)
        {
            AddConflict(response, entityType, dto.SyncId, "لا يمكن نقل السجل بين الفروع عبر المزامنة");
            return false;
        }

        if (entity.Id > 0 && entity.BranchId > 0 && !IsBranchSyncAllowed(entity.BranchId))
        {
            AddConflict(response, entityType, dto.SyncId, "لا تملك صلاحية تعديل سجل في هذا الفرع");
            return false;
        }

        ApplyAudit(entity, dto);
        entity.BranchId = branchId;
        return true;
    }

    private async Task<T?> FindBySyncIdAsync<T>(DbSet<T> set, int tenantId, Guid syncId, CancellationToken ct)
        where T : CloudBaseEntity
    {
        var entity = await set.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.TenantId == tenantId && e.SyncId == syncId, ct);
        if (entity is null)
            return null;
        if (entity.BranchId > 0 && !IsBranchSyncAllowed(entity.BranchId))
            return null; // hide cross-branch rows (IDOR)
        return entity;
    }

    private async Task FlushAndCacheAsync<T>(
        DbSet<T> set,
        int tenantId,
        IEnumerable<Guid> syncIds,
        SyncIdResolver resolver,
        CancellationToken ct) where T : CloudBaseEntity
    {
        await _db.SaveChangesAsync(ct);
        foreach (var syncId in syncIds)
        {
            var entity = await FindBySyncIdAsync(set, tenantId, syncId, ct);
            if (entity is not null)
                resolver.Cache<T>(syncId, entity.Id);
        }
    }

    private async Task<int> UpsertCategoryAsync(int tenantId, CategorySyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.Categories, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "Category", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null)
        {
            existing = new CloudCategory { TenantId = tenantId };
            _db.Categories.Add(existing);
        }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.Name = dto.Name;
        existing.ShowInCashier = dto.ShowInCashier;
        existing.PosColorKey = dto.PosColorKey;
        return 1;
    }

    private async Task<int> UpsertProductAsync(int tenantId, ProductSyncDto dto, int categoryId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.Products, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "Product", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudProduct { TenantId = tenantId }; _db.Products.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.Name = dto.Name;
        existing.Description = dto.Description;
        existing.Barcode = dto.Barcode;
        existing.ScientificName = dto.ScientificName;
        existing.UsageInstructions = dto.UsageInstructions;
        existing.VehicleType = dto.VehicleType;
        existing.ChassisNumber = dto.ChassisNumber;
        existing.CarModel = dto.CarModel;
        existing.VehicleColor = dto.VehicleColor;
        existing.PassengerCount = dto.PassengerCount;
        existing.PlateNumber = dto.PlateNumber;
        existing.PlateType = dto.PlateType;
        existing.CategoryId = categoryId;
        existing.ShowInCashier = dto.ShowInCashier;
        existing.Weight = dto.Weight;
        existing.WeightUnit = dto.WeightUnit;
        existing.DiscountType = dto.DiscountType;
        existing.DiscountValue = dto.DiscountValue;
        existing.DiscountExpiresAt = dto.DiscountExpiresAt;
        return 1;
    }

    private async Task ApplyProductVisibleBranchesAsync(
        int tenantId, List<ProductSyncDto> products, SyncPushResponse response, CancellationToken ct)
    {
        foreach (var dto in products)
        {
            var product = await FindBySyncIdAsync(_db.Products, tenantId, dto.SyncId, ct);
            if (product is null) continue;

            var existingLinks = await _db.ProductBranches
                .Where(pb => pb.TenantId == tenantId && pb.ProductId == product.Id)
                .ToListAsync(ct);
            _db.ProductBranches.RemoveRange(existingLinks);

            // Empty list = visible in all branches (no rows), matching Desktop legacy behavior.
            if (dto.VisibleBranchSyncIds is null || dto.VisibleBranchSyncIds.Count == 0)
                continue;

            foreach (var branchSyncId in dto.VisibleBranchSyncIds.Distinct())
            {
                if (!_branchSyncCache.TryGetValue(branchSyncId, out var branchId))
                {
                    AddConflict(response, "Product", dto.SyncId, $"VisibleBranchSyncId غير معروف: {branchSyncId:D}");
                    continue;
                }

                _db.ProductBranches.Add(new CloudProductBranch
                {
                    TenantId = tenantId,
                    ProductId = product.Id,
                    BranchId = branchId,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }
    }

    private async Task ApplyCategoryVisibleBranchesAsync(
        int tenantId, List<CategorySyncDto> categories, SyncPushResponse response, CancellationToken ct)
    {
        foreach (var dto in categories)
        {
            var category = await FindBySyncIdAsync(_db.Categories, tenantId, dto.SyncId, ct);
            if (category is null) continue;

            var existingLinks = await _db.CategoryBranches
                .Where(cb => cb.TenantId == tenantId && cb.CategoryId == category.Id)
                .ToListAsync(ct);
            _db.CategoryBranches.RemoveRange(existingLinks);

            if (dto.VisibleBranchSyncIds is null || dto.VisibleBranchSyncIds.Count == 0)
                continue;

            foreach (var branchSyncId in dto.VisibleBranchSyncIds.Distinct())
            {
                if (!_branchSyncCache.TryGetValue(branchSyncId, out var branchId))
                {
                    AddConflict(response, "Category", dto.SyncId, $"VisibleBranchSyncId غير معروف: {branchSyncId:D}");
                    continue;
                }

                _db.CategoryBranches.Add(new CloudCategoryBranch
                {
                    TenantId = tenantId,
                    CategoryId = category.Id,
                    BranchId = branchId,
                    CreatedAt = DateTime.UtcNow
                });
            }
        }
    }

    private async Task<int> UpsertPricingTypeAsync(int tenantId, PricingTypeSyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.PricingTypes, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "PricingType", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudPricingType { TenantId = tenantId }; _db.PricingTypes.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.Name = dto.Name;
        existing.IsDefault = dto.IsDefault;
        existing.IsActive = dto.IsActive;
        return 1;
    }

    private async Task<int> UpsertProductPriceAsync(int tenantId, ProductPriceSyncDto dto, int productId, int pricingTypeId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.ProductPrices, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "ProductPrice", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudProductPrice { TenantId = tenantId }; _db.ProductPrices.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.ProductId = productId;
        existing.PricingTypeId = pricingTypeId;
        existing.SalePrice = dto.SalePrice;
        existing.SalePriceUsd = dto.SalePriceUsd;
        existing.PurchasePrice = dto.PurchasePrice;
        existing.PurchasePriceUsd = dto.PurchasePriceUsd;
        return 1;
    }

    private async Task<int> UpsertBusinessSettingsAsync(int tenantId, BusinessSettingsSyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.BusinessSettings, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "BusinessSettings", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudBusinessSettings { TenantId = tenantId }; _db.BusinessSettings.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;

        // تغيير علم تعدد العملات عبر Sync مسموح من Desktop (مصدر الحقيقة).
        // تغييره عبر API/Mobile يُقيَّد بحساب المالك في UpdateBusinessSettingsAsync.
        existing.ProductPricingEnabled = dto.ProductPricingEnabled;
        existing.MultiCurrencyEnabled = dto.MultiCurrencyEnabled;
        existing.UpdateProductPriceOnPurchase = dto.UpdateProductPriceOnPurchase;
        existing.PeriodLockEnabled = dto.PeriodLockEnabled;
        existing.LockedThroughDate = dto.LockedThroughDate?.Date;
        return 1;
    }

    private async Task<int> UpsertExchangeRateAsync(int tenantId, ExchangeRateSyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.ExchangeRates, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "ExchangeRate", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudExchangeRate { TenantId = tenantId }; _db.ExchangeRates.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.RateDate = dto.RateDate.Date;
        existing.UsdToIqd = dto.UsdToIqd;
        existing.Notes = dto.Notes ?? string.Empty;
        return 1;
    }

    private async Task<int> UpsertWarehouseAsync(int tenantId, WarehouseSyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.Warehouses, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "Warehouse", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudWarehouse { TenantId = tenantId }; _db.Warehouses.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.Name = dto.Name;
        existing.Location = dto.Location;
        return 1;
    }

    private async Task<int> UpsertCustomerAsync(int tenantId, CustomerSyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.Customers, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "Customer", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudCustomer { TenantId = tenantId }; _db.Customers.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.Name = dto.Name;
        existing.Phone = dto.Phone;
        existing.Address = dto.Address;
        existing.FileNumber = dto.FileNumber;
        existing.Notes = dto.Notes;
        existing.IdNumber = dto.IdNumber;
        existing.IdIssuer = dto.IdIssuer;
        existing.MaxCreditLimit = dto.MaxCreditLimit;
        return 1;
    }

    private async Task<int> UpsertSupplierAsync(int tenantId, SupplierSyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.Suppliers, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "Supplier", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudSupplier { TenantId = tenantId }; _db.Suppliers.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.Name = dto.Name;
        existing.Phone = dto.Phone;
        existing.Address = dto.Address;
        existing.Notes = dto.Notes;
        return 1;
    }

    private async Task<int> UpsertCashBoxAsync(int tenantId, CashBoxSyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.CashBoxes, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "CashBox", dto.SyncId, "Server version is newer"); return 0; }
        var isNew = existing is null;
        var gated = await TryGateCurrencyForSyncAsync(
            tenantId, dto.Currency, 1m, existing?.Currency, isNew,
            "CashBox", dto.SyncId, "مزامنة قاصة سحابة", response, ct);
        if (!gated.Ok) return 0;
        if (isNew) { existing = new CloudCashBox { TenantId = tenantId }; _db.CashBoxes.Add(existing); }
        if (!TryApplyAudit(existing!, dto, entityType: GetEntityTypeName(existing!), response)) return 0;
        if (!isNew && existing!.Currency != gated.Currency)
        {
            AddConflict(response, "CashBox", dto.SyncId, "لا يمكن تغيير عملة القاصة بعد إنشائها");
            return 0;
        }
        existing!.Name = dto.Name;
        existing.Balance = dto.Balance;
        existing.Currency = gated.Currency;
        return 1;
    }

    private async Task<int> UpsertBankAccountAsync(int tenantId, BankAccountSyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.BankAccounts, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "BankAccount", dto.SyncId, "Server version is newer"); return 0; }
        var isNew = existing is null;
        var gated = await TryGateCurrencyForSyncAsync(
            tenantId, dto.Currency, 1m, existing?.Currency, isNew,
            "BankAccount", dto.SyncId, "مزامنة مصرف سحابة", response, ct);
        if (!gated.Ok) return 0;
        if (isNew) { existing = new CloudBankAccount { TenantId = tenantId }; _db.BankAccounts.Add(existing); }
        if (!TryApplyAudit(existing!, dto, entityType: GetEntityTypeName(existing!), response)) return 0;
        if (!isNew && existing!.Currency != gated.Currency)
        {
            AddConflict(response, "BankAccount", dto.SyncId, "لا يمكن تغيير عملة الحساب البنكي بعد إنشائه");
            return 0;
        }
        existing!.Name = dto.Name;
        existing.AccountNumber = dto.AccountNumber;
        existing.Balance = dto.Balance;
        existing.Currency = gated.Currency;
        return 1;
    }

    private async Task<int> UpsertInvestorAsync(int tenantId, InvestorSyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.Investors, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "Investor", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudInvestor { TenantId = tenantId }; _db.Investors.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.Name = dto.Name;
        existing.Phone = dto.Phone;
        existing.TotalDeposit = dto.TotalDeposit;
        existing.OpeningBalance = dto.OpeningBalance;
        existing.ProfitPercentage = dto.ProfitPercentage;
        return 1;
    }

    private async Task<int> UpsertExpenseTypeAsync(int tenantId, ExpenseTypeSyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.ExpenseTypes, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "ExpenseType", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudExpenseType { TenantId = tenantId }; _db.ExpenseTypes.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.Name = dto.Name;
        return 1;
    }

    private async Task<int> UpsertPrintBrandingAsync(int tenantId, PrintBrandingSettingsSyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.PrintBrandingSettings, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "PrintBrandingSettings", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudPrintBrandingSettings { TenantId = tenantId }; _db.PrintBrandingSettings.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.CompanyName = dto.CompanyName;
        existing.Address = dto.Address;
        existing.PhonePrimary = dto.PhonePrimary;
        existing.PhoneSecondary = dto.PhoneSecondary;
        existing.Email = dto.Email;
        existing.Details = dto.Details;
        existing.CompanyIdNumber = dto.CompanyIdNumber;
        existing.CompanyIdIssuer = dto.CompanyIdIssuer;
        existing.ShowHeaderText = dto.ShowHeaderText;
        existing.ShowHeaderImage = dto.ShowHeaderImage;
        existing.HeaderImageData = dto.HeaderImageData;
        existing.HeaderImageContentType = dto.HeaderImageContentType;
        existing.ShowFooterText = dto.ShowFooterText;
        existing.FooterText = dto.FooterText;
        existing.ShowFooterImage = dto.ShowFooterImage;
        existing.FooterImageData = dto.FooterImageData;
        existing.FooterImageContentType = dto.FooterImageContentType;
        existing.ShowThermalLogo = dto.ShowThermalLogo;
        existing.ThermalLogoData = dto.ThermalLogoData;
        existing.ThermalLogoContentType = dto.ThermalLogoContentType;
        existing.ThermalNotes = dto.ThermalNotes;
        return 1;
    }

    private async Task<int> UpsertWarehouseStockAsync(int tenantId, WarehouseStockSyncDto dto, int warehouseId, int productId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.WarehouseStocks, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "WarehouseStock", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudWarehouseStock { TenantId = tenantId }; _db.WarehouseStocks.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.WarehouseId = warehouseId;
        existing.ProductId = productId;
        existing.Quantity = dto.Quantity;
        existing.OpeningQuantity = dto.OpeningQuantity;
        existing.UnitCost = dto.UnitCost;
        existing.MinQuantity = dto.MinQuantity;
        return 1;
    }

    private async Task<int> UpsertWarehouseTransferAsync(int tenantId, WarehouseTransferSyncDto dto, int fromWarehouseId, int toWarehouseId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.WarehouseTransfers, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "WarehouseTransfer", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudWarehouseTransfer { TenantId = tenantId }; _db.WarehouseTransfers.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.TransferNumber = dto.TransferNumber;
        existing.FromWarehouseId = fromWarehouseId;
        existing.ToWarehouseId = toWarehouseId;
        existing.Date = dto.Date;
        existing.Notes = dto.Notes;
        return 1;
    }

    private async Task<int> UpsertWarehouseTransferItemAsync(int tenantId, WarehouseTransferItemSyncDto dto, int warehouseTransferId, int productId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.WarehouseTransferItems, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "WarehouseTransferItem", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudWarehouseTransferItem { TenantId = tenantId }; _db.WarehouseTransferItems.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.WarehouseTransferId = warehouseTransferId;
        existing.ProductId = productId;
        existing.Quantity = dto.Quantity;
        return 1;
    }

    private async Task<int> UpsertInvoiceAsync(int tenantId, InvoiceSyncDto dto, int warehouseId, int? customerId, int? supplierId, int? cashBoxId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.Invoices, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "Invoice", dto.SyncId, "Server version is newer"); return 0; }
        var isNew = existing is null;
        var gated = await TryGateCurrencyForSyncAsync(
            tenantId, dto.Currency, dto.FxRate, existing?.Currency, isNew,
            "Invoice", dto.SyncId, "مزامنة فاتورة سحابة", response, ct);
        if (!gated.Ok) return 0;
        if (isNew) { existing = new CloudInvoice { TenantId = tenantId }; _db.Invoices.Add(existing); }
        if (!TryApplyAudit(existing!, dto, entityType: GetEntityTypeName(existing!), response)) return 0;
        existing!.InvoiceNumber = dto.InvoiceNumber;
        existing.InvoiceType = dto.InvoiceType;
        existing.CustomerId = customerId;
        existing.SupplierId = supplierId;
        existing.WarehouseId = warehouseId;
        existing.PaymentMethod = dto.PaymentMethod;
        existing.Currency = gated.Currency;
        existing.FxRate = gated.FxRate;
        existing.TotalAmount = dto.TotalAmount;
        existing.DiscountAmount = dto.DiscountAmount;
        existing.NetAmount = dto.NetAmount;
        existing.CompanyFeePercentage = dto.CompanyFeePercentage;
        existing.CompanyFeeAmount = dto.CompanyFeeAmount;
        existing.RoundingAmount = dto.RoundingAmount;
        existing.RoundingType = dto.RoundingType;
        existing.CashBoxId = cashBoxId;
        existing.Date = dto.Date;
        existing.CreditDueDate = dto.CreditDueDate;
        existing.Notes = dto.Notes;
        existing.PaidAmount = dto.PaidAmount;
        existing.RemainingAmount = dto.RemainingAmount;
        existing.IsCreditPaid = dto.IsCreditPaid;
        return 1;
    }

    private async Task<int> UpsertInvoiceItemAsync(int tenantId, InvoiceItemSyncDto dto, int invoiceId, int? productId, int? pricingTypeId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.InvoiceItems, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "InvoiceItem", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudInvoiceItem { TenantId = tenantId }; _db.InvoiceItems.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.InvoiceId = invoiceId;
        existing.ProductId = productId;
        existing.PricingTypeId = pricingTypeId;
        existing.ItemName = dto.ItemName;
        existing.Quantity = dto.Quantity;
        existing.UnitPrice = dto.UnitPrice;
        existing.DiscountAmount = dto.DiscountAmount;
        existing.TotalPrice = dto.TotalPrice;
        existing.IsOfferGift = dto.IsOfferGift;
        existing.OfferId = dto.OfferId;
        return 1;
    }

    private async Task<int> UpsertInstallmentPlanAsync(int tenantId, InstallmentPlanSyncDto dto, int invoiceId, int customerId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.InstallmentPlans, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "InstallmentPlan", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudInstallmentPlan { TenantId = tenantId }; _db.InstallmentPlans.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.InvoiceId = invoiceId;
        existing.CustomerId = customerId;
        existing.FileNumber = dto.FileNumber;
        existing.TotalAmount = dto.TotalAmount;
        existing.NumberOfInstallments = dto.NumberOfInstallments;
        existing.InstallmentAmount = dto.InstallmentAmount;
        existing.StartDate = dto.StartDate;
        existing.InstallmentType = dto.InstallmentType;
        existing.CompanyFeePercentage = dto.CompanyFeePercentage;
        existing.CompanyFeeAmount = dto.CompanyFeeAmount;
        return 1;
    }

    private async Task<int> UpsertInstallmentAsync(int tenantId, InstallmentSyncDto dto, int planId, int? cashBoxId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.Installments, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "Installment", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudInstallment { TenantId = tenantId }; _db.Installments.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.InstallmentPlanId = planId;
        existing.DueDate = dto.DueDate;
        existing.Amount = dto.Amount;
        existing.PaidAmount = dto.PaidAmount;
        existing.RemainingAmount = dto.RemainingAmount;
        existing.Status = dto.Status;
        existing.PaymentDate = dto.PaymentDate;
        existing.CashBoxId = cashBoxId;
        return 1;
    }

    private async Task<int> UpsertVoucherAsync(
        int tenantId,
        VoucherSyncDto dto,
        int cashBoxId,
        int? customerId,
        int? supplierId,
        int? investorId,
        int? bankId,
        int? invoiceId,
        int? installmentId,
        SyncPushResponse response,
        CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.Vouchers, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "Voucher", dto.SyncId, "Server version is newer"); return 0; }
        var isNew = existing is null;

        AccountingCurrency gatedCurrency;
        decimal gatedFx;
        try
        {
            var gated = await TryGateCurrencyForSyncAsync(
                tenantId, dto.Currency, dto.FxRate, existing?.Currency, isNew,
                "Voucher", dto.SyncId, "مزامنة سند سحابة", response, ct);
            if (!gated.Ok) return 0;
            gatedCurrency = gated.Currency;
            gatedFx = gated.FxRate;

            var cashBoxCurrency = await _db.CashBoxes.AsNoTracking()
                .Where(c => c.TenantId == tenantId && c.Id == cashBoxId)
                .Select(c => c.Currency)
                .FirstAsync(ct);
            AccountingCurrencyRules.EnsureSameCurrency(gatedCurrency, cashBoxCurrency, "السند", "القاصة");
            if (bankId is int bid)
            {
                var bankCurrency = await _db.BankAccounts.AsNoTracking()
                    .Where(b => b.TenantId == tenantId && b.Id == bid)
                    .Select(b => b.Currency)
                    .FirstAsync(ct);
                AccountingCurrencyRules.EnsureSameCurrency(gatedCurrency, bankCurrency, "السند", "المصرف");
            }
        }
        catch (InvalidOperationException ex)
        {
            AddConflict(response, "Voucher", dto.SyncId, ex.Message);
            return 0;
        }

        if (isNew) { existing = new CloudVoucher { TenantId = tenantId }; _db.Vouchers.Add(existing); }
        if (!TryApplyAudit(existing!, dto, entityType: GetEntityTypeName(existing!), response)) return 0;
        existing!.VoucherNumber = dto.VoucherNumber;
        existing.VoucherType = dto.VoucherType;
        existing.Currency = gatedCurrency;
        existing.FxRate = gatedFx;
        existing.Amount = dto.Amount;
        existing.BankFees = dto.BankFees;
        existing.CustomerId = customerId;
        existing.SupplierId = supplierId;
        existing.InvestorId = investorId;
        existing.CashBoxId = cashBoxId;
        existing.BankAccountId = bankId;
        existing.InvoiceId = invoiceId;
        existing.InstallmentId = installmentId;
        existing.IsReconciled = dto.IsReconciled;
        existing.ReconciledAt = dto.ReconciledAt;
        existing.ReconciledBy = dto.ReconciledBy;
        existing.Date = dto.Date;
        existing.SettlementCurrency = dto.SettlementCurrency;
        existing.SettlementAmount = dto.SettlementAmount;
        existing.AppliedAmount = dto.AppliedAmount;
        existing.AllocationJson = dto.AllocationJson;
        existing.Notes = dto.SettlementCurrency is { } settle
            ? CustomerBalanceHelper.MarkFxSettlement(dto.Notes, settle)
            : dto.Notes;
        return 1;
    }

    private async Task<int> UpsertCurrencyExchangeAsync(
        int tenantId,
        CurrencyExchangeSyncDto dto,
        int fromCashBoxId,
        int toCashBoxId,
        SyncPushResponse response,
        CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.CurrencyExchanges, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "CurrencyExchange", dto.SyncId, "Server version is newer"); return 0; }

        var enabled = await CloudMultiCurrencyFeatureGate.IsEnabledAsync(_db, tenantId, ct);
        if (!enabled && existing is null)
        {
            AddConflict(response, "CurrencyExchange", dto.SyncId,
                "تعدد العملات غير مفعّل. لا يمكن مزامنة عمليات صيرفة جديدة.");
            return 0;
        }

        if (existing is null) { existing = new CloudCurrencyExchange { TenantId = tenantId }; _db.CurrencyExchanges.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.FromCashBoxId = fromCashBoxId;
        existing.ToCashBoxId = toCashBoxId;
        existing.FromCurrency = dto.FromCurrency;
        existing.ToCurrency = dto.ToCurrency;
        existing.FromAmount = dto.FromAmount;
        existing.ToAmount = dto.ToAmount;
        existing.FxRate = dto.FxRate;
        existing.Date = dto.Date;
        existing.Notes = dto.Notes;
        return 1;
    }

    private async Task<int> UpsertExpenseAsync(int tenantId, ExpenseSyncDto dto, int typeId, int cashBoxId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.Expenses, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "Expense", dto.SyncId, "Server version is newer"); return 0; }
        var isNew = existing is null;

        AccountingCurrency gatedCurrency;
        decimal gatedFx;
        try
        {
            var gated = await TryGateCurrencyForSyncAsync(
                tenantId, dto.Currency, dto.FxRate, existing?.Currency, isNew,
                "Expense", dto.SyncId, "مزامنة مصروف سحابة", response, ct);
            if (!gated.Ok) return 0;
            gatedCurrency = gated.Currency;
            gatedFx = gated.FxRate;

            var cashBoxCurrency = await _db.CashBoxes.AsNoTracking()
                .Where(c => c.TenantId == tenantId && c.Id == cashBoxId)
                .Select(c => c.Currency)
                .FirstAsync(ct);
            AccountingCurrencyRules.EnsureSameCurrency(gatedCurrency, cashBoxCurrency, "المصروف", "القاصة");
        }
        catch (InvalidOperationException ex)
        {
            AddConflict(response, "Expense", dto.SyncId, ex.Message);
            return 0;
        }

        if (isNew) { existing = new CloudExpense { TenantId = tenantId }; _db.Expenses.Add(existing); }
        if (!TryApplyAudit(existing!, dto, entityType: GetEntityTypeName(existing!), response)) return 0;
        existing!.ExpenseTypeId = typeId;
        existing.Currency = gatedCurrency;
        existing.FxRate = gatedFx;
        existing.Amount = dto.Amount;
        existing.Date = dto.Date;
        existing.CashBoxId = cashBoxId;
        existing.Notes = dto.Notes;
        return 1;
    }

    private async Task<int> UpsertTransferAsync(int tenantId, TransferSyncDto dto, int fromId, int toId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.Transfers, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "Transfer", dto.SyncId, "Server version is newer"); return 0; }
        var isNew = existing is null;

        AccountingCurrency gatedCurrency;
        decimal gatedFx;
        try
        {
            var gated = await TryGateCurrencyForSyncAsync(
                tenantId, dto.Currency, dto.FxRate, existing?.Currency, isNew,
                "Transfer", dto.SyncId, "مزامنة تحويل سحابة", response, ct);
            if (!gated.Ok) return 0;
            gatedCurrency = gated.Currency;
            gatedFx = gated.FxRate;

            var fromCurrency = await ResolveTransferCurrencyAsync(tenantId, dto.FromType, fromId, ct);
            var toCurrency = await ResolveTransferCurrencyAsync(tenantId, dto.ToType, toId, ct);
            AccountingCurrencyRules.EnsureSameCurrency(fromCurrency, toCurrency, "حساب المصدر", "حساب الهدف");
            AccountingCurrencyRules.EnsureSameCurrency(gatedCurrency, fromCurrency, "التحويل", "حساب المصدر");
        }
        catch (InvalidOperationException ex)
        {
            AddConflict(response, "Transfer", dto.SyncId, ex.Message);
            return 0;
        }

        if (isNew) { existing = new CloudTransfer { TenantId = tenantId }; _db.Transfers.Add(existing); }
        if (!TryApplyAudit(existing!, dto, entityType: GetEntityTypeName(existing!), response)) return 0;
        existing!.FromType = dto.FromType;
        existing.FromId = fromId;
        existing.ToType = dto.ToType;
        existing.ToId = toId;
        existing.Currency = gatedCurrency;
        existing.FxRate = gatedFx;
        existing.Amount = dto.Amount;
        existing.Date = dto.Date;
        existing.Notes = dto.Notes;
        return 1;
    }

    private async Task<AccountingCurrency> ResolveTransferCurrencyAsync(
        int tenantId, TransferAccountType type, int accountId, CancellationToken ct)
    {
        if (type == TransferAccountType.CashBox)
        {
            return await _db.CashBoxes.AsNoTracking()
                .Where(c => c.TenantId == tenantId && c.Id == accountId)
                .Select(c => c.Currency)
                .FirstAsync(ct);
        }

        return await _db.BankAccounts.AsNoTracking()
            .Where(b => b.TenantId == tenantId && b.Id == accountId)
            .Select(b => b.Currency)
            .FirstAsync(ct);
    }

    private async Task<int> UpsertInvestorTransactionAsync(int tenantId, InvestorTransactionSyncDto dto, int investorId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.InvestorTransactions, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "InvestorTransaction", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudInvestorTransaction { TenantId = tenantId }; _db.InvestorTransactions.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.InvestorId = investorId;
        existing.Type = dto.Type;
        existing.Amount = dto.Amount;
        existing.Date = dto.Date;
        existing.Notes = dto.Notes;
        return 1;
    }

    private async Task<int> UpsertProfitDistributionAsync(int tenantId, ProfitDistributionSyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.ProfitDistributions, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "ProfitDistribution", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudProfitDistribution { TenantId = tenantId }; _db.ProfitDistributions.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.Date = dto.Date;
        existing.TotalProfit = dto.TotalProfit;
        existing.DistributedAmount = dto.DistributedAmount;
        return 1;
    }

    private async Task<int> UpsertProfitDistributionDetailAsync(int tenantId, ProfitDistributionDetailSyncDto dto, int distId, int investorId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.ProfitDistributionDetails, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "ProfitDistributionDetail", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudProfitDistributionDetail { TenantId = tenantId }; _db.ProfitDistributionDetails.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.ProfitDistributionId = distId;
        existing.InvestorId = investorId;
        existing.ProfitPercentage = dto.ProfitPercentage;
        existing.Amount = dto.Amount;
        return 1;
    }

    private async Task<int> UpsertCapitalEntryAsync(int tenantId, CapitalEntrySyncDto dto, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.CapitalEntries, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "CapitalEntry", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudCapitalEntry { TenantId = tenantId }; _db.CapitalEntries.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.Amount = dto.Amount;
        existing.Date = dto.Date;
        existing.Type = dto.Type;
        existing.Notes = dto.Notes;
        return 1;
    }

    private async Task<int> UpsertCustomerAttachmentAsync(int tenantId, CustomerAttachmentSyncDto dto, int customerId, SyncPushResponse response, CancellationToken ct)
    {
        var existing = await FindBySyncIdAsync(_db.CustomerAttachments, tenantId, dto.SyncId, ct);
        if (ShouldReject(existing, dto)) { AddConflict(response, "CustomerAttachment", dto.SyncId, "Server version is newer"); return 0; }
        if (existing is null) { existing = new CloudCustomerAttachment { TenantId = tenantId }; _db.CustomerAttachments.Add(existing); }
        if (!TryApplyAudit(existing, dto, entityType: GetEntityTypeName(existing), response)) return 0;
        existing.CustomerId = customerId;
        existing.FileName = dto.FileName;
        existing.FilePath = dto.FilePath;
        existing.Description = dto.Description;
        existing.FileData = dto.FileData;
        return 1;
    }

    #endregion

    #region Pull helpers

    private async Task<List<TDto>> PullEntitiesAsync<TEntity, TDto>(
        DbSet<TEntity> set, int tenantId, DateTime since, Func<TEntity, Dictionary<int, Guid>, TDto> map, CancellationToken ct)
        where TEntity : CloudBaseEntity
    {
        if (_allowedBranchIds.Count == 0)
            return [];

        var allowed = _allowedBranchIds;
        var entities = await set.IgnoreQueryFilters()
            .Where(e => e.TenantId == tenantId
                        && allowed.Contains(e.BranchId)
                        && (e.UpdatedAt ?? e.CreatedAt) >= since)
            .ToListAsync(ct);
        return entities.Select(e => map(e, new Dictionary<int, Guid>())).ToList();
    }

    private async Task<List<ProductSyncDto>> PullProductsAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var categories = await QueryTenantBranch(_db.Categories, tenantId).ToListAsync(ct);
        var catMap = categories.ToDictionary(c => c.Id, c => c.SyncId);
        var products = await QueryTenantBranchSince(_db.Products, tenantId, since).ToListAsync(ct);
        var productIds = products.Select(p => p.Id).ToHashSet();
        var visibility = productIds.Count == 0
            ? new Dictionary<int, List<Guid>>()
            : (await _db.ProductBranches.AsNoTracking()
                .Where(pb => pb.TenantId == tenantId && productIds.Contains(pb.ProductId))
                .Select(pb => new { pb.ProductId, pb.BranchId })
                .ToListAsync(ct))
            .GroupBy(x => x.ProductId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => ResolveBranchSyncId(x.BranchId)).Where(id => id != Guid.Empty).Distinct().ToList());

        return products.Select(p => new ProductSyncDto
        {
            SyncId = p.SyncId, BranchSyncId = ResolveBranchSyncId(p.BranchId), CreatedAt = p.CreatedAt, CreatedBy = p.CreatedBy, UpdatedAt = p.UpdatedAt, UpdatedBy = p.UpdatedBy,
            IsDeleted = p.IsDeleted, DeletedAt = p.DeletedAt, DeletedBy = p.DeletedBy, RowVersion = p.RowVersion,
            Name = p.Name, Description = p.Description, Barcode = p.Barcode, ScientificName = p.ScientificName,
            UsageInstructions = p.UsageInstructions,
            VehicleType = p.VehicleType, ChassisNumber = p.ChassisNumber, CarModel = p.CarModel, VehicleColor = p.VehicleColor,
            PassengerCount = p.PassengerCount, PlateNumber = p.PlateNumber, PlateType = p.PlateType,
            Weight = p.Weight, WeightUnit = p.WeightUnit,
            DiscountType = p.DiscountType, DiscountValue = p.DiscountValue, DiscountExpiresAt = p.DiscountExpiresAt,
            CategorySyncId = catMap.GetValueOrDefault(p.CategoryId),
            ShowInCashier = p.ShowInCashier,
            VisibleBranchSyncIds = visibility.GetValueOrDefault(p.Id) ?? []
        }).ToList();
    }

    private async Task<List<ProductPriceSyncDto>> PullProductPricesAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var products = await QueryTenantBranch(_db.Products, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var types = await QueryTenantBranch(_db.PricingTypes, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var items = await QueryTenantBranchSince(_db.ProductPrices, tenantId, since).ToListAsync(ct);
        return items.Select(p => new ProductPriceSyncDto
        {
            SyncId = p.SyncId, BranchSyncId = ResolveBranchSyncId(p.BranchId), CreatedAt = p.CreatedAt, CreatedBy = p.CreatedBy, UpdatedAt = p.UpdatedAt, UpdatedBy = p.UpdatedBy,
            IsDeleted = p.IsDeleted, DeletedAt = p.DeletedAt, DeletedBy = p.DeletedBy, RowVersion = p.RowVersion,
            ProductSyncId = products.GetValueOrDefault(p.ProductId),
            PricingTypeSyncId = types.GetValueOrDefault(p.PricingTypeId),
            SalePrice = p.SalePrice,
            SalePriceUsd = p.SalePriceUsd,
            PurchasePrice = p.PurchasePrice,
            PurchasePriceUsd = p.PurchasePriceUsd
        }).ToList();
    }

    private async Task<List<WarehouseStockSyncDto>> PullWarehouseStocksAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var wh = await QueryTenantBranch(_db.Warehouses, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var pr = await QueryTenantBranch(_db.Products, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var items = await QueryTenantBranchSince(_db.WarehouseStocks, tenantId, since).ToListAsync(ct);
        return items.Select(s => new WarehouseStockSyncDto
        {
            SyncId = s.SyncId, BranchSyncId = ResolveBranchSyncId(s.BranchId), CreatedAt = s.CreatedAt, CreatedBy = s.CreatedBy, UpdatedAt = s.UpdatedAt, UpdatedBy = s.UpdatedBy,
            IsDeleted = s.IsDeleted, DeletedAt = s.DeletedAt, DeletedBy = s.DeletedBy, RowVersion = s.RowVersion,
            WarehouseSyncId = wh.GetValueOrDefault(s.WarehouseId), ProductSyncId = pr.GetValueOrDefault(s.ProductId),
            Quantity = s.Quantity, OpeningQuantity = s.OpeningQuantity, UnitCost = s.UnitCost, MinQuantity = s.MinQuantity
        }).ToList();
    }

    private async Task<List<WarehouseTransferSyncDto>> PullWarehouseTransfersAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var warehouses = await QueryTenantBranch(_db.Warehouses, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var transfers = await QueryTenantBranchSince(_db.WarehouseTransfers, tenantId, since).ToListAsync(ct);
        return transfers.Select(t => new WarehouseTransferSyncDto
        {
            SyncId = t.SyncId, BranchSyncId = ResolveBranchSyncId(t.BranchId), CreatedAt = t.CreatedAt, CreatedBy = t.CreatedBy, UpdatedAt = t.UpdatedAt, UpdatedBy = t.UpdatedBy,
            IsDeleted = t.IsDeleted, DeletedAt = t.DeletedAt, DeletedBy = t.DeletedBy, RowVersion = t.RowVersion,
            TransferNumber = t.TransferNumber,
            FromWarehouseSyncId = warehouses.GetValueOrDefault(t.FromWarehouseId),
            ToWarehouseSyncId = warehouses.GetValueOrDefault(t.ToWarehouseId),
            Date = t.Date,
            Notes = t.Notes
        }).ToList();
    }

    private async Task<List<WarehouseTransferItemSyncDto>> PullWarehouseTransferItemsAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var transfers = await QueryTenantBranch(_db.WarehouseTransfers, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var products = await QueryTenantBranch(_db.Products, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var items = await QueryTenantBranchSince(_db.WarehouseTransferItems, tenantId, since).ToListAsync(ct);
        return items.Select(i => new WarehouseTransferItemSyncDto
        {
            SyncId = i.SyncId, BranchSyncId = ResolveBranchSyncId(i.BranchId), CreatedAt = i.CreatedAt, CreatedBy = i.CreatedBy, UpdatedAt = i.UpdatedAt, UpdatedBy = i.UpdatedBy,
            IsDeleted = i.IsDeleted, DeletedAt = i.DeletedAt, DeletedBy = i.DeletedBy, RowVersion = i.RowVersion,
            WarehouseTransferSyncId = transfers.GetValueOrDefault(i.WarehouseTransferId),
            ProductSyncId = products.GetValueOrDefault(i.ProductId),
            Quantity = i.Quantity
        }).ToList();
    }

    private async Task<List<InvoiceSyncDto>> PullInvoicesAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var customers = await QueryTenantBranch(_db.Customers, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var suppliers = await QueryTenantBranch(_db.Suppliers, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var warehouses = await QueryTenantBranch(_db.Warehouses, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var cashBoxes = await QueryTenantBranch(_db.CashBoxes, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var invoices = await QueryTenantBranchSince(_db.Invoices, tenantId, since).ToListAsync(ct);
        return invoices.Select(i => new InvoiceSyncDto
        {
            SyncId = i.SyncId, BranchSyncId = ResolveBranchSyncId(i.BranchId), CreatedAt = i.CreatedAt, CreatedBy = i.CreatedBy, UpdatedAt = i.UpdatedAt, UpdatedBy = i.UpdatedBy,
            IsDeleted = i.IsDeleted, DeletedAt = i.DeletedAt, DeletedBy = i.DeletedBy, RowVersion = i.RowVersion,
            InvoiceNumber = i.InvoiceNumber, InvoiceType = i.InvoiceType,
            CustomerSyncId = i.CustomerId.HasValue ? customers.GetValueOrDefault(i.CustomerId.Value) : null,
            SupplierSyncId = i.SupplierId.HasValue ? suppliers.GetValueOrDefault(i.SupplierId.Value) : null,
            WarehouseSyncId = warehouses.GetValueOrDefault(i.WarehouseId),
            PaymentMethod = i.PaymentMethod, Currency = i.Currency, FxRate = i.FxRate, TotalAmount = i.TotalAmount, DiscountAmount = i.DiscountAmount, NetAmount = i.NetAmount,
            CompanyFeePercentage = i.CompanyFeePercentage, CompanyFeeAmount = i.CompanyFeeAmount,
            RoundingAmount = i.RoundingAmount, RoundingType = i.RoundingType,
            CashBoxSyncId = i.CashBoxId.HasValue ? cashBoxes.GetValueOrDefault(i.CashBoxId.Value) : null,
            Date = i.Date, CreditDueDate = i.CreditDueDate, Notes = i.Notes,
            PaidAmount = i.PaidAmount, RemainingAmount = i.RemainingAmount, IsCreditPaid = i.IsCreditPaid
        }).ToList();
    }

    private async Task<List<InvoiceItemSyncDto>> PullInvoiceItemsAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var invoices = await QueryTenantBranch(_db.Invoices, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var products = await QueryTenantBranch(_db.Products, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var pricingTypes = await QueryTenantBranch(_db.PricingTypes, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var items = await QueryTenantBranchSince(_db.InvoiceItems, tenantId, since).ToListAsync(ct);
        return items.Select(i => new InvoiceItemSyncDto
        {
            SyncId = i.SyncId, BranchSyncId = ResolveBranchSyncId(i.BranchId), CreatedAt = i.CreatedAt, CreatedBy = i.CreatedBy, UpdatedAt = i.UpdatedAt, UpdatedBy = i.UpdatedBy,
            IsDeleted = i.IsDeleted, DeletedAt = i.DeletedAt, DeletedBy = i.DeletedBy, RowVersion = i.RowVersion,
            InvoiceSyncId = invoices.GetValueOrDefault(i.InvoiceId),
            ProductSyncId = i.ProductId.HasValue ? products.GetValueOrDefault(i.ProductId.Value) : null,
            PricingTypeSyncId = i.PricingTypeId.HasValue ? pricingTypes.GetValueOrDefault(i.PricingTypeId.Value) : null,
            ItemName = i.ItemName, Quantity = i.Quantity, UnitPrice = i.UnitPrice,
            DiscountAmount = i.DiscountAmount, TotalPrice = i.TotalPrice,
            IsOfferGift = i.IsOfferGift, OfferId = i.OfferId
        }).ToList();
    }

    private async Task<List<InstallmentPlanSyncDto>> PullInstallmentPlansAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var invoices = await QueryTenantBranch(_db.Invoices, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var customers = await QueryTenantBranch(_db.Customers, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var plans = await QueryTenantBranchSince(_db.InstallmentPlans, tenantId, since).ToListAsync(ct);
        return plans.Select(p => new InstallmentPlanSyncDto
        {
            SyncId = p.SyncId, BranchSyncId = ResolveBranchSyncId(p.BranchId), CreatedAt = p.CreatedAt, CreatedBy = p.CreatedBy, UpdatedAt = p.UpdatedAt, UpdatedBy = p.UpdatedBy,
            IsDeleted = p.IsDeleted, DeletedAt = p.DeletedAt, DeletedBy = p.DeletedBy, RowVersion = p.RowVersion,
            InvoiceSyncId = invoices.GetValueOrDefault(p.InvoiceId), CustomerSyncId = customers.GetValueOrDefault(p.CustomerId),
            FileNumber = p.FileNumber, TotalAmount = p.TotalAmount, NumberOfInstallments = p.NumberOfInstallments,
            InstallmentAmount = p.InstallmentAmount, StartDate = p.StartDate, InstallmentType = p.InstallmentType,
            CompanyFeePercentage = p.CompanyFeePercentage, CompanyFeeAmount = p.CompanyFeeAmount
        }).ToList();
    }

    private async Task<List<InstallmentSyncDto>> PullInstallmentsAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var plans = await QueryTenantBranch(_db.InstallmentPlans, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var cashBoxes = await QueryTenantBranch(_db.CashBoxes, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var items = await QueryTenantBranchSince(_db.Installments, tenantId, since).ToListAsync(ct);
        return items.Select(i => new InstallmentSyncDto
        {
            SyncId = i.SyncId, BranchSyncId = ResolveBranchSyncId(i.BranchId), CreatedAt = i.CreatedAt, CreatedBy = i.CreatedBy, UpdatedAt = i.UpdatedAt, UpdatedBy = i.UpdatedBy,
            IsDeleted = i.IsDeleted, DeletedAt = i.DeletedAt, DeletedBy = i.DeletedBy, RowVersion = i.RowVersion,
            InstallmentPlanSyncId = plans.GetValueOrDefault(i.InstallmentPlanId),
            DueDate = i.DueDate, Amount = i.Amount, PaidAmount = i.PaidAmount, RemainingAmount = i.RemainingAmount,
            Status = i.Status, PaymentDate = i.PaymentDate,
            CashBoxSyncId = i.CashBoxId.HasValue ? cashBoxes.GetValueOrDefault(i.CashBoxId.Value) : null
        }).ToList();
    }

    private async Task<List<VoucherSyncDto>> PullVouchersAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var customers = await QueryTenantBranch(_db.Customers, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var suppliers = await QueryTenantBranch(_db.Suppliers, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var investors = await QueryTenantBranch(_db.Investors, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var cashBoxes = await QueryTenantBranch(_db.CashBoxes, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var banks = await QueryTenantBranch(_db.BankAccounts, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var invoices = await QueryTenantBranch(_db.Invoices, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var installments = await QueryTenantBranch(_db.Installments, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var vouchers = await QueryTenantBranchSince(_db.Vouchers, tenantId, since).ToListAsync(ct);
        return vouchers.Select(v => new VoucherSyncDto
        {
            SyncId = v.SyncId, BranchSyncId = ResolveBranchSyncId(v.BranchId), CreatedAt = v.CreatedAt, CreatedBy = v.CreatedBy, UpdatedAt = v.UpdatedAt, UpdatedBy = v.UpdatedBy,
            IsDeleted = v.IsDeleted, DeletedAt = v.DeletedAt, DeletedBy = v.DeletedBy, RowVersion = v.RowVersion,
            VoucherNumber = v.VoucherNumber, VoucherType = v.VoucherType, Currency = v.Currency, FxRate = v.FxRate, Amount = v.Amount, BankFees = v.BankFees,
            CustomerSyncId = v.CustomerId.HasValue ? customers.GetValueOrDefault(v.CustomerId.Value) : null,
            SupplierSyncId = v.SupplierId.HasValue ? suppliers.GetValueOrDefault(v.SupplierId.Value) : null,
            InvestorSyncId = v.InvestorId.HasValue ? investors.GetValueOrDefault(v.InvestorId.Value) : null,
            CashBoxSyncId = cashBoxes.GetValueOrDefault(v.CashBoxId),
            BankAccountSyncId = v.BankAccountId.HasValue ? banks.GetValueOrDefault(v.BankAccountId.Value) : null,
            InvoiceSyncId = v.InvoiceId.HasValue && invoices.TryGetValue(v.InvoiceId.Value, out var invSync) ? invSync : null,
            InstallmentSyncId = v.InstallmentId.HasValue && installments.TryGetValue(v.InstallmentId.Value, out var instSync) ? instSync : null,
            IsReconciled = v.IsReconciled,
            ReconciledAt = v.ReconciledAt,
            ReconciledBy = v.ReconciledBy,
            Date = v.Date, Notes = v.Notes,
            SettlementCurrency = v.SettlementCurrency ?? CustomerBalanceHelper.GetFxSettlementCurrency(v.Notes),
            SettlementAmount = v.SettlementAmount,
            AppliedAmount = v.AppliedAmount,
            AllocationJson = v.AllocationJson
        }).ToList();
    }

    private async Task<List<CurrencyExchangeSyncDto>> PullCurrencyExchangesAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var cashBoxes = await QueryTenantBranch(_db.CashBoxes, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var items = await QueryTenantBranchSince(_db.CurrencyExchanges, tenantId, since).ToListAsync(ct);
        return items.Select(x => new CurrencyExchangeSyncDto
        {
            SyncId = x.SyncId, BranchSyncId = ResolveBranchSyncId(x.BranchId), CreatedAt = x.CreatedAt, CreatedBy = x.CreatedBy,
            UpdatedAt = x.UpdatedAt, UpdatedBy = x.UpdatedBy,
            IsDeleted = x.IsDeleted, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy, RowVersion = x.RowVersion,
            FromCashBoxSyncId = cashBoxes.GetValueOrDefault(x.FromCashBoxId),
            ToCashBoxSyncId = cashBoxes.GetValueOrDefault(x.ToCashBoxId),
            FromCurrency = x.FromCurrency,
            ToCurrency = x.ToCurrency,
            FromAmount = x.FromAmount,
            ToAmount = x.ToAmount,
            FxRate = x.FxRate,
            Date = x.Date,
            Notes = x.Notes
        }).ToList();
    }

    private async Task<List<ExpenseSyncDto>> PullExpensesAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var types = await QueryTenantBranch(_db.ExpenseTypes, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var cashBoxes = await QueryTenantBranch(_db.CashBoxes, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var expenses = await QueryTenantBranchSince(_db.Expenses, tenantId, since).ToListAsync(ct);
        return expenses.Select(e => new ExpenseSyncDto
        {
            SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
            IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
            ExpenseTypeSyncId = types.GetValueOrDefault(e.ExpenseTypeId),
            CashBoxSyncId = cashBoxes.GetValueOrDefault(e.CashBoxId),
            Currency = e.Currency, FxRate = e.FxRate,
            Amount = e.Amount, Date = e.Date, Notes = e.Notes
        }).ToList();
    }

    private async Task<List<TransferSyncDto>> PullTransfersAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var cashBoxes = await QueryTenantBranch(_db.CashBoxes, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var banks = await QueryTenantBranch(_db.BankAccounts, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        Guid ResolveId(TransferAccountType type, int id) => type switch
        {
            TransferAccountType.CashBox => cashBoxes.GetValueOrDefault(id),
            TransferAccountType.Bank => banks.GetValueOrDefault(id),
            _ => Guid.Empty
        };
        var transfers = await QueryTenantBranchSince(_db.Transfers, tenantId, since).ToListAsync(ct);
        return transfers.Select(t => new TransferSyncDto
        {
            SyncId = t.SyncId, BranchSyncId = ResolveBranchSyncId(t.BranchId), CreatedAt = t.CreatedAt, CreatedBy = t.CreatedBy, UpdatedAt = t.UpdatedAt, UpdatedBy = t.UpdatedBy,
            IsDeleted = t.IsDeleted, DeletedAt = t.DeletedAt, DeletedBy = t.DeletedBy, RowVersion = t.RowVersion,
            FromType = t.FromType, FromSyncId = ResolveId(t.FromType, t.FromId),
            ToType = t.ToType, ToSyncId = ResolveId(t.ToType, t.ToId),
            Currency = t.Currency, FxRate = t.FxRate, Amount = t.Amount, Date = t.Date, Notes = t.Notes
        }).ToList();
    }

    private async Task<List<InvestorTransactionSyncDto>> PullInvestorTransactionsAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var investors = await QueryTenantBranch(_db.Investors, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var txs = await QueryTenantBranchSince(_db.InvestorTransactions, tenantId, since).ToListAsync(ct);
        return txs.Select(t => new InvestorTransactionSyncDto
        {
            SyncId = t.SyncId, BranchSyncId = ResolveBranchSyncId(t.BranchId), CreatedAt = t.CreatedAt, CreatedBy = t.CreatedBy, UpdatedAt = t.UpdatedAt, UpdatedBy = t.UpdatedBy,
            IsDeleted = t.IsDeleted, DeletedAt = t.DeletedAt, DeletedBy = t.DeletedBy, RowVersion = t.RowVersion,
            InvestorSyncId = investors.GetValueOrDefault(t.InvestorId),
            Type = t.Type, Amount = t.Amount, Date = t.Date, Notes = t.Notes
        }).ToList();
    }

    private async Task<List<ProfitDistributionDetailSyncDto>> PullProfitDistributionDetailsAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var dists = await QueryTenantBranch(_db.ProfitDistributions, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var investors = await QueryTenantBranch(_db.Investors, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var details = await QueryTenantBranchSince(_db.ProfitDistributionDetails, tenantId, since).ToListAsync(ct);
        return details.Select(d => new ProfitDistributionDetailSyncDto
        {
            SyncId = d.SyncId, BranchSyncId = ResolveBranchSyncId(d.BranchId), CreatedAt = d.CreatedAt, CreatedBy = d.CreatedBy, UpdatedAt = d.UpdatedAt, UpdatedBy = d.UpdatedBy,
            IsDeleted = d.IsDeleted, DeletedAt = d.DeletedAt, DeletedBy = d.DeletedBy, RowVersion = d.RowVersion,
            ProfitDistributionSyncId = dists.GetValueOrDefault(d.ProfitDistributionId),
            InvestorSyncId = investors.GetValueOrDefault(d.InvestorId),
            ProfitPercentage = d.ProfitPercentage, Amount = d.Amount
        }).ToList();
    }

    private async Task<List<CustomerAttachmentSyncDto>> PullCustomerAttachmentsAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var customers = await QueryTenantBranch(_db.Customers, tenantId).ToDictionaryAsync(e => e.Id, e => e.SyncId, ct);
        var attachments = await QueryTenantBranchSince(_db.CustomerAttachments, tenantId, since).ToListAsync(ct);
        return attachments.Select(a => new CustomerAttachmentSyncDto
        {
            SyncId = a.SyncId, BranchSyncId = ResolveBranchSyncId(a.BranchId), CreatedAt = a.CreatedAt, CreatedBy = a.CreatedBy, UpdatedAt = a.UpdatedAt, UpdatedBy = a.UpdatedBy,
            IsDeleted = a.IsDeleted, DeletedAt = a.DeletedAt, DeletedBy = a.DeletedBy, RowVersion = a.RowVersion,
            CustomerSyncId = customers.GetValueOrDefault(a.CustomerId),
            FileName = a.FileName, FilePath = a.FilePath, Description = a.Description, FileData = a.FileData
        }).ToList();
    }

    private async Task<List<CategorySyncDto>> PullCategoriesAsync(int tenantId, DateTime since, CancellationToken ct)
    {
        var categories = await QueryTenantBranchSince(_db.Categories, tenantId, since).ToListAsync(ct);
        var categoryIds = categories.Select(c => c.Id).ToHashSet();
        var visibility = categoryIds.Count == 0
            ? new Dictionary<int, List<Guid>>()
            : (await _db.CategoryBranches.AsNoTracking()
                .Where(cb => cb.TenantId == tenantId && categoryIds.Contains(cb.CategoryId))
                .Select(cb => new { cb.CategoryId, cb.BranchId })
                .ToListAsync(ct))
            .GroupBy(x => x.CategoryId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => ResolveBranchSyncId(x.BranchId)).Where(id => id != Guid.Empty).Distinct().ToList());

        return categories.Select(e => new CategorySyncDto
        {
            SyncId = e.SyncId,
            BranchSyncId = ResolveBranchSyncId(e.BranchId),
            CreatedAt = e.CreatedAt,
            CreatedBy = e.CreatedBy,
            UpdatedAt = e.UpdatedAt,
            UpdatedBy = e.UpdatedBy,
            IsDeleted = e.IsDeleted,
            DeletedAt = e.DeletedAt,
            DeletedBy = e.DeletedBy,
            RowVersion = e.RowVersion,
            Name = e.Name,
            ShowInCashier = e.ShowInCashier,
            PosColorKey = e.PosColorKey,
            VisibleBranchSyncIds = visibility.GetValueOrDefault(e.Id) ?? []
        }).ToList();
    }

    private CategorySyncDto MapCategory(CloudCategory e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
        Name = e.Name, ShowInCashier = e.ShowInCashier, PosColorKey = e.PosColorKey
    };

    private PricingTypeSyncDto MapPricingType(CloudPricingType e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
        Name = e.Name, IsDefault = e.IsDefault, IsActive = e.IsActive
    };

    private BusinessSettingsSyncDto MapBusinessSettings(CloudBusinessSettings e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
        ProductPricingEnabled = e.ProductPricingEnabled,
        UpdateProductPriceOnPurchase = e.UpdateProductPriceOnPurchase,
        PeriodLockEnabled = e.PeriodLockEnabled,
        LockedThroughDate = e.LockedThroughDate,
        MultiCurrencyEnabled = e.MultiCurrencyEnabled
    };

    private ExchangeRateSyncDto MapExchangeRate(CloudExchangeRate e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
        RateDate = e.RateDate,
        UsdToIqd = e.UsdToIqd,
        Notes = e.Notes
    };

    private WarehouseSyncDto MapWarehouse(CloudWarehouse e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
        Name = e.Name, Location = e.Location
    };

    private CustomerSyncDto MapCustomer(CloudCustomer e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
        Name = e.Name, Phone = e.Phone, Address = e.Address, FileNumber = e.FileNumber, Notes = e.Notes,
        IdNumber = e.IdNumber, IdIssuer = e.IdIssuer, MaxCreditLimit = e.MaxCreditLimit
    };

    private SupplierSyncDto MapSupplier(CloudSupplier e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
        Name = e.Name, Phone = e.Phone, Address = e.Address, Notes = e.Notes
    };

    private CashBoxSyncDto MapCashBox(CloudCashBox e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
        Name = e.Name, Balance = e.Balance,
        Currency = e.Currency
    };

    private BankAccountSyncDto MapBankAccount(CloudBankAccount e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
        Name = e.Name, AccountNumber = e.AccountNumber, Balance = e.Balance,
        Currency = e.Currency
    };

    private InvestorSyncDto MapInvestor(CloudInvestor e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
        Name = e.Name, Phone = e.Phone, TotalDeposit = e.TotalDeposit, OpeningBalance = e.OpeningBalance, ProfitPercentage = e.ProfitPercentage
    };

    private ExpenseTypeSyncDto MapExpenseType(CloudExpenseType e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion, Name = e.Name
    };

    private PrintBrandingSettingsSyncDto MapPrintBranding(CloudPrintBrandingSettings e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
        CompanyName = e.CompanyName, Address = e.Address, PhonePrimary = e.PhonePrimary, PhoneSecondary = e.PhoneSecondary,
        Email = e.Email, Details = e.Details, CompanyIdNumber = e.CompanyIdNumber, CompanyIdIssuer = e.CompanyIdIssuer,
        ShowHeaderText = e.ShowHeaderText, ShowHeaderImage = e.ShowHeaderImage,
        HeaderImageData = e.HeaderImageData, HeaderImageContentType = e.HeaderImageContentType,
        ShowFooterText = e.ShowFooterText, FooterText = e.FooterText, ShowFooterImage = e.ShowFooterImage,
        FooterImageData = e.FooterImageData, FooterImageContentType = e.FooterImageContentType,
        ShowThermalLogo = e.ShowThermalLogo, ThermalLogoData = e.ThermalLogoData,
        ThermalLogoContentType = e.ThermalLogoContentType, ThermalNotes = e.ThermalNotes
    };

    private ProfitDistributionSyncDto MapProfitDistribution(CloudProfitDistribution e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
        Date = e.Date, TotalProfit = e.TotalProfit, DistributedAmount = e.DistributedAmount
    };

    private CapitalEntrySyncDto MapCapitalEntry(CloudCapitalEntry e, Dictionary<int, Guid> _) => new()
    {
        SyncId = e.SyncId, BranchSyncId = ResolveBranchSyncId(e.BranchId), CreatedAt = e.CreatedAt, CreatedBy = e.CreatedBy, UpdatedAt = e.UpdatedAt, UpdatedBy = e.UpdatedBy,
        IsDeleted = e.IsDeleted, DeletedAt = e.DeletedAt, DeletedBy = e.DeletedBy, RowVersion = e.RowVersion,
        Amount = e.Amount, Date = e.Date, Type = e.Type, Notes = e.Notes
    };

    #endregion
}
