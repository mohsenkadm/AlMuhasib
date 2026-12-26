using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Qaid.Widgets.Catalog;
using Qaid.Widgets.Models;

namespace Qaid.Widgets.Presentation;

public partial class WidgetFace : UserControl
{
    private WidgetSnapshot? _snapshot;
    private WidgetInstanceSettings _instance = new();
    private bool _dark;
    private bool _compactPreview;

    public event EventHandler? ShortcutClicked;

    public WidgetFace()
    {
        InitializeComponent();
        SizeChanged += (_, _) =>
        {
            ClipFaceToRoundedCorners();
            RenderChart();
        };
        Loaded += (_, _) => ClipFaceToRoundedCorners();
    }

    public void Bind(
        WidgetSnapshot snapshot,
        WidgetInstanceSettings instance,
        bool darkTheme,
        bool compactPreview = false,
        bool showFooter = true)
    {
        _snapshot = snapshot;
        _instance = instance;
        _dark = darkTheme;
        _compactPreview = compactPreview;
        ApplyChrome();
        ApplyContent(showFooter);
        RenderChart();
    }

    public void Pulse()
    {
        var animation = new DoubleAnimation(0.78, 1, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        BeginAnimation(OpacityProperty, animation);
    }

    private void ApplyChrome()
    {
        var def = WidgetCatalog.Find(_instance.WidgetId);
        var accent = ParseColor(_instance.AccentOverride ?? def?.Accent ?? "#1565C0");
        var opacity = Math.Clamp(_instance.Opacity, 0.55, 1.0);
        var compact = _instance.DisplayStyle == WidgetDisplayStyle.Compact || _compactPreview;
        var shortcut = def?.Kind == WidgetKind.Shortcuts;
        if (shortcut)
        {
            ApplyAppIconChrome(def!, accent);
            return;
        }

        AppIconPanel.Visibility = Visibility.Collapsed;
        RootBorder.Padding = compact ? new Thickness(12, 10, 12, 10) : new Thickness(16, 14, 16, 14);
        RootBorder.CornerRadius = compact ? new CornerRadius(16) : new CornerRadius(20);
        RootBorder.BorderThickness = new Thickness(1);
        ClipFaceToRoundedCorners();
        RootBorder.Background = new SolidColorBrush(_dark
            ? Color.FromArgb((byte)(opacity * 214), 24, 30, 42)
            : Color.FromArgb((byte)(opacity * 232), 252, 252, 253));
        RootBorder.BorderBrush = new SolidColorBrush(_dark
            ? Color.FromArgb(55, 255, 255, 255)
            : Color.FromArgb(40, 15, 23, 42));
        IconBadge.Background = new SolidColorBrush(accent);
        IconGlyph.Text = Glyph(def?.Icon);
        ShortcutAction.Background = new SolidColorBrush(Color.FromArgb(36, accent.R, accent.G, accent.B));
        ShortcutActionText.Foreground = new SolidColorBrush(accent);
        ProgressTrack.Background = new SolidColorBrush(_dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(28, 15, 23, 42));
        var primary = _dark ? Colors.White : Color.FromRgb(17, 24, 39);
        var secondary = _dark ? Color.FromRgb(186, 196, 210) : Color.FromRgb(90, 102, 120);
        TitleText.Foreground = new SolidColorBrush(primary);
        SubtitleText.Foreground = new SolidColorBrush(secondary);
        PrimaryText.Foreground = new SolidColorBrush(primary);
        FooterText.Foreground = new SolidColorBrush(secondary);
        ItemsList.Foreground = new SolidColorBrush(primary);
        ShortcutTitle.Foreground = new SolidColorBrush(primary);
        ProgressFill.Background = new SolidColorBrush(accent);
        PrimaryText.FontSize = _instance.DisplayStyle == WidgetDisplayStyle.Emphasis
            ? (_instance.Size == WidgetSize.Small ? 26 : 32)
            : (_instance.Size == WidgetSize.Small || compact ? 22 : 28);
        ChartCanvas.Height = _instance.Size == WidgetSize.Large && !_compactPreview ? 78 : (_instance.Size == WidgetSize.Small ? 28 : 54);
    }

    private void ApplyAppIconChrome(WidgetDefinition def, Color accent)
    {
        RootBorder.Background = Brushes.Transparent;
        RootBorder.BorderBrush = Brushes.Transparent;
        RootBorder.BorderThickness = new Thickness(0);
        RootBorder.Padding = new Thickness(2);
        RootBorder.CornerRadius = new CornerRadius(0);
        RootBorder.Clip = null;

        var iconSize = _instance.Size == WidgetSize.Medium ? 76 : 64;
        AppIconTile.Width = iconSize;
        AppIconTile.Height = iconSize;
        AppIconTile.CornerRadius = new CornerRadius(Math.Round(iconSize * 0.28));
        AppIconTile.Background = new SolidColorBrush(accent);
        AppIconGlyph.Text = Glyph(def.Icon);
        AppIconGlyph.FontSize = Math.Round(iconSize * 0.42);
        AppIconLabel.Text = def.Title;
        AppIconLabelPlate.Visibility = _instance.ShowTitle ? Visibility.Visible : Visibility.Collapsed;
        AppIconPanel.Visibility = Visibility.Visible;
    }

    private void ClipFaceToRoundedCorners()
    {
        if (WidgetMetrics.IsShortcut(_instance.WidgetId))
        {
            RootBorder.Clip = null;
            return;
        }

        var width = RootBorder.ActualWidth > 0 ? RootBorder.ActualWidth : ActualWidth;
        var height = RootBorder.ActualHeight > 0 ? RootBorder.ActualHeight : ActualHeight;
        if (width <= 0 || height <= 0)
            return;

        var radius = RootBorder.CornerRadius.TopLeft;
        RootBorder.Clip = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
    }

    private void ApplyContent(bool showFooter)
    {
        if (_snapshot is null)
            return;

        var def = WidgetCatalog.Find(_instance.WidgetId);
        var small = _instance.Size == WidgetSize.Small || _compactPreview;
        HeaderPanel.Visibility = _instance.ShowTitle ? Visibility.Visible : Visibility.Collapsed;
        SubtitleText.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
        TitleText.Text = _snapshot.Title;
        SubtitleText.Text = _snapshot.SecondaryText;
        PrimaryText.Text = _snapshot.PrimaryText;
        ComparisonText.Text = _snapshot.ComparisonText;
        ApplyDeltaChip();

        var isShortcut = def?.Kind == WidgetKind.Shortcuts;
        AppIconPanel.Visibility = isShortcut ? Visibility.Visible : Visibility.Collapsed;
        ShortcutPanel.Visibility = Visibility.Collapsed;
        if (isShortcut)
        {
            RootBorder.Background = Brushes.Transparent;
            RootBorder.BorderBrush = Brushes.Transparent;
            RootBorder.BorderThickness = new Thickness(0);
            RootBorder.Clip = null;
            HeaderPanel.Visibility = Visibility.Collapsed;
            FooterPanel.Visibility = Visibility.Collapsed;
            PrimaryText.Visibility = Visibility.Collapsed;
            ItemsList.Visibility = Visibility.Collapsed;
            ChartCanvas.Visibility = Visibility.Collapsed;
            ProgressHost.Visibility = Visibility.Collapsed;
            return;
        }

        PrimaryText.Visibility = Visibility.Visible;

        var visibleItems = FilterItems(_snapshot.Items);
        var maxItems = _instance.Size == WidgetSize.Large ? 5 : 2;
        var showList = !isShortcut && visibleItems.Count > 0 && !small;
        ItemsList.ItemsSource = visibleItems.Take(maxItems).ToList();
        ItemsList.Visibility = showList ? Visibility.Visible : Visibility.Collapsed;
        if (showList && _instance.ShowChart && def?.ChartKind is WidgetChartKind.Line or WidgetChartKind.Sparkline or WidgetChartKind.Bar or WidgetChartKind.Donut)
            ItemsList.Margin = new Thickness(0, ChartCanvas.Height + 6, 0, 0);
        else
            ItemsList.Margin = new Thickness(0);

        FooterPanel.Visibility = showFooter && !small ? Visibility.Visible : Visibility.Collapsed;
        FooterText.Text = WidgetPreviewFactory.IsDesignPreview(_snapshot)
            ? "معاينة تصميم · ليست بيانات تشغيل"
            : _snapshot.HasError || _snapshot.IsStale
                ? "تعذر التحديث · عُرضت آخر قيم ناجحة"
                : $"آخر تحديث {_snapshot.UpdatedAt:HH:mm}";
        StatusDot.Fill = new SolidColorBrush(
            _snapshot.HasError || _snapshot.IsStale ? Color.FromRgb(180, 112, 48)
            : _snapshot.AccessDenied ? Color.FromRgb(176, 56, 56)
            : Color.FromRgb(46, 125, 90));
    }

    private List<WidgetListItem> FilterItems(IEnumerable<WidgetListItem> items)
    {
        var hidden = _instance.HiddenFields ?? [];
        return items.Where(i => !hidden.Contains(i.Title, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    private void ApplyDeltaChip()
    {
        if (_snapshot?.ComparisonPercent is not decimal pct || string.IsNullOrWhiteSpace(_snapshot.ComparisonText))
        {
            DeltaChip.Visibility = Visibility.Collapsed;
            ComparisonText.Text = _snapshot?.ComparisonText ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(ComparisonText.Text) && _instance.Size != WidgetSize.Small)
            {
                DeltaChip.Visibility = Visibility.Visible;
                DeltaChip.Background = new SolidColorBrush(_dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(28, 15, 23, 42));
                ComparisonText.Foreground = SubtitleText.Foreground;
            }
            return;
        }

        DeltaChip.Visibility = Visibility.Visible;
        var good = _snapshot.ComparisonPositiveIsGood ? pct >= 0 : pct <= 0;
        DeltaChip.Background = new SolidColorBrush(good
            ? Color.FromArgb(36, 46, 125, 90)
            : Color.FromArgb(36, 176, 56, 56));
        ComparisonText.Foreground = new SolidColorBrush(good
            ? (_dark ? Color.FromRgb(134, 196, 160) : Color.FromRgb(36, 110, 78))
            : (_dark ? Color.FromRgb(232, 154, 154) : Color.FromRgb(168, 52, 52)));
    }

    private void RenderChart()
    {
        ChartCanvas.Children.Clear();
        ProgressHost.Visibility = Visibility.Collapsed;
        ChartCanvas.Visibility = Visibility.Collapsed;
        if (_snapshot is null || !_instance.ShowChart)
            return;

        var def = WidgetCatalog.Find(_instance.WidgetId);
        if (def is null || def.ChartKind == WidgetChartKind.None)
            return;

        var accent = ParseColor(_instance.AccentOverride ?? def.Accent);
        if (def.ChartKind == WidgetChartKind.Progress)
        {
            if (_instance.Size == WidgetSize.Small || _compactPreview)
                return;
            var ratio = InventoryRatio(_snapshot);
            if (ratio is null)
                return;
            ProgressHost.Visibility = Visibility.Visible;
            var width = Math.Max(24, (ActualWidth > 0 ? ActualWidth : 240) - 40);
            ProgressFill.Width = Math.Max(12, width * ratio.Value);
            return;
        }

        if (_compactPreview && _instance.Size == WidgetSize.Small && _snapshot.Sparkline.Count < 2)
            return;

        if (def.ChartKind == WidgetChartKind.Donut)
        {
            var values = ParseItemValues(_snapshot.Items);
            if (values.Count < 2)
                return;
            ChartCanvas.Visibility = Visibility.Visible;
            DrawDonut(values, accent);
            return;
        }

        if (_snapshot.Sparkline.Count >= 2)
        {
            ChartCanvas.Visibility = Visibility.Visible;
            if (def.ChartKind == WidgetChartKind.Bar)
                DrawBars(_snapshot.Sparkline, accent);
            else
                DrawLine(_snapshot.Sparkline, accent, fill: def.ChartKind == WidgetChartKind.Line);
            return;
        }

        if (def.ChartKind == WidgetChartKind.Bar)
        {
            var values = ParseItemValues(_snapshot.Items);
            if (values.Count >= 2)
            {
                ChartCanvas.Visibility = Visibility.Visible;
                DrawBars(values, accent);
            }
        }
    }

    private static double? InventoryRatio(WidgetSnapshot snapshot)
    {
        var ratios = new List<double>();
        foreach (var item in snapshot.Items)
        {
            var qty = TryParseNumber(item.Value);
            var min = TryParseNumber(item.Subtitle);
            if (qty <= 0)
                continue;
            ratios.Add(min > 0 ? Math.Clamp(qty / min, 0.08, 1) : Math.Clamp(qty / 10d, 0.08, 1));
        }

        if (ratios.Count == 0)
            return null;
        return ratios.Average();
    }

    private void DrawLine(IReadOnlyList<double> values, Color accent, bool fill)
    {
        var w = ChartWidth();
        var h = ChartCanvas.Height;
        var min = values.Min();
        var max = values.Max();
        var range = Math.Max(1, max - min);
        var points = new PointCollection();
        for (var i = 0; i < values.Count; i++)
        {
            var x = i * (w / (values.Count - 1));
            var y = h - 6 - ((values[i] - min) / range * (h - 12));
            points.Add(new Point(x, y));
        }

        if (fill)
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(new Point(points[0].X, h), true, true);
                foreach (var p in points)
                    ctx.LineTo(p, true, false);
                ctx.LineTo(new Point(points[^1].X, h), true, false);
            }
            ChartCanvas.Children.Add(new Path
            {
                Data = geo,
                Fill = new SolidColorBrush(Color.FromArgb(40, accent.R, accent.G, accent.B))
            });
        }

        ChartCanvas.Children.Add(new Polyline
        {
            Points = points,
            Stroke = new SolidColorBrush(accent),
            StrokeThickness = 2.2,
            StrokeLineJoin = PenLineJoin.Round
        });
    }

    private void DrawBars(IReadOnlyList<double> values, Color accent)
    {
        var w = ChartWidth();
        var h = ChartCanvas.Height;
        var max = Math.Max(1, values.Max());
        var gap = 5d;
        var barW = Math.Max(6, (w - gap * (values.Count - 1)) / values.Count);
        for (var i = 0; i < values.Count; i++)
        {
            var bh = Math.Max(4, values[i] / max * (h - 8));
            var rect = new Rectangle
            {
                Width = barW,
                Height = bh,
                RadiusX = 3,
                RadiusY = 3,
                Fill = new SolidColorBrush(Color.FromArgb((byte)Math.Min(230, 150 + i * 12), accent.R, accent.G, accent.B))
            };
            Canvas.SetLeft(rect, i * (barW + gap));
            Canvas.SetTop(rect, h - bh);
            ChartCanvas.Children.Add(rect);
        }
    }

    private void DrawDonut(IReadOnlyList<double> values, Color accent)
    {
        var total = Math.Max(1, values.Sum());
        var size = Math.Min(ChartCanvas.Height, 72);
        var cx = size / 2 + 4;
        var cy = size / 2;
        var radius = size / 2 - 5;
        double start = -90;
        var palette = new[] { accent, Color.FromRgb(90, 122, 154), Color.FromRgb(46, 125, 90), Color.FromRgb(168, 112, 72), Color.FromRgb(96, 110, 140) };
        for (var i = 0; i < values.Count; i++)
        {
            var sweep = Math.Max(4, values[i] / total * 360);
            ChartCanvas.Children.Add(CreateArc(cx, cy, radius, start, sweep, palette[i % palette.Length]));
            start += sweep;
        }
    }

    private static Path CreateArc(double cx, double cy, double radius, double start, double sweep, Color color)
    {
        var startRad = start * Math.PI / 180;
        var endRad = (start + Math.Min(sweep, 359.9)) * Math.PI / 180;
        var p1 = new Point(cx + radius * Math.Cos(startRad), cy + radius * Math.Sin(startRad));
        var p2 = new Point(cx + radius * Math.Cos(endRad), cy + radius * Math.Sin(endRad));
        var fig = new PathFigure { StartPoint = p1, IsClosed = false };
        fig.Segments.Add(new ArcSegment(p2, new Size(radius, radius), 0, sweep > 180, SweepDirection.Clockwise, true));
        return new Path
        {
            Data = new PathGeometry([fig]),
            Stroke = new SolidColorBrush(color),
            StrokeThickness = 7,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
    }

    private double ChartWidth() =>
        Math.Max(40, ChartCanvas.ActualWidth > 0 ? ChartCanvas.ActualWidth : (ActualWidth > 0 ? ActualWidth - 36 : 220));

    private static List<double> ParseItemValues(IEnumerable<WidgetListItem> items)
    {
        var values = new List<double>();
        foreach (var item in items)
        {
            var n = TryParseNumber(item.Value);
            if (n > 0)
                values.Add(n);
        }
        return values;
    }

    private static double TryParseNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;
        var cleaned = new string(text.Where(c => char.IsDigit(c) || c is '.' or ',').ToArray()).Replace(",", "");
        return double.TryParse(cleaned, NumberStyles.Any, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }

    private static string Glyph(string? icon) => icon switch
    {
        "CashRegister" => "\uE8C7",
        "ChartLine" => "\uE9D2",
        "AccountCash" => "\uE8C7",
        "Safe" => "\uE8D7",
        "FileDocument" => "\uE8A5",
        "CartArrowDown" => "\uE719",
        "CashPlus" => "\uE710",
        "CashMultiple" => "\uE8C7",
        "CashMinus" => "\uE738",
        "ScaleBalance" => "\uE9D9",
        "PackageVariant" => "\uE7B8",
        "Alert" => "\uE7BA",
        "PackageDown" => "\uE7B8",
        "SwapHorizontal" => "\uE8AB",
        "Warehouse" => "\uE825",
        "AccountAlert" => "\uE7BA",
        "Truck" => "\uE806",
        "AccountStar" => "\uE734",
        "CashCheck" => "\uE73E",
        "CalendarAlert" => "\uE787",
        "PointOfSale" => "\uE8EF",
        "PackageVariantPlus" => "\uE710",
        "AccountPlus" => "\uE8FA",
        "ChartBox" => "\uE9D2",
        "ViewDashboard" => "\uE80F",
        "KeyboardReturn" => "\uE72B",
        "Factory" => "\uE7EE",
        "CalendarClock" => "\uE787",
        "Bank" => "\uE825",
        "Bell" => "\uE7E7",
        "Tune" => "\uE713",
        "Barcode" => "\uE8EC",
        "BarcodeScan" => "\uE8FE",
        "TrendingUp" => "\uE9D2",
        "Clipboard" => "\uE8A5",
        "Repair" => "\uE90F",
        "People" => "\uE716",
        _ => "\uE80F"
    };

    private static Color ParseColor(string hex)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex)!; }
        catch { return Color.FromRgb(21, 101, 192); }
    }

    private void ShortcutPanel_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        ShortcutClicked?.Invoke(this, EventArgs.Empty);
    }
}
