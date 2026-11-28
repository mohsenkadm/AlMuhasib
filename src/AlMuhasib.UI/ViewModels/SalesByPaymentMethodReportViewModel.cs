using System.Collections.ObjectModel;
using System.Windows.Threading;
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

public partial class SalesByPaymentMethodReportViewModel : ReportViewModelBase
{
    private readonly IFeatureFlagService _featureFlags;

    [ObservableProperty] private string _totalSales = "0";
    [ObservableProperty] private string _cashSales = "0";
    [ObservableProperty] private string _creditSales = "0";
    [ObservableProperty] private string _installmentSales = "0";
    [ObservableProperty] private bool _showInstallmentCard = true;

    [ObservableProperty] private int? _selectedWarehouseId;
    public ObservableCollection<Warehouse> Warehouses { get; } = [];

    [ObservableProperty] private ISeries[] _pieSeries = [];
    [ObservableProperty] private ISeries[] _dailySeries = [];
    [ObservableProperty] private Axis[] _dailyXAxes = [];
    [ObservableProperty] private Axis[] _dailyYAxes = [];

    private List<SalesByPaymentMethodRow> _allRows = [];
    public ObservableCollection<SalesByPaymentMethodRow> Rows { get; } = [];

    public SalesByPaymentMethodReportViewModel(IReportService reportService, IUnitOfWork unitOfWork,
        IExportService exportService, ICurrentUserService currentUserService, IFeatureFlagService featureFlags)
        : base(reportService, unitOfWork, exportService, currentUserService)
    {
        _featureFlags = featureFlags;
        PageTitle = "مبيعات حسب طريقة الدفع";
        ShowInstallmentCard = _featureFlags.Installments;
        _featureFlags.FlagsChanged += (_, _) =>
            System.Windows.Application.Current?.Dispatcher.Invoke(() => ShowInstallmentCard = _featureFlags.Installments);
        RegisterThemeChartReload(LoadDataAsync);
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_currentUserService, "Reports");
        foreach (var x in await _unitOfWork.Warehouses.GetAllAsync()) Warehouses.Add(x);
        await LoadDataAsync();
    }

    [RelayCommand]
    private async Task LoadDataAsync()
    {
        try
        {
            IsBusy = true;
            var result = await _reportService.GetSalesByPaymentMethodReportAsync(DateFrom, DateTo, SelectedWarehouseId);

            TotalSales = FormatCurrency(result.TotalSales);
            CashSales = FormatCurrency(result.CashSales);
            CreditSales = FormatCurrency(result.CreditSales);
            InstallmentSales = FormatCurrency(result.InstallmentSales);
            if (result.MethodChart.Count > 0)
                PieSeries = ChartThemeConfig.PieFromNameAmount(result.MethodChart);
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
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "مبيعات_حسب_الدفع.xlsx" };
        if (dlg.ShowDialog() != true) return;
        var cols = new[] { "طريقة الدفع", "عدد الفواتير", "المبلغ", "النسبة %" };
        var rows = _allRows.Select(r => new object[] { r.PaymentMethod, r.InvoiceCount, r.Amount, r.SharePercent }).ToList();
        _exportService.ExportToExcel(dlg.FileName, "مبيعات حسب طريقة الدفع", cols, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintAsync()
    {
        try
        {
            IsBusy = true;
            await Dispatcher.Yield(DispatcherPriority.Render);
            var document = SalesByPaymentMethodReportDocumentBuilder.Build(BuildPrintModel());
            IsBusy = false;
            DocumentPrintHelper.PrintWithPreview(
                document,
                "مبيعات حسب طريقة الدفع",
                InvoicePaperSizes.GetPageSize(InvoicePaperSizes.A4Landscape));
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

    private SalesByPaymentMethodReportPrintModel BuildPrintModel()
    {
        var warehouseName = SelectedWarehouseId is int wid
            ? Warehouses.FirstOrDefault(w => w.Id == wid)?.Name ?? "كل المخازن"
            : "كل المخازن";

        return new SalesByPaymentMethodReportPrintModel
        {
            From = DateFrom ?? DateTime.Today,
            To = DateTo ?? DateTime.Today,
            WarehouseName = warehouseName,
            TotalSalesText = TotalSales,
            CashSalesText = CashSales,
            CreditSalesText = CreditSales,
            InstallmentSalesText = InstallmentSales,
            ShowInstallment = ShowInstallmentCard,
            Rows = _allRows
        };
    }
}
