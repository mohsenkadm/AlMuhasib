using System.Collections.ObjectModel;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AlMuhasib.UI.Models;

public partial class ProductPriceEditRow : ObservableObject
{
    public event Action<ProductPriceEditRow>? Changed;

    /// <summary>المستخدم اختار منتجاً من البحث أو الباركود.</summary>
    public event Action<ProductPriceEditRow>? ProductAccepted;

    public int Id { get; set; }

    /// <summary>بحث المنتجات عند الكتابة. يُحقن من الشاشة حتى لا يُحمَّل الكتالوج كاملاً.</summary>
    public Func<string, CancellationToken, Task<IReadOnlyList<Product>>>? SearchProducts { get; set; }

    public ObservableCollection<Product> ProductSuggestions { get; } = [];
    public ObservableCollection<PricingType> AvailablePricingTypes { get; set; } = [];

    [ObservableProperty] private Product? _selectedProduct;
    [ObservableProperty] private PricingType? _selectedPricingType;
    [ObservableProperty] private string _productQuery = string.Empty;
    [ObservableProperty] private bool _isProductPopupOpen;
    [ObservableProperty] private bool _hasProductMatches;
    [ObservableProperty] private bool _hasNoProductMatch;
    [ObservableProperty] private decimal _salePrice;
    [ObservableProperty] private decimal _salePriceUsd;
    [ObservableProperty] private decimal _purchasePrice;
    [ObservableProperty] private decimal _purchasePriceUsd;

    private CancellationTokenSource? _searchCts;
    private bool _suppressQuery;
    private bool _suspendNotify;

    public string ProductName => SelectedProduct?.Name ?? string.Empty;
    public string PricingTypeName => SelectedPricingType?.Name ?? string.Empty;

    public void AssignProduct(Product? product)
    {
        _suspendNotify = true;
        _suppressQuery = true;
        SelectedProduct = product;
        ProductQuery = product?.Name ?? string.Empty;
        _suppressQuery = false;
        _suspendNotify = false;
        IsProductPopupOpen = false;
        OnPropertyChanged(nameof(ProductName));
    }

    partial void OnSelectedProductChanged(Product? value)
    {
        OnPropertyChanged(nameof(ProductName));
        if (_suspendNotify)
            return;

        if (value is not null)
        {
            _suppressQuery = true;
            ProductQuery = value.Name;
            _suppressQuery = false;
            IsProductPopupOpen = false;
        }

        Changed?.Invoke(this);
    }

    partial void OnProductQueryChanged(string value)
    {
        if (_suppressQuery)
            return;

        var term = value?.Trim() ?? string.Empty;
        if (SelectedProduct is not null &&
            string.Equals(SelectedProduct.Name, term, StringComparison.OrdinalIgnoreCase))
        {
            IsProductPopupOpen = false;
            return;
        }

        if (SelectedProduct is not null)
        {
            _suspendNotify = true;
            SelectedProduct = null;
            _suspendNotify = false;
            OnPropertyChanged(nameof(ProductName));
            Changed?.Invoke(this);
        }

        _ = SearchAsync(term);
    }

    partial void OnSelectedPricingTypeChanged(PricingType? value)
    {
        OnPropertyChanged(nameof(PricingTypeName));
        Changed?.Invoke(this);
    }

    partial void OnSalePriceChanged(decimal value) => Changed?.Invoke(this);
    partial void OnSalePriceUsdChanged(decimal value) => Changed?.Invoke(this);
    partial void OnPurchasePriceChanged(decimal value) => Changed?.Invoke(this);
    partial void OnPurchasePriceUsdChanged(decimal value) => Changed?.Invoke(this);

    [RelayCommand]
    private void ChooseProduct(Product? product)
    {
        if (product is null)
            return;
        SelectedProduct = product;
        ProductAccepted?.Invoke(this);
    }

    public async Task<bool> TryAcceptQueryAsync()
    {
        if (IsProductPopupOpen)
        {
            var suggested = ProductSuggestions.FirstOrDefault();
            if (suggested is null)
                return false;
            ChooseProduct(suggested);
            return true;
        }

        if (SelectedProduct is not null &&
            string.Equals(ProductQuery?.Trim(), SelectedProduct.Name, StringComparison.OrdinalIgnoreCase))
            return true;

        var term = ProductQuery?.Trim() ?? string.Empty;
        if (term.Length == 0 || SearchProducts is null)
            return false;

        _searchCts?.Cancel();
        var results = await SearchProducts(term, CancellationToken.None);
        var pick = PickBestMatch(results, term);
        if (pick is not null)
        {
            ChooseProduct(pick);
            return true;
        }

        ProductSuggestions.Clear();
        foreach (var product in results)
            ProductSuggestions.Add(product);
        HasProductMatches = ProductSuggestions.Count > 0;
        HasNoProductMatch = ProductSuggestions.Count == 0;
        IsProductPopupOpen = true;
        return false;
    }

    [RelayCommand]
    private void AcceptFirstSuggestion()
    {
        var first = ProductSuggestions.FirstOrDefault();
        if (first is not null)
            ChooseProduct(first);
    }

    [RelayCommand]
    private void CloseProductPopup() => IsProductPopupOpen = false;

    private async Task SearchAsync(string term)
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;

        try
        {
            if (term.Length == 0 || SearchProducts is null)
            {
                ProductSuggestions.Clear();
                HasProductMatches = false;
                HasNoProductMatch = false;
                IsProductPopupOpen = false;
                return;
            }

            await Task.Delay(70, token);
            var results = await SearchProducts(term, token);
            if (token.IsCancellationRequested)
                return;
            if (!string.Equals(ProductQuery?.Trim(), term, StringComparison.Ordinal))
                return;

            var exactBarcode = results.Where(p => ProductBarcodeHelper.Matches(p.Barcode, term)).Take(2).ToList();
            if (exactBarcode.Count == 1)
            {
                ChooseProduct(exactBarcode[0]);
                return;
            }

            ProductSuggestions.Clear();
            foreach (var product in results)
                ProductSuggestions.Add(product);

            HasProductMatches = ProductSuggestions.Count > 0;
            HasNoProductMatch = ProductSuggestions.Count == 0;
            IsProductPopupOpen = true;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static Product? PickBestMatch(IReadOnlyList<Product> results, string term)
    {
        var exactBarcode = results.FirstOrDefault(p => ProductBarcodeHelper.Matches(p.Barcode, term));
        if (exactBarcode is not null)
            return exactBarcode;

        var exactName = results.FirstOrDefault(p =>
            string.Equals(p.Name, term, StringComparison.OrdinalIgnoreCase));
        if (exactName is not null)
            return exactName;

        return results.Count == 1 ? results[0] : null;
    }

    public ProductPrice ToEntity() => new()
    {
        Id = Id,
        ProductId = SelectedProduct?.Id ?? 0,
        PricingTypeId = SelectedPricingType?.Id ?? 0,
        SalePrice = SalePrice,
        SalePriceUsd = SalePriceUsd,
        PurchasePrice = PurchasePrice,
        PurchasePriceUsd = PurchasePriceUsd
    };

    public static ProductPriceEditRow FromEntity(
        ProductPrice entity,
        ObservableCollection<PricingType> pricingTypes,
        Func<string, CancellationToken, Task<IReadOnlyList<Product>>> search)
    {
        var source = entity.Product;
        Product? product = source is null && entity.ProductId <= 0
            ? null
            : new Product
            {
                Id = source?.Id ?? entity.ProductId,
                Name = source?.Name ?? string.Empty,
                Barcode = source?.Barcode
            };

        var row = new ProductPriceEditRow
        {
            Id = entity.Id,
            AvailablePricingTypes = pricingTypes,
            SearchProducts = search,
            SalePrice = entity.SalePrice,
            SalePriceUsd = entity.SalePriceUsd,
            PurchasePrice = entity.PurchasePrice,
            PurchasePriceUsd = entity.PurchasePriceUsd,
            SelectedPricingType = pricingTypes.FirstOrDefault(t => t.Id == entity.PricingTypeId) ?? entity.PricingType
        };
        row.AssignProduct(product);
        return row;
    }
}
