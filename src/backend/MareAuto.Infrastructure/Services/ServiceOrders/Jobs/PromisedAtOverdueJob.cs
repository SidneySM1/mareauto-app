using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.ServiceOrders.Jobs;

/// <summary>
/// RN-32 — prazo prometido vencido: avisa Gerente/Dono, mecânico e Recepção UMA vez por OS
/// (<c>service_order.promised_at_overdue</c>, dedupe infinito por entidade no catálogo).
///
/// A tolerância é <c>PromisedAtOverdueGraceMinutes</c>; com <c>CustomerWaiting</c> o alerta sai SEM
/// tolerância — cliente esperando no salão não ganha meia hora de silêncio.
///
/// Executado pelo <c>SchedulerWorker</c> da fundação (tick de 1 min, por tenant, com o
/// <c>AppDbContext</c> já recortado). A idempotência vem do dedupe do despachante MAIS a checagem do
/// histórico de <c>OutboxMessage</c>/<c>Notification</c> por evento — reiniciar o processo não
/// reenvia o aviso.
/// </summary>
public sealed class PromisedAtOverdueJob : IScheduledJob
{
    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IServiceOrderService _os;
    private readonly ILogger<PromisedAtOverdueJob> _log;

    public PromisedAtOverdueJob(AppDbContext db, IUnitOfWork uow, IServiceOrderService os, ILogger<PromisedAtOverdueJob> log)
    {
        _db = db;
        _uow = uow;
        _os = os;
        _log = log;
    }

    public string Key => "os.promised_at_overdue";

    /// <summary>De 10 em 10 minutos: o alerta é de minutos, não de segundos.</summary>
    public TimeSpan Interval => TimeSpan.FromMinutes(10);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var settings = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct) ?? new TenantSettings { TenantId = tenantId };

        var agora = DateTime.UtcNow;
        var limiteComTolerancia = agora.AddMinutes(-settings.PromisedAtOverdueGraceMinutes);

        var candidatas = await _db.ServiceOrders
            .Where(o => o.TenantId == tenantId
                        && o.PromisedAt != null
                        && o.ReadyAt == null
                        && o.Status != ServiceOrderStatus.Delivered
                        && o.Status != ServiceOrderStatus.Cancelled
                        && (o.CustomerWaiting ? o.PromisedAt < agora : o.PromisedAt < limiteComTolerancia))
            .OrderBy(o => o.PromisedAt)
            .Take(100)
            .ToListAsync(ct);

        if (candidatas.Count == 0) return;

        // Quem já recebeu o aviso desta OS não recebe de novo (1×/OS no catálogo).
        var ids = candidatas.Select(o => o.Id).ToList();
        var jaAvisadas = await _db.OutboxMessages.AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.EventKey == OsEventKeys.PromisedAtOverdue
                        && m.EntityId != null && ids.Contains(m.EntityId.Value))
            .Select(m => m.EntityId!.Value)
            .ToListAsync(ct);
        var jaNoSino = await _db.Notifications.AsNoTracking()
            .Where(n => n.TenantId == tenantId && n.EventKey == OsEventKeys.PromisedAtOverdue
                        && n.EntityId != null && ids.Contains(n.EntityId.Value))
            .Select(n => n.EntityId!.Value)
            .ToListAsync(ct);

        var pendentes = candidatas
            .Where(o => !jaAvisadas.Contains(o.Id) && !jaNoSino.Contains(o.Id))
            .ToList();
        if (pendentes.Count == 0) return;

        foreach (var os in pendentes)
        {
            var contexto = await _os.ContextoAsync(tenantId, os.Id, ct);
            if (contexto is null) continue;
            _db.AddEvent(new ServiceOrderPromisedAtOverdueEvent(contexto));
        }

        await _uow.CommitAsync(ct);
        _log.LogInformation("Prazo vencido: {Qtd} OS avisadas no tenant {TenantId}.", pendentes.Count, tenantId);
    }
}
