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

        // ── Pedido pelo link público (AGE-06) ──
        b.Property(x => x.PublicBookingSlotKey).HasMaxLength(40);
        b.Property(x => x.PublicRequestIp).HasMaxLength(45);
        b.Property(x => x.ContactVehicleCategory).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.ContactVehicleDescription).HasMaxLength(80);
        b.Property(x => x.ContactVehiclePlate).HasMaxLength(10);

        // Guid[] nativo no PostgreSQL (uuid[]); nos testes em SQLite o EF guarda como JSON.
        b.PrimitiveCollection(x => x.ServiceCatalogItemIds);

        // IX(TenantId, Date, BayId) e IX(TenantId, Date, MechanicId) — DOMINIO §2.9.
        b.HasIndex(x => new { x.TenantId, x.Date, x.BayId });
        b.HasIndex(x => new { x.TenantId, x.Date, x.MechanicId });

        // "Este veículo já tem horário?" e a ponte com a OS.
        b.HasIndex(x => new { x.TenantId, x.VehicleId, x.Date });
        b.HasIndex(x => new { x.TenantId, x.ServiceOrderId });

        // UX(TenantId, PublicBookingSlotKey): o assento da faixa de horário do link público.
        // Único de propósito, e NÃO parcial: a coluna é nula em todo agendamento interno, e NULL
        // não colide com NULL num índice único (nem no PostgreSQL nem no SQLite dos testes). Assim
        // a sobre-reserva que a recepção pode forçar (`agenda.sobre_reservar`) continua possível, e
        // só o link público — onde ninguém está olhando para decidir — fica travado.
        b.HasIndex(x => new { x.TenantId, x.PublicBookingSlotKey }).IsUnique();

        // Teto de pedidos por telefone e por IP, conferido em toda chegada do link.
        b.HasIndex(x => new { x.TenantId, x.ContactPhone, x.Date });
    }
}
