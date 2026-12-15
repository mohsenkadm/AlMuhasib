using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using AlMuhasib.Core.Models;
using AlMuhasib.UI.Charts;
using LiveChartsCore;

namespace AlMuhasib.UI.Views;

public partial class ProductAnalyticsDetailWindow : Window
{
    public ProductAnalyticsDetailWindow(ProductAnalyticsDetail detail)
    {
        InitializeComponent();
        DataContext = detail;
        var trend = detail.Trend;
        TrendChart.Series = new ISeries[]
        {
            ChartThemeConfig.Line(trend.Select(p => p.SalesAmount).ToArray(), "صافي المبيعات", 0)
        };
        TrendChart.XAxes = [ChartThemeConfig.CreateXAxis(trend.Select(p => p.Label).ToArray(), trend.Count > 10 ? -35 : 0)];
        TrendChart.YAxes = [ChartThemeConfig.CreateYAxis(forceNonNegative: false)];
        BalanceNote.Visibility = string.IsNullOrWhiteSpace(detail.BalanceNote)
            ? Visibility.Collapsed
            : Visibility.Visible;

        SourceInitialized += (_, _) => SyncToOwner();
        Loaded += Window_Loaded;
        Closed += Window_Closed;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (Owner is not null)
        {
            Owner.LocationChanged += Owner_BoundsChanged;
            Owner.SizeChanged += Owner_BoundsChanged;
            Owner.StateChanged += Owner_BoundsChanged;
        }

        SyncToOwner();
        PlayOpenAnimation();
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        if (Owner is null)
            return;

        Owner.LocationChanged -= Owner_BoundsChanged;
        Owner.SizeChanged -= Owner_BoundsChanged;
        Owner.StateChanged -= Owner_BoundsChanged;
    }

    private void Owner_BoundsChanged(object? sender, EventArgs e) => SyncToOwner();

    private void SyncToOwner()
    {
        if (Owner is null)
            return;

        var topLeft = Owner.PointToScreen(new Point(0, 0));
        var width = Math.Max(640, Owner.ActualWidth);
        var height = Math.Max(480, Owner.ActualHeight);

        Left = topLeft.X;
        Top = topLeft.Y;
        Width = width;
        Height = height;

        DialogCard.Width = Math.Min(1080, Math.Max(640, width - 64));
        DialogCard.MaxHeight = Math.Max(420, height - 48);
    }

    private void PlayOpenAnimation()
    {
        Backdrop.Opacity = 0;
        DialogCard.Opacity = 0;
        if (DialogCard.RenderTransform is ScaleTransform scale)
            scale.ScaleX = scale.ScaleY = 0.96;

        Backdrop.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        DialogCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });

        var grow = new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        if (DialogCard.RenderTransform is ScaleTransform transform)
        {
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Backdrop_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == Backdrop)
            Close();
    }
}
