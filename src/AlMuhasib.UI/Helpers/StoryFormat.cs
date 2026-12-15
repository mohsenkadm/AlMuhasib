using System.Globalization;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;

namespace AlMuhasib.UI.Helpers;

/// <summary>تنسيق عرض الأرقام والتواريخ في قصة النشاط.</summary>
public static class StoryFormat
{
    public static string Iqd(decimal amount) =>
        AccountingCurrencyHelper.Format(amount, AccountingCurrency.IQD);

    public static string Usd(decimal amount) =>
        AccountingCurrencyHelper.Format(amount, AccountingCurrency.USD);

    public static string Number(decimal value) =>
        value.ToString("N0", CultureInfo.InvariantCulture);

    public static string Percent(decimal? value, bool withSign = true)
    {
        if (value is null)
            return string.Empty;

        var v = value.Value;
        var text = Math.Abs(v).ToString("0.#", CultureInfo.InvariantCulture) + "%";
        if (!withSign)
            return text;

        return v > 0 ? "▲ " + text : v < 0 ? "▼ " + text : text;
    }

    public static string Date(DateTime value) =>
        value.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);

    public static string DateRange(DateTime from, DateTime to) =>
        $"{Date(from)} — {Date(to)}";

    public static string ShortDay(DateTime value) =>
        value.ToString("M/d", CultureInfo.InvariantCulture);

    public static string Initials(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "؟";

        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Concat(words.Take(2).Select(w => w[0]));
    }
}
