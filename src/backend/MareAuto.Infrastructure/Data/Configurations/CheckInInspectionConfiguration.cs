using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>checkin_inspections</c> (DOMINIO §2.6): uma por OS (índice único), com as avarias em cascata.
/// </summary>
public sealed class CheckInInspectionConfiguration : IEntityTypeConfiguration<CheckInInspection>
{
    public void Configure(EntityTypeBuilder<CheckInInspection> b)
    {
        b.ToTable("checkin_inspections");
        b.HasKey(i => i.Id);

        b.Property(i => i.GeneralNotes).HasMaxLength(2000);

        b.HasIndex(i => new { i.TenantId, i.ServiceOrderId }).IsUnique()
            .HasDatabaseName("ux_checkin_inspections_tenant_os");

        b.HasOne(i => i.ServiceOrder!).WithOne()
            .HasForeignKey<CheckInInspection>(i => i.ServiceOrderId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasMany(i => i.Damages).WithOne(d => d.Inspection!).HasForeignKey(d => d.InspectionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
