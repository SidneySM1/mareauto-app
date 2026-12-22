using System.Data.Common;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.ServiceOrders;

/// <summary>
/// PONTE PARA OS MÓDULOS QUE PENDURAM COISAS NA OS e ainda não existem como entidade aqui:
/// <c>orcamento</c> (<c>quotes</c>, <c>quote_items</c>), <c>execucao</c> (<c>part_requests</c>,
/// <c>checklist_*</c>) e <c>garantia</c> (<c>service_warranties</c>).
///
/// O módulo <c>os</c> PRECISA desses fatos para julgar T11/T13/T15/T20/T22/T23/T25/T26 e para montar
/// a pré-conferência da entrega, mas não pode criar nem referenciar a entidade de outro módulo
/// (PLANO §3). A leitura é SQL contra o contrato documentado (DOMINIO §2.7/§2.8/§2.11, colunas em
/// snake_case no schema <c>auto</c>) e SEMPRE degrada em silêncio: tabela inexistente devolve
/// "nada a impedir", nunca erro — é assim que a OS funciona antes de orçamento e execução existirem.
///
/// O integrador troca isto por projeção tipada quando as entidades existirem (ver relatório). É
/// ADO.NET e não LINQ porque não há <c>DbSet</c> para estas tabelas neste módulo.
/// </summary>
public sealed class OsBridge
{
    private readonly AppDbContext _db;
    private readonly ILogger<OsBridge> _log;

    public OsBridge(AppDbContext db, ILogger<OsBridge> log)
    {
        _db = db;
        _log = log;
    }

    /// <summary>Prefixo do schema: <c>auto.</c> no PostgreSQL, nada no SQLite dos testes.</summary>
    private string T(string tabela) => _db.Database.IsNpgsql() ? $"auto.{tabela}" : tabela;

    /// <summary>
    /// Falso quando as tabelas do módulo <c>orcamento</c> ainda NÃO existem (a última leitura falhou).
    /// É a diferença entre "o orçamento está vazio" e "não há módulo de orçamento" — sem isto, os
    /// gates de T11/T13/T15 travariam a OS por uma pendência que não existe. Atualizado a cada
    /// <see cref="QuoteVigenteAsync"/>/<see cref="ItensAsync"/>; o serviço é por escopo, então o valor
    /// vale para a requisição em curso.
    /// </summary>
    public bool OrcamentoDisponivel { get; private set; } = true;

    /// <summary>
    /// Falso quando as tabelas do módulo <c>execucao</c> (pedidos de peça, checklists) ainda não
    /// existem. Mesma razão de <see cref="OrcamentoDisponivel"/>: "não há pedido de peça" e "não há
    /// módulo de execução" levam a decisões opostas em T20/T22/T25.
    /// </summary>
    public bool ExecucaoDisponivel { get; private set; } = true;

    // ───────────────────────── orçamento ─────────────────────────

    /// <summary>Resumo da Quote vigente (maior <c>version</c> não <c>Superseded</c>).</summary>
    /// <param name="Id">Id da quote.</param>
    /// <param name="Version">Versão.</param>
    /// <param name="Status">`Draft`, `Sent`, `Approved`…</param>
    /// <param name="IsEstimate">Estimativa feita sem o carro (RN-19).</param>
    /// <param name="CurrentRound">Round corrente (RN-14).</param>
    /// <param name="Total">Total de todos os itens.</param>
    /// <param name="ApprovedTotal">Total dos itens aprovados.</param>
    public sealed record QuoteVigente(Guid Id, int Version, string Status, bool IsEstimate, int CurrentRound,
        decimal Total, decimal ApprovedTotal);

    /// <summary>Item do orçamento como o módulo <c>os</c> precisa ver (conferência da entrega e gates).</summary>
    public sealed record ItemDoOrcamento(
        Guid Id, Guid QuoteId, int Round, string Tipo, string Descricao, string Urgencia,
        string Aprovacao, string Execucao, bool SegurancaRecusadaConfirmada,
        Guid? MaintenanceTypeId, int? WarrantyDays, int? WarrantyKm, decimal Total, string? MotivoDeNaoFeito,
        decimal Quantidade = 1m);

    /// <summary>
    /// A Quote vigente da OS, ou <c>null</c> quando não há orçamento (ou o módulo não existe ainda).
    /// </summary>
    public async Task<QuoteVigente?> QuoteVigenteAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        QuoteVigente? q = null;
        var sql = $"""
            SELECT id, version, status, is_estimate, current_round, total, approved_total
            FROM {T("quotes")}
            WHERE tenant_id = @p0 AND service_order_id = @p1 AND status <> 'Superseded'
            ORDER BY version DESC
            """;

        OrcamentoDisponivel = await LerAsync(sql, [tenantId, osId], l =>
        {
            q ??= new QuoteVigente(
                l.GetGuid(0),
                l.IsDBNull(1) ? 1 : l.GetInt32(1),
                l.IsDBNull(2) ? "Draft" : l.GetString(2),
                !l.IsDBNull(3) && l.GetBoolean(3),
                l.IsDBNull(4) ? 1 : l.GetInt32(4),
                l.IsDBNull(5) ? 0m : l.GetDecimal(5),
                l.IsDBNull(6) ? 0m : l.GetDecimal(6));
        }, "orcamento", ct);

        return q;
    }

    /// <summary>Itens da Quote vigente, na ordem de exibição. Vazio quando não há orçamento.</summary>
    public async Task<IReadOnlyList<ItemDoOrcamento>> ItensAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var itens = new List<ItemDoOrcamento>();
        var sql = $"""
            SELECT i.id, i.quote_id, i.round, i.type, i.description, i.urgency, i.approval_status,
                   i.execution_status, i.safety_rejection_confirmed, i.maintenance_type_id,
                   i.warranty_days, i.warranty_km, i.total, i.skip_reason, i.quantity
            FROM {T("quote_items")} i
            JOIN {T("quotes")} q ON q.id = i.quote_id
            WHERE i.tenant_id = @p0 AND q.service_order_id = @p1 AND q.status <> 'Superseded'
            ORDER BY i.round, i.sort_order
            """;

        OrcamentoDisponivel = await LerAsync(sql, [tenantId, osId], l => itens.Add(new ItemDoOrcamento(
            l.GetGuid(0),
            l.GetGuid(1),
            l.IsDBNull(2) ? 1 : l.GetInt32(2),
            l.IsDBNull(3) ? "Labor" : l.GetString(3),
            l.IsDBNull(4) ? string.Empty : l.GetString(4),
            l.IsDBNull(5) ? "Recommended" : l.GetString(5),
            l.IsDBNull(6) ? "Pending" : l.GetString(6),
            l.IsDBNull(7) ? "NotStarted" : l.GetString(7),
            !l.IsDBNull(8) && l.GetBoolean(8),
            l.IsDBNull(9) ? null : l.GetGuid(9),
            l.IsDBNull(10) ? null : l.GetInt32(10),
            l.IsDBNull(11) ? null : l.GetInt32(11),
            l.IsDBNull(12) ? 0m : l.GetDecimal(12),
            l.IsDBNull(13) ? null : l.GetString(13),
            // A QUANTIDADE chegou em 15/12/2026: o front já declarava `quantidade` no tipo da
            // entrega e a API nunca mandou, então a conferência mostrava "undefined× · —"
            // debaixo de cada item, na tela que o cliente assina.
            l.IsDBNull(14) ? 1m : l.GetDecimal(14))), "orcamento", ct);

        return itens;
    }

    /// <summary>
    /// Grava a conferência da entrega nos itens aprovados (API §7: <c>itens:[{quoteItemId, executado,
    /// justificativa}]</c>): <c>Done</c> com <c>CompletedAt</c>, ou <c>Skipped</c> com
    /// <c>SkipReason</c> (RN-24). Devolve quantos itens foram atualizados.
    /// </summary>
    public async Task<int> AplicarConferenciaAsync(Guid tenantId,
        IReadOnlyCollection<(Guid ItemId, bool Executado, string? Justificativa)> itens, DateTime agora, CancellationToken ct)
    {
        if (itens.Count == 0) return 0;

        var atualizados = 0;
        foreach (var (itemId, executado, justificativa) in itens)
        {
            var sql = $"""
                UPDATE {T("quote_items")}
                SET execution_status = @p0, completed_at = @p1, skip_reason = @p2, updated_at = @p3
                WHERE tenant_id = @p4 AND id = @p5
                """;
            var ok = await ExecutarAsync(sql,
                [executado ? "Done" : "Skipped", executado ? agora : (object?)null,
                 executado ? null : Corta(justificativa, 200), agora, tenantId, itemId], "orcamento", ct);
            if (ok) atualizados++;
        }
        return atualizados;
    }

    // ───────────────────────── execução ─────────────────────────

    /// <summary>
    /// Pedidos de peça BLOQUEANTES ainda em aberto (<c>Requested</c>/<c>Picked</c>) — é o que
    /// sustenta T20/T22 (parar) e T25 (retomar) por RN-23.
    /// </summary>
    public async Task<int> PedidosBloqueantesAbertosAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var total = 0;
        var sql = $"""
            SELECT COUNT(1) FROM {T("part_requests")}
            WHERE tenant_id = @p0 AND service_order_id = @p1
              AND urgency = 'Blocking' AND status IN ('Requested', 'Picked')
            """;
        ExecucaoDisponivel = await LerAsync(sql, [tenantId, osId], l => total = l.IsDBNull(0) ? 0 : Convert.ToInt32(l.GetValue(0)), "execucao", ct);
        return total;
    }

    /// <summary>Qualquer pedido de peça (de qualquer urgência) em aberto nesta OS.</summary>
    public async Task<int> PedidosAbertosAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var total = 0;
        var sql = $"""
            SELECT COUNT(1) FROM {T("part_requests")}
            WHERE tenant_id = @p0 AND service_order_id = @p1 AND status IN ('Requested', 'Picked')
            """;
        ExecucaoDisponivel = await LerAsync(sql, [tenantId, osId], l => total = l.IsDBNull(0) ? 0 : Convert.ToInt32(l.GetValue(0)), "execucao", ct);
        return total;
    }

    /// <summary>
    /// Checklist obrigatório completo (gate de T23 quando <c>RequireChecklistOnReady</c>): todo item
    /// de template marcado <c>IsRequiredOnReady</c> tem resposta diferente de <c>NotChecked</c>.
    /// Sem as tabelas (ou sem template obrigatório), devolve <c>true</c> — não se inventa pendência.
    /// </summary>
    public async Task<bool> ChecklistObrigatorioCompletoAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var faltando = 0;
        var sql = $"""
            SELECT COUNT(1)
            FROM {T("checklist_templates")} t
            JOIN {T("checklist_items")} i ON i.template_id = t.id
            LEFT JOIN {T("checklist_results")} r
                   ON r.checklist_item_id = i.id AND r.service_order_id = @p1 AND r.tenant_id = @p0
            WHERE t.tenant_id = @p0 AND t.is_required_on_ready = TRUE AND t.is_active = TRUE
              AND (r.id IS NULL OR r.state = 'NotChecked')
            """;
        var leu = await LerAsync(sql, [tenantId, osId],
            l => faltando = l.IsDBNull(0) ? 0 : Convert.ToInt32(l.GetValue(0)), "execucao", ct);
        return !leu || faltando == 0;
    }

    // ───────────────────────── garantia ─────────────────────────

    /// <summary>Garantias <c>Active</c> do veículo (mostradas no acompanhamento público).</summary>
    public sealed record GarantiaResumo(Guid Id, string Descricao, DateTime? Fim, int? FimKm, string Status);

    public async Task<IReadOnlyList<GarantiaResumo>> GarantiasDoVeiculoAsync(Guid tenantId, Guid veiculoId, CancellationToken ct)
    {
        var lista = new List<GarantiaResumo>();
        var sql = $"""
            SELECT id, description, ends_at, end_km, status
            FROM {T("service_warranties")}
            WHERE tenant_id = @p0 AND vehicle_id = @p1 AND status = 'Active'
            ORDER BY ends_at
            """;
        await LerAsync(sql, [tenantId, veiculoId], l => lista.Add(new GarantiaResumo(
            l.GetGuid(0),
            l.IsDBNull(1) ? string.Empty : l.GetString(1),
            l.IsDBNull(2) ? null : l.GetDateTime(2),
            l.IsDBNull(3) ? null : l.GetInt32(3),
            l.IsDBNull(4) ? "Active" : l.GetString(4))), "garantia", ct);
        return lista;
    }

    /// <summary>
    /// RN-28 — a garantia ORIGINAL vai a <c>Claimed</c> quando o retorno em garantia é entregue
    /// (efeito de T26, DOMINIO §3). Escreve na tabela do módulo <c>garantia</c> porque a transição é
    /// desta OS; é idempotente (só mexe no que ainda está <c>Active</c>) e degrada em silêncio.
    /// <para>
    /// SÓ FECHA AS GARANTIAS ACIONADAS NESTE RETORNO (<c>claimed_in_service_order_id</c> = a OS de
    /// retorno), e não todas as <c>Active</c> da OS original. A versão anterior fechava todas: numa
    /// OS entregue com três garantias, o cliente que voltava reclamando de UMA perdia a cobertura
    /// das outras duas em silêncio, sem nada no histórico dizendo por quê. Quem registra o
    /// acionamento é <c>POST /api/garantias/acionar</c>, que grava o vínculo com o status ainda
    /// <c>Active</c>; aqui só se confirma o encerramento. Se o retorno nasceu pelo wizard sem passar
    /// pelo acionamento, o vínculo ainda não existe e esta linha não mexe em nada — o módulo
    /// <c>garantia</c> cobre esse caso nos próprios jobs, que acham o retorno e fecham depois.
    /// </para>
    /// </summary>
    public Task<bool> MarcarGarantiasAcionadasAsync(Guid tenantId, Guid osOriginalId, Guid osDeRetornoId, CancellationToken ct)
    {
        var sql = $"""
            UPDATE {T("service_warranties")}
            SET status = 'Claimed', updated_at = @p3
            WHERE tenant_id = @p0 AND service_order_id = @p1 AND status = 'Active'
              AND claimed_in_service_order_id = @p2
            """;
        return ExecutarAsync(sql, [tenantId, osOriginalId, osDeRetornoId, DateTime.UtcNow], "garantia", ct);
    }

    // ───────────────────────── ADO cru ─────────────────────────

    /// <summary>
    /// Executa a consulta e chama <paramref name="porLinha"/> em cada registro. Devolve <c>false</c>
    /// quando a tabela não existe (módulo ainda não integrado) — quem chama decide o padrão seguro.
    /// </summary>
    private async Task<bool> LerAsync(string sql, object?[] parametros, Action<DbDataReader> porLinha, string modulo, CancellationToken ct)
    {
        if (!_db.Database.IsRelational()) return false;

        var conexao = _db.Database.GetDbConnection();
        var abriAqui = conexao.State != System.Data.ConnectionState.Open;
        try
        {
            if (abriAqui) await conexao.OpenAsync(ct);
            await using var cmd = Comando(conexao, sql, parametros);
            await using var leitor = await cmd.ExecuteReaderAsync(ct);
            while (await leitor.ReadAsync(ct)) porLinha(leitor);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "Leitura do módulo {Modulo} ignorada (tabela ainda não existe?).", modulo);
            return false;
        }
        finally
        {
            if (abriAqui && conexao.State == System.Data.ConnectionState.Open) await conexao.CloseAsync();
        }
    }

    private async Task<bool> ExecutarAsync(string sql, object?[] parametros, string modulo, CancellationToken ct)
    {
        if (!_db.Database.IsRelational()) return false;

        var conexao = _db.Database.GetDbConnection();
        var abriAqui = conexao.State != System.Data.ConnectionState.Open;
        try
        {
            if (abriAqui) await conexao.OpenAsync(ct);
            await using var cmd = Comando(conexao, sql, parametros);
            return await cmd.ExecuteNonQueryAsync(ct) > 0;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "Escrita no módulo {Modulo} ignorada (tabela ainda não existe?).", modulo);
            return false;
        }
        finally
        {
            if (abriAqui && conexao.State == System.Data.ConnectionState.Open) await conexao.CloseAsync();
        }
    }

    private DbCommand Comando(DbConnection conexao, string sql, object?[] parametros)
    {
        var cmd = conexao.CreateCommand();
        cmd.CommandText = sql;
        // Entra na transação da mutação quando há uma aberta: a conferência da entrega precisa
        // voltar atrás junto com a OS se o commit falhar.
        if (_db.Database.CurrentTransaction is not null)
            cmd.Transaction = _db.Database.CurrentTransaction.GetDbTransaction();
        for (var i = 0; i < parametros.Length; i++)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = "@p" + i;
            p.Value = parametros[i] ?? DBNull.Value;
            cmd.Parameters.Add(p);
        }
        return cmd;
    }

    private static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }
}
