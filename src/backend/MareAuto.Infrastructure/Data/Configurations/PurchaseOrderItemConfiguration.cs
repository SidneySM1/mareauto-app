using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary><c>purchase_order_items</c> (DOMINIO §2.16; EST-03).</summary>
public sealed class PurchaseOrderItemConfiguration : IEntityTypeConfiguration<PurchaseOrderItem>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderItem> b)
    {
        b.ToTable("purchase_order_items");
        b.HasKey(i => i.Id);

        b.Property(i => i.Description).HasMaxLength(200).IsRequired();
        b.Property(i => i.Quantity).HasPrecision(12, 3);
        b.Property(i => i.ReceivedQuantity).HasPrecision(12, 3);
        b.Property(i => i.UnitCost).HasPrecision(12, 2);

        b.Ignore(i => i.Total);
        b.Ignore(i => i.Pendente);
        b.Ignore(i => i.Recebido);

        b.HasIndex(i => new { i.TenantId, i.PurchaseOrderId, i.SortOrder });

        // "Esta peça está em algum pedido a caminho?" — a sugestão de reposição não repete o que já
        // foi comprado.
        b.HasIndex(i => new { i.TenantId, i.PartId });

        // "Este pedido de peça do pátio já virou linha de compra?" (vínculo com `part_requests`).
        b.HasIndex(i => new { i.TenantId, i.PartRequestId });

        b.HasOne<Part>()
            .WithMany()
            .HasForeignKey(i => i.PartId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
