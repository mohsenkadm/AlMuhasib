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

public partial class CustomersOverviewReportViewModel : ReportViewModelBase
{
    [ObservableProperty] private string _totalSales = "0";
    [ObservableProperty] private string _totalCollected = "0";
    [ObservableProperty] private string _totalOutstanding = "0";
    [ObservableProperty] private string _totalOutstandingUsd = "—";
    [ObservableProperty] private bool _showTotalOutstandingUsd;
    [ObservableProperty] private string _customerCount = "0";

    private List<CustomerOverviewRow> _allRows = [];
    public ObservableCollection<CustomerOverviewRow> Rows { get; } = [];

    public CustomersOverviewReportViewModel(IReportService reportService, IUnitOfWork unitOfWork,
        IExportService exportService, ICurrentUserService currentUserService)
        : base(reportService, unitOfWork, exportService, currentUserService)
    {
        PageTitle = "ملخص العملاء";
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
            var result = await _reportService.GetCustomersOverviewReportAsync(DateFrom, DateTo);

            TotalSales = FormatCurrency(result.TotalSales);
            TotalCollected = FormatCurrency(result.TotalCollected);
            TotalOutstanding = FormatCurrency(result.TotalOutstanding);
            ShowTotalOutstandingUsd = result.TotalOutstandingUsd != 0;
            TotalOutstandingUsd = ShowTotalOutstandingUsd
                ? FormatCurrency(result.TotalOutstandingUsd, AccountingCurrency.USD)
                : "—";
            CustomerCount = result.CustomerCount.ToString("N0");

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
            FileName = "ملخص_العملاء.xlsx"
        };
        if (dlg.ShowDialog() != true) return;

        var cols = ShowTotalOutstandingUsd
            ? new[] { "العميل", "الهاتف", "عدد الفواتير", "المبيعات", "المحصّل", "المستحق د.ع", "المستحق $" }
            : new[] { "العميل", "الهاتف", "عدد الفواتير", "المبيعات", "المحصّل", "المستحق" };
        var rows = ShowTotalOutstandingUsd
            ? _allRows.Select(r => new object[]
            {
                r.CustomerName, r.Phone, r.InvoiceCount, r.SalesAmount, r.CollectedAmount, r.OutstandingBalance, r.OutstandingBalanceUsd
            }).ToList()
            : _allRows.Select(r => new object[]
            {
                r.CustomerName, r.Phone, r.InvoiceCount, r.SalesAmount, r.CollectedAmount, r.OutstandingBalance
            }).ToList();
        _exportService.ExportToExcel(dlg.FileName, "ملخص العملاء", cols, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintAsync()
    {
        var cols = ShowTotalOutstandingUsd
            ? new[] { "العميل", "الهاتف", "فواتير", "المبيعات", "المحصّل", "المستحق د.ع", "المستحق $" }
            : new[] { "العميل", "الهاتف", "فواتير", "المبيعات", "المحصّل", "المستحق" };
        var rows = ShowTotalOutstandingUsd
            ? _allRows.Select(r => new[]
            {
                r.CustomerName, r.Phone, r.InvoiceCount.ToString(), MoneyCell(r.SalesAmount), MoneyCell(r.CollectedAmount),
                MoneyCell(r.OutstandingBalance), UsdCell(r.OutstandingBalanceUsd)
            }).ToList()
            : _allRows.Select(r => new[]
            {
                r.CustomerName, r.Phone, r.InvoiceCount.ToString(), MoneyCell(r.SalesAmount), MoneyCell(r.CollectedAmount),
                MoneyCell(r.OutstandingBalance)
            }).ToList();

        var summary = new List<(string, string)>
        {
            ("إجمالي المبيعات", TotalSales),
            ("المحصّل", TotalCollected),
            ("المستحق", TotalOutstanding),
            ("عدد العملاء", CustomerCount)
        };
        if (ShowTotalOutstandingUsd)
            summary.Insert(3, ("المستحق $", TotalOutstandingUsd));

        await PrintCardStyleAsync(new CardStyleReportPrintModel
        {
            Title = "ملخص العملاء",
            From = DateFrom,
            To = DateTo,
            PillText = "ملخص نشاط العملاء",
            FilterRows =
            [
                ("من", (DateFrom ?? DateTime.Today).ToString("yyyy/MM/dd")),
                ("إلى", (DateTo ?? DateTime.Today).ToString("yyyy/MM/dd"))
            ],
            SummaryRows = summary,
            LeftPillLabel = "المبيعات",
            LeftPillValue = TotalSales,
            RightPillLabel = "المستحق",
            RightPillValue = TotalOutstanding,
            TableTitle = "تفاصيل العملاء",
            Columns = cols,
            ColumnWeights = ShowTotalOutstandingUsd
                ? [2.2, 1.2, 0.9, 1.2, 1.2, 1.2, 1.1]
                : [2.4, 1.3, 1.0, 1.3, 1.3, 1.3],
            Rows = rows
        });
    }
}
