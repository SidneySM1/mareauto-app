using System.Data;
using System.Data.Common;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Warranties;

/// <summary>
/// Item entregue visto pela garantia — só o que RN-27 precisa para calcular prazo e km.
/// </summary>
/// <param name="QuoteItemId">Item do orçamento (chave de idempotência da garantia).</param>
/// <param name="Descricao">Descrição que o cliente leu no orçamento.</param>
/// <param name="Tipo">`Labor`, `Part`, `Fee`, `Discount`, `ThirdParty` (DOMINIO §7).</param>
/// <param name="WarrantyDays">Dias do item; nulo herda de <c>TenantSettings.DefaultWarrantyDays</c>.</param>
/// <param name="WarrantyKm">Km do item; nulo herda de <c>TenantSettings.DefaultWarrantyKm</c>.</param>
/// <param name="CobertoPorGarantia">Item de retorno em garantia (<c>IsCoveredByWarranty</c>, RN-28).</param>
public sealed record ItemEntregue(
    Guid QuoteItemId,
    string Descricao,
    string Tipo,
    int? WarrantyDays,
    int? WarrantyKm,
    bool CobertoPorGarantia);

/// <summary>
/// Porta do módulo <c>garantia</c> para o módulo <c>orcamento</c>. <c>Quote</c> e <c>QuoteItem</c>
/// pertencem a ele (PLANO §3.7): aqui o item é um <c>Guid</c> solto e tudo o que se lê dele passa por
/// esta interface — nenhum tipo do outro módulo é referenciado, e este módulo compila sozinho.
/// O integrador pode trocar a implementação por uma tipada sem mexer no serviço nem nos endpoints.
/// </summary>
public interface IGarantiaQuotePort
{
    /// <summary>
    /// Itens APROVADOS e <c>Done</c> da quote vigente da OS, de tipo que gera garantia
    /// (<c>Labor</c>, <c>Part</c>, <c>ThirdParty</c> — RN-27). Vazio quando a OS não tem orçamento
    /// ou quando o módulo <c>orcamento</c> ainda não existe no banco.
    /// </summary>
    Task<IReadOnlyList<ItemEntregue>> ItensParaGarantiaAsync(Guid tenantId, Guid osId, CancellationToken ct);

    /// <summary>
    /// Itens cobertos por garantia de uma OS de retorno (<c>IsCoveredByWarranty=true</c>). Serve para
    /// a tela mostrar o que está sendo refeito sem custo.
    /// </summary>
    Task<IReadOnlyList<ItemEntregue>> ItensCobertosAsync(Guid tenantId, Guid osId, CancellationToken ct);

    /// <summary>
    /// Falso quando a última leitura falhou porque as tabelas do <c>orcamento</c> não existem. É a
    /// diferença entre "a OS não tinha itens" e "não há módulo de orçamento" — sem isso, a geração em
    /// T26 concluiria "nada a garantir" e perderia a garantia para sempre.
    /// </summary>
    bool OrcamentoDisponivel { get; }
}

/// <summary>
/// Implementação padrão: SQL direto em <c>quote_items</c> × <c>quotes</c> (colunas de DOMINIO §2.7 em
/// snake_case, schema <c>auto</c> no PostgreSQL e sem schema no SQLite dos testes). É SQL e não EF de
/// propósito — a entidade é de outro módulo, escrito em paralelo.
///
/// <b>Degrada em silêncio</b>, como a <c>OsBridge</c> do módulo <c>os</c>: tabela inexistente loga um
/// aviso (uma vez) e devolve vazio com <see cref="OrcamentoDisponivel"/> falso.
/// </summary>
public sealed class GarantiaQuotePort : IGarantiaQuotePort
{
    /// <summary>Tipos de item que geram garantia (RN-27). Taxa e desconto não geram.</summary>
    public static readonly string[] TiposComGarantia = ["Labor", "Part", "ThirdParty"];

    private readonly AppDbContext _db;
    private readonly ILogger<GarantiaQuotePort> _log;
    private bool _avisou;

    public GarantiaQuotePort(AppDbContext db, ILogger<GarantiaQuotePort> log)
    {
        _db = db;
        _log = log;
    }

    public bool OrcamentoDisponivel { get; private set; } = true;

    /// <summary>Prefixo do schema: <c>auto.</c> no PostgreSQL, nada no SQLite dos testes.</summary>
    private string T(string tabela) => _db.Database.IsNpgsql() ? $"auto.{tabela}" : tabela;

    public Task<IReadOnlyList<ItemEntregue>> ItensParaGarantiaAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
        LerAsync(tenantId, osId,
            $"""
             AND i.approval_status = 'Approved'
             AND i.execution_status = 'Done'
             AND i.type IN ('{string.Join("', '", TiposComGarantia)}')
             """, ct);

    public Task<IReadOnlyList<ItemEntregue>> ItensCobertosAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
        LerAsync(tenantId, osId, "AND i.is_covered_by_warranty = TRUE", ct);

    private async Task<IReadOnlyList<ItemEntregue>> LerAsync(Guid tenantId, Guid osId, string filtro, CancellationToken ct)
    {
        if (!_db.Database.IsRelational())
        {
            OrcamentoDisponivel = false;
            return [];
        }

        var sql = $"""
            SELECT i.id, i.description, i.type, i.warranty_days, i.warranty_km, i.is_covered_by_warranty
            FROM {T("quote_items")} i
            JOIN {T("quotes")} q ON q.id = i.quote_id
            WHERE i.tenant_id = @p0 AND q.service_order_id = @p1 AND q.status <> 'Superseded'
            {filtro}
            ORDER BY i.sort_order
            """;

        var conexao = _db.Database.GetDbConnection();
        var abriAqui = conexao.State != ConnectionState.Open;
        try
        {
            if (abriAqui) await _db.Database.OpenConnectionAsync(ct);
            await using var cmd = Comando(conexao, sql, tenantId, osId);
            await using var leitor = await cmd.ExecuteReaderAsync(ct);

            var itens = new List<ItemEntregue>();
            while (await leitor.ReadAsync(ct))
            {
                if (leitor.IsDBNull(0)) continue;
                itens.Add(new ItemEntregue(
                    QuoteItemId: leitor.GetGuid(0),
                    Descricao: leitor.IsDBNull(1) ? string.Empty : leitor.GetValue(1)?.ToString() ?? string.Empty,
                    Tipo: leitor.IsDBNull(2) ? "Labor" : leitor.GetValue(2)?.ToString() ?? "Labor",
                    WarrantyDays: leitor.IsDBNull(3) ? null : Convert.ToInt32(leitor.GetValue(3)),
                    WarrantyKm: leitor.IsDBNull(4) ? null : Convert.ToInt32(leitor.GetValue(4)),
                    CobertoPorGarantia: !leitor.IsDBNull(5) && Convert.ToBoolean(leitor.GetValue(5))));
            }

            OrcamentoDisponivel = true;
            return itens;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            OrcamentoDisponivel = false;
            AvisarUmaVez(ex);
            return [];
        }
        finally
        {
            if (abriAqui && conexao.State == ConnectionState.Open) await conexao.CloseAsync();
        }
    }

    private DbCommand Comando(DbConnection conexao, string sql, params object[] valores)
    {
        var cmd = conexao.CreateCommand();
        cmd.CommandText = sql;

        // Dentro de uma transação do EF (entrega, seed, UnitOfWork) o comando precisa entrar nela:
        // a garantia tem de voltar atrás junto com a entrega se o commit falhar.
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

    /// <summary>Um aviso por instância: sem o módulo `orcamento` integrado isto sairia a cada entrega.</summary>
    private void AvisarUmaVez(Exception ex)
    {
        if (_avisou) return;
        _avisou = true;
        _log.LogWarning(ex, "Não deu para ler auto.quote_items. Nenhuma garantia será gerada na entrega " +
                            "enquanto o módulo orcamento não estiver integrado (as garantias já existentes continuam valendo).");
    }
}
