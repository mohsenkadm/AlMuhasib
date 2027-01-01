using Microsoft.EntityFrameworkCore.Migrations;
using AlMuhasib.Infrastructure.Data;

#nullable disable

namespace AlMuhasib.Infrastructure.Data.Migrations;

/// <summary>جداول الموارد البشرية وأعمدة اختيارية على الموظفين. إضافة فقط وقابلة لإعادة التشغيل.</summary>
public partial class AddHrModule : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Idempotent SQL: safe if schema repair already created HR tables/columns.
        migrationBuilder.Sql(HrSchema.EnsureSql);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(name: "FK_Employees_HrShifts_HrShiftId", table: "Employees");
        migrationBuilder.DropTable(name: "HrPayrollPayments");
        migrationBuilder.DropTable(name: "HrPayrollLines");
        migrationBuilder.DropTable(name: "HrPayrollRuns");
        migrationBuilder.DropTable(name: "HrAdvanceSchedules");
        migrationBuilder.DropTable(name: "HrAdjustments");
        migrationBuilder.DropTable(name: "HrLeaves");
        migrationBuilder.DropTable(name: "HrAttendanceRecords");
        migrationBuilder.DropTable(name: "HrShifts");
        migrationBuilder.DropIndex(name: "IX_Employees_FingerprintCode", table: "Employees");
        migrationBuilder.DropIndex(name: "IX_Employees_HrShiftId", table: "Employees");
        migrationBuilder.DropColumn(name: "BaseSalary", table: "Employees");
        migrationBuilder.DropColumn(name: "EmploymentEndDate", table: "Employees");
        migrationBuilder.DropColumn(name: "FingerprintCode", table: "Employees");
        migrationBuilder.DropColumn(name: "HrShiftId", table: "Employees");
        migrationBuilder.DropColumn(name: "SalaryCurrency", table: "Employees");
    }
}
