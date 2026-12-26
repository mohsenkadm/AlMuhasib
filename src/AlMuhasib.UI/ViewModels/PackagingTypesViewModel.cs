using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Shared.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;

namespace AlMuhasib.UI.ViewModels;

public partial class PackagingTypesViewModel : ViewModelBase
{
    private readonly IPackagingTypeService _packagingTypeService;
    private readonly IExportService _exportService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUserPreferencesService _userPreferences;

    public ObservableCollection<PackagingType> PackagingTypes { get; } = [];

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _pageSize = 20;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _totalPages;
    [ObservableProperty] private string _paginationText = string.Empty;
    [ObservableProperty] private PackagingType? _selectedPackagingType;
    [ObservableProperty] private bool _isCardView;
    [ObservableProperty] private bool _isDialogOpen;
    [ObservableProperty] private bool _isEditMode;
    [ObservableProperty] private string _dialogTitle = string.Empty;
    [ObservableProperty] private string _editName = string.Empty;
    [ObservableProperty] private bool _editIsActive = true;
    [ObservableProperty] private bool _editIsDefault;
    [ObservableProperty] private string _dialogError = string.Empty;
    [ObservableProperty] private bool _isDeleteDialogOpen;
    [ObservableProperty] private PackagingType? _packagingTypeToDelete;

    private int? _editingId;
    private System.Timers.Timer? _debounceTimer;

    public PackagingTypesViewModel(
        IPackagingTypeService packagingTypeService,
        IExportService exportService,
        ICurrentUserService currentUserService,
        IUserPreferencesService userPreferences)
    {
        _packagingTypeService = packagingTypeService;
        _exportService = exportService;
        _currentUserService = currentUserService;
        _userPreferences = userPreferences;
        IsCardView = ListViewModeHelper.LoadIsCardView(_userPreferences, "PackagingTypes");
        PageTitle = "أنواع التعبئة";
    }

    public override async Task InitializeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            LoadPermissions(_currentUserService, "PackagingTypes");
            await _packagingTypeService.EnsureDefaultExistsAsync();
            await LoadAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadAsync()
    {
        var (items, totalCount) = await _packagingTypeService.GetPagedAsync(CurrentPage, PageSize, SearchText);
        TotalCount = totalCount;
        TotalPages = PaginationHelper.ComputeTotalPages(totalCount, PageSize);
        PaginationText = PaginationHelper.BuildPaginationText(totalCount, CurrentPage, PageSize);

        PackagingTypes.Clear();
        foreach (var item in items)
            PackagingTypes.Add(item);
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
    private void OpenAddDialog()
    {
        _editingId = null;
        IsEditMode = false;
        DialogTitle = "إضافة نوع تعبئة";
        EditName = string.Empty;
        EditIsActive = true;
        EditIsDefault = false;
        DialogError = string.Empty;
        IsDialogOpen = true;
    }

    [RelayCommand]
    private void OpenEditDialog(PackagingType item)
    {
        if (item is null) return;
        _editingId = item.Id;
        IsEditMode = true;
        DialogTitle = "تعديل نوع التعبئة";
        EditName = item.Name;
        EditIsActive = item.IsActive;
        EditIsDefault = item.IsDefault;
        DialogError = string.Empty;
        IsDialogOpen = true;
    }

    [RelayCommand]
    private async Task SavePackagingType()
    {
        if (string.IsNullOrWhiteSpace(EditName))
        {
            DialogError = "اسم نوع التعبئة مطلوب";
            return;
        }

        DialogError = string.Empty;
        try
        {
            if (IsEditMode && _editingId.HasValue)
            {
                await _packagingTypeService.UpdateAsync(new PackagingType
                {
                    Id = _editingId.Value,
                    Name = EditName.Trim(),
                    IsActive = EditIsActive,
                    IsDefault = EditIsDefault
                });
            }
            else
            {
                await _packagingTypeService.CreateAsync(new PackagingType
                {
                    Name = EditName.Trim(),
                    IsActive = EditIsActive,
                    IsDefault = EditIsDefault
                });
            }

            IsDialogOpen = false;
            await LoadAsync();
        }
        catch (Exception ex)
        {
            DialogError = $"حدث خطأ: {ex.Message}";
        }
    }

    [RelayCommand]
    private void CancelDialog() => IsDialogOpen = false;

    [RelayCommand]
    private void ConfirmDelete(PackagingType item)
    {
        if (item is null) return;
        PackagingTypeToDelete = item;
        IsDeleteDialogOpen = true;
    }

    [RelayCommand]
    private async Task ExecuteDelete()
    {
        if (PackagingTypeToDelete is null) return;
        try
        {
            await _packagingTypeService.DeleteAsync(PackagingTypeToDelete.Id);
            IsDeleteDialogOpen = false;
            PackagingTypeToDelete = null;
            await LoadAsync();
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
        PackagingTypeToDelete = null;
    }

    [RelayCommand]
    private async Task ExportToExcel()
    {
        try
        {
            var (allItems, _) = await _packagingTypeService.GetPagedAsync(1, int.MaxValue);
            var exportData = allItems.Select(t => new
            {
                الاسم = t.Name,
                افتراضي = t.IsDefault ? "نعم" : "لا",
                نشط = t.IsActive ? "نعم" : "لا",
                تاريخ_الإنشاء = t.CreatedAt.ToString("yyyy/MM/dd")
            });

            var dialog = new SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"انواع_التعبئة_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx",
                DefaultExt = ".xlsx"
            };

            if (dialog.ShowDialog() == true)
            {
                await _exportService.ExportToExcelFileAsync(exportData, dialog.FileName, "أنواع التعبئة");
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
            var (allItems, _) = await _packagingTypeService.GetPagedAsync(1, int.MaxValue);
            var list = allItems.ToList();
            CardStyleReportDocumentBuilder.PrintWithPreview(new CardStyleReportPrintModel
            {
                Title = "قائمة أنواع التعبئة",
                PillText = "أنواع التعبئة",
                FilterRows =
                [
                    ("تاريخ الطباعة", DateTime.Now.ToString("yyyy/MM/dd HH:mm")),
                    ("البحث", string.IsNullOrWhiteSpace(SearchText) ? "—" : SearchText.Trim())
                ],
                SummaryRows =
                [
                    ("عدد الأنواع", list.Count.ToString("N0")),
                    ("النشطة", list.Count(t => t.IsActive).ToString("N0"))
                ],
                LeftPillLabel = "عدد الأنواع",
                LeftPillValue = list.Count.ToString("N0"),
                RightPillLabel = "نشطة",
                RightPillValue = list.Count(t => t.IsActive).ToString("N0"),
                TableTitle = "تفاصيل أنواع التعبئة",
                Columns = ["الاسم", "افتراضي", "نشط", "تاريخ الإنشاء"],
                ColumnWeights = [2.4, 1.0, 1.0, 1.3],
                Rows = list.Select(t => new[]
                {
                    t.Name,
                    t.IsDefault ? "نعم" : "لا",
                    t.IsActive ? "نعم" : "لا",
                    t.CreatedAt.ToString("yyyy/MM/dd")
                }).ToList()
            });
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"حدث خطأ أثناء الطباعة: {ex.Message}");
        }
    }

    partial void OnIsCardViewChanged(bool value) =>
        ListViewModeHelper.SaveIsCardView(_userPreferences, "PackagingTypes", value);
}
