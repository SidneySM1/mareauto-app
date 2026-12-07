using System.Data;
using System.Data.Common;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// Item executado visto pela COMISSÃO — só o que FIN-04 e RN-20 precisam.
/// </summary>
/// <param name="QuoteItemId">Item do orçamento (chave de idempotência da comissão).</param>
/// <param name="Descricao">Descrição que o cliente leu no orçamento.</param>
/// <param name="Tipo">`Labor`, `Part`, `Fee`, `Discount`, `ThirdParty` (DOMINIO §7).</param>
/// <param name="Total">Valor da linha (<c>Quantity × UnitPrice − Discount</c>, RN-12) — a base.</param>
/// <param name="ExecutadoPorId">Executor do item; nulo = o mecânico responsável da OS.</param>
/// <param name="CatalogoId">Serviço do catálogo, de onde sai o % que sobrepõe o do usuário.</param>
public sealed record ItemComissionavel(
    Guid QuoteItemId,
    string Descricao,
    string Tipo,
    decimal Total,
    Guid? ExecutadoPorId,
    Guid? CatalogoId);

/// <summary>
/// Porta do módulo <c>financeiro</c> para o módulo <c>orcamento</c>. <c>Quote</c> e <c>QuoteItem</c>
/// pertencem a ele (PLANO §3.7): aqui o item é um <c>Guid</c> solto e tudo o que se lê dele passa por
/// esta interface — nenhum tipo do outro módulo é referenciado, e este módulo compila sozinho.
/// Mesmo desenho da <c>IGarantiaQuotePort</c>, de propósito: duas portas iguais são mais fáceis de
/// manter do que uma genérica que serve mal às duas.
/// </summary>
public interface IFinanceQuotePort
{
    /// <summary>
    /// Itens que geram comissão na entrega: aprovados, <c>Done</c>, de tipo <c>Labor</c> e com valor
    /// positivo. <c>ThirdParty</c> fica FORA por RN-20 (o serviço não foi feito pela equipe), peça e
    /// taxa ficam fora por FIN-04 ("% sobre mão de obra") e <c>Skipped</c> por RN-24.
    /// </summary>
    Task<IReadOnlyList<ItemComissionavel>> ItensComissionaveisAsync(Guid tenantId, Guid osId, CancellationToken ct);

    /// <summary>
    /// Falso quando a última leitura falhou porque as tabelas do <c>orcamento</c> não existem. É a
    /// diferença entre "a OS não tinha mão de obra" e "não há módulo de orçamento" — sem isso, a
    /// geração concluiria "nada a comissionar" e o job marcaria a OS como já processada.
    /// </summary>
    bool OrcamentoDisponivel { get; }
}

/// <summary>
/// Implementação padrão: SQL direto em <c>quote_items</c> × <c>quotes</c> (colunas de DOMINIO §2.7 em
/// snake_case, schema <c>auto</c> no PostgreSQL e sem schema no SQLite dos testes). É SQL e não EF de
/// propósito — a entidade é de outro módulo.
///
/// <b>Degrada em silêncio</b>: tabela inexistente loga um aviso (uma vez) e devolve vazio com
/// <see cref="OrcamentoDisponivel"/> falso.
/// </summary>
public sealed class FinanceQuotePort : IFinanceQuotePort
{
    /// <summary>Único tipo que gera comissão (FIN-04). `ThirdParty` é excluído por RN-20.</summary>
    public const string TipoComissionavel = "Labor";

    private readonly AppDbContext _db;
    private readonly ILogger<FinanceQuotePort> _log;
    private bool _avisou;

    public FinanceQuotePort(AppDbContext db, ILogger<FinanceQuotePort> log)
    {
        _db = db;
        _log = log;
    }

    public bool OrcamentoDisponivel { get; private set; } = true;

    /// <summary>Prefixo do schema: <c>auto.</c> no PostgreSQL, nada no SQLite dos testes.</summary>
    private string T(string tabela) => _db.Database.IsNpgsql() ? $"auto.{tabela}" : tabela;

    public async Task<IReadOnlyList<ItemComissionavel>> ItensComissionaveisAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        if (!_db.Database.IsRelational())
        {
            OrcamentoDisponivel = false;
            return [];
        }

        var sql = $"""
            SELECT i.id, i.description, i.type, i.total, i.assigned_user_id, i.service_catalog_item_id
            FROM {T("quote_items")} i
            JOIN {T("quotes")} q ON q.id = i.quote_id
            WHERE i.tenant_id = @p0 AND q.service_order_id = @p1 AND q.status <> 'Superseded'
              AND i.approval_status = 'Approved'
              AND i.execution_status = 'Done'
              AND i.type = '{TipoComissionavel}'
            ORDER BY i.sort_order
            """;

        var conexao = _db.Database.GetDbConnection();
        var abriAqui = conexao.State != ConnectionState.Open;
        try
        {
            if (abriAqui) await _db.Database.OpenConnectionAsync(ct);
            await using var cmd = Comando(conexao, sql, tenantId, osId);
            await using var leitor = await cmd.ExecuteReaderAsync(ct);

            var itens = new List<ItemComissionavel>();
            while (await leitor.ReadAsync(ct))
            {
                if (leitor.IsDBNull(0)) continue;
                itens.Add(new ItemComissionavel(
                    QuoteItemId: leitor.GetGuid(0),
                    Descricao: leitor.IsDBNull(1) ? string.Empty : leitor.GetValue(1)?.ToString() ?? string.Empty,
                    Tipo: leitor.IsDBNull(2) ? TipoComissionavel : leitor.GetValue(2)?.ToString() ?? TipoComissionavel,
                    Total: leitor.IsDBNull(3) ? 0m : Convert.ToDecimal(leitor.GetValue(3)),
                    ExecutadoPorId: leitor.IsDBNull(4) ? null : leitor.GetGuid(4),
                    CatalogoId: leitor.IsDBNull(5) ? null : leitor.GetGuid(5)));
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
        // a comissão tem de voltar atrás junto com a entrega se o commit falhar.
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
        _log.LogWarning(ex, "Não deu para ler auto.quote_items. Nenhuma comissão será calculada enquanto o " +
                            "módulo orcamento não estiver integrado (as comissões já lançadas continuam valendo).");
    }
}
