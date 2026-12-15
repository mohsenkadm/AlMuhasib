using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using AlMuhasib.Core.Models.MonthlyBusinessStory;
using AlMuhasib.UI.Charts;
using AlMuhasib.UI.Helpers;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace AlMuhasib.UI.Converters;

/// <summary>
/// تنسيقات عرض قصة النشاط. ConverterParameter:
/// iqd | usd | num | pct | pctplain | date | initials | fraction | take3 | take5 | count
/// </summary>
public sealed class StoryFormatConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var mode = (parameter as string ?? string.Empty).ToLowerInvariant();

        switch (mode)
        {
            case "iqd": return StoryFormat.Iqd(ToDecimal(value));
            case "usd": return StoryFormat.Usd(ToDecimal(value));
            case "num": return StoryFormat.Number(ToDecimal(value));
            case "pct": return StoryFormat.Percent(value as decimal?);
            case "pctplain": return StoryFormat.Percent(value as decimal?, withSign: false);
            case "date": return value is DateTime d ? StoryFormat.Date(d) : string.Empty;
            case "initials": return StoryFormat.Initials(value as string);
            case "fraction": return (double)Math.Clamp(ToDecimal(value) / 100m, 0m, 1m);
            case "rank": return value is int idx ? (idx + 1).ToString(CultureInfo.InvariantCulture) : "1";
            case "take3": return Take(value, 3);
            case "take5": return Take(value, 5);
            default: return value;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static decimal ToDecimal(object? value) => value switch
    {
        decimal m => m,
        int i => i,
        long l => l,
        double dbl => (decimal)dbl,
        _ => 0m
    };

    private static IEnumerable<object> Take(object? value, int count) =>
        value is IEnumerable e ? e.Cast<object>().Take(count).ToList() : [];
}

/// <summary>لون التغيير: أخضر للإيجابي وأحمر للسلبي (invert لعكس المعنى كالمديونية).</summary>
public sealed class StoryChangeBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var invert = string.Equals(parameter as string, "invert", StringComparison.OrdinalIgnoreCase);
        var change = value as decimal?;
        var key = "TextSecondaryBrush";

        if (change is > 0)
            key = invert ? "DangerBrush" : "SuccessBrush";
        else if (change is < 0)
            key = invert ? "SuccessBrush" : "DangerBrush";

        return Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>يحوّل decimal موجب/سالب إلى فرشاة نجاح/خطر.</summary>
public sealed class StoryAmountSignBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var amount = value is decimal m ? m : 0m;
        var key = amount < 0 ? "DangerBrush" : "SuccessBrush";
        return Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>يبني سلاسل ومحاور LiveCharts لشريحة المبيعات اليومية. ConverterParameter: series | x | y</summary>
public sealed class DailySalesChartConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not DailySalesSlide slide)
            return null;

        var points = slide.Daily.OrderBy(p => p.Date).ToList();
        var mode = (parameter as string ?? "series").ToLowerInvariant();

        return mode switch
        {
            "x" => BuildXAxes(points),
            "y" => BuildYAxes(),
            _ => BuildSeries(points, slide)
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static ISeries[] BuildSeries(List<DailyPoint> points, DailySalesSlide slide)
    {
        var series = new List<ISeries>
        {
            ChartThemeConfig.Line(points.Select(p => p.Amount).ToArray(), "المبيعات", 0)
        };

        if (slide.BestDay is { } best)
        {
            var index = points.FindIndex(p => p.Date.Date == best.Date);
            if (index >= 0)
            {
                series.Add(new LineSeries<ObservablePoint>
                {
                    Values = [new ObservablePoint(index, (double)points[index].Amount)],
                    Name = "أفضل يوم",
                    Stroke = null,
                    Fill = null,
                    GeometrySize = 18,
                    GeometryFill = new SolidColorPaint(ChartThemeConfig.SuccessGreen),
                    GeometryStroke = new SolidColorPaint(SKColors.White, 3),
                    AnimationsSpeed = TimeSpan.FromMilliseconds(1100),
                    EasingFunction = LiveChartsCore.EasingFunctions.BounceOut
                });
            }
        }

        return series.ToArray();
    }

    private static Axis[] BuildXAxes(List<DailyPoint> points)
    {
        var labels = points.Select(p => StoryFormat.ShortDay(p.Date)).ToArray();
        var axis = ChartThemeConfig.CreateXAxis(labels);
        if (points.Count > 14)
        {
            axis.MinStep = Math.Ceiling(points.Count / 10d);
            axis.ForceStepToMin = true;
        }

        return [axis];
    }

    private static Axis[] BuildYAxes()
    {
        var axis = ChartThemeConfig.CreateYAxis(null);
        axis.Labeler = v => v >= 1_000_000
            ? (v / 1_000_000d).ToString("0.#", CultureInfo.InvariantCulture) + "M"
            : v >= 1_000
                ? (v / 1_000d).ToString("0.#", CultureInfo.InvariantCulture) + "K"
                : v.ToString("0", CultureInfo.InvariantCulture);
        return [axis];
    }
}
