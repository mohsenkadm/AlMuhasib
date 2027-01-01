using AlMuhasib.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlMuhasib.Infrastructure.Data.Configurations;

public class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.ToTable("Employees");

        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Phone).HasMaxLength(20);
        builder.Property(x => x.Address).HasMaxLength(500);
        builder.Property(x => x.JobTitle).HasMaxLength(200);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.OpeningBalance).HasPrecision(18, 2);
        builder.Property(x => x.OpeningBalanceCurrency)
            .HasConversion<string>()
            .HasMaxLength(10)
            .HasDefaultValue(AlMuhasib.Core.Enums.AccountingCurrency.IQD);
        builder.Property(x => x.BaseSalary).HasPrecision(18, 2);
        builder.Property(x => x.SalaryCurrency)
            .HasConversion<string>()
            .HasMaxLength(10);
        builder.Property(x => x.FingerprintCode).HasMaxLength(50);
        builder.HasOne(x => x.HrShift)
            .WithMany()
            .HasForeignKey(x => x.HrShiftId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.HrShiftId);
        builder.HasIndex(x => x.FingerprintCode);

        builder.HasIndex(x => x.Name);
        builder.HasIndex(x => x.IsActive);
        builder.HasIndex(x => x.Phone);
    }
}
