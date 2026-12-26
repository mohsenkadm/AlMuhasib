using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlMuhasib.UI.ViewModels;

public partial class ProductOffersViewModel : ViewModelBase
{
    private readonly IProductOfferService _offerService;
    private readonly IProductService _productService;
    private readonly IExportService _exportService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IFeatureFlagService _featureFlags;

    public ObservableCollection<ProductOffer> Offers { get; } = [];
    public ObservableCollection<Product> TriggerProductOptions { get; } = [];
    public ObservableCollection<Product> GiftProductOptions { get; } = [];

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private bool _activeOnlyFilter;
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _pageSize = 20;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _totalPages;
    [ObservableProperty] private string _paginationText = string.Empty;
    [ObservableProperty] private ProductOffer? _selectedOffer;
    [ObservableProperty] private bool _isDialogOpen;
    [ObservableProperty] private bool _isEditMode;
    [ObservableProperty] private string _dialogTitle = string.Empty;
    [ObservableProperty] private string _editName = string.Empty;
    [ObservableProperty] private bool _editIsActive = true;
    [ObservableProperty] private Product? _editTriggerProduct;
    [ObservableProperty] private string _triggerProductQuery = string.Empty;
    [ObservableProperty] private decimal _editTriggerQuantity = 1m;
    [ObservableProperty] private Product? _editGiftProduct;
    [ObservableProperty] private string _giftProductQuery = string.Empty;
    [ObservableProperty] private decimal _editGiftQuantity = 1m;
    [ObservableProperty] private string _editNotes = string.Empty;
    [ObservableProperty] private string _dialogError = string.Empty;
    [ObservableProperty] private bool _isDeleteDialogOpen;
    [ObservableProperty] private ProductOffer? _offerToDelete;
    [ObservableProperty] private bool _featureEnabled;
    [ObservableProperty] private string _activeOffersCount = "0";

    private int? _editingId;
    private System.Timers.Timer? _debounceTimer;
    private CancellationTokenSource? _triggerSearchCts;
    private CancellationTokenSource? _giftSearchCts;
    private bool _suppressTriggerQuery;
    private bool _suppressGiftQuery;
    private const int ProductPickerLimit = 50;

    public ProductOffersViewModel(
        IProductOfferService offerService,
        IProductService productService,
        IExportService exportService,
        ICurrentUserService currentUserService,
        IFeatureFlagService featureFlags)
    {
        _offerService = offerService;
        _productService = productService;
        _exportService = exportService;
        _currentUserService = currentUserService;
        _featureFlags = featureFlags;
        PageTitle = "إدارة العروض";
    }

    public override async Task InitializeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            LoadPermissions(_currentUserService, "ProductOffers");
            FeatureEnabled = _featureFlags.ProductOffers;
            await LoadAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadAsync()
    {
        var (items, totalCount) = await _offerService.GetPagedAsync(
            CurrentPage, PageSize, SearchText, ActiveOnlyFilter ? true : null);
        TotalCount = totalCount;
        TotalPages = PaginationHelper.ComputeTotalPages(totalCount, PageSize);
        PaginationText = PaginationHelper.BuildPaginationText(totalCount, CurrentPage, PageSize);
        ActiveOffersCount = items.Count(o => o.IsActive).ToString("N0");

        Offers.Clear();
        foreach (var item in items)
            Offers.Add(item);
    }

    partial void OnSearchTextChanged(string value)
    {
        _debounceTimer?.Stop();
        _debounceTimer?.Dispose();
        _debounceTimer = new System.Timers.Timer(400);
        _debounceTimer.Elapsed += async (_, _) =>
        {
            _debounceTimer?.Stop();
            CurrentPage = 1;
            await Application.Current.Dispatcher.InvokeAsync(async () => await LoadAsync());
        };
        _debounceTimer.AutoReset = false;
        _debounceTimer.Start();
    }

    partial void OnActiveOnlyFilterChanged(bool value)
    {
        CurrentPage = 1;
        _ = LoadAsync();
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
    private async Task Refresh()
    {
        CurrentPage = 1;
        SearchText = string.Empty;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task OpenAddDialog()
    {
        if (!FeatureEnabled)
        {
            BeautifulMessageDialog.ShowWarning("فعّل ميزة عروض المنتجات من إعدادات الميزات أولاً.");
            return;
        }

        _editingId = null;
        IsEditMode = false;
        DialogTitle = "إضافة عرض جديد";
        EditName = string.Empty;
        EditIsActive = true;
        SetProductQuiet(isGift: false, product: null, query: string.Empty);
        EditTriggerQuantity = 1m;
        SetProductQuiet(isGift: true, product: null, query: string.Empty);
        EditGiftQuantity = 1m;
        EditNotes = string.Empty;
        DialogError = string.Empty;
        await LoadInitialProductOptionsAsync();
        IsDialogOpen = true;
    }

    [RelayCommand]
    private async Task OpenEditDialog(ProductOffer item)
    {
        if (item is null) return;
        _editingId = item.Id;
        IsEditMode = true;
        DialogTitle = "تعديل العرض";
        EditName = item.Name;
        EditIsActive = item.IsActive;
        SetProductQuiet(isGift: false, item.TriggerProduct, item.TriggerProduct?.Name ?? string.Empty);
        EditTriggerQuantity = item.TriggerQuantity;
        SetProductQuiet(isGift: true, item.GiftProduct, item.GiftProduct?.Name ?? string.Empty);
        EditGiftQuantity = item.GiftQuantity;
        EditNotes = item.Notes ?? string.Empty;
        DialogError = string.Empty;
        await LoadInitialProductOptionsAsync();
        IsDialogOpen = true;
    }

    partial void OnTriggerProductQueryChanged(string value)
    {
        if (_suppressTriggerQuery)
            return;
        if (MatchesSelected(EditTriggerProduct, value))
            return;
        _ = SearchProductOptionsAsync(isGift: false, value);
    }

    partial void OnGiftProductQueryChanged(string value)
    {
        if (_suppressGiftQuery)
            return;
        if (MatchesSelected(EditGiftProduct, value))
            return;
        _ = SearchProductOptionsAsync(isGift: true, value);
    }

    partial void OnEditTriggerProductChanged(Product? value)
    {
        if (_suppressTriggerQuery || value is null)
            return;
        _suppressTriggerQuery = true;
        TriggerProductQuery = value.Name;
        _suppressTriggerQuery = false;
    }

    partial void OnEditGiftProductChanged(Product? value)
    {
        if (_suppressGiftQuery || value is null)
            return;
        _suppressGiftQuery = true;
        GiftProductQuery = value.Name;
        _suppressGiftQuery = false;
    }

    private void SetProductQuiet(bool isGift, Product? product, string query)
    {
        if (isGift)
        {
            _suppressGiftQuery = true;
            EditGiftProduct = product;
            GiftProductQuery = query;
            _suppressGiftQuery = false;
        }
        else
        {
            _suppressTriggerQuery = true;
            EditTriggerProduct = product;
            TriggerProductQuery = query;
            _suppressTriggerQuery = false;
        }
    }

    private async Task LoadInitialProductOptionsAsync()
    {
        var results = await _productService.BrowseVisibleLiteAsync(null, ProductPickerLimit);
        var trigger = EditTriggerProduct;
        var gift = EditGiftProduct;
        FillOptions(TriggerProductOptions, results, trigger);
        FillOptions(GiftProductOptions, results, gift);
        RestoreSelection(isGift: false, trigger);
        RestoreSelection(isGift: true, gift);
    }

    private async Task SearchProductOptionsAsync(bool isGift, string? term)
    {
        var previous = isGift ? _giftSearchCts : _triggerSearchCts;
        previous?.Cancel();
        previous?.Dispose();
        var cts = new CancellationTokenSource();
        if (isGift)
            _giftSearchCts = cts;
        else
            _triggerSearchCts = cts;

        var token = cts.Token;
        try
        {
            await Task.Delay(80, token);
            var needle = term?.Trim() ?? string.Empty;
            var results = needle.Length == 0
                ? await _productService.BrowseVisibleLiteAsync(null, ProductPickerLimit, ct: token)
                : await _productService.SearchVisibleLiteAsync(needle, ProductPickerLimit, token);
            if (token.IsCancellationRequested)
                return;

            var current = isGift ? GiftProductQuery : TriggerProductQuery;
            if (!string.Equals(current?.Trim() ?? string.Empty, needle, StringComparison.Ordinal))
                return;

            var selected = isGift ? EditGiftProduct : EditTriggerProduct;
            var pin = MatchesSelected(selected, needle) ? selected : null;
            var target = isGift ? GiftProductOptions : TriggerProductOptions;
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                FillOptions(target, results, pin);
                RestoreSelection(isGift, pin);
            });
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void RestoreSelection(bool isGift, Product? product)
    {
        if (product is null)
            return;

        var options = isGift ? GiftProductOptions : TriggerProductOptions;
        var match = options.FirstOrDefault(p => p.Id == product.Id);
        if (match is null)
            return;

        if (isGift)
        {
            if (ReferenceEquals(EditGiftProduct, match))
                return;
            _suppressGiftQuery = true;
            EditGiftProduct = match;
            _suppressGiftQuery = false;
        }
        else
        {
            if (ReferenceEquals(EditTriggerProduct, match))
                return;
            _suppressTriggerQuery = true;
            EditTriggerProduct = match;
            _suppressTriggerQuery = false;
        }
    }

    private static void FillOptions(ObservableCollection<Product> target, IReadOnlyList<Product> results, Product? pin)
    {
        target.Clear();
        if (pin is not null)
            target.Add(pin);
        foreach (var product in results)
        {
            if (pin is not null && product.Id == pin.Id)
                continue;
            target.Add(product);
        }
    }

    private static bool MatchesSelected(Product? product, string? term)
    {
        if (product is null)
            return false;
        var needle = term?.Trim() ?? string.Empty;
        if (needle.Length == 0)
            return false;
        return string.Equals(product.Name, needle, StringComparison.OrdinalIgnoreCase)
            || (product.Barcode?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    [RelayCommand]
    private async Task SaveOffer()
    {
        try
        {
            DialogError = string.Empty;
            if (EditTriggerProduct is null || EditGiftProduct is null)
            {
                DialogError = "اختر المنتج المشغّل ومنتج الهدية.";
                return;
            }

            var offer = new ProductOffer
            {
                Id = _editingId ?? 0,
                Name = EditName,
                IsActive = EditIsActive,
                TriggerProductId = EditTriggerProduct.Id,
                TriggerQuantity = EditTriggerQuantity,
                GiftProductId = EditGiftProduct.Id,
                GiftQuantity = EditGiftQuantity,
                Notes = string.IsNullOrWhiteSpace(EditNotes) ? null : EditNotes.Trim()
            };

            if (_editingId is null)
                await _offerService.CreateAsync(offer);
            else
                await _offerService.UpdateAsync(offer);

            IsDialogOpen = false;
            await LoadAsync();
            BeautifulMessageDialog.ShowSuccess("تم حفظ العرض بنجاح");
        }
        catch (Exception ex)
        {
            DialogError = ex.Message;
        }
    }

    [RelayCommand]
    private void CancelDialog() => IsDialogOpen = false;

    [RelayCommand]
    private void ConfirmDelete(ProductOffer item)
    {
        OfferToDelete = item;
        IsDeleteDialogOpen = true;
    }

    [RelayCommand]
    private async Task ExecuteDelete()
    {
        if (OfferToDelete is null) return;
        try
        {
            await _offerService.SoftDeleteAsync(OfferToDelete.Id);
            IsDeleteDialogOpen = false;
            OfferToDelete = null;
            await LoadAsync();
            BeautifulMessageDialog.ShowSuccess("تم حذف العرض");
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private void CancelDelete()
    {
        IsDeleteDialogOpen = false;
        OfferToDelete = null;
    }

    [RelayCommand]
    private void ExportToExcel()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "عروض_المنتجات.xlsx" };
        if (dlg.ShowDialog() != true) return;
        var cols = new[] { "اسم العرض", "المنتج المشترى", "كمية التفعيل", "منتج الهدية", "كمية الهدية", "الحالة" };
        var rows = Offers.Select(o => new object[]
        {
            o.Name,
            o.TriggerProduct?.Name ?? "",
            o.TriggerQuantity,
            o.GiftProduct?.Name ?? "",
            o.GiftQuantity,
            o.IsActive ? "نشط" : "موقوف"
        }).ToList();
        _exportService.ExportToExcel(dlg.FileName, "عروض المنتجات", cols, rows);
        BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
    }

    [RelayCommand]
    private void PrintTable()
    {
        var list = Offers.ToList();
        CardStyleReportDocumentBuilder.PrintWithPreview(new CardStyleReportPrintModel
        {
            Title = "عروض المنتجات",
            PillText = "عروض",
            FilterRows =
            [
                ("تاريخ الطباعة", DateTime.Now.ToString("yyyy/MM/dd HH:mm")),
                ("البحث", string.IsNullOrWhiteSpace(SearchText) ? "—" : SearchText.Trim()),
                ("النشطة فقط", ActiveOnlyFilter ? "نعم" : "لا")
            ],
            SummaryRows =
            [
                ("عدد العروض", list.Count.ToString("N0")),
                ("النشطة", ActiveOffersCount)
            ],
            LeftPillLabel = "عدد العروض",
            LeftPillValue = list.Count.ToString("N0"),
            RightPillLabel = "نشطة",
            RightPillValue = ActiveOffersCount,
            TableTitle = "تفاصيل العروض",
            Columns = ["اسم العرض", "المنتج المشترى", "كمية التفعيل", "منتج الهدية", "كمية الهدية", "الحالة"],
            ColumnWeights = [1.8, 1.8, 1.0, 1.8, 1.0, 0.9],
            Rows = list.Select(o => new[]
            {
                o.Name,
                o.TriggerProduct?.Name ?? "",
                o.TriggerQuantity.ToString("N0"),
                o.GiftProduct?.Name ?? "",
                o.GiftQuantity.ToString("N0"),
                o.IsActive ? "نشط" : "موقوف"
            }).ToList()
        });
    }
}
