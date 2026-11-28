using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AlMuhasib.Cloud.Infrastructure.Data;

#nullable disable

namespace AlMuhasib.Cloud.Infrastructure.Migrations;

[DbContext(typeof(CloudDbContext))]
[Migration("20261128224500_MoveCloudPosColorToCategoryAndAddShowInCashier")]
public partial class MoveCloudPosColorToCategoryAndAddShowInCashier : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF COL_LENGTH(N'dbo.Categories', N'ShowInCashier') IS NULL
            BEGIN
                ALTER TABLE [dbo].[Categories]
                ADD [ShowInCashier] bit NOT NULL
                    CONSTRAINT [DF_CloudCategories_ShowInCashier] DEFAULT (1);
            END

            IF COL_LENGTH(N'dbo.Categories', N'PosColorKey') IS NULL
            BEGIN
                ALTER TABLE [dbo].[Categories]
                ADD [PosColorKey] nvarchar(32) NULL;
            END

            IF COL_LENGTH(N'dbo.Products', N'PosColorKey') IS NOT NULL
            BEGIN
                ALTER TABLE [dbo].[Products] DROP COLUMN [PosColorKey];
            END
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF COL_LENGTH(N'dbo.Categories', N'PosColorKey') IS NOT NULL
                ALTER TABLE [dbo].[Categories] DROP COLUMN [PosColorKey];

            IF COL_LENGTH(N'dbo.Categories', N'ShowInCashier') IS NOT NULL
            BEGIN
                DECLARE @df sysname;
                SELECT @df = dc.name
                FROM sys.default_constraints dc
                INNER JOIN sys.columns c ON c.default_object_id = dc.object_id
                WHERE dc.parent_object_id = OBJECT_ID(N'dbo.Categories')
                  AND c.name = N'ShowInCashier';
                IF @df IS NOT NULL
                    EXEC(N'ALTER TABLE [dbo].[Categories] DROP CONSTRAINT [' + @df + N']');
                ALTER TABLE [dbo].[Categories] DROP COLUMN [ShowInCashier];
            END

            IF COL_LENGTH(N'dbo.Products', N'PosColorKey') IS NULL
            BEGIN
                ALTER TABLE [dbo].[Products]
                ADD [PosColorKey] nvarchar(32) NULL;
            END
            """);
    }
}
