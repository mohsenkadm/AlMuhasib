using AlMuhasib.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlMuhasib.Infrastructure.Data.Configurations;

public class DocumentArchiveSettingsConfiguration : IEntityTypeConfiguration<DocumentArchiveSettings>
{
    public void Configure(EntityTypeBuilder<DocumentArchiveSettings> builder)
    {
        builder.ToTable("DocumentArchiveSettings");
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.StorageRoot).HasMaxLength(1000).IsRequired();
        builder.Property(s => s.PreviousStorageRoot).HasMaxLength(1000);
    }
}
