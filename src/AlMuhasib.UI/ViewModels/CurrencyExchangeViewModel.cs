using System.Collections.ObjectModel;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlMuhasib.UI.ViewModels;

public partial class CurrencyExchangeViewModel : ViewModelBase
{
    private readonly ICurrencyExchangeService _exchangeService;
    private readonly ICashBankService _cashBankService;
    private readonly IExchangeRateService _exchangeRateService;
    private readonly IFeatureFlagService _featureFlags;
    private readonly ICurrentUserService _currentUserService;
    private readonly IExportService _exportService;

    public ObservableCollection<CashBox> FromCashBoxes { get; } = [];
    public ObservableCollection<CashBox> ToCashBoxes { get; } = [];
    public ObservableCollection<CashBox> FilterCashBoxes { get; } = [];
    public ObservableCollection<CurrencyExchangeListItem> History { get; } = [];

    [ObservableProperty] private CashBox? _selectedFromCashBox;
    [ObservableProperty] private CashBox? _selectedToCashBox;
    [ObservableProperty] private decimal _fromAmount;
    [ObservableProperty] private decimal _fxRate;
    [ObservableProperty] private decimal _toAmountPreview;
    [ObservableProperty] private string _toAmountPreviewDisplay = "—";
    [ObservableProperty] private string _fromAvailableDisplay = string.Empty;
    [ObservableProperty] private string _toAvailableDisplay = string.Empty;
    [ObservableProperty] private bool _hasFromCashBox;
    [ObservableProperty] private bool _hasToCashBox;
    [ObservableProperty] private DateTime _exchangeDate = DateTime.Today;
    [ObservableProperty] private string _notes = string.Empty;
    [ObservableProperty] private string _latestRateDisplay = string.Empty;
    [ObservableProperty] private bool _multiCurrencyEnabled;
    [ObservableProperty] private string _operationsCountText = "0";
    [ObservableProperty] private string _iqdOutText = "0";
    [ObservableProperty] private string _usdOutText = "0";
    [ObservableProperty] private string _iqdInText = "0";
    [ObservableProperty] private string _usdInText = "0";

    [ObservableProperty] private DateTime? _filterFromDate;
    [ObservableProperty] private DateTime? _filterToDate;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private CashBox? _filterCashBox;
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _pageSize = 20;
    [ObservableProperty] private string _paginationText = "لا توجد سجلات";
    [ObservableProperty] private CurrencyExchangeListItem? _selectedExchange;

    private int _historyLoadVersion;
    private bool _suppressFilterReload;
    private List<CurrencyExchangeListItem> _filteredRows = [];

    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
    public bool CanGoPrev => CurrentPage > 1;
    public bool CanGoNext => CurrentPage < TotalPages;

    public CurrencyExchangeViewModel(
        ICurrencyExchangeService exchangeService,
        ICashBankService cashBankService,
        IExchangeRateService exchangeRateService,
        IFeatureFlagService featureFlags,
        ICurrentUserService currentUserService,
        IExportService exportService)
    {
        _exchangeService = exchangeService;
        _cashBankService = cashBankService;
        _exchangeRateService = exchangeRateService;
        _featureFlags = featureFlags;
        _currentUserService = currentUserService;
        _exportService = exportService;
        PageTitle = "صيرفة";
        FilterFromDate = DateTime.Today.AddMonths(-1);
        FilterToDate = DateTime.Today;
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_currentUserService, "CurrencyExchange");
        MultiCurrencyEnabled = _featureFlags.MultiCurrency;
        if (!MultiCurrencyEnabled)
        {
            BeautifulMessageDialog.ShowWarning("فعّل «تنوع العملات» من إعدادات الميزات لاستخدام شاشة الصيرفة");
            return;
        }

        await LoadCashBoxesAsync();
        await LoadLatestRateAsync();
        await LoadHistoryAsync();
    }

    private async Task LoadCashBoxesAsync()
    {
        var boxes = (await _cashBankService.GetAllCashBoxesAsync()).ToList();
        var selectedId = FilterCashBox?.Id ?? 0;
        FilterCashBoxes.Clear();
        FilterCashBoxes.Add(new CashBox { Id = 0, Name = "كل القاصات" });
        foreach (var b in boxes)
            FilterCashBoxes.Add(b);
        _suppressFilterReload = true;
        FilterCashBox = FilterCashBoxes.FirstOrDefault(b => b.Id == selectedId) ?? FilterCashBoxes[0];
        _suppressFilterReload = false;

        RebuildFromToLists(boxes);
    }

    private void RebuildFromToLists(IReadOnlyList<CashBox>? all = null)
    {
        var fromId = SelectedFromCashBox?.Id;
        var toId = SelectedToCashBox?.Id;
        all ??= FilterCashBoxes.Where(b => b.Id > 0).ToList();
        FromCashBoxes.Clear();
        ToCashBoxes.Clear();
        foreach (var b in all.Where(x => x.Id > 0).OrderBy(x => x.Name))
        {
            FromCashBoxes.Add(b);
            ToCashBoxes.Add(b);
        }

        SelectedFromCashBox = fromId is int from ? FromCashBoxes.FirstOrDefault(b => b.Id == from) : null;
        SelectedToCashBox = toId is int to ? ToCashBoxes.FirstOrDefault(b => b.Id == to) : null;
    }

    private async Task LoadLatestRateAsync()
    {
        try
        {
            var latest = await _exchangeRateService.GetLatestAsync();
            if (latest is not null && latest.UsdToIqd > 0)
            {
                FxRate = latest.UsdToIqd;
                LatestRateDisplay = $"آخر سعر: 1 $ = {latest.UsdToIqd:N0} د.ع — {latest.RateDate:yyyy/MM/dd}";
            }
            else
            {
                FxRate = 0;
                LatestRateDisplay = "لا يوجد سعر صرف مسجّل — أدخله يدوياً أو من شاشة أسعار الصرف";
            }
        }
        catch
        {
            LatestRateDisplay = "تعذر تحميل سعر الصرف";
        }
        RefreshPreview();
    }

    partial void OnSelectedFromCashBoxChanged(CashBox? value)
    {
        HasFromCashBox = value is not null;
        FromAvailableDisplay = value is null
            ? string.Empty
            : AccountingCurrencyHelper.Format(value.Balance, value.Currency);
        RefreshPreview();
    }

    partial void OnSelectedToCashBoxChanged(CashBox? value)
    {
        HasToCashBox = value is not null;
        ToAvailableDisplay = value is null
            ? string.Empty
            : AccountingCurrencyHelper.Format(value.Balance, value.Currency);
        RefreshPreview();
    }
    partial void OnFromAmountChanged(decimal value) => RefreshPreview();
    partial void OnFxRateChanged(decimal value) => RefreshPreview();
    partial void OnSearchTextChanged(string value) => _ = ReloadHistoryFromFirstPageAsync();
    partial void OnFilterFromDateChanged(DateTime? value) => _ = ReloadHistoryFromFirstPageAsync();
    partial void OnFilterToDateChanged(DateTime? value) => _ = ReloadHistoryFromFirstPageAsync();
    partial void OnFilterCashBoxChanged(CashBox? value)
    {
        if (_suppressFilterReload)
            return;
        _ = ReloadHistoryFromFirstPageAsync();
    }

    protected override void OnColumnFiltersChanged()
    {
        CurrentPage = 1;
        _ = LoadHistoryAsync();
    }

    private void RefreshPreview()
    {
        if (SelectedFromCashBox is null || SelectedToCashBox is null
            || SelectedFromCashBox.Currency == SelectedToCashBox.Currency
            || FromAmount <= 0 || FxRate <= 0)
        {
            ToAmountPreview = 0;
            ToAmountPreviewDisplay = "—";
            return;
        }

        try
        {
            ToAmountPreview = AccountingCurrencyHelper.Convert(
                FromAmount,
                SelectedFromCashBox.Currency,
                SelectedToCashBox.Currency,
                FxRate);
            ToAmountPreviewDisplay = AccountingCurrencyHelper.Format(ToAmountPreview, SelectedToCashBox.Currency);
        }
        catch
        {
            ToAmountPreview = 0;
            ToAmountPreviewDisplay = "—";
        }
    }

    [RelayCommand]
    private async Task SaveExchangeAsync()
    {
        if (!CanAdd) return;
        if (SelectedFromCashBox is null || SelectedToCashBox is null)
        {
            BeautifulMessageDialog.ShowWarning("اختر قاصة المصدر وقاصة الوجهة");
            return;
        }
        if (SelectedFromCashBox.Currency == SelectedToCashBox.Currency)
        {
            BeautifulMessageDialog.ShowWarning("يجب أن تكون القاصتان بعملتين مختلفتين");
            return;
        }
        if (FromAmount <= 0)
        {
            BeautifulMessageDialog.ShowWarning("أدخل المبلغ المراد تحويله");
            return;
        }
        if (FxRate <= 0)
        {
            BeautifulMessageDialog.ShowWarning("أدخل سعر الصرف");
            return;
        }

        try
        {
            IsBusy = true;
            var created = await _exchangeService.CreateAsync(
                SelectedFromCashBox.Id,
                SelectedToCashBox.Id,
                FromAmount,
                FxRate,
                ExchangeDate,
                Notes);

            BeautifulMessageDialog.ShowSuccess(
                $"تمت الصيرفة — {AccountingCurrencyHelper.Format(created.FromAmount, created.FromCurrency)} → {AccountingCurrencyHelper.Format(created.ToAmount, created.ToCurrency)}");

            FromAmount = 0;
            Notes = string.Empty;
            await LoadCashBoxesAsync();
            await LoadHistoryAsync();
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

    [RelayCommand]
    private async Task ReverseSelectedAsync()
    {
        if (SelectedExchange is null || !CanDelete) return;
        if (!BeautifulMessageDialog.ShowConfirm($"هل تريد التراجع عن عملية الصيرفة رقم {SelectedExchange.Id}؟"))
            return;

        try
        {
            IsBusy = true;
            await _exchangeService.ReverseAsync(SelectedExchange.Id);
            BeautifulMessageDialog.ShowSuccess("تم التراجع عن عملية الصيرفة");
            await LoadCashBoxesAsync();
            await LoadHistoryAsync();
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

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await LoadCashBoxesAsync();
        await LoadLatestRateAsync();
        await LoadHistoryAsync();
    }

    [RelayCommand]
    private async Task ApplyFiltersAsync() => await ReloadHistoryFromFirstPageAsync();

    [RelayCommand]
    private async Task FirstPageAsync()
    {
        if (CurrentPage <= 1) return;
        CurrentPage = 1;
        await LoadHistoryAsync();
    }

    [RelayCommand]
    private async Task PreviousPageAsync()
    {
        if (!CanGoPrev) return;
        CurrentPage--;
        await LoadHistoryAsync();
    }

    [RelayCommand]
    private async Task NextPageAsync()
    {
        if (!CanGoNext) return;
        CurrentPage++;
        await LoadHistoryAsync();
    }

    [RelayCommand]
    private async Task LastPageAsync()
    {
        var last = TotalPages;
        if (CurrentPage >= last) return;
        CurrentPage = last;
        await LoadHistoryAsync();
    }

    [RelayCommand]
    private async Task GoToPageAsync(int page)
    {
        var total = Math.Max(1, TotalPages);
        page = Math.Clamp(page, 1, total);
        if (page == CurrentPage)
            return;

        CurrentPage = page;
        await LoadHistoryAsync();
    }

    private async Task ReloadHistoryFromFirstPageAsync()
    {
        CurrentPage = 1;
        await LoadHistoryAsync();
    }

    private async Task LoadHistoryAsync()
    {
        if (!MultiCurrencyEnabled) return;
        var version = ++_historyLoadVersion;
        try
        {
            var cashBoxId = FilterCashBox is { Id: > 0 } ? FilterCashBox.Id : (int?)null;
            var items = await _exchangeService.GetFilteredAsync(
                FilterFromDate,
                FilterToDate,
                cashBoxId,
                SearchText);
            if (version != _historyLoadVersion)
                return;

            IReadOnlyList<CurrencyExchangeListItem> filtered = items;
            if (MasterDataColumnFilterHelper.HasActiveColumnFilters(ColumnFilters))
                filtered = ColumnFilterEngine.Apply(items, ColumnFilters);

            var pages = PaginationHelper.ComputeTotalPages(filtered.Count, PageSize);
            if (CurrentPage > pages)
                CurrentPage = pages;
            if (CurrentPage < 1)
                CurrentPage = 1;

            _filteredRows = filtered.ToList();
            UpdateStats(_filteredRows);
            MasterDataColumnFilterHelper.ApplyClientPagination(
                filtered.ToList(),
                History,
                CurrentPage,
                PageSize,
                out var total,
                out _,
                out var text);
            TotalCount = total;
            PaginationText = text;
            OnPropertyChanged(nameof(TotalPages));
            OnPropertyChanged(nameof(CanGoPrev));
            OnPropertyChanged(nameof(CanGoNext));
        }
        catch (Exception ex)
        {
            if (version != _historyLoadVersion)
                return;
            BeautifulMessageDialog.ShowError($"تعذر تحميل سجل الصيرفة:\n{ex.Message}");
        }
    }

    [RelayCommand]
    private void ExportToExcel()
    {
        if (!CanExport)
        {
            BeautifulMessageDialog.ShowWarning("ليس لديك صلاحية التصدير");
            return;
        }

        if (_filteredRows.Count == 0)
        {
            BeautifulMessageDialog.ShowWarning("لا توجد عمليات صيرفة للتصدير");
            return;
        }

        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Excel|*.xlsx",
            FileName = "سجل_الصيرفة.xlsx"
        };
        if (dlg.ShowDialog() != true)
            return;

        _exportService.ExportToExcel(dlg.FileName, "سجل الصيرفة", ExportColumns, BuildExportRows(_filteredRows));
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private void PrintTable()
    {
        if (!CanPrint)
        {
            BeautifulMessageDialog.ShowWarning("ليس لديك صلاحية الطباعة");
            return;
        }

        if (_filteredRows.Count == 0)
        {
            BeautifulMessageDialog.ShowWarning("لا توجد عمليات صيرفة للطباعة");
            return;
        }

        _exportService.PrintTable(
            "سجل عمليات الصيرفة",
            ExportColumns,
            BuildExportRows(_filteredRows),
            [
                $"العمليات: {OperationsCountText}",
                $"صادر دينار: {IqdOutText}",
                $"صادر دولار: {UsdOutText}",
                $"وارد دينار: {IqdInText}",
                $"وارد دولار: {UsdInText}"
            ]);
    }

    private static readonly string[] ExportColumns = ["التاريخ", "من قاصة", "إلى قاصة", "التحويل", "سعر الصرف", "ملاحظات"];

    private static List<object[]> BuildExportRows(IReadOnlyList<CurrencyExchangeListItem> rows) =>
        rows.Select(r => new object[]
        {
            r.DateText,
            r.FromCashBoxName,
            r.ToCashBoxName,
            r.DirectionDisplay,
            r.FxRateText,
            r.Notes ?? ""
        }).ToList();

    private static void AddByCurrency(AccountingCurrency currency, decimal amount, ref decimal iqd, ref decimal usd)
    {
        if (currency == AccountingCurrency.USD)
            usd += amount;
        else
            iqd += amount;
    }

    private void UpdateStats(IReadOnlyList<CurrencyExchangeListItem> rows)
    {
        decimal iqdOut = 0, usdOut = 0, iqdIn = 0, usdIn = 0;
        foreach (var row in rows)
        {
            AddByCurrency(row.FromCurrency, row.FromAmount, ref iqdOut, ref usdOut);
            AddByCurrency(row.ToCurrency, row.ToAmount, ref iqdIn, ref usdIn);
        }

        OperationsCountText = rows.Count.ToString("N0");
        IqdOutText = AccountingCurrencyHelper.Format(iqdOut, AccountingCurrency.IQD);
        UsdOutText = AccountingCurrencyHelper.Format(usdOut, AccountingCurrency.USD);
        IqdInText = AccountingCurrencyHelper.Format(iqdIn, AccountingCurrency.IQD);
        UsdInText = AccountingCurrencyHelper.Format(usdIn, AccountingCurrency.USD);
    }
}
