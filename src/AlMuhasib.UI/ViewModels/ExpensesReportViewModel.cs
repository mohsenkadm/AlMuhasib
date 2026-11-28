using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.Core.Entities;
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

public partial class ExpensesReportViewModel : ReportViewModelBase
{
    [ObservableProperty] private string _totalExpenses = "0";
    [ObservableProperty] private string _todayExpenses = "0";
    [ObservableProperty] private string _monthExpenses = "0";
    [ObservableProperty] private string _topExpenseType = "—";

    [ObservableProperty] private int? _selectedExpenseTypeId;
    [ObservableProperty] private int? _selectedCashBoxId;
    public ObservableCollection<ExpenseType> ExpenseTypes { get; } = [];
    public ObservableCollection<CashBox> CashBoxes { get; } = [];

    [ObservableProperty] private ISeries[] _typeSeries = [];
    [ObservableProperty] private ISeries[] _dailySeries = [];
    [ObservableProperty] private Axis[] _dailyXAxes = [];
    [ObservableProperty] private Axis[] _dailyYAxes = [];

    private List<ExpenseReportRow> _allRows = [];
    public ObservableCollection<ExpenseReportRow> Rows { get; } = [];

    public ExpensesReportViewModel(IReportService reportService, IUnitOfWork unitOfWork,
        IExportService exportService, ICurrentUserService currentUserService)
        : base(reportService, unitOfWork, exportService, currentUserService)
    {
        PageTitle = "تقرير المصاريف";
        RegisterThemeChartReload(LoadDataAsync);
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_currentUserService, "Reports");
        foreach (var t in await _unitOfWork.ExpenseTypes.GetAllAsync()) ExpenseTypes.Add(t);
        foreach (var cb in await _unitOfWork.CashBoxes.GetAllAsync()) CashBoxes.Add(cb);
        await LoadDataAsync();
    }

    [RelayCommand]
    private async Task LoadDataAsync()
    {
        try
        {
            IsBusy = true;
            var result = await _reportService.GetExpensesReportAsync(DateFrom, DateTo, _selectedExpenseTypeId, _selectedCashBoxId);

            TotalExpenses = FormatCurrency(result.TotalExpenses, result.Currency);
            TodayExpenses = FormatCurrency(result.TodayExpenses, result.Currency);
            MonthExpenses = FormatCurrency(result.MonthExpenses, result.Currency);
            TopExpenseType = result.TopExpenseType;

            if (result.ByTypeChart.Count > 0)
                TypeSeries = ChartThemeConfig.PieFromNameAmount(result.ByTypeChart);

            if (result.DailyChart.Count > 0)
            {
                DailySeries = [ChartThemeConfig.Column(result.DailyChart.Select(d => d.Amount).ToArray(), "المصاريف", 3)];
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
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "تقرير_المصاريف.xlsx" };
        if (dlg.ShowDialog() != true) return;
        var cols = new[] { "التاريخ", "نوع المصروف", "المبلغ", "الصندوق", "ملاحظات", "بواسطة" };
        var rows = _allRows.Select(r => new object[] { r.Date.ToString("yyyy/MM/dd"), r.ExpenseTypeName, r.Amount, r.CashBoxName, r.Notes, r.CreatedBy }).ToList();
        _exportService.ExportToExcel(dlg.FileName, "المصاريف", cols, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintAsync()
    {
        var type = SelectedExpenseTypeId is null
            ? "الكل"
            : ExpenseTypes.FirstOrDefault(t => t.Id == SelectedExpenseTypeId)?.Name ?? "—";
        var cashBox = SelectedCashBoxId is null
            ? "الكل"
            : CashBoxes.FirstOrDefault(c => c.Id == SelectedCashBoxId)?.Name ?? "—";

        await PrintCardStyleAsync(new CardStyleReportPrintModel
        {
            Title = "تقرير المصاريف",
            From = DateFrom,
            To = DateTo,
            PillText = "مصاريف الفترة",
            FilterRows =
            [
                ("من", (DateFrom ?? DateTime.Today).ToString("yyyy/MM/dd")),
                ("إلى", (DateTo ?? DateTime.Today).ToString("yyyy/MM/dd")),
                ("نوع المصروف", type),
                ("الصندوق", cashBox)
            ],
            SummaryRows =
            [
                ("إجمالي المصاريف", TotalExpenses),
                ("مصاريف اليوم", TodayExpenses),
                ("مصاريف الشهر", MonthExpenses),
                ("أعلى نوع", TopExpenseType)
            ],
            LeftPillLabel = "الإجمالي",
            LeftPillValue = TotalExpenses,
            RightPillLabel = "مصاريف الشهر",
            RightPillValue = MonthExpenses,
            TableTitle = "تفاصيل المصاريف",
            Columns = ["التاريخ", "نوع المصروف", "المبلغ", "الصندوق", "ملاحظات", "بواسطة"],
            ColumnWeights = [1.2, 1.5, 1.2, 1.3, 2.0, 1.2],
            NameColumnIndex = 1,
            Rows = _allRows.Select(r => new[]
            {
                r.Date.ToString("yyyy/MM/dd"), r.ExpenseTypeName, MoneyCell(r.Amount),
                r.CashBoxName, r.Notes ?? "", r.CreatedBy ?? ""
            }).ToList()
        });
    }
}
