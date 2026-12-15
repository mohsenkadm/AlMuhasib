using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AlMuhasib.Infrastructure.Data;

#nullable disable

namespace AlMuhasib.Infrastructure.Data.Migrations;

/// <summary>سجل ملاحظات ومتابعات الزبائن في القاعدة المشتركة.</summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261206223000_AddCustomerFollowUps")]
public partial class AddCustomerFollowUps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(CustomerFollowUpSchema.EnsureSql);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF OBJECT_ID(N'dbo.CustomerFollowUps', N'U') IS NOT NULL
                DROP TABLE [dbo].[CustomerFollowUps];
            """);
    }
}
