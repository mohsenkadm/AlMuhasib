using AlMuhasib.Core.Models.MonthlyBusinessStory;

namespace AlMuhasib.Core.Models.Ux;

/// <summary>
/// حمولة مرنة لإعدادات الميزات المشتركة المخزّنة في SharedFeatureSettings.SettingsJson.
/// </summary>
public sealed class SharedFeatureSettingsPayload
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    public BusinessFeatureFlags Flags { get; set; } = new();

    /// <summary>الحد الأدنى لمبلغ التقسيط من POS — إعداد عمل مشترك.</summary>
    public decimal PosMinInstallmentAmount { get; set; } = 50_000m;

    /// <summary>تفعيل تذكيرات الأقساط (صوت/بانر الجهاز يبقيان محليين).</summary>
    public bool InstallmentRemindersEnabled { get; set; } = true;

    /// <summary>إعدادات واتساب API المشتركة بين الحاسبات.</summary>
    public WhatsAppApiSettings WhatsAppApi { get; set; } = new();

    /// <summary>إعدادات قصة النشاط الدورية المشتركة.</summary>
    public MonthlyBusinessStoryOptions Story { get; set; } = new();

    public static SharedFeatureSettingsPayload FromLocal(
        BusinessFeatureFlags flags,
        decimal posMinInstallmentAmount,
        bool installmentRemindersEnabled,
        WhatsAppApiSettings? whatsAppApi,
        MonthlyBusinessStoryOptions? story = null) =>
        new()
        {
            Version = CurrentVersion,
            Flags = CloneFlags(flags),
            PosMinInstallmentAmount = posMinInstallmentAmount < 0 ? 0 : posMinInstallmentAmount,
            InstallmentRemindersEnabled = installmentRemindersEnabled,
            WhatsAppApi = CloneWhatsApp(whatsAppApi),
            Story = (story ?? new MonthlyBusinessStoryOptions()).Clone()
        };

    public SharedFeatureSettingsPayload Clone() => new()
    {
        Version = Version,
        Flags = CloneFlags(Flags),
        PosMinInstallmentAmount = PosMinInstallmentAmount,
        InstallmentRemindersEnabled = InstallmentRemindersEnabled,
        WhatsAppApi = CloneWhatsApp(WhatsAppApi),
        Story = (Story ?? new MonthlyBusinessStoryOptions()).Clone()
    };

    private static BusinessFeatureFlags CloneFlags(BusinessFeatureFlags source) => new()
    {
        Installments = source.Installments,
        PurchaseReturns = source.PurchaseReturns,
        SalesReturns = source.SalesReturns,
        WarehouseTransfers = source.WarehouseTransfers,
        UnitsOfMeasure = source.UnitsOfMeasure,
        MenuWeight = source.MenuWeight,
        ExpiryTracking = source.ExpiryTracking,
        SerialNumbers = source.SerialNumbers,
        ProductPricingEnabled = source.ProductPricingEnabled,
        UpdateProductPriceOnPurchase = source.UpdateProductPriceOnPurchase,
        UpdateSalePriceOnPurchase = source.UpdateSalePriceOnPurchase,
        AddMissingProductsOnPurchase = source.AddMissingProductsOnPurchase,
        PurchaseExpenses = source.PurchaseExpenses,
        AllocatePurchaseExpensesToProducts = source.AllocatePurchaseExpensesToProducts,
        WhatsAppApiMessaging = source.WhatsAppApiMessaging,
        ProductDiscountEnabled = source.ProductDiscountEnabled,
        LoyaltySystem = source.LoyaltySystem,
        ProductOffers = source.ProductOffers,
        TransportFees = source.TransportFees,
        MultiCurrency = source.MultiCurrency,
        WarehouseInvoiceAndDriver = source.WarehouseInvoiceAndDriver,
        SalesRepresentatives = source.SalesRepresentatives,
        DamageInvoices = source.DamageInvoices,
        PriceQuotes = source.PriceQuotes,
        TemplateMobileShop = source.TemplateMobileShop,
        TemplateClothing = source.TemplateClothing,
        TemplateConstruction = source.TemplateConstruction,
        TemplatePharmacy = source.TemplatePharmacy,
        CarShowroom = source.CarShowroom,
        SettleCreditInvoicesInReports = source.SettleCreditInvoicesInReports,
        InvestorProfitEligibility15Days = source.InvestorProfitEligibility15Days,
        AllowNegativeStockSales = source.AllowNegativeStockSales,
        MonthlyBusinessStory = source.MonthlyBusinessStory,
        HrManagement = source.HrManagement
    };

    private static WhatsAppApiSettings CloneWhatsApp(WhatsAppApiSettings? source) => new()
    {
        Provider = source?.Provider ?? WhatsAppApiProvider.UltraMsg,
        BaseUrl = source?.BaseUrl,
        ApiKey = source?.ApiKey,
        InstanceId = source?.InstanceId,
        SenderId = source?.SenderId
    };
}
