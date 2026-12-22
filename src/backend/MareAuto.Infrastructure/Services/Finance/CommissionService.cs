using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// Comissão por item de mão de obra executado (FIN-04).
///
/// QUEM FICA DE FORA, E POR QUE — é o que a regra realmente diz:
/// <list type="bullet">
///   <item><b>Peça e taxa</b>: a comissão é "% sobre mão de obra" (FIN-04). Comissionar peça
///   premiaria quem vende peça caro, não quem conserta bem.</item>
///   <item><b><c>ThirdParty</c></b>: RN-20 — o serviço foi feito por terceiro. A oficina ganha margem,
///   o mecânico não executou.</item>
///   <item><b><c>Skipped</c></b>: RN-24 — item pulado zera sua participação no total e na comissão.</item>
///   <item><b>Item coberto por garantia</b>: nasce com preço 0 (RN-28), então a base é 0 e a linha não
///   é criada — retrabalho não gera comissão nova.</item>
/// </list>
///
/// O PERCENTUAL sai, nesta ordem: do SERVIÇO no catálogo
/// (<c>ServiceCatalogItem.CommissionPercent</c>, que é como a oficina dá mais em serviço difícil) e,
/// na falta, do MECÂNICO (<c>AppUser.DefaultCommissionPercent</c>). Sem nenhum dos dois não há
/// comissão — e isso é de propósito: um padrão global inventado aqui apareceria como dívida com a
/// equipe que ninguém combinou.
///
/// <para>
/// <b>O NÍVEL DA EQUIPE SOMA</b> (NIVEIS §3.3: "percentual por nível, somando ao percentual do
/// serviço"). Não substitui: o degrau é um acréscimo em PONTOS PERCENTUAIS sobre o que o serviço (ou
/// o mecânico) já paga, e é a única fonte que a oficina configura por PESSOA. Dois cuidados:
/// <list type="bullet">
///   <item>o acréscimo só existe com o módulo financeiro E a comissão ligados — o
///   <see cref="GerarDaEntregaAsync"/> já barra antes de ler nível nenhum;</item>
///   <item>o acréscimo do nível é decisão EXPLÍCITA do dono (nenhum degrau padrão concede comissão —
///   está escrito assim em <c>NiveisEquipeSeedDefaults</c>), então ele vale mesmo quando serviço e
///   mecânico pagam 0. O que a regra proíbe é padrão INVENTADO pelo código, e esse não é o caso.</item>
/// </list>
/// </para>
///
/// O PERÍODO é o mês da ENTREGA, não o da execução: é quando a oficina recebeu, e é o fechamento que
/// a equipe confere.
/// </summary>
public sealed class CommissionService : ICommissionService
{
    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IFinanceQuotePort _orcamento;

    /// <summary>
    /// Porta das contas a pagar, OPCIONAL: numa instalação sem o módulo registrado ela é nula e o
    /// fechamento de comissão funciona exatamente como antes.
    /// </summary>
    private readonly IPayableAutomationPort? _contas;
    private readonly ITeamLevelReader _niveis;

    public CommissionService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IFinanceQuotePort orcamento,
        ITeamLevelReader? niveis = null, IPayableAutomationPort? contas = null)
    {
        _contas = contas;
        _db = db;
        _uow = uow;
        _log = log;
        _orcamento = orcamento;
        // Porta de leitura dos níveis, parâmetro OPCIONAL de propósito: o container injeta a
        // implementação real quando o módulo `niveis` está na árvore e, sem ele, o valor padrão
        // (`null`) vira a porta NEUTRA, que não concede nada. É por isso que o `Add<Modulo>()` que
        // registra este serviço NÃO chama `AddNiveisClienteNeutro()`/`AddNiveisEquipeNeutro()`: o
        // `Add` do módulo de níveis roda DEPOIS no Program.cs, e um `TryAdd` da neutra aqui entraria
        // primeiro e venceria (no lado cliente a porta real também entra com `TryAdd`), desligando o
        // efeito sem erro nenhum — o pior tipo de falha.
        _niveis = niveis ?? new TeamLevelReaderNeutro();
    }

    // ───────────────────────── geração (T26) ─────────────────────────

    public async Task<IReadOnlyList<Commission>> GerarDaEntregaAsync(Guid tenantId, Guid osId, Guid? atorId,
        string? atorNome, CancellationToken ct)
    {
        var settings = await SettingsAsync(tenantId, ct);
        // CommissionEnabled EXIGE FinanceEnabled (DOMINIO §2.2): as duas flags, não só uma.
        if (!settings.FinanceEnabled || !settings.CommissionEnabled) return [];

        var os = await _db.ServiceOrders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null || os.Status != ServiceOrderStatus.Delivered || os.DeliveredAt is null) return [];

        var lidos = await _orcamento.ItensComissionaveisAsync(tenantId, osId, ct);
        if (lidos.Count == 0) return [];

        // FILTRO DE TIPO AQUI, E NÃO SÓ NO SQL DA PORTA.
        //
        // O `WHERE i.type = 'Labor'` de `FinanceQuotePort` já devolve apenas mão de obra, então esta
        // linha parece redundante — e não é. "Peça e taxa não geram comissão" (FIN-04) e "terceiro
        // não gera comissão" (RN-20) são regras de NEGÓCIO, e `IFinanceQuotePort` é uma interface
        // pública que o `FinanceiroModule` declara trocável. Uma implementação alternativa (tipada
        // sobre o EF, um fake de teste, uma porta que leia a quote inteira) devolveria todos os itens
        // e o serviço mandaria peça e serviço de terceiro para a folha de pagamento da equipe, sem
        // nada acusando. O erro cai do lado caro: dinheiro a mais pago a quem não executou.
        var itens = lidos.Where(EhComissionavel).ToList();
        if (itens.Count == 0) return [];

        // Itens que já têm comissão: a chave de idempotência é o QuoteItemId (índice único).
        var itemIds = itens.Select(i => i.QuoteItemId).ToList();
        var jaFeitos = await _db.Commissions.AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.QuoteItemId != null && itemIds.Contains(c.QuoteItemId!.Value))
            .Select(c => c.QuoteItemId!.Value)
            .ToListAsync(ct);

        var pendentes = itens.Where(i => !jaFeitos.Contains(i.QuoteItemId) && i.Total > 0m).ToList();
        if (pendentes.Count == 0) return [];

        var (percentuais, acrescimos) = await PercentuaisAsync(tenantId, pendentes, os.LeadMechanicId, ct);
        var periodo = Commission.PeriodoDe(os.DeliveredAt.Value);
        var novas = new List<Commission>();

        foreach (var item in pendentes)
        {
            // Sem executor no item vale o mecânico responsável da OS; sem nenhum dos dois não há a
            // quem pagar e a linha não nasce (uma comissão sem dono é dívida sem credor).
            var usuarioId = item.ExecutadoPorId ?? os.LeadMechanicId;
            if (usuarioId is null) continue;

            if (!percentuais.TryGetValue((usuarioId.Value, item.CatalogoId), out var percent) || percent <= 0m) continue;

            var comissao = new Commission
            {
                TenantId = tenantId,
                UserId = usuarioId.Value,
                ServiceOrderId = os.Id,
                QuoteItemId = item.QuoteItemId,
                Description = PaymentService.Corta(item.Descricao, 200) ?? "Mão de obra",
                BaseAmount = Math.Round(item.Total, 2, MidpointRounding.AwayFromZero),
                Percent = percent,
                Period = periodo,
                Status = CommissionStatus.Pending,
                DeliveredAt = os.DeliveredAt,
            };
            comissao.RecalcularValor();
            if (comissao.Amount <= 0m) continue;

            novas.Add(comissao);
        }

        if (novas.Count == 0) return [];

        _db.Commissions.AddRange(novas);

        _log.Log(tenantId, atorId, atorNome ?? "Sistema", FinanceiroEventKeys.EntidadePagamento, os.Id,
            "comissao.gerada", new
            {
                osId = os.Id,
                osNumero = os.Number,
                periodo,
                linhas = novas.Count,
                total = Math.Round(novas.Sum(c => c.Amount), 2, MidpointRounding.AwayFromZero),
                // Acréscimo de nível por pessoa, para a auditoria poder reconstruir o percentual de
                // cada linha depois (o nível muda; a linha guarda o percentual do dia).
                acrescimoDeNivel = novas
                    .Select(c => c.UserId).Distinct()
                    .Select(u => new { usuarioId = u, pontos = AcrescimoDoNivel(acrescimos, u) })
                    .Where(x => x.pontos > 0m)
                    .ToList(),
            });

        // Sem evento: comissão não notifica ninguém (NOTIFICACOES §3 não tem chave para ela). O
        // mecânico vê no fechamento mensal, que é quando a conversa acontece.
        return novas;
    }

    /// <summary>
    /// Item que gera comissão: só <c>Labor</c> (FIN-04). <c>Part</c> e <c>Fee</c> ficam fora porque a
    /// comissão é sobre mão de obra; <c>ThirdParty</c> fica fora por RN-20 (o serviço não foi feito
    /// pela equipe); <c>Discount</c> entra negativo no total e nunca é base de nada.
    ///
    /// A comparação ignora caixa de propósito: o <c>Tipo</c> chega como TEXTO da porta (é o
    /// <c>quote_items.type</c> cru, de outro módulo), e um <c>"labor"</c> minúsculo de uma
    /// implementação futura não pode virar comissão perdida em silêncio.
    /// </summary>
    public static bool EhComissionavel(ItemComissionavel item) =>
        string.Equals(item.Tipo, FinanceQuotePort.TipoComissionavel, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Resolve o % de cada par (mecânico, serviço do catálogo) em DUAS consultas, não uma por item:
    /// uma OS de revisão tem dez linhas de mão de obra e isto rodava a cada entrega.
    /// </summary>
    private async Task<(Dictionary<(Guid Usuario, Guid? Catalogo), decimal> Percentuais,
        IReadOnlyDictionary<Guid, EfeitosDoNivel> Niveis)> PercentuaisAsync(
        Guid tenantId, List<ItemComissionavel> itens, Guid? mecanicoDaOs, CancellationToken ct)
    {
        var usuarioIds = itens.Select(i => i.ExecutadoPorId ?? mecanicoDaOs)
            .Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();

        var doUsuario = usuarioIds.Count == 0
            ? []
            : await _db.AppUsers.AsNoTracking()
                .Where(u => u.TenantId == tenantId && usuarioIds.Contains(u.Id))
                .Select(u => new { u.Id, u.DefaultCommissionPercent })
                .ToDictionaryAsync(u => u.Id, u => u.DefaultCommissionPercent, ct);

        var catalogoIds = itens.Select(i => i.CatalogoId).Where(id => id is not null)
            .Select(id => id!.Value).Distinct().ToList();

        var doCatalogo = catalogoIds.Count == 0
            ? []
            : await _db.ServiceCatalogItems.AsNoTracking()
                .Where(s => s.TenantId == tenantId && catalogoIds.Contains(s.Id))
                .Select(s => new { s.Id, s.CommissionPercent })
                .ToDictionaryAsync(s => s.Id, s => s.CommissionPercent, ct);

        // Acréscimo do nível, na SOBRECARGA DE LISTA: uma OS de revisão tem dez linhas de mão de obra
        // e nem sempre do mesmo executor. Uma leitura por item seria o N+1 que a porta existe para
        // evitar.
        var doNivel = await _niveis.EfeitosAsync(tenantId, usuarioIds, ct);

        var mapa = new Dictionary<(Guid, Guid?), decimal>();
        foreach (var item in itens)
        {
            var usuarioId = item.ExecutadoPorId ?? mecanicoDaOs;
            if (usuarioId is null) continue;

            var chave = (usuarioId.Value, item.CatalogoId);
            if (mapa.ContainsKey(chave)) continue;

            // Catálogo sobrescreve o padrão do usuário (FIN-04).
            decimal? percent = null;
            if (item.CatalogoId is { } catalogoId && doCatalogo.TryGetValue(catalogoId, out var doServico))
                percent = doServico;
            if (percent is null or <= 0m && doUsuario.TryGetValue(usuarioId.Value, out var doMecanico))
                percent = doMecanico;

            var doServicoOuMecanico = percent is > 0m ? percent.Value : 0m;

            // SOMA, nunca substitui (NIVEIS §3.3). Teto de 100 %: percentual acima disso não é
            // comissão, é erro de configuração, e não pode virar dívida.
            var acrescimo = AcrescimoDoNivel(doNivel, usuarioId.Value);
            var total = Math.Clamp(doServicoOuMecanico + acrescimo, 0m, 100m);

            mapa[chave] = Math.Round(total, 2, MidpointRounding.AwayFromZero);
        }
        return (mapa, doNivel);
    }

    /// <summary>
    /// Pontos percentuais que o nível da pessoa SOMA. 0 sem nível, sem módulo, com a flag desligada
    /// ou com o degrau sem comissão configurada (que é o padrão semeado).
    /// </summary>
    private static decimal AcrescimoDoNivel(IReadOnlyDictionary<Guid, EfeitosDoNivel> efeitos, Guid usuarioId) =>
        efeitos.TryGetValue(usuarioId, out var e) && e.ComissaoPercentual is { } p && p > 0m ? p : 0m;

    // ───────────────────────── consulta ─────────────────────────

    public async Task<ComissoesDoPeriodo> ConsultarAsync(Guid tenantId, string periodo, Guid? usuarioId, CancellationToken ct)
    {
        var settings = await SettingsAsync(tenantId, ct);
        var periodoOk = Commission.PeriodoValido(periodo) ? periodo : Commission.PeriodoDe(DateTime.UtcNow);

        var consulta = _db.Commissions.AsNoTracking().Where(c => c.TenantId == tenantId && c.Period == periodoOk);
        if (usuarioId is { } id) consulta = consulta.Where(c => c.UserId == id);

        var linhas = await consulta
            .OrderByDescending(c => c.DeliveredAt).ThenBy(c => c.Description)
            .ToListAsync(ct);

        var nomes = await NomesAsync(tenantId, linhas.Select(c => c.UserId).Distinct().ToList(), ct);
        var numeros = await NumerosDeOsAsync(tenantId, linhas.Select(c => c.ServiceOrderId).Distinct().ToList(), ct);

        var detalhe = linhas.Select(c => new LinhaDeComissao(
            c,
            nomes.TryGetValue(c.UserId, out var achado) ? achado.Nome : "Mecânico",
            numeros.TryGetValue(c.ServiceOrderId, out var numero) ? numero : 0)).ToList();

        // Nível e acréscimo ATUAIS de cada mecânico do período, nas sobrecargas de LISTA (duas
        // consultas para a tela toda). É o que explica, no fechamento, por que o percentual de uma
        // linha é maior que o do serviço no catálogo — sem isso o número não tem defesa na conversa
        // com a equipe. Fica claro na tela que é o nível de HOJE: a linha guarda o percentual do dia
        // da entrega, que é o que vale para pagar.
        var usuariosDoPeriodo = linhas.Select(c => c.UserId).Distinct().ToList();
        var efeitos = await _niveis.EfeitosAsync(tenantId, usuariosDoPeriodo, ct);
        var niveis = await _niveis.NiveisAsync(tenantId, usuariosDoPeriodo, ct);

        var porMecanico = linhas
            .GroupBy(c => c.UserId)
            .Select(g => new ComissaoPorMecanico(
                g.Key,
                nomes.TryGetValue(g.Key, out var quem) ? quem.Nome : "Mecânico",
                nomes.TryGetValue(g.Key, out var papel) ? papel.Papel : UserRole.Mechanic,
                g.Count(),
                Soma(g.Select(c => c.BaseAmount)),
                Soma(g.Select(c => c.Amount)),
                Soma(g.Where(c => c.Status == CommissionStatus.Pending).Select(c => c.Amount)),
                Soma(g.Where(c => c.Status == CommissionStatus.Approved).Select(c => c.Amount)),
                Soma(g.Where(c => c.Status == CommissionStatus.Paid).Select(c => c.Amount)),
                niveis.TryGetValue(g.Key, out var nivel) ? nivel.Nome : null,
                AcrescimoDoNivel(efeitos, g.Key) is var acrescimo && acrescimo > 0m ? acrescimo : null))
            .OrderByDescending(m => m.Total)
            .ToList();

        return new ComissoesDoPeriodo(
            periodoOk,
            FinanceTextos.Periodo(periodoOk),
            detalhe,
            porMecanico,
            Soma(linhas.Select(c => c.Amount)),
            Soma(linhas.Where(c => c.Status == CommissionStatus.Pending).Select(c => c.Amount)),
            Soma(linhas.Where(c => c.Status == CommissionStatus.Approved).Select(c => c.Amount)),
            Soma(linhas.Where(c => c.Status == CommissionStatus.Paid).Select(c => c.Amount)),
            settings.FinanceEnabled && settings.CommissionEnabled);
    }

    // ───────────────────────── fechamento ─────────────────────────

    public async Task<(int Afetadas, FinanceErro? Erro)> FecharAsync(Guid tenantId, string periodo, Guid? usuarioId,
        CommissionStatus status, Guid? atorId, string? atorNome, CancellationToken ct)
    {
        if (!Commission.PeriodoValido(periodo))
            return (0, new FinanceErro(CodigosDoFinanceiro.Validacao, "Informe o período no formato AAAA-MM (ex.: 2026-12)."));

        if (status is not (CommissionStatus.Approved or CommissionStatus.Paid))
            return (0, new FinanceErro(CodigosDoFinanceiro.Validacao,
                "O fechamento só aceita Approved (conferido) ou Paid (pago)."));

        // Só avança: aprovar mexe no que está Pending; pagar mexe no que está Approved. Assim não se
        // "paga" uma comissão que ninguém conferiu, nem se volta uma paga para pendente.
        var anterior = status == CommissionStatus.Approved ? CommissionStatus.Pending : CommissionStatus.Approved;

        var consulta = _db.Commissions.Where(c => c.TenantId == tenantId && c.Period == periodo && c.Status == anterior);
        if (usuarioId is { } id) consulta = consulta.Where(c => c.UserId == id);

        var linhas = await consulta.ToListAsync(ct);
        if (linhas.Count == 0)
            return (0, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida,
                status == CommissionStatus.Approved
                    ? "Nenhuma comissão pendente neste período."
                    : "Nenhuma comissão aprovada neste período. Confira as comissões antes de marcar como pagas."));

        var agora = DateTime.UtcNow;
        foreach (var linha in linhas)
        {
            linha.Status = status;
            linha.ClosedById = atorId;
            if (status == CommissionStatus.Paid) linha.PaidAt = agora;
        }

        // ── A conta a pagar da comissão (FIN-05), na MESMA transação ──────────────────────────
        //
        // Nasce em APROVADA e não em paga: conta que nasce paga não serve para nada, porque o valor
        // do módulo é ver a despesa ANTES de o dinheiro sair.
        //
        // O fluxo é de MÃO ÚNICA: fechar como paga liquida a conta; pagar a conta na tela de contas
        // a pagar NÃO mexe na comissão. Fechar o ciclo entre os dois serviços é exatamente onde
        // nasceria o pagamento em dobro.
        if (_contas is not null)
        {
            if (status == CommissionStatus.Approved)
            {
                var porMecanico = linhas.GroupBy(c => c.UserId)
                    .ToDictionary(g => g.Key, g => Soma(g.Select(c => c.Amount)));
                await _contas.DaComissaoAsync(tenantId, periodo, porMecanico, atorId, ct);
            }
            else
            {
                await _contas.LiquidarComissaoAsync(tenantId, periodo,
                    linhas.Select(c => c.UserId).Distinct().ToList(), atorId, ct);
            }
        }

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", FinanceiroEventKeys.EntidadePagamento,
            linhas[0].Id, status == CommissionStatus.Paid ? "comissao.paga" : "comissao.aprovada", new
            {
                periodo,
                usuarioId,
                linhas = linhas.Count,
                total = Soma(linhas.Select(c => c.Amount)),
            }, highlight: true);

        await _uow.CommitAsync(ct);
        return (linhas.Count, null);
    }

    // ───────────────────────── utilitários ─────────────────────────

    private static decimal Soma(IEnumerable<decimal> valores) =>
        Math.Round(valores.Sum(), 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Nome E PAPEL de cada mecânico do período. O papel existe para a tela pôr a tarja ao lado do
    /// nome: com o demo usando nomes de gente ("João Victor Alves" no lugar de "Mecânico Demo"), a
    /// lista perdeu a única pista de quem é quem — e numa oficina com auxiliar e mecânico na mesma
    /// lista de comissão isso importa na conferência.
    /// </summary>
    private async Task<Dictionary<Guid, (string Nome, UserRole Papel)>> NomesAsync(Guid tenantId, List<Guid> ids, CancellationToken ct) =>
        ids.Count == 0
            ? []
            : await _db.AppUsers.AsNoTracking()
                .Where(u => u.TenantId == tenantId && ids.Contains(u.Id))
                .Select(u => new { u.Id, u.Name, u.Role })
                .ToDictionaryAsync(u => u.Id, u => (u.Name, u.Role), ct);

    private async Task<Dictionary<Guid, int>> NumerosDeOsAsync(Guid tenantId, List<Guid> ids, CancellationToken ct) =>
        ids.Count == 0
            ? []
            : await _db.ServiceOrders.AsNoTracking()
                .Where(o => o.TenantId == tenantId && ids.Contains(o.Id))
                .Select(o => new { o.Id, o.Number })
                .ToDictionaryAsync(o => o.Id, o => o.Number, ct);

    private async Task<TenantSettings> SettingsAsync(Guid tenantId, CancellationToken ct) =>
        await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
        ?? new TenantSettings { TenantId = tenantId };
}
