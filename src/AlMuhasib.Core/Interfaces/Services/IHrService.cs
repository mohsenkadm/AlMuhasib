using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Helpers;
using AlMuhasib.Core.Models.Hr;

namespace AlMuhasib.Core.Interfaces.Services;

public interface IHrService
{
    Task<IReadOnlyList<HrShift>> GetShiftsAsync(CancellationToken ct = default);
    Task<HrShift> SaveShiftAsync(HrShift shift, CancellationToken ct = default);
    Task DeleteShiftAsync(int id, CancellationToken ct = default);
    Task AssignShiftAsync(IReadOnlyList<int> employeeIds, int? shiftId, CancellationToken ct = default);
    Task<IReadOnlyList<Employee>> GetEmployeesForHrAsync(CancellationToken ct = default);

    Task<IReadOnlyList<HrAttendanceDayRow>> GetAttendanceDayAsync(DateTime date, CancellationToken ct = default);
    Task<IReadOnlyList<HrAttendanceDayRow>> GetAttendanceRangeAsync(DateTime from, DateTime to, CancellationToken ct = default);
    Task SaveAttendanceAsync(DateTime date, IReadOnlyList<HrAttendanceDayRow> rows, HrAttendanceSource source, CancellationToken ct = default);
    Task ClearAttendanceAsync(DateTime date, int employeeId, CancellationToken ct = default);
    Task MarkAllPresentAsync(DateTime date, CancellationToken ct = default);
    Task<int> CopyAttendanceFromDateAsync(DateTime sourceDate, DateTime targetDate, CancellationToken ct = default);
    Task<IReadOnlyList<HrImportPunchRow>> PreviewImportAsync(IReadOnlyList<(string Identity, DateTime Date, DateTime Time)> punches, CancellationToken ct = default);
    Task<IReadOnlyList<HrImportDayPreviewRow>> PreviewGroupedImportAsync(IReadOnlyList<(string Identity, DateTime Date, DateTime Time)> punches, CancellationToken ct = default);
    Task<int> CommitImportAsync(IReadOnlyList<HrImportPunchRow> rows, CancellationToken ct = default);
    Task<int> CommitGroupedImportAsync(IReadOnlyList<HrImportDayPreviewRow> rows, CancellationToken ct = default);

    Task<IReadOnlyList<HrLeave>> GetLeavesAsync(int? employeeId, int? year, int? month, HrLeaveStatus? status, CancellationToken ct = default);
    Task<HrLeave> SaveLeaveAsync(HrLeave leave, CancellationToken ct = default);
    Task DecideLeaveAsync(int leaveId, bool approve, CancellationToken ct = default);
    Task DeleteLeaveAsync(int leaveId, CancellationToken ct = default);
    Task<(int PaidDays, int UnpaidDays, int SickDays)> GetEmployeeYearLeaveSummaryAsync(int employeeId, int year, CancellationToken ct = default);

    Task<IReadOnlyList<HrAdjustment>> GetAdjustmentsAsync(int year, int month, int? employeeId, CancellationToken ct = default);
    Task<HrAdjustment> SaveAdjustmentAsync(HrAdjustment adjustment, CancellationToken ct = default);
    Task DeleteAdjustmentAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<HrAdvanceOverviewRow>> GetAdvanceOverviewAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Voucher>> GetEmployeeAdvanceVouchersAsync(int employeeId, CancellationToken ct = default);
    Task<HrAdvanceSchedule> SaveAdvanceScheduleAsync(HrAdvanceSchedule schedule, CancellationToken ct = default);

    Task<HrPayrollRun?> GetPayrollRunAsync(int year, int month, CancellationToken ct = default);
    Task<HrPayrollGenerateResult> GeneratePayrollAsync(int year, int month, IReadOnlyList<int>? employeeIds, CancellationToken ct = default);
    Task ApprovePayrollAsync(int year, int month, CancellationToken ct = default);
    Task<IReadOnlyList<HrPayrollLineDto>> GetPayrollLinesAsync(int year, int month, bool unpaidOnly, CancellationToken ct = default);
    Task<HrPayrollKpis> GetPayrollKpisAsync(int year, int month, CancellationToken ct = default);
    Task<IReadOnlyList<HrPayrollDayDetail>> GetPayrollDayDetailsAsync(int payrollLineId, CancellationToken ct = default);
    Task UpdatePayrollLineManualAsync(int lineId, decimal? overtimeAmount, decimal? bonusAmount, decimal? lateDeduction, decimal? absenceDeduction, decimal? unpaidLeaveDeduction, decimal? manualDeduction, decimal? advanceInstallment, string notes, CancellationToken ct = default);

    Task PayAsync(HrPayRequest request, CancellationToken ct = default);
    Task PayBulkAsync(IReadOnlyList<int> payrollLineIds, int cashBoxId, DateTime date, CancellationToken ct = default);
    Task ReversePaymentAsync(int paymentId, CancellationToken ct = default);
    Task<IReadOnlyList<HrPayrollPayment>> GetLinePaymentsAsync(int payrollLineId, CancellationToken ct = default);
    Task<IReadOnlyList<HrPayrollPayment>> GetEmployeePayrollPaymentsAsync(int employeeId, DateTime? from, DateTime? to, CancellationToken ct = default);
    Task<CashBox?> GetCashBoxAsync(int cashBoxId, CancellationToken ct = default);

    Task<IReadOnlyList<HrAttendanceSummaryRow>> GetAttendanceSummaryAsync(int year, int month, CancellationToken ct = default);
    Task<IReadOnlyList<HrAttendanceSummaryRow>> GetAttendanceSummaryRangeAsync(DateTime from, DateTime to, CancellationToken ct = default);
    Task<IReadOnlyList<HrPayrollReportRow>> GetPayrollReportAsync(int year, int month, CancellationToken ct = default);
    Task<IReadOnlyList<HrAdvanceReportRow>> GetAdvanceReportAsync(CancellationToken ct = default);

    Task<bool> IsExpenseLinkedToPayrollAsync(int expenseId, CancellationToken ct = default);
    Task<bool> IsVoucherLinkedToPayrollAsync(int voucherId, CancellationToken ct = default);
}
