using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AlMuhasib.UI.ViewModels.InvoiceDesign;

namespace AlMuhasib.UI.Views.InvoiceDesign;

public partial class InvoiceTemplateGalleryView : UserControl
{
    public InvoiceTemplateGalleryView()
    {
        InitializeComponent();
        // Unique group per view: a shared RadioButton group plus two-way bindings
        // overflows the stack when the gallery is shown again after the designer.
        var group = $"SalesPrintSource_{Guid.NewGuid():N}";
        CurrentPrintRadio.GroupName = group;
        DesignedPrintRadio.GroupName = group;
    }

    private void CurrentPrint_Checked(object sender, RoutedEventArgs e)
    {
        if (DataContext is InvoiceTemplateGalleryViewModel vm)
            vm.SelectCurrentPrint();
    }

    private void DesignedPrint_Checked(object sender, RoutedEventArgs e)
    {
        if (DataContext is InvoiceTemplateGalleryViewModel vm)
            vm.SelectDesignedPrint();
    }

    private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount < 2)
            return;

        if (sender is FrameworkElement { DataContext: InvoiceTemplateCardViewModel card } &&
            DataContext is InvoiceTemplateGalleryViewModel vm &&
            vm.EditCommand.CanExecute(card))
        {
            vm.EditCommand.Execute(card);
        }
    }
}
