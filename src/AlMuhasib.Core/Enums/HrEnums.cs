namespace AlMuhasib.Core.Enums;

public enum HrLateDeductionMode
{
    PerMinute = 0,
    PerHour = 1,
    None = 2
}

public enum HrAbsenceDeductionMode
{
    FullDay = 0
}

public enum HrAttendanceSource
{
    Manual = 0,
    Bulk = 1,
    Import = 2
}

public enum HrAttendanceStatus
{
    Present = 0,
    Late = 1,
    Absent = 2,
    Leave = 3,
    WeeklyOff = 4,
    IncompletePunch = 5,
    HalfDay = 6,
    Unrecorded = 7
}

public enum HrLeaveType
{
    Paid = 0,
    Unpaid = 1,
    Sick = 2
}

public enum HrLeaveStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

public enum HrAdjustmentType
{
    Bonus = 0,
    Deduction = 1,
    ManualOvertimeHours = 2,
    ManualOvertimeAmount = 3
}

public enum HrPayrollRunStatus
{
    Draft = 0,
    Approved = 1,
    Closed = 2
}

public enum HrPayrollLineStatus
{
    Unpaid = 0,
    Partial = 1,
    Paid = 2
}
