using AlMuhasib.Cloud.Application.Abstractions;
using AlMuhasib.Cloud.Application.Models;
using AlMuhasib.Cloud.Application.Models.Mobile;
using AlMuhasib.Cloud.Core.Entities;
using AlMuhasib.Cloud.Core.Interfaces;
using AlMuhasib.Cloud.Infrastructure.Data;
using AlMuhasib.Core;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Sync;
using AlMuhasib.Sync.Dtos;
using AlMuhasib.Sync.Requests;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Cloud.Infrastructure.Mobile;

public sealed class CloudMobileWriteService : ICloudMobileWriteService
{
    private readonly CloudDbContext _db;
    private readonly ISyncEngine _syncEngine;
    private readonly ITenantContext _tenantContext;

    public CloudMobileWriteService(
        CloudDbContext db,
        ISyncEngine syncEngine,
        ITenantContext tenantContext)
    {
        _db = db;
        _syncEngine = syncEngine;
        _tenantContext = tenantContext;
    }

    public Task<MobileWriteResponse> UpsertCustomerAsync(int tenantId, CreateCustomerRequest request, string username, CancellationToken ct = default)
    {
        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var dto = new CustomerSyncDto
        {
            SyncId = syncId,
            Name = request.Name.Trim(),
            Phone = request.Phone,
            Address = request.Address,
            FileNumber = string.IsNullOrWhiteSpace(request.FileNumber) ? null : request.FileNumber.Trim(),
            Notes = request.Notes,
            CreatedAt = now,
            CreatedBy = username
        };
        return PushSingleAsync(tenantId, bundle => bundle.Customers.Add(dto), syncId, ct);
    }

    public Task<MobileWriteResponse> UpsertSupplierAsync(int tenantId, CreateSupplierRequest request, string username, CancellationToken ct = default)
    {
        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var dto = new SupplierSyncDto
        {
            SyncId = syncId,
            Name = request.Name.Trim(),
            Phone = request.Phone,
            Address = request.Address,
            Notes = request.Notes,
            CreatedAt = now,
            CreatedBy = username
        };
        return PushSingleAsync(tenantId, bundle => bundle.Suppliers.Add(dto), syncId, ct);
    }

    public Task<MobileWriteResponse> UpsertProductAsync(int tenantId, CreateProductRequest request, string username, CancellationToken ct = default)
    {
        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var dto = new ProductSyncDto
        {
            SyncId = syncId,
            Name = request.Name.Trim(),
            Barcode = request.Barcode,
            ScientificName = request.ScientificName,
            UsageInstructions = request.UsageInstructions,
            Description = request.Description,
            CategorySyncId = request.CategorySyncId,
            CreatedAt = now,
            CreatedBy = username
        };
        return PushSingleAsync(tenantId, bundle => bundle.Products.Add(dto), syncId, ct);
    }

    public Task<MobileWriteResponse> UpsertInvestorAsync(int tenantId, CreateInvestorRequest request, string username, CancellationToken ct = default)
    {
        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var dto = new InvestorSyncDto
        {
            SyncId = syncId,
            Name = request.Name.Trim(),
            Phone = request.Phone,
            ProfitPercentage = request.ProfitPercentage,
            OpeningBalance = request.OpeningBalance,
            TotalDeposit = request.OpeningBalance,
            CreatedAt = now,
            CreatedBy = username
        };
        return PushSingleAsync(tenantId, bundle => bundle.Investors.Add(dto), syncId, ct);
    }

    public Task<MobileWriteResponse> UpsertPricingTypeAsync(int tenantId, UpsertPricingTypeRequest request, string username, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new ArgumentException("اسم نوع التسعير مطلوب");

        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var dto = new PricingTypeSyncDto
        {
            SyncId = syncId,
            Name = request.Name.Trim(),
            IsDefault = request.IsDefault,
            IsActive = request.IsActive,
            CreatedAt = now,
            CreatedBy = username
        };
        return PushSingleAsync(tenantId, bundle => bundle.PricingTypes.Add(dto), syncId, ct);
    }

    public async Task<MobileWriteResponse> DeletePricingTypeAsync(int tenantId, Guid syncId, string username, CancellationToken ct = default)
    {
        var existing = await FindInWriteBranchAsync(_db.PricingTypes, tenantId, syncId, ct);
        if (existing is null)
            return new MobileWriteResponse { SyncId = syncId, Message = "نوع التسعير غير موجود" };

        if (existing.IsDefault)
            throw new ArgumentException("لا يمكن حذف نوع التسعير الافتراضي");

        var writeBranchId = RequireWriteBranchId();
        var inUse = await _db.ProductPrices.IgnoreQueryFilters()
            .AnyAsync(p => p.TenantId == tenantId && p.BranchId == writeBranchId && p.PricingTypeId == existing.Id && !p.IsDeleted, ct);
        if (inUse)
            throw new ArgumentException("نوع التسعير مستخدم في أسعار منتجات");

        var now = DateTime.UtcNow;
        var dto = new PricingTypeSyncDto
        {
            SyncId = existing.SyncId,
            Name = existing.Name,
            IsDefault = existing.IsDefault,
            IsActive = existing.IsActive,
            CreatedAt = existing.CreatedAt,
            CreatedBy = existing.CreatedBy,
            UpdatedAt = now,
            UpdatedBy = username,
            IsDeleted = true,
            DeletedAt = now,
            DeletedBy = username,
            RowVersion = existing.RowVersion
        };
        return await PushSingleAsync(tenantId, bundle => bundle.PricingTypes.Add(dto), syncId, ct);
    }

    public Task<MobileWriteResponse> UpsertProductPriceAsync(int tenantId, UpsertProductPriceRequest request, string username, CancellationToken ct = default)
    {
        if (request.SalePrice < 0 || request.PurchasePrice < 0)
            throw new ArgumentException("الأسعار لا يمكن أن تكون سالبة");

        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var dto = new ProductPriceSyncDto
        {
            SyncId = syncId,
            ProductSyncId = request.ProductSyncId,
            PricingTypeSyncId = request.PricingTypeSyncId,
            SalePrice = request.SalePrice,
            PurchasePrice = request.PurchasePrice,
            CreatedAt = now,
            CreatedBy = username
        };
        return PushSingleAsync(tenantId, bundle => bundle.ProductPrices.Add(dto), syncId, ct);
    }

    public async Task<MobileWriteResponse> DeleteProductPriceAsync(int tenantId, Guid syncId, string username, CancellationToken ct = default)
    {
        var existing = await FindInWriteBranchAsync(_db.ProductPrices, tenantId, syncId, ct);
        if (existing is null)
            return new MobileWriteResponse { SyncId = syncId, Message = "سعر المنتج غير موجود" };

        var writeBranchId = RequireWriteBranchId();
        var product = await _db.Products.IgnoreQueryFilters()
            .FirstAsync(p => p.Id == existing.ProductId && p.BranchId == writeBranchId, ct);
        var pricingType = await _db.PricingTypes.IgnoreQueryFilters()
            .FirstAsync(t => t.Id == existing.PricingTypeId && t.BranchId == writeBranchId, ct);

        var now = DateTime.UtcNow;
        var dto = new ProductPriceSyncDto
        {
            SyncId = existing.SyncId,
            ProductSyncId = product.SyncId,
            PricingTypeSyncId = pricingType.SyncId,
            SalePrice = existing.SalePrice,
            PurchasePrice = existing.PurchasePrice,
            CreatedAt = existing.CreatedAt,
            CreatedBy = existing.CreatedBy,
            UpdatedAt = now,
            UpdatedBy = username,
            IsDeleted = true,
            DeletedAt = now,
            DeletedBy = username,
            RowVersion = existing.RowVersion
        };
        return await PushSingleAsync(tenantId, bundle => bundle.ProductPrices.Add(dto), syncId, ct);
    }

    public async Task<BusinessSettingsDto> UpdateBusinessSettingsAsync(
        int tenantId, UpdateBusinessSettingsRequest request, string username, CancellationToken ct = default)
    {
        var writeBranchId = RequireWriteBranchId();
        var existing = await _db.BusinessSettings.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.BranchId == writeBranchId && !s.IsDeleted, ct);

        var nextMultiCurrency = request.MultiCurrencyEnabled ?? existing?.MultiCurrencyEnabled ?? false;
        var currentMultiCurrency = existing?.MultiCurrencyEnabled ?? false;
        if (nextMultiCurrency != currentMultiCurrency)
            await EnsureTenantOwnerCanChangeMultiCurrencyAsync(tenantId, ct);

        var syncId = existing?.SyncId ?? ProductPricingSyncIds.BusinessSettings;
        var now = DateTime.UtcNow;
        var dto = new BusinessSettingsSyncDto
        {
            SyncId = syncId,
            ProductPricingEnabled = request.ProductPricingEnabled,
            UpdateProductPriceOnPurchase = request.UpdateProductPriceOnPurchase,
            PeriodLockEnabled = request.PeriodLockEnabled ?? existing?.PeriodLockEnabled ?? false,
            LockedThroughDate = request.PeriodLockEnabled == false
                ? null
                : request.LockedThroughDate ?? existing?.LockedThroughDate,
            MultiCurrencyEnabled = nextMultiCurrency,
            CreatedAt = existing?.CreatedAt ?? now,
            CreatedBy = existing?.CreatedBy ?? username,
            UpdatedAt = now,
            UpdatedBy = username,
            RowVersion = existing?.RowVersion
        };

        var response = await _syncEngine.PushAsync(tenantId, new SyncPushRequest
        {
            Data = new SyncDataBundle { BusinessSettings = [dto] }
        }, ct);
        if (response.Conflicts.Count > 0)
            throw new InvalidOperationException(response.Conflicts[0].Reason);

        if (request.ProductPricingEnabled)
            await EnsureDefaultPricingTypeAsync(tenantId, username, ct);

        var saved = await _db.BusinessSettings.AsNoTracking()
            .FirstAsync(s => s.TenantId == tenantId && s.SyncId == syncId, ct);
        return new BusinessSettingsDto
        {
            SyncId = saved.SyncId,
            ProductPricingEnabled = saved.ProductPricingEnabled,
            UpdateProductPriceOnPurchase = saved.UpdateProductPriceOnPurchase,
            PeriodLockEnabled = saved.PeriodLockEnabled,
            LockedThroughDate = saved.LockedThroughDate,
            MultiCurrencyEnabled = saved.MultiCurrencyEnabled
        };
    }

    /// <summary>حساب المالك = أقدم حساب نشط للمستأجر.</summary>
    private async Task EnsureTenantOwnerCanChangeMultiCurrencyAsync(int tenantId, CancellationToken ct)
    {
        var accountId = _tenantContext.TenantAccountId;
        if (accountId is not > 0)
            throw new UnauthorizedAccessException("يجب تسجيل الدخول لتغيير إعداد تعدد العملات.");

        var ownerId = await _db.TenantAccounts.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.IsActive)
            .OrderBy(a => a.CreatedAt)
            .ThenBy(a => a.Id)
            .Select(a => (int?)a.Id)
            .FirstOrDefaultAsync(ct);

        if (ownerId is null || ownerId.Value != accountId.Value)
            throw new UnauthorizedAccessException("تغيير تعدد العملات مسموح لحساب المالك فقط.");
    }

    public async Task<MobileWriteResponse> CreateInvoiceAsync(int tenantId, CreateInvoiceRequest request, string username, CancellationToken ct = default)
    {
        ValidateInvoiceRequest(request);

        var (invoiceCurrency, invoiceFxRate) = await CloudMultiCurrencyFeatureGate.ApplyForWriteAsync(
            _db, tenantId, request.Currency, request.FxRate, "فاتورة موبايل", ct);
        request.Currency = invoiceCurrency;
        request.FxRate = invoiceFxRate;

        // تطابق عملة الفاتورة مع القاصة عند وجودها (بعد فرض مفتاح الميزة)
        if (request.CashBoxSyncId is { } cashBoxSyncId && cashBoxSyncId != Guid.Empty)
        {
            var cashBoxCurrency = await _db.CashBoxes.AsNoTracking()
                .Where(c => c.TenantId == tenantId && c.SyncId == cashBoxSyncId && !c.IsDeleted)
                .Select(c => (AccountingCurrency?)c.Currency)
                .FirstOrDefaultAsync(ct);
            if (cashBoxCurrency is null)
                throw new ArgumentException("القاصة غير موجودة");
            AccountingCurrencyRules.EnsureSameCurrency(
                invoiceCurrency, cashBoxCurrency.Value, "الفاتورة", "القاصة");
        }

        var invoiceSyncId = request.SyncId ?? Guid.NewGuid();

        // Idempotent retry: already fully saved with this SyncId.
        var writeBranchIdForInvoice = RequireWriteBranchId();
        var existingInvoice = await _db.Invoices
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.TenantId == tenantId && i.BranchId == writeBranchIdForInvoice && i.SyncId == invoiceSyncId, ct);
        if (existingInvoice is not null &&
            !existingInvoice.IsDeleted &&
            !string.IsNullOrWhiteSpace(existingInvoice.InvoiceNumber))
        {
            return new MobileWriteResponse
            {
                SyncId = invoiceSyncId,
                InvoiceNumber = existingInvoice.InvoiceNumber,
                Message = "تم حفظ الفاتورة بنجاح"
            };
        }

        var now = DateTime.UtcNow;
        var items = request.Items.Select(i =>
        {
            return new CreateInvoiceItemRequest
            {
                ProductSyncId = i.ProductSyncId,
                PricingTypeSyncId = i.PricingTypeSyncId,
                ItemName = string.IsNullOrWhiteSpace(i.ItemName) ? "بند" : i.ItemName.Trim(),
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
                DiscountAmount = i.DiscountAmount
            };
        }).ToList();

        foreach (var item in items)
        {
            item.UnitPrice = AccountingCurrencyHelper.NormalizeAmount(item.UnitPrice, request.Currency);
            item.DiscountAmount = AccountingCurrencyHelper.NormalizeAmount(
                Math.Max(0m, item.DiscountAmount), request.Currency);
            var gross = Math.Abs(item.Quantity * item.UnitPrice);
            if (item.DiscountAmount > gross)
                item.DiscountAmount = gross;
        }

        decimal subtotal = AccountingCurrencyHelper.NormalizeAmount(
            items.Sum(i => i.Quantity * i.UnitPrice - i.DiscountAmount), request.Currency);
        var headerDiscount = AccountingCurrencyHelper.NormalizeAmount(
            Math.Clamp(request.DiscountAmount, 0m, Math.Max(0m, subtotal)), request.Currency);
        decimal netBeforeRounding = AccountingCurrencyHelper.NormalizeAmount(
            subtotal - headerDiscount, request.Currency);
        decimal rounding = CalculateRounding(netBeforeRounding, request.InvoiceType, request.Currency);
        decimal netAmount = AccountingCurrencyHelper.NormalizeAmount(
            netBeforeRounding + rounding, request.Currency);

        var isCredit = request.PaymentMethod == PaymentMethod.Credit;
        var isInstallment = request.PaymentMethod == PaymentMethod.Installment
                            || request.InvoiceType == InvoiceType.Installment;

        if ((isCredit || isInstallment) && request.CustomerSyncId is { } customerSyncId && customerSyncId != Guid.Empty)
        {
            await EnsureCustomerCreditAllowedAsync(
                tenantId,
                customerSyncId,
                netAmount,
                isInstallment,
                request.Currency,
                request.FxRate,
                ct);
        }

        var invoiceDto = new InvoiceSyncDto
        {
            SyncId = invoiceSyncId,
            InvoiceNumber = string.Empty,
            InvoiceType = request.InvoiceType,
            CustomerSyncId = request.CustomerSyncId,
            SupplierSyncId = request.SupplierSyncId,
            WarehouseSyncId = request.WarehouseSyncId,
            PaymentMethod = request.PaymentMethod,
            Currency = invoiceCurrency,
            FxRate = invoiceFxRate,
            TotalAmount = subtotal,
            DiscountAmount = headerDiscount,
            NetAmount = netAmount,
            RoundingAmount = rounding,
            RoundingType = request.InvoiceType == InvoiceType.Purchase || request.InvoiceType == InvoiceType.PurchaseReturn
                ? RoundingType.RoundUp
                : RoundingType.RoundDown,
            CashBoxSyncId = request.CashBoxSyncId,
            Date = request.Date == default ? DateTime.UtcNow : request.Date,
            CreditDueDate = request.CreditDueDate,
            Notes = request.Notes,
            PaidAmount = isCredit ? 0 : netAmount,
            RemainingAmount = isCredit ? netAmount : 0,
            IsCreditPaid = !isCredit,
            CreatedAt = now,
            CreatedBy = username
        };

        var itemDtos = new List<InvoiceItemSyncDto>();
        foreach (var item in items)
        {
            itemDtos.Add(new InvoiceItemSyncDto
            {
                SyncId = Guid.NewGuid(),
                InvoiceSyncId = invoiceSyncId,
                ProductSyncId = item.ProductSyncId,
                PricingTypeSyncId = item.PricingTypeSyncId,
                ItemName = item.ItemName,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                DiscountAmount = item.DiscountAmount,
                TotalPrice = item.Quantity * item.UnitPrice - item.DiscountAmount,
                CreatedAt = now,
                CreatedBy = username
            });
        }

        InstallmentPlanSyncDto? planDto = null;
        var installmentDtos = new List<InstallmentSyncDto>();
        if (isInstallment && request.InstallmentPlan is not null && request.CustomerSyncId.HasValue)
        {
            var plan = request.InstallmentPlan;
            var planSyncId = Guid.NewGuid();
            var (feePct, feeAmt) = CompanyFeeHelper.ResolveForInstallment(netAmount, plan.InstallmentType);
            invoiceDto.CompanyFeePercentage = feePct;
            invoiceDto.CompanyFeeAmount = feeAmt;

            var installmentAmount = Math.Floor(netAmount / plan.NumberOfInstallments);
            planDto = new InstallmentPlanSyncDto
            {
                SyncId = planSyncId,
                InvoiceSyncId = invoiceSyncId,
                CustomerSyncId = request.CustomerSyncId.Value,
                FileNumber = plan.FileNumber,
                TotalAmount = netAmount,
                NumberOfInstallments = plan.NumberOfInstallments,
                InstallmentAmount = installmentAmount,
                StartDate = plan.StartDate == default ? DateTime.Today : plan.StartDate,
                InstallmentType = plan.InstallmentType,
                CompanyFeePercentage = feePct,
                CompanyFeeAmount = feeAmt,
                CreatedAt = now,
                CreatedBy = username
            };

            for (var i = 0; i < plan.NumberOfInstallments; i++)
            {
                var amount = i < plan.NumberOfInstallments - 1
                    ? installmentAmount
                    : netAmount - installmentAmount * (plan.NumberOfInstallments - 1);
                installmentDtos.Add(new InstallmentSyncDto
                {
                    SyncId = Guid.NewGuid(),
                    InstallmentPlanSyncId = planSyncId,
                    DueDate = planDto.StartDate.AddMonths(i),
                    Amount = amount,
                    PaidAmount = 0,
                    RemainingAmount = amount,
                    Status = InstallmentStatus.Pending,
                    CreatedAt = now,
                    CreatedBy = username
                });
            }
        }

        var bundle = new SyncDataBundle();
        bundle.Invoices.Add(invoiceDto);
        bundle.InvoiceItems.AddRange(itemDtos);
        if (planDto is not null)
        {
            bundle.InstallmentPlans.Add(planDto);
            bundle.Installments.AddRange(installmentDtos);
        }

        var pushResponse = await _syncEngine.PushAsync(tenantId, new SyncPushRequest { Data = bundle }, ct);
        if (pushResponse.Conflicts.Count > 0)
        {
            await RollbackOrphanInvoiceBundleAsync(tenantId, invoiceSyncId, username, ct);
            return new MobileWriteResponse
            {
                SyncId = invoiceSyncId,
                Message = "تعذر حفظ الفاتورة",
                Conflicts = pushResponse.Conflicts
            };
        }

        await ApplyInvoiceBusinessLogicAsync(tenantId, invoiceSyncId, username, ct);

        var saved = await _db.Invoices.AsNoTracking()
            .FirstAsync(i => i.TenantId == tenantId && i.SyncId == invoiceSyncId, ct);

        return new MobileWriteResponse
        {
            SyncId = invoiceSyncId,
            InvoiceNumber = saved.InvoiceNumber,
            Message = "تم حفظ الفاتورة بنجاح",
            Conflicts = pushResponse.Conflicts
        };
    }

    public async Task<MobileWriteResponse> UpsertCashBoxAsync(int tenantId, UpsertCashBoxRequest request, string username, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new ArgumentException("اسم الصندوق مطلوب");

        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var balance = request.OpeningBalance;
        var currency = request.Currency;

        if (request.SyncId is { } existingSyncId)
        {
            var existing = await _db.CashBoxes.AsNoTracking()
                .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.SyncId == existingSyncId && !c.IsDeleted, ct);
            if (existing is not null)
            {
                // العملة والرصيد ثابتان بعد الإنشاء — التعديل يغيّر الاسم فقط
                balance = existing.Balance;
                currency = existing.Currency;
            }
            else
            {
                (currency, _) = await CloudMultiCurrencyFeatureGate.ApplyForWriteAsync(
                    _db, tenantId, currency, 1m, "قاصة موبايل", ct);
            }
        }
        else
        {
            (currency, _) = await CloudMultiCurrencyFeatureGate.ApplyForWriteAsync(
                _db, tenantId, currency, 1m, "قاصة موبايل", ct);
        }

        var dto = new CashBoxSyncDto
        {
            SyncId = syncId,
            Name = request.Name.Trim(),
            Balance = balance,
            Currency = currency,
            CreatedAt = now,
            CreatedBy = username,
            UpdatedAt = now,
            UpdatedBy = username
        };
        return await PushSingleAsync(tenantId, bundle => bundle.CashBoxes.Add(dto), syncId, ct);
    }

    public async Task<MobileWriteResponse> UpsertBankAccountAsync(int tenantId, UpsertBankAccountRequest request, string username, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new ArgumentException("اسم الحساب البنكي مطلوب");

        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var balance = request.OpeningBalance;
        var currency = request.Currency;

        if (request.SyncId is { } existingSyncId)
        {
            var existing = await _db.BankAccounts.AsNoTracking()
                .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.SyncId == existingSyncId && !b.IsDeleted, ct);
            if (existing is not null)
            {
                balance = existing.Balance;
                currency = existing.Currency;
            }
            else
            {
                (currency, _) = await CloudMultiCurrencyFeatureGate.ApplyForWriteAsync(
                    _db, tenantId, currency, 1m, "حساب بنكي موبايل", ct);
            }
        }
        else
        {
            (currency, _) = await CloudMultiCurrencyFeatureGate.ApplyForWriteAsync(
                _db, tenantId, currency, 1m, "حساب بنكي موبايل", ct);
        }

        var dto = new BankAccountSyncDto
        {
            SyncId = syncId,
            Name = request.Name.Trim(),
            AccountNumber = request.AccountNumber,
            Balance = balance,
            Currency = currency,
            CreatedAt = now,
            CreatedBy = username,
            UpdatedAt = now,
            UpdatedBy = username
        };
        return await PushSingleAsync(tenantId, bundle => bundle.BankAccounts.Add(dto), syncId, ct);
    }

    public Task<MobileWriteResponse> UpsertExpenseTypeAsync(int tenantId, UpsertExpenseTypeRequest request, string username, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new ArgumentException("اسم نوع المصروف مطلوب");

        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var dto = new ExpenseTypeSyncDto
        {
            SyncId = syncId,
            Name = request.Name.Trim(),
            CreatedAt = now,
            CreatedBy = username
        };
        return PushSingleAsync(tenantId, bundle => bundle.ExpenseTypes.Add(dto), syncId, ct);
    }

    public async Task<MobileWriteResponse> CreateVoucherAsync(int tenantId, CreateVoucherRequest request, string username, CancellationToken ct = default)
    {
        if (request.Amount <= 0)
            throw new ArgumentException("مبلغ السند يجب أن يكون أكبر من صفر");
        if (request.CashBoxSyncId == Guid.Empty)
            throw new ArgumentException("الصندوق مطلوب");

        switch (request.VoucherType)
        {
            case VoucherType.BankReceipt when !request.BankAccountSyncId.HasValue:
                throw new ArgumentException("يجب تحديد المصرف لسند القبض المصرفي");
            case VoucherType.InvestorDeposit or VoucherType.InvestorWithdrawal when !request.InvestorSyncId.HasValue:
                throw new ArgumentException("يجب تحديد المستثمر");
            case VoucherType.Receipt or VoucherType.DebtReceipt when !request.CustomerSyncId.HasValue:
                throw new ArgumentException("يجب تحديد العميل");
        }

        var enteredFxRate = request.FxRate;
        var enteredSettlement = request.SettlementCurrency;
        var (voucherCurrency, voucherFxRate) = await CloudMultiCurrencyFeatureGate.ApplyForWriteAsync(
            _db, tenantId, request.Currency, request.FxRate, "سند موبايل", ct);
        voucherFxRate = AccountingCurrencyRules.KeepSettlementFxRate(
            voucherCurrency, enteredSettlement, voucherFxRate, enteredFxRate);
        request.Currency = voucherCurrency;
        request.FxRate = voucherFxRate;

        var cashBoxCurrency = await _db.CashBoxes.AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.SyncId == request.CashBoxSyncId && !c.IsDeleted)
            .Select(c => (AccountingCurrency?)c.Currency)
            .FirstOrDefaultAsync(ct)
            ?? throw new ArgumentException("القاصة غير موجودة");
        AccountingCurrencyRules.EnsureSameCurrency(
            voucherCurrency, cashBoxCurrency, "السند", "القاصة");

        if (request.VoucherType == VoucherType.BankReceipt && request.BankAccountSyncId is { } bankSyncId)
        {
            var bankCurrency = await _db.BankAccounts.AsNoTracking()
                .Where(b => b.TenantId == tenantId && b.SyncId == bankSyncId && !b.IsDeleted)
                .Select(b => (AccountingCurrency?)b.Currency)
                .FirstOrDefaultAsync(ct)
                ?? throw new ArgumentException("المصرف غير موجود");
            AccountingCurrencyRules.EnsureSameCurrency(
                voucherCurrency, bankCurrency, "السند", "المصرف");
        }

        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var dto = new VoucherSyncDto
        {
            SyncId = syncId,
            VoucherNumber = string.Empty,
            VoucherType = request.VoucherType,
            Currency = voucherCurrency,
            FxRate = voucherFxRate,
            Amount = request.Amount,
            BankFees = request.BankFees,
            CustomerSyncId = request.CustomerSyncId,
            SupplierSyncId = request.SupplierSyncId,
            InvestorSyncId = request.InvestorSyncId,
            CashBoxSyncId = request.CashBoxSyncId,
            BankAccountSyncId = request.BankAccountSyncId,
            Date = request.Date == default ? DateTime.UtcNow : request.Date,
            Notes = request.Notes,
            SettlementCurrency = request.SettlementCurrency
                ?? CustomerBalanceHelper.GetFxSettlementCurrency(request.Notes),
            CreatedAt = now,
            CreatedBy = username
        };

        var pushResponse = await _syncEngine.PushAsync(tenantId, new SyncPushRequest
        {
            Data = new SyncDataBundle { Vouchers = [dto] }
        }, ct);

        if (pushResponse.Conflicts.Count > 0)
        {
            return new MobileWriteResponse
            {
                SyncId = syncId,
                Message = "تعذر حفظ السند",
                Conflicts = pushResponse.Conflicts
            };
        }

        await ApplyVoucherBusinessLogicAsync(tenantId, syncId, username, ct);

        var saved = await _db.Vouchers.AsNoTracking()
            .FirstAsync(v => v.TenantId == tenantId && v.SyncId == syncId, ct);

        return new MobileWriteResponse
        {
            SyncId = syncId,
            InvoiceNumber = saved.VoucherNumber,
            Message = "تم حفظ السند بنجاح",
            Conflicts = pushResponse.Conflicts
        };
    }

    public async Task<MobileWriteResponse> CreateExpenseAsync(int tenantId, CreateExpenseRequest request, string username, CancellationToken ct = default)
    {
        if (request.Amount <= 0)
            throw new ArgumentException("مبلغ المصروف يجب أن يكون أكبر من صفر");
        if (request.ExpenseTypeSyncId == Guid.Empty)
            throw new ArgumentException("نوع المصروف مطلوب");
        if (request.CashBoxSyncId == Guid.Empty)
            throw new ArgumentException("الصندوق مطلوب");

        var (expenseCurrency, expenseFxRate) = await CloudMultiCurrencyFeatureGate.ApplyForWriteAsync(
            _db, tenantId, request.Currency, request.FxRate, "مصروف موبايل", ct);
        request.Currency = expenseCurrency;
        request.FxRate = expenseFxRate;

        var cashBoxPreview = await _db.CashBoxes.AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.SyncId == request.CashBoxSyncId && !c.IsDeleted)
            .Select(c => new { c.Currency, c.Balance })
            .FirstOrDefaultAsync(ct)
            ?? throw new ArgumentException("القاصة غير موجودة");
        AccountingCurrencyRules.EnsureSameCurrency(
            expenseCurrency, cashBoxPreview.Currency, "المصروف", "القاصة");
        if (cashBoxPreview.Balance < request.Amount)
            throw new ArgumentException($"رصيد الصندوق ({cashBoxPreview.Balance:N0}) غير كافٍ");

        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var dto = new ExpenseSyncDto
        {
            SyncId = syncId,
            ExpenseTypeSyncId = request.ExpenseTypeSyncId,
            Currency = expenseCurrency,
            FxRate = expenseFxRate,
            Amount = request.Amount,
            Date = request.Date == default ? DateTime.UtcNow : request.Date,
            CashBoxSyncId = request.CashBoxSyncId,
            Notes = request.Notes,
            CreatedAt = now,
            CreatedBy = username
        };

        var pushResponse = await _syncEngine.PushAsync(tenantId, new SyncPushRequest
        {
            Data = new SyncDataBundle { Expenses = [dto] }
        }, ct);

        if (pushResponse.Conflicts.Count > 0)
        {
            return new MobileWriteResponse
            {
                SyncId = syncId,
                Message = "تعذر حفظ المصروف",
                Conflicts = pushResponse.Conflicts
            };
        }

        var expense = await _db.Expenses
            .FirstAsync(e => e.TenantId == tenantId && e.SyncId == syncId, ct);
        var cashBox = await _db.CashBoxes
            .FirstAsync(c => c.TenantId == tenantId && c.Id == expense.CashBoxId, ct);
        AccountingCurrencyRules.EnsureSameCurrency(
            expense.Currency, cashBox.Currency, "المصروف", "القاصة");
        if (cashBox.Balance < request.Amount)
            throw new ArgumentException($"رصيد الصندوق ({cashBox.Balance:N0}) غير كافٍ");

        cashBox.Balance -= request.Amount;
        cashBox.UpdatedAt = DateTime.UtcNow;
        cashBox.UpdatedBy = username;
        await _db.SaveChangesAsync(ct);

        return new MobileWriteResponse
        {
            SyncId = syncId,
            Message = "تم حفظ المصروف بنجاح",
            Conflicts = pushResponse.Conflicts
        };
    }

    public async Task<MobileWriteResponse> CreateTransferAsync(int tenantId, CreateTransferRequest request, string username, CancellationToken ct = default)
    {
        if (request.Amount <= 0)
            throw new ArgumentException("مبلغ التحويل يجب أن يكون أكبر من صفر");
        if (request.FromSyncId == Guid.Empty || request.ToSyncId == Guid.Empty)
            throw new ArgumentException("حساب المصدر والهدف مطلوبان");
        if (request.FromType == request.ToType && request.FromSyncId == request.ToSyncId)
            throw new ArgumentException("لا يمكن التحويل لنفس الحساب");

        var (transferCurrency, transferFxRate) = await CloudMultiCurrencyFeatureGate.ApplyForWriteAsync(
            _db, tenantId, request.Currency, request.FxRate, "تحويل موبايل", ct);
        request.Currency = transferCurrency;
        request.FxRate = transferFxRate;

        var fromCurrency = await ResolveTransferAccountCurrencyAsync(
            tenantId, request.FromType, request.FromSyncId, ct);
        var toCurrency = await ResolveTransferAccountCurrencyAsync(
            tenantId, request.ToType, request.ToSyncId, ct);
        AccountingCurrencyRules.EnsureSameCurrency(fromCurrency, toCurrency, "حساب المصدر", "حساب الهدف");
        AccountingCurrencyRules.EnsureSameCurrency(transferCurrency, fromCurrency, "التحويل", "حساب المصدر");

        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var dto = new TransferSyncDto
        {
            SyncId = syncId,
            FromType = request.FromType,
            FromSyncId = request.FromSyncId,
            ToType = request.ToType,
            ToSyncId = request.ToSyncId,
            Currency = transferCurrency,
            FxRate = transferFxRate,
            Amount = request.Amount,
            Date = request.Date == default ? DateTime.UtcNow : request.Date,
            Notes = request.Notes,
            CreatedAt = now,
            CreatedBy = username
        };

        var pushResponse = await _syncEngine.PushAsync(tenantId, new SyncPushRequest
        {
            Data = new SyncDataBundle { Transfers = [dto] }
        }, ct);

        if (pushResponse.Conflicts.Count > 0)
        {
            return new MobileWriteResponse
            {
                SyncId = syncId,
                Message = "تعذر حفظ التحويل",
                Conflicts = pushResponse.Conflicts
            };
        }

        await ApplyTransferBalancesAsync(tenantId, request, username, ct);

        return new MobileWriteResponse
        {
            SyncId = syncId,
            Message = "تم حفظ التحويل بنجاح",
            Conflicts = pushResponse.Conflicts
        };
    }

    public async Task<MobileWriteResponse> CreateCurrencyExchangeAsync(
        int tenantId, CreateCurrencyExchangeRequest request, string username, CancellationToken ct = default)
    {
        if (request.FromCashBoxSyncId == Guid.Empty || request.ToCashBoxSyncId == Guid.Empty)
            throw new ArgumentException("قاصة المصدر والوجهة مطلوبتان");
        if (request.FromCashBoxSyncId == request.ToCashBoxSyncId)
            throw new ArgumentException("اختر قاصتين مختلفتين");
        if (request.FromAmount <= 0)
            throw new ArgumentException("أدخل مبلغاً أكبر من صفر");

        var fromBox = await _db.CashBoxes.FirstOrDefaultAsync(
            c => c.TenantId == tenantId && c.SyncId == request.FromCashBoxSyncId && !c.IsDeleted, ct)
            ?? throw new ArgumentException("قاصة المصدر غير موجودة");
        var toBox = await _db.CashBoxes.FirstOrDefaultAsync(
            c => c.TenantId == tenantId && c.SyncId == request.ToCashBoxSyncId && !c.IsDeleted, ct)
            ?? throw new ArgumentException("قاصة الوجهة غير موجودة");

        if (fromBox.Currency == toBox.Currency)
            throw new ArgumentException("الصيرفة تتطلب قاصتين بعملتين مختلفتين (دينار ودولار)");

        var fxInput = request.FxRate is > 0 ? request.FxRate.Value : 0m;
        if (fxInput <= 0)
        {
            var latest = await _db.ExchangeRates.AsNoTracking()
                .Where(r => r.TenantId == tenantId && !r.IsDeleted)
                .OrderByDescending(r => r.RateDate)
                .Select(r => (decimal?)r.UsdToIqd)
                .FirstOrDefaultAsync(ct);
            fxInput = latest ?? 0m;
        }

        var (_, fx) = await CloudMultiCurrencyFeatureGate.ApplyForWriteAsync(
            _db, tenantId, AccountingCurrency.USD, fxInput, "صيرفة موبايل", ct);
        if (fx <= 0)
            throw new ArgumentException("أدخل سعر صرف صالحاً أو سجّل سعراً من شاشة أسعار الصرف");

        var fromCurrency = fromBox.Currency;
        var toCurrency = toBox.Currency;
        var normalizedFrom = fromCurrency == AccountingCurrency.USD
            ? AccountingCurrencyHelper.RoundUsd(request.FromAmount)
            : AccountingCurrencyHelper.RoundIqd(request.FromAmount);

        if (fromBox.Balance < normalizedFrom)
            throw new ArgumentException(
                $"رصيد قاصة المصدر غير كافٍ (المتاح: {AccountingCurrencyHelper.Format(fromBox.Balance, fromCurrency)})");

        var toAmount = AccountingCurrencyHelper.Convert(normalizedFrom, fromCurrency, toCurrency, fx);
        var syncId = request.SyncId is { } s && s != Guid.Empty ? s : Guid.NewGuid();
        var now = DateTime.UtcNow;
        var date = request.Date == default ? DateTime.UtcNow : request.Date;

        var dto = new CurrencyExchangeSyncDto
        {
            SyncId = syncId,
            FromCashBoxSyncId = request.FromCashBoxSyncId,
            ToCashBoxSyncId = request.ToCashBoxSyncId,
            FromCurrency = fromCurrency,
            ToCurrency = toCurrency,
            FromAmount = normalizedFrom,
            ToAmount = toAmount,
            FxRate = AccountingCurrencyHelper.RoundIqd(fx),
            Date = date,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            CreatedAt = now,
            CreatedBy = username
        };

        var pushResponse = await _syncEngine.PushAsync(tenantId, new SyncPushRequest
        {
            Data = new SyncDataBundle { CurrencyExchanges = [dto] }
        }, ct);

        if (pushResponse.Conflicts.Count > 0)
        {
            return new MobileWriteResponse
            {
                SyncId = syncId,
                Message = "تعذر حفظ الصيرفة",
                Conflicts = pushResponse.Conflicts
            };
        }

        // Re-load tracked boxes and adjust balances (sync upsert does not move cash).
        fromBox = await _db.CashBoxes.FirstAsync(
            c => c.TenantId == tenantId && c.SyncId == request.FromCashBoxSyncId && !c.IsDeleted, ct);
        toBox = await _db.CashBoxes.FirstAsync(
            c => c.TenantId == tenantId && c.SyncId == request.ToCashBoxSyncId && !c.IsDeleted, ct);

        if (fromBox.Balance < normalizedFrom)
            throw new ArgumentException("رصيد قاصة المصدر غير كافٍ");

        fromBox.Balance -= normalizedFrom;
        fromBox.UpdatedAt = now;
        fromBox.UpdatedBy = username;
        toBox.Balance += toAmount;
        toBox.UpdatedAt = now;
        toBox.UpdatedBy = username;
        await _db.SaveChangesAsync(ct);

        return new MobileWriteResponse
        {
            SyncId = syncId,
            Message = "تم حفظ الصيرفة بنجاح",
            Conflicts = pushResponse.Conflicts
        };
    }

    public Task<MobileWriteResponse> UpsertWarehouseAsync(int tenantId, UpsertWarehouseRequest request, string username, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new ArgumentException("اسم المستودع مطلوب");

        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var dto = new WarehouseSyncDto
        {
            SyncId = syncId,
            Name = request.Name.Trim(),
            Location = request.Location,
            CreatedAt = now,
            CreatedBy = username
        };
        return PushSingleAsync(tenantId, bundle => bundle.Warehouses.Add(dto), syncId, ct);
    }

    public async Task<MobileWriteResponse> CreateWarehouseTransferAsync(
        int tenantId, CreateWarehouseTransferRequest request, string username, CancellationToken ct = default)
    {
        if (request.FromWarehouseSyncId == Guid.Empty || request.ToWarehouseSyncId == Guid.Empty)
            throw new ArgumentException("المستودع المصدر والهدف مطلوبان");
        if (request.FromWarehouseSyncId == request.ToWarehouseSyncId)
            throw new ArgumentException("لا يمكن النقل لنفس المستودع");
        if (request.Items.Count == 0)
            throw new ArgumentException("يجب إضافة بند واحد على الأقل");
        if (request.Items.Any(i => i.Quantity <= 0 || i.ProductSyncId == Guid.Empty))
            throw new ArgumentException("بنود النقل غير صالحة");

        var syncId = request.SyncId ?? Guid.NewGuid();
        var now = DateTime.UtcNow;
        var transferDto = new WarehouseTransferSyncDto
        {
            SyncId = syncId,
            TransferNumber = string.Empty,
            FromWarehouseSyncId = request.FromWarehouseSyncId,
            ToWarehouseSyncId = request.ToWarehouseSyncId,
            Date = request.Date == default ? DateTime.UtcNow : request.Date,
            Notes = request.Notes,
            CreatedAt = now,
            CreatedBy = username
        };

        var itemDtos = request.Items.Select(i => new WarehouseTransferItemSyncDto
        {
            SyncId = Guid.NewGuid(),
            WarehouseTransferSyncId = syncId,
            ProductSyncId = i.ProductSyncId,
            Quantity = i.Quantity,
            CreatedAt = now,
            CreatedBy = username
        }).ToList();

        var pushResponse = await _syncEngine.PushAsync(tenantId, new SyncPushRequest
        {
            Data = new SyncDataBundle
            {
                WarehouseTransfers = [transferDto],
                WarehouseTransferItems = itemDtos
            }
        }, ct);

        if (pushResponse.Conflicts.Count > 0)
        {
            return new MobileWriteResponse
            {
                SyncId = syncId,
                Message = "تعذر حفظ نقل المخزون",
                Conflicts = pushResponse.Conflicts
            };
        }

        await ApplyWarehouseTransferStockAsync(tenantId, syncId, username, ct);

        var saved = await _db.WarehouseTransfers.AsNoTracking()
            .FirstAsync(t => t.TenantId == tenantId && t.SyncId == syncId, ct);

        return new MobileWriteResponse
        {
            SyncId = syncId,
            InvoiceNumber = saved.TransferNumber,
            Message = "تم حفظ نقل المخزون بنجاح",
            Conflicts = pushResponse.Conflicts
        };
    }

    public async Task<MobileWriteResponse> AdjustStockAsync(
        int tenantId, CreateStockAdjustmentRequest request, string username, CancellationToken ct = default)
    {
        if (request.WarehouseSyncId == Guid.Empty)
            throw new ArgumentException("المستودع مطلوب");
        if (request.Items.Count == 0)
            throw new ArgumentException("يجب تحديد أصناف للتسوية");

        var warehouse = await _db.Warehouses.AsNoTracking()
            .FirstOrDefaultAsync(w => w.TenantId == tenantId && w.SyncId == request.WarehouseSyncId && !w.IsDeleted, ct)
            ?? throw new ArgumentException("المستودع غير موجود");

        var now = DateTime.UtcNow;
        var stockDtos = new List<WarehouseStockSyncDto>();

        foreach (var item in request.Items)
        {
            if (item.ProductSyncId == Guid.Empty || item.NewQuantity < 0)
                throw new ArgumentException("بيانات تسوية المخزون غير صالحة");

            var product = await _db.Products.AsNoTracking()
                .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.SyncId == item.ProductSyncId && !p.IsDeleted, ct)
                ?? throw new ArgumentException("المنتج غير موجود");

            var stockBranchId = RequireWriteBranchId();
            if (warehouse.BranchId != stockBranchId || product.BranchId != stockBranchId)
                throw new ArgumentException("المستودع أو المنتج لا ينتمي للفرع الحالي");
            var existing = await _db.WarehouseStocks.IgnoreQueryFilters()
                .FirstOrDefaultAsync(s =>
                    s.TenantId == tenantId &&
                    s.BranchId == stockBranchId &&
                    s.WarehouseId == warehouse.Id &&
                    s.ProductId == product.Id &&
                    !s.IsDeleted, ct);

            stockDtos.Add(new WarehouseStockSyncDto
            {
                SyncId = existing?.SyncId ?? Guid.NewGuid(),
                WarehouseSyncId = request.WarehouseSyncId,
                ProductSyncId = item.ProductSyncId,
                Quantity = item.NewQuantity,
                OpeningQuantity = existing?.OpeningQuantity ?? 0,
                UnitCost = existing?.UnitCost ?? 0,
                MinQuantity = existing?.MinQuantity ?? 0,
                CreatedAt = existing?.CreatedAt ?? now,
                CreatedBy = existing?.CreatedBy ?? username,
                UpdatedAt = now,
                UpdatedBy = username,
                RowVersion = existing?.RowVersion
            });
        }

        var branchSyncId = await ResolveWriteBranchSyncIdAsync(tenantId, ct);
        var stockBundle = new SyncDataBundle { WarehouseStocks = stockDtos };
        StampBranchSyncId(stockBundle, branchSyncId);
        var pushResponse = await _syncEngine.PushAsync(tenantId, new SyncPushRequest
        {
            Data = stockBundle
        }, ct);

        return new MobileWriteResponse
        {
            SyncId = stockDtos.FirstOrDefault()?.SyncId ?? Guid.Empty,
            Message = pushResponse.Conflicts.Count == 0 ? "تم تسوية المخزون بنجاح" : "تعذر تسوية المخزون",
            Conflicts = pushResponse.Conflicts
        };
    }

    public async Task<MobileWriteResponse> PayInstallmentAsync(
        int tenantId, Guid installmentSyncId, PayInstallmentRequest request, string username, CancellationToken ct = default)
    {
        if (request.Amount <= 0)
            throw new ArgumentException("مبلغ الدفعة يجب أن يكون أكبر من صفر");
        if (request.CashBoxSyncId == Guid.Empty)
            throw new ArgumentException("الصندوق مطلوب");

        var installment = await _db.Installments.AsNoTracking()
            .Include(i => i.InstallmentPlan)
            .FirstOrDefaultAsync(i => i.TenantId == tenantId && i.SyncId == installmentSyncId && !i.IsDeleted, ct)
            ?? throw new ArgumentException("القسط غير موجود");

        if (installment.Status == InstallmentStatus.Paid)
            throw new ArgumentException("القسط مدفوع بالكامل");

        var cashBox = await _db.CashBoxes.AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.SyncId == request.CashBoxSyncId && !c.IsDeleted, ct)
            ?? throw new ArgumentException("الصندوق غير موجود");

        if (installment.InstallmentPlan?.InvoiceId is int invoiceId)
        {
            var invoiceCurrency = await _db.Invoices.AsNoTracking()
                .Where(i => i.TenantId == tenantId && i.Id == invoiceId && !i.IsDeleted)
                .Select(i => (AccountingCurrency?)i.Currency)
                .FirstOrDefaultAsync(ct);
            if (invoiceCurrency is not null)
            {
                AccountingCurrencyRules.EnsureSameCurrency(
                    invoiceCurrency.Value, cashBox.Currency, "فاتورة القسط", "القاصة");
            }
        }

        var payAmount = Math.Min(request.Amount, installment.RemainingAmount);
        var now = DateTime.UtcNow;
        var paymentDate = request.PaymentDate ?? DateTime.UtcNow;
        var newPaid = installment.PaidAmount + payAmount;
        var newRemaining = Math.Max(0, installment.Amount - newPaid);
        var newStatus = newRemaining <= 0 ? InstallmentStatus.Paid : InstallmentStatus.PartiallyPaid;

        var installmentDto = new InstallmentSyncDto
        {
            SyncId = installment.SyncId,
            InstallmentPlanSyncId = installment.InstallmentPlan.SyncId,
            DueDate = installment.DueDate,
            Amount = installment.Amount,
            PaidAmount = newPaid,
            RemainingAmount = newRemaining,
            Status = newStatus,
            PaymentDate = paymentDate,
            CashBoxSyncId = cashBox.SyncId,
            CreatedAt = installment.CreatedAt,
            CreatedBy = installment.CreatedBy,
            UpdatedAt = now,
            UpdatedBy = username,
            RowVersion = installment.RowVersion
        };

        var pushResponse = await _syncEngine.PushAsync(tenantId, new SyncPushRequest
        {
            Data = new SyncDataBundle { Installments = [installmentDto] }
        }, ct);

        if (pushResponse.Conflicts.Count > 0)
        {
            return new MobileWriteResponse
            {
                SyncId = installmentSyncId,
                Message = "تعذر تسجيل الدفعة",
                Conflicts = pushResponse.Conflicts
            };
        }

        var cashBoxEntity = await _db.CashBoxes
            .FirstAsync(c => c.TenantId == tenantId && c.SyncId == request.CashBoxSyncId, ct);
        cashBoxEntity.Balance += payAmount;
        cashBoxEntity.UpdatedAt = now;
        cashBoxEntity.UpdatedBy = username;
        await _db.SaveChangesAsync(ct);

        return new MobileWriteResponse
        {
            SyncId = installmentSyncId,
            Message = "تم تسجيل دفعة القسط بنجاح",
            Conflicts = pushResponse.Conflicts
        };
    }

    private async Task ApplyVoucherBusinessLogicAsync(int tenantId, Guid voucherSyncId, string username, CancellationToken ct)
    {
        var voucher = await _db.Vouchers
            .FirstOrDefaultAsync(v => v.TenantId == tenantId && v.SyncId == voucherSyncId, ct)
            ?? throw new InvalidOperationException("Voucher not found after sync");

        if (string.IsNullOrWhiteSpace(voucher.VoucherNumber))
        {
            voucher.VoucherNumber = await GenerateVoucherNumberAsync(tenantId, voucher.VoucherType, ct);
            voucher.UpdatedAt = DateTime.UtcNow;
            voucher.UpdatedBy = username;
        }

        var cashBox = await _db.CashBoxes.FirstAsync(c => c.TenantId == tenantId && c.Id == voucher.CashBoxId, ct);
        AccountingCurrencyRules.EnsureSameCurrency(
            voucher.Currency, cashBox.Currency, "السند", "القاصة");
        voucher.FxRate = AccountingCurrencyRules.RequireFxRateOrThrow(
            voucher.Currency, voucher.FxRate, "سند موبايل");

        switch (voucher.VoucherType)
        {
            case VoucherType.Receipt:
                cashBox.Balance += voucher.Amount;
                if (voucher.CustomerId.HasValue)
                    await ApplyPartySettlementAsync(tenantId, voucher, username, ct);
                break;
            case VoucherType.DebtReceipt:
                cashBox.Balance += voucher.Amount;
                if (voucher.CustomerId.HasValue)
                    await ApplyPartySettlementAsync(tenantId, voucher, username, ct);
                break;
            case VoucherType.Payment:
                if (cashBox.Balance < voucher.Amount)
                    throw new ArgumentException($"رصيد الصندوق ({cashBox.Balance:N0}) غير كافٍ");
                cashBox.Balance -= voucher.Amount;
                if (voucher.SupplierId.HasValue || voucher.CustomerId.HasValue)
                    await ApplyPartySettlementAsync(tenantId, voucher, username, ct);
                break;
            case VoucherType.BankReceipt:
            {
                var bank = await _db.BankAccounts.FirstAsync(
                    b => b.TenantId == tenantId && b.Id == voucher.BankAccountId!.Value, ct);
                AccountingCurrencyRules.EnsureSameCurrency(
                    voucher.Currency, bank.Currency, "السند", "المصرف");
                var net = voucher.Amount - voucher.BankFees;
                if (bank.Balance < voucher.Amount)
                    throw new ArgumentException($"رصيد المصرف ({bank.Balance:N0}) غير كافٍ");
                bank.Balance -= voucher.Amount;
                bank.UpdatedAt = DateTime.UtcNow;
                bank.UpdatedBy = username;
                cashBox.Balance += net;
                break;
            }
            case VoucherType.InvestorDeposit:
            {
                var investor = await _db.Investors.FirstAsync(
                    i => i.TenantId == tenantId && i.Id == voucher.InvestorId!.Value, ct);
                cashBox.Balance += voucher.Amount;
                investor.TotalDeposit += voucher.Amount;
                investor.UpdatedAt = DateTime.UtcNow;
                investor.UpdatedBy = username;
                break;
            }
            case VoucherType.InvestorWithdrawal:
            {
                var investor = await _db.Investors.FirstAsync(
                    i => i.TenantId == tenantId && i.Id == voucher.InvestorId!.Value, ct);
                if (cashBox.Balance < voucher.Amount)
                    throw new ArgumentException($"رصيد الصندوق ({cashBox.Balance:N0}) غير كافٍ");
                cashBox.Balance -= voucher.Amount;
                investor.TotalDeposit -= voucher.Amount;
                investor.UpdatedAt = DateTime.UtcNow;
                investor.UpdatedBy = username;
                break;
            }
        }

        cashBox.UpdatedAt = DateTime.UtcNow;
        cashBox.UpdatedBy = username;
        await _db.SaveChangesAsync(ct);
    }

    private async Task ApplyPartySettlementAsync(
        int tenantId, CloudVoucher voucher, string username, CancellationToken ct)
    {
        if (voucher.AppliedAmount.HasValue || CustomerBalanceHelper.IsDebtReceiptApplied(voucher.Notes))
            return;

        var settlementCurrency = voucher.SettlementCurrency
            ?? CustomerBalanceHelper.GetFxSettlementCurrency(voucher.Notes)
            ?? voucher.Currency;

        var invoices = new List<SettlementOpenDocument>();
        var installments = new List<SettlementOpenDocument>();

        if (voucher.VoucherType is VoucherType.Receipt or VoucherType.DebtReceipt && voucher.CustomerId.HasValue)
        {
            if (voucher.InstallmentId.HasValue)
            {
                var installment = await _db.Installments
                    .Include(i => i.InstallmentPlan).ThenInclude(p => p.Invoice)
                    .FirstOrDefaultAsync(i => i.TenantId == tenantId && i.Id == voucher.InstallmentId, ct);
                if (installment is not null)
                {
                    installments.Add(new SettlementOpenDocument
                    {
                        Id = installment.Id,
                        Date = installment.DueDate,
                        NetAmount = installment.Amount,
                        PaidAmount = installment.PaidAmount,
                        RemainingAmount = installment.RemainingAmount,
                        Currency = installment.InstallmentPlan?.Invoice?.Currency ?? voucher.Currency
                    });
                }
            }
            else if (voucher.InvoiceId.HasValue)
            {
                var invoice = await _db.Invoices.FirstOrDefaultAsync(
                    i => i.TenantId == tenantId && i.Id == voucher.InvoiceId, ct);
                if (invoice is not null)
                    invoices.Add(ToCloudInvoiceDocument(invoice));
            }
            else
            {
                var creditInvoices = await _db.Invoices
                    .Where(i => i.TenantId == tenantId &&
                                i.CustomerId == voucher.CustomerId &&
                                (i.InvoiceType == InvoiceType.Sale || i.InvoiceType == InvoiceType.Installment) &&
                                i.PaymentMethod == PaymentMethod.Credit &&
                                i.RemainingAmount > 0)
                    .OrderBy(i => i.Date).ThenBy(i => i.Id)
                    .ToListAsync(ct);
                invoices.AddRange(creditInvoices.Select(ToCloudInvoiceDocument));

                var openInstallments = await _db.Installments
                    .Include(i => i.InstallmentPlan).ThenInclude(p => p.Invoice)
                    .Where(i => i.TenantId == tenantId &&
                                i.InstallmentPlan.CustomerId == voucher.CustomerId &&
                                i.RemainingAmount > 0)
                    .OrderBy(i => i.DueDate).ThenBy(i => i.Id)
                    .ToListAsync(ct);
                installments.AddRange(openInstallments.Select(i => new SettlementOpenDocument
                {
                    Id = i.Id,
                    Date = i.DueDate,
                    NetAmount = i.Amount,
                    PaidAmount = i.PaidAmount,
                    RemainingAmount = i.RemainingAmount,
                    Currency = i.InstallmentPlan?.Invoice?.Currency ?? AccountingCurrency.IQD
                }));
            }
        }
        else if (voucher.VoucherType == VoucherType.Payment && voucher.SupplierId.HasValue)
        {
            var purchases = await _db.Invoices
                .Where(i => i.TenantId == tenantId &&
                            i.SupplierId == voucher.SupplierId &&
                            i.InvoiceType == InvoiceType.Purchase &&
                            i.PaymentMethod == PaymentMethod.Credit &&
                            i.RemainingAmount > 0 &&
                            (voucher.InvoiceId == null || i.Id == voucher.InvoiceId))
                .OrderBy(i => i.Date).ThenBy(i => i.Id)
                .ToListAsync(ct);
            invoices.AddRange(purchases.Select(ToCloudInvoiceDocument));
        }

        var plan = VoucherSettlementMath.Build(new VoucherSettlementRequest
        {
            VoucherType = voucher.VoucherType,
            CashCurrency = voucher.Currency,
            CashAmount = voucher.Amount,
            FxRate = voucher.FxRate,
            SettlementCurrency = settlementCurrency,
            HasCustomer = voucher.CustomerId.HasValue,
            HasSupplier = voucher.SupplierId.HasValue,
            LinkedInvoiceId = voucher.InvoiceId,
            LinkedInstallmentId = voucher.InstallmentId,
            Invoices = invoices,
            Installments = installments
        });

        if (!plan.PersistBreakdown)
            return;

        foreach (var slice in plan.Slices)
        {
            if (slice.Kind == VoucherAllocationTargetKind.Invoice)
            {
                var invoice = await _db.Invoices.FirstAsync(i => i.TenantId == tenantId && i.Id == slice.TargetId, ct);
                var pay = Math.Min(slice.Amount, Math.Max(0, invoice.RemainingAmount));
                invoice.PaidAmount += pay;
                invoice.RemainingAmount = Math.Max(0, invoice.NetAmount - invoice.PaidAmount);
                invoice.IsCreditPaid = invoice.RemainingAmount <= 0;
                invoice.UpdatedAt = DateTime.UtcNow;
                invoice.UpdatedBy = username;
            }
            else
            {
                var installment = await _db.Installments.FirstAsync(i => i.TenantId == tenantId && i.Id == slice.TargetId, ct);
                var pay = Math.Min(slice.Amount, Math.Max(0, installment.RemainingAmount));
                installment.PaidAmount += pay;
                installment.RemainingAmount = installment.Amount - installment.PaidAmount;
                installment.CashBoxId = voucher.CashBoxId;
                installment.PaymentDate = voucher.Date;
                installment.UpdatedAt = DateTime.UtcNow;
                installment.UpdatedBy = username;
                installment.Status = installment.RemainingAmount <= 0
                    ? InstallmentStatus.Paid
                    : InstallmentStatus.PartiallyPaid;
            }
        }

        voucher.SettlementCurrency = plan.SettlementCurrency;
        voucher.SettlementAmount = plan.SettlementAmount;
        voucher.AppliedAmount = plan.AppliedAmount;
        voucher.AllocationJson = VoucherSettlementMath.SerializeSlices(plan.Slices);
        voucher.Notes = VoucherSettlementMath.StampNotes(voucher.Notes, plan, voucher.Currency);
        voucher.UpdatedAt = DateTime.UtcNow;
        voucher.UpdatedBy = username;
    }

    private static SettlementOpenDocument ToCloudInvoiceDocument(CloudInvoice invoice) => new()
    {
        Id = invoice.Id,
        Date = invoice.Date,
        NetAmount = invoice.NetAmount,
        PaidAmount = invoice.PaidAmount,
        RemainingAmount = invoice.RemainingAmount,
        Currency = invoice.Currency
    };

    private async Task ApplyTransferBalancesAsync(
        int tenantId, CreateTransferRequest request, string username, CancellationToken ct)
    {
        async Task<(AccountingCurrency Currency, Action Adjust)> ResolveAsync(
            TransferAccountType type, Guid syncId, decimal delta)
        {
            if (type == TransferAccountType.CashBox)
            {
                var box = await _db.CashBoxes.FirstAsync(
                    c => c.TenantId == tenantId && c.SyncId == syncId && !c.IsDeleted, ct);
                if (delta < 0 && box.Balance < -delta)
                    throw new ArgumentException($"رصيد الصندوق ({box.Balance:N0}) غير كافٍ");
                return (box.Currency, () =>
                {
                    box.Balance += delta;
                    box.UpdatedAt = DateTime.UtcNow;
                    box.UpdatedBy = username;
                });
            }

            var bank = await _db.BankAccounts.FirstAsync(
                b => b.TenantId == tenantId && b.SyncId == syncId && !b.IsDeleted, ct);
            if (delta < 0 && bank.Balance < -delta)
                throw new ArgumentException($"رصيد المصرف ({bank.Balance:N0}) غير كافٍ");
            return (bank.Currency, () =>
            {
                bank.Balance += delta;
                bank.UpdatedAt = DateTime.UtcNow;
                bank.UpdatedBy = username;
            });
        }

        var from = await ResolveAsync(request.FromType, request.FromSyncId, -request.Amount);
        var to = await ResolveAsync(request.ToType, request.ToSyncId, request.Amount);
        AccountingCurrencyRules.EnsureSameCurrency(from.Currency, to.Currency, "حساب المصدر", "حساب الهدف");
        AccountingCurrencyRules.EnsureSameCurrency(request.Currency, from.Currency, "التحويل", "حساب المصدر");

        from.Adjust();
        to.Adjust();
        await _db.SaveChangesAsync(ct);
    }

    private async Task<AccountingCurrency> ResolveTransferAccountCurrencyAsync(
        int tenantId, TransferAccountType type, Guid syncId, CancellationToken ct)
    {
        if (type == TransferAccountType.CashBox)
        {
            return await _db.CashBoxes.AsNoTracking()
                .Where(c => c.TenantId == tenantId && c.SyncId == syncId && !c.IsDeleted)
                .Select(c => (AccountingCurrency?)c.Currency)
                .FirstOrDefaultAsync(ct)
                ?? throw new ArgumentException("حساب المصدر/الهدف (قاصة) غير موجود");
        }

        return await _db.BankAccounts.AsNoTracking()
            .Where(b => b.TenantId == tenantId && b.SyncId == syncId && !b.IsDeleted)
            .Select(b => (AccountingCurrency?)b.Currency)
            .FirstOrDefaultAsync(ct)
            ?? throw new ArgumentException("حساب المصدر/الهدف (مصرف) غير موجود");
    }

    private async Task ApplyWarehouseTransferStockAsync(int tenantId, Guid transferSyncId, string username, CancellationToken ct)
    {
        var transfer = await _db.WarehouseTransfers
            .Include(t => t.Items)
            .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.SyncId == transferSyncId, ct)
            ?? throw new InvalidOperationException("Warehouse transfer not found");

        if (string.IsNullOrWhiteSpace(transfer.TransferNumber))
        {
            transfer.TransferNumber = await GenerateWarehouseTransferNumberAsync(tenantId, ct);
            transfer.UpdatedAt = DateTime.UtcNow;
            transfer.UpdatedBy = username;
        }

        foreach (var item in transfer.Items.Where(i => !i.IsDeleted))
        {
            var fromStock = await _db.WarehouseStocks.FirstOrDefaultAsync(s =>
                s.TenantId == tenantId &&
                s.WarehouseId == transfer.FromWarehouseId &&
                s.ProductId == item.ProductId &&
                !s.IsDeleted, ct);

            if (fromStock is null || fromStock.Quantity < item.Quantity)
                throw new ArgumentException("الكمية غير كافية في المستودع المصدر");

            fromStock.Quantity -= item.Quantity;
            fromStock.UpdatedAt = DateTime.UtcNow;
            fromStock.UpdatedBy = username;

            var toStock = await _db.WarehouseStocks.FirstOrDefaultAsync(s =>
                s.TenantId == tenantId &&
                s.WarehouseId == transfer.ToWarehouseId &&
                s.ProductId == item.ProductId &&
                !s.IsDeleted, ct);

            if (toStock is null)
            {
                await _db.WarehouseStocks.AddAsync(new CloudWarehouseStock
                {
                    TenantId = tenantId,
                    SyncId = Guid.NewGuid(),
                    WarehouseId = transfer.ToWarehouseId,
                    ProductId = item.ProductId,
                    Quantity = item.Quantity,
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = username
                }, ct);
            }
            else
            {
                toStock.Quantity += item.Quantity;
                toStock.UpdatedAt = DateTime.UtcNow;
                toStock.UpdatedBy = username;
            }
        }

        await _db.SaveChangesAsync(ct);
    }

    private async Task<string> GenerateVoucherNumberAsync(int tenantId, VoucherType type, CancellationToken ct)
    {
        var prefix = type switch
        {
            VoucherType.Receipt => "RCV",
            VoucherType.Payment => "PAY",
            VoucherType.BankReceipt => "BRV",
            VoucherType.InvestorDeposit => "IDP",
            VoucherType.InvestorWithdrawal => "IWD",
            VoucherType.DebtReceipt => "DRC",
            _ => "VCH"
        };

        var numbers = await _db.Vouchers.AsNoTracking()
            .Where(v => v.TenantId == tenantId && v.VoucherType == type && v.VoucherNumber.StartsWith(prefix + "-"))
            .Select(v => v.VoucherNumber)
            .ToListAsync(ct);

        var max = 0;
        foreach (var num in numbers)
        {
            var parts = num.Split('-');
            if (parts.Length == 2 && int.TryParse(parts[1], out var seq) && seq > max)
                max = seq;
        }

        return $"{prefix}-{(max + 1):D4}";
    }

    private async Task<string> GenerateWarehouseTransferNumberAsync(int tenantId, CancellationToken ct)
    {
        const string prefix = "WTR";
        var year = DateTime.Now.Year;
        var numberPrefix = $"{prefix}-{year}-";
        var numbers = await _db.WarehouseTransfers.AsNoTracking()
            .Where(t => t.TenantId == tenantId && t.TransferNumber.StartsWith(numberPrefix))
            .Select(t => t.TransferNumber)
            .ToListAsync(ct);

        var max = 0;
        foreach (var num in numbers)
        {
            if (num.Length > numberPrefix.Length &&
                int.TryParse(num[numberPrefix.Length..], out var seq) && seq > max)
                max = seq;
        }

        return $"{prefix}-{year}-{(max + 1):D5}";
    }

    private async Task ApplyInvoiceBusinessLogicAsync(int tenantId, Guid invoiceSyncId, string username, CancellationToken ct)
    {
        var invoice = await _db.Invoices
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.TenantId == tenantId && i.SyncId == invoiceSyncId, ct)
            ?? throw new InvalidOperationException("Invoice not found after sync");

        if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
        {
            invoice.InvoiceNumber = await CloudInvoiceNumberHelper.GenerateNextAsync(_db, tenantId, invoice.InvoiceType, ct);
            invoice.UpdatedBy = username;
            invoice.UpdatedAt = DateTime.UtcNow;
        }

        var affectsStock = invoice.InvoiceType is InvoiceType.Purchase or InvoiceType.Sale
            or InvoiceType.Installment or InvoiceType.PurchaseReturn;

        if (affectsStock)
        {
            foreach (var item in invoice.Items.Where(i => !i.IsDeleted && i.ProductId.HasValue))
            {
                var stock = await _db.WarehouseStocks
                    .FirstOrDefaultAsync(s =>
                        s.TenantId == tenantId &&
                        s.WarehouseId == invoice.WarehouseId &&
                        s.ProductId == item.ProductId!.Value, ct);

                if (invoice.InvoiceType == InvoiceType.Purchase)
                {
                    if (stock is not null)
                    {
                        stock.Quantity += item.Quantity;
                        stock.UpdatedBy = username;
                        stock.UpdatedAt = DateTime.UtcNow;
                    }
                    else
                    {
                        await _db.WarehouseStocks.AddAsync(new CloudWarehouseStock
                        {
                            TenantId = tenantId,
                            SyncId = Guid.NewGuid(),
                            WarehouseId = invoice.WarehouseId,
                            ProductId = item.ProductId!.Value,
                            Quantity = item.Quantity,
                            CreatedBy = username,
                            CreatedAt = DateTime.UtcNow
                        }, ct);
                    }
                }
                else
                {
                    if (stock is not null)
                    {
                        stock.Quantity -= item.Quantity;
                        stock.UpdatedBy = username;
                        stock.UpdatedAt = DateTime.UtcNow;
                    }
                }
            }
        }

        if (invoice.InvoiceType == InvoiceType.Purchase)
            await ApplyPurchasePriceUpdatesAsync(tenantId, invoice, username, ct);

        decimal? returnCashMovement = null;
        if (invoice.InvoiceType is InvoiceType.SaleReturn or InvoiceType.PurchaseReturn)
            returnCashMovement = await ApplyReturnCreditImpactCloudAsync(tenantId, invoice, username, ct);

        var cashAmount = returnCashMovement
            ?? (invoice.PaymentMethod == PaymentMethod.Cash
                ? invoice.NetAmount
                : invoice.PaymentMethod == PaymentMethod.Credit
                    ? Math.Max(0, invoice.PaidAmount)
                    : 0m);

        if (cashAmount > 0 && invoice.CashBoxId.HasValue)
        {
            var cashBox = await _db.CashBoxes.FirstOrDefaultAsync(
                c => c.TenantId == tenantId && c.Id == invoice.CashBoxId.Value, ct);
            if (cashBox is not null)
            {
                AccountingCurrencyRules.EnsureSameCurrency(
                    invoice.Currency, cashBox.Currency, "الفاتورة", "القاصة");

                if (invoice.InvoiceType == InvoiceType.Purchase)
                    cashBox.Balance -= cashAmount;
                else if (invoice.InvoiceType == InvoiceType.PurchaseReturn)
                    cashBox.Balance += cashAmount;
                else if (invoice.InvoiceType == InvoiceType.SaleReturn)
                    cashBox.Balance -= cashAmount;
                else
                    cashBox.Balance += cashAmount;

                cashBox.UpdatedBy = username;
                cashBox.UpdatedAt = DateTime.UtcNow;
            }
        }

        await _db.SaveChangesAsync(ct);
    }

    private async Task<decimal> ApplyReturnCreditImpactCloudAsync(
        int tenantId,
        CloudInvoice returnInvoice,
        string username,
        CancellationToken ct)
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

        var openQuery = _db.Invoices.Where(i =>
            i.TenantId == tenantId &&
            i.InvoiceType == originalType &&
            i.PaymentMethod == PaymentMethod.Credit &&
            i.Currency == returnInvoice.Currency &&
            i.RemainingAmount > 0 &&
            !i.IsDeleted);

        if (returnInvoice.InvoiceType == InvoiceType.PurchaseReturn)
        {
            if (!returnInvoice.SupplierId.HasValue)
                return 0;
            openQuery = openQuery.Where(i => i.SupplierId == returnInvoice.SupplierId);
        }
        else
        {
            if (!returnInvoice.CustomerId.HasValue)
                return 0;
            openQuery = openQuery.Where(i => i.CustomerId == returnInvoice.CustomerId);
        }

        var openInvoices = await openQuery
            .OrderBy(i => i.Date)
            .ThenBy(i => i.Id)
            .Select(i => new { i.Id, i.Date, i.NetAmount, i.PaidAmount, i.RemainingAmount })
            .ToListAsync(ct);

        if (returnInvoice.RelatedInvoiceId is int relatedId
            && relatedId > 0
            && openInvoices.All(i => i.Id != relatedId))
        {
            var related = await _db.Invoices
                .Where(i => i.TenantId == tenantId &&
                            i.Id == relatedId &&
                            i.InvoiceType == originalType &&
                            i.PaymentMethod == PaymentMethod.Credit &&
                            i.Currency == returnInvoice.Currency &&
                            i.RemainingAmount > 0 &&
                            !i.IsDeleted)
                .Select(i => new { i.Id, i.Date, i.NetAmount, i.PaidAmount, i.RemainingAmount, i.SupplierId, i.CustomerId })
                .FirstOrDefaultAsync(ct);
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
            var entities = await _db.Invoices
                .Where(i => i.TenantId == tenantId && ids.Contains(i.Id))
                .ToListAsync(ct);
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

    private async Task ApplyPurchasePriceUpdatesAsync(int tenantId, CloudInvoice invoice, string username, CancellationToken ct)
    {
        var settings = await _db.BusinessSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && !s.IsDeleted, ct);
        if (settings is null || !settings.UpdateProductPriceOnPurchase)
            return;

        foreach (var item in invoice.Items.Where(i => !i.IsDeleted && i.ProductId.HasValue && i.PricingTypeId.HasValue))
        {
            var price = await _db.ProductPrices.FirstOrDefaultAsync(p =>
                p.TenantId == tenantId &&
                p.ProductId == item.ProductId!.Value &&
                p.PricingTypeId == item.PricingTypeId!.Value &&
                !p.IsDeleted, ct);

            if (price is null)
            {
                await _db.ProductPrices.AddAsync(new CloudProductPrice
                {
                    TenantId = tenantId,
                    SyncId = Guid.NewGuid(),
                    ProductId = item.ProductId!.Value,
                    PricingTypeId = item.PricingTypeId!.Value,
                    SalePrice = 0,
                    PurchasePrice = item.UnitPrice,
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = username
                }, ct);
            }
            else
            {
                price.PurchasePrice = item.UnitPrice;
                price.UpdatedAt = DateTime.UtcNow;
                price.UpdatedBy = username;
            }
        }
    }

    private async Task EnsureDefaultPricingTypeAsync(int tenantId, string username, CancellationToken ct)
    {
        var branchId = RequireWriteBranchId();
        var hasDefault = await _db.PricingTypes.IgnoreQueryFilters()
            .AnyAsync(t => t.TenantId == tenantId && t.BranchId == branchId && !t.IsDeleted && t.IsDefault, ct);
        if (hasDefault)
            return;

        var existing = await _db.PricingTypes.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.BranchId == branchId && !t.IsDeleted &&
                (t.SyncId == ProductPricingSyncIds.DefaultPricingType || t.Name == "سعر مفرد"), ct);
        if (existing is not null)
        {
            existing.IsDefault = true;
            existing.IsActive = true;
            existing.UpdatedAt = DateTime.UtcNow;
            existing.UpdatedBy = username;
            await _db.SaveChangesAsync(ct);
            return;
        }

        _db.PricingTypes.Add(new CloudPricingType
        {
            TenantId = tenantId,
            SyncId = ProductPricingSyncIds.DefaultPricingType,
            Name = "سعر مفرد",
            IsDefault = true,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = username
        });
        await _db.SaveChangesAsync(ct);
    }

    private async Task<MobileWriteResponse> PushSingleAsync(
        int tenantId,
        Action<SyncDataBundle> configure,
        Guid syncId,
        CancellationToken ct)
    {
        var branchSyncId = await ResolveWriteBranchSyncIdAsync(tenantId, ct);
        var bundle = new SyncDataBundle();
        configure(bundle);
        StampBranchSyncId(bundle, branchSyncId);
        var response = await _syncEngine.PushAsync(tenantId, new SyncPushRequest { Data = bundle }, ct);
        return new MobileWriteResponse
        {
            SyncId = syncId,
            Message = response.Conflicts.Count == 0 ? "تم الحفظ بنجاح" : "تعذر الحفظ",
            Conflicts = response.Conflicts
        };
    }


    private int RequireWriteBranchId() => _tenantContext.RequireWriteBranchId();

    private async Task<T?> FindInWriteBranchAsync<T>(
        DbSet<T> set, int tenantId, Guid syncId, CancellationToken ct, bool includeDeleted = false)
        where T : CloudBaseEntity
    {
        var branchId = RequireWriteBranchId();
        var q = set.IgnoreQueryFilters().Where(e =>
            e.TenantId == tenantId && e.SyncId == syncId && e.BranchId == branchId);
        if (!includeDeleted)
            q = q.Where(e => !e.IsDeleted);
        return await q.FirstOrDefaultAsync(ct);
    }

    private async Task<Guid> ResolveWriteBranchSyncIdAsync(int tenantId, CancellationToken ct)
    {
        var writeBranchId = _tenantContext.RequireWriteBranchId();
        _db.BypassBranchFilter = true;
        try
        {
            var syncId = await _db.Branches.AsNoTracking()
                .Where(b => b.TenantId == tenantId && b.Id == writeBranchId && !b.IsDeleted)
                .Select(b => b.SyncId)
                .FirstOrDefaultAsync(ct);
            if (syncId == Guid.Empty)
                throw new InvalidOperationException("الفرع الحالي غير موجود.");
            return syncId;
        }
        finally
        {
            _db.BypassBranchFilter = false;
        }
    }

    private static void StampBranchSyncId(SyncDataBundle bundle, Guid branchSyncId)
    {
        static void StampAll(IEnumerable<SyncDtoBase> items, Guid id)
        {
            foreach (var item in items)
            {
                if (item.BranchSyncId == Guid.Empty)
                    item.BranchSyncId = id;
            }
        }

        StampAll(bundle.Categories, branchSyncId);
        StampAll(bundle.Products, branchSyncId);
        StampAll(bundle.PricingTypes, branchSyncId);
        StampAll(bundle.ProductPrices, branchSyncId);
        StampAll(bundle.BusinessSettings, branchSyncId);
        StampAll(bundle.SharedFeatureSettings, branchSyncId);
        StampAll(bundle.ExchangeRates, branchSyncId);
        StampAll(bundle.Warehouses, branchSyncId);
        StampAll(bundle.Customers, branchSyncId);
        StampAll(bundle.Suppliers, branchSyncId);
        StampAll(bundle.CashBoxes, branchSyncId);
        StampAll(bundle.BankAccounts, branchSyncId);
        StampAll(bundle.Investors, branchSyncId);
        StampAll(bundle.ExpenseTypes, branchSyncId);
        StampAll(bundle.PrintBrandingSettings, branchSyncId);
        StampAll(bundle.WarehouseStocks, branchSyncId);
        StampAll(bundle.WarehouseTransfers, branchSyncId);
        StampAll(bundle.WarehouseTransferItems, branchSyncId);
        StampAll(bundle.Invoices, branchSyncId);
        StampAll(bundle.InvoiceItems, branchSyncId);
        StampAll(bundle.InstallmentPlans, branchSyncId);
        StampAll(bundle.Installments, branchSyncId);
        StampAll(bundle.Vouchers, branchSyncId);
        StampAll(bundle.Expenses, branchSyncId);
        StampAll(bundle.Transfers, branchSyncId);
        StampAll(bundle.InvestorTransactions, branchSyncId);
        StampAll(bundle.ProfitDistributions, branchSyncId);
        StampAll(bundle.ProfitDistributionDetails, branchSyncId);
        StampAll(bundle.CapitalEntries, branchSyncId);
        StampAll(bundle.CustomerAttachments, branchSyncId);
    }

    private static void ValidateInvoiceRequest(CreateInvoiceRequest request)
    {
        if (request.WarehouseSyncId == Guid.Empty)
            throw new ArgumentException("المخزن مطلوب");

        if (request.Items.Count == 0)
            throw new ArgumentException("يجب إضافة بند واحد على الأقل");

        if (request.DiscountAmount < 0)
            throw new ArgumentException("قيمة الخصم غير صحيحة");

        foreach (var item in request.Items)
        {
            if (item.Quantity <= 0)
                throw new ArgumentException("كمية البند يجب أن تكون أكبر من صفر");
            if (item.UnitPrice < 0)
                throw new ArgumentException("سعر البند غير صحيح");
            if (item.DiscountAmount < 0)
                throw new ArgumentException("خصم البند غير صحيح");
        }

        switch (request.InvoiceType)
        {
            case InvoiceType.Sale or InvoiceType.Installment:
                if (!request.CustomerSyncId.HasValue || request.CustomerSyncId == Guid.Empty)
                    throw new ArgumentException("العميل مطلوب");
                break;
            case InvoiceType.Purchase or InvoiceType.PurchaseReturn:
                if (!request.SupplierSyncId.HasValue || request.SupplierSyncId == Guid.Empty)
                    throw new ArgumentException("المورد مطلوب");
                break;
        }

        if (request.PaymentMethod == PaymentMethod.Cash &&
            (!request.CashBoxSyncId.HasValue || request.CashBoxSyncId == Guid.Empty))
            throw new ArgumentException("الصندوق مطلوب للفواتير النقدية");

        var needsInstallmentPlan = request.PaymentMethod == PaymentMethod.Installment
                                   || request.InvoiceType == InvoiceType.Installment;
        if (needsInstallmentPlan)
        {
            if (!request.CustomerSyncId.HasValue || request.CustomerSyncId == Guid.Empty)
                throw new ArgumentException("العميل مطلوب لفواتير الأقساط");
            if (request.InstallmentPlan is null)
                throw new ArgumentException("خطة الأقساط مطلوبة");
            if (request.InstallmentPlan.NumberOfInstallments < 1)
                throw new ArgumentException("عدد الأقساط يجب أن يكون واحداً على الأقل");
        }
    }

    /// <summary>
    /// يفحص حد الائتمان السحابي (بالدينار) مع تحويل مبلغ الفاتورة عبر FxRate عند USD.
    /// </summary>
    private async Task EnsureCustomerCreditAllowedAsync(
        int tenantId,
        Guid customerSyncId,
        decimal additionalAmount,
        bool isInstallment,
        AccountingCurrency currency,
        decimal fxRate,
        CancellationToken ct)
    {
        var customer = await _db.Customers.AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.SyncId == customerSyncId && !c.IsDeleted)
            .Select(c => new { c.Id, c.MaxCreditLimit })
            .FirstOrDefaultAsync(ct);
        if (customer is null)
            throw new ArgumentException("العميل غير موجود");

        if (customer.MaxCreditLimit is null or <= 0)
            return;

        decimal currentDebtIqd;
        if (isInstallment)
        {
            var rows = await _db.Installments.AsNoTracking()
                .Where(i => i.TenantId == tenantId &&
                            !i.IsDeleted &&
                            i.InstallmentPlan!.CustomerId == customer.Id &&
                            i.RemainingAmount > 0)
                .Select(i => new
                {
                    i.RemainingAmount,
                    Currency = i.InstallmentPlan!.Invoice!.Currency,
                    FxRate = i.InstallmentPlan.Invoice.FxRate
                })
                .ToListAsync(ct);
            currentDebtIqd = rows.Sum(r =>
                AccountingCurrencyRules.ToBaseIqdStrict(r.RemainingAmount, r.Currency, r.FxRate));
        }
        else
        {
            var rows = await _db.Invoices.AsNoTracking()
                .Where(i => i.TenantId == tenantId &&
                            !i.IsDeleted &&
                            i.CustomerId == customer.Id &&
                            i.PaymentMethod == PaymentMethod.Credit &&
                            i.RemainingAmount > 0)
                .Select(i => new { i.RemainingAmount, i.Currency, i.FxRate })
                .ToListAsync(ct);
            currentDebtIqd = rows.Sum(r =>
                AccountingCurrencyRules.ToBaseIqdStrict(r.RemainingAmount, r.Currency, r.FxRate));
        }

        var additionalIqd = AccountingCurrencyRules.ToBaseIqdStrict(additionalAmount, currency, fxRate);
        var projected = currentDebtIqd + additionalIqd;
        if (projected > customer.MaxCreditLimit.Value)
        {
            var currencyHint = currency == AccountingCurrency.USD
                ? $" (فاتورة ${additionalAmount:N2} ≈ {additionalIqd:N0} د.ع)"
                : string.Empty;
            throw new InvalidOperationException(
                $"تجاوز حد الائتمان: الدين الحالي {currentDebtIqd:N0} + الجديد {additionalIqd:N0}{currencyHint} > الحد {customer.MaxCreditLimit.Value:N0} د.ع");
        }
    }

    private async Task RollbackOrphanInvoiceBundleAsync(
        int tenantId, Guid invoiceSyncId, string username, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var writeBranchId = RequireWriteBranchId();
        var invoice = await _db.Invoices
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(i =>
                i.TenantId == tenantId && i.BranchId == writeBranchId && i.SyncId == invoiceSyncId, ct);
        if (invoice is null)
            return;

        // Only roll back unfinished mobile drafts (no number / just pushed).
        if (!string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
            return;

        invoice.IsDeleted = true;
        invoice.DeletedAt = now;
        invoice.DeletedBy = username;
        invoice.UpdatedAt = now;
        invoice.UpdatedBy = username;

        var items = await _db.InvoiceItems
            .IgnoreQueryFilters()
            .Where(i => i.TenantId == tenantId && i.BranchId == writeBranchId && i.InvoiceId == invoice.Id)
            .ToListAsync(ct);
        foreach (var item in items)
        {
            item.IsDeleted = true;
            item.DeletedAt = now;
            item.DeletedBy = username;
            item.UpdatedAt = now;
            item.UpdatedBy = username;
        }

        var plans = await _db.InstallmentPlans
            .IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId && p.BranchId == writeBranchId && p.InvoiceId == invoice.Id)
            .ToListAsync(ct);
        foreach (var plan in plans)
        {
            plan.IsDeleted = true;
            plan.DeletedAt = now;
            plan.DeletedBy = username;
            plan.UpdatedAt = now;
            plan.UpdatedBy = username;

            var installments = await _db.Installments
                .IgnoreQueryFilters()
                .Where(i => i.TenantId == tenantId && i.BranchId == writeBranchId && i.InstallmentPlanId == plan.Id)
                .ToListAsync(ct);
            foreach (var inst in installments)
            {
                inst.IsDeleted = true;
                inst.DeletedAt = now;
                inst.DeletedBy = username;
                inst.UpdatedAt = now;
                inst.UpdatedBy = username;
            }
        }

        await _db.SaveChangesAsync(ct);
    }

    private static decimal CalculateRounding(decimal netAmount, InvoiceType invoiceType, AccountingCurrency currency = AccountingCurrency.IQD)
    {
        if (currency == AccountingCurrency.USD)
            return 0m;

        const decimal roundingStep = 250m;
        var remainder = netAmount % roundingStep;
        if (remainder == 0) return 0m;
        return invoiceType is InvoiceType.Purchase or InvoiceType.PurchaseReturn
            ? roundingStep - remainder
            : -remainder;
    }
}

internal static class CloudInvoiceNumberHelper
{
    public static async Task<string> GenerateNextAsync(
        CloudDbContext db, int tenantId, InvoiceType type, CancellationToken ct)
    {
        var prefix = type switch
        {
            InvoiceType.Purchase => "PUR",
            InvoiceType.Sale => "SAL",
            InvoiceType.Installment => "INS",
            InvoiceType.PurchaseReturn => "PRT",
            _ => "INV"
        };
        var year = DateTime.Now.Year;
        var numberPrefix = $"{prefix}-{year}-";

        var numbers = await db.Invoices.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.InvoiceType == type && i.InvoiceNumber.StartsWith(numberPrefix))
            .Select(i => i.InvoiceNumber)
            .ToListAsync(ct);

        var max = 0;
        foreach (var num in numbers)
        {
            if (num.Length > numberPrefix.Length &&
                int.TryParse(num[numberPrefix.Length..], out var seq) && seq > max)
                max = seq;
        }

        return $"{prefix}-{year}-{(max + 1):D5}";
    }
}
