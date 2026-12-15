using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core.Entities;

/// <summary>إشعار مهمة لمستخدم محدد، مشترك عبر قاعدة البيانات.</summary>
public class UserTaskNotice : BaseEntity
{
    public int TaskId { get; set; }
    public int RecipientUserId { get; set; }
    public UserTaskNoticeKind Kind { get; set; }
    /// <summary>مفتاح منع التكرار: مرة واحدة لكل نوع وموعد.</summary>
    public string Bucket { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public bool IsRead { get; set; }
    public DateTime? ReadAt { get; set; }

    public UserTask Task { get; set; } = null!;
    public User Recipient { get; set; } = null!;
}
