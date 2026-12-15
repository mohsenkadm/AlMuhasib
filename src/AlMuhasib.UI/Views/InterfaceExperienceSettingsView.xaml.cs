using System.Windows;
using System.Windows.Input;
using AlMuhasib.UI.ViewModels;

namespace AlMuhasib.UI.Views;

public partial class InterfaceExperienceSettingsView
{
    public InterfaceExperienceSettingsView() => InitializeComponent();

    private void SelectAdvancedMode(object sender, RoutedEventArgs e)
    {
        if (DataContext is InterfaceExperienceSettingsViewModel viewModel)
            viewModel.IsSimpleMode = false;
    }

    private void SelectSimpleMode(object sender, RoutedEventArgs e)
    {
        if (DataContext is InterfaceExperienceSettingsViewModel viewModel)
            viewModel.IsSimpleMode = true;
    }

    private void DragHandle_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not int slot)
            return;

        DragDrop.DoDragDrop(element, slot.ToString(), DragDropEffects.Move);
    }

    private void Row_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.StringFormat)
            ? DragDropEffects.Move
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Row_Drop(object sender, DragEventArgs e)
    {
        if (DataContext is not InterfaceExperienceSettingsViewModel viewModel)
            return;
        if (sender is not FrameworkElement element || element.Tag is not int target)
            return;
        if (!int.TryParse(e.Data.GetData(DataFormats.StringFormat) as string, out var source))
            return;

        viewModel.MoveTile(source, target);
    }
}
