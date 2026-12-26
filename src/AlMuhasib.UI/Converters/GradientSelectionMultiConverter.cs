using System.Globalization;
using System.Windows.Data;

namespace AlMuhasib.UI.Converters;

/// <summary>
/// Visual-only match between a tile gradient and a palette swatch.
/// </summary>
public sealed class GradientSelectionMultiConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Length < 4)
            return false;

        return Same(values[0], values[1]) && Same(values[2], values[3]);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static bool Same(object? left, object? right) =>
        string.Equals(left?.ToString(), right?.ToString(), StringComparison.OrdinalIgnoreCase);
}
