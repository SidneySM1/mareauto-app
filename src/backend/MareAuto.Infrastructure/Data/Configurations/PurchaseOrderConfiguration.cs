using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary><c>purchase_orders</c> (DOMINIO §2.16; EST-03).</summary>
public sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> b)
    {
        b.ToTable("purchase_orders");
        b.HasKey(p => p.Id);

        b.Property(p => p.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(p => p.Total).HasPrecision(12, 2);
        b.Property(p => p.Notes).HasMaxLength(2000);
        b.Property(p => p.CancelReason).HasMaxLength(200);

        b.Ignore(p => p.EstaAberto);
        b.Ignore(p => p.PodeEditarItens);
        b.Ignore(p => p.PodeCancelar);

        // Número único por oficina (DOMINIO §2.16: `Number` int UX; FUN-06).
        b.HasIndex(p => new { p.TenantId, p.Number }).IsUnique();

        // Lista de compras: abertas primeiro, mais recentes no topo.
        b.HasIndex(p => new { p.TenantId, p.Status, p.CreatedAt }).IsDescending(false, false, true);

        // "Que compras saíram por causa desta OS?"
        b.HasIndex(p => new { p.TenantId, p.ServiceOrderId });

        // Fornecedor é do catálogo e nunca é apagado com pedido em pé: a tela desativa.
        b.HasOne(p => p.Supplier)
            .WithMany()
            .HasForeignKey(p => p.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasMany(p => p.Items)
            .WithOne(i => i.PurchaseOrder!)
            .HasForeignKey(i => i.PurchaseOrderId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
