using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Models;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Infrastructure.Services;

public class ProductService : IProductService
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;
    private readonly ICurrentUserService _currentUserService;
    private readonly IBranchContext _branchContext;

    public ProductService(
        IDbContextFactory<AppDbContext> contextFactory,
        ICurrentUserService currentUserService,
        IBranchContext branchContext)
    {
        _contextFactory = contextFactory;
        _currentUserService = currentUserService;
        _branchContext = branchContext;
    }

    public async Task<Product> CreateAsync(Product product)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var username = _currentUserService.Username;
        var name = product.Name.Trim();
        var barcode = ProductBarcodeHelper.Normalize(product.Barcode);
        if (barcode is not null && !ProductBarcodeHelper.IsWithinLength(barcode))
            throw new InvalidOperationException(
                $"حقل الباركود (انفاركار ماكس) يتجاوز الحد الأقصى ({ProductBarcodeHelper.MaxStoredLength} حرفاً).");
        // المنتجات مشتركة على الشركة — لا تُقيَّد بـ BranchId
        _ = _branchContext.HasWriteBranchContext;

        if (barcode is not null)
            await EnsureBarcodeTokensAvailableAsync(context, barcode, excludeProductId: null);

        Product? softDeleted = null;
        if (barcode is not null)
        {
            var deletedCandidates = await context.Products
                .IgnoreQueryFilters()
                .Where(p => p.IsDeleted && p.Barcode != null)
                .OrderByDescending(p => p.DeletedAt)
                .Take(200)
                .ToListAsync();
            softDeleted = deletedCandidates.FirstOrDefault(p =>
                string.Equals(p.Barcode, barcode, StringComparison.OrdinalIgnoreCase)
                || ProductBarcodeHelper.SharesAnyToken(p.Barcode, ProductBarcodeHelper.Split(barcode)));
        }

        if (softDeleted is null
            && !await context.Products.AnyAsync(p => p.Name == name))
        {
            softDeleted = await context.Products
                .IgnoreQueryFilters()
                .Where(p => p.IsDeleted && p.Name == name)
                .OrderByDescending(p => p.DeletedAt)
                .FirstOrDefaultAsync();
        }

        if (softDeleted is not null)
        {
            softDeleted.RestoreFromSoftDelete(username);
            softDeleted.Name = name;
            softDeleted.Description = product.Description;
            softDeleted.Barcode = barcode;
            softDeleted.ScientificName = product.ScientificName;
            softDeleted.UsageInstructions = product.UsageInstructions;
            softDeleted.VehicleType = product.VehicleType;
            softDeleted.ChassisNumber = product.ChassisNumber;
            softDeleted.CarModel = product.CarModel;
            softDeleted.VehicleColor = product.VehicleColor;
            softDeleted.PassengerCount = product.PassengerCount;
            softDeleted.PlateNumber = product.PlateNumber;
            softDeleted.PlateType = product.PlateType;
            softDeleted.CategoryId = product.CategoryId;
            softDeleted.ShowInCashier = product.ShowInCashier;
            softDeleted.Weight = product.Weight;
            softDeleted.WeightUnit = product.WeightUnit;
            softDeleted.DiscountType = product.DiscountType;
            softDeleted.DiscountValue = product.DiscountValue;
            softDeleted.DiscountExpiresAt = product.DiscountExpiresAt;
            softDeleted.CustomFieldsJson = product.CustomFieldsJson;
            await context.SaveChangesAsync();
            await EnsureDefaultProductBranchAsync(context, softDeleted.Id);
            return softDeleted;
        }

        product.Name = name;
        product.Barcode = barcode;
        product.CreatedBy = username;
        product.CreatedAt = DateTime.UtcNow;
        await context.Products.AddAsync(product);
        await context.SaveChangesAsync();

        // ربط افتراضي بالفرع الرئيسي (أو الحالي) إن لم تُضبط الفروع من الواجهة بعد.
        await EnsureDefaultProductBranchAsync(context, product.Id);
        return product;
    }

    private static async Task EnsureDefaultProductBranchAsync(AppDbContext context, int productId)
    {
        if (await context.ProductBranches.AnyAsync(pb => pb.ProductId == productId))
            return;

        var mainId = await context.Branches.AsNoTracking()
            .Where(b => b.IsMain && b.IsActive)
            .Select(b => (int?)b.Id)
            .FirstOrDefaultAsync();
        if (mainId is null)
        {
            mainId = await context.Branches.AsNoTracking()
                .Where(b => b.IsActive)
                .OrderBy(b => b.Id)
                .Select(b => (int?)b.Id)
                .FirstOrDefaultAsync();
        }
        if (mainId is null) return;

        context.ProductBranches.Add(new ProductBranch
        {
            ProductId = productId,
            BranchId = mainId.Value,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();
    }

    public async Task<Product?> GetByIdAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.Products
            .Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task<(IEnumerable<Product> Items, int TotalCount)> GetPagedAsync(
        int page,
        int pageSize,
        int? categoryId = null,
        string? searchTerm = null,
        string? sizeName = null,
        string? colorName = null,
        bool? hasBatches = null,
        bool? hasBarcode = null,
        bool matchProductId = false)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var query = FilterProductList(
            context,
            context.Products.AsNoTracking().Include(p => p.Category),
            categoryId,
            searchTerm,
            sizeName,
            colorName,
            hasBatches,
            hasBarcode,
            matchProductId);

        var totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(p => p.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }

    public async Task<ProductExcelExportSnapshot> GetExcelExportSnapshotAsync(
        int? categoryId = null,
        string? searchTerm = null,
        string? sizeName = null,
        string? colorName = null,
        bool? hasBatches = null,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        var productsQuery = FilterProductList(
            context,
            context.Products.AsNoTracking(),
            categoryId,
            searchTerm,
            sizeName,
            colorName,
            hasBatches,
            hasBarcode: null,
            matchProductId: false);

        var productRows = await productsQuery
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.ScientificName,
                p.UsageInstructions,
                CategoryName = p.Category != null ? p.Category.Name : string.Empty,
                p.Barcode,
                p.Description,
                p.CreatedAt,
                p.ShowInCashier,
                p.VehicleType,
                p.ChassisNumber,
                p.CarModel,
                p.VehicleColor,
                p.PassengerCount,
                p.PlateNumber,
                p.PlateType
            })
            .ToListAsync(ct);
        progress?.Report(35);

        var products = productRows.Select(p => new ProductExcelExportProduct
        {
            Id = p.Id,
            Name = p.Name,
            ScientificName = p.ScientificName,
            UsageInstructions = p.UsageInstructions,
            CategoryName = p.CategoryName,
            Barcode = p.Barcode,
            Description = p.Description,
            CreatedAt = p.CreatedAt,
            ShowInCashier = p.ShowInCashier,
            VehicleType = p.VehicleType,
            ChassisNumber = p.ChassisNumber,
            CarModel = p.CarModel,
            VehicleColor = p.VehicleColor,
            PassengerCount = p.PassengerCount,
            PlateNumber = p.PlateNumber,
            PlateType = p.PlateType,
            Category = new ProductExcelExportCategory { Name = p.CategoryName }
        }).ToList();

        var warehouses = await context.Warehouses
            .AsNoTracking()
            .OrderBy(w => w.Name)
            .Select(w => new ProductExcelExportWarehouse { Id = w.Id, Name = w.Name })
            .ToListAsync(ct);

        var productIds = productsQuery.Select(p => p.Id);
        var stocks = await context.WarehouseStocks
            .AsNoTracking()
            .Where(s => productIds.Contains(s.ProductId))
            .Select(s => new ProductExcelExportStock
            {
                ProductId = s.ProductId,
                WarehouseId = s.WarehouseId,
                Quantity = s.Quantity
            })
            .ToListAsync(ct);
        progress?.Report(60);

        var pricingTypes = await context.PricingTypes
            .AsNoTracking()
            .Where(t => t.IsActive)
            .OrderByDescending(t => t.IsDefault)
            .ThenBy(t => t.Name)
            .Select(t => new ProductExcelExportPricingType { Id = t.Id, Name = t.Name })
            .ToListAsync(ct);

        var prices = await context.ProductPrices
            .AsNoTracking()
            .Where(p => productIds.Contains(p.ProductId))
            .OrderBy(p => p.Id)
            .Select(p => new ProductExcelExportPrice
            {
                Id = p.Id,
                ProductId = p.ProductId,
                PricingTypeId = p.PricingTypeId,
                SalePrice = p.SalePrice,
                SalePriceUsd = p.SalePriceUsd,
                PurchasePrice = p.PurchasePrice,
                PurchasePriceUsd = p.PurchasePriceUsd
            })
            .ToListAsync(ct);
        progress?.Report(85);

        return new ProductExcelExportSnapshot
        {
            Products = products,
            Warehouses = warehouses,
            Stocks = stocks,
            PricingTypes = pricingTypes,
            Prices = prices
        };
    }

    public async Task<(int Total, int WithBarcode, int WithoutBarcode)> GetBarcodePrintingStatsAsync(
        int? categoryId = null,
        CancellationToken ct = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        var query = context.Products.AsNoTracking().AsQueryable();

        if (_branchContext.CurrentBranchId is int currentBranchId && !_branchContext.IsAllBranchesMode)
            query = ApplyVisibleInBranchFilter(query, context, currentBranchId);

        if (categoryId.HasValue)
            query = query.Where(p => p.CategoryId == categoryId.Value);

        var total = await query.CountAsync(ct);
        var withBarcode = await query.CountAsync(p => p.Barcode != null && p.Barcode != "", ct);
        return (total, withBarcode, total - withBarcode);
    }

    public async Task UpdateAsync(Product product)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var existing = await context.Products
            .FirstOrDefaultAsync(p => p.Id == product.Id)
            ?? throw new InvalidOperationException("المنتج غير موجود");

        var barcode = ProductBarcodeHelper.Normalize(product.Barcode);
        if (barcode is not null && !ProductBarcodeHelper.IsWithinLength(barcode))
            throw new InvalidOperationException(
                $"حقل الباركود (انفاركار ماكس) يتجاوز الحد الأقصى ({ProductBarcodeHelper.MaxStoredLength} حرفاً).");
        if (barcode is not null)
            await EnsureBarcodeTokensAvailableAsync(context, barcode, excludeProductId: existing.Id);

        existing.Name = product.Name;
        existing.Barcode = barcode;
        existing.ScientificName = product.ScientificName;
        existing.UsageInstructions = product.UsageInstructions;
        existing.Description = product.Description;
        existing.CategoryId = product.CategoryId;
        existing.ShowInCashier = product.ShowInCashier;
        existing.Weight = product.Weight;
        existing.WeightUnit = product.WeightUnit;
        existing.DiscountType = product.DiscountType;
        existing.DiscountValue = product.DiscountValue;
        existing.DiscountExpiresAt = product.DiscountExpiresAt;
        existing.CustomFieldsJson = product.CustomFieldsJson;
        existing.VehicleType = product.VehicleType;
        existing.ChassisNumber = product.ChassisNumber;
        existing.CarModel = product.CarModel;
        existing.VehicleColor = product.VehicleColor;
        existing.PassengerCount = product.PassengerCount;
        existing.PlateNumber = product.PlateNumber;
        existing.PlateType = product.PlateType;
        existing.UpdatedBy = _currentUserService.Username;
        existing.UpdatedAt = DateTime.UtcNow;

        await context.SaveChangesAsync();
    }

    public async Task SetShowInCashierAsync(int productId, bool showInCashier, CancellationToken ct = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        var existing = await context.Products.FirstOrDefaultAsync(p => p.Id == productId, ct)
            ?? throw new InvalidOperationException("المنتج غير موجود");

        if (existing.ShowInCashier == showInCashier)
            return;

        existing.ShowInCashier = showInCashier;
        existing.UpdatedBy = _currentUserService.Username;
        existing.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(ct);
    }

    public async Task ApplyDiscountToProductsAsync(
        IEnumerable<int> productIds,
        DiscountType discountType,
        decimal discountValue,
        DateTime? discountExpiresAt)
    {
        var ids = productIds.Distinct().ToList();
        if (ids.Count == 0) return;

        await using var context = await _contextFactory.CreateDbContextAsync();
        var products = await context.Products.Where(p => ids.Contains(p.Id)).ToListAsync();
        var username = _currentUserService.Username;
        var now = DateTime.UtcNow;

        foreach (var product in products)
        {
            product.DiscountType = discountType;
            product.DiscountValue = discountType == DiscountType.None ? 0m : Math.Max(0m, discountValue);
            product.DiscountExpiresAt = discountType == DiscountType.None ? null : discountExpiresAt;
            product.UpdatedBy = username;
            product.UpdatedAt = now;
        }

        await context.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var product = await context.Products.FindAsync(id);
        if (product is null) return;

        product.MarkSoftDeleted(_currentUserService.Username);
        await context.SaveChangesAsync();
    }

    public async Task<Product?> GetByBarcodeAsync(string barcode)
    {
        if (string.IsNullOrWhiteSpace(barcode))
            return null;

        await using var context = await _contextFactory.CreateDbContextAsync();
        return await context.Products
            .Include(p => p.Category)
            .FirstOrDefaultAsync(ProductBarcodeHelper.MatchesExpression(barcode));
    }

    /// <summary>يمنع تكرار أي باركود فرعي بين المنتجات النشطة.</summary>
    private static async Task EnsureBarcodeTokensAvailableAsync(
        AppDbContext context,
        string normalizedBarcode,
        int? excludeProductId)
    {
        var tokens = ProductBarcodeHelper.Split(normalizedBarcode);
        if (tokens.Count == 0)
            return;

        foreach (var token in tokens)
        {
            var query = context.Products.AsNoTracking().AsQueryable();
            if (excludeProductId is not null)
                query = query.Where(p => p.Id != excludeProductId.Value);

            var conflictName = await query
                .Where(ProductBarcodeHelper.MatchesExpression(token))
                .Select(p => p.Name)
                .FirstOrDefaultAsync();

            if (conflictName is not null)
            {
                throw new InvalidOperationException(
                    $"الباركود «{token}» مستخدم مسبقاً في المنتج: {conflictName}");
            }
        }
    }

    public async Task<IEnumerable<Product>> SearchByNameAsync(string name)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var term = name.Trim();
        var plateType = AlMuhasib.Core.Helpers.VehiclePlateTypeHelper.Parse(term);
        return await context.Products
            .Include(p => p.Category)
            .Where(p => p.Name.Contains(term)
                        || (p.ScientificName != null && p.ScientificName.Contains(term))
                        || (p.Barcode != null && p.Barcode.Contains(term))
                        || (p.VehicleType != null && p.VehicleType.Contains(term))
                        || (p.ChassisNumber != null && p.ChassisNumber.Contains(term))
                        || (p.VehicleColor != null && p.VehicleColor.Contains(term))
                        || (p.PlateNumber != null && p.PlateNumber.Contains(term))
                        || (p.PassengerCount != null && p.PassengerCount.ToString()!.Contains(term))
                        || (plateType != AlMuhasib.Core.Enums.VehiclePlateType.None && p.PlateType == plateType))
            .Take(20)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<int>> GetBranchIdsForProductAsync(int productId, CancellationToken ct = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        return await context.ProductBranches.AsNoTracking()
            .Where(pb => pb.ProductId == productId)
            .Select(pb => pb.BranchId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyDictionary<int, string>> GetBranchNamesByProductIdsAsync(
        IEnumerable<int> productIds,
        CancellationToken ct = default)
    {
        var ids = productIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<int, string>();

        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        var rows = await context.ProductBranches.AsNoTracking()
            .Where(pb => ids.Contains(pb.ProductId))
            .Select(pb => new { pb.ProductId, pb.Branch.Name, pb.Branch.IsMain })
            .ToListAsync(ct);

        return rows
            .GroupBy(r => r.ProductId)
            .ToDictionary(
                g => g.Key,
                g => string.Join(" · ", g.OrderByDescending(x => x.IsMain).ThenBy(x => x.Name).Select(x => x.Name)));
    }

    public async Task SetProductBranchesAsync(
        int productId,
        IEnumerable<int> branchIds,
        CancellationToken ct = default)
    {
        var ids = branchIds.Distinct().Where(id => id > 0).ToList();
        if (ids.Count == 0)
            throw new InvalidOperationException("يجب اختيار فرع واحد على الأقل للمنتج");

        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        var productExists = await context.Products.AnyAsync(p => p.Id == productId, ct);
        if (!productExists)
            throw new InvalidOperationException("المنتج غير موجود");

        var validBranchIds = await context.Branches.AsNoTracking()
            .Where(b => ids.Contains(b.Id) && b.IsActive)
            .Select(b => b.Id)
            .ToListAsync(ct);
        if (validBranchIds.Count == 0)
            throw new InvalidOperationException("لا يوجد فرع نشط صالح من الفروع المختارة");

        var existing = await context.ProductBranches.Where(pb => pb.ProductId == productId).ToListAsync(ct);
        context.ProductBranches.RemoveRange(existing);

        var now = DateTime.UtcNow;
        foreach (var branchId in validBranchIds)
        {
            context.ProductBranches.Add(new ProductBranch
            {
                ProductId = productId,
                BranchId = branchId,
                CreatedAt = now
            });
        }

        // Touch product so Sync includes VisibleBranchSyncIds on next push.
        var product = await context.Products.FirstAsync(p => p.Id == productId, ct);
        product.UpdatedAt = now;

        await context.SaveChangesAsync(ct);
    }

    public async Task AddProductBranchesAsync(
        int productId,
        IEnumerable<int> branchIds,
        CancellationToken ct = default)
    {
        var ids = branchIds.Distinct().Where(id => id > 0).ToList();
        if (ids.Count == 0)
            return;

        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        var productExists = await context.Products.AnyAsync(p => p.Id == productId, ct);
        if (!productExists)
            throw new InvalidOperationException("المنتج غير موجود");

        var validBranchIds = await context.Branches.AsNoTracking()
            .Where(b => ids.Contains(b.Id) && b.IsActive)
            .Select(b => b.Id)
            .ToListAsync(ct);
        if (validBranchIds.Count == 0)
            return;

        var existingIds = await context.ProductBranches
            .Where(pb => pb.ProductId == productId)
            .Select(pb => pb.BranchId)
            .ToListAsync(ct);

        var toAdd = validBranchIds.Except(existingIds).ToList();
        if (toAdd.Count == 0)
            return;

        var now = DateTime.UtcNow;
        foreach (var branchId in toAdd)
        {
            context.ProductBranches.Add(new ProductBranch
            {
                ProductId = productId,
                BranchId = branchId,
                CreatedAt = now
            });
        }

        await context.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<Product>> GetVisibleInBranchAsync(int branchId, CancellationToken ct = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        // منتجات لها ربط بالفرع، أو بلا أي ربط (توافق مع بيانات قديمة قبل الجدول).
        return await ApplyVisibleInBranchFilter(
                context.Products.Include(p => p.Category),
                context,
                branchId)
            .OrderBy(p => p.Name)
            .ToListAsync(ct);
    }

    private IQueryable<Product> FilterProductList(
        AppDbContext context,
        IQueryable<Product> query,
        int? categoryId,
        string? searchTerm,
        string? sizeName,
        string? colorName,
        bool? hasBatches,
        bool? hasBarcode,
        bool matchProductId)
    {
        if (_branchContext.CurrentBranchId is int currentBranchId && !_branchContext.IsAllBranchesMode)
            query = ApplyVisibleInBranchFilter(query, context, currentBranchId);

        if (categoryId.HasValue)
            query = query.Where(p => p.CategoryId == categoryId.Value);

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            var plateType = VehiclePlateTypeHelper.Parse(term);
            int? productId = matchProductId && int.TryParse(term, out var parsedId) ? parsedId : null;
            query = query.Where(p =>
                p.Name.Contains(term) ||
                (p.Barcode != null && p.Barcode.Contains(term)) ||
                (p.ScientificName != null && p.ScientificName.Contains(term)) ||
                (p.Description != null && p.Description.Contains(term)) ||
                (p.VehicleType != null && p.VehicleType.Contains(term)) ||
                (p.ChassisNumber != null && p.ChassisNumber.Contains(term)) ||
                (p.VehicleColor != null && p.VehicleColor.Contains(term)) ||
                (p.PlateNumber != null && p.PlateNumber.Contains(term)) ||
                (p.PassengerCount != null && p.PassengerCount.ToString()!.Contains(term)) ||
                (plateType != VehiclePlateType.None && p.PlateType == plateType) ||
                (productId != null && p.Id == productId));
        }

        if (!string.IsNullOrWhiteSpace(sizeName))
        {
            var size = sizeName.Trim();
            query = query.Where(p => context.ProductSizes.Any(s =>
                s.ProductId == p.Id && s.SizeName == size));
        }

        if (!string.IsNullOrWhiteSpace(colorName))
        {
            var color = colorName.Trim();
            query = query.Where(p => context.ProductColors.Any(c =>
                c.ProductId == p.Id && c.ColorName == color));
        }

        if (hasBatches == true)
            query = query.Where(p => context.ProductBatches.Any(b => b.ProductId == p.Id));

        if (hasBarcode == true)
            query = query.Where(p => p.Barcode != null && p.Barcode != "");
        else if (hasBarcode == false)
            query = query.Where(p => p.Barcode == null || p.Barcode == "");

        return query;
    }

    /// <summary>منتجات مربوطة بالفرع، أو بلا أي ربط (توافق قديم).</summary>
    private static IQueryable<Product> ApplyVisibleInBranchFilter(
        IQueryable<Product> query,
        AppDbContext context,
        int branchId) =>
        query.Where(p =>
            context.ProductBranches.Any(pb => pb.ProductId == p.Id && pb.BranchId == branchId)
            || !context.ProductBranches.Any(pb => pb.ProductId == p.Id));

    public async Task<IReadOnlyList<Product>> GetVisibleInCurrentBranchAsync(CancellationToken ct = default)
    {
        if (_branchContext.CurrentBranchId is int bid)
            return await GetVisibleInBranchAsync(bid, ct);

        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        return await context.Products
            .Include(p => p.Category)
            .OrderBy(p => p.Name)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Product>> GetPosCatalogAsync(CancellationToken ct = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        IQueryable<Product> query = context.Products.AsNoTracking();
        if (_branchContext.CurrentBranchId is int branchId)
            query = ApplyVisibleInBranchFilter(query, context, branchId);

        return await query
            .OrderBy(p => p.Name)
            .Select(p => new Product
            {
                Id = p.Id,
                Name = p.Name,
                Barcode = p.Barcode,
                ScientificName = p.ScientificName,
                UsageInstructions = p.UsageInstructions,
                CategoryId = p.CategoryId,
                ShowInCashier = p.ShowInCashier,
                Weight = p.Weight,
                WeightUnit = p.WeightUnit,
                DiscountType = p.DiscountType,
                DiscountValue = p.DiscountValue,
                DiscountExpiresAt = p.DiscountExpiresAt,
                VehicleType = p.VehicleType,
                ChassisNumber = p.ChassisNumber,
                CarModel = p.CarModel,
                VehicleColor = p.VehicleColor,
                PassengerCount = p.PassengerCount,
                PlateNumber = p.PlateNumber,
                PlateType = p.PlateType
            })
            .ToListAsync(ct);
    }

    public async Task<(IReadOnlyList<(int Id, string Name)> Items, int TotalCount)> GetVisibleNamesPagedAsync(
        int page,
        int pageSize,
        string? searchTerm = null,
        CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 50;

        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        IQueryable<Product> query = context.Products.AsNoTracking();

        if (_branchContext.CurrentBranchId is int branchId && !_branchContext.IsAllBranchesMode)
            query = ApplyVisibleInBranchFilter(query, context, branchId);

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(p =>
                p.Name.Contains(term) ||
                (p.Barcode != null && p.Barcode.Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var pageItems = await query
            .OrderBy(p => p.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new { p.Id, p.Name })
            .ToListAsync(ct);

        IReadOnlyList<(int Id, string Name)> items = pageItems
            .Select(p => (p.Id, p.Name))
            .ToList();

        return (items, totalCount);
    }

    public Task<IReadOnlyList<Product>> SearchVisibleLiteAsync(string term, int take = 30, CancellationToken ct = default) =>
        SearchProductsLiteAsync(term, take, restrictToCurrentBranch: true, categoryId: null, allowEmptyTerm: false, ct);

    public Task<IReadOnlyList<Product>> SearchCatalogLiteAsync(string term, int take = 30, CancellationToken ct = default) =>
        SearchProductsLiteAsync(term, take, restrictToCurrentBranch: false, categoryId: null, allowEmptyTerm: false, ct);

    public Task<IReadOnlyList<Product>> BrowseVisibleLiteAsync(
        string? term = null,
        int take = 80,
        int? categoryId = null,
        CancellationToken ct = default) =>
        SearchProductsLiteAsync(term, take, restrictToCurrentBranch: true, categoryId, allowEmptyTerm: true, ct);

    public async Task<IReadOnlyList<Product>> GetVisibleByIdsAsync(
        IEnumerable<int> productIds,
        CancellationToken ct = default)
    {
        var ids = productIds.Where(id => id > 0).Distinct().ToList();
        if (ids.Count == 0)
            return [];

        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        var rows = await ProjectLiteProducts(VisibleProducts(context).Where(p => ids.Contains(p.Id)))
            .ToListAsync(ct);
        return MapLiteProducts(rows);
    }

    private async Task<IReadOnlyList<Product>> SearchProductsLiteAsync(
        string? term,
        int take,
        bool restrictToCurrentBranch,
        int? categoryId,
        bool allowEmptyTerm,
        CancellationToken ct)
    {
        var needle = term?.Trim() ?? string.Empty;
        if (!allowEmptyTerm && needle.Length == 0)
            return [];

        take = Math.Clamp(take, 1, 150);
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        var query = restrictToCurrentBranch
            ? VisibleProducts(context)
            : context.Products.AsNoTracking();

        if (categoryId is int cid)
            query = query.Where(p => p.CategoryId == cid);

        if (needle.Length > 0)
        {
            query = query.Where(p =>
                p.Name.Contains(needle) ||
                (p.Barcode != null && p.Barcode.Contains(needle)) ||
                (p.ScientificName != null && p.ScientificName.Contains(needle)) ||
                (p.VehicleType != null && p.VehicleType.Contains(needle)) ||
                (p.ChassisNumber != null && p.ChassisNumber.Contains(needle)) ||
                (p.PlateNumber != null && p.PlateNumber.Contains(needle)) ||
                (p.VehicleColor != null && p.VehicleColor.Contains(needle)));
        }

        var rows = await ProjectLiteProducts(query.OrderBy(p => p.Name).Take(take))
            .ToListAsync(ct);
        return MapLiteProducts(rows);
    }

    private static IQueryable<LiteProductRow> ProjectLiteProducts(IQueryable<Product> query) =>
        query.Select(p => new LiteProductRow(
            p.Id,
            p.Name,
            p.Barcode,
            p.ScientificName,
            p.CategoryId,
            p.Weight,
            p.WeightUnit,
            p.DiscountType,
            p.DiscountValue,
            p.DiscountExpiresAt,
            p.VehicleType,
            p.ChassisNumber,
            p.CarModel,
            p.VehicleColor,
            p.PassengerCount,
            p.PlateNumber,
            p.PlateType));

    private static IReadOnlyList<Product> MapLiteProducts(IEnumerable<LiteProductRow> rows) =>
        rows.Select(p => new Product
        {
            Id = p.Id,
            Name = p.Name,
            Barcode = p.Barcode,
            ScientificName = p.ScientificName,
            CategoryId = p.CategoryId,
            Weight = p.Weight,
            WeightUnit = p.WeightUnit,
            DiscountType = p.DiscountType,
            DiscountValue = p.DiscountValue,
            DiscountExpiresAt = p.DiscountExpiresAt,
            VehicleType = p.VehicleType,
            ChassisNumber = p.ChassisNumber,
            CarModel = p.CarModel,
            VehicleColor = p.VehicleColor,
            PassengerCount = p.PassengerCount,
            PlateNumber = p.PlateNumber,
            PlateType = p.PlateType
        }).ToList();

    private readonly record struct LiteProductRow(
        int Id,
        string Name,
        string? Barcode,
        string? ScientificName,
        int CategoryId,
        decimal Weight,
        string? WeightUnit,
        DiscountType DiscountType,
        decimal DiscountValue,
        DateTime? DiscountExpiresAt,
        string? VehicleType,
        string? ChassisNumber,
        string? CarModel,
        string? VehicleColor,
        int? PassengerCount,
        string? PlateNumber,
        VehiclePlateType PlateType);

    public async Task<IReadOnlyList<Product>> GetVisibleIdentityAsync(CancellationToken ct = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        var rows = await VisibleProducts(context)
            .OrderBy(p => p.Name)
            .Select(p => new { p.Id, p.Name, p.Barcode })
            .ToListAsync(ct);

        return rows.Select(p => new Product { Id = p.Id, Name = p.Name, Barcode = p.Barcode }).ToList();
    }

    public async Task<(IReadOnlyList<ProductCatalogRow> Items, int TotalCount)> GetVisibleCatalogPageAsync(
        int page,
        int pageSize,
        string? searchTerm = null,
        IReadOnlyCollection<int>? categoryIds = null,
        CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 50;
        if (categoryIds is { Count: 0 })
            return ([], 0);

        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        var query = VisibleProducts(context);

        if (categoryIds is { Count: > 0 })
            query = query.Where(p => categoryIds.Contains(p.CategoryId));

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(p =>
                p.Name.Contains(term) ||
                (p.Barcode != null && p.Barcode.Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderBy(p => p.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Barcode,
                p.CategoryId,
                CategoryName = p.Category != null ? p.Category.Name : "—"
            })
            .ToListAsync(ct);

        IReadOnlyList<ProductCatalogRow> rows = items
            .Select(p => new ProductCatalogRow
            {
                Id = p.Id,
                Name = p.Name,
                Barcode = p.Barcode,
                CategoryId = p.CategoryId,
                CategoryName = p.CategoryName
            })
            .ToList();
        return (rows, totalCount);
    }

    private IQueryable<Product> VisibleProducts(AppDbContext context)
    {
        IQueryable<Product> query = context.Products.AsNoTracking();
        if (_branchContext.CurrentBranchId is int branchId && !_branchContext.IsAllBranchesMode)
            query = ApplyVisibleInBranchFilter(query, context, branchId);
        return query;
    }

    public async Task<bool> IsVisibleInBranchAsync(int productId, int branchId, CancellationToken ct = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        var hasAny = await context.ProductBranches.AnyAsync(pb => pb.ProductId == productId, ct);
        if (!hasAny)
            return true;
        return await context.ProductBranches.AnyAsync(
            pb => pb.ProductId == productId && pb.BranchId == branchId, ct);
    }

    public async Task UpsertWarehouseStocksAsync(
        int productId,
        IEnumerable<(int WarehouseId, decimal Quantity, decimal MinQuantity)> rows,
        CancellationToken ct = default)
    {
        var list = rows.ToList();
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        context.BypassBranchFilter = true;

        var productExists = await context.Products.AnyAsync(p => p.Id == productId, ct);
        if (!productExists)
            throw new InvalidOperationException("المنتج غير موجود");

        var warehouseIds = list.Select(r => r.WarehouseId).Distinct().ToList();
        var warehouses = await context.Warehouses.AsNoTracking()
            .Where(w => warehouseIds.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, ct);

        var existing = await context.WarehouseStocks
            .Where(s => s.ProductId == productId && warehouseIds.Contains(s.WarehouseId))
            .ToDictionaryAsync(s => s.WarehouseId, ct);

        var username = _currentUserService.Username ?? "system";
        var now = DateTime.UtcNow;

        foreach (var row in list)
        {
            if (!warehouses.TryGetValue(row.WarehouseId, out var warehouse))
                continue;

            var qty = row.Quantity < 0 ? 0 : row.Quantity;
            var minQty = row.MinQuantity < 0 ? 0 : row.MinQuantity;

            if (existing.TryGetValue(row.WarehouseId, out var stock))
            {
                // عند التعديل: حدّث الحد الأدنى دائماً؛ وحدّث الكمية فقط إن تغيّرت من الواجهة
                // (الكمية الحالية قد تتأثر بالفواتير — عند الإنشاء نضبط الافتتاحية).
                stock.MinQuantity = minQty;
                if (qty != stock.Quantity)
                {
                    // إن كانت الكمية السابقة صفراً نعتبرها كمية افتتاحية
                    if (stock.Quantity == 0 && qty > 0 && stock.OpeningQuantity == 0)
                        stock.OpeningQuantity = qty;
                    stock.Quantity = qty;
                }
                stock.UpdatedAt = now;
                stock.UpdatedBy = username;
            }
            else if (qty > 0 || minQty > 0)
            {
                await context.WarehouseStocks.AddAsync(new WarehouseStock
                {
                    WarehouseId = row.WarehouseId,
                    ProductId = productId,
                    BranchId = warehouse.BranchId,
                    Quantity = qty,
                    OpeningQuantity = qty,
                    UnitCost = 0,
                    MinQuantity = minQty,
                    CreatedAt = now,
                    CreatedBy = username
                }, ct);
            }
        }

        await context.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<(int WarehouseId, string WarehouseName, int BranchId, string BranchName, decimal Quantity, decimal MinQuantity, int? StockId)>>
        GetWarehouseStockRowsForBranchesAsync(int? productId, IEnumerable<int> branchIds, CancellationToken ct = default)
    {
        var ids = branchIds.Distinct().Where(id => id > 0).ToList();
        await using var context = await _contextFactory.CreateDbContextAsync(ct);
        context.BypassBranchFilter = true;

        var warehouses = await context.Warehouses.AsNoTracking()
            .Include(w => w.Branch)
            .Where(w => ids.Count == 0 || ids.Contains(w.BranchId))
            .OrderBy(w => w.Branch!.Name)
            .ThenBy(w => w.Name)
            .ToListAsync(ct);

        Dictionary<int, WarehouseStock> stocks = new();
        if (productId is int pid)
        {
            stocks = await context.WarehouseStocks.AsNoTracking()
                .Where(s => s.ProductId == pid)
                .ToDictionaryAsync(s => s.WarehouseId, ct);
        }

        return warehouses.Select(w =>
        {
            stocks.TryGetValue(w.Id, out var stock);
            return (
                w.Id,
                w.Name,
                w.BranchId,
                w.Branch?.Name ?? $"#{w.BranchId}",
                stock?.Quantity ?? 0m,
                stock?.MinQuantity ?? 0m,
                (int?)stock?.Id);
        }).ToList();
    }
}
