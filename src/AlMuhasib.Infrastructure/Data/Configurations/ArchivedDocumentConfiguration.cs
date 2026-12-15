using AlMuhasib.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlMuhasib.Infrastructure.Data.Configurations;

public class ArchivedDocumentConfiguration : IEntityTypeConfiguration<ArchivedDocument>
{
    public void Configure(EntityTypeBuilder<ArchivedDocument> builder)
    {
        builder.ToTable("ArchivedDocuments");

        builder.Property(d => d.Title).HasMaxLength(200).IsRequired();
        builder.Property(d => d.Description).HasMaxLength(1000);
        builder.Property(d => d.OriginalFileName).HasMaxLength(260).IsRequired();
        builder.Property(d => d.RelativePath).HasMaxLength(500).IsRequired();
        builder.Property(d => d.ThumbnailRelativePath).HasMaxLength(500);
        builder.Property(d => d.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(d => d.Extension).HasMaxLength(16).IsRequired();
        builder.Property(d => d.Sha256).HasMaxLength(64).IsRequired();
        builder.Property(d => d.Category).HasConversion<int>();

        builder.HasOne(d => d.Customer)
            .WithMany()
            .HasForeignKey(d => d.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.Supplier)
            .WithMany()
            .HasForeignKey(d => d.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.Invoice)
            .WithMany()
            .HasForeignKey(d => d.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(d => d.CustomerId);
        builder.HasIndex(d => d.SupplierId);
        builder.HasIndex(d => d.InvoiceId);
        builder.HasIndex(d => d.Category);
        builder.HasIndex(d => d.IsSuperseded);
    }
}
