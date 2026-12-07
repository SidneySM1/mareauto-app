using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Radar.Jobs;

/// <summary>
/// Passo 2 do pipeline (IA.md §9) FORA do lote: expira as sugestões vencidas e devolve à fila as
/// que estavam adiadas e voltaram a ser elegíveis.
///
/// Existe separado do <c>RadarWorker</c> porque validade é um relógio, não um lote: uma sugestão que
/// venceu às 14:00 não pode continuar no deck até as 03:00 do dia seguinte — a equipe ligaria para
/// um cliente com base num dado de uma semana atrás. Uma vez por hora é o suficiente, e o
/// <c>SchedulerWorker</c> da fundação já existe para isso.
/// </summary>
public sealed class RadarExpirationJob : IScheduledJob
{
    private readonly AppDbContext _db;
    private readonly RadarQueueService _fila;
    private readonly ILogger<RadarExpirationJob> _log;

    public RadarExpirationJob(AppDbContext db, RadarQueueService fila, ILogger<RadarExpirationJob> log)
    {
        _db = db;
        _fila = fila;
        _log = log;
    }

    public string Key => "radar.expiration";

    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var ligado = await _db.TenantSettings.AsNoTracking().Select(s => s.RadarEnabled).FirstOrDefaultAsync(ct);
        if (!ligado) return;

        var resultado = await _fila.AplicarValidadesAsync(tenantId, ct);

        if (resultado.Expiradas + resultado.Voltaram + resultado.ExpiradasDoAdiamento > 0)
            _log.LogInformation(
                "Radar: {Expiradas} sugestões expiradas, {Voltaram} de volta do adiamento e {Descartadas} adiadas sem elegibilidade (tenant {TenantId}).",
                resultado.Expiradas, resultado.Voltaram, resultado.ExpiradasDoAdiamento, tenantId);
    }
}
