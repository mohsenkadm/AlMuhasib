using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.Ux;
using Microsoft.Extensions.Logging;

namespace AlMuhasib.UI.Services;

/// <summary>
/// Polling ذكي لـ SharedFeatureSettings — يتخطى العمل إن لم يتغيّر Revision.
/// لا يستهلك موارد عند الخمول أو قبل جاهزية القاعدة.
/// </summary>
public sealed class SharedFeatureSettingsPoller : IDisposable
{
    private readonly ISharedFeatureSettingsService _shared;
    private readonly IFeatureFlagService _featureFlags;
    private readonly IUserPreferencesService _preferences;
    private readonly ILogger<SharedFeatureSettingsPoller> _logger;
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;
    private bool _started;

    public SharedFeatureSettingsPoller(
        ISharedFeatureSettingsService shared,
        IFeatureFlagService featureFlags,
        IUserPreferencesService preferences,
        ILogger<SharedFeatureSettingsPoller> logger)
    {
        _shared = shared;
        _featureFlags = featureFlags;
        _preferences = preferences;
        _logger = logger;
    }

    public void Start()
    {
        if (_started)
            return;
        _started = true;
        _loop = Task.Run(() => RunAsync(_cts.Token));
    }

    private async Task RunAsync(CancellationToken ct)
    {
        // أول تأخير أطول بعد الإقلاع، ثم كل 20 ثانية.
        try { await Task.Delay(TimeSpan.FromSeconds(8), ct); }
        catch (OperationCanceledException) { return; }

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (_shared.IsReady)
                {
                    var changed = await _shared.TryRefreshAsync(ct);
                    if (changed)
                    {
                        MirrorToLocalCache(_shared.Current);
                        _featureFlags.NotifyFlagsChanged();
                        _logger.LogInformation(
                            "Shared feature settings refreshed from DB (Revision={Revision}).",
                            _shared.CurrentRevision);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "SharedFeatureSettings poll tick failed.");
            }

            try { await Task.Delay(TimeSpan.FromSeconds(20), ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private void MirrorToLocalCache(SharedFeatureSettingsPayload payload)
    {
        _preferences.Update(p =>
        {
            CopyFlags(payload.Flags, p.FeatureFlags);
            p.PosMinInstallmentAmount = payload.PosMinInstallmentAmount;
            p.Reminders.InstallmentRemindersEnabled = payload.InstallmentRemindersEnabled;
            p.WhatsAppApi.Provider = payload.WhatsAppApi.Provider;
            p.WhatsAppApi.BaseUrl = payload.WhatsAppApi.BaseUrl;
            p.WhatsAppApi.ApiKey = payload.WhatsAppApi.ApiKey;
            p.WhatsAppApi.InstanceId = payload.WhatsAppApi.InstanceId;
            p.WhatsAppApi.SenderId = payload.WhatsAppApi.SenderId;
        });
    }

    private static void CopyFlags(BusinessFeatureFlags src, BusinessFeatureFlags dst)
    {
        dst.Installments = src.Installments;
        dst.PurchaseReturns = src.PurchaseReturns;
        dst.SalesReturns = src.SalesReturns;
        dst.WarehouseTransfers = src.WarehouseTransfers;
        dst.UnitsOfMeasure = src.UnitsOfMeasure;
        dst.MenuWeight = src.MenuWeight;
        dst.ExpiryTracking = src.ExpiryTracking;
        dst.SerialNumbers = src.SerialNumbers;
        dst.ProductPricingEnabled = src.ProductPricingEnabled;
        dst.UpdateProductPriceOnPurchase = src.UpdateProductPriceOnPurchase;
        dst.UpdateSalePriceOnPurchase = src.UpdateSalePriceOnPurchase;
        dst.AddMissingProductsOnPurchase = src.AddMissingProductsOnPurchase;
        dst.PurchaseExpenses = src.PurchaseExpenses;
        dst.AllocatePurchaseExpensesToProducts = src.AllocatePurchaseExpensesToProducts;
        dst.WhatsAppApiMessaging = src.WhatsAppApiMessaging;
        dst.ProductDiscountEnabled = src.ProductDiscountEnabled;
        dst.LoyaltySystem = src.LoyaltySystem;
        dst.ProductOffers = src.ProductOffers;
        dst.TransportFees = src.TransportFees;
        dst.MultiCurrency = src.MultiCurrency;
        dst.WarehouseInvoiceAndDriver = src.WarehouseInvoiceAndDriver;
        dst.SalesRepresentatives = src.SalesRepresentatives;
        dst.DamageInvoices = src.DamageInvoices;
        dst.PriceQuotes = src.PriceQuotes;
        dst.TemplateMobileShop = src.TemplateMobileShop;
        dst.TemplateClothing = src.TemplateClothing;
        dst.TemplateConstruction = src.TemplateConstruction;
        dst.TemplatePharmacy = src.TemplatePharmacy;
        dst.CarShowroom = src.CarShowroom;
        dst.SettleCreditInvoicesInReports = src.SettleCreditInvoicesInReports;
        dst.InvestorProfitEligibility15Days = src.InvestorProfitEligibility15Days;
        dst.AllowNegativeStockSales = src.AllowNegativeStockSales;
        dst.MonthlyBusinessStory = src.MonthlyBusinessStory;
        dst.HrManagement = src.HrManagement;
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
