using AlMuhasib.Core;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Infrastructure.Services;

public partial class CashBankService
{
    private static async Task PostPartySettlementAsync(AppDbContext context, Voucher voucher, string username)
    {
        if (voucher.EmployeeId.HasValue)
            await EnsureEmployeeExistsAsync(context, voucher.EmployeeId.Value);

        var invoices = new List<SettlementOpenDocument>();
        var installments = new List<SettlementOpenDocument>();

        if (!voucher.EmployeeId.HasValue
            && voucher.VoucherType is VoucherType.Receipt or VoucherType.DebtReceipt)
        {
            if (voucher.InstallmentId.HasValue)
                installments.Add(await LoadLinkedInstallmentAsync(context, voucher));
            else if (voucher.InvoiceId.HasValue)
                invoices.Add(await LoadLinkedCustomerInvoiceAsync(context, voucher));
            else if (voucher.CustomerId.HasValue)
            {
                invoices.AddRange(await LoadOpenCustomerInvoicesAsync(context, voucher.CustomerId.Value));
                installments.AddRange(await LoadOpenCustomerInstallmentsAsync(context, voucher.CustomerId.Value));
            }
        }
        else if (!voucher.EmployeeId.HasValue
                 && voucher.VoucherType == VoucherType.Payment
                 && (voucher.SupplierId.HasValue || (voucher.InvoiceId.HasValue && !voucher.CustomerId.HasValue)))
        {
            if (voucher.InvoiceId.HasValue)
                invoices.Add(await LoadLinkedPurchaseInvoiceAsync(context, voucher));
            else
                invoices.AddRange(await LoadOpenPurchaseInvoicesAsync(context, voucher.SupplierId!.Value));
        }

        var plan = VoucherSettlementMath.Build(new VoucherSettlementRequest
        {
            VoucherType = voucher.VoucherType,
            CashCurrency = voucher.Currency,
            CashAmount = voucher.Amount,
            FxRate = voucher.FxRate,
            SettlementCurrency = ResolveSettlementCurrency(voucher),
            HasCustomer = voucher.CustomerId.HasValue,
            HasSupplier = voucher.SupplierId.HasValue,
            HasEmployee = voucher.EmployeeId.HasValue,
            LinkedInvoiceId = voucher.InvoiceId,
            LinkedInstallmentId = voucher.InstallmentId,
            Invoices = invoices,
            Installments = installments
        });

        if (!plan.PersistBreakdown)
            return;

        await ApplyAllocationSlicesAsync(context, voucher, plan.Slices, username);
        voucher.SettlementCurrency = plan.SettlementCurrency;
        voucher.SettlementAmount = plan.SettlementAmount;
        voucher.AppliedAmount = plan.AppliedAmount;
        voucher.AllocationJson = VoucherSettlementMath.SerializeSlices(plan.Slices);
        voucher.Notes = VoucherSettlementMath.StampNotes(voucher.Notes, plan, voucher.Currency);
    }

    private static async Task ReverseRecordedAllocationsAsync(
        AppDbContext context, Voucher voucher, string username)
    {
        var slices = VoucherSettlementMath.ParseSlices(voucher.AllocationJson);
        foreach (var slice in slices)
        {
            if (slice.Kind == VoucherAllocationTargetKind.Invoice)
                await ReverseInvoiceSliceAsync(context, slice.TargetId, slice.Amount, username);
            else
                await ReverseInstallmentSliceAsync(context, slice.TargetId, slice.Amount, username);
        }

        voucher.Notes = CustomerBalanceHelper.UnmarkDebtReceiptApplied(
            CustomerBalanceHelper.UnmarkFxSettlement(voucher.Notes));
    }

    private static async Task<SettlementOpenDocument> LoadLinkedInstallmentAsync(AppDbContext context, Voucher voucher)
    {
        var installment = await context.Installments
            .Include(i => i.InstallmentPlan)
            .ThenInclude(p => p!.Invoice)
            .FirstOrDefaultAsync(i => i.Id == voucher.InstallmentId)
            ?? throw new InvalidOperationException("القسط المرتبط غير موجود");

        if (voucher.CustomerId.HasValue && installment.InstallmentPlan?.CustomerId != voucher.CustomerId)
            throw new InvalidOperationException("القسط لا يخص العميل المحدد");

        voucher.CustomerId ??= installment.InstallmentPlan?.CustomerId;
        voucher.InvoiceId ??= installment.InstallmentPlan?.InvoiceId;
        var currency = installment.InstallmentPlan?.Invoice?.Currency ?? voucher.Currency;
        voucher.SettlementCurrency ??= currency;
        return ToInstallmentDocument(installment, currency);
    }

    private static async Task<SettlementOpenDocument> LoadLinkedCustomerInvoiceAsync(AppDbContext context, Voucher voucher)
    {
        var invoice = await context.Invoices.FirstOrDefaultAsync(i => i.Id == voucher.InvoiceId)
            ?? throw new InvalidOperationException("الفاتورة المرتبطة غير موجودة");

        if (invoice.PaymentMethod != PaymentMethod.Credit)
            throw new InvalidOperationException("يمكن ربط سند القبض بفاتورة آجلة فقط");
        if (voucher.CustomerId.HasValue && invoice.CustomerId != voucher.CustomerId)
            throw new InvalidOperationException("الفاتورة لا تخص العميل المحدد");

        voucher.CustomerId ??= invoice.CustomerId;
        voucher.SettlementCurrency ??= invoice.Currency;
        return ToInvoiceDocument(invoice);
    }

    private static async Task<SettlementOpenDocument> LoadLinkedPurchaseInvoiceAsync(AppDbContext context, Voucher voucher)
    {
        var invoice = await context.Invoices.FirstOrDefaultAsync(i => i.Id == voucher.InvoiceId)
            ?? throw new InvalidOperationException("الفاتورة المرتبطة غير موجودة");

        if (invoice.InvoiceType != InvoiceType.Purchase || invoice.PaymentMethod != PaymentMethod.Credit)
            throw new InvalidOperationException("يمكن ربط سند الصرف بفاتورة مشتريات آجلة فقط");
        if (voucher.SupplierId.HasValue && invoice.SupplierId != voucher.SupplierId)
            throw new InvalidOperationException("الفاتورة لا تخص المورد المحدد");

        voucher.SupplierId ??= invoice.SupplierId;
        voucher.SettlementCurrency ??= invoice.Currency;
        return ToInvoiceDocument(invoice);
    }

    private static async Task<List<SettlementOpenDocument>> LoadOpenCustomerInvoicesAsync(AppDbContext context, int customerId)
    {
        var invoices = await context.Invoices
            .Where(i => i.CustomerId == customerId &&
                        (i.InvoiceType == InvoiceType.Sale || i.InvoiceType == InvoiceType.Installment) &&
                        i.PaymentMethod == PaymentMethod.Credit &&
                        i.RemainingAmount > 0)
            .OrderBy(i => i.Date)
            .ThenBy(i => i.Id)
            .ToListAsync();
        return invoices.Select(ToInvoiceDocument).ToList();
    }

    private static async Task<List<SettlementOpenDocument>> LoadOpenCustomerInstallmentsAsync(AppDbContext context, int customerId)
    {
        var rows = await context.Installments
            .Include(i => i.InstallmentPlan)
            .ThenInclude(p => p!.Invoice)
            .Where(i => i.InstallmentPlan!.CustomerId == customerId && i.RemainingAmount > 0)
            .OrderBy(i => i.DueDate)
            .ThenBy(i => i.Id)
            .ToListAsync();
        return rows.Select(i => ToInstallmentDocument(
            i, i.InstallmentPlan?.Invoice?.Currency ?? AccountingCurrency.IQD)).ToList();
    }

    private static async Task<List<SettlementOpenDocument>> LoadOpenPurchaseInvoicesAsync(AppDbContext context, int supplierId)
    {
        var invoices = await context.Invoices
            .Where(i => i.SupplierId == supplierId &&
                        i.InvoiceType == InvoiceType.Purchase &&
                        i.PaymentMethod == PaymentMethod.Credit &&
                        i.RemainingAmount > 0)
            .OrderBy(i => i.Date)
            .ThenBy(i => i.Id)
            .ToListAsync();
        return invoices.Select(ToInvoiceDocument).ToList();
    }

    private static async Task ApplyAllocationSlicesAsync(
        AppDbContext context, Voucher voucher, IReadOnlyList<VoucherAllocationSlice> slices, string username)
    {
        foreach (var slice in slices)
        {
            if (slice.Kind == VoucherAllocationTargetKind.Invoice)
            {
                var invoice = await context.Invoices.FirstAsync(i => i.Id == slice.TargetId);
                var pay = Math.Min(slice.Amount, Math.Max(0, invoice.RemainingAmount));
                invoice.PaidAmount += pay;
                invoice.RemainingAmount = Math.Max(0, invoice.NetAmount - invoice.PaidAmount);
                invoice.IsCreditPaid = invoice.RemainingAmount <= 0;
                invoice.UpdatedAt = DateTime.UtcNow;
                invoice.UpdatedBy = username;
            }
            else
            {
                var installment = await context.Installments.FirstAsync(i => i.Id == slice.TargetId);
                var pay = Math.Min(slice.Amount, Math.Max(0, installment.RemainingAmount));
                installment.PaidAmount += pay;
                installment.RemainingAmount = installment.Amount - installment.PaidAmount;
                installment.CashBoxId = voucher.CashBoxId;
                installment.PaymentDate = voucher.Date;
                installment.UpdatedBy = username;
                installment.UpdatedAt = DateTime.UtcNow;
                installment.Status = installment.RemainingAmount <= 0
                    ? InstallmentStatus.Paid
                    : InstallmentStatus.PartiallyPaid;
            }
        }
    }

    private static async Task ReverseInvoiceSliceAsync(
        AppDbContext context, int invoiceId, decimal amount, string username)
    {
        var invoice = await context.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId);
        if (invoice is null)
            return;

        var reverse = Math.Min(amount, invoice.PaidAmount);
        invoice.PaidAmount = Math.Max(0, invoice.PaidAmount - reverse);
        invoice.RemainingAmount = Math.Max(0, invoice.NetAmount - invoice.PaidAmount);
        invoice.IsCreditPaid = invoice.RemainingAmount <= 0;
        invoice.UpdatedAt = DateTime.UtcNow;
        invoice.UpdatedBy = username;
    }

    private static async Task ReverseInstallmentSliceAsync(
        AppDbContext context, int installmentId, decimal amount, string username)
    {
        var installment = await context.Installments.FirstOrDefaultAsync(i => i.Id == installmentId);
        if (installment is null)
            return;

        var reverse = Math.Min(amount, installment.PaidAmount);
        installment.PaidAmount = Math.Max(0, installment.PaidAmount - reverse);
        installment.RemainingAmount = installment.Amount - installment.PaidAmount;
        installment.UpdatedBy = username;
        installment.UpdatedAt = DateTime.UtcNow;
        installment.Status = installment.PaidAmount <= 0
            ? (installment.DueDate.Date < DateTime.Today ? InstallmentStatus.Overdue : InstallmentStatus.Pending)
            : InstallmentStatus.PartiallyPaid;
        if (installment.PaidAmount <= 0)
            installment.PaymentDate = null;
    }

    private static SettlementOpenDocument ToInvoiceDocument(Invoice invoice) => new()
    {
        Id = invoice.Id,
        Date = invoice.Date,
        NetAmount = invoice.NetAmount,
        PaidAmount = invoice.PaidAmount,
        RemainingAmount = invoice.RemainingAmount,
        Currency = invoice.Currency
    };

    private static SettlementOpenDocument ToInstallmentDocument(Installment installment, AccountingCurrency currency) => new()
    {
        Id = installment.Id,
        Date = installment.DueDate,
        NetAmount = installment.Amount,
        PaidAmount = installment.PaidAmount,
        RemainingAmount = installment.RemainingAmount,
        Currency = currency
    };
}
