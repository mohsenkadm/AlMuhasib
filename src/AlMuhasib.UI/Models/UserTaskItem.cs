using AlMuhasib.Core.Enums;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AlMuhasib.UI.Models;

public partial class UserTaskItem : ObservableObject
{
    public int Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? Details { get; init; }
    public DateTime? StartDate { get; init; }
    public DateTime? DueDate { get; init; }
    public DateTime CreatedAt { get; init; }
    public string? AssignedByDisplayName { get; init; }
    public bool IsAssignedByOther { get; init; }
    public int PrimaryUserId { get; init; }
    public int AssignedByUserId { get; init; }
    public IReadOnlyList<int> AssigneeIds { get; init; } = [];
    public string AssigneesDisplay { get; init; } = string.Empty;
    public UserTaskPriority Priority { get; init; } = UserTaskPriority.Normal;
    public UserTaskRecurrence Recurrence { get; init; }
    public int ReminderLeadDays { get; init; } = 1;
    public UserTaskLinkKind LinkKind { get; init; }
    public int? LinkedEntityId { get; init; }
    public string? OperationReference { get; init; }
    public string? LinkLabel { get; init; }

    [ObservableProperty]
    private UserTaskStatus _status;

    [ObservableProperty]
    private int _progressPercent;

    [ObservableProperty]
    private bool _keepInWorkflowWhenLate;

    [ObservableProperty]
    private bool _justMoved;

    [ObservableProperty]
    private bool _justCompleted;

    public bool IsCompleted => Status == UserTaskStatus.Completed;
    public bool IsCancelled => Status == UserTaskStatus.Cancelled;

    public bool IsOverdue =>
        DueDate.HasValue
        && DueDate.Value.Date < DateTime.Today
        && Status is not UserTaskStatus.Completed and not UserTaskStatus.Cancelled;

    public string BoardColumn
    {
        get
        {
            if (Status == UserTaskStatus.Completed)
                return "Completed";
            if (Status == UserTaskStatus.Cancelled)
                return "Cancelled";
            if (IsOverdue && !KeepInWorkflowWhenLate)
                return "Overdue";
            if (Status == UserTaskStatus.InProgress)
                return "InProgress";
            return "Pending";
        }
    }

    public string StatusLabel => UserTaskText.Status(Status);
    public string PriorityLabel => UserTaskText.Priority(Priority);
    public string RecurrenceLabel => UserTaskText.Recurrence(Recurrence);
    public bool HasRecurrence => Recurrence != UserTaskRecurrence.None;
    public bool HasLink => !string.IsNullOrWhiteSpace(LinkLabel);

    public string StatusColor => Status switch
    {
        UserTaskStatus.InProgress => "#1565C0",
        UserTaskStatus.Completed => "#2E7D32",
        UserTaskStatus.Cancelled => "#546E7A",
        _ => "#F9A825"
    };

    public string StatusBackground => Status switch
    {
        UserTaskStatus.InProgress => "#E3F2FD",
        UserTaskStatus.Completed => "#E8F5E9",
        UserTaskStatus.Cancelled => "#ECEFF1",
        _ => "#FFF8E1"
    };

    public string PriorityColor => Priority switch
    {
        UserTaskPriority.Low => "#1565C0",
        UserTaskPriority.High => "#E65100",
        UserTaskPriority.Urgent => "#C62828",
        _ => "#546E7A"
    };

    public string PriorityBackground => Priority switch
    {
        UserTaskPriority.Low => "#E3F2FD",
        UserTaskPriority.High => "#FFF3E0",
        UserTaskPriority.Urgent => "#FFEBEE",
        _ => "#ECEFF1"
    };

    public string DueDateDisplay =>
        DueDate.HasValue ? DueDate.Value.ToString("yyyy/MM/dd") : "بدون تاريخ";

    public string ScheduleDisplay
    {
        get
        {
            var start = StartDate?.ToString("yyyy/MM/dd");
            var due = DueDate?.ToString("yyyy/MM/dd");
            if (start is null && due is null)
                return "بدون موعد";
            if (start is null)
                return $"حتى {due}";
            if (due is null)
                return $"من {start}";
            return $"{start} — {due}";
        }
    }

    public string ProgressText => $"{ProgressPercent}%";

    partial void OnStatusChanged(UserTaskStatus value) => NotifyVisuals();
    partial void OnKeepInWorkflowWhenLateChanged(bool value) => NotifyVisuals();
    partial void OnProgressPercentChanged(int value) => OnPropertyChanged(nameof(ProgressText));

    private void NotifyVisuals()
    {
        OnPropertyChanged(nameof(IsCompleted));
        OnPropertyChanged(nameof(IsCancelled));
        OnPropertyChanged(nameof(IsOverdue));
        OnPropertyChanged(nameof(BoardColumn));
        OnPropertyChanged(nameof(StatusLabel));
        OnPropertyChanged(nameof(StatusColor));
        OnPropertyChanged(nameof(StatusBackground));
    }
}
