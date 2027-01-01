namespace AlMuhasib.UI.Models.InvoiceDesign;

public sealed class TableStylePreset
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string HeaderBackground { get; init; }
    public required string HeaderForeground { get; init; }
    public required string RowBackground { get; init; }
    public required string AlternatingRowBackground { get; init; }
    public required string TableBorderColor { get; init; }
    public required string CellForeground { get; init; }
    public double TableBorderThickness { get; init; } = 1;
    public double HeaderFontSize { get; init; } = 12;
    public double CellFontSize { get; init; } = 11;
    public bool ShowVerticalGrid { get; init; } = true;
    public bool ShowTableHeader { get; init; } = true;
}

public static class TableStyleCatalog
{
    public static IReadOnlyList<TableStylePreset> All { get; } =
    [
        new()
        {
            Id = "CurrentPrint",
            Name = "الطباعة الحالية",
            HeaderBackground = "#E6EEF5",
            HeaderForeground = "#0B2C4A",
            RowBackground = "#FFFFFF",
            AlternatingRowBackground = "#F4F7FB",
            TableBorderColor = "#0E4D8B",
            CellForeground = "#1A1A1A",
            TableBorderThickness = 1.15,
            HeaderFontSize = 12,
            CellFontSize = 11,
            ShowVerticalGrid = true
        },
        new()
        {
            Id = "NavySolid",
            Name = "كحلي صريح",
            HeaderBackground = "#0E4D8B",
            HeaderForeground = "#FFFFFF",
            RowBackground = "#FFFFFF",
            AlternatingRowBackground = "#E7F1FA",
            TableBorderColor = "#0E4D8B",
            CellForeground = "#1A1A1A",
            ShowVerticalGrid = true
        },
        new()
        {
            Id = "ClassicBlue",
            Name = "أزرق كلاسيكي",
            HeaderBackground = "#1565C0",
            HeaderForeground = "#FFFFFF",
            RowBackground = "#FFFFFF",
            AlternatingRowBackground = "#E3F2FD",
            TableBorderColor = "#90CAF9",
            CellForeground = "#212121",
            ShowVerticalGrid = false
        },
        new()
        {
            Id = "Emerald",
            Name = "أخضر محاسبي",
            HeaderBackground = "#1B5E20",
            HeaderForeground = "#FFFFFF",
            RowBackground = "#FFFFFF",
            AlternatingRowBackground = "#E8F5E9",
            TableBorderColor = "#2E7D32",
            CellForeground = "#1B5E20",
            ShowVerticalGrid = true
        },
        new()
        {
            Id = "Slate",
            Name = "رمادي أنيق",
            HeaderBackground = "#37474F",
            HeaderForeground = "#FFFFFF",
            RowBackground = "#FFFFFF",
            AlternatingRowBackground = "#ECEFF1",
            TableBorderColor = "#90A4AE",
            CellForeground = "#263238",
            ShowVerticalGrid = true
        },
        new()
        {
            Id = "Gold",
            Name = "ذهبي فاخر",
            HeaderBackground = "#8D6E1A",
            HeaderForeground = "#FFF8E1",
            RowBackground = "#FFFDF6",
            AlternatingRowBackground = "#FFF3D6",
            TableBorderColor = "#C9A227",
            CellForeground = "#3E2F0B",
            ShowVerticalGrid = true
        },
        new()
        {
            Id = "Violet",
            Name = "بنفسجي عصري",
            HeaderBackground = "#4527A0",
            HeaderForeground = "#FFFFFF",
            RowBackground = "#FFFFFF",
            AlternatingRowBackground = "#EDE7F6",
            TableBorderColor = "#7E57C2",
            CellForeground = "#311B92",
            ShowVerticalGrid = false
        },
        new()
        {
            Id = "Teal",
            Name = "تركوازي هادئ",
            HeaderBackground = "#00695C",
            HeaderForeground = "#FFFFFF",
            RowBackground = "#FFFFFF",
            AlternatingRowBackground = "#E0F2F1",
            TableBorderColor = "#26A69A",
            CellForeground = "#004D40",
            ShowVerticalGrid = true
        },
        new()
        {
            Id = "WarmOrange",
            Name = "برتقالي دافئ",
            HeaderBackground = "#E65100",
            HeaderForeground = "#FFFFFF",
            RowBackground = "#FFFFFF",
            AlternatingRowBackground = "#FFF3E0",
            TableBorderColor = "#FB8C00",
            CellForeground = "#4E2600",
            ShowVerticalGrid = true
        },
        new()
        {
            Id = "Minimal",
            Name = "حدود خفيفة",
            HeaderBackground = "#FFFFFF",
            HeaderForeground = "#0B2C4A",
            RowBackground = "#FFFFFF",
            AlternatingRowBackground = "#FFFFFF",
            TableBorderColor = "#B0BEC5",
            CellForeground = "#1A1A1A",
            TableBorderThickness = 1,
            ShowVerticalGrid = false
        },
        new()
        {
            Id = "Dark",
            Name = "داكن كامل",
            HeaderBackground = "#102A43",
            HeaderForeground = "#F0F4F8",
            RowBackground = "#1F2933",
            AlternatingRowBackground = "#243B53",
            TableBorderColor = "#334E68",
            CellForeground = "#F0F4F8",
            ShowVerticalGrid = true
        },
        new()
        {
            Id = "Rose",
            Name = "وردي هادئ",
            HeaderBackground = "#AD1457",
            HeaderForeground = "#FFFFFF",
            RowBackground = "#FFFFFF",
            AlternatingRowBackground = "#FCE4EC",
            TableBorderColor = "#EC407A",
            CellForeground = "#880E4F",
            ShowVerticalGrid = true
        }
    ];

    public static TableStylePreset CurrentPrint => All[0];

    public static void Apply(DesignElement table, TableStylePreset style)
    {
        table.TableStyleId = style.Id;
        table.HeaderBackground = style.HeaderBackground;
        table.HeaderForeground = style.HeaderForeground;
        table.RowBackground = style.RowBackground;
        table.AlternatingRowBackground = style.AlternatingRowBackground;
        table.TableBorderColor = style.TableBorderColor;
        table.CellForeground = style.CellForeground;
        table.TableBorderThickness = style.TableBorderThickness;
        table.HeaderFontSize = style.HeaderFontSize;
        table.CellFontSize = style.CellFontSize;
        table.ShowVerticalGrid = style.ShowVerticalGrid;
        table.ShowTableHeader = style.ShowTableHeader;
    }
}
