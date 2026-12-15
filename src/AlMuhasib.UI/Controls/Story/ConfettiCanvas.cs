using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace AlMuhasib.UI.Controls.Story;

/// <summary>قصاصات احتفال خفيفة (عدد قليل من العناصر) — تُنظّف نفسها عند الانتهاء.</summary>
public sealed class ConfettiCanvas : Canvas
{
    private static readonly Color[] Palette =
    [
        Color.FromRgb(0xF5, 0xB3, 0x01), Color.FromRgb(0x10, 0xB9, 0x81), Color.FromRgb(0x25, 0x63, 0xEB),
        Color.FromRgb(0xEC, 0x48, 0x99), Color.FromRgb(0x8B, 0x5C, 0xF6), Color.FromRgb(0x06, 0xB6, 0xD4)
    ];

    private readonly Random _random = new();

    public ConfettiCanvas()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public void Start(int count = 60)
    {
        Stop();
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 10 || height < 10)
            return;

        for (var i = 0; i < count; i++)
        {
            var size = 6 + _random.NextDouble() * 8;
            var particle = new Rectangle
            {
                Width = size,
                Height = size * (0.5 + _random.NextDouble() * 0.8),
                Fill = new SolidColorBrush(Palette[_random.Next(Palette.Length)]),
                RadiusX = 2,
                RadiusY = 2,
                Opacity = 0.9,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };

            var translate = new TranslateTransform();
            var rotate = new RotateTransform();
            var group = new TransformGroup();
            group.Children.Add(rotate);
            group.Children.Add(translate);
            particle.RenderTransform = group;

            Children.Add(particle);
            SetLeft(particle, _random.NextDouble() * width);
            SetTop(particle, -30);

            var duration = TimeSpan.FromMilliseconds(2400 + _random.NextDouble() * 2200);
            var delay = TimeSpan.FromMilliseconds(_random.NextDouble() * 900);

            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, height + 60, duration)
            {
                BeginTime = delay,
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
            });
            translate.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(0, (_random.NextDouble() - 0.5) * 220, duration) { BeginTime = delay });
            rotate.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(0, (_random.NextDouble() - 0.5) * 900, duration) { BeginTime = delay });

            var fade = new DoubleAnimation(0.9, 0, TimeSpan.FromMilliseconds(500))
            {
                BeginTime = delay + duration - TimeSpan.FromMilliseconds(500)
            };
            var captured = particle;
            fade.Completed += (_, _) => Children.Remove(captured);
            particle.BeginAnimation(OpacityProperty, fade);
        }
    }

    public void Stop()
    {
        foreach (UIElement child in Children)
        {
            child.BeginAnimation(OpacityProperty, null);
            if (child.RenderTransform is TransformGroup group)
            {
                foreach (var t in group.Children)
                {
                    switch (t)
                    {
                        case TranslateTransform tt:
                            tt.BeginAnimation(TranslateTransform.XProperty, null);
                            tt.BeginAnimation(TranslateTransform.YProperty, null);
                            break;
                        case RotateTransform rt:
                            rt.BeginAnimation(RotateTransform.AngleProperty, null);
                            break;
                    }
                }
            }
        }

        Children.Clear();
    }
}
