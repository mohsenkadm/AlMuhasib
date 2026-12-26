using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AlMuhasib.UI.ViewModels;

namespace AlMuhasib.UI.Views;

public partial class InterfaceExperienceSettingsView
{
    private Border? _dropHighlight;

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

        var card = FindCard(VisualTreeHelper.GetParent(element));
        if (card is not null)
            card.Opacity = 0.58;

        try
        {
            DragDrop.DoDragDrop(element, slot.ToString(), DragDropEffects.Move);
        }
        finally
        {
            if (card is not null)
                card.Opacity = 1;
            ClearDropHighlight();
        }
    }

    private void Row_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.StringFormat)
            ? DragDropEffects.Move
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Row_DragEnter(object sender, DragEventArgs e)
    {
        if (sender is Border card && e.Data.GetDataPresent(DataFormats.StringFormat))
            HighlightDropTarget(card);
    }

    private void Row_DragLeave(object sender, DragEventArgs e)
    {
        if (sender is Border card && ReferenceEquals(card, _dropHighlight))
            ClearDropHighlight();
    }

    private void Row_Drop(object sender, DragEventArgs e)
    {
        ClearDropHighlight();

        if (DataContext is not InterfaceExperienceSettingsViewModel viewModel)
            return;
        if (sender is not FrameworkElement element || element.Tag is not int target)
            return;
        if (!int.TryParse(e.Data.GetData(DataFormats.StringFormat) as string, out var source))
            return;

        viewModel.MoveTile(source, target);
    }

    private void HighlightDropTarget(Border card)
    {
        if (ReferenceEquals(card, _dropHighlight))
            return;

        ClearDropHighlight();
        _dropHighlight = card;
        card.BorderBrush = new SolidColorBrush(Color.FromRgb(0x1A, 0x4D, 0x82));
        card.BorderThickness = new Thickness(1.5);
        card.Opacity = 0.94;
    }

    private void ClearDropHighlight()
    {
        if (_dropHighlight is null)
            return;

        _dropHighlight.ClearValue(Border.BorderBrushProperty);
        _dropHighlight.ClearValue(Border.BorderThicknessProperty);
        _dropHighlight.Opacity = 1;
        _dropHighlight = null;
    }

    private static Border? FindCard(DependencyObject? start)
    {
        while (start is not null)
        {
            if (start is Border border && border.Tag is int)
                return border;
            start = VisualTreeHelper.GetParent(start);
        }

        return null;
    }
}
