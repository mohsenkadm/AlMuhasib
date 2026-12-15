using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AlMuhasib.UI.Services.InvoiceDesign;

namespace AlMuhasib.UI.Controls.InvoiceDesign;

public partial class ColorFieldControl : UserControl
{
    public static readonly DependencyProperty ColorValueProperty =
        DependencyProperty.Register(
            nameof(ColorValue),
            typeof(string),
            typeof(ColorFieldControl),
            new FrameworkPropertyMetadata(
                "#FFFFFF",
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnColorValueChanged));

    public static readonly DependencyProperty AllowTransparentProperty =
        DependencyProperty.Register(
            nameof(AllowTransparent),
            typeof(bool),
            typeof(ColorFieldControl),
            new PropertyMetadata(true));

    public ColorFieldControl()
    {
        InitializeComponent();
        Loaded += (_, _) => SyncUi(ColorValue);
    }

    public string ColorValue
    {
        get => (string)GetValue(ColorValueProperty);
        set => SetValue(ColorValueProperty, value);
    }

    public bool AllowTransparent
    {
        get => (bool)GetValue(AllowTransparentProperty);
        set => SetValue(AllowTransparentProperty, value);
    }

    private static void OnColorValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ColorFieldControl control)
            control.SyncUi(e.NewValue as string);
    }

    private void SyncUi(string? hex)
    {
        if (HexBox is null || Swatch is null) return;
        if (!string.Equals(HexBox.Text, hex, StringComparison.OrdinalIgnoreCase))
            HexBox.Text = hex ?? string.Empty;
        Swatch.Background = ColorPickerHelper.ToBrush(hex);
    }

    private void Pick_Click(object sender, RoutedEventArgs e)
    {
        var owner = Window.GetWindow(this);
        var picked = ColorPickerHelper.Pick(ColorValue, owner);
        if (picked is null) return;
        ColorValue = picked;
    }

    private void HexBox_LostFocus(object sender, RoutedEventArgs e) => ApplyHexText();

    private void HexBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyHexText();
            e.Handled = true;
        }
    }

    private void ApplyHexText()
    {
        var text = HexBox.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            if (AllowTransparent)
                ColorValue = "Transparent";
            return;
        }

        if (!text.StartsWith('#') && text.Length is 6 or 8)
            text = "#" + text;

        try
        {
            _ = System.Windows.Media.ColorConverter.ConvertFromString(text);
            ColorValue = text;
        }
        catch
        {
            SyncUi(ColorValue);
        }
    }
}
