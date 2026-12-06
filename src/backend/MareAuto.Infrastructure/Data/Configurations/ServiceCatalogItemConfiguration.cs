using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class ServiceCatalogItemConfiguration : IEntityTypeConfiguration<ServiceCatalogItem>
{
    public void Configure(EntityTypeBuilder<ServiceCatalogItem> b)
    {
        b.ToTable("service_catalog_items");
        b.HasKey(s => s.Id);

        b.Property(s => s.Code).HasMaxLength(20).IsRequired();
        b.Property(s => s.Name).HasMaxLength(160).IsRequired();
        b.Property(s => s.Category).HasMaxLength(60).IsRequired();
        b.Property(s => s.PriceType).HasConversion<string>().HasMaxLength(10).IsRequired();
        b.Property(s => s.Price).HasPrecision(12, 2);
        b.Property(s => s.HourlyRate).HasPrecision(12, 2);
        b.Property(s => s.CommissionPercent).HasPrecision(5, 2);
        b.Property(s => s.SearchText).HasMaxLength(600).IsRequired();

        b.HasIndex(s => new { s.TenantId, s.Code }).IsUnique();
        // Lista e busca entram sempre pelo tenant; o índice de SearchText serve ao LIKE da busca
        // unificada (o integrador pode trocar por GIN gin_trgm_ops na migration — pg_trgm já ligado).
        b.HasIndex(s => new { s.TenantId, s.IsActive, s.Name });
        b.HasIndex(s => s.SearchText);
        b.HasIndex(s => new { s.TenantId, s.MaintenanceTypeId });
    }
}
