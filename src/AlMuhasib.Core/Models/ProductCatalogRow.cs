namespace AlMuhasib.Core.Models;

/// <summary>صف خفيف لقوائم المنتجات الكبيرة: المعرّف والاسم والباركود والصنف فقط.</summary>
public sealed class ProductCatalogRow
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Barcode { get; init; }
    public int CategoryId { get; init; }
    public string CategoryName { get; init; } = "—";
}
