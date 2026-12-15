using System.Text;
using AlMuhasib.Core.Documents;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Infrastructure.Data;
using AlMuhasib.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AlMuhasib.Core.Tests;

public class DocumentArchiveServiceTests
{
    [Fact]
    public void Policy_rejects_disguised_executable_and_accepts_pdf_signature()
    {
        Assert.Throws<InvalidOperationException>(() => DocumentArchiveFilePolicy.RequireAllowedExtension("contract.exe"));
        Assert.Throws<InvalidOperationException>(() =>
            DocumentArchiveFilePolicy.ValidateSignature(".pdf", Encoding.ASCII.GetBytes("MZ fake")));
        DocumentArchiveFilePolicy.ValidateSignature(".pdf", Encoding.ASCII.GetBytes("%PDF-1.7"));
        DocumentArchiveFilePolicy.ValidateSize(1024, 1);
        Assert.Throws<InvalidOperationException>(() => DocumentArchiveFilePolicy.ValidateSize(2 * 1024 * 1024, 1));
    }

    [Fact]
    public void Archived_document_does_not_store_file_bytes()
    {
        var blobs = typeof(ArchivedDocument).GetProperties()
            .Where(p => p.PropertyType == typeof(byte[]) && p.Name != nameof(BaseEntity.RowVersion));
        Assert.Empty(blobs);
    }

    [Fact]
    public async Task Add_links_existing_invoice_without_changing_it_or_creating_parties()
    {
        var root = Path.Combine(Path.GetTempPath(), "almuhasib-archive-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var (factory, service) = Create(admin: true);
            int customerId;
            int invoiceId;
            await using (var db = factory.CreateDbContext())
            {
                db.BypassBranchFilter = true;
                var customer = new Customer
                {
                    Name = "أحمد البصري",
                    BranchId = 1,
                    CreatedBy = "t",
                    RowVersion = [1]
                };
                db.Customers.Add(customer);
                await db.SaveChangesAsync();
                var invoice = new Invoice
                {
                    InvoiceNumber = "S-100",
                    InvoiceType = InvoiceType.Sale,
                    CustomerId = customer.Id,
                    WarehouseId = 1,
                    Date = new DateTime(2026, 12, 1),
                    NetAmount = 1500,
                    Notes = "keep",
                    BranchId = 1,
                    CreatedBy = "t",
                    RowVersion = [1]
                };
                db.Invoices.Add(invoice);
                await db.SaveChangesAsync();
                customerId = customer.Id;
                invoiceId = invoice.Id;
            }

            await Assert.ThrowsAsync<InvalidOperationException>(() => AddPdf(service, invoiceId, "id.pdf"));

            await service.SaveSettingsAsync(root, 25);
            var saved = await AddPdf(service, invoiceId, "id.pdf");

            Assert.Equal(customerId, saved.CustomerId);
            Assert.Equal(invoiceId, saved.InvoiceId);
            Assert.False(saved.FileMissing);
            Assert.True(File.Exists(saved.FullPath));
            Assert.True(new FileInfo(saved.FullPath!).Length > 0);

            await using (var db = factory.CreateDbContext())
            {
                db.BypassBranchFilter = true;
                var invoice = await db.Invoices.SingleAsync();
                Assert.Equal(1500, invoice.NetAmount);
                Assert.Equal("keep", invoice.Notes);
                Assert.Equal(1, await db.Customers.CountAsync());
                Assert.Equal(1, await db.Invoices.CountAsync());

                var byCustomer = await service.SearchAsync(new DocumentArchiveQuery { CustomerId = customerId, OwnerScreen = null });
                Assert.Contains(byCustomer.Items, i => i.Id == saved.Id);

                var byNumber = await service.SearchAsync(new DocumentArchiveQuery { SearchText = "S-100" });
                Assert.Contains(byNumber.Items, i => i.InvoiceNumber == "S-100");

                var byName = await service.SearchAsync(new DocumentArchiveQuery { SearchText = "البصري" });
                Assert.Contains(byName.Items, i => i.CustomerName == "أحمد البصري");

                var logs = await db.AuditLogs.Where(a => a.EntityName == nameof(ArchivedDocument)).ToListAsync();
                Assert.Contains(logs, l => l.Action == AuditAction.Add);
            }

            var replaced = await ReplacePdf(service, saved.Id);
            Assert.NotEqual(saved.Id, replaced.Id);
            var current = await service.SearchAsync(new DocumentArchiveQuery { InvoiceId = invoiceId });
            Assert.DoesNotContain(current.Items, i => i.Id == saved.Id);
            Assert.Contains(current.Items, i => i.Id == replaced.Id);

            await service.DeleteAsync(replaced.Id, isLegacy: false, ownerScreen: null);
            var afterDelete = await service.SearchAsync(new DocumentArchiveQuery { InvoiceId = invoiceId });
            Assert.DoesNotContain(afterDelete.Items, i => i.Id == replaced.Id);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* temp */ }
        }
    }

    [Fact]
    public async Task Add_requires_archive_or_owner_permission()
    {
        var (factory, service) = Create(admin: false);
        await using var db = factory.CreateDbContext();
        db.BypassBranchFilter = true;
        db.Suppliers.Add(new Supplier { Name = "مورد", BranchId = 1, CreatedBy = "t", RowVersion = [1] });
        await db.SaveChangesAsync();

        var bytes = Encoding.ASCII.GetBytes("%PDF-1.4 hello");
        await using var stream = new MemoryStream(bytes);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.AddAsync(new AddArchivedDocumentRequest
        {
            SupplierId = 1,
            Title = "عقد",
            OriginalFileName = "a.pdf",
            Category = DocumentCategory.Contract
        }, stream, bytes.Length, null));
    }

    private static async Task<ArchivedDocumentListItem> AddPdf(DocumentArchiveService service, int invoiceId, string fileName)
    {
        var bytes = Encoding.ASCII.GetBytes("%PDF-1.4 test");
        await using var stream = new MemoryStream(bytes);
        return await service.AddAsync(new AddArchivedDocumentRequest
        {
            InvoiceId = invoiceId,
            Title = "هوية",
            Description = "صورة الهوية",
            Category = DocumentCategory.Identity,
            OriginalFileName = fileName,
            OwnerScreen = "SaleInvoice"
        }, stream, bytes.Length, null);
    }

    private static async Task<ArchivedDocumentListItem> ReplacePdf(DocumentArchiveService service, int id)
    {
        var bytes = Encoding.ASCII.GetBytes("%PDF-1.4 replaced");
        await using var stream = new MemoryStream(bytes);
        return await service.ReplaceAsync(id, stream, bytes.Length, "new.pdf", thumbnailJpeg: null, progress: null, ownerScreen: "SaleInvoice");
    }

    private static (SharedFactory Factory, DocumentArchiveService Service) Create(bool admin)
    {
        var branch = new BranchContext();
        branch.SetAllowedBranches([1], false, false);
        branch.SetCurrentBranch(1, "الرئيسي", "MAIN");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var factory = new SharedFactory(options, branch);
        var service = new DocumentArchiveService(factory, new FakeUser(admin), branch);
        return (factory, service);
    }

    private sealed class SharedFactory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options;
        private readonly IBranchContext _branch;

        public SharedFactory(DbContextOptions<AppDbContext> options, IBranchContext branch)
        {
            _options = options;
            _branch = branch;
        }

        public AppDbContext CreateDbContext() => new(_options, new FakeUser(true), _branch);
    }

    private sealed class FakeUser : ICurrentUserService
    {
        public FakeUser(bool admin) => IsAdmin = admin;
        public string Username => "tester";
        public string FullName => "Tester";
        public int? UserId => 7;
        public UserRole Role => IsAdmin ? UserRole.Admin : UserRole.User;
        public bool IsAdmin { get; }
        public bool CanView(string screenName) => false;
        public bool CanAdd(string screenName) => false;
        public bool CanEdit(string screenName) => false;
        public bool CanDelete(string screenName) => false;
        public bool CanPrint(string screenName) => false;
        public bool CanExport(string screenName) => false;
        public bool CanEditPrice(string screenName) => false;
        public bool IsViewOnly(string screenName) => false;
    }
}
