using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;

namespace AlMuhasib.Core.Helpers;

/// <summary>حساب سلف الموظفين من الرصيد الافتتاحي والسندات — بفصل العملات.</summary>
public static class EmployeeBalanceHelper
{
    /// <summary>
    /// رصيد السلفة المستحق على الموظف (عملة واحدة) =
    /// افتتاحي + سندات الدفع − سندات القبض.
    /// </summary>
    public static decimal ComputeAdvanceBalance(
        decimal openingBalance,
        decimal paymentTotal,
        decimal receiptTotal)
        => openingBalance + paymentTotal - receiptTotal;

    /// <summary>
    /// أرصدة سلف مزدوجة — الرصيد الافتتاحي يُحسب ضمن عملته فقط،
    /// والسندات تُجمَّع لكل عملة على حدة (لا خلط IQD+USD).
    /// عند وجود أعمدة التسديد يُستخدم مبلغ التسديد وعملته.
    /// </summary>
    public static DualCurrencyBalance ComputeAdvanceBalances(
        decimal openingBalance,
        AccountingCurrency openingCurrency,
        IEnumerable<(AccountingCurrency Currency, VoucherType Type, decimal Amount)> vouchers)
        => ComputeAdvanceBalances(
            openingBalance,
            openingCurrency,
            vouchers.Select(v => new EmployeeVoucherAmount(
                v.Currency, v.Type, v.Amount, null, null, null)));

    public static DualCurrencyBalance ComputeAdvanceBalances(
        decimal openingBalance,
        AccountingCurrency openingCurrency,
        IEnumerable<EmployeeVoucherAmount> vouchers)
    {
        var list = vouchers as IList<EmployeeVoucherAmount> ?? vouchers.ToList();

        decimal Sum(AccountingCurrency currency, Func<VoucherType, bool> predicate) =>
            list.Where(v =>
                {
                    var (ledgerCurrency, _) = VoucherSettlementMath.EmployeeLedgerAmount(
                        v.Currency, v.Amount, v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount);
                    return ledgerCurrency == currency && predicate(v.Type);
                })
                .Sum(v => VoucherSettlementMath.EmployeeLedgerAmount(
                    v.Currency, v.Amount, v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount).Amount);

        var iqdOpening = openingCurrency == AccountingCurrency.IQD ? openingBalance : 0m;
        var usdOpening = openingCurrency == AccountingCurrency.USD ? openingBalance : 0m;

        var iqd = ComputeAdvanceBalance(
            iqdOpening,
            Sum(AccountingCurrency.IQD, IsEmployeePayment),
            Sum(AccountingCurrency.IQD, IsEmployeeReceipt));

        var usd = ComputeAdvanceBalance(
            usdOpening,
            Sum(AccountingCurrency.USD, IsEmployeePayment),
            Sum(AccountingCurrency.USD, IsEmployeeReceipt));

        return new DualCurrencyBalance(iqd, usd);
    }

    public static bool IsEmployeePayment(VoucherType type) => type == VoucherType.Payment;

    public static bool IsEmployeeReceipt(VoucherType type) =>
        type is VoucherType.Receipt or VoucherType.DebtReceipt;
}

public readonly record struct EmployeeVoucherAmount(
    AccountingCurrency Currency,
    VoucherType Type,
    decimal Amount,
    AccountingCurrency? SettlementCurrency,
    decimal? SettlementAmount,
    decimal? AppliedAmount);
