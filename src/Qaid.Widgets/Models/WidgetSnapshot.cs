namespace Qaid.Widgets.Models;

public sealed class WidgetListItem
{
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

public sealed class WidgetSnapshot
{
    public string WidgetId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string PrimaryText { get; set; } = "—";
    public string SecondaryText { get; set; } = string.Empty;
    public string ComparisonText { get; set; } = string.Empty;
    public decimal? ComparisonPercent { get; set; }
    public bool ComparisonPositiveIsGood { get; set; } = true;
    public List<double> Sparkline { get; set; } = [];
    public List<WidgetListItem> Items { get; set; } = [];
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public bool IsStale { get; set; }
    public bool HasError { get; set; }
    public string? ErrorMessage { get; set; }
    public bool AccessDenied { get; set; }
    public string? TargetScreen { get; set; }
}
