using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>Cache global de prévias: índice único sem <c>TenantId</c> (exceção de DOMINIO §1).</summary>
public sealed class VehicleModelImageConfiguration : IEntityTypeConfiguration<VehicleModelImage>
{
    public void Configure(EntityTypeBuilder<VehicleModelImage> b)
    {
        b.ToTable("vehicle_model_images");
        b.HasKey(i => i.Id);

        b.Property(i => i.Brand).HasMaxLength(60).IsRequired();
        b.Property(i => i.ModelFamily).HasMaxLength(40).IsRequired();
        b.Property(i => i.SourceUrl).HasMaxLength(800);
        b.Property(i => i.Source).HasMaxLength(20).IsRequired();
        b.Property(i => i.Title).HasMaxLength(200);
        b.Property(i => i.StorageKey).HasMaxLength(300);
        b.Property(i => i.ContentType).HasMaxLength(40);

        b.HasIndex(i => new { i.Brand, i.ModelFamily }).IsUnique().HasDatabaseName("ux_vehicle_model_images_brand_family");
        b.HasIndex(i => i.ExpiresAt);
    }
}
