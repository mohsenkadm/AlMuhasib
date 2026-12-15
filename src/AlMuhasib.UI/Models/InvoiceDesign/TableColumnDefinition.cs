namespace AlMuhasib.UI.Models.InvoiceDesign;

public sealed class TableColumnDefinition
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Header { get; set; } = string.Empty;
    public string FieldKey { get; set; } = string.Empty;
    public double Width { get; set; } = 80;
    public DesignTextAlignment Alignment { get; set; } = DesignTextAlignment.Center;
    public bool IsVisible { get; set; } = true;

    public TableColumnDefinition Clone() => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Header = Header,
        FieldKey = FieldKey,
        Width = Width,
        Alignment = Alignment,
        IsVisible = IsVisible
    };
}
