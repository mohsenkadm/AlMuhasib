using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.Hr;
using AlMuhasib.Core.Models.Ux;
using AlMuhasib.Infrastructure.Data;
using AlMuhasib.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AlMuhasib.Core.Tests;

public class HrShiftCalculatorTests
{
    private static HrShift Morning() => new()
    {
        Name = "صباحي",
        StartTime = TimeSpan.FromHours(8),
        EndTime = TimeSpan.FromHours(16),
        GraceMinutes = 10,
        BreakMinutes = 30,
        WeeklyOffDays = 1 << (int)DayOfWeek.Friday,
        OvertimeMultiplier = 1.5m,
        CountOvertime = true,
        LateDeductionMode = HrLateDeductionMode.PerMinute
    };

    [Fact]
    public void Late_after_grace_counts_from_shift_start_minus_grace()
    {
        var date = new DateTime(2026, 3, 2);
        var result = HrShiftCalculator.EvaluatePunch(Morning(), date, date.AddHours(8).AddMinutes(25), date.AddHours(16));
        Assert.Equal(15, result.LateMinutes);
        Assert.Equal(HrAttendanceStatus.Late, result.Status);
    }

    [Fact]
    public void Grace_itself_is_zero_late()
    {
        var date = new DateTime(2026, 3, 2);
        var result = HrShiftCalculator.EvaluatePunch(Morning(), date, date.AddHours(8).AddMinutes(10), date.AddHours(16));
        Assert.Equal(0, result.LateMinutes);
        Assert.Equal(HrAttendanceStatus.Present, result.Status);
    }

    [Fact]
    public void Early_leave_and_overtime()
    {
        var date = new DateTime(2026, 3, 2);
        var early = HrShiftCalculator.EvaluatePunch(Morning(), date, date.AddHours(8), date.AddHours(15).AddMinutes(40));
        Assert.Equal(20, early.EarlyLeaveMinutes);

        var ot = HrShiftCalculator.EvaluatePunch(Morning(), date, date.AddHours(8), date.AddHours(17));
        Assert.Equal(60, ot.OvertimeMinutes);
    }

    [Fact]
    public void Overnight_shift_crosses_midnight()
    {
        var shift = Morning();
        shift.StartTime = TimeSpan.FromHours(22);
        shift.EndTime = TimeSpan.FromHours(6);
        shift.CrossesMidnight = true;
        var date = new DateTime(2026, 3, 2);
        var result = HrShiftCalculator.EvaluatePunch(
            shift, date, date.AddHours(22).AddMinutes(20), date.AddDays(1).AddHours(5).AddMinutes(40));
        Assert.Equal(10, result.LateMinutes);
        Assert.Equal(20, result.EarlyLeaveMinutes);
    }

    [Fact]
    public void Friday_is_weekly_off()
    {
        Assert.True(HrShiftCalculator.IsWeeklyOff(Morning(), new DateTime(2026, 3, 6)));
        Assert.False(HrShiftCalculator.IsWeeklyOff(Morning(), new DateTime(2026, 3, 5)));
    }
}

public class HrPayrollCalculatorTests
{
    private static HrShift Shift() => new()
    {
        Name = "صباحي",
        StartTime = TimeSpan.FromHours(8),
        EndTime = TimeSpan.FromHours(16),
        GraceMinutes = 10,
        BreakMinutes = 0,
        WeeklyOffDays = 1 << (int)DayOfWeek.Friday,
        OvertimeMultiplier = 1.5m,
        CountOvertime = true,
        LateDeductionMode = HrLateDeductionMode.PerMinute
    };

    private static Employee Emp() => new()
    {
        Id = 1,
        Name = "موظف",
        HireDate = new DateTime(2026, 1, 1),
        BaseSalary = 2_600_000m,
        SalaryCurrency = AccountingCurrency.IQD,
        IsActive = true
    };

    private static List<HrAttendanceRecord> PresentMonth(int year, int month, HrShift shift)
    {
        var rows = new List<HrAttendanceRecord>();
        for (var d = 1; d <= DateTime.DaysInMonth(year, month); d++)
        {
            var date = new DateTime(year, month, d);
            if (HrShiftCalculator.IsWeeklyOff(shift, date))
                continue;
            rows.Add(new HrAttendanceRecord
            {
                EmployeeId = 1,
                Date = date,
                CheckIn = date + shift.StartTime,
                CheckOut = date + shift.EndTime,
                Status = HrAttendanceStatus.Present
            });
        }

        return rows;
    }

    [Fact]
    public void Unpaid_approved_leave_deducts_paid_and_sick_do_not()
    {
        var emp = Emp();
        var shift = Shift();
        var attendance = PresentMonth(2026, 3, shift);
        attendance.RemoveAll(a => a.Date is { Day: 2 or 3 or 4 });

        var unpaid = new HrLeave { EmployeeId = 1, FromDate = new DateTime(2026, 3, 2), ToDate = new DateTime(2026, 3, 2), Type = HrLeaveType.Unpaid, Status = HrLeaveStatus.Approved };
        var paid = new HrLeave { EmployeeId = 1, FromDate = new DateTime(2026, 3, 3), ToDate = new DateTime(2026, 3, 3), Type = HrLeaveType.Paid, Status = HrLeaveStatus.Approved };
        var sick = new HrLeave { EmployeeId = 1, FromDate = new DateTime(2026, 3, 4), ToDate = new DateTime(2026, 3, 4), Type = HrLeaveType.Sick, Status = HrLeaveStatus.Approved };

        var unpaidResult = HrPayrollCalculator.Compute(emp, shift, 2026, 3, attendance, [unpaid], [], 0, 0);
        Assert.Equal(1, unpaidResult.UnpaidLeaveDays);
        Assert.True(unpaidResult.UnpaidLeaveDeduction > 0);

        var paidResult = HrPayrollCalculator.Compute(emp, shift, 2026, 3, attendance, [paid], [], 0, 0);
        Assert.Equal(0, paidResult.UnpaidLeaveDays);
        Assert.DoesNotContain(paidResult.Days, d => d.Date.Day == 3 && d.Status == HrAttendanceStatus.Absent);

        var sickResult = HrPayrollCalculator.Compute(emp, shift, 2026, 3, attendance, [sick], [], 0, 0);
        Assert.Equal(0, sickResult.UnpaidLeaveDays);
        Assert.DoesNotContain(sickResult.Days, d => d.Date.Day == 4 && d.Status == HrAttendanceStatus.Absent);
    }

    [Fact]
    public void Rejected_or_pending_leave_does_not_cancel_absence()
    {
        var emp = Emp();
        var shift = Shift();
        var attendance = PresentMonth(2026, 3, shift);
        attendance.RemoveAll(a => a.Date is { Day: 2 or 3 });
        var pending = new HrLeave { EmployeeId = 1, FromDate = new DateTime(2026, 3, 2), ToDate = new DateTime(2026, 3, 2), Type = HrLeaveType.Paid, Status = HrLeaveStatus.Pending };
        var rejected = new HrLeave { EmployeeId = 1, FromDate = new DateTime(2026, 3, 3), ToDate = new DateTime(2026, 3, 3), Type = HrLeaveType.Paid, Status = HrLeaveStatus.Rejected };
        var result = HrPayrollCalculator.Compute(emp, shift, 2026, 3, attendance, [pending, rejected], [], 0, 0);
        Assert.Equal(2, result.AbsenceDays);
    }

    [Fact]
    public void Overtime_uses_hourly_rate_and_multiplier()
    {
        var emp = Emp();
        emp.BaseSalary = 270_000m;
        var shift = Shift();
        var attendance = PresentMonth(2026, 3, shift);
        var day = attendance.First(a => a.Date.Day == 2);
        day.CheckOut = day.Date.AddHours(17);
        day.OvertimeMinutes = 60;
        day.Status = HrAttendanceStatus.Present;

        var result = HrPayrollCalculator.Compute(emp, shift, 2026, 3, attendance, [], [], 0, 0);
        var expected = AccountingCurrencyHelper.NormalizeAmount(1m * result.HourlyRate * 1.5m, AccountingCurrency.IQD);
        Assert.Equal(expected, result.OvertimeAmount);
    }

    [Fact]
    public void Full_net_formula_caps_installment_and_never_goes_negative()
    {
        var emp = Emp();
        emp.BaseSalary = 260_000m;
        var shift = Shift();
        var attendance = PresentMonth(2026, 3, shift);
        var day = attendance.First(a => a.Date.Day == 2);
        day.CheckIn = day.Date.AddHours(8).AddMinutes(40);
        day.CheckOut = day.Date.AddHours(17);
        day.LateMinutes = 30;
        day.OvertimeMinutes = 60;
        day.Status = HrAttendanceStatus.Late;
        attendance.RemoveAll(a => a.Date.Day == 5);

        var leave = new HrLeave { EmployeeId = 1, FromDate = new DateTime(2026, 3, 3), ToDate = new DateTime(2026, 3, 3), Type = HrLeaveType.Unpaid, Status = HrLeaveStatus.Approved };
        attendance.RemoveAll(a => a.Date.Day == 3);
        var adjustments = new List<HrAdjustment>
        {
            new() { EmployeeId = 1, Year = 2026, Month = 3, Type = HrAdjustmentType.Bonus, Amount = 10_000 },
            new() { EmployeeId = 1, Year = 2026, Month = 3, Type = HrAdjustmentType.Deduction, Amount = 5_000 }
        };

        var result = HrPayrollCalculator.Compute(emp, shift, 2026, 3, attendance, [leave], adjustments, 50_000, 20_000);
        Assert.Equal(20_000, result.AdvanceInstallment);
        Assert.True(result.OvertimeAmount > 0);
        Assert.Equal(10_000, result.BonusAmount);
        Assert.True(result.LateDeduction > 0);
        Assert.Equal(1, result.AbsenceDays);
        Assert.Equal(1, result.UnpaidLeaveDays);
        Assert.Equal(5_000, result.ManualDeduction);

        var expected = result.GrossEarnings - result.LateDeduction - result.AbsenceDeduction - result.UnpaidLeaveDeduction - result.ManualDeduction - result.AdvanceInstallment;
        Assert.Equal(Math.Max(0, AccountingCurrencyHelper.NormalizeAmount(expected, AccountingCurrency.IQD)), result.NetSalary);

        var overCap = HrPayrollCalculator.Compute(emp, shift, 2026, 3, PresentMonth(2026, 3, shift), [], [], 50_000, 12_000);
        Assert.Equal(12_000, overCap.AdvanceInstallment);

        var negative = HrPayrollCalculator.Compute(emp, shift, 2026, 3, PresentMonth(2026, 3, shift), [], [new HrAdjustment { Type = HrAdjustmentType.Deduction, Amount = 9_000_000 }], 0, 0);
        Assert.Equal(0, negative.NetSalary);
        Assert.True(negative.NetClampedToZero);
    }
}

public class HrMenuVisibilityTests
{
    [Fact]
    public void Flag_off_keeps_employees_in_partners_and_hides_hr()
    {
        Assert.True(HrMenuVisibility.Allow("partners", "Employees", false));
        Assert.True(HrMenuVisibility.Allow("partners", "EmployeeStatement", false));
        Assert.False(HrMenuVisibility.Allow("hr", "Employees", false));
        Assert.False(HrMenuVisibility.ShowHrGroup(false));
        Assert.False(HrMenuVisibility.Allow("hr", "HrPayroll", false));
    }

    [Fact]
    public void Flag_on_moves_employees_to_hr_group_with_nine_items()
    {
        Assert.False(HrMenuVisibility.Allow("partners", "Employees", true));
        Assert.False(HrMenuVisibility.Allow("partners", "EmployeeStatement", true));
        Assert.True(HrMenuVisibility.ShowHrGroup(true));
        Assert.True(HrMenuVisibility.Allow("hr", "Employees", true));
        Assert.True(HrMenuVisibility.Allow("hr", "EmployeeStatement", true));
        foreach (var screen in HrMenuVisibility.HrOnlyScreens)
            Assert.True(HrMenuVisibility.Allow("hr", screen, true));
        Assert.Equal(7, HrMenuVisibility.HrOnlyScreens.Length);
    }

    [Fact]
    public void Two_pass_menu_refresh_keeps_employee_screens_out_of_partners_when_hr_is_on()
    {
        const bool hrOn = true;
        var partnersEmployees = HrMenuVisibility.Allow("partners", "Employees", hrOn);
        var partnersStatement = HrMenuVisibility.Allow("partners", "EmployeeStatement", hrOn);
        var hrEmployees = HrMenuVisibility.Allow("hr", "Employees", hrOn);
        var hrStatement = HrMenuVisibility.Allow("hr", "EmployeeStatement", hrOn);

        // التمريرة الثانية كانت تعيد إظهار الشاشتين لأن Employees ليست مربوطة بعلم الميزة.
        const bool flattenedWouldShowEmployees = true;

        Assert.False(HrMenuVisibility.ResolveVisibleAfterMenuPasses(true, partnersEmployees, flattenedWouldShowEmployees));
        Assert.False(HrMenuVisibility.ResolveVisibleAfterMenuPasses(true, partnersStatement, flattenedWouldShowEmployees));
        Assert.True(HrMenuVisibility.ResolveVisibleAfterMenuPasses(true, hrEmployees, flattenedWouldShowEmployees));
        Assert.True(HrMenuVisibility.ResolveVisibleAfterMenuPasses(true, hrStatement, flattenedWouldShowEmployees));
        Assert.True(HrMenuVisibility.SkipFlattenedChildVisibilityPass(true));
    }

    [Fact]
    public void CloneFlags_preserves_hr_management()
    {
        var payload = SharedFeatureSettingsPayload.FromLocal(new BusinessFeatureFlags { HrManagement = true }, 0, true, null);
        Assert.True(payload.Clone().Flags.HrManagement);
        Assert.False(new BusinessFeatureFlags().HrManagement);
    }
}

public class HrPayrollPaymentTests : IAsyncLifetime
{
    private HrTestHost _host = null!;

    public async Task InitializeAsync() => _host = await HrTestHost.CreateAsync();

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Full_payment_moves_cash_by_P_expense_by_P_plus_I_and_reduces_advance()
    {
        var before = await _host.SnapshotAsync();
        var beforeSheet = await _host.BalanceSheetAsync();
        var line = await _host.GenerateAndGetLineAsync();
        var p = line.NetSalary;
        var i = line.AdvanceInstallment;
        Assert.True(i > 0);
        Assert.True(p > 0);

        await _host.Hr.PayAsync(new HrPayRequest
        {
            PayrollLineId = line.Id,
            CashBoxId = _host.CashBoxId,
            Date = new DateTime(2026, 3, 31),
            Amount = p
        });

        await using var db = _host.CreateDb();
        var cash = await db.CashBoxes.SingleAsync(c => c.Id == _host.CashBoxId);
        Assert.Equal(before.Cash - p, cash.Balance);

        var expense = await db.Expenses.OrderByDescending(e => e.Id).FirstAsync();
        Assert.Equal(p + i, expense.Amount);

        var emp = await db.Employees.SingleAsync(e => e.Id == _host.EmployeeId);
        var vouchers = await db.Vouchers.Where(v => v.EmployeeId == emp.Id).ToListAsync();
        var dual = EmployeeBalanceHelper.ComputeAdvanceBalances(
            emp.OpeningBalance, emp.OpeningBalanceCurrency,
            vouchers.Select(v => new EmployeeVoucherAmount(v.Currency, v.VoucherType, v.Amount, v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount)));
        Assert.Equal(before.Advance - i, dual.Iqd);

        var receipts = vouchers.Where(v => v.VoucherType == VoucherType.Receipt && (v.Notes ?? "").Contains("استقطاع قسط سلفة")).ToList();
        Assert.Single(receipts);

        var afterSheet = await _host.BalanceSheetAsync();
        Assert.Equal(0, beforeSheet.Difference);
        Assert.Equal(0, afterSheet.Difference);
        Assert.Equal(beforeSheet.Difference, afterSheet.Difference);
    }

    [Fact]
    public async Task Partial_then_full_does_not_settle_advance_twice()
    {
        var line = await _host.GenerateAndGetLineAsync();
        var half = Math.Max(1, Math.Floor(line.NetSalary / 2));
        await _host.Hr.PayAsync(new HrPayRequest { PayrollLineId = line.Id, CashBoxId = _host.CashBoxId, Date = new DateTime(2026, 3, 31), Amount = half });
        var mid = (await _host.Hr.GetPayrollLinesAsync(2026, 3, false)).Single(l => l.EmployeeId == _host.EmployeeId);
        Assert.Equal(HrPayrollLineStatus.Partial, mid.Status);
        Assert.Equal(line.NetSalary - half, mid.Remaining);
        Assert.Equal(line.AdvanceInstallment, mid.AdvanceSettled);

        await _host.Hr.PayAsync(new HrPayRequest { PayrollLineId = line.Id, CashBoxId = _host.CashBoxId, Date = new DateTime(2026, 3, 31), Amount = mid.Remaining });
        var done = (await _host.Hr.GetPayrollLinesAsync(2026, 3, false)).Single(l => l.EmployeeId == _host.EmployeeId);
        Assert.Equal(HrPayrollLineStatus.Paid, done.Status);
        Assert.Equal(0, done.Remaining);
        Assert.Equal(line.AdvanceInstallment, done.AdvanceSettled);

        await using var db = _host.CreateDb();
        var receipts = await db.Vouchers.CountAsync(v => v.EmployeeId == _host.EmployeeId && v.VoucherType == VoucherType.Receipt);
        Assert.Equal(1, receipts);
    }

    [Fact]
    public async Task Bulk_pay_and_insufficient_cash_are_enforced()
    {
        var line = await _host.GenerateAndGetLineAsync();
        await using (var db = _host.CreateDb())
        {
            var box = await db.CashBoxes.SingleAsync(c => c.Id == _host.CashBoxId);
            box.Balance = 1;
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _host.Hr.PayAsync(new HrPayRequest { PayrollLineId = line.Id, CashBoxId = _host.CashBoxId, Date = DateTime.Today, Amount = line.NetSalary }));

        await using (var db = _host.CreateDb())
        {
            var box = await db.CashBoxes.SingleAsync(c => c.Id == _host.CashBoxId);
            box.Balance = 10_000_000;
            await db.SaveChangesAsync();
        }

        var unpaid = await _host.Hr.GetPayrollLinesAsync(2026, 3, true);
        await _host.Hr.PayBulkAsync(unpaid.Select(l => l.Id).ToList(), _host.CashBoxId, new DateTime(2026, 3, 31));
        var paid = await _host.Hr.GetPayrollLinesAsync(2026, 3, false);
        Assert.All(paid, l => Assert.Equal(HrPayrollLineStatus.Paid, l.Status));
        Assert.Equal(2, paid.Count);
    }

    [Fact]
    public async Task Payroll_report_returns_generated_lines_for_year_and_month()
    {
        var line = await _host.GenerateAndGetLineAsync();
        var report = await _host.Hr.GetPayrollReportAsync(2026, 3);
        Assert.NotEmpty(report);
        var row = Assert.Single(report, r => r.EmployeeId == _host.EmployeeId);
        Assert.Equal(line.EmployeeName, row.EmployeeName);
        Assert.Equal(line.NetSalary, row.NetSalary);
        Assert.Equal(line.PaidAmount, row.PaidAmount);
        Assert.Equal(line.Remaining, row.Remaining);
        Assert.Equal(line.Status, row.Status);
        Assert.Equal(line.StatusLabel, row.StatusLabel);

        var otherMonth = await _host.Hr.GetPayrollReportAsync(2026, 4);
        Assert.DoesNotContain(otherMonth, r => r.EmployeeId == _host.EmployeeId);
    }

    [Fact]
    public async Task Reverse_restores_cash_advance_and_expense()
    {
        var before = await _host.SnapshotAsync();
        var line = await _host.GenerateAndGetLineAsync();
        await _host.Hr.PayAsync(new HrPayRequest { PayrollLineId = line.Id, CashBoxId = _host.CashBoxId, Date = new DateTime(2026, 3, 31), Amount = line.NetSalary });
        var payment = (await _host.Hr.GetLinePaymentsAsync(line.Id)).Single();
        await _host.Hr.ReversePaymentAsync(payment.Id);

        var after = await _host.SnapshotAsync();
        Assert.Equal(before.Cash, after.Cash);
        Assert.Equal(before.Advance, after.Advance);
        await using var db = _host.CreateDb();
        Assert.False(await db.Expenses.AnyAsync());
        Assert.Equal(0, await db.Vouchers.CountAsync(v => v.VoucherType == VoucherType.Receipt && v.EmployeeId == _host.EmployeeId));
    }

    [Fact]
    public async Task Linked_expense_and_voucher_cannot_be_deleted_from_their_screens()
    {
        var line = await _host.GenerateAndGetLineAsync();
        await _host.Hr.PayAsync(new HrPayRequest { PayrollLineId = line.Id, CashBoxId = _host.CashBoxId, Date = new DateTime(2026, 3, 31), Amount = line.NetSalary });
        await using var db = _host.CreateDb();
        var payment = await db.HrPayrollPayments.SingleAsync(p => p.PayrollLineId == line.Id);
        var expenseEx = await Assert.ThrowsAsync<InvalidOperationException>(() => _host.Expenses.DeleteExpenseAsync(payment.ExpenseId));
        Assert.Contains("كشف الرواتب", expenseEx.Message);
        var voucherEx = await Assert.ThrowsAsync<InvalidOperationException>(() => _host.Cash.DeleteVoucherAsync(payment.AdvanceReceiptVoucherId!.Value));
        Assert.Contains("كشف الرواتب", voucherEx.Message);
    }
}

public class HrAttendanceAndIntegrationTests : IAsyncLifetime
{
    private HrTestHost _host = null!;
    public async Task InitializeAsync() => _host = await HrTestHost.CreateAsync();
    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Untouched_attendance_rows_are_not_saved_as_absence_and_clear_returns_unrecorded()
    {
        var day = new DateTime(2026, 4, 1);
        var rows = await _host.Hr.GetAttendanceDayAsync(day);
        Assert.All(rows, r => Assert.Equal(HrAttendanceStatus.Unrecorded, r.Status));

        foreach (var row in rows)
        {
            row.IsTouched = false;
            row.CheckIn = null;
            row.CheckOut = null;
        }

        await _host.Hr.SaveAttendanceAsync(day, rows, HrAttendanceSource.Manual);
        await using (var db = _host.CreateDb())
            Assert.Equal(0, await db.HrAttendanceRecords.CountAsync(a => a.Date == day));

        var first = rows[0];
        first.IsTouched = true;
        first.UseExplicitStatus = true;
        first.Status = HrAttendanceStatus.Absent;
        await _host.Hr.SaveAttendanceAsync(day, [first], HrAttendanceSource.Manual);
        await using (var db = _host.CreateDb())
            Assert.Equal(HrAttendanceStatus.Absent, await db.HrAttendanceRecords.Where(a => a.Date == day && a.EmployeeId == first.EmployeeId).Select(a => a.Status).SingleAsync());

        await _host.Hr.ClearAttendanceAsync(day, first.EmployeeId);
        var afterClear = (await _host.Hr.GetAttendanceDayAsync(day)).Single(r => r.EmployeeId == first.EmployeeId);
        Assert.Equal(HrAttendanceStatus.Unrecorded, afterClear.Status);
        Assert.Null(afterClear.RecordId);
    }

    [Fact]
    public async Task Mark_all_present_and_copy_yesterday_respect_weekly_off_and_leave()
    {
        var friday = new DateTime(2026, 4, 3);
        var saturday = new DateTime(2026, 4, 4);
        var sunday = new DateTime(2026, 4, 5);

        await _host.Hr.SaveLeaveAsync(new HrLeave
        {
            EmployeeId = _host.EmployeeId,
            FromDate = sunday,
            ToDate = sunday,
            Type = HrLeaveType.Paid,
            Reason = "اختبار"
        });
        var leave = (await _host.Hr.GetLeavesAsync(_host.EmployeeId, 2026, 4, null)).Single();
        await _host.Hr.DecideLeaveAsync(leave.Id, true);

        await _host.Hr.MarkAllPresentAsync(friday);
        await using (var db = _host.CreateDb())
            Assert.Equal(0, await db.HrAttendanceRecords.CountAsync(a => a.Date == friday));

        await _host.Hr.MarkAllPresentAsync(saturday);
        await using (var db = _host.CreateDb())
        {
            var saturdayRows = await db.HrAttendanceRecords.Where(a => a.Date == saturday).ToListAsync();
            Assert.Equal(2, saturdayRows.Count);
            Assert.All(saturdayRows, r => Assert.Equal(HrAttendanceStatus.Present, r.Status));
        }

        var copied = await _host.Hr.CopyAttendanceFromDateAsync(saturday, sunday);
        Assert.Equal(1, copied);
        var sundayRows = await _host.Hr.GetAttendanceDayAsync(sunday);
        Assert.Equal(HrAttendanceStatus.Leave, sundayRows.Single(r => r.EmployeeId == _host.EmployeeId).Status);
        Assert.Null(sundayRows.Single(r => r.EmployeeId == _host.EmployeeId).RecordId);
        Assert.Equal(HrAttendanceStatus.Present, sundayRows.Single(r => r.EmployeeId != _host.EmployeeId).Status);
    }

    [Fact]
    public async Task Friday_and_saturday_weekly_offs_reduce_payroll_working_days()
    {
        await using (var db = _host.CreateDb())
        {
            var shift = await db.HrShifts.SingleAsync();
            shift.WeeklyOffDays = (1 << (int)DayOfWeek.Friday) | (1 << (int)DayOfWeek.Saturday);
            await db.SaveChangesAsync();
        }

        var shiftOnlyFriday = new HrShift { WeeklyOffDays = 1 << (int)DayOfWeek.Friday };
        var shiftBoth = new HrShift { WeeklyOffDays = (1 << (int)DayOfWeek.Friday) | (1 << (int)DayOfWeek.Saturday) };
        var hire = new DateTime(2026, 1, 1);
        var fridayOnly = HrPayrollCalculator.CountWorkingDays(shiftOnlyFriday, 2026, 4, hire, null);
        var both = HrPayrollCalculator.CountWorkingDays(shiftBoth, 2026, 4, hire, null);
        Assert.True(both < fridayOnly);

        var line = await GenerateAprilAsync();
        Assert.Equal(both, await WorkingDaysAsync(line.Id));
    }

    [Fact]
    public async Task Overlapping_leaves_for_the_same_employee_are_rejected()
    {
        await _host.Hr.SaveLeaveAsync(new HrLeave
        {
            EmployeeId = _host.EmployeeId,
            FromDate = new DateTime(2026, 4, 10),
            ToDate = new DateTime(2026, 4, 12),
            Type = HrLeaveType.Paid
        });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _host.Hr.SaveLeaveAsync(new HrLeave
        {
            EmployeeId = _host.EmployeeId,
            FromDate = new DateTime(2026, 4, 12),
            ToDate = new DateTime(2026, 4, 14),
            Type = HrLeaveType.Paid
        }));
        Assert.Contains("تتداخل", ex.Message);
    }

    [Fact]
    public async Task Bulk_pay_settles_only_selected_payroll_line_ids_and_keeps_budget_balanced()
    {
        var beforeSheet = await _host.BalanceSheetAsync();
        await _host.Hr.GeneratePayrollAsync(2026, 3, null);
        var lines = await _host.Hr.GetPayrollLinesAsync(2026, 3, false);
        Assert.Equal(2, lines.Count);
        var selected = lines.Single(l => l.EmployeeId == _host.EmployeeId);
        var other = lines.Single(l => l.EmployeeId != _host.EmployeeId);

        await _host.Hr.PayBulkAsync([selected.Id], _host.CashBoxId, new DateTime(2026, 3, 31));
        var after = await _host.Hr.GetPayrollLinesAsync(2026, 3, false);
        Assert.Equal(HrPayrollLineStatus.Paid, after.Single(l => l.Id == selected.Id).Status);
        Assert.Equal(HrPayrollLineStatus.Unpaid, after.Single(l => l.Id == other.Id).Status);

        var afterSheet = await _host.BalanceSheetAsync();
        Assert.Equal(0, beforeSheet.Difference);
        Assert.Equal(0, afterSheet.Difference);
    }

    private async Task<HrPayrollLineDto> GenerateAprilAsync()
    {
        await _host.Hr.GeneratePayrollAsync(2026, 4, null);
        return (await _host.Hr.GetPayrollLinesAsync(2026, 4, false)).Single(l => l.EmployeeId == _host.EmployeeId);
    }

    private async Task<int> WorkingDaysAsync(int lineId)
    {
        await using var db = _host.CreateDb();
        return await db.HrPayrollLines.Where(l => l.Id == lineId).Select(l => l.WorkingDays).SingleAsync();
    }
}

public class HrMigrationIdentityTests
{
    [Fact]
    public async Task Migration_keeps_cash_employees_vouchers_and_expenses_identical_and_leaves_hr_columns_null()
    {
        var dbName = $"AlMuhasib_HrMig_{Guid.NewGuid():N}_Test";
        var cs = HrSql.Connection(dbName);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(cs).Options;
        var branch = new BranchContext();
        try
        {
            await using (var db = new AppDbContext(options, currentUserService: null, branchContext: branch))
            {
                var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
                await migrator.MigrateAsync("20261212140000_AddVoucherSettlementBreakdown");
            }

            await SeedLegacyFinancialRowsAsync(cs);
            var before = await SnapshotFinancialsAsync(cs);

            await using (var db = new AppDbContext(options, currentUserService: null, branchContext: branch))
            {
                await db.Database.MigrateAsync();
                await AccountingSchemaRepair.ApplyAsync(db);
            }

            var after = await SnapshotFinancialsAsync(cs);
            Assert.Equal(before.CashTotal, after.CashTotal);
            Assert.Equal(before.EmployeeOpeningTotal, after.EmployeeOpeningTotal);
            Assert.Equal(before.VoucherCount, after.VoucherCount);
            Assert.Equal(before.VoucherAmountTotal, after.VoucherAmountTotal);
            Assert.Equal(before.ExpenseCount, after.ExpenseCount);
            Assert.Equal(before.ExpenseAmountTotal, after.ExpenseAmountTotal);
            Assert.Equal(before.EmployeeStatement, after.EmployeeStatement);
            Assert.Equal(before.CashRows, after.CashRows);

            await using var check = new SqlConnection(cs);
            await check.OpenAsync();
            await using var cmd = check.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(*) FROM Employees
                WHERE HrShiftId IS NOT NULL OR BaseSalary IS NOT NULL OR SalaryCurrency IS NOT NULL
                   OR FingerprintCode IS NOT NULL OR EmploymentEndDate IS NOT NULL
                """;
            Assert.Equal(0, Convert.ToInt32(await cmd.ExecuteScalarAsync()));

            cmd.CommandText = "SELECT CASE WHEN OBJECT_ID(N'dbo.HrPayrollRuns', N'U') IS NULL THEN 0 ELSE 1 END";
            Assert.Equal(1, Convert.ToInt32(await cmd.ExecuteScalarAsync()));
        }
        finally
        {
            await using var db = new AppDbContext(options, currentUserService: null, branchContext: branch);
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static async Task SeedLegacyFinancialRowsAsync(string cs)
    {
        await using var conn = new SqlConnection(cs);
        await conn.OpenAsync();
        var branchId = await ScalarIntAsync(conn, "SELECT TOP 1 Id FROM Branches WHERE Code = N'MAIN' AND IsDeleted = 0");
        await InsertRowAsync(conn, "CashBoxes", new Dictionary<string, object?>
        {
            ["Name"] = "صندوق اختبار",
            ["Balance"] = 2_500_000m,
            ["Currency"] = "IQD",
            ["BranchId"] = branchId
        });
        var cashId = await ScalarIntAsync(conn, "SELECT TOP 1 Id FROM CashBoxes ORDER BY Id DESC");
        await InsertRowAsync(conn, "Employees", new Dictionary<string, object?>
        {
            ["Name"] = "موظف قديم",
            ["HireDate"] = new DateTime(2025, 1, 1),
            ["IsActive"] = true,
            ["OpeningBalance"] = 75_000m,
            ["OpeningBalanceCurrency"] = "IQD",
            ["BranchId"] = branchId
        });
        var empId = await ScalarIntAsync(conn, "SELECT TOP 1 Id FROM Employees ORDER BY Id DESC");
        await InsertRowAsync(conn, "Vouchers", new Dictionary<string, object?>
        {
            ["VoucherNumber"] = "VCH-00001",
            ["VoucherType"] = "Payment",
            ["Amount"] = 25_000m,
            ["Date"] = new DateTime(2026, 2, 1),
            ["CashBoxId"] = cashId,
            ["EmployeeId"] = empId,
            ["Currency"] = "IQD",
            ["FxRate"] = 1m,
            ["BranchId"] = branchId
        });
        await InsertRowAsync(conn, "ExpenseTypes", new Dictionary<string, object?>
        {
            ["Name"] = "رواتب",
            ["BranchId"] = branchId
        });
        var typeId = await ScalarIntAsync(conn, "SELECT TOP 1 Id FROM ExpenseTypes ORDER BY Id DESC");
        await InsertRowAsync(conn, "Expenses", new Dictionary<string, object?>
        {
            ["ExpenseTypeId"] = typeId,
            ["Amount"] = 10_000m,
            ["Date"] = new DateTime(2026, 2, 2),
            ["CashBoxId"] = cashId,
            ["Currency"] = "IQD",
            ["FxRate"] = 1m,
            ["BranchId"] = branchId
        });
        await InsertRowAsync(conn, "CapitalEntries", new Dictionary<string, object?>
        {
            ["Amount"] = 2_575_000m,
            ["Date"] = new DateTime(2026, 1, 1),
            ["Type"] = "Initial",
            ["BranchId"] = branchId
        });
    }

    private static async Task<(decimal CashTotal, decimal EmployeeOpeningTotal, int VoucherCount, decimal VoucherAmountTotal, int ExpenseCount, decimal ExpenseAmountTotal, string EmployeeStatement, string CashRows)> SnapshotFinancialsAsync(string cs)
    {
        await using var conn = new SqlConnection(cs);
        await conn.OpenAsync();
        var cashTotal = await ScalarDecAsync(conn, "SELECT ISNULL(SUM(Balance),0) FROM CashBoxes WHERE IsDeleted = 0");
        var opening = await ScalarDecAsync(conn, "SELECT ISNULL(SUM(OpeningBalance),0) FROM Employees WHERE IsDeleted = 0");
        var voucherCount = await ScalarIntAsync(conn, "SELECT COUNT(*) FROM Vouchers WHERE IsDeleted = 0");
        var voucherAmount = await ScalarDecAsync(conn, "SELECT ISNULL(SUM(Amount),0) FROM Vouchers WHERE IsDeleted = 0");
        var expenseCount = await ScalarIntAsync(conn, "SELECT COUNT(*) FROM Expenses WHERE IsDeleted = 0");
        var expenseAmount = await ScalarDecAsync(conn, "SELECT ISNULL(SUM(Amount),0) FROM Expenses WHERE IsDeleted = 0");
        var statement = await ScalarStringAsync(conn, """
            SELECT STRING_AGG(CONCAT(e.Id, ':', e.OpeningBalance, ':', ISNULL(p.Paid,0), ':', ISNULL(r.Recv,0)), '|')
            FROM Employees e
            OUTER APPLY (SELECT SUM(Amount) Paid FROM Vouchers v WHERE v.EmployeeId = e.Id AND v.IsDeleted = 0 AND v.VoucherType = N'Payment') p
            OUTER APPLY (SELECT SUM(Amount) Recv FROM Vouchers v WHERE v.EmployeeId = e.Id AND v.IsDeleted = 0 AND v.VoucherType = N'Receipt') r
            WHERE e.IsDeleted = 0
            """);
        var cashRows = await ScalarStringAsync(conn, """
            SELECT STRING_AGG(CONCAT(Id, ':', Balance, ':', Currency), '|') WITHIN GROUP (ORDER BY Id)
            FROM CashBoxes WHERE IsDeleted = 0
            """);
        return (cashTotal, opening, voucherCount, voucherAmount, expenseCount, expenseAmount, statement ?? "", cashRows ?? "");
    }

    private static async Task InsertRowAsync(SqlConnection conn, string table, Dictionary<string, object?> values)
    {
        var required = new List<(string Name, string Type)>();
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT c.name, t.name
                FROM sys.columns c
                JOIN sys.types t ON c.user_type_id = t.user_type_id
                WHERE c.object_id = OBJECT_ID(@table)
                  AND c.is_nullable = 0
                  AND c.is_identity = 0
                  AND c.is_computed = 0
                  AND t.name <> N'timestamp'
                  AND c.default_object_id = 0
                """;
            cmd.Parameters.AddWithValue("@table", "dbo." + table);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                required.Add((reader.GetString(0), reader.GetString(1)));
        }

        foreach (var col in required)
        {
            if (!values.ContainsKey(col.Name))
                values[col.Name] = FallbackValue(col.Name, col.Type);
        }

        var cols = values.Keys.ToList();
        await using var insert = conn.CreateCommand();
        insert.CommandText = $"INSERT INTO [{table}] ({string.Join(",", cols.Select(c => $"[{c}]"))}) VALUES ({string.Join(",", cols.Select((_, i) => "@p" + i))})";
        for (var i = 0; i < cols.Count; i++)
            insert.Parameters.AddWithValue("@p" + i, values[cols[i]] ?? DBNull.Value);
        await insert.ExecuteNonQueryAsync();
    }

    private static object FallbackValue(string name, string type) => type switch
    {
        "uniqueidentifier" => Guid.NewGuid(),
        "datetime2" or "datetime" or "date" => DateTime.UtcNow,
        "bit" => false,
        "int" or "bigint" or "smallint" or "tinyint" => name == "BranchId" ? 1 : 0,
        "decimal" or "numeric" or "money" => 0m,
        _ => name.Contains("Currency", StringComparison.OrdinalIgnoreCase) ? "IQD" : "t"
    };

    private static async Task<int> ScalarIntAsync(SqlConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private static async Task<decimal> ScalarDecAsync(SqlConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToDecimal(await cmd.ExecuteScalarAsync());
    }

    private static async Task<string?> ScalarStringAsync(SqlConnection conn, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var value = await cmd.ExecuteScalarAsync();
        return value is DBNull or null ? null : Convert.ToString(value);
    }
}

internal sealed class HrTestHost : IAsyncDisposable
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BranchContext _branch;
    private readonly int _userId;
    public IHrService Hr { get; }
    public IExpenseService Expenses { get; }
    public ICashBankService Cash { get; }
    public int EmployeeId { get; }
    public int CashBoxId { get; }

    private HrTestHost(DbContextOptions<AppDbContext> options, BranchContext branch, int userId, int employeeId, int cashBoxId, IHrService hr, IExpenseService expenses, ICashBankService cash)
    {
        _options = options;
        _branch = branch;
        _userId = userId;
        EmployeeId = employeeId;
        CashBoxId = cashBoxId;
        Hr = hr;
        Expenses = expenses;
        Cash = cash;
    }

    public AppDbContext CreateDb() => new(_options, new HrFakeUser { UserId = _userId }, _branch);

    public static async Task<HrTestHost> CreateAsync()
    {
        var dbName = $"AlMuhasib_Hr_{Guid.NewGuid():N}_Test";
        var cs = HrSql.Connection(dbName);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(cs).Options;
        var branch = new BranchContext();
        await using (var migrateDb = new AppDbContext(options, currentUserService: null, branchContext: branch))
        {
            await migrateDb.Database.MigrateAsync();
            await AccountingSchemaRepair.ApplyAsync(migrateDb);
        }

        await using var db = new AppDbContext(options, currentUserService: null, branchContext: branch);
        var main = await db.Branches.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.Code == "MAIN")
            ?? new Branch { Name = "Main", Code = "MAIN", IsMain = true, IsActive = true, CreatedBy = "t", RowVersion = [1] };
        if (main.Id == 0)
            db.Branches.Add(main);
        var tester = await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Username == "tester")
            ?? new User { Username = "tester", PasswordHash = "x", FullName = "Tester", Role = UserRole.Admin, IsActive = true, CreatedBy = "t", RowVersion = [1] };
        if (tester.Id == 0)
            db.Users.Add(tester);
        await db.SaveChangesAsync();
        branch.SetAllowedBranches([main.Id], false, false);
        branch.SetCurrentBranch(main.Id, main.Name, main.Code);
        if (!await db.BusinessSettings.AnyAsync())
            db.BusinessSettings.Add(new BusinessSettings { MultiCurrencyEnabled = false, CreatedBy = "t", RowVersion = [1] });
        var cash = new CashBox { Name = "صندوق", Balance = 5_000_000, Currency = AccountingCurrency.IQD, BranchId = main.Id, CreatedBy = "t", RowVersion = [1] };
        db.CashBoxes.Add(cash);
        if (!await db.ExpenseTypes.AnyAsync(t => t.Name == "رواتب"))
            db.ExpenseTypes.Add(new ExpenseType { Name = "رواتب", BranchId = main.Id, CreatedBy = "t", RowVersion = [1] });
        db.CapitalEntries.Add(new CapitalEntry
        {
            Amount = 5_150_000,
            Date = new DateTime(2026, 1, 1),
            Type = CapitalEntryType.Initial,
            BranchId = main.Id,
            CreatedBy = "t",
            RowVersion = [1]
        });
        var shift = new HrShift
        {
            Name = "صباحي",
            StartTime = TimeSpan.FromHours(8),
            EndTime = TimeSpan.FromHours(16),
            GraceMinutes = 10,
            BreakMinutes = 0,
            WeeklyOffDays = 1 << (int)DayOfWeek.Friday,
            OvertimeMultiplier = 1.5m,
            CountOvertime = true,
            IsActive = true,
            BranchId = main.Id,
            CreatedBy = "t",
            RowVersion = [1]
        };
        db.HrShifts.Add(shift);
        await db.SaveChangesAsync();

        var emp = NewEmployee("أحمد", 100_000, 520_000, shift.Id, main.Id);
        var emp2 = NewEmployee("سارة", 50_000, 400_000, shift.Id, main.Id);
        db.Employees.AddRange(emp, emp2);
        await db.SaveChangesAsync();
        db.HrAdvanceSchedules.Add(new HrAdvanceSchedule
        {
            EmployeeId = emp.Id,
            Currency = AccountingCurrency.IQD,
            MonthlyInstallment = 20_000,
            StartYear = 2026,
            StartMonth = 1,
            IsActive = true,
            BranchId = main.Id,
            CreatedBy = "t",
            RowVersion = [1]
        });
        SeedAttendance(db, emp.Id, shift, main.Id);
        SeedAttendance(db, emp2.Id, shift, main.Id);
        await db.SaveChangesAsync();

        var factory = new HrContextFactory(options, branch, tester.Id);
        var user = new HrFakeUser { UserId = tester.Id };
        var lockSvc = new AccountingPeriodLockService(factory);
        return new HrTestHost(options, branch, tester.Id, emp.Id, cash.Id,
            new HrService(factory, user, lockSvc),
            new ExpenseService(factory, user),
            new CashBankService(factory, user, lockSvc));
    }

    private static Employee NewEmployee(string name, decimal opening, decimal salary, int shiftId, int branchId) => new()
    {
        Name = name,
        HireDate = new DateTime(2026, 1, 1),
        IsActive = true,
        OpeningBalance = opening,
        OpeningBalanceCurrency = AccountingCurrency.IQD,
        BaseSalary = salary,
        SalaryCurrency = AccountingCurrency.IQD,
        HrShiftId = shiftId,
        BranchId = branchId,
        CreatedBy = "t",
        RowVersion = [1]
    };

    private static void SeedAttendance(AppDbContext db, int employeeId, HrShift shift, int branchId)
    {
        for (var d = 1; d <= 31; d++)
        {
            var date = new DateTime(2026, 3, d);
            if (HrShiftCalculator.IsWeeklyOff(shift, date))
                continue;
            db.HrAttendanceRecords.Add(new HrAttendanceRecord
            {
                EmployeeId = employeeId,
                Date = date,
                CheckIn = date.AddHours(8),
                CheckOut = date.AddHours(16),
                Status = HrAttendanceStatus.Present,
                Source = HrAttendanceSource.Manual,
                BranchId = branchId,
                CreatedBy = "t",
                RowVersion = [1]
            });
        }
    }

    public async Task<HrPayrollLineDto> GenerateAndGetLineAsync()
    {
        await Hr.GeneratePayrollAsync(2026, 3, null);
        return (await Hr.GetPayrollLinesAsync(2026, 3, false)).Single(l => l.EmployeeId == EmployeeId);
    }

    public async Task<(decimal Cash, decimal Advance)> SnapshotAsync()
    {
        await using var db = CreateDb();
        var cash = await db.CashBoxes.Where(c => c.Id == CashBoxId).Select(c => c.Balance).SingleAsync();
        var emp = await db.Employees.SingleAsync(e => e.Id == EmployeeId);
        var vouchers = await db.Vouchers.Where(v => v.EmployeeId == emp.Id).ToListAsync();
        var dual = EmployeeBalanceHelper.ComputeAdvanceBalances(
            emp.OpeningBalance, emp.OpeningBalanceCurrency,
            vouchers.Select(v => new EmployeeVoucherAmount(v.Currency, v.VoucherType, v.Amount, v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount)));
        return (cash, dual.Iqd);
    }

    public async Task<BalanceSheetResult> BalanceSheetAsync()
    {
        var factory = new HrContextFactory(_options, _branch, _userId);
        return await new ReportService(factory).GetBalanceSheetAsync(new DateTime(2026, 3, 31));
    }

    public async ValueTask DisposeAsync()
    {
        await using var db = CreateDb();
        await db.Database.EnsureDeletedAsync();
    }
}

internal sealed class HrContextFactory : IDbContextFactory<AppDbContext>
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly IBranchContext _branch;
    private readonly int _userId;
    public HrContextFactory(DbContextOptions<AppDbContext> options, IBranchContext branch, int userId)
    {
        _options = options;
        _branch = branch;
        _userId = userId;
    }

    public AppDbContext CreateDbContext() => new(_options, new HrFakeUser { UserId = _userId }, _branch);
}

internal static class HrSql
{
    public static string Connection(string dbName)
    {
        if (!dbName.EndsWith("_Test", StringComparison.OrdinalIgnoreCase)
            && !dbName.Contains("_LoadTest", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("اختبارات الموارد البشرية تستخدم قواعد *_Test فقط.");
        if (dbName.Contains("AlMuhasibDb", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("ممنوع لمس قاعدة AlMuhasibDb.");

        var env = Environment.GetEnvironmentVariable("ALMUHASIB_TEST_SQL");
        var builder = string.IsNullOrWhiteSpace(env)
            ? new SqlConnectionStringBuilder
            {
                DataSource = @"localhost\SQLEXPRESS",
                IntegratedSecurity = true,
                TrustServerCertificate = true,
                MultipleActiveResultSets = true
            }
            : new SqlConnectionStringBuilder(env);
        builder.InitialCatalog = dbName;
        if (string.Equals(builder.InitialCatalog, "AlMuhasibDb", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("ممنوع لمس قاعدة AlMuhasibDb.");
        return builder.ConnectionString;
    }
}

internal sealed class HrFakeUser : ICurrentUserService
{
    public string Username => "tester";
    public string FullName => "Tester";
    public int? UserId { get; init; } = 1;
    public UserRole Role => UserRole.Admin;
    public bool IsAdmin => true;
    public bool CanView(string screenName) => true;
    public bool CanAdd(string screenName) => true;
    public bool CanEdit(string screenName) => true;
    public bool CanDelete(string screenName) => true;
    public bool CanPrint(string screenName) => true;
    public bool CanExport(string screenName) => true;
    public bool CanEditPrice(string screenName) => true;
    public bool IsViewOnly(string screenName) => false;
}
