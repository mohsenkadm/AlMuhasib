using AlMuhasib.Core.Enums;
using AlMuhasib.Core;

namespace AlMuhasib.Core.Models;

public sealed class CustomerFollowUpWriteModel
{
    public int CustomerId { get; init; }
    public CustomerFollowUpKind Kind { get; init; }
    public CustomerFollowUpPriority Priority { get; init; }
    public string Body { get; init; } = string.Empty;
    public DateTime? ReminderAt { get; init; }
    public int AssignedUserId { get; init; }
    public decimal? DueAmount { get; init; }
}

public sealed class CustomerFollowUpQuery
{
    public int? CustomerId { get; init; }
    public string? CustomerSearch { get; init; }
    public int? AssignedUserId { get; init; }
    public CustomerFollowUpStatus? Status { get; init; }
    public CustomerFollowUpKind? Kind { get; init; }
    public CustomerFollowUpBucket? Bucket { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
}

public sealed class CustomerFollowUpSummary
{
    public int DueToday { get; init; }
    public int Overdue { get; init; }
    public int Upcoming { get; init; }
    public int Completed { get; init; }
    public int WithoutReminder { get; init; }
}

public sealed class CustomerFollowUpReminder
{
    public int Id { get; init; }
    public string CustomerName { get; init; } = string.Empty;
    public string Body { get; init; } = string.Empty;
    public DateTime ReminderAt { get; init; }
    public bool IsOverdueDay { get; init; }
    public int AssignedUserId { get; init; }
    public int CreatedByUserId { get; init; }
    public CustomerFollowUpKind Kind { get; init; }
}

public sealed class CustomerFollowUpListItem
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string? CustomerPhone { get; set; }
    public CustomerFollowUpKind Kind { get; set; }
    public CustomerFollowUpStatus Status { get; set; }
    public CustomerFollowUpPriority Priority { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTime? ReminderAt { get; set; }
    public int AssignedUserId { get; set; }
    public string AssignedUserName { get; set; } = string.Empty;
    public int CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = string.Empty;
    public string? UpdatedBy { get; set; }
    public decimal? DueAmount { get; set; }
    public CustomerFollowUpDocumentKind DocumentKind { get; set; }
    public string? DocumentReference { get; set; }
    public int? LinkedUserTaskId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public CustomerFollowUpBucket Bucket { get; set; }
    public bool IsHighlighted { get; set; }

    public string KindLabel => CustomerFollowUpText.Kind(Kind);
    public string StatusLabel => CustomerFollowUpText.Status(Status);
    public string PriorityLabel => CustomerFollowUpText.Priority(Priority);
    public string TimingLabel => CustomerFollowUpText.Timing(Bucket);
    public string StatusTone => CustomerFollowUpText.StatusTone(Status, Bucket);
    public string PriorityTone => CustomerFollowUpText.PriorityTone(Priority);
    public string ReminderText => ReminderAt?.ToString("yyyy/MM/dd HH:mm") ?? "بدون موعد";
    public string CreatedText =>
        DateTime.SpecifyKind(CreatedAt, DateTimeKind.Utc).ToLocalTime().ToString("yyyy/MM/dd HH:mm");
    public string? AmountText => DueAmount is > 0 ? $"{DueAmount:N0} د.ع" : null;
    public bool HasAmount => AmountText is not null;
    public string? DocumentSummary => DocumentKind switch
    {
        CustomerFollowUpDocumentKind.ReceiptVoucher when !string.IsNullOrWhiteSpace(DocumentReference)
            => $"سند قبض {DocumentReference}",
        CustomerFollowUpDocumentKind.ReceiptVoucher => "سند قبض",
        CustomerFollowUpDocumentKind.SalesInvoice when !string.IsNullOrWhiteSpace(DocumentReference)
            => $"فاتورة {DocumentReference}",
        CustomerFollowUpDocumentKind.SalesInvoice => "فاتورة",
        _ => null
    };
    public bool HasDocument => DocumentSummary is not null;
    public bool HasLinkedTask => LinkedUserTaskId is > 0;
    public bool CanAct => CustomerFollowUpSchedule.IsActionable(Status);
    public string CreatedByText => string.IsNullOrWhiteSpace(CreatedByName) ? "—" : CreatedByName;
    public string? UpdatedByText => string.IsNullOrWhiteSpace(UpdatedBy) ? null : UpdatedBy;
}
