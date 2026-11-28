using System.Windows;

namespace AlMuhasib.Shared.Services.PrintPreview;

internal enum PrintPreviewMarginPreset
{
    Normal,
    Narrow,
    Wide,
    Custom
}

internal enum PrintPreviewColorMode
{
    Color,
    Grayscale
}

internal static class PrintPreviewPaperCatalog
{
    public static IReadOnlyList<(string Id, string Label, Size Size)> Items { get; } =
    [
        ("A4", "A4", new Size(793.7, 1122.5)),
        ("A5", "A5", new Size(559.37, 793.7)),
        ("Letter", "Letter", new Size(816, 1056)),
        ("Legal", "Legal", new Size(816, 1344))
    ];

    public static Size Resolve(string id, bool landscape)
    {
        var match = Items.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        var size = match.Id is null ? Items[0].Size : match.Size;
        return landscape ? new Size(size.Height, size.Width) : size;
    }
}

internal static class PrintPreviewMarginPresets
{
    /// <summary>
    /// Presets are derived from the document's designed padding.
    /// Using a larger fixed "Normal" (e.g. 50) shrinks ColumnWidth while report
    /// blocks keep their built widths — in RTL that overflows and clips on the left.
    /// </summary>
    public static Thickness Get(
        PrintPreviewMarginPreset preset,
        Thickness designedPadding,
        Thickness? custom = null)
    {
        return preset switch
        {
            PrintPreviewMarginPreset.Narrow => Scale(designedPadding, 0.55, min: 12, max: 40),
            PrintPreviewMarginPreset.Wide => Scale(designedPadding, 1.25, min: 28, max: 64),
            PrintPreviewMarginPreset.Custom when custom.HasValue => custom.Value,
            // Normal = the margins the report was built with (no reflow/overflow).
            _ => Sanitize(designedPadding, fallback: 36)
        };
    }

    private static Thickness Sanitize(Thickness t, double fallback)
    {
        if (t.Left <= 0 && t.Right <= 0 && t.Top <= 0 && t.Bottom <= 0)
            return new Thickness(fallback);
        return new Thickness(
            t.Left > 0 ? t.Left : fallback,
            t.Top > 0 ? t.Top : fallback * 0.7,
            t.Right > 0 ? t.Right : fallback,
            t.Bottom > 0 ? t.Bottom : fallback * 0.7);
    }

    private static Thickness Scale(Thickness t, double factor, double min, double max)
    {
        var basePad = Sanitize(t, fallback: 36);
        return new Thickness(
            Clamp(basePad.Left * factor, min, max),
            Clamp(basePad.Top * factor, min, max),
            Clamp(basePad.Right * factor, min, max),
            Clamp(basePad.Bottom * factor, min, max));
    }

    private static double Clamp(double value, double min, double max) =>
        Math.Max(min, Math.Min(max, value));
}
