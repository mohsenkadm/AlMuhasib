namespace AlMuhasib.Core;

/// <summary>
/// مفاتيح ألوان بطاقة الصنف في شاشة الكاشير.
/// null/فارغ = المظهر الافتراضي للنظام.
/// </summary>
public static class ProductPosColorKeys
{
    public const int MaxLength = 32;

    public static IReadOnlyList<ProductPosColorOption> Options { get; } =
    [
        new("softBlue", "أزرق ناعم", "#5B9BD5"),
        new("teal", "تيل", "#2A9D8F"),
        new("emerald", "زمردي", "#34A853"),
        new("mint", "نعناعي", "#6BCB77"),
        new("lavender", "لافندر", "#9B8CDB"),
        new("purple", "بنفسجي", "#8E7CC3"),
        new("rose", "وردي", "#E891A8"),
        new("coral", "مرجاني", "#E07A5F"),
        new("amber", "كهرماني", "#E9A825"),
        new("orange", "برتقالي", "#F4A261"),
        new("skyBlue", "سماوي", "#4FC3F7"),
        new("slate", "رمادي مزرق", "#78909C"),
    ];

    public static bool IsKnown(string? key) =>
        !string.IsNullOrWhiteSpace(key) &&
        Options.Any(o => string.Equals(o.Key, key.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string? Normalize(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return null;
        var trimmed = key.Trim();
        var match = Options.FirstOrDefault(o =>
            string.Equals(o.Key, trimmed, StringComparison.OrdinalIgnoreCase));
        return match?.Key;
    }

    public static ProductPosColorOption? Find(string? key)
    {
        var normalized = Normalize(key);
        return normalized is null
            ? null
            : Options.FirstOrDefault(o => o.Key == normalized);
    }
}

public sealed record ProductPosColorOption(string Key, string DisplayNameAr, string Hex);
