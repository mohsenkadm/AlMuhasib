using AlMuhasib.UI.Models.InvoiceDesign;

namespace AlMuhasib.UI.Services.InvoiceDesign;

public interface IInvoiceDesignTemplateStore
{
    IReadOnlyList<InvoiceDesignTemplateInfo> List();
    InvoiceDesignTemplate? Load(string id);
    InvoiceDesignTemplate Save(InvoiceDesignTemplate template, byte[]? thumbnailPng = null);
    InvoiceDesignTemplate CreateNew(string name, string? description = null, bool fromStarter = true);
    InvoiceDesignTemplate Duplicate(string id, string? newName = null);
    bool Rename(string id, string newName);
    bool Delete(string id, out string? error);
    bool SetDefault(string id);
    InvoiceDesignTemplate? GetDefault();
    string? GetThumbnailPath(string? thumbnailFileName);
    string StorageFolder { get; }
}
