using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// DbSets do módulo <c>execucao</c> (PLANO §3.8). Partial: o <c>AppDbContext.cs</c> da fundação não é
/// tocado. Os módulos <c>estoque</c> (pedidos de peça) e <c>configuracoes</c> (checklists) leem estas
/// tabelas pelos serviços do módulo (<c>IPartRequestService</c>, <c>IChecklistService</c>) e não
/// precisam declarar DbSet próprio — mas, como o contexto é único, os DbSets abaixo já ficam
/// disponíveis para eles.
/// </summary>
public partial class AppDbContext
{
    public DbSet<WorkLog> WorkLogs => Set<WorkLog>();
    public DbSet<PartRequest> PartRequests => Set<PartRequest>();
    public DbSet<ChecklistTemplate> ChecklistTemplates => Set<ChecklistTemplate>();
    public DbSet<ChecklistItem> ChecklistItems => Set<ChecklistItem>();
    public DbSet<ChecklistResult> ChecklistResults => Set<ChecklistResult>();
}
