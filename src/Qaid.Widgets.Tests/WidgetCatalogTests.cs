using Xunit;
using Qaid.Widgets.Catalog;
using Qaid.Widgets.Config;
using Qaid.Widgets.Data;
using Qaid.Widgets.Models;
using Qaid.Widgets.Permissions;
using Qaid.Widgets.Presentation;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;

namespace Qaid.Widgets.Tests;

public class WidgetCatalogTests
{
    [Fact]
    public void Catalog_ContainsAllRequestedWidgets()
    {
        Assert.Equal(51, WidgetCatalog.All.Count);
        Assert.Equal(31, WidgetCatalog.All.Count(w => w.Kind == WidgetKind.Shortcuts));
        Assert.NotNull(WidgetCatalog.Find(WidgetIds.TodaySales));
        Assert.NotNull(WidgetCatalog.Find(WidgetIds.ProfitLossSummary));
        Assert.NotNull(WidgetCatalog.Find(WidgetIds.DueFollowUps));
        Assert.NotNull(WidgetCatalog.Find(WidgetIds.ShortcutPos));
        Assert.NotNull(WidgetCatalog.Find(WidgetIds.ShortcutDashboard));
        Assert.NotNull(WidgetCatalog.Find(WidgetIds.ShortcutSalesReport));
        Assert.NotNull(WidgetCatalog.Find(WidgetIds.ShortcutCustomerStatement));
        Assert.All(WidgetCatalog.All.Where(w => w.Kind == WidgetKind.Shortcuts), def =>
        {
            Assert.False(string.IsNullOrWhiteSpace(def.TargetScreen));
            var size = WidgetMetrics.GetSize(WidgetConfigStore.CreateInstance(def.Id, 0, 0, 0));
            Assert.True(size.Width <= 128);
            Assert.True(size.Height <= 148);
        });
        Assert.All(WidgetCatalog.GalleryGroups, group =>
            Assert.Contains(WidgetCatalog.All, def => WidgetCatalog.MatchesGalleryGroup(def, group)));
    }

    [Fact]
    public void PercentChange_MatchesDashboardStyle()
    {
        Assert.Equal(0, WidgetFormat.PercentChange(0, 0));
        Assert.Equal(100, WidgetFormat.PercentChange(50, 0));
        Assert.Equal(50.0m, WidgetFormat.PercentChange(150, 100));
    }

    [Fact]
    public void PermissionGate_HidesProfitWithoutReports()
    {
        var gate = new WidgetPermissionGate(UserRole.Cashier, [
            new Permission { ScreenName = "CashierPos", CanView = true }
        ]);
        Assert.False(gate.CanAccess(WidgetCatalog.Find(WidgetIds.TodayNetProfit)!));
        Assert.True(gate.CanAccess(WidgetCatalog.Find(WidgetIds.ShortcutPos)!));
    }

    [Fact]
    public void ConfigStore_RoundTripsPerUserLayout()
    {
        var store = new WidgetConfigStore();
        var userId = 900001;
        var path = WidgetPaths.LayoutFile(userId);
        try
        {
            var layout = store.LoadOrCreate(userId, "tester");
            layout.Widgets.Add(WidgetConfigStore.CreateInstance(WidgetIds.TodaySales, 0, 40, 40));
            store.Save(layout);

            var loaded = store.LoadOrCreate(userId, "tester");
            Assert.Single(loaded.Widgets);
            Assert.Equal(WidgetIds.TodaySales, loaded.Widgets[0].WidgetId);
            Assert.True(loaded.Widgets[0].ShowTitle);
            Assert.True(loaded.Widgets[0].ShowChart);
            Assert.Equal(WidgetDisplayStyle.Fluent, loaded.Widgets[0].DisplayStyle);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void DesignPreview_IsClearlyMarkedAndSeparateFromLiveResolve()
    {
        var def = WidgetCatalog.Find(WidgetIds.TodaySales)!;
        var preview = WidgetPreviewFactory.DesignPreview(def);
        Assert.True(WidgetPreviewFactory.IsDesignPreview(preview));

        var live = new WidgetSnapshot { WidgetId = def.Id, Title = def.Title, PrimaryText = "10", SecondaryText = "مبيعات اليوم" };
        var resolved = WidgetPreviewFactory.Resolve(def, new Dictionary<string, WidgetSnapshot> { [def.Id] = live });
        Assert.False(WidgetPreviewFactory.IsDesignPreview(resolved));
        Assert.Equal("10", resolved.PrimaryText);
    }

    [Fact]
    public void ClampToCanvas_AllowsAnyInBoundsPositionIncludingOverlap()
    {
        var clamped = WidgetLayoutMath.ClampToCanvas(1800, 900, 312, 196, 1920, 1040);
        Assert.Equal(1608, clamped.X);
        Assert.Equal(844, clamped.Y);

        var free = WidgetLayoutMath.ClampToCanvas(420, 260, 312, 196, 1920, 1040);
        Assert.Equal(420, free.X);
        Assert.Equal(260, free.Y);
    }

    [Fact]
    public void SnapToIconGrid_LinesIconsUpOnTheHomeGrid()
    {
        var snapped = WidgetLayoutMath.SnapToIconGrid(47, 91, 112, 132, 1920, 1040);
        Assert.Equal(20, snapped.X);
        Assert.Equal(56, snapped.Y);

        var next = WidgetLayoutMath.SnapToIconGrid(160, 210, 112, 132, 1920, 1040);
        Assert.Equal(144, next.X);
        Assert.Equal(204, next.Y);
    }

    [Fact]
    public void DesktopBounds_ReturnsPositiveWorkArea()
    {
        var area = WidgetDesktopBounds.GetWorkArea(0);
        Assert.True(area.Width >= 640);
        Assert.True(area.Height >= 360);
    }
}
