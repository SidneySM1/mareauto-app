using System.Data.Common;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Vehicles;

/// <summary>
/// PONTE TEMPORÁRIA. A ficha e a lista de veículos precisam do nome do cliente e de saber se há OS
/// aberta, mas <c>Customer</c> é do módulo <c>clientes</c> e <c>ServiceOrder</c> do módulo <c>os</c>
/// (PLANO §3: um módulo não cria nem referencia a entidade do outro). Para o módulo <c>veiculos</c>
/// compilar e passar nos testes isolado, a leitura é feita por SQL direto contra o contrato
/// documentado (DOMINIO §2.3 e §2.6: tabelas <c>customers</c> e <c>service_orders</c> no schema
/// <c>auto</c>, colunas em snake_case) e SEMPRE degrada em silêncio: tabela ainda inexistente devolve
/// vazio/null em vez de erro.
///
/// É ADO.NET e não LINQ porque não existe <c>DbSet</c> para estas tabelas aqui, e não é
/// <c>SqlQueryRaw&lt;T&gt;</c> porque esse atalho só serve tipos escalares.
/// O integrador troca isto por projeção tipada quando as entidades existirem (ver relatório).
/// </summary>
public sealed class LeitoresDeOutrosModulos
{
    private readonly AppDbContext _db;
    private readonly ILogger<LeitoresDeOutrosModulos> _log;

    public LeitoresDeOutrosModulos(AppDbContext db, ILogger<LeitoresDeOutrosModulos> log)
    {
        _db = db;
        _log = log;
    }

    public sealed record ClienteBasico(Guid Id, string Nome, string? Telefone, bool TemWhatsApp, string Tipo);

    public sealed record OsBasica(Guid Id, int Numero, string Status, DateTime? Prazo);

    /// <summary>Clientes por id, num SELECT só. Vazio quando a tabela ainda não existe.</summary>
    public async Task<Dictionary<Guid, ClienteBasico>> ClientesAsync(Guid tenantId, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var distintos = ids.Distinct().ToList();
        if (distintos.Count == 0) return [];

        var mapa = new Dictionary<Guid, ClienteBasico>();
        var placeholders = string.Join(", ", distintos.Select((_, i) => "@id" + i));
        // phone_is_whats_app, com os três underscores: é assim que a convenção snake_case
        // do EF quebra a propriedade PhoneIsWhatsApp. Conferido no SQL da migration.
        var sql = $"SELECT id, name, phone, phone_is_whats_app, type FROM auto.customers WHERE tenant_id = @tenant AND id IN ({placeholders})";

        await LerAsync(sql,
            cmd =>
            {
                Parametro(cmd, "@tenant", tenantId);
                for (var i = 0; i < distintos.Count; i++) Parametro(cmd, "@id" + i, distintos[i]);
            },
            leitor =>
            {
                var id = leitor.GetGuid(0);
                mapa[id] = new ClienteBasico(
                    id,
                    leitor.IsDBNull(1) ? "(sem nome)" : leitor.GetString(1),
                    leitor.IsDBNull(2) ? null : leitor.GetString(2),
                    !leitor.IsDBNull(3) && leitor.GetBoolean(3),
                    leitor.IsDBNull(4) ? "Individual" : leitor.GetString(4));
            },
            "clientes", ct);

        return mapa;
    }

    public async Task<ClienteBasico?> ClienteAsync(Guid tenantId, Guid id, CancellationToken ct)
    {
        var mapa = await ClientesAsync(tenantId, [id], ct);
        return mapa.TryGetValue(id, out var c) ? c : null;
    }

    /// <summary>OS do veículo que não está entregue nem cancelada; <c>null</c> quando não há.</summary>
    public async Task<OsBasica?> OsAbertaAsync(Guid tenantId, Guid veiculoId, CancellationToken ct)
    {
        OsBasica? resultado = null;
        const string sql = """
            SELECT id, number, status, promised_at
            FROM auto.service_orders
            WHERE tenant_id = @tenant AND vehicle_id = @veiculo AND status NOT IN ('Delivered', 'Cancelled')
            ORDER BY created_at DESC
            """;

        await LerAsync(sql,
            cmd => { Parametro(cmd, "@tenant", tenantId); Parametro(cmd, "@veiculo", veiculoId); },
            leitor =>
            {
                resultado ??= new OsBasica(
                    leitor.GetGuid(0),
                    leitor.IsDBNull(1) ? 0 : leitor.GetInt32(1),
                    leitor.IsDBNull(2) ? "Contact" : leitor.GetString(2),
                    leitor.IsDBNull(3) ? null : leitor.GetDateTime(3));
            },
            "os", ct);

        return resultado;
    }

    /// <summary>
    /// Ids dos clientes cujo nome casa com o termo — permite a lista de veículos buscar por cliente
    /// (VEI-01) sem o módulo <c>veiculos</c> conhecer a entidade <c>Customer</c>.
    /// </summary>
    public async Task<List<Guid>> IdsPorNomeAsync(Guid tenantId, string termo, CancellationToken ct)
    {
        var ids = new List<Guid>();
        var limpo = termo?.Trim();
        if (string.IsNullOrEmpty(limpo) || limpo.Length < 2) return ids;

        // `search_text` é a coluna de busca sem acento de DOMINIO §1; cai para `name` se não existir.
        const string sql = """
            SELECT id FROM auto.customers
            WHERE tenant_id = @tenant AND (search_text LIKE @termo OR lower(name) LIKE @termo)
            LIMIT 200
            """;

        await LerAsync(sql,
            cmd =>
            {
                Parametro(cmd, "@tenant", tenantId);
                Parametro(cmd, "@termo", "%" + limpo.ToLowerInvariant() + "%");
            },
            leitor => ids.Add(leitor.GetGuid(0)),
            "clientes", ct);

        return ids;
    }

    /// <summary>Última visita (OS entregue) de vários veículos num SELECT — evita N+1 na lista.</summary>
    public async Task<Dictionary<Guid, DateTime>> UltimasVisitasAsync(Guid tenantId, IReadOnlyCollection<Guid> veiculoIds, CancellationToken ct)
    {
        var mapa = new Dictionary<Guid, DateTime>();
        var distintos = veiculoIds.Distinct().ToList();
        if (distintos.Count == 0) return mapa;

        var placeholders = string.Join(", ", distintos.Select((_, i) => "@v" + i));
        var sql = $"""
            SELECT vehicle_id, MAX(delivered_at)
            FROM auto.service_orders
            WHERE tenant_id = @tenant AND delivered_at IS NOT NULL AND vehicle_id IN ({placeholders})
            GROUP BY vehicle_id
            """;

        await LerAsync(sql,
            cmd =>
            {
                Parametro(cmd, "@tenant", tenantId);
                for (var i = 0; i < distintos.Count; i++) Parametro(cmd, "@v" + i, distintos[i]);
            },
            leitor =>
            {
                if (!leitor.IsDBNull(1)) mapa[leitor.GetGuid(0)] = leitor.GetDateTime(1);
            },
            "os", ct);

        return mapa;
    }

    /// <summary>Data da última OS entregue do veículo (coluna "Última visita").</summary>
    public async Task<DateTime?> UltimaVisitaAsync(Guid tenantId, Guid veiculoId, CancellationToken ct)
    {
        DateTime? resultado = null;
        const string sql = """
            SELECT delivered_at
            FROM auto.service_orders
            WHERE tenant_id = @tenant AND vehicle_id = @veiculo AND delivered_at IS NOT NULL
            ORDER BY delivered_at DESC
            """;

        await LerAsync(sql,
            cmd => { Parametro(cmd, "@tenant", tenantId); Parametro(cmd, "@veiculo", veiculoId); },
            leitor => { resultado ??= leitor.IsDBNull(0) ? null : (DateTime?)leitor.GetDateTime(0); },
            "os", ct);

        return resultado;
    }

    private async Task LerAsync(string sql, Action<DbCommand> parametros, Action<DbDataReader> porLinha, string modulo, CancellationToken ct)
    {
        if (!_db.Database.IsRelational()) return;

        var conexao = _db.Database.GetDbConnection();
        var abriAqui = conexao.State != System.Data.ConnectionState.Open;
        try
        {
            if (abriAqui) await conexao.OpenAsync(ct);

            await using var cmd = conexao.CreateCommand();
            cmd.CommandText = sql;
            if (_db.Database.CurrentTransaction is not null)
                cmd.Transaction = _db.Database.CurrentTransaction.GetDbTransaction();
            parametros(cmd);

            await using var leitor = await cmd.ExecuteReaderAsync(ct);
            while (await leitor.ReadAsync(ct)) porLinha(leitor);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "Leitura do módulo `{Modulo}` indisponível (ainda não integrado).", modulo);
        }
        finally
        {
            if (abriAqui && conexao.State == System.Data.ConnectionState.Open) await conexao.CloseAsync();
        }
    }

    private static void Parametro(DbCommand cmd, string nome, object valor)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = nome;
        p.Value = valor;
        cmd.Parameters.Add(p);
    }
}
