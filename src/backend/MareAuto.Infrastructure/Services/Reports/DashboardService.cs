using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.ServiceOrders;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Reports;

/// <summary>
/// O Início por papel (REL-01; TELAS §3.2; API §20 <c>GET /api/inicio</c>).
///
/// É a PRIMEIRA tela do sistema, e ela tem três obrigações que moldam todo este arquivo:
///
/// <list type="number">
///   <item><b>Não cair.</b> Cada bloco é calculado dentro de <see cref="BlocoAsync"/>: uma consulta
///   que falha vira um <see cref="AvisoDeBloco"/> em português e o bloco volta nulo — a tela monta
///   o resto e o cartão quebrado explica por quê. Um Início em branco faz o sistema parecer morto,
///   e quem abre esta tela é o dono da oficina às 7h da manhã.</item>
///
///   <item><b>Mostrar o que é DESTE papel.</b> O mecânico não vê faturamento nem a fila de
///   mensagens; o Comercial vê funil do Radar; o Estoquista vê pedido de peça. Quem decide é o
///   <see cref="PerfilDoInicio"/>, montado pelo endpoint a partir de <c>Permissoes</c>. Com
///   <c>SoAsProprias</c> (mecânico e auxiliar) TODA consulta de OS é recortada por responsável —
///   não é a tela que esconde, é a consulta que não traz.</item>
///
///   <item><b>Dizer "não sei" quando não sabe.</b> Dinheiro com o módulo financeiro desligado volta
///   <c>null</c>, não <c>0</c>. Radar sem o módulo na árvore volta "ligue o Radar para ver", não
///   "0 sugestões". Zero é um fato; ausência de dado é outro, e confundir os dois é como o dono
///   perde a confiança no painel.</item>
/// </list>
///
/// As consultas são agregações pequenas e recortadas por tenant, feitas em contagens que funcionam
/// igual no PostgreSQL e no SQLite dos testes (sem índice parcial, sem função de data específica).
/// </summary>
public sealed class DashboardService : IDashboardService
{
    /// <summary>Quantos agendamentos de hoje cabem no cartão antes do "Ver agenda" (TELAS §3.2).</summary>
    public const int MaximoDaAgenda = 6;

    /// <summary>Quantos cartões entram no "Meu dia" do mecânico.</summary>
    public const int MaximoDoMeuDia = 12;

    /// <summary>Quantas OS em Contato o Comercial vê sem abrir a lista.</summary>
    public const int MaximoEmContato = 8;

    /// <summary>Horas sem resposta que fazem um orçamento enviado virar item de atenção (TELAS §3.2).</summary>
    public const int HorasSemRespostaDoOrcamento = 24;

    /// <summary>Janela do funil do Radar no Início: a semana do Comercial.</summary>
    public const int DiasDoFunilNoInicio = 7;

    /// <summary>Nota de satisfação que pede retorno (TELAS §3.2: "avaliações ≤ 6").</summary>
    public const short NotaQuePedeRetorno = 6;

    private readonly AppDbContext _db;
    private readonly RadarParaRelatorios _radar;
    private readonly IReportsService _relatorios;
    private readonly ILogger<DashboardService> _log;
    private readonly TimeProvider _relogio;

    public DashboardService(AppDbContext db, RadarParaRelatorios radar, IReportsService relatorios,
        ILogger<DashboardService> log, TimeProvider? relogio = null)
    {
        _db = db;
        _radar = radar;
        _relatorios = relatorios;
        _log = log;
        _relogio = relogio ?? TimeProvider.System;
    }

    public async Task<InicioDoDia> MontarAsync(Guid tenantId, PerfilDoInicio perfil, CancellationToken ct)
    {
        var agora = _relogio.GetUtcNow().UtcDateTime;
        var fusoId = await _db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId).Select(t => t.Timezone).FirstOrDefaultAsync(ct);
        var fuso = FusoHorario.Obter(fusoId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(agora, fuso);
        var hoje = DateOnly.FromDateTime(local);

        var settings = await _db.TenantSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct) ?? new TenantSettings { TenantId = tenantId };

        var avisos = new List<AvisoDeBloco>();
        var dinheiroVisivel = perfil.VeDinheiro && settings.FinanceEnabled;

        var kpis = perfil.VeOs
            ? await BlocoAsync("kpis", avisos, () => KpisAsync(tenantId, perfil, settings, agora, hoje, fuso, dinheiroVisivel, ct))
            : null;

        IReadOnlyList<ItemDeAtencao> atencao = await BlocoAsync("atencao", avisos,
            () => AtencaoAsync(tenantId, perfil, settings, agora, hoje, fuso, dinheiroVisivel, ct)) ?? [];

        var agenda = perfil.VeAgenda
            ? await BlocoAsync("agendaHoje", avisos, () => AgendaDeHojeAsync(tenantId, perfil, hoje, ct))
            : null;

        var radar = await RadarAsync(tenantId, perfil, settings, hoje, fuso, avisos, ct);

        var integracoes = perfil.VeIntegracoes
            ? await BlocoAsync("integracoes", avisos, () => IntegracoesComErroAsync(tenantId, ct))
            : null;

        var firstRun = perfil.VeConfiguracoes
            ? await BlocoAsync("firstRun", avisos, () => BoasVindasAsync(tenantId, perfil, ct))
            : null;

        // Checklist completo desaparece sozinho — não se mostra uma lista de tarefas já feitas.
        if (firstRun is { } checklist && checklist.Feitos == checklist.Total) firstRun = null;

        var meuDia = perfil.SoAsProprias && perfil.UsuarioId is not null
            ? await BlocoAsync("meuDia", avisos, () => MeuDiaAsync(tenantId, perfil.UsuarioId!.Value, agora, ct))
            : null;

        var mostraFunil = settings.RadarEnabled && perfil.VeRadar && (perfil.Papel == UserRole.Sales || perfil.VeGerencial);
        var funil = mostraFunil
            ? await BlocoAsync("funilRadar", avisos, () => FunilDaSemanaAsync(tenantId, hoje, fuso, ct))
            : null;

        var emContato = perfil.Papel == UserRole.Sales && perfil.VeOs
            ? await BlocoAsync("osEmContato", avisos, () => EmContatoAsync(tenantId, perfil, ct))
            : null;

        return new InicioDoDia(
            perfil.Papel,
            Saudacao(local),
            hoje,
            kpis,
            atencao,
            agenda?.Itens,
            agenda?.Total ?? 0,
            radar,
            integracoes,
            firstRun,
            meuDia,
            funil,
            emContato,
            avisos);
    }

    /// <summary>"Bom dia" às 7h, "Boa tarde" depois do almoço, "Boa noite" quando a oficina fechou.</summary>
    public static string Saudacao(DateTime local) => local.Hour switch
    {
        >= 5 and < 12 => "Bom dia",
        >= 12 and < 18 => "Boa tarde",
        _ => "Boa noite",
    };

    /// <summary>
    /// Calcula um bloco e, se ele falhar, registra o aviso em vez de deixar a exceção subir. É o que
    /// garante a promessa de TELAS §3.2 ("erro por bloco, não derruba a página").
    /// </summary>
    private async Task<T?> BlocoAsync<T>(string nome, List<AvisoDeBloco> avisos, Func<Task<T>> calcular) where T : class
    {
        try
        {
            return await calcular();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Início: bloco {Bloco} não pôde ser calculado.", nome);
            avisos.Add(new AvisoDeBloco(nome, "Não deu para calcular agora. Tente atualizar em instantes."));
            return null;
        }
    }

    // ───────────────────────── KPIs ─────────────────────────

    private async Task<KpisDoInicio> KpisAsync(Guid tenantId, PerfilDoInicio perfil, TenantSettings settings,
        DateTime agora, DateOnly hoje, TimeZoneInfo fuso, bool dinheiroVisivel, CancellationToken ct)
    {
        var abertas = Abertas(tenantId, perfil);

        var porStatus = await abertas
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Qtd = g.Count() })
            .ToListAsync(ct);

        var mapa = porStatus.ToDictionary(x => x.Status, x => x.Qtd);
        var noPatio = ServiceOrderStateMachine.NoPatio.Sum(s => mapa.TryGetValue(s, out var q) ? q : 0);

        var aguardandoCliente = await abertas.CountAsync(o => o.CustomerWaiting, ct);

        // Atrasada = passou do prazo e ainda não ficou pronta (ServiceOrder.EstaAtrasada, em SQL).
        var atrasadas = await abertas.CountAsync(o => o.PromisedAt != null && o.ReadyAt == null && o.PromisedAt < agora, ct);

        decimal? faturamento = null;
        decimal? aReceber = null;
        decimal? aPagarHoje = null;
        decimal? aPagarVencido = null;
        if (dinheiroVisivel)
        {
            var inicioDoDia = FusoHorario.ParaUtc(hoje.ToDateTime(TimeOnly.MinValue), fuso.Id);
            var fimDoDia = FusoHorario.ParaUtc(hoje.AddDays(1).ToDateTime(TimeOnly.MinValue), fuso.Id);

            faturamento = await _db.Payments.AsNoTracking()
                .Where(p => p.TenantId == tenantId && p.Status == PaymentRecordStatus.Paid
                            && p.Kind != PaymentKind.Refund
                            && p.PaidAt >= inicioDoDia && p.PaidAt < fimDoDia)
                .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

            aReceber = await _db.Receivables.AsNoTracking()
                .Where(r => r.TenantId == tenantId
                            && (r.Status == ReceivableStatus.Pending || r.Status == ReceivableStatus.Overdue))
                .SumAsync(r => (decimal?)(r.Amount - r.PaidAmount), ct) ?? 0m;

            // O outro lado do caixa (FIN-05). Duas consultas e não uma com GroupBy: o painel do
            // Início é a tela mais aberta do sistema, e `SumAsync` com índice é mais barato que
            // trazer as linhas para somar em memória.
            aPagarHoje = await _db.Payables.AsNoTracking()
                .Where(c => c.TenantId == tenantId
                            && (c.Status == PayableStatus.Pending || c.Status == PayableStatus.Overdue)
                            && c.DueDate == hoje)
                .SumAsync(c => (decimal?)(c.Amount - c.PaidAmount), ct) ?? 0m;

            aPagarVencido = await _db.Payables.AsNoTracking()
                .Where(c => c.TenantId == tenantId
                            && (c.Status == PayableStatus.Pending || c.Status == PayableStatus.Overdue)
                            && c.DueDate < hoje)
                .SumAsync(c => (decimal?)(c.Amount - c.PaidAmount), ct) ?? 0m;
        }

        return new KpisDoInicio(
            perfil.SoAsProprias ? "proprio" : "oficina",
            mapa,
            noPatio,
            aguardandoCliente,
            mapa.TryGetValue(ServiceOrderStatus.Ready, out var prontos) ? prontos : 0,
            atrasadas,
            mapa.TryGetValue(ServiceOrderStatus.WaitingParts, out var pecas) ? pecas : 0,
            faturamento,
            aReceber,
            aPagarHoje,
            aPagarVencido);
    }

    /// <summary>
    /// OS abertas do tenant, já recortadas pelo papel. O mecânico e o auxiliar veem só as suas
    /// (<c>os.ver</c> em modo <c>p</c>) — e isto é feito NA CONSULTA, não na montagem da tela.
    /// </summary>
    private IQueryable<ServiceOrder> Abertas(Guid tenantId, PerfilDoInicio perfil)
    {
        var q = _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId
                        && o.Status != ServiceOrderStatus.Delivered
                        && o.Status != ServiceOrderStatus.Cancelled);

        if (perfil.SoAsProprias && perfil.UsuarioId is { } meu)
            q = q.Where(o => o.LeadMechanicId == meu);

        return q;
    }

    // ───────────────────────── Precisa de atenção ─────────────────────────

    private async Task<List<ItemDeAtencao>> AtencaoAsync(Guid tenantId, PerfilDoInicio perfil, TenantSettings settings,
        DateTime agora, DateOnly hoje, TimeZoneInfo fuso, bool dinheiroVisivel, CancellationToken ct)
    {
        var itens = new List<ItemDeAtencao>();
        if (!perfil.VeOs) return itens;

        var abertas = Abertas(tenantId, perfil);
        var fimDeHoje = FusoHorario.ParaUtc(hoje.AddDays(1).ToDateTime(TimeOnly.MinValue), fuso.Id);

        // Vencidas e "vence hoje" são DUAS linhas de propósito: a primeira é vermelha e já custou
        // confiança do cliente; a segunda é amarela e ainda dá para salvar.
        var vencidas = await abertas.CountAsync(o => o.PromisedAt != null && o.ReadyAt == null && o.PromisedAt < agora, ct);
        if (vencidas > 0)
            itens.Add(new ItemDeAtencao("overdue", Plural(vencidas, "OS com prazo vencido", "OS com prazo vencido"),
                vencidas, "/os?prazo=vencidas", NotificationSeverity.Critical));

        var vencemHoje = await abertas.CountAsync(
            o => o.PromisedAt != null && o.ReadyAt == null && o.PromisedAt >= agora && o.PromisedAt < fimDeHoje, ct);
        if (vencemHoje > 0)
            itens.Add(new ItemDeAtencao("due_today", Plural(vencemHoje, "entrega prometida para hoje", "entregas prometidas para hoje"),
                vencemHoje, "/os?prazo=hoje", NotificationSeverity.Warning));

        if (perfil.VePedidosDePeca)
        {
            var osDoRecorte = perfil.SoAsProprias ? abertas.Select(o => o.Id) : null;
            var pedidos = _db.PartRequests.AsNoTracking()
                .Where(p => p.TenantId == tenantId
                            && (p.Status == PartRequestStatus.Requested || p.Status == PartRequestStatus.Picked));
            if (osDoRecorte is not null) pedidos = pedidos.Where(p => osDoRecorte.Contains(p.ServiceOrderId));

            var abertos = await pedidos.CountAsync(ct);
            if (abertos > 0)
            {
                var travando = await pedidos.CountAsync(p => p.Urgency == PartRequestUrgency.Blocking, ct);
                itens.Add(new ItemDeAtencao("part_requests_open",
                    travando > 0
                        ? $"{Plural(abertos, "pedido de peça aberto", "pedidos de peça abertos")} ({travando} travando serviço)"
                        : Plural(abertos, "pedido de peça aberto", "pedidos de peça abertos"),
                    abertos, "/patio/pedidos",
                    travando > 0 ? NotificationSeverity.Critical : NotificationSeverity.Warning));
            }
        }

        // Daqui para baixo é visão de oficina: o mecânico não responde por orçamento sem resposta,
        // fila de mensagens, inadimplência nem avaliação.
        if (!perfil.SoAsProprias)
        {
            var limite = agora.AddHours(-HorasSemRespostaDoOrcamento);
            var semResposta = await _db.Quotes.AsNoTracking()
                .CountAsync(q => q.TenantId == tenantId && q.Status == QuoteStatus.Sent
                                 && q.SentAt != null && q.SentAt < limite, ct);
            if (semResposta > 0)
                itens.Add(new ItemDeAtencao("quotes_waiting",
                    Plural(semResposta, "orçamento sem resposta há mais de 24 h", "orçamentos sem resposta há mais de 24 h"),
                    semResposta, "/os?status=QuoteSent", NotificationSeverity.Warning));

            var corteDoPronto = agora.AddHours(-settings.ReadyNotCollectedWhatsAppHours);
            var naoRetirados = await abertas.CountAsync(
                o => o.Status == ServiceOrderStatus.Ready && o.ReadyAt != null && o.ReadyAt < corteDoPronto, ct);
            if (naoRetirados > 0)
                itens.Add(new ItemDeAtencao("ready_not_collected",
                    Plural(naoRetirados, "carro pronto e não retirado", "carros prontos e não retirados"),
                    naoRetirados, "/os?status=Ready", NotificationSeverity.Warning));

            var corteDoParado = agora.AddHours(-settings.StaleOsHours);
            var paradas = await abertas.CountAsync(o => o.LastStatusChangeAt < corteDoParado, ct);
            if (paradas > 0)
                itens.Add(new ItemDeAtencao("stale_os",
                    Plural(paradas, $"OS sem movimento há mais de {settings.StaleOsHours} h",
                        $"OS sem movimento há mais de {settings.StaleOsHours} h"),
                    paradas, "/os?filtro=paradas", NotificationSeverity.Warning));

            if (perfil.VeFilaDeMensagens)
            {
                var falhas = await _db.OutboxMessages.AsNoTracking()
                    .CountAsync(m => m.TenantId == tenantId && m.Status == OutboxStatus.Failed, ct);
                if (falhas > 0)
                    itens.Add(new ItemDeAtencao("messages_failed",
                        Plural(falhas, "mensagem não enviada", "mensagens não enviadas"),
                        falhas, "/mensagens?aba=fila&status=Failed", NotificationSeverity.Critical));
            }

            if (perfil.VePesquisa && settings.SurveyEnabled)
            {
                var notasBaixas = await _db.SatisfactionSurveys.AsNoTracking()
                    .CountAsync(s => s.TenantId == tenantId && s.AnsweredAt != null
                                     && s.Score != null && s.Score <= NotaQuePedeRetorno
                                     && s.FollowUpDoneById == null && s.FollowUpNotes == null, ct);
                if (notasBaixas > 0)
                    itens.Add(new ItemDeAtencao("low_scores",
                        Plural(notasBaixas, "avaliação baixa sem retorno", "avaliações baixas sem retorno"),
                        notasBaixas, "/pesquisas?filtro=retorno", NotificationSeverity.Critical));
            }

            if (dinheiroVisivel)
            {
                var vencidasEmAberto = await _db.Receivables.AsNoTracking()
                    .CountAsync(r => r.TenantId == tenantId
                                     && (r.Status == ReceivableStatus.Pending || r.Status == ReceivableStatus.Overdue)
                                     && r.DueDate < hoje, ct);
                if (vencidasEmAberto > 0)
                    itens.Add(new ItemDeAtencao("receivables_overdue",
                        Plural(vencidasEmAberto, "parcela vencida", "parcelas vencidas"),
                        vencidasEmAberto, "/financeiro/receber?status=Overdue", NotificationSeverity.Critical));
            }

            if (perfil.VePedidosDePeca && settings.StockEnabled)
            {
                var abaixoDoMinimo = await _db.Parts.AsNoTracking()
                    .CountAsync(p => p.TenantId == tenantId && p.IsActive
                                     && p.MinStockQuantity != null
                                     && p.StockQuantity - p.ReservedQuantity < p.MinStockQuantity, ct);
                if (abaixoDoMinimo > 0)
                    itens.Add(new ItemDeAtencao("below_minimum",
                        Plural(abaixoDoMinimo, "peça abaixo do mínimo", "peças abaixo do mínimo"),
                        abaixoDoMinimo, "/estoque?abaixoDoMinimo=true", NotificationSeverity.Warning));
            }
        }

        // Crítico primeiro, e dentro da severidade o que tem mais itens: é a ordem em que se age.
        return itens
            .OrderBy(i => i.Severidade == NotificationSeverity.Critical ? 0 : i.Severidade == NotificationSeverity.Warning ? 1 : 2)
            .ThenByDescending(i => i.Quantidade)
            .ToList();
    }

    private static string Plural(int quantidade, string singular, string plural) =>
        quantidade == 1 ? $"1 {singular}" : $"{quantidade} {plural}";

    // ───────────────────────── Agenda de hoje ─────────────────────────

    private sealed record AgendaDoDia(IReadOnlyList<AgendaDeHojeItem> Itens, int Total);

    private async Task<AgendaDoDia> AgendaDeHojeAsync(Guid tenantId, PerfilDoInicio perfil, DateOnly hoje, CancellationToken ct)
    {
        var q = _db.Appointments.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.Date == hoje
                        && a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.NoShow);

        // `agenda.ver` em modo `p`: o mecânico vê a AGENDA DELE, não a da oficina.
        if (perfil.SoAsProprias && perfil.UsuarioId is { } meu)
            q = q.Where(a => a.MechanicId == meu);

        var total = await q.CountAsync(ct);

        var brutos = await q.OrderBy(a => a.StartTime)
            .Take(MaximoDaAgenda)
            .Select(a => new
            {
                a.Id,
                a.StartTime,
                a.CustomerId,
                a.VehicleId,
                a.ContactName,
                a.Reason,
                a.Status,
                a.ServiceOrderId,
            })
            .ToListAsync(ct);

        var clienteIds = brutos.Where(a => a.CustomerId != null).Select(a => a.CustomerId!.Value).Distinct().ToList();
        var veiculoIds = brutos.Where(a => a.VehicleId != null).Select(a => a.VehicleId!.Value).Distinct().ToList();

        var clientes = await NomesDeClienteAsync(tenantId, clienteIds, ct);
        var veiculos = await VeiculosAsync(tenantId, veiculoIds, ct);

        var itens = brutos.Select(a =>
        {
            var cliente = a.CustomerId is { } cid && clientes.TryGetValue(cid, out var nome) ? nome : a.ContactName ?? "Sem cliente";
            var veiculo = a.VehicleId is { } vid && veiculos.TryGetValue(vid, out var v) ? v : null;
            return new AgendaDeHojeItem(a.Id, a.StartTime.ToString("HH\\:mm"), cliente, veiculo?.Descricao,
                veiculo?.Placa, a.Reason, a.Status, a.ServiceOrderId);
        }).ToList();

        return new AgendaDoDia(itens, total);
    }

    /// <summary>Veículo reduzido ao que o Início mostra: "Civic 2008" e a placa.</summary>
    private sealed record VeiculoDoCartao(string Descricao, string? Placa);

    private async Task<Dictionary<Guid, string>> NomesDeClienteAsync(Guid tenantId, List<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return new Dictionary<Guid, string>();
        return await _db.Customers.AsNoTracking()
            .Where(c => c.TenantId == tenantId && ids.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
    }

    private async Task<Dictionary<Guid, VeiculoDoCartao>> VeiculosAsync(Guid tenantId, List<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return new Dictionary<Guid, VeiculoDoCartao>();
        var brutos = await _db.Vehicles.AsNoTracking()
            .Where(v => v.TenantId == tenantId && ids.Contains(v.Id))
            .Select(v => new { v.Id, v.ModelFamily, v.ModelYear, v.Plate })
            .ToListAsync(ct);

        return brutos.ToDictionary(
            v => v.Id,
            v => new VeiculoDoCartao(v.ModelYear is { } ano ? $"{v.ModelFamily} {ano}" : v.ModelFamily, v.Plate));
    }

    // ───────────────────────── Radar ─────────────────────────

    private async Task<RadarNoInicio?> RadarAsync(Guid tenantId, PerfilDoInicio perfil, TenantSettings settings,
        DateOnly hoje, TimeZoneInfo fuso, List<AvisoDeBloco> avisos, CancellationToken ct)
    {
        // Sem permissão ou com o módulo desligado o cartão não existe — e isso não é "indisponível",
        // é "não é desta oficina/deste papel". Nada a explicar na tela.
        if (!perfil.VeRadar || !settings.RadarEnabled) return null;

        var inicio = FusoHorario.ParaUtc(hoje.ToDateTime(TimeOnly.MinValue), fuso.Id);
        var fim = FusoHorario.ParaUtc(hoje.AddDays(1).ToDateTime(TimeOnly.MinValue), fuso.Id);

        var teaser = await BlocoAsync("radar", avisos, () => _radar.TeaserAsync(tenantId, inicio, fim, ct));
        if (teaser is null || !teaser.Disponivel)
        {
            // Módulo ligado na oficina, mas sem dado para ler: o cartão aparece convidando, em vez
            // de mostrar "0 sugestões" (que soaria como "o Radar rodou e não achou nada").
            return new RadarNoInicio(false,
                "O Radar ainda não preparou sugestões nesta oficina. Abra o Radar para começar.", 0, 0, 0);
        }

        return new RadarNoInicio(true, null, teaser.NovasHoje, teaser.MatchesHoje, teaser.NaFila);
    }

    private Task<FunilDoRadar> FunilDaSemanaAsync(Guid tenantId, DateOnly hoje, TimeZoneInfo fuso, CancellationToken ct)
    {
        var periodo = new PeriodoDeRelatorio(hoje.AddDays(-(DiasDoFunilNoInicio - 1)), hoje,
            AgrupamentoDeRelatorio.Dia, fuso);
        return _relatorios.FunilDoRadarAsync(tenantId, periodo, ct);
    }

    // ───────────────────────── Integrações e boas-vindas ─────────────────────────

    private async Task<List<IntegracaoComErro>> IntegracoesComErroAsync(Guid tenantId, CancellationToken ct)
    {
        var comErro = await _db.IntegrationSettings.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.Enabled && i.Status == IntegrationStatus.Error)
            .Select(i => new { i.Provider, i.StatusDetail, i.OfflineSince, i.LastCheckedAt })
            .ToListAsync(ct);

        return comErro
            .Select(i => new IntegracaoComErro(i.Provider, NomeDoProvedor(i.Provider), i.StatusDetail,
                i.OfflineSince ?? i.LastCheckedAt))
            .ToList();
    }

    /// <summary>
    /// Nome do provedor em português. Fica aqui (e não em <c>Rotulos</c>) porque este serviço vive
    /// na Infrastructure, que não referencia a API — mesma razão do <c>DailyAgendaJob</c>.
    /// </summary>
    public static string NomeDoProvedor(string provider) => provider switch
    {
        "uazapi" => "WhatsApp (uazapi)",
        "kyllm" => "IA (KyLLM)",
        "placa" => "Consulta de placa",
        "fipe" => "Tabela FIPE",
        "imagens" => "Imagens de veículo",
        "pix" => "PIX",
        "storage" => "Armazenamento de arquivos",
        "email" => "E-mail",
        "webhooks" => "Webhooks",
        _ => provider,
    };

    private async Task<BoasVindas> BoasVindasAsync(Guid tenantId, PerfilDoInicio perfil, CancellationToken ct)
    {
        var tenant = await _db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new { t.Document, t.Phone, t.City, t.LogoUrl })
            .FirstOrDefaultAsync(ct);

        var settingsTocadas = await _db.TenantSettings.AsNoTracking()
            .AnyAsync(s => s.TenantId == tenantId && s.UpdatedAt != null, ct);

        var catalogoConferido = await _db.ServiceCatalogItems.AsNoTracking()
            .AnyAsync(s => s.TenantId == tenantId && s.UpdatedAt != null, ct);

        var whatsapp = await _db.IntegrationSettings.AsNoTracking()
            .AnyAsync(i => i.TenantId == tenantId && i.Provider == "uazapi"
                           && i.Enabled && i.Status == IntegrationStatus.Ok, ct);

        var equipe = await _db.AppUsers.AsNoTracking()
            .CountAsync(u => u.TenantId == tenantId && u.Role != UserRole.Owner, ct);

        var primeiraOs = await _db.ServiceOrders.AsNoTracking().AnyAsync(o => o.TenantId == tenantId, ct);

        var itens = new List<ItemDeBoasVindas>
        {
            new("oficina", "Dados da oficina (CNPJ, telefone, endereço)",
                tenant is not null && !string.IsNullOrWhiteSpace(tenant.Document)
                && !string.IsNullOrWhiteSpace(tenant.Phone) && !string.IsNullOrWhiteSpace(tenant.City),
                "/configuracoes"),
            new("logo", "Logo no orçamento e nas páginas do cliente",
                !string.IsNullOrWhiteSpace(tenant?.LogoUrl), "/configuracoes"),
            new("modulos", "Módulos que esta oficina usa", settingsTocadas, "/configuracoes?aba=modulos"),
            new("catalogo", "Preços do catálogo conferidos", catalogoConferido, "/catalogo"),
            new("whatsapp", "WhatsApp conectado", whatsapp, "/integracoes"),
        };

        if (perfil.VeEquipe)
            itens.Add(new ItemDeBoasVindas("equipe", "Equipe convidada", equipe > 0, "/equipe"));

        itens.Add(new ItemDeBoasVindas("primeira_entrada", "Primeira entrada registrada", primeiraOs, "/os/nova"));

        // Quem DISPENSA o checklist antes de terminar é o front (localStorage por usuário): não
        // existe coluna de "dispensado" e inventar uma aqui seria mexer em TenantSettings, que é da
        // fundação. Quem decide esconder o checklist COMPLETO é o `MontarAsync`.
        return new BoasVindas(itens, itens.Count(i => i.Feito), itens.Count);
    }

    // ───────────────────────── Meu dia (mecânico) e Contato (comercial) ─────────────────────────

    private async Task<List<CardDoMeuDia>> MeuDiaAsync(Guid tenantId, Guid usuarioId, DateTime agora, CancellationToken ct)
    {
        var minhas = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.LeadMechanicId == usuarioId
                        && o.Status != ServiceOrderStatus.Delivered && o.Status != ServiceOrderStatus.Cancelled)
            .Select(o => new
            {
                o.Id,
                o.Number,
                o.Status,
                o.CustomerId,
                o.VehicleId,
                o.CustomerComplaint,
                o.PromisedAt,
                o.ReadyAt,
                o.CustomerWaiting,
            })
            .ToListAsync(ct);

        if (minhas.Count == 0) return [];

        var osIds = minhas.Select(o => o.Id).ToList();
        var clienteIds = minhas.Select(o => o.CustomerId).Distinct().ToList();
        var veiculoIds = minhas.Select(o => o.VehicleId).Distinct().ToList();

        var clientes = await NomesDeClienteAsync(tenantId, clienteIds, ct);
        var veiculos = await VeiculosAsync(tenantId, veiculoIds, ct);

        var pedidos = await _db.PartRequests.AsNoTracking()
            .Where(p => p.TenantId == tenantId && osIds.Contains(p.ServiceOrderId)
                        && (p.Status == PartRequestStatus.Requested || p.Status == PartRequestStatus.Picked))
            .GroupBy(p => p.ServiceOrderId)
            .Select(g => new { OsId = g.Key, Qtd = g.Count() })
            .ToDictionaryAsync(x => x.OsId, x => x.Qtd, ct);

        return minhas
            // Em execução primeiro, depois cliente esperando no balcão, depois por prazo: é a ordem
            // em que o mecânico pega o próximo carro (TELAS §3.3).
            .OrderBy(o => o.Status == ServiceOrderStatus.InProgress ? 0 : 1)
            .ThenBy(o => o.CustomerWaiting ? 0 : 1)
            .ThenBy(o => o.PromisedAt ?? DateTime.MaxValue)
            .Take(MaximoDoMeuDia)
            .Select(o =>
            {
                var veiculo = veiculos.TryGetValue(o.VehicleId, out var v) ? v : null;
                return new CardDoMeuDia(
                    o.Id,
                    o.Number,
                    o.Status,
                    veiculo?.Placa,
                    veiculo?.Descricao,
                    clientes.TryGetValue(o.CustomerId, out var nome) ? nome : "Cliente",
                    o.CustomerComplaint,
                    o.PromisedAt,
                    o.PromisedAt is { } prazo && o.ReadyAt is null && agora > prazo,
                    o.CustomerWaiting,
                    pedidos.TryGetValue(o.Id, out var qtd) ? qtd : 0);
            })
            .ToList();
    }

    private async Task<List<OsEmContato>> EmContatoAsync(Guid tenantId, PerfilDoInicio perfil, CancellationToken ct)
    {
        // As do agente + as da fila do Comercial sem agente: é o trabalho dele, e OS em Contato sem
        // dono é justamente a que ninguém liga.
        var q = _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.Status == ServiceOrderStatus.Contact);

        if (perfil.UsuarioId is { } meu)
            q = q.Where(o => o.AssignedAgentId == meu
                             || (o.AssignedAgentId == null && o.QueueRole == UserRole.Sales));

        var brutas = await q.OrderBy(o => o.CreatedAt)
            .Take(MaximoEmContato)
            .Select(o => new { o.Id, o.Number, o.CustomerId, o.VehicleId, o.CreatedAt, o.Origin })
            .ToListAsync(ct);

        if (brutas.Count == 0) return [];

        var osIds = brutas.Select(o => o.Id).ToList();
        var clienteIds = brutas.Select(o => o.CustomerId).Distinct().ToList();
        var veiculoIds = brutas.Select(o => o.VehicleId).Distinct().ToList();

        var clientes = await NomesDeClienteAsync(tenantId, clienteIds, ct);
        var veiculos = await VeiculosAsync(tenantId, veiculoIds, ct);

        var tentativas = await _db.ContactAttempts.AsNoTracking()
            .Where(t => t.TenantId == tenantId && osIds.Contains(t.ServiceOrderId))
            .GroupBy(t => t.ServiceOrderId)
            .Select(g => new { OsId = g.Key, Qtd = g.Count() })
            .ToDictionaryAsync(x => x.OsId, x => x.Qtd, ct);

        return brutas.Select(o =>
        {
            var veiculo = veiculos.TryGetValue(o.VehicleId, out var v) ? v : null;
            return new OsEmContato(
                o.Id,
                o.Number,
                clientes.TryGetValue(o.CustomerId, out var nome) ? nome : "Cliente",
                veiculo?.Descricao,
                veiculo?.Placa,
                o.CreatedAt,
                tentativas.TryGetValue(o.Id, out var qtd) ? qtd : 0,
                o.Origin);
        }).ToList();
    }
}
