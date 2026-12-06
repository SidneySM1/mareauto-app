using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.ServiceOrders.Jobs;

/// <summary>
/// OS-16 — OS paradas. Às 09:00 do fuso da oficina, varre as OS abertas sem mudança de status há mais
/// de <c>StaleOsHours</c> (48 h por padrão) e publica UM evento AGREGADO
/// (<c>service_order.stale</c>): o template fala "{{resumo.qtdParadas}} OS sem movimento… Ex.: #…".
///
/// Agregado de propósito: 14 avisos separados às 9 da manhã viram ruído e ninguém abre nenhum.
/// O <c>SchedulerWorker</c> entrega <paramref name="localNow"/> já no fuso do tenant, então a
/// comparação de hora é direta; o dedupe de 1440 min do catálogo garante um por dia mesmo com
/// reinício do processo.
/// </summary>
public sealed class StaleOsJob : IScheduledJob
{
    /// <summary>Hora local do alerta (OS-16).</summary>
    public const int HoraDoAlerta = 9;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IServiceOrderService _os;
    private readonly ILogger<StaleOsJob> _log;

    public StaleOsJob(AppDbContext db, IUnitOfWork uow, IServiceOrderService os, ILogger<StaleOsJob> log)
    {
        _db = db;
        _uow = uow;
        _os = os;
        _log = log;
    }

    public string Key => "os.stale";

    /// <summary>De 30 em 30 min; só age na janela das 09:00 (e o dedupe diário segura o resto).</summary>
    public TimeSpan Interval => TimeSpan.FromMinutes(30);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        if (localNow.Hour != HoraDoAlerta) return;

        var settings = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct) ?? new TenantSettings { TenantId = tenantId };

        var horas = Math.Max(1, settings.StaleOsHours);
        var limite = DateTime.UtcNow.AddHours(-horas);

        var paradas = await _db.ServiceOrders
            .Where(o => o.TenantId == tenantId
                        && o.Status != ServiceOrderStatus.Delivered
                        && o.Status != ServiceOrderStatus.Cancelled
                        && o.LastStatusChangeAt < limite)
            .OrderBy(o => o.LastStatusChangeAt)
            .Take(200)
            .ToListAsync(ct);

        if (paradas.Count == 0) return;

        // Um aviso só, com a OS mais antiga como exemplo.
        var exemplo = paradas[0];
        var contexto = await _os.ContextoAsync(tenantId, exemplo.Id, ct);
        if (contexto is null) return;

        _db.AddEvent(new ServiceOrderStaleEvent(contexto, paradas.Count, horas));
        await _uow.CommitAsync(ct);

        _log.LogInformation("OS paradas: {Qtd} no tenant {TenantId} (mais de {Horas} h).", paradas.Count, tenantId, horas);
    }
}
