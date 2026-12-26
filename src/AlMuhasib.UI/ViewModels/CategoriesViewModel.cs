using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using AlMuhasib.Core;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Helpers;
using AlMuhasib.UI.Models;
using AlMuhasib.UI.Services;

namespace AlMuhasib.UI.ViewModels;

public partial class CategoriesViewModel : ViewModelBase
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IExportService _exportService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUserPreferencesService _userPreferences;
    private readonly IBranchService _branchService;
    private readonly ICategoryService _categoryService;

    public ObservableCollection<Category> Categories { get; } = [];
    public ObservableCollection<ProductBranchOption> BranchOptions { get; } = [];
    public ObservableCollection<PosColorSwatch> PosColorSwatches { get; } = [];

    [ObservableProperty]
    private string _searchText = string.Empty;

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

    [ObservableProperty]
    private Category? _selectedCategory;

    [ObservableProperty]
    private bool _isCardView;

    // Dialog state
    [ObservableProperty]
    private bool _isDialogOpen;

    [ObservableProperty]
    private bool _isEditMode;

    [ObservableProperty]
    private string _dialogTitle = string.Empty;

    [ObservableProperty]
    private string _editName = string.Empty;

    [ObservableProperty]
    private bool _editShowInCashier = true;

    [ObservableProperty]
    private string? _selectedPosColorKey;

    [ObservableProperty]
    private Brush _posColorPreviewBackground = Brushes.Transparent;

    [ObservableProperty]
    private Brush _posColorPreviewBorder = Brushes.Transparent;

    [ObservableProperty]
    private Brush _posColorPreviewAccent = Brushes.Transparent;

    [ObservableProperty]
    private string _posColorPreviewLabel = "بدون لون مخصص (مظهر النظام)";

    [ObservableProperty]
    private string _dialogError = string.Empty;

    [ObservableProperty]
    private string _selectedBranchesSummary = string.Empty;

    // Delete confirmation
    [ObservableProperty]
    private bool _isDeleteDialogOpen;

    [ObservableProperty]
    private Category? _categoryToDelete;

    private int? _editingCategoryId;
    private System.Timers.Timer? _debounceTimer;

    public CategoriesViewModel(
        IUnitOfWork unitOfWork,
        IExportService exportService,
        ICurrentUserService currentUserService,
        IUserPreferencesService userPreferences,
        IBranchService branchService,
        ICategoryService categoryService)
    {
        _unitOfWork = unitOfWork;
        _exportService = exportService;
        _currentUserService = currentUserService;
        _userPreferences = userPreferences;
        _branchService = branchService;
        _categoryService = categoryService;
        IsCardView = ListViewModeHelper.LoadIsCardView(_userPreferences, ListViewModeKeys.Categories);
        PageTitle = "تصنيفات المنتجات";
        BuildPosColorSwatches();
        ThemeService.ThemeChanged += (_, _) => RefreshPosColorPreview();
    }

    public override async Task InitializeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            LoadPermissions(_currentUserService, "Categories");
            await LoadBranchesAsync();
            await LoadCategoriesAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadBranchesAsync()
    {
        BranchOptions.Clear();
        var branches = await _branchService.GetActiveAsync();
        foreach (var b in branches.OrderByDescending(x => x.IsMain).ThenBy(x => x.Name))
        {
            var opt = new ProductBranchOption
            {
                BranchId = b.Id,
                Name = b.Name,
                Code = b.Code,
                IsMain = b.IsMain
            };
            opt.SelectionChanged += RefreshSelectedBranchesSummary;
            BranchOptions.Add(opt);
        }
    }

    private void RefreshSelectedBranchesSummary()
    {
        var selected = BranchOptions.Where(o => o.IsSelected).ToList();
        SelectedBranchesSummary = selected.Count == 0
            ? "لم يُختر أي فرع"
            : string.Join(" · ", selected.Select(o => o.Name));
    }

    private void ResetBranchSelectionForNew()
    {
        foreach (var opt in BranchOptions)
            opt.SetSelectedSilent(opt.IsMain || BranchOptions.Count == 1);
        if (!BranchOptions.Any(o => o.IsSelected) && BranchOptions.Count > 0)
            BranchOptions[0].SetSelectedSilent(true);
        RefreshSelectedBranchesSummary();
    }

    private async Task ApplyBranchSelectionForEditAsync(int categoryId)
    {
        var ids = await _categoryService.GetBranchIdsForCategoryAsync(categoryId);
        var idSet = ids.ToHashSet();
        foreach (var opt in BranchOptions)
            opt.SetSelectedSilent(idSet.Contains(opt.BranchId));
        if (!BranchOptions.Any(o => o.IsSelected))
            ResetBranchSelectionForNew();
        else
            RefreshSelectedBranchesSummary();
    }

    private async Task LoadCategoriesAsync()
    {
        var filter = string.IsNullOrWhiteSpace(SearchText)
            ? null
            : SearchText.Trim();

        System.Linq.Expressions.Expression<Func<Category, bool>>? searchPredicate = filter is null
            ? null
            : c => c.Name.Contains(filter);

        if (MasterDataColumnFilterHelper.HasActiveColumnFilters(ColumnFilters))
        {
            var (allItems, _) = await _unitOfWork.Categories.GetPagedAsync(
                1, int.MaxValue, searchPredicate, q => q.OrderByDescending(c => c.CreatedAt));

            var allList = allItems as IList<Category> ?? allItems.ToList();
            await ApplyBranchNamesAsync(allList);

            var filtered = ColumnFilterEngine.Apply(allList, ColumnFilters).ToList();
            MasterDataColumnFilterHelper.ApplyClientPagination(
                filtered, Categories, CurrentPage, PageSize,
                out var filteredTotal, out var filteredPages, out var filteredText);
            TotalCount = filteredTotal;
            TotalPages = filteredPages;
            PaginationText = filteredText;
            return;
        }

        var (items, totalCount) = await _unitOfWork.Categories.GetPagedAsync(
            CurrentPage, PageSize, searchPredicate, q => q.OrderByDescending(c => c.CreatedAt));

        TotalCount = totalCount;
        TotalPages = PaginationHelper.ComputeTotalPages(totalCount, PageSize);
        PaginationText = PaginationHelper.BuildPaginationText(totalCount, CurrentPage, PageSize);

        var pageItems = items as IList<Category> ?? items.ToList();
        await ApplyBranchNamesAsync(pageItems);

        Categories.Clear();
        foreach (var c in pageItems)
            Categories.Add(c);
    }

    private async Task ApplyBranchNamesAsync(IEnumerable<Category> categories)
    {
        var list = categories as IList<Category> ?? categories.ToList();
        if (list.Count == 0) return;

        try
        {
            var map = await _categoryService.GetBranchNamesByCategoryIdsAsync(list.Select(c => c.Id));
            foreach (var c in list)
                c.BranchesDisplay = map.TryGetValue(c.Id, out var names) && !string.IsNullOrWhiteSpace(names)
                    ? names
                    : "—";
        }
        catch
        {
            foreach (var c in list)
                c.BranchesDisplay = "—";
        }
    }

    protected override void OnColumnFiltersChanged()
    {
        CurrentPage = 1;
        _ = LoadCategoriesAsync();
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
            await Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                await LoadCategoriesAsync();
            });
        };
        _debounceTimer.AutoReset = false;
        _debounceTimer.Start();
    }

    [RelayCommand]
    private async Task FirstPage() { CurrentPage = 1; await LoadCategoriesAsync(); }

    [RelayCommand]
    private async Task PreviousPage() { if (CurrentPage > 1) { CurrentPage--; await LoadCategoriesAsync(); } }

    [RelayCommand]
    private async Task NextPage() { if (CurrentPage < TotalPages) { CurrentPage++; await LoadCategoriesAsync(); } }

    [RelayCommand]
    private async Task LastPage() { CurrentPage = TotalPages; await LoadCategoriesAsync(); }

    [RelayCommand]
    private async Task GoToPage(int page)
    {
        var total = Math.Max(1, TotalPages);
        page = Math.Clamp(page, 1, total);
        if (page == CurrentPage)
            return;

        CurrentPage = page;
        await LoadCategoriesAsync();
    }

    [RelayCommand]
    private async Task Refresh()
    {
        CurrentPage = 1;
        SearchText = string.Empty;
        await LoadCategoriesAsync();
    }

    [RelayCommand]
    private void OpenAddDialog()
    {
        _editingCategoryId = null;
        IsEditMode = false;
        DialogTitle = "إضافة تصنيف جديد";
        EditName = string.Empty;
        EditShowInCashier = true;
        SelectedPosColorKey = null;
        SyncPosColorSwatchSelection();
        RefreshPosColorPreview();
        DialogError = string.Empty;
        ResetBranchSelectionForNew();
        IsDialogOpen = true;
    }

    [RelayCommand]
    private async Task OpenEditDialog(Category category)
    {
        if (category is null) return;
        _editingCategoryId = category.Id;
        IsEditMode = true;
        DialogTitle = "تعديل التصنيف";
        EditName = category.Name;
        EditShowInCashier = category.ShowInCashier;
        SelectedPosColorKey = ProductPosColorKeys.Normalize(category.PosColorKey);
        SyncPosColorSwatchSelection();
        RefreshPosColorPreview();
        DialogError = string.Empty;
        await ApplyBranchSelectionForEditAsync(category.Id);
        IsDialogOpen = true;
    }

    [RelayCommand]
    private async Task SaveCategory()
    {
        if (IsBusy) return;

        if (string.IsNullOrWhiteSpace(EditName))
        {
            DialogError = "اسم التصنيف مطلوب";
            return;
        }

        var selectedBranchIds = BranchOptions.Where(o => o.IsSelected).Select(o => o.BranchId).ToList();
        if (selectedBranchIds.Count == 0)
        {
            ResetBranchSelectionForNew();
            selectedBranchIds = BranchOptions.Where(o => o.IsSelected).Select(o => o.BranchId).ToList();
            if (selectedBranchIds.Count == 0)
            {
                DialogError = "يجب اختيار فرع واحد على الأقل";
                return;
            }
        }

        DialogError = string.Empty;
        IsBusy = true;
        var committed = false;
        try
        {
            // فتح سياق نشط يمنع Repository.Update من الحفظ المتزامن الذي يجمّد واجهة WPF
            await _unitOfWork.BeginTransactionAsync();

            int categoryId;
            var name = EditName.Trim();
            var username = _currentUserService.Username ?? "System";

            if (IsEditMode && _editingCategoryId.HasValue)
            {
                var category = await _unitOfWork.Categories.GetByIdAsync(_editingCategoryId.Value);
                if (category is null)
                {
                    DialogError = "الصنف غير موجود";
                    await _unitOfWork.RollbackTransactionAsync();
                    return;
                }

                if (await _unitOfWork.Categories.AnyAsync(c => c.Name == name && c.Id != category.Id))
                {
                    DialogError = "اسم التصنيف موجود مسبقاً";
                    await _unitOfWork.RollbackTransactionAsync();
                    return;
                }

                category.Name = name;
                category.ShowInCashier = EditShowInCashier;
                category.PosColorKey = ProductPosColorKeys.Normalize(SelectedPosColorKey);
                category.UpdatedAt = DateTime.UtcNow;
                category.UpdatedBy = username;
                _unitOfWork.Categories.Update(category);
                await _unitOfWork.SaveChangesAsync();
                categoryId = category.Id;
            }
            else
            {
                if (await _unitOfWork.Categories.AnyAsync(c => c.Name == name))
                {
                    DialogError = "اسم التصنيف موجود مسبقاً";
                    await _unitOfWork.RollbackTransactionAsync();
                    return;
                }

                var softDeleted = await _unitOfWork.Categories.FindSoftDeletedFirstAsync(c => c.Name == name);
                if (softDeleted is not null)
                {
                    softDeleted.RestoreFromSoftDelete(username);
                    softDeleted.Name = name;
                    softDeleted.ShowInCashier = EditShowInCashier;
                    softDeleted.PosColorKey = ProductPosColorKeys.Normalize(SelectedPosColorKey);
                    _unitOfWork.Categories.Update(softDeleted);
                    await _unitOfWork.SaveChangesAsync();
                    categoryId = softDeleted.Id;
                }
                else
                {
                    var category = new Category
                    {
                        Name = name,
                        ShowInCashier = EditShowInCashier,
                        PosColorKey = ProductPosColorKeys.Normalize(SelectedPosColorKey),
                        CreatedBy = username
                    };
                    await _unitOfWork.Categories.AddAsync(category);
                    await _unitOfWork.SaveChangesAsync();
                    categoryId = category.Id;
                }
            }

            await _unitOfWork.CommitTransactionAsync();
            committed = true;

            await _categoryService.SetCategoryBranchesAsync(categoryId, selectedBranchIds);

            IsDialogOpen = false;
            await Task.Yield();
            await LoadCategoriesAsync();
        }
        catch (Exception ex)
        {
            if (!committed)
            {
                try { await _unitOfWork.RollbackTransactionAsync(); }
                catch { /* ignore */ }
            }

            DialogError = $"حدث خطأ: {ex.InnerException?.Message ?? ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void CancelDialog()
    {
        DialogError = string.Empty;
        IsDialogOpen = false;
    }

    [RelayCommand]
    private void ConfirmDelete(Category category)
    {
        if (category is null) return;
        CategoryToDelete = category;
        IsDeleteDialogOpen = true;
    }

    [RelayCommand]
    private async Task ExecuteDelete()
    {
        if (CategoryToDelete is null || IsBusy) return;
        IsBusy = true;
        var committed = false;
        try
        {
            await _unitOfWork.BeginTransactionAsync();
            var category = await _unitOfWork.Categories.GetByIdAsync(CategoryToDelete.Id);
            if (category is null)
            {
                await _unitOfWork.RollbackTransactionAsync();
                BeautifulMessageDialog.ShowError("الصنف غير موجود");
                return;
            }

            _unitOfWork.Categories.SoftDelete(category, _currentUserService.Username ?? "System");
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
            committed = true;

            IsDeleteDialogOpen = false;
            CategoryToDelete = null;
            await Task.Yield();
            await LoadCategoriesAsync();
        }
        catch (Exception ex)
        {
            if (!committed)
            {
                try { await _unitOfWork.RollbackTransactionAsync(); }
                catch { /* ignore */ }
            }

            BeautifulMessageDialog.ShowError($"حدث خطأ أثناء الحذف: {ex.InnerException?.Message ?? ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void CancelDelete()
    {
        IsDeleteDialogOpen = false;
        CategoryToDelete = null;
    }

    [RelayCommand]
    private async Task ExportToExcel()
    {
        try
        {
            var (allItems, _) = await _unitOfWork.Categories.GetPagedAsync(1, int.MaxValue);
            var allList = allItems as IList<Category> ?? allItems.ToList();
            await ApplyBranchNamesAsync(allList);
            var exportData = allList.Select(c => new
            {
                الاسم = c.Name,
                كاشير = c.ShowInCashier ? "نعم" : "لا",
                الفروع = c.BranchesDisplay,
                تاريخ_الإنشاء = c.CreatedAt.ToString("yyyy/MM/dd")
            });

            var dialog = new SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"التصنيفات_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx",
                DefaultExt = ".xlsx"
            };

            if (dialog.ShowDialog() == true)
            {
                await _exportService.ExportToExcelFileAsync(exportData, dialog.FileName, "التصنيفات");
                BeautifulMessageDialog.ShowSuccess("تم التصدير بنجاح");
            }
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"حدث خطأ أثناء التصدير: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task PrintTable()
    {
        try
        {
            var (allItems, _) = await _unitOfWork.Categories.GetPagedAsync(1, int.MaxValue);
            var allList = allItems as IList<Category> ?? allItems.ToList();
            await ApplyBranchNamesAsync(allList);
            CardStyleReportDocumentBuilder.PrintWithPreview(new CardStyleReportPrintModel
            {
                Title = "قائمة التصنيفات",
                PillText = "تصنيفات المنتجات",
                FilterRows =
                [
                    ("تاريخ الطباعة", DateTime.Now.ToString("yyyy/MM/dd HH:mm")),
                    ("البحث", string.IsNullOrWhiteSpace(SearchText) ? "—" : SearchText.Trim())
                ],
                SummaryRows =
                [
                    ("عدد التصنيفات", allList.Count.ToString("N0"))
                ],
                LeftPillLabel = "عدد التصنيفات",
                LeftPillValue = allList.Count.ToString("N0"),
                RightPillLabel = "تاريخ الطباعة",
                RightPillValue = DateTime.Now.ToString("yyyy/MM/dd"),
                TableTitle = "تفاصيل التصنيفات",
                Columns = ["الاسم", "كاشير", "الفروع", "تاريخ الإنشاء"],
                ColumnWeights = [2.0, 0.9, 2.2, 1.1],
                Rows = allList.Select(c => new[]
                {
                    c.Name,
                    c.ShowInCashier ? "نعم" : "لا",
                    c.BranchesDisplay,
                    c.CreatedAt.ToString("yyyy/MM/dd")
                }).ToList()
            });
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"حدث خطأ أثناء الطباعة: {ex.Message}");
        }
    }

    partial void OnIsCardViewChanged(bool value) =>
        ListViewModeHelper.SaveIsCardView(_userPreferences, ListViewModeKeys.Categories, value);

    [RelayCommand]
    private async Task ToggleShowInCashier(Category? category)
    {
        if (category is null || !CanEdit) return;
        var newValue = !category.ShowInCashier;
        try
        {
            var entity = await _unitOfWork.Categories.GetByIdAsync(category.Id);
            if (entity is null) return;
            entity.ShowInCashier = newValue;
            entity.UpdatedAt = DateTime.UtcNow;
            entity.UpdatedBy = _currentUserService.Username ?? "System";
            _unitOfWork.Categories.Update(entity);
            await _unitOfWork.SaveChangesAsync();
            category.ShowInCashier = newValue;
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"تعذّر تحديث إظهار الكاشير: {ex.Message}");
        }
    }

    [RelayCommand]
    private void SelectPosColor(string? key)
    {
        SelectedPosColorKey = ProductPosColorKeys.Normalize(key);
        SyncPosColorSwatchSelection();
        RefreshPosColorPreview();
    }

    partial void OnSelectedPosColorKeyChanged(string? value)
    {
        SyncPosColorSwatchSelection();
        RefreshPosColorPreview();
    }

    private void BuildPosColorSwatches()
    {
        PosColorSwatches.Clear();
        PosColorSwatches.Add(new PosColorSwatch
        {
            Key = string.Empty,
            DisplayName = "افتراضي",
            SwatchBrush = ProductPosColorHelper.ResolveDefaultBrushes().Background,
            IsDefault = true
        });
        foreach (var opt in ProductPosColorKeys.Options)
        {
            PosColorSwatches.Add(new PosColorSwatch
            {
                Key = opt.Key,
                DisplayName = opt.DisplayNameAr,
                SwatchBrush = ProductPosColorHelper.SwatchBrush(opt.Hex),
                IsDefault = false
            });
        }
        SyncPosColorSwatchSelection();
        RefreshPosColorPreview();
    }

    private void SyncPosColorSwatchSelection()
    {
        foreach (var swatch in PosColorSwatches)
            swatch.IsSelected = ProductPosColorKeys.Normalize(swatch.Key) == SelectedPosColorKey;
    }

    private void RefreshPosColorPreview()
    {
        var brushes = ProductPosColorHelper.ResolveCardBrushes(SelectedPosColorKey);
        PosColorPreviewBackground = brushes.Background;
        PosColorPreviewBorder = brushes.Border;
        PosColorPreviewAccent = brushes.Accent;
        PosColorPreviewLabel = SelectedPosColorKey is null
            ? "بدون لون مخصص (مظهر النظام)"
            : (ProductPosColorKeys.Find(SelectedPosColorKey)?.DisplayNameAr ?? SelectedPosColorKey);
    }
}
