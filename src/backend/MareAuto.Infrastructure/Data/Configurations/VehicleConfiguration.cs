using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
{
    public void Configure(EntityTypeBuilder<Vehicle> b)
    {
        b.ToTable("vehicles");
        b.HasKey(v => v.Id);

        b.Property(v => v.Plate).HasMaxLength(10);
        b.Property(v => v.PlateFormat).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(v => v.Vin).HasMaxLength(17);
        b.Property(v => v.Renavam).HasMaxLength(11);
        b.Property(v => v.Category).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(v => v.Brand).HasMaxLength(60).IsRequired();
        b.Property(v => v.Model).HasMaxLength(120).IsRequired();
        b.Property(v => v.ModelFamily).HasMaxLength(40).IsRequired();
        b.Property(v => v.Version).HasMaxLength(120);
        b.Property(v => v.Color).HasMaxLength(40);
        b.Property(v => v.FuelType).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(v => v.Transmission).HasConversion<string>().HasMaxLength(20);
        b.Property(v => v.EngineInfo).HasMaxLength(60);
        b.Property(v => v.AverageDailyKm).HasPrecision(6, 1);
        b.Property(v => v.FipeBrandCode).HasMaxLength(20);
        b.Property(v => v.FipeModelCode).HasMaxLength(20);
        b.Property(v => v.FipeYearCode).HasMaxLength(20);
        b.Property(v => v.FipeCode).HasMaxLength(12);
        b.Property(v => v.FipeValue).HasPrecision(12, 2);
        b.Property(v => v.FipeReferenceMonth).HasMaxLength(30);
        b.Property(v => v.PreviewImageUrl).HasMaxLength(500);
        b.Property(v => v.PhotoStorageKey).HasMaxLength(400);
        b.Property(v => v.BrandLogoUrl).HasMaxLength(300);
        b.Property(v => v.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(v => v.RadarExcludedReason).HasMaxLength(120);
        b.Property(v => v.SearchText).HasMaxLength(400);

        // VEI-01: um só veículo ATIVO por placa no tenant; veículo sem placa (zero km) e placa
        // estrangeira repetida não colidem, por isso o índice é parcial.
        b.HasIndex(v => new { v.TenantId, v.Plate })
            .IsUnique()
            .HasDatabaseName("ux_vehicles_tenant_plate_ativo")
            .HasFilter("\"plate\" IS NOT NULL AND \"status\" = 'Active'");

        b.HasIndex(v => new { v.TenantId, v.Vin });
        b.HasIndex(v => new { v.TenantId, v.CustomerId });
        b.HasIndex(v => new { v.TenantId, v.Status });
        b.HasIndex(v => new { v.TenantId, v.Brand, v.ModelFamily });
        b.HasIndex(v => v.SearchText);

        // Nenhuma navegação para Customer: a entidade é do módulo `clientes` (PLANO §3.3) e os
        // módulos precisam compilar isolados. A FK entra na migration única do integrador.
        b.Ignore(v => v.PlacaFormatada);
        b.Ignore(v => v.Descricao);
    }
}
