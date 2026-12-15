using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core.Models;

/// <summary>بيانات تصدير إكسل المنتجات: صفوف خفيفة مع المخازن والأرصدة والأسعار.</summary>
public sealed class ProductExcelExportSnapshot
{
    public IReadOnlyList<ProductExcelExportProduct> Products { get; init; } = [];
    public IReadOnlyList<ProductExcelExportWarehouse> Warehouses { get; init; } = [];
    public IReadOnlyList<ProductExcelExportStock> Stocks { get; init; } = [];
    public IReadOnlyList<ProductExcelExportPricingType> PricingTypes { get; init; } = [];
    public IReadOnlyList<ProductExcelExportPrice> Prices { get; init; } = [];
}

public sealed class ProductExcelExportProduct
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? ScientificName { get; init; }
    public string? UsageInstructions { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public string? Barcode { get; init; }
    public string? Description { get; init; }
    public DateTime CreatedAt { get; init; }
    public bool ShowInCashier { get; init; }
    public string? VehicleType { get; init; }
    public string? ChassisNumber { get; init; }
    public string? CarModel { get; init; }
    public string? VehicleColor { get; init; }
    public int? PassengerCount { get; init; }
    public string? PlateNumber { get; init; }
    public VehiclePlateType PlateType { get; init; }
    public string BranchesDisplay { get; set; } = "—";
    public int AvailableSerialCount { get; set; }
    public ProductExcelExportCategory Category { get; init; } = new();
}

public sealed class ProductExcelExportCategory
{
    public string Name { get; init; } = string.Empty;
}

public sealed class ProductExcelExportWarehouse
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
}

public sealed class ProductExcelExportStock
{
    public int ProductId { get; init; }
    public int WarehouseId { get; init; }
    public decimal Quantity { get; init; }
}

public sealed class ProductExcelExportPricingType
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
}

public sealed class ProductExcelExportPrice
{
    public int Id { get; init; }
    public int ProductId { get; init; }
    public int PricingTypeId { get; init; }
    public decimal SalePrice { get; init; }
    public decimal SalePriceUsd { get; init; }
    public decimal PurchasePrice { get; init; }
    public decimal PurchasePriceUsd { get; init; }
}
