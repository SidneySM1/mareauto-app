using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.NiveisEquipe.Jobs;

/// <summary>
/// Recálculo diário do nível da equipe, <b>às 02:00 do fuso da oficina</b> (NIVEIS §4: junto do
/// recálculo do plano preventivo). Executado pelo <c>SchedulerWorker</c> da fundação, que já entrega
/// <c>localNow</c> no fuso do tenant e o <c>AppDbContext</c> recortado — então NÃO há worker próprio
/// aqui.
///
/// <para>
/// <b>Por que 02:00 e não "de 24 em 24 horas".</b> O cálculo lê ordens, apontamentos, checklists,
/// garantias e pesquisas dos últimos 90 dias de toda a equipe. Rodando no meio do dia, isso disputa
/// banco com a recepção atendendo. E o nível muda pouco: nenhuma decisão da oficina depende de ele
/// atualizar às 14h em vez de de manhã.
/// </para>
///
/// <para>
/// <b>Idempotência em duas camadas</b>, como o <c>DailySummaryJob</c>:
/// <list type="number">
///   <item>janela de uma hora a partir de 02:00 — o tick é de 10 min, então um atraso pontual não
///   perde o dia;</item>
///   <item><see cref="FolgaEntreCalculos"/>: se o último <c>CalculatedAt</c> é recente, sai. O
///   <c>SchedulerWorker</c> guarda a última execução em MEMÓRIA, e isso não sobrevive a um reinício
///   às 02:05 — a guarda tem de estar no banco. Doze horas de folga não cabem duas vezes na mesma
///   janela de uma hora e nunca atrapalham o dia seguinte.</item>
/// </list>
/// Mesmo sem as duas, rodar de novo não estragaria nada (<c>RecalcularAsync</c> é idempotente): elas
/// existem para não repetir o TRABALHO, não para proteger o dado.
/// </para>
/// </summary>
public sealed class NiveisEquipeJob : IScheduledJob
{
    /// <summary>Hora local do disparo (NIVEIS §4).</summary>
    public static readonly TimeOnly Horario = new(2, 0);

    /// <summary>Janela do disparo, em minutos.</summary>
    public const int MinutosDeJanela = 60;

    /// <summary>Folga mínima entre dois cálculos do mesmo tenant.</summary>
    public static readonly TimeSpan FolgaEntreCalculos = TimeSpan.FromHours(12);

    private readonly AppDbContext _db;
    private readonly INiveisEquipeService _niveis;
    private readonly ILogger<NiveisEquipeJob> _log;
    private readonly TimeProvider _relogio;

    public NiveisEquipeJob(
        AppDbContext db,
        INiveisEquipeService niveis,
        ILogger<NiveisEquipeJob> log,
        TimeProvider? relogio = null)
    {
        _db = db;
        _niveis = niveis;
        _log = log;
        _relogio = relogio ?? TimeProvider.System;
    }

    public string Key => "niveis.equipe";

    /// <summary>De 10 em 10 min: a janela de uma hora nunca escapa e o custo é um SELECT.</summary>
    public TimeSpan Interval => TimeSpan.FromMinutes(10);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var agora = TimeOnly.FromDateTime(localNow);
        if (agora < Horario || agora >= Horario.AddMinutes(MinutosDeJanela)) return;

        var ligado = await _db.TenantSettings.AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => s.TiersEnabled && s.TeamLevelsEnabled)
            .FirstOrDefaultAsync(ct);
        if (!ligado) return;

        var ultimo = await _db.TeamMemberProfiles.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.CalculatedAt != null)
            .OrderByDescending(p => p.CalculatedAt)
            .Select(p => p.CalculatedAt)
            .FirstOrDefaultAsync(ct);

        var utcAgora = _relogio.GetUtcNow().UtcDateTime;
        if (ultimo is { } quando && utcAgora - quando < FolgaEntreCalculos) return;

        var resultado = await _niveis.RecalcularAsync(tenantId, ct);

        _log.LogInformation(
            "Níveis da equipe recalculados: {Pessoas} pessoa(s), {Classificados} classificada(s), " +
            "{Subiram} subida(s), {Quedas} queda(s) sugerida(s).",
            resultado.Pessoas, resultado.Classificados, resultado.Subiram, resultado.QuedasSugeridas);
    }
}
