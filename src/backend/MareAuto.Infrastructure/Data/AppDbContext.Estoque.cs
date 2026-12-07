using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// DbSets do módulo <c>estoque</c> (PLANO §3.16). Partial: o <c>AppDbContext.cs</c> da fundação não é
/// tocado.
///
/// <c>Part</c> e <c>Supplier</c> NÃO aparecem aqui: são do módulo <c>catalogo</c>
/// (<c>AppDbContext.Catalogo.cs</c>). O estoque LÊ e ATUALIZA três campos de <c>Part</c>
/// (<c>StockQuantity</c>, <c>ReservedQuantity</c>, <c>AverageCost</c>) — o próprio comentário da
/// entidade diz que o dono desses três é o <c>StockService</c> —, mas pelo DbSet do catálogo, porque
/// o contexto é único.
/// </summary>
public partial class AppDbContext
{
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderItem> PurchaseOrderItems => Set<PurchaseOrderItem>();
}
