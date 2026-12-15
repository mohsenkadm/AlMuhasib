using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core.Models.Tasks;

public sealed class UserTaskDraft
{
    public string Title { get; set; } = string.Empty;
    public string? Details { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? DueDate { get; set; }
    public UserTaskStatus Status { get; set; } = UserTaskStatus.Pending;
    public UserTaskPriority Priority { get; set; } = UserTaskPriority.Normal;
    public int ProgressPercent { get; set; }
    public UserTaskRecurrence Recurrence { get; set; } = UserTaskRecurrence.None;
    public int ReminderLeadDays { get; set; } = 1;
    public UserTaskLinkKind LinkKind { get; set; } = UserTaskLinkKind.None;
    public int? LinkedEntityId { get; set; }
    public string? OperationReference { get; set; }
    public List<int> AssigneeUserIds { get; set; } = [];
}

public sealed class TaskLinkOption
{
    public int Id { get; init; }
    public string Label { get; init; } = string.Empty;
}

public sealed class UserTaskTimelineEntry
{
    public int Id { get; init; }
    public UserTaskActivityKind Kind { get; init; }
    public string ActorName { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
}

public sealed class UserTaskAttachmentInfo
{
    public int Id { get; init; }
    public string FileName { get; init; } = string.Empty;
    public string ContentType { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed class UserTaskNoticeItem
{
    public int Id { get; init; }
    public int TaskId { get; init; }
    public UserTaskNoticeKind Kind { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public bool IsRead { get; init; }
    public DateTime CreatedAt { get; init; }
}
