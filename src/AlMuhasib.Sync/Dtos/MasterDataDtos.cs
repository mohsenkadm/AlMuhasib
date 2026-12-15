using AlMuhasib.Core.Enums;

namespace AlMuhasib.Sync.Dtos;

/// <summary>سجل فرع على مستوى الشركة/المستأجر — BranchSyncId غير مستخدم (يُترك فارغاً).</summary>
public sealed class BranchSyncDto : SyncDtoBase
{
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public bool IsMain { get; set; }
}

public sealed class CategorySyncDto : SyncDtoBase
{
    public string Name { get; set; } = string.Empty;
    public bool ShowInCashier { get; set; } = true;
    public string? PosColorKey { get; set; }

    /// <summary>
    /// فروع ظهور الصنف. قائمة فارغة = ظاهر في كل الفروع (سلوك Desktop عند عدم وجود CategoryBranch).
    /// </summary>
    public List<Guid> VisibleBranchSyncIds { get; set; } = [];
}

public sealed class ProductSyncDto : SyncDtoBase
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Barcode { get; set; }
    public string? ScientificName { get; set; }
    public string? UsageInstructions { get; set; }
    public string? VehicleType { get; set; }
    public string? ChassisNumber { get; set; }
    public string? CarModel { get; set; }
    public string? VehicleColor { get; set; }
    public int? PassengerCount { get; set; }
    public string? PlateNumber { get; set; }
    public VehiclePlateType PlateType { get; set; }
    public Guid CategorySyncId { get; set; }
    public bool ShowInCashier { get; set; } = true;
    public decimal Weight { get; set; }
    public string? WeightUnit { get; set; }
    public DiscountType DiscountType { get; set; }
    public decimal DiscountValue { get; set; }
    public DateTime? DiscountExpiresAt { get; set; }

    /// <summary>
    /// فروع ظهور المنتج. قائمة فارغة = ظاهر في كل الفروع (سلوك Desktop عند عدم وجود ProductBranch).
    /// </summary>
    public List<Guid> VisibleBranchSyncIds { get; set; } = [];
}

public sealed class PricingTypeSyncDto : SyncDtoBase
{
    public string Name { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ProductPriceSyncDto : SyncDtoBase
{
    public Guid ProductSyncId { get; set; }
    public Guid PricingTypeSyncId { get; set; }
    public decimal SalePrice { get; set; }
    public decimal SalePriceUsd { get; set; }
    public decimal PurchasePrice { get; set; }
    public decimal PurchasePriceUsd { get; set; }
}

public sealed class BusinessSettingsSyncDto : SyncDtoBase
{
    public bool ProductPricingEnabled { get; set; }
    public bool UpdateProductPriceOnPurchase { get; set; }
    public bool PeriodLockEnabled { get; set; }
    public DateTime? LockedThroughDate { get; set; }
    public bool MultiCurrencyEnabled { get; set; }
}

public sealed class SharedFeatureSettingsSyncDto : SyncDtoBase
{
    public string SettingsJson { get; set; } = "{}";
    public long Revision { get; set; }
    public string? LastModifiedMachine { get; set; }
}

public sealed class WarehouseSyncDto : SyncDtoBase
{
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }
}

public sealed class CustomerSyncDto : SyncDtoBase
{
    public string Name { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? FileNumber { get; set; }
    public string? Notes { get; set; }
    public string? IdNumber { get; set; }
    public string? IdIssuer { get; set; }
    public decimal? MaxCreditLimit { get; set; }
}

public sealed class SupplierSyncDto : SyncDtoBase
{
    public string Name { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? Notes { get; set; }
}

public sealed class CashBoxSyncDto : SyncDtoBase
{
    public string Name { get; set; } = string.Empty;
    public decimal Balance { get; set; }
    public AccountingCurrency Currency { get; set; } = AccountingCurrency.IQD;
}

public sealed class BankAccountSyncDto : SyncDtoBase
{
    public string Name { get; set; } = string.Empty;
    public string? AccountNumber { get; set; }
    public decimal Balance { get; set; }
    public AccountingCurrency Currency { get; set; } = AccountingCurrency.IQD;
}

public sealed class ExchangeRateSyncDto : SyncDtoBase
{
    public DateTime RateDate { get; set; }
    public decimal UsdToIqd { get; set; }
    public string Notes { get; set; } = string.Empty;
}

public sealed class InvestorSyncDto : SyncDtoBase
{
    public string Name { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public decimal TotalDeposit { get; set; }
    public decimal OpeningBalance { get; set; }
    public decimal ProfitPercentage { get; set; }
}

public sealed class ExpenseTypeSyncDto : SyncDtoBase
{
    public string Name { get; set; } = string.Empty;
}

public sealed class PrintBrandingSettingsSyncDto : SyncDtoBase
{
    public string CompanyName { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string PhonePrimary { get; set; } = string.Empty;
    public string PhoneSecondary { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string CompanyIdNumber { get; set; } = string.Empty;
    public string CompanyIdIssuer { get; set; } = string.Empty;
    public bool ShowHeaderText { get; set; } = true;
    public bool ShowHeaderImage { get; set; }
    public byte[]? HeaderImageData { get; set; }
    public string? HeaderImageContentType { get; set; }
    public bool ShowFooterText { get; set; } = true;
    public string FooterText { get; set; } = string.Empty;
    public bool ShowFooterImage { get; set; }
    public byte[]? FooterImageData { get; set; }
    public string? FooterImageContentType { get; set; }
    public bool ShowThermalLogo { get; set; } = true;
    public byte[]? ThermalLogoData { get; set; }
    public string? ThermalLogoContentType { get; set; }
    public string ThermalNotes { get; set; } = string.Empty;
}

public sealed class WarehouseStockSyncDto : SyncDtoBase
{
    public Guid WarehouseSyncId { get; set; }
    public Guid ProductSyncId { get; set; }
    public decimal Quantity { get; set; }
    public decimal OpeningQuantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal MinQuantity { get; set; }
}
