using System.Globalization;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Domain.ServiceOrders;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Quotes;

/// <summary>
/// A DECISÃO do cliente sobre o orçamento (ORC-03; T15), pelos três caminhos que a oficina usa de
/// verdade: o link no celular do cliente, o registro manual pela Recepção (WhatsApp/telefone) e a
/// aprovação no balcão com assinatura na tela. Um serviço só, porque a REGRA é a mesma nos três:
///
/// <list type="number">
///   <item>recusar item <c>Urgency.Safety</c> exige confirmação explícita, gravada em
///   <c>SafetyRejectionConfirmed</c> e no hash do aceite (RN-17);</item>
///   <item>o status da Quote sai de <see cref="QuoteTotals.StatusPorDecisoes"/> (RN-16) e os totais
///   aprovados são espelhados na OS (RN-12);</item>
///   <item>a prova é um <c>AcceptanceRecord</c> <c>QuoteApproval</c> com nome, IP, user-agent, canal
///   e hash do conteúdo — muda só o <c>AcceptanceMethod</c>;</item>
///   <item>quando a OS está em <c>QuoteSent</c>, a aprovação é a transição T15; quando já passou
///   dela (decisão de round, RN-14), NÃO há transição — a OS segue onde está.</item>
/// </list>
///
/// Recusa TOTAL não cancela a OS por conta própria: o carro pode estar no pátio. Grava
/// <c>RejectionReason</c>, publica <c>quote.rejected</c> e deixa a equipe escolher entre T17
/// ("liberar sem serviço") e T18 (cancelar) — as duas transições existem na máquina de estados.
/// </summary>
public sealed class QuoteApprovalService
{
    /// <summary>Texto do consentimento que o cliente lê no link (vai para o snapshot do aceite).</summary>
    public const string TextoDeConsentimento =
        "Li e autorizo a execução dos itens que selecionei neste orçamento, com os valores apresentados. " +
        "Entendo que itens não autorizados não serão executados e que peças e serviços podem ter prazo " +
        "de entrega próprio.";

    /// <summary>Frase que o cliente confirma ao recusar um item de segurança (RN-17).</summary>
    public const string TextoDeConfirmacaoDeSeguranca =
        "Entendo que este item é de segurança e optei por não autorizá-lo agora.";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IServiceOrderService _os;
    private readonly QuoteService _quotes;
    private readonly AcceptanceService _aceites;
    private readonly OsLinks _links;

    public QuoteApprovalService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IServiceOrderService os,
        QuoteService quotes, AcceptanceService aceites, OsLinks links)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _os = os;
        _quotes = quotes;
        _aceites = aceites;
        _links = links;
    }

    // ═════════════════════════════ contratos ═════════════════════════════

    /// <summary>Decisão de um item.</summary>
    /// <param name="ItemId">Item decidido.</param>
    /// <param name="Status">`Approved`, `Rejected` ou `Deferred`.</param>
    /// <param name="ConfirmacaoSeguranca">Confirmação explícita da recusa de item de segurança (RN-17).</param>
    public sealed record Decisao(Guid ItemId, ApprovalStatus Status, bool ConfirmacaoSeguranca = false);

    /// <summary>Um pedido de decisão, igual para o link público, o registro manual e o balcão.</summary>
    /// <param name="TenantId">Oficina.</param>
    /// <param name="OsId">OS.</param>
    /// <param name="Decisoes">Decisões item a item.</param>
    /// <param name="NomeAprovador">Quem autorizou (obrigatório).</param>
    /// <param name="Canal">Canal da decisão (link, balcão, WhatsApp, telefone, pessoalmente).</param>
    /// <param name="Metodo">Como a prova foi colhida.</param>
    /// <param name="Ip">IP de quem decidiu (link público).</param>
    /// <param name="UserAgent">Navegador de quem decidiu (link público).</param>
    /// <param name="AssinaturaBase64">PNG da assinatura (balcão).</param>
    /// <param name="EvidenciaAnexoId">Print/áudio que comprova (registro manual).</param>
    /// <param name="MotivoRecusa">Motivo obrigatório quando nenhum item é aprovado.</param>
    /// <param name="ObservacaoRecusa">Texto livre do motivo.</param>
    /// <param name="AceiteTermo">Checkbox "Li e autorizo" (exigido no link público).</param>
    /// <param name="Papel">Papel de quem registra (nulo = cliente pelo link).</param>
    /// <param name="AtorId">Usuário que registrou (nulo no link público).</param>
    /// <param name="AtorNome">Nome de quem registrou.</param>
    /// <param name="RowVersion">Concorrência do orçamento.</param>
    public sealed record PedidoDeDecisao(
        Guid TenantId,
        Guid OsId,
        IReadOnlyList<Decisao> Decisoes,
        string NomeAprovador,
        DecisionChannel Canal,
        AcceptanceMethod Metodo,
        string? Ip = null,
        string? UserAgent = null,
        string? AssinaturaBase64 = null,
        Guid? EvidenciaAnexoId = null,
        QuoteRejectionReason? MotivoRecusa = null,
        string? ObservacaoRecusa = null,
        bool AceiteTermo = true,
        UserRole? Papel = null,
        Guid? AtorId = null,
        string? AtorNome = null,
        uint? RowVersion = null);

    /// <summary>O que a decisão produziu.</summary>
    /// <param name="Resultado">`Approved`, `PartiallyApproved` ou `Rejected`.</param>
    /// <param name="Quote">Orçamento já com status e totais novos.</param>
    /// <param name="Os">OS (status novo quando houve T15).</param>
    /// <param name="Itens">Itens da versão.</param>
    /// <param name="TotalAprovado">Soma dos itens aprovados.</param>
    /// <param name="Aceite">Prova gravada.</param>
    /// <param name="Transicao">Código da transição aplicada (T15) ou nulo (decisão de round).</param>
    /// <param name="Eventos">Chaves <c>quote.*</c> publicadas.</param>
    public sealed record ResultadoDaDecisao(
        QuoteStatus Resultado,
        Quote? Quote,
        ServiceOrder? Os,
        IReadOnlyList<QuoteItem> Itens,
        decimal TotalAprovado,
        AcceptanceRecord? Aceite,
        string? Transicao,
        IReadOnlyList<string> Eventos,
        OsErro? Erro = null)
    {
        public bool Ok => Erro is null && Quote is not null;
        public static ResultadoDaDecisao Falha(OsErro erro) =>
            new(QuoteStatus.Draft, null, null, [], 0m, null, null, [], erro);
    }

    // ═════════════════════════════ decisão ═════════════════════════════

    /// <summary>
    /// Aplica as decisões. Serve aos três caminhos; a diferença entre eles está só no
    /// <see cref="PedidoDeDecisao.Metodo"/>/<see cref="PedidoDeDecisao.Canal"/> e em quem é o ator.
    /// </summary>
    public async Task<ResultadoDaDecisao> DecidirAsync(PedidoDeDecisao pedido, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(pedido.NomeAprovador))
            return ResultadoDaDecisao.Falha(new OsErro(CodigosDeOrcamento.Validacao,
                "Informe o nome de quem está autorizando o orçamento."));

        if (!pedido.AceiteTermo)
            return ResultadoDaDecisao.Falha(new OsErro(CodigosDeOrcamento.AceiteIncompleto,
                "Marque 'Li e autorizo os itens selecionados' para confirmar."));

        if (pedido.Decisoes.Count == 0)
            return ResultadoDaDecisao.Falha(new OsErro(CodigosDeOrcamento.Validacao,
                "Escolha pelo menos um item para aprovar, recusar ou adiar."));

        var os = await _quotes.OsAsync(pedido.TenantId, pedido.OsId, ct);
        if (os is null) return ResultadoDaDecisao.Falha(new OsErro(CodigosDeOrcamento.NaoEncontrado, "OS não encontrada."));

        var quote = await _quotes.VigenteAsync(pedido.TenantId, pedido.OsId, ct);
        if (quote is null) return ResultadoDaDecisao.Falha(new OsErro(CodigosDeOrcamento.NaoEncontrado, "Esta OS não tem orçamento."));

        if (quote.Status == QuoteStatus.Expired)
            return ResultadoDaDecisao.Falha(new OsErro(CodigosDeOrcamento.OrcamentoExpirado,
                "Este orçamento venceu. Peça um orçamento atualizado à oficina."));

        if (quote.Status is QuoteStatus.Rejected or QuoteStatus.Superseded)
            return ResultadoDaDecisao.Falha(new OsErro(CodigosDeOrcamento.OrcamentoJaRespondido,
                "Este orçamento já foi respondido. Fale com a oficina."));

        var itens = await _quotes.ItensAsync(pedido.TenantId, quote.Id, ct);
        var porId = itens.ToDictionary(i => i.Id);

        // Nada a decidir = orçamento já respondido (o cliente apertou duas vezes, ou o link ficou aberto).
        var pendentes = itens.Count(i => i.ApprovalStatus == ApprovalStatus.Pending && i.Type != QuoteItemType.Discount);
        if (pendentes == 0)
            return ResultadoDaDecisao.Falha(new OsErro(CodigosDeOrcamento.OrcamentoJaRespondido,
                "Este orçamento já foi respondido. Fale com a oficina se quiser mudar algo."));

        // ── RN-17: recusa de item de segurança exige confirmação ──
        var semConfirmacao = new List<string>();
        foreach (var d in pedido.Decisoes)
        {
            if (!porId.TryGetValue(d.ItemId, out var item)) continue;
            if (d.Status == ApprovalStatus.Rejected && item.Urgency == Urgency.Safety && !d.ConfirmacaoSeguranca)
                semConfirmacao.Add(item.Description);
        }
        if (semConfirmacao.Count > 0)
            return ResultadoDaDecisao.Falha(new OsErro(CodigosDeOrcamento.Validacao,
                $"Para recusar item de segurança é preciso confirmar: {string.Join(", ", semConfirmacao)}. " +
                $"Texto da confirmação: \"{TextoDeConfirmacaoDeSeguranca}\""));

        // ── PLANO das decisões, antes de tocar em nada ──
        // Tudo o que pode dar errado é checado com o agregado AINDA INTACTO. Mutar primeiro e
        // validar depois deixa os itens meio decididos no ChangeTracker, e a tentativa seguinte na
        // mesma unidade de trabalho vê "orçamento já respondido" em vez da validação que falhou
        // (foi assim que a segunda tentativa de aprovação no balcão mentia sobre o motivo do erro).
        var plano = new List<(QuoteItem Item, ApprovalStatus Status, bool ConfirmouSeguranca)>();
        foreach (var d in pedido.Decisoes)
        {
            if (!porId.TryGetValue(d.ItemId, out var item)) continue;
            // Linha de desconto não é decidida e item já decidido não é revisitado pelo cliente.
            if (item.Type == QuoteItemType.Discount) continue;
            if (item.ApprovalStatus != ApprovalStatus.Pending) continue;
            if (d.Status == ApprovalStatus.Pending) continue;

            plano.Add((item, d.Status, d.Status == ApprovalStatus.Rejected && item.Urgency == Urgency.Safety));
        }

        if (plano.Count == 0)
            return ResultadoDaDecisao.Falha(new OsErro(CodigosDeOrcamento.OrcamentoJaRespondido,
                "Os itens informados já estavam decididos."));

        // Quantos itens ficam aprovados DEPOIS do plano (os aprovados em rounds anteriores contam).
        var decididos = plano.ToDictionary(p => p.Item.Id, p => p.Status);
        var aprovadosDepois = itens
            .Where(i => i.Type != QuoteItemType.Discount)
            .Count(i => (decididos.TryGetValue(i.Id, out var novo) ? novo : i.ApprovalStatus) == ApprovalStatus.Approved);

        if (aprovadosDepois == 0 && pedido.MotivoRecusa is null)
            return ResultadoDaDecisao.Falha(new OsErro(CodigosDeOrcamento.Validacao,
                "Informe o motivo da recusa (achei caro, vou pensar, vou fazer em outro lugar ou outro)."));

        // Gate de papel de T15 conferido ANTES de gravar: `CanTransition` é puro (Domain, sem banco),
        // então um papel sem direito falha sem deixar aceite nem item decidido para trás.
        var atorPublico = DecisaoVeioDoCliente(pedido);
        var papelDaTransicao = pedido.Papel;
        var aplicaT15 = os.Status == ServiceOrderStatus.QuoteSent && aprovadosDepois > 0;
        if (aplicaT15)
        {
            var settings = await _quotes.SettingsAsync(pedido.TenantId, ct);
            if (!ServiceOrderStateMachine.CanTransition(os.Status, ServiceOrderStatus.Approved, papelDaTransicao, settings, atorPublico))
                return ResultadoDaDecisao.Falha(new OsErro(CodigosDeOrcamento.SemPermissao,
                    "Seu papel não pode aprovar o orçamento desta OS."));
        }

        // ── prova do aceite (DOMINIO §2.6) ──
        var (aceite, erroAceite) = await _aceites.RegistrarAsync(new AcceptanceService.PedidoDeAceite(
            TenantId: pedido.TenantId,
            OsId: os.Id,
            Tipo: AcceptanceKind.QuoteApproval,
            Metodo: pedido.Metodo,
            NomeAssinante: pedido.NomeAprovador,
            TestemunhaId: pedido.Metodo == AcceptanceMethod.Refused ? pedido.AtorId : null,
            Canal: pedido.Canal,
            Ip: pedido.Ip,
            UserAgent: pedido.UserAgent,
            TermoTexto: TextoDeConsentimento,
            ConteudoAceito: LinhasDoAceite(quote, itens, pedido.Decisoes),
            AssinaturaBase64: pedido.AssinaturaBase64,
            EvidenciaAnexoId: pedido.EvidenciaAnexoId,
            QuoteId: quote.Id,
            AtorId: pedido.AtorId,
            AtorNome: pedido.AtorNome ?? ActivityLogger.AtorCliente), ct);
        if (erroAceite is not null) return ResultadoDaDecisao.Falha(erroAceite);

        // ── daqui para baixo o agregado é alterado: tudo o que podia falhar já falhou ──
        var agora = DateTime.UtcNow;
        foreach (var (item, status, confirmouSeguranca) in plano)
        {
            item.ApprovalStatus = status;
            item.ApprovalAt = agora;
            if (confirmouSeguranca) item.SafetyRejectionConfirmed = true;
        }

        var statusNovo = QuoteTotals.StatusPorDecisoes(itens, quote.Status);
        var aprovados = itens
            .Where(i => i.ApprovalStatus == ApprovalStatus.Approved && i.Type != QuoteItemType.Discount)
            .ToList();

        quote.Status = statusNovo;
        quote.DecidedAt = agora;
        quote.DecisionChannel = pedido.Canal;
        quote.AcceptanceRecordId = aceite?.Id;
        if (statusNovo == QuoteStatus.Rejected)
        {
            quote.RejectionReason = pedido.MotivoRecusa;
            quote.RejectionNote = QuoteService.Corta(pedido.ObservacaoRecusa, 200);
        }

        QuoteTotals.Recalcular(quote, itens);
        QuoteTotals.AplicarNaOs(os, itens);
        QuoteService.AtualizarPendencia(os, itens);

        // ── T15 só quando a OS está esperando a resposta do orçamento ──
        string? transicao = null;
        if (aplicaT15)
        {
            var dados = new DadosDaTransicao(
                Papel: papelDaTransicao,
                AtorPublico: atorPublico,
                AtorId: pedido.AtorId,
                AtorNome: pedido.AtorNome ?? ActivityLogger.AtorCliente,
                // Os itens ainda não estão no banco (a transação fecha no fim): a máquina de estados
                // recebe os fatos já decididos aqui em vez de reler o banco pela ponte.
                FatosExtra: f => f with
                {
                    ItensAprovados = aprovados.Count,
                    ItemDeSegurancaRecusadoSemConfirmar = itens.Any(i =>
                        i.Urgency == Urgency.Safety && i.ApprovalStatus == ApprovalStatus.Rejected && !i.SafetyRejectionConfirmed),
                });

            var r = await _os.AplicarEmAsync(os, ServiceOrderStatus.Approved, dados, ct);
            if (!r.Ok) return ResultadoDaDecisao.Falha(r.Erro!);
            transicao = r.Transicao?.Codigo;
        }

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? ActivityLogger.AtorCliente,
            QuoteEventKeys.EntidadeQuote, quote.Id, "orcamento.decidido",
            new
            {
                osId = os.Id,
                versao = quote.Version,
                round = quote.CurrentRound,
                resultado = statusNovo.ToString(),
                canal = pedido.Canal.ToString(),
                metodo = pedido.Metodo.ToString(),
                aprovador = pedido.NomeAprovador,
                aprovados = aprovados.Count,
                totalAprovado = quote.ApprovedTotal,
                motivoRecusa = pedido.MotivoRecusa?.ToString(),
                hash = aceite?.DocumentHash,
                transicao,
            });

        var eventos = await PublicarAsync(os, quote, itens, statusNovo, pedido, ct);

        await _uow.CommitAsync(ct);
        return new ResultadoDaDecisao(statusNovo, quote, os, itens, quote.ApprovedTotal, aceite, transicao, eventos);
    }

    /// <summary>
    /// Publica o evento que corresponde ao resultado (NOTIFICACOES §3). Decisão pelo link público é
    /// REATIVA: o cliente acabou de agir, então a mensagem pode sair fora da janela normal (RN-34).
    /// </summary>
    private async Task<IReadOnlyList<string>> PublicarAsync(ServiceOrder os, Quote quote,
        IReadOnlyList<QuoteItem> itens, QuoteStatus resultado, PedidoDeDecisao pedido, CancellationToken ct)
    {
        var contexto = await _os.ContextoAsync(os.TenantId, os.Id, ct);
        if (contexto is null) return [];
        contexto = contexto with { UsuarioNome = pedido.AtorNome ?? pedido.NomeAprovador };

        var reativo = pedido.Canal == DecisionChannel.PublicLink;
        var quoteCtx = _quotes.Contexto(os, quote, itens,
            motivoRecusa: MotivoEmPortugues(quote.RejectionReason, quote.RejectionNote));

        IDomainEvent evento = resultado switch
        {
            QuoteStatus.Approved => new QuoteApprovedEvent(contexto, quoteCtx, pedido.AtorId, reativo),
            QuoteStatus.PartiallyApproved => new QuotePartiallyApprovedEvent(contexto, quoteCtx, pedido.AtorId, reativo),
            QuoteStatus.Rejected => new QuoteRejectedEvent(contexto, quoteCtx, pedido.AtorId, reativo),
            _ => new QuotePartiallyApprovedEvent(contexto, quoteCtx, pedido.AtorId, reativo),
        };

        _db.AddEvent(evento);
        return [evento.EventKey];
    }

    /// <summary>
    /// API §8.1 — o cliente pediu orçamento atualizado num link vencido. Não muda nada do orçamento:
    /// só avisa a Recepção (<c>quote.update_requested</c>) e deixa o rastro no ActivityLog.
    /// </summary>
    public async Task<(bool Ok, OsErro? Erro)> PedirAtualizacaoAsync(Guid tenantId, Guid osId, string? ip, CancellationToken ct)
    {
        var os = await _quotes.OsAsync(tenantId, osId, ct);
        if (os is null) return (false, new OsErro(CodigosDeOrcamento.NaoEncontrado, "OS não encontrada."));

        var quote = await _quotes.VigenteAsync(tenantId, osId, ct);
        if (quote is null) return (false, new OsErro(CodigosDeOrcamento.NaoEncontrado, "Esta OS não tem orçamento."));

        var itens = await _quotes.ItensAsync(tenantId, quote.Id, ct, rastrear: false);

        _log.Log(tenantId, null, ActivityLogger.AtorCliente, QuoteEventKeys.EntidadeQuote, quote.Id,
            "orcamento.atualizacao_pedida", new { osId = os.Id, versao = quote.Version, ip });

        var contexto = await _os.ContextoAsync(tenantId, osId, ct);
        if (contexto is not null)
            _db.AddEvent(new QuoteUpdateRequestedEvent(contexto, _quotes.Contexto(os, quote, itens)));

        await _uow.CommitAsync(ct);
        return (true, null);
    }

    // ═════════════════════════════ apoio ═════════════════════════════

    /// <summary>
    /// A decisão vem do link público, e não de um usuário logado nem do sistema.
    ///
    /// DOMINIO §3 dá ao cliente a coluna "Pub" em T15, e a transição está declarada com
    /// <c>Publico: true</c>. Até a integração da Onda 2b nada consultava essa flag: com papel nulo o
    /// gate só liberava o marcado <c>Sistema</c>, e T15 não está — a aprovação pelo link era
    /// recusada com "Seu papel não pode fazer esta mudança de status". O contorno daqui apresentava
    /// o papel da Recepção ao gate; agora a máquina de estados sabe distinguir CLIENTE de SISTEMA, e
    /// o papel vai nulo com <c>atorPublico: true</c>, que é a verdade.
    ///
    /// A auditoria não muda: o ator do histórico e do <c>ActivityLog</c> é "Cliente" com
    /// <c>AtorId</c> nulo, o <c>AcceptanceRecord</c> guarda nome, IP, user-agent e hash do que o
    /// cliente marcou, e <c>Quote.DecisionChannel</c> registra por onde a decisão veio.
    ///
    /// ORC-12 acrescentou o segundo canal do CLIENTE: a resposta APROVO no WhatsApp. Quem autoriza
    /// é a mesma pessoa, com a mesma autoridade — muda o meio, não quem decide. O que separa isto
    /// de um buraco de permissão é o <c>Papel is null</c>: o registro manual da recepção também usa
    /// <c>Canal = WhatsApp</c>, mas vai SEMPRE com o papel de quem está logado, e por isso continua
    /// passando pela checagem normal da máquina de estados.
    /// </summary>
    private static bool DecisaoVeioDoCliente(PedidoDeDecisao pedido) =>
        pedido.Papel is null && pedido.Canal is DecisionChannel.PublicLink or DecisionChannel.WhatsApp;

    /// <summary>
    /// Linhas que entram no <c>DocumentHash</c> do aceite. Cada decisão aparece junto do item e do
    /// valor: é isso que impede alguém de reescrever o orçamento depois e dizer que o cliente
    /// aprovou aquilo. A confirmação de segurança (RN-17) entra no hash explicitamente.
    /// </summary>
    private static List<string> LinhasDoAceite(Quote quote, IReadOnlyList<QuoteItem> itens, IReadOnlyList<Decisao> decisoes)
    {
        var porId = decisoes.GroupBy(d => d.ItemId).ToDictionary(g => g.Key, g => g.Last());
        var linhas = new List<string> { $"Orçamento v{quote.Version} · round {quote.CurrentRound}" };

        foreach (var item in itens.Where(i => i.Type != QuoteItemType.Discount).OrderBy(i => i.Round).ThenBy(i => i.SortOrder))
        {
            var decisao = porId.TryGetValue(item.Id, out var d) ? d.Status : item.ApprovalStatus;
            var confirmou = porId.TryGetValue(item.Id, out var c) && c.ConfirmacaoSeguranca;
            var seguranca = item.Urgency == Urgency.Safety && decisao == ApprovalStatus.Rejected && confirmou
                ? $" · {TextoDeConfirmacaoDeSeguranca}"
                : string.Empty;
            linhas.Add(string.Create(PtBr,
                $"{item.Description} · {item.Quantity:0.###} × {item.UnitPrice:N2} = {item.Total:N2} · {item.Urgency} · {decisao}{seguranca}"));
        }

        foreach (var desconto in itens.Where(i => i.Type == QuoteItemType.Discount))
            linhas.Add(string.Create(PtBr, $"{desconto.Description} = {desconto.Total:N2}"));

        linhas.Add(string.Create(PtBr, $"Total aprovado: {QuoteTotals.Aprovados(itens).Total:N2}"));
        return linhas;
    }

    /// <summary>Motivo da recusa em português, para o template de <c>quote.rejected</c>.</summary>
    public static string? MotivoEmPortugues(QuoteRejectionReason? motivo, string? observacao)
    {
        if (motivo is null) return string.IsNullOrWhiteSpace(observacao) ? null : observacao;
        var texto = motivo switch
        {
            QuoteRejectionReason.TooExpensive => "achei caro",
            QuoteRejectionReason.WillThink => "vou pensar",
            QuoteRejectionReason.Elsewhere => "vou fazer em outro lugar",
            _ => "outro",
        };
        return string.IsNullOrWhiteSpace(observacao) ? texto : $"{texto} — {observacao.Trim()}";
    }

    /// <summary>
    /// Resolve a OS de um token de link público (escopo <c>os</c>, FUN-11). Devolve nulo para token
    /// inválido, de outro escopo ou de versão antiga — o endpoint responde sempre a MESMA mensagem
    /// genérica, sem confirmar se a OS existe.
    /// </summary>
    public Task<ServiceOrder?> PorTokenAsync(string? token, CancellationToken ct, bool rastrear = false) =>
        _links.ResolverAsync(token, ct, rastrear);

    /// <summary>Tenant ativo (a rota pública não tem claims; o recorte vem do token).</summary>
    public Task<Tenant?> TenantAsync(Guid tenantId, CancellationToken ct) =>
        _db.Tenants.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
}
