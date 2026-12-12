using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// Vitrine pública da oficina (<c>/port/{slug}</c>).
///
/// <para>
/// <c>UX(TenantId, Slug)</c>: o slug É a URL que o cliente recebe no WhatsApp. Dois iguais dentro da
/// mesma oficina deixariam a rota pública escolhendo "o primeiro que o banco devolver", e o link
/// enviado ontem passaria a abrir outra filial sem ninguém perceber.
/// </para>
///
/// <para>
/// <c>UX(TenantId, BranchId)</c>: uma vitrine por filial. Só que NULL não colide com NULL em índice
/// único (nem no PostgreSQL nem no SQLite), então esse índice não impede duas linhas de endereço
/// único no mesmo tenant — justamente o caso comum, em que <c>BranchId</c> é nulo. Daí o terceiro
/// índice, PARCIAL (<c>HasFilter</c>, que o SQLite dos testes aceita desde a 3.8.0 e que
/// <c>CustomerConfiguration</c>/<c>VehicleConfiguration</c> já usam): com ele, a oficina de endereço
/// único tem no máximo uma vitrine, e o "pega ou cria" da API não duplica em dois arranques
/// simultâneos.
/// </para>
/// </summary>
public sealed class PortfolioSettingsConfiguration : IEntityTypeConfiguration<PortfolioSettings>
{
    public void Configure(EntityTypeBuilder<PortfolioSettings> b)
    {
        b.ToTable("portfolio_settings");
        b.HasKey(x => x.Id);

        b.Property(x => x.Slug).HasMaxLength(60).IsRequired();
        b.Property(x => x.Headline).HasMaxLength(120);
        b.Property(x => x.About).HasMaxLength(2000);
        b.Property(x => x.Hours).HasMaxLength(200);
        b.Property(x => x.WhatsappNumber).HasMaxLength(20);
        b.Property(x => x.CoverStorageKey).HasMaxLength(400);

        // text[] no PostgreSQL; o AppDbContext converte todo string[] para JSON fora do Npgsql
        // (é o mesmo caminho de ServiceCatalogItem.Synonyms e PublicBookingSettings.NotifyRoles).
        b.Property(x => x.Highlights).IsRequired();
        b.Property(x => x.CategoriesHidden).IsRequired();

        // uuid[] no PostgreSQL; JSON nos testes (mesmo tratamento de Appointment.ServiceCatalogItemIds).
        b.PrimitiveCollection(x => x.ServiceIdsHidden);

        b.HasIndex(x => new { x.TenantId, x.Slug }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.BranchId }).IsUnique();
        b.HasIndex(x => x.TenantId)
            .IsUnique()
            .HasDatabaseName("ux_portfolio_settings_tenant_sem_filial")
            .HasFilter("\"branch_id\" IS NULL");

        // Nenhuma navegação para Branch: a entidade é da fundação e os módulos precisam compilar
        // isolados. A FK entra na migration única do integrador.
    }
}
