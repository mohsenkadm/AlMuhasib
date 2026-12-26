using System.Collections.ObjectModel;
using System.Windows;
using AlMuhasib.Core.Documents;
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

public partial class SuppliersViewModel : ViewModelBase
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IExportService _exportService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUserPreferencesService _userPreferences;

    public ObservableCollection<Supplier> Suppliers { get; } = [];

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
    private Supplier? _selectedSupplier;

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
    private string _editPhone = string.Empty;

    [ObservableProperty]
    private string _editAddress = string.Empty;

    [ObservableProperty]
    private string _editNotes = string.Empty;

    [ObservableProperty]
    private string _dialogError = string.Empty;

    // Delete confirmation
    [ObservableProperty]
    private bool _isDeleteDialogOpen;

    [ObservableProperty]
    private Supplier? _supplierToDelete;

    private int? _editingSupplierId;
    private System.Timers.Timer? _debounceTimer;

    public SuppliersViewModel(
        IUnitOfWork unitOfWork,
        IExportService exportService,
        ICurrentUserService currentUserService,
        IUserPreferencesService userPreferences,
        ICustomFieldSettingsService customFieldSettings)
    {
        _unitOfWork = unitOfWork;
        _exportService = exportService;
        _currentUserService = currentUserService;
        _userPreferences = userPreferences;
        IsCardView = ListViewModeHelper.LoadIsCardView(_userPreferences, ListViewModeKeys.Suppliers);
        PageTitle = "الموردون";
        ConfigureCustomFields(customFieldSettings);
    }

    public override async Task InitializeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            LoadPermissions(_currentUserService, "Suppliers");
            await LoadCustomFieldDefinitionsAsync();
            await LoadSuppliersAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadSuppliersAsync()
    {
        var filter = string.IsNullOrWhiteSpace(SearchText)
            ? null
            : SearchText.Trim();

        System.Linq.Expressions.Expression<Func<Supplier, bool>>? searchPredicate = filter is null
            ? null
            : s => s.Name.Contains(filter)
                  || (s.Phone != null && s.Phone.Contains(filter))
                  || s.Id.ToString().StartsWith(filter);

        if (MasterDataColumnFilterHelper.HasActiveColumnFilters(ColumnFilters))
        {
            var (allItems, _) = await _unitOfWork.Suppliers.GetPagedAsync(
                1, int.MaxValue, searchPredicate, q => q.OrderByDescending(s => s.CreatedAt));

            var filtered = ColumnFilterEngine.Apply(allItems, ColumnFilters).ToList();
            MasterDataColumnFilterHelper.ApplyClientPagination(
                filtered, Suppliers, CurrentPage, PageSize,
                out var filteredTotal, out var filteredPages, out var filteredText);
            TotalCount = filteredTotal;
            TotalPages = filteredPages;
            PaginationText = filteredText;
            return;
        }

        var (items, totalCount) = await _unitOfWork.Suppliers.GetPagedAsync(
            CurrentPage, PageSize, searchPredicate, q => q.OrderByDescending(s => s.CreatedAt));

        TotalCount = totalCount;
        TotalPages = PaginationHelper.ComputeTotalPages(totalCount, PageSize);
        PaginationText = PaginationHelper.BuildPaginationText(totalCount, CurrentPage, PageSize);

        Suppliers.Clear();
        foreach (var s in items)
            Suppliers.Add(s);
    }

    protected override void OnColumnFiltersChanged()
    {
        CurrentPage = 1;
        _ = LoadSuppliersAsync();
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
                await LoadSuppliersAsync();
            });
        };
        _debounceTimer.AutoReset = false;
        _debounceTimer.Start();
    }

    [RelayCommand]
    private async Task FirstPage() { CurrentPage = 1; await LoadSuppliersAsync(); }

    [RelayCommand]
    private async Task PreviousPage() { if (CurrentPage > 1) { CurrentPage--; await LoadSuppliersAsync(); } }

    [RelayCommand]
    private async Task NextPage() { if (CurrentPage < TotalPages) { CurrentPage++; await LoadSuppliersAsync(); } }

    [RelayCommand]
    private async Task LastPage() { CurrentPage = TotalPages; await LoadSuppliersAsync(); }

    [RelayCommand]
    private async Task GoToPage(int page)
    {
        var total = Math.Max(1, TotalPages);
        page = Math.Clamp(page, 1, total);
        if (page == CurrentPage)
            return;

        CurrentPage = page;
        await LoadSuppliersAsync();
    }

    [RelayCommand]
    private async Task Refresh()
    {
        CurrentPage = 1;
        SearchText = string.Empty;
        await LoadSuppliersAsync();
    }

    [RelayCommand]
    private async Task OpenAddDialog()
    {
        _editingSupplierId = null;
        IsEditMode = false;
        DialogTitle = "إضافة مورد جديد";
        EditName = string.Empty;
        EditPhone = string.Empty;
        EditAddress = string.Empty;
        EditNotes = string.Empty;
        DialogError = string.Empty;
        await ResetCustomFieldEditorsAsync(null);
        IsDialogOpen = true;
    }

    [RelayCommand]
    private async Task OpenEditDialog(Supplier supplier)
    {
        if (supplier is null) return;
        _editingSupplierId = supplier.Id;
        IsEditMode = true;
        DialogTitle = "تعديل بيانات المورد";
        EditName = supplier.Name;
        EditPhone = supplier.Phone ?? string.Empty;
        EditAddress = supplier.Address ?? string.Empty;
        EditNotes = supplier.Notes ?? string.Empty;
        DialogError = string.Empty;
        await ResetCustomFieldEditorsAsync(supplier.CustomFieldsJson);
        IsDialogOpen = true;
    }

    [RelayCommand]
    private async Task SaveSupplier()
    {
        if (string.IsNullOrWhiteSpace(EditName))
        {
            DialogError = "اسم المورد مطلوب";
            return;
        }

        DialogError = string.Empty;

        try
        {
            if (IsEditMode && _editingSupplierId.HasValue)
            {
                var supplier = await _unitOfWork.Suppliers.GetByIdAsync(_editingSupplierId.Value);
                if (supplier is null) return;

                supplier.Name = EditName.Trim();
                supplier.Phone = string.IsNullOrWhiteSpace(EditPhone) ? null : EditPhone.Trim();
                supplier.Address = string.IsNullOrWhiteSpace(EditAddress) ? null : EditAddress.Trim();
                supplier.Notes = string.IsNullOrWhiteSpace(EditNotes) ? null : EditNotes.Trim();
                supplier.CustomFieldsJson = SerializeCustomFieldsFromEditors();
                supplier.UpdatedAt = DateTime.UtcNow;
                supplier.UpdatedBy = _currentUserService.Username;

                // Update يحفظ بشكل متزامن — خارج خيط الواجهة لتفادي التجمد
                await Task.Run(() => _unitOfWork.Suppliers.Update(supplier));
                await _unitOfWork.SaveChangesAsync();
            }
            else
            {
                var name = EditName.Trim();
                var phone = string.IsNullOrWhiteSpace(EditPhone) ? null : EditPhone.Trim();
                var address = string.IsNullOrWhiteSpace(EditAddress) ? null : EditAddress.Trim();
                var notes = string.IsNullOrWhiteSpace(EditNotes) ? null : EditNotes.Trim();
                var customFields = SerializeCustomFieldsFromEditors();

                Supplier? softDeleted = null;
                if (!await _unitOfWork.Suppliers.AnyAsync(s => s.Name == name))
                {
                    softDeleted = await _unitOfWork.Suppliers.FindSoftDeletedFirstAsync(s => s.Name == name);
                }

                if (softDeleted is not null)
                {
                    softDeleted.RestoreFromSoftDelete(_currentUserService.Username);
                    softDeleted.Name = name;
                    softDeleted.Phone = phone;
                    softDeleted.Address = address;
                    softDeleted.Notes = notes;
                    softDeleted.CustomFieldsJson = customFields;
                    // Update يحفظ بشكل متزامن — خارج خيط الواجهة لتفادي التجمد
                    await Task.Run(() => _unitOfWork.Suppliers.Update(softDeleted));
                    await _unitOfWork.SaveChangesAsync();
                }
                else
                {
                    var supplier = new Supplier
                    {
                        Name = name,
                        Phone = phone,
                        Address = address,
                        Notes = notes,
                        CustomFieldsJson = customFields,
                        CreatedBy = _currentUserService.Username
                    };

                    await _unitOfWork.Suppliers.AddAsync(supplier);
                    await _unitOfWork.SaveChangesAsync();
                }
            }

            IsDialogOpen = false;
            await LoadSuppliersAsync();
        }
        catch (Exception ex)
        {
            DialogError = $"حدث خطأ: {ex.Message}";
        }
    }

    [RelayCommand]
    private void CancelDialog() => IsDialogOpen = false;

    [RelayCommand]
    private void ConfirmDelete(Supplier supplier)
    {
        if (supplier is null) return;
        SupplierToDelete = supplier;
        IsDeleteDialogOpen = true;
    }

    [RelayCommand]
    private async Task ExecuteDelete()
    {
        if (SupplierToDelete is null) return;
        try
        {
            // SoftDelete يحفظ بشكل متزامن — خارج خيط الواجهة لتفادي التجمد
            var toDelete = SupplierToDelete;
            await Task.Run(() => _unitOfWork.Suppliers.SoftDelete(toDelete, _currentUserService.Username));
            await _unitOfWork.SaveChangesAsync();
            IsDeleteDialogOpen = false;
            SupplierToDelete = null;
            await LoadSuppliersAsync();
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
        SupplierToDelete = null;
    }

    [RelayCommand]
    private async Task ExportToExcel()
    {
        try
        {
            var (allItems, _) = await _unitOfWork.Suppliers.GetPagedAsync(1, int.MaxValue);
            var exportData = allItems.Select(s => new
            {
                الاسم = s.Name,
                الهاتف = s.Phone ?? "",
                العنوان = s.Address ?? "",
                ملاحظات = s.Notes ?? "",
                تاريخ_الإنشاء = s.CreatedAt.ToString("yyyy/MM/dd")
            });

            var dialog = new SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"الموردون_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx",
                DefaultExt = ".xlsx"
            };

            if (dialog.ShowDialog() == true)
            {
                await _exportService.ExportToExcelFileAsync(exportData, dialog.FileName, "الموردون");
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
            var (allItems, _) = await _unitOfWork.Suppliers.GetPagedAsync(1, int.MaxValue);
            var list = allItems.ToList();
            CardStyleReportDocumentBuilder.PrintWithPreview(new CardStyleReportPrintModel
            {
                Title = "قائمة الموردين",
                PillText = "دليل الموردين",
                FilterRows =
                [
                    ("تاريخ الطباعة", DateTime.Now.ToString("yyyy/MM/dd HH:mm")),
                    ("البحث", string.IsNullOrWhiteSpace(SearchText) ? "—" : SearchText.Trim())
                ],
                SummaryRows =
                [
                    ("عدد الموردين", list.Count.ToString("N0"))
                ],
                LeftPillLabel = "عدد الموردين",
                LeftPillValue = list.Count.ToString("N0"),
                RightPillLabel = "تاريخ الطباعة",
                RightPillValue = DateTime.Now.ToString("yyyy/MM/dd"),
                TableTitle = "تفاصيل الموردين",
                Columns = ["الاسم", "الهاتف", "العنوان", "ملاحظات", "تاريخ الإنشاء"],
                ColumnWeights = [2.2, 1.4, 2.0, 2.0, 1.2],
                Rows = list.Select(s => new[]
                {
                    s.Name,
                    s.Phone ?? "",
                    s.Address ?? "",
                    s.Notes ?? "",
                    s.CreatedAt.ToString("yyyy/MM/dd")
                }).ToList()
            });
        }
        catch (Exception ex)
        {
            BeautifulMessageDialog.ShowError($"حدث خطأ أثناء الطباعة: {ex.Message}");
        }
    }

    partial void OnIsCardViewChanged(bool value) =>
        ListViewModeHelper.SaveIsCardView(_userPreferences, ListViewModeKeys.Suppliers, value);

    [RelayCommand]
    private void OpenDocumentArchive(Supplier? supplier)
    {
        if (supplier is null)
            return;

        DocumentArchiveLauncher.Show(new DocumentArchiveQuery
        {
            SupplierId = supplier.Id,
            OwnerScreen = "Suppliers"
        }, $"مستندات {supplier.Name}");
    }
}
