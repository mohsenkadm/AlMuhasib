using System.Security.Cryptography;
using AlMuhasib.Core.Documents;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Infrastructure.Services;

public sealed class DocumentArchiveService : IDocumentArchiveService
{
    private const int PageSize = 150;
    private const string Screen = DocumentArchiveScreens.ScreenName;

    private readonly IDbContextFactory<AppDbContext> _contextFactory;
    private readonly ICurrentUserService _user;
    private readonly IBranchContext _branch;

    public DocumentArchiveService(
        IDbContextFactory<AppDbContext> contextFactory,
        ICurrentUserService currentUser,
        IBranchContext branchContext)
    {
        _contextFactory = contextFactory;
        _user = currentUser;
        _branch = branchContext;
    }

    public Task<DocumentArchiveSettingsDto> GetSettingsAsync(string? ownerScreen, CancellationToken cancellationToken = default) =>
        Run(async () =>
        {
            EnsureAllowed("view", ownerScreen);
            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
            var row = await EnsureSettingsRowAsync(db, cancellationToken);
            return ToSettings(row);
        });

    public Task<DocumentArchiveSettingsDto> SaveSettingsAsync(
        string storageRoot,
        int maxFileSizeMb,
        CancellationToken cancellationToken = default) =>
        Run(async () =>
        {
            if (!_user.IsAdmin && !(_user.CanEdit(Screen) && !_user.IsViewOnly(Screen)))
                throw new UnauthorizedAccessException("ليست لديك صلاحية تحديد مجلد الأرشيف.");

            var root = NormalizeRoot(storageRoot);
            var limit = Math.Clamp(maxFileSizeMb, DocumentArchiveFilePolicy.MinMaxMb, DocumentArchiveFilePolicy.AbsoluteMaxMb);
            ProbeWrite(root);

            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
            var row = await EnsureSettingsRowAsync(db, cancellationToken);
            if (!string.IsNullOrWhiteSpace(row.StorageRoot)
                && !string.Equals(Path.GetFullPath(row.StorageRoot), root, StringComparison.OrdinalIgnoreCase))
            {
                row.PreviousStorageRoot = row.StorageRoot;
            }

            row.StorageRoot = root;
            row.MaxFileSizeMb = limit;
            await db.SaveChangesAsync(cancellationToken);
            return ToSettings(row);
        });

    public Task<DocumentArchiveSearchResult> SearchAsync(DocumentArchiveQuery query, CancellationToken cancellationToken = default) =>
        Run(async () =>
        {
            EnsureAllowed("view", query.OwnerScreen);
            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
            var settings = ToSettings(await EnsureSettingsRowAsync(db, cancellationToken));

            var documents = db.ArchivedDocuments.AsNoTracking()
                .Include(d => d.Customer)
                .Include(d => d.Supplier)
                .Include(d => d.Invoice)
                .Where(d => !d.IsSuperseded);

            if (query.CustomerId is int customerId)
            {
                documents = documents.Where(d =>
                    d.CustomerId == customerId || (d.Invoice != null && d.Invoice.CustomerId == customerId));
            }
            else if (query.SupplierId is int supplierId)
            {
                documents = documents.Where(d =>
                    d.SupplierId == supplierId || (d.Invoice != null && d.Invoice.SupplierId == supplierId));
            }
            else if (query.InvoiceId is int invoiceId)
            {
                documents = documents.Where(d => d.InvoiceId == invoiceId);
            }
            else
            {
                documents = query.OwnerKind switch
                {
                    DocumentOwnerKind.Customer => documents.Where(d => d.CustomerId != null && d.InvoiceId == null),
                    DocumentOwnerKind.Supplier => documents.Where(d => d.SupplierId != null && d.InvoiceId == null && d.CustomerId == null),
                    DocumentOwnerKind.Invoice => documents.Where(d => d.InvoiceId != null),
                    _ => documents
                };
            }

            if (query.Category is DocumentCategory category)
                documents = documents.Where(d => d.Category == category);

            var term = query.SearchText?.Trim();
            if (!string.IsNullOrWhiteSpace(term))
            {
                documents = documents.Where(d =>
                    d.Title.Contains(term) ||
                    (d.Description != null && d.Description.Contains(term)) ||
                    d.OriginalFileName.Contains(term) ||
                    (d.Customer != null && d.Customer.Name.Contains(term)) ||
                    (d.Supplier != null && d.Supplier.Name.Contains(term)) ||
                    (d.Invoice != null && d.Invoice.InvoiceNumber.Contains(term)));
            }

            var rows = await documents
                .OrderByDescending(d => d.CreatedAt)
                .Take(PageSize + 1)
                .ToListAsync(cancellationToken);

            var truncated = rows.Count > PageSize;
            var items = rows.Take(PageSize).Select(d => MapDocument(d, settings)).ToList();

            if (ShouldIncludeLegacy(query))
            {
                var legacy = await LoadLegacyAsync(db, query, cancellationToken);
                items.AddRange(legacy);
                items = items
                    .OrderByDescending(i => i.CreatedAt)
                    .Take(PageSize)
                    .ToList();
            }

            return new DocumentArchiveSearchResult
            {
                Items = items,
                Truncated = truncated
            };
        });

    public Task<IReadOnlyList<ArchiveLinkOption>> SearchLinkTargetsAsync(
        DocumentOwnerKind kind,
        string text,
        string? ownerScreen,
        CancellationToken cancellationToken = default) =>
        Run(async () =>
        {
            EnsureAllowed("view", ownerScreen);
            var term = text.Trim();
            if (term.Length < 1)
                return (IReadOnlyList<ArchiveLinkOption>)[];

            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
            if (kind == DocumentOwnerKind.Supplier)
            {
                var suppliers = await db.Suppliers.AsNoTracking()
                    .Where(s => s.Name.Contains(term) || (s.Phone != null && s.Phone.Contains(term)))
                    .OrderBy(s => s.Name)
                    .Take(20)
                    .Select(s => new ArchiveLinkOption
                    {
                        Id = s.Id,
                        Label = s.Name,
                        SupplierId = s.Id
                    })
                    .ToListAsync(cancellationToken);
                return (IReadOnlyList<ArchiveLinkOption>)suppliers;
            }

            if (kind == DocumentOwnerKind.Invoice)
            {
                var invoices = await db.Invoices.AsNoTracking()
                    .Where(i => i.InvoiceNumber.Contains(term)
                                || (i.Customer != null && i.Customer.Name.Contains(term))
                                || (i.Supplier != null && i.Supplier.Name.Contains(term)))
                    .OrderByDescending(i => i.Date)
                    .Take(20)
                    .Select(i => new ArchiveLinkOption
                    {
                        Id = i.Id,
                        Label = i.InvoiceNumber,
                        InvoiceId = i.Id,
                        CustomerId = i.CustomerId,
                        SupplierId = i.SupplierId
                    })
                    .ToListAsync(cancellationToken);

                var labeled = new List<ArchiveLinkOption>(invoices.Count);
                foreach (var invoice in invoices)
                {
                    var entity = await db.Invoices.AsNoTracking()
                        .Include(i => i.Customer)
                        .Include(i => i.Supplier)
                        .FirstAsync(i => i.Id == invoice.Id, cancellationToken);
                    var party = entity.Customer?.Name ?? entity.Supplier?.Name;
                    labeled.Add(new ArchiveLinkOption
                    {
                        Id = entity.Id,
                        InvoiceId = entity.Id,
                        CustomerId = entity.CustomerId,
                        SupplierId = entity.SupplierId,
                        Label = string.IsNullOrWhiteSpace(party)
                            ? $"{InvoiceKind(entity.InvoiceType)} {entity.InvoiceNumber}"
                            : $"{InvoiceKind(entity.InvoiceType)} {entity.InvoiceNumber} — {party}"
                    });
                }

                return labeled;
            }

            var customers = await db.Customers.AsNoTracking()
                .Where(c => c.Name.Contains(term)
                            || (c.Phone != null && c.Phone.Contains(term))
                            || (c.FileNumber != null && c.FileNumber.Contains(term)))
                .OrderBy(c => c.Name)
                .Take(20)
                .Select(c => new ArchiveLinkOption
                {
                    Id = c.Id,
                    Label = c.FileNumber == null || c.FileNumber == "" ? c.Name : c.Name + " — " + c.FileNumber,
                    CustomerId = c.Id
                })
                .ToListAsync(cancellationToken);
            return (IReadOnlyList<ArchiveLinkOption>)customers;
        });

    public Task<ArchivedDocumentListItem> AddAsync(
        AddArchivedDocumentRequest request,
        Stream content,
        long contentLength,
        IProgress<double>? progress,
        CancellationToken cancellationToken = default) =>
        Run(() => StoreNewAsync(request, content, contentLength, progress, replacesId: null, cancellationToken));

    public Task UpdateMetadataAsync(
        int id,
        string title,
        string? description,
        DocumentCategory category,
        string? ownerScreen,
        CancellationToken cancellationToken = default) =>
        Run(async () =>
        {
            EnsureAllowed("edit", ownerScreen);
            var cleanTitle = NormalizeTitle(title, fallbackFileName: null);
            var cleanDescription = NormalizeDescription(description);
            if (!Enum.IsDefined(category))
                throw new InvalidOperationException("تصنيف المستند غير صالح");

            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
            var entity = await db.ArchivedDocuments.FirstOrDefaultAsync(d => d.Id == id && !d.IsSuperseded, cancellationToken)
                ?? throw new InvalidOperationException("المستند غير موجود");

            entity.Title = cleanTitle;
            entity.Description = cleanDescription;
            entity.Category = category;
            await db.SaveChangesAsync(cancellationToken);
        });

    public Task<ArchivedDocumentListItem> ReplaceAsync(
        int id,
        Stream content,
        long contentLength,
        string originalFileName,
        byte[]? thumbnailJpeg,
        IProgress<double>? progress,
        string? ownerScreen,
        CancellationToken cancellationToken = default) =>
        Run(async () =>
        {
            EnsureAllowed("edit", ownerScreen);
            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
            var current = await db.ArchivedDocuments.AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == id && !d.IsSuperseded, cancellationToken)
                ?? throw new InvalidOperationException("المستند غير موجود");

            var request = new AddArchivedDocumentRequest
            {
                CustomerId = current.CustomerId,
                SupplierId = current.SupplierId,
                InvoiceId = current.InvoiceId,
                Title = current.Title,
                Description = current.Description,
                Category = current.Category,
                OriginalFileName = originalFileName,
                ThumbnailJpeg = thumbnailJpeg,
                OwnerScreen = ownerScreen
            };

            return await StoreNewAsync(request, content, contentLength, progress, replacesId: current.Id, cancellationToken);
        });

    public Task DeleteAsync(int id, bool isLegacy, string? ownerScreen, CancellationToken cancellationToken = default) =>
        Run(async () =>
        {
            EnsureAllowed("delete", ownerScreen);
            await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
            if (isLegacy)
            {
                var legacy = await db.CustomerAttachments.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
                    ?? throw new InvalidOperationException("المرفق غير موجود");
                var path = legacy.FilePath;
                legacy.MarkSoftDeleted(_user.Username);
                await db.SaveChangesAsync(cancellationToken);
                TryDeleteFile(path);
                return;
            }

            var entity = await db.ArchivedDocuments.FirstOrDefaultAsync(d => d.Id == id, cancellationToken)
                ?? throw new InvalidOperationException("المستند غير موجود");
            var settings = await EnsureSettingsRowAsync(db, cancellationToken);
            var relative = entity.RelativePath;
            var thumb = entity.ThumbnailRelativePath;
            entity.MarkSoftDeleted(_user.Username);
            await db.SaveChangesAsync(cancellationToken);
            TryMoveToDeleted(settings, relative);
            if (!string.IsNullOrWhiteSpace(thumb))
                TryMoveToDeleted(settings, thumb);
        });

    private async Task<ArchivedDocumentListItem> StoreNewAsync(
        AddArchivedDocumentRequest request,
        Stream content,
        long contentLength,
        IProgress<double>? progress,
        int? replacesId,
        CancellationToken cancellationToken)
    {
        EnsureAllowed(replacesId is null ? "add" : "edit", request.OwnerScreen);
        if (content is null)
            throw new InvalidOperationException("الملف غير موجود");

        var branchId = RequireBranch();
        var fileName = DocumentArchiveFilePolicy.SanitizeFileName(request.OriginalFileName);
        var extension = DocumentArchiveFilePolicy.RequireAllowedExtension(fileName);
        var title = NormalizeTitle(request.Title, fileName);
        var description = NormalizeDescription(request.Description);
        if (!Enum.IsDefined(request.Category))
            throw new InvalidOperationException("تصنيف المستند غير صالح");

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var settingsRow = await EnsureSettingsRowAsync(db, cancellationToken);
        var settings = ToSettings(settingsRow);
        if (!settings.IsConfigured)
            throw new InvalidOperationException("حدد مجلد الأرشيف المشترك أولاً حتى تبقى الملفات متاحة لكل الحاسبات.");

        DocumentArchiveFilePolicy.ValidateSize(contentLength, settings.MaxFileSizeMb);

        int? customerId = request.CustomerId;
        int? supplierId = request.SupplierId;
        int? invoiceId = request.InvoiceId;

        if (invoiceId is int linkedInvoiceId)
        {
            var invoice = await db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == linkedInvoiceId, cancellationToken)
                ?? throw new InvalidOperationException("الفاتورة غير موجودة");
            customerId = invoice.CustomerId;
            supplierId = invoice.SupplierId;
        }

        if (customerId is int cid && !await db.Customers.AnyAsync(c => c.Id == cid, cancellationToken))
            throw new InvalidOperationException("الزبون غير موجود");
        if (supplierId is int sid && !await db.Suppliers.AnyAsync(s => s.Id == sid, cancellationToken))
            throw new InvalidOperationException("المورد غير موجود");
        if (customerId is null && supplierId is null && invoiceId is null)
            throw new InvalidOperationException("اربط المستند بزبون أو مورد أو فاتورة موجودة. لا يتم إنشاء سجل جديد.");

        var stamp = DateTime.UtcNow;
        var storageId = Guid.NewGuid().ToString("N");
        var relative = $"b{branchId}/{stamp:yyyy}/{stamp:MM}/{storageId}{extension}";
        var fullPath = CombineSafe(settings.StorageRoot, relative);
        string? thumbRelative = null;
        string? writtenThumb = null;

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        try
        {
            var hash = await CopyValidatedAsync(content, fullPath, contentLength, extension, progress, cancellationToken);
            if (request.ThumbnailJpeg is { Length: > 0 } thumb
                && thumb.Length <= 2 * 1024 * 1024
                && DocumentArchiveFilePolicy.IsJpeg(thumb))
            {
                thumbRelative = $"b{branchId}/thumbs/{storageId}.jpg";
                writtenThumb = CombineSafe(settings.StorageRoot, thumbRelative);
                Directory.CreateDirectory(Path.GetDirectoryName(writtenThumb)!);
                await File.WriteAllBytesAsync(writtenThumb, thumb, cancellationToken);
            }

            var entity = new ArchivedDocument
            {
                BranchId = branchId,
                CustomerId = customerId,
                SupplierId = supplierId,
                InvoiceId = invoiceId,
                Title = title,
                Description = description,
                Category = request.Category,
                OriginalFileName = fileName,
                RelativePath = relative,
                ThumbnailRelativePath = thumbRelative,
                ContentType = DocumentArchiveFilePolicy.ContentTypeFor(extension),
                Extension = extension,
                SizeBytes = contentLength,
                Sha256 = hash,
                ReplacesDocumentId = replacesId,
                RowVersion = [1]
            };

            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(cancellationToken)
                : null;
            db.ArchivedDocuments.Add(entity);
            await db.SaveChangesAsync(cancellationToken);

            if (replacesId is int previousId)
            {
                var previous = await db.ArchivedDocuments.FirstOrDefaultAsync(d => d.Id == previousId, cancellationToken);
                if (previous is not null)
                {
                    previous.IsSuperseded = true;
                    previous.SupersededById = entity.Id;
                    await db.SaveChangesAsync(cancellationToken);
                }
            }

            if (tx is not null)
                await tx.CommitAsync(cancellationToken);

            var saved = await db.ArchivedDocuments.AsNoTracking()
                .Include(d => d.Customer)
                .Include(d => d.Supplier)
                .Include(d => d.Invoice)
                .FirstAsync(d => d.Id == entity.Id, cancellationToken);
            return MapDocument(saved, settings);
        }
        catch
        {
            TryDeleteFile(fullPath);
            if (writtenThumb is not null)
                TryDeleteFile(writtenThumb);
            throw;
        }
    }

    private async Task<List<ArchivedDocumentListItem>> LoadLegacyAsync(
        AppDbContext db,
        DocumentArchiveQuery query,
        CancellationToken cancellationToken)
    {
        var legacy = db.CustomerAttachments.AsNoTracking().Include(a => a.Customer).AsQueryable();
        if (query.CustomerId is int customerId)
            legacy = legacy.Where(a => a.CustomerId == customerId);

        var term = query.SearchText?.Trim();
        if (!string.IsNullOrWhiteSpace(term))
        {
            legacy = legacy.Where(a =>
                a.FileName.Contains(term) ||
                (a.Description != null && a.Description.Contains(term)) ||
                (a.Customer != null && a.Customer.Name.Contains(term)));
        }

        var rows = await legacy
            .OrderByDescending(a => a.CreatedAt)
            .Take(40)
            .ToListAsync(cancellationToken);

        return rows.Select(a =>
        {
            var ext = Path.GetExtension(a.FileName);
            var exists = !string.IsNullOrWhiteSpace(a.FilePath) && File.Exists(a.FilePath);
            long size = 0;
            if (exists)
            {
                try { size = new FileInfo(a.FilePath).Length; }
                catch { size = 0; }
            }

            return new ArchivedDocumentListItem
            {
                Id = a.Id,
                IsLegacy = true,
                Title = Path.GetFileNameWithoutExtension(a.FileName),
                Description = a.Description,
                Category = DocumentCategory.Other,
                CategoryLabel = "مرفق سابق",
                OriginalFileName = a.FileName,
                Extension = ext,
                SizeBytes = size,
                FullPath = exists ? a.FilePath : null,
                ThumbnailPath = exists && DocumentArchiveFilePolicy.IsImageExtension(ext) ? a.FilePath : null,
                FileMissing = !exists,
                CreatedAt = a.CreatedAt,
                CreatedBy = a.CreatedBy,
                OwnerLabel = a.Customer is null ? "زبون" : $"زبون: {a.Customer.Name}",
                CustomerName = a.Customer?.Name,
                CustomerId = a.CustomerId,
                IsImage = DocumentArchiveFilePolicy.IsImageExtension(ext),
                IsPdf = DocumentArchiveFilePolicy.IsPdfExtension(ext)
            };
        }).ToList();
    }

    private static bool ShouldIncludeLegacy(DocumentArchiveQuery query) =>
        query.IncludeLegacyCustomerAttachments
        && query.Category is null
        && query.InvoiceId is null
        && query.SupplierId is null
        && query.OwnerKind is DocumentOwnerKind.Any or DocumentOwnerKind.Customer;

    private static ArchivedDocumentListItem MapDocument(ArchivedDocument document, DocumentArchiveSettingsDto settings)
    {
        var full = TryResolve(settings, document.RelativePath);
        var thumb = string.IsNullOrWhiteSpace(document.ThumbnailRelativePath)
            ? null
            : TryResolve(settings, document.ThumbnailRelativePath);
        if (thumb is null && full is not null && DocumentArchiveFilePolicy.IsImageExtension(document.Extension))
            thumb = full;

        var party = document.Customer?.Name ?? document.Supplier?.Name;
        var owner = document.Invoice is not null
            ? (string.IsNullOrWhiteSpace(party)
                ? $"{InvoiceKind(document.Invoice.InvoiceType)} {document.Invoice.InvoiceNumber}"
                : $"{InvoiceKind(document.Invoice.InvoiceType)} {document.Invoice.InvoiceNumber} — {party}")
            : document.Customer is not null
                ? $"زبون: {document.Customer.Name}"
                : document.Supplier is not null
                    ? $"مورد: {document.Supplier.Name}"
                    : "مستند";

        return new ArchivedDocumentListItem
        {
            Id = document.Id,
            Title = document.Title,
            Description = document.Description,
            Category = document.Category,
            CategoryLabel = DocumentCategoryLabels.Get(document.Category),
            OriginalFileName = document.OriginalFileName,
            Extension = document.Extension,
            SizeBytes = document.SizeBytes,
            FullPath = full,
            ThumbnailPath = thumb,
            FileMissing = full is null,
            CreatedAt = document.CreatedAt,
            CreatedBy = document.CreatedBy,
            OwnerLabel = owner,
            CustomerName = document.Customer?.Name,
            SupplierName = document.Supplier?.Name,
            InvoiceNumber = document.Invoice?.InvoiceNumber,
            CustomerId = document.CustomerId,
            SupplierId = document.SupplierId,
            InvoiceId = document.InvoiceId,
            IsImage = DocumentArchiveFilePolicy.IsImageExtension(document.Extension),
            IsPdf = DocumentArchiveFilePolicy.IsPdfExtension(document.Extension)
        };
    }

    private async Task<DocumentArchiveSettings> EnsureSettingsRowAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var row = await db.DocumentArchiveSettings
            .FirstOrDefaultAsync(s => s.Id == DocumentArchiveSettings.SingletonId, cancellationToken);
        if (row is not null)
            return row;

        row = new DocumentArchiveSettings
        {
            Id = DocumentArchiveSettings.SingletonId,
            StorageRoot = string.Empty,
            MaxFileSizeMb = DocumentArchiveFilePolicy.DefaultMaxMb,
            RowVersion = [1]
        };
        db.DocumentArchiveSettings.Add(row);
        await db.SaveChangesAsync(cancellationToken);
        return row;
    }

    private static DocumentArchiveSettingsDto ToSettings(DocumentArchiveSettings row)
    {
        var root = row.StorageRoot?.Trim() ?? string.Empty;
        var configured = !string.IsNullOrWhiteSpace(root);
        var network = configured && root.StartsWith(@"\\", StringComparison.Ordinal);
        string? warning = null;
        if (!configured)
            warning = "مجلد الأرشيف غير محدد. اختر مجلداً مشتركاً على الشبكة حتى تصل إليه كل الحاسبات.";
        else if (!network)
            warning = "المسار الحالي على هذا الجهاز أو على محرك مرتبط. استخدم مساراً شبكياً مثل \\\\Server\\AlMuhasibArchive حتى لا تُفقد الملفات عند تغيير الحاسبة.";

        return new DocumentArchiveSettingsDto
        {
            StorageRoot = root,
            PreviousStorageRoot = row.PreviousStorageRoot,
            MaxFileSizeMb = row.MaxFileSizeMb <= 0 ? DocumentArchiveFilePolicy.DefaultMaxMb : row.MaxFileSizeMb,
            IsConfigured = configured,
            IsNetworkPath = network,
            Warning = warning
        };
    }

    private static string NormalizeRoot(string storageRoot)
    {
        var root = (storageRoot ?? string.Empty).Trim().TrimEnd('\\', '/');
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root))
            throw new InvalidOperationException("حدد مساراً كاملاً لمجلد الأرشيف.");

        if (root.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            throw new InvalidOperationException("مسار المجلد يحتوي رموزاً غير مسموحة.");

        root = Path.GetFullPath(root);
        if (!root.StartsWith(@"\\", StringComparison.Ordinal))
        {
            var driveRoot = Path.GetPathRoot(root)?.TrimEnd('\\');
            if (!string.IsNullOrEmpty(driveRoot)
                && string.Equals(root.TrimEnd('\\'), driveRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("حدد مجلداً مخصصاً للأرشيف وليس جذر القرص.");
        }

        return root;
    }

    private static void ProbeWrite(string root)
    {
        try
        {
            Directory.CreateDirectory(root);
            var probe = Path.Combine(root, ".almuhasib-write-test");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"تعذر الكتابة في مجلد الأرشيف: {ex.Message}");
        }
    }

    private static async Task<string> CopyValidatedAsync(
        Stream source,
        string destination,
        long contentLength,
        string extension,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var header = new byte[16];
        var headerRead = 0;
        while (headerRead < header.Length)
        {
            var read = await source.ReadAsync(header.AsMemory(headerRead, header.Length - headerRead), cancellationToken);
            if (read == 0)
                break;
            headerRead += read;
        }

        DocumentArchiveFilePolicy.ValidateSignature(extension, header.AsSpan(0, headerRead));

        await using var target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await target.WriteAsync(header.AsMemory(0, headerRead), cancellationToken);
        hasher.AppendData(header.AsSpan(0, headerRead));

        var buffer = new byte[81920];
        long done = headerRead;
        progress?.Report(contentLength <= 0 ? 0 : Math.Min(100, done * 100d / contentLength));
        while (true)
        {
            var read = await source.ReadAsync(buffer, cancellationToken);
            if (read == 0)
                break;
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            hasher.AppendData(buffer.AsSpan(0, read));
            done += read;
            if (contentLength > 0)
                progress?.Report(Math.Min(100, done * 100d / contentLength));
        }

        if (contentLength > 0 && done != contentLength)
            throw new InvalidOperationException("تعذر قراءة الملف بالكامل.");

        return Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
    }

    private static string? TryResolve(DocumentArchiveSettingsDto settings, string relative)
    {
        foreach (var root in new[] { settings.StorageRoot, settings.PreviousStorageRoot })
        {
            if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(relative))
                continue;
            if (relative.Contains("..", StringComparison.Ordinal))
                continue;

            try
            {
                var full = CombineSafe(root, relative);
                if (File.Exists(full))
                    return full;
            }
            catch
            {
                // جرّب الجذر السابق إن تغيّر المجلد.
            }
        }

        return null;
    }

    private static string CombineSafe(string root, string relative)
    {
        var rootFull = Path.GetFullPath(root);
        var combined = Path.GetFullPath(Path.Combine(rootFull, relative.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = rootFull.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!combined.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("مسار الملف خارج مجلد الأرشيف.");
        return combined;
    }

    private static void TryMoveToDeleted(DocumentArchiveSettings settings, string relative)
    {
        if (string.IsNullOrWhiteSpace(settings.StorageRoot) || string.IsNullOrWhiteSpace(relative))
            return;

        try
        {
            var source = CombineSafe(settings.StorageRoot, relative);
            if (!File.Exists(source))
                return;
            var dest = CombineSafe(settings.StorageRoot, Path.Combine("_deleted", relative.Replace('/', Path.DirectorySeparatorChar)));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            if (File.Exists(dest))
                File.Delete(dest);
            File.Move(source, dest);
        }
        catch
        {
            // السجل حُذف منطقياً. بقاء الملف لا يعيد إظهاره.
        }
    }

    private static void TryDeleteFile(string? path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // التجاهل مقصود: البيانات هي المرجع.
        }
    }

    private int RequireBranch()
    {
        try
        {
            return _branch.RequireWriteBranchId();
        }
        catch (InvalidOperationException)
        {
            throw new InvalidOperationException("اختر فرعاً محدداً قبل رفع المستندات. وضع كل الفروع للقراءة فقط.");
        }
    }

    private static string NormalizeTitle(string? title, string? fallbackFileName)
    {
        var value = (title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(value) && !string.IsNullOrWhiteSpace(fallbackFileName))
            value = Path.GetFileNameWithoutExtension(fallbackFileName);
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException("أدخل عنوان المستند");
        return value.Length <= 200 ? value : value[..200];
    }

    private static string? NormalizeDescription(string? description)
    {
        var value = description?.Trim();
        if (string.IsNullOrWhiteSpace(value))
            return null;
        return value.Length <= 1000 ? value : value[..1000];
    }

    private static string InvoiceKind(InvoiceType type) => type switch
    {
        InvoiceType.Sale => "فاتورة مبيعات",
        InvoiceType.Purchase => "فاتورة مشتريات",
        InvoiceType.SaleReturn => "مرتجع مبيعات",
        InvoiceType.PurchaseReturn => "مرتجع مشتريات",
        InvoiceType.Quote => "عرض سعر",
        InvoiceType.Damage => "فاتورة تلف",
        InvoiceType.Installment => "فاتورة أقساط",
        _ => "فاتورة"
    };

    private void EnsureAllowed(string action, string? ownerScreen)
    {
        if (Allows(action, ownerScreen))
            return;
        throw new UnauthorizedAccessException("ليست لديك صلاحية لتنفيذ هذه العملية على الأرشيف.");
    }

    private bool Allows(string action, string? ownerScreen)
    {
        if (_user.IsAdmin)
            return true;
        if (ScreenAllows(action, Screen))
            return true;
        return !string.IsNullOrWhiteSpace(ownerScreen) && ScreenAllows(action, ownerScreen);
    }

    private bool ScreenAllows(string action, string screen) => action switch
    {
        "view" => _user.CanView(screen),
        "add" => (_user.CanAdd(screen) || _user.CanEdit(screen)) && !_user.IsViewOnly(screen),
        "edit" => _user.CanEdit(screen) && !_user.IsViewOnly(screen),
        "delete" => _user.CanDelete(screen) && !_user.IsViewOnly(screen),
        _ => false
    };

    private static async Task<T> Run<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception ex) when (IsMissingSchema(ex))
        {
            throw new InvalidOperationException(
                "جدول الأرشيف غير موجود بعد. افتح البرنامج على الحاسبة الرئيسية مرة واحدة بعد التحديث، ثم أعد المحاولة.",
                ex);
        }
    }

    private static async Task Run(Func<Task> action) => await Run(async () =>
    {
        await action();
        return 0;
    });

    private static bool IsMissingSchema(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is SqlException sql && sql.Number is 207 or 208)
                return true;
        }

        return false;
    }
}
