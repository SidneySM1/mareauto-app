using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Reports.Jobs;

/// <summary>
/// Resumo do dia na hora configurada em <c>TenantSettings.DailySummaryHour</c> (19 por padrão) —
/// REL-03, P2; NOTIFICACOES §6. Executado pelo <c>SchedulerWorker</c> da fundação, que já entrega
/// <c>localNow</c> no fuso do tenant e o <c>AppDbContext</c> recortado.
///
/// Idempotência em duas camadas, como o <c>DailyAgendaJob</c> da agenda:
/// <list type="number">
///   <item>janela de uma hora a partir de <c>DailySummaryHour</c> (o tick é de 10 min, então um
///   atraso pontual não perde o dia);</item>
///   <item><c>ScheduledReportRun</c> com índice único — é ele que garante "uma vez por dia" quando
///   a API reinicia às 19:05 ou há dois processos. O <c>SchedulerWorker</c> guarda a última
///   execução em MEMÓRIA e não serve para isso.</item>
/// </list>
/// </summary>
public sealed class DailySummaryJob : IScheduledJob
{
    /// <summary>Quantos minutos depois da hora marcada o job ainda dispara.</summary>
    public const int MinutosDeJanela = 60;

    private readonly AppDbContext _db;
    private readonly ISummaryService _resumos;

    public DailySummaryJob(AppDbContext db, ISummaryService resumos)
    {
        _db = db;
        _resumos = resumos;
    }

    public string Key => "relatorios.daily_summary";

    /// <summary>De 10 em 10 min: a janela de uma hora nunca escapa e o custo é um SELECT.</summary>
    public TimeSpan Interval => TimeSpan.FromMinutes(10);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var settings = await _db.TenantSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        if (settings is null || !settings.DailySummaryEnabled) return;

        var hora = Math.Clamp(settings.DailySummaryHour, 0, 23);
        var marcada = new TimeOnly(hora, 0);
        var agora = TimeOnly.FromDateTime(localNow);
        if (agora < marcada || agora >= marcada.AddMinutes(MinutosDeJanela)) return;

        // `manual: false` — se já saiu hoje, o serviço devolve "já enviado" e não republica.
        await _resumos.EnviarDiarioAsync(tenantId, DateOnly.FromDateTime(localNow), manual: false, ct);
    }
}
