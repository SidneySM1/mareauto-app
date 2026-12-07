using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations.Niveis;

/// <summary>
/// <c>customer_tier_history</c> — degrau e marca Cliente+ na mesma tabela, separados por
/// <see cref="CustomerTierHistory.Kind"/> (ver o resumo da entidade).
///
/// Nada aqui é atualizado: é tabela de fatos. O índice por <c>(tenant_id, customer_id, changed_at)</c>
/// é o da ficha do cliente (mais recente primeiro) e o por <c>(tenant_id, changed_at)</c> é o do
/// relatório de migração no período.
/// </summary>
public sealed class CustomerTierHistoryConfiguration : IEntityTypeConfiguration<CustomerTierHistory>
{
    public void Configure(EntityTypeBuilder<CustomerTierHistory> b)
    {
        b.ToTable("customer_tier_history");
        b.HasKey(x => x.Id);

        b.Property(x => x.Kind).HasMaxLength(10).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(CustomerTierHistory.TamanhoMotivo).IsRequired();
        b.Property(x => x.ActorName).HasMaxLength(120);

        b.HasIndex(x => new { x.TenantId, x.CustomerId, x.ChangedAt });
        b.HasIndex(x => new { x.TenantId, x.ChangedAt });
    }
}
