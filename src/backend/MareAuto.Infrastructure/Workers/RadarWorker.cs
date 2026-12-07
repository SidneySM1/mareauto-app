using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Radar;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Workers;

/// <summary>
/// O lote do Radar (PLANO §3.13; IA.md §9 passo 1): às <c>RadarBatchHour</c> (03:00) do fuso de cada
/// oficina, gera a fila do dia. Nos outros ticks faz duas coisas menores e importantes:
///
/// <list type="number">
///   <item><b>refil</b> quando a fila <c>Queued</c> cai abaixo de 10 — a tela também pede refil ao
///   abrir, mas quem trabalha no balcão não deveria descobrir a fila vazia para ela encher;</item>
///   <item><b>troca o texto de fallback por texto de IA</b> nas sugestões que nasceram no refil
///   (passo 8: "IA em background substitui"). Em vez de uma fila de trabalho nova, o próprio tick
///   faz algumas por vez — mais simples de operar e sem nada para travar.</item>
/// </list>
///
/// Não é um <c>IScheduledJob</c> porque é um lote por HORA DO DIA no fuso do tenant, e não um
/// intervalo; o <c>SchedulerWorker</c> cuida dos de intervalo (expiração, sem resposta,
/// cancelamento automático). <c>Workers:Enabled=false</c> desliga — é o que os testes usam.
/// </summary>
public sealed class RadarWorker : BackgroundService
{
    /// <summary>Tick de 10 min: cobre a hora do lote sem repetir e mantém o refil vivo.</summary>
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Atraso inicial maior que o do <c>MaintenanceWorker</c> (45 s): o Radar lê o plano preventivo
    /// que ele recalcula, e começar depois evita os dois disputando o banco no arranque.
    /// </summary>
    private static readonly TimeSpan AtrasoInicial = TimeSpan.FromSeconds(75);

    private readonly IServiceScopeFactory _escopos;
    private readonly IConfiguration _cfg;
    private readonly ILogger<RadarWorker> _log;

    /// <summary>Último dia local em que o lote rodou, por tenant: o tick de 10 min não repete o lote.</summary>
    private readonly Dictionary<Guid, DateOnly> _ultimoLote = new();

    public RadarWorker(IServiceScopeFactory escopos, IConfiguration cfg, ILogger<RadarWorker> log)
    {
        _escopos = escopos;
        _cfg = cfg;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_cfg.GetValue("Workers:Enabled", true))
        {
            _log.LogInformation("RadarWorker desligado (Workers:Enabled=false).");
            return;
        }

        try { await Task.Delay(AtrasoInicial, stoppingToken); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(Tick);
        do
        {
            try { await ExecutarTickAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { _log.LogError(ex, "Falha no tick do RadarWorker."); }
        }
        while (await AguardarAsync(timer, stoppingToken));
    }

    private static async Task<bool> AguardarAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }

    private async Task ExecutarTickAsync(CancellationToken ct)
    {
        List<(Guid Id, string Timezone)> tenants;
        using (var escopo = _escopos.CreateScope())
        {
            var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            tenants = await db.Tenants.AsNoTracking()
                .Where(t => t.IsActive)
                .Select(t => new ValueTuple<Guid, string>(t.Id, t.Timezone))
                .ToListAsync(ct);
        }

        foreach (var (tenantId, timezone) in tenants)
        {
            ct.ThrowIfCancellationRequested();
            await ProcessarTenantAsync(tenantId, timezone, ct);
        }
    }

    private async Task ProcessarTenantAsync(Guid tenantId, string timezone, CancellationToken ct)
    {
        using var escopo = _escopos.CreateScope();
        var sp = escopo.ServiceProvider;

        // Recorta o tenant antes de tocar no AppDbContext (o filtro global lê o CurrentTenant).
        sp.GetRequiredService<CurrentTenant>().Definir(tenantId);

        var db = sp.GetRequiredService<AppDbContext>();
        var settings = await db.TenantSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        if (settings is null || !settings.RadarEnabled) return;

        var local = FusoHorario.AgoraLocal(timezone);
        var hoje = DateOnly.FromDateTime(local);
        var gerador = sp.GetRequiredService<RadarGenerator>();

        try
        {
            var horaDoLote = local.Hour == settings.RadarBatchHour.Hour;
            var jaRodouHoje = _ultimoLote.TryGetValue(tenantId, out var feito) && feito == hoje;

            if (horaDoLote && !jaRodouHoje)
            {
                _ultimoLote[tenantId] = hoje;   // marca antes: uma falha não vira laço quente
                var lote = await gerador.GerarAsync(tenantId, settings.RadarDailyLimit, usarIa: true, ct: ct);
                _log.LogInformation("Radar: lote das {Hora}h gerou {Qtd} sugestão(ões) no tenant {TenantId}.",
                    settings.RadarBatchHour.Hour, lote.Geradas, tenantId);
                return;
            }

            // Fora da hora do lote: mantém a fila cheia e melhora os textos de fallback.
            var agora = DateTime.UtcNow;
            var naFila = await db.RadarSuggestions.AsNoTracking()
                .CountAsync(s => s.Status == RadarSuggestionStatus.Queued && s.ExpiresAt > agora, ct);

            if (naFila < RadarGenerator.MinimoNaFila)
            {
                var refil = await gerador.RefilarAsync(tenantId, ct);
                if (refil.Geradas > 0)
                    _log.LogInformation("Radar: refil de {Qtd} sugestão(ões) no tenant {TenantId} (fila estava com {NaFila}).",
                        refil.Geradas, tenantId, naFila);
            }

            var trocados = await gerador.MelhorarTextosAsync(tenantId, ct: ct);
            if (trocados > 0)
                _log.LogInformation("Radar: {Qtd} texto(s) de sugestão reescrito(s) pela IA no tenant {TenantId}.", trocados, tenantId);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _log.LogError(ex, "Radar: falha ao processar o tenant {TenantId}.", tenantId);
        }
    }
}
