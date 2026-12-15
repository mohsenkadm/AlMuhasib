namespace AlMuhasib.Core.Enums;

public enum UserTaskPriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Urgent = 3
}

public enum UserTaskRecurrence
{
    None = 0,
    Daily = 1,
    Weekly = 2,
    Monthly = 3
}

public enum UserTaskLinkKind
{
    None = 0,
    Customer = 1,
    Supplier = 2,
    Invoice = 3,
    Operation = 4
}

public enum UserTaskActivityKind
{
    Created,
    Updated,
    StatusChanged,
    Comment,
    AttachmentAdded,
    AttachmentRemoved,
    ProgressChanged,
    Assigned
}

public enum UserTaskNoticeKind
{
    Assigned,
    DueSoon,
    Overdue,
    Completed,
    Reminder
}

public static class UserTaskText
{
    public static string Status(UserTaskStatus status) => status switch
    {
        UserTaskStatus.InProgress => "قيد التنفيذ",
        UserTaskStatus.Completed => "مكتملة",
        UserTaskStatus.Cancelled => "ملغاة",
        _ => "جديدة"
    };

    public static string Priority(UserTaskPriority priority) => priority switch
    {
        UserTaskPriority.Low => "منخفضة",
        UserTaskPriority.High => "عالية",
        UserTaskPriority.Urgent => "عاجلة",
        _ => "عادية"
    };

    public static string Recurrence(UserTaskRecurrence recurrence) => recurrence switch
    {
        UserTaskRecurrence.Daily => "يومي",
        UserTaskRecurrence.Weekly => "أسبوعي",
        UserTaskRecurrence.Monthly => "شهري",
        _ => "بدون تكرار"
    };

    public static string LinkKind(UserTaskLinkKind kind) => kind switch
    {
        UserTaskLinkKind.Customer => "زبون",
        UserTaskLinkKind.Supplier => "مورد",
        UserTaskLinkKind.Invoice => "فاتورة",
        UserTaskLinkKind.Operation => "عملية",
        _ => "بدون ربط"
    };
}
