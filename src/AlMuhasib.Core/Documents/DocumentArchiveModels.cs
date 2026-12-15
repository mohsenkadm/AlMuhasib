namespace AlMuhasib.Core.Documents;

public enum DocumentCategory
{
    Identity = 1,
    Contract = 2,
    Receipt = 3,
    Official = 4,
    InvoiceCopy = 5,
    Other = 6
}

public enum DocumentOwnerKind
{
    Any = 0,
    Customer = 1,
    Supplier = 2,
    Invoice = 3
}

public static class DocumentArchiveScreens
{
    public const string ScreenName = "DocumentArchive";
}

public static class DocumentCategoryLabels
{
    public static string Get(DocumentCategory category) => category switch
    {
        DocumentCategory.Identity => "هوية",
        DocumentCategory.Contract => "عقد",
        DocumentCategory.Receipt => "وصل",
        DocumentCategory.Official => "مستند رسمي",
        DocumentCategory.InvoiceCopy => "صورة فاتورة",
        _ => "أخرى"
    };

    public static IReadOnlyList<DocumentCategory> All { get; } =
    [
        DocumentCategory.Identity,
        DocumentCategory.Contract,
        DocumentCategory.Receipt,
        DocumentCategory.Official,
        DocumentCategory.InvoiceCopy,
        DocumentCategory.Other
    ];
}

public sealed class DocumentArchiveSettingsDto
{
    public string StorageRoot { get; init; } = string.Empty;
    public string? PreviousStorageRoot { get; init; }
    public int MaxFileSizeMb { get; init; } = DocumentArchiveFilePolicy.DefaultMaxMb;
    public bool IsConfigured { get; init; }
    public bool IsNetworkPath { get; init; }
    public string? Warning { get; init; }
}

public sealed class DocumentArchiveQuery
{
    public string? SearchText { get; init; }
    public DocumentCategory? Category { get; init; }
    public DocumentOwnerKind OwnerKind { get; init; } = DocumentOwnerKind.Any;
    public int? CustomerId { get; init; }
    public int? SupplierId { get; init; }
    public int? InvoiceId { get; init; }
    public string? OwnerScreen { get; init; }
    public bool IncludeLegacyCustomerAttachments { get; init; }
}

public sealed class DocumentArchiveSearchResult
{
    public IReadOnlyList<ArchivedDocumentListItem> Items { get; init; } = [];
    public bool Truncated { get; init; }
}

public sealed class ArchivedDocumentListItem
{
    public int Id { get; init; }
    public bool IsLegacy { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? Description { get; init; }
    public DocumentCategory Category { get; init; }
    public string CategoryLabel { get; init; } = string.Empty;
    public string OriginalFileName { get; init; } = string.Empty;
    public string Extension { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public string? FullPath { get; init; }
    public string? ThumbnailPath { get; init; }
    public bool FileMissing { get; init; }
    public DateTime CreatedAt { get; init; }
    public string CreatedBy { get; init; } = string.Empty;
    public string OwnerLabel { get; init; } = string.Empty;
    public string? CustomerName { get; init; }
    public string? SupplierName { get; init; }
    public string? InvoiceNumber { get; init; }
    public int? CustomerId { get; init; }
    public int? SupplierId { get; init; }
    public int? InvoiceId { get; init; }
    public bool IsImage { get; init; }
    public bool IsPdf { get; init; }
}

public sealed class AddArchivedDocumentRequest
{
    public int? CustomerId { get; init; }
    public int? SupplierId { get; init; }
    public int? InvoiceId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? Description { get; init; }
    public DocumentCategory Category { get; init; } = DocumentCategory.Other;
    public string OriginalFileName { get; init; } = string.Empty;
    public byte[]? ThumbnailJpeg { get; init; }
    public string? OwnerScreen { get; init; }
}

public sealed class ArchiveLinkOption
{
    public int Id { get; init; }
    public string Label { get; init; } = string.Empty;
    public int? CustomerId { get; init; }
    public int? SupplierId { get; init; }
    public int? InvoiceId { get; init; }
}
