using System.Text.Json;
using AlMuhasib.Core.Models.Ux;
using Xunit;

namespace AlMuhasib.Core.Tests;

public class InterfaceExperienceLogicTests
{
    [Fact]
    public void New_user_needs_a_choice_and_defaults_to_advanced()
    {
        var prefs = new UserAppPreferences();

        Assert.True(InterfaceExperienceLogic.NeedsChoice(prefs, 7));
        Assert.Null(InterfaceExperienceLogic.Find(prefs, 7));
    }

    [Fact]
    public void Choice_is_stored_per_user_and_does_not_affect_others()
    {
        var prefs = new UserAppPreferences();

        InterfaceExperienceLogic.Choose(prefs, 3, InterfaceExperienceMode.Simple);
        InterfaceExperienceLogic.Choose(prefs, 8, InterfaceExperienceMode.Advanced);

        Assert.False(InterfaceExperienceLogic.NeedsChoice(prefs, 3));
        Assert.Equal(InterfaceExperienceMode.Simple, InterfaceExperienceLogic.Find(prefs, 3)!.Mode);
        Assert.Equal(InterfaceExperienceMode.Advanced, InterfaceExperienceLogic.Find(prefs, 8)!.Mode);
        Assert.True(InterfaceExperienceLogic.NeedsChoice(prefs, 4));
    }

    [Fact]
    public void Choosing_again_updates_the_same_profile()
    {
        var prefs = new UserAppPreferences();
        InterfaceExperienceLogic.Choose(prefs, 3, InterfaceExperienceMode.Simple);
        InterfaceExperienceLogic.Choose(prefs, 3, InterfaceExperienceMode.Advanced);

        Assert.Single(prefs.InterfaceProfiles);
        Assert.Equal(InterfaceExperienceMode.Advanced, prefs.InterfaceProfiles[0].Mode);
    }

    [Fact]
    public void Empty_saved_tiles_use_the_sixteen_accounting_pages_when_they_exist()
    {
        var resolved = InterfaceExperienceLogic.Resolve(
            saved: null,
            knownKeys: InterfaceExperienceLogic.DefaultPageKeys,
            fallbackKeys: ["Other:Page"]);

        Assert.Equal(InterfaceExperienceLogic.SlotCount, resolved.Count);
        Assert.Equal(InterfaceExperienceLogic.DefaultPageKeys, resolved.Select(t => t.PageKey).ToArray());
        Assert.All(resolved, tile => Assert.False(tile.IsEmpty));
        Assert.Equal("سند قبض", InterfaceExperienceLogic.SuggestedDisplayName(resolved[3].PageKey));
        Assert.Equal("سند صرف", InterfaceExperienceLogic.SuggestedDisplayName(resolved[4].PageKey));
        Assert.Equal("التقارير", InterfaceExperienceLogic.SuggestedDisplayName(resolved[12].PageKey));
    }

    [Fact]
    public void Missing_accounting_page_stays_an_empty_slot()
    {
        var known = InterfaceExperienceLogic.DefaultPageKeys.Where(k => !k.Contains("Employees", StringComparison.Ordinal)).ToArray();

        var resolved = InterfaceExperienceLogic.Resolve(null, known, []);

        Assert.True(resolved[15].IsEmpty);
        Assert.Equal("CustomersViewModel:Customers", resolved[6].PageKey);
    }

    [Fact]
    public void Other_systems_fall_back_to_their_own_pages()
    {
        var resolved = InterfaceExperienceLogic.Resolve(
            null,
            knownKeys: ["Hotel:Rooms", "Hotel:Guests"],
            fallbackKeys: ["Hotel:Rooms", "Hotel:Guests"]);

        Assert.Equal("Hotel:Rooms", resolved[0].PageKey);
        Assert.Equal("Hotel:Guests", resolved[1].PageKey);
        Assert.True(resolved[2].IsEmpty);
        Assert.Equal(16, resolved.Count);
    }

    [Fact]
    public void Unknown_saved_page_becomes_empty_without_shifting_neighbors()
    {
        var saved = new List<SimpleDashboardTilePreference>
        {
            new() { Slot = 0, PageKey = "SalesInvoiceViewModel:SaleInvoice" },
            new() { Slot = 1, PageKey = "Missing:Page" },
            new() { Slot = 2, PageKey = "CustomersViewModel:Customers", DisplayName = "  زبائني  " }
        };

        var resolved = InterfaceExperienceLogic.Resolve(
            saved,
            InterfaceExperienceLogic.DefaultPageKeys,
            []);

        Assert.Equal("SalesInvoiceViewModel:SaleInvoice", resolved[0].PageKey);
        Assert.True(resolved[1].IsEmpty);
        Assert.Equal("زبائني", resolved[2].DisplayName);
        Assert.True(resolved[3].IsEmpty);
    }

    [Fact]
    public void Move_reorders_slots_and_renumbers_them()
    {
        var tiles = InterfaceExperienceLogic.Resolve(
            null,
            InterfaceExperienceLogic.DefaultPageKeys,
            []).Select(InterfaceExperienceLogic.Copy).ToList();

        InterfaceExperienceLogic.Move(tiles, fromSlot: 0, toSlot: 2);

        Assert.Equal("PosQuickSaleViewModel:CashierPos", tiles[0].PageKey);
        Assert.Equal("PurchaseInvoiceViewModel:PurchaseInvoice", tiles[1].PageKey);
        Assert.Equal("SalesInvoiceViewModel:SaleInvoice", tiles[2].PageKey);
        Assert.Equal(Enumerable.Range(0, 16), tiles.Select(t => t.Slot));
    }

    [Fact]
    public void Profiles_round_trip_through_the_preferences_json()
    {
        var prefs = new UserAppPreferences();
        InterfaceExperienceLogic.Choose(prefs, 12, InterfaceExperienceMode.Simple);
        var profile = InterfaceExperienceLogic.Find(prefs, 12)!;
        profile.Tiles.Add(new SimpleDashboardTilePreference
        {
            Slot = 0,
            PageKey = "SalesInvoiceViewModel:SaleInvoice",
            DisplayName = "البيع",
            IconKind = "CashRegister",
            GradientStart = "#1565C0",
            GradientEnd = "#42A5F5"
        });

        var json = JsonSerializer.Serialize(prefs);
        var loaded = JsonSerializer.Deserialize<UserAppPreferences>(json);

        Assert.NotNull(loaded);
        var restored = InterfaceExperienceLogic.Find(loaded, 12);
        Assert.NotNull(restored);
        Assert.Equal(InterfaceExperienceMode.Simple, restored.Mode);
        Assert.True(restored.HasChosenInterfaceMode);
        Assert.Equal("البيع", restored.Tiles[0].DisplayName);
        Assert.True(InterfaceExperienceLogic.NeedsChoice(loaded, 99));
    }
}
