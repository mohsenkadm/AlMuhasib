using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Helpers;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ClosedXML.Excel;
using Microsoft.Win32;

namespace AlMuhasib.UI.ViewModels;

public enum ProductPricingFocus
{
    Product,
    SalePrice
}

public partial class ProductPricingViewModel : ViewModelBase
{
    private readonly IProductPriceService _productPriceService;
    private readonly IPricingTypeService _pricingTypeService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IExportService _exportService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IFeatureFlagService _featureFlags;
    private readonly IProductService _productService;

    public ObservableCollection<ProductPriceEditRow> Rows { get; } = [];
    public ObservableCollection<PricingType> PricingTypes { get; } = [];
    public ObservableCollection<Category> Categories { get; } = [];

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private Category? _filterCategory;
    [ObservableProperty] private PricingType? _filterPricingType;
    [ObservableProperty] private string _minSalePriceText = string.Empty;
    [ObservableProperty] private string _maxSalePriceText = string.Empty;
    [ObservableProperty] private string _minPurchasePriceText = string.Empty;
    [ObservableProperty] private string _maxPurchasePriceText = string.Empty;
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _pageSize = 50;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _totalPages;
    [ObservableProperty] private string _paginationText = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _hasUnsavedChanges;
    [ObservableProperty] private bool _isDeleteDialogOpen;
    [ObservableProperty] private ProductPriceEditRow? _rowToDelete;
    [ObservableProperty] private bool _showMultiCurrency;
    [ObservableProperty] private string _selectedCurrencyChoice = CurrencyIqdLabel;
    [ObservableProperty] private string _quickAddText = string.Empty;

    public const string CurrencyIqdLabel = "دينار";
    public const string CurrencyUsdLabel = "دولار";
    public IReadOnlyList<string> CurrencyChoices { get; } = [CurrencyIqdLabel, CurrencyUsdLabel];

    public bool IsUsdPricing => ShowMultiCurrency && SelectedCurrencyChoice == CurrencyUsdLabel;
    public string MinSaleHint => IsUsdPricing ? "أدنى بيع $" : "أدنى بيع";
    public string MaxSaleHint => IsUsdPricing ? "أقصى بيع $" : "أقصى بيع";
    public string MinPurchaseHint => IsUsdPricing ? "أدنى شراء $" : "أدنى شراء";
    public string MaxPurchaseHint => IsUsdPricing ? "أقصى شراء $" : "أقصى شراء";

    public event Action<ProductPriceEditRow, ProductPricingFocus>? FocusRowRequested;
    public event Action? FocusQuickAddRequested;

    private System.Timers.Timer? _debounceTimer;
    private readonly HashSet<int> _dirtyIds = [];
    private readonly HashSet<ProductPriceEditRow> _newRows = [];
    private int _loadVersion;
    private bool _suppressAutoReload;
    private const int ProductSuggestionLimit = 30;

    public ProductPricingViewModel(
        IProductPriceService productPriceService,
        IPricingTypeService pricingTypeService,
        IUnitOfWork unitOfWork,
        IExportService exportService,
        ICurrentUserService currentUserService,
        IFeatureFlagService featureFlags,
        IProductService productService)
    {
        _productPriceService = productPriceService;
        _pricingTypeService = pricingTypeService;
        _unitOfWork = unitOfWork;
        _exportService = exportService;
        _currentUserService = currentUserService;
        _featureFlags = featureFlags;
        _productService = productService;
        PageTitle = "تسعير منتجات";
        ShowMultiCurrency = _featureFlags.MultiCurrency;
        _featureFlags.FlagsChanged += (_, _) =>
            FeatureUiRefresh.Invoke(() => ShowMultiCurrency = _featureFlags.MultiCurrency);
    }

    public override async Task InitializeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            LoadPermissions(_currentUserService, "ProductPricing");
            await _pricingTypeService.EnsureDefaultExistsAsync();
            _suppressAutoReload = true;
            try
            {
                await LoadLookupsAsync();
            }
            finally
            {
                _suppressAutoReload = false;
            }
            await LoadAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadLookupsAsync()
    {
        PricingTypes.Clear();
        foreach (var t in await _pricingTypeService.GetActiveAsync())
            PricingTypes.Add(t);

        Categories.Clear();
        Categories.Add(new Category { Id = 0, Name = "كل التصنيفات" });
        foreach (var c in (await _unitOfWork.Categories.GetAllAsync()).OrderBy(c => c.Name))
            Categories.Add(c);

        FilterCategory = Categories.FirstOrDefault();
    }

    private async Task LoadAsync()
    {
        var version = ++_loadVersion;
        if (CurrentPage < 1)
            CurrentPage = 1;

        var (items, totalCount) = await QueryPricesAsync(CurrentPage, PageSize);
        if (version != _loadVersion)
            return;

        TotalCount = totalCount;
        TotalPages = PaginationHelper.ComputeTotalPages(totalCount, PageSize);
        if (totalCount > 0 && CurrentPage > TotalPages)
        {
            CurrentPage = TotalPages;
            (items, totalCount) = await QueryPricesAsync(CurrentPage, PageSize);
            if (version != _loadVersion)
                return;
            TotalCount = totalCount;
            TotalPages = PaginationHelper.ComputeTotalPages(totalCount, PageSize);
        }

        PaginationText = PaginationHelper.BuildPaginationText(totalCount, CurrentPage, PageSize);

        Rows.Clear();
        _dirtyIds.Clear();
        _newRows.Clear();
        HasUnsavedChanges = false;

        foreach (var item in items)
        {
            var row = ProductPriceEditRow.FromEntity(item, PricingTypes, SearchProductsAsync);
            AttachRow(row);
            Rows.Add(row);
        }
    }

    private Task<(IEnumerable<ProductPrice> Items, int TotalCount)> QueryPricesAsync(int page, int pageSize)
    {
        int? categoryId = FilterCategory is { Id: > 0 } ? FilterCategory.Id : null;
        return _productPriceService.GetPagedAsync(
            page,
            pageSize,
            SearchText,
            null,
            FilterPricingType?.Id,
            categoryId,
            ParseDecimal(MinSalePriceText),
            ParseDecimal(MaxSalePriceText),
            ParseDecimal(MinPurchasePriceText),
            ParseDecimal(MaxPurchasePriceText),
            pricesInUsd: IsUsdPricing);
    }

    private Task<IReadOnlyList<Product>> SearchProductsAsync(string term, CancellationToken ct) =>
        _productService.SearchVisibleLiteAsync(term, ProductSuggestionLimit, ct);

    partial void OnSelectedCurrencyChoiceChanged(string value)
    {
        NotifyCurrencyHints();
        if (!_suppressAutoReload && !HasUnsavedChanges)
            DebounceReload();
    }

    partial void OnShowMultiCurrencyChanged(bool value)
    {
        if (!value && SelectedCurrencyChoice != CurrencyIqdLabel)
            SelectedCurrencyChoice = CurrencyIqdLabel;
        NotifyCurrencyHints();
    }

    private void NotifyCurrencyHints()
    {
        OnPropertyChanged(nameof(IsUsdPricing));
        OnPropertyChanged(nameof(MinSaleHint));
        OnPropertyChanged(nameof(MaxSaleHint));
        OnPropertyChanged(nameof(MinPurchaseHint));
        OnPropertyChanged(nameof(MaxPurchaseHint));
    }

    private void AttachRow(ProductPriceEditRow row)
    {
        row.Changed += OnRowChanged;
        row.ProductAccepted += OnProductAccepted;
    }

    private void DetachRow(ProductPriceEditRow row)
    {
        row.Changed -= OnRowChanged;
        row.ProductAccepted -= OnProductAccepted;
    }

    private void OnProductAccepted(ProductPriceEditRow row) =>
        FocusRowRequested?.Invoke(row, ProductPricingFocus.SalePrice);

    private PricingType? ResolvePricingType() =>
        FilterPricingType
        ?? PricingTypes.FirstOrDefault(t => t.IsDefault)
        ?? PricingTypes.FirstOrDefault();

    private void OnRowChanged(ProductPriceEditRow row)
    {
        if (row.Id > 0)
            _dirtyIds.Add(row.Id);
        else
            _newRows.Add(row);
        HasUnsavedChanges = true;
    }

    private static decimal? ParseDecimal(string? text) =>
        decimal.TryParse(text?.Trim(), out var value) ? value : null;

    partial void OnSearchTextChanged(string value)
    {
        if (!_suppressAutoReload)
            DebounceReload();
    }

    partial void OnFilterCategoryChanged(Category? value)
    {
        if (!_suppressAutoReload)
            DebounceReload();
    }

    partial void OnFilterPricingTypeChanged(PricingType? value)
    {
        if (!_suppressAutoReload)
            DebounceReload();
    }

    private void DebounceReload()
    {
        _debounceTimer?.Stop();
        _debounceTimer?.Dispose();
        _debounceTimer = new System.Timers.Timer(220);
        _debounceTimer.Elapsed += async (_, _) =>
        {
            _debounceTimer?.Stop();
            CurrentPage = 1;
            await Application.Current.Dispatcher.InvokeAsync(async () => await LoadAsync());
        };
        _debounceTimer.AutoReset = false;
        _debounceTimer.Start();
    }

    [RelayCommand]
    private async Task ApplyFilters() { CurrentPage = 1; await LoadAsync(); }

    [RelayCommand]
    private async Task ClearFilters()
    {
        _suppressAutoReload = true;
        try
        {
            SearchText = string.Empty;
            FilterCategory = Categories.FirstOrDefault();
            FilterPricingType = null;
            MinSalePriceText = string.Empty;
            MaxSalePriceText = string.Empty;
            MinPurchasePriceText = string.Empty;
            MaxPurchasePriceText = string.Empty;
            CurrentPage = 1;
        }
        finally
        {
            _suppressAutoReload = false;
        }

        await LoadAsync();
    }

    [RelayCommand]
    private async Task FirstPage() { CurrentPage = 1; await LoadAsync(); }

    [RelayCommand]
    private async Task PreviousPage() { if (CurrentPage > 1) { CurrentPage--; await LoadAsync(); } }

    [RelayCommand]
    private async Task NextPage() { if (CurrentPage < TotalPages) { CurrentPage++; await LoadAsync(); } }

    [RelayCommand]
    private async Task LastPage() { CurrentPage = TotalPages; await LoadAsync(); }

    [RelayCommand]
    private async Task GoToPage(int page)
    {
        var total = Math.Max(1, TotalPages);
        page = Math.Clamp(page, 1, total);
        if (page == CurrentPage)
            return;

        CurrentPage = page;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task Refresh() => await LoadAsync();

    [RelayCommand]
    private void AddRow()
    {
        var defaultType = ResolvePricingType();
        var row = new ProductPriceEditRow
        {
            AvailablePricingTypes = PricingTypes,
            SelectedPricingType = defaultType,
            SearchProducts = SearchProductsAsync
        };
        AttachRow(row);
        Rows.Insert(0, row);
        _newRows.Add(row);
        HasUnsavedChanges = true;
        FocusRowRequested?.Invoke(row, ProductPricingFocus.Product);
    }

    [RelayCommand]
    private async Task QuickAdd()
    {
        if (!CanAdd)
        {
            StatusMessage = "ليست لديك صلاحية إضافة تسعير";
            return;
        }

        try
        {
            await QuickAddCore();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    private async Task QuickAddCore()
    {
        var term = QuickAddText.Trim();
        if (term.Length == 0)
            return;

        var type = ResolvePricingType();
        if (type is null)
        {
            StatusMessage = "أضف نوع تسعير أولاً";
            return;
        }

        var product = await ResolveQuickAddProductAsync(term);
        if (product is null)
        {
            var matches = await _productService.SearchVisibleLiteAsync(term, 8);
            if (matches.Count > 1)
            {
                var pending = CreateBlankRow(type);
                pending.ProductQuery = term;
                Rows.Insert(0, pending);
                _newRows.Add(pending);
                HasUnsavedChanges = true;
                QuickAddText = string.Empty;
                StatusMessage = "عدة منتجات — اختر من الصف ثم اكتب السعر";
                FocusRowRequested?.Invoke(pending, ProductPricingFocus.Product);
                return;
            }

            StatusMessage = "لا يوجد منتج بهذا الباركود أو الاسم";
            FocusQuickAdd();
            return;
        }

        var row = await EnsureRowForProductAsync(product, type);
        QuickAddText = string.Empty;
        if (row is not null)
            FocusRowRequested?.Invoke(row, ProductPricingFocus.SalePrice);
    }

    private async Task<Product?> ResolveQuickAddProductAsync(string term)
    {
        var byBarcode = await _productService.GetByBarcodeAsync(term);
        if (byBarcode is not null)
            return byBarcode;

        var matches = await _productService.SearchVisibleLiteAsync(term, 8);
        return matches.FirstOrDefault(p => ProductBarcodeHelper.Matches(p.Barcode, term))
            ?? matches.FirstOrDefault(p => string.Equals(p.Name, term, StringComparison.OrdinalIgnoreCase))
            ?? (matches.Count == 1 ? matches[0] : null);
    }

    private ProductPriceEditRow CreateBlankRow(PricingType type)
    {
        var row = new ProductPriceEditRow
        {
            AvailablePricingTypes = PricingTypes,
            SelectedPricingType = type,
            SearchProducts = SearchProductsAsync
        };
        AttachRow(row);
        return row;
    }

    private async Task<ProductPriceEditRow?> EnsureRowForProductAsync(Product product, PricingType type)
    {
        var onPage = Rows.FirstOrDefault(r =>
            r.SelectedProduct?.Id == product.Id && r.SelectedPricingType?.Id == type.Id);
        if (onPage is not null)
        {
            StatusMessage = onPage.Id > 0
                ? $"«{product.Name}» مسعّر كـ {type.Name} — عدّل السعر"
                : $"«{product.Name}» مضاف في الجدول";
            return onPage;
        }

        var existingPrices = await _productPriceService.GetByProductIdAsync(product.Id);
        var match = existingPrices.FirstOrDefault(p => p.PricingTypeId == type.Id);
        if (match is not null)
        {
            match.Product = product;
            var existingRow = ProductPriceEditRow.FromEntity(match, PricingTypes, SearchProductsAsync);
            AttachRow(existingRow);
            Rows.Insert(0, existingRow);
            StatusMessage = $"«{product.Name}» مسعّر مسبقاً كـ {type.Name}";
            return existingRow;
        }

        var row = CreateBlankRow(type);
        row.AssignProduct(product);
        Rows.Insert(0, row);
        _newRows.Add(row);
        HasUnsavedChanges = true;
        StatusMessage = $"أدخل سعر {type.Name} لـ «{product.Name}»";
        return row;
    }

    private void FocusQuickAdd() => FocusQuickAddRequested?.Invoke();

    [RelayCommand]
    private void ConfirmDelete(ProductPriceEditRow? row)
    {
        if (row is null) return;
        RowToDelete = row;
        IsDeleteDialogOpen = true;
    }

    [RelayCommand]
    private async Task ExecuteDelete()
    {
        if (RowToDelete is null) return;
        try
        {
            if (RowToDelete.Id > 0)
                await _productPriceService.DeleteAsync(RowToDelete.Id);

            DetachRow(RowToDelete);
            Rows.Remove(RowToDelete);
            _newRows.Remove(RowToDelete);
            _dirtyIds.Remove(RowToDelete.Id);
            IsDeleteDialogOpen = false;
            RowToDelete = null;
            HasUnsavedChanges = _dirtyIds.Count > 0 || _newRows.Count > 0;
            StatusMessage = "تم الحذف";
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
            IsDeleteDialogOpen = false;
        }
    }

    [RelayCommand]
    private void CancelDelete()
    {
        IsDeleteDialogOpen = false;
        RowToDelete = null;
    }

    [RelayCommand]
    private async Task SaveAll()
    {
        try
        {
            var toSave = Rows
                .Where(r => r.SelectedProduct is not null && r.SelectedPricingType is not null)
                .Select(r => r.ToEntity())
                .ToList();

            var duplicates = toSave
                .GroupBy(p => (p.ProductId, p.PricingTypeId))
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicates.Count > 0)
            {
                BeautifulMessageDialog.ShowError("لا يمكن تكرار سعر منتج ونوع التسعير لنفس المنتج");
                return;
            }

            foreach (var entity in toSave)
                await _productPriceService.UpsertAsync(entity);

            StatusMessage = "تم حفظ التسعير بنجاح";
            BeautifulMessageDialog.ShowSuccess("تم حفظ تسعير المنتجات");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task ExportTemplate()
    {
        try
        {
            var dialog = new SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"قالب_تسعير_منتجات_{DateTime.Now:yyyyMMdd}.xlsx",
                DefaultExt = ".xlsx"
            };
            if (dialog.ShowDialog() != true) return;

            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("تسعير منتجات");
            sheet.RightToLeft = true;
            sheet.Cell(1, 1).Value = "اسم المنتج";
            sheet.Cell(1, 2).Value = "الباركود";
            sheet.Cell(1, 3).Value = "نوع التسعير";
            sheet.Cell(1, 4).Value = "سعر البيع د.ع";
            sheet.Cell(1, 5).Value = "سعر الشراء د.ع";
            if (ShowMultiCurrency)
            {
                sheet.Cell(1, 6).Value = "سعر البيع $";
                sheet.Cell(1, 7).Value = "سعر الشراء $";
            }
            sheet.Cell(2, 1).Value = "مثال منتج";
            sheet.Cell(2, 2).Value = "123456";
            sheet.Cell(2, 3).Value = "سعر مفرد";
            sheet.Cell(2, 4).Value = 10000;
            sheet.Cell(2, 5).Value = 8000;
            if (ShowMultiCurrency)
            {
                sheet.Cell(2, 6).Value = 8;
                sheet.Cell(2, 7).Value = 6;
            }
            sheet.Columns().AdjustToContents();
            workbook.SaveAs(dialog.FileName);
            BeautifulMessageDialog.ShowSuccess("تم استخراج قالب Excel");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }

        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task ExportToExcel()
    {
        try
        {
            var (items, _) = await QueryPricesAsync(1, int.MaxValue);

            var dialog = new SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"تسعير_منتجات_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx",
                DefaultExt = ".xlsx"
            };
            if (dialog.ShowDialog() != true)
                return;

            if (ShowMultiCurrency)
            {
                var usdExport = items.Select(p => new
                {
                    المنتج = p.Product?.Name ?? "",
                    الباركود = p.Product?.Barcode ?? "",
                    نوع_التسعير = p.PricingType?.Name ?? "",
                    سعر_البيع_د_ع = p.SalePrice,
                    سعر_الشراء_د_ع = p.PurchasePrice,
                    سعر_البيع_دولار = p.SalePriceUsd,
                    سعر_الشراء_دولار = p.PurchasePriceUsd
                });
                await _exportService.ExportToExcelFileAsync(usdExport, dialog.FileName, "تسعير منتجات");
            }
            else
            {
                var iqdExport = items.Select(p => new
                {
                    المنتج = p.Product?.Name ?? "",
                    الباركود = p.Product?.Barcode ?? "",
                    نوع_التسعير = p.PricingType?.Name ?? "",
                    سعر_البيع = p.SalePrice,
                    سعر_الشراء = p.PurchasePrice
                });
                await _exportService.ExportToExcelFileAsync(iqdExport, dialog.FileName, "تسعير منتجات");
            }

            BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task PrintTable()
    {
        try
        {
            var (items, _) = await QueryPricesAsync(1, int.MaxValue);

            var list = items.ToList();
            var columns = ShowMultiCurrency
                ? new[] { "المنتج", "الباركود", "نوع التسعير", "بيع د.ع", "شراء د.ع", "بيع $", "شراء $" }
                : new[] { "المنتج", "الباركود", "نوع التسعير", "سعر البيع", "سعر الشراء" };
            var weights = ShowMultiCurrency
                ? new[] { 2.2, 1.3, 1.4, 1.1, 1.1, 1.0, 1.0 }
                : new[] { 2.4, 1.4, 1.6, 1.3, 1.3 };

            CardStyleReportDocumentBuilder.PrintWithPreview(new CardStyleReportPrintModel
            {
                Title = "قائمة تسعير المنتجات",
                PillText = "تسعير المنتجات",
                FilterRows =
                [
                    ("تاريخ الطباعة", DateTime.Now.ToString("yyyy/MM/dd HH:mm")),
                    ("البحث", string.IsNullOrWhiteSpace(SearchText) ? "—" : SearchText.Trim()),
                    ("التصنيف", FilterCategory is { Id: > 0 } ? FilterCategory.Name : "الكل"),
                    ("نوع التسعير", FilterPricingType?.Name ?? "الكل")
                ],
                SummaryRows =
                [
                    ("عدد الأسعار", list.Count.ToString("N0"))
                ],
                LeftPillLabel = "عدد الأسعار",
                LeftPillValue = list.Count.ToString("N0"),
                RightPillLabel = "تاريخ الطباعة",
                RightPillValue = DateTime.Now.ToString("yyyy/MM/dd"),
                TableTitle = "تفاصيل التسعير",
                Columns = columns,
                ColumnWeights = weights,
                Rows = ShowMultiCurrency
                    ? list.Select(p => new[]
                    {
                        p.Product?.Name ?? "",
                        p.Product?.Barcode ?? "",
                        p.PricingType?.Name ?? "",
                        p.SalePrice.ToString("N0"),
                        p.PurchasePrice.ToString("N0"),
                        p.SalePriceUsd.ToString("N2"),
                        p.PurchasePriceUsd.ToString("N2")
                    }).ToList()
                    : list.Select(p => new[]
                    {
                        p.Product?.Name ?? "",
                        p.Product?.Barcode ?? "",
                        p.PricingType?.Name ?? "",
                        p.SalePrice.ToString("N0"),
                        p.PurchasePrice.ToString("N0")
                    }).ToList()
            });
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"حدث خطأ أثناء الطباعة: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task ImportFromExcel()
    {
        try
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                Title = "استيراد تسعير منتجات"
            };
            if (dialog.ShowDialog() != true) return;

            var products = await _productService.GetVisibleIdentityAsync();
            var productsByName = products.ToDictionary(p => p.Name.Trim(), p => p, StringComparer.OrdinalIgnoreCase);
            var productsByBarcode = products
                .Where(p => !string.IsNullOrWhiteSpace(p.Barcode))
                .GroupBy(p => p.Barcode!.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var typesByName = PricingTypes.ToDictionary(t => t.Name.Trim(), t => t, StringComparer.OrdinalIgnoreCase);

            var toSave = new List<ProductPrice>();
            using var workbook = new XLWorkbook(dialog.FileName);
            var sheet = workbook.Worksheets.First();
            var rows = sheet.RangeUsed()?.RowsUsed().Skip(1) ?? Enumerable.Empty<IXLRangeRow>();

            foreach (var excelRow in rows)
            {
                var productName = excelRow.Cell(1).GetString().Trim();
                var barcode = excelRow.Cell(2).GetString().Trim();
                var typeName = excelRow.Cell(3).GetString().Trim();
                if (string.IsNullOrWhiteSpace(typeName))
                    continue;

                Product? product = null;
                if (!string.IsNullOrWhiteSpace(barcode) && productsByBarcode.TryGetValue(barcode, out var byBarcode))
                    product = byBarcode;
                else if (!string.IsNullOrWhiteSpace(productName) && productsByName.TryGetValue(productName, out var byName))
                    product = byName;

                if (product is null || !typesByName.TryGetValue(typeName, out var pricingType))
                    continue;

                var sale = excelRow.Cell(4).TryGetValue(out double saleVal) ? (decimal)saleVal : 0m;
                var purchase = excelRow.Cell(5).TryGetValue(out double purchaseVal) ? (decimal)purchaseVal : 0m;
                var saleUsd = ShowMultiCurrency && excelRow.Cell(6).TryGetValue(out double saleUsdVal)
                    ? (decimal)saleUsdVal
                    : 0m;
                var purchaseUsd = ShowMultiCurrency && excelRow.Cell(7).TryGetValue(out double purchaseUsdVal)
                    ? (decimal)purchaseUsdVal
                    : 0m;

                toSave.Add(new ProductPrice
                {
                    ProductId = product.Id,
                    PricingTypeId = pricingType.Id,
                    SalePrice = sale,
                    PurchasePrice = purchase,
                    SalePriceUsd = saleUsd,
                    PurchasePriceUsd = purchaseUsd
                });
            }

            if (toSave.Count == 0)
            {
                BeautifulMessageDialog.ShowWarning("لم يتم العثور على صفوف صالحة للاستيراد");
                return;
            }

            await _productPriceService.UpsertManyAsync(toSave);
            BeautifulMessageDialog.ShowSuccess($"تم استيراد وحفظ {toSave.Count} سعر");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"فشل الاستيراد: {ex.Message}");
        }
    }
}
