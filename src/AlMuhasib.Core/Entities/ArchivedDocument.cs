using AlMuhasib.Core.Documents;

namespace AlMuhasib.Core.Entities;

/// <summary>
/// بيانات مرفق في الأرشيف. الملف نفسه يُحفظ في المجلد المشترك، وهنا المسار النسبي والوصف فقط.
/// الربط يتم بمعرّفات الزبون والمورد والفاتورة الموجودة دون إنشاء سجل طرف جديد.
/// </summary>
public class ArchivedDocument : BranchScopedEntity
{
    public int? CustomerId { get; set; }
    public int? SupplierId { get; set; }
    public int? InvoiceId { get; set; }

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DocumentCategory Category { get; set; } = DocumentCategory.Other;

    public string OriginalFileName { get; set; } = string.Empty;
    public string RelativePath { get; set; } = string.Empty;
    public string? ThumbnailRelativePath { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public string Extension { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string Sha256 { get; set; } = string.Empty;

    public bool IsSuperseded { get; set; }
    public int? ReplacesDocumentId { get; set; }
    public int? SupersededById { get; set; }

    public Customer? Customer { get; set; }
    public Supplier? Supplier { get; set; }
    public Invoice? Invoice { get; set; }
}
