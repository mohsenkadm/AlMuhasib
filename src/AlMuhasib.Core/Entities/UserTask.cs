using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core.Entities;

/// <summary>مهمة عمل مشتركة بين مستخدمي القاعدة المركزية.</summary>
public class UserTask : BaseEntity
{
    /// <summary>المستخدم الأساسي المُسندة إليه المهمة (أول مكلَّف — للتوافق مع الشاشات السابقة).</summary>
    public int UserId { get; set; }

    /// <summary>المستخدم الذي أسند المهمة.</summary>
    public int AssignedByUserId { get; set; }

    public string Title { get; set; } = string.Empty;
    public string? Details { get; set; }
    public UserTaskStatus Status { get; set; } = UserTaskStatus.Pending;
    public UserTaskPriority Priority { get; set; } = UserTaskPriority.Normal;
    public DateTime? StartDate { get; set; }
    public DateTime? DueDate { get; set; }

    /// <summary>نسبة الإنجاز 0–100. المكتملة تُثبَّت عند 100.</summary>
    public int ProgressPercent { get; set; }

    public UserTaskRecurrence Recurrence { get; set; } = UserTaskRecurrence.None;
    public int ReminderLeadDays { get; set; } = 1;
    public DateTime? NextReminderAt { get; set; }
    public DateTime? LastReminderAt { get; set; }
    public DateTime? DueSoonNotifiedAt { get; set; }
    public DateTime? OverdueNotifiedAt { get; set; }

    /// <summary>إن كانت المهمة متأخرة وأبقاها المستخدم في عمود سير العمل (جديدة / قيد التنفيذ).</summary>
    public bool KeepInWorkflowWhenLate { get; set; }

    /// <summary>مُنع تكرار إنشاء الدورة التالية بعد الإكمال.</summary>
    public bool RecurrenceSpawned { get; set; }

    public UserTaskLinkKind LinkKind { get; set; } = UserTaskLinkKind.None;
    public int? CustomerId { get; set; }
    public int? SupplierId { get; set; }
    public int? InvoiceId { get; set; }
    public string? OperationReference { get; set; }
    public string? LinkLabel { get; set; }

    public User User { get; set; } = null!;
    public User AssignedByUser { get; set; } = null!;
    public ICollection<UserTaskAssignee> Assignees { get; set; } = [];
    public ICollection<UserTaskActivity> Activities { get; set; } = [];
    public ICollection<UserTaskAttachment> Attachments { get; set; } = [];
    public ICollection<UserTaskNotice> Notices { get; set; } = [];
}
