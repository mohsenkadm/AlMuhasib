using System.Globalization;

namespace Qaid.Widgets.Data;

public static class WidgetFormat
{
    private static readonly CultureInfo Iq = CultureInfo.GetCultureInfo("ar-IQ");

    public static string Money(decimal value) => value.ToString("#,##0", Iq) + " د.ع";

    public static string Number(decimal value) => value.ToString("#,##0.##", Iq);

    public static string Integer(int value) => value.ToString("#,##0", Iq);

    public static decimal PercentChange(decimal current, decimal previous)
    {
        if (previous == 0)
            return current == 0 ? 0 : 100;
        return Math.Round((current - previous) / Math.Abs(previous) * 100m, 1);
    }

    public static string ComparisonLabel(decimal percent)
    {
        if (percent == 0)
            return "مثل أمس";
        var sign = percent > 0 ? "+" : "";
        return $"{sign}{percent.ToString("0.#", Iq)}% عن أمس";
    }
}
