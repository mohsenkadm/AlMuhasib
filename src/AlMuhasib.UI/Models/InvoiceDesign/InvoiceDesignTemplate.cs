namespace AlMuhasib.UI.Models.InvoiceDesign;

/// <summary>
/// Independent sales-invoice visual template. Stored locally and not tied
/// to accounting invoice tables or the current print pipeline.
/// </summary>
public sealed class InvoiceDesignTemplate
{
    public const int CurrentSchemaVersion = 3;
    public const string DefaultTemplateName = "القالب الافتراضي – Default Invoice Template";

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "قالب جديد";
    public string Description { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
    /// <summary>Seeded starter template that must remain when it is the only one.</summary>
    public bool IsSystemDefault { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ModifiedAt { get; set; } = DateTime.UtcNow;
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    /// <summary>Header/footer source: print settings branding or custom canvas elements.</summary>
    public InvoiceDesignBrandingMode BrandingMode { get; set; } = InvoiceDesignBrandingMode.UsePrintSettings;
    public PageSettings Page { get; set; } = new();
    public List<DesignElement> Elements { get; set; } = [];
    /// <summary>Relative file name of the PNG thumbnail inside the store folder.</summary>
    public string? ThumbnailFileName { get; set; }

    public InvoiceDesignTemplate Clone(string? newName = null)
    {
        return new InvoiceDesignTemplate
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = newName ?? $"{Name} - نسخة",
            Description = Description,
            IsDefault = false,
            IsSystemDefault = false,
            CreatedAt = DateTime.UtcNow,
            ModifiedAt = DateTime.UtcNow,
            SchemaVersion = CurrentSchemaVersion,
            BrandingMode = BrandingMode,
            Page = Page.Clone(),
            Elements = Elements.Select(e => e.Clone()).ToList(),
            ThumbnailFileName = null
        };
    }
}

/// <summary>
/// Lightweight list item for the template gallery / manager.
/// </summary>
public sealed class InvoiceDesignTemplateInfo
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
    public bool IsSystemDefault { get; set; }
    public DateTime ModifiedAt { get; set; }
    public int ElementCount { get; set; }
    public PaperSizeKind PaperSize { get; set; } = PaperSizeKind.A4;
    public PageOrientationKind Orientation { get; set; } = PageOrientationKind.Portrait;
    public string? ThumbnailFileName { get; set; }

    public string PaperLabel => PaperSize switch
    {
        PaperSizeKind.A4 => Orientation == PageOrientationKind.Landscape ? "A4 أفقي" : "A4 عمودي",
        PaperSizeKind.A5 => Orientation == PageOrientationKind.Landscape ? "A5 أفقي" : "A5 عمودي",
        PaperSizeKind.Letter => Orientation == PageOrientationKind.Landscape ? "Letter أفقي" : "Letter عمودي",
        _ => Orientation == PageOrientationKind.Landscape ? "مخصص أفقي" : "مخصص عمودي"
    };

    public string ModifiedAtDisplay => ModifiedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm");
}
