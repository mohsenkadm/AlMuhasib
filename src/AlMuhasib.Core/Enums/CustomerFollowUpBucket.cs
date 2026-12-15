namespace AlMuhasib.Core.Enums;

/// <summary>تصنيف موعد المتابعة للعرض والتصفية.</summary>
public enum CustomerFollowUpBucket
{
    Overdue,
    DueToday,
    Upcoming,
    Completed,
    NoReminder,
    Cancelled
}
