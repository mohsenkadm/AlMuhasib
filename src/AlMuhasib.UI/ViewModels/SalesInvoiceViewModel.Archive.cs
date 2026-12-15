using AlMuhasib.Core.Documents;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.Input;

namespace AlMuhasib.UI.ViewModels;

public partial class SalesInvoiceViewModel
{
    [RelayCommand]
    private void OpenDocumentArchive()
    {
        var invoiceId = _savedInvoice?.Id ?? _editingInvoiceId;
        if (invoiceId is not int id || id <= 0)
        {
            BeautifulMessageDialog.ShowWarning("احفظ الفاتورة أولاً، ثم يمكن إرفاق المستندات بها.");
            return;
        }

        var title = string.IsNullOrWhiteSpace(InvoiceNumber)
            ? "مرفقات فاتورة المبيعات"
            : $"مرفقات الفاتورة {InvoiceNumber}";
        DocumentArchiveLauncher.Show(new DocumentArchiveQuery
        {
            InvoiceId = id,
            OwnerScreen = "SaleInvoice"
        }, title);
    }
}
