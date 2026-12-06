using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class MaintenanceTypeConfiguration : IEntityTypeConfiguration<MaintenanceType>
{
    public void Configure(EntityTypeBuilder<MaintenanceType> b)
    {
        b.ToTable("maintenance_types");
        b.HasKey(t => t.Id);

        b.Property(t => t.Code).HasMaxLength(40).IsRequired();
        b.Property(t => t.Name).HasMaxLength(120).IsRequired();
        b.Property(t => t.Criticality).HasConversion<string>().HasMaxLength(20).IsRequired();

        // Código estável por oficina: o Radar e o catálogo casam por ele.
        b.HasIndex(t => new { t.TenantId, t.Code }).IsUnique();
        b.HasIndex(t => new { t.TenantId, t.IsActive, t.SortOrder });

        b.Ignore(t => t.TemAlgumIntervalo);
    }
}
