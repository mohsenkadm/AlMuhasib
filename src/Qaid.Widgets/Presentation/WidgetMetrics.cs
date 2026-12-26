using Qaid.Widgets.Catalog;
using Qaid.Widgets.Models;

namespace Qaid.Widgets.Presentation;

public static class WidgetMetrics
{
    public const double IconCellWidth = 124;
    public const double IconCellHeight = 148;

    public static bool IsShortcut(string? widgetId) =>
        WidgetCatalog.Find(widgetId ?? string.Empty)?.Kind == WidgetKind.Shortcuts;

    public static (double Width, double Height) GetSize(WidgetInstanceSettings instance)
    {
        var kind = WidgetCatalog.Find(instance.WidgetId)?.Kind ?? WidgetKind.Kpi;
        if (kind == WidgetKind.Shortcuts)
            return instance.Size == WidgetSize.Medium ? (120, 140) : (112, 132);

        if (instance.CustomWidth >= 160 && instance.CustomHeight >= 110)
            return (instance.CustomWidth, instance.CustomHeight);

        return (instance.Size, kind) switch
        {
            (WidgetSize.Small, _) => (228, 136),
            (WidgetSize.Large, WidgetKind.ProfitLoss) => (372, 332),
            (WidgetSize.Large, WidgetKind.List) => (372, 312),
            (WidgetSize.Large, _) => (372, 292),
            (WidgetSize.Medium, WidgetKind.List) => (324, 248),
            _ => (312, 196)
        };
    }

    public static string SizeLabel(WidgetSize size) => size switch
    {
        WidgetSize.Small => "صغير",
        WidgetSize.Large => "كبير",
        _ => "متوسط"
    };

    public static WidgetSize NearestSize(double width, double height, WidgetKind kind)
    {
        var small = GetSize(new WidgetInstanceSettings { Size = WidgetSize.Small, WidgetId = kind == WidgetKind.Shortcuts ? "shortcut-pos" : "today-sales" });
        var medium = GetSize(new WidgetInstanceSettings { Size = WidgetSize.Medium, WidgetId = kind == WidgetKind.Shortcuts ? "shortcut-pos" : "today-sales" });
        var large = GetSize(new WidgetInstanceSettings { Size = WidgetSize.Large, WidgetId = kind == WidgetKind.ProfitLoss ? "profit-loss-summary" : "today-sales" });
        var ds = Distance(width, height, small);
        var dm = Distance(width, height, medium);
        var dl = Distance(width, height, large);
        if (ds <= dm && ds <= dl) return WidgetSize.Small;
        if (dl < dm) return WidgetSize.Large;
        return WidgetSize.Medium;
    }

    private static double Distance(double w, double h, (double Width, double Height) size) =>
        Math.Abs(w - size.Width) + Math.Abs(h - size.Height);
}
