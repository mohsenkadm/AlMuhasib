using System.Text.Json;
using AlMuhasib.Core.Models.MonthlyBusinessStory;
using AlMuhasib.Core.Models.Ux;
using Xunit;

namespace AlMuhasib.Core.Tests;

public class MonthlyBusinessStoryTests
{
    [Fact]
    public void Periods_Resolve_Month_Week_Year_With_Equal_Previous_Length()
    {
        var anchor = new DateTime(2026, 3, 18);

        var month = MonthlyBusinessStoryPeriodHelper.Resolve(StoryPeriodKind.Month, anchor);
        Assert.Equal(new DateTime(2026, 3, 1), month.From);
        Assert.Equal(new DateTime(2026, 3, 31), month.To);

        var week = MonthlyBusinessStoryPeriodHelper.Resolve(StoryPeriodKind.Week, anchor);
        Assert.Equal(new DateTime(2026, 3, 14), week.From);
        Assert.Equal(new DateTime(2026, 3, 20), week.To);

        var year = MonthlyBusinessStoryPeriodHelper.Resolve(StoryPeriodKind.Year, anchor);
        Assert.Equal(new DateTime(2026, 1, 1), year.From);
        Assert.Equal(new DateTime(2026, 12, 31), year.To);

        foreach (var current in new[] { month, week, year })
        {
            var previous = MonthlyBusinessStoryPeriodHelper.Previous(current);
            Assert.Equal(current.To - current.From, previous.To - previous.From);
            Assert.Equal(current.From.AddDays(-1), previous.To);
        }
    }

    [Theory]
    [InlineData(120, 100, 20)]
    [InlineData(80, 100, -20)]
    [InlineData(-50, -100, 50)]
    public void PercentChange_Uses_Absolute_Previous(
        decimal current,
        decimal previous,
        decimal expected)
    {
        Assert.Equal(expected, PercentChange.Calculate(current, previous));
        Assert.Null(PercentChange.Calculate(current, 0));
    }

    [Fact]
    public void Planner_Skips_Empty_Customer_And_Unauthorized_Profit_And_Includes_Healthy_Inventory()
    {
        var data = new MonthlyBusinessStoryAggregates
        {
            Title = "شهر آذار بالأرقام",
            HasProfitData = true,
            NetProfit = 1_000
        };

        var slides = MonthlyBusinessStorySlidePlanner.Plan(data, includeProfitAccess: false);

        Assert.DoesNotContain(slides, x => x.Kind == StorySlideKind.GoldenCustomer);
        Assert.DoesNotContain(slides, x => x.Kind == StorySlideKind.NetProfit);
        var inventory = Assert.IsType<InventorySlide>(
            Assert.Single(slides, x => x.Kind == StorySlideKind.Inventory));
        Assert.True(inventory.IsHealthy);
        Assert.Equal(StorySlideKind.Opening, slides.First().Kind);
        Assert.Equal(StorySlideKind.Closing, slides.Last().Kind);
    }

    [Fact]
    public void Best_Historical_Requires_Month_Period_And_At_Least_Three_Complete_Months()
    {
        var data = new MonthlyBusinessStoryAggregates
        {
            HasProfitData = true,
            NetProfit = 500,
            AllowBestHistoricalProfit = true,
            CompleteHistoricalMonthlyProfits = [100, 200]
        };

        var first = MonthlyBusinessStorySlidePlanner.Plan(data, true)
            .OfType<NetProfitSlide>()
            .Single();
        Assert.False(first.IsBestHistorical);

        data.CompleteHistoricalMonthlyProfits.Add(300);
        var second = MonthlyBusinessStorySlidePlanner.Plan(data, true)
            .OfType<NetProfitSlide>()
            .Single();
        Assert.True(second.IsBestHistorical);

        data.AllowBestHistoricalProfit = false;
        var yearSlide = MonthlyBusinessStorySlidePlanner.Plan(data, true)
            .OfType<NetProfitSlide>()
            .Single();
        Assert.False(yearSlide.IsBestHistorical);
    }

    [Fact]
    public void Debts_Message_Is_Gentle_When_Receivables_Rise()
    {
        var data = new MonthlyBusinessStoryAggregates
        {
            CurrentReceivables = 120,
            PreviousReceivables = 100,
            HasPreviousReceivablesComparison = true
        };

        var debts = MonthlyBusinessStorySlidePlanner.Plan(data, false)
            .OfType<DebtsSlide>()
            .Single();

        Assert.Contains("ارتفعت", debts.PositiveMessage);
        Assert.DoesNotContain("خطر", debts.PositiveMessage);
    }

    [Fact]
    public void Planner_Maps_Sales_And_Skips_Empty_Top_Products()
    {
        var data = new MonthlyBusinessStoryAggregates
        {
            NetSalesIqd = 1_000,
            PreviousNetSalesIqd = 800,
            InvoiceCount = 4,
            TopProducts = []
        };

        var slides = MonthlyBusinessStorySlidePlanner.Plan(data, false);
        var sales = Assert.IsType<TotalSalesSlide>(
            Assert.Single(slides, x => x.Kind == StorySlideKind.TotalSales));
        Assert.Equal(25m, sales.ChangePercent);
        Assert.DoesNotContain(slides, x => x.Kind == StorySlideKind.TopProducts);
    }

    [Fact]
    public void Loading_Skeleton_Has_At_Least_Two_Slides_And_Ends_With_Closing()
    {
        var skeleton = MonthlyBusinessStorySlidePlanner.CreateLoadingSkeleton(
            "محل", null, "شهر آذار", "01 — 31", includeProfitAccess: true);

        Assert.True(skeleton.Count >= 2);
        Assert.Equal(StorySlideKind.Opening, skeleton.First().Kind);
        Assert.Equal(StorySlideKind.Closing, skeleton.Last().Kind);
        Assert.Contains(skeleton, x => x.Kind == StorySlideKind.Purchases);
        Assert.Contains(skeleton, x => x.Kind == StorySlideKind.PeakHours);
        Assert.Contains(skeleton, x => x.Kind == StorySlideKind.NetProfit);

        var locked = MonthlyBusinessStorySlidePlanner.CreateLoadingSkeleton(
            "محل", null, "شهر آذار", "01 — 31", includeProfitAccess: false);
        Assert.DoesNotContain(locked, x => x.Kind == StorySlideKind.Purchases);
        Assert.DoesNotContain(locked, x => x.Kind == StorySlideKind.NetProfit);
        Assert.Contains(locked, x => x.Kind == StorySlideKind.PeakHours);
    }

    [Fact]
    public void Planner_Includes_Extra_Financial_Slides_Only_With_Access()
    {
        var data = new MonthlyBusinessStoryAggregates
        {
            TotalPurchasesIqd = 500,
            PurchaseInvoiceCount = 2,
            TotalExpenses = 120,
            TopExpenseType = "إيجار",
            HasCashFlowData = true,
            CashIncoming = 200,
            CashOutgoing = 80,
            PaymentCashSales = 300,
            PeakHours = [new NameAmountStoryItem { Name = "10 ص", Amount = 90 }]
        };

        var withoutAccess = MonthlyBusinessStorySlidePlanner.Plan(data, includeProfitAccess: false);
        Assert.DoesNotContain(withoutAccess, x => x.Kind == StorySlideKind.Purchases);
        Assert.DoesNotContain(withoutAccess, x => x.Kind == StorySlideKind.Expenses);
        Assert.Contains(withoutAccess, x => x.Kind == StorySlideKind.PeakHours);

        var withAccess = MonthlyBusinessStorySlidePlanner.Plan(data, includeProfitAccess: true);
        Assert.Contains(withAccess, x => x.Kind == StorySlideKind.Purchases);
        Assert.Contains(withAccess, x => x.Kind == StorySlideKind.Expenses);
        Assert.Contains(withAccess, x => x.Kind == StorySlideKind.CashFlow);
        Assert.Contains(withAccess, x => x.Kind == StorySlideKind.PaymentMix);
    }

    [Fact]
    public void Seen_Key_Uses_User_Period_And_Slide()
    {
        var key = MonthlyStorySeenKeys.Build(
            7, StoryPeriodKind.Month, new DateTime(2026, 3, 1), StorySlideKind.Opening);
        Assert.Equal("7:Month:2026-03:Opening", key);
    }

    [Fact]
    public void CloneFlags_And_Json_RoundTrip_Preserve_Story_Settings()
    {
        var payload = SharedFeatureSettingsPayload.FromLocal(
            new BusinessFeatureFlags { MonthlyBusinessStory = true },
            50_000,
            true,
            null,
            new MonthlyBusinessStoryOptions
            {
                AutoPlay = false,
                ReduceMotion = true,
                SlideDurationSeconds = 11,
                AllowExport = false,
                AutoShowOnMonthStart = true
            });

        var clone = payload.Clone();
        Assert.True(clone.Flags.MonthlyBusinessStory);
        Assert.False(clone.Story.AutoPlay);
        Assert.True(clone.Story.ReduceMotion);
        Assert.Equal(11, clone.Story.SlideDurationSeconds);

        var json = JsonSerializer.Serialize(payload);
        var roundTrip = JsonSerializer.Deserialize<SharedFeatureSettingsPayload>(json);

        Assert.NotNull(roundTrip);
        Assert.True(roundTrip!.Flags.MonthlyBusinessStory);
        Assert.False(roundTrip.Story.AllowExport);
        Assert.True(roundTrip.Story.AutoShowOnMonthStart);
    }
}
