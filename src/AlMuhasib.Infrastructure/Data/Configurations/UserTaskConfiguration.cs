using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlMuhasib.Infrastructure.Data.Configurations;

public class UserTaskConfiguration : IEntityTypeConfiguration<UserTask>
{
    public void Configure(EntityTypeBuilder<UserTask> builder)
    {
        builder.ToTable("UserTasks");

        builder.Property(t => t.Title)
            .IsRequired()
            .HasMaxLength(300);

        builder.Property(t => t.Details)
            .HasMaxLength(2000);

        builder.Property(t => t.Status)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(t => t.Priority)
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(UserTaskPriority.Normal);

        builder.Property(t => t.Recurrence)
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(UserTaskRecurrence.None);

        builder.Property(t => t.LinkKind)
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(UserTaskLinkKind.None);

        builder.Property(t => t.OperationReference)
            .HasMaxLength(300);

        builder.Property(t => t.LinkLabel)
            .HasMaxLength(300);

        builder.Property(t => t.ProgressPercent)
            .HasDefaultValue(0);

        builder.Property(t => t.ReminderLeadDays)
            .HasDefaultValue(1);

        builder.HasOne(t => t.User)
            .WithMany(u => u.Tasks)
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(t => t.AssignedByUser)
            .WithMany()
            .HasForeignKey(t => t.AssignedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(t => new { t.UserId, t.IsDeleted });
        builder.HasIndex(t => new { t.AssignedByUserId, t.IsDeleted });
        builder.HasIndex(t => new { t.UserId, t.Status });
        builder.HasIndex(t => t.DueDate);
        builder.HasIndex(t => t.NextReminderAt);
    }
}

public class UserTaskAssigneeConfiguration : IEntityTypeConfiguration<UserTaskAssignee>
{
    public void Configure(EntityTypeBuilder<UserTaskAssignee> builder)
    {
        builder.ToTable("UserTaskAssignees");

        builder.HasOne(a => a.Task)
            .WithMany(t => t.Assignees)
            .HasForeignKey(a => a.TaskId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(a => a.User)
            .WithMany()
            .HasForeignKey(a => a.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => new { a.TaskId, a.UserId })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");
    }
}

public class UserTaskActivityConfiguration : IEntityTypeConfiguration<UserTaskActivity>
{
    public void Configure(EntityTypeBuilder<UserTaskActivity> builder)
    {
        builder.ToTable("UserTaskActivities");

        builder.Property(a => a.Kind)
            .HasConversion<string>()
            .HasMaxLength(30);

        builder.Property(a => a.Message)
            .IsRequired()
            .HasMaxLength(2000);

        builder.HasOne(a => a.Task)
            .WithMany(t => t.Activities)
            .HasForeignKey(a => a.TaskId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(a => a.User)
            .WithMany()
            .HasForeignKey(a => a.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => new { a.TaskId, a.CreatedAt });
    }
}

public class UserTaskAttachmentConfiguration : IEntityTypeConfiguration<UserTaskAttachment>
{
    public void Configure(EntityTypeBuilder<UserTaskAttachment> builder)
    {
        builder.ToTable("UserTaskAttachments");

        builder.Property(a => a.FileName)
            .IsRequired()
            .HasMaxLength(260);

        builder.Property(a => a.ContentType)
            .IsRequired()
            .HasMaxLength(120);

        builder.Property(a => a.FileContent)
            .HasColumnType("varbinary(max)");

        builder.HasOne(a => a.Task)
            .WithMany(t => t.Attachments)
            .HasForeignKey(a => a.TaskId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(a => a.TaskId);
    }
}

public class UserTaskNoticeConfiguration : IEntityTypeConfiguration<UserTaskNotice>
{
    public void Configure(EntityTypeBuilder<UserTaskNotice> builder)
    {
        builder.ToTable("UserTaskNotices");

        builder.Property(n => n.Kind)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(n => n.Bucket)
            .IsRequired()
            .HasMaxLength(40);

        builder.Property(n => n.Title)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(n => n.Message)
            .IsRequired()
            .HasMaxLength(500);

        builder.HasOne(n => n.Task)
            .WithMany(t => t.Notices)
            .HasForeignKey(n => n.TaskId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(n => n.Recipient)
            .WithMany()
            .HasForeignKey(n => n.RecipientUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(n => new { n.TaskId, n.RecipientUserId, n.Kind, n.Bucket })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        builder.HasIndex(n => new { n.RecipientUserId, n.IsRead });
    }
}
