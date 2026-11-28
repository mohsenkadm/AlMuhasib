using System.Collections.ObjectModel;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AlMuhasib.UI.Charts;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using AlMuhasib.UI.Controls;

namespace AlMuhasib.UI.ViewModels;

public partial class TransfersReportViewModel : ReportViewModelBase
{
    [ObservableProperty] private string _totalAmount = "0";
    [ObservableProperty] private string _totalAmountUsd = "—";
    [ObservableProperty] private bool _showTotalAmountUsd;
    [ObservableProperty] private string _transferCount = "0";
    [ObservableProperty] private string _averageAmount = "0";
    [ObservableProperty] private string _opsCount = "0";



    [ObservableProperty] private ISeries[] _pieSeries = [];
    [ObservableProperty] private ISeries[] _dailySeries = [];
    [ObservableProperty] private Axis[] _dailyXAxes = [];
    [ObservableProperty] private Axis[] _dailyYAxes = [];

    private List<TransferReportRow> _allRows = [];
    public ObservableCollection<TransferReportRow> Rows { get; } = [];

    public TransfersReportViewModel(IReportService reportService, IUnitOfWork unitOfWork,
        IExportService exportService, ICurrentUserService currentUserService)
        : base(reportService, unitOfWork, exportService, currentUserService)
    {
        PageTitle = "تقرير التحويلات";
        RegisterThemeChartReload(LoadDataAsync);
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
            var result = await _reportService.GetTransfersReportAsync(DateFrom, DateTo);

            TotalAmount = FormatCurrency(result.TotalAmount);
            ShowTotalAmountUsd = result.TotalAmountUsd != 0;
            TotalAmountUsd = ShowTotalAmountUsd ? FormatCurrency(result.TotalAmountUsd, AccountingCurrency.USD) : "—";
            TransferCount = result.TransferCount.ToString("N0");
            AverageAmount = FormatCurrency(result.AverageAmount);
            OpsCount = result.TransferCount.ToString("N0");
            if (result.ByTypeChart.Count > 0)
                PieSeries = ChartThemeConfig.PieFromNameAmount(result.ByTypeChart);
            if (result.DailyChart.Count > 0)
            {
                DailySeries = [ChartThemeConfig.Column(result.DailyChart.Select(d => d.Amount).ToArray(), "القيمة", 2)];
                DailyXAxes = [ChartThemeConfig.CreateXAxis(result.DailyChart.Select(d => d.Date.ToString("MM/dd")).ToArray())];
                DailyYAxes = [ChartThemeConfig.CreateYAxis()];
            }
            _allRows = result.Rows;

            CurrentPage = 1;
            UpdatePaginationWithFilters(_allRows, Rows);
        }
        catch (Exception ex) { BeautifulMessageDialog.ShowError(ex.Message); }
        finally { IsBusy = false; }
    }

    protected override void OnPageChanged() => UpdatePaginationWithFilters(_allRows, Rows);

    [RelayCommand]
    private void ExportToExcel()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "تقرير_التحويلات.xlsx" };
        if (dlg.ShowDialog() != true) return;
        var cols = new[] { "التاريخ", "من", "إلى", "المبلغ", "العملة", "ملاحظات", "بواسطة" };
        var rows = _allRows.Select(r => new object[] { r.Date.ToString("yyyy/MM/dd"), r.FromAccount, r.ToAccount, r.Amount, r.CurrencyLabel, r.Notes, r.CreatedBy }).ToList();
        _exportService.ExportToExcel(dlg.FileName, "تقرير التحويلات", cols, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintAsync()
    {
        var summary = new List<(string, string)>
        {
            ("إجمالي التحويلات د.ع", TotalAmount),
            ("عدد التحويلات", TransferCount),
            ("متوسط المبلغ", AverageAmount)
        };
        if (ShowTotalAmountUsd)
            summary.Insert(1, ("إجمالي التحويلات $", TotalAmountUsd));

        await PrintCardStyleAsync(new CardStyleReportPrintModel
        {
            Title = "تقرير التحويلات",
            From = DateFrom,
            To = DateTo,
            PillText = "تحويلات بين الحسابات",
            FilterRows =
            [
                ("من", (DateFrom ?? DateTime.Today).ToString("yyyy/MM/dd")),
                ("إلى", (DateTo ?? DateTime.Today).ToString("yyyy/MM/dd"))
            ],
            SummaryRows = summary,
            LeftPillLabel = "الإجمالي د.ع",
            LeftPillValue = TotalAmount,
            RightPillLabel = "عدد التحويلات",
            RightPillValue = TransferCount,
            TableTitle = "تفاصيل التحويلات",
            Columns = ["التاريخ", "من", "إلى", "المبلغ", "العملة", "ملاحظات", "بواسطة"],
            ColumnWeights = [1.2, 1.6, 1.6, 1.2, 0.9, 1.8, 1.1],
            NameColumnIndex = 1,
            Rows = _allRows.Select(r => new[]
            {
                r.Date.ToString("yyyy/MM/dd"), r.FromAccount, r.ToAccount,
                r.CurrencyLabel == "$" ? UsdCell(r.Amount) : MoneyCell(r.Amount),
                r.CurrencyLabel, r.Notes ?? "", r.CreatedBy ?? ""
            }).ToList()
        });
    }
}
