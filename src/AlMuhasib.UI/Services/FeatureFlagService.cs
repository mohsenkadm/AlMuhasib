using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.Ux;
using AlMuhasib.UI.Helpers;

namespace AlMuhasib.UI.Services;

/// <summary>
/// بوابة قراءة الميزات. بعد تحميل SharedFeatureSettings تصبح قاعدة البيانات المصدر الأساسي؛
/// التفضيلات المحلية تُستخدم كـ fallback قبل الجاهزية وكـ Cache مرآة فقط.
/// </summary>
public sealed class FeatureFlagService : IFeatureFlagService
{
    private readonly IUserPreferencesService _preferences;
    private readonly ISharedFeatureSettingsService _shared;

    public FeatureFlagService(
        IUserPreferencesService preferences,
        ISharedFeatureSettingsService shared)
    {
        _preferences = preferences;
        _shared = shared;
        _shared.Changed += (_, _) => NotifyFlagsChanged();
    }

    public BusinessFeatureFlags Current =>
        _shared.IsReady ? _shared.Flags : _preferences.Current.FeatureFlags;

    public bool Installments => Current.Installments;
    public bool PurchaseReturns => Current.PurchaseReturns;
    public bool SalesReturns => Current.SalesReturns;
    public bool WarehouseTransfers => Current.WarehouseTransfers;
    public bool UnitsOfMeasure => Current.UnitsOfMeasure;
    public bool MenuWeight => Current.MenuWeight;
    public bool ExpiryTracking => Current.ExpiryTracking;
    public bool SerialNumbers => Current.SerialNumbers;
    public bool ProductPricingEnabled => Current.ProductPricingEnabled;
    public bool UpdateProductPriceOnPurchase => Current.UpdateProductPriceOnPurchase;
    public bool UpdateSalePriceOnPurchase => Current.UpdateSalePriceOnPurchase;
    public bool AddMissingProductsOnPurchase => Current.AddMissingProductsOnPurchase;
    public bool PurchaseExpenses => Current.PurchaseExpenses;
    public bool AllocatePurchaseExpensesToProducts => Current.AllocatePurchaseExpensesToProducts;
    public bool WhatsAppApiMessaging => Current.WhatsAppApiMessaging;
    public bool ProductDiscountEnabled => Current.ProductDiscountEnabled;
    public bool LoyaltySystem => Current.LoyaltySystem;
    public bool ProductOffers => Current.ProductOffers;
    public bool TransportFees => Current.TransportFees;
    public bool MultiCurrency => Current.MultiCurrency;
    public bool WarehouseInvoiceAndDriver => Current.WarehouseInvoiceAndDriver;
    public bool SalesRepresentatives => Current.SalesRepresentatives;
    public bool DamageInvoices => Current.DamageInvoices;
    public bool PriceQuotes => Current.PriceQuotes;
    public bool TemplateMobileShop => Current.TemplateMobileShop;
    public bool TemplateClothing => Current.TemplateClothing;
    public bool TemplateConstruction => Current.TemplateConstruction;
    public bool TemplatePharmacy => Current.TemplatePharmacy;
    public bool CarShowroom => Current.CarShowroom;
    public bool SettleCreditInvoicesInReports => Current.SettleCreditInvoicesInReports;
    public bool InvestorProfitEligibility15Days => Current.InvestorProfitEligibility15Days;
    public bool AllowNegativeStockSales => Current.AllowNegativeStockSales;
    public bool MonthlyBusinessStory => Current.MonthlyBusinessStory;
    public bool HrManagement => Current.HrManagement;

    public bool AnyMarketTemplateEnabled =>
        TemplateMobileShop || TemplateClothing || TemplateConstruction || TemplatePharmacy || CarShowroom;

    public event EventHandler? FlagsChanged;

    public void NotifyFlagsChanged() =>
        FeatureUiRefresh.Invoke(() => FlagsChanged?.Invoke(this, EventArgs.Empty));
}
