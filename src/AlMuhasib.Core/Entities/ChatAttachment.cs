namespace AlMuhasib.Core.Entities;

public class ChatAttachment : BaseEntity, IInternalChatEntity
{
    public int MessageId { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }
    public bool IsImage { get; set; }
    public byte[] Content { get; set; } = [];
}
