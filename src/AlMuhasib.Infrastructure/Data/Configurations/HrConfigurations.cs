using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlMuhasib.Infrastructure.Data.Configurations;

public class HrShiftConfiguration : IEntityTypeConfiguration<HrShift>
{
    public void Configure(EntityTypeBuilder<HrShift> builder)
    {
        builder.ToTable("HrShifts");
        builder.Property(x => x.Name).IsRequired().HasMaxLength(120);
        builder.Property(x => x.OvertimeMultiplier).HasPrecision(18, 2);
        builder.Property(x => x.LateDeductionMode).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.AbsenceDeductionMode).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(x => x.Name);
        builder.HasIndex(x => x.IsActive);
    }
}

public class HrAttendanceRecordConfiguration : IEntityTypeConfiguration<HrAttendanceRecord>
{
    public void Configure(EntityTypeBuilder<HrAttendanceRecord> builder)
    {
        builder.ToTable("HrAttendanceRecords");
        builder.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.EmployeeId, x.Date });
        builder.HasIndex(x => new { x.EmployeeId, x.Date })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("IX_HrAttendanceRecords_EmployeeId_Date_Active");
    }
}

public class HrLeaveConfiguration : IEntityTypeConfiguration<HrLeave>
{
    public void Configure(EntityTypeBuilder<HrLeave> builder)
    {
        builder.ToTable("HrLeaves");
        builder.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.DecidedBy).HasMaxLength(100);
        builder.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.EmployeeId, x.FromDate, x.ToDate });
        builder.HasIndex(x => x.Status);
    }
}

public class HrAdjustmentConfiguration : IEntityTypeConfiguration<HrAdjustment>
{
    public void Configure(EntityTypeBuilder<HrAdjustment> builder)
    {
        builder.ToTable("HrAdjustments");
        builder.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Hours).HasPrecision(18, 2);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.EmployeeId, x.Year, x.Month });
    }
}

public class HrAdvanceScheduleConfiguration : IEntityTypeConfiguration<HrAdvanceSchedule>
{
    public void Configure(EntityTypeBuilder<HrAdvanceSchedule> builder)
    {
        builder.ToTable("HrAdvanceSchedules");
        builder.Property(x => x.Currency).HasConversion<string>().HasMaxLength(10);
        builder.Property(x => x.MonthlyInstallment).HasPrecision(18, 2);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.EmployeeId, x.Currency, x.IsActive });
    }
}

public class HrPayrollRunConfiguration : IEntityTypeConfiguration<HrPayrollRun>
{
    public void Configure(EntityTypeBuilder<HrPayrollRun> builder)
    {
        builder.ToTable("HrPayrollRuns");
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.ApprovedBy).HasMaxLength(100);
        builder.HasIndex(x => new { x.Year, x.Month });
        builder.HasIndex(x => new { x.Year, x.Month, x.BranchId })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("IX_HrPayrollRuns_Year_Month_Branch_Active");
    }
}

public class HrPayrollLineConfiguration : IEntityTypeConfiguration<HrPayrollLine>
{
    public void Configure(EntityTypeBuilder<HrPayrollLine> builder)
    {
        builder.ToTable("HrPayrollLines");
        builder.Property(x => x.Currency).HasConversion<string>().HasMaxLength(10);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        foreach (var p in new[]
                 {
                     nameof(HrPayrollLine.BaseSalary), nameof(HrPayrollLine.DailyRate), nameof(HrPayrollLine.HourlyRate),
                     nameof(HrPayrollLine.OvertimeHours), nameof(HrPayrollLine.OvertimeAmount), nameof(HrPayrollLine.BonusAmount),
                     nameof(HrPayrollLine.LateDeduction), nameof(HrPayrollLine.AbsenceDays), nameof(HrPayrollLine.AbsenceDeduction),
                     nameof(HrPayrollLine.UnpaidLeaveDays), nameof(HrPayrollLine.UnpaidLeaveDeduction), nameof(HrPayrollLine.ManualDeduction),
                     nameof(HrPayrollLine.AdvanceInstallment), nameof(HrPayrollLine.GrossEarnings), nameof(HrPayrollLine.NetSalary),
                     nameof(HrPayrollLine.PaidAmount), nameof(HrPayrollLine.AdvanceSettled)
                 })
        {
            builder.Property(p).HasPrecision(18, 2);
        }

        builder.HasOne(x => x.PayrollRun).WithMany(r => r.Lines).HasForeignKey(x => x.PayrollRunId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.PayrollRunId, x.EmployeeId });
    }
}

public class HrPayrollPaymentConfiguration : IEntityTypeConfiguration<HrPayrollPayment>
{
    public void Configure(EntityTypeBuilder<HrPayrollPayment> builder)
    {
        builder.ToTable("HrPayrollPayments");
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.AdvanceSettledAmount).HasPrecision(18, 2);
        builder.Property(x => x.Currency).HasConversion<string>().HasMaxLength(10);
        builder.HasOne(x => x.PayrollLine).WithMany(l => l.Payments).HasForeignKey(x => x.PayrollLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Expense).WithMany().HasForeignKey(x => x.ExpenseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.AdvanceReceiptVoucher).WithMany().HasForeignKey(x => x.AdvanceReceiptVoucherId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.CashBox).WithMany().HasForeignKey(x => x.CashBoxId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.ExpenseId);
        builder.HasIndex(x => x.AdvanceReceiptVoucherId);
        builder.HasIndex(x => x.PayrollLineId);
    }
}
