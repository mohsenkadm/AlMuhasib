using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;

namespace AlMuhasib.UI.ViewModels;

public sealed class ReportCurrencyScopeOption
{
    public ReportCurrencyScope Scope { get; init; }
    public string DisplayName { get; init; } = string.Empty;

    public static IReadOnlyList<ReportCurrencyScopeOption> All { get; } =
    [
        new() { Scope = ReportCurrencyScope.Iqd, DisplayName = "دينار" },
        new() { Scope = ReportCurrencyScope.Usd, DisplayName = "دولار" },
        new() { Scope = ReportCurrencyScope.All, DisplayName = "الكل (منفصل)" },
    ];
}

public abstract partial class ReportViewModelBase : ViewModelBase
{
    protected readonly IReportService _reportService;
    protected readonly IUnitOfWork _unitOfWork;
    protected readonly IExportService _exportService;
    protected readonly ICurrentUserService _currentUserService;

    [ObservableProperty] private DateTime? _dateFrom = DateTime.Today.AddMonths(-1);
    [ObservableProperty] private DateTime? _dateTo = DateTime.Today;
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _totalPages = 1;
    [ObservableProperty] private int _totalRecords;
    [ObservableProperty] private int _pageSize = 25;
    [ObservableProperty] private string _paginationText = string.Empty;
    [ObservableProperty] private ReportCurrencyScopeOption? _selectedCurrencyScopeOption;
    [ObservableProperty] private string? _columnSortPath;
    [ObservableProperty] private bool _columnSortDescending;

    public ObservableCollection<PaymentMethodItem> PaymentMethods { get; } =
    [
        new(null,                      "الكل"),
        new(PaymentMethod.Cash,        "نقدي"),
        new(PaymentMethod.Credit,      "آجل"),
        new(PaymentMethod.Installment, "أقساط"),
    ];

    public ObservableCollection<ReportCurrencyScopeOption> CurrencyScopeOptions { get; } = new(ReportCurrencyScopeOption.All);

    /// <summary>نطاق عملة التقرير المحاسبي — افتراضي دينار للتوافق.</summary>
    protected ReportCurrencyScope CurrencyScope =>
        SelectedCurrencyScopeOption?.Scope ?? ReportCurrencyScope.Iqd;

    protected ReportViewModelBase(IReportService reportService, IUnitOfWork unitOfWork,
        IExportService exportService, ICurrentUserService currentUserService)
    {
        _reportService = reportService;
        _unitOfWork = unitOfWork;
        _exportService = exportService;
        _currentUserService = currentUserService;
        SelectedCurrencyScopeOption = CurrencyScopeOptions.FirstOrDefault(o => o.Scope == ReportCurrencyScope.Iqd);
    }

    protected void UpdatePagination<T>(IList<T> allItems, ObservableCollection<T> displayItems)
    {
        PaginationHelper.ApplyPage(allItems, displayItems, CurrentPage, PageSize,
            out var totalRecords, out var totalPages, out var paginationText);

        TotalRecords = totalRecords;
        TotalPages = totalPages;
        PaginationText = paginationText;

        if (CurrentPage > TotalPages) CurrentPage = TotalPages;
        if (CurrentPage < 1) CurrentPage = 1;
    }

    protected void UpdatePaginationWithFilters<T>(IList<T> allRows, ObservableCollection<T> displayRows)
    {
        var filtered = ColumnFilterEngine.Apply(allRows, ColumnFilters);
        var sorted = ColumnSortEngine.Apply(filtered, ColumnSortPath, ColumnSortDescending);
        UpdatePagination(sorted, displayRows);
    }

    [RelayCommand]
    protected void ToggleColumnSort(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        if (string.Equals(ColumnSortPath, path, StringComparison.Ordinal))
            ColumnSortDescending = !ColumnSortDescending;
        else
        {
            ColumnSortPath = path;
            ColumnSortDescending = false;
        }

        if (CurrentPage != 1)
            CurrentPage = 1;
        OnPageChanged();
    }

    protected override void OnColumnFiltersChanged()
    {
        CurrentPage = 1;
        OnPageChanged();
    }

    [RelayCommand]
    protected void FirstPage() { CurrentPage = 1; OnPageChanged(); }

    [RelayCommand]
    protected void PreviousPage() { if (CurrentPage > 1) { CurrentPage--; OnPageChanged(); } }

    [RelayCommand]
    protected void NextPage() { if (CurrentPage < TotalPages) { CurrentPage++; OnPageChanged(); } }

    [RelayCommand]
    protected void LastPage() { CurrentPage = TotalPages; OnPageChanged(); }

    [RelayCommand]
    protected void GoToPage(int page)
    {
        var total = Math.Max(1, TotalPages);
        page = Math.Clamp(page, 1, total);
        if (page == CurrentPage)
            return;

        CurrentPage = page;
        OnPageChanged();
    }

    protected virtual void OnPageChanged() { }

    protected static string FormatCurrency(decimal value)
        => FormatCurrency(value, AccountingCurrency.IQD);

    protected static string FormatCurrency(decimal value, AccountingCurrency currency)
        => AccountingCurrencyHelper.Format(value, currency);

    /// <summary>توحيد مبلغ إلى الدينار (العملة الأساسية) للتقارير الإجمالية.</summary>
    protected static decimal ToBaseIqd(decimal value, AccountingCurrency currency, decimal fxRate)
        => AccountingCurrencyHelper.ToBaseIqd(value, currency, fxRate);

    /// <summary>Re-runs chart data load when the user toggles dark/light theme.</summary>
    protected void RegisterThemeChartReload(Func<Task> reload)
        => ThemeChartRefresh.Register(reload);

    /// <summary>طباعة تقرير بهوية البطاقات الموحدة (بدون توقيع/اعتماد).</summary>
    protected async Task PrintCardStyleAsync(CardStyleReportPrintModel model)
    {
        try
        {
            IsBusy = true;
            await Dispatcher.Yield(DispatcherPriority.Render);
            var document = CardStyleReportDocumentBuilder.Build(model);
            IsBusy = false;
            DocumentPrintHelper.PrintWithPreview(
                document,
                model.Title,
                InvoicePaperSizes.GetPageSize(
                    model.Landscape ? InvoicePaperSizes.A4Landscape : InvoicePaperSizes.A4));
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

    protected static string Cell(object? value) => value?.ToString() ?? "";

    protected static string MoneyCell(decimal value) => value.ToString("N0");

    protected static string UsdCell(decimal value) => value.ToString("N2");
}

public record PaymentMethodItem(PaymentMethod? Value, string Label)
{
    public override string ToString() => Label;
}
