using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AlMuhasib.UI.Controls;

namespace AlMuhasib.UI.Behaviors;

/// <summary>
/// Attached behavior for invoice DataGrids:
/// - Tab/focus into a TextBox auto-selects all text for immediate overwrite
/// - Enter on the last row triggers the AddRow command
/// </summary>
public static class InvoiceDataGridBehavior
{
    private static int _suppressEnterCount;

    public static readonly DependencyProperty EnableProperty =
        DependencyProperty.RegisterAttached("Enable", typeof(bool), typeof(InvoiceDataGridBehavior),
            new PropertyMetadata(false, OnEnableChanged));

    public static bool GetEnable(DependencyObject obj) => (bool)obj.GetValue(EnableProperty);
    public static void SetEnable(DependencyObject obj, bool value) => obj.SetValue(EnableProperty, value);

    public static readonly DependencyProperty AddRowCommandProperty =
        DependencyProperty.RegisterAttached("AddRowCommand", typeof(ICommand), typeof(InvoiceDataGridBehavior));

    public static ICommand? GetAddRowCommand(DependencyObject obj) => (ICommand?)obj.GetValue(AddRowCommandProperty);
    public static void SetAddRowCommand(DependencyObject obj, ICommand? value) => obj.SetValue(AddRowCommandProperty, value);

    /// <summary>Enter داخل عمود الكمية ينزل للصف التالي بدل القفز لعمود المنتج.</summary>
    public static readonly DependencyProperty QuantityEnterMovesDownProperty =
        DependencyProperty.RegisterAttached("QuantityEnterMovesDown", typeof(bool), typeof(InvoiceDataGridBehavior),
            new PropertyMetadata(false));

    public static bool GetQuantityEnterMovesDown(DependencyObject obj) => (bool)obj.GetValue(QuantityEnterMovesDownProperty);
    public static void SetQuantityEnterMovesDown(DependencyObject obj, bool value) => obj.SetValue(QuantityEnterMovesDownProperty, value);

    /// <summary>يتجاهل ضغطة Enter التالية على الجدول (بعد حوار الكمية السريع).</summary>
    public static void SuppressEnterOnce() => _suppressEnterCount = 2;

    private static void OnEnableChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DataGrid grid) return;

        if ((bool)e.NewValue)
        {
            grid.PreviewKeyDown += OnPreviewKeyDown;
            grid.GotFocus += OnGotFocus;
        }
        else
        {
            grid.PreviewKeyDown -= OnPreviewKeyDown;
            grid.GotFocus -= OnGotFocus;
        }
    }

    private static void OnGotFocus(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is TextBox textBox)
        {
            textBox.Dispatcher.BeginInvoke(new Action(() =>
            {
                textBox.SelectAll();
            }), System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    private static void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not DataGrid grid) return;

        var quantityStep = ResolveQuantityStep(grid, e);
        if (quantityStep == 0 && e.Key != Key.Enter)
            return;

        if (e.Key == Key.Enter && _suppressEnterCount > 0)
        {
            _suppressEnterCount--;
            e.Handled = true;
            return;
        }

        // بحث المنتج يعالج Enter بنفسه
        if (FindAncestor<ProductQuickSearchBox>(e.OriginalSource as DependencyObject) is not null)
            return;

        if (quantityStep != 0)
        {
            MoveQuantityRow(grid, e, quantityStep);
            return;
        }

        var currentIndex = grid.Items.IndexOf(grid.CurrentItem);
        if (currentIndex < 0)
            return;

        // من عمود الكمية: انتقل لصف جديد على عمود المنتج فقط (وليس إعادة فتح بحث الصف الحالي)
        var targetColumn = grid.Columns.Count > 1 ? grid.Columns[1] : grid.CurrentColumn;

        if (currentIndex == grid.Items.Count - 1)
        {
            var cmd = GetAddRowCommand(grid);
            if (cmd is not null && cmd.CanExecute(null))
            {
                cmd.Execute(null);
                grid.Dispatcher.BeginInvoke(new Action(() =>
                {
                    var newItem = grid.Items[grid.Items.Count - 1];
                    grid.ScrollIntoView(newItem);
                    if (grid.SelectionUnit == DataGridSelectionUnit.FullRow)
                        grid.SelectedItem = newItem;
                    grid.CurrentCell = new DataGridCellInfo(newItem, targetColumn ?? grid.Columns[0]);
                    try { grid.BeginEdit(); } catch (InvalidOperationException) { }
                    FocusFirstTextBoxInCurrentCellDeferred(grid);
                }), System.Windows.Threading.DispatcherPriority.Background);
                e.Handled = true;
            }
        }
        else
        {
            grid.Dispatcher.BeginInvoke(new Action(() =>
            {
                var nextItem = grid.Items[currentIndex + 1];
                if (grid.SelectionUnit == DataGridSelectionUnit.FullRow)
                    grid.SelectedItem = nextItem;
                grid.CurrentCell = new DataGridCellInfo(nextItem, targetColumn ?? grid.Columns[1]);
                try { grid.BeginEdit(); } catch (InvalidOperationException) { }
                FocusFirstTextBoxInCurrentCellDeferred(grid);
            }), System.Windows.Threading.DispatcherPriority.Background);
            e.Handled = true;
        }
    }

    private static int ResolveQuantityStep(DataGrid grid, KeyEventArgs e)
    {
        if (!GetQuantityEnterMovesDown(grid))
            return 0;
        if (e.OriginalSource is not TextBox)
            return 0;

        var cell = FindAncestor<DataGridCell>(e.OriginalSource as DependencyObject);
        if (!string.Equals(cell?.Column?.Header?.ToString(), "الكمية", StringComparison.Ordinal))
            return 0;

        if (e.Key == Key.Down)
            return 1;
        if (e.Key == Key.Up)
            return -1;
        if (e.Key == Key.Enter)
            return (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift ? -1 : 1;
        return 0;
    }

    private static void MoveQuantityRow(DataGrid grid, KeyEventArgs e, int step)
    {
        if (e.OriginalSource is TextBox textBox)
            BindingOperations.GetBindingExpression(textBox, TextBox.TextProperty)?.UpdateSource();

        var cell = FindAncestor<DataGridCell>(e.OriginalSource as DependencyObject);
        var column = cell?.Column ?? grid.CurrentColumn;
        var currentItem = cell?.DataContext ?? grid.CurrentItem;
        if (column is null || currentItem is null)
            return;

        var currentIndex = grid.Items.IndexOf(currentItem);
        if (currentIndex < 0)
            return;

        var nextIndex = currentIndex + step;
        if (nextIndex < 0)
        {
            e.Handled = true;
            return;
        }

        if (nextIndex >= grid.Items.Count)
        {
            if (step > 0)
            {
                var cmd = GetAddRowCommand(grid);
                if (cmd is not null && cmd.CanExecute(null))
                {
                    cmd.Execute(null);
                    FocusQuantityCell(grid, grid.Items[grid.Items.Count - 1], column);
                }
            }

            e.Handled = true;
            return;
        }

        FocusQuantityCell(grid, grid.Items[nextIndex], column);
        e.Handled = true;
    }

    private static void FocusQuantityCell(DataGrid grid, object item, DataGridColumn column)
    {
        grid.Dispatcher.BeginInvoke(() =>
        {
            grid.ScrollIntoView(item, column);
            grid.UpdateLayout();
            grid.CurrentCell = new DataGridCellInfo(item, column);
            if (grid.SelectionUnit == DataGridSelectionUnit.Cell)
            {
                grid.SelectedCells.Clear();
                grid.SelectedCells.Add(grid.CurrentCell);
            }
            else
            {
                grid.SelectedItem = item;
            }

            try { grid.BeginEdit(); } catch (InvalidOperationException) { }
            if (!FocusFirstTextBoxInCurrentCell(grid))
            {
                grid.Dispatcher.BeginInvoke(() =>
                {
                    grid.ScrollIntoView(item, column);
                    grid.UpdateLayout();
                    FocusFirstTextBoxInCurrentCell(grid);
                }, DispatcherPriority.Loaded);
            }
        }, DispatcherPriority.Input);
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
                return match;
            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private static void FocusFirstTextBoxInCurrentCellDeferred(DataGrid grid)
    {
        grid.Dispatcher.BeginInvoke(() => FocusFirstTextBoxInCurrentCell(grid), DispatcherPriority.Input);
    }

    private static bool FocusFirstTextBoxInCurrentCell(DataGrid grid)
    {
        var cell = GetCurrentCell(grid);
        var textBox = cell is null ? null : FindVisualChild<TextBox>(cell);
        if (textBox is null)
            return false;

        textBox.Focus();
        textBox.SelectAll();
        return true;
    }

    private static DataGridCell? GetCurrentCell(DataGrid grid)
    {
        if (grid.CurrentCell.Item == null || grid.CurrentCell.Column == null) return null;
        var row = (DataGridRow?)grid.ItemContainerGenerator.ContainerFromItem(grid.CurrentCell.Item);
        if (row is null) return null;
        var presenter = FindVisualChild<DataGridCellsPresenter>(row);
        if (presenter is null) return null;
        var colIndex = grid.CurrentCell.Column.DisplayIndex;
        return (DataGridCell?)presenter.ItemContainerGenerator.ContainerFromIndex(colIndex);
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) return found;
            var result = FindVisualChild<T>(child);
            if (result is not null) return result;
        }
        return null;
    }
}
