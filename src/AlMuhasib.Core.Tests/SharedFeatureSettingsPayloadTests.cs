using AlMuhasib.Core.Models.Ux;
using AlMuhasib.Core.Models.MonthlyBusinessStory;
using System.Text.Json;
using Xunit;

namespace AlMuhasib.Core.Tests;

public class SharedFeatureSettingsPayloadTests
{
    [Fact]
    public void FromLocal_Preserves_FeatureFlags_And_SharedFields()
    {
        var flags = new BusinessFeatureFlags
        {
            Installments = true,
            SalesReturns = true,
            MultiCurrency = true,
            AllowNegativeStockSales = true,
            MonthlyBusinessStory = true
        };
        var whats = new WhatsAppApiSettings
        {
            Provider = WhatsAppApiProvider.UltraMsg,
            ApiKey = "key",
            InstanceId = "inst"
        };

        var payload = SharedFeatureSettingsPayload.FromLocal(
            flags,
            75_000m,
            true,
            whats,
            new MonthlyBusinessStoryOptions
            {
                ReduceMotion = true,
                SlideDurationSeconds = 9,
                AutoShowOnMonthStart = true
            });
        var clone = payload.Clone();

        Assert.True(clone.Flags.SalesReturns);
        Assert.True(clone.Flags.MultiCurrency);
        Assert.Equal(75_000m, clone.PosMinInstallmentAmount);
        Assert.True(clone.InstallmentRemindersEnabled);
        Assert.Equal("key", clone.WhatsAppApi.ApiKey);
        Assert.Equal("inst", clone.WhatsAppApi.InstanceId);
        Assert.True(clone.Flags.MonthlyBusinessStory);
        Assert.True(clone.Story.ReduceMotion);
        Assert.Equal(9, clone.Story.SlideDurationSeconds);
        Assert.True(clone.Story.AutoShowOnMonthStart);
    }

    [Fact]
    public void Json_RoundTrip_Keeps_Values()
    {
        var payload = SharedFeatureSettingsPayload.FromLocal(
            new BusinessFeatureFlags
            {
                WarehouseTransfers = true,
                PriceQuotes = true,
                MonthlyBusinessStory = true
            },
            10_000m,
            false,
            new WhatsAppApiSettings { Provider = WhatsAppApiProvider.MetaCloud, ApiKey = "t" },
            new MonthlyBusinessStoryOptions { AutoPlay = false, AllowExport = false });

        var json = JsonSerializer.Serialize(payload);
        var back = JsonSerializer.Deserialize<SharedFeatureSettingsPayload>(json);

        Assert.NotNull(back);
        Assert.True(back!.Flags.WarehouseTransfers);
        Assert.True(back.Flags.PriceQuotes);
        Assert.Equal(10_000m, back.PosMinInstallmentAmount);
        Assert.False(back.InstallmentRemindersEnabled);
        Assert.Equal(WhatsAppApiProvider.MetaCloud, back.WhatsAppApi.Provider);
        Assert.True(back.Flags.MonthlyBusinessStory);
        Assert.False(back.Story.AutoPlay);
        Assert.False(back.Story.AllowExport);
    }
}
