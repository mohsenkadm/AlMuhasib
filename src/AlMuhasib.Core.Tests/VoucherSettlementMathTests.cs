using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using Xunit;

namespace AlMuhasib.Core.Tests;

public class VoucherSettlementMathTests
{
    private static SettlementOpenDocument Doc(
        int id, decimal remaining, AccountingCurrency currency, decimal net = 0, DateTime? date = null) =>
        new()
        {
            Id = id,
            Date = date ?? new DateTime(2026, 1, id),
            NetAmount = net == 0 ? remaining : net,
            PaidAmount = (net == 0 ? remaining : net) - remaining,
            RemainingAmount = remaining,
            Currency = currency
        };

    [Fact]
    public void IqdPayment_SettlesUsdDebtByRate_NotByFaceAmount()
    {
        var plan = VoucherSettlementMath.Build(new VoucherSettlementRequest
        {
            VoucherType = VoucherType.Receipt,
            CashCurrency = AccountingCurrency.IQD,
            CashAmount = 450_000m,
            FxRate = 1_500m,
            SettlementCurrency = AccountingCurrency.USD,
            HasCustomer = true,
            Invoices = [Doc(1, 500m, AccountingCurrency.USD, 500m)]
        });

        Assert.Equal(300m, plan.SettlementAmount);
        Assert.Equal(300m, plan.AppliedAmount);
        Assert.Equal(0m, plan.UnappliedAmount);
        Assert.Equal(300m, plan.Slices[0].Amount);
    }

    [Fact]
    public void CrossCurrency_RejectsExchangeRateOfOne()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => VoucherSettlementMath.Build(new VoucherSettlementRequest
        {
            VoucherType = VoucherType.Receipt,
            CashCurrency = AccountingCurrency.IQD,
            CashAmount = 450_000m,
            FxRate = 1m,
            SettlementCurrency = AccountingCurrency.USD,
            HasCustomer = true,
            Invoices = [Doc(1, 500m, AccountingCurrency.USD, 500m)]
        }));

        Assert.Contains("سعر الصرف", ex.Message);
    }

    [Fact]
    public void CrossCurrencyReceipt_LeavesIqdSurplusAsCredit()
    {
        var plan = VoucherSettlementMath.Build(new VoucherSettlementRequest
        {
            VoucherType = VoucherType.Receipt,
            CashCurrency = AccountingCurrency.USD,
            CashAmount = 100m,
            FxRate = 1480m,
            SettlementCurrency = AccountingCurrency.IQD,
            HasCustomer = true,
            Invoices = [Doc(1, 100_000m, AccountingCurrency.IQD, 100_000m)]
        });

        Assert.Equal(148_000m, plan.SettlementAmount);
        Assert.Equal(100_000m, plan.AppliedAmount);
        Assert.Equal(48_000m, plan.UnappliedAmount);
        Assert.Single(plan.Slices);
        Assert.Equal(1, plan.Slices[0].TargetId);
        Assert.Equal(100_000m, plan.Slices[0].Amount);
        Assert.False(plan.MarkFullyApplied);
        Assert.Contains("[FX-SETTLE:IQD]", VoucherSettlementMath.StampNotes("قبض", plan, AccountingCurrency.USD));
        Assert.DoesNotContain(CustomerBalanceHelper.DebtReceiptAppliedMarker,
            VoucherSettlementMath.StampNotes("قبض", plan, AccountingCurrency.USD));
    }

    [Fact]
    public void LinkedInvoice_DoesNotSpillOntoAnotherInvoice()
    {
        var plan = VoucherSettlementMath.Build(new VoucherSettlementRequest
        {
            VoucherType = VoucherType.Receipt,
            CashCurrency = AccountingCurrency.IQD,
            CashAmount = 150_000m,
            FxRate = 1m,
            SettlementCurrency = AccountingCurrency.IQD,
            HasCustomer = true,
            LinkedInvoiceId = 1,
            Invoices =
            [
                Doc(1, 40_000m, AccountingCurrency.IQD, 40_000m),
                Doc(2, 200_000m, AccountingCurrency.IQD, 200_000m, new DateTime(2026, 2, 1))
            ]
        });

        Assert.Equal(40_000m, plan.AppliedAmount);
        Assert.Equal(110_000m, plan.UnappliedAmount);
        Assert.Single(plan.Slices);
        Assert.Equal(1, plan.Slices[0].TargetId);
    }

    [Fact]
    public void NoOpenDocuments_EntireSettlementStaysUnapplied()
    {
        var plan = VoucherSettlementMath.Build(new VoucherSettlementRequest
        {
            VoucherType = VoucherType.DebtReceipt,
            CashCurrency = AccountingCurrency.USD,
            CashAmount = 20m,
            FxRate = 1500m,
            SettlementCurrency = AccountingCurrency.IQD,
            HasCustomer = true
        });

        Assert.Equal(30_000m, plan.SettlementAmount);
        Assert.Equal(0m, plan.AppliedAmount);
        Assert.Equal(30_000m, plan.UnappliedAmount);
        Assert.Empty(plan.Slices);
        Assert.False(plan.MarkFullyApplied);
    }

    [Fact]
    public void Installments_AreSettledAfterCreditInvoices()
    {
        var plan = VoucherSettlementMath.Build(new VoucherSettlementRequest
        {
            VoucherType = VoucherType.Receipt,
            CashCurrency = AccountingCurrency.IQD,
            CashAmount = 150_000m,
            FxRate = 1m,
            SettlementCurrency = AccountingCurrency.IQD,
            HasCustomer = true,
            Invoices = [Doc(1, 40_000m, AccountingCurrency.IQD, 40_000m)],
            Installments = [Doc(9, 50_000m, AccountingCurrency.IQD, 50_000m, new DateTime(2026, 3, 1))]
        });

        Assert.Equal(90_000m, plan.AppliedAmount);
        Assert.Equal(60_000m, plan.UnappliedAmount);
        Assert.Equal(VoucherAllocationTargetKind.Invoice, plan.Slices[0].Kind);
        Assert.Equal(40_000m, plan.Slices[0].Amount);
        Assert.Equal(VoucherAllocationTargetKind.Installment, plan.Slices[1].Kind);
        Assert.Equal(9, plan.Slices[1].TargetId);
        Assert.Equal(50_000m, plan.Slices[1].Amount);
    }

    [Fact]
    public void CustomerPayment_IsDebitNotCredit()
    {
        var plan = VoucherSettlementMath.Build(new VoucherSettlementRequest
        {
            VoucherType = VoucherType.Payment,
            CashCurrency = AccountingCurrency.USD,
            CashAmount = 10m,
            FxRate = 1500m,
            SettlementCurrency = AccountingCurrency.IQD,
            HasCustomer = true,
            Invoices = [Doc(1, 100_000m, AccountingCurrency.IQD, 100_000m)]
        });

        Assert.True(plan.IsCustomerDebit);
        Assert.Empty(plan.Slices);
        Assert.Equal(0m, plan.AppliedAmount);
        Assert.Equal(15_000m, plan.SettlementAmount);

        var effect = VoucherSettlementMath.Describe(new VoucherBalanceInput(
            VoucherType.Payment, AccountingCurrency.USD, 10m, plan.StampForTest(),
            AccountingCurrency.IQD, plan.SettlementAmount, plan.AppliedAmount,
            HasCustomer: true, HasSupplier: false, HasEmployee: false));

        Assert.Equal(AccountingCurrency.IQD, effect.Currency);
        Assert.Equal(15_000m, effect.CustomerDebit);
        Assert.Equal(0m, effect.UnappliedCredit);
    }

    [Fact]
    public void LegacyMarkedVoucher_DoesNotReviveSurplus()
    {
        var effect = VoucherSettlementMath.Describe(new VoucherBalanceInput(
            VoucherType.Receipt,
            AccountingCurrency.USD,
            100m,
            CustomerBalanceHelper.MarkDebtReceiptApplied("[FX-SETTLE:IQD]"),
            null, null, null,
            HasCustomer: true, HasSupplier: false, HasEmployee: false));

        Assert.Equal(0m, effect.UnappliedCredit);
        Assert.Equal(0m, effect.CustomerDebit);
    }

    [Fact]
    public void LegacyUnmarkedReceipt_StaysFullAmountInVoucherCurrency()
    {
        var effect = VoucherSettlementMath.Describe(new VoucherBalanceInput(
            VoucherType.Receipt, AccountingCurrency.IQD, 25_000m, "دفعة",
            null, null, null,
            HasCustomer: true, HasSupplier: false, HasEmployee: false));

        Assert.Equal(AccountingCurrency.IQD, effect.Currency);
        Assert.Equal(25_000m, effect.UnappliedCredit);
    }

    [Fact]
    public void LegacyCustomerPayment_DoesNotCreateReceivable()
    {
        var effect = VoucherSettlementMath.Describe(new VoucherBalanceInput(
            VoucherType.Payment, AccountingCurrency.IQD, 10_000m, null,
            null, null, null,
            HasCustomer: true, HasSupplier: false, HasEmployee: false));

        Assert.Equal(0m, effect.CustomerDebit);
        Assert.Equal(0m, effect.UnappliedCredit);
    }

    [Fact]
    public void EmployeeAdvance_MovesInSettlementCurrency()
    {
        var plan = VoucherSettlementMath.Build(new VoucherSettlementRequest
        {
            VoucherType = VoucherType.Receipt,
            CashCurrency = AccountingCurrency.USD,
            CashAmount = 100m,
            FxRate = 1500m,
            SettlementCurrency = AccountingCurrency.IQD,
            HasEmployee = true
        });

        Assert.Equal(150_000m, plan.SettlementAmount);
        Assert.Equal(150_000m, plan.AppliedAmount);
        Assert.Empty(plan.Slices);

        var dual = EmployeeBalanceHelper.ComputeAdvanceBalances(
            150_000m,
            AccountingCurrency.IQD,
            [
                new EmployeeVoucherAmount(
                    AccountingCurrency.USD,
                    VoucherType.Receipt,
                    100m,
                    plan.SettlementCurrency,
                    plan.SettlementAmount,
                    plan.AppliedAmount)
            ]);

        Assert.Equal(0m, dual.Iqd);
        Assert.Equal(0m, dual.Usd);
    }

    [Fact]
    public void AllocationRoundTrip_PreservesSlices()
    {
        var slices = new List<VoucherAllocationSlice>
        {
            new() { Kind = VoucherAllocationTargetKind.Invoice, TargetId = 55, Amount = 100000m },
            new() { Kind = VoucherAllocationTargetKind.Installment, TargetId = 9, Amount = 20.5m }
        };

        var parsed = VoucherSettlementMath.ParseSlices(VoucherSettlementMath.SerializeSlices(slices));

        Assert.Equal(2, parsed.Count);
        Assert.Equal(VoucherAllocationTargetKind.Invoice, parsed[0].Kind);
        Assert.Equal(55, parsed[0].TargetId);
        Assert.Equal(100000m, parsed[0].Amount);
        Assert.Equal(VoucherAllocationTargetKind.Installment, parsed[1].Kind);
        Assert.Equal(20.5m, parsed[1].Amount);
    }

    [Fact]
    public void SupplierPartial_LeavesAdvanceAndSkipsFxMarkedLegacy()
    {
        var plan = VoucherSettlementMath.Build(new VoucherSettlementRequest
        {
            VoucherType = VoucherType.Payment,
            CashCurrency = AccountingCurrency.IQD,
            CashAmount = 80_000m,
            FxRate = 1m,
            SettlementCurrency = AccountingCurrency.IQD,
            HasSupplier = true,
            Invoices = [Doc(3, 30_000m, AccountingCurrency.IQD, 30_000m)]
        });

        Assert.Equal(30_000m, plan.AppliedAmount);
        Assert.Equal(50_000m, plan.UnappliedAmount);
        Assert.False(VoucherSettlementMath.ShouldRepairLegacyUnmarked("[FX-SETTLE:USD]", null));
        Assert.False(VoucherSettlementMath.ShouldRepairLegacyUnmarked(
            CustomerBalanceHelper.DebtReceiptAppliedMarker, null));
        Assert.True(VoucherSettlementMath.ShouldRepairLegacyUnmarked("سند قديم", null));
    }

    [Fact]
    public void ExactFit_MarksFullyApplied()
    {
        var plan = VoucherSettlementMath.Build(new VoucherSettlementRequest
        {
            VoucherType = VoucherType.Receipt,
            CashCurrency = AccountingCurrency.IQD,
            CashAmount = 10_000m,
            FxRate = 1m,
            SettlementCurrency = AccountingCurrency.IQD,
            HasCustomer = true,
            Invoices = [Doc(1, 10_000m, AccountingCurrency.IQD, 10_000m)]
        });

        Assert.Equal(0m, plan.UnappliedAmount);
        Assert.True(plan.MarkFullyApplied);
        Assert.Contains(
            CustomerBalanceHelper.DebtReceiptAppliedMarker,
            VoucherSettlementMath.StampNotes(null, plan, AccountingCurrency.IQD));
    }
}

file static class VoucherSettlementPlanTestExtensions
{
    public static string? StampForTest(this VoucherSettlementPlan plan) =>
        VoucherSettlementMath.StampNotes(null, plan, AccountingCurrency.USD);
}
