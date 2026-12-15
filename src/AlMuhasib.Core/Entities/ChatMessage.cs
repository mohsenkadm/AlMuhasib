namespace AlMuhasib.Core.Entities;

public class ChatMessage : BaseEntity, IInternalChatEntity
{
    public int ConversationId { get; set; }
    public int SenderUserId { get; set; }
    public string SenderName { get; set; } = string.Empty;
    public Enums.ChatMessageKind Kind { get; set; }
    public string Body { get; set; } = string.Empty;
    public string? ClientMessageId { get; set; }
}
