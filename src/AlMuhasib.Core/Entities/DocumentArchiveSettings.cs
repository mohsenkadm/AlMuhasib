namespace AlMuhasib.Core.Entities;

/// <summary>
/// إعداد تخزين الأرشيف المشترك بين كل الحاسبات على نفس قاعدة البيانات. صف واحد بالمعرّف 1.
/// </summary>
public class DocumentArchiveSettings : BaseEntity
{
    public const int SingletonId = 1;

    public string StorageRoot { get; set; } = string.Empty;
    public string? PreviousStorageRoot { get; set; }
    public int MaxFileSizeMb { get; set; } = 25;
}
