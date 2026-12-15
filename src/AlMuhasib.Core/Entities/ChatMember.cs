namespace AlMuhasib.Core.Entities;

public class ChatMember : BaseEntity, IInternalChatEntity
{
    public int ConversationId { get; set; }
    public int UserId { get; set; }
    public bool IsPinned { get; set; }
    public DateTime? PinnedAt { get; set; }
    public int LastReadMessageId { get; set; }
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
    public bool IsAdmin { get; set; }
}
