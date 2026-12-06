using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Maintenance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Workers;

/// <summary>
/// Lote diário do plano preventivo (PLANO §3.10): às <b>02:00</b> do fuso de cada oficina, recalcula o
/// status de TODOS os planos do tenant (RN-30). O tempo passa sem ninguém mexer no sistema, e é por
/// isso que um item vira <c>DueSoon</c>/<c>Overdue</c> sozinho — é esta passada que mantém o Radar
/// (que lê <c>MaintenancePlan.Status</c>) honesto quando acorda às 03:00.
///
/// Quem AVISA o cliente é o módulo <c>lembretes</c> (evento <c>maintenance.due</c>); aqui não sai
/// mensagem nenhuma. Não é um <c>IScheduledJob</c> porque é um lote por hora do dia, não um
/// intervalo — o <c>SchedulerWorker</c> cuida dos de intervalo. <c>Workers:Enabled=false</c> desliga.
/// </summary>
public sealed class MaintenanceWorker : BackgroundService
{
    /// <summary>Hora local do lote (02:00), antes do lote do Radar (03:00).</summary>
    public const int HoraDoLote = 2;

    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan AtrasoInicial = TimeSpan.FromSeconds(45);

    private readonly IServiceScopeFactory _scopes;
    private readonly IConfiguration _cfg;
    private readonly ILogger<MaintenanceWorker> _log;

    /// <summary>Último dia local já processado por tenant: o tick de 10 min não repete o lote.</summary>
    private readonly Dictionary<Guid, DateOnly> _ultimoDia = new();

    public MaintenanceWorker(IServiceScopeFactory scopes, IConfiguration cfg, ILogger<MaintenanceWorker> log)
    {
        _scopes = scopes;
        _cfg = cfg;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_cfg.GetValue("Workers:Enabled", true))
        {
            _log.LogInformation("MaintenanceWorker desligado (Workers:Enabled=false).");
            return;
        }

        try { await Task.Delay(AtrasoInicial, stoppingToken); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(Tick);
        do
        {
            try { await ExecutarTickAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { _log.LogError(ex, "Falha no tick do MaintenanceWorker."); }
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
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            tenants = await db.Tenants.AsNoTracking()
                .Where(t => t.IsActive)
                .Select(t => new ValueTuple<Guid, string>(t.Id, t.Timezone))
                .ToListAsync(ct);
        }

        foreach (var (tenantId, timezone) in tenants)
        {
            ct.ThrowIfCancellationRequested();

            var local = FusoHorario.AgoraLocal(timezone);
            var hoje = DateOnly.FromDateTime(local);
            if (local.Hour != HoraDoLote) continue;
            if (_ultimoDia.TryGetValue(tenantId, out var feito) && feito == hoje) continue;

            _ultimoDia[tenantId] = hoje;   // marca antes: uma falha não vira laço quente no próximo tick
            await RecalcularAsync(tenantId, ct);
        }
    }

    private async Task RecalcularAsync(Guid tenantId, CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var sp = scope.ServiceProvider;

        // Recorta o tenant antes de tocar no AppDbContext (o filtro global lê o CurrentTenant).
        sp.GetRequiredService<CurrentTenant>().Definir(tenantId);

        try
        {
            var calculadora = sp.GetRequiredService<IMaintenancePlanCalculator>();
            var veiculos = await calculadora.RecalcularTenantAsync(tenantId, ct);
            _log.LogInformation("Plano preventivo recalculado: {Veiculos} veículo(s) do tenant {TenantId}.", veiculos, tenantId);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _log.LogError(ex, "Recálculo do plano preventivo falhou para o tenant {TenantId}.", tenantId);
        }
    }
}
