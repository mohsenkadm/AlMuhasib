using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using AlMuhasib.UI.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlMuhasib.UI.ViewModels;

public partial class ExpiryReportViewModel : ReportViewModelBase
{
    private readonly IProductService _productService;
    private System.Timers.Timer? _productSearchTimer;
    private CancellationTokenSource? _productSearchCts;
    private bool _suppressProductQuery;
    private string? _selectedProductName;

    [ObservableProperty] private string _expiredCount = "0";
    [ObservableProperty] private string _criticalCount = "0";
    [ObservableProperty] private string _warningCount = "0";
    [ObservableProperty] private string _affectedQuantity = "0";
    [ObservableProperty] private int? _selectedWarehouseId;
    [ObservableProperty] private int? _selectedProductId;
    [ObservableProperty] private string _productQuery = string.Empty;
    [ObservableProperty] private bool _isProductPopupOpen;
    [ObservableProperty] private string _productSearch = string.Empty;
    [ObservableProperty] private DateTime? _expiryFrom;
    [ObservableProperty] private DateTime? _expiryTo;
    [ObservableProperty] private ExpiryStatusFilter _selectedFilter = ExpiryStatusFilter.All;
    [ObservableProperty] private bool _hideZeroQuantity = true;

    public ObservableCollection<Warehouse> Warehouses { get; } = [];
    public ObservableCollection<Product> ProductSuggestions { get; } = [];

    public List<ExpiryFilterItem> Filters { get; } =
    [
        new("الكل", ExpiryStatusFilter.All),
        new("منتهي", ExpiryStatusFilter.Expired),
        new("خلال 30 يوم", ExpiryStatusFilter.Within30Days),
        new("خلال 90 يوم", ExpiryStatusFilter.Within90Days),
        new("صالح", ExpiryStatusFilter.Valid)
    ];

    private List<ExpiryReportRow> _allRows = [];
    public ObservableCollection<ExpiryReportRow> Rows { get; } = [];

    public ExpiryReportViewModel(
        IReportService reportService,
        IUnitOfWork unitOfWork,
        IExportService exportService,
        ICurrentUserService currentUserService,
        IProductService productService)
        : base(reportService, unitOfWork, exportService, currentUserService)
    {
        _productService = productService;
        PageTitle = "تقرير الصلاحية";
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_currentUserService, "Reports");
        foreach (var w in await _unitOfWork.Warehouses.GetAllAsync())
            Warehouses.Add(w);
        await LoadDataAsync();
    }

    partial void OnProductQueryChanged(string value)
    {
        if (_suppressProductQuery)
            return;

        var term = value?.Trim() ?? string.Empty;
        if (_selectedProductName is not null &&
            string.Equals(_selectedProductName, term, StringComparison.OrdinalIgnoreCase))
        {
            IsProductPopupOpen = false;
            return;
        }

        SelectedProductId = null;
        _selectedProductName = null;
        ScheduleProductSearch(term);
    }

    private void ScheduleProductSearch(string term)
    {
        _productSearchTimer?.Stop();
        _productSearchTimer?.Dispose();
        _productSearchCts?.Cancel();

        if (term.Length == 0)
        {
            ProductSuggestions.Clear();
            IsProductPopupOpen = false;
            return;
        }

        _productSearchTimer = new System.Timers.Timer(180);
        _productSearchTimer.AutoReset = false;
        _productSearchTimer.Elapsed += async (_, _) =>
        {
            _productSearchTimer?.Stop();
            await Application.Current.Dispatcher.InvokeAsync(() => SearchProductsAsync(term));
        };
        _productSearchTimer.Start();
    }

    private async Task SearchProductsAsync(string term)
    {
        _productSearchCts?.Cancel();
        _productSearchCts?.Dispose();
        _productSearchCts = new CancellationTokenSource();
        var token = _productSearchCts.Token;
        try
        {
            var results = await _productService.SearchCatalogLiteAsync(term, 30, token);
            if (token.IsCancellationRequested || !string.Equals(ProductQuery?.Trim(), term, StringComparison.Ordinal))
                return;

            ProductSuggestions.Clear();
            foreach (var product in results)
                ProductSuggestions.Add(product);
            IsProductPopupOpen = ProductSuggestions.Count > 0;
        }
        catch (OperationCanceledException)
        {
        }
    }

    [RelayCommand]
    private void ChooseProduct(Product? product)
    {
        if (product is null)
            return;

        _suppressProductQuery = true;
        SelectedProductId = product.Id;
        _selectedProductName = product.Name;
        ProductQuery = product.Name;
        _suppressProductQuery = false;
        IsProductPopupOpen = false;
    }

    [RelayCommand]
    private async Task LoadDataAsync()
    {
        try
        {
            IsBusy = true;
            if (string.IsNullOrWhiteSpace(ProductQuery))
            {
                SelectedProductId = null;
                _selectedProductName = null;
            }

            var result = await _reportService.GetExpiryReportAsync(
                SelectedWarehouseId,
                SelectedProductId,
                string.IsNullOrWhiteSpace(ProductSearch) ? null : ProductSearch.Trim(),
                ExpiryFrom,
                ExpiryTo,
                SelectedFilter,
                HideZeroQuantity);

            ExpiredCount = result.ExpiredCount.ToString("N0");
            CriticalCount = result.CriticalCount.ToString("N0");
            WarningCount = result.WarningCount.ToString("N0");
            AffectedQuantity = result.AffectedQuantity.ToString("N0");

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
            FileName = "تقرير_الصلاحية.xlsx"
        };
        if (dlg.ShowDialog() != true) return;

        var cols = new[]
        {
            "المنتج", "الباركود", "المخزن", "رقم الدفعة", "تاريخ الانتهاء",
            "الكمية", "الأيام المتبقية", "الحالة"
        };
        var rows = _allRows.Select(r => new object[]
        {
            r.ProductName,
            r.ProductBarcode ?? "—",
            r.WarehouseName,
            r.BatchNumberDisplay,
            r.ExpiryDateDisplay,
            r.Quantity,
            r.DaysRemainingDisplay,
            r.StatusDisplay
        }).ToList();
        _exportService.ExportToExcel(dlg.FileName, "تقرير الصلاحية", cols, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private async Task PrintAsync()
    {
        var warehouse = SelectedWarehouseId is null
            ? "الكل"
            : Warehouses.FirstOrDefault(w => w.Id == SelectedWarehouseId)?.Name ?? "—";
        var product = string.IsNullOrWhiteSpace(_selectedProductName) ? "الكل" : _selectedProductName;
        var filter = Filters.FirstOrDefault(f => f.Value == SelectedFilter)?.Label ?? "الكل";

        await PrintCardStyleAsync(new CardStyleReportPrintModel
        {
            Title = "تقرير الصلاحية",
            PillText = "صلاحية الدفعات",
            FilterRows =
            [
                ("المخزن", warehouse),
                ("المنتج", product),
                ("التصفية", filter),
                ("إخفاء الكمية صفر", HideZeroQuantity ? "نعم" : "لا")
            ],
            SummaryRows =
            [
                ("منتهي", ExpiredCount),
                ("حرج", CriticalCount),
                ("تحذير", WarningCount),
                ("الكمية المتأثرة", AffectedQuantity)
            ],
            LeftPillLabel = "منتهي",
            LeftPillValue = ExpiredCount,
            RightPillLabel = "الكمية المتأثرة",
            RightPillValue = AffectedQuantity,
            TableTitle = "تفاصيل الصلاحية",
            Columns = ["المنتج", "المخزن", "الدفعة", "الانتهاء", "الكمية", "الأيام", "الحالة"],
            ColumnWeights = [2.0, 1.3, 1.2, 1.2, 1.0, 1.0, 1.1],
            Rows = _allRows.Select(r => new[]
            {
                r.ProductName, r.WarehouseName, r.BatchNumberDisplay, r.ExpiryDateDisplay,
                MoneyCell(r.Quantity), r.DaysRemainingDisplay, r.StatusDisplay
            }).ToList()
        });
    }

    public record ExpiryFilterItem(string Label, ExpiryStatusFilter Value);
}
