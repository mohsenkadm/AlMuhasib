namespace AlMuhasib.Core.Entities;

/// <summary>نبض حضور المستخدم على القاعدة المشتركة. صف واحد لكل مستخدم.</summary>
public class ChatPresence : BaseEntity, IInternalChatEntity
{
    public int UserId { get; set; }
    public string MachineName { get; set; } = string.Empty;
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;
    public bool IsTyping { get; set; }
    public int? TypingConversationId { get; set; }
    public DateTime? TypingUntil { get; set; }
}
