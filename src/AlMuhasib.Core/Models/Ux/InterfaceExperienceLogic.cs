namespace AlMuhasib.Core.Models.Ux;

/// <summary>
/// قواعد نمط الواجهة ولوحة المربعات. لا تعرف صفحات WPF؛ المفاتيح نصوص ثابتة تطابق كتالوج الواجهة.
/// </summary>
public static class InterfaceExperienceLogic
{
    public const int SlotCount = 16;

    /// <summary>المفاتيح الافتراضية للصفحات المحاسبية الموجودة فعلياً. الصيغة: TypeName:ScreenName[:Variant].</summary>
    public static readonly string[] DefaultPageKeys =
    [
        "SalesInvoiceViewModel:SaleInvoice",
        "PosQuickSaleViewModel:CashierPos",
        "PurchaseInvoiceViewModel:PurchaseInvoice",
        "VouchersViewModel:Vouchers:Receipt",
        "VouchersViewModel:Vouchers:Payment",
        "ProductsViewModel:Products",
        "CustomersViewModel:Customers",
        "SuppliersViewModel:Suppliers",
        "WarehousesViewModel:Warehouses",
        "ProductMovementReportViewModel:Reports",
        "ExpenseViewModel:Expenses",
        "OtherIncomeViewModel:OtherIncome",
        "ExecutiveSummaryReportViewModel:Reports",
        "ProfitAndLossReportViewModel:Reports",
        "CashBankViewModel:CashAndBank",
        "EmployeesViewModel:Employees"
    ];

    public static readonly (string Start, string End)[] GradientPalette =
    [
        ("#1565C0", "#42A5F5"),
        ("#00838F", "#4DD0E1"),
        ("#EF6C00", "#FFB74D"),
        ("#2E7D32", "#66BB6A"),
        ("#C62828", "#EF5350"),
        ("#6A1B9A", "#BA68C8"),
        ("#0277BD", "#4FC3F7"),
        ("#00695C", "#4DB6AC"),
        ("#F9A825", "#FFE082"),
        ("#AD1457", "#F06292"),
        ("#283593", "#7986CB"),
        ("#455A64", "#90A4AE"),
        ("#1565C0", "#90CAF9"),
        ("#2E7D32", "#A5D6A7"),
        ("#E65100", "#FFCC80"),
        ("#4A148C", "#CE93D8")
    ];

    public static string? SuggestedDisplayName(string? pageKey) => pageKey switch
    {
        "VouchersViewModel:Vouchers:Receipt" => "سند قبض",
        "VouchersViewModel:Vouchers:Payment" => "سند صرف",
        "ProductsViewModel:Products" => "الأصناف والمنتجات",
        "ProductMovementReportViewModel:Reports" => "حركة المخزون",
        "ExpenseViewModel:Expenses" => "المصروفات",
        "ExecutiveSummaryReportViewModel:Reports" => "التقارير",
        "CashBankViewModel:CashAndBank" => "الحسابات والصناديق",
        _ => null
    };

    public static UserInterfaceProfile? Find(UserAppPreferences prefs, int userId) =>
        prefs.InterfaceProfiles?.FirstOrDefault(p => p.UserId == userId);

    public static bool NeedsChoice(UserAppPreferences prefs, int userId)
    {
        var profile = Find(prefs, userId);
        return profile is null || !profile.HasChosenInterfaceMode;
    }

    public static UserInterfaceProfile GetOrCreate(UserAppPreferences prefs, int userId)
    {
        prefs.InterfaceProfiles ??= [];
        var profile = prefs.InterfaceProfiles.FirstOrDefault(p => p.UserId == userId);
        if (profile is null)
        {
            profile = new UserInterfaceProfile { UserId = userId };
            prefs.InterfaceProfiles.Add(profile);
        }

        profile.Tiles ??= [];
        return profile;
    }

    public static void Choose(UserAppPreferences prefs, int userId, InterfaceExperienceMode mode)
    {
        var profile = GetOrCreate(prefs, userId);
        profile.Mode = mode;
        profile.HasChosenInterfaceMode = true;
    }

    public static (string Start, string End) GradientFor(int slot, string? start, string? end)
    {
        if (IsHex(start) && IsHex(end))
            return (start!, end!);

        var index = Math.Abs(slot) % GradientPalette.Length;
        return GradientPalette[index];
    }

    /// <summary>
    /// يعيد 16 موضعاً دائماً. إن لم يُحفظ تخصيص تُستخدم مفاتيح المحاسبة الموجودة في الكتالوج،
    /// وإن لم يوجد أي منها (نظام آخر) تُستخدم مفاتيح الاحتياط بالترتيب.
    /// </summary>
    public static IReadOnlyList<SimpleDashboardTilePreference> Resolve(
        IReadOnlyList<SimpleDashboardTilePreference>? saved,
        IReadOnlyCollection<string> knownKeys,
        IReadOnlyList<string> fallbackKeys)
    {
        var known = new HashSet<string>(knownKeys.Where(k => !string.IsNullOrWhiteSpace(k)), StringComparer.OrdinalIgnoreCase);
        List<SimpleDashboardTilePreference> source;

        if (saved is { Count: > 0 })
        {
            source = saved.ToList();
        }
        else
        {
            var accountingAvailable = DefaultPageKeys.Any(known.Contains);
            IReadOnlyList<string> keys = accountingAvailable
                ? DefaultPageKeys
                : fallbackKeys.Where(k => !string.IsNullOrWhiteSpace(k)).Take(SlotCount).ToList();

            source = [];
            for (var i = 0; i < keys.Count && i < SlotCount; i++)
            {
                var key = keys[i];
                var exists = known.Contains(key);
                source.Add(new SimpleDashboardTilePreference
                {
                    Slot = i,
                    IsEmpty = !exists,
                    PageKey = exists ? key : ""
                });
            }
        }

        var slots = new SimpleDashboardTilePreference?[SlotCount];
        foreach (var tile in source)
        {
            if (tile.Slot < 0 || tile.Slot >= SlotCount || slots[tile.Slot] is not null)
                continue;

            var key = tile.PageKey?.Trim() ?? "";
            var empty = tile.IsEmpty || key.Length == 0 || !known.Contains(key);
            slots[tile.Slot] = new SimpleDashboardTilePreference
            {
                Slot = tile.Slot,
                IsEmpty = empty,
                PageKey = empty ? "" : key,
                DisplayName = empty ? null : NormalizeName(tile.DisplayName),
                IconKind = empty ? null : NormalizeToken(tile.IconKind),
                GradientStart = empty ? null : NormalizeToken(tile.GradientStart),
                GradientEnd = empty ? null : NormalizeToken(tile.GradientEnd)
            };
        }

        var result = new List<SimpleDashboardTilePreference>(SlotCount);
        for (var i = 0; i < SlotCount; i++)
            result.Add(slots[i] ?? new SimpleDashboardTilePreference { Slot = i, IsEmpty = true, PageKey = "" });

        return result;
    }

    public static void Move(IList<SimpleDashboardTilePreference> tiles, int fromSlot, int toSlot)
    {
        if (fromSlot == toSlot)
            return;

        var ordered = tiles.OrderBy(t => t.Slot).ToList();
        var fromIndex = ordered.FindIndex(t => t.Slot == fromSlot);
        var toIndex = ordered.FindIndex(t => t.Slot == toSlot);
        if (fromIndex < 0 || toIndex < 0)
            return;

        var item = ordered[fromIndex];
        ordered.RemoveAt(fromIndex);
        ordered.Insert(toIndex, item);
        tiles.Clear();
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].Slot = i;
            tiles.Add(ordered[i]);
        }
    }

    public static SimpleDashboardTilePreference Copy(SimpleDashboardTilePreference tile) => new()
    {
        Slot = tile.Slot,
        IsEmpty = tile.IsEmpty,
        PageKey = tile.PageKey ?? "",
        DisplayName = tile.DisplayName,
        IconKind = tile.IconKind,
        GradientStart = tile.GradientStart,
        GradientEnd = tile.GradientEnd
    };

    private static bool IsHex(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.StartsWith('#')
        && (value.Length is 7 or 9);

    private static string? NormalizeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        return trimmed.Length <= 48 ? trimmed : trimmed[..48];
    }

    private static string? NormalizeToken(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        return trimmed.Length <= 80 ? trimmed : trimmed[..80];
    }
}
