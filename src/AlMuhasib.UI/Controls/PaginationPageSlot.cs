namespace AlMuhasib.UI.Controls;

public sealed class PaginationPageSlot
{
    public int? Page { get; init; }

    public bool IsEllipsis { get; init; }

    public bool IsCurrent { get; init; }

    public string Label => IsEllipsis ? "…" : Page?.ToString() ?? string.Empty;

    public string? ToolTip => Page is int page ? $"الانتقال إلى الصفحة {page}" : null;
}
