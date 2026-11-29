using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Infrastructure.Services;
using AlMuhasib.UI.Helpers;
using AlMuhasib.UI.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlMuhasib.UI.ViewModels;

public enum InvoicePickerMode
{
    Sale,
    Purchase,
    Installment
}

public partial class ProductPickerDisplayItem : ObservableObject
{
    public ProductPickerDisplayItem(Product product, string categoryName)
    {
        Product = product;
        CategoryName = categoryName;
    }

    public Product Product { get; }
    public int ProductId => Product.Id;
    public string Name => Product.Name;
    public string CategoryName { get; }
    public string? Barcode => Product.Barcode;
    public string? ScientificName => Product.ScientificName;
    public bool HasScientificName => !string.IsNullOrWhiteSpace(ScientificName);

    [ObservableProperty]
    private decimal _quantity;

    [ObservableProperty]
    private string _stockLabel = string.Empty;

    [ObservableProperty]
    private string _searchTerm = string.Empty;

    [ObservableProperty]
    private bool _pricingEnabled;

    public ObservableCollection<WarehouseStockChip> WarehouseStocks { get; } = [];

    public ObservableCollection<ProductPricingOption> PricingOptions { get; } = [];

    [ObservableProperty]
    private ProductPricingOption? _selectedPricingOption;

    public bool IsSelected => Quantity > 0;

    public string SelectedPriceLabel =>
        SelectedPricingOption is null ? string.Empty : $"السعر: {SelectedPricingOption.Price:N0}";

    partial void OnQuantityChanged(decimal value) => OnPropertyChanged(nameof(IsSelected));

    partial void OnSelectedPricingOptionChanged(ProductPricingOption? value)
    {
        OnPropertyChanged(nameof(SelectedPriceLabel));
        PricingSelectionChanged?.Invoke(this);
    }

    public event Action<ProductPickerDisplayItem>? PricingSelectionChanged;
}

public partial class ProductPickerViewModel : ObservableObject
{
    private const int MaxBrowseProducts = 80;
    private const int MaxSearchProducts = 100;

    private readonly IUnitOfWork _unitOfWork;
    private readonly IProductService? _productService;
    private readonly ICategoryService? _categoryService;
    private readonly IProductPriceService? _productPriceService;
    private readonly bool _pricingEnabled;
    private readonly Dictionary<int, decimal> _quantities = new();
    private readonly Dictionary<int, int> _selectedPricingTypeIds = new();
    private readonly Dictionary<int, Product> _productCache = new();
    private readonly Dictionary<(int? CategoryId, string Term), IReadOnlyList<Product>> _browseCache = new();
    private List<Category> _categories = [];
    private Dictionary<int, string> _categoryNames = [];
    private Dictionary<int, string>? _warehouseNames;
    private readonly Dictionary<int, decimal> _stockByProduct = new();
    private readonly Dictionary<int, List<WarehouseStockChip>> _stocksByProduct = new();
    private readonly Dictionary<int, decimal> _suggestedPrices = new();
    private readonly Dictionary<int, List<ProductPricingOption>> _pricesByProduct = new();
    private int? _warehouseId;
    private InvoicePickerMode _mode;
    private System.Timers.Timer? _searchTimer;
    private CancellationTokenSource? _loadCts;
    private bool _suppressReload;
    private int _loadGeneration;

    public ObservableCollection<Category> Categories { get; } = [];
    public ObservableCollection<ProductPickerDisplayItem> DisplayProducts { get; } = [];

    [ObservableProperty]
    private Category? _selectedCategory;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private int _selectedProductCount;

    [ObservableProperty]
    private decimal _selectedTotalQuantity;

    [ObservableProperty]
    private bool _isAllCategoriesSelected;

    [ObservableProperty]
    private string _browseHint = string.Empty;

    public bool HasBrowseHint => !string.IsNullOrWhiteSpace(BrowseHint);

    [ObservableProperty]
    private bool _isPricingMode;

    [ObservableProperty]
    private bool _isLoadingProducts;

    private AccountingCurrency _documentCurrency = AccountingCurrency.IQD;

    /// <summary>عملة مستند الفاتورة — تُستخدم لاقتراح سعر القائمة دون تحويل FX.</summary>
    public AccountingCurrency DocumentCurrency
    {
        get => _documentCurrency;
        set
        {
            if (_documentCurrency == value)
                return;
            _documentCurrency = value;
            _pricesByProduct.Clear();
            _ = LoadPricesForDisplayedProductsAsync();
        }
    }

    public event Action? Confirmed;
    public event Action? Cancelled;

    public ProductPickerViewModel(
        IUnitOfWork unitOfWork,
        IProductPriceService? productPriceService = null,
        bool pricingEnabled = false,
        IProductService? productService = null,
        ICategoryService? categoryService = null)
    {
        _unitOfWork = unitOfWork;
        _productPriceService = productPriceService;
        _pricingEnabled = pricingEnabled;
        _productService = productService;
        _categoryService = categoryService;
        IsPricingMode = pricingEnabled;
    }

    public async Task InitializeAsync(int? warehouseId, InvoicePickerMode mode)
    {
        _warehouseId = warehouseId;
        _mode = mode;
        _quantities.Clear();
        _selectedPricingTypeIds.Clear();
        _pricesByProduct.Clear();
        _productCache.Clear();
        _browseCache.Clear();
        _stockByProduct.Clear();
        _stocksByProduct.Clear();
        _suggestedPrices.Clear();
        _warehouseNames = null;

        _suppressReload = true;
        SearchText = string.Empty;
        BrowseHint = string.Empty;
        IsAllCategoriesSelected = false;

        _categories = _categoryService is not null
            ? (await _categoryService.GetVisibleInCurrentBranchAsync()).OrderBy(c => c.Name).ToList()
            : (await _unitOfWork.Categories.GetAllAsync()).OrderBy(c => c.Name).ToList();
        _categoryNames = _categories.ToDictionary(c => c.Id, c => c.Name);
        Categories.Clear();
        foreach (var c in _categories)
            Categories.Add(c);

        SelectedCategory = _categories.FirstOrDefault();
        _suppressReload = false;

        await ReloadDisplayAsync();
        UpdateSummary();
    }

    /// <summary>يملأ كميات المنتقي من بنود الفاتورة الحالية.</summary>
    public void SeedFromInvoiceItems(IEnumerable<InvoiceItemRow> items)
    {
        foreach (var row in items.Where(i => i.ProductId is > 0 && i.Quantity != 0))
        {
            var id = row.ProductId!.Value;
            _quantities[id] = _quantities.GetValueOrDefault(id) + Math.Abs(row.Quantity);
            if (row.PricingTypeId is int pricingTypeId)
                _selectedPricingTypeIds[id] = pricingTypeId;
            if (row.SelectedProduct is Product product)
                _productCache[product.Id] = product;
        }

        foreach (var productId in _quantities.Keys.ToList())
            SyncItemQuantity(productId);
        UpdateSummary();
    }

    partial void OnSearchTextChanged(string value)
    {
        if (_suppressReload)
            return;
        ScheduleReload();
    }

    partial void OnSelectedCategoryChanged(Category? value)
    {
        IsAllCategoriesSelected = value is null;
        if (_suppressReload)
            return;

        // التنقل بين الأصناف فوري من الكاش إن وُجد، وإلا جلب خفيف للصنف فقط
        _ = ReloadDisplayAsync();
    }

    [RelayCommand]
    private void SelectAllCategories()
    {
        SelectedCategory = null;
        IsAllCategoriesSelected = true;
    }

    [RelayCommand]
    private void AddProduct(ProductPickerDisplayItem item)
    {
        if (item is null) return;
        EnsurePricingSelection(item);
        _productCache[item.ProductId] = item.Product;
        var current = _quantities.GetValueOrDefault(item.ProductId);
        _quantities[item.ProductId] = current + 1;
        if (item.SelectedPricingOption is not null)
            _selectedPricingTypeIds[item.ProductId] = item.SelectedPricingOption.PricingTypeId;
        SyncItemQuantity(item.ProductId);
        UpdateSummary();
    }

    [RelayCommand]
    private void RemoveProduct(ProductPickerDisplayItem item)
    {
        if (item is null) return;
        var current = _quantities.GetValueOrDefault(item.ProductId);
        if (current <= 1)
            _quantities.Remove(item.ProductId);
        else
            _quantities[item.ProductId] = current - 1;

        SyncItemQuantity(item.ProductId);
        UpdateSummary();
    }

    [RelayCommand]
    private void ClearSelection()
    {
        _quantities.Clear();
        foreach (var item in DisplayProducts)
            item.Quantity = 0;
        UpdateSummary();
    }

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        await EnsureSelectedProductsCachedAsync();
        await EnsureSuggestedPricesForSelectionAsync();
        Confirmed?.Invoke();
    }

    [RelayCommand]
    private void Cancel() => Cancelled?.Invoke();

    public IReadOnlyList<ProductPickerResult> BuildResults()
    {
        var results = new List<ProductPickerResult>();
        foreach (var (productId, qty) in _quantities)
        {
            if (qty <= 0)
                continue;

            if (!_productCache.TryGetValue(productId, out var product))
                continue;

            int? pricingTypeId = null;
            string? pricingTypeName = null;
            decimal suggested = _suggestedPrices.GetValueOrDefault(productId);

            if (_pricingEnabled &&
                _pricesByProduct.TryGetValue(productId, out var options) &&
                options.Count > 0)
            {
                var selectedTypeId = _selectedPricingTypeIds.GetValueOrDefault(productId);
                var option = options.FirstOrDefault(o => o.PricingTypeId == selectedTypeId)
                             ?? options.First();
                pricingTypeId = option.PricingTypeId;
                pricingTypeName = option.Name;
                suggested = option.Price;
            }

            results.Add(new ProductPickerResult
            {
                Product = product,
                Quantity = qty,
                SuggestedUnitPrice = suggested,
                PricingTypeId = pricingTypeId,
                PricingTypeName = pricingTypeName
            });
        }

        return results;
    }

    private void EnsurePricingSelection(ProductPickerDisplayItem item)
    {
        if (!_pricingEnabled || item.SelectedPricingOption is not null)
            return;
        if (item.PricingOptions.Count > 0)
            item.SelectedPricingOption = item.PricingOptions[0];
    }

    private void ScheduleReload()
    {
        _searchTimer?.Stop();
        _searchTimer?.Dispose();
        _loadCts?.Cancel();

        _searchTimer = new System.Timers.Timer(160);
        _searchTimer.AutoReset = false;
        _searchTimer.Elapsed += async (_, _) =>
        {
            _searchTimer?.Stop();
            await Application.Current.Dispatcher.InvokeAsync(() => ReloadDisplayAsync());
        };
        _searchTimer.Start();
    }

    private async Task ReloadDisplayAsync()
    {
        var generation = ++_loadGeneration;
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        var token = _loadCts.Token;

        var term = SearchText?.Trim() ?? string.Empty;
        var isSearching = term.Length > 0;
        var take = isSearching ? MaxSearchProducts : MaxBrowseProducts;
        var categoryId = isSearching ? null : SelectedCategory?.Id;
        var cacheKey = (categoryId, isSearching ? term.ToLowerInvariant() : string.Empty);

        try
        {
            IReadOnlyList<Product> products;
            if (_browseCache.TryGetValue(cacheKey, out var cached))
            {
                products = cached;
            }
            else
            {
                IsLoadingProducts = true;
                if (_productService is not null)
                {
                    products = await _productService.BrowseVisibleLiteAsync(
                        isSearching ? term : null,
                        take,
                        categoryId,
                        token);
                }
                else
                {
                    var source = await _unitOfWork.Products.GetAllAsync();
                    IEnumerable<Product> query = ProductSearchHelper.ActiveOnly(source);
                    if (isSearching)
                        query = query.Where(p => ProductSearchHelper.Matches(p, term));
                    else if (SelectedCategory is not null)
                        query = query.Where(p => p.CategoryId == SelectedCategory.Id);
                    products = query.OrderBy(p => p.Name).Take(take).ToList();
                }

                if (token.IsCancellationRequested || generation != _loadGeneration)
                    return;

                _browseCache[cacheKey] = products;
            }

            if (token.IsCancellationRequested || generation != _loadGeneration)
                return;

            foreach (var product in products)
                _productCache[product.Id] = product;

            await LoadStockForProductsAsync(products.Select(p => p.Id).ToList());
            if (token.IsCancellationRequested || generation != _loadGeneration)
                return;

            BrowseHint = products.Count >= take
                ? $"يعرض أول {products.Count} — {(isSearching ? "ضيّق البحث" : "ابحث أو بدّل الصنف")}"
                : isSearching && products.Count == 0
                    ? "لا توجد مواد مطابقة"
                    : string.Empty;
            OnPropertyChanged(nameof(HasBrowseHint));

            ApplyDisplayProducts(products, term);
            await LoadPricesForDisplayedProductsAsync();
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (generation == _loadGeneration)
                IsLoadingProducts = false;
        }
    }

    private void ApplyDisplayProducts(IReadOnlyList<Product> products, string term)
    {
        DisplayProducts.Clear();
        foreach (var product in products)
        {
            var catName = _categoryNames.GetValueOrDefault(product.CategoryId, "—");
            var item = new ProductPickerDisplayItem(product, catName)
            {
                Quantity = _quantities.GetValueOrDefault(product.Id),
                StockLabel = FormatStock(product.Id),
                PricingEnabled = _pricingEnabled,
                SearchTerm = term
            };

            if (_stocksByProduct.TryGetValue(product.Id, out var chips))
            {
                foreach (var chip in chips)
                    item.WarehouseStocks.Add(chip);
            }

            if (_pricesByProduct.TryGetValue(product.Id, out var options))
            {
                foreach (var option in options)
                    item.PricingOptions.Add(option);

                var selectedId = _selectedPricingTypeIds.GetValueOrDefault(product.Id);
                item.SelectedPricingOption = options.FirstOrDefault(o => o.PricingTypeId == selectedId)
                                            ?? options.FirstOrDefault();
            }

            item.PricingSelectionChanged += OnPricingSelectionChanged;
            DisplayProducts.Add(item);
        }
    }

    private async Task LoadStockForProductsAsync(IReadOnlyCollection<int> productIds)
    {
        var missing = productIds.Where(id => !_stocksByProduct.ContainsKey(id)).ToList();
        if (missing.Count == 0)
            return;

        _warehouseNames ??= (await _unitOfWork.Warehouses.GetAllAsync())
            .ToDictionary(w => w.Id, w => w.Name);

        var stocks = await _unitOfWork.WarehouseStocks.FindAsync(s => missing.Contains(s.ProductId));

        foreach (var id in missing)
        {
            _stocksByProduct[id] = [];
            _stockByProduct[id] = 0;
        }

        foreach (var group in stocks.GroupBy(s => s.ProductId))
        {
            _stocksByProduct[group.Key] = group
                .Where(s => _warehouseNames.ContainsKey(s.WarehouseId))
                .OrderBy(s => _warehouseNames[s.WarehouseId])
                .Select(s => new WarehouseStockChip
                {
                    WarehouseName = _warehouseNames[s.WarehouseId],
                    Quantity = s.Quantity
                })
                .ToList();

            _stockByProduct[group.Key] = _warehouseId is int wid
                ? group.Where(s => s.WarehouseId == wid && _warehouseNames.ContainsKey(s.WarehouseId)).Sum(s => s.Quantity)
                : group.Where(s => _warehouseNames.ContainsKey(s.WarehouseId)).Sum(s => s.Quantity);
        }
    }

    private async Task LoadSuggestedPricesAsync(InvoicePickerMode mode)
    {
        var missing = _quantities.Keys.Where(id => !_suggestedPrices.ContainsKey(id)).ToList();
        if (missing.Count == 0)
            return;

        if (mode == InvoicePickerMode.Purchase)
        {
            var stocks = await _unitOfWork.WarehouseStocks.FindAsync(s => missing.Contains(s.ProductId));
            var purchases = (await _unitOfWork.InvoiceItems.FindAsync(
                i => i.ProductId != null && missing.Contains(i.ProductId.Value))).ToList();
            var purchaseInvoices = (await _unitOfWork.Invoices.FindAsync(i => i.InvoiceType == InvoiceType.Purchase))
                .Select(i => i.Id)
                .ToHashSet();
            var purchaseItems = purchases
                .Where(i => i.ProductId is not null && purchaseInvoices.Contains(i.InvoiceId))
                .ToList();

            foreach (var productId in missing)
            {
                _suggestedPrices[productId] = Math.Round(
                    ProductCostHelper.ComputeAverageUnitCostForProduct(purchaseItems, stocks, productId), 0);
            }

            return;
        }

        var saleItems = (await _unitOfWork.InvoiceItems.FindAsync(
            i => i.ProductId != null && missing.Contains(i.ProductId.Value))).ToList();
        foreach (var productId in missing)
        {
            var lastSale = saleItems
                .Where(i => i.ProductId == productId && i.UnitPrice > 0)
                .OrderByDescending(i => i.Id)
                .FirstOrDefault();
            _suggestedPrices[productId] = lastSale?.UnitPrice ?? 0;
        }
    }

    private async Task LoadProductPricesAsync(IReadOnlyCollection<int> productIds)
    {
        if (!_pricingEnabled || _productPriceService is null || productIds.Count == 0)
            return;

        var missing = productIds.Where(id => !_pricesByProduct.ContainsKey(id)).ToList();
        if (missing.Count == 0)
            return;

        var prices = await _productPriceService.GetByProductIdsAsync(missing);
        foreach (var group in prices.GroupBy(p => p.ProductId))
        {
            var usePurchase = _mode == InvoicePickerMode.Purchase;
            var options = InvoiceBulkPricingHelper.ToOptions(group, usePurchase, DocumentCurrency);
            _pricesByProduct[group.Key] = options;
        }
    }

    private async Task LoadPricesForDisplayedProductsAsync()
    {
        if (!_pricingEnabled)
            return;

        var ids = DisplayProducts.Select(p => p.ProductId).Distinct().ToList();
        if (ids.Count == 0)
            return;

        await LoadProductPricesAsync(ids);

        foreach (var item in DisplayProducts)
        {
            if (!_pricesByProduct.TryGetValue(item.ProductId, out var options))
                continue;

            item.PricingOptions.Clear();
            foreach (var option in options)
                item.PricingOptions.Add(option);

            var selectedId = _selectedPricingTypeIds.GetValueOrDefault(item.ProductId);
            item.SelectedPricingOption = options.FirstOrDefault(o => o.PricingTypeId == selectedId)
                                        ?? options.FirstOrDefault();
        }
    }

    private async Task EnsureSelectedProductsCachedAsync()
    {
        var missingIds = _quantities.Keys.Where(id => !_productCache.ContainsKey(id)).ToList();
        if (missingIds.Count == 0 || _productService is null)
            return;

        foreach (var product in await _productService.GetVisibleByIdsAsync(missingIds))
            _productCache[product.Id] = product;
    }

    private async Task EnsureSuggestedPricesForSelectionAsync()
    {
        var missing = _quantities.Keys.Where(id => !_suggestedPrices.ContainsKey(id)).ToList();
        if (missing.Count == 0)
            return;

        await LoadSuggestedPricesAsync(_mode);
    }

    private void OnPricingSelectionChanged(ProductPickerDisplayItem item)
    {
        if (item.SelectedPricingOption is null)
            return;
        _selectedPricingTypeIds[item.ProductId] = item.SelectedPricingOption.PricingTypeId;
    }

    private void SyncItemQuantity(int productId)
    {
        var qty = _quantities.GetValueOrDefault(productId);
        var display = DisplayProducts.FirstOrDefault(p => p.ProductId == productId);
        if (display is not null)
            display.Quantity = qty;
    }

    private void UpdateSummary()
    {
        SelectedProductCount = _quantities.Count(kv => kv.Value > 0);
        SelectedTotalQuantity = _quantities.Values.Sum();
    }

    private string FormatStock(int productId)
    {
        if (!_stockByProduct.TryGetValue(productId, out var qty))
            return "رصيد المخزن: 0";

        return $"رصيد المخزن: {qty:N0}";
    }
}
