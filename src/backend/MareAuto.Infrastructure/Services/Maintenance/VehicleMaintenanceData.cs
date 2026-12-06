using System.Data;
using System.Data.Common;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Maintenance;

/// <summary>Uma leitura de km do veículo (<c>VehicleMileageLog</c>, DOMINIO §2.4).</summary>
public sealed record LeituraDeKm(int Mileage, DateOnly RecordedAt, bool IsCorrection);

/// <summary>
/// Tudo o que o plano preventivo precisa saber do veículo (DOMINIO §2.4) para aplicar RN-06 e RN-30:
/// km atual, quando foi atualizado, se tem correia dentada, combustível e as leituras recentes.
/// </summary>
public sealed record VehicleMaintenanceSnapshot(
    Guid VehicleId,
    int CurrentMileage,
    DateTime? MileageUpdatedAt,
    bool? HasTimingBelt,
    FuelType? Fuel,
    IReadOnlyList<LeituraDeKm> Leituras)
{
    /// <summary>Snapshot mínimo quando o veículo não pôde ser lido (módulo veiculos ainda não integrado).</summary>
    public static VehicleMaintenanceSnapshot Desconhecido(Guid vehicleId, int kmConhecido = 0) =>
        new(vehicleId, kmConhecido, null, null, null, []);
}

/// <summary>Resumo do veículo para a lista "vencendo" (API §11) — sem puxar o módulo veiculos para dentro.</summary>
public sealed record VehicleMaintenanceResumo(Guid VehicleId, string? Plate, string? Brand, string? ModelFamily, int? ModelYear, int CurrentMileage);

/// <summary>
/// Porta do módulo manutenção para os dados do veículo. <c>Vehicle</c> e <c>VehicleMileageLog</c>
/// pertencem ao módulo <c>veiculos</c> (PLANO §3.4): o manutenção referencia por Guid e lê o que
/// precisa por aqui, sem entidade nem navegação cruzada. O integrador pode trocar a implementação
/// padrão (SQL) por uma tipada sem mexer no cálculo.
/// </summary>
public interface IVehicleMaintenanceData
{
    Task<VehicleMaintenanceSnapshot?> ObterAsync(Guid tenantId, Guid vehicleId, CancellationToken ct);

    /// <summary>Veículos <c>Status=Active</c> do tenant (universo do recálculo em lote).</summary>
    Task<IReadOnlyList<Guid>> ListarAtivosAsync(Guid tenantId, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, VehicleMaintenanceResumo>> ResumosAsync(Guid tenantId, IReadOnlyCollection<Guid> vehicleIds, CancellationToken ct);
}

/// <summary>
/// Implementação padrão da porta: SQL direto em <c>auto.vehicles</c> / <c>auto.vehicle_mileage_logs</c>
/// (contrato de DOMINIO §2.4, colunas em snake_case). É SQL e não EF de propósito — as entidades são de
/// outro módulo e este módulo compila e roda sozinho. Enquanto as tabelas não existirem (antes da
/// migration única do integrador, ou nos testes em SQLite), devolve "desconhecido" com um aviso: o plano
/// continua valendo pelos <c>MaintenanceRecord</c>, só sem projeção de km.
/// </summary>
public sealed class VehicleMaintenanceData : IVehicleMaintenanceData
{
    private const int MaxLeituras = 12;

    private readonly AppDbContext _db;
    private readonly ILogger<VehicleMaintenanceData> _log;
    private bool _avisou;

    public VehicleMaintenanceData(AppDbContext db, ILogger<VehicleMaintenanceData> log)
    {
        _db = db;
        _log = log;
    }

    public async Task<VehicleMaintenanceSnapshot?> ObterAsync(Guid tenantId, Guid vehicleId, CancellationToken ct)
    {
        try
        {
            var conn = await AbrirAsync(ct);

            var km = 0;
            DateTime? kmEm = null;
            bool? correiaDentada = null;
            FuelType? combustivel = null;

            await using (var cmd = Comando(conn,
                """
                SELECT current_mileage, mileage_updated_at, has_timing_belt, fuel_type
                FROM auto.vehicles
                WHERE tenant_id = @p0 AND id = @p1
                """, tenantId, vehicleId))
            await using (var r = await cmd.ExecuteReaderAsync(ct))
            {
                if (!await r.ReadAsync(ct)) return null;
                km = r.IsDBNull(0) ? 0 : Convert.ToInt32(r.GetValue(0));
                kmEm = r.IsDBNull(1) ? null : Convert.ToDateTime(r.GetValue(1));
                correiaDentada = r.IsDBNull(2) ? null : Convert.ToBoolean(r.GetValue(2));
                combustivel = r.IsDBNull(3) ? null : Combustivel(r.GetValue(3)?.ToString());
            }

            var leituras = new List<LeituraDeKm>();
            await using (var cmd = Comando(conn,
                $"""
                SELECT mileage, recorded_at, is_correction
                FROM auto.vehicle_mileage_logs
                WHERE tenant_id = @p0 AND vehicle_id = @p1
                ORDER BY recorded_at DESC
                LIMIT {MaxLeituras}
                """, tenantId, vehicleId))
            await using (var r = await cmd.ExecuteReaderAsync(ct))
            {
                while (await r.ReadAsync(ct))
                {
                    if (r.IsDBNull(0) || r.IsDBNull(1)) continue;
                    leituras.Add(new LeituraDeKm(
                        Convert.ToInt32(r.GetValue(0)),
                        DateOnly.FromDateTime(Convert.ToDateTime(r.GetValue(1))),
                        !r.IsDBNull(2) && Convert.ToBoolean(r.GetValue(2))));
                }
            }

            return new VehicleMaintenanceSnapshot(vehicleId, km, kmEm, correiaDentada, combustivel, leituras);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            AvisarUmaVez(ex);
            return null;
        }
    }

    public async Task<IReadOnlyList<Guid>> ListarAtivosAsync(Guid tenantId, CancellationToken ct)
    {
        try
        {
            var conn = await AbrirAsync(ct);
            await using var cmd = Comando(conn,
                """
                SELECT id FROM auto.vehicles
                WHERE tenant_id = @p0 AND status = 'Active'
                """, tenantId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            var ids = new List<Guid>();
            while (await r.ReadAsync(ct))
                if (!r.IsDBNull(0)) ids.Add(r.GetGuid(0));
            return ids;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            AvisarUmaVez(ex);
            return [];
        }
    }

    public async Task<IReadOnlyDictionary<Guid, VehicleMaintenanceResumo>> ResumosAsync(
        Guid tenantId, IReadOnlyCollection<Guid> vehicleIds, CancellationToken ct)
    {
        var vazio = new Dictionary<Guid, VehicleMaintenanceResumo>();
        if (vehicleIds.Count == 0) return vazio;

        try
        {
            var conn = await AbrirAsync(ct);
            var ids = vehicleIds.Distinct().ToArray();
            var placeholders = string.Join(", ", ids.Select((_, i) => $"@p{i + 1}"));
            await using var cmd = Comando(conn,
                $"""
                SELECT id, plate, brand, model_family, model_year, current_mileage
                FROM auto.vehicles
                WHERE tenant_id = @p0 AND id IN ({placeholders})
                """, [tenantId, .. ids.Cast<object>()]);
            await using var r = await cmd.ExecuteReaderAsync(ct);

            var mapa = new Dictionary<Guid, VehicleMaintenanceResumo>();
            while (await r.ReadAsync(ct))
            {
                var id = r.GetGuid(0);
                mapa[id] = new VehicleMaintenanceResumo(
                    id,
                    r.IsDBNull(1) ? null : r.GetValue(1)?.ToString(),
                    r.IsDBNull(2) ? null : r.GetValue(2)?.ToString(),
                    r.IsDBNull(3) ? null : r.GetValue(3)?.ToString(),
                    r.IsDBNull(4) ? null : Convert.ToInt32(r.GetValue(4)),
                    r.IsDBNull(5) ? 0 : Convert.ToInt32(r.GetValue(5)));
            }
            return mapa;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            AvisarUmaVez(ex);
            return vazio;
        }
    }

    private static FuelType? Combustivel(string? valor) =>
        Enum.TryParse<FuelType>(valor, ignoreCase: true, out var f) ? f : null;

    private async Task<DbConnection> AbrirAsync(CancellationToken ct)
    {
        var conn = _db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
            await _db.Database.OpenConnectionAsync(ct);
        return conn;
    }

    private DbCommand Comando(DbConnection conn, string sql, params object[] valores)
    {
        var cmd = conn.CreateCommand();
        cmd.CommandText = sql;

        // Dentro de uma transação do EF (seed, UnitOfWork) o comando precisa entrar nela também.
        var tx = _db.Database.CurrentTransaction?.GetDbTransaction();
        if (tx is not null) cmd.Transaction = tx;
        for (var i = 0; i < valores.Length; i++)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = $"@p{i}";
            p.Value = valores[i];
            cmd.Parameters.Add(p);
        }
        return cmd;
    }

    /// <summary>Um aviso por instância: sem o módulo veiculos integrado isto aconteceria a cada veículo.</summary>
    private void AvisarUmaVez(Exception ex)
    {
        if (_avisou) return;
        _avisou = true;
        _log.LogWarning(ex, "Não deu para ler auto.vehicles/auto.vehicle_mileage_logs. " +
                            "O plano preventivo segue pelos registros de manutenção, sem projeção de km.");
    }
}
