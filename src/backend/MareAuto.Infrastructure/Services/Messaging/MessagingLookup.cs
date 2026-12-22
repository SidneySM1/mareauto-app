using System.Data;
using System.Data.Common;
using MareAuto.Domain.Common;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
// GetDbTransaction() é extensão de IDbContextTransaction e mora aqui: sem este using
// a leitura por ADO não enxerga a transação do AppDbContext e o projeto não compila.
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Messaging;

/// <summary>
/// Ponte do módulo <c>mensagens</c> para dados de OUTROS módulos (<c>clientes</c> e <c>os</c>):
/// telefone e consentimento do cliente, e a OS que casa com uma resposta de WhatsApp.
///
/// O módulo <c>mensagens</c> NÃO pode referenciar <c>Customer</c> nem <c>ServiceOrder</c> (PLANO §3:
/// entidades de outro dono; o pipeline só conhece Guid). A implementação padrão
/// <see cref="MessagingSqlLookup"/> lê as colunas de <c>DOMINIO.md</c> §2.3 e §2.6 por ADO sobre a
/// MESMA conexão/transação do <c>AppDbContext</c> e, se a tabela ainda não existir (módulo não
/// integrado), degrada em vez de derrubar a mutação. Quem integrar pode trocar por uma implementação
/// tipada: <c>services.AddScoped&lt;IMessagingLookup, …&gt;()</c> DEPOIS de <c>AddMensagens()</c>.
/// </summary>
public interface IMessagingLookup
{
    Task<ClienteMensagens?> ClienteAsync(Guid tenantId, Guid customerId, CancellationToken ct);

    /// <summary>Clientes com este telefone (E.164 sem <c>+</c>) — webhook de entrada.</summary>
    Task<IReadOnlyList<ClienteMensagens>> ClientesPorTelefoneAsync(Guid tenantId, string telefone, CancellationToken ct);

    /// <summary>OS aberta do cliente em <c>Contact</c>/<c>QuoteSent</c> (a mais recente), para casar a resposta.</summary>
    Task<OsMensagens?> OsAbertaDoClienteAsync(Guid tenantId, Guid customerId, CancellationToken ct);

    Task<OsMensagens?> OsAsync(Guid tenantId, Guid serviceOrderId, CancellationToken ct);

    /// <summary>Marca <c>CustomerRepliedAt</c> na OS (MSG-11). Devolve falso se não deu (tabela ausente).</summary>
    Task<bool> MarcarClienteRespondeuAsync(Guid tenantId, Guid serviceOrderId, DateTime quandoUtc, CancellationToken ct);

    /// <summary>Desliga o marketing do cliente (<c>SAIR</c>/<c>PARAR</c>). Devolve falso se não deu.</summary>
    Task<bool> DesligarMarketingAsync(Guid tenantId, Guid customerId, CancellationToken ct);
}

/// <summary>O que o pipeline precisa saber de um cliente: para onde mandar e se pode mandar.</summary>
public sealed record ClienteMensagens(
    Guid Id,
    string Nome,
    string? Telefone,
    bool TemWhatsApp,
    bool TransacionalPermitido,
    bool MarketingPermitido,
    int PublicTokenVersion = 1)
{
    /// <summary>Primeiro nome para os templates (<c>{{cliente.primeiroNome}}</c>).</summary>
    public string PrimeiroNome => PrimeiroNomeDe(Nome);

    /// <summary>
    /// Pode receber WhatsApp desta finalidade AGORA — pela regra única de
    /// <see cref="ConsentimentoDeWhatsApp"/>, a MESMA que o cartão do Radar usa para decidir se
    /// promete "Match". Enquanto as duas respostas saíam de códigos diferentes, a tela prometia
    /// envio que o despachante já ia suprimir.
    ///
    /// <paramref name="telefone"/> é o número que de fato seria usado — no despachante é o telefone
    /// normalizado do cliente, no <c>OutboxWorker</c> é o destino já gravado na linha da fila.
    /// </summary>
    public bool PodeReceber(bool marketing, string? telefone = null) =>
        ConsentimentoDeWhatsApp.Permite(telefone ?? Telefone, TemWhatsApp, MarketingPermitido, TransacionalPermitido, marketing);

    public static string PrimeiroNomeDe(string? nome)
    {
        var limpo = nome?.Trim() ?? string.Empty;
        if (limpo.Length == 0) return "cliente";
        var espaco = limpo.IndexOf(' ');
        return espaco > 0 ? limpo[..espaco] : limpo;
    }
}

/// <summary>Recorte da OS usado pelo roteamento (fila, agente, mecânico e número para o texto).</summary>
public sealed record OsMensagens(Guid Id, int Numero, Guid CustomerId, string Status, Guid? AgenteId, string? FilaPapel, Guid? MecanicoId);

/// <inheritdoc cref="IMessagingLookup"/>
public sealed class MessagingSqlLookup : IMessagingLookup
{
    private readonly AppDbContext _db;
    private readonly ILogger<MessagingSqlLookup> _log;

    public MessagingSqlLookup(AppDbContext db, ILogger<MessagingSqlLookup> log)
    {
        _db = db;
        _log = log;
    }

    /// <summary>O PostgreSQL usa o schema <c>auto</c>; o SQLite dos testes não tem schema.</summary>
    private string T(string tabela) => _db.Database.IsNpgsql() ? $"auto.{tabela}" : tabela;

    private const string ColunasCliente =
        "id, name, phone, phone_is_whats_app, whats_app_transactional_allowed, whats_app_marketing_allowed, public_token_version";

    private const string ColunasOs =
        "id, number, customer_id, status, assigned_agent_id, queue_role, lead_mechanic_id";

    public async Task<ClienteMensagens?> ClienteAsync(Guid tenantId, Guid customerId, CancellationToken ct)
    {
        var linhas = await LerAsync(
            $"SELECT {ColunasCliente} FROM {T("customers")} WHERE tenant_id = @p0 AND id = @p1",
            [tenantId, customerId], LerCliente, ct);
        return linhas.FirstOrDefault();
    }

    public async Task<IReadOnlyList<ClienteMensagens>> ClientesPorTelefoneAsync(Guid tenantId, string telefone, CancellationToken ct)
    {
        // TODAS as variantes, e não o número como veio: o WhatsApp entrega celular brasileiro sem
        // o nono dígito a partir do DDD 31. Com igualdade exata, NENHUMA mensagem recebida achava
        // o cliente — ver `Telefone.VariantesDeBusca`, que traz a medida.
        var variantes = Telefone.VariantesDeBusca(telefone);
        if (variantes.Count == 0) return [];
        return await LerAsync(
            $"SELECT {ColunasCliente} FROM {T("customers")} WHERE tenant_id = @p0 AND (phone = ANY(@p1) OR phone2 = ANY(@p1))",
            [tenantId, variantes.ToArray()], LerCliente, ct);
    }

    public async Task<OsMensagens?> OsAbertaDoClienteAsync(Guid tenantId, Guid customerId, CancellationToken ct)
    {
        var linhas = await LerAsync(
            $"""
             SELECT {ColunasOs} FROM {T("service_orders")}
             WHERE tenant_id = @p0 AND customer_id = @p1 AND status IN ('Contact', 'QuoteSent')
             ORDER BY created_at DESC
             """,
            [tenantId, customerId], LerOs, ct);
        return linhas.FirstOrDefault();
    }

    public async Task<OsMensagens?> OsAsync(Guid tenantId, Guid serviceOrderId, CancellationToken ct)
    {
        var linhas = await LerAsync(
            $"SELECT {ColunasOs} FROM {T("service_orders")} WHERE tenant_id = @p0 AND id = @p1",
            [tenantId, serviceOrderId], LerOs, ct);
        return linhas.FirstOrDefault();
    }

    public Task<bool> MarcarClienteRespondeuAsync(Guid tenantId, Guid serviceOrderId, DateTime quandoUtc, CancellationToken ct) =>
        ExecutarAsync($"UPDATE {T("service_orders")} SET customer_replied_at = @p0 WHERE tenant_id = @p1 AND id = @p2",
            [quandoUtc, tenantId, serviceOrderId], ct);

    public Task<bool> DesligarMarketingAsync(Guid tenantId, Guid customerId, CancellationToken ct) =>
        // Só o campo derivado: a linha de CustomerConsent (com evidência e origem Inbound) é do módulo
        // `clientes`, que reage ao evento `customer.opted_out`.
        ExecutarAsync($"UPDATE {T("customers")} SET whats_app_marketing_allowed = @p0 WHERE tenant_id = @p1 AND id = @p2",
            [false, tenantId, customerId], ct);

    // ───────────────────────── ADO cru ─────────────────────────

    private static ClienteMensagens LerCliente(DbDataReader r) => new(
        r.GetGuid(0),
        r.IsDBNull(1) ? string.Empty : r.GetString(1),
        r.IsDBNull(2) ? null : r.GetString(2),
        !r.IsDBNull(3) && r.GetBoolean(3),
        r.IsDBNull(4) || r.GetBoolean(4),
        !r.IsDBNull(5) && r.GetBoolean(5),
        r.IsDBNull(6) ? 1 : r.GetInt32(6));

    private static OsMensagens LerOs(DbDataReader r) => new(
        r.GetGuid(0),
        r.IsDBNull(1) ? 0 : r.GetInt32(1),
        r.GetGuid(2),
        r.IsDBNull(3) ? string.Empty : r.GetString(3),
        r.IsDBNull(4) ? null : r.GetGuid(4),
        r.IsDBNull(5) ? null : r.GetString(5),
        r.IsDBNull(6) ? null : r.GetGuid(6));

    /// <summary>
    /// Tabela de outro módulo pode não existir ainda (o integrador gera UMA migration depois de todas
    /// as entidades). Nesse caso devolve vazio e avisa: o pipeline segue com o que tem (in-app para a
    /// equipe), em vez de a mutação toda falhar por causa de uma notificação.
    /// </summary>
    private async Task<IReadOnlyList<T>> LerAsync<T>(string sql, object?[] parametros, Func<DbDataReader, T> ler, CancellationToken ct)
    {
        try
        {
            await using var cmd = await ComandoAsync(sql, parametros, ct);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            var saida = new List<T>();
            while (await reader.ReadAsync(ct)) saida.Add(ler(reader));
            return saida;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Consulta de apoio do módulo mensagens falhou (tabela de outro módulo ausente?): {Sql}", sql);
            return [];
        }
    }

    private async Task<bool> ExecutarAsync(string sql, object?[] parametros, CancellationToken ct)
    {
        try
        {
            await using var cmd = await ComandoAsync(sql, parametros, ct);
            await cmd.ExecuteNonQueryAsync(ct);
            return true;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Comando de apoio do módulo mensagens falhou: {Sql}", sql);
            return false;
        }
    }

    /// <summary>Mesma conexão e MESMA transação do contexto — o efeito entra no commit da mutação.</summary>
    private async Task<DbCommand> ComandoAsync(string sql, object?[] parametros, CancellationToken ct)
    {
        var conn = _db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) await conn.OpenAsync(ct);

        var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var tx = _db.Database.CurrentTransaction?.GetDbTransaction();
        if (tx is not null) cmd.Transaction = tx;

        for (var i = 0; i < parametros.Length; i++)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = $"@p{i}";
            p.Value = parametros[i] ?? DBNull.Value;
            cmd.Parameters.Add(p);
        }
        return cmd;
    }
}

/// <summary>
/// Usada quando ninguém registrou um <see cref="IMessagingLookup"/> (testes de unidade): cliente
/// desconhecido, nenhuma OS. O pipeline continua funcionando para a equipe.
/// </summary>
public sealed class MessagingLookupVazio : IMessagingLookup
{
    public Task<ClienteMensagens?> ClienteAsync(Guid tenantId, Guid customerId, CancellationToken ct) =>
        Task.FromResult<ClienteMensagens?>(null);

    public Task<IReadOnlyList<ClienteMensagens>> ClientesPorTelefoneAsync(Guid tenantId, string telefone, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ClienteMensagens>>([]);

    public Task<OsMensagens?> OsAbertaDoClienteAsync(Guid tenantId, Guid customerId, CancellationToken ct) =>
        Task.FromResult<OsMensagens?>(null);

    public Task<OsMensagens?> OsAsync(Guid tenantId, Guid serviceOrderId, CancellationToken ct) =>
        Task.FromResult<OsMensagens?>(null);

    public Task<bool> MarcarClienteRespondeuAsync(Guid tenantId, Guid serviceOrderId, DateTime quandoUtc, CancellationToken ct) =>
        Task.FromResult(false);

    public Task<bool> DesligarMarketingAsync(Guid tenantId, Guid customerId, CancellationToken ct) =>
        Task.FromResult(false);
}
