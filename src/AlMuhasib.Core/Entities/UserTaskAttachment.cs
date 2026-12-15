namespace AlMuhasib.Core.Entities;

/// <summary>مرفق مهمة محفوظ في القاعدة المركزية ليصل لكل الحاسبات.</summary>
public class UserTaskAttachment : BaseEntity
{
    public int TaskId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }
    public byte[] FileContent { get; set; } = [];

    public UserTask Task { get; set; } = null!;
}
