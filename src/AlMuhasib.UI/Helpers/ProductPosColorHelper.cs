using System.Windows;
using System.Windows.Media;
using AlMuhasib.Core;

namespace AlMuhasib.UI.Helpers;

/// <summary>ألوان شرائح التصنيفات في الكاشير — درجات ناعمة متكيّفة مع Light/Dark.</summary>
public static class ProductPosColorHelper
{
    public static bool IsDarkTheme =>
        TryGetColor("CardBrush") is { } c && Luminance(c) < 0.45;

    public static Color ParseHex(string hex)
    {
        hex = hex.Trim().TrimStart('#');
        if (hex.Length == 6)
        {
            return Color.FromRgb(
                Convert.ToByte(hex[..2], 16),
                Convert.ToByte(hex[2..4], 16),
                Convert.ToByte(hex[4..6], 16));
        }

        return Color.FromRgb(0x5B, 0x9B, 0xD5);
    }

    public static SolidColorBrush SwatchBrush(string hex)
    {
        var brush = new SolidColorBrush(ParseHex(hex));
        brush.Freeze();
        return brush;
    }

    public static ProductPosCardBrushes ResolveCardBrushes(string? posColorKey)
    {
        var option = ProductPosColorKeys.Find(posColorKey);
        if (option is null)
            return ResolveDefaultBrushes();

        var accent = ParseHex(option.Hex);
        var surface = TryGetColor("CardBrush") ?? (IsDarkTheme
            ? Color.FromRgb(0x1A, 0x27, 0x44)
            : Color.FromRgb(0xF5, 0xF9, 0xFF));
        var isDark = Luminance(surface) < 0.45;

        Color background;
        Color hover;
        Color border;
        Color borderHover;
        if (isDark)
        {
            background = Blend(surface, accent, 0.42);
            hover = Blend(surface, accent, 0.55);
            border = Blend(surface, accent, 0.62);
            borderHover = Blend(accent, Colors.White, 0.30);
        }
        else
        {
            // Soft but clearly tinted so category colors are obvious on POS tiles.
            background = Blend(Colors.White, accent, 0.28);
            hover = Blend(Colors.White, accent, 0.38);
            border = Blend(Colors.White, accent, 0.48);
            borderHover = Blend(accent, Colors.White, 0.18);
        }

        return new ProductPosCardBrushes(
            Solid(background),
            Solid(hover),
            Solid(border),
            Solid(borderHover),
            Solid(accent));
    }

    public static ProductPosCardBrushes ResolveDefaultBrushes()
    {
        var bg = TryGetBrush("PosProductCardBackgroundBrush") ?? Solid(Color.FromRgb(0xF5, 0xF9, 0xFF));
        var hover = TryGetBrush("PosProductCardHoverBackgroundBrush") ?? Solid(Color.FromRgb(0xEE, 0xF5, 0xFF));
        var border = TryGetBrush("PosProductCardBorderBrush") ?? Solid(Color.FromRgb(0xD7, 0xE6, 0xF7));
        var borderHover = TryGetBrush("PosProductCardBorderHoverBrush") ?? Solid(Color.FromRgb(0x90, 0xCA, 0xF9));
        var accent = TryGetBrush("PosAccentBrush") ?? Solid(Color.FromRgb(0x15, 0x65, 0xC0));
        return new ProductPosCardBrushes(bg, hover, border, borderHover, accent);
    }

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Brush? TryGetBrush(string key)
    {
        try
        {
            return Application.Current?.TryFindResource(key) as Brush;
        }
        catch
        {
            return null;
        }
    }

    private static Color? TryGetColor(string key) => TryGetBrush(key) switch
    {
        SolidColorBrush s => s.Color,
        _ => null
    };

    private static Color Blend(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            (byte)(from.A + (to.A - from.A) * amount),
            (byte)(from.R + (to.R - from.R) * amount),
            (byte)(from.G + (to.G - from.G) * amount),
            (byte)(from.B + (to.B - from.B) * amount));
    }

    private static double Luminance(Color c) =>
        (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
}

public sealed record ProductPosCardBrushes(
    Brush Background,
    Brush HoverBackground,
    Brush Border,
    Brush BorderHover,
    Brush Accent);
