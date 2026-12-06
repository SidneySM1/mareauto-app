using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class MaintenancePlanConfiguration : IEntityTypeConfiguration<MaintenancePlan>
{
    public void Configure(EntityTypeBuilder<MaintenancePlan> b)
    {
        b.ToTable("maintenance_plans");
        b.HasKey(p => p.Id);

        b.Property(p => p.LastSource).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(p => p.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(p => p.Notes).HasMaxLength(500);

        // Um plano por (veículo, tipo) — MAN-02.
        b.HasIndex(p => new { p.TenantId, p.VehicleId, p.MaintenanceTypeId }).IsUnique();
        // O Radar varre por status (DOMINIO §5.2).
        b.HasIndex(p => new { p.TenantId, p.Status });

        b.HasOne(p => p.Type)
            .WithMany()
            .HasForeignKey(p => p.MaintenanceTypeId)
            .OnDelete(DeleteBehavior.Cascade);

        // VehicleId é Guid solto (outro módulo): índice sim, FK não.
        b.HasIndex(p => new { p.TenantId, p.VehicleId });
    }
}
