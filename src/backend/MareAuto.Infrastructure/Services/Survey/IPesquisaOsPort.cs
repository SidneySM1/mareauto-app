using System.Data;
using System.Data.Common;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Survey;

/// <summary>
/// OS entregue vista pela pesquisa — só o que o job e as telas precisam saber dela.
/// <paramref name="Telefone"/> e <paramref name="TemWhatsApp"/> vêm do cliente (o convite sai por
/// WhatsApp) e <paramref name="Veiculo"/> já vem montado ("Honda Civic 2008") porque é assim que
/// entra no template.
/// </summary>
public sealed record OsEntregueParaPesquisa(
    Guid OsId,
    int Numero,
    Guid ClienteId,
    string? Telefone,
    bool TemWhatsApp,
    bool TransacionalPermitido,
    string Veiculo,
    string? Placa,
    DateTime EntregueEm,
    Guid? MecanicoId);

/// <summary>
/// Porta do módulo <c>pesquisa</c> para o módulo <c>os</c>. <c>ServiceOrder</c> pertence ao módulo
/// <c>os</c> (PLANO §3.6): aqui ele é um <c>Guid</c> solto e tudo o que se lê dele passa por esta
/// interface — nenhum tipo do outro módulo é referenciado. O integrador pode trocar a implementação
/// padrão (SQL) por uma tipada sem mexer no job nem nos endpoints.
/// </summary>
public interface IPesquisaOsPort
{
    /// <summary>
    /// OS entregues (<c>Status='Delivered'</c>) com <c>delivered_at</c> na janela, mais antigas
    /// primeiro. É o universo do <c>SurveySendJob</c>.
    /// </summary>
    Task<IReadOnlyList<OsEntregueParaPesquisa>> EntreguesAsync(Guid tenantId, DateTime de, DateTime ate, CancellationToken ct);

    /// <summary>Uma OS pelo id (página pública e registro de retorno).</summary>
    Task<OsEntregueParaPesquisa?> ObterAsync(Guid tenantId, Guid osId, CancellationToken ct);

    /// <summary>Várias OS de uma vez (lista de respostas), sem N+1.</summary>
    Task<IReadOnlyDictionary<Guid, OsEntregueParaPesquisa>> ResumosAsync(Guid tenantId, IReadOnlyCollection<Guid> osIds, CancellationToken ct);
}

/// <summary>
/// Implementação padrão da porta: SQL direto em <c>auto.service_orders</c> com <c>auto.customers</c> e
/// <c>auto.vehicles</c> (colunas de DOMINIO §2.4/§2.6 em snake_case). É SQL e não EF de propósito — a
/// entidade é de outro módulo e este módulo compila e roda sozinho.
///
/// <b>Degrada em silêncio:</b> enquanto <c>auto.service_orders</c> não existir (antes da migration
/// única do integrador, ou nos testes em SQLite), loga UM aviso e devolve vazio. Consequência
/// desejada: o job não dispara pesquisa nenhuma e a tela mostra lista vazia, em vez de o arranque
/// quebrar por causa de um módulo que ainda não entrou.
/// </summary>
public sealed class PesquisaOsPort : IPesquisaOsPort
{
    /// <summary>Teto por tick do job: uma oficina não entrega mais que isto numa janela de horas.</summary>
    private const int MaxPorJanela = 200;

    private const string Colunas = """
        SELECT os.id, os.number, os.customer_id, os.lead_mechanic_id, os.delivered_at,
               c.phone, c.phone_is_whats_app, c.whats_app_transactional_allowed,
               v.brand, v.model_family, v.model_year, v.plate
        FROM auto.service_orders os
        JOIN auto.customers c ON c.id = os.customer_id
        LEFT JOIN auto.vehicles v ON v.id = os.vehicle_id
        """;

    private readonly AppDbContext _db;
    private readonly ILogger<PesquisaOsPort> _log;
    private bool _avisou;

    public PesquisaOsPort(AppDbContext db, ILogger<PesquisaOsPort> log)
    {
        _db = db;
        _log = log;
    }

    public async Task<IReadOnlyList<OsEntregueParaPesquisa>> EntreguesAsync(Guid tenantId, DateTime de, DateTime ate, CancellationToken ct)
    {
        try
        {
            var conn = await AbrirAsync(ct);
            await using var cmd = Comando(conn,
                $"""
                {Colunas}
                WHERE os.tenant_id = @p0
                  AND os.status = 'Delivered'
                  AND os.delivered_at >= @p1
                  AND os.delivered_at <= @p2
                ORDER BY os.delivered_at
                LIMIT {MaxPorJanela}
                """, tenantId, de, ate);
            return await LerAsync(cmd, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            AvisarUmaVez(ex);
            return [];
        }
    }

    public async Task<OsEntregueParaPesquisa?> ObterAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        try
        {
            var conn = await AbrirAsync(ct);
            await using var cmd = Comando(conn,
                $"""
                {Colunas}
                WHERE os.tenant_id = @p0 AND os.id = @p1
                """, tenantId, osId);
            var itens = await LerAsync(cmd, ct);
            return itens.Count > 0 ? itens[0] : null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            AvisarUmaVez(ex);
            return null;
        }
    }

    public async Task<IReadOnlyDictionary<Guid, OsEntregueParaPesquisa>> ResumosAsync(
        Guid tenantId, IReadOnlyCollection<Guid> osIds, CancellationToken ct)
    {
        var vazio = new Dictionary<Guid, OsEntregueParaPesquisa>();
        if (osIds.Count == 0) return vazio;

        try
        {
            var conn = await AbrirAsync(ct);
            var ids = osIds.Distinct().ToArray();
            var marcadores = string.Join(", ", ids.Select((_, i) => $"@p{i + 1}"));
            await using var cmd = Comando(conn,
                $"""
                {Colunas}
                WHERE os.tenant_id = @p0 AND os.id IN ({marcadores})
                """, [tenantId, .. ids.Cast<object>()]);

            var itens = await LerAsync(cmd, ct);
            return itens.ToDictionary(i => i.OsId);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            AvisarUmaVez(ex);
            return vazio;
        }
    }

    private static async Task<List<OsEntregueParaPesquisa>> LerAsync(DbCommand cmd, CancellationToken ct)
    {
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var itens = new List<OsEntregueParaPesquisa>();
        while (await r.ReadAsync(ct))
        {
            if (r.IsDBNull(0) || r.IsDBNull(2)) continue;
            itens.Add(new OsEntregueParaPesquisa(
                OsId: r.GetGuid(0),
                Numero: r.IsDBNull(1) ? 0 : Convert.ToInt32(r.GetValue(1)),
                ClienteId: r.GetGuid(2),
                MecanicoId: r.IsDBNull(3) ? null : r.GetGuid(3),
                EntregueEm: r.IsDBNull(4) ? DateTime.UtcNow : DateTime.SpecifyKind(Convert.ToDateTime(r.GetValue(4)), DateTimeKind.Utc),
                Telefone: r.IsDBNull(5) ? null : r.GetValue(5)?.ToString(),
                TemWhatsApp: !r.IsDBNull(6) && Convert.ToBoolean(r.GetValue(6)),
                TransacionalPermitido: !r.IsDBNull(7) && Convert.ToBoolean(r.GetValue(7)),
                Veiculo: Veiculo(
                    r.IsDBNull(8) ? null : r.GetValue(8)?.ToString(),
                    r.IsDBNull(9) ? null : r.GetValue(9)?.ToString(),
                    r.IsDBNull(10) ? null : Convert.ToInt32(r.GetValue(10))),
                Placa: r.IsDBNull(11) ? null : r.GetValue(11)?.ToString()));
        }
        return itens;
    }

    /// <summary>"Honda Civic 2008" — como o template escreve <c>{{veiculo.modelo}}</c>.</summary>
    public static string Veiculo(string? marca, string? familia, int? ano)
    {
        var partes = new[] { marca, familia, ano?.ToString() }.Where(p => !string.IsNullOrWhiteSpace(p));
        var texto = string.Join(" ", partes);
        return texto.Length > 0 ? texto : "seu veículo";
    }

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

    /// <summary>Um aviso por instância: sem o módulo `os` integrado isto sairia a cada tick do job.</summary>
    private void AvisarUmaVez(Exception ex)
    {
        if (_avisou) return;
        _avisou = true;
        _log.LogWarning(ex, "Não deu para ler auto.service_orders. Nenhuma pesquisa de satisfação será disparada " +
                            "enquanto o módulo os não estiver integrado (as respostas já existentes continuam valendo).");
    }
}
