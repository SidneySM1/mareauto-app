using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class VehicleMileageLogConfiguration : IEntityTypeConfiguration<VehicleMileageLog>
{
    public void Configure(EntityTypeBuilder<VehicleMileageLog> b)
    {
        b.ToTable("vehicle_mileage_logs");
        b.HasKey(l => l.Id);

        b.Property(l => l.Source).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(l => l.CorrectionReason).HasMaxLength(60);

        // Histórico sempre lido do mais recente para o mais antigo (ficha do veículo, RN-06).
        b.HasIndex(l => new { l.TenantId, l.VehicleId, l.RecordedAt }).IsDescending(false, false, true);

        b.HasOne(l => l.Vehicle)
            .WithMany()
            .HasForeignKey(l => l.VehicleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
