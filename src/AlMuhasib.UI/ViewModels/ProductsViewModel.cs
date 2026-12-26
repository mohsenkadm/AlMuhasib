using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Models;
using AlMuhasib.Core.Interfaces.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using AlMuhasib.Shared.Services;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AlMuhasib.UI.ViewModels;

public partial class ProductsViewModel : ViewModelBase
{
    private readonly IProductService _productService;
    private readonly ICategoryService _categoryService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAuthService _authService;
    private readonly IExportService _exportService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IBarcodeLabelService _barcodeLabelService;
    private readonly IUserPreferencesService _userPreferences;
    private readonly IProductPriceService _productPriceService;
    private readonly IDataImportService _importService;
    private readonly IServiceProvider _services;
    private readonly bool _pricingEnabled;

    // ── Collections ────────────────────────────────────────
    public ObservableCollection<Product> Products { get; } = [];
    public ObservableCollection<ProductCardDisplay> ProductCards { get; } = [];
    public ObservableCollection<Category> Categories { get; } = [];
    public ObservableCollection<PricingType> PricingTypes { get; } = [];

    // ── Filter / Search ────────────────────────────────────
    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private Category? _selectedCategory;

    // ── Pagination ─────────────────────────────────────────
    [ObservableProperty]
    private int _currentPage = 1;

    [ObservableProperty]
    private int _pageSize = 20;

    [ObservableProperty]
    private int _totalCount;

    [ObservableProperty]
    private int _totalPages;

    [ObservableProperty]
    private string _paginationText = string.Empty;

    // ── Selected item ──────────────────────────────────────
    [ObservableProperty]
    private Product? _selectedProduct;

    [ObservableProperty]
    private bool _isCardView;

    // ── Dialog state ───────────────────────────────────────
    [ObservableProperty]
    private bool _isDialogOpen;

    [ObservableProperty]
    private bool _isEditMode;

    [ObservableProperty]
    private string _dialogTitle = string.Empty;

    // ── Dialog form fields ─────────────────────────────────
    [ObservableProperty]
    private string _editName = string.Empty;

    [ObservableProperty]
    private string _editDescription = string.Empty;

    [ObservableProperty]
    private string _editBarcode = string.Empty;

    [ObservableProperty]
    private string _editScientificName = string.Empty;

    [ObservableProperty]
    private string _editUsageInstructions = string.Empty;

    [ObservableProperty]
    private string _editVehicleType = string.Empty;

    [ObservableProperty]
    private string _editChassisNumber = string.Empty;

    [ObservableProperty]
    private string _editCarModel = string.Empty;

    [ObservableProperty]
    private string _editVehicleColor = string.Empty;

    [ObservableProperty]
    private string _editPassengerCountText = string.Empty;

    [ObservableProperty]
    private string _editPlateNumber = string.Empty;

    [ObservableProperty]
    private VehiclePlateType _editPlateType = VehiclePlateType.None;

    [ObservableProperty]
    private Category? _editCategory;

    [ObservableProperty]
    private decimal _editWeight;

    [ObservableProperty]
    private string _editWeightUnit = "كغ";

    [ObservableProperty]
    private DiscountType _editDiscountType = DiscountType.None;

    [ObservableProperty]
    private decimal _editDiscountValue;

    [ObservableProperty]
    private bool _editDiscountHasExpiry;

    [ObservableProperty]
    private DateTime? _editDiscountExpiresAt;

    [ObservableProperty]
    private string _dialogError = string.Empty;

    // ── Bulk discount selection ────────────────────────────
    [ObservableProperty]
    private bool _hasBulkDiscountSelection;

    [ObservableProperty]
    private int _bulkDiscountSelectionCount;

    // ── Delete confirmation ────────────────────────────────
    [ObservableProperty]
    private bool _isDeleteDialogOpen;

    [ObservableProperty]
    private Product? _productToDelete;

    // ── Price edit dialog ──────────────────────────────────
    [ObservableProperty]
    private bool _isPriceEditDialogOpen;

    [ObservableProperty]
    private string _priceEditProductName = string.Empty;

    [ObservableProperty]
    private PricingType? _editPricingType;

    [ObservableProperty]
    private decimal _editSalePrice;

    [ObservableProperty]
    private decimal _editPurchasePrice;

    [ObservableProperty]
    private decimal _editSalePriceUsd;

    [ObservableProperty]
    private decimal _editPurchasePriceUsd;

    [ObservableProperty]
    private string _priceEditError = string.Empty;

    [ObservableProperty]
    private bool _showPricingOnCards;

    [ObservableProperty]
    private bool _showMultiCurrency;

    [ObservableProperty]
    private string _busyMessage = "جاري التحميل...";

    [ObservableProperty]
    private bool _isExporting;

    [ObservableProperty]
    private double _exportProgress;

    // ── Per-product pricing dialog (table) ─────────────────
    [ObservableProperty]
    private bool _isProductPricingDialogOpen;

    [ObservableProperty]
    private string _pricingDialogProductName = string.Empty;

    [ObservableProperty]
    private bool _isPricingDialogEditMode;

    [ObservableProperty]
    private string _pricingDialogEditTitle = "إضافة سعر";

    public ObservableCollection<ProductPriceCardLine> PricingDialogPrices { get; } = [];

    private int? _editingProductId;
    private int? _editingPriceProductId;
    private int? _editingProductPriceId;
    private int? _pricingDialogProductId;
    private System.Timers.Timer? _debounceTimer;
    private bool _isInitializing;
    private int _loadRequestId;
    private readonly SemaphoreSlim _loadLock = new(1, 1);

    public ProductsViewModel(
        IProductService productService,
        ICategoryService categoryService,
        IUnitOfWork unitOfWork,
        IAuthService authService,
        IExportService exportService,
        ICurrentUserService currentUserService,
        IBarcodeLabelService barcodeLabelService,
        IUserPreferencesService userPreferences,
        IProductPriceService productPriceService,
        IDataImportService importService,
        IServiceProvider services,
        IFeatureFlagService featureFlags,
        IProductUnitService productUnitService,
        IPackagingTypeService packagingTypeService,
        IProductBatchService productBatchService,
        IProductSerialService productSerialService,
        IProductSizeService productSizeService,
        IProductColorService productColorService,
        ICustomFieldSettingsService customFieldSettings)
    {
        _productService = productService;
        _categoryService = categoryService;
        _unitOfWork = unitOfWork;
        _authService = authService;
        _exportService = exportService;
        _currentUserService = currentUserService;
        _barcodeLabelService = barcodeLabelService;
        _userPreferences = userPreferences;
        _productPriceService = productPriceService;
        _importService = importService;
        _services = services;
        _pricingEnabled = userPreferences.Current.FeatureFlags.ProductPricingEnabled;
        ShowPricingOnCards = _pricingEnabled;
        ShowMultiCurrency = featureFlags.MultiCurrency && _pricingEnabled;
        IsCardView = ListViewModeHelper.LoadIsCardView(_userPreferences, ListViewModeKeys.Products);

        AttachLabelPrint(new PriceLabelPrintEditor(
            barcodeLabelService,
            productPriceService,
            userPreferences,
            _pricingEnabled,
            services.GetService<IBranchContext>()));

        PageTitle = "المنتجات";
        ConfigureFeatureServices(
            featureFlags, productUnitService, packagingTypeService, productBatchService,
            productSerialService, productSizeService, productColorService);
        ConfigureCustomFields(customFieldSettings);
    }

    public override async Task InitializeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        _isInitializing = true;

        try
        {
            LoadPermissions(_currentUserService, "Products");
            await LoadCategoriesAsync();
            await RefreshImportBranchOptionsAsync();
            await RefreshFeatureFilterOptionsAsync();
            await LoadCustomFieldDefinitionsAsync();
            await LoadProductsAsync();
        }
        finally
        {
            _isInitializing = false;
            IsBusy = false;
        }
    }

    // ── Category loading ───────────────────────────────────
    private async Task LoadCategoriesAsync()
    {
        var categories = await _categoryService.GetVisibleInCurrentBranchAsync();
        Categories.Clear();
        foreach (var c in categories)
            Categories.Add(c);
    }

    // ── Product loading ────────────────────────────────────
    private async Task LoadProductsAsync()
    {
        var requestId = ++_loadRequestId;
        await _loadLock.WaitAsync();
        try
        {
            // تجاهل الطلبات القديمة إذا وُجد طلب أحدث في الانتظار.
            if (requestId != _loadRequestId)
                return;

            var sizeFilter = ShowSizesSection
                             && !string.IsNullOrWhiteSpace(SelectedSizeFilter)
                             && SelectedSizeFilter != ProductsViewModel.AllFilterLabel
                ? SelectedSizeFilter.Trim()
                : null;
            var colorFilter = ShowColorsSection
                              && !string.IsNullOrWhiteSpace(SelectedColorFilter)
                              && SelectedColorFilter != ProductsViewModel.AllFilterLabel
                ? SelectedColorFilter.Trim()
                : null;
            var hasBatchesOnly = ShowBatchesSection && FilterHasBatchesOnly;

            if (MasterDataColumnFilterHelper.HasActiveColumnFilters(ColumnFilters))
            {
                var (allItems, _) = await _productService.GetPagedAsync(
                    1, int.MaxValue,
                    SelectedCategory?.Id,
                    string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim(),
                    sizeFilter,
                    colorFilter,
                    hasBatchesOnly);

                if (requestId != _loadRequestId) return;

                var allList = allItems as IList<Product> ?? allItems.ToList();
                // أسماء الفروع قبل الربط بالواجهة — Product لا يُبلّغ PropertyChanged.
                await ApplyBranchNamesAsync(allList);

                var filtered = ColumnFilterEngine.Apply(allList, ColumnFilters).ToList();
                MasterDataColumnFilterHelper.ApplyClientPagination(
                    filtered, Products, CurrentPage, PageSize,
                    out var filteredTotal, out var filteredPages, out var filteredText);
                TotalCount = filteredTotal;
                TotalPages = filteredPages;
                PaginationText = filteredText;
                await RebuildProductCardsAsync(Products);
                return;
            }

            var (items, totalCount) = await _productService.GetPagedAsync(
                CurrentPage,
                PageSize,
                SelectedCategory?.Id,
                string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim(),
                sizeFilter,
                colorFilter,
                hasBatchesOnly);

            if (requestId != _loadRequestId) return;

            TotalCount = totalCount;
            TotalPages = PaginationHelper.ComputeTotalPages(totalCount, PageSize);
            PaginationText = PaginationHelper.BuildPaginationText(totalCount, CurrentPage, PageSize);

            var pageItems = items as IList<Product> ?? items.ToList();
            await ApplyBranchNamesAsync(pageItems);
            await ApplySerialCountsAsync(pageItems);

            Products.Clear();
            foreach (var p in pageItems)
                Products.Add(p);

            await RebuildProductCardsAsync(pageItems);
        }
        finally
        {
            _loadLock.Release();
        }
    }

    private async Task ApplyBranchNamesAsync(IEnumerable<Product> products)
    {
        var list = products as IList<Product> ?? products.ToList();
        if (list.Count == 0) return;

        try
        {
            var map = await _productService.GetBranchNamesByProductIdsAsync(list.Select(p => p.Id));
            foreach (var p in list)
                p.BranchesDisplay = map.TryGetValue(p.Id, out var names) && !string.IsNullOrWhiteSpace(names)
                    ? names
                    : "—";
        }
        catch
        {
            foreach (var p in list)
                p.BranchesDisplay = "—";
        }
    }

    private async Task ApplySerialCountsAsync(IEnumerable<Product> products)
    {
        var list = products as IList<Product> ?? products.ToList();
        if (list.Count == 0) return;

        if (!ShowSerialsSection || _productSerialService is null)
        {
            foreach (var p in list)
                p.AvailableSerialCount = 0;
            return;
        }

        try
        {
            var map = await _productSerialService.GetAvailableCountsByProductIdsAsync(list.Select(p => p.Id));
            foreach (var p in list)
                p.AvailableSerialCount = map.TryGetValue(p.Id, out var count) ? count : 0;
        }
        catch
        {
            foreach (var p in list)
                p.AvailableSerialCount = 0;
        }
    }

    private async Task RebuildProductCardsAsync(IEnumerable<Product> items)
    {
        // بطاقات العرض فقط — لا نحمّل أسعار البطاقات في وضع الجدول لتفادي بطء/تجمّد الفتح.
        if (!IsCardView)
        {
            ProductCards.Clear();
            return;
        }

        ProductCards.Clear();
        var list = items.ToList();
        Dictionary<int, List<ProductPrice>> pricesByProduct = new();

        if (_pricingEnabled && list.Count > 0)
        {
            try
            {
                if (PricingTypes.Count == 0)
                {
                    foreach (var t in await _unitOfWork.PricingTypes.GetAllAsync())
                        PricingTypes.Add(t);
                }

                var prices = await _productPriceService.GetByProductIdsAsync(list.Select(p => p.Id));
                pricesByProduct = prices.GroupBy(p => p.ProductId).ToDictionary(g => g.Key, g => g.ToList());
            }
            catch
            {
                // لا نُفشل قائمة المنتجات إذا تعذّر تحميل الأسعار للبطاقات.
                pricesByProduct = new();
            }
        }

        foreach (var product in list)
        {
            var categoryName = product.Category?.Name
                ?? Categories.FirstOrDefault(c => c.Id == product.CategoryId)?.Name
                ?? "—";

            var card = new ProductCardDisplay
            {
                Product = product,
                Name = product.Name,
                ScientificName = product.ScientificName,
                UsageInstructions = product.UsageInstructions,
                Barcode = product.Barcode,
                Description = product.Description,
                CategoryName = categoryName,
                BranchesDisplay = string.IsNullOrWhiteSpace(product.BranchesDisplay) ? "—" : product.BranchesDisplay
            };
            if (pricesByProduct.TryGetValue(product.Id, out var productPrices))
            {
                foreach (var price in productPrices)
                {
                    card.Prices.Add(new ProductPriceCardLine
                    {
                        ProductPriceId = price.Id,
                        ProductId = product.Id,
                        PricingTypeId = price.PricingTypeId,
                        PricingTypeName = price.PricingType?.Name ?? "",
                        SalePrice = price.SalePrice,
                        PurchasePrice = price.PurchasePrice,
                        SalePriceUsd = price.SalePriceUsd,
                        PurchasePriceUsd = price.PurchasePriceUsd,
                        ShowUsd = ShowMultiCurrency
                    });
                }
            }

            ProductCards.Add(card);
        }
    }

    protected override void OnColumnFiltersChanged()
    {
        if (_isInitializing) return;
        CurrentPage = 1;
        _ = ReloadAsync();
    }

    // ── Search with debounce ───────────────────────────────
    partial void OnSearchTextChanged(string value)
    {
        if (_isInitializing) return;

        _debounceTimer?.Stop();
        _debounceTimer?.Dispose();
        _debounceTimer = new System.Timers.Timer(400);
        _debounceTimer.Elapsed += async (_, _) =>
        {
            _debounceTimer?.Stop();
            CurrentPage = 1;
            await Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                await LoadProductsAsync();
            });
        };
        _debounceTimer.AutoReset = false;
        _debounceTimer.Start();
    }

    partial void OnSelectedCategoryChanged(Category? value)
    {
        if (_isInitializing) return;
        CurrentPage = 1;
        _ = ReloadAsync();
    }

    // ── Pagination commands ────────────────────────────────
    [RelayCommand]
    private async Task FirstPage()
    {
        CurrentPage = 1;
        await LoadProductsAsync();
    }

    [RelayCommand]
    private async Task PreviousPage()
    {
        if (CurrentPage > 1)
        {
            CurrentPage--;
            await LoadProductsAsync();
        }
    }

    [RelayCommand]
    private async Task NextPage()
    {
        if (CurrentPage < TotalPages)
        {
            CurrentPage++;
            await LoadProductsAsync();
        }
    }

    [RelayCommand]
    private async Task LastPage()
    {
        CurrentPage = TotalPages;
        await LoadProductsAsync();
    }

    [RelayCommand]
    private async Task GoToPage(int page)
    {
        var total = Math.Max(1, TotalPages);
        page = Math.Clamp(page, 1, total);
        if (page == CurrentPage)
            return;

        CurrentPage = page;
        await LoadProductsAsync();
    }

    // ── Refresh ────────────────────────────────────────────
    [RelayCommand]
    private async Task Refresh()
    {
        CurrentPage = 1;
        SearchText = string.Empty;
        SelectedCategory = null;
        await LoadProductsAsync();
    }

    private async Task ReloadAsync()
    {
        await LoadProductsAsync();
    }

    // ── Add / Edit Form (full page tab) ────────────────────
    [RelayCommand]
    private async Task OpenAddDialog()
    {
        if (!CanAdd)
        {
            BeautifulMessageDialog.ShowWarning("ليس لديك صلاحية إضافة منتجات");
            return;
        }

        if (_services.GetService(typeof(MainWindowViewModel)) is not MainWindowViewModel main)
        {
            BeautifulMessageDialog.ShowError("تعذّر فتح واجهة إضافة المنتج");
            return;
        }

        ProductFormNavigationBridge.PendingEditProductId = null;
        await main.OpenTabAsync(
            typeof(ProductFormViewModel),
            "إضافة منتج",
            MaterialDesignThemes.Wpf.PackIconKind.PackageVariantPlus,
            activateIfExists: false,
            permissionScreenName: "Products");
    }

    [RelayCommand]
    private async Task OpenEditDialog(Product product)
    {
        if (product is null) return;
        if (!CanEdit)
        {
            BeautifulMessageDialog.ShowWarning("ليس لديك صلاحية تعديل المنتجات");
            return;
        }

        if (_services.GetService(typeof(MainWindowViewModel)) is not MainWindowViewModel main)
        {
            BeautifulMessageDialog.ShowError("تعذّر فتح واجهة تعديل المنتج");
            return;
        }

        ProductFormNavigationBridge.PendingEditProductId = product.Id;
        await main.OpenTabAsync(
            typeof(ProductFormViewModel),
            $"تعديل — {product.Name}",
            MaterialDesignThemes.Wpf.PackIconKind.PackageVariantClosed,
            activateIfExists: false,
            permissionScreenName: "Products");
    }

    [RelayCommand]
    private async Task ToggleShowInCashier(Product? product)
    {
        if (product is null) return;
        if (!CanEdit)
        {
            BeautifulMessageDialog.ShowWarning("ليس لديك صلاحية تعديل المنتجات");
            return;
        }

        var newValue = !product.ShowInCashier;
        try
        {
            await _productService.SetShowInCashierAsync(product.Id, newValue);
            product.ShowInCashier = newValue;

            var index = Products.IndexOf(product);
            if (index >= 0)
            {
                Products.RemoveAt(index);
                Products.Insert(index, product);
            }

            var card = ProductCards.FirstOrDefault(c => c.Product.Id == product.Id);
            if (card is not null)
                card.Product.ShowInCashier = newValue;
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذّر تحديث إظهار الكاشير: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task EditProductBarcodes(Product? product)
    {
        if (product is null) return;
        if (!CanEdit)
        {
            BeautifulMessageDialog.ShowWarning("ليس لديك صلاحية تعديل المنتجات");
            return;
        }

        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                    ?? Application.Current.MainWindow;
        var result = ProductBarcodeEditorDialog.Edit(owner, product.Barcode);
        if (result is null)
            return;

        try
        {
            var existing = await _productService.GetByIdAsync(product.Id);
            if (existing is null)
            {
                BeautifulMessageDialog.ShowError("المنتج غير موجود");
                return;
            }

            existing.Barcode = string.IsNullOrWhiteSpace(result) ? null : result;
            await _productService.UpdateAsync(existing);

            product.Barcode = existing.Barcode;
            var index = Products.IndexOf(product);
            if (index >= 0)
            {
                Products.RemoveAt(index);
                Products.Insert(index, product);
            }

            var card = ProductCards.FirstOrDefault(c => c.Product.Id == product.Id);
            if (card is not null)
            {
                card.Product.Barcode = existing.Barcode;
                card.Barcode = existing.Barcode;
            }
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذّر حفظ الباركود: {ex.Message}");
        }
    }

    public async Task ReloadAfterExternalChangeAsync()
    {
        await LoadCategoriesAsync();
        await LoadProductsAsync();
    }

    [RelayCommand]
    private async Task SaveProduct()
    {
        // حفظ المنتج أصبح عبر ProductFormViewModel — أبقِ الأمر فارغاً لتوافق الأوامر القديمة إن وُجدت.
        await Task.CompletedTask;
    }

    private void ApplyEditDiscountToProduct(Product product)
    {
        if (!ShowDiscountSection || EditDiscountType == DiscountType.None || EditDiscountValue <= 0)
        {
            product.DiscountType = DiscountType.None;
            product.DiscountValue = 0m;
            product.DiscountExpiresAt = null;
            return;
        }

        product.DiscountType = EditDiscountType;
        product.DiscountValue = Math.Max(0m, EditDiscountValue);
        product.DiscountExpiresAt = EditDiscountHasExpiry && EditDiscountExpiresAt is DateTime d
            ? DateTime.SpecifyKind(d.Date.AddDays(1).AddTicks(-1), DateTimeKind.Local).ToUniversalTime()
            : null;
    }

    private void ApplyCarShowroomFieldsToProduct(Product product)
    {
        if (!ShowCarShowroomFields)
            return;

        product.VehicleType = string.IsNullOrWhiteSpace(EditVehicleType) ? null : EditVehicleType.Trim();
        product.ChassisNumber = string.IsNullOrWhiteSpace(EditChassisNumber) ? null : EditChassisNumber.Trim();
        product.CarModel = string.IsNullOrWhiteSpace(EditCarModel) ? null : EditCarModel.Trim();
        product.VehicleColor = string.IsNullOrWhiteSpace(EditVehicleColor) ? null : EditVehicleColor.Trim();
        product.PlateNumber = string.IsNullOrWhiteSpace(EditPlateNumber) ? null : EditPlateNumber.Trim();
        product.PlateType = EditPlateType;
        product.PassengerCount = int.TryParse(EditPassengerCountText?.Trim(), out var passengers) && passengers >= 0
            ? passengers
            : null;
    }

    public void UpdateBulkDiscountSelectionFromGrid(System.Windows.Controls.DataGrid grid)
    {
        var count = grid.SelectedItems.OfType<Product>().Count();
        BulkDiscountSelectionCount = count;
        HasBulkDiscountSelection = ShowDiscountSection && count > 0;
    }

    [RelayCommand]
    private void ClearBulkDiscountSelection(System.Windows.Controls.DataGrid? grid)
    {
        grid?.UnselectAll();
        BulkDiscountSelectionCount = 0;
        HasBulkDiscountSelection = false;
    }

    [RelayCommand]
    private async Task OpenBulkDiscountDialog(System.Windows.Controls.DataGrid? grid)
    {
        if (!ShowDiscountSection || grid is null)
            return;

        var selected = grid.SelectedItems.OfType<Product>().ToList();
        if (selected.Count == 0)
        {
            BeautifulMessageDialog.ShowWarning("حدّد منتجاً واحداً أو أكثر من الجدول أولاً");
            return;
        }

        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                    ?? Application.Current?.MainWindow;
        var result = ProductBulkDiscountDialog.Show(owner, selected.Count);
        if (result is null)
            return;

        var (_, cleared, type, value, expiresAt) = result.Value;
        try
        {
            if (cleared)
            {
                await _productService.ApplyDiscountToProductsAsync(
                    selected.Select(p => p.Id), DiscountType.None, 0m, null);
                BeautifulMessageDialog.ShowSuccess($"تم إلغاء الخصم عن {selected.Count} منتج");
            }
            else
            {
                await _productService.ApplyDiscountToProductsAsync(
                    selected.Select(p => p.Id), type, value, expiresAt);
                BeautifulMessageDialog.ShowSuccess($"تم تطبيق الخصم على {selected.Count} منتج");
            }

            ClearBulkDiscountSelection(grid);
            await LoadProductsAsync();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذّر تحديث الخصم: {ex.Message}");
        }
    }

    [RelayCommand]
    private void CancelDialog()
    {
        IsDialogOpen = false;
    }

    // ── Delete ─────────────────────────────────────────────
    [RelayCommand]
    private void ConfirmDelete(Product product)
    {
        if (product is null) return;
        ProductToDelete = product;
        IsDeleteDialogOpen = true;
    }

    [RelayCommand]
    private async Task ExecuteDelete()
    {
        if (ProductToDelete is null) return;

        try
        {
            await _productService.DeleteAsync(ProductToDelete.Id);
            IsDeleteDialogOpen = false;
            ProductToDelete = null;
            await LoadProductsAsync();
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"حدث خطأ أثناء الحذف: {ex.Message}");
        }
    }

    [RelayCommand]
    private void CancelDelete()
    {
        IsDeleteDialogOpen = false;
        ProductToDelete = null;
    }

    // ── Export to Excel ────────────────────────────────────
    [RelayCommand]
    private async Task ExportToExcel()
    {
        if (IsBusy)
            return;

        var dialog = new SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = $"المنتجات_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx",
            DefaultExt = ".xlsx"
        };

        if (dialog.ShowDialog() != true)
            return;

        var saved = false;
        IsBusy = true;
        IsExporting = true;
        ExportProgress = 5;
        BusyMessage = "جاري تجهيز ملف Excel...";
        try
        {
            var sizeFilter = ShowSizesSection
                             && !string.IsNullOrWhiteSpace(SelectedSizeFilter)
                             && SelectedSizeFilter != AllFilterLabel
                ? SelectedSizeFilter.Trim()
                : null;
            var colorFilter = ShowColorsSection
                              && !string.IsNullOrWhiteSpace(SelectedColorFilter)
                              && SelectedColorFilter != AllFilterLabel
                ? SelectedColorFilter.Trim()
                : null;
            var progress = new Progress<int>(value => ExportProgress = value);
            var snapshot = await _productService.GetExcelExportSnapshotAsync(
                SelectedCategory?.Id,
                string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim(),
                sizeFilter,
                colorFilter,
                ShowBatchesSection && FilterHasBatchesOnly,
                progress);

            var products = snapshot.Products.ToList();
            if (MasterDataColumnFilterHelper.HasActiveColumnFilters(ColumnFilters))
            {
                await EnrichExportColumnFiltersAsync(products);
                products = ColumnFilterEngine.Apply(products, ColumnFilters);
            }

            ExportProgress = 90;
            var includePharmacy = ShowScientificName || ShowUsageInstructions;
            var columns = BuildProductExportColumns(
                includePharmacy, snapshot.Warehouses, snapshot.PricingTypes, ShowMultiCurrency);
            var rows = BuildProductExportRows(
                products, snapshot, includePharmacy, ShowMultiCurrency, columns.Count);

            await Task.Run(() => _exportService.ExportToExcel(
                dialog.FileName,
                "المنتجات",
                columns.ToArray(),
                rows,
                adjustToContents: false));

            ExportProgress = 100;
            saved = true;
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"حدث خطأ أثناء التصدير: {ex.Message}");
        }
        finally
        {
            IsExporting = false;
            ExportProgress = 0;
            BusyMessage = "جاري التحميل...";
            IsBusy = false;
        }

        if (saved)
            BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    private async Task EnrichExportColumnFiltersAsync(List<ProductExcelExportProduct> products)
    {
        if (products.Count == 0)
            return;

        if (HasColumnFilter("BranchesDisplay"))
        {
            var map = await _productService.GetBranchNamesByProductIdsAsync(products.Select(p => p.Id));
            foreach (var product in products)
            {
                product.BranchesDisplay = map.TryGetValue(product.Id, out var names) && !string.IsNullOrWhiteSpace(names)
                    ? names
                    : "—";
            }
        }

        if (HasColumnFilter("AvailableSerialCount") && ShowSerialsSection && _productSerialService is not null)
        {
            var map = await _productSerialService.GetAvailableCountsByProductIdsAsync(products.Select(p => p.Id));
            foreach (var product in products)
                product.AvailableSerialCount = map.TryGetValue(product.Id, out var count) ? count : 0;
        }
    }

    private bool HasColumnFilter(string propertyPath) =>
        ColumnFilters.TryGetValue(propertyPath, out var term) && !string.IsNullOrWhiteSpace(term);

    private static List<string> BuildProductExportColumns(
        bool includePharmacy,
        IReadOnlyList<ProductExcelExportWarehouse> warehouses,
        IReadOnlyList<ProductExcelExportPricingType> pricingTypes,
        bool includeUsd)
    {
        var columns = new List<string> { "الاسم" };
        if (includePharmacy)
        {
            columns.Add("الاسم_العلمي");
            columns.Add("طريقة_الاستخدام");
        }

        columns.Add("الصنف");
        columns.Add("الباركود");
        columns.Add("الوصف");
        columns.Add("تاريخ_الإنشاء");

        var used = new HashSet<string>(columns, StringComparer.OrdinalIgnoreCase);
        foreach (var warehouse in warehouses)
            columns.Add(UniqueExportHeader(used, $"كمية {warehouse.Name}", warehouse.Id));

        foreach (var type in pricingTypes)
        {
            columns.Add(UniqueExportHeader(used, $"{type.Name} بيع د.ع", type.Id));
            columns.Add(UniqueExportHeader(used, $"{type.Name} شراء د.ع", type.Id));
            if (!includeUsd)
                continue;
            columns.Add(UniqueExportHeader(used, $"{type.Name} بيع $", type.Id));
            columns.Add(UniqueExportHeader(used, $"{type.Name} شراء $", type.Id));
        }

        return columns;
    }

    private static string UniqueExportHeader(HashSet<string> used, string header, int id)
    {
        var candidate = string.IsNullOrWhiteSpace(header) ? $"عمود {id}" : header.Trim();
        if (used.Add(candidate))
            return candidate;

        candidate = $"{candidate} ({id})";
        used.Add(candidate);
        return candidate;
    }

    private static List<object[]> BuildProductExportRows(
        IReadOnlyList<ProductExcelExportProduct> products,
        ProductExcelExportSnapshot snapshot,
        bool includePharmacy,
        bool includeUsd,
        int columnCount)
    {
        var stockMap = new Dictionary<(int ProductId, int WarehouseId), decimal>();
        foreach (var stock in snapshot.Stocks)
        {
            var key = (stock.ProductId, stock.WarehouseId);
            stockMap[key] = stockMap.GetValueOrDefault(key) + stock.Quantity;
        }

        var priceMap = new Dictionary<(int ProductId, int PricingTypeId), ProductExcelExportPrice>();
        foreach (var price in snapshot.Prices)
            priceMap[(price.ProductId, price.PricingTypeId)] = price;

        var rows = new List<object[]>(products.Count);
        foreach (var product in products)
        {
            var row = new object[columnCount];
            var index = 0;
            row[index++] = product.Name;
            if (includePharmacy)
            {
                row[index++] = product.ScientificName ?? string.Empty;
                row[index++] = product.UsageInstructions ?? string.Empty;
            }

            row[index++] = product.CategoryName;
            row[index++] = product.Barcode ?? string.Empty;
            row[index++] = product.Description ?? string.Empty;
            row[index++] = product.CreatedAt.ToString("yyyy/MM/dd");

            foreach (var warehouse in snapshot.Warehouses)
                row[index++] = stockMap.GetValueOrDefault((product.Id, warehouse.Id));

            foreach (var type in snapshot.PricingTypes)
            {
                priceMap.TryGetValue((product.Id, type.Id), out var price);
                row[index++] = price?.SalePrice ?? 0m;
                row[index++] = price?.PurchasePrice ?? 0m;
                if (!includeUsd)
                    continue;
                row[index++] = price?.SalePriceUsd ?? 0m;
                row[index++] = price?.PurchasePriceUsd ?? 0m;
            }

            rows.Add(row);
        }

        return rows;
    }

    // ── Print ──────────────────────────────────────────────
    [RelayCommand]
    private async Task Print()
    {
        try
        {
            var sizeFilter = ShowSizesSection
                             && !string.IsNullOrWhiteSpace(SelectedSizeFilter)
                             && SelectedSizeFilter != AllFilterLabel
                ? SelectedSizeFilter.Trim()
                : null;
            var colorFilter = ShowColorsSection
                              && !string.IsNullOrWhiteSpace(SelectedColorFilter)
                              && SelectedColorFilter != AllFilterLabel
                ? SelectedColorFilter.Trim()
                : null;
            var (allItems, _) = await _productService.GetPagedAsync(
                1, int.MaxValue,
                SelectedCategory?.Id,
                string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim(),
                sizeFilter,
                colorFilter,
                ShowBatchesSection && FilterHasBatchesOnly);

            var printData = allItems.ToList();
            var columns = ShowScientificName
                ? new[] { "#", "الاسم", "الاسم العلمي", "الصنف", "الباركود", "الوصف" }
                : new[] { "#", "الاسم", "الصنف", "الباركود", "الوصف" };
            var weights = ShowScientificName
                ? new[] { 0.6, 2.0, 1.8, 1.3, 1.3, 2.0 }
                : new[] { 0.7, 2.2, 1.4, 1.4, 2.2 };

            var index = 1;
            CardStyleReportDocumentBuilder.PrintWithPreview(new CardStyleReportPrintModel
            {
                Title = "قائمة المنتجات",
                PillText = "دليل المنتجات",
                FilterRows =
                [
                    ("تاريخ الطباعة", DateTime.Now.ToString("yyyy/MM/dd HH:mm")),
                    ("البحث", string.IsNullOrWhiteSpace(SearchText) ? "—" : SearchText.Trim()),
                    ("التصنيف", SelectedCategory?.Name ?? "الكل"),
                    ("المقاس", sizeFilter ?? "—"),
                    ("اللون", colorFilter ?? "—")
                ],
                SummaryRows =
                [
                    ("عدد المنتجات", printData.Count.ToString("N0"))
                ],
                LeftPillLabel = "عدد المنتجات",
                LeftPillValue = printData.Count.ToString("N0"),
                RightPillLabel = "تاريخ الطباعة",
                RightPillValue = DateTime.Now.ToString("yyyy/MM/dd"),
                TableTitle = "تفاصيل المنتجات",
                Columns = columns,
                ColumnWeights = weights,
                NameColumnIndex = 1,
                Rows = printData.Select(p => ShowScientificName
                    ? new[]
                    {
                        (index++).ToString(),
                        p.Name,
                        p.ScientificName ?? "",
                        p.Category?.Name ?? "",
                        p.Barcode ?? "",
                        p.Description ?? ""
                    }
                    : new[]
                    {
                        (index++).ToString(),
                        p.Name,
                        p.Category?.Name ?? "",
                        p.Barcode ?? "",
                        p.Description ?? ""
                    }).ToList()
            });
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"حدث خطأ أثناء الطباعة: {ex.Message}");
        }
    }

    partial void OnIsCardViewChanged(bool value)
    {
        ListViewModeHelper.SaveIsCardView(_userPreferences, ListViewModeKeys.Products, value);
        if (_isInitializing) return;
        if (value)
            _ = RebuildProductCardsAsync(Products);
        else
            ProductCards.Clear();
    }

    [RelayCommand]
    private async Task OpenProductPricingDialog(Product? product)
    {
        if (product is null || !_pricingEnabled) return;

        await EnsurePricingTypesLoadedAsync();
        _pricingDialogProductId = product.Id;
        PricingDialogProductName = product.Name;
        await RefreshPricingDialogPricesAsync();
        CancelPricingDialogEdit();
        IsProductPricingDialogOpen = true;
    }

    [RelayCommand]
    private void CloseProductPricingDialog()
    {
        IsProductPricingDialogOpen = false;
        CancelPricingDialogEdit();
        _pricingDialogProductId = null;
        PricingDialogPrices.Clear();
    }

    [RelayCommand]
    private void BeginAddPriceInPricingDialog()
    {
        if (_pricingDialogProductId is null || !_pricingEnabled) return;
        _editingPriceProductId = _pricingDialogProductId;
        _editingProductPriceId = null;
        EditPricingType = PricingTypes.FirstOrDefault(t => t.IsDefault) ?? PricingTypes.FirstOrDefault();
        EditSalePrice = 0;
        EditPurchasePrice = 0;
        EditSalePriceUsd = 0;
        EditPurchasePriceUsd = 0;
        PriceEditError = string.Empty;
        PricingDialogEditTitle = "إضافة سعر";
        IsPricingDialogEditMode = true;
    }

    [RelayCommand]
    private void BeginEditPriceInPricingDialog(ProductPriceCardLine? line)
    {
        if (line is null || !_pricingEnabled) return;
        _editingPriceProductId = line.ProductId;
        _editingProductPriceId = line.ProductPriceId;
        EditPricingType = PricingTypes.FirstOrDefault(t => t.Id == line.PricingTypeId);
        EditSalePrice = line.SalePrice;
        EditPurchasePrice = line.PurchasePrice;
        EditSalePriceUsd = line.SalePriceUsd;
        EditPurchasePriceUsd = line.PurchasePriceUsd;
        PriceEditError = string.Empty;
        PricingDialogEditTitle = "تعديل السعر";
        IsPricingDialogEditMode = true;
    }

    [RelayCommand]
    private void CancelPricingDialogEdit()
    {
        IsPricingDialogEditMode = false;
        PriceEditError = string.Empty;
        _editingProductPriceId = null;
    }

    [RelayCommand]
    private async Task DeletePriceInPricingDialog(ProductPriceCardLine? line)
    {
        if (line is null || !_pricingEnabled) return;
        if (!BeautifulMessageDialog.ShowConfirm($"هل تريد حذف سعر «{line.PricingTypeName}»؟", "حذف السعر"))
            return;

        try
        {
            await _productPriceService.DeleteAsync(line.ProductPriceId);
            await RefreshPricingDialogPricesAsync();
            if (IsCardView)
                await LoadProductsAsync();
            BeautifulMessageDialog.ShowSuccess("تم حذف السعر");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private void OpenEditPriceDialog(ProductPriceCardLine? line)
    {
        if (line is null || !_pricingEnabled) return;
        _editingPriceProductId = line.ProductId;
        _editingProductPriceId = line.ProductPriceId;
        PriceEditProductName = Products.FirstOrDefault(p => p.Id == line.ProductId)?.Name
                               ?? ProductCards.FirstOrDefault(c => c.Product.Id == line.ProductId)?.Name
                               ?? "";
        EditPricingType = PricingTypes.FirstOrDefault(t => t.Id == line.PricingTypeId);
        EditSalePrice = line.SalePrice;
        EditPurchasePrice = line.PurchasePrice;
        EditSalePriceUsd = line.SalePriceUsd;
        EditPurchasePriceUsd = line.PurchasePriceUsd;
        PriceEditError = string.Empty;
        IsPriceEditDialogOpen = true;
    }

    [RelayCommand]
    private void OpenAddPriceDialog(ProductCardDisplay? card)
    {
        if (card is null || !_pricingEnabled) return;
        _editingPriceProductId = card.Product.Id;
        _editingProductPriceId = null;
        PriceEditProductName = card.Name;
        EditPricingType = PricingTypes.FirstOrDefault(t => t.IsDefault) ?? PricingTypes.FirstOrDefault();
        EditSalePrice = 0;
        EditPurchasePrice = 0;
        EditSalePriceUsd = 0;
        EditPurchasePriceUsd = 0;
        PriceEditError = string.Empty;
        IsPriceEditDialogOpen = true;
    }

    [RelayCommand]
    private async Task SaveProductPrice()
    {
        if (_editingPriceProductId is null || EditPricingType is null)
        {
            PriceEditError = "اختر نوع التسعير";
            return;
        }

        try
        {
            await _productPriceService.UpsertAsync(new ProductPrice
            {
                Id = _editingProductPriceId ?? 0,
                ProductId = _editingPriceProductId.Value,
                PricingTypeId = EditPricingType.Id,
                SalePrice = EditSalePrice,
                PurchasePrice = EditPurchasePrice,
                SalePriceUsd = ShowMultiCurrency ? EditSalePriceUsd : 0m,
                PurchasePriceUsd = ShowMultiCurrency ? EditPurchasePriceUsd : 0m
            });

            if (IsProductPricingDialogOpen)
            {
                CancelPricingDialogEdit();
                await RefreshPricingDialogPricesAsync();
            }
            else
            {
                IsPriceEditDialogOpen = false;
            }

            await LoadProductsAsync();
            BeautifulMessageDialog.ShowSuccess("تم حفظ السعر");
        }
        catch (Exception ex)
        {
            PriceEditError = ex.Message;
        }
    }

    [RelayCommand]
    private void CancelPriceEdit() => IsPriceEditDialogOpen = false;

    private async Task EnsurePricingTypesLoadedAsync()
    {
        if (PricingTypes.Count > 0) return;
        foreach (var t in await _unitOfWork.PricingTypes.GetAllAsync())
            PricingTypes.Add(t);
    }

    private async Task RefreshPricingDialogPricesAsync()
    {
        PricingDialogPrices.Clear();
        if (_pricingDialogProductId is null) return;

        await EnsurePricingTypesLoadedAsync();
        var prices = await _productPriceService.GetByProductIdAsync(_pricingDialogProductId.Value);
        foreach (var price in prices.OrderBy(p => p.PricingTypeId))
        {
            PricingDialogPrices.Add(new ProductPriceCardLine
            {
                ProductPriceId = price.Id,
                ProductId = price.ProductId,
                PricingTypeId = price.PricingTypeId,
                PricingTypeName = PricingTypes.FirstOrDefault(t => t.Id == price.PricingTypeId)?.Name
                                  ?? price.PricingType?.Name
                                  ?? $"#{price.PricingTypeId}",
                SalePrice = price.SalePrice,
                PurchasePrice = price.PurchasePrice,
                SalePriceUsd = price.SalePriceUsd,
                PurchasePriceUsd = price.PurchasePriceUsd,
                ShowUsd = ShowMultiCurrency
            });
        }
    }

    [RelayCommand]
    private async Task OpenEditProductFromCard(ProductCardDisplay? card)
    {
        if (card?.Product is not null)
            await OpenEditDialog(card.Product);
    }

    [RelayCommand]
    private void ConfirmDeleteFromCard(ProductCardDisplay? card)
    {
        if (card?.Product is not null)
            ConfirmDelete(card.Product);
    }
}
