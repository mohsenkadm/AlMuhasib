using AlMuhasib.Core;
using AlMuhasib.Core.Enums;
using Xunit;

namespace AlMuhasib.Core.Tests;

public class CustomerFollowUpScheduleTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 15, 30, 0);

    [Fact]
    public void Yesterday_open_is_overdue()
    {
        var bucket = CustomerFollowUpSchedule.Classify(
            CustomerFollowUpStatus.Open,
            new DateTime(2026, 12, 5, 9, 0, 0),
            Now);

        Assert.Equal(CustomerFollowUpBucket.Overdue, bucket);
        Assert.True(CustomerFollowUpSchedule.ShouldNotify(CustomerFollowUpStatus.Open, new DateTime(2026, 12, 5, 9, 0, 0), Now));
    }

    [Fact]
    public void Later_today_stays_due_today_and_does_not_notify_yet()
    {
        var reminder = new DateTime(2026, 12, 6, 18, 0, 0);
        Assert.Equal(CustomerFollowUpBucket.DueToday, CustomerFollowUpSchedule.Classify(CustomerFollowUpStatus.Open, reminder, Now));
        Assert.False(CustomerFollowUpSchedule.ShouldNotify(CustomerFollowUpStatus.Open, reminder, Now));
    }

    [Fact]
    public void Earlier_today_is_due_today_and_ready_to_notify()
    {
        var reminder = new DateTime(2026, 12, 6, 9, 0, 0);
        Assert.Equal(CustomerFollowUpBucket.DueToday, CustomerFollowUpSchedule.Classify(CustomerFollowUpStatus.Postponed, reminder, Now));
        Assert.True(CustomerFollowUpSchedule.ShouldNotify(CustomerFollowUpStatus.Postponed, reminder, Now));
        Assert.False(CustomerFollowUpSchedule.IsOverdueDay(reminder, Now));
    }

    [Fact]
    public void Future_day_is_upcoming()
    {
        var reminder = new DateTime(2026, 12, 10, 9, 0, 0);
        Assert.Equal(CustomerFollowUpBucket.Upcoming, CustomerFollowUpSchedule.Classify(CustomerFollowUpStatus.Open, reminder, Now));
        Assert.False(CustomerFollowUpSchedule.ShouldNotify(CustomerFollowUpStatus.Open, reminder, Now));
    }

    [Fact]
    public void Completed_and_cancelled_ignore_the_reminder()
    {
        var reminder = new DateTime(2026, 12, 1, 9, 0, 0);
        Assert.Equal(CustomerFollowUpBucket.Completed, CustomerFollowUpSchedule.Classify(CustomerFollowUpStatus.Completed, reminder, Now));
        Assert.Equal(CustomerFollowUpBucket.Cancelled, CustomerFollowUpSchedule.Classify(CustomerFollowUpStatus.Cancelled, reminder, Now));
        Assert.False(CustomerFollowUpSchedule.ShouldNotify(CustomerFollowUpStatus.Completed, reminder, Now));
    }

    [Fact]
    public void Open_without_reminder_is_a_note()
    {
        Assert.Equal(CustomerFollowUpBucket.NoReminder, CustomerFollowUpSchedule.Classify(CustomerFollowUpStatus.Open, null, Now));
        Assert.False(CustomerFollowUpSchedule.ShouldNotify(CustomerFollowUpStatus.Open, null, Now));
    }

    [Fact]
    public void Normalize_keeps_local_wall_clock_minutes()
    {
        var value = new DateTime(2026, 12, 6, 14, 7, 45, DateTimeKind.Local);
        var normalized = CustomerFollowUpSchedule.NormalizeLocal(value);
        Assert.Equal(new DateTime(2026, 12, 6, 14, 7, 0), normalized);
        Assert.Equal(DateTimeKind.Unspecified, normalized.Kind);
    }
}
