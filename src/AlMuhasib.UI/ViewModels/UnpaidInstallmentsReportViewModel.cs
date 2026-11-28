using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AlMuhasib.UI.Charts;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using AlMuhasib.UI.Controls;

namespace AlMuhasib.UI.ViewModels;

public partial class UnpaidInstallmentsReportViewModel : ReportViewModelBase
{
    private readonly IFeatureFlagService _featureFlags;

    [ObservableProperty] private string _totalUnpaid = "0";
    [ObservableProperty] private string _unpaidCount = "0";
    [ObservableProperty] private string _customerCount = "0";
    [ObservableProperty] private string _oldestOverdueDays = "0";
    [ObservableProperty] private bool _showMultiCurrency;

    [ObservableProperty] private int? _selectedCustomerId;
    public ObservableCollection<Customer> Customers { get; } = [];

    [ObservableProperty] private ISeries[] _customerSeries = [];

    private List<UnpaidInstallmentRow> _allRows = [];
    public ObservableCollection<UnpaidInstallmentRow> Rows { get; } = [];

    public UnpaidInstallmentsReportViewModel(IReportService reportService, IUnitOfWork unitOfWork,
        IExportService exportService, ICurrentUserService currentUserService,
        IInvoiceService invoiceService, IInstallmentService installmentService,
        IFeatureFlagService featureFlags)
        : base(reportService, unitOfWork, exportService, currentUserService)
    {
        _featureFlags = featureFlags;
        PageTitle = "الأقساط غير المسددة";
        InitReportActionServices(invoiceService, installmentService);
        RegisterThemeChartReload(LoadDataAsync);
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_currentUserService, "Reports");
        ShowMultiCurrency = _featureFlags.MultiCurrency;
        foreach (var c in await _unitOfWork.Customers.GetAllAsync()) Customers.Add(c);
        await LoadBulkPayCashBoxesAsync();
        await LoadDataAsync();
    }

    protected override async Task OnAfterBulkInstallmentPayAsync()
    {
        await LoadDataAsync();
    }

    [RelayCommand]
    private async Task LoadDataAsync()
    {
        try
        {
            IsBusy = true;
            var result = await _reportService.GetUnpaidInstallmentsAsync(DateFrom, DateTo, _selectedCustomerId);

            TotalUnpaid = FormatCurrency(result.TotalUnpaid);
            UnpaidCount = result.UnpaidCount.ToString("N0");
            CustomerCount = result.CustomerCount.ToString("N0");
            OldestOverdueDays = $"{result.OldestOverdueDays} يوم";

            if (result.ByCustomerChart.Count > 0)
                CustomerSeries = ChartThemeConfig.PieFromNameAmount(result.ByCustomerChart);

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
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "الأقساط_غير_المسددة.xlsx" };
        if (dlg.ShowDialog() != true) return;
        var cols = ShowMultiCurrency
            ? new[] { "العميل", "رقم الخطة", "تاريخ الاستحقاق", "المتبقي (د.ع)", "الأصل", "العملة", "أيام التأخير" }
            : new[] { "العميل", "رقم الخطة", "تاريخ الاستحقاق", "المبلغ", "المتبقي", "أيام التأخير" };
        var rows = _allRows.Select(r => ShowMultiCurrency
            ? new object[] { r.CustomerName, r.PlanNumber, r.DueDate.ToString("yyyy/MM/dd"), r.RemainingAmount, r.OriginalRemainingAmount, r.CurrencyLabel, r.OverdueDays }
            : new object[] { r.CustomerName, r.PlanNumber, r.DueDate.ToString("yyyy/MM/dd"), r.Amount, r.RemainingAmount, r.OverdueDays }).ToList();
        _exportService.ExportToExcel(dlg.FileName, "الأقساط غير المسددة", cols, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintAsync()
    {
        var customer = SelectedCustomerId is null
            ? "الكل"
            : Customers.FirstOrDefault(c => c.Id == SelectedCustomerId)?.Name ?? "—";
        var cols = ShowMultiCurrency
            ? new[] { "العميل", "رقم الخطة", "تاريخ الاستحقاق", "المتبقي (د.ع)", "الأصل", "العملة", "أيام التأخير" }
            : new[] { "العميل", "رقم الخطة", "تاريخ الاستحقاق", "المبلغ", "المتبقي", "أيام التأخير" };
        var rows = _allRows.Select(r => ShowMultiCurrency
            ? new[] { r.CustomerName, r.PlanNumber, r.DueDate.ToString("yyyy/MM/dd"), MoneyCell(r.RemainingAmount), MoneyCell(r.OriginalRemainingAmount), r.CurrencyLabel, r.OverdueDays.ToString() }
            : new[] { r.CustomerName, r.PlanNumber, r.DueDate.ToString("yyyy/MM/dd"), MoneyCell(r.Amount), MoneyCell(r.RemainingAmount), r.OverdueDays.ToString() }).ToList();

        await PrintCardStyleAsync(new CardStyleReportPrintModel
        {
            Title = "الأقساط غير المسددة",
            From = DateFrom,
            To = DateTo,
            PillText = "الأقساط القائمة غير المسددة",
            FilterRows =
            [
                ("من", (DateFrom ?? DateTime.Today).ToString("yyyy/MM/dd")),
                ("إلى", (DateTo ?? DateTime.Today).ToString("yyyy/MM/dd")),
                ("العميل", customer)
            ],
            SummaryRows =
            [
                ("إجمالي غير المسدد", TotalUnpaid),
                ("عدد الأقساط", UnpaidCount),
                ("عدد العملاء", CustomerCount),
                ("أقدم تأخير", OldestOverdueDays)
            ],
            LeftPillLabel = "إجمالي غير المسدد",
            LeftPillValue = TotalUnpaid,
            RightPillLabel = "عدد الأقساط",
            RightPillValue = UnpaidCount,
            TableTitle = "تفاصيل الأقساط غير المسددة",
            Columns = cols,
            ColumnWeights = ShowMultiCurrency
                ? [2.0, 1.2, 1.3, 1.2, 1.1, 0.9, 1.1]
                : [2.2, 1.3, 1.4, 1.3, 1.3, 1.2],
            Rows = rows
        });
    }
}
