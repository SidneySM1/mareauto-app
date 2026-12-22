using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Reports;

/// <summary>
/// Relatórios gerenciais (REL-02; API §20; TELAS §3.24).
///
/// ── DECISÃO DE ARQUITETURA: AGREGAÇÃO EM MEMÓRIA, DE PROPÓSITO ─────────────
/// As somas por dia/semana/mês acontecem em C#, depois de um SELECT enxuto (só as colunas da conta,
/// já recortado por tenant e por período). Dois motivos:
///
///   1. <b>O balde é LOCAL e a coluna é UTC.</b> "Faturamento do dia 06" numa oficina em Manaus
///      termina às 03:00 UTC do dia 07. Agrupar no banco exigiria <c>date_trunc</c> com fuso
///      (PostgreSQL) ou <c>strftime</c> (SQLite) — duas sintaxes, dois resultados, e o teste
///      passando no SQLite enquanto a produção soma o dia errado. Em C# a conta é a mesma nos dois.
///   2. <b>O volume é de oficina.</b> Um ano de uma oficina grande são milhares de OS, não milhões;
///      <see cref="PeriodoDeRelatorio.DiasMaximos"/> e os tetos deste arquivo põem o limite antes de
///      a conta ficar caro.
///
/// Se um dia virar rede com 50 filiais, o caminho é materializar por dia local num job noturno — e
/// não espalhar <c>date_trunc</c> pelas consultas.
/// </summary>
public sealed class ReportsService : IReportsService
{
    /// <summary>Teto de OS lidas por relatório (ver a nota de arquitetura acima).</summary>
    public const int TetoDeOs = 20_000;

    /// <summary>Teto de linhas de histórico de status lidas para o tempo por etapa.</summary>
    public const int TetoDeHistorico = 100_000;

    /// <summary>Quantos itens entram em cada "top" do catálogo.</summary>
    public const int TamanhoDoTop = 10;

    /// <summary>Dias sem saída que fazem uma peça contar como parada (API §20).</summary>
    public const int DiasParaPecaParada = 180;

    /// <summary>Meses sem voltar que fazem um cliente contar como sem retorno.</summary>
    public const int MesesSemRetorno = 6;

    private readonly AppDbContext _db;
    private readonly RadarParaRelatorios _radar;
    private readonly EstoqueParaRelatorios _estoque;

    public ReportsService(AppDbContext db, RadarParaRelatorios radar, EstoqueParaRelatorios estoque)
    {
        _db = db;
        _radar = radar;
        _estoque = estoque;
    }

    // ───────────────────────── Faturamento ─────────────────────────

    public async Task<RelatorioDeFaturamento> FaturamentoAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct)
    {
        var entregues = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.DeliveredAt != null
                        && o.DeliveredAt >= periodo.InicioUtc && o.DeliveredAt < periodo.FimUtc)
            .OrderBy(o => o.DeliveredAt)
            .Take(TetoDeOs)
            .Select(o => new
            {
                Em = o.DeliveredAt!.Value,
                o.LaborTotal,
                o.PartsTotal,
                o.FeesTotal,
                o.ThirdPartyTotal,
                o.DiscountTotal,
                o.Total,
            })
            .ToListAsync(ct);

        var porBalde = entregues
            .GroupBy(o => periodo.Balde(periodo.DiaLocal(o.Em)).Chave)
            .ToDictionary(g => g.Key, g => new
            {
                MaoDeObra = g.Sum(x => x.LaborTotal),
                Pecas = g.Sum(x => x.PartsTotal),
                Taxas = g.Sum(x => x.FeesTotal),
                Terceiros = g.Sum(x => x.ThirdPartyTotal),
                Descontos = g.Sum(x => x.DiscountTotal),
                Total = g.Sum(x => x.Total),
                Qtd = g.Count(),
            });

        var baldes = periodo.Baldes()
            .Select(b => porBalde.TryGetValue(b.Chave, out var v)
                ? new PontoDeFaturamento(b.Chave, b.Rotulo, v.MaoDeObra, v.Pecas, v.Terceiros, v.Taxas, v.Descontos, v.Total, v.Qtd)
                : new PontoDeFaturamento(b.Chave, b.Rotulo, 0m, 0m, 0m, 0m, 0m, 0m, 0))
            .ToList();

        var totais = new PontoDeFaturamento("total", "Total",
            baldes.Sum(b => b.MaoDeObra), baldes.Sum(b => b.Pecas), baldes.Sum(b => b.Terceiros),
            baldes.Sum(b => b.Taxas), baldes.Sum(b => b.Descontos), baldes.Sum(b => b.Total),
            baldes.Sum(b => b.OsEntregues));

        var ticket = totais.OsEntregues == 0 ? 0m : Math.Round(totais.Total / totais.OsEntregues, 2);

        return new RelatorioDeFaturamento(periodo.Rotulo(), baldes, totais, ticket);
    }

    // ───────────────────────── OS ─────────────────────────

    public async Task<RelatorioDeOs> OsAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct)
    {
        // "Por status" e "por origem" olham as OS ABERTAS NO PERÍODO (por CreatedAt) no estado em
        // que estão hoje: é a leitura que o dono faz ("das 40 que entraram em novembro, 3 ainda
        // estão paradas"). Entregues e canceladas são contadas pela data do próprio evento.
        var criadas = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.CreatedAt >= periodo.InicioUtc && o.CreatedAt < periodo.FimUtc)
            .OrderBy(o => o.CreatedAt)
            .Take(TetoDeOs)
            .Select(o => new { o.Status, o.Origin })
            .ToListAsync(ct);

        var porStatus = criadas.GroupBy(o => o.Status).ToDictionary(g => g.Key, g => g.Count());
        var porOrigem = criadas.GroupBy(o => o.Origin).ToDictionary(g => g.Key, g => g.Count());

        var entregues = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.DeliveredAt != null
                        && o.DeliveredAt >= periodo.InicioUtc && o.DeliveredAt < periodo.FimUtc)
            .OrderBy(o => o.DeliveredAt)
            .Take(TetoDeOs)
            .Select(o => new { o.Id, o.CheckedInAt, Entregue = o.DeliveredAt!.Value })
            .ToListAsync(ct);

        var canceladas = await _db.ServiceOrders.AsNoTracking()
            .CountAsync(o => o.TenantId == tenantId && o.CancelledAt != null
                             && o.CancelledAt >= periodo.InicioUtc && o.CancelledAt < periodo.FimUtc, ct);

        var portaAPorta = entregues
            .Where(o => o.CheckedInAt != null)
            .Select(o => (o.Entregue - o.CheckedInAt!.Value).TotalHours)
            .DefaultIfEmpty(double.NaN)
            .Average();

        var tempos = await TempoPorEtapaAsync(tenantId, entregues.Select(o => o.Id).ToList(), ct);
        var aprovacao = await AprovacaoAsync(tenantId, periodo, ct);

        return new RelatorioDeOs(
            periodo.Rotulo(),
            porStatus,
            porOrigem,
            criadas.Count,
            entregues.Count,
            canceladas,
            tempos,
            double.IsNaN(portaAPorta) ? null : Math.Round(portaAPorta, 1),
            aprovacao);
    }

    /// <summary>
    /// Tempo médio por etapa a partir de <c>ServiceOrderStatusHistory</c> (REL-02).
    ///
    /// A conta é: cada linha do histórico diz QUANDO a OS entrou num status; o tempo nesse status é
    /// a diferença até a linha SEGUINTE da mesma OS. A última linha de cada OS não conta — a OS
    /// ainda está nela (ou acabou de ser entregue), e contar "até agora" faria a média crescer só
    /// porque o relatório foi aberto mais tarde.
    ///
    /// Público e <c>static</c> na parte da conta para o teste poder montar um histórico à mão e
    /// conferir número por número (é o teste pedido em PLANO §3.19).
    /// </summary>
    public static IReadOnlyList<TempoPorEtapa> CalcularTempoPorEtapa(
        IEnumerable<(Guid OsId, ServiceOrderStatus Status, DateTime Em)> historico)
    {
        var acumulado = new Dictionary<ServiceOrderStatus, (double Horas, int Amostras)>();

        foreach (var porOs in historico.GroupBy(h => h.OsId))
        {
            var linhas = porOs.OrderBy(h => h.Em).ToList();
            for (var i = 0; i < linhas.Count - 1; i++)
            {
                var horas = (linhas[i + 1].Em - linhas[i].Em).TotalHours;
                if (horas < 0) continue; // histórico fora de ordem não inventa média negativa

                (double Horas, int Amostras) atual = acumulado.TryGetValue(linhas[i].Status, out var v) ? v : (0d, 0);
                acumulado[linhas[i].Status] = (atual.Horas + horas, atual.Amostras + 1);
            }
        }

        return acumulado
            .Select(p => new TempoPorEtapa(p.Key, Math.Round(p.Value.Horas / p.Value.Amostras, 1), p.Value.Amostras))
            .OrderBy(t => (int)t.Status)
            .ToList();
    }

    private async Task<IReadOnlyList<TempoPorEtapa>> TempoPorEtapaAsync(Guid tenantId, List<Guid> osIds, CancellationToken ct)
    {
        if (osIds.Count == 0) return [];

        var historico = await _db.ServiceOrderStatusHistory.AsNoTracking()
            .Where(h => h.TenantId == tenantId && osIds.Contains(h.ServiceOrderId))
            .OrderBy(h => h.ServiceOrderId).ThenBy(h => h.At)
            .Take(TetoDeHistorico)
            .Select(h => new { h.ServiceOrderId, h.ToStatus, h.At })
            .ToListAsync(ct);

        return CalcularTempoPorEtapa(historico.Select(h => (h.ServiceOrderId, h.ToStatus, h.At)));
    }

    private async Task<AprovacaoDeOrcamento> AprovacaoAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct)
    {
        var enviados = await _db.Quotes.AsNoTracking()
            .Where(q => q.TenantId == tenantId && q.SentAt != null
                        && q.SentAt >= periodo.InicioUtc && q.SentAt < periodo.FimUtc)
            .Select(q => new { q.Id, q.Status })
            .ToListAsync(ct);

        var ids = enviados.Select(q => q.Id).ToList();

        var porSituacao = new Dictionary<ApprovalStatus, int>();
        if (ids.Count > 0)
        {
            porSituacao = await _db.QuoteItems.AsNoTracking()
                .Where(i => i.TenantId == tenantId && ids.Contains(i.QuoteId) && i.Type != QuoteItemType.Discount)
                .GroupBy(i => i.ApprovalStatus)
                .Select(g => new { Situacao = g.Key, Qtd = g.Count() })
                .ToDictionaryAsync(x => x.Situacao, x => x.Qtd, ct);
        }

        var itensEnviados = porSituacao.Values.Sum();
        var itensAprovados = porSituacao.TryGetValue(ApprovalStatus.Approved, out var ap) ? ap : 0;
        var itensRecusados = porSituacao.TryGetValue(ApprovalStatus.Rejected, out var re) ? re : 0;

        var aprovados = enviados.Count(q => q.Status == QuoteStatus.Approved);
        var parciais = enviados.Count(q => q.Status == QuoteStatus.PartiallyApproved);
        var recusados = enviados.Count(q => q.Status == QuoteStatus.Rejected);
        var expirados = enviados.Count(q => q.Status == QuoteStatus.Expired);

        return new AprovacaoDeOrcamento(
            enviados.Count,
            aprovados,
            parciais,
            recusados,
            expirados,
            Percentual(aprovados + parciais, enviados.Count),
            itensEnviados,
            itensAprovados,
            itensRecusados,
            Percentual(itensAprovados, itensEnviados));
    }

    // ───────────────────────── Mecânicos ─────────────────────────

    public async Task<IReadOnlyList<ProdutividadeDeMecanico>> MecanicosAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct)
    {
        var equipe = await _db.AppUsers.AsNoTracking()
            .Where(u => u.TenantId == tenantId
                        && (u.Role == UserRole.Mechanic || u.Role == UserRole.MechanicAssistant
                            || (u.AtendeNoPatio && (u.Role == UserRole.Owner || u.Role == UserRole.Manager))))
            .Select(u => new { u.Id, u.Name })
            .ToListAsync(ct);

        var apontadas = await _db.WorkLogs.AsNoTracking()
            .Where(w => w.TenantId == tenantId
                        && w.StartedAt >= periodo.InicioUtc && w.StartedAt < periodo.FimUtc)
            .GroupBy(w => new { w.UserId, w.Type })
            .Select(g => new { g.Key.UserId, g.Key.Type, Minutos = g.Sum(w => w.Minutes) })
            .ToListAsync(ct);

        var vendidas = await _db.QuoteItems.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.AssignedUserId != null
                        && i.ExecutionStatus == ExecutionStatus.Done
                        && i.CompletedAt != null
                        && i.CompletedAt >= periodo.InicioUtc && i.CompletedAt < periodo.FimUtc)
            .GroupBy(i => i.AssignedUserId!.Value)
            .Select(g => new { UsuarioId = g.Key, Minutos = g.Sum(i => i.EstimatedMinutes ?? 0) })
            .ToDictionaryAsync(x => x.UsuarioId, x => x.Minutos, ct);

        var concluidas = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.LeadMechanicId != null && o.DeliveredAt != null
                        && o.DeliveredAt >= periodo.InicioUtc && o.DeliveredAt < periodo.FimUtc)
            .GroupBy(o => o.LeadMechanicId!.Value)
            .Select(g => new { UsuarioId = g.Key, Qtd = g.Count(), Total = g.Sum(o => o.Total) })
            .ToDictionaryAsync(x => x.UsuarioId, x => new OsDoMecanico(x.Qtd, x.Total), ct);

        // Retrabalho "de verdade": OS aberta em garantia de outra (origem Warranty) no período.
        var retornos = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.LeadMechanicId != null
                        && o.WarrantyOfServiceOrderId != null
                        && o.CreatedAt >= periodo.InicioUtc && o.CreatedAt < periodo.FimUtc)
            .GroupBy(o => o.LeadMechanicId!.Value)
            .Select(g => new { UsuarioId = g.Key, Qtd = g.Count() })
            .ToDictionaryAsync(x => x.UsuarioId, x => x.Qtd, ct);

        var avaliacoes = await _db.SatisfactionSurveys.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.MechanicId != null && s.Score != null
                        && s.AnsweredAt != null
                        && s.AnsweredAt >= periodo.InicioUtc && s.AnsweredAt < periodo.FimUtc)
            .Select(s => new { UsuarioId = s.MechanicId!.Value, Nota = s.Score!.Value })
            .ToListAsync(ct);

        var notasPorUsuario = avaliacoes.GroupBy(a => a.UsuarioId)
            .ToDictionary(g => g.Key, g => g.Select(a => a.Nota).ToList());

        var semNota = new List<short>();
        var semOs = new OsDoMecanico(0, 0m);
        var linhas = new List<ProdutividadeDeMecanico>();
        foreach (var pessoa in equipe)
        {
            var minutosTotais = apontadas.Where(a => a.UserId == pessoa.Id).Sum(a => a.Minutos);
            var minutosRetrabalho = apontadas
                .Where(a => a.UserId == pessoa.Id && a.Type == WorkLogType.Rework)
                .Sum(a => a.Minutos);

            var osDele = concluidas.TryGetValue(pessoa.Id, out var c) ? c : semOs;
            var notas = notasPorUsuario.TryGetValue(pessoa.Id, out var n) ? n : semNota;

            linhas.Add(new ProdutividadeDeMecanico(
                pessoa.Id,
                pessoa.Name,
                Horas(minutosTotais),
                Horas(vendidas.TryGetValue(pessoa.Id, out var v) ? v : 0),
                osDele.Qtd,
                Horas(minutosRetrabalho),
                retornos.TryGetValue(pessoa.Id, out var r) ? r : 0,
                osDele.Qtd == 0 ? 0m : Math.Round(osDele.Total / osDele.Qtd, 2),
                osDele.Total,
                Nps(notas),
                notas.Count));
        }

        // Quem produziu mais primeiro; a chave do ranking no front é o id, nunca a posição.
        return linhas.OrderByDescending(l => l.OsConcluidas).ThenByDescending(l => l.Faturamento).ToList();
    }

    /// <summary>OS concluídas e faturamento de um mecânico no período (evita tupla anônima no dicionário).</summary>
    private sealed record OsDoMecanico(int Qtd, decimal Total);

    private static int? Nps(IReadOnlyCollection<short> notas)
    {
        if (notas.Count == 0) return null;
        var promotores = notas.Count(n => NpsCategorias.De(n) == NpsCategory.Promoter);
        var detratores = notas.Count(n => NpsCategorias.De(n) == NpsCategory.Detractor);
        return NpsCategorias.Calcular(promotores, notas.Count - promotores - detratores, detratores);
    }

    private static double Horas(int minutos) => Math.Round(minutos / 60.0, 1);

    // ───────────────────────── Clientes ─────────────────────────

    public async Task<RelatorioDeClientes> ClientesAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct)
    {
        var entregues = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.DeliveredAt != null
                        && o.DeliveredAt >= periodo.InicioUtc && o.DeliveredAt < periodo.FimUtc)
            .OrderBy(o => o.DeliveredAt)
            .Take(TetoDeOs)
            .Select(o => new { o.CustomerId, o.Total })
            .ToListAsync(ct);

        var porCliente = entregues.GroupBy(o => o.CustomerId).ToList();
        var ticket = entregues.Count == 0 ? 0m : Math.Round(entregues.Sum(o => o.Total) / entregues.Count, 2);

        var novos = await _db.Customers.AsNoTracking()
            .CountAsync(c => c.TenantId == tenantId
                             && c.CreatedAt >= periodo.InicioUtc && c.CreatedAt < periodo.FimUtc, ct);

        var ativos = await _db.Customers.AsNoTracking()
            .CountAsync(c => c.TenantId == tenantId && c.IsActive, ct);

        // Recorrência de 12 meses e "sem retorno" precisam da ÚLTIMA visita de cada cliente, que é
        // uma agregação só (GROUP BY cliente) e não uma consulta por cliente.
        var umAnoAtras = periodo.FimUtc.AddYears(-1);
        var visitas = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.DeliveredAt != null && o.DeliveredAt < periodo.FimUtc)
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                ClienteId = g.Key,
                Ultima = g.Max(o => o.DeliveredAt!.Value),
                NoAno = g.Count(o => o.DeliveredAt >= umAnoAtras),
            })
            .ToListAsync(ct);

        var corteDoRetorno = periodo.FimUtc.AddMonths(-MesesSemRetorno);
        var semRetorno = visitas.Count(v => v.Ultima < corteDoRetorno);
        var comVisitaNoAno = visitas.Where(v => v.NoAno > 0).ToList();
        var recorrencia = comVisitaNoAno.Count == 0
            ? 0m
            : Math.Round((decimal)comVisitaNoAno.Sum(v => v.NoAno) / comVisitaNoAno.Count, 2);

        return new RelatorioDeClientes(
            periodo.Rotulo(),
            ticket,
            porCliente.Count,
            novos,
            porCliente.Count(g => g.Count() > 1),
            recorrencia,
            semRetorno,
            ativos);
    }

    // ───────────────────────── Catálogo ─────────────────────────

    public async Task<RelatorioDeCatalogo> CatalogoAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct)
    {
        // Os "top" contam o que foi APROVADO em orçamento enviado no período (é o que virou receita),
        // e os "mais recusados" contam o que o cliente disse não — a lista de recuperação.
        var orcamentos = await _db.Quotes.AsNoTracking()
            .Where(q => q.TenantId == tenantId && q.SentAt != null
                        && q.SentAt >= periodo.InicioUtc && q.SentAt < periodo.FimUtc)
            .Select(q => q.Id)
            .ToListAsync(ct);

        if (orcamentos.Count == 0)
            return new RelatorioDeCatalogo(periodo.Rotulo(), [], [], []);

        var itens = await _db.QuoteItems.AsNoTracking()
            .Where(i => i.TenantId == tenantId && orcamentos.Contains(i.QuoteId) && i.Type != QuoteItemType.Discount)
            .Select(i => new
            {
                i.Type,
                i.ServiceCatalogItemId,
                i.PartId,
                i.Description,
                i.Quantity,
                i.Total,
                i.ApprovalStatus,
            })
            .ToListAsync(ct);

        var aprovados = itens.Where(i => i.ApprovalStatus == ApprovalStatus.Approved).ToList();

        return new RelatorioDeCatalogo(
            periodo.Rotulo(),
            Top(aprovados.Where(i => i.Type == QuoteItemType.Labor)
                .Select(i => (i.ServiceCatalogItemId, i.Description, i.Total))),
            Top(aprovados.Where(i => i.Type == QuoteItemType.Part)
                .Select(i => (i.PartId, i.Description, i.Total))),
            Top(itens.Where(i => i.ApprovalStatus == ApprovalStatus.Rejected)
                .Select(i => (i.ServiceCatalogItemId ?? i.PartId, i.Description, i.Total))));
    }

    private static IReadOnlyList<ItemDeCatalogo> Top(IEnumerable<(Guid? Id, string Descricao, decimal Total)> itens) =>
        itens
            // Agrupa pelo id do catálogo quando existe; item escrito à mão agrupa pela descrição,
            // senão "Troca de óleo" digitada 30 vezes apareceria como 30 serviços diferentes.
            .GroupBy(i => i.Id?.ToString() ?? i.Descricao.Trim().ToLowerInvariant())
            .Select(g => new ItemDeCatalogo(g.First().Id, g.First().Descricao, g.Count(), g.Sum(i => i.Total)))
            .OrderByDescending(i => i.Vezes)
            .ThenByDescending(i => i.Total)
            .Take(TamanhoDoTop)
            .ToList();

    // ───────────────────────── Funil do Radar ─────────────────────────

    public async Task<FunilDoRadar> FunilDoRadarAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct)
    {
        var matches = await _radar.MatchesAsync(tenantId, periodo, ct);
        if (!matches.Disponivel) return FunilDoRadar.Indisponivel;

        var osIds = matches.Matches.Select(m => m.OsId).Distinct().ToList();
        if (osIds.Count == 0)
            return new FunilDoRadar(true, matches.Geradas, matches.Exibidas, 0, 0, 0, 0, 0m, []);

        var osDoRadar = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && osIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Status, o.CustomerRepliedAt, o.AppointmentId, o.DeliveredAt, o.Total })
            .ToListAsync(ct);

        var porOs = osDoRadar.ToDictionary(o => o.Id);
        var decididoPor = matches.Matches
            .Where(m => m.DecididoPor is not null)
            .GroupBy(m => m.DecididoPor!.Value)
            .ToList();

        var nomes = new Dictionary<Guid, string>();
        if (decididoPor.Count > 0)
        {
            var usuarioIds = decididoPor.Select(g => g.Key).ToList();
            nomes = await _db.AppUsers.AsNoTracking()
                .Where(u => u.TenantId == tenantId && usuarioIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        }

        var porUsuario = decididoPor
            .Select(g =>
            {
                var suas = g.Select(m => porOs.TryGetValue(m.OsId, out var o) ? o : null).Where(o => o is not null).ToList();
                return new MatchesPorUsuario(
                    g.Key,
                    nomes.TryGetValue(g.Key, out var nome) ? nome : "Usuário",
                    g.Count(),
                    suas.Count(o => o!.DeliveredAt is not null),
                    suas.Where(o => o!.DeliveredAt is not null).Sum(o => o!.Total));
            })
            .OrderByDescending(u => u.Entregues).ThenByDescending(u => u.Matches)
            .ToList();

        return new FunilDoRadar(
            true,
            matches.Geradas,
            matches.Exibidas,
            matches.Matches.Count,
            osDoRadar.Count(o => o.CustomerRepliedAt is not null),
            osDoRadar.Count(o => o.AppointmentId is not null),
            osDoRadar.Count(o => o.DeliveredAt is not null),
            osDoRadar.Where(o => o.DeliveredAt is not null).Sum(o => o.Total),
            porUsuario);
    }

    // ───────────────────────── Financeiro ─────────────────────────

    public async Task<RelatorioFinanceiro> FinanceiroAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct)
    {
        var pagamentos = await _db.Payments.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.PaidAt >= periodo.InicioUtc && p.PaidAt < periodo.FimUtc)
            .Select(p => new { p.Method, p.Kind, p.Status, p.Amount, p.NetAmount })
            .ToListAsync(ct);

        var recebidos = pagamentos
            .Where(p => p.Status == PaymentRecordStatus.Paid && p.Kind != PaymentKind.Refund)
            .ToList();

        var porForma = recebidos
            .GroupBy(p => p.Method)
            .Select(g => new RecebimentoPorForma(g.Key, g.Count(), g.Sum(p => p.Amount), g.Sum(p => p.NetAmount)))
            .OrderByDescending(f => f.Total)
            .ToList();

        var estornado = pagamentos
            .Where(p => p.Kind == PaymentKind.Refund || p.Status == PaymentRecordStatus.Refunded)
            .Sum(p => p.Amount);

        var abertas = await _db.Receivables.AsNoTracking()
            .Where(r => r.TenantId == tenantId
                        && (r.Status == ReceivableStatus.Pending || r.Status == ReceivableStatus.Overdue))
            .Select(r => new { r.DueDate, r.Amount, r.PaidAmount })
            .ToListAsync(ct);

        var hoje = periodo.Ate;
        var vencidas = abertas.Where(r => r.DueDate < hoje).ToList();

        var comissoes = await _db.Commissions.AsNoTracking()
            .Where(c => c.TenantId == tenantId
                        && c.CreatedAt >= periodo.InicioUtc && c.CreatedAt < periodo.FimUtc)
            .GroupBy(c => c.Status)
            .Select(g => new { Situacao = g.Key, Total = g.Sum(c => c.Amount) })
            .ToListAsync(ct);

        // ── A saída (FIN-05) ────────────────────────────────────────────────────────────────
        //
        // O desembolso vem das BAIXAS pela data do extrato (`PaidOn`), não do vencimento das
        // contas: despesa de janeiro paga em fevereiro saiu do caixa em FEVEREIRO, e é assim que o
        // dono confere com o banco.
        var baixas = await _db.PayablePayments.AsNoTracking()
            .Where(b => b.TenantId == tenantId
                && b.Status == PaymentRecordStatus.Paid
                && b.PaidOn >= periodo.De && b.PaidOn <= periodo.Ate)
            .Select(b => new { b.PayableId, b.CashOut })
            .ToListAsync(ct);

        var pago = baixas.Sum(b => b.CashOut);

        var contasAbertas = await _db.Payables.AsNoTracking()
            .Where(c => c.TenantId == tenantId
                && (c.Status == PayableStatus.Pending || c.Status == PayableStatus.Overdue))
            .Select(c => new { c.DueDate, Saldo = c.Amount - c.PaidAmount })
            .ToListAsync(ct);

        var vencidasAPagar = contasAbertas.Where(c => c.DueDate < periodo.Ate).ToList();

        // Despesa por categoria: as contas que receberam baixa no período, com o nome que a
        // oficina usa HOJE (por isso resolve pelo id, não por um rótulo congelado na conta).
        var idsComBaixa = baixas.Select(b => b.PayableId).Distinct().ToList();
        var porCategoria = new List<DespesaPorCategoria>();
        if (idsComBaixa.Count > 0)
        {
            var agrupado = await _db.Payables.AsNoTracking()
                .Where(c => c.TenantId == tenantId && idsComBaixa.Contains(c.Id))
                .GroupBy(c => c.ExpenseCategoryId)
                .Select(g => new { CategoriaId = g.Key, Quantidade = g.Count() })
                .ToListAsync(ct);

            var categorias = await _db.ExpenseCategories.AsNoTracking()
                .Where(c => c.TenantId == tenantId && agrupado.Select(a => a.CategoriaId).Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => new { c.Name, c.Kind }, ct);

            var contasPorCategoria = await _db.Payables.AsNoTracking()
                .Where(c => c.TenantId == tenantId && idsComBaixa.Contains(c.Id))
                .Select(c => new { c.Id, c.ExpenseCategoryId })
                .ToListAsync(ct);

            var somaPorConta = baixas.GroupBy(b => b.PayableId)
                .ToDictionary(g => g.Key, g => g.Sum(b => b.CashOut));

            porCategoria = agrupado.Select(a =>
            {
                var total = contasPorCategoria
                    .Where(c => c.ExpenseCategoryId == a.CategoriaId)
                    .Sum(c => somaPorConta.TryGetValue(c.Id, out var v) ? v : 0m);

                var nome = categorias.TryGetValue(a.CategoriaId, out var cat) ? cat.Name : "Outras despesas";
                var natureza = categorias.TryGetValue(a.CategoriaId, out var k) ? k.Kind : ExpenseCategoryKind.Variable;
                return new DespesaPorCategoria(a.CategoriaId, nome, natureza, a.Quantidade, total);
            })
            .OrderByDescending(d => d.Total)
            .ToList();
        }

        var recebido = recebidos.Sum(p => p.Amount);

        return new RelatorioFinanceiro(
            periodo.Rotulo(),
            porForma,
            recebido,
            estornado,
            abertas.Sum(r => r.Amount - r.PaidAmount),
            vencidas.Sum(r => r.Amount - r.PaidAmount),
            vencidas.Count,
            comissoes.Where(c => c.Situacao != CommissionStatus.Paid).Sum(c => c.Total),
            comissoes.Where(c => c.Situacao == CommissionStatus.Paid).Sum(c => c.Total),
            Pago: pago,
            APagar: contasAbertas.Sum(c => c.Saldo),
            VencidoAPagar: vencidasAPagar.Sum(c => c.Saldo),
            ContasVencidas: vencidasAPagar.Count,
            PorCategoria: porCategoria,
            ResultadoDeCaixa: Math.Round(recebido - estornado - pago, 2, MidpointRounding.AwayFromZero));
    }

    // ───────────────────────── Estoque ─────────────────────────

    public async Task<RelatorioDeEstoque> EstoqueAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct)
    {
        // A PEÇA é do catálogo (sempre existe); o MOVIMENTO é do estoque (opcional). Por isso
        // "abaixo do mínimo" vale sempre e "parado há N dias" só com o módulo ligado.
        var pecas = await _db.Parts.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive)
            .Select(p => new PecaCrua(p.Id, p.Sku, p.Name, p.StockQuantity, p.ReservedQuantity,
                p.MinStockQuantity, p.AverageCost, p.CostPrice, p.CreatedAt))
            .ToListAsync(ct);

        var movimentos = await _estoque.GiroAsync(tenantId, periodo, ct);
        var agora = periodo.FimUtc;

        var todas = pecas.Select(p =>
        {
            var custo = p.CustoMedio ?? p.CustoDeCompra ?? 0m;
            movimentos.PorPeca.TryGetValue(p.Id, out var giro);

            // Peça que NUNCA saiu conta desde quando entrou no catálogo, e não "desde sempre": um
            // filtro comprado ontem não é estoque morto de 180 dias só porque ainda não foi usado.
            var referencia = giro?.UltimaSaida ?? p.CadastradaEm;
            var dias = (int)(agora - referencia).TotalDays;

            return new PecaNoEstoque(
                p.Id, p.Sku, p.Nome, p.Saldo, p.Reservado, p.Minimo,
                p.CustoMedio ?? p.CustoDeCompra,
                Math.Round(p.Saldo * custo, 2),
                giro?.UltimaSaida,
                movimentos.MovimentosDisponiveis ? dias : null,
                giro?.QuantidadeSaida ?? 0m);
        }).ToList();

        var abaixo = todas
            .Where(p => p.Minimo is { } minimo && p.Saldo - p.Reservado < minimo)
            .OrderBy(p => p.Saldo - p.Reservado)
            .ToList();

        // Sem movimentos não existe "parado": a lista vem vazia e a tela diz que o módulo está
        // desligado, em vez de apresentar o catálogo inteiro como estoque morto.
        List<PecaNoEstoque> parados = movimentos.MovimentosDisponiveis
            ? todas.Where(p => p.Saldo > 0 && p.DiasParado >= DiasParaPecaParada)
                .OrderByDescending(p => p.ValorEmEstoque)
                .ToList()
            : [];

        return new RelatorioDeEstoque(
            periodo.Rotulo(),
            movimentos.MovimentosDisponiveis,
            abaixo,
            parados,
            todas.Sum(p => p.ValorEmEstoque),
            todas.Count);
    }

    /// <summary>Projeção da peça direto do catálogo, antes de cruzar com os movimentos do estoque.</summary>
    private sealed record PecaCrua(
        Guid Id, string Sku, string Nome, decimal Saldo, decimal Reservado,
        decimal? Minimo, decimal? CustoMedio, decimal? CustoDeCompra, DateTime CadastradaEm);

    private static decimal Percentual(int parte, int total) =>
        total == 0 ? 0m : Math.Round(parte * 100m / total, 1);
}
