using AlMuhasib.Core.Documents;

namespace AlMuhasib.Core.Interfaces.Services;

public interface IDocumentArchiveService
{
    Task<DocumentArchiveSettingsDto> GetSettingsAsync(string? ownerScreen, CancellationToken cancellationToken = default);

    Task<DocumentArchiveSettingsDto> SaveSettingsAsync(
        string storageRoot,
        int maxFileSizeMb,
        CancellationToken cancellationToken = default);

    Task<DocumentArchiveSearchResult> SearchAsync(DocumentArchiveQuery query, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ArchiveLinkOption>> SearchLinkTargetsAsync(
        DocumentOwnerKind kind,
        string text,
        string? ownerScreen,
        CancellationToken cancellationToken = default);

    Task<ArchivedDocumentListItem> AddAsync(
        AddArchivedDocumentRequest request,
        Stream content,
        long contentLength,
        IProgress<double>? progress,
        CancellationToken cancellationToken = default);

    Task UpdateMetadataAsync(
        int id,
        string title,
        string? description,
        DocumentCategory category,
        string? ownerScreen,
        CancellationToken cancellationToken = default);

    Task<ArchivedDocumentListItem> ReplaceAsync(
        int id,
        Stream content,
        long contentLength,
        string originalFileName,
        byte[]? thumbnailJpeg,
        IProgress<double>? progress,
        string? ownerScreen,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(int id, bool isLegacy, string? ownerScreen, CancellationToken cancellationToken = default);
}
