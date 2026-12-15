using System.Windows.Media;
using MaterialDesignThemes.Wpf;

namespace AlMuhasib.UI.Services;

internal static class TileAppearance
{
    public static Brush CreateBrush(string start, string end)
    {
        try
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0),
                EndPoint = new System.Windows.Point(1, 1)
            };
            brush.GradientStops.Add(new GradientStop(Parse(start), 0));
            brush.GradientStops.Add(new GradientStop(Parse(end), 1));
            brush.Freeze();
            return brush;
        }
        catch
        {
            var fallback = new SolidColorBrush(Color.FromRgb(21, 101, 192));
            fallback.Freeze();
            return fallback;
        }
    }

    public static PackIconKind ParseIcon(string? name, PackIconKind fallback) =>
        !string.IsNullOrWhiteSpace(name) && Enum.TryParse(name, out PackIconKind icon)
            ? icon
            : fallback;

    private static Color Parse(string hex)
    {
        var color = ColorConverter.ConvertFromString(hex);
        return color is Color parsed ? parsed : Color.FromRgb(21, 101, 192);
    }
}
