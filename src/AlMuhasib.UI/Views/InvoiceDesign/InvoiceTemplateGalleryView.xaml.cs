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
