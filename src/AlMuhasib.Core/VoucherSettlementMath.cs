using System.Globalization;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;

namespace AlMuhasib.Core;

/// <summary>
/// توزيع سند القبض والصرف: الصندوق يبقى بمبلغ الدفع، والذمة تتحرك بمبلغ التسديد بعد التحويل.
/// الفائض يبقى غير مطبق. الحذف يعكس الشرائح المحفوظة فقط.
/// </summary>
public static class VoucherSettlementMath
{
    public const char SliceSeparator = ';';

    public static VoucherSettlementPlan Build(VoucherSettlementRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var cashAmount = AccountingCurrencyHelper.NormalizeAmount(request.CashAmount, request.CashCurrency);
        if (cashAmount <= 0)
            throw new InvalidOperationException("مبلغ السند يجب أن يكون أكبر من صفر");

        if (!request.HasCustomer && !request.HasSupplier && !request.HasEmployee)
        {
            return VoucherSettlementPlan.CashOnly(request.CashCurrency, cashAmount);
        }

        var settlementCurrency = request.SettlementCurrency;
        if (request.CashCurrency != settlementCurrency)
        {
            if (request.FxRate <= 0)
                throw new InvalidOperationException("سعر الصرف مطلوب لتسديد ذمة بعملة مختلفة عن عملة السند.");
            if (request.FxRate <= 1)
                throw new InvalidOperationException(
                    "سعر الصرف يجب أن يكون عدد الدنانير مقابل دولار واحد. السعر 1 ينقل مبلغ الدفع كما هو إلى العملة الأخرى.");
        }

        var settlementAmount = AccountingCurrencyHelper.Convert(
            cashAmount, request.CashCurrency, settlementCurrency, request.FxRate);

        if (request.HasEmployee)
        {
            return new VoucherSettlementPlan
            {
                PersistBreakdown = true,
                SettlementCurrency = settlementCurrency,
                SettlementAmount = settlementAmount,
                AppliedAmount = settlementAmount,
                UnappliedAmount = 0,
                Slices = [],
                MarkFullyApplied = false,
                IsCustomerDebit = false
            };
        }

        if (request.VoucherType == VoucherType.Payment && request.HasCustomer && !request.HasSupplier)
        {
            return new VoucherSettlementPlan
            {
                PersistBreakdown = true,
                SettlementCurrency = settlementCurrency,
                SettlementAmount = settlementAmount,
                AppliedAmount = 0,
                UnappliedAmount = 0,
                Slices = [],
                MarkFullyApplied = false,
                IsCustomerDebit = true
            };
        }

        var slices = new List<VoucherAllocationSlice>();
        var left = settlementAmount;

        if (request.VoucherType is VoucherType.Receipt or VoucherType.DebtReceipt && request.HasCustomer)
        {
            if (request.LinkedInvoiceId is int invoiceId)
            {
                slices.AddRange(AllocateLinked(
                    request.Invoices, invoiceId, settlementCurrency, ref left, VoucherAllocationTargetKind.Invoice,
                    "الفاتورة المرتبطة غير موجودة",
                    "عملة التسديد يجب أن تطابق عملة الفاتورة المرتبطة",
                    "الفاتورة مسددة بالكامل"));
            }
            else if (request.LinkedInstallmentId is int installmentId)
            {
                slices.AddRange(AllocateLinked(
                    request.Installments, installmentId, settlementCurrency, ref left, VoucherAllocationTargetKind.Installment,
                    "القسط المرتبط غير موجود",
                    "عملة التسديد يجب أن تطابق عملة فاتورة القسط",
                    "القسط مسدد بالكامل"));
            }
            else
            {
                slices.AddRange(AllocateFifo(request.Invoices, settlementCurrency, ref left, VoucherAllocationTargetKind.Invoice));
                slices.AddRange(AllocateFifo(request.Installments, settlementCurrency, ref left, VoucherAllocationTargetKind.Installment));
            }
        }
        else if (request.VoucherType == VoucherType.Payment && request.HasSupplier)
        {
            if (request.LinkedInvoiceId is int invoiceId)
            {
                slices.AddRange(AllocateLinked(
                    request.Invoices, invoiceId, settlementCurrency, ref left, VoucherAllocationTargetKind.Invoice,
                    "الفاتورة المرتبطة غير موجودة",
                    "عملة التسديد يجب أن تطابق عملة الفاتورة المرتبطة",
                    "الفاتورة مسددة بالكامل"));
            }
            else
            {
                slices.AddRange(AllocateFifo(request.Invoices, settlementCurrency, ref left, VoucherAllocationTargetKind.Invoice));
            }
        }

        var applied = AccountingCurrencyHelper.NormalizeAmount(
            slices.Sum(s => s.Amount), settlementCurrency);
        var unapplied = AccountingCurrencyHelper.NormalizeAmount(
            Math.Max(0, settlementAmount - applied), settlementCurrency);

        return new VoucherSettlementPlan
        {
            PersistBreakdown = true,
            SettlementCurrency = settlementCurrency,
            SettlementAmount = settlementAmount,
            AppliedAmount = applied,
            UnappliedAmount = unapplied,
            Slices = slices,
            MarkFullyApplied = unapplied == 0 && slices.Count > 0,
            IsCustomerDebit = false
        };
    }

    /// <summary>
    /// سند قديم بلا أعمدة التسديد: المعلَّم غير مطبق = صفر، وغير المعلَّم = المبلغ كاملاً بعملة السند.
    /// سند فيه الأعمدة: الفائض بعملة التسديد، وسند صرف الزبون مدين بكامل مبلغ التسديد.
    /// </summary>
    /// <summary>
    /// سند قديم مربوط بفاتورة أو قسط: أثره على المستند نفسه، فلا يُحسب مبلغه مرة ثانية كغير مطبق.
    /// </summary>
    public static VoucherBalanceEffect DescribeForReport(VoucherBalanceInput input, bool legacyLinkedDocument)
    {
        if (!input.AppliedAmount.HasValue && legacyLinkedDocument)
            return VoucherBalanceEffect.None(input.Currency);
        return Describe(input);
    }

    public static VoucherBalanceEffect Describe(VoucherBalanceInput input)
    {
        if (input.HasEmployee)
            return VoucherBalanceEffect.None(input.Currency);

        var isNew = input.AppliedAmount.HasValue && input.SettlementAmount.HasValue;
        if (!isNew)
        {
            if (CustomerBalanceHelper.IsDebtReceiptApplied(input.Notes))
                return VoucherBalanceEffect.None(input.Currency);

            var legacyOpen = input.VoucherType is VoucherType.Receipt or VoucherType.DebtReceipt
                ? input.HasCustomer
                : input.VoucherType == VoucherType.Payment && input.HasSupplier && !input.HasCustomer;

            return legacyOpen
                ? new VoucherBalanceEffect(input.Currency, input.Amount, 0)
                : VoucherBalanceEffect.None(input.Currency);
        }

        var currency = input.SettlementCurrency ?? input.Currency;
        var gross = input.SettlementAmount!.Value;
        var applied = input.AppliedAmount!.Value;
        var unapplied = AccountingCurrencyHelper.NormalizeAmount(Math.Max(0, gross - applied), currency);

        if (input.VoucherType == VoucherType.Payment && input.HasCustomer && !input.HasSupplier)
            return new VoucherBalanceEffect(currency, 0, gross);

        var affectsParty = input.VoucherType is VoucherType.Receipt or VoucherType.DebtReceipt
            ? input.HasCustomer
            : input.VoucherType == VoucherType.Payment && input.HasSupplier;

        return affectsParty
            ? new VoucherBalanceEffect(currency, unapplied, 0)
            : VoucherBalanceEffect.None(currency);
    }

    public static (AccountingCurrency Currency, decimal Amount) EmployeeLedgerAmount(
        AccountingCurrency cashCurrency,
        decimal cashAmount,
        AccountingCurrency? settlementCurrency,
        decimal? settlementAmount,
        decimal? appliedAmount)
    {
        if (settlementAmount.HasValue && appliedAmount.HasValue)
            return (settlementCurrency ?? cashCurrency, settlementAmount.Value);

        return (cashCurrency, cashAmount);
    }

    public static bool ShouldRepairLegacyUnmarked(string? notes, decimal? appliedAmount)
    {
        if (appliedAmount.HasValue)
            return false;
        if (CustomerBalanceHelper.IsDebtReceiptApplied(notes))
            return false;
        if (CustomerBalanceHelper.GetFxSettlementCurrency(notes).HasValue)
            return false;
        return true;
    }

    public static string? StampNotes(string? notes, VoucherSettlementPlan plan, AccountingCurrency cashCurrency)
    {
        notes = plan.SettlementCurrency != cashCurrency
            ? CustomerBalanceHelper.MarkFxSettlement(notes, plan.SettlementCurrency)
            : CustomerBalanceHelper.UnmarkFxSettlement(notes);

        return plan.MarkFullyApplied
            ? CustomerBalanceHelper.MarkDebtReceiptApplied(notes)
            : CustomerBalanceHelper.UnmarkDebtReceiptApplied(notes);
    }

    public static string SerializeSlices(IReadOnlyList<VoucherAllocationSlice> slices)
    {
        if (slices.Count == 0)
            return string.Empty;

        return string.Join(SliceSeparator, slices.Select(s =>
        {
            var kind = s.Kind == VoucherAllocationTargetKind.Installment ? "N" : "I";
            var amount = s.Amount.ToString(CultureInfo.InvariantCulture);
            return $"{kind}:{s.TargetId}:{amount}";
        }));
    }

    public static IReadOnlyList<VoucherAllocationSlice> ParseSlices(string? allocationJson)
    {
        if (string.IsNullOrWhiteSpace(allocationJson))
            return [];

        var parts = allocationJson.Split(SliceSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var slices = new List<VoucherAllocationSlice>(parts.Length);
        foreach (var part in parts)
        {
            var bits = part.Split(':');
            if (bits.Length != 3
                || (bits[0] != "I" && bits[0] != "N")
                || !int.TryParse(bits[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                || !decimal.TryParse(bits[2], NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
            {
                throw new InvalidOperationException("سجل توزيع السند تالف ولا يمكن عكسه بأمان.");
            }

            slices.Add(new VoucherAllocationSlice
            {
                Kind = bits[0] == "N" ? VoucherAllocationTargetKind.Installment : VoucherAllocationTargetKind.Invoice,
                TargetId = id,
                Amount = amount
            });
        }

        return slices;
    }

    private static List<VoucherAllocationSlice> AllocateLinked(
        IReadOnlyList<SettlementOpenDocument> documents,
        int id,
        AccountingCurrency currency,
        ref decimal left,
        VoucherAllocationTargetKind kind,
        string missingMessage,
        string currencyMessage,
        string settledMessage)
    {
        var doc = documents.FirstOrDefault(d => d.Id == id)
            ?? throw new InvalidOperationException(missingMessage);
        if (doc.Currency != currency)
            throw new InvalidOperationException(currencyMessage);
        if (doc.RemainingAmount <= 0)
            throw new InvalidOperationException(settledMessage);

        return AllocateFifo([doc], currency, ref left, kind);
    }

    private static List<VoucherAllocationSlice> AllocateFifo(
        IReadOnlyList<SettlementOpenDocument> documents,
        AccountingCurrency currency,
        ref decimal left,
        VoucherAllocationTargetKind kind)
    {
        var slices = new List<VoucherAllocationSlice>();
        if (left <= 0 || documents.Count == 0)
            return slices;

        var snapshot = documents
            .Select(d => (d.Id, d.Date, d.NetAmount, d.PaidAmount, d.RemainingAmount, d.Currency))
            .ToList();
        var updates = CustomerBalanceHelper.AllocateToCreditInvoices(snapshot, left, currency);
        foreach (var update in updates)
        {
            var before = snapshot.First(s => s.Id == update.Id);
            var pay = AccountingCurrencyHelper.NormalizeAmount(update.PaidAmount - before.PaidAmount, currency);
            if (pay <= 0)
                continue;

            slices.Add(new VoucherAllocationSlice
            {
                Kind = kind,
                TargetId = update.Id,
                Amount = pay
            });
            left = AccountingCurrencyHelper.NormalizeAmount(left - pay, currency);
        }

        return slices;
    }
}

public enum VoucherAllocationTargetKind
{
    Invoice,
    Installment
}

public sealed class VoucherAllocationSlice
{
    public VoucherAllocationTargetKind Kind { get; init; }
    public int TargetId { get; init; }
    public decimal Amount { get; init; }
}

public sealed class SettlementOpenDocument
{
    public int Id { get; init; }
    public DateTime Date { get; init; }
    public decimal NetAmount { get; init; }
    public decimal PaidAmount { get; init; }
    public decimal RemainingAmount { get; init; }
    public AccountingCurrency Currency { get; init; }
}

public sealed class VoucherSettlementRequest
{
    public required VoucherType VoucherType { get; init; }
    public required AccountingCurrency CashCurrency { get; init; }
    public required decimal CashAmount { get; init; }
    public decimal FxRate { get; init; } = 1m;
    public required AccountingCurrency SettlementCurrency { get; init; }
    public bool HasCustomer { get; init; }
    public bool HasSupplier { get; init; }
    public bool HasEmployee { get; init; }
    public int? LinkedInvoiceId { get; init; }
    public int? LinkedInstallmentId { get; init; }
    public IReadOnlyList<SettlementOpenDocument> Invoices { get; init; } = [];
    public IReadOnlyList<SettlementOpenDocument> Installments { get; init; } = [];
}

public sealed class VoucherSettlementPlan
{
    public bool PersistBreakdown { get; init; }
    public AccountingCurrency SettlementCurrency { get; init; }
    public decimal SettlementAmount { get; init; }
    public decimal AppliedAmount { get; init; }
    public decimal UnappliedAmount { get; init; }
    public IReadOnlyList<VoucherAllocationSlice> Slices { get; init; } = [];
    public bool MarkFullyApplied { get; init; }
    public bool IsCustomerDebit { get; init; }

    public static VoucherSettlementPlan CashOnly(AccountingCurrency currency, decimal amount) => new()
    {
        PersistBreakdown = false,
        SettlementCurrency = currency,
        SettlementAmount = amount,
        AppliedAmount = 0,
        UnappliedAmount = 0,
        Slices = [],
        MarkFullyApplied = false,
        IsCustomerDebit = false
    };
}

public readonly record struct VoucherBalanceInput(
    VoucherType VoucherType,
    AccountingCurrency Currency,
    decimal Amount,
    string? Notes,
    AccountingCurrency? SettlementCurrency,
    decimal? SettlementAmount,
    decimal? AppliedAmount,
    bool HasCustomer,
    bool HasSupplier,
    bool HasEmployee);

/// <summary>أثر السند على الذمة بعملة واحدة: دائن غير مطبق أو مدين سند صرف زبون.</summary>
public readonly record struct VoucherBalanceEffect(AccountingCurrency Currency, decimal UnappliedCredit, decimal CustomerDebit)
{
    public static VoucherBalanceEffect None(AccountingCurrency currency) => new(currency, 0, 0);
}
