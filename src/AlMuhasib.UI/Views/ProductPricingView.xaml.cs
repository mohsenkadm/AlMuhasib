using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.ViewModels;

namespace AlMuhasib.UI.Views;

public partial class ProductPricingView : UserControl
{
    public ProductPricingView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => SyncCurrencyColumns();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ProductPricingViewModel oldVm)
            oldVm.PropertyChanged -= OnVmPropertyChanged;
        if (e.NewValue is ProductPricingViewModel newVm)
            newVm.PropertyChanged += OnVmPropertyChanged;
        SyncCurrencyColumns();
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(ProductPricingViewModel.ShowMultiCurrency))
            SyncCurrencyColumns();
    }

    private void SyncCurrencyColumns()
    {
        var show = DataContext is ProductPricingViewModel vm && vm.ShowMultiCurrency;
        var visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (ColSalePriceUsd is not null)
            ColSalePriceUsd.Visibility = visibility;
        if (ColPurchasePriceUsd is not null)
            ColPurchasePriceUsd.Visibility = visibility;
    }

    private void ProductQuery_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: ProductPriceEditRow row })
            return;

        if (e.Key == Key.Escape)
        {
            row.CloseProductPopupCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && row.IsProductPopupOpen)
        {
            row.AcceptFirstSuggestionCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void ProductQuery_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not TextBox { DataContext: ProductPriceEditRow row })
            return;

        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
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
            if (current is System.Windows.Controls.Primitives.Popup || current.GetType().Name == "PopupRoot")
                return true;

            DependencyObject? parent = VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current);
            if (parent is null && current is FrameworkElement element)
                parent = element.Parent;
            current = parent;
        }

        return false;
    }
}
