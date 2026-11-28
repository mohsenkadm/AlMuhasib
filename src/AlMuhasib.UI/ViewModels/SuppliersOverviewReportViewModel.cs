using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using AlMuhasib.UI.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlMuhasib.UI.ViewModels;

public partial class SuppliersOverviewReportViewModel : ReportViewModelBase
{
    [ObservableProperty] private string _totalPurchases = "0";
    [ObservableProperty] private string _totalPaid = "0";
    [ObservableProperty] private string _totalOutstanding = "0";
    [ObservableProperty] private string _totalOutstandingUsd = "—";
    [ObservableProperty] private bool _showTotalOutstandingUsd;
    [ObservableProperty] private string _supplierCount = "0";

    private List<SupplierOverviewRow> _allRows = [];
    public ObservableCollection<SupplierOverviewRow> Rows { get; } = [];

    public SuppliersOverviewReportViewModel(IReportService reportService, IUnitOfWork unitOfWork,
        IExportService exportService, ICurrentUserService currentUserService)
        : base(reportService, unitOfWork, exportService, currentUserService)
    {
        PageTitle = "ملخص الموردين";
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_currentUserService, "Reports");
        await LoadDataAsync();
    }

    [RelayCommand]
    private async Task LoadDataAsync()
    {
        try
        {
            IsBusy = true;
            var result = await _reportService.GetSuppliersOverviewReportAsync(DateFrom, DateTo);

            TotalPurchases = FormatCurrency(result.TotalPurchases);
            TotalPaid = FormatCurrency(result.TotalPaid);
            TotalOutstanding = FormatCurrency(result.TotalOutstanding);
            ShowTotalOutstandingUsd = result.TotalOutstandingUsd != 0;
            TotalOutstandingUsd = ShowTotalOutstandingUsd
                ? FormatCurrency(result.TotalOutstandingUsd, AccountingCurrency.USD)
                : "—";
            SupplierCount = result.SupplierCount.ToString("N0");

            _allRows = result.Rows;
            CurrentPage = 1;
            UpdatePaginationWithFilters(_allRows, Rows);
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    protected override void OnPageChanged() => UpdatePaginationWithFilters(_allRows, Rows);

    [RelayCommand]
    private void ExportToExcel()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Excel|*.xlsx",
            FileName = "ملخص_الموردين.xlsx"
        };
        if (dlg.ShowDialog() != true) return;

        var cols = ShowTotalOutstandingUsd
            ? new[] { "المورد", "الهاتف", "فواتير", "المشتريات", "المدفوع", "المستحق د.ع", "المستحق $" }
            : new[] { "المورد", "الهاتف", "فواتير", "المشتريات", "المدفوع", "المستحق د.ع" };
        var rows = ShowTotalOutstandingUsd
            ? _allRows.Select(r => new object[]
            {
                r.SupplierName, r.Phone, r.InvoiceCount, r.PurchaseAmount, r.PaidAmount, r.OutstandingBalance, r.OutstandingBalanceUsd
            }).ToList()
            : _allRows.Select(r => new object[]
            {
                r.SupplierName, r.Phone, r.InvoiceCount, r.PurchaseAmount, r.PaidAmount, r.OutstandingBalance
            }).ToList();
        _exportService.ExportToExcel(dlg.FileName, "ملخص الموردين", cols, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintAsync()
    {
        var cols = ShowTotalOutstandingUsd
            ? new[] { "المورد", "الهاتف", "فواتير", "المشتريات", "المدفوع", "المستحق د.ع", "المستحق $" }
            : new[] { "المورد", "الهاتف", "فواتير", "المشتريات", "المدفوع", "المستحق د.ع" };
        var rows = ShowTotalOutstandingUsd
            ? _allRows.Select(r => new[]
            {
                r.SupplierName, r.Phone, r.InvoiceCount.ToString(), MoneyCell(r.PurchaseAmount), MoneyCell(r.PaidAmount),
                MoneyCell(r.OutstandingBalance), UsdCell(r.OutstandingBalanceUsd)
            }).ToList()
            : _allRows.Select(r => new[]
            {
                r.SupplierName, r.Phone, r.InvoiceCount.ToString(), MoneyCell(r.PurchaseAmount), MoneyCell(r.PaidAmount),
                MoneyCell(r.OutstandingBalance)
            }).ToList();

        var summary = new List<(string, string)>
        {
            ("إجمالي المشتريات", TotalPurchases),
            ("المدفوع", TotalPaid),
            ("المستحق", TotalOutstanding),
            ("عدد الموردين", SupplierCount)
        };
        if (ShowTotalOutstandingUsd)
            summary.Insert(3, ("المستحق $", TotalOutstandingUsd));

        await PrintCardStyleAsync(new CardStyleReportPrintModel
        {
            Title = "ملخص الموردين",
            From = DateFrom,
            To = DateTo,
            PillText = "ملخص نشاط الموردين",
            FilterRows =
            [
                ("من", (DateFrom ?? DateTime.Today).ToString("yyyy/MM/dd")),
                ("إلى", (DateTo ?? DateTime.Today).ToString("yyyy/MM/dd"))
            ],
            SummaryRows = summary,
            LeftPillLabel = "المشتريات",
            LeftPillValue = TotalPurchases,
            RightPillLabel = "المستحق",
            RightPillValue = TotalOutstanding,
            TableTitle = "تفاصيل الموردين",
            Columns = cols,
            ColumnWeights = ShowTotalOutstandingUsd
                ? [2.2, 1.2, 0.9, 1.2, 1.2, 1.2, 1.1]
                : [2.4, 1.3, 1.0, 1.3, 1.3, 1.3],
            Rows = rows
        });
    }
}
