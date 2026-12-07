using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>stock_movements</c> (DOMINIO §2.16). Tabela de histórico, imutável: sem <c>xmin</c> (ninguém
/// edita um movimento, logo não há conflito de edição) e sem FK para OS / item de orçamento /
/// pedido de peça — são Guid soltos entre módulos (PLANO §3). A FK para <c>parts</c> existe porque a
/// peça é do catálogo, que está sempre na árvore.
/// </summary>
public sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        b.ToTable("stock_movements");
        b.HasKey(m => m.Id);

        b.Property(m => m.Type).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(m => m.Quantity).HasPrecision(12, 3);
        b.Property(m => m.UnitCost).HasPrecision(12, 2);
        b.Property(m => m.BalanceAfter).HasPrecision(12, 3);
        b.Property(m => m.ReservedAfter).HasPrecision(12, 3);
        b.Property(m => m.Reason).HasMaxLength(200);

        b.Ignore(m => m.QuantidadeAbsoluta);
        b.Ignore(m => m.AfetaSaldoFisico);
        b.Ignore(m => m.AfetaReserva);
        b.Ignore(m => m.Valor);

        // Extrato da peça (DOMINIO §2.16: IX(TenantId, PartId, CreatedAt desc)) — é a consulta da aba
        // Movimentos e da ficha da peça.
        b.HasIndex(m => new { m.TenantId, m.PartId, m.CreatedAt }).IsDescending(false, false, true);

        // Filtro por tipo e período da aba Movimentos.
        b.HasIndex(m => new { m.TenantId, m.Type, m.CreatedAt }).IsDescending(false, false, true);

        // "Que peças saíram nesta OS?" (histórico do veículo) e "o que entrou deste pedido de compra?".
        b.HasIndex(m => new { m.TenantId, m.ServiceOrderId });
        b.HasIndex(m => new { m.TenantId, m.PurchaseOrderId });

        // A reserva aberta de um pedido de peça é procurada por aqui na hora da baixa/liberação.
        b.HasIndex(m => new { m.TenantId, m.PartRequestId });

        // Apagar a peça apagaria o histórico de compras e consumo: o catálogo desativa, não apaga.
        b.HasOne<Part>()
            .WithMany()
            .HasForeignKey(m => m.PartId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
