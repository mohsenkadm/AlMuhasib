using System.Windows;
using System.Windows.Media;

namespace AlMuhasib.UI.Controls.Story;

/// <summary>شريط تقدّم نحيف بأسلوب Stories — يُرسم مباشرة بلا قالب لتقليل الكلفة.</summary>
public sealed class StoryProgressBar : FrameworkElement
{
    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(
        nameof(Fraction), typeof(double), typeof(StoryProgressBar),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(StoryProgressBar),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x8A, 0x99)),
            FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillBrushProperty = DependencyProperty.Register(
        nameof(FillBrush), typeof(Brush), typeof(StoryProgressBar),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Fraction
    {
        get => (double)GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public Brush FillBrush
    {
        get => (Brush)GetValue(FillBrushProperty);
        set => SetValue(FillBrushProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0)
            return;

        var radius = h / 2;
        drawingContext.DrawRoundedRectangle(TrackBrush, null, new Rect(0, 0, w, h), radius, radius);

        var fraction = Math.Clamp(Fraction, 0d, 1d);
        if (fraction <= 0)
            return;

        var fillWidth = Math.Max(h, w * fraction);
        drawingContext.DrawRoundedRectangle(FillBrush, null, new Rect(0, 0, Math.Min(fillWidth, w), h), radius, radius);
    }
}
