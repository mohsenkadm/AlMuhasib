using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.Hr;
using AlMuhasib.UI.Controls;
using AlMuhasib.UI.Services;
using ClosedXML.Excel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace AlMuhasib.UI.ViewModels;

public sealed class HrAttendanceWeekCell : ObservableObject
{
    public DateTime Date { get; init; }
    public HrAttendanceEditRow Row { get; init; } = null!;
    public string StatusLabel => Row.StatusLabel;
    public string StatusColor => Row.StatusColor;
}

public sealed class HrAttendanceWeekRow
{
    public int EmployeeId { get; init; }
    public string EmployeeName { get; init; } = string.Empty;
    public HrAttendanceWeekCell[] Days { get; init; } = [];
}

public sealed class HrImportColumnChoice
{
    public int Index { get; init; }
    public string Label { get; init; } = string.Empty;
    public override string ToString() => Label;
}

public partial class HrAttendanceEditRow : ObservableObject
{
    private readonly Action<HrAttendanceEditRow>? _onChanged;
    private DateTime? _checkInTime;
    private DateTime? _checkOutTime;
    private bool _suppress;
    private bool _explicitStatus;
    private HrAttendanceStatus _explicitValue;

    public HrAttendanceEditRow(HrAttendanceDayRow source, DateTime workDate, Action<HrAttendanceEditRow>? onChanged)
    {
        Source = source;
        WorkDate = workDate.Date;
        _onChanged = onChanged;
        _suppress = true;
        CheckInTime = source.CheckIn;
        CheckOutTime = source.CheckOut;
        CheckInText = HrTimeParser.Format(source.CheckIn);
        CheckOutText = HrTimeParser.Format(source.CheckOut);
        Status = source.Status;
        StatusLabel = source.StatusLabel;
        LateMinutes = source.LateMinutes;
        EarlyLeaveMinutes = source.EarlyLeaveMinutes;
        OvertimeMinutes = source.OvertimeMinutes;
        IsTouched = source.IsTouched || source.RecordId.HasValue;
        IsSelected = source.IsSelected;
        _suppress = false;
        RefreshColors();
    }

    public HrAttendanceDayRow Source { get; }
    public DateTime WorkDate { get; }
    public int EmployeeId => Source.EmployeeId;
    public string EmployeeName => Source.EmployeeName;
    public string ShiftName => Source.ShiftName;
    public string ScheduledStart => Source.ScheduledStart;
    public string ScheduledEnd => Source.ScheduledEnd;
    public bool HasShift => Source.HasShift;
    public bool MissingShift => !HasShift;
    public string? Notes => Source.Notes;

    [ObservableProperty] private HrAttendanceStatus _status;
    [ObservableProperty] private string _statusLabel = string.Empty;
    [ObservableProperty] private int _lateMinutes;
    [ObservableProperty] private int _earlyLeaveMinutes;
    [ObservableProperty] private int _overtimeMinutes;
    [ObservableProperty] private bool _isTouched;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private string _checkInText = string.Empty;
    [ObservableProperty] private string _checkOutText = string.Empty;
    [ObservableProperty] private string _statusColor = "#90A4AE";

    public DateTime? CheckInTime
    {
        get => _checkInTime;
        set
        {
            if (!SetProperty(ref _checkInTime, value) || _suppress)
                return;
            CheckInText = HrTimeParser.Format(value);
            MarkTouched();
            Recalculate();
        }
    }

    public DateTime? CheckOutTime
    {
        get => _checkOutTime;
        set
        {
            if (!SetProperty(ref _checkOutTime, value) || _suppress)
                return;
            CheckOutText = HrTimeParser.Format(value);
            MarkTouched();
            Recalculate();
        }
    }

    public void CommitCheckInText()
    {
        if (string.IsNullOrWhiteSpace(CheckInText))
        {
            CheckInTime = null;
            return;
        }

        if (HrTimeParser.TryParse(CheckInText, out var time))
        {
            CheckInTime = WorkDate + time;
            CheckInText = HrTimeParser.Format(time);
        }
    }

    public void CommitCheckOutText()
    {
        if (string.IsNullOrWhiteSpace(CheckOutText))
        {
            CheckOutTime = null;
            return;
        }

        if (HrTimeParser.TryParse(CheckOutText, out var time))
        {
            CheckOutTime = WorkDate + time;
            CheckOutText = HrTimeParser.Format(time);
        }
    }

    public bool CanReceivePunch => Status is not (HrAttendanceStatus.Leave or HrAttendanceStatus.WeeklyOff);

    public void ApplyCheckIn(DateTime checkIn)
    {
        _suppress = true;
        CheckInTime = checkIn;
        CheckInText = HrTimeParser.Format(checkIn);
        _suppress = false;
        _explicitStatus = false;
        MarkTouched();
        Recalculate();
    }

    public void ApplyCheckOut(DateTime checkOut)
    {
        _suppress = true;
        CheckOutTime = checkOut;
        CheckOutText = HrTimeParser.Format(checkOut);
        _suppress = false;
        _explicitStatus = false;
        MarkTouched();
        Recalculate();
    }

    public void ApplyShiftTimes()
    {
        if (!HasShift)
            return;

        _suppress = true;
        CheckInTime = WorkDate + Source.ShiftStart;
        CheckInText = HrTimeParser.Format(CheckInTime);
        _suppress = false;
        _explicitStatus = false;
        MarkTouched();
        Recalculate();
    }

    public void ApplyPresent()
    {
        if (CheckInTime is null && HasShift)
            ApplyShiftTimes();
        else
        {
            _explicitStatus = false;
            MarkTouched();
            Recalculate();
        }
    }

    public void ApplyLate()
    {
        if (CheckInTime is null && HasShift)
        {
            _suppress = true;
            CheckInTime = WorkDate + Source.ShiftStart + TimeSpan.FromMinutes(Source.GraceMinutes + 20);
            CheckInText = HrTimeParser.Format(CheckInTime);
            _suppress = false;
        }

        MarkTouched();
        Recalculate();
        Status = HrAttendanceStatus.Late;
        StatusLabel = HrPayrollCalculator.StatusLabel(Status);
        _explicitStatus = true;
        _explicitValue = HrAttendanceStatus.Late;
        RefreshColors();
    }

    public void ApplyExplicit(HrAttendanceStatus status)
    {
        _suppress = true;
        if (status is HrAttendanceStatus.Absent or HrAttendanceStatus.Leave)
        {
            CheckInTime = null;
            CheckOutTime = null;
            CheckInText = string.Empty;
            CheckOutText = string.Empty;
        }
        else if (status == HrAttendanceStatus.HalfDay && (CheckInTime is null || CheckOutTime is null) && HasShift)
        {
            CheckInTime = WorkDate + Source.ShiftStart;
            CheckOutTime = WorkDate + Source.ShiftStart + TimeSpan.FromHours(4);
            CheckInText = HrTimeParser.Format(CheckInTime);
            CheckOutText = HrTimeParser.Format(CheckOutTime);
        }

        _suppress = false;
        _explicitStatus = true;
        _explicitValue = status;
        MarkTouched();
        Recalculate();
        Status = status;
        StatusLabel = HrPayrollCalculator.StatusLabel(status);
        LateMinutes = status is HrAttendanceStatus.Absent or HrAttendanceStatus.Leave ? 0 : LateMinutes;
        RefreshColors();
    }

    public void MarkAbsent() => ApplyExplicit(HrAttendanceStatus.Absent);

    public void ClearTimes()
    {
        _suppress = true;
        CheckInTime = null;
        CheckOutTime = null;
        CheckInText = string.Empty;
        CheckOutText = string.Empty;
        _suppress = false;
        _explicitStatus = false;
        IsTouched = false;
        Source.ClearRequested = true;
        Source.RecordId = null;
        Status = HrAttendanceStatus.Unrecorded;
        StatusLabel = HrPayrollCalculator.StatusLabel(Status);
        LateMinutes = 0;
        EarlyLeaveMinutes = 0;
        OvertimeMinutes = 0;
        RefreshColors();
        _onChanged?.Invoke(this);
    }

    public void ApplyTimes(DateTime? checkIn, DateTime? checkOut)
    {
        _suppress = true;
        CheckInTime = checkIn;
        CheckOutTime = checkOut;
        CheckInText = HrTimeParser.Format(checkIn);
        CheckOutText = HrTimeParser.Format(checkOut);
        _suppress = false;
        _explicitStatus = false;
        MarkTouched();
        Recalculate();
    }

    public HrAttendanceDayRow ToSaveRow()
    {
        Source.CheckIn = Combine(CheckInTime, isCheckOut: false);
        Source.CheckOut = Combine(CheckOutTime, isCheckOut: true);
        Source.Status = Status;
        Source.StatusLabel = StatusLabel;
        Source.LateMinutes = LateMinutes;
        Source.EarlyLeaveMinutes = EarlyLeaveMinutes;
        Source.OvertimeMinutes = OvertimeMinutes;
        Source.IsTouched = IsTouched;
        Source.UseExplicitStatus = _explicitStatus;
        Source.ClearRequested = Status == HrAttendanceStatus.Unrecorded && !IsTouched;
        return Source;
    }

    partial void OnIsSelectedChanged(bool value) => _onChanged?.Invoke(this);

    public void Recalculate()
    {
        if (_explicitStatus && _explicitValue is HrAttendanceStatus.Absent or HrAttendanceStatus.Leave
            or HrAttendanceStatus.HalfDay or HrAttendanceStatus.WeeklyOff)
        {
            Status = _explicitValue;
            StatusLabel = HrPayrollCalculator.StatusLabel(Status);
            RefreshColors();
            _onChanged?.Invoke(this);
            return;
        }

        var checkIn = Combine(CheckInTime, isCheckOut: false);
        var checkOut = Combine(CheckOutTime, isCheckOut: true);
        var shift = Source.ToShiftSnapshot();

        HrPunchResult punch;
        if (!IsTouched && checkIn is null && checkOut is null)
        {
            punch = new HrPunchResult(0, 0, 0, Source.Status is HrAttendanceStatus.WeeklyOff or HrAttendanceStatus.Leave
                ? Source.Status
                : HrAttendanceStatus.Unrecorded);
        }
        else if (shift is null)
        {
            var status = checkIn is null && checkOut is null
                ? HrAttendanceStatus.Unrecorded
                : checkIn is null || checkOut is null
                    ? HrAttendanceStatus.IncompletePunch
                    : HrAttendanceStatus.Present;
            punch = new HrPunchResult(0, 0, 0, status);
        }
        else if (checkIn is null && checkOut is null)
        {
            var status = Source.Status is HrAttendanceStatus.Leave or HrAttendanceStatus.WeeklyOff
                ? Source.Status
                : HrAttendanceStatus.Absent;
            punch = new HrPunchResult(0, 0, 0, status);
        }
        else
        {
            punch = HrShiftCalculator.EvaluatePunch(shift, WorkDate, checkIn, checkOut);
        }

        Status = punch.Status;
        StatusLabel = HrPayrollCalculator.StatusLabel(punch.Status);
        LateMinutes = punch.LateMinutes;
        EarlyLeaveMinutes = punch.EarlyLeaveMinutes;
        OvertimeMinutes = punch.OvertimeMinutes;
        RefreshColors();
        _onChanged?.Invoke(this);
    }

    private void MarkTouched()
    {
        IsTouched = true;
        Source.ClearRequested = false;
    }

    private void RefreshColors()
    {
        StatusColor = Status switch
        {
            HrAttendanceStatus.Present => "#2E7D32",
            HrAttendanceStatus.Late => "#EF6C00",
            HrAttendanceStatus.Absent => "#C62828",
            HrAttendanceStatus.Leave => "#1565C0",
            HrAttendanceStatus.HalfDay => "#6A1B9A",
            HrAttendanceStatus.WeeklyOff => "#00796B",
            HrAttendanceStatus.IncompletePunch => "#F9A825",
            _ => "#90A4AE"
        };
    }

    private DateTime? Combine(DateTime? time, bool isCheckOut)
    {
        if (time is null)
            return null;

        var value = WorkDate + time.Value.TimeOfDay;
        if (isCheckOut && CheckInTime is DateTime checkIn && time.Value.TimeOfDay < checkIn.TimeOfDay)
            value = value.AddDays(1);
        else if (isCheckOut && Source.CrossesMidnight && CheckInTime is null)
            value = value.AddDays(1);
        return value;
    }
}

public partial class HrAttendanceViewModel : ViewModelBase
{
    private readonly IHrService _hr;
    private readonly ICurrentUserService _user;
    private readonly IToastNotificationService _toast;
    private readonly IExportService _export;
    private List<HrAttendanceEditRow> _allRows = [];
    private List<(int LineNumber, string Identity, string[] Cells)> _importRaw = [];
    private string? _importPath;
    private bool _loading;
    private CancellationTokenSource? _autosaveCts;

    public ObservableCollection<HrAttendanceEditRow> Rows { get; } = [];
    public ObservableCollection<HrImportDayPreviewRow> ImportPreview { get; } = [];
    public ObservableCollection<HrAttendanceWeekRow> WeekRows { get; } = [];
    public ObservableCollection<HrAttendanceSummaryRow> MonthRows { get; } = [];
    public ObservableCollection<HrShift> ShiftChoices { get; } = [];
    public ObservableCollection<HrImportColumnChoice> ImportColumns { get; } = [];
    public ObservableCollection<string> WeekHeaders { get; } = [];
    public ObservableCollection<HrLabeledOption<HrAttendanceStatus?>> StatusFilters { get; } =
    [
        new() { Value = null, Label = "الكل" },
        new() { Value = HrAttendanceStatus.Present, Label = "حاضر" },
        new() { Value = HrAttendanceStatus.Late, Label = "متأخر" },
        new() { Value = HrAttendanceStatus.Absent, Label = "غائب" },
        new() { Value = HrAttendanceStatus.Leave, Label = "إجازة" },
        new() { Value = HrAttendanceStatus.HalfDay, Label = "نصف يوم" },
        new() { Value = HrAttendanceStatus.WeeklyOff, Label = "عطلة" },
        new() { Value = HrAttendanceStatus.Unrecorded, Label = "غير مسجل" }
    ];

    [ObservableProperty] private DateTime _selectedDate = DateTime.Today;
    [ObservableProperty] private bool _showImport;
    [ObservableProperty] private bool _showImportMapping;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private HrLabeledOption<HrAttendanceStatus?>? _statusFilter;
    [ObservableProperty] private bool _unrecordedOnly;
    [ObservableProperty] private bool _selectAll;
    [ObservableProperty] private int _viewMode;
    [ObservableProperty] private string _counterText = "مسجّل 0 من 0 — باقي 0";
    [ObservableProperty] private string _saveStateText = string.Empty;
    [ObservableProperty] private DateTime? _bulkPunchTime = DateTime.Today.Add(DateTime.Now.TimeOfDay);
    [ObservableProperty] private string _nextPunchHint = "التسجيل التالي: بداية الدوام";
    [ObservableProperty] private string _applyPunchButtonText = "تسجيل بداية الدوام للجميع";
    [ObservableProperty] private bool _nextPunchIsCheckOut;
    [ObservableProperty] private int _selectedCount;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private int _kpiPresent;
    [ObservableProperty] private int _kpiLate;
    [ObservableProperty] private int _kpiAbsent;
    [ObservableProperty] private int _kpiLeave;
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _pageSize = HrPaging.DefaultPageSize;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _totalPages = 1;
    [ObservableProperty] private string _paginationText = string.Empty;
    [ObservableProperty] private HrImportColumnChoice? _identityColumn;
    [ObservableProperty] private HrImportColumnChoice? _dateColumn;
    [ObservableProperty] private HrImportColumnChoice? _timeColumn;
    [ObservableProperty] private HrShift? _assignShiftChoice;
    [ObservableProperty] private HrAttendanceEditRow? _missingShiftRow;
    public bool ShowAssignShift => MissingShiftRow is not null;
    partial void OnMissingShiftRowChanged(HrAttendanceEditRow? value) => OnPropertyChanged(nameof(ShowAssignShift));

    public override bool HasUnsavedChanges => _allRows.Any(r => r.IsTouched && r.Source.RecordId is null);
    public override bool SupportsSaveBeforeLeave => true;

    public HrAttendanceViewModel(IHrService hr, ICurrentUserService user, IToastNotificationService toast, IExportService export)
    {
        _hr = hr;
        _user = user;
        _toast = toast;
        _export = export;
        PageTitle = "الحضور والانصراف";
        StatusFilter = StatusFilters[0];
    }

    public override async Task InitializeAsync()
    {
        LoadPermissions(_user, ScreenPermissionRegistry.HrAttendance);
        ShiftChoices.Clear();
        foreach (var shift in (await _hr.GetShiftsAsync()).Where(s => s.IsActive))
            ShiftChoices.Add(shift);
        await ReloadAsync();
    }

    public override async Task<bool> SavePendingChangesAsync()
    {
        if (!HasUnsavedChanges) return true;
        await SaveAsync();
        return !HasUnsavedChanges;
    }

    partial void OnSelectedDateChanged(DateTime value)
    {
        if (_loading) return;
        _ = ChangeDateAsync(value);
    }

    partial void OnSearchTextChanged(string value) { CurrentPage = 1; ApplyPage(); }
    partial void OnStatusFilterChanged(HrLabeledOption<HrAttendanceStatus?>? value) { CurrentPage = 1; ApplyPage(); }
    partial void OnUnrecordedOnlyChanged(bool value) { CurrentPage = 1; ApplyPage(); }
    partial void OnSelectAllChanged(bool value)
    {
        foreach (var row in FilteredRows())
            row.IsSelected = value;
        RefreshSelection();
    }

    partial void OnViewModeChanged(int value) => _ = LoadSecondaryViewsAsync();

    private async Task ChangeDateAsync(DateTime value)
    {
        if (HasUnsavedChanges)
            await SaveAsync();
        await ReloadAsync();
        await LoadSecondaryViewsAsync();
    }

    [RelayCommand] private void PreviousDay() => SelectedDate = SelectedDate.AddDays(-1);
    [RelayCommand] private void NextDay() => SelectedDate = SelectedDate.AddDays(1);
    [RelayCommand] private void Today() => SelectedDate = DateTime.Today;
    [RelayCommand] private void ShowDaily() => ViewMode = 0;
    [RelayCommand] private void ShowWeekly() => ViewMode = 1;
    [RelayCommand] private void ShowMonthly() => ViewMode = 2;

    [RelayCommand]
    private async Task ReloadAsync()
    {
        _loading = true;
        try
        {
            var rows = await _hr.GetAttendanceDayAsync(SelectedDate);
            _allRows = rows.Select(r => new HrAttendanceEditRow(r, SelectedDate, OnRowChanged)).ToList();
            RefreshKpis();
            CurrentPage = 1;
            ApplyPage();
            SaveStateText = string.Empty;
            BulkPunchTime = DateTime.Today.Add(DateTime.Now.TimeOfDay);
        }
        finally
        {
            _loading = false;
        }
    }

    private void OnRowChanged(HrAttendanceEditRow row)
    {
        RefreshKpis();
        if (_loading) return;
        if (row.IsTouched || row.Source.ClearRequested)
            QueueAutosave();
    }

    private void QueueAutosave()
    {
        _autosaveCts?.Cancel();
        _autosaveCts = new CancellationTokenSource();
        var token = _autosaveCts.Token;
        _ = AutosaveAsync(token);
    }

    private async Task AutosaveAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(1200, token);
            if (!_allRows.Any(r => r.IsTouched || r.Source.ClearRequested))
                return;
            await SaveCoreAsync(silent: true);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void RefreshKpis()
    {
        KpiPresent = _allRows.Count(r => r.Status == HrAttendanceStatus.Present);
        KpiLate = _allRows.Count(r => r.Status == HrAttendanceStatus.Late);
        KpiAbsent = _allRows.Count(r => r.Status == HrAttendanceStatus.Absent);
        KpiLeave = _allRows.Count(r => r.Status is HrAttendanceStatus.Leave or HrAttendanceStatus.WeeklyOff);
        var recorded = _allRows.Count(r => r.IsTouched || r.Source.RecordId.HasValue || r.Status is HrAttendanceStatus.WeeklyOff or HrAttendanceStatus.Leave);
        var total = _allRows.Count;
        CounterText = $"مسجّل {recorded} من {total} — باقي {Math.Max(0, total - recorded)}";
        RefreshSelection();
        RefreshPunchHint();
    }

    private IEnumerable<HrAttendanceEditRow> PunchTargets()
    {
        var selected = _allRows.Where(r => r.IsSelected && r.CanReceivePunch).ToList();
        return selected.Count > 0 ? selected : _allRows.Where(r => r.CanReceivePunch);
    }

    private void RefreshPunchHint()
    {
        var targets = PunchTargets().ToList();
        var waitingCheckIn = targets.Count(r => r.CheckInTime is null);
        var waitingCheckOut = targets.Count(r => r.CheckInTime is not null && r.CheckOutTime is null);
        NextPunchIsCheckOut = waitingCheckIn == 0 && waitingCheckOut > 0;
        if (waitingCheckIn > 0)
        {
            NextPunchHint = $"التسجيل التالي: بداية الدوام — متبقّي {waitingCheckIn}";
            ApplyPunchButtonText = "تسجيل بداية الدوام";
        }
        else if (waitingCheckOut > 0)
        {
            NextPunchHint = $"التسجيل التالي: نهاية الدوام — متبقّي {waitingCheckOut}";
            ApplyPunchButtonText = "تسجيل نهاية الدوام";
        }
        else
        {
            NextPunchHint = "تم تسجيل البداية والنهاية — يمكن تعديل خانة أي موظف";
            ApplyPunchButtonText = "اكتمل تسجيل اليوم";
        }
    }

    private void RefreshSelection()
    {
        SelectedCount = _allRows.Count(r => r.IsSelected);
        HasSelection = SelectedCount > 0;
        RefreshPunchHint();
    }

    [RelayCommand]
    private void UseCurrentPunchTime() => BulkPunchTime = DateTime.Today.Add(DateTime.Now.TimeOfDay);

    [RelayCommand]
    private void ApplyBulkPunch()
    {
        if (!CanEdit) return;
        if (BulkPunchTime is null)
        {
            _toast.ShowWarning("حدد وقت التسجيل أولاً");
            return;
        }

        var targets = PunchTargets().ToList();
        if (targets.Count == 0)
        {
            _toast.ShowWarning("لا يوجد موظفون لتسجيل الوقت");
            return;
        }

        var punch = SelectedDate.Date + BulkPunchTime.Value.TimeOfDay;
        var waitingCheckIn = targets.Where(r => r.CheckInTime is null).ToList();
        if (waitingCheckIn.Count > 0)
        {
            foreach (var row in waitingCheckIn)
                row.ApplyCheckIn(punch);
            _toast.ShowSuccess($"تم تسجيل بداية الدوام لـ {waitingCheckIn.Count} موظف");
            RefreshPunchHint();
            return;
        }

        var waitingCheckOut = targets.Where(r => r.CheckInTime is not null && r.CheckOutTime is null).ToList();
        if (waitingCheckOut.Count == 0)
        {
            _toast.ShowWarning("تم تسجيل البداية والنهاية. عدّل خانة الموظف مباشرة إن لزم");
            return;
        }

        foreach (var row in waitingCheckOut)
            row.ApplyCheckOut(punch);
        _toast.ShowSuccess($"تم تسجيل نهاية الدوام لـ {waitingCheckOut.Count} موظف");
        RefreshPunchHint();
    }

    private IEnumerable<HrAttendanceEditRow> FilteredRows()
    {
        IEnumerable<HrAttendanceEditRow> query = _allRows;
        if (!string.IsNullOrWhiteSpace(SearchText))
            query = query.Where(r => r.EmployeeName.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase));
        if (UnrecordedOnly)
            query = query.Where(r => r.Status == HrAttendanceStatus.Unrecorded);
        else if (StatusFilter?.Value is HrAttendanceStatus status)
            query = query.Where(r => r.Status == status);
        return query;
    }

    private void ApplyPage()
    {
        var page = CurrentPage;
        HrPaging.Apply(FilteredRows(), Rows, ref page, PageSize, out var total, out var pages, out var text);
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
    private async Task SaveAsync() => await SaveCoreAsync(silent: false);

    private async Task SaveCoreAsync(bool silent)
    {
        var rows = _allRows.Select(r =>
        {
            r.CommitCheckInText();
            r.CommitCheckOutText();
            return r.ToSaveRow();
        }).ToList();
        await _hr.SaveAttendanceAsync(SelectedDate, rows, HrAttendanceSource.Manual);
        foreach (var cleared in _allRows.Where(r => r.Source.ClearRequested))
            await _hr.ClearAttendanceAsync(SelectedDate, cleared.EmployeeId);
        SaveStateText = "محفوظ ✓";
        if (!silent)
            _toast.ShowSuccess("تم حفظ حضور اليوم المحدد");
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task MarkAllPresentAsync()
    {
        if (!CanEdit) return;
        if (!BeautifulMessageDialog.ShowConfirm("تسجيل بداية الدوام لكل الموظفين غير المسجلين حسب وقت الشيفت؟ نهاية الدوام تُسجَّل لاحقاً.", "بداية الدوام حسب الشيفت"))
            return;

        var count = 0;
        foreach (var row in _allRows.Where(r => r.CanReceivePunch && r.HasShift && r.CheckInTime is null))
        {
            row.ApplyCheckIn(SelectedDate.Date + row.Source.ShiftStart);
            count++;
        }

        _toast.ShowSuccess(count == 0 ? "لا يوجد موظفون بانتظار بداية الدوام" : $"تم تسجيل بداية الدوام لـ {count} موظف");
        RefreshPunchHint();
        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task CopyFromYesterdayAsync()
    {
        if (!BeautifulMessageDialog.ShowConfirm($"نسخ حضور {SelectedDate.AddDays(-1):yyyy/MM/dd} للموظفين غير المسجلين في هذا اليوم؟", "نسخ من أمس"))
            return;
        var copied = await _hr.CopyAttendanceFromDateAsync(SelectedDate.AddDays(-1), SelectedDate);
        _toast.ShowSuccess(copied == 0 ? "لا توجد صفوف غير مسجلة يمكن نسخها" : $"تم نسخ حضور {copied} موظف");
        await ReloadAsync();
    }

    [RelayCommand] private void ApplyShift(HrAttendanceEditRow? row) => row?.ApplyPresent();
    [RelayCommand] private void MarkPresent(HrAttendanceEditRow? row) => row?.ApplyPresent();
    [RelayCommand] private void MarkLate(HrAttendanceEditRow? row) => row?.ApplyLate();
    [RelayCommand] private void MarkAbsent(HrAttendanceEditRow? row) => row?.MarkAbsent();
    [RelayCommand] private void MarkLeave(HrAttendanceEditRow? row) => row?.ApplyExplicit(HrAttendanceStatus.Leave);
    [RelayCommand] private void MarkHalfDay(HrAttendanceEditRow? row) => row?.ApplyExplicit(HrAttendanceStatus.HalfDay);
    [RelayCommand]
    private async Task ClearRowAsync(HrAttendanceEditRow? row)
    {
        if (row is null) return;
        row.ClearTimes();
        await _hr.ClearAttendanceAsync(SelectedDate, row.EmployeeId);
        await ReloadAsync();
    }

    [RelayCommand]
    private void ApplyBulkStatus(string? status)
    {
        if (!Enum.TryParse<HrAttendanceStatus>(status, out var parsed))
            return;
        foreach (var row in _allRows.Where(r => r.IsSelected))
        {
            if (parsed == HrAttendanceStatus.Present) row.ApplyPresent();
            else if (parsed == HrAttendanceStatus.Late) row.ApplyLate();
            else row.ApplyExplicit(parsed);
        }
    }

    [RelayCommand]
    private void ApplyBulkTimes() => ApplyBulkPunch();

    [RelayCommand]
    private void OpenAssignShift(HrAttendanceEditRow? row)
    {
        MissingShiftRow = row;
        AssignShiftChoice = ShiftChoices.FirstOrDefault();
    }

    [RelayCommand]
    private async Task AssignMissingShiftAsync()
    {
        if (MissingShiftRow is null || AssignShiftChoice is null) return;
        await _hr.AssignShiftAsync([MissingShiftRow.EmployeeId], AssignShiftChoice.Id);
        _toast.ShowSuccess("تم تعيين الشيفت");
        MissingShiftRow = null;
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task CycleWeekCellAsync(HrAttendanceWeekCell? cell)
    {
        if (cell is null) return;
        var next = cell.Row.Status switch
        {
            HrAttendanceStatus.Unrecorded => HrAttendanceStatus.Present,
            HrAttendanceStatus.Present => HrAttendanceStatus.Late,
            HrAttendanceStatus.Late => HrAttendanceStatus.Absent,
            HrAttendanceStatus.Absent => HrAttendanceStatus.Leave,
            HrAttendanceStatus.Leave => HrAttendanceStatus.HalfDay,
            _ => HrAttendanceStatus.Unrecorded
        };

        if (next == HrAttendanceStatus.Unrecorded)
        {
            await _hr.ClearAttendanceAsync(cell.Date, cell.Row.EmployeeId);
        }
        else
        {
            if (next == HrAttendanceStatus.Present) cell.Row.ApplyPresent();
            else if (next == HrAttendanceStatus.Late) cell.Row.ApplyLate();
            else cell.Row.ApplyExplicit(next);
            await _hr.SaveAttendanceAsync(cell.Date, [cell.Row.ToSaveRow()], HrAttendanceSource.Manual);
        }

        await LoadSecondaryViewsAsync();
        if (cell.Date.Date == SelectedDate.Date)
            await ReloadAsync();
    }

    private async Task LoadSecondaryViewsAsync()
    {
        if (ViewMode == 1)
            await LoadWeekAsync();
        else if (ViewMode == 2)
            await LoadMonthAsync();
    }

    private async Task LoadWeekAsync()
    {
        var start = SelectedDate.Date;
        while (start.DayOfWeek != DayOfWeek.Saturday)
            start = start.AddDays(-1);
        var days = Enumerable.Range(0, 7).Select(i => start.AddDays(i)).ToList();
        WeekHeaders.Clear();
        foreach (var day in days)
            WeekHeaders.Add(day.ToString("ddd dd/MM"));

        var range = await _hr.GetAttendanceRangeAsync(start, start.AddDays(6));
        WeekRows.Clear();
        foreach (var emp in range.GroupBy(r => r.EmployeeId).OrderBy(g => g.First().EmployeeName))
        {
            var cells = days.Select(day =>
            {
                var source = emp.FirstOrDefault(r => r.Date.Date == day.Date) ?? emp.First();
                var row = new HrAttendanceEditRow(source, day, null);
                return new HrAttendanceWeekCell { Date = day, Row = row };
            }).ToArray();
            WeekRows.Add(new HrAttendanceWeekRow
            {
                EmployeeId = emp.Key,
                EmployeeName = emp.First().EmployeeName,
                Days = cells
            });
        }
    }

    private async Task LoadMonthAsync()
    {
        MonthRows.Clear();
        foreach (var row in await _hr.GetAttendanceSummaryAsync(SelectedDate.Year, SelectedDate.Month))
            MonthRows.Add(row);
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        var dlg = new OpenFileDialog { Filter = "ملفات البصمة|*.csv;*.txt;*.xlsx" };
        if (dlg.ShowDialog() != true) return;
        _importPath = dlg.FileName;
        _importRaw = ReadRawRows(dlg.FileName);
        ImportColumns.Clear();
        var width = _importRaw.FirstOrDefault().Cells?.Length ?? 0;
        for (var i = 0; i < width; i++)
            ImportColumns.Add(new HrImportColumnChoice { Index = i, Label = $"عمود {i + 1}" });
        IdentityColumn = ImportColumns.ElementAtOrDefault(0);
        DateColumn = ImportColumns.ElementAtOrDefault(1);
        TimeColumn = ImportColumns.ElementAtOrDefault(2);
        ShowImportMapping = true;
        ShowImport = false;
    }

    [RelayCommand]
    private async Task PreviewMappedImportAsync()
    {
        if (IdentityColumn is null || DateColumn is null || TimeColumn is null)
        {
            _toast.ShowWarning("حدد أعمدة الهوية والتاريخ والوقت");
            return;
        }

        var punches = new List<(string Identity, DateTime Date, DateTime Time)>();
        foreach (var row in _importRaw.Skip(LooksLikeHeader(_importRaw) ? 1 : 0))
        {
            if (row.Cells.Length <= Math.Max(IdentityColumn.Index, Math.Max(DateColumn.Index, TimeColumn.Index)))
                continue;
            var identity = row.Cells[IdentityColumn.Index].Trim();
            if (!TryParseDate(row.Cells[DateColumn.Index], out var date))
                continue;
            if (!TryParseTime(row.Cells[TimeColumn.Index], out var time))
                continue;
            punches.Add((identity, date, time));
        }

        ImportPreview.Clear();
        foreach (var row in await _hr.PreviewGroupedImportAsync(punches))
            ImportPreview.Add(row);
        ShowImportMapping = false;
        ShowImport = true;
    }

    [RelayCommand]
    private async Task CommitImportAsync()
    {
        var saved = await _hr.CommitGroupedImportAsync(ImportPreview.ToList());
        _toast.ShowSuccess($"تم حفظ {saved} سجل حضور");
        ShowImport = false;
        await ReloadAsync();
    }

    [RelayCommand] private void CancelImport() { ShowImport = false; ShowImportMapping = false; }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (!CanExport) return;
        var dlg = new SaveFileDialog { Filter = "Excel|*.xlsx", FileName = $"حضور-{SelectedDate:yyyy-MM-dd}.xlsx" };
        if (dlg.ShowDialog() != true) return;
        _export.ExportToExcel(dlg.FileName, "الحضور",
            ["الموظف", "الشيفت", "دخول", "خروج", "الحالة", "تأخير", "مبكر", "إضافي"],
            _allRows.Select(r => new object[]
            {
                r.EmployeeName, r.ShiftName, r.CheckInText, r.CheckOutText,
                r.StatusLabel, r.LateMinutes, r.EarlyLeaveMinutes, r.OvertimeMinutes
            }).ToList());
        await Task.CompletedTask;
    }

    [RelayCommand]
    private void Print()
    {
        if (!CanPrint) return;
        _export.PrintTable($"الحضور {SelectedDate:yyyy/MM/dd}",
            ["الموظف", "الشيفت", "دخول", "خروج", "الحالة", "تأخير", "إضافي"],
            _allRows.Select(r => new object[]
            {
                r.EmployeeName, r.ShiftName, r.CheckInText, r.CheckOutText,
                r.StatusLabel, r.LateMinutes, r.OvertimeMinutes
            }).ToList());
    }

    private static List<(int LineNumber, string Identity, string[] Cells)> ReadRawRows(string path)
    {
        var list = new List<(int, string, string[])>();
        if (path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            using var wb = new XLWorkbook(path);
            var ws = wb.Worksheets.First();
            var line = 0;
            foreach (var row in ws.RowsUsed())
            {
                line++;
                var cells = row.Cells(1, Math.Max(1, row.LastCellUsed()?.Address.ColumnNumber ?? 1))
                    .Select(c => c.GetFormattedString())
                    .ToArray();
                list.Add((line, cells.FirstOrDefault() ?? string.Empty, cells));
            }

            return list;
        }

        var textLine = 0;
        foreach (var line in File.ReadAllLines(path))
        {
            textLine++;
            var cells = line.Split(',', ';', '\t');
            list.Add((textLine, cells.FirstOrDefault() ?? string.Empty, cells));
        }

        return list;
    }

    private static bool LooksLikeHeader(List<(int LineNumber, string Identity, string[] Cells)> rows)
    {
        var first = rows.FirstOrDefault().Cells;
        if (first is null || first.Length == 0) return false;
        return first.Any(c => c.Contains("اسم", StringComparison.OrdinalIgnoreCase)
                              || c.Contains("name", StringComparison.OrdinalIgnoreCase)
                              || c.Contains("تاريخ", StringComparison.OrdinalIgnoreCase)
                              || c.Contains("date", StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryParseDate(string text, out DateTime date) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
        || DateTime.TryParse(text, out date);

    private static bool TryParseTime(string text, out DateTime time) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out time)
        || DateTime.TryParse(text, out time)
        || (HrTimeParser.TryParse(text, out var span) && (time = DateTime.Today + span) == time);
}
