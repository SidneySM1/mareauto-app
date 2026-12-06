using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Maintenance;

/// <summary>
/// Um item executado na OS que alimenta o plano preventivo. O módulo <c>os</c> monta esta lista na
/// entrega a partir dos <c>QuoteItem</c> com <c>ExecutionStatus=Done</c> e <c>MaintenanceTypeId</c>
/// preenchido — itens <c>Skipped</c> ficam de fora (RN-24).
/// </summary>
/// <param name="MaintenanceTypeId">Tipo de manutenção do item (<c>QuoteItem.MaintenanceTypeId</c>).</param>
/// <param name="QuoteItemId">Item do orçamento, para rastreio; opcional.</param>
/// <param name="Description">Descrição do item como saiu no orçamento; opcional.</param>
public sealed record ItemDeManutencaoExecutado(Guid MaintenanceTypeId, Guid? QuoteItemId = null, string? Description = null);

/// <summary>
/// Cria <c>MaintenanceRecord</c> e mantém o plano em dia (MAN-03). Duas portas de entrada:
/// a entrega da OS (RN-29, em lote) e o registro declarado pelo cliente ("fiz em outra oficina").
/// </summary>
public interface IMaintenanceRecordService
{
    /// <summary>
    /// RN-29 — CHAMADA DO MÓDULO <c>os</c> AO ENTREGAR A OS. Para cada item executado com tipo de
    /// manutenção, grava um registro (<c>Source=ServiceOrder</c>, <c>Mileage=MileageOut</c>) e recalcula
    /// o plano do veículo. Idempotente: reentregar/reprocessar a mesma OS não duplica registro.
    /// </summary>
    Task<IReadOnlyList<MaintenanceRecord>> RegistrarEntregaDeOsAsync(
        Guid tenantId,
        Guid vehicleId,
        Guid serviceOrderId,
        DateOnly entregueEm,
        int? kmDeSaida,
        IReadOnlyCollection<ItemDeManutencaoExecutado> itens,
        Guid? registradoPorId = null,
        bool recalcular = true,
        CancellationToken ct = default);

    /// <summary>
    /// Registro declarado (serviço feito em outro lugar) ou importado/vindo do Radar
    /// ("Não se aplica · já fiz fora", DOMINIO §5.5). Recalcula o plano em seguida.
    /// </summary>
    Task<MaintenanceRecord> RegistrarAsync(
        Guid tenantId,
        Guid vehicleId,
        Guid maintenanceTypeId,
        DateOnly realizadoEm,
        int? km = null,
        RecordSource origem = RecordSource.Declared,
        string? realizadoPor = null,
        string? observacao = null,
        string? descricao = null,
        Guid? registradoPorId = null,
        bool recalcular = true,
        CancellationToken ct = default);

    /// <summary>Vários tipos de uma vez com a mesma data/km (ex.: "já troquei óleo e filtro fora").</summary>
    Task<IReadOnlyList<MaintenanceRecord>> RegistrarVariosAsync(
        Guid tenantId,
        Guid vehicleId,
        IReadOnlyCollection<Guid> maintenanceTypeIds,
        DateOnly realizadoEm,
        int? km = null,
        RecordSource origem = RecordSource.Declared,
        string? realizadoPor = null,
        string? observacao = null,
        Guid? registradoPorId = null,
        bool recalcular = true,
        CancellationToken ct = default);
}

public sealed class MaintenanceRecordService : IMaintenanceRecordService
{
    private readonly AppDbContext _db;
    private readonly IMaintenancePlanCalculator _calculadora;

    public MaintenanceRecordService(AppDbContext db, IMaintenancePlanCalculator calculadora)
    {
        _db = db;
        _calculadora = calculadora;
    }

    public async Task<IReadOnlyList<MaintenanceRecord>> RegistrarEntregaDeOsAsync(
        Guid tenantId,
        Guid vehicleId,
        Guid serviceOrderId,
        DateOnly entregueEm,
        int? kmDeSaida,
        IReadOnlyCollection<ItemDeManutencaoExecutado> itens,
        Guid? registradoPorId = null,
        bool recalcular = true,
        CancellationToken ct = default)
    {
        if (itens.Count == 0) return [];

        var tipos = itens.Select(i => i.MaintenanceTypeId).Distinct().ToList();
        var tiposValidos = await _db.MaintenanceTypes.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId && tipos.Contains(t.Id))
            .Select(t => t.Id)
            .ToListAsync(ct);

        // Idempotência: o que esta OS já registrou (reentrega, retry do worker, reprocessamento).
        var jaRegistrados = await _db.MaintenanceRecords.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && r.ServiceOrderId == serviceOrderId)
            .Select(r => new { r.MaintenanceTypeId, r.QuoteItemId })
            .ToListAsync(ct);

        var criados = new List<MaintenanceRecord>();
        foreach (var item in itens)
        {
            if (!tiposValidos.Contains(item.MaintenanceTypeId)) continue;
            if (jaRegistrados.Any(j => j.MaintenanceTypeId == item.MaintenanceTypeId && j.QuoteItemId == item.QuoteItemId)) continue;
            if (criados.Any(c => c.MaintenanceTypeId == item.MaintenanceTypeId && c.QuoteItemId == item.QuoteItemId)) continue;

            var registro = new MaintenanceRecord
            {
                TenantId = tenantId,
                VehicleId = vehicleId,
                MaintenanceTypeId = item.MaintenanceTypeId,
                PerformedAt = entregueEm,
                Mileage = kmDeSaida,
                ServiceOrderId = serviceOrderId,
                QuoteItemId = item.QuoteItemId,
                Source = RecordSource.ServiceOrder,
                Description = Corta(item.Description, 200),
                RecordedById = registradoPorId,
            };
            _db.MaintenanceRecords.Add(registro);
            criados.Add(registro);
        }

        if (criados.Count == 0) return [];

        await _db.SaveChangesAsync(ct);
        if (recalcular) await _calculadora.RecalcularVeiculoAsync(tenantId, vehicleId, salvar: true, ct);
        return criados;
    }

    public async Task<MaintenanceRecord> RegistrarAsync(
        Guid tenantId,
        Guid vehicleId,
        Guid maintenanceTypeId,
        DateOnly realizadoEm,
        int? km = null,
        RecordSource origem = RecordSource.Declared,
        string? realizadoPor = null,
        string? observacao = null,
        string? descricao = null,
        Guid? registradoPorId = null,
        bool recalcular = true,
        CancellationToken ct = default)
    {
        var registro = new MaintenanceRecord
        {
            TenantId = tenantId,
            VehicleId = vehicleId,
            MaintenanceTypeId = maintenanceTypeId,
            PerformedAt = realizadoEm,
            Mileage = km,
            Source = origem,
            Description = Corta(descricao, 200),
            PerformedBy = Corta(realizadoPor, 120),
            Notes = Corta(observacao, 500),
            RecordedById = registradoPorId,
        };
        _db.MaintenanceRecords.Add(registro);

        await _db.SaveChangesAsync(ct);
        if (recalcular) await _calculadora.RecalcularVeiculoAsync(tenantId, vehicleId, salvar: true, ct);
        return registro;
    }

    public async Task<IReadOnlyList<MaintenanceRecord>> RegistrarVariosAsync(
        Guid tenantId,
        Guid vehicleId,
        IReadOnlyCollection<Guid> maintenanceTypeIds,
        DateOnly realizadoEm,
        int? km = null,
        RecordSource origem = RecordSource.Declared,
        string? realizadoPor = null,
        string? observacao = null,
        Guid? registradoPorId = null,
        bool recalcular = true,
        CancellationToken ct = default)
    {
        if (maintenanceTypeIds.Count == 0) return [];

        var ids = maintenanceTypeIds.Distinct().ToList();
        var validos = await _db.MaintenanceTypes.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId && ids.Contains(t.Id))
            .Select(t => t.Id)
            .ToListAsync(ct);

        var criados = new List<MaintenanceRecord>();
        foreach (var tipoId in validos)
        {
            var registro = new MaintenanceRecord
            {
                TenantId = tenantId,
                VehicleId = vehicleId,
                MaintenanceTypeId = tipoId,
                PerformedAt = realizadoEm,
                Mileage = km,
                Source = origem,
                PerformedBy = Corta(realizadoPor, 120),
                Notes = Corta(observacao, 500),
                RecordedById = registradoPorId,
            };
            _db.MaintenanceRecords.Add(registro);
            criados.Add(registro);
        }

        if (criados.Count == 0) return [];

        await _db.SaveChangesAsync(ct);
        if (recalcular) await _calculadora.RecalcularVeiculoAsync(tenantId, vehicleId, salvar: true, ct);
        return criados;
    }

    private static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }
}
