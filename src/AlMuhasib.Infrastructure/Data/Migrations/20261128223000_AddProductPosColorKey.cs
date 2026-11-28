using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AlMuhasib.Infrastructure.Data;

#nullable disable

namespace AlMuhasib.Infrastructure.Data.Migrations;

/// <summary>عمود لون بطاقة الصنف في شاشة الكاشير (اختياري).</summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261128223000_AddProductPosColorKey")]
public partial class AddProductPosColorKey : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF COL_LENGTH(N'dbo.Products', N'PosColorKey') IS NULL
            BEGIN
                ALTER TABLE [dbo].[Products]
                ADD [PosColorKey] nvarchar(32) NULL;
            END
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF COL_LENGTH(N'dbo.Products', N'PosColorKey') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[Products] DROP COLUMN [PosColorKey];
            END
            """);
    }
}
