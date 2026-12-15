using AlMuhasib.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlMuhasib.Infrastructure.Data.Configurations;

public class SharedFeatureSettingsConfiguration : IEntityTypeConfiguration<SharedFeatureSettings>
{
    public void Configure(EntityTypeBuilder<SharedFeatureSettings> builder)
    {
        builder.ToTable("SharedFeatureSettings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.SettingsJson).IsRequired().HasColumnType("nvarchar(max)");
        builder.Property(x => x.Revision).IsRequired();
        builder.Property(x => x.LastModifiedMachine).HasMaxLength(200);
        builder.HasIndex(x => x.Revision);
        builder.HasIndex(x => x.SyncId).IsUnique();
    }
}
