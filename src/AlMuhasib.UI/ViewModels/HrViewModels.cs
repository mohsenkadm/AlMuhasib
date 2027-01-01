using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.Hr;
using AlMuhasib.UI.Charts;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;
using ClosedXML.Excel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using Microsoft.Win32;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlMuhasib.UI.ViewModels;

internal static class HrPaging
{
    public const int DefaultPageSize = 20;

    public static void Apply<T>(
        IEnumerable<T> source,
        ObservableCollection<T> display,
        ref int currentPage,
        int pageSize,
        out int totalCount,
        out int totalPages,
        out string paginationText)
    {
        var list = source as IList<T> ?? source.ToList();
        PaginationHelper.ApplyPage(list, display, currentPage, pageSize, out totalCount, out totalPages, out paginationText);
        currentPage = Math.Clamp(currentPage, 1, totalPages);
        if (display.Count == 0 && totalCount > 0)
        {
            PaginationHelper.ApplyPage(list, display, currentPage, pageSize, out totalCount, out totalPages, out paginationText);
        }
    }
}

public sealed class HrLabeledOption<T>
{
    public T? Value { get; init; }
    public string Label { get; init; } = string.Empty;
    public override string ToString() => Label;
}

public sealed class HrLeaveListRow
{
    public HrLeave Source { get; init; } = null!;
    public int Id => Source.Id;
    public string EmployeeName => Source.Employee?.Name ?? string.Empty;
    public DateTime FromDate => Source.FromDate;
    public DateTime ToDate => Source.ToDate;
    public int Days => Math.Max(1, (Source.ToDate.Date - Source.FromDate.Date).Days + 1);
    public string TypeLabel => HrPayrollCalculator.LeaveTypeLabel(Source.Type);
    public string StatusLabel => HrPayrollCalculator.LeaveStatusLabel(Source.Status);
    public HrLeaveStatus Status => Source.Status;
    public bool CanDecide => Source.Status == HrLeaveStatus.Pending;
    public string? Reason => Source.Reason;
}

public sealed class HrAdjustmentListRow
{
    public HrAdjustment Source { get; init; } = null!;
    public int Id => Source.Id;
    public string EmployeeName => Source.Employee?.Name ?? string.Empty;
    public string TypeLabel => HrPayrollCalculator.AdjustmentTypeLabel(Source.Type);
    public decimal? Amount => Source.Amount;
    public decimal? Hours => Source.Hours;
    public string? Notes => Source.Notes;
}

public sealed class HrAdvanceSelectRow : ObservableObject
{
    private bool _isSelected;
    public HrAdvanceOverviewRow Source { get; init; } = null!;
    public int EmployeeId => Source.EmployeeId;
    public string EmployeeName => Source.EmployeeName;
    public AccountingCurrency Currency => Source.Currency;
    public decimal AdvanceBalance => Source.AdvanceBalance;
    public decimal? MonthlyInstallment => Source.MonthlyInstallment;
    public bool ScheduleActive => Source.ScheduleActive;
    public int RemainingInstallments => Source.RemainingInstallments;
    public DateTime? ExpectedEndDate => Source.ExpectedEndDate;
    public int? StartYear => Source.StartYear;
    public int? StartMonth => Source.StartMonth;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class HrPayrollSelectRow : ObservableObject
{
    private bool _isSelected;
    public HrPayrollLineDto Line { get; init; } = null!;
    public int Id => Line.Id;
    public string EmployeeName => Line.EmployeeName;
    public decimal BaseSalary => Line.BaseSalary;
    public decimal OvertimeAmount => Line.OvertimeAmount;
    public decimal BonusAmount => Line.BonusAmount;
    public decimal LateDeduction => Line.LateDeduction;
    public decimal AbsenceDeduction => Line.AbsenceDeduction;
    public decimal UnpaidLeaveDeduction => Line.UnpaidLeaveDeduction;
    public decimal ManualDeduction => Line.ManualDeduction;
    public decimal AdvanceInstallment => Line.AdvanceInstallment;
    public decimal AdvanceSettled => Line.AdvanceSettled;
    public decimal NetSalary => Line.NetSalary;
    public decimal PaidAmount => Line.PaidAmount;
    public decimal Remaining => Line.Remaining;
    public string StatusLabel => Line.StatusLabel;
    public HrPayrollLineStatus Status => Line.Status;
    public string DeductionSummary => Line.DeductionSummary;
    public bool CanSelect => Line.Status != HrPayrollLineStatus.Paid;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!CanSelect)
                value = false;
            SetProperty(ref _isSelected, value);
        }
    }
}

public sealed class HrEmployeePickRow : ObservableObject
{
    private bool _isSelected;
    public Employee Employee { get; init; } = null!;
    public string Name => Employee.Name;
    public string ShiftName => Employee.HrShift?.Name ?? "بدون شيفت";
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public partial class HrLeavesViewModel : ViewModelBase
{
    private readonly IHrService _hr;
    private readonly ICurrentUserService _user;
    private readonly IToastNotificationService _toast;
    private readonly IExportService _export;
    private List<HrLeaveListRow> _allLeaves = [];

    public ObservableCollection<HrLeaveListRow> Leaves { get; } = [];
    public ObservableCollection<Employee> Employees { get; } = [];
    public ObservableCollection<HrLabeledOption<HrLeaveStatus?>> StatusFilters { get; } =
    [
        new() { Value = null, Label = "الكل" },
        new() { Value = HrLeaveStatus.Pending, Label = "معلّقة" },
        new() { Value = HrLeaveStatus.Approved, Label = "مقبولة" },
        new() { Value = HrLeaveStatus.Rejected, Label = "مرفوضة" }
    ];
    public ObservableCollection<HrLabeledOption<HrLeaveType>> LeaveTypes { get; } =
    [
        new() { Value = HrLeaveType.Paid, Label = "مدفوعة" },
        new() { Value = HrLeaveType.Unpaid, Label = "بدون راتب" },
        new() { Value = HrLeaveType.Sick, Label = "مرضية" }
    ];

    [ObservableProperty] private Employee? _filterEmployee;
    [ObservableProperty] private int _filterYear = DateTime.Today.Year;
    [ObservableProperty] private int _filterMonth = DateTime.Today.Month;
    [ObservableProperty] private HrLabeledOption<HrLeaveStatus?>? _filterStatus;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private Employee? _editEmployee;
    [ObservableProperty] private DateTime _fromDate = DateTime.Today;
    [ObservableProperty] private DateTime _toDate = DateTime.Today;
    [ObservableProperty] private HrLabeledOption<HrLeaveType>? _leaveType;
    [ObservableProperty] private string _reason = string.Empty;
    [ObservableProperty] private HrLeaveListRow? _selectedLeave;
    [ObservableProperty] private int? _editingLeaveId;
    [ObservableProperty] private string _yearLeaveSummary = string.Empty;
    [ObservableProperty] private int _kpiPending;
    [ObservableProperty] private int _kpiApproved;
    [ObservableProperty] private int _kpiRejected;
    [ObservableProperty] private int _kpiLeaveDays;
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _pageSize = HrPaging.DefaultPageSize;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _totalPages = 1;
    [ObservableProperty] private string _paginationText = string.Empty;

    public HrLeavesViewModel(IHrService hr, ICurrentUserService user, IToastNotificationService toast, IExportService export)
    {
        _hr = hr; _user = user; _toast = toast; _export = export;
        PageTitle = "الإجازات";
        FilterStatus = StatusFilters[0];
        LeaveType = LeaveTypes[0];
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_user, ScreenPermissionRegistry.HrLeaves);
        Employees.Clear();
        foreach (var e in await _hr.GetEmployeesForHrAsync()) Employees.Add(e);
        await ReloadAsync();
    }

    partial void OnSearchTextChanged(string value) { CurrentPage = 1; ApplyPage(); }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        var rows = await _hr.GetLeavesAsync(FilterEmployee?.Id, FilterYear, FilterMonth, FilterStatus?.Value);
        _allLeaves = rows.Select(l => new HrLeaveListRow { Source = l }).ToList();
        KpiPending = _allLeaves.Count(l => l.Source.Status == HrLeaveStatus.Pending);
        KpiApproved = _allLeaves.Count(l => l.Source.Status == HrLeaveStatus.Approved);
        KpiRejected = _allLeaves.Count(l => l.Source.Status == HrLeaveStatus.Rejected);
        KpiLeaveDays = _allLeaves.Where(l => l.Source.Status == HrLeaveStatus.Approved).Sum(l => l.Days);
        CurrentPage = 1;
        ApplyPage();
    }

    private void ApplyPage()
    {
        IEnumerable<HrLeaveListRow> query = _allLeaves;
        if (!string.IsNullOrWhiteSpace(SearchText))
            query = query.Where(l => l.EmployeeName.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase)
                                     || (l.Reason?.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase) ?? false));
        var page = CurrentPage;
        HrPaging.Apply(query, Leaves, ref page, PageSize, out var total, out var pages, out var text);
        CurrentPage = page;
        TotalCount = total;
        TotalPages = pages;
        PaginationText = text;
    }

    [RelayCommand] private void FirstPage() { CurrentPage = 1; ApplyPage(); }
    [RelayCommand] private void PreviousPage() { if (CurrentPage > 1) { CurrentPage--; ApplyPage(); } }
    [RelayCommand] private void NextPage() { if (CurrentPage < TotalPages) { CurrentPage++; ApplyPage(); } }
    [RelayCommand] private void LastPage() { CurrentPage = TotalPages; ApplyPage(); }
    [RelayCommand]
    private void GoToPage(int page)
    {
        CurrentPage = Math.Clamp(page, 1, Math.Max(1, TotalPages));
        ApplyPage();
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (EditEmployee is null) { _toast.ShowWarning("اختر موظفاً"); return; }
        try
        {
            await _hr.SaveLeaveAsync(new HrLeave
            {
                Id = EditingLeaveId ?? 0,
                EmployeeId = EditEmployee.Id,
                FromDate = FromDate.Date,
                ToDate = ToDate.Date,
                Type = LeaveType?.Value ?? HrLeaveType.Paid,
                Reason = Reason
            });
            EditingLeaveId = null;
            _toast.ShowSuccess("تم حفظ طلب الإجازة");
            await ReloadAsync();
        }
        catch (Exception ex) { _toast.ShowError(ex.Message); }
    }

    partial void OnEditEmployeeChanged(Employee? value) => _ = RefreshYearSummaryAsync();

    private async Task RefreshYearSummaryAsync()
    {
        if (EditEmployee is null) { YearLeaveSummary = string.Empty; return; }
        var summary = await _hr.GetEmployeeYearLeaveSummaryAsync(EditEmployee.Id, FilterYear);
        YearLeaveSummary = $"إجازات {FilterYear}: مدفوعة {summary.PaidDays} — بدون راتب {summary.UnpaidDays} — مرضية {summary.SickDays}";
    }

    [RelayCommand]
    private void EditLeave(HrLeaveListRow? row)
    {
        var target = row ?? SelectedLeave;
        if (target is null) return;
        EditingLeaveId = target.Id;
        EditEmployee = Employees.FirstOrDefault(e => e.Id == target.Source.EmployeeId);
        FromDate = target.FromDate;
        ToDate = target.ToDate;
        LeaveType = LeaveTypes.FirstOrDefault(t => t.Value == target.Source.Type) ?? LeaveTypes[0];
        Reason = target.Reason ?? string.Empty;
    }

    [RelayCommand]
    private async Task CancelLeaveAsync(HrLeaveListRow? row)
    {
        var target = row ?? SelectedLeave;
        if (target is null) return;
        if (!BeautifulMessageDialog.ShowConfirm("إلغاء طلب الإجازة المحدد؟", "تأكيد الإلغاء")) return;
        try
        {
            await _hr.DecideLeaveAsync(target.Id, false);
            await ReloadAsync();
        }
        catch (Exception ex) { _toast.ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task DeleteLeaveAsync(HrLeaveListRow? row)
    {
        var target = row ?? SelectedLeave;
        if (target is null) return;
        if (!BeautifulMessageDialog.ShowConfirm("حذف طلب الإجازة نهائياً؟", "تأكيد الحذف")) return;
        try
        {
            await _hr.DeleteLeaveAsync(target.Id);
            _toast.ShowSuccess("تم حذف الإجازة");
            await ReloadAsync();
        }
        catch (Exception ex) { _toast.ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task ApproveAsync(HrLeaveListRow? row)
    {
        var target = row ?? SelectedLeave;
        if (target is null || !target.CanDecide) return;
        try
        {
            await _hr.DecideLeaveAsync(target.Id, true);
            _toast.ShowSuccess("تمت الموافقة على الإجازة");
            await ReloadAsync();
        }
        catch (Exception ex) { _toast.ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task RejectAsync(HrLeaveListRow? row)
    {
        var target = row ?? SelectedLeave;
        if (target is null || !target.CanDecide) return;
        try
        {
            await _hr.DecideLeaveAsync(target.Id, false);
            _toast.ShowSuccess("تم رفض الإجازة");
            await ReloadAsync();
        }
        catch (Exception ex) { _toast.ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (!CanExport) return;
        var dlg = new SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "الإجازات.xlsx" };
        if (dlg.ShowDialog() != true) return;
        _export.ExportToExcel(dlg.FileName, "الإجازات",
            ["الموظف", "من", "إلى", "الأيام", "النوع", "الحالة", "السبب"],
            _allLeaves.Select(l => new object[] { l.EmployeeName, l.FromDate.ToString("yyyy/MM/dd"), l.ToDate.ToString("yyyy/MM/dd"), l.Days, l.TypeLabel, l.StatusLabel, l.Reason ?? "" }).ToList());
        await Task.CompletedTask;
    }

    [RelayCommand]
    private void Print()
    {
        if (!CanPrint) return;
        _export.PrintTable("الإجازات",
            ["الموظف", "من", "إلى", "النوع", "الحالة", "السبب"],
            _allLeaves.Select(l => new object[] { l.EmployeeName, l.FromDate.ToString("yyyy/MM/dd"), l.ToDate.ToString("yyyy/MM/dd"), l.TypeLabel, l.StatusLabel, l.Reason ?? "" }).ToList());
    }
}

public partial class HrAdjustmentsViewModel : ViewModelBase
{
    private readonly IHrService _hr;
    private readonly ICurrentUserService _user;
    private readonly IToastNotificationService _toast;
    private readonly IExportService _export;
    private List<HrAdjustmentListRow> _allItems = [];

    public ObservableCollection<HrAdjustmentListRow> Items { get; } = [];
    public ObservableCollection<Employee> Employees { get; } = [];
    public ObservableCollection<HrLabeledOption<HrAdjustmentType>> Types { get; } =
    [
        new() { Value = HrAdjustmentType.Bonus, Label = "مكافأة" },
        new() { Value = HrAdjustmentType.Deduction, Label = "خصم" },
        new() { Value = HrAdjustmentType.ManualOvertimeHours, Label = "إضافي ساعات" },
        new() { Value = HrAdjustmentType.ManualOvertimeAmount, Label = "إضافي مبلغ" }
    ];

    [ObservableProperty] private int _year = DateTime.Today.Year;
    [ObservableProperty] private int _month = DateTime.Today.Month;
    [ObservableProperty] private Employee? _filterEmployee;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private Employee? _editEmployee;
    [ObservableProperty] private HrLabeledOption<HrAdjustmentType>? _type;
    [ObservableProperty] private string _amount = string.Empty;
    [ObservableProperty] private string _hours = string.Empty;
    [ObservableProperty] private string _notes = string.Empty;
    [ObservableProperty] private int? _editingId;
    [ObservableProperty] private bool _bulkMode;
    public ObservableCollection<HrEmployeePickRow> BulkEmployees { get; } = [];
    [ObservableProperty] private string _kpiBonus = "0";
    [ObservableProperty] private string _kpiDeduction = "0";
    [ObservableProperty] private string _kpiOvertimeHours = "0";
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _pageSize = HrPaging.DefaultPageSize;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _totalPages = 1;
    [ObservableProperty] private string _paginationText = string.Empty;

    public HrAdjustmentsViewModel(IHrService hr, ICurrentUserService user, IToastNotificationService toast, IExportService export)
    {
        _hr = hr; _user = user; _toast = toast; _export = export;
        PageTitle = "المكافآت والخصومات والإضافي";
        Type = Types[0];
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_user, ScreenPermissionRegistry.HrAdjustments);
        foreach (var e in await _hr.GetEmployeesForHrAsync())
        {
            Employees.Add(e);
            BulkEmployees.Add(new HrEmployeePickRow { Employee = e });
        }
        await ReloadAsync();
    }

    partial void OnSearchTextChanged(string value) { CurrentPage = 1; ApplyPage(); }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        var rows = await _hr.GetAdjustmentsAsync(Year, Month, FilterEmployee?.Id);
        _allItems = rows.Select(i => new HrAdjustmentListRow { Source = i }).ToList();
        KpiBonus = _allItems.Where(i => i.Source.Type == HrAdjustmentType.Bonus).Sum(i => i.Amount ?? 0).ToString("N0");
        KpiDeduction = _allItems.Where(i => i.Source.Type == HrAdjustmentType.Deduction).Sum(i => i.Amount ?? 0).ToString("N0");
        KpiOvertimeHours = _allItems.Where(i => i.Source.Type == HrAdjustmentType.ManualOvertimeHours).Sum(i => i.Hours ?? 0).ToString("N1");
        CurrentPage = 1;
        ApplyPage();
    }

    private void ApplyPage()
    {
        IEnumerable<HrAdjustmentListRow> query = _allItems;
        if (!string.IsNullOrWhiteSpace(SearchText))
            query = query.Where(i => i.EmployeeName.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase)
                                     || (i.Notes?.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase) ?? false));
        var page = CurrentPage;
        HrPaging.Apply(query, Items, ref page, PageSize, out var total, out var pages, out var text);
        CurrentPage = page;
        TotalCount = total;
        TotalPages = pages;
        PaginationText = text;
    }

    [RelayCommand] private void FirstPage() { CurrentPage = 1; ApplyPage(); }
    [RelayCommand] private void PreviousPage() { if (CurrentPage > 1) { CurrentPage--; ApplyPage(); } }
    [RelayCommand] private void NextPage() { if (CurrentPage < TotalPages) { CurrentPage++; ApplyPage(); } }
    [RelayCommand] private void LastPage() { CurrentPage = TotalPages; ApplyPage(); }
    [RelayCommand]
    private void GoToPage(int page)
    {
        CurrentPage = Math.Clamp(page, 1, Math.Max(1, TotalPages));
        ApplyPage();
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        decimal.TryParse(Amount, out var amount);
        decimal.TryParse(Hours, out var hours);
        try
        {
            if (BulkMode)
            {
                var ids = BulkEmployees.Where(e => e.IsSelected).Select(e => e.Employee.Id).ToList();
                if (ids.Count == 0) { _toast.ShowWarning("حدد موظفاً واحداً على الأقل"); return; }
                foreach (var id in ids)
                {
                    await _hr.SaveAdjustmentAsync(new HrAdjustment
                    {
                        EmployeeId = id,
                        Year = Year,
                        Month = Month,
                        Type = Type?.Value ?? HrAdjustmentType.Bonus,
                        Amount = amount == 0 ? null : amount,
                        Hours = hours == 0 ? null : hours,
                        Notes = Notes
                    });
                }
                _toast.ShowSuccess($"تم تطبيق الحركة على {ids.Count} موظف");
            }
            else
            {
                if (EditEmployee is null) { _toast.ShowWarning("اختر موظفاً"); return; }
                await _hr.SaveAdjustmentAsync(new HrAdjustment
                {
                    Id = EditingId ?? 0,
                    EmployeeId = EditEmployee.Id,
                    Year = Year,
                    Month = Month,
                    Type = Type?.Value ?? HrAdjustmentType.Bonus,
                    Amount = amount == 0 ? null : amount,
                    Hours = hours == 0 ? null : hours,
                    Notes = Notes
                });
                _toast.ShowSuccess("تم الحفظ");
            }

            EditingId = null;
            await ReloadAsync();
        }
        catch (Exception ex) { _toast.ShowError(ex.Message); }
    }

    [RelayCommand]
    private void EditItem(HrAdjustmentListRow? row)
    {
        if (row is null) return;
        EditingId = row.Id;
        EditEmployee = Employees.FirstOrDefault(e => e.Id == row.Source.EmployeeId);
        Type = Types.FirstOrDefault(t => t.Value == row.Source.Type) ?? Types[0];
        Amount = row.Amount?.ToString("0.##") ?? string.Empty;
        Hours = row.Hours?.ToString("0.##") ?? string.Empty;
        Notes = row.Notes ?? string.Empty;
        BulkMode = false;
    }

    [RelayCommand]
    private async Task DeleteAsync(HrAdjustmentListRow? row)
    {
        if (row is null || !CanDelete) return;
        if (!BeautifulMessageDialog.ShowConfirm("حذف هذه الحركة؟", "تأكيد الحذف")) return;
        await _hr.DeleteAdjustmentAsync(row.Id);
        _toast.ShowSuccess("تم حذف الحركة");
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (!CanExport) return;
        var dlg = new SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "تعديلات-الرواتب.xlsx" };
        if (dlg.ShowDialog() != true) return;
        _export.ExportToExcel(dlg.FileName, "التعديلات",
            ["الموظف", "النوع", "المبلغ", "الساعات", "السبب"],
            _allItems.Select(i => new object[] { i.EmployeeName, i.TypeLabel, i.Amount ?? 0, i.Hours ?? 0, i.Notes ?? "" }).ToList());
        await Task.CompletedTask;
    }

    [RelayCommand]
    private void Print()
    {
        if (!CanPrint) return;
        _export.PrintTable("المكافآت والخصومات",
            ["الموظف", "النوع", "المبلغ", "الساعات", "السبب"],
            _allItems.Select(i => new object[] { i.EmployeeName, i.TypeLabel, i.Amount ?? 0, i.Hours ?? 0, i.Notes ?? "" }).ToList());
    }
}

public partial class HrAdvanceSchedulesViewModel : ViewModelBase
{
    private readonly IHrService _hr;
    private readonly ICurrentUserService _user;
    private readonly IToastNotificationService _toast;
    private readonly IExportService _export;
    private List<HrAdvanceOverviewRow> _allRows = [];

    public ObservableCollection<HrAdvanceSelectRow> Rows { get; } = [];
    public ObservableCollection<Voucher> Vouchers { get; } = [];
    [ObservableProperty] private HrAdvanceSelectRow? _selected;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _installment = string.Empty;
    [ObservableProperty] private int _monthsCount = 1;
    private List<HrAdvanceSelectRow> _allSelectRows = [];
    [ObservableProperty] private int _startYear = DateTime.Today.Year;
    [ObservableProperty] private int _startMonth = DateTime.Today.Month;
    [ObservableProperty] private int _kpiEmployeesWithBalance;
    [ObservableProperty] private string _kpiRemaining = "0";
    [ObservableProperty] private int _kpiActivePlans;
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _pageSize = HrPaging.DefaultPageSize;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _totalPages = 1;
    [ObservableProperty] private string _paginationText = string.Empty;

    public HrAdvanceSchedulesViewModel(IHrService hr, ICurrentUserService user, IToastNotificationService toast, IExportService export)
    {
        _hr = hr; _user = user; _toast = toast; _export = export;
        PageTitle = "جدولة السلف والقروض";
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_user, ScreenPermissionRegistry.HrAdvanceSchedules);
        await ReloadAsync();
    }

    partial void OnSearchTextChanged(string value) { CurrentPage = 1; ApplyPage(); }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        _allRows = (await _hr.GetAdvanceOverviewAsync()).ToList();
        _allSelectRows = _allRows.Select(r => new HrAdvanceSelectRow { Source = r }).ToList();
        KpiEmployeesWithBalance = _allRows.Count(r => r.AdvanceBalance > 0);
        KpiRemaining = _allRows.Sum(r => r.AdvanceBalance).ToString("N0");
        KpiActivePlans = _allRows.Count(r => r.ScheduleActive);
        ApplyPage();
    }

    private void ApplyPage()
    {
        IEnumerable<HrAdvanceSelectRow> query = _allSelectRows;
        if (!string.IsNullOrWhiteSpace(SearchText))
            query = query.Where(r => r.EmployeeName.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase));
        var page = CurrentPage;
        HrPaging.Apply(query, Rows, ref page, PageSize, out var total, out var pages, out var text);
        CurrentPage = page;
        TotalCount = total;
        TotalPages = pages;
        PaginationText = text;
    }

    [RelayCommand] private void FirstPage() { CurrentPage = 1; ApplyPage(); }
    [RelayCommand] private void PreviousPage() { if (CurrentPage > 1) { CurrentPage--; ApplyPage(); } }
    [RelayCommand] private void NextPage() { if (CurrentPage < TotalPages) { CurrentPage++; ApplyPage(); } }
    [RelayCommand] private void LastPage() { CurrentPage = TotalPages; ApplyPage(); }
    [RelayCommand]
    private void GoToPage(int page)
    {
        CurrentPage = Math.Clamp(page, 1, Math.Max(1, TotalPages));
        ApplyPage();
    }

    partial void OnSelectedChanged(HrAdvanceSelectRow? value) => _ = LoadVouchersAsync();
    partial void OnMonthsCountChanged(int value) => CalculateInstallment();

    [RelayCommand]
    private void CalculateInstallment()
    {
        if (Selected is null || MonthsCount <= 0) return;
        var amount = Math.Round(Selected.AdvanceBalance / MonthsCount, 2);
        Installment = amount.ToString("0.##");
    }

    private async Task LoadVouchersAsync()
    {
        Vouchers.Clear();
        if (Selected is null) return;
        foreach (var v in await _hr.GetEmployeeAdvanceVouchersAsync(Selected.EmployeeId))
            Vouchers.Add(v);
        Installment = Selected.MonthlyInstallment?.ToString("0.##") ?? string.Empty;
        StartYear = Selected.StartYear ?? DateTime.Today.Year;
        StartMonth = Selected.StartMonth ?? DateTime.Today.Month;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (Selected is null) return;
        if (!decimal.TryParse(Installment, out var amount) || amount <= 0)
        {
            _toast.ShowWarning("القسط غير صالح");
            return;
        }

        await _hr.SaveAdvanceScheduleAsync(new HrAdvanceSchedule
        {
            EmployeeId = Selected.EmployeeId,
            Currency = Selected.Currency,
            MonthlyInstallment = amount,
            StartYear = StartYear,
            StartMonth = StartMonth,
            IsActive = true
        });
        _toast.ShowSuccess("تم حفظ خطة القسط دون إنشاء سند");
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task SaveBulkAsync()
    {
        if (!int.TryParse(MonthsCount.ToString(), out _) || MonthsCount <= 0)
        {
            _toast.ShowWarning("عدد الأشهر غير صالح");
            return;
        }

        var selected = _allSelectRows.Where(r => r.IsSelected && r.AdvanceBalance > 0).ToList();
        if (selected.Count == 0)
        {
            _toast.ShowWarning("حدد موظفاً واحداً على الأقل عليه رصيد سلفة");
            return;
        }

        foreach (var row in selected)
        {
            var amount = Math.Round(row.AdvanceBalance / MonthsCount, 2);
            if (amount <= 0) continue;
            await _hr.SaveAdvanceScheduleAsync(new HrAdvanceSchedule
            {
                EmployeeId = row.EmployeeId,
                Currency = row.Currency,
                MonthlyInstallment = amount,
                StartYear = StartYear,
                StartMonth = StartMonth,
                IsActive = true
            });
        }

        _toast.ShowSuccess($"تم حفظ خطط الأقساط لـ {selected.Count} موظف");
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (!CanExport) return;
        var dlg = new SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "سلف-الموظفين.xlsx" };
        if (dlg.ShowDialog() != true) return;
        _export.ExportToExcel(dlg.FileName, "السلف",
            ["الموظف", "العملة", "رصيد السلفة", "القسط"],
            _allRows.Select(r => new object[] { r.EmployeeName, r.Currency.ToString(), r.AdvanceBalance, r.MonthlyInstallment ?? 0 }).ToList());
        await Task.CompletedTask;
    }

    [RelayCommand]
    private void Print()
    {
        if (!CanPrint) return;
        _export.PrintTable("جدولة السلف",
            ["الموظف", "العملة", "رصيد السلفة", "القسط"],
            _allRows.Select(r => new object[] { r.EmployeeName, r.Currency.ToString(), r.AdvanceBalance, r.MonthlyInstallment ?? 0 }).ToList());
    }
}

public partial class HrPayrollViewModel : ViewModelBase
{
    private readonly IHrService _hr;
    private readonly ICashBankService _cash;
    private readonly ICurrentUserService _user;
    private readonly IToastNotificationService _toast;
    private readonly IExportService _export;
    private List<HrPayrollLineDto> _allLines = [];
    private List<HrPayrollSelectRow> _allSelectLines = [];

    public ObservableCollection<HrPayrollSelectRow> Lines { get; } = [];
    public ObservableCollection<HrPayrollDayDetail> DayDetails { get; } = [];
    public ObservableCollection<CashBox> CashBoxes { get; } = [];
    public ObservableCollection<HrPayrollPayment> Payments { get; } = [];
    public ObservableCollection<HrLabeledOption<HrPayrollLineStatus?>> StatusFilters { get; } =
    [
        new() { Value = null, Label = "الكل" },
        new() { Value = HrPayrollLineStatus.Unpaid, Label = "غير مسدد" },
        new() { Value = HrPayrollLineStatus.Partial, Label = "مسدد جزئياً" },
        new() { Value = HrPayrollLineStatus.Paid, Label = "مسدد بالكامل" }
    ];

    [ObservableProperty] private int _year = DateTime.Today.Year;
    [ObservableProperty] private int _month = DateTime.Today.Month;
    [ObservableProperty] private bool _unpaidOnly;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private HrLabeledOption<HrPayrollLineStatus?>? _statusFilter;
    [ObservableProperty] private HrPayrollSelectRow? _selected;
    [ObservableProperty] private bool _selectAllUnpaid;
    [ObservableProperty] private string _bulkPaySummary = string.Empty;
    [ObservableProperty] private string _kpiNet = "0";
    [ObservableProperty] private string _kpiPaid = "0";
    [ObservableProperty] private string _kpiRemaining = "0";
    [ObservableProperty] private string _kpiUnpaid = "0";
    [ObservableProperty] private string _unpaidRemainingText = string.Empty;
    [ObservableProperty] private string _warnings = string.Empty;
    [ObservableProperty] private string _editNet = string.Empty;
    [ObservableProperty] private bool _payDialogOpen;
    [ObservableProperty] private bool _manualEditDialogOpen;
    [ObservableProperty] private bool _bulkPayMode;
    [ObservableProperty] private CashBox? _payCashBox;
    [ObservableProperty] private DateTime _payDate = DateTime.Today;
    [ObservableProperty] private string _payAmount = string.Empty;
    [ObservableProperty] private bool _payFullRemaining = true;
    [ObservableProperty] private string _manualNotes = string.Empty;
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _pageSize = HrPaging.DefaultPageSize;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _totalPages = 1;
    [ObservableProperty] private string _paginationText = string.Empty;

    public HrPayrollViewModel(IHrService hr, ICashBankService cash, ICurrentUserService user, IToastNotificationService toast, IExportService export)
    {
        _hr = hr; _cash = cash; _user = user; _toast = toast; _export = export;
        PageTitle = "كشف الرواتب الشهري";
        StatusFilter = StatusFilters[0];
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_user, ScreenPermissionRegistry.HrPayroll);
        CashBoxes.Clear();
        foreach (var c in await _cash.GetAllCashBoxesAsync()) CashBoxes.Add(c);
        await ReloadAsync();
    }

    partial void OnSearchTextChanged(string value) { CurrentPage = 1; ApplyPage(); }
    partial void OnStatusFilterChanged(HrLabeledOption<HrPayrollLineStatus?>? value) { CurrentPage = 1; ApplyPage(); }
    partial void OnUnpaidOnlyChanged(bool value) => _ = ReloadAsync();
    partial void OnSelectedChanged(HrPayrollSelectRow? value) => _ = LoadDetailsAsync();
    partial void OnSelectAllUnpaidChanged(bool value)
    {
        foreach (var row in _allSelectLines.Where(l => l.Status != HrPayrollLineStatus.Paid))
            row.IsSelected = value;
    }
    partial void OnPayCashBoxChanged(CashBox? value) => RefreshBulkSummary();

    [RelayCommand]
    private async Task ReloadAsync()
    {
        _allLines = (await _hr.GetPayrollLinesAsync(Year, Month, UnpaidOnly)).ToList();
        _allSelectLines = _allLines.Select(l => new HrPayrollSelectRow { Line = l }).ToList();
        var kpi = await _hr.GetPayrollKpisAsync(Year, Month);
        KpiNet = kpi.TotalNet.ToString("N0");
        KpiPaid = kpi.TotalPaid.ToString("N0");
        KpiRemaining = kpi.TotalRemaining.ToString("N0");
        KpiUnpaid = kpi.UnpaidEmployeeCount.ToString();
        UnpaidRemainingText = UnpaidOnly
            ? $"مجموع المتبقي لغير المسدد والجزئي: {_allLines.Sum(l => l.Remaining):N0}"
            : string.Empty;
        CurrentPage = 1;
        ApplyPage();
    }

    private IEnumerable<HrPayrollSelectRow> FilteredLines()
    {
        IEnumerable<HrPayrollSelectRow> query = _allSelectLines;
        if (!string.IsNullOrWhiteSpace(SearchText))
            query = query.Where(l => l.EmployeeName.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase));
        if (StatusFilter?.Value is HrPayrollLineStatus status)
            query = query.Where(l => l.Status == status);
        return query;
    }

    private void ApplyPage()
    {
        var page = CurrentPage;
        HrPaging.Apply(FilteredLines(), Lines, ref page, PageSize, out var total, out var pages, out var text);
        CurrentPage = page;
        TotalCount = total;
        TotalPages = pages;
        PaginationText = text;
    }

    [RelayCommand] private void FirstPage() { CurrentPage = 1; ApplyPage(); }
    [RelayCommand] private void PreviousPage() { if (CurrentPage > 1) { CurrentPage--; ApplyPage(); } }
    [RelayCommand] private void NextPage() { if (CurrentPage < TotalPages) { CurrentPage++; ApplyPage(); } }
    [RelayCommand] private void LastPage() { CurrentPage = TotalPages; ApplyPage(); }
    [RelayCommand]
    private void GoToPage(int page)
    {
        CurrentPage = Math.Clamp(page, 1, Math.Max(1, TotalPages));
        ApplyPage();
    }

    [RelayCommand]
    private async Task GenerateAsync()
    {
        try
        {
            var result = await _hr.GeneratePayrollAsync(Year, Month, null);
            Warnings = string.Join(" | ", result.Warnings.Select(w => $"{w.EmployeeName}: {w.Message}").Concat(result.Notes));
            _toast.ShowSuccess("تم توليد كشف الرواتب");
            await ReloadAsync();
        }
        catch (Exception ex) { _toast.ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task ApproveAsync()
    {
        try
        {
            await _hr.ApprovePayrollAsync(Year, Month);
            _toast.ShowSuccess("تم اعتماد الكشف");
        }
        catch (Exception ex) { _toast.ShowError(ex.Message); }
    }

    private async Task LoadDetailsAsync()
    {
        DayDetails.Clear();
        Payments.Clear();
        if (Selected is null) return;
        foreach (var d in await _hr.GetPayrollDayDetailsAsync(Selected.Id)) DayDetails.Add(d);
        foreach (var p in await _hr.GetLinePaymentsAsync(Selected.Id)) Payments.Add(p);
        PayAmount = Selected.Remaining.ToString("0.##");
        EditNet = Selected.NetSalary.ToString("0.##");
    }

    [RelayCommand]
    private void OpenManualEdit()
    {
        if (Selected is null || !CanEdit) return;
        EditNet = Selected.NetSalary.ToString("0.##");
        ManualEditDialogOpen = true;
    }

    [RelayCommand]
    private async Task SaveManualEditAsync()
    {
        if (Selected is null || !CanEdit) return;
        if (!decimal.TryParse(EditNet.Replace(",", ""), out var net))
        {
            _toast.ShowWarning("الصافي غير صالح");
            return;
        }

        try
        {
            var delta = Selected.NetSalary - net;
            await _hr.UpdatePayrollLineManualAsync(
                Selected.Id, null, null, null, null, null,
                Selected.ManualDeduction + delta, null,
                string.IsNullOrWhiteSpace(ManualNotes) ? "تعديل يدوي للصافي" : ManualNotes);
            ManualEditDialogOpen = false;
            _toast.ShowSuccess("تم حفظ التعديل اليدوي");
            await ReloadAsync();
        }
        catch (Exception ex) { _toast.ShowError(ex.Message); }
    }

    [RelayCommand]
    private void OpenPay()
    {
        if (Selected is null) return;
        BulkPayMode = false;
        PayDialogOpen = true;
        PayAmount = Selected.Remaining.ToString("0.##");
    }

    [RelayCommand]
    private void OpenBulkPay()
    {
        var selected = _allSelectLines.Where(l => l.IsSelected && l.Status != HrPayrollLineStatus.Paid).ToList();
        if (selected.Count == 0)
        {
            _toast.ShowWarning("حدد الصفوف غير المسددة التي تريد تسديدها");
            return;
        }

        BulkPayMode = true;
        RefreshBulkSummary();
        PayDialogOpen = true;
    }

    private void RefreshBulkSummary()
    {
        var selected = _allSelectLines.Where(l => l.IsSelected && l.Status != HrPayrollLineStatus.Paid).ToList();
        var total = selected.Sum(l => l.Remaining);
        var box = PayCashBox;
        var current = box?.Balance ?? 0;
        BulkPaySummary = box is null
            ? $"المحددون: {selected.Count} — الإجمالي: {total:N0}"
            : $"المحددون: {selected.Count}\nالإجمالي: {total:N0}\nالقاصة: {box.DisplayNameWithCurrency}\nالرصيد الحالي: {current:N0}\nالرصيد المتوقع بعد التسديد: {current - total:N0}";
    }

    [RelayCommand]
    private async Task PayAsync()
    {
        if (PayCashBox is null) return;
        try
        {
            if (BulkPayMode)
            {
                var ids = _allSelectLines.Where(l => l.IsSelected && l.Status != HrPayrollLineStatus.Paid).Select(l => l.Id).ToList();
                if (ids.Count == 0)
                {
                    _toast.ShowWarning("لا توجد صفوف محددة للتسديد");
                    return;
                }

                var total = _allSelectLines.Where(l => ids.Contains(l.Id)).Sum(l => l.Remaining);
                var liveBox = await _hr.GetCashBoxAsync(PayCashBox.Id) ?? PayCashBox;
                if (!BeautifulMessageDialog.ShowConfirm(
                        $"تسديد {ids.Count} موظف بمبلغ {total:N0} من {liveBox.DisplayNameWithCurrency}؟\nالرصيد الحالي: {liveBox.Balance:N0}\nالرصيد المتوقع: {liveBox.Balance - total:N0}",
                        "تأكيد التسديد الجماعي"))
                    return;

                await _hr.PayBulkAsync(ids, PayCashBox.Id, PayDate);
                _toast.ShowSuccess("تم تسديد الصفوف المحددة");
            }
            else
            {
                if (Selected is null) return;
                var remaining = Selected.Remaining;
                var amount = PayFullRemaining ? remaining : (decimal.TryParse(PayAmount, out var a) ? a : 0);
                await _hr.PayAsync(new HrPayRequest
                {
                    PayrollLineId = Selected.Id,
                    CashBoxId = PayCashBox.Id,
                    Date = PayDate,
                    Amount = amount,
                    SettleAdvanceOnly = remaining <= 0 && Selected.AdvanceInstallment > Selected.AdvanceSettled
                });
                _toast.ShowSuccess("تم التسديد");
            }

            PayDialogOpen = false;
            await ReloadAsync();
        }
        catch (Exception ex) { _toast.ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task PayBulkAsync()
    {
        OpenBulkPay();
        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task ReverseAsync(HrPayrollPayment? payment)
    {
        if (payment is null) return;
        try
        {
            await _hr.ReversePaymentAsync(payment.Id);
            _toast.ShowSuccess("تم إلغاء التسديد");
            await ReloadAsync();
        }
        catch (Exception ex) { _toast.ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task PrintPayslipAsync()
    {
        if (Selected is null || !CanPrint) return;
        QuestPDF.Settings.License = LicenseType.Community;
        var path = Path.Combine(Path.GetTempPath(), $"payslip-{Selected.EmployeeName}-{Year}-{Month}.pdf");
        Document.Create(c =>
        {
            c.Page(p =>
            {
                p.Size(PageSizes.A5);
                p.Margin(20);
                p.Content().Column(col =>
                {
                    col.Item().Text($"قسيمة راتب — {Selected.EmployeeName}").FontSize(16).Bold();
                    col.Item().Text($"شهر {Month:00}/{Year}");
                    col.Item().Text($"الأساسي: {Selected.BaseSalary:N0}");
                    col.Item().Text($"الإضافي: {Selected.OvertimeAmount:N0}");
                    col.Item().Text($"المكافآت: {Selected.BonusAmount:N0}");
                    col.Item().Text($"خصم التأخير: {Selected.LateDeduction:N0}");
                    col.Item().Text($"خصم الغياب: {Selected.AbsenceDeduction:N0}");
                    col.Item().Text($"إجازة بدون راتب: {Selected.UnpaidLeaveDeduction:N0}");
                    col.Item().Text($"خصومات: {Selected.ManualDeduction:N0}");
                    col.Item().Text($"قسط السلفة: {Selected.AdvanceInstallment:N0}");
                    col.Item().Text($"الصافي: {Selected.NetSalary:N0}").Bold();
                    col.Item().Text($"المدفوع: {Selected.PaidAmount:N0} — المتبقي: {Selected.Remaining:N0}");
                    col.Item().Text($"الحالة: {Selected.StatusLabel}");
                });
            });
        }).GeneratePdf(path);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (!CanExport) return;
        var dlg = new SaveFileDialog { Filter = "Excel|*.xlsx", FileName = $"payroll-{Year}-{Month}.xlsx" };
        if (dlg.ShowDialog() != true) return;
        await _export.ExportToExcelFileAsync(_allLines, dlg.FileName, "الرواتب");
    }

    [RelayCommand]
    private void Print()
    {
        if (!CanPrint) return;
        _export.PrintTable($"كشف الرواتب {Month:00}/{Year}",
            ["الموظف", "الأساسي", "الصافي", "المدفوع", "المتبقي", "الحالة"],
            _allLines.Select(l => new object[] { l.EmployeeName, l.BaseSalary, l.NetSalary, l.PaidAmount, l.Remaining, l.StatusLabel }).ToList());
    }
}

public partial class HrReportsViewModel : ViewModelBase
{
    private readonly IHrService _hr;
    private readonly ICurrentUserService _user;
    private readonly IExportService _export;
    private readonly IToastNotificationService _toast;
    private List<HrAttendanceSummaryRow> _allAttendance = [];
    private List<HrPayrollReportRow> _allPayroll = [];
    private List<HrAdvanceReportRow> _allAdvances = [];

    public ObservableCollection<HrAttendanceSummaryRow> Attendance { get; } = [];
    public ObservableCollection<HrPayrollReportRow> Payroll { get; } = [];
    public ObservableCollection<HrAdvanceReportRow> Advances { get; } = [];
    public ObservableCollection<Employee> Employees { get; } = [];
    public ObservableCollection<HrLabeledOption<HrPayrollLineStatus?>> PayrollStatusFilters { get; } =
    [
        new() { Value = null, Label = "الكل" },
        new() { Value = HrPayrollLineStatus.Unpaid, Label = "غير مسدد" },
        new() { Value = HrPayrollLineStatus.Partial, Label = "مسدد جزئياً" },
        new() { Value = HrPayrollLineStatus.Paid, Label = "مسدد بالكامل" }
    ];

    [ObservableProperty] private int _year = DateTime.Today.Year;
    [ObservableProperty] private int _month = DateTime.Today.Month;
    [ObservableProperty] private int _periodMode;
    [ObservableProperty] private DateTime _periodDate = DateTime.Today;
    [ObservableProperty] private DateTime _periodFrom = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    [ObservableProperty] private DateTime _periodTo = DateTime.Today;
    [ObservableProperty] private bool _lateAbsentOnly;
    [ObservableProperty] private bool _unpaidPayrollOnly;
    [ObservableProperty] private int _selectedTab;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private Employee? _filterEmployee;
    [ObservableProperty] private HrLabeledOption<HrPayrollLineStatus?>? _payrollStatusFilter;
    [ObservableProperty] private string _payrollEmptyText = string.Empty;
    [ObservableProperty] private bool _showPayrollEmpty;
    [ObservableProperty] private bool _showPeriodDate;
    [ObservableProperty] private bool _showCustomPeriod;
    [ObservableProperty] private string _kpiPresentDays = "0";
    [ObservableProperty] private string _kpiAbsenceDays = "0";
    [ObservableProperty] private string _kpiNetPayroll = "0";
    [ObservableProperty] private string _kpiRemainingPayroll = "0";
    [ObservableProperty] private string _kpiAdvances = "0";
    [ObservableProperty] private ISeries[] _attendanceColumnSeries = [];
    [ObservableProperty] private Axis[] _attendanceXAxes = [];
    [ObservableProperty] private Axis[] _attendanceYAxes = [];
    [ObservableProperty] private ISeries[] _attendancePieSeries = [];
    [ObservableProperty] private ISeries[] _payrollColumnSeries = [];
    [ObservableProperty] private Axis[] _payrollXAxes = [];
    [ObservableProperty] private Axis[] _payrollYAxes = [];
    [ObservableProperty] private ISeries[] _advancePieSeries = [];
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _pageSize = HrPaging.DefaultPageSize;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _totalPages = 1;
    [ObservableProperty] private string _paginationText = string.Empty;

    public HrReportsViewModel(IHrService hr, ICurrentUserService user, IExportService export, IToastNotificationService toast)
    {
        _hr = hr; _user = user; _export = export; _toast = toast;
        PageTitle = "تقارير الموارد البشرية";
        PayrollStatusFilter = PayrollStatusFilters[0];
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_user, ScreenPermissionRegistry.HrReports);
        Employees.Clear();
        Employees.Add(new Employee { Id = 0, Name = "كل الموظفين" });
        foreach (var employee in await _hr.GetEmployeesForHrAsync())
            Employees.Add(employee);
        FilterEmployee = Employees[0];
        await ReloadAsync();
    }

    partial void OnSearchTextChanged(string value) { CurrentPage = 1; RefreshDisplay(); }
    partial void OnSelectedTabChanged(int value) { CurrentPage = 1; RefreshDisplay(); }
    partial void OnFilterEmployeeChanged(Employee? value) { CurrentPage = 1; RefreshDisplay(); }
    partial void OnPayrollStatusFilterChanged(HrLabeledOption<HrPayrollLineStatus?>? value) { CurrentPage = 1; RefreshDisplay(); }
    partial void OnUnpaidPayrollOnlyChanged(bool value) { CurrentPage = 1; RefreshDisplay(); }
    partial void OnLateAbsentOnlyChanged(bool value) { CurrentPage = 1; RefreshDisplay(); }
    partial void OnPeriodModeChanged(int value)
    {
        ShowPeriodDate = value is 1 or 2;
        ShowCustomPeriod = value == 3;
    }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        try
        {
            if (Year is < 2000 or > 2100)
            {
                _toast.ShowWarning("السنة غير صحيحة");
                return;
            }

            if (Month is < 1 or > 12)
            {
                _toast.ShowWarning("الشهر يجب أن يكون بين 1 و 12");
                return;
            }

            var (from, to) = ResolvePeriod();
            _allAttendance = (await _hr.GetAttendanceSummaryRangeAsync(from, to)).ToList();
            _allPayroll = (await _hr.GetPayrollReportAsync(Year, Month)).ToList();
            _allAdvances = (await _hr.GetAdvanceReportAsync()).ToList();
            CurrentPage = 1;
            RefreshDisplay();
        }
        catch (Exception ex)
        {
            _toast.ShowError($"تعذر تحميل تقرير الموارد البشرية: {ex.Message}");
        }
    }

    private void RefreshDisplay()
    {
        var attendance = FilteredAttendance();
        var payroll = FilteredPayroll();
        var advances = FilteredAdvances();
        KpiPresentDays = attendance.Sum(r => r.PresentDays).ToString("N0");
        KpiAbsenceDays = attendance.Sum(r => r.AbsenceDays).ToString("N0");
        KpiNetPayroll = payroll.Sum(r => r.NetSalary).ToString("N0");
        KpiRemainingPayroll = payroll.Sum(r => r.Remaining).ToString("N0");
        KpiAdvances = advances.Sum(r => r.RemainingAdvance).ToString("N0");
        if (_allPayroll.Count == 0)
            PayrollEmptyText = $"لا يوجد كشف رواتب لشهر {Month:00}/{Year}. ولّد الكشف من شاشة الرواتب ثم أعد العرض.";
        else if (payroll.Count == 0)
            PayrollEmptyText = "لا توجد نتائج رواتب مطابقة للبحث.";
        else
            PayrollEmptyText = string.Empty;
        ShowPayrollEmpty = SelectedTab == 1 && !string.IsNullOrEmpty(PayrollEmptyText);
        BuildCharts();
        ApplyPage();
    }

    private void BuildCharts()
    {
        var attendance = FilteredAttendance();
        var payroll = FilteredPayroll();
        var advances = FilteredAdvances();
        var top = attendance.OrderByDescending(r => r.PresentDays + r.AbsenceDays).Take(8).ToList();
        AttendanceColumnSeries =
        [
            ChartThemeConfig.Column(top.Select(r => (decimal)r.PresentDays).ToArray(), "حضور", 2),
            ChartThemeConfig.Column(top.Select(r => (decimal)r.AbsenceDays).ToArray(), "غياب", 5),
            ChartThemeConfig.Column(top.Select(r => (decimal)r.LateCount).ToArray(), "تأخير", 4)
        ];
        AttendanceXAxes = [ChartThemeConfig.CreateXAxis(top.Select(r => r.EmployeeName).ToArray(), 15)];
        AttendanceYAxes = [ChartThemeConfig.CreateYAxis(suffix: null, forceNonNegative: true)];

        AttendancePieSeries = ChartThemeConfig.PieFromNameAmount(
        [
            new NameAmountPoint { Name = "حضور", Amount = attendance.Sum(r => r.PresentDays) },
            new NameAmountPoint { Name = "غياب", Amount = attendance.Sum(r => r.AbsenceDays) },
            new NameAmountPoint { Name = "إجازة", Amount = attendance.Sum(r => r.LeaveDays) }
        ]);

        var payrollTop = payroll.OrderByDescending(r => r.NetSalary).Take(8).ToList();
        PayrollColumnSeries =
        [
            ChartThemeConfig.Column(payrollTop.Select(r => r.NetSalary).ToArray(), "الصافي", 0),
            ChartThemeConfig.Column(payrollTop.Select(r => r.PaidAmount).ToArray(), "المدفوع", 2),
            ChartThemeConfig.Column(payrollTop.Select(r => r.Remaining).ToArray(), "المتبقي", 5)
        ];
        PayrollXAxes = [ChartThemeConfig.CreateXAxis(payrollTop.Select(r => r.EmployeeName).ToArray(), 15)];
        PayrollYAxes = [ChartThemeConfig.CreateYAxis()];

        AdvancePieSeries = ChartThemeConfig.PieFromNameAmount(
            advances.OrderByDescending(r => r.RemainingAdvance).Take(8)
                .Select(r => new NameAmountPoint { Name = r.EmployeeName, Amount = r.RemainingAdvance })
                .ToList());
    }

    private bool MatchesEmployee(int employeeId, string employeeName)
    {
        if (FilterEmployee is { Id: > 0 } && employeeId != FilterEmployee.Id)
            return false;
        var term = SearchText?.Trim() ?? string.Empty;
        return string.IsNullOrEmpty(term) || employeeName.Contains(term, StringComparison.OrdinalIgnoreCase);
    }

    private List<HrAttendanceSummaryRow> FilteredAttendance()
    {
        IEnumerable<HrAttendanceSummaryRow> query = _allAttendance.Where(r => MatchesEmployee(r.EmployeeId, r.EmployeeName));
        if (LateAbsentOnly)
            query = query.Where(r => r.LateCount > 0 || r.AbsenceDays > 0)
                .OrderByDescending(r => r.LateMinutes + r.AbsenceDays * 60);
        return query.ToList();
    }

    private List<HrPayrollReportRow> FilteredPayroll()
    {
        IEnumerable<HrPayrollReportRow> query = _allPayroll.Where(r => MatchesEmployee(r.EmployeeId, r.EmployeeName));
        if (UnpaidPayrollOnly)
            query = query.Where(r => r.Status != HrPayrollLineStatus.Paid);
        else if (PayrollStatusFilter?.Value is HrPayrollLineStatus status)
            query = query.Where(r => r.Status == status);
        return query.ToList();
    }

    private List<HrAdvanceReportRow> FilteredAdvances()
    {
        var term = SearchText?.Trim() ?? string.Empty;
        IEnumerable<HrAdvanceReportRow> query = _allAdvances;
        if (FilterEmployee is { Id: > 0 })
            query = query.Where(r => r.EmployeeName.Equals(FilterEmployee.Name, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrEmpty(term))
            query = query.Where(r => r.EmployeeName.Contains(term, StringComparison.OrdinalIgnoreCase));
        return query.ToList();
    }

    private void ApplyPage()
    {
        var attendance = FilteredAttendance();
        var payroll = FilteredPayroll();
        var advances = FilteredAdvances();

        var attendancePage = CurrentPage;
        HrPaging.Apply(attendance, Attendance, ref attendancePage, PageSize, out _, out _, out _);
        var payrollPage = CurrentPage;
        HrPaging.Apply(payroll, Payroll, ref payrollPage, PageSize, out _, out _, out _);
        var advancesPage = CurrentPage;
        HrPaging.Apply(advances, Advances, ref advancesPage, PageSize, out _, out _, out _);

        var page = CurrentPage;
        int total;
        int pages;
        string text;
        if (SelectedTab == 0)
            HrPaging.Apply(attendance, Attendance, ref page, PageSize, out total, out pages, out text);
        else if (SelectedTab == 1)
            HrPaging.Apply(payroll, Payroll, ref page, PageSize, out total, out pages, out text);
        else
            HrPaging.Apply(advances, Advances, ref page, PageSize, out total, out pages, out text);

        TotalCount = total;
        TotalPages = pages;
        PaginationText = text;
        CurrentPage = page;
    }

    [RelayCommand] private void FirstPage() { CurrentPage = 1; ApplyPage(); }
    [RelayCommand] private void PreviousPage() { if (CurrentPage > 1) { CurrentPage--; ApplyPage(); } }
    [RelayCommand] private void NextPage() { if (CurrentPage < TotalPages) { CurrentPage++; ApplyPage(); } }
    [RelayCommand] private void LastPage() { CurrentPage = TotalPages; ApplyPage(); }
    [RelayCommand]
    private void GoToPage(int page)
    {
        CurrentPage = Math.Clamp(page, 1, Math.Max(1, TotalPages));
        ApplyPage();
    }

    [RelayCommand] private void PeriodDaily() => PeriodMode = 1;
    [RelayCommand] private void PeriodWeekly() => PeriodMode = 2;
    [RelayCommand]
    private void PeriodMonthly()
    {
        PeriodMode = 0;
        PeriodFrom = new DateTime(Year, Math.Clamp(Month, 1, 12), 1);
        PeriodTo = PeriodFrom.AddMonths(1).AddDays(-1);
    }
    [RelayCommand] private void PeriodCustom() => PeriodMode = 3;

    private (DateTime From, DateTime To) ResolvePeriod()
    {
        if (PeriodMode == 1)
            return (PeriodDate.Date, PeriodDate.Date);
        if (PeriodMode == 2)
        {
            var start = PeriodDate.Date;
            while (start.DayOfWeek != DayOfWeek.Saturday)
                start = start.AddDays(-1);
            return (start, start.AddDays(6));
        }
        if (PeriodMode == 3)
            return (PeriodFrom.Date, PeriodTo.Date);
        var monthStart = new DateTime(Year, Month, 1);
        return (monthStart, monthStart.AddMonths(1).AddDays(-1));
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (!CanExport) return;
        var dlg = new SaveFileDialog { Filter = "Excel|*.xlsx", FileName = $"hr-report-{Year}-{Month}.xlsx" };
        if (dlg.ShowDialog() != true) return;
        if (SelectedTab == 0) await _export.ExportToExcelFileAsync(FilteredAttendance(), dlg.FileName, "الحضور");
        else if (SelectedTab == 1) await _export.ExportToExcelFileAsync(FilteredPayroll(), dlg.FileName, "الرواتب");
        else await _export.ExportToExcelFileAsync(FilteredAdvances(), dlg.FileName, "السلف");
    }

    [RelayCommand]
    private void ExportAllReports()
    {
        if (!CanExport) return;
        var dlg = new SaveFileDialog { Filter = "Excel|*.xlsx", FileName = $"hr-all-reports-{Year}-{Month}.xlsx" };
        if (dlg.ShowDialog() != true) return;
        _export.ExportToExcel(dlg.FileName,
        [
            ("الحضور",
                ["الموظف", "حضور", "مرات التأخير", "دقائق التأخير", "غياب", "إجازات", "إضافي"],
                FilteredAttendance().Select(r => new object[] { r.EmployeeName, r.PresentDays, r.LateCount, r.LateMinutes, r.AbsenceDays, r.LeaveDays, r.OvertimeHours }).ToList()),
            ("الرواتب",
                ["الموظف", "الصافي", "المدفوع", "المتبقي", "الحالة"],
                FilteredPayroll().Select(r => new object[] { r.EmployeeName, r.NetSalary, r.PaidAmount, r.Remaining, r.StatusLabel }).ToList()),
            ("السلف",
                ["الموظف", "المتبقي", "القسط", "العملة"],
                FilteredAdvances().Select(r => new object[] { r.EmployeeName, r.RemainingAdvance, r.MonthlyInstallment, r.Currency }).ToList())
        ]);
    }

    [RelayCommand]
    private void Print()
    {
        if (!CanPrint) return;
        var (title, columns, rows, summary) = CurrentReportTable();
        _export.PrintTable(title, columns, rows, summary);
    }

    [RelayCommand]
    private void ExportPdf()
    {
        if (!CanExport) return;
        var (title, columns, rows, summary) = CurrentReportTable();
        var path = _export.ExportStatementToPdf(new StatementPrintModel
        {
            Title = title,
            PartyName = $"{Month:00}/{Year}",
            Columns = columns,
            Rows = rows,
            SummaryLines = summary
        });
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
    }

    private (string Title, string[] Columns, IList<object[]> Rows, IList<string> Summary) CurrentReportTable()
    {
        if (SelectedTab == 0)
        {
            return ("ملخص الحضور",
                ["الموظف", "حضور", "مرات التأخير", "دقائق التأخير", "غياب", "إجازات", "إضافي"],
                FilteredAttendance().Select(r => new object[] { r.EmployeeName, r.PresentDays, r.LateCount, r.LateMinutes, r.AbsenceDays, r.LeaveDays, r.OvertimeHours }).ToList(),
                []);
        }

        if (SelectedTab == 1)
        {
            var payroll = FilteredPayroll();
            var paid = payroll.Where(r => r.Remaining <= 0).Sum(r => r.PaidAmount);
            var unpaid = payroll.Where(r => r.Remaining > 0).Sum(r => r.Remaining);
            return ("الرواتب",
                ["الموظف", "الصافي", "المدفوع", "المتبقي", "الحالة"],
                payroll.Select(r => new object[] { r.EmployeeName, r.NetSalary, r.PaidAmount, r.Remaining, r.StatusLabel }).ToList(),
                [$"مجموع المسدد: {paid:N0}", $"مجموع غير المسدد: {unpaid:N0}"]);
        }

        return ("السلف",
            ["الموظف", "المتبقي", "القسط", "العملة"],
            FilteredAdvances().Select(r => new object[] { r.EmployeeName, r.RemainingAdvance, r.MonthlyInstallment, r.Currency }).ToList(),
            []);
    }
}
