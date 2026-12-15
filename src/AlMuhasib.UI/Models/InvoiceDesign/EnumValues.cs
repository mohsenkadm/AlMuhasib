namespace AlMuhasib.UI.Models.InvoiceDesign;

public static class EnumValues
{
    public static Array TextAlignments { get; } = Enum.GetValues(typeof(DesignTextAlignment));
    public static Array FlowDirections { get; } = Enum.GetValues(typeof(DesignFlowDirection));
    public static Array ImageStretches { get; } = Enum.GetValues(typeof(ImageStretchKind));
}
