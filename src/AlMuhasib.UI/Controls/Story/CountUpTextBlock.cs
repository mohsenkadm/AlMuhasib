using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;

namespace AlMuhasib.UI.Controls.Story;

public enum CountUpMode
{
    Iqd,
    Usd,
    Number,
    Percent
}

/// <summary>TextBlock يعدّ تصاعدياً من الصفر إلى القيمة الهدف (يُعطَّل عند تقليل الحركة).</summary>
public sealed class CountUpTextBlock : TextBlock
{
    public static readonly DependencyProperty TargetValueProperty = DependencyProperty.Register(
        nameof(TargetValue), typeof(double), typeof(CountUpTextBlock),
        new PropertyMetadata(0d, (d, _) => ((CountUpTextBlock)d).Restart()));

    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(
        nameof(Mode), typeof(CountUpMode), typeof(CountUpTextBlock),
        new PropertyMetadata(CountUpMode.Number, (d, _) => ((CountUpTextBlock)d).Restart()));

    public static readonly DependencyProperty AnimateEnabledProperty = DependencyProperty.Register(
        nameof(AnimateEnabled), typeof(bool), typeof(CountUpTextBlock),
        new PropertyMetadata(true));

    public static readonly DependencyProperty DurationMsProperty = DependencyProperty.Register(
        nameof(DurationMs), typeof(int), typeof(CountUpTextBlock),
        new PropertyMetadata(1100));

    private static readonly DependencyProperty DisplayValueProperty = DependencyProperty.Register(
        nameof(DisplayValue), typeof(double), typeof(CountUpTextBlock),
        new PropertyMetadata(0d, (d, e) => ((CountUpTextBlock)d).Render((double)e.NewValue)));

    public CountUpTextBlock()
    {
        Loaded += (_, _) => Restart();
        Unloaded += (_, _) => BeginAnimation(DisplayValueProperty, null);
    }

    public double TargetValue
    {
        get => (double)GetValue(TargetValueProperty);
        set => SetValue(TargetValueProperty, value);
    }

    public CountUpMode Mode
    {
        get => (CountUpMode)GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    public bool AnimateEnabled
    {
        get => (bool)GetValue(AnimateEnabledProperty);
        set => SetValue(AnimateEnabledProperty, value);
    }

    public int DurationMs
    {
        get => (int)GetValue(DurationMsProperty);
        set => SetValue(DurationMsProperty, value);
    }

    private double DisplayValue
    {
        get => (double)GetValue(DisplayValueProperty);
        set => SetValue(DisplayValueProperty, value);
    }

    private void Restart()
    {
        BeginAnimation(DisplayValueProperty, null);
        var target = TargetValue;

        if (!AnimateEnabled || !IsLoaded || Math.Abs(target) < 0.5)
        {
            DisplayValue = target;
            Render(target);
            return;
        }

        DisplayValue = 0;
        BeginAnimation(DisplayValueProperty, new DoubleAnimation(0, target, TimeSpan.FromMilliseconds(DurationMs))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        });
    }

    private void Render(double value)
    {
        var amount = (decimal)value;
        Text = Mode switch
        {
            CountUpMode.Iqd => AccountingCurrencyHelper.Format(amount, AccountingCurrency.IQD),
            CountUpMode.Usd => AccountingCurrencyHelper.Format(amount, AccountingCurrency.USD),
            CountUpMode.Percent => amount.ToString("0.#", CultureInfo.InvariantCulture) + "%",
            _ => amount.ToString("N0", CultureInfo.InvariantCulture)
        };
    }
}
