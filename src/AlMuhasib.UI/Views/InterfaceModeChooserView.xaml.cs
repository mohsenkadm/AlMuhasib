using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using AlMuhasib.UI.ViewModels;

namespace AlMuhasib.UI.Views;

public partial class InterfaceModeChooserView
{
    private bool _choosing;

    public InterfaceModeChooserView() => InitializeComponent();

    private async void Choose_Click(object sender, RoutedEventArgs e)
    {
        if (_choosing || sender is not Button button || button.Tag is not string mode)
            return;

        if (DataContext is not MainWindowViewModel viewModel)
            return;

        _choosing = true;
        AdvancedButton.IsEnabled = false;
        SimpleButton.IsEnabled = false;

        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        OverlayRoot.BeginAnimation(OpacityProperty, fade);
        await Task.Delay(170);
        viewModel.ChooseInterfaceModeCommand.Execute(mode);
    }
}
