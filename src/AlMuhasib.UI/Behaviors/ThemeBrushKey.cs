using System.Windows;
using System.Windows.Controls;

namespace AlMuhasib.UI.Behaviors;

/// <summary>
/// يربط خلفية أو لون نص بمفتاح فرشاة في الثيم، فيتبدل مع الوضع الفاتح والداكن.
/// </summary>
public static class ThemeBrushKey
{
    public static readonly DependencyProperty BackgroundKeyProperty =
        DependencyProperty.RegisterAttached(
            "BackgroundKey",
            typeof(string),
            typeof(ThemeBrushKey),
            new PropertyMetadata(null, OnBackgroundKeyChanged));

    public static readonly DependencyProperty ForegroundKeyProperty =
        DependencyProperty.RegisterAttached(
            "ForegroundKey",
            typeof(string),
            typeof(ThemeBrushKey),
            new PropertyMetadata(null, OnForegroundKeyChanged));

    public static void SetBackgroundKey(DependencyObject element, string? value) =>
        element.SetValue(BackgroundKeyProperty, value);

    public static string? GetBackgroundKey(DependencyObject element) =>
        (string?)element.GetValue(BackgroundKeyProperty);

    public static void SetForegroundKey(DependencyObject element, string? value) =>
        element.SetValue(ForegroundKeyProperty, value);

    public static string? GetForegroundKey(DependencyObject element) =>
        (string?)element.GetValue(ForegroundKeyProperty);

    private static void OnBackgroundKeyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Border border)
            return;

        if (e.NewValue is string key && key.Length > 0)
            border.SetResourceReference(Border.BackgroundProperty, key);
        else
            border.ClearValue(Border.BackgroundProperty);
    }

    private static void OnForegroundKeyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not string key || key.Length == 0)
            return;

        if (element is TextBlock)
            element.SetResourceReference(TextBlock.ForegroundProperty, key);
        else if (element is Control)
            element.SetResourceReference(Control.ForegroundProperty, key);
    }
}
