using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations.Niveis;

/// <summary>
/// <c>customer_tier_states</c> — uma linha por cliente (NIVEIS §1.1).
///
/// O índice <c>(tenant_id, customer_id)</c> é ÚNICO e é o que GARANTE o 1:1 no banco. O serviço faz
/// "pega-ou-cria", e sem o índice dois recálculos simultâneos (o job das 02:00 e um
/// <c>POST /recalcular</c> no mesmo minuto) deixariam dois estados do mesmo cliente — com selos
/// diferentes em telas diferentes, o pior defeito possível aqui.
///
/// Dinheiro em <c>decimal(12,2)</c> e a média de NPS em <c>decimal(4,2)</c> (0,00 a 10,00):
/// arredondar a média para inteiro apagaria a diferença entre 8,9 e 9,0, que é exatamente onde a
/// regra padrão do degrau Ouro corta.
/// </summary>
public sealed class CustomerTierStateConfiguration : IEntityTypeConfiguration<CustomerTierState>
{
    public void Configure(EntityTypeBuilder<CustomerTierState> b)
    {
        b.ToTable("customer_tier_states");
        b.HasKey(x => x.Id);

        b.Property(x => x.ManualReason).HasMaxLength(CustomerTierState.TamanhoMotivo);
        b.Property(x => x.VipReason).HasMaxLength(CustomerTierState.TamanhoMotivo);

        b.Property(x => x.SpentLast12m).HasPrecision(12, 2);
        b.Property(x => x.NpsAverage).HasPrecision(4, 2);

        // 1:1 com o cliente.
        b.HasIndex(x => new { x.TenantId, x.CustomerId }).IsUnique();

        // Relatório de distribuição (quantos clientes por degrau) e o selo embutido nas listas.
        b.HasIndex(x => new { x.TenantId, x.TierId });

        // A lista de Cliente+ e o recorte "quem o worker não pode tirar" (VipManual = true).
        b.HasIndex(x => new { x.TenantId, x.IsVip });

        // Idempotência do job: "este tenant já foi calculado hoje?" é um MAX(calculated_at).
        b.HasIndex(x => new { x.TenantId, x.CalculatedAt });
    }
}
