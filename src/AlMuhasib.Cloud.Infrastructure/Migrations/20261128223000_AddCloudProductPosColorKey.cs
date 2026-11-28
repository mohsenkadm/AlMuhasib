using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AlMuhasib.Cloud.Infrastructure.Data;

#nullable disable

namespace AlMuhasib.Cloud.Infrastructure.Migrations;

/// <summary>عمود لون بطاقة الصنف في الكاشير على السحابة.</summary>
[DbContext(typeof(CloudDbContext))]
[Migration("20261128223000_AddCloudProductPosColorKey")]
public partial class AddCloudProductPosColorKey : Migration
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
