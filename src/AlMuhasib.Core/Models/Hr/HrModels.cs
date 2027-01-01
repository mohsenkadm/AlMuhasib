using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;

namespace AlMuhasib.Core.Models.Hr;

public sealed class HrPayrollWarning
{
    public int EmployeeId { get; init; }
    public string EmployeeName { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}

public sealed class HrPayrollGenerateResult
{
    public int PayrollRunId { get; init; }
    public int Year { get; init; }
    public int Month { get; init; }
    public IReadOnlyList<HrPayrollWarning> Warnings { get; init; } = [];
    public IReadOnlyList<string> Notes { get; init; } = [];
}

public sealed class HrPayrollLineDto
{
    public int Id { get; init; }
    public int EmployeeId { get; init; }
    public string EmployeeName { get; init; } = string.Empty;
    public string DeductionSummary { get; init; } = string.Empty;
    public AccountingCurrency Currency { get; init; }
    public decimal BaseSalary { get; init; }
    public decimal OvertimeAmount { get; init; }
    public decimal BonusAmount { get; init; }
    public decimal LateDeduction { get; init; }
    public decimal AbsenceDeduction { get; init; }
    public decimal UnpaidLeaveDeduction { get; init; }
    public decimal ManualDeduction { get; init; }
    public decimal AdvanceInstallment { get; init; }
    public decimal NetSalary { get; init; }
    public decimal PaidAmount { get; init; }
    public decimal Remaining { get; init; }
    public decimal AdvanceSettled { get; init; }
    public HrPayrollLineStatus Status { get; init; }
    public string StatusLabel { get; init; } = string.Empty;
    public bool IsManuallyEdited { get; init; }
    public string? Notes { get; init; }
}

public sealed class HrPayrollKpis
{
    public decimal TotalNet { get; init; }
    public decimal TotalPaid { get; init; }
    public decimal TotalRemaining { get; init; }
    public int UnpaidEmployeeCount { get; init; }
}

public sealed class HrPayRequest
{
    public int PayrollLineId { get; init; }
    public int CashBoxId { get; init; }
    public DateTime Date { get; init; }
    public decimal Amount { get; init; }
    public bool SettleAdvanceOnly { get; init; }
}

public sealed class HrAttendanceDayRow
{
    public DateTime Date { get; set; }
    public int EmployeeId { get; init; }
    public string EmployeeName { get; init; } = string.Empty;
    public int? RecordId { get; set; }
    public DateTime? CheckIn { get; set; }
    public DateTime? CheckOut { get; set; }
    public HrAttendanceStatus Status { get; set; }
    public string StatusLabel { get; set; } = string.Empty;
    public int LateMinutes { get; set; }
    public int EarlyLeaveMinutes { get; set; }
    public int OvertimeMinutes { get; set; }
    public string? Notes { get; set; }
    public bool IsSelected { get; set; }
    public bool IsTouched { get; set; } = true;
    public bool ClearRequested { get; set; }
    public bool UseExplicitStatus { get; set; }
    public bool IsRecorded => RecordId.HasValue;

    public int? ShiftId { get; init; }
    public string ShiftName { get; init; } = "غير معيّن";
    public string ScheduledStart { get; init; } = "—";
    public string ScheduledEnd { get; init; } = "—";
    public TimeSpan ShiftStart { get; init; }
    public TimeSpan ShiftEnd { get; init; }
    public bool CrossesMidnight { get; init; }
    public int GraceMinutes { get; init; }
    public bool CountOvertime { get; init; }
    public int WeeklyOffDays { get; init; }
    public bool HasShift => ShiftId.HasValue;

    public HrShift? ToShiftSnapshot() =>
        ShiftId is not int id
            ? null
            : new HrShift
            {
                Id = id,
                Name = ShiftName,
                StartTime = ShiftStart,
                EndTime = ShiftEnd,
                CrossesMidnight = CrossesMidnight,
                GraceMinutes = GraceMinutes,
                CountOvertime = CountOvertime,
                WeeklyOffDays = WeeklyOffDays
            };
}

public sealed class HrImportPunchRow
{
    public int LineNumber { get; init; }
    public string RawIdentity { get; init; } = string.Empty;
    public DateTime? Date { get; init; }
    public DateTime? Time { get; init; }
    public int? EmployeeId { get; set; }
    public string? EmployeeName { get; set; }
    public string? Error { get; set; }
    public bool IsValid => string.IsNullOrWhiteSpace(Error) && EmployeeId.HasValue && Date.HasValue && Time.HasValue;
}

public sealed class HrImportDayPreviewRow
{
    public int EmployeeId { get; set; }
    public string EmployeeName { get; set; } = string.Empty;
    public DateTime Date { get; set; }
    public DateTime? CheckIn { get; set; }
    public DateTime? CheckOut { get; set; }
    public int PunchCount { get; set; }
    public string? Error { get; set; }
    public bool IsValid => string.IsNullOrWhiteSpace(Error) && EmployeeId > 0 && CheckIn.HasValue;
}

public sealed class HrAdvanceOverviewRow
{
    public int EmployeeId { get; init; }
    public string EmployeeName { get; init; } = string.Empty;
    public AccountingCurrency Currency { get; init; }
    public decimal AdvanceBalance { get; init; }
    public decimal? MonthlyInstallment { get; init; }
    public int? ScheduleId { get; init; }
    public int? StartYear { get; init; }
    public int? StartMonth { get; init; }
    public bool ScheduleActive { get; init; }
    public int RemainingInstallments { get; init; }
    public DateTime? ExpectedEndDate { get; init; }
}

public sealed class HrAttendanceSummaryRow
{
    public int EmployeeId { get; init; }
    public string EmployeeName { get; init; } = string.Empty;
    public int PresentDays { get; init; }
    public int LateCount { get; init; }
    public int LateMinutes { get; init; }
    public int AbsenceDays { get; init; }
    public int LeaveDays { get; init; }
    public decimal OvertimeHours { get; init; }
}

public sealed class HrPayrollReportRow
{
    public int EmployeeId { get; init; }
    public string EmployeeName { get; init; } = string.Empty;
    public decimal NetSalary { get; init; }
    public decimal PaidAmount { get; init; }
    public decimal Remaining { get; init; }
    public HrPayrollLineStatus Status { get; init; }
    public string StatusLabel { get; init; } = string.Empty;
}

public sealed class HrAdvanceReportRow
{
    public string EmployeeName { get; init; } = string.Empty;
    public decimal RemainingAdvance { get; init; }
    public decimal MonthlyInstallment { get; init; }
    public AccountingCurrency Currency { get; init; }
}
