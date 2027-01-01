using AlMuhasib.Core.Models.Ux;

namespace AlMuhasib.Core.Interfaces.Services;

/// <summary>بوابة قراءة ميزات النظام — كل الميزات معطّلة افتراضياً.</summary>
public interface IFeatureFlagService
{
    BusinessFeatureFlags Current { get; }

    /// <summary>نظام الأقساط — مفعّل افتراضياً.</summary>
    bool Installments { get; }

    bool PurchaseReturns { get; }
    bool SalesReturns { get; }
    bool WarehouseTransfers { get; }
    bool UnitsOfMeasure { get; }
    bool MenuWeight { get; }
    bool ExpiryTracking { get; }
    bool SerialNumbers { get; }
    bool ProductPricingEnabled { get; }
    bool UpdateProductPriceOnPurchase { get; }
    bool UpdateSalePriceOnPurchase { get; }
    bool AddMissingProductsOnPurchase { get; }
    bool PurchaseExpenses { get; }
    bool AllocatePurchaseExpensesToProducts { get; }
    bool WhatsAppApiMessaging { get; }
    bool ProductDiscountEnabled { get; }
    bool LoyaltySystem { get; }
    bool ProductOffers { get; }
    bool TransportFees { get; }
    bool MultiCurrency { get; }
    bool WarehouseInvoiceAndDriver { get; }
    bool SalesRepresentatives { get; }
    bool DamageInvoices { get; }
    bool PriceQuotes { get; }
    bool TemplateMobileShop { get; }
    bool TemplateClothing { get; }
    bool TemplateConstruction { get; }
    bool TemplatePharmacy { get; }
    bool CarShowroom { get; }

    /// <summary>تسديد الفواتير الآجلة من تقارير المبيعات/المشتريات — مفعّل افتراضياً.</summary>
    bool SettleCreditInvoicesInReports { get; }

    /// <summary>توزيع أرباح المستثمرين بعد 15 يوماً من الإيداع — مفعّل افتراضياً.</summary>
    bool InvestorProfitEligibility15Days { get; }

    /// <summary>يجوز البيع بكميات بالسالب دون تحقق رصيد المخزن — معطّل افتراضياً.</summary>
    bool AllowNegativeStockSales { get; }

    /// <summary>قصة النشاط الشهرية — معطّلة افتراضياً.</summary>
    bool MonthlyBusinessStory { get; }

    /// <summary>الموارد البشرية — معطّلة افتراضياً.</summary>
    bool HrManagement { get; }

    /// <summary>أي قالب سوق مفعّل</summary>
    bool AnyMarketTemplateEnabled { get; }

    event EventHandler? FlagsChanged;
    void NotifyFlagsChanged();
}
