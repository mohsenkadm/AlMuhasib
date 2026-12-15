using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AlMuhasib.UI.ViewModels;

namespace AlMuhasib.UI.Views;

public partial class DocumentArchiveView : UserControl
{
    public DocumentArchiveView()
    {
        InitializeComponent();
    }

    private void Root_DragOver(object sender, DragEventArgs e)
    {
        var allowed = e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = allowed ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        if (DataContext is DocumentArchiveViewModel viewModel)
            viewModel.SetDragOver(allowed);
    }

    private void Root_DragLeave(object sender, DragEventArgs e)
    {
        if (DataContext is DocumentArchiveViewModel viewModel)
            viewModel.SetDragOver(false);
    }

    private void Root_Drop(object sender, DragEventArgs e)
    {
        if (DataContext is not DocumentArchiveViewModel viewModel)
            return;
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        viewModel.ReceiveDroppedFiles(files);
        e.Handled = true;
    }

    private void ArchiveFilterCombo_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ComboBox combo || IsInsideComboItem(e.OriginalSource as DependencyObject))
            return;

        combo.Focus();
        if (combo.IsDropDownOpen)
        {
            combo.IsDropDownOpen = false;
            combo.Dispatcher.BeginInvoke(() =>
            {
                if (!combo.IsDropDownOpen)
                    combo.IsDropDownOpen = true;
            });
        }
        else
        {
            combo.IsDropDownOpen = true;
        }

        e.Handled = true;
    }

    private static bool IsInsideComboItem(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is ComboBoxItem)
                return true;
            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }
}
