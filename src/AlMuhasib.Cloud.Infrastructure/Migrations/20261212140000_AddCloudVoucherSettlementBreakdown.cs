using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AlMuhasib.Cloud.Infrastructure.Data;

#nullable disable

namespace AlMuhasib.Cloud.Infrastructure.Migrations;

[DbContext(typeof(CloudDbContext))]
[Migration("20261212140000_AddCloudVoucherSettlementBreakdown")]
public partial class AddCloudVoucherSettlementBreakdown : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF COL_LENGTH(N'dbo.Vouchers', N'SettlementCurrency') IS NULL
                ALTER TABLE [dbo].[Vouchers] ADD [SettlementCurrency] nvarchar(10) NULL;
            IF COL_LENGTH(N'dbo.Vouchers', N'SettlementAmount') IS NULL
                ALTER TABLE [dbo].[Vouchers] ADD [SettlementAmount] decimal(18,2) NULL;
            IF COL_LENGTH(N'dbo.Vouchers', N'AppliedAmount') IS NULL
                ALTER TABLE [dbo].[Vouchers] ADD [AppliedAmount] decimal(18,2) NULL;
            IF COL_LENGTH(N'dbo.Vouchers', N'AllocationJson') IS NULL
                ALTER TABLE [dbo].[Vouchers] ADD [AllocationJson] nvarchar(max) NULL;
            """);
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
