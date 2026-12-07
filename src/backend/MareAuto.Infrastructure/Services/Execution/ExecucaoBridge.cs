using System.Data.Common;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Execution;

/// <summary>
/// PONTE PARA O MÓDULO <c>orcamento</c> (<c>quotes</c>, <c>quote_items</c>).
///
/// O pátio trabalha em cima dos ITENS do orçamento aprovado: é o item que tem
/// <c>ExecutionStatus</c>, executor, bloqueio e motivo de "não fiz". Mas <c>QuoteItem</c> é entidade
/// do módulo <c>orcamento</c> e cada módulo precisa compilar isolado (PLANO §3) — então a leitura e a
/// escrita são SQL contra o contrato documentado (DOMINIO §2.7, colunas em snake_case no schema
/// <c>auto</c>), exatamente como o módulo <c>os</c> faz no seu <c>OsBridge</c>.
///
/// <b>Degrada em silêncio</b>: sem as tabelas (orçamento ainda não integrado), a leitura devolve
/// vazio e <see cref="Disponivel"/> fica <c>false</c> — que é a diferença entre "não há item a fazer"
/// e "não há módulo de orçamento". Sem isso, "Marcar pronto" aprovaria uma OS sem conferir item
/// nenhum, ou travaria por uma pendência que não existe.
///
/// O integrador troca por projeção tipada quando <c>orcamento</c> estiver na árvore (ver relatório);
/// a assinatura pública não muda.
/// </summary>
public sealed class ExecucaoBridge
{
    private readonly AppDbContext _db;
    private readonly ILogger<ExecucaoBridge> _log;

    public ExecucaoBridge(AppDbContext db, ILogger<ExecucaoBridge> log)
    {
        _db = db;
        _log = log;
    }

    /// <summary>Falso quando as tabelas de <c>orcamento</c> ainda não existem (última leitura falhou).</summary>
    public bool Disponivel { get; private set; } = true;

    private string T(string tabela) => _db.Database.IsNpgsql() ? $"auto.{tabela}" : tabela;

    // ───────────────────────── leitura ─────────────────────────

    /// <summary>Quote vigente (maior <c>version</c> não <c>Superseded</c>).</summary>
    /// <param name="Id">Id da quote.</param>
    /// <param name="Version">Versão.</param>
    /// <param name="Status">`Draft`, `Sent`, `Approved`, `PartiallyApproved`…</param>
    /// <param name="IsEstimate">Estimativa feita sem o carro (RN-19).</param>
    /// <param name="CurrentRound">Round corrente (RN-14).</param>
    public sealed record QuoteVigente(Guid Id, int Version, string Status, bool IsEstimate, int CurrentRound);

    /// <summary>
    /// Item do orçamento como o PÁTIO precisa vê-lo. Nada de preço de custo: o mecânico não vê
    /// <c>CostPrice</c> (RN-10), então a coluna nem é lida.
    /// </summary>
    /// <param name="Id">Id do item.</param>
    /// <param name="QuoteId">Quote a que pertence.</param>
    /// <param name="Round">1 = original; &gt; 1 = serviço adicional (RN-14).</param>
    /// <param name="Tipo">`Labor`, `Part`, `Fee`, `Discount`, `ThirdParty`.</param>
    /// <param name="Origem">`Manual`, `Kit`, `Radar`, `Ai`, `Checklist`, `Warranty`.</param>
    /// <param name="Descricao">O que fazer.</param>
    /// <param name="Explicacao">Explicação visível ao cliente.</param>
    /// <param name="Urgencia">`Safety`, `Recommended`, `Optional`.</param>
    /// <param name="Aprovacao">`Pending`, `Approved`, `Rejected`, `Deferred`.</param>
    /// <param name="Execucao">`NotStarted`, `InProgress`, `Blocked`, `Done`, `Skipped`.</param>
    /// <param name="MotivoBloqueio">`Part`, `ThirdParty`, `Approval`.</param>
    /// <param name="MotivoSkip">Obrigatório em `Skipped` (RN-24).</param>
    /// <param name="ExecutorId">Mecânico/auxiliar responsável pelo item.</param>
    /// <param name="MaintenanceTypeId">Tipo de manutenção preventiva herdado do catálogo.</param>
    /// <param name="MinutosEstimados">Tempo previsto, para o cronômetro comparar.</param>
    /// <param name="Quantidade">Quantidade.</param>
    /// <param name="ConcluidoEm">Quando ficou `Done`.</param>
    /// <param name="Ordem">`sort_order` — a ordem em que a tela mostra.</param>
    public sealed record ItemDaExecucao(
        Guid Id, Guid QuoteId, int Round, string Tipo, string Origem, string Descricao, string? Explicacao,
        string Urgencia, string Aprovacao, string Execucao, string? MotivoBloqueio, string? MotivoSkip,
        Guid? ExecutorId, Guid? MaintenanceTypeId, int? MinutosEstimados, decimal Quantidade,
        DateTime? ConcluidoEm, int Ordem)
    {
        public bool Aprovado => Aprovacao == "Approved";
        public bool Pendente => Aprovacao == "Pending";
        public bool EmAberto => Execucao is not ("Done" or "Skipped");
    }

    public async Task<QuoteVigente?> QuoteVigenteAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        QuoteVigente? q = null;
        var sql = $"""
            SELECT id, version, status, is_estimate, current_round
            FROM {T("quotes")}
            WHERE tenant_id = @p0 AND service_order_id = @p1 AND status <> 'Superseded'
            ORDER BY version DESC
            """;

        Disponivel = await LerAsync(sql, [tenantId, osId], l =>
        {
            q ??= new QuoteVigente(
                l.GetGuid(0),
                l.IsDBNull(1) ? 1 : l.GetInt32(1),
                l.IsDBNull(2) ? "Draft" : l.GetString(2),
                !l.IsDBNull(3) && l.GetBoolean(3),
                l.IsDBNull(4) ? 1 : l.GetInt32(4));
        }, ct);

        return q;
    }

    /// <summary>Itens da Quote vigente, na ordem de exibição. Vazio quando não há orçamento.</summary>
    public async Task<IReadOnlyList<ItemDaExecucao>> ItensAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var itens = new List<ItemDaExecucao>();
        var sql = $"""
            SELECT i.id, i.quote_id, i.round, i.type, i.source, i.description, i.explanation, i.urgency,
                   i.approval_status, i.execution_status, i.block_reason, i.skip_reason, i.assigned_user_id,
                   i.maintenance_type_id, i.estimated_minutes, i.quantity, i.completed_at, i.sort_order
            FROM {T("quote_items")} i
            JOIN {T("quotes")} q ON q.id = i.quote_id
            WHERE i.tenant_id = @p0 AND q.service_order_id = @p1 AND q.status <> 'Superseded'
            ORDER BY i.round, i.sort_order
            """;

        Disponivel = await LerAsync(sql, [tenantId, osId], l => itens.Add(new ItemDaExecucao(
            l.GetGuid(0),
            l.GetGuid(1),
            l.IsDBNull(2) ? 1 : l.GetInt32(2),
            l.IsDBNull(3) ? "Labor" : l.GetString(3),
            l.IsDBNull(4) ? "Manual" : l.GetString(4),
            l.IsDBNull(5) ? string.Empty : l.GetString(5),
            l.IsDBNull(6) ? null : l.GetString(6),
            l.IsDBNull(7) ? "Recommended" : l.GetString(7),
            l.IsDBNull(8) ? "Pending" : l.GetString(8),
            l.IsDBNull(9) ? "NotStarted" : l.GetString(9),
            l.IsDBNull(10) ? null : l.GetString(10),
            l.IsDBNull(11) ? null : l.GetString(11),
            l.IsDBNull(12) ? null : l.GetGuid(12),
            l.IsDBNull(13) ? null : l.GetGuid(13),
            l.IsDBNull(14) ? null : l.GetInt32(14),
            l.IsDBNull(15) ? 1m : l.GetDecimal(15),
            l.IsDBNull(16) ? null : l.GetDateTime(16),
            l.IsDBNull(17) ? 0 : l.GetInt32(17))), ct);

        return itens;
    }

    /// <summary>Um item específico (o PATCH de execução confere a OS antes de escrever).</summary>
    public async Task<ItemDaExecucao?> ItemAsync(Guid tenantId, Guid osId, Guid itemId, CancellationToken ct)
    {
        var itens = await ItensAsync(tenantId, osId, ct);
        return itens.FirstOrDefault(i => i.Id == itemId);
    }

    /// <summary>
    /// Itens de VÁRIAS OS numa consulta — é o que o Pátio precisa. Uma chamada por card daria
    /// dezenas de consultas na tela mais aberta do sistema (e a tela recarrega a cada minuto).
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, List<ItemDaExecucao>>> ItensPorOsAsync(Guid tenantId,
        IReadOnlyCollection<Guid> osIds, CancellationToken ct)
    {
        var resultado = new Dictionary<Guid, List<ItemDaExecucao>>();
        var ids = osIds.Distinct().ToList();
        if (ids.Count == 0) return resultado;

        // @p0 é o tenant; @p1… são as OS.
        var parametros = new object?[ids.Count + 1];
        parametros[0] = tenantId;
        var marcadores = new List<string>(ids.Count);
        for (var i = 0; i < ids.Count; i++)
        {
            parametros[i + 1] = ids[i];
            marcadores.Add("@p" + (i + 1));
        }

        var sql = $"""
            SELECT q.service_order_id, i.id, i.quote_id, i.round, i.type, i.source, i.description, i.explanation,
                   i.urgency, i.approval_status, i.execution_status, i.block_reason, i.skip_reason,
                   i.assigned_user_id, i.maintenance_type_id, i.estimated_minutes, i.quantity, i.completed_at,
                   i.sort_order
            FROM {T("quote_items")} i
            JOIN {T("quotes")} q ON q.id = i.quote_id
            WHERE i.tenant_id = @p0 AND q.status <> 'Superseded'
              AND q.service_order_id IN ({string.Join(", ", marcadores)})
            ORDER BY q.service_order_id, i.round, i.sort_order
            """;

        Disponivel = await LerAsync(sql, parametros, l =>
        {
            var osId = l.GetGuid(0);
            if (!resultado.TryGetValue(osId, out var lista))
            {
                lista = [];
                resultado[osId] = lista;
            }
            lista.Add(new ItemDaExecucao(
                l.GetGuid(1),
                l.GetGuid(2),
                l.IsDBNull(3) ? 1 : l.GetInt32(3),
                l.IsDBNull(4) ? "Labor" : l.GetString(4),
                l.IsDBNull(5) ? "Manual" : l.GetString(5),
                l.IsDBNull(6) ? string.Empty : l.GetString(6),
                l.IsDBNull(7) ? null : l.GetString(7),
                l.IsDBNull(8) ? "Recommended" : l.GetString(8),
                l.IsDBNull(9) ? "Pending" : l.GetString(9),
                l.IsDBNull(10) ? "NotStarted" : l.GetString(10),
                l.IsDBNull(11) ? null : l.GetString(11),
                l.IsDBNull(12) ? null : l.GetString(12),
                l.IsDBNull(13) ? null : l.GetGuid(13),
                l.IsDBNull(14) ? null : l.GetGuid(14),
                l.IsDBNull(15) ? null : l.GetInt32(15),
                l.IsDBNull(16) ? 1m : l.GetDecimal(16),
                l.IsDBNull(17) ? null : l.GetDateTime(17),
                l.IsDBNull(18) ? 0 : l.GetInt32(18)));
        }, ct);

        return resultado;
    }

    // ───────────────────────── escrita ─────────────────────────

    /// <summary>
    /// Grava o status de execução do item (EXE-03). <c>Done</c> marca <c>completed_at</c>;
    /// <c>Skipped</c> grava o motivo (RN-24); os outros limpam os dois.
    /// </summary>
    public Task<bool> AtualizarExecucaoAsync(Guid tenantId, Guid itemId, string execucao, string? motivoBloqueio,
        string? motivoSkip, Guid? executorId, DateTime agora, CancellationToken ct)
    {
        var sql = $"""
            UPDATE {T("quote_items")}
            SET execution_status = @p0, block_reason = @p1, skip_reason = @p2,
                completed_at = @p3, assigned_user_id = COALESCE(@p4, assigned_user_id), updated_at = @p5
            WHERE tenant_id = @p6 AND id = @p7
            """;
        return ExecutarAsync(sql,
            [execucao, motivoBloqueio, Corta(motivoSkip, 200),
             execucao == "Done" ? agora : (object?)null, executorId, agora, tenantId, itemId], ct);
    }

    /// <summary>
    /// "Marcar todos como executados" do <c>POST …/marcar-pronto</c> (API §9): fecha os itens
    /// APROVADOS que estavam em aberto. Não toca em item recusado, adiado nem já pulado.
    /// </summary>
    public async Task<int> ConcluirItensAprovadosAsync(Guid tenantId, Guid osId, DateTime agora, CancellationToken ct)
    {
        var itens = await ItensAsync(tenantId, osId, ct);
        var alvos = itens.Where(i => i.Aprovado && i.EmAberto).ToList();
        var feitos = 0;
        foreach (var item in alvos)
            if (await AtualizarExecucaoAsync(tenantId, item.Id, "Done", null, null, null, agora, ct))
                feitos++;
        return feitos;
    }

    /// <summary>
    /// Efeito de T20/T22 (DOMINIO §3): itens <c>Blocked</c> com <c>BlockReason</c>. Com
    /// <paramref name="itemId"/> bloqueia só aquele; sem, bloqueia os aprovados que estão em aberto.
    /// </summary>
    public async Task<int> BloquearItensAsync(Guid tenantId, Guid osId, Guid? itemId, string motivo,
        DateTime agora, CancellationToken ct)
    {
        var itens = await ItensAsync(tenantId, osId, ct);
        var alvos = itemId is { } id
            ? itens.Where(i => i.Id == id).ToList()
            : itens.Where(i => i.Aprovado && i.EmAberto && i.Execucao != "Blocked").ToList();

        var marcados = 0;
        foreach (var item in alvos)
            if (await AtualizarExecucaoAsync(tenantId, item.Id, "Blocked", motivo, null, null, agora, ct))
                marcados++;
        return marcados;
    }

    /// <summary>
    /// Efeito de T25: itens desbloqueados voltam para <c>InProgress</c> (o serviço já havia começado
    /// quando parou) ou <c>NotStarted</c> quando a OS parou antes de começar.
    /// </summary>
    public async Task<int> DesbloquearItensAsync(Guid tenantId, Guid osId, string paraStatus, DateTime agora, CancellationToken ct)
    {
        var itens = await ItensAsync(tenantId, osId, ct);
        var alvos = itens.Where(i => i.Execucao == "Blocked").ToList();
        var soltos = 0;
        foreach (var item in alvos)
            if (await AtualizarExecucaoAsync(tenantId, item.Id, paraStatus, null, null, null, agora, ct))
                soltos++;
        return soltos;
    }

    /// <summary>Dados do item que o checklist vai criar no orçamento (RN-25).</summary>
    /// <param name="QuoteId">Quote vigente.</param>
    /// <param name="Round">Round em que o item entra (RN-14).</param>
    /// <param name="Tipo">`Labor` (serviço) ou `Part`.</param>
    /// <param name="Descricao">Descrição do item.</param>
    /// <param name="Explicacao">Explicação para o cliente (o achado do checklist).</param>
    /// <param name="Urgencia">`Safety` quando o tipo de manutenção é de segurança, senão `Recommended`.</param>
    /// <param name="Quantidade">Quantidade.</param>
    /// <param name="PrecoUnitario">Preço calculado por RN-09/RN-10; 0 quando não há catálogo.</param>
    /// <param name="MinutosEstimados">Tempo padrão do serviço.</param>
    /// <param name="ServiceCatalogItemId">Serviço do catálogo sugerido.</param>
    /// <param name="MaintenanceTypeId">Tipo de manutenção.</param>
    /// <param name="GarantiaDias">Garantia do catálogo.</param>
    /// <param name="GarantiaKm">Garantia do catálogo.</param>
    /// <param name="Ordem">`sort_order`.</param>
    public sealed record NovoItemDeChecklist(
        Guid QuoteId, int Round, string Tipo, string Descricao, string? Explicacao, string Urgencia,
        decimal Quantidade, decimal PrecoUnitario, int? MinutosEstimados, Guid? ServiceCatalogItemId,
        Guid? MaintenanceTypeId, int? GarantiaDias, int? GarantiaKm, int Ordem);

    /// <summary>
    /// Cria o item <c>Source=Checklist</c> (RN-25) e devolve o id. Nasce <c>ApprovalStatus=Pending</c>:
    /// achado de inspeção é SUGESTÃO, e quem decide é o cliente — por isso também não entra nos totais
    /// (RN-12 soma só os aprovados) e não há recálculo a fazer aqui.
    /// </summary>
    public async Task<Guid?> InserirItemDeChecklistAsync(Guid tenantId, NovoItemDeChecklist novo, DateTime agora, CancellationToken ct)
    {
        var id = Guid.CreateVersion7();
        var total = Math.Round(novo.Quantidade * novo.PrecoUnitario, 2, MidpointRounding.AwayFromZero);
        var sql = $"""
            INSERT INTO {T("quote_items")}
                (id, tenant_id, created_at, quote_id, round, type, source, description, explanation,
                 quantity, unit_price, discount, total, estimated_minutes, urgency, approval_status,
                 safety_rejection_confirmed, service_catalog_item_id, maintenance_type_id,
                 execution_status, is_covered_by_warranty, warranty_days, warranty_km, sort_order)
            VALUES
                (@p0, @p1, @p2, @p3, @p4, @p5, 'Checklist', @p6, @p7,
                 @p8, @p9, 0, @p10, @p11, @p12, 'Pending',
                 @p13, @p14, @p15,
                 'NotStarted', @p16, @p17, @p18, @p19)
            """;

        var naoBooleano = !_db.Database.IsNpgsql();
        var ok = await ExecutarAsync(sql,
            [id, tenantId, agora, novo.QuoteId, novo.Round, novo.Tipo, Corta(novo.Descricao, 200),
             Corta(novo.Explicacao, 300), novo.Quantidade, novo.PrecoUnitario, total, novo.MinutosEstimados,
             novo.Urgencia, naoBooleano ? 0 : (object)false, novo.ServiceCatalogItemId, novo.MaintenanceTypeId,
             naoBooleano ? 0 : (object)false, novo.GarantiaDias, novo.GarantiaKm, novo.Ordem], ct);

        return ok ? id : null;
    }

    // ───────────────────────── ADO cru (mesmo padrão do OsBridge) ─────────────────────────

    private async Task<bool> LerAsync(string sql, object?[] parametros, Action<DbDataReader> porLinha, CancellationToken ct)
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
            _log.LogDebug(ex, "Leitura do módulo orcamento ignorada (tabela ainda não existe?).");
            return false;
        }
        finally
        {
            if (abriAqui && conexao.State == System.Data.ConnectionState.Open) await conexao.CloseAsync();
        }
    }

    private async Task<bool> ExecutarAsync(string sql, object?[] parametros, CancellationToken ct)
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
            Disponivel = false;
            _log.LogDebug(ex, "Escrita no módulo orcamento ignorada (tabela ainda não existe?).");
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
        // Entra na transação da mutação quando há uma aberta: marcar pronto conclui os itens e aplica
        // T23; se o commit falhar, os itens voltam atrás junto com a OS.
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
