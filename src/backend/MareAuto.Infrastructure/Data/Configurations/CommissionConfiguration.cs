using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>commissions</c> (DOMINIO §2.17). Sem FK nenhuma (PLANO §3): usuário, OS e item do orçamento são
/// Guid solto de outros módulos.
/// </summary>
public sealed class CommissionConfiguration : IEntityTypeConfiguration<Commission>
{
    public void Configure(EntityTypeBuilder<Commission> b)
    {
        b.ToTable("commissions");
        b.HasKey(c => c.Id);

        b.Property(c => c.Status).HasConversion<string>().HasMaxLength(12).IsRequired();
        b.Property(c => c.Period).HasMaxLength(7).IsRequired();
        b.Property(c => c.Description).HasMaxLength(200).IsRequired();
        b.Property(c => c.BaseAmount).HasPrecision(12, 2);
        b.Property(c => c.Amount).HasPrecision(12, 2);
        b.Property(c => c.Percent).HasPrecision(5, 2);

        // DOMINIO §2.17 pede IX(TenantId, UserId, Period): é o recorte do fechamento mensal
        // (GET /comissoes?periodo=&usuarioId=).
        b.HasIndex(c => new { c.TenantId, c.UserId, c.Period });

        // Fechar o período de todos de uma vez.
        b.HasIndex(c => new { c.TenantId, c.Period, c.Status });

        // UMA comissão por item do orçamento. É esta linha que torna o cálculo na entrega
        // idempotente: a entrega pode rodar de novo (reentrega de T28, retry do
        // CommissionGenerationJob, dois ticks ao mesmo tempo) e continua existindo uma linha por
        // item — a mesma decisão de `service_warranties`.
        b.HasIndex(c => new { c.TenantId, c.QuoteItemId }).IsUnique();

        // Comissões de uma OS (aba Financeiro e a revisão da reentrega).
        b.HasIndex(c => new { c.TenantId, c.ServiceOrderId });
    }
}
