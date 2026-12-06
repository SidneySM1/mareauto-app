using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary><c>vehicle_damages</c> (DOMINIO §2.6): avarias do mapa de 18 zonas.</summary>
public sealed class VehicleDamageConfiguration : IEntityTypeConfiguration<VehicleDamage>
{
    public void Configure(EntityTypeBuilder<VehicleDamage> b)
    {
        b.ToTable("vehicle_damages");
        b.HasKey(d => d.Id);

        b.Property(d => d.Zone).HasMaxLength(40).IsRequired();
        b.Property(d => d.DamageType).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(d => d.Severity).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(d => d.Description).HasMaxLength(300);

        b.HasIndex(d => new { d.TenantId, d.InspectionId });
    }
}
