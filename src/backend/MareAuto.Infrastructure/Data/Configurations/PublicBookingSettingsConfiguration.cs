using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class PublicBookingSettingsConfiguration : IEntityTypeConfiguration<PublicBookingSettings>
{
    public void Configure(EntityTypeBuilder<PublicBookingSettings> b)
    {
        b.ToTable("public_booking_settings");
        b.HasKey(x => x.Id);

        b.Property(x => x.NotifyPhone).HasMaxLength(20);
        b.Property(x => x.WelcomeText).HasMaxLength(280);

        // text[] no PostgreSQL; o AppDbContext converte para JSON nos testes em SQLite.
        b.Property(x => x.AllowedVehicleCategories).IsRequired();
        b.Property(x => x.NotifyRoles).IsRequired();

        // uuid[] no PostgreSQL; JSON nos testes (mesmo tratamento de Appointment.ServiceCatalogItemIds).
        b.PrimitiveCollection(x => x.AllowedServiceIds);

        // Uma linha por oficina: o serviço faz "pega ou cria", e o índice garante que dois arranques
        // simultâneos não deixem duas configurações do mesmo link no banco.
        b.HasIndex(x => x.TenantId).IsUnique();
    }
}
