using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AlMuhasib.Infrastructure.Data;

#nullable disable

namespace AlMuhasib.Infrastructure.Data.Migrations;

/// <summary>يحفظ مبلغ التسديد والمطبق وشرائح التوزيع حتى لا يُبتلع فائض الدولار أو الدينار.</summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261212140000_AddVoucherSettlementBreakdown")]
public partial class AddVoucherSettlementBreakdown : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(VoucherSettlementSchema.EnsureSql);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF COL_LENGTH(N'dbo.Vouchers', N'AllocationJson') IS NOT NULL
                ALTER TABLE [dbo].[Vouchers] DROP COLUMN [AllocationJson];
            IF COL_LENGTH(N'dbo.Vouchers', N'AppliedAmount') IS NOT NULL
                ALTER TABLE [dbo].[Vouchers] DROP COLUMN [AppliedAmount];
            IF COL_LENGTH(N'dbo.Vouchers', N'SettlementAmount') IS NOT NULL
                ALTER TABLE [dbo].[Vouchers] DROP COLUMN [SettlementAmount];
            IF COL_LENGTH(N'dbo.Vouchers', N'SettlementCurrency') IS NOT NULL
                ALTER TABLE [dbo].[Vouchers] DROP COLUMN [SettlementCurrency];
            """);
    }
}

internal static class VoucherSettlementSchema
{
    public const string EnsureSql = """
        IF COL_LENGTH(N'dbo.Vouchers', N'SettlementCurrency') IS NULL
            ALTER TABLE [dbo].[Vouchers] ADD [SettlementCurrency] nvarchar(10) NULL;
        IF COL_LENGTH(N'dbo.Vouchers', N'SettlementAmount') IS NULL
            ALTER TABLE [dbo].[Vouchers] ADD [SettlementAmount] decimal(18,2) NULL;
        IF COL_LENGTH(N'dbo.Vouchers', N'AppliedAmount') IS NULL
            ALTER TABLE [dbo].[Vouchers] ADD [AppliedAmount] decimal(18,2) NULL;
        IF COL_LENGTH(N'dbo.Vouchers', N'AllocationJson') IS NULL
            ALTER TABLE [dbo].[Vouchers] ADD [AllocationJson] nvarchar(max) NULL;
        """;
}
