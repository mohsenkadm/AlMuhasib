namespace AlMuhasib.Core.Entities;

/// <summary>محادثة خاصة أو مجموعة. لا تُربط بفرع حتى تظهر لكل حاسبات القاعدة.</summary>
public class ChatConversation : BaseEntity, IInternalChatEntity
{
    public Enums.ChatConversationKind Kind { get; set; }
    public string? Title { get; set; }
    public string? DirectKey { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime LastMessageAt { get; set; } = DateTime.UtcNow;
    public string LastMessagePreview { get; set; } = string.Empty;
    public int? LastMessageSenderId { get; set; }
}
