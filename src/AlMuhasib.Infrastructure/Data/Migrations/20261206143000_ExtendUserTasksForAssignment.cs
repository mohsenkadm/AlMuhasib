using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using AlMuhasib.Infrastructure.Data;

#nullable disable

namespace AlMuhasib.Infrastructure.Data.Migrations;

/// <summary>
/// يوسّع جدول المهام الحالي: تكليف متعدد، أولوية، ربط، تذكير، تعليقات، مرفقات، وإشعارات.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261206143000_ExtendUserTasksForAssignment")]
public partial class ExtendUserTasksForAssignment : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var sql in UserTaskSchema.Statements)
            migrationBuilder.Sql(sql);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF OBJECT_ID(N'dbo.UserTaskNotices', N'U') IS NOT NULL DROP TABLE [dbo].[UserTaskNotices];
            IF OBJECT_ID(N'dbo.UserTaskAttachments', N'U') IS NOT NULL DROP TABLE [dbo].[UserTaskAttachments];
            IF OBJECT_ID(N'dbo.UserTaskActivities', N'U') IS NOT NULL DROP TABLE [dbo].[UserTaskActivities];
            IF OBJECT_ID(N'dbo.UserTaskAssignees', N'U') IS NOT NULL DROP TABLE [dbo].[UserTaskAssignees];
            """);
    }
}
