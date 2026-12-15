using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core;

/// <summary>
/// تصنيف مواعيد المتابعة بوقت المحل المحلي.
/// الموعد يُخزَّن كساعة حائط بدون تحويل منطقة زمنية.
/// </summary>
public static class CustomerFollowUpSchedule
{
    public static bool IsActionable(CustomerFollowUpStatus status) =>
        status is CustomerFollowUpStatus.Open or CustomerFollowUpStatus.Postponed;

    public static CustomerFollowUpBucket Classify(
        CustomerFollowUpStatus status,
        DateTime? reminderAt,
        DateTime now)
    {
        if (status == CustomerFollowUpStatus.Completed)
            return CustomerFollowUpBucket.Completed;

        if (status == CustomerFollowUpStatus.Cancelled)
            return CustomerFollowUpBucket.Cancelled;

        if (!IsActionable(status) || reminderAt is null)
            return CustomerFollowUpBucket.NoReminder;

        var today = now.Date;
        if (reminderAt.Value < today)
            return CustomerFollowUpBucket.Overdue;

        if (reminderAt.Value.Date == today)
            return CustomerFollowUpBucket.DueToday;

        return CustomerFollowUpBucket.Upcoming;
    }

    /// <summary>حان وقت التنبيه: الموعد حلّ والمتابعة ما زالت مفتوحة.</summary>
    public static bool ShouldNotify(CustomerFollowUpStatus status, DateTime? reminderAt, DateTime now) =>
        IsActionable(status) && reminderAt is not null && reminderAt.Value <= now;

    public static bool IsOverdueDay(DateTime reminderAt, DateTime now) =>
        reminderAt.Date < now.Date;

    public static DateTime NormalizeLocal(DateTime value) =>
        new(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0, DateTimeKind.Unspecified);
}
