using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Models;

namespace AlMuhasib.Core.Interfaces.Services;

public interface IProductService
{
    Task<Product> CreateAsync(Product product);
    Task<Product?> GetByIdAsync(int id);
    Task<(IEnumerable<Product> Items, int TotalCount)> GetPagedAsync(
        int page,
        int pageSize,
        int? categoryId = null,
        string? searchTerm = null,
        string? sizeName = null,
        string? colorName = null,
        bool? hasBatches = null,
        bool? hasBarcode = null,
        bool matchProductId = false);

    /// <summary>
    /// لقطة تصدير إكسل: المنتجات المفلترة وأعمدة المخازن والأرصدة وأنواع التسعير والأسعار، دون عدّ وبدون تحميل الكيان كاملاً.
    /// </summary>
    Task<ProductExcelExportSnapshot> GetExcelExportSnapshotAsync(
        int? categoryId = null,
        string? searchTerm = null,
        string? sizeName = null,
        string? colorName = null,
        bool? hasBatches = null,
        IProgress<int>? progress = null,
        CancellationToken ct = default);

    /// <summary>إحصاءات سريعة لشاشة طباعة الباركود دون تحميل كل المنتجات.</summary>
    Task<(int Total, int WithBarcode, int WithoutBarcode)> GetBarcodePrintingStatsAsync(
        int? categoryId = null,
        CancellationToken ct = default);
    Task UpdateAsync(Product product);

    /// <summary>تبديل إظهار المنتج في شاشة الكاشير دون فتح نموذج التعديل.</summary>
    Task SetShowInCashierAsync(int productId, bool showInCashier, CancellationToken ct = default);

    Task DeleteAsync(int id);
    Task ApplyDiscountToProductsAsync(
        IEnumerable<int> productIds,
        DiscountType discountType,
        decimal discountValue,
        DateTime? discountExpiresAt);
    Task<Product?> GetByBarcodeAsync(string barcode);
    Task<IEnumerable<Product>> SearchByNameAsync(string name);

    /// <summary>معرّفات الفروع التي يظهر فيها المنتج.</summary>
    Task<IReadOnlyList<int>> GetBranchIdsForProductAsync(int productId, CancellationToken ct = default);

    /// <summary>أسماء الفروع المرتبطة بعدة منتجات (للعرض في الجدول).</summary>
    Task<IReadOnlyDictionary<int, string>> GetBranchNamesByProductIdsAsync(
        IEnumerable<int> productIds,
        CancellationToken ct = default);

    /// <summary>استبدال فروع ظهور المنتج بالكامل.</summary>
    Task SetProductBranchesAsync(int productId, IEnumerable<int> branchIds, CancellationToken ct = default);

    /// <summary>دمج فروع ظهور إضافية دون حذف الروابط الحالية (مفيد لمعالج النقل متعدد الفروع).</summary>
    Task AddProductBranchesAsync(int productId, IEnumerable<int> branchIds, CancellationToken ct = default);

    /// <summary>منتجات ظاهرة في فرع معيّن (للفواتير والبحث).</summary>
    Task<IReadOnlyList<Product>> GetVisibleInBranchAsync(int branchId, CancellationToken ct = default);

    /// <summary>منتجات ظاهرة في الفرع الحالي للجلسة.</summary>
    Task<IReadOnlyList<Product>> GetVisibleInCurrentBranchAsync(CancellationToken ct = default);

    /// <summary>
    /// كتالوج الكاشير: أعمدة البيع والبحث فقط، بدون تتبّع وبدون تحميل الصنف أو المخزون.
    /// </summary>
    Task<IReadOnlyList<Product>> GetPosCatalogAsync(CancellationToken ct = default);

    /// <summary>
    /// صفحة خفيفة من أسماء المنتجات الظاهرة في الفرع الحالي (للتسوية المخزنية والقوائم الكبيرة).
    /// </summary>
    Task<(IReadOnlyList<(int Id, string Name)> Items, int TotalCount)> GetVisibleNamesPagedAsync(
        int page,
        int pageSize,
        string? searchTerm = null,
        CancellationToken ct = default);

    /// <summary>بحث خفيف بالاسم أو الباركود ضمن الفرع الحالي، بعدد محدود وبدون تحميل الكتالوج.</summary>
    Task<IReadOnlyList<Product>> SearchVisibleLiteAsync(string term, int take = 30, CancellationToken ct = default);

    /// <summary>بحث خفيف على كل المنتجات دون قيد الفرع، بعدد محدود.</summary>
    Task<IReadOnlyList<Product>> SearchCatalogLiteAsync(string term, int take = 30, CancellationToken ct = default);

    /// <summary>
    /// تصفح/بحث خفيف للمنتجات الظاهرة (منتقي الفواتير).
    /// term فارغ = أول take؛ categoryId يصفّي صنفاً واحداً.
    /// </summary>
    Task<IReadOnlyList<Product>> BrowseVisibleLiteAsync(
        string? term = null,
        int take = 80,
        int? categoryId = null,
        CancellationToken ct = default);

    /// <summary>جلب منتجات ظاهرة بمعرّفات محددة دون تحميل الكتالوج.</summary>
    Task<IReadOnlyList<Product>> GetVisibleByIdsAsync(IEnumerable<int> productIds, CancellationToken ct = default);

    /// <summary>معرّف واسم وباركود المنتجات الظاهرة. للاستيراد فقط، وليس لربطها بواجهة.</summary>
    Task<IReadOnlyList<Product>> GetVisibleIdentityAsync(CancellationToken ct = default);

    /// <summary>صفحة خفيفة من المنتجات الظاهرة، مع اسم الصنف، للبحث والتعديل الجماعي.</summary>
    Task<(IReadOnlyList<ProductCatalogRow> Items, int TotalCount)> GetVisibleCatalogPageAsync(
        int page,
        int pageSize,
        string? searchTerm = null,
        IReadOnlyCollection<int>? categoryIds = null,
        CancellationToken ct = default);

    /// <summary>هل المنتج ظاهر في الفرع؟ منتجات بلا أي ربط تُعامل كظاهرة (توافق قديم).</summary>
    Task<bool> IsVisibleInBranchAsync(int productId, int branchId, CancellationToken ct = default);

    /// <summary>حفظ كميات المخازن للمنتج عبر الفروع المختارة (يتجاوز عزل الفرع بأمان للأسطر المسموحة).</summary>
    Task UpsertWarehouseStocksAsync(
        int productId,
        IEnumerable<(int WarehouseId, decimal Quantity, decimal MinQuantity)> rows,
        CancellationToken ct = default);

    /// <summary>صفوف كميات المخازن لفروع محددة.</summary>
    Task<IReadOnlyList<(int WarehouseId, string WarehouseName, int BranchId, string BranchName, decimal Quantity, decimal MinQuantity, int? StockId)>>
        GetWarehouseStockRowsForBranchesAsync(int? productId, IEnumerable<int> branchIds, CancellationToken ct = default);
}
