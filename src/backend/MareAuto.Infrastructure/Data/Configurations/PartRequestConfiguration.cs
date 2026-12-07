using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class PartRequestConfiguration : IEntityTypeConfiguration<PartRequest>
{
    public void Configure(EntityTypeBuilder<PartRequest> b)
    {
        b.ToTable("part_requests");
        b.HasKey(x => x.Id);

        b.Property(x => x.Description).HasMaxLength(200).IsRequired();
        b.Property(x => x.Quantity).HasPrecision(10, 3);
        b.Property(x => x.Urgency).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.SupplierNote).HasMaxLength(200);

        // Fila do estoquista (GET /api/execucao/pedidos-peca?status=) e o gate de T20/T22/T25, que
        // pergunta "há pedido bloqueante aberto nesta OS?" — a MESMA consulta que o `OsBridge` faz
        // por SQL do lado do módulo `os`.
        b.HasIndex(x => new { x.TenantId, x.Status });
        b.HasIndex(x => new { x.TenantId, x.ServiceOrderId, x.Status });
        b.HasIndex(x => new { x.TenantId, x.PartId });
    }
}
