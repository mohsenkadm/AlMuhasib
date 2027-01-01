using System.Collections.ObjectModel;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace AlMuhasib.UI.ViewModels;

public sealed class HrShiftListRow
{
    public HrShift Shift { get; set; } = null!;
    public int EmployeeCount { get; set; }
    public string Name { get; set; } = string.Empty;
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public int GraceMinutes { get; set; }
    public bool CrossesMidnight { get; set; }
    public bool IsActive { get; set; }
}

public partial class HrShiftsViewModel : ViewModelBase
{
    private readonly IHrService _hr;
    private readonly ICurrentUserService _user;
    private readonly IToastNotificationService _toast;
    private readonly IExportService _export;
    private List<HrShiftListRow> _allShifts = [];
    private List<HrEmployeePickRow> _allPicks = [];
    private int? _editingShiftId;

    public ObservableCollection<HrShiftListRow> Shifts { get; } = [];
    public ObservableCollection<HrEmployeePickRow> EmployeePicks { get; } = [];
    public ObservableCollection<HrLabeledOption<HrLateDeductionMode>> LateModes { get; } =
    [
        new() { Value = HrLateDeductionMode.PerMinute, Label = HrPayrollCalculator.LateModeLabel(HrLateDeductionMode.PerMinute) },
        new() { Value = HrLateDeductionMode.PerHour, Label = HrPayrollCalculator.LateModeLabel(HrLateDeductionMode.PerHour) },
        new() { Value = HrLateDeductionMode.None, Label = HrPayrollCalculator.LateModeLabel(HrLateDeductionMode.None) }
    ];

    [ObservableProperty] private HrShiftListRow? _selectedShift;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _employeeSearchText = string.Empty;
    [ObservableProperty] private string _editName = "صباحي";
    [ObservableProperty] private DateTime? _startTimeValue = DateTime.Today.AddHours(8);
    [ObservableProperty] private DateTime? _endTimeValue = DateTime.Today.AddHours(16);
    [ObservableProperty] private bool _crossesMidnight;
    [ObservableProperty] private int _graceMinutes = 10;
    [ObservableProperty] private int _breakMinutes = 30;
    [ObservableProperty] private bool _offSaturday;
    [ObservableProperty] private bool _offSunday;
    [ObservableProperty] private bool _offMonday;
    [ObservableProperty] private bool _offTuesday;
    [ObservableProperty] private bool _offWednesday;
    [ObservableProperty] private bool _offThursday;
    [ObservableProperty] private bool _offFriday = true;
    [ObservableProperty] private decimal _overtimeMultiplier = 1.5m;
    [ObservableProperty] private HrLabeledOption<HrLateDeductionMode>? _lateDeductionMode;
    [ObservableProperty] private bool _countOvertime = true;
    [ObservableProperty] private bool _isActive = true;
    [ObservableProperty] private HrShiftListRow? _assignShift;
    [ObservableProperty] private int _kpiShiftCount;
    [ObservableProperty] private int _kpiActiveCount;
    [ObservableProperty] private int _kpiUnassignedCount;
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _pageSize = HrPaging.DefaultPageSize;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _totalPages = 1;
    [ObservableProperty] private string _paginationText = string.Empty;

    public HrShiftsViewModel(IHrService hr, ICurrentUserService user, IToastNotificationService toast, IExportService export)
    {
        _hr = hr;
        _user = user;
        _toast = toast;
        _export = export;
        PageTitle = "الشيفتات وأوقات الدوام";
        LateDeductionMode = LateModes[0];
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_user, ScreenPermissionRegistry.HrShifts);
        await ReloadAsync();
    }

    partial void OnSearchTextChanged(string value)
    {
        CurrentPage = 1;
        ApplyPage();
    }

    partial void OnEmployeeSearchTextChanged(string value) => ApplyEmployeeFilter();

    [RelayCommand]
    private async Task ReloadAsync()
    {
        try
        {
            var selectedId = SelectedShift?.Shift.Id ?? _editingShiftId;
            var shifts = (await _hr.GetShiftsAsync()).ToList();
            var employees = await _hr.GetEmployeesForHrAsync();
            _allPicks = employees.Select(e => new HrEmployeePickRow { Employee = e }).ToList();
            _allShifts = shifts.Select(s => new HrShiftListRow
            {
                Shift = s,
                EmployeeCount = employees.Count(e => e.HrShiftId == s.Id),
                Name = s.Name,
                StartTime = s.StartTime,
                EndTime = s.EndTime,
                GraceMinutes = s.GraceMinutes,
                CrossesMidnight = s.CrossesMidnight,
                IsActive = s.IsActive
            }).ToList();
            KpiShiftCount = _allShifts.Count;
            KpiActiveCount = _allShifts.Count(s => s.IsActive);
            KpiUnassignedCount = employees.Count(e => e.IsActive && e.HrShiftId is null);
            ApplyPage();
            ApplyEmployeeFilter();
            if (selectedId is int id)
                SelectedShift = _allShifts.FirstOrDefault(s => s.Shift.Id == id);
        }
        catch (Exception ex)
        {
            _toast.ShowError($"تعذر تحديث الشيفتات: {ex.Message}");
        }
    }

    private void ApplyPage()
    {
        IEnumerable<HrShiftListRow> query = _allShifts;
        if (!string.IsNullOrWhiteSpace(SearchText))
            query = query.Where(s => s.Name.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase));
        var page = CurrentPage;
        HrPaging.Apply(query, Shifts, ref page, PageSize, out var total, out var pages, out var text);
        CurrentPage = page;
        TotalCount = total;
        TotalPages = pages;
        PaginationText = text;
    }

    private void ApplyEmployeeFilter()
    {
        EmployeePicks.Clear();
        IEnumerable<HrEmployeePickRow> query = _allPicks;
        if (!string.IsNullOrWhiteSpace(EmployeeSearchText))
            query = query.Where(e => e.Name.Contains(EmployeeSearchText.Trim(), StringComparison.OrdinalIgnoreCase));
        foreach (var row in query)
            EmployeePicks.Add(row);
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
    private void NewShift()
    {
        _editingShiftId = null;
        SelectedShift = null;
        EditName = "صباحي";
        StartTimeValue = DateTime.Today.AddHours(8);
        EndTimeValue = DateTime.Today.AddHours(16);
        CrossesMidnight = false;
        GraceMinutes = 10;
        BreakMinutes = 30;
        OffSaturday = OffSunday = OffMonday = OffTuesday = OffWednesday = OffThursday = false;
        OffFriday = true;
        OvertimeMultiplier = 1.5m;
        LateDeductionMode = LateModes[0];
        CountOvertime = true;
        IsActive = true;
    }

    [RelayCommand]
    private void EditSelected()
    {
        if (SelectedShift is null) return;
        _editingShiftId = SelectedShift.Shift.Id;
        var shift = SelectedShift.Shift;
        EditName = shift.Name;
        StartTimeValue = DateTime.Today + shift.StartTime;
        EndTimeValue = DateTime.Today + shift.EndTime;
        CrossesMidnight = shift.CrossesMidnight;
        GraceMinutes = shift.GraceMinutes;
        BreakMinutes = shift.BreakMinutes;
        OffSaturday = (shift.WeeklyOffDays & (1 << (int)DayOfWeek.Saturday)) != 0;
        OffSunday = (shift.WeeklyOffDays & (1 << (int)DayOfWeek.Sunday)) != 0;
        OffMonday = (shift.WeeklyOffDays & (1 << (int)DayOfWeek.Monday)) != 0;
        OffTuesday = (shift.WeeklyOffDays & (1 << (int)DayOfWeek.Tuesday)) != 0;
        OffWednesday = (shift.WeeklyOffDays & (1 << (int)DayOfWeek.Wednesday)) != 0;
        OffThursday = (shift.WeeklyOffDays & (1 << (int)DayOfWeek.Thursday)) != 0;
        OffFriday = (shift.WeeklyOffDays & (1 << (int)DayOfWeek.Friday)) != 0;
        OvertimeMultiplier = shift.OvertimeMultiplier;
        LateDeductionMode = LateModes.FirstOrDefault(m => m.Value == shift.LateDeductionMode) ?? LateModes[0];
        CountOvertime = shift.CountOvertime;
        IsActive = shift.IsActive;
    }

    partial void OnSelectedShiftChanged(HrShiftListRow? value)
    {
        if (value is not null)
            EditSelected();
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var isEdit = _editingShiftId is > 0 || SelectedShift is not null;
        if (isEdit && !CanEdit) return;
        if (!isEdit && !CanAdd) return;
        if (StartTimeValue is null || EndTimeValue is null)
        {
            _toast.ShowWarning("حدد وقت البداية والنهاية");
            return;
        }

        try
        {
            var start = StartTimeValue.Value.TimeOfDay;
            var end = EndTimeValue.Value.TimeOfDay;
            var shift = SelectedShift?.Shift ?? new HrShift { Id = _editingShiftId ?? 0 };
            if (_editingShiftId is int editingId)
                shift.Id = editingId;
            shift.Name = EditName.Trim();
            shift.StartTime = start;
            shift.EndTime = end;
            shift.CrossesMidnight = CrossesMidnight || end <= start;
            shift.GraceMinutes = GraceMinutes;
            shift.BreakMinutes = BreakMinutes;
            shift.WeeklyOffDays = BuildWeeklyOffDays();
            shift.OvertimeMultiplier = OvertimeMultiplier;
            shift.LateDeductionMode = LateDeductionMode?.Value ?? HrLateDeductionMode.PerMinute;
            shift.CountOvertime = CountOvertime;
            shift.IsActive = IsActive;
            var saved = await _hr.SaveShiftAsync(shift);
            _editingShiftId = saved.Id;
            _toast.ShowSuccess(isEdit ? "تم تعديل الشيفت" : "تم حفظ الشيفت");
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            _toast.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private void EditShift(HrShiftListRow? row)
    {
        var target = row ?? SelectedShift;
        if (target is null)
        {
            _toast.ShowWarning("اختر شيفتاً لتعديله");
            return;
        }

        SelectedShift = target;
        EditSelected();
    }

    [RelayCommand]
    private async Task DeleteShiftAsync(HrShiftListRow? row)
    {
        var target = row ?? SelectedShift;
        if (target is null || !CanDelete) return;
        if (!BeautifulMessageDialog.ShowConfirm($"حذف الشيفت «{target.Name}»؟", "تأكيد الحذف"))
            return;

        try
        {
            await _hr.DeleteShiftAsync(target.Shift.Id);
            _toast.ShowSuccess("تم حذف الشيفت");
            _editingShiftId = null;
            SelectedShift = null;
            NewShift();
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            _toast.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private async Task CopyShiftAsync()
    {
        if (SelectedShift is null)
        {
            _toast.ShowWarning("اختر شيفتاً لنسخه");
            return;
        }

        var src = SelectedShift.Shift;
        await _hr.SaveShiftAsync(new HrShift
        {
            Name = src.Name + " نسخة",
            StartTime = src.StartTime,
            EndTime = src.EndTime,
            CrossesMidnight = src.CrossesMidnight,
            GraceMinutes = src.GraceMinutes,
            BreakMinutes = src.BreakMinutes,
            WeeklyOffDays = src.WeeklyOffDays,
            OvertimeMultiplier = src.OvertimeMultiplier,
            LateDeductionMode = src.LateDeductionMode,
            CountOvertime = src.CountOvertime,
            IsActive = src.IsActive
        });
        _toast.ShowSuccess("تم نسخ الشيفت");
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task AssignAsync()
    {
        var ids = _allPicks.Where(e => e.IsSelected).Select(e => e.Employee.Id).ToList();
        if (ids.Count == 0)
        {
            _toast.ShowWarning("حدد موظفاً واحداً على الأقل");
            return;
        }

        await _hr.AssignShiftAsync(ids, AssignShift?.Shift.Id);
        _toast.ShowSuccess("تم تعيين الشيفت");
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (!CanExport) return;
        var dlg = new SaveFileDialog { Filter = "Excel|*.xlsx", FileName = "الشيفتات.xlsx" };
        if (dlg.ShowDialog() != true) return;
        _export.ExportToExcel(dlg.FileName, "الشيفتات",
            ["الاسم", "من", "إلى", "الموظفون", "فعال"],
            _allShifts.Select(s => new object[] { s.Name, s.StartTime.ToString(@"hh\:mm"), s.EndTime.ToString(@"hh\:mm"), s.EmployeeCount, s.IsActive ? "فعال" : "متوقف" }).ToList());
        await Task.CompletedTask;
    }

    [RelayCommand]
    private void Print()
    {
        if (!CanPrint) return;
        _export.PrintTable("الشيفتات",
            ["الاسم", "من", "إلى", "الموظفون", "فعال"],
            _allShifts.Select(s => new object[] { s.Name, s.StartTime.ToString(@"hh\:mm"), s.EndTime.ToString(@"hh\:mm"), s.EmployeeCount, s.IsActive ? "فعال" : "متوقف" }).ToList());
    }

    private int BuildWeeklyOffDays()
    {
        var mask = 0;
        if (OffSaturday) mask |= 1 << (int)DayOfWeek.Saturday;
        if (OffSunday) mask |= 1 << (int)DayOfWeek.Sunday;
        if (OffMonday) mask |= 1 << (int)DayOfWeek.Monday;
        if (OffTuesday) mask |= 1 << (int)DayOfWeek.Tuesday;
        if (OffWednesday) mask |= 1 << (int)DayOfWeek.Wednesday;
        if (OffThursday) mask |= 1 << (int)DayOfWeek.Thursday;
        if (OffFriday) mask |= 1 << (int)DayOfWeek.Friday;
        return mask;
    }
}
