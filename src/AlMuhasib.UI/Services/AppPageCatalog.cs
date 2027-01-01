using AlMuhasib.UI.Models;
using AlMuhasib.UI.ViewModels;
using MaterialDesignThemes.Wpf;

namespace AlMuhasib.UI.Services;

/// <summary>صفحة حقيقية يمكن فتحها من القائمة الحالية. المفتاح ثابت ويُحفظ في تفضيلات المستخدم.</summary>
public sealed class AppPageEntry
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string TabTitle { get; init; }
    public required string ScreenName { get; init; }
    public required Type ViewModelType { get; init; }
    public PackIconKind Icon { get; init; }
    public string? Variant { get; init; }
    public bool IsVisible { get; init; }
}

/// <summary>يبني كتالوج الصفحات من قائمة النظام النشط حتى لا تُنشأ صفحات وهمية.</summary>
public sealed class AppPageCatalog
{
    private readonly Dictionary<string, AppPageEntry> _byKey = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<AppPageEntry> Pages { get; private set; } = [];

    public static string MakeKey(Type viewModelType, string screenName, string? variant = null)
    {
        var key = $"{viewModelType.Name}:{screenName}";
        return string.IsNullOrWhiteSpace(variant) ? key : $"{key}:{variant}";
    }

    public AppPageEntry? Find(string? key) =>
        string.IsNullOrWhiteSpace(key) ? null : _byKey.GetValueOrDefault(key);

    public void Rebuild(IEnumerable<NavigationMenuItem> items)
    {
        var list = new List<AppPageEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            if (item.ViewModelType is null
                || item.IsGroupHeader
                || item.IsMenuSectionLabel
                || item.IsReportCategory
                || string.IsNullOrWhiteSpace(item.ScreenName)
                || item.ScreenName.Equals("Dashboard", StringComparison.OrdinalIgnoreCase)
                || item.ViewModelType.Name.Contains("Dashboard", StringComparison.Ordinal))
            {
                continue;
            }

            Add(list, seen, new AppPageEntry
            {
                Key = MakeKey(item.ViewModelType, item.ScreenName),
                Title = item.Title,
                TabTitle = item.Title,
                ScreenName = item.ScreenName,
                ViewModelType = item.ViewModelType,
                Icon = item.Icon,
                IsVisible = item.IsVisible
            });

            if (item.ViewModelType == typeof(VouchersViewModel)
                && item.ScreenName.Equals("Vouchers", StringComparison.OrdinalIgnoreCase))
            {
                Add(list, seen, Variant(item, "Receipt", "سند قبض", PackIconKind.CashPlus));
                Add(list, seen, Variant(item, "Payment", "سند دفع", PackIconKind.CashMinus));
            }
        }

        Pages = list;
        _byKey.Clear();
        foreach (var page in list)
            _byKey[page.Key] = page;
    }

    private static AppPageEntry Variant(NavigationMenuItem item, string variant, string title, PackIconKind icon) => new()
    {
        Key = MakeKey(item.ViewModelType!, item.ScreenName, variant),
        Title = title,
        TabTitle = item.Title,
        ScreenName = item.ScreenName,
        ViewModelType = item.ViewModelType!,
        Icon = icon,
        Variant = variant,
        IsVisible = item.IsVisible
    };

    private static void Add(List<AppPageEntry> list, HashSet<string> seen, AppPageEntry entry)
    {
        if (seen.Add(entry.Key))
        {
            list.Add(entry);
            return;
        }

        if (!entry.IsVisible)
            return;

        var index = list.FindIndex(p => string.Equals(p.Key, entry.Key, StringComparison.OrdinalIgnoreCase));
        if (index >= 0 && !list[index].IsVisible)
            list[index] = entry;
    }
}
