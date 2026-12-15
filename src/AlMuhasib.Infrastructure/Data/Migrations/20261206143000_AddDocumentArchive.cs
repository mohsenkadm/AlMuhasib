using AlMuhasib.Infrastructure.Services;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AlMuhasib.Infrastructure.Data;

#nullable disable

namespace AlMuhasib.Infrastructure.Data.Migrations;

/// <summary>
/// أرشيف المستندات: بيانات وصفية في القاعدة، والملفات في مجلد مشترك.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261206143000_AddDocumentArchive")]
public partial class AddDocumentArchive : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(DocumentArchiveSchemaSql.CreateTables);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF OBJECT_ID(N'dbo.ArchivedDocuments', N'U') IS NOT NULL
                DROP TABLE [dbo].[ArchivedDocuments];
            IF OBJECT_ID(N'dbo.DocumentArchiveSettings', N'U') IS NOT NULL
                DROP TABLE [dbo].[DocumentArchiveSettings];
            """);
    }
}
