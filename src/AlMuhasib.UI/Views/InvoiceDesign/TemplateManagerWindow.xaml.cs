using System.Windows;
using System.Windows.Input;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Models.InvoiceDesign;
using AlMuhasib.UI.Services.InvoiceDesign;

namespace AlMuhasib.UI.Views.InvoiceDesign;

public partial class TemplateManagerWindow : Window
{
    private readonly IInvoiceDesignTemplateStore _store;

    public string? SelectedTemplateId { get; private set; }

    public TemplateManagerWindow(IInvoiceDesignTemplateStore store)
    {
        InitializeComponent();
        _store = store;
        Refresh();
    }

    private void Refresh()
    {
        TemplatesList.ItemsSource = _store.List();
    }

    private InvoiceDesignTemplateInfo? Current => TemplatesList.SelectedItem as InvoiceDesignTemplateInfo;

    private void New_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SimpleInputDialog("قالب جديد", "قالب فاتورة") { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultText is null) return;
        var created = _store.CreateNew(dlg.ResultText);
        SelectedTemplateId = created.Id;
        DialogResult = true;
    }

    private void Open_Click(object sender, RoutedEventArgs e) => TryOpen();

    private void TemplatesList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => TryOpen();

    private void TryOpen()
    {
        if (Current is null) return;
        SelectedTemplateId = Current.Id;
        DialogResult = true;
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (Current is null) return;
        var dlg = new SimpleInputDialog("إعادة تسمية القالب", Current.Name) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultText is null) return;
        _store.Rename(Current.Id, dlg.ResultText);
        Refresh();
    }

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if (Current is null) return;
        var dlg = new SimpleInputDialog("نسخ القالب", $"{Current.Name} - نسخة") { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultText is null) return;
        _store.Duplicate(Current.Id, dlg.ResultText);
        Refresh();
        BeautifulMessageDialog.ShowSuccess("تم نسخ القالب.");
    }

    private void SetDefault_Click(object sender, RoutedEventArgs e)
    {
        if (Current is null) return;
        _store.SetDefault(Current.Id);
        Refresh();
        BeautifulMessageDialog.ShowSuccess("تم تعيين القالب الافتراضي.");
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (Current is null) return;
        if (!BeautifulMessageDialog.ShowConfirm($"هل تريد حذف القالب «{Current.Name}»؟", "تأكيد الحذف"))
            return;

        var id = Current.Id;
        if (!_store.Delete(id, out var error))
        {
            BeautifulMessageDialog.ShowWarning(error ?? "تعذر حذف القالب.");
            return;
        }
        if (SelectedTemplateId == id)
            SelectedTemplateId = null;
        Refresh();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
