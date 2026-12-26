using Qaid.Widgets.Catalog;
using Qaid.Widgets.Models;

namespace Qaid.Widgets.Presentation;

/// <summary>
/// معاينة تصميم فقط. لا تُستخدم كمصدر للإحصائيات الحقيقية على سطح المكتب.
/// </summary>
public static class WidgetPreviewFactory
{
    public const string DesignPreviewMarker = "معاينة تصميم";

    public static WidgetSnapshot DesignPreview(WidgetDefinition def)
    {
        var snapshot = new WidgetSnapshot
        {
            WidgetId = def.Id,
            Title = def.Title,
            PrimaryText = def.Kind == WidgetKind.Shortcuts ? def.Title : FormatPreview(def),
            SecondaryText = $"{def.PreviewHint} · {DesignPreviewMarker}",
            ComparisonText = def.SupportsPeriod || def.ChartKind != WidgetChartKind.None ? "+8.4% عن أمس" : def.Description,
            ComparisonPercent = def.ChartKind == WidgetChartKind.None ? null : 8.4m,
            TargetScreen = def.TargetScreen,
            UpdatedAt = DateTime.Now
        };

        if (def.ChartKind is WidgetChartKind.Sparkline or WidgetChartKind.Line or WidgetChartKind.Bar)
            snapshot.Sparkline = [12, 18, 15, 22, 19, 27, 24];

        snapshot.Items = def.Kind switch
        {
            WidgetKind.ProfitLoss =>
            [
                new() { Title = "المبيعات", Value = "1,250,000" },
                new() { Title = "تكلفة البضاعة", Value = "740,000" },
                new() { Title = "المصروفات", Value = "120,000" },
                new() { Title = "صافي الربح", Value = "320,000" }
            ],
            WidgetKind.List =>
            [
                new() { Title = "عنصر أول", Subtitle = DesignPreviewMarker, Value = "12" },
                new() { Title = "عنصر ثانٍ", Subtitle = DesignPreviewMarker, Value = "8" },
                new() { Title = "عنصر ثالث", Subtitle = DesignPreviewMarker, Value = "5" }
            ],
            WidgetKind.Kpi when def.Id == WidgetIds.CashBoxes =>
            [
                new() { Title = "الصندوق الرئيسي", Value = "1,200,000" },
                new() { Title = "صندوق الفرع", Value = "950,000" }
            ],
            _ => []
        };

        return snapshot;
    }

    public static WidgetSnapshot Resolve(WidgetDefinition def, IReadOnlyDictionary<string, WidgetSnapshot>? liveCache)
    {
        if (liveCache is not null && liveCache.TryGetValue(def.Id, out var live) && !live.HasError)
            return live;
        return DesignPreview(def);
    }

    public static bool IsDesignPreview(WidgetSnapshot snapshot) =>
        snapshot.Items.Any(i => i.Subtitle == DesignPreviewMarker)
        || snapshot.SecondaryText.Contains(DesignPreviewMarker, StringComparison.Ordinal);

    private static string FormatPreview(WidgetDefinition def) =>
        def.PreviewValue.Contains("د.ع", StringComparison.Ordinal) || def.PreviewValue.Any(char.IsDigit)
            ? (def.PreviewValue.Any(char.IsDigit) && !def.PreviewValue.Contains(',') && def.PreviewValue.Length <= 3
                ? def.PreviewValue
                : def.PreviewValue + (def.PreviewValue.Any(char.IsDigit) && def.PreviewValue.Length > 3 ? " د.ع" : ""))
            : def.PreviewValue;
}
