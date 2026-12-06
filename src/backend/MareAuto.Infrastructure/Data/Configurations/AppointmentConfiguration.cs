using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> b)
    {
        b.ToTable("appointments");
        b.HasKey(x => x.Id);

        // xmin: o PUT da agenda exige o mesmo rowVersion (API §0) — duas recepcionistas arrastando
        // o mesmo card não se sobrescrevem em silêncio.
        b.ComXmin();

        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(200).IsRequired();
        b.Property(x => x.ContactName).HasMaxLength(120);
        b.Property(x => x.ContactPhone).HasMaxLength(20);
        b.Property(x => x.CancelReason).HasMaxLength(120);

        // Guid[] nativo no PostgreSQL (uuid[]); nos testes em SQLite o EF guarda como JSON.
        b.PrimitiveCollection(x => x.ServiceCatalogItemIds);

        // IX(TenantId, Date, BayId) e IX(TenantId, Date, MechanicId) — DOMINIO §2.9.
        b.HasIndex(x => new { x.TenantId, x.Date, x.BayId });
        b.HasIndex(x => new { x.TenantId, x.Date, x.MechanicId });

        // "Este veículo já tem horário?" e a ponte com a OS.
        b.HasIndex(x => new { x.TenantId, x.VehicleId, x.Date });
        b.HasIndex(x => new { x.TenantId, x.ServiceOrderId });
    }
}
