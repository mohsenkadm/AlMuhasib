using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.Hr;
using AlMuhasib.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AlMuhasib.Infrastructure.Services;

public sealed class HrService : IHrService
{
    public const string PayrollLinkMessage = "هذا مرتبط بتسديد راتب — ألغِ التسديد من كشف الرواتب";

    private readonly IDbContextFactory<AppDbContext> _contextFactory;
    private readonly ICurrentUserService _currentUser;
    private readonly IAccountingPeriodLockService _periodLock;

    public HrService(
        IDbContextFactory<AppDbContext> contextFactory,
        ICurrentUserService currentUser,
        IAccountingPeriodLockService periodLock)
    {
        _contextFactory = contextFactory;
        _currentUser = currentUser;
        _periodLock = periodLock;
    }

    public async Task<IReadOnlyList<HrShift>> GetShiftsAsync(CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        return await db.HrShifts.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct);
    }

    public async Task<HrShift> SaveShiftAsync(HrShift shift, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        if (string.IsNullOrWhiteSpace(shift.Name))
            throw new InvalidOperationException("اسم الشيفت مطلوب");

        if (shift.Id == 0)
        {
            shift.CreatedBy = _currentUser.Username;
            shift.CreatedAt = DateTime.UtcNow;
            if (shift.OvertimeMultiplier <= 0)
                shift.OvertimeMultiplier = 1.5m;
            db.HrShifts.Add(shift);
        }
        else
        {
            var existing = await db.HrShifts.FirstOrDefaultAsync(s => s.Id == shift.Id, ct)
                ?? throw new InvalidOperationException("الشيفت غير موجود");
            existing.Name = shift.Name.Trim();
            existing.StartTime = shift.StartTime;
            existing.EndTime = shift.EndTime;
            existing.CrossesMidnight = shift.CrossesMidnight;
            existing.GraceMinutes = shift.GraceMinutes;
            existing.BreakMinutes = shift.BreakMinutes;
            existing.WeeklyOffDays = shift.WeeklyOffDays;
            existing.OvertimeMultiplier = shift.OvertimeMultiplier <= 0 ? 1.5m : shift.OvertimeMultiplier;
            existing.LateDeductionMode = shift.LateDeductionMode;
            existing.AbsenceDeductionMode = shift.AbsenceDeductionMode;
            existing.CountOvertime = shift.CountOvertime;
            existing.IsActive = shift.IsActive;
            existing.UpdatedAt = DateTime.UtcNow;
            existing.UpdatedBy = _currentUser.Username;
            shift = existing;
        }

        await db.SaveChangesAsync(ct);
        return shift;
    }

    public async Task DeleteShiftAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var shift = await db.HrShifts.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new InvalidOperationException("الشيفت غير موجود");
        var assigned = await db.Employees.AnyAsync(e => e.HrShiftId == id, ct);
        if (assigned)
            throw new InvalidOperationException("لا يمكن حذف شيفت معيّن لموظفين");
        shift.MarkSoftDeleted(_currentUser.Username);
        await db.SaveChangesAsync(ct);
    }

    public async Task AssignShiftAsync(IReadOnlyList<int> employeeIds, int? shiftId, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        if (shiftId.HasValue && !await db.HrShifts.AnyAsync(s => s.Id == shiftId.Value, ct))
            throw new InvalidOperationException("الشيفت غير موجود");

        var employees = await db.Employees.Where(e => employeeIds.Contains(e.Id)).ToListAsync(ct);
        foreach (var emp in employees)
        {
            emp.HrShiftId = shiftId;
            emp.UpdatedAt = DateTime.UtcNow;
            emp.UpdatedBy = _currentUser.Username;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<Employee>> GetEmployeesForHrAsync(CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        return await db.Employees.AsNoTracking()
            .Include(e => e.HrShift)
            .OrderBy(e => e.Name)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<HrAttendanceDayRow>> GetAttendanceDayAsync(DateTime date, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var day = date.Date;
        var employees = await db.Employees.AsNoTracking()
            .Where(e => e.IsActive)
            .Select(e => new { e.Id, e.Name, e.HrShiftId, e.HireDate, e.EmploymentEndDate })
            .ToListAsync(ct);
        var records = await db.HrAttendanceRecords.AsNoTracking()
            .Where(a => a.Date == day)
            .ToListAsync(ct);
        var leaves = await db.HrLeaves.AsNoTracking()
            .Where(l => l.Status == HrLeaveStatus.Approved && l.FromDate <= day && l.ToDate >= day)
            .ToListAsync(ct);
        var shifts = await db.HrShifts.AsNoTracking().ToDictionaryAsync(s => s.Id, ct);

        var rows = new List<HrAttendanceDayRow>();
        foreach (var emp in employees)
        {
            if (day < emp.HireDate.Date)
                continue;
            if (emp.EmploymentEndDate is { } end && day > end.Date)
                continue;

            var rec = records.FirstOrDefault(r => r.EmployeeId == emp.Id);
            shifts.TryGetValue(emp.HrShiftId ?? 0, out var shift);
            var leave = leaves.FirstOrDefault(l => l.EmployeeId == emp.Id);

            HrAttendanceStatus status;
            var late = rec?.LateMinutes ?? 0;
            var early = rec?.EarlyLeaveMinutes ?? 0;
            var ot = rec?.OvertimeMinutes ?? 0;
            if (rec is not null)
            {
                status = rec.Status;
            }
            else if (shift is not null)
            {
                var resolved = HrShiftCalculator.ResolveDayWithoutPunch(shift, day, leave);
                status = resolved is HrAttendanceStatus.WeeklyOff or HrAttendanceStatus.Leave
                    ? resolved
                    : HrAttendanceStatus.Unrecorded;
            }
            else
            {
                status = leave is not null ? HrAttendanceStatus.Leave : HrAttendanceStatus.Unrecorded;
            }

            rows.Add(new HrAttendanceDayRow
            {
                Date = day,
                EmployeeId = emp.Id,
                EmployeeName = emp.Name,
                RecordId = rec?.Id,
                CheckIn = rec?.CheckIn,
                CheckOut = rec?.CheckOut,
                Status = status,
                StatusLabel = HrPayrollCalculator.StatusLabel(status),
                LateMinutes = late,
                EarlyLeaveMinutes = early,
                OvertimeMinutes = ot,
                Notes = rec?.Notes,
                IsTouched = rec is not null,
                ShiftId = shift?.Id,
                ShiftName = shift?.Name ?? "غير معيّن",
                ScheduledStart = shift is null ? "—" : shift.StartTime.ToString(@"hh\:mm"),
                ScheduledEnd = shift is null ? "—" : shift.EndTime.ToString(@"hh\:mm"),
                ShiftStart = shift?.StartTime ?? default,
                ShiftEnd = shift?.EndTime ?? default,
                CrossesMidnight = shift?.CrossesMidnight ?? false,
                GraceMinutes = shift?.GraceMinutes ?? 0,
                CountOvertime = shift?.CountOvertime ?? false,
                WeeklyOffDays = shift?.WeeklyOffDays ?? 0
            });
        }

        return rows;
    }

    public async Task<IReadOnlyList<HrAttendanceDayRow>> GetAttendanceRangeAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        var rows = new List<HrAttendanceDayRow>();
        for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
            rows.AddRange(await GetAttendanceDayAsync(day, ct));
        return rows;
    }

    public async Task SaveAttendanceAsync(DateTime date, IReadOnlyList<HrAttendanceDayRow> rows, HrAttendanceSource source, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var day = date.Date;
        var empIds = rows.Select(r => r.EmployeeId).ToList();
        var employees = await db.Employees.Where(e => empIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, ct);
        var shifts = await db.HrShifts.ToDictionaryAsync(s => s.Id, ct);
        var existing = await db.HrAttendanceRecords.Where(a => a.Date == day && empIds.Contains(a.EmployeeId)).ToListAsync(ct);

        foreach (var row in rows)
        {
            if (!employees.TryGetValue(row.EmployeeId, out var emp))
                continue;

            var rec = existing.FirstOrDefault(a => a.EmployeeId == emp.Id);
            if (row.ClearRequested)
            {
                if (rec is not null)
                    rec.MarkSoftDeleted(_currentUser.Username);
                continue;
            }

            if (!row.IsTouched && !row.UseExplicitStatus && rec is null)
                continue;

            HrShift? shift = null;
            if (emp.HrShiftId is int sid)
                shifts.TryGetValue(sid, out shift);

            var punch = shift is null
                ? new HrPunchResult(0, 0, 0, row.CheckIn is null && row.CheckOut is null
                    ? (row.UseExplicitStatus ? row.Status : HrAttendanceStatus.Absent)
                    : HrAttendanceStatus.Present)
                : HrShiftCalculator.EvaluatePunch(shift, day, row.CheckIn, row.CheckOut);

            if (row.UseExplicitStatus && row.Status is HrAttendanceStatus.Absent or HrAttendanceStatus.Leave
                or HrAttendanceStatus.HalfDay or HrAttendanceStatus.WeeklyOff)
            {
                punch = punch with { Status = row.Status };
                if (row.Status is HrAttendanceStatus.Absent or HrAttendanceStatus.Leave or HrAttendanceStatus.WeeklyOff)
                    punch = new HrPunchResult(0, 0, 0, row.Status);
            }
            else if (row.CheckIn is null && row.CheckOut is null && shift is not null && !row.UseExplicitStatus)
            {
                var leave = await db.HrLeaves.AsNoTracking().FirstOrDefaultAsync(l =>
                    l.EmployeeId == emp.Id && l.Status == HrLeaveStatus.Approved && l.FromDate <= day && l.ToDate >= day, ct);
                punch = punch with { Status = HrShiftCalculator.ResolveDayWithoutPunch(shift, day, leave) };
            }
            else if (row.UseExplicitStatus && row.Status == HrAttendanceStatus.Late)
            {
                punch = punch with { Status = HrAttendanceStatus.Late };
            }

            if (rec is null)
            {
                rec = new HrAttendanceRecord
                {
                    EmployeeId = emp.Id,
                    Date = day,
                    CreatedBy = _currentUser.Username,
                    CreatedAt = DateTime.UtcNow
                };
                db.HrAttendanceRecords.Add(rec);
            }

            rec.CheckIn = row.CheckIn;
            rec.CheckOut = row.CheckOut;
            rec.Source = source;
            rec.LateMinutes = punch.LateMinutes;
            rec.EarlyLeaveMinutes = punch.EarlyLeaveMinutes;
            rec.OvertimeMinutes = punch.OvertimeMinutes;
            rec.Status = punch.Status;
            rec.Notes = row.Notes;
            rec.UpdatedAt = DateTime.UtcNow;
            rec.UpdatedBy = _currentUser.Username;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task ClearAttendanceAsync(DateTime date, int employeeId, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var rec = await db.HrAttendanceRecords.FirstOrDefaultAsync(a => a.Date == date.Date && a.EmployeeId == employeeId, ct);
        if (rec is null)
            return;
        rec.MarkSoftDeleted(_currentUser.Username);
        await db.SaveChangesAsync(ct);
    }

    public async Task MarkAllPresentAsync(DateTime date, CancellationToken ct = default)
    {
        var rows = await GetAttendanceDayAsync(date, ct);
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var employees = await db.Employees.AsNoTracking().Where(e => e.IsActive).ToDictionaryAsync(e => e.Id, ct);
        var shifts = await db.HrShifts.AsNoTracking().ToDictionaryAsync(s => s.Id, ct);
        var filled = new List<HrAttendanceDayRow>();
        foreach (var row in rows)
        {
            if (!employees.TryGetValue(row.EmployeeId, out var emp) || emp.HrShiftId is not int sid || !shifts.TryGetValue(sid, out var shift))
                continue;
            if (row.Status is HrAttendanceStatus.WeeklyOff or HrAttendanceStatus.Leave)
                continue;
            if (row.RecordId.HasValue)
                continue;

            filled.Add(new HrAttendanceDayRow
            {
                EmployeeId = row.EmployeeId,
                EmployeeName = row.EmployeeName,
                CheckIn = HrShiftCalculator.ShiftStartOn(shift, date.Date),
                CheckOut = HrShiftCalculator.ShiftEndOn(shift, date.Date),
                Notes = row.Notes,
                IsTouched = true
            });
        }

        if (filled.Count > 0)
            await SaveAttendanceAsync(date, filled, HrAttendanceSource.Bulk, ct);
    }

    public async Task<int> CopyAttendanceFromDateAsync(DateTime sourceDate, DateTime targetDate, CancellationToken ct = default)
    {
        var source = await GetAttendanceDayAsync(sourceDate.Date, ct);
        var target = await GetAttendanceDayAsync(targetDate.Date, ct);
        var byEmp = source.Where(r => r.RecordId.HasValue).ToDictionary(r => r.EmployeeId);
        var copies = new List<HrAttendanceDayRow>();

        foreach (var row in target)
        {
            if (row.RecordId.HasValue)
                continue;
            if (row.Status is HrAttendanceStatus.WeeklyOff or HrAttendanceStatus.Leave)
                continue;
            if (!byEmp.TryGetValue(row.EmployeeId, out var from))
                continue;
            if (from.Status is HrAttendanceStatus.WeeklyOff)
                continue;

            DateTime? checkIn = from.CheckIn is null ? null : targetDate.Date + from.CheckIn.Value.TimeOfDay;
            DateTime? checkOut = from.CheckOut is null ? null : targetDate.Date + from.CheckOut.Value.TimeOfDay;
            if (checkIn is not null && checkOut is not null && checkOut < checkIn)
                checkOut = checkOut.Value.AddDays(1);

            copies.Add(new HrAttendanceDayRow
            {
                EmployeeId = row.EmployeeId,
                EmployeeName = row.EmployeeName,
                CheckIn = checkIn,
                CheckOut = checkOut,
                Status = from.Status,
                UseExplicitStatus = from.Status is HrAttendanceStatus.Absent or HrAttendanceStatus.Leave
                    or HrAttendanceStatus.HalfDay,
                IsTouched = true,
                Notes = from.Notes
            });
        }

        if (copies.Count > 0)
            await SaveAttendanceAsync(targetDate, copies, HrAttendanceSource.Bulk, ct);
        return copies.Count;
    }

    public async Task<IReadOnlyList<HrImportPunchRow>> PreviewImportAsync(
        IReadOnlyList<(string Identity, DateTime Date, DateTime Time)> punches,
        CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var employees = await db.Employees.AsNoTracking()
            .Select(e => new { e.Id, e.Name, e.FingerprintCode })
            .ToListAsync(ct);

        var result = new List<HrImportPunchRow>();
        var line = 1;
        foreach (var punch in punches)
        {
            var identity = punch.Identity?.Trim() ?? string.Empty;
            var match = employees.FirstOrDefault(e =>
                            !string.IsNullOrWhiteSpace(e.FingerprintCode)
                            && string.Equals(e.FingerprintCode, identity, StringComparison.OrdinalIgnoreCase))
                        ?? employees.FirstOrDefault(e => string.Equals(e.Name, identity, StringComparison.OrdinalIgnoreCase));

            string? error = null;
            if (string.IsNullOrWhiteSpace(identity))
                error = "هوية فارغة";
            else if (match is null)
                error = "الموظف غير مطابق";

            result.Add(new HrImportPunchRow
            {
                LineNumber = line++,
                RawIdentity = identity,
                Date = punch.Date.Date,
                Time = punch.Date.Date + punch.Time.TimeOfDay,
                EmployeeId = match?.Id,
                EmployeeName = match?.Name,
                Error = error
            });
        }

        return result;
    }

    public async Task<IReadOnlyList<HrImportDayPreviewRow>> PreviewGroupedImportAsync(
        IReadOnlyList<(string Identity, DateTime Date, DateTime Time)> punches,
        CancellationToken ct = default)
    {
        var preview = await PreviewImportAsync(punches, ct);
        var grouped = preview
            .Where(r => r.IsValid)
            .GroupBy(r => (r.EmployeeId!.Value, r.Date!.Value.Date))
            .Select(g =>
            {
                var times = g.Select(x => x.Time!.Value).OrderBy(t => t).ToList();
                return new HrImportDayPreviewRow
                {
                    EmployeeId = g.Key.Item1,
                    EmployeeName = g.First().EmployeeName ?? string.Empty,
                    Date = g.Key.Item2,
                    CheckIn = times.First(),
                    CheckOut = times.Count > 1 ? times.Last() : null,
                    PunchCount = times.Count
                };
            })
            .ToList();

        foreach (var bad in preview.Where(r => !r.IsValid))
        {
            grouped.Add(new HrImportDayPreviewRow
            {
                EmployeeName = bad.RawIdentity,
                Date = bad.Date ?? DateTime.MinValue,
                Error = bad.Error ?? "صف غير صالح"
            });
        }

        return grouped.OrderBy(r => r.Date).ThenBy(r => r.EmployeeName).ToList();
    }

    public async Task<int> CommitGroupedImportAsync(IReadOnlyList<HrImportDayPreviewRow> rows, CancellationToken ct = default)
    {
        var saved = 0;
        foreach (var group in rows.Where(r => r.IsValid).GroupBy(r => r.Date.Date))
        {
            await SaveAttendanceAsync(group.Key, group.Select(r => new HrAttendanceDayRow
            {
                EmployeeId = r.EmployeeId,
                CheckIn = r.CheckIn,
                CheckOut = r.CheckOut,
                IsTouched = true
            }).ToList(), HrAttendanceSource.Import, ct);
            saved += group.Count();
        }

        return saved;
    }

    public async Task<int> CommitImportAsync(IReadOnlyList<HrImportPunchRow> rows, CancellationToken ct = default)
    {
        var valid = rows.Where(r => r.IsValid).ToList();
        var grouped = valid.GroupBy(r => (r.EmployeeId!.Value, r.Date!.Value.Date));
        var saved = 0;
        foreach (var group in grouped)
        {
            var times = group.Select(g => g.Time!.Value).OrderBy(t => t).ToList();
            var checkIn = times.First();
            var checkOut = times.Count > 1 ? times.Last() : (DateTime?)null;
            await SaveAttendanceAsync(group.Key.Item2,
            [
                new HrAttendanceDayRow
                {
                    EmployeeId = group.Key.Item1,
                    CheckIn = checkIn,
                    CheckOut = checkOut
                }
            ], HrAttendanceSource.Import, ct);
            saved++;
        }

        return saved;
    }

    public async Task<IReadOnlyList<HrLeave>> GetLeavesAsync(int? employeeId, int? year, int? month, HrLeaveStatus? status, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var q = db.HrLeaves.AsNoTracking().Include(l => l.Employee).AsQueryable();
        if (employeeId.HasValue) q = q.Where(l => l.EmployeeId == employeeId);
        if (status.HasValue) q = q.Where(l => l.Status == status);
        if (year.HasValue && month.HasValue)
        {
            var from = new DateTime(year.Value, month.Value, 1);
            var to = from.AddMonths(1).AddDays(-1);
            q = q.Where(l => l.FromDate <= to && l.ToDate >= from);
        }

        return await q.OrderByDescending(l => l.FromDate).ToListAsync(ct);
    }

    public async Task<HrLeave> SaveLeaveAsync(HrLeave leave, CancellationToken ct = default)
    {
        if (leave.ToDate.Date < leave.FromDate.Date)
            throw new InvalidOperationException("تاريخ نهاية الإجازة قبل بدايتها");

        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var overlap = await db.HrLeaves.AsNoTracking().AnyAsync(l =>
            l.EmployeeId == leave.EmployeeId
            && l.Id != leave.Id
            && l.Status != HrLeaveStatus.Rejected
            && l.FromDate <= leave.ToDate.Date
            && l.ToDate >= leave.FromDate.Date, ct);
        if (overlap)
            throw new InvalidOperationException("تتداخل هذه الإجازة مع إجازة أخرى لنفس الموظف");

        if (leave.Id != 0)
            await EnsureLeaveNotLockedAsync(db, leave.FromDate, leave.ToDate, ct);

        if (leave.Id == 0)
        {
            leave.Status = HrLeaveStatus.Pending;
            leave.CreatedBy = _currentUser.Username;
            leave.CreatedAt = DateTime.UtcNow;
            db.HrLeaves.Add(leave);
        }
        else
        {
            var existing = await db.HrLeaves.FirstOrDefaultAsync(l => l.Id == leave.Id, ct)
                ?? throw new InvalidOperationException("طلب الإجازة غير موجود");
            if (existing.Status == HrLeaveStatus.Rejected)
                throw new InvalidOperationException("لا يمكن تعديل إجازة مرفوضة");
            existing.EmployeeId = leave.EmployeeId;
            existing.FromDate = leave.FromDate.Date;
            existing.ToDate = leave.ToDate.Date;
            existing.Type = leave.Type;
            existing.Reason = leave.Reason;
            existing.UpdatedAt = DateTime.UtcNow;
            existing.UpdatedBy = _currentUser.Username;
            leave = existing;
        }

        await db.SaveChangesAsync(ct);
        return leave;
    }

    public async Task DeleteLeaveAsync(int leaveId, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var leave = await db.HrLeaves.FirstOrDefaultAsync(l => l.Id == leaveId, ct)
            ?? throw new InvalidOperationException("طلب الإجازة غير موجود");
        await EnsureLeaveNotLockedAsync(db, leave.FromDate, leave.ToDate, ct);
        leave.MarkSoftDeleted(_currentUser.Username);
        await db.SaveChangesAsync(ct);
    }

    public async Task<(int PaidDays, int UnpaidDays, int SickDays)> GetEmployeeYearLeaveSummaryAsync(int employeeId, int year, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var from = new DateTime(year, 1, 1);
        var to = new DateTime(year, 12, 31);
        var leaves = await db.HrLeaves.AsNoTracking()
            .Where(l => l.EmployeeId == employeeId && l.Status == HrLeaveStatus.Approved && l.FromDate <= to && l.ToDate >= from)
            .ToListAsync(ct);

        int Count(HrLeaveType type) => leaves.Where(l => l.Type == type).Sum(l =>
        {
            var start = l.FromDate.Date < from ? from : l.FromDate.Date;
            var end = l.ToDate.Date > to ? to : l.ToDate.Date;
            return (end - start).Days + 1;
        });

        return (Count(HrLeaveType.Paid), Count(HrLeaveType.Unpaid), Count(HrLeaveType.Sick));
    }

    public async Task DecideLeaveAsync(int leaveId, bool approve, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var leave = await db.HrLeaves.FirstOrDefaultAsync(l => l.Id == leaveId, ct)
            ?? throw new InvalidOperationException("طلب الإجازة غير موجود");
        leave.Status = approve ? HrLeaveStatus.Approved : HrLeaveStatus.Rejected;
        leave.DecidedBy = _currentUser.Username;
        leave.DecidedAt = DateTime.UtcNow;
        leave.UpdatedAt = DateTime.UtcNow;
        leave.UpdatedBy = _currentUser.Username;
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<HrAdjustment>> GetAdjustmentsAsync(int year, int month, int? employeeId, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var q = db.HrAdjustments.AsNoTracking().Include(a => a.Employee)
            .Where(a => a.Year == year && a.Month == month);
        if (employeeId.HasValue) q = q.Where(a => a.EmployeeId == employeeId);
        return await q.OrderBy(a => a.Employee.Name).ToListAsync(ct);
    }

    public async Task<HrAdjustment> SaveAdjustmentAsync(HrAdjustment adjustment, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        if (adjustment.Id == 0)
        {
            adjustment.CreatedBy = _currentUser.Username;
            adjustment.CreatedAt = DateTime.UtcNow;
            db.HrAdjustments.Add(adjustment);
        }
        else
        {
            var existing = await db.HrAdjustments.FirstOrDefaultAsync(a => a.Id == adjustment.Id, ct)
                ?? throw new InvalidOperationException("البند غير موجود");
            existing.Type = adjustment.Type;
            existing.Amount = adjustment.Amount;
            existing.Hours = adjustment.Hours;
            existing.Notes = adjustment.Notes;
            existing.UpdatedAt = DateTime.UtcNow;
            existing.UpdatedBy = _currentUser.Username;
            adjustment = existing;
        }

        await db.SaveChangesAsync(ct);
        return adjustment;
    }

    public async Task DeleteAdjustmentAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var item = await db.HrAdjustments.FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new InvalidOperationException("البند غير موجود");
        item.MarkSoftDeleted(_currentUser.Username);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<HrAdvanceOverviewRow>> GetAdvanceOverviewAsync(CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var employees = await db.Employees.AsNoTracking().Where(e => e.IsActive).OrderBy(e => e.Name).ToListAsync(ct);
        var ids = employees.Select(e => e.Id).ToList();
        var vouchers = await db.Vouchers.AsNoTracking()
            .Where(v => v.EmployeeId != null && ids.Contains(v.EmployeeId.Value))
            .Select(v => new { v.EmployeeId, v.Currency, v.VoucherType, v.Amount, v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount })
            .ToListAsync(ct);
        var schedules = await db.HrAdvanceSchedules.AsNoTracking()
            .Where(s => ids.Contains(s.EmployeeId) && s.IsActive)
            .ToListAsync(ct);

        var rows = new List<HrAdvanceOverviewRow>();
        foreach (var emp in employees)
        {
            var empVouchers = vouchers.Where(v => v.EmployeeId == emp.Id)
                .Select(v => new EmployeeVoucherAmount(v.Currency, v.VoucherType, v.Amount, v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount));
            var dual = EmployeeBalanceHelper.ComputeAdvanceBalances(emp.OpeningBalance, emp.OpeningBalanceCurrency, empVouchers);
            foreach (var currency in new[] { AccountingCurrency.IQD, AccountingCurrency.USD })
            {
                var balance = currency == AccountingCurrency.IQD ? dual.Iqd : dual.Usd;
                var schedule = schedules.FirstOrDefault(s => s.EmployeeId == emp.Id && s.Currency == currency);
                if (balance == 0 && schedule is null && currency == AccountingCurrency.USD)
                    continue;
                var remaining = 0;
                DateTime? expectedEnd = null;
                if (schedule is { MonthlyInstallment: > 0 } && balance > 0)
                {
                    remaining = (int)Math.Ceiling(balance / schedule.MonthlyInstallment);
                    expectedEnd = new DateTime(schedule.StartYear, schedule.StartMonth, 1).AddMonths(remaining - 1);
                }

                rows.Add(new HrAdvanceOverviewRow
                {
                    EmployeeId = emp.Id,
                    EmployeeName = emp.Name,
                    Currency = currency,
                    AdvanceBalance = balance,
                    MonthlyInstallment = schedule?.MonthlyInstallment,
                    ScheduleId = schedule?.Id,
                    StartYear = schedule?.StartYear,
                    StartMonth = schedule?.StartMonth,
                    ScheduleActive = schedule?.IsActive ?? false,
                    RemainingInstallments = remaining,
                    ExpectedEndDate = expectedEnd
                });
            }
        }

        return rows;
    }

    public async Task<IReadOnlyList<Voucher>> GetEmployeeAdvanceVouchersAsync(int employeeId, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        return await db.Vouchers.AsNoTracking()
            .Where(v => v.EmployeeId == employeeId)
            .OrderByDescending(v => v.Date)
            .ToListAsync(ct);
    }

    public async Task<HrAdvanceSchedule> SaveAdvanceScheduleAsync(HrAdvanceSchedule schedule, CancellationToken ct = default)
    {
        if (schedule.MonthlyInstallment <= 0)
            throw new InvalidOperationException("القسط الشهري يجب أن يكون أكبر من صفر");

        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var existing = await db.HrAdvanceSchedules.FirstOrDefaultAsync(s =>
            s.EmployeeId == schedule.EmployeeId && s.Currency == schedule.Currency && s.IsActive, ct);
        if (existing is null)
        {
            schedule.IsActive = true;
            schedule.CreatedBy = _currentUser.Username;
            schedule.CreatedAt = DateTime.UtcNow;
            db.HrAdvanceSchedules.Add(schedule);
        }
        else
        {
            existing.MonthlyInstallment = schedule.MonthlyInstallment;
            existing.StartYear = schedule.StartYear;
            existing.StartMonth = schedule.StartMonth;
            existing.SourceVoucherId = schedule.SourceVoucherId;
            existing.Notes = schedule.Notes;
            existing.UpdatedAt = DateTime.UtcNow;
            existing.UpdatedBy = _currentUser.Username;
            schedule = existing;
        }

        await db.SaveChangesAsync(ct);
        return schedule;
    }

    public async Task<HrPayrollRun?> GetPayrollRunAsync(int year, int month, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        return await db.HrPayrollRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Year == year && r.Month == month, ct);
    }

    public async Task<HrPayrollGenerateResult> GeneratePayrollAsync(int year, int month, IReadOnlyList<int>? employeeIds, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var run = await db.HrPayrollRuns.Include(r => r.Lines).ThenInclude(l => l.Payments)
            .FirstOrDefaultAsync(r => r.Year == year && r.Month == month, ct);

        if (run is not null)
        {
            if (run.Status != HrPayrollRunStatus.Draft)
                throw new InvalidOperationException("لا يمكن إعادة الاحتساب بعد الاعتماد");
            var hasPayments = run.Lines.SelectMany(l => l.Payments).Any(p => !p.IsReversed && !p.IsDeleted);
            if (hasPayments)
                throw new InvalidOperationException("لا يمكن إعادة الاحتساب بعد أي تسديد إلا بعد إلغاء التسديدات");
        }

        var employeesQ = db.Employees.AsNoTracking().Include(e => e.HrShift).Where(e => e.IsActive);
        if (employeeIds is { Count: > 0 })
            employeesQ = employeesQ.Where(e => employeeIds.Contains(e.Id));
        var employees = await employeesQ.ToListAsync(ct);

        var warnings = new List<HrPayrollWarning>();
        var notes = new List<string>();
        var eligible = new List<Employee>();
        foreach (var emp in employees)
        {
            if (emp.BaseSalary is null or <= 0 || emp.HrShiftId is null || emp.HrShift is null)
            {
                warnings.Add(new HrPayrollWarning
                {
                    EmployeeId = emp.Id,
                    EmployeeName = emp.Name,
                    Message = "لا يوجد راتب أساسي أو شيفت — لم يدخل بالحساب"
                });
                continue;
            }

            eligible.Add(emp);
        }

        var from = new DateTime(year, month, 1);
        var to = from.AddMonths(1).AddDays(-1);
        var ids = eligible.Select(e => e.Id).ToList();

        var attendance = await db.HrAttendanceRecords.AsNoTracking()
            .Where(a => ids.Contains(a.EmployeeId) && a.Date >= from && a.Date <= to)
            .ToListAsync(ct);
        var leaves = await db.HrLeaves.AsNoTracking()
            .Where(l => ids.Contains(l.EmployeeId) && l.FromDate <= to && l.ToDate >= from)
            .ToListAsync(ct);
        var adjustments = await db.HrAdjustments.AsNoTracking()
            .Where(a => ids.Contains(a.EmployeeId) && a.Year == year && a.Month == month)
            .ToListAsync(ct);
        var schedules = await db.HrAdvanceSchedules.AsNoTracking()
            .Where(s => ids.Contains(s.EmployeeId) && s.IsActive)
            .ToListAsync(ct);
        var vouchers = await db.Vouchers.AsNoTracking()
            .Where(v => v.EmployeeId != null && ids.Contains(v.EmployeeId.Value))
            .Select(v => new { EmployeeId = v.EmployeeId!.Value, v.Currency, v.VoucherType, v.Amount, v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount })
            .ToListAsync(ct);

        if (run is null)
        {
            run = new HrPayrollRun
            {
                Year = year,
                Month = month,
                Status = HrPayrollRunStatus.Draft,
                GeneratedAt = DateTime.UtcNow,
                CreatedBy = _currentUser.Username,
                CreatedAt = DateTime.UtcNow
            };
            db.HrPayrollRuns.Add(run);
            await db.SaveChangesAsync(ct);
        }
        else
        {
            foreach (var line in run.Lines.Where(l => employeeIds is null || employeeIds.Count == 0 || employeeIds.Contains(l.EmployeeId)))
                line.MarkSoftDeleted(_currentUser.Username);
            run.GeneratedAt = DateTime.UtcNow;
            run.UpdatedAt = DateTime.UtcNow;
            run.UpdatedBy = _currentUser.Username;
        }

        foreach (var emp in eligible)
        {
            var currency = HrPayrollCalculator.ResolveSalaryCurrency(emp.SalaryCurrency);
            var empVouchers = vouchers.Where(v => v.EmployeeId == emp.Id)
                .Select(v => new EmployeeVoucherAmount(v.Currency, v.VoucherType, v.Amount, v.SettlementCurrency, v.SettlementAmount, v.AppliedAmount));
            var dual = EmployeeBalanceHelper.ComputeAdvanceBalances(emp.OpeningBalance, emp.OpeningBalanceCurrency, empVouchers);
            var advance = currency == AccountingCurrency.USD ? dual.Usd : dual.Iqd;
            var schedule = schedules.FirstOrDefault(s => s.EmployeeId == emp.Id && s.Currency == currency);
            var installment = 0m;
            if (schedule is not null && IsScheduleDue(schedule, year, month))
                installment = schedule.MonthlyInstallment;

            var computed = HrPayrollCalculator.Compute(
                emp,
                emp.HrShift!,
                year,
                month,
                attendance.Where(a => a.EmployeeId == emp.Id).ToList(),
                leaves.Where(l => l.EmployeeId == emp.Id).ToList(),
                adjustments.Where(a => a.EmployeeId == emp.Id).ToList(),
                installment,
                advance);

            if (computed.NetClampedToZero)
                notes.Add($"صافي راتب {emp.Name} ثُبّت على صفر لأنه كان سالباً");

            db.HrPayrollLines.Add(new HrPayrollLine
            {
                PayrollRunId = run.Id,
                EmployeeId = emp.Id,
                Currency = currency,
                BaseSalary = emp.BaseSalary ?? 0,
                WorkingDays = computed.WorkingDays,
                DailyRate = computed.DailyRate,
                HourlyRate = computed.HourlyRate,
                OvertimeHours = computed.OvertimeHours,
                OvertimeAmount = computed.OvertimeAmount,
                BonusAmount = computed.BonusAmount,
                LateMinutes = computed.LateMinutes,
                LateDeduction = computed.LateDeduction,
                AbsenceDays = computed.AbsenceDays,
                AbsenceDeduction = computed.AbsenceDeduction,
                UnpaidLeaveDays = computed.UnpaidLeaveDays,
                UnpaidLeaveDeduction = computed.UnpaidLeaveDeduction,
                ManualDeduction = computed.ManualDeduction,
                AdvanceInstallment = computed.AdvanceInstallment,
                GrossEarnings = computed.GrossEarnings,
                NetSalary = computed.NetSalary,
                PaidAmount = 0,
                AdvanceSettled = 0,
                Status = HrPayrollCalculator.ResolveLineStatus(computed.NetSalary, 0, computed.AdvanceInstallment, 0),
                CreatedBy = _currentUser.Username,
                CreatedAt = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync(ct);
        return new HrPayrollGenerateResult
        {
            PayrollRunId = run.Id,
            Year = year,
            Month = month,
            Warnings = warnings,
            Notes = notes
        };
    }

    public async Task ApprovePayrollAsync(int year, int month, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var run = await db.HrPayrollRuns.FirstOrDefaultAsync(r => r.Year == year && r.Month == month, ct)
            ?? throw new InvalidOperationException("لا يوجد كشف رواتب لهذا الشهر");
        run.Status = HrPayrollRunStatus.Approved;
        run.ApprovedAt = DateTime.UtcNow;
        run.ApprovedBy = _currentUser.Username;
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<HrPayrollLineDto>> GetPayrollLinesAsync(int year, int month, bool unpaidOnly, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var q = db.HrPayrollLines.AsNoTracking()
            .Include(l => l.Employee)
            .Where(l => l.PayrollRun.Year == year && l.PayrollRun.Month == month);
        if (unpaidOnly)
            q = q.Where(l => l.Status != HrPayrollLineStatus.Paid);

        var lines = await q.ToListAsync(ct);
        return lines.OrderBy(l => l.Employee?.Name).Select(MapLine).ToList();
    }

    public async Task<HrPayrollKpis> GetPayrollKpisAsync(int year, int month, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var lines = await db.HrPayrollLines.AsNoTracking()
            .Where(l => l.PayrollRun.Year == year && l.PayrollRun.Month == month)
            .Select(l => new { l.NetSalary, l.PaidAmount, l.Status })
            .ToListAsync(ct);

        return new HrPayrollKpis
        {
            TotalNet = lines.Sum(l => l.NetSalary),
            TotalPaid = lines.Sum(l => l.PaidAmount),
            TotalRemaining = lines.Sum(l => Math.Max(0, l.NetSalary - l.PaidAmount)),
            UnpaidEmployeeCount = lines.Count(l => l.Status != HrPayrollLineStatus.Paid)
        };
    }

    public async Task<IReadOnlyList<HrPayrollDayDetail>> GetPayrollDayDetailsAsync(int payrollLineId, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var line = await db.HrPayrollLines.AsNoTracking()
            .Include(l => l.PayrollRun)
            .Include(l => l.Employee).ThenInclude(e => e.HrShift)
            .FirstOrDefaultAsync(l => l.Id == payrollLineId, ct)
            ?? throw new InvalidOperationException("سطر الراتب غير موجود");
        if (line.Employee.HrShift is null)
            return [];

        var year = line.PayrollRun.Year;
        var month = line.PayrollRun.Month;
        var from = new DateTime(year, month, 1);
        var to = from.AddMonths(1).AddDays(-1);
        var attendance = await db.HrAttendanceRecords.AsNoTracking()
            .Where(a => a.EmployeeId == line.EmployeeId && a.Date >= from && a.Date <= to).ToListAsync(ct);
        var leaves = await db.HrLeaves.AsNoTracking()
            .Where(l => l.EmployeeId == line.EmployeeId && l.FromDate <= to && l.ToDate >= from).ToListAsync(ct);
        var adjustments = await db.HrAdjustments.AsNoTracking()
            .Where(a => a.EmployeeId == line.EmployeeId && a.Year == year && a.Month == month).ToListAsync(ct);

        var computed = HrPayrollCalculator.Compute(
            line.Employee, line.Employee.HrShift, year, month, attendance, leaves, adjustments, line.AdvanceInstallment, line.AdvanceInstallment);
        return computed.Days;
    }

    public async Task UpdatePayrollLineManualAsync(
        int lineId,
        decimal? overtimeAmount,
        decimal? bonusAmount,
        decimal? lateDeduction,
        decimal? absenceDeduction,
        decimal? unpaidLeaveDeduction,
        decimal? manualDeduction,
        decimal? advanceInstallment,
        string notes,
        CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var line = await db.HrPayrollLines.Include(l => l.PayrollRun).Include(l => l.Payments)
            .FirstOrDefaultAsync(l => l.Id == lineId, ct)
            ?? throw new InvalidOperationException("سطر الراتب غير موجود");
        if (line.Payments.Any(p => !p.IsReversed && !p.IsDeleted) || line.PaidAmount > 0 || line.AdvanceSettled > 0)
            throw new InvalidOperationException("لا يمكن التعديل بعد التسديد");
        if (line.PayrollRun.Status != HrPayrollRunStatus.Draft)
            throw new InvalidOperationException("لا يمكن التعديل بعد الاعتماد");

        if (overtimeAmount.HasValue) line.OvertimeAmount = overtimeAmount.Value;
        if (bonusAmount.HasValue) line.BonusAmount = bonusAmount.Value;
        if (lateDeduction.HasValue) line.LateDeduction = lateDeduction.Value;
        if (absenceDeduction.HasValue) line.AbsenceDeduction = absenceDeduction.Value;
        if (unpaidLeaveDeduction.HasValue) line.UnpaidLeaveDeduction = unpaidLeaveDeduction.Value;
        if (manualDeduction.HasValue) line.ManualDeduction = manualDeduction.Value;
        if (advanceInstallment.HasValue) line.AdvanceInstallment = advanceInstallment.Value;

        line.GrossEarnings = AccountingCurrencyHelper.NormalizeAmount(line.BaseSalary + line.OvertimeAmount + line.BonusAmount, line.Currency);
        var net = line.GrossEarnings - line.LateDeduction - line.AbsenceDeduction - line.UnpaidLeaveDeduction - line.ManualDeduction - line.AdvanceInstallment;
        line.NetSalary = AccountingCurrencyHelper.NormalizeAmount(Math.Max(0, net), line.Currency);
        line.IsManuallyEdited = true;
        line.Notes = string.IsNullOrWhiteSpace(line.Notes) ? notes : line.Notes + " | " + notes;
        line.Status = HrPayrollCalculator.ResolveLineStatus(line.NetSalary, line.PaidAmount, line.AdvanceInstallment, line.AdvanceSettled);
        line.UpdatedAt = DateTime.UtcNow;
        line.UpdatedBy = _currentUser.Username;
        await db.SaveChangesAsync(ct);
    }

    public async Task PayAsync(HrPayRequest request, CancellationToken ct = default)
    {
        await PayCoreAsync(request, ct);
    }

    public async Task PayBulkAsync(IReadOnlyList<int> payrollLineIds, int cashBoxId, DateTime date, CancellationToken ct = default)
    {
        foreach (var id in payrollLineIds)
        {
            await using var db = await _contextFactory.CreateDbContextAsync(ct);
            var line = await db.HrPayrollLines.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct)
                ?? throw new InvalidOperationException("سطر الراتب غير موجود");
            var remaining = Math.Max(0, line.NetSalary - line.PaidAmount);
            var settleOnly = remaining <= 0 && line.AdvanceInstallment > line.AdvanceSettled;
            await PayCoreAsync(new HrPayRequest
            {
                PayrollLineId = id,
                CashBoxId = cashBoxId,
                Date = date,
                Amount = remaining,
                SettleAdvanceOnly = settleOnly
            }, ct);
        }
    }

    public async Task ReversePaymentAsync(int paymentId, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var payment = await db.HrPayrollPayments
                .Include(p => p.PayrollLine)
                .FirstOrDefaultAsync(p => p.Id == paymentId, ct)
                ?? throw new InvalidOperationException("دفعة الراتب غير موجودة");
            if (payment.IsReversed)
                return;

            await _periodLock.EnsureDateAllowedAsync(payment.Date, ct);
            var username = _currentUser.Username;

            var expense = await db.Expenses.FirstOrDefaultAsync(e => e.Id == payment.ExpenseId, ct)
                ?? throw new InvalidOperationException("مصروف الراتب غير موجود");
            var cashBox = await db.CashBoxes.FirstOrDefaultAsync(c => c.Id == payment.CashBoxId, ct)
                ?? throw new InvalidOperationException("القاصة غير موجودة");

            cashBox.Balance += expense.Amount;
            cashBox.UpdatedBy = username;
            cashBox.UpdatedAt = DateTime.UtcNow;
            expense.MarkSoftDeleted(username);

            if (payment.AdvanceReceiptVoucherId is int voucherId)
            {
                var voucher = await db.Vouchers.FirstOrDefaultAsync(v => v.Id == voucherId, ct)
                    ?? throw new InvalidOperationException("سند استقطاع السلفة غير موجود");
                cashBox.Balance -= voucher.Amount;
                voucher.MarkSoftDeleted(username);
            }

            payment.IsReversed = true;
            payment.UpdatedAt = DateTime.UtcNow;
            payment.UpdatedBy = username;

            var line = payment.PayrollLine;
            line.PaidAmount = Math.Max(0, line.PaidAmount - payment.Amount);
            line.AdvanceSettled = Math.Max(0, line.AdvanceSettled - payment.AdvanceSettledAmount);
            line.Status = HrPayrollCalculator.ResolveLineStatus(line.NetSalary, line.PaidAmount, line.AdvanceInstallment, line.AdvanceSettled);
            line.UpdatedAt = DateTime.UtcNow;
            line.UpdatedBy = username;

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<IReadOnlyList<HrPayrollPayment>> GetLinePaymentsAsync(int payrollLineId, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        return await db.HrPayrollPayments.AsNoTracking()
            .Where(p => p.PayrollLineId == payrollLineId && !p.IsReversed)
            .OrderBy(p => p.Date)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<HrPayrollPayment>> GetEmployeePayrollPaymentsAsync(int employeeId, DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        var q = db.HrPayrollPayments.AsNoTracking()
            .Include(p => p.PayrollLine)
            .Where(p => p.PayrollLine.EmployeeId == employeeId && !p.IsReversed);
        if (from.HasValue) q = q.Where(p => p.Date >= from.Value.Date);
        if (to.HasValue) q = q.Where(p => p.Date <= to.Value.Date);
        return await q.OrderBy(p => p.Date).ToListAsync(ct);
    }

    public async Task<CashBox?> GetCashBoxAsync(int cashBoxId, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        return await db.CashBoxes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cashBoxId, ct);
    }

    public async Task<IReadOnlyList<HrAttendanceSummaryRow>> GetAttendanceSummaryAsync(int year, int month, CancellationToken ct = default)
    {
        var from = new DateTime(year, month, 1);
        return await GetAttendanceSummaryRangeAsync(from, from.AddMonths(1).AddDays(-1), ct);
    }

    public async Task<IReadOnlyList<HrAttendanceSummaryRow>> GetAttendanceSummaryRangeAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        from = from.Date;
        to = to.Date;
        var employees = await db.Employees.AsNoTracking().Where(e => e.IsActive).Select(e => new { e.Id, e.Name }).ToListAsync(ct);
        var attendance = await db.HrAttendanceRecords.AsNoTracking()
            .Where(a => a.Date >= from && a.Date <= to)
            .Select(a => new { a.EmployeeId, a.Status, a.LateMinutes, a.OvertimeMinutes })
            .ToListAsync(ct);
        var leaves = await db.HrLeaves.AsNoTracking()
            .Where(l => l.Status == HrLeaveStatus.Approved && l.FromDate <= to && l.ToDate >= from)
            .Select(l => new { l.EmployeeId, l.FromDate, l.ToDate })
            .ToListAsync(ct);

        return employees.Select(emp =>
        {
            var rows = attendance.Where(a => a.EmployeeId == emp.Id).ToList();
            var leaveDays = 0;
            foreach (var leave in leaves.Where(l => l.EmployeeId == emp.Id))
            {
                var start = leave.FromDate.Date < from ? from : leave.FromDate.Date;
                var end = leave.ToDate.Date > to ? to : leave.ToDate.Date;
                leaveDays += (end - start).Days + 1;
            }

            return new HrAttendanceSummaryRow
            {
                EmployeeId = emp.Id,
                EmployeeName = emp.Name,
                PresentDays = rows.Count(r => r.Status is HrAttendanceStatus.Present or HrAttendanceStatus.Late),
                LateCount = rows.Count(r => r.LateMinutes > 0),
                LateMinutes = rows.Sum(r => r.LateMinutes),
                AbsenceDays = rows.Count(r => r.Status == HrAttendanceStatus.Absent),
                LeaveDays = leaveDays,
                OvertimeHours = rows.Sum(r => r.OvertimeMinutes) / 60m
            };
        }).ToList();
    }

    public async Task<IReadOnlyList<HrPayrollReportRow>> GetPayrollReportAsync(int year, int month, CancellationToken ct = default)
    {
        var lines = await GetPayrollLinesAsync(year, month, false, ct);
        return lines.Select(l => new HrPayrollReportRow
        {
            EmployeeId = l.EmployeeId,
            EmployeeName = l.EmployeeName,
            NetSalary = l.NetSalary,
            PaidAmount = l.PaidAmount,
            Remaining = l.Remaining,
            Status = l.Status,
            StatusLabel = l.StatusLabel
        }).ToList();
    }

    public async Task<IReadOnlyList<HrAdvanceReportRow>> GetAdvanceReportAsync(CancellationToken ct = default)
    {
        var overview = await GetAdvanceOverviewAsync(ct);
        return overview.Select(o => new HrAdvanceReportRow
        {
            EmployeeName = o.EmployeeName,
            RemainingAdvance = o.AdvanceBalance,
            MonthlyInstallment = o.MonthlyInstallment ?? 0,
            Currency = o.Currency
        }).ToList();
    }

    public async Task<bool> IsExpenseLinkedToPayrollAsync(int expenseId, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        return await db.HrPayrollPayments.IgnoreQueryFilters()
            .AnyAsync(p => p.ExpenseId == expenseId && !p.IsReversed && !p.IsDeleted, ct);
    }

    public async Task<bool> IsVoucherLinkedToPayrollAsync(int voucherId, CancellationToken ct = default)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        return await db.HrPayrollPayments.IgnoreQueryFilters()
            .AnyAsync(p => p.AdvanceReceiptVoucherId == voucherId && !p.IsReversed && !p.IsDeleted, ct);
    }

    private async Task PayCoreAsync(HrPayRequest request, CancellationToken ct)
    {
        await _periodLock.EnsureDateAllowedAsync(request.Date, ct);
        await using var db = await _contextFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var line = await db.HrPayrollLines.Include(l => l.PayrollRun).Include(l => l.Employee)
                .FirstOrDefaultAsync(l => l.Id == request.PayrollLineId, ct)
                ?? throw new InvalidOperationException("سطر الراتب غير موجود");

            var remaining = Math.Max(0, line.NetSalary - line.PaidAmount);
            var payAmount = request.SettleAdvanceOnly ? 0 : AccountingCurrencyHelper.NormalizeAmount(request.Amount, line.Currency);
            if (!request.SettleAdvanceOnly)
            {
                if (payAmount <= 0)
                    throw new InvalidOperationException("مبلغ التسديد يجب أن يكون أكبر من صفر");
                if (payAmount > remaining)
                    throw new InvalidOperationException("المبلغ أكبر من المتبقي");
            }
            else if (remaining > 0)
            {
                throw new InvalidOperationException("تسوية الاستقطاع متاحة عندما يكون الصافي صفراً أو المتبقي صفراً");
            }

            var installmentDue = Math.Max(0, line.AdvanceInstallment - line.AdvanceSettled);
            var settleAdvance = installmentDue > 0 && (line.AdvanceSettled <= 0 || request.SettleAdvanceOnly);
            var advanceAmount = settleAdvance ? installmentDue : 0m;

            var cashBox = await db.CashBoxes.FirstOrDefaultAsync(c => c.Id == request.CashBoxId, ct)
                ?? throw new InvalidOperationException("القاصة غير موجودة");
            AccountingCurrencyRules.EnsureSameCurrency(line.Currency, cashBox.Currency, "الراتب", "القاصة");
            var (resolvedCurrency, resolvedFx) = await MultiCurrencyFeatureGate.ApplyForWriteAsync(
                db, line.Currency, 1m, "راتب", ct);
            AccountingCurrencyRules.EnsureSameCurrency(resolvedCurrency, cashBox.Currency, "الراتب", "القاصة");

            var expenseAmount = payAmount + advanceAmount;
            if (expenseAmount <= 0)
                throw new InvalidOperationException("لا يوجد مبلغ للترحيل");
            // الصافي الخارج من القاصة = P لأن سند القبض يعيد I. يكفي رصيد بمقدار المدفوع نقداً.
            if (cashBox.Balance < payAmount)
                throw new InvalidOperationException($"رصيد القاصة غير كافٍ. الرصيد الحالي: {cashBox.Balance:N0}");

            var expenseTypeId = await EnsureSalaryExpenseTypeAsync(db, ct);

            int? receiptId = null;
            if (advanceAmount > 0)
            {
                cashBox.Balance += advanceAmount;
                var voucher = new Voucher
                {
                    VoucherType = VoucherType.Receipt,
                    EmployeeId = line.EmployeeId,
                    CashBoxId = cashBox.Id,
                    Amount = advanceAmount,
                    Date = request.Date.Date,
                    Currency = resolvedCurrency,
                    FxRate = resolvedFx,
                    Notes = $"استقطاع قسط سلفة من راتب شهر {line.PayrollRun.Month:00}/{line.PayrollRun.Year}",
                    CreatedBy = _currentUser.Username,
                    CreatedAt = DateTime.UtcNow,
                    VoucherNumber = await NextVoucherNumberAsync(db, VoucherType.Receipt, ct)
                };
                db.Vouchers.Add(voucher);
                await db.SaveChangesAsync(ct);
                receiptId = voucher.Id;
            }

            cashBox.Balance -= expenseAmount;
            cashBox.UpdatedBy = _currentUser.Username;
            cashBox.UpdatedAt = DateTime.UtcNow;

            var expense = new Expense
            {
                ExpenseTypeId = expenseTypeId,
                Amount = expenseAmount,
                Date = request.Date.Date,
                CashBoxId = cashBox.Id,
                Notes = $"راتب {line.Employee.Name} شهر {line.PayrollRun.Month:00}/{line.PayrollRun.Year}",
                Currency = resolvedCurrency,
                FxRate = resolvedFx,
                CreatedBy = _currentUser.Username,
                CreatedAt = DateTime.UtcNow
            };
            db.Expenses.Add(expense);
            await db.SaveChangesAsync(ct);

            db.HrPayrollPayments.Add(new HrPayrollPayment
            {
                PayrollLineId = line.Id,
                Amount = payAmount,
                Date = request.Date.Date,
                CashBoxId = cashBox.Id,
                Currency = resolvedCurrency,
                ExpenseId = expense.Id,
                AdvanceReceiptVoucherId = receiptId,
                AdvanceSettledAmount = advanceAmount,
                IsReversed = false,
                CreatedBy = _currentUser.Username,
                CreatedAt = DateTime.UtcNow
            });

            line.PaidAmount += payAmount;
            line.AdvanceSettled += advanceAmount;
            line.Status = HrPayrollCalculator.ResolveLineStatus(line.NetSalary, line.PaidAmount, line.AdvanceInstallment, line.AdvanceSettled);
            line.UpdatedAt = DateTime.UtcNow;
            line.UpdatedBy = _currentUser.Username;

            if (_currentUser.UserId.HasValue)
            {
                db.AuditLogs.Add(new AuditLog
                {
                    UserId = _currentUser.UserId.Value,
                    Action = AuditAction.Add,
                    EntityName = "HrPayrollPayment",
                    EntityId = line.Id,
                    NewValues = $"تسديد راتب {payAmount:N0} واستقطاع سلفة {advanceAmount:N0}",
                    Timestamp = DateTime.UtcNow,
                    CreatedBy = _currentUser.Username,
                    CreatedAt = DateTime.UtcNow
                });
            }

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private async Task<int> EnsureSalaryExpenseTypeAsync(AppDbContext db, CancellationToken ct)
    {
        var existing = await db.ExpenseTypes.FirstOrDefaultAsync(t => t.Name == "رواتب", ct);
        if (existing is not null)
            return existing.Id;

        var created = new ExpenseType
        {
            Name = "رواتب",
            CreatedBy = _currentUser.Username,
            CreatedAt = DateTime.UtcNow
        };
        db.ExpenseTypes.Add(created);
        await db.SaveChangesAsync(ct);
        return created.Id;
    }

    private static async Task<string> NextVoucherNumberAsync(AppDbContext db, VoucherType type, CancellationToken ct)
    {
        var branchId = db.CurrentBranchIdForFilter;
        if (branchId <= 0)
            throw new InvalidOperationException("يجب اختيار فرع قبل توليد رقم السند.");

        var prefix = type == VoucherType.Receipt ? "RCV" : "VCH";
        var numbers = await db.Vouchers.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.BranchId == branchId && v.VoucherType == type && v.VoucherNumber.StartsWith(prefix + "-"))
            .Select(v => v.VoucherNumber)
            .ToListAsync(ct);

        var max = 0;
        foreach (var number in numbers)
        {
            var parts = number.Split('-');
            if (parts.Length >= 2 && int.TryParse(parts[^1], out var n) && n > max)
                max = n;
        }

        return $"{prefix}-{(max + 1):00000}";
    }

    private static bool IsScheduleDue(HrAdvanceSchedule schedule, int year, int month) =>
        year > schedule.StartYear || (year == schedule.StartYear && month >= schedule.StartMonth);

    private static string BuildDeductionSummary(HrPayrollLine l)
    {
        var parts = new List<string>();
        if (l.LateMinutes > 0) parts.Add($"تأخير {l.LateMinutes}د");
        if (l.AbsenceDays > 0) parts.Add($"غياب {l.AbsenceDays:0.##}ي");
        if (l.UnpaidLeaveDays > 0) parts.Add($"إجازة {l.UnpaidLeaveDays:0.##}ي");
        if (l.ManualDeduction > 0) parts.Add($"خصم {l.ManualDeduction:N0}");
        if (l.AdvanceInstallment > 0) parts.Add($"سلفة {l.AdvanceInstallment:N0}");
        return parts.Count == 0 ? "—" : string.Join(" + ", parts);
    }

    private static async Task EnsureLeaveNotLockedAsync(AppDbContext db, DateTime from, DateTime to, CancellationToken ct)
    {
        var start = new DateTime(from.Year, from.Month, 1);
        var end = new DateTime(to.Year, to.Month, 1);
        for (var month = start; month <= end; month = month.AddMonths(1))
        {
            var locked = await db.HrPayrollRuns.AsNoTracking().AnyAsync(r =>
                r.Year == month.Year && r.Month == month.Month
                && (r.Status == HrPayrollRunStatus.Approved || r.Status == HrPayrollRunStatus.Closed), ct);
            if (locked)
                throw new InvalidOperationException("لا يمكن تعديل أو حذف إجازة دخلت بكشف رواتب معتمد");
        }
    }

    private static HrPayrollLineDto MapLine(HrPayrollLine l) => new()
    {
        Id = l.Id,
        EmployeeId = l.EmployeeId,
        EmployeeName = l.Employee?.Name ?? string.Empty,
        Currency = l.Currency,
        BaseSalary = l.BaseSalary,
        OvertimeAmount = l.OvertimeAmount,
        BonusAmount = l.BonusAmount,
        LateDeduction = l.LateDeduction,
        AbsenceDeduction = l.AbsenceDeduction,
        UnpaidLeaveDeduction = l.UnpaidLeaveDeduction,
        ManualDeduction = l.ManualDeduction,
        AdvanceInstallment = l.AdvanceInstallment,
        DeductionSummary = BuildDeductionSummary(l),
        NetSalary = l.NetSalary,
        PaidAmount = l.PaidAmount,
        Remaining = Math.Max(0, l.NetSalary - l.PaidAmount),
        AdvanceSettled = l.AdvanceSettled,
        Status = l.Status,
        StatusLabel = HrPayrollCalculator.LineStatusLabel(l.Status),
        IsManuallyEdited = l.IsManuallyEdited,
        Notes = l.Notes
    };
}
