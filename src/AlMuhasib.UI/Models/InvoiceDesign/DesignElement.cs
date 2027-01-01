using System.Text.Json.Serialization;

namespace AlMuhasib.UI.Models.InvoiceDesign;

/// <summary>
/// Serializable visual element on an invoice design canvas.
/// Extensible via FieldKey / Type so real invoice data can be bound later
/// without rebuilding the designer.
/// </summary>
public sealed class DesignElement
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DesignElementType Type { get; set; } = DesignElementType.Text;
    public string Name { get; set; } = string.Empty;
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 120;
    public double Height { get; set; } = 28;
    public double Rotation { get; set; }
    public double Opacity { get; set; } = 1.0;
    public int ZIndex { get; set; }
    public bool IsLocked { get; set; }

    // Text / placeholder
    public string Text { get; set; } = string.Empty;
    public string? FieldKey { get; set; }
    public string FontFamily { get; set; } = "Cairo";
    public double FontSize { get; set; } = 12;
    public bool IsBold { get; set; }
    public bool IsItalic { get; set; }
    public string Foreground { get; set; } = "#212121";
    public string Background { get; set; } = "Transparent";
    public string BorderColor { get; set; } = "Transparent";
    public double BorderThickness { get; set; }
    public double CornerRadius { get; set; }
    public double Padding { get; set; } = 4;
    public DesignTextAlignment TextAlignment { get; set; } = DesignTextAlignment.Right;
    public DesignFlowDirection FlowDirection { get; set; } = DesignFlowDirection.RightToLeft;

    // Image
    public string? ImageData { get; set; }
    public ImageStretchKind ImageStretch { get; set; } = ImageStretchKind.Uniform;

    // Shape / line
    public double StrokeThickness { get; set; } = 1.5;
    public string StrokeColor { get; set; } = "#9E9E9E";
    public string FillColor { get; set; } = "Transparent";
    /// <summary>Comma-separated dash pattern such as "5,3.2". Empty = solid stroke.</summary>
    public string StrokeDashArray { get; set; } = string.Empty;

    // Table
    public List<TableColumnDefinition> Columns { get; set; } = [];
    public string HeaderBackground { get; set; } = "#1565C0";
    public string HeaderForeground { get; set; } = "#FFFFFF";
    public string AlternatingRowBackground { get; set; } = "#E3F2FD";
    public string RowBackground { get; set; } = "#FFFFFF";
    public string TableBorderColor { get; set; } = "#90CAF9";
    public double TableBorderThickness { get; set; } = 1;
    public double HeaderFontSize { get; set; } = 11;
    public double CellFontSize { get; set; } = 10;
    public int PreviewRowCount { get; set; } = 5;
    public bool ShowTableHeader { get; set; } = true;
    public string CellForeground { get; set; } = "#1A1A1A";
    public bool ShowVerticalGrid { get; set; }
    public string TableStyleId { get; set; } = "CurrentPrint";

    [JsonIgnore]
    public bool IsSelected { get; set; }

    public DesignElement Clone(bool newId = true)
    {
        var copy = new DesignElement
        {
            Id = newId ? Guid.NewGuid().ToString("N") : Id,
            Type = Type,
            Name = Name,
            X = X,
            Y = Y,
            Width = Width,
            Height = Height,
            Rotation = Rotation,
            Opacity = Opacity,
            ZIndex = ZIndex,
            IsLocked = IsLocked,
            Text = Text,
            FieldKey = FieldKey,
            FontFamily = FontFamily,
            FontSize = FontSize,
            IsBold = IsBold,
            IsItalic = IsItalic,
            Foreground = Foreground,
            Background = Background,
            BorderColor = BorderColor,
            BorderThickness = BorderThickness,
            CornerRadius = CornerRadius,
            Padding = Padding,
            TextAlignment = TextAlignment,
            FlowDirection = FlowDirection,
            ImageData = ImageData,
            ImageStretch = ImageStretch,
            StrokeThickness = StrokeThickness,
            StrokeColor = StrokeColor,
            FillColor = FillColor,
            StrokeDashArray = StrokeDashArray,
            HeaderBackground = HeaderBackground,
            HeaderForeground = HeaderForeground,
            AlternatingRowBackground = AlternatingRowBackground,
            RowBackground = RowBackground,
            TableBorderColor = TableBorderColor,
            TableBorderThickness = TableBorderThickness,
            HeaderFontSize = HeaderFontSize,
            CellFontSize = CellFontSize,
            PreviewRowCount = PreviewRowCount,
            ShowTableHeader = ShowTableHeader,
            CellForeground = CellForeground,
            ShowVerticalGrid = ShowVerticalGrid,
            TableStyleId = TableStyleId,
            Columns = Columns.Select(c => c.Clone()).ToList()
        };
        return copy;
    }
}
