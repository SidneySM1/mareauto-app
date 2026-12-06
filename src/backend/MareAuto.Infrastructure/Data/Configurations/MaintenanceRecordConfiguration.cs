using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class MaintenanceRecordConfiguration : IEntityTypeConfiguration<MaintenanceRecord>
{
    public void Configure(EntityTypeBuilder<MaintenanceRecord> b)
    {
        b.ToTable("maintenance_records");
        b.HasKey(r => r.Id);

        b.Property(r => r.Source).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(r => r.Description).HasMaxLength(200);
        b.Property(r => r.PerformedBy).HasMaxLength(120);
        b.Property(r => r.Notes).HasMaxLength(500);

        // Linha do tempo da ficha do veículo (MAN-03).
        b.HasIndex(r => new { r.TenantId, r.VehicleId, r.PerformedAt }).IsDescending(false, false, true);
        b.HasIndex(r => new { r.TenantId, r.VehicleId, r.MaintenanceTypeId });
        b.HasIndex(r => new { r.TenantId, r.ServiceOrderId });

        b.HasOne(r => r.Type)
            .WithMany()
            .HasForeignKey(r => r.MaintenanceTypeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
