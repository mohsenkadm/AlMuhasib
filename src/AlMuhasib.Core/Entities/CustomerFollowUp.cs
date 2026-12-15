using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core.Entities;

/// <summary>ملاحظة أو متابعة مرتبطة بزبون، مشتركة بين أجهزة القاعدة الواحدة.</summary>
public class CustomerFollowUp : BranchScopedEntity
{
    public int CustomerId { get; set; }
    public CustomerFollowUpKind Kind { get; set; } = CustomerFollowUpKind.GeneralNote;
    public CustomerFollowUpStatus Status { get; set; } = CustomerFollowUpStatus.Open;
    public CustomerFollowUpPriority Priority { get; set; } = CustomerFollowUpPriority.Normal;
    public string Body { get; set; } = string.Empty;

    /// <summary>موعد التذكير بتوقيت المحل المحلي.</summary>
    public DateTime? ReminderAt { get; set; }

    public int AssignedUserId { get; set; }
    public int CreatedByUserId { get; set; }
    public decimal? DueAmount { get; set; }
    public CustomerFollowUpDocumentKind DocumentKind { get; set; } = CustomerFollowUpDocumentKind.None;
    public string? DocumentReference { get; set; }
    public int? LinkedUserTaskId { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int? CompletedByUserId { get; set; }

    public Customer Customer { get; set; } = null!;
    public User AssignedUser { get; set; } = null!;
    public User CreatedByUser { get; set; } = null!;
    public User? CompletedByUser { get; set; }
    public UserTask? LinkedUserTask { get; set; }
}
