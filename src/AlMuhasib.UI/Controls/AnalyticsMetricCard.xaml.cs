using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AlMuhasib.UI.Services;
using MaterialDesignThemes.Wpf;

namespace AlMuhasib.UI.Controls;

public partial class AnalyticsMetricCard : UserControl
{
    public AnalyticsMetricCard()
    {
        InitializeComponent();
        if (ReadLocalValue(IconBackgroundProperty) == DependencyProperty.UnsetValue)
            SetResourceReference(IconBackgroundProperty, "DashboardKpiBlueLightBrush");
        if (ReadLocalValue(IconForegroundProperty) == DependencyProperty.UnsetValue)
            SetResourceReference(IconForegroundProperty, "TextPrimaryBrush");
        if (ReadLocalValue(ValueForegroundProperty) == DependencyProperty.UnsetValue)
            SetResourceReference(ValueForegroundProperty, "TextPrimaryBrush");
        if (ReadLocalValue(AccentBrushProperty) == DependencyProperty.UnsetValue)
            AccentBrush = new SolidColorBrush(Color.FromRgb(0x15, 0x65, 0xC0));

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ThemeService.ThemeChanged += OnThemeChanged;
        RefreshCardSurface();
        UpdateComparison();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) =>
        ThemeService.ThemeChanged -= OnThemeChanged;

    private void OnThemeChanged(object? sender, EventArgs e) =>
        Dispatcher.InvokeAsync(RefreshCardSurface);

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(AnalyticsMetricCard), new PropertyMetadata(string.Empty));
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    public static readonly DependencyProperty TextValueProperty =
        DependencyProperty.Register(nameof(TextValue), typeof(string), typeof(AnalyticsMetricCard), new PropertyMetadata("—"));
    public string? TextValue { get => (string?)GetValue(TextValueProperty); set => SetValue(TextValueProperty, value); }

    public static readonly DependencyProperty HintProperty =
        DependencyProperty.Register(nameof(Hint), typeof(string), typeof(AnalyticsMetricCard), new PropertyMetadata(null));
    public string? Hint { get => (string?)GetValue(HintProperty); set => SetValue(HintProperty, value); }

    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(PackIconKind), typeof(AnalyticsMetricCard), new PropertyMetadata(PackIconKind.ChartBox));
    public PackIconKind Icon { get => (PackIconKind)GetValue(IconProperty); set => SetValue(IconProperty, value); }

    public static readonly DependencyProperty IconBackgroundProperty =
        DependencyProperty.Register(nameof(IconBackground), typeof(Brush), typeof(AnalyticsMetricCard),
            new PropertyMetadata(null, OnAccentBrushChanged));
    public Brush IconBackground { get => (Brush)GetValue(IconBackgroundProperty); set => SetValue(IconBackgroundProperty, value); }

    public static readonly DependencyProperty IconForegroundProperty =
        DependencyProperty.Register(nameof(IconForeground), typeof(Brush), typeof(AnalyticsMetricCard),
            new PropertyMetadata(null, OnAccentBrushChanged));
    public Brush IconForeground { get => (Brush)GetValue(IconForegroundProperty); set => SetValue(IconForegroundProperty, value); }

    public static readonly DependencyProperty ValueForegroundProperty =
        DependencyProperty.Register(nameof(ValueForeground), typeof(Brush), typeof(AnalyticsMetricCard));
    public Brush ValueForeground { get => (Brush)GetValue(ValueForegroundProperty); set => SetValue(ValueForegroundProperty, value); }

    public static readonly DependencyProperty AccentBrushProperty =
        DependencyProperty.Register(nameof(AccentBrush), typeof(Brush), typeof(AnalyticsMetricCard),
            new PropertyMetadata(null, OnAccentBrushChanged));
    public Brush AccentBrush { get => (Brush)GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }

    public static readonly DependencyProperty CardSurfaceBrushProperty =
        DependencyProperty.Register(nameof(CardSurfaceBrush), typeof(Brush), typeof(AnalyticsMetricCard),
            new PropertyMetadata(Brushes.White));
    public Brush CardSurfaceBrush { get => (Brush)GetValue(CardSurfaceBrushProperty); set => SetValue(CardSurfaceBrushProperty, value); }

    public static readonly DependencyProperty ValueFontSizeProperty =
        DependencyProperty.Register(nameof(ValueFontSize), typeof(double), typeof(AnalyticsMetricCard), new PropertyMetadata(22d));
    public double ValueFontSize { get => (double)GetValue(ValueFontSizeProperty); set => SetValue(ValueFontSizeProperty, value); }

    public static readonly DependencyProperty ComparisonValueProperty =
        DependencyProperty.Register(nameof(ComparisonValue), typeof(decimal?), typeof(AnalyticsMetricCard),
            new PropertyMetadata(null, OnComparisonChanged));
    public decimal? ComparisonValue { get => (decimal?)GetValue(ComparisonValueProperty); set => SetValue(ComparisonValueProperty, value); }

    public static readonly DependencyProperty ComparisonLabelProperty =
        DependencyProperty.Register(nameof(ComparisonLabel), typeof(string), typeof(AnalyticsMetricCard),
            new PropertyMetadata(null, OnComparisonChanged));
    public string? ComparisonLabel { get => (string?)GetValue(ComparisonLabelProperty); set => SetValue(ComparisonLabelProperty, value); }

    private static void OnAccentBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AnalyticsMetricCard card)
            card.RefreshCardSurface();
    }

    private static void OnComparisonChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AnalyticsMetricCard card)
            card.UpdateComparison();
    }

    private void RefreshCardSurface()
    {
        var accent = ExtractColor(AccentBrush)
                     ?? ExtractColor(IconForeground)
                     ?? ExtractColor(IconBackground)
                     ?? Color.FromRgb(0x15, 0x65, 0xC0);

        var surface = TryGetResourceColor("CardBrush") ?? Colors.White;
        var isDark = Luminance(surface) < 0.45;

        Color start;
        Color end;
        if (isDark)
        {
            start = Blend(surface, accent, 0.22);
            end = Blend(surface, accent, 0.06);
        }
        else
        {
            start = Blend(Colors.White, accent, 0.14);
            end = Blend(surface, accent, 0.04);
        }

        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            MappingMode = BrushMappingMode.RelativeToBoundingBox
        };
        brush.GradientStops.Add(new GradientStop(start, 0));
        brush.GradientStops.Add(new GradientStop(Blend(start, end, 0.55), 0.55));
        brush.GradientStops.Add(new GradientStop(end, 1));
        brush.Freeze();
        CardSurfaceBrush = brush;
    }

    private Color? TryGetResourceColor(string key)
    {
        object? resource = null;
        try { resource = TryFindResource(key); }
        catch { /* ignore */ }

        return ExtractColor(resource as Brush);
    }

    private static Color? ExtractColor(Brush? brush) => brush switch
    {
        SolidColorBrush solid => solid.Color,
        LinearGradientBrush { GradientStops.Count: > 0 } linear => linear.GradientStops[0].Color,
        RadialGradientBrush { GradientStops.Count: > 0 } radial => radial.GradientStops[0].Color,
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

    private void UpdateComparison()
    {
        if (ComparisonValue is null || string.IsNullOrWhiteSpace(ComparisonLabel))
        {
            ComparisonChip.Visibility = Visibility.Collapsed;
            return;
        }

        var value = ComparisonValue.Value;
        ComparisonChip.Visibility = Visibility.Visible;
        if (value >= 0)
        {
            ComparisonText.Text = $"▲ +{value:N1}%  {ComparisonLabel}";
            ComparisonText.Foreground = new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32));
        }
        else
        {
            ComparisonText.Text = $"▼ {value:N1}%  {ComparisonLabel}";
            ComparisonText.Foreground = new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28));
        }
    }
}
