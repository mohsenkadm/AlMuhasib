using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;
using AlMuhasib.UI.Services.InvoiceDesign;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlMuhasib.UI.ViewModels.InvoiceDesign;

public partial class InvoiceTemplateGalleryViewModel : ObservableObject
{
    private readonly IInvoiceDesignTemplateStore _store;
    private readonly IInvoiceDesignStudioService _studio;

    public InvoiceTemplateGalleryViewModel(
        IInvoiceDesignTemplateStore store,
        IInvoiceDesignStudioService studio)
    {
        _store = store;
        _studio = studio;
        Refresh();
    }

    public ObservableCollection<InvoiceTemplateCardViewModel> Templates { get; } = [];

    [ObservableProperty] private InvoiceTemplateCardViewModel? _selectedTemplate;
    [ObservableProperty] private InvoiceTemplateCardViewModel? _selectedPrintTemplate;
    [ObservableProperty] private bool _useCurrentPrint = true;
    [ObservableProperty] private bool _useDesignedPrint;
    [ObservableProperty] private string _printSourceHint = "الطباعة الحالية هي الافتراضي. القوالب المصممة تُستخدم فقط عند اختيارها.";
    [ObservableProperty] private string _statusText = "اختر قالباً للتعديل أو أنشئ قالباً جديداً";
    private bool _suppressPrintSourceSync;

    public void Refresh()
    {
        Templates.Clear();
        foreach (var info in _store.List())
        {
            var thumb = _store.GetThumbnailPath(info.ThumbnailFileName);
            Templates.Add(new InvoiceTemplateCardViewModel(info, thumb));
        }

        StatusText = Templates.Count == 0
            ? "لا توجد قوالب بعد"
            : $"{Templates.Count} قالب";

        LoadPrintSource();
    }

    private void LoadPrintSource()
    {
        _suppressPrintSourceSync = true;
        PrintPreferences.Load();
        UseDesignedPrint = SalesInvoicePrintSources.UsesDesignedTemplate;
        UseCurrentPrint = !UseDesignedPrint;
        var selectedId = PrintPreferences.DesignedSalesInvoiceTemplateId
                         ?? Templates.FirstOrDefault(t => t.IsDefault)?.Id
                         ?? Templates.FirstOrDefault()?.Id;
        SelectedPrintTemplate = Templates.FirstOrDefault(t => t.Id == selectedId) ?? Templates.FirstOrDefault();
        UpdatePrintSourceHint();
        _suppressPrintSourceSync = false;
    }

    public void SelectCurrentPrint()
    {
        if (_suppressPrintSourceSync) return;
        _suppressPrintSourceSync = true;
        UseCurrentPrint = true;
        UseDesignedPrint = false;
        _suppressPrintSourceSync = false;
        PersistPrintSource();
    }

    public void SelectDesignedPrint()
    {
        if (_suppressPrintSourceSync) return;
        _suppressPrintSourceSync = true;
        UseDesignedPrint = true;
        UseCurrentPrint = false;
        _suppressPrintSourceSync = false;
        PersistPrintSource();
    }

    partial void OnSelectedPrintTemplateChanged(InvoiceTemplateCardViewModel? value)
    {
        if (_suppressPrintSourceSync || value is null) return;
        PersistPrintSource();
    }

    private void PersistPrintSource()
    {
        PrintPreferences.SalesInvoicePrintSource = UseDesignedPrint
            ? SalesInvoicePrintSources.Designed
            : SalesInvoicePrintSources.Current;
        PrintPreferences.DesignedSalesInvoiceTemplateId = SelectedPrintTemplate?.Id
            ?? Templates.FirstOrDefault(t => t.IsDefault)?.Id
            ?? Templates.FirstOrDefault()?.Id;
        PrintPreferences.Save();
        UpdatePrintSourceHint();
    }

    private void UpdatePrintSourceHint()
    {
        PrintSourceHint = UseDesignedPrint
            ? $"سيتم طباعة فواتير المبيعات بالقالب المصمم: {SelectedPrintTemplate?.Name ?? "غير محدد"}"
            : "سيتم الاعتماد على طباعة فاتورة المبيعات الحالية كما هي.";
    }

    [RelayCommand]
    private void CreateNew()
    {
        var name = AskText("إنشاء قالب جديد", "قالب فاتورة جديد");
        if (name is null) return;

        try
        {
            var created = _store.CreateNew(name, fromStarter: true);
            BeautifulMessageDialog.ShowSuccess("تم إنشاء قالب مطابق لطباعة فاتورة المبيعات الحالية. يمكنك تعديل التصميم بعد ذلك.");
            _studio.OpenDesigner(created.Id);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذر إنشاء القالب:\n{ex.Message}");
        }
    }

    [RelayCommand]
    private void Edit(InvoiceTemplateCardViewModel? card)
    {
        card ??= SelectedTemplate;
        if (card is null) return;
        _studio.OpenDesigner(card.Id);
    }

    [RelayCommand]
    private void Duplicate(InvoiceTemplateCardViewModel? card)
    {
        card ??= SelectedTemplate;
        if (card is null) return;

        var name = AskText("نسخ القالب", $"{card.Name} - نسخة");
        if (name is null) return;

        try
        {
            _store.Duplicate(card.Id, name);
            Refresh();
            BeautifulMessageDialog.ShowSuccess("تم إنشاء نسخة مستقلة من القالب.");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذر النسخ:\n{ex.Message}");
        }
    }

    [RelayCommand]
    private void Rename(InvoiceTemplateCardViewModel? card)
    {
        card ??= SelectedTemplate;
        if (card is null) return;

        var name = AskText("إعادة تسمية القالب", card.Name);
        if (name is null) return;

        if (_store.Rename(card.Id, name))
        {
            Refresh();
            BeautifulMessageDialog.ShowSuccess("تم تغيير اسم القالب.");
        }
    }

    [RelayCommand]
    private void SetDefault(InvoiceTemplateCardViewModel? card)
    {
        card ??= SelectedTemplate;
        if (card is null) return;

        if (_store.SetDefault(card.Id))
        {
            PrintPreferences.DesignedSalesInvoiceTemplateId = card.Id;
            PrintPreferences.Save();
            Refresh();
            BeautifulMessageDialog.ShowSuccess("تم تعيين القالب كافتراضي.");
        }
    }

    [RelayCommand]
    private void Delete(InvoiceTemplateCardViewModel? card)
    {
        card ??= SelectedTemplate;
        if (card is null) return;

        if (!BeautifulMessageDialog.ShowConfirm(
                $"هل تريد حذف القالب «{card.Name}»؟\nلا يمكن التراجع عن هذا الإجراء.",
                "تأكيد الحذف"))
            return;

        if (!_store.Delete(card.Id, out var error))
        {
            BeautifulMessageDialog.ShowWarning(error ?? "تعذر حذف القالب.");
            return;
        }

        Refresh();
        BeautifulMessageDialog.ShowSuccess("تم حذف القالب.");
    }

    [RelayCommand]
    private void CloseStudio() => _studio.CloseStudio();

    private static string? AskText(string title, string initial)
    {
        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                    ?? Application.Current.MainWindow;
        var dialog = new Views.InvoiceDesign.SimpleInputDialog(title, initial)
        {
            Owner = owner
        };
        return dialog.ShowDialog() == true ? dialog.ResultText : null;
    }
}
