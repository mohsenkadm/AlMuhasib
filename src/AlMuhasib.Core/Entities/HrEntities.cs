using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core.Entities;

public class HrShift : BranchScopedEntity
{
    public string Name { get; set; } = string.Empty;
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public bool CrossesMidnight { get; set; }
    public int GraceMinutes { get; set; }
    public int BreakMinutes { get; set; }
    /// <summary>قناع أيام الأسبوع: البت = 1 &lt;&lt; (int)DayOfWeek.</summary>
    public int WeeklyOffDays { get; set; }
    public decimal OvertimeMultiplier { get; set; } = 1.5m;
    public HrLateDeductionMode LateDeductionMode { get; set; } = HrLateDeductionMode.PerMinute;
    public HrAbsenceDeductionMode AbsenceDeductionMode { get; set; } = HrAbsenceDeductionMode.FullDay;
    public bool CountOvertime { get; set; } = true;
    public bool IsActive { get; set; } = true;
}

public class HrAttendanceRecord : BranchScopedEntity
{
    public int EmployeeId { get; set; }
    public DateTime Date { get; set; }
    public DateTime? CheckIn { get; set; }
    public DateTime? CheckOut { get; set; }
    public HrAttendanceSource Source { get; set; } = HrAttendanceSource.Manual;
    public int LateMinutes { get; set; }
    public int EarlyLeaveMinutes { get; set; }
    public int OvertimeMinutes { get; set; }
    public HrAttendanceStatus Status { get; set; } = HrAttendanceStatus.Present;
    public string? Notes { get; set; }

    public Employee Employee { get; set; } = null!;
}

public class HrLeave : BranchScopedEntity
{
    public int EmployeeId { get; set; }
    public DateTime FromDate { get; set; }
    public DateTime ToDate { get; set; }
    public HrLeaveType Type { get; set; } = HrLeaveType.Paid;
    public HrLeaveStatus Status { get; set; } = HrLeaveStatus.Pending;
    public string? Reason { get; set; }
    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }

    public Employee Employee { get; set; } = null!;
}

public class HrAdjustment : BranchScopedEntity
{
    public int EmployeeId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public HrAdjustmentType Type { get; set; }
    public decimal? Amount { get; set; }
    public decimal? Hours { get; set; }
    public string? Notes { get; set; }

    public Employee Employee { get; set; } = null!;
}

/// <summary>خطة قسط سلفة شهرية — لا تكتب سندات ولا تغيّر أرصدة.</summary>
public class HrAdvanceSchedule : BranchScopedEntity
{
    public int EmployeeId { get; set; }
    public AccountingCurrency Currency { get; set; } = AccountingCurrency.IQD;
    public decimal MonthlyInstallment { get; set; }
    public int StartYear { get; set; }
    public int StartMonth { get; set; }
    public int? SourceVoucherId { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }

    public Employee Employee { get; set; } = null!;
}

public class HrPayrollRun : BranchScopedEntity
{
    public int Year { get; set; }
    public int Month { get; set; }
    public HrPayrollRunStatus Status { get; set; } = HrPayrollRunStatus.Draft;
    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ApprovedAt { get; set; }
    public string? ApprovedBy { get; set; }

    public ICollection<HrPayrollLine> Lines { get; set; } = [];
}

public class HrPayrollLine : BranchScopedEntity
{
    public int PayrollRunId { get; set; }
    public int EmployeeId { get; set; }
    public AccountingCurrency Currency { get; set; } = AccountingCurrency.IQD;
    public decimal BaseSalary { get; set; }
    public int WorkingDays { get; set; }
    public decimal DailyRate { get; set; }
    public decimal HourlyRate { get; set; }
    public decimal OvertimeHours { get; set; }
    public decimal OvertimeAmount { get; set; }
    public decimal BonusAmount { get; set; }
    public int LateMinutes { get; set; }
    public decimal LateDeduction { get; set; }
    public decimal AbsenceDays { get; set; }
    public decimal AbsenceDeduction { get; set; }
    public decimal UnpaidLeaveDays { get; set; }
    public decimal UnpaidLeaveDeduction { get; set; }
    public decimal ManualDeduction { get; set; }
    public decimal AdvanceInstallment { get; set; }
    public decimal GrossEarnings { get; set; }
    public decimal NetSalary { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal AdvanceSettled { get; set; }
    public HrPayrollLineStatus Status { get; set; } = HrPayrollLineStatus.Unpaid;
    public bool IsManuallyEdited { get; set; }
    public string? Notes { get; set; }

    public HrPayrollRun PayrollRun { get; set; } = null!;
    public Employee Employee { get; set; } = null!;
    public ICollection<HrPayrollPayment> Payments { get; set; } = [];
}

public class HrPayrollPayment : BranchScopedEntity
{
    public int PayrollLineId { get; set; }
    public decimal Amount { get; set; }
    public DateTime Date { get; set; }
    public int CashBoxId { get; set; }
    public AccountingCurrency Currency { get; set; } = AccountingCurrency.IQD;
    public int ExpenseId { get; set; }
    public int? AdvanceReceiptVoucherId { get; set; }
    public decimal AdvanceSettledAmount { get; set; }
    public bool IsReversed { get; set; }

    public HrPayrollLine PayrollLine { get; set; } = null!;
    public Expense Expense { get; set; } = null!;
    public Voucher? AdvanceReceiptVoucher { get; set; }
    public CashBox CashBox { get; set; } = null!;
}
