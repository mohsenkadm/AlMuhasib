using AlMuhasib.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlMuhasib.Infrastructure.Data.Configurations;

public class CustomerFollowUpConfiguration : IEntityTypeConfiguration<CustomerFollowUp>
{
    public void Configure(EntityTypeBuilder<CustomerFollowUp> builder)
    {
        builder.ToTable("CustomerFollowUps");

        builder.Property(f => f.Body)
            .IsRequired()
            .HasMaxLength(2000);

        builder.Property(f => f.Kind)
            .HasConversion<string>()
            .HasMaxLength(30);

        builder.Property(f => f.Status)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(f => f.Priority)
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(f => f.DocumentKind)
            .HasConversion<string>()
            .HasMaxLength(30);

        builder.Property(f => f.DocumentReference)
            .HasMaxLength(100);

        builder.Property(f => f.DueAmount)
            .HasPrecision(18, 2);

        builder.HasOne(f => f.Customer)
            .WithMany()
            .HasForeignKey(f => f.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(f => f.AssignedUser)
            .WithMany()
            .HasForeignKey(f => f.AssignedUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(f => f.CreatedByUser)
            .WithMany()
            .HasForeignKey(f => f.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(f => f.CompletedByUser)
            .WithMany()
            .HasForeignKey(f => f.CompletedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(f => f.LinkedUserTask)
            .WithMany()
            .HasForeignKey(f => f.LinkedUserTaskId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(f => new { f.CustomerId, f.IsDeleted });
        builder.HasIndex(f => new { f.AssignedUserId, f.Status });
        builder.HasIndex(f => new { f.Status, f.ReminderAt });
    }
}
