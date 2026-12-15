namespace AlMuhasib.UI.Models.InvoiceDesign;

/// <summary>
/// Page geometry and visual settings for an invoice design template.
/// Dimensions are stored in WPF device-independent pixels (DIPs, 96 DPI).
/// </summary>
public sealed class PageSettings
{
    public PaperSizeKind PaperSize { get; set; } = PaperSizeKind.A4;
    public PageOrientationKind Orientation { get; set; } = PageOrientationKind.Portrait;
    public double CustomWidth { get; set; } = PaperMetrics.A4Width;
    public double CustomHeight { get; set; } = PaperMetrics.A4Height;
    public double MarginLeft { get; set; } = 28;
    public double MarginTop { get; set; } = 28;
    public double MarginRight { get; set; } = 28;
    public double MarginBottom { get; set; } = 28;
    public string PageBackground { get; set; } = "#FFFFFF";
    /// <summary>Designer chrome around the page — kept light/neutral so dark &amp; light themes stay readable.</summary>
    public string WorkspaceBackground { get; set; } = "#E8EEF5";
    public bool ShowGrid { get; set; } = true;
    public double GridSize { get; set; } = 10;
    public bool SnapToGrid { get; set; } = true;
    public bool ShowPrintMargins { get; set; } = true;
    public bool ShowAlignmentGuides { get; set; } = true;

    public double GetWidth()
    {
        var (w, h) = GetPortraitSize();
        return Orientation == PageOrientationKind.Landscape ? h : w;
    }

    public double GetHeight()
    {
        var (w, h) = GetPortraitSize();
        return Orientation == PageOrientationKind.Landscape ? w : h;
    }

    private (double W, double H) GetPortraitSize() => PaperSize switch
    {
        PaperSizeKind.A4 => (PaperMetrics.A4Width, PaperMetrics.A4Height),
        PaperSizeKind.A5 => (PaperMetrics.A5Width, PaperMetrics.A5Height),
        PaperSizeKind.Letter => (PaperMetrics.LetterWidth, PaperMetrics.LetterHeight),
        _ => (CustomWidth > 0 ? CustomWidth : PaperMetrics.A4Width,
              CustomHeight > 0 ? CustomHeight : PaperMetrics.A4Height)
    };

    public PageSettings Clone() => new()
    {
        PaperSize = PaperSize,
        Orientation = Orientation,
        CustomWidth = CustomWidth,
        CustomHeight = CustomHeight,
        MarginLeft = MarginLeft,
        MarginTop = MarginTop,
        MarginRight = MarginRight,
        MarginBottom = MarginBottom,
        PageBackground = PageBackground,
        WorkspaceBackground = WorkspaceBackground,
        ShowGrid = ShowGrid,
        GridSize = GridSize,
        SnapToGrid = SnapToGrid,
        ShowPrintMargins = ShowPrintMargins,
        ShowAlignmentGuides = ShowAlignmentGuides
    };
}

public static class PaperMetrics
{
    // 1 mm ≈ 96/25.4 DIPs
    private const double Mm = 96.0 / 25.4;

    public static double A4Width => 210 * Mm;
    public static double A4Height => 297 * Mm;
    public static double A5Width => 148 * Mm;
    public static double A5Height => 210 * Mm;
    public static double LetterWidth => 8.5 * 96;
    public static double LetterHeight => 11 * 96;
}
