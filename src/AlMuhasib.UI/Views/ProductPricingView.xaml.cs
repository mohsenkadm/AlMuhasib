using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.ViewModels;

namespace AlMuhasib.UI.Views;

public partial class ProductPricingView : UserControl
{
    private TextBox? _quickAddBox;
    public ProductPricingView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) =>
        {
            SyncCurrencyColumns();
            if (DataContext is ProductPricingViewModel { CanAdd: true })
                FocusQuickAddBox();
        };
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ProductPricingViewModel oldVm)
        {
            oldVm.PropertyChanged -= OnVmPropertyChanged;
            oldVm.FocusRowRequested -= OnFocusRowRequested;
            oldVm.FocusQuickAddRequested -= OnFocusQuickAddRequested;
        }

        if (e.NewValue is ProductPricingViewModel newVm)
        {
            newVm.PropertyChanged += OnVmPropertyChanged;
            newVm.FocusRowRequested += OnFocusRowRequested;
            newVm.FocusQuickAddRequested += OnFocusQuickAddRequested;
        }

        SyncCurrencyColumns();
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null
            or nameof(ProductPricingViewModel.ShowMultiCurrency)
            or nameof(ProductPricingViewModel.SelectedCurrencyChoice)
            or nameof(ProductPricingViewModel.IsUsdPricing))
            SyncCurrencyColumns();
    }

    private void SyncCurrencyColumns()
    {
        var usd = IsUsdMode();
        SetColumnVisibility(ColSalePriceIqd, !usd);
        SetColumnVisibility(ColPurchasePriceIqd, !usd);
        SetColumnVisibility(ColSalePriceUsd, usd);
        SetColumnVisibility(ColPurchasePriceUsd, usd);
    }

    private static void SetColumnVisibility(DataGridColumn? column, bool visible)
    {
        if (column is not null)
            column.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool IsUsdMode() => DataContext is ProductPricingViewModel { IsUsdPricing: true };

    private void OnFocusRowRequested(ProductPriceEditRow row, ProductPricingFocus target)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (target == ProductPricingFocus.Product)
                FocusColumn(row, ColProduct);
            else
                FocusSale(row);
        }, DispatcherPriority.Loaded);
    }

    private void QuickAddBox_Loaded(object sender, RoutedEventArgs e) =>
        _quickAddBox = sender as TextBox;

    private void FocusQuickAddBox(bool selectAll = false)
    {
        if (_quickAddBox is null)
            return;
        _quickAddBox.Focus();
        if (selectAll)
            _quickAddBox.SelectAll();
    }

    private void OnFocusQuickAddRequested() => FocusQuickAddBox(selectAll: true);

    private void FocusSale(ProductPriceEditRow row)
    {
        var column = IsUsdMode() ? ColSalePriceUsd : ColSalePriceIqd;
        FocusColumn(row, column);
    }

    private void FocusColumn(ProductPriceEditRow row, DataGridColumn? column, bool allowRetry = true)
    {
        if (column is null)
            return;

        PricingGrid.ScrollIntoView(row, column);
        PricingGrid.UpdateLayout();
        PricingGrid.CurrentCell = new DataGridCellInfo(row, column);
        if (PricingGrid.SelectionUnit == DataGridSelectionUnit.Cell)
        {
            PricingGrid.SelectedCells.Clear();
            PricingGrid.SelectedCells.Add(PricingGrid.CurrentCell);
        }

        var container = PricingGrid.ItemContainerGenerator.ContainerFromItem(row) as DataGridRow;
        var presenter = container is null ? null : FindVisualChild<DataGridCellsPresenter>(container);
        var cell = presenter?.ItemContainerGenerator.ContainerFromIndex(column.DisplayIndex) as DataGridCell;
        var box = cell is null ? null : FindVisualChild<TextBox>(cell);
        if (box is null)
        {
            if (allowRetry)
            {
                Dispatcher.BeginInvoke(
                    () => FocusColumn(row, column, allowRetry: false),
                    DispatcherPriority.Loaded);
            }
            return;
        }

        box.Focus();
        box.SelectAll();
    }

    private void QuickAddBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not ProductPricingViewModel vm)
            return;

        e.Handled = true;
        vm.QuickAddCommand.Execute(null);
    }

    private void PricingGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (e.OriginalSource is TextBox { Tag: "ProductQuery", DataContext: ProductPriceEditRow { IsProductPopupOpen: true } })
                return;

            FocusQuickAddBox(selectAll: true);
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Enter || (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
            return;
        if (e.OriginalSource is not TextBox { Tag: string tag, DataContext: ProductPriceEditRow { Id: 0 } row })
            return;

        var usd = IsUsdMode();
        var saleTag = usd ? "SalePriceUsd" : "SalePrice";
        var purchaseTag = usd ? "PurchasePriceUsd" : "PurchasePrice";
        if (tag == saleTag)
        {
            CommitTextBox(e.OriginalSource as TextBox);
            e.Handled = true;
            FocusColumn(row, usd ? ColPurchasePriceUsd : ColPurchasePriceIqd);
        }
        else if (tag == purchaseTag)
        {
            CommitTextBox(e.OriginalSource as TextBox);
            e.Handled = true;
            FocusQuickAddBox(selectAll: true);
        }
    }

    private static void CommitTextBox(TextBox? box)
    {
        if (box is null)
            return;
        BindingOperations.GetBindingExpression(box, TextBox.TextProperty)?.UpdateSource();
    }

    private async void ProductQuery_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: ProductPriceEditRow row })
            return;

        if (e.Key == Key.Escape)
        {
            row.CloseProductPopupCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Enter)
            return;

        e.Handled = true;
        try
        {
            if (await row.TryAcceptQueryAsync())
                FocusSale(row);
        }
        catch (Exception ex)
        {
            if (DataContext is ProductPricingViewModel vm)
                vm.StatusMessage = ex.Message;
        }
    }

    private void ProductQuery_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not TextBox { DataContext: ProductPriceEditRow row })
            return;

        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (sender is TextBox box && box.IsKeyboardFocusWithin)
                return;
            if (Mouse.DirectlyOver is DependencyObject over && IsInsidePopup(over))
                return;
            row.IsProductPopupOpen = false;
        });
    }

    private static bool IsInsidePopup(DependencyObject? current)
    {
        while (current is not null)
        {
            if (current is Popup || current.GetType().Name == "PopupRoot")
                return true;

            DependencyObject? parent = VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current);
            if (parent is null && current is FrameworkElement element)
                parent = element.Parent;
            current = parent;
        }

        return false;
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found)
                return found;
            var nested = FindVisualChild<T>(child);
            if (nested is not null)
                return nested;
        }

        return null;
    }
}
