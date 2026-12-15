using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AlMuhasib.Infrastructure.Data;

#nullable disable

namespace AlMuhasib.Infrastructure.Data.Migrations;

/// <summary>
/// جدول مركزي مرن لإعدادات الميزات المشتركة بين الحاسبات على نفس قاعدة البيانات.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20260306120000_AddSharedFeatureSettings")]
public partial class AddSharedFeatureSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF OBJECT_ID(N'dbo.SharedFeatureSettings', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[SharedFeatureSettings]
                (
                    [Id] int NOT NULL,
                    [SettingsJson] nvarchar(max) NOT NULL CONSTRAINT [DF_SharedFeatureSettings_SettingsJson] DEFAULT (N'{}'),
                    [Revision] bigint NOT NULL CONSTRAINT [DF_SharedFeatureSettings_Revision] DEFAULT (0),
                    [LastModifiedMachine] nvarchar(200) NULL,
                    [SyncId] uniqueidentifier NOT NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [CreatedBy] nvarchar(max) NOT NULL,
                    [UpdatedAt] datetime2 NULL,
                    [UpdatedBy] nvarchar(max) NULL,
                    [IsDeleted] bit NOT NULL CONSTRAINT [DF_SharedFeatureSettings_IsDeleted] DEFAULT (0),
                    [DeletedAt] datetime2 NULL,
                    [DeletedBy] nvarchar(max) NULL,
                    [RowVersion] rowversion NOT NULL,
                    CONSTRAINT [PK_SharedFeatureSettings] PRIMARY KEY ([Id])
                );

                CREATE UNIQUE INDEX [IX_SharedFeatureSettings_SyncId]
                    ON [dbo].[SharedFeatureSettings] ([SyncId]);

                CREATE INDEX [IX_SharedFeatureSettings_Revision]
                    ON [dbo].[SharedFeatureSettings] ([Revision]);
            END
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF OBJECT_ID(N'dbo.SharedFeatureSettings', N'U') IS NOT NULL
                DROP TABLE [dbo].[SharedFeatureSettings];
            """);
    }
}
