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
using AlMuhasib.UI.Services;

namespace AlMuhasib.UI.ViewModels;

public partial class InvestorsReportViewModel : ReportViewModelBase, IInvestorLookupHost
{
    [ObservableProperty] private string _totalInvestments = "0";
    [ObservableProperty] private string _totalDistributed = "0";
    [ObservableProperty] private string _investorCount = "0";
    [ObservableProperty] private string _lastDistributionDate = "—";

    [ObservableProperty] private int? _selectedInvestorId;
    public ObservableCollection<Investor> Investors { get; } = [];

    [ObservableProperty] private ISeries[] _sharesSeries = [];
    [ObservableProperty] private ISeries[] _distributedSeries = [];

    private List<InvestorReportRow> _allRows = [];
    public ObservableCollection<InvestorReportRow> Rows { get; } = [];

    public InvestorsReportViewModel(IReportService reportService, IUnitOfWork unitOfWork,
        IExportService exportService, ICurrentUserService currentUserService)
        : base(reportService, unitOfWork, exportService, currentUserService)
    {
        PageTitle = "تقرير المستثمرين";
        RegisterThemeChartReload(LoadDataAsync);
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_currentUserService, "Reports");
        await RefreshInvestorsAsync();
        await LoadDataAsync();
    }

    public async Task RefreshInvestorsAsync()
    {
        var selectedId = SelectedInvestorId;
        Investors.Clear();
        foreach (var i in await _unitOfWork.Investors.GetAllAsync())
            Investors.Add(i);
        if (selectedId is int id && Investors.Any(i => i.Id == id))
            SelectedInvestorId = id;
        else if (SelectedInvestorId is int stale && Investors.All(i => i.Id != stale))
            SelectedInvestorId = null;
        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task LoadDataAsync()
    {
        try
        {
            IsBusy = true;
            var result = await _reportService.GetInvestorsReportAsync(_selectedInvestorId, DateFrom, DateTo);

            TotalInvestments = FormatCurrency(result.TotalInvestments);
            TotalDistributed = FormatCurrency(result.TotalDistributed);
            InvestorCount = result.InvestorCount.ToString("N0");
            LastDistributionDate = result.LastDistributionDate?.ToString("yyyy/MM/dd") ?? "—";

            if (result.SharesChart.Count > 0)
                SharesSeries = ChartThemeConfig.PieFromNameAmount(result.SharesChart);
            if (result.DistributedChart.Count > 0)
                DistributedSeries = ChartThemeConfig.PieFromNameAmount(result.DistributedChart);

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
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "تقرير_المستثمرين.xlsx" };
        if (dlg.ShowDialog() != true) return;
        var cols = new[] { "المستثمر", "إجمالي الإيداع", "الإيداع المؤهل", "نسبة الربح %", "الأرباح الموزعة", "آخر سحب" };
        var rows = _allRows.Select(r => new object[] { r.InvestorName, r.TotalDeposit, r.EligibleDeposit, r.ProfitPercentage, r.TotalDistributed, r.LastWithdrawal?.ToString("yyyy/MM/dd") ?? "—" }).ToList();
        _exportService.ExportToExcel(dlg.FileName, "المستثمرين", cols, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintAsync()
    {
        var investor = SelectedInvestorId is null
            ? "الكل"
            : Investors.FirstOrDefault(i => i.Id == SelectedInvestorId)?.Name ?? "—";

        await PrintCardStyleAsync(new CardStyleReportPrintModel
        {
            Title = "تقرير المستثمرين",
            From = DateFrom,
            To = DateTo,
            PillText = "إجماليات المستثمرين",
            FilterRows =
            [
                ("من", (DateFrom ?? DateTime.Today).ToString("yyyy/MM/dd")),
                ("إلى", (DateTo ?? DateTime.Today).ToString("yyyy/MM/dd")),
                ("المستثمر", investor)
            ],
            SummaryRows =
            [
                ("إجمالي الاستثمارات", TotalInvestments),
                ("الأرباح الموزعة", TotalDistributed),
                ("عدد المستثمرين", InvestorCount),
                ("آخر توزيع", LastDistributionDate)
            ],
            LeftPillLabel = "الاستثمارات",
            LeftPillValue = TotalInvestments,
            RightPillLabel = "الموزع",
            RightPillValue = TotalDistributed,
            TableTitle = "تفاصيل المستثمرين",
            Columns = ["المستثمر", "إجمالي الإيداع", "الإيداع المؤهل", "نسبة الربح %", "الأرباح الموزعة", "آخر سحب"],
            ColumnWeights = [2.2, 1.3, 1.3, 1.1, 1.3, 1.2],
            Rows = _allRows.Select(r => new[]
            {
                r.InvestorName, MoneyCell(r.TotalDeposit), MoneyCell(r.EligibleDeposit),
                r.ProfitPercentage.ToString("N2"), MoneyCell(r.TotalDistributed),
                r.LastWithdrawal?.ToString("yyyy/MM/dd") ?? "—"
            }).ToList()
        });
    }
}
