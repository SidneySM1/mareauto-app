using System.Collections.Concurrent;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Workers;

/// <summary>
/// Agendador genérico da fundação (PLANO §3.1; NOTIFICACOES §6): a cada 1 min, para cada tenant
/// ativo, executa cada <see cref="IScheduledJob"/> registrado cujo <c>Interval</c> já venceu desde a
/// última execução (guardada em memória — reiniciar o processo roda tudo de novo, e a idempotência
/// é de cada job). Cada par (tenant, job) roda num escopo próprio com o <c>CurrentTenant</c>
/// recortado para o tenant, então o filtro global do <c>AppDbContext</c> já vale dentro do job.
/// <c>Workers:Enabled=false</c> desliga. Roda sem nenhum job registrado.
/// </summary>
public sealed class SchedulerWorker : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan AtrasoInicial = TimeSpan.FromSeconds(15);

    private readonly IServiceScopeFactory _scopes;
    private readonly IConfiguration _cfg;
    private readonly ILogger<SchedulerWorker> _log;
    private readonly ConcurrentDictionary<(Guid TenantId, string JobKey), DateTime> _ultimaExecucao = new();

    public SchedulerWorker(IServiceScopeFactory scopes, IConfiguration cfg, ILogger<SchedulerWorker> log)
    {
        _scopes = scopes;
        _cfg = cfg;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_cfg.GetValue("Workers:Enabled", true))
        {
            _log.LogInformation("SchedulerWorker desligado (Workers:Enabled=false).");
            return;
        }

        try { await Task.Delay(AtrasoInicial, stoppingToken); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(Tick);
        do
        {
            try { await ExecutarTickAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { _log.LogError(ex, "Falha no tick do SchedulerWorker."); }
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
        IReadOnlyList<(string Key, TimeSpan Interval)> jobs;

        using (var scope = _scopes.CreateScope())
        {
            var registrados = scope.ServiceProvider.GetServices<IScheduledJob>().ToList();
            if (registrados.Count == 0) return;
            jobs = registrados.Select(j => (j.Key, j.Interval)).ToList();

            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            tenants = await db.Tenants.AsNoTracking()
                .Where(t => t.IsActive)
                .Select(t => new ValueTuple<Guid, string>(t.Id, t.Timezone))
                .ToListAsync(ct);
        }

        var agora = DateTime.UtcNow;
        foreach (var (tenantId, timezone) in tenants)
        {
            foreach (var (key, interval) in jobs)
            {
                ct.ThrowIfCancellationRequested();
                if (_ultimaExecucao.TryGetValue((tenantId, key), out var ultima) && agora - ultima < interval)
                    continue;

                // Marca antes de rodar: um job que lança não vira laço quente no próximo tick.
                _ultimaExecucao[(tenantId, key)] = agora;
                await ExecutarJobAsync(tenantId, timezone, key, ct);
            }
        }
    }

    private async Task ExecutarJobAsync(Guid tenantId, string timezone, string jobKey, CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var sp = scope.ServiceProvider;

        // Recorta o tenant ANTES de resolver o job (o AppDbContext lê o CurrentTenant a cada consulta).
        sp.GetRequiredService<CurrentTenant>().Definir(tenantId);

        var job = sp.GetServices<IScheduledJob>().FirstOrDefault(j => j.Key == jobKey);
        if (job is null) return;

        var localNow = FusoHorario.AgoraLocal(timezone);
        try
        {
            await job.RunAsync(tenantId, localNow, ct);
            _log.LogDebug("Job {Job} executado para o tenant {TenantId}.", jobKey, tenantId);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _log.LogError(ex, "Job {Job} falhou para o tenant {TenantId}.", jobKey, tenantId);
        }
    }
}
