using System.Globalization;

namespace AlMuhasib.Core.Helpers;

public static class HrTimeParser
{
    public static bool TryParse(string? text, out TimeSpan time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var raw = text.Trim().Replace('.', ':').Replace('٫', ':');
        if (raw.All(char.IsDigit))
        {
            if (raw.Length <= 2 && int.TryParse(raw, out var hoursOnly) && hoursOnly is >= 0 and <= 23)
            {
                time = TimeSpan.FromHours(hoursOnly);
                return true;
            }

            if (raw.Length is 3 or 4 && int.TryParse(raw, out var packed))
            {
                var hours = packed / 100;
                var minutes = packed % 100;
                if (hours is >= 0 and <= 23 && minutes is >= 0 and <= 59)
                {
                    time = new TimeSpan(hours, minutes, 0);
                    return true;
                }
            }
        }

        if (TimeSpan.TryParse(raw, CultureInfo.InvariantCulture, out var parsed)
            || TimeSpan.TryParse(raw, out parsed))
        {
            if (parsed.TotalHours is >= 0 and < 24)
            {
                time = new TimeSpan(parsed.Hours, parsed.Minutes, 0);
                return true;
            }
        }

        if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
            || DateTime.TryParse(raw, out dt))
        {
            time = dt.TimeOfDay;
            return true;
        }

        return false;
    }

    public static string Format(TimeSpan time) => $"{time.Hours:00}:{time.Minutes:00}";
    public static string Format(DateTime? value) => value is null ? string.Empty : Format(value.Value.TimeOfDay);
}
