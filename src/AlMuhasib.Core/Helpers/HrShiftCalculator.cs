using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core.Helpers;

public readonly record struct HrPunchResult(
    int LateMinutes,
    int EarlyLeaveMinutes,
    int OvertimeMinutes,
    HrAttendanceStatus Status);

/// <summary>حساب التأخير والانصراف المبكر والإضافي حسب الشيفت.</summary>
public static class HrShiftCalculator
{
    public static bool IsWeeklyOff(HrShift shift, DateTime date) =>
        (shift.WeeklyOffDays & (1 << (int)date.DayOfWeek)) != 0;

    public static decimal NetShiftHours(HrShift shift)
    {
        var span = ShiftDuration(shift);
        var net = span.TotalHours - (shift.BreakMinutes / 60d);
        return (decimal)Math.Max(0.25d, net);
    }

    public static TimeSpan ShiftDuration(HrShift shift)
    {
        if (shift.CrossesMidnight || shift.EndTime <= shift.StartTime)
            return TimeSpan.FromDays(1) - shift.StartTime + shift.EndTime;
        return shift.EndTime - shift.StartTime;
    }

    public static DateTime ShiftStartOn(HrShift shift, DateTime date) =>
        date.Date + shift.StartTime;

    public static DateTime ShiftEndOn(HrShift shift, DateTime date)
    {
        var end = date.Date + shift.EndTime;
        if (shift.CrossesMidnight || shift.EndTime <= shift.StartTime)
            end = end.AddDays(1);
        return end;
    }

    public static HrPunchResult EvaluatePunch(HrShift shift, DateTime date, DateTime? checkIn, DateTime? checkOut)
    {
        if (checkIn is null && checkOut is null)
            return new HrPunchResult(0, 0, 0, HrAttendanceStatus.Absent);

        if (checkIn is null || checkOut is null)
            return new HrPunchResult(0, 0, 0, HrAttendanceStatus.IncompletePunch);

        var start = ShiftStartOn(shift, date);
        var end = ShiftEndOn(shift, date);
        var graceEnd = start.AddMinutes(Math.Max(0, shift.GraceMinutes));

        var late = checkIn.Value > graceEnd
            ? (int)Math.Floor((checkIn.Value - start).TotalMinutes) - shift.GraceMinutes
            : 0;
        late = Math.Max(0, late);

        var early = checkOut.Value < end
            ? (int)Math.Floor((end - checkOut.Value).TotalMinutes)
            : 0;
        early = Math.Max(0, early);

        var overtime = 0;
        if (shift.CountOvertime && checkOut.Value > end)
            overtime = Math.Max(0, (int)Math.Floor((checkOut.Value - end).TotalMinutes));

        var status = late > 0 ? HrAttendanceStatus.Late : HrAttendanceStatus.Present;
        return new HrPunchResult(late, early, overtime, status);
    }

    /// <summary>
    /// يحدد حالة يوم بلا سجل حضور: عطلة أسبوعية، إجازة موافقة، أو غياب.
    /// الإجازة المرفوضة أو المنتظرة لا تلغي الغياب.
    /// </summary>
    public static HrAttendanceStatus ResolveDayWithoutPunch(
        HrShift shift,
        DateTime date,
        HrLeave? approvedLeave)
    {
        if (IsWeeklyOff(shift, date))
            return HrAttendanceStatus.WeeklyOff;

        if (approvedLeave is { Status: HrLeaveStatus.Approved }
            && date.Date >= approvedLeave.FromDate.Date
            && date.Date <= approvedLeave.ToDate.Date)
            return HrAttendanceStatus.Leave;

        return HrAttendanceStatus.Absent;
    }
}
