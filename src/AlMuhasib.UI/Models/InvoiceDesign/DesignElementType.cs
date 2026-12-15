namespace AlMuhasib.UI.Models.InvoiceDesign;

public enum DesignElementType
{
    Text,
    Heading,
    Subheading,
    MultilineText,
    PlaceholderField,
    ItemsTable,
    TotalsField,
    Image,
    Line,
    Rectangle,
    Ellipse,
    Frame,
    Separator,
    QrCode,
    Barcode
}

public enum PaperSizeKind
{
    A4,
    A5,
    Letter,
    Custom
}

public enum PageOrientationKind
{
    Portrait,
    Landscape
}

public enum DesignTextAlignment
{
    Right,
    Center,
    Left
}

public enum DesignFlowDirection
{
    RightToLeft,
    LeftToRight
}

public enum ImageStretchKind
{
    Uniform,
    UniformToFill,
    Fill,
    None
}

/// <summary>
/// How the template header/footer are sourced in the designer.
/// Does not change the live sales-invoice print pipeline.
/// </summary>
public enum InvoiceDesignBrandingMode
{
    /// <summary>Use the fixed header/footer from Print Settings (PrintBranding).</summary>
    UsePrintSettings = 0,
    /// <summary>User designs logo/header/footer freely on the canvas.</summary>
    Custom = 1
}
