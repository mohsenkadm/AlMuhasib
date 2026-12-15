namespace AlMuhasib.Core.Entities;

public class ChatReceipt : BaseEntity, IInternalChatEntity
{
    public int MessageId { get; set; }
    public int UserId { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? ReadAt { get; set; }
}
