using MareAuto.Infrastructure.Services.Maintenance;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo manutenção (PLANO §3.10 e §4.1): os 23 <c>MaintenanceType</c> da tabela de
/// DOMINIO §6 em TODO provisionamento de oficina, e no tenant demo um recálculo dos planos para o
/// Radar nascer com cards. Os dois hooks são idempotentes (rodam a cada arranque com
/// <c>Seed:Demo=true</c>): só criam o que falta.
/// </summary>
public static partial class SeedData
{
    /// <summary>Registrado em <c>AddManutencao()</c>; guarda contra registro duplicado.</summary>
    private static bool _hooksManutencaoRegistrados;

    public static void RegistrarHooksManutencao()
    {
        if (_hooksManutencaoRegistrados) return;
        _hooksManutencaoRegistrados = true;
        PorTenant.Add(SeedManutencaoAsync);
        Demo.Add(SeedManutencaoDemoAsync);
    }

    /// <summary>
    /// Semeia os tipos de manutenção padrão do tenant (MAN-01). Mesma rotina do
    /// <c>POST /api/manutencao/tipos/restaurar-padrao</c>: só recria os que faltam, nunca sobrescreve
    /// o intervalo que a oficina ajustou.
    /// </summary>
    public static async Task SeedManutencaoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var existentes = await db.MaintenanceTypes.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId)
            .Select(t => t.Code)
            .ToListAsync(ct);

        var novos = MaintenanceSeedDefaults.Faltantes(tenantId, existentes);
        if (novos.Count == 0) return;

        db.MaintenanceTypes.AddRange(novos);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Demo: recalcula o plano de todos os veículos (PLANO §4.1 — "planos recalculados de modo que o
    /// Radar nasça com cards"). Depende dos veículos e das OS demo já existirem, então o INTEGRADOR
    /// deve registrar este hook depois dos de <c>veiculos</c>/<c>os</c>; se rodar antes, não quebra
    /// nada e o <c>MaintenanceWorker</c> das 02:00 acerta o status.
    /// </summary>
    public static async Task SeedManutencaoDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        // Sem HTTP nem DI aqui: monta a calculadora na mão com a porta de veículos sobre o mesmo contexto.
        var calculadora = new MaintenancePlanCalculator(db, new SeedVehicleMaintenanceData(db));
        await calculadora.RecalcularTenantAsync(tenantId, ct);
    }

    /// <summary>
    /// Porta de veículos usada só pelo seed: lê <c>Vehicle</c> por SQL igual à implementação de
    /// produção, mas sem <c>ILogger</c> (o seed roda fora do escopo de DI dos serviços do módulo).
    /// </summary>
    private sealed class SeedVehicleMaintenanceData : IVehicleMaintenanceData
    {
        private readonly VehicleMaintenanceData _real;

        public SeedVehicleMaintenanceData(AppDbContext db) =>
            _real = new VehicleMaintenanceData(db, Microsoft.Extensions.Logging.Abstractions.NullLogger<VehicleMaintenanceData>.Instance);

        public Task<VehicleMaintenanceSnapshot?> ObterAsync(Guid tenantId, Guid vehicleId, CancellationToken ct) =>
            _real.ObterAsync(tenantId, vehicleId, ct);

        public Task<IReadOnlyList<Guid>> ListarAtivosAsync(Guid tenantId, CancellationToken ct) =>
            _real.ListarAtivosAsync(tenantId, ct);

        public Task<IReadOnlyDictionary<Guid, VehicleMaintenanceResumo>> ResumosAsync(
            Guid tenantId, IReadOnlyCollection<Guid> vehicleIds, CancellationToken ct) =>
            _real.ResumosAsync(tenantId, vehicleIds, ct);
    }
}
