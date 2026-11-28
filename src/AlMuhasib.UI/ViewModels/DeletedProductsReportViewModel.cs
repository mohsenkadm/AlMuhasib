using System.Collections.ObjectModel;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using AlMuhasib.UI.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlMuhasib.UI.ViewModels;

public partial class DeletedProductsReportViewModel : SupervisoryReportViewModelBase
{
    public DeletedProductsReportViewModel(
        ISupervisoryReportService supervisoryService,
        IExportService exportService,
        ICurrentUserService currentUserService)
        : base(supervisoryService, exportService, currentUserService)
    {
        PageTitle = "منتجات محذوفة";
    }

    public ObservableCollection<DeletedProductRow> Rows { get; } = [];
    [ObservableProperty] private DeletedProductRow? _selectedRow;

    protected override async Task ExecuteQueryAsync()
    {
        await RunQueryAsync(async () =>
        {
            var result = await SupervisoryService.GetDeletedProductsAsync(BuildFilter(), CurrentPage, PageSize);
            ApplyPaginationStats(result.TotalCount);
            Rows.Clear();
            foreach (var row in result.Items) Rows.Add(row);
        });
    }

    [RelayCommand]
    private void ShowDetails(DeletedProductRow? row)
    {
        if (row is null) return;
        SelectedRow = row;
        ShowDetailsPanel(
            $"منتج محذوف — {row.Name}",
            $"{row.DetailsSummary}\n\nالوصف: {row.Description ?? "—"}\nتاريخ الحذف: {row.DeletedAt:yyyy/MM/dd HH:mm}\nحُذف بواسطة: {row.DeletedBy}");
    }

    [RelayCommand]
    private void ExportToExcel()
    {
        if (Rows.Count == 0) return;
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "منتجات_محذوفة.xlsx" };
        if (dlg.ShowDialog() != true) return;

        var cols = new[] { "الاسم", "الباركود", "التصنيف", "الوصف", "تاريخ الحذف", "حذف بواسطة" };
        var data = Rows.Select(r => new object[]
        {
            r.Name, r.Barcode ?? "", r.CategoryName, r.Description ?? "",
            r.DeletedAt?.ToString("yyyy/MM/dd HH:mm") ?? "", r.DeletedBy
        }).ToList();
        ExportService.ExportToExcel(dlg.FileName, "منتجات محذوفة", cols, (IList<object[]>)data);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintTableAsync()
    {
        if (Rows.Count == 0) return;

        await PrintCardStyleAsync(new CardStyleReportPrintModel
        {
            Title = "منتجات محذوفة",
            From = DateFrom,
            To = DateTo,
            PillText = "تقرير رقابي",
            FilterRows = BuildSupervisoryFilterRows(),
            SummaryRows =
            [
                ("عدد السجلات", TotalRecords.ToString("N0")),
                ("سجلات الصفحة", Rows.Count.ToString("N0"))
            ],
            LeftPillLabel = "عدد السجلات",
            LeftPillValue = TotalRecords.ToString("N0"),
            RightPillLabel = "سجلات الصفحة",
            RightPillValue = Rows.Count.ToString("N0"),
            TableTitle = "تفاصيل المنتجات المحذوفة",
            Columns = ["الاسم", "الباركود", "التصنيف", "الوصف", "تاريخ الحذف", "حذف بواسطة"],
            ColumnWeights = [2.0, 1.3, 1.4, 2.2, 1.4, 1.3],
            Rows = Rows.Select(r => new[]
            {
                r.Name, r.Barcode ?? "", r.CategoryName, r.Description ?? "",
                r.DeletedAt?.ToString("yyyy/MM/dd HH:mm") ?? "", r.DeletedBy
            }).ToList()
        });
    }
}
