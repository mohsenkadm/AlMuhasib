using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core.Helpers;

public sealed class HrPayrollDayDetail
{
    public DateTime Date { get; init; }
    public HrAttendanceStatus Status { get; init; }
    public int LateMinutes { get; init; }
    public int EarlyLeaveMinutes { get; init; }
    public int OvertimeMinutes { get; init; }
    public string StatusLabel { get; init; } = string.Empty;
}

public sealed class HrPayrollComputation
{
    public int WorkingDays { get; init; }
    public decimal DailyRate { get; init; }
    public decimal HourlyRate { get; init; }
    public decimal OvertimeHours { get; init; }
    public decimal OvertimeAmount { get; init; }
    public decimal BonusAmount { get; init; }
    public int LateMinutes { get; init; }
    public decimal LateDeduction { get; init; }
    public decimal AbsenceDays { get; init; }
    public decimal AbsenceDeduction { get; init; }
    public decimal UnpaidLeaveDays { get; init; }
    public decimal UnpaidLeaveDeduction { get; init; }
    public decimal ManualDeduction { get; init; }
    public decimal AdvanceInstallment { get; init; }
    public decimal GrossEarnings { get; init; }
    public decimal NetSalary { get; init; }
    public bool NetClampedToZero { get; init; }
    public IReadOnlyList<HrPayrollDayDetail> Days { get; init; } = [];
}

public static class HrPayrollCalculator
{
    public static AccountingCurrency ResolveSalaryCurrency(AccountingCurrency? currency) =>
        currency ?? AccountingCurrency.IQD;

    public static int CountWorkingDays(
        HrShift shift,
        int year,
        int month,
        DateTime hireDate,
        DateTime? employmentEndDate)
    {
        var daysInMonth = DateTime.DaysInMonth(year, month);
        var count = 0;
        for (var d = 1; d <= daysInMonth; d++)
        {
            var date = new DateTime(year, month, d);
            if (date < hireDate.Date)
                continue;
            if (employmentEndDate is { } end && date > end.Date)
                continue;
            if (HrShiftCalculator.IsWeeklyOff(shift, date))
                continue;
            count++;
        }

        return count;
    }

    public static HrPayrollComputation Compute(
        Employee employee,
        HrShift shift,
        int year,
        int month,
        IReadOnlyList<HrAttendanceRecord> attendance,
        IReadOnlyList<HrLeave> leaves,
        IReadOnlyList<HrAdjustment> adjustments,
        decimal scheduledInstallment,
        decimal currentAdvanceBalance)
    {
        var currency = ResolveSalaryCurrency(employee.SalaryCurrency);
        var baseSalary = employee.BaseSalary ?? 0m;
        var workingDays = CountWorkingDays(shift, year, month, employee.HireDate, employee.EmploymentEndDate);
        var dailyRate = workingDays > 0
            ? AccountingCurrencyHelper.NormalizeAmount(baseSalary / workingDays, currency)
            : 0m;
        var netHours = HrShiftCalculator.NetShiftHours(shift);
        var hourlyRate = netHours > 0
            ? AccountingCurrencyHelper.NormalizeAmount(dailyRate / netHours, currency)
            : 0m;
        var minuteRate = hourlyRate / 60m;

        var approvedLeaves = leaves
            .Where(l => l.Status == HrLeaveStatus.Approved)
            .ToList();

        var daysInMonth = DateTime.DaysInMonth(year, month);
        var dayDetails = new List<HrPayrollDayDetail>(daysInMonth);
        var lateMinutes = 0;
        var overtimeMinutes = 0;
        decimal absenceDays = 0;
        decimal unpaidLeaveDays = 0;

        var attendanceByDate = attendance
            .GroupBy(a => a.Date.Date)
            .ToDictionary(g => g.Key, g => g.First());

        for (var d = 1; d <= daysInMonth; d++)
        {
            var date = new DateTime(year, month, d);
            if (date < employee.HireDate.Date)
                continue;
            if (employee.EmploymentEndDate is { } end && date > end.Date)
                continue;

            var leave = approvedLeaves.FirstOrDefault(l => date >= l.FromDate.Date && date <= l.ToDate.Date);
            attendanceByDate.TryGetValue(date, out var punch);

            HrAttendanceStatus status;
            var dayLate = 0;
            var dayEarly = 0;
            var dayOt = 0;

            if (HrShiftCalculator.IsWeeklyOff(shift, date))
            {
                status = HrAttendanceStatus.WeeklyOff;
            }
            else if (leave is not null)
            {
                status = HrAttendanceStatus.Leave;
                if (leave.Type == HrLeaveType.Unpaid)
                    unpaidLeaveDays++;
            }
            else if (punch is not null && punch.Status is HrAttendanceStatus.HalfDay)
            {
                status = HrAttendanceStatus.HalfDay;
                dayLate = punch.LateMinutes;
                dayEarly = punch.EarlyLeaveMinutes;
                dayOt = punch.OvertimeMinutes;
                lateMinutes += dayLate;
                overtimeMinutes += dayOt;
                absenceDays += 0.5m;
            }
            else if (punch is not null && punch.Status is not HrAttendanceStatus.Absent and not HrAttendanceStatus.Unrecorded)
            {
                status = punch.Status;
                dayLate = punch.LateMinutes;
                dayEarly = punch.EarlyLeaveMinutes;
                dayOt = punch.OvertimeMinutes;
                lateMinutes += dayLate;
                overtimeMinutes += dayOt;
            }
            else
            {
                status = HrAttendanceStatus.Absent;
                absenceDays++;
            }

            dayDetails.Add(new HrPayrollDayDetail
            {
                Date = date,
                Status = status,
                LateMinutes = dayLate,
                EarlyLeaveMinutes = dayEarly,
                OvertimeMinutes = dayOt,
                StatusLabel = StatusLabel(status)
            });
        }

        var attendanceOtHours = overtimeMinutes / 60m;
        var manualOtHours = adjustments
            .Where(a => a.Type == HrAdjustmentType.ManualOvertimeHours)
            .Sum(a => a.Hours ?? 0m);
        var overtimeHours = attendanceOtHours + manualOtHours;
        var overtimeFromHours = overtimeHours * hourlyRate * (shift.OvertimeMultiplier <= 0 ? 1.5m : shift.OvertimeMultiplier);
        var manualOtAmount = adjustments
            .Where(a => a.Type == HrAdjustmentType.ManualOvertimeAmount)
            .Sum(a => a.Amount ?? 0m);
        var overtimeAmount = AccountingCurrencyHelper.NormalizeAmount(overtimeFromHours + manualOtAmount, currency);

        var bonus = AccountingCurrencyHelper.NormalizeAmount(
            adjustments.Where(a => a.Type == HrAdjustmentType.Bonus).Sum(a => a.Amount ?? 0m),
            currency);
        var manualDeduction = AccountingCurrencyHelper.NormalizeAmount(
            adjustments.Where(a => a.Type == HrAdjustmentType.Deduction).Sum(a => a.Amount ?? 0m),
            currency);

        decimal lateDeduction = 0m;
        if (shift.LateDeductionMode == HrLateDeductionMode.PerMinute)
            lateDeduction = lateMinutes * minuteRate;
        else if (shift.LateDeductionMode == HrLateDeductionMode.PerHour)
            lateDeduction = (decimal)Math.Ceiling(lateMinutes / 60d) * hourlyRate;
        lateDeduction = AccountingCurrencyHelper.NormalizeAmount(lateDeduction, currency);

        var absenceDeduction = AccountingCurrencyHelper.NormalizeAmount(absenceDays * dailyRate, currency);
        var unpaidLeaveDeduction = AccountingCurrencyHelper.NormalizeAmount(unpaidLeaveDays * dailyRate, currency);

        var installment = 0m;
        if (scheduledInstallment > 0 && currentAdvanceBalance > 0)
            installment = Math.Min(scheduledInstallment, currentAdvanceBalance);
        installment = AccountingCurrencyHelper.NormalizeAmount(installment, currency);

        var gross = AccountingCurrencyHelper.NormalizeAmount(baseSalary + overtimeAmount + bonus, currency);
        var net = gross - lateDeduction - absenceDeduction - unpaidLeaveDeduction - manualDeduction - installment;
        net = AccountingCurrencyHelper.NormalizeAmount(net, currency);
        var clamped = false;
        if (net < 0)
        {
            net = 0;
            clamped = true;
        }

        return new HrPayrollComputation
        {
            WorkingDays = workingDays,
            DailyRate = dailyRate,
            HourlyRate = hourlyRate,
            OvertimeHours = overtimeHours,
            OvertimeAmount = overtimeAmount,
            BonusAmount = bonus,
            LateMinutes = lateMinutes,
            LateDeduction = lateDeduction,
            AbsenceDays = absenceDays,
            AbsenceDeduction = absenceDeduction,
            UnpaidLeaveDays = unpaidLeaveDays,
            UnpaidLeaveDeduction = unpaidLeaveDeduction,
            ManualDeduction = manualDeduction,
            AdvanceInstallment = installment,
            GrossEarnings = gross,
            NetSalary = net,
            NetClampedToZero = clamped,
            Days = dayDetails
        };
    }

    public static string StatusLabel(HrAttendanceStatus status) => status switch
    {
        HrAttendanceStatus.Present => "حاضر",
        HrAttendanceStatus.Late => "متأخر",
        HrAttendanceStatus.Absent => "غائب",
        HrAttendanceStatus.Leave => "إجازة",
        HrAttendanceStatus.WeeklyOff => "عطلة",
        HrAttendanceStatus.IncompletePunch => "ناقص بصمة",
        HrAttendanceStatus.HalfDay => "نصف يوم",
        HrAttendanceStatus.Unrecorded => "غير مسجل",
        _ => status.ToString()
    };

    public static string LeaveTypeLabel(HrLeaveType type) => type switch
    {
        HrLeaveType.Paid => "مدفوعة",
        HrLeaveType.Unpaid => "بدون راتب",
        HrLeaveType.Sick => "مرضية",
        _ => type.ToString()
    };

    public static string LeaveStatusLabel(HrLeaveStatus status) => status switch
    {
        HrLeaveStatus.Pending => "معلّقة",
        HrLeaveStatus.Approved => "مقبولة",
        HrLeaveStatus.Rejected => "مرفوضة",
        _ => status.ToString()
    };

    public static string AdjustmentTypeLabel(HrAdjustmentType type) => type switch
    {
        HrAdjustmentType.Bonus => "مكافأة",
        HrAdjustmentType.Deduction => "خصم",
        HrAdjustmentType.ManualOvertimeHours => "إضافي ساعات",
        HrAdjustmentType.ManualOvertimeAmount => "إضافي مبلغ",
        _ => type.ToString()
    };

    public static string LateModeLabel(HrLateDeductionMode mode) => mode switch
    {
        HrLateDeductionMode.PerMinute => "خصم بالدقيقة",
        HrLateDeductionMode.PerHour => "خصم بالساعة",
        HrLateDeductionMode.None => "بدون خصم تأخير",
        _ => mode.ToString()
    };

    public static string LineStatusLabel(HrPayrollLineStatus status) => status switch
    {
        HrPayrollLineStatus.Unpaid => "غير مسدد",
        HrPayrollLineStatus.Partial => "مسدد جزئياً",
        HrPayrollLineStatus.Paid => "مسدد بالكامل",
        _ => status.ToString()
    };

    public static HrPayrollLineStatus ResolveLineStatus(decimal netSalary, decimal paidAmount, decimal advanceInstallment, decimal advanceSettled)
    {
        var remaining = Math.Max(0m, netSalary - paidAmount);
        var advanceLeft = Math.Max(0m, advanceInstallment - advanceSettled);
        if (remaining <= 0 && advanceLeft <= 0)
            return HrPayrollLineStatus.Paid;
        if (paidAmount <= 0 && advanceSettled <= 0)
            return HrPayrollLineStatus.Unpaid;
        return HrPayrollLineStatus.Partial;
    }
}
