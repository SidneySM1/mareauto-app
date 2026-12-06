using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Maintenance;

/// <summary>Projeção de quilometragem de um veículo (RN-06).</summary>
/// <param name="KmProjetado">Km estimado para hoje: <c>km base + média × dias desde a leitura base</c>.</param>
/// <param name="MediaDiariaKm">Média de km/dia usada.</param>
/// <param name="MediaEstimada">true = caiu no <c>DefaultDailyKm</c> (sem histórico suficiente).</param>
/// <param name="KmBase">Km da leitura mais recente que não é correção (ou o km atual do veículo).</param>
/// <param name="BaseEm">Data dessa leitura.</param>
public sealed record ProjecaoDeKm(int KmProjetado, decimal MediaDiariaKm, bool MediaEstimada, int KmBase, DateOnly? BaseEm);

/// <summary>Resultado do cálculo de um item do plano (RN-30), antes de ser gravado.</summary>
public sealed record ItemCalculado(int? NextDueKm, DateOnly? NextDueAt, PlanStatus Status);

/// <summary>Quantos planos foram criados, atualizados e removidos num recálculo.</summary>
public sealed record RecalculoDoVeiculo(Guid VehicleId, int Criados, int Atualizados, int Removidos, ProjecaoDeKm Projecao);

/// <summary>
/// Recalcula o plano preventivo (RN-30) — é daqui que o Radar tira "está na hora de trocar o óleo"
/// e "não temos registro de troca da correia".
/// </summary>
public interface IMaintenancePlanCalculator
{
    /// <summary>
    /// Garante um <c>MaintenancePlan</c> para cada tipo aplicável ao veículo, puxa a última execução
    /// dos <c>MaintenanceRecord</c> e recalcula próximo vencimento e status. Chamado ao gravar km,
    /// ao entregar uma OS, ao registrar manutenção declarada e pelo <c>MaintenanceWorker</c>.
    /// </summary>
    Task<RecalculoDoVeiculo> RecalcularVeiculoAsync(Guid tenantId, Guid vehicleId, bool salvar = true, CancellationToken ct = default);

    /// <summary>Recalcula todos os veículos do tenant (worker das 02:00). Devolve quantos veículos passaram.</summary>
    Task<int> RecalcularTenantAsync(Guid tenantId, CancellationToken ct = default);

    /// <summary>Projeção de km do veículo para hoje, para a tela e para o Radar (RN-06).</summary>
    Task<ProjecaoDeKm> ProjetarAsync(Guid tenantId, Guid vehicleId, CancellationToken ct = default);
}

public sealed class MaintenancePlanCalculator : IMaintenancePlanCalculator
{
    /// <summary>Distância mínima entre as duas leituras usadas na média diária (RN-06).</summary>
    public const int DiasMinimosParaMedia = 30;

    private readonly AppDbContext _db;
    private readonly IVehicleMaintenanceData _veiculos;
    private readonly TimeProvider _tempo;

    public MaintenancePlanCalculator(AppDbContext db, IVehicleMaintenanceData veiculos, TimeProvider? tempo = null)
    {
        _db = db;
        _veiculos = veiculos;
        _tempo = tempo ?? TimeProvider.System;
    }

    // ───────────────────────── Núcleo puro (testável sem banco) ─────────────────────────

    /// <summary>
    /// RN-06: média diária = (km₂ − km₁) / dias entre as DUAS ÚLTIMAS leituras que NÃO são correção e
    /// estão a ≥ 30 dias uma da outra; sem isso (uma leitura só, ou leituras muito próximas) usa
    /// <paramref name="kmDiarioPadrao"/> (<c>TenantSettings.DefaultDailyKm</c>, 40). Km projetado = km da
    /// leitura base + média × dias desde ela, nunca abaixo do km atual do veículo.
    /// </summary>
    public static ProjecaoDeKm Projetar(VehicleMaintenanceSnapshot veiculo, DateOnly hoje, int kmDiarioPadrao)
    {
        var padrao = kmDiarioPadrao > 0 ? kmDiarioPadrao : 40;

        // Correções são ruído de digitação (RN-06): ficam fora da média e fora da base.
        var leituras = veiculo.Leituras
            .Where(l => !l.IsCorrection)
            .OrderByDescending(l => l.RecordedAt)
            .ThenByDescending(l => l.Mileage)
            .ToList();

        var kmBase = leituras.Count > 0 ? leituras[0].Mileage : veiculo.CurrentMileage;
        DateOnly? baseEm = leituras.Count > 0
            ? leituras[0].RecordedAt
            : veiculo.MileageUpdatedAt is { } atualizado ? DateOnly.FromDateTime(atualizado) : null;

        var media = (decimal)padrao;
        var estimada = true;

        for (var i = 1; i < leituras.Count; i++)
        {
            var dias = leituras[0].RecordedAt.DayNumber - leituras[i].RecordedAt.DayNumber;
            if (dias < DiasMinimosParaMedia) continue;
            var delta = leituras[0].Mileage - leituras[i].Mileage;
            if (delta < 0) break;                       // histórico inconsistente: fica no padrão
            media = Math.Round((decimal)delta / dias, 1);
            estimada = false;
            break;
        }

        var diasDesdeBase = baseEm is { } b ? Math.Max(0, hoje.DayNumber - b.DayNumber) : 0;
        var projetado = kmBase + (int)Math.Round(media * diasDesdeBase, MidpointRounding.AwayFromZero);
        projetado = Math.Max(projetado, veiculo.CurrentMileage);

        return new ProjecaoDeKm(projetado, media, estimada, kmBase, baseEm);
    }

    /// <summary>
    /// RN-30: <c>NextDueKm = LastDoneKm + IntervalKm</c>, <c>NextDueAt = LastDoneAt + IntervalMonths</c>.
    /// Status: <c>NoRecord</c> sem última execução; <c>Overdue</c> se o km projetado já passou do próximo
    /// km ou se hoje já passou da próxima data; <c>DueSoon</c> se falta ≤ <paramref name="dueSoonKm"/> km
    /// ou ≤ <paramref name="dueSoonDias"/> dias; senão <c>Ok</c>. Item adiado (<c>SnoozedUntil</c> no
    /// futuro) não escala — fica <c>Ok</c> para o Radar não insistir, mas o previsto continua visível.
    /// </summary>
    public static ItemCalculado Calcular(
        MaintenancePlan plano,
        MaintenanceType tipo,
        ProjecaoDeKm projecao,
        DateOnly hoje,
        int dueSoonKm,
        int dueSoonDias)
    {
        var intervaloKm = plano.IntervaloKmEfetivo(tipo);
        var intervaloMeses = plano.IntervaloMesesEfetivo(tipo);

        int? proximoKm = plano.LastDoneKm is { } ultimoKm && intervaloKm is > 0
            ? ultimoKm + intervaloKm.Value
            : null;
        DateOnly? proximoEm = plano.LastDoneAt is { } ultimaData && intervaloMeses is > 0
            ? ultimaData.AddMonths(intervaloMeses.Value)
            : null;

        if (!plano.TemRegistro)
            return new ItemCalculado(null, null, PlanStatus.NoRecord);

        var vencido = (proximoKm is { } pk && projecao.KmProjetado >= pk)
                   || (proximoEm is { } pe && hoje >= pe);

        var status = PlanStatus.Ok;
        if (vencido)
        {
            status = PlanStatus.Overdue;
        }
        else
        {
            var faltaKm = proximoKm is { } pk2 && pk2 - projecao.KmProjetado <= dueSoonKm;
            var faltaDia = proximoEm is { } pe2 && pe2.DayNumber - hoje.DayNumber <= dueSoonDias;
            if (faltaKm || faltaDia) status = PlanStatus.DueSoon;
        }

        if (plano.SnoozedUntil is { } adiado && adiado > hoje && status is PlanStatus.DueSoon or PlanStatus.Overdue)
            status = PlanStatus.Ok;

        return new ItemCalculado(proximoKm, proximoEm, status);
    }

    // ───────────────────────── Recálculo contra o banco ─────────────────────────

    public async Task<ProjecaoDeKm> ProjetarAsync(Guid tenantId, Guid vehicleId, CancellationToken ct = default)
    {
        var settings = await SettingsAsync(tenantId, ct);
        var registros = await RegistrosAsync(tenantId, vehicleId, ct);
        var veiculo = await SnapshotAsync(tenantId, vehicleId, registros, ct);
        return Projetar(veiculo, Hoje(), settings.DefaultDailyKm);
    }

    public async Task<RecalculoDoVeiculo> RecalcularVeiculoAsync(Guid tenantId, Guid vehicleId, bool salvar = true, CancellationToken ct = default)
    {
        var hoje = Hoje();
        var agora = _tempo.GetUtcNow().UtcDateTime;
        var settings = await SettingsAsync(tenantId, ct);

        var tipos = await _db.MaintenanceTypes.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId)
            .ToListAsync(ct);

        var planos = await _db.MaintenancePlans.IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId && p.VehicleId == vehicleId)
            .ToListAsync(ct);

        var registros = await RegistrosAsync(tenantId, vehicleId, ct);
        var veiculo = await SnapshotAsync(tenantId, vehicleId, registros, ct);
        var projecao = Projetar(veiculo, hoje, settings.DefaultDailyKm);

        // Última execução por tipo: a de data mais recente (empate: maior km).
        var ultimaPorTipo = registros
            .GroupBy(r => r.MaintenanceTypeId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(r => r.PerformedAt).ThenByDescending(r => r.Mileage ?? 0).First());

        var porTipo = planos.ToDictionary(p => p.MaintenanceTypeId);
        int criados = 0, atualizados = 0, removidos = 0;

        foreach (var tipo in tipos)
        {
            porTipo.TryGetValue(tipo.Id, out var plano);
            ultimaPorTipo.TryGetValue(tipo.Id, out var ultima);

            // Um registro prova que o item se aplica, mesmo que o filtro de combustível/correia diga que não.
            var aplicavel = tipo.AplicaAoVeiculo(veiculo.HasTimingBelt, veiculo.Fuel) || ultima is not null;
            if (!aplicavel)
            {
                // Plano de item que não serve a este veículo e sem histórico nem ajuste: não fica nagging no Radar.
                if (plano is not null && plano.IntervalKm is null && plano.IntervalMonths is null && plano.Notes is null)
                {
                    _db.MaintenancePlans.Remove(plano);
                    removidos++;
                }
                continue;
            }

            if (plano is null)
            {
                plano = new MaintenancePlan { TenantId = tenantId, VehicleId = vehicleId, MaintenanceTypeId = tipo.Id };
                _db.MaintenancePlans.Add(plano);
                criados++;
            }
            else
            {
                atualizados++;
            }

            plano.LastDoneAt = ultima?.PerformedAt;
            plano.LastDoneKm = ultima?.Mileage;
            plano.LastSource = ultima is null
                ? LastSource.Unknown
                : ultima.Source switch
                {
                    RecordSource.ServiceOrder => LastSource.ServiceOrder,
                    RecordSource.Declared or RecordSource.Radar or RecordSource.Imported => LastSource.Declared,
                    _ => LastSource.Unknown,
                };

            // Adiamento vencido não segura mais nada.
            if (plano.SnoozedUntil is { } adiado && adiado <= hoje) plano.SnoozedUntil = null;

            var calculado = Calcular(plano, tipo, projecao, hoje, settings.MaintenanceDueSoonKm, settings.MaintenanceDueSoonDays);
            plano.NextDueKm = calculado.NextDueKm;
            plano.NextDueAt = calculado.NextDueAt;
            plano.Status = calculado.Status;
            plano.StatusComputedAt = agora;
        }

        if (salvar) await _db.SaveChangesAsync(ct);
        return new RecalculoDoVeiculo(vehicleId, criados, atualizados, removidos, projecao);
    }

    public async Task<int> RecalcularTenantAsync(Guid tenantId, CancellationToken ct = default)
    {
        // Universo: veículos ativos (módulo veiculos) + qualquer veículo que já tenha plano ou registro.
        var ids = new HashSet<Guid>(await _veiculos.ListarAtivosAsync(tenantId, ct));

        ids.UnionWith(await _db.MaintenancePlans.IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId).Select(p => p.VehicleId).Distinct().ToListAsync(ct));
        ids.UnionWith(await _db.MaintenanceRecords.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId).Select(r => r.VehicleId).Distinct().ToListAsync(ct));

        var feitos = 0;
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            await RecalcularVeiculoAsync(tenantId, id, salvar: false, ct);
            feitos++;
            // Grava de 50 em 50 para não acumular um ChangeTracker gigante numa oficina grande.
            if (feitos % 50 == 0) await _db.SaveChangesAsync(ct);
        }
        await _db.SaveChangesAsync(ct);
        return feitos;
    }

    // ───────────────────────── Apoio ─────────────────────────

    private DateOnly Hoje() => DateOnly.FromDateTime(_tempo.GetUtcNow().UtcDateTime);

    private async Task<List<MaintenanceRecord>> RegistrosAsync(Guid tenantId, Guid vehicleId, CancellationToken ct) =>
        await _db.MaintenanceRecords.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && r.VehicleId == vehicleId)
            .OrderByDescending(r => r.PerformedAt)
            .ToListAsync(ct);

    /// <summary>
    /// Snapshot do veículo; se o módulo veiculos não responder, usa o maior km já registrado em
    /// manutenção como km conhecido — o plano continua valendo por data.
    /// </summary>
    private async Task<VehicleMaintenanceSnapshot> SnapshotAsync(
        Guid tenantId, Guid vehicleId, List<MaintenanceRecord> registros, CancellationToken ct)
    {
        var snapshot = await _veiculos.ObterAsync(tenantId, vehicleId, ct);
        if (snapshot is not null) return snapshot;

        var kmConhecido = registros.Count == 0 ? 0 : registros.Max(r => r.Mileage ?? 0);
        return VehicleMaintenanceSnapshot.Desconhecido(vehicleId, kmConhecido);
    }

    /// <summary>Parâmetros de DOMINIO §2.2; sem linha de settings (tenant novo) vale o padrão da entidade.</summary>
    private async Task<TenantSettings> SettingsAsync(Guid tenantId, CancellationToken ct) =>
        await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
        ?? new TenantSettings { TenantId = tenantId };
}
