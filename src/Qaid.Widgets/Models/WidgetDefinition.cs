namespace Qaid.Widgets.Models;

public sealed class WidgetDefinition
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required WidgetCategory Category { get; init; }
    public WidgetGalleryGroup GalleryGroup { get; init; } = WidgetGalleryGroup.FinancialStats;
    public required WidgetKind Kind { get; init; }
    public WidgetChartKind ChartKind { get; init; } = WidgetChartKind.None;
    public bool SupportsPeriod { get; init; }
    public required string Icon { get; init; }
    public required string Accent { get; init; }
    public required IReadOnlyList<string> RequiredScreens { get; init; }
    public WidgetSize DefaultSize { get; init; } = WidgetSize.Medium;
    public IReadOnlyList<WidgetSize> AllowedSizes { get; init; } = [WidgetSize.Small, WidgetSize.Medium, WidgetSize.Large];
    public string? TargetScreen { get; init; }
    public string PreviewValue { get; init; } = "—";
    public string PreviewHint { get; init; } = "معاينة";
}
