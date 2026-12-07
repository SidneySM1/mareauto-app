using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.Quotes;

namespace MareAuto.API.Endpoints.Orcamento;

/// <summary>
/// Entidade → DTO num lugar só. A aba Orçamento, as respostas de ação e o link público do cliente
/// devolvem os MESMOS nomes de campo (API §8), então o front tipa uma vez.
///
/// Duas decisões de privacidade moram aqui, e não no endpoint:
/// <list type="bullet">
///   <item><b>custo nunca vaza</b>: <see cref="Item"/> só devolve <c>custo</c> quando quem chama tem
///   <c>catalogo.ver_custo_peca</c> — o mecânico vê preço, nunca margem (RN-10);</item>
///   <item><b>o cliente vê o que decide</b>: <see cref="Publico"/> não leva custo, fornecedor,
///   executor, origem da peça nem situação de execução.</item>
/// </list>
/// </summary>
public static class OrcamentoMapas
{
    public static OrcamentoDaOs Quote(Quote q, string? link, bool roundPendente, uint? rowVersion = null) =>
        new(q.Id, q.Version, q.Status, Rotulos.StatusDoOrcamento(q.Status), q.IsEstimate, q.CurrentRound,
            q.Total, q.ApprovedTotal, q.ValidUntil, q.SentAt, q.DecidedAt,
            q.DecisionChannel, q.DecisionChannel is { } canal ? Rotulos.CanalDaDecisao(canal) : null,
            q.RejectionReason, q.RejectionReason is { } motivo ? Rotulos.MotivoDeRecusa(motivo) : null,
            q.RejectionNote, q.ReminderSentAt, roundPendente, q.Venceu(DateTime.UtcNow), q.Notes,
            link, q.CreatedAt, rowVersion);

    public static ItemDoOrcamento Item(QuoteItem i, bool verCusto, int fotos = 0, string? fornecedor = null,
        uint? rowVersion = null) =>
        new(i.Id, i.Round, i.Type, Rotulos.TipoDeItem(i.Type), i.Source, Rotulos.OrigemDoItem(i.Source),
            i.Description, i.Explanation, i.Quantity, i.UnitPrice, i.Discount, i.Total, i.EstimatedMinutes,
            i.Urgency, Rotulos.Urgencia(i.Urgency),
            i.ApprovalStatus, Rotulos.SituacaoDeAprovacao(i.ApprovalStatus), i.ApprovalAt, i.SafetyRejectionConfirmed,
            i.ExecutionStatus, Rotulos.SituacaoDeExecucao(i.ExecutionStatus),
            i.BlockReason, i.BlockReason is { } b ? Rotulos.MotivoDeBloqueio(b) : null,
            i.SkipReason, i.CompletedAt,
            i.PartSourcing, i.PartSourcing is { } p ? Rotulos.OrigemDaPeca(p) : null,
            i.ServiceCatalogItemId, i.PartId, i.KitId, i.SupplierId, fornecedor,
            verCusto ? i.CostPrice : null,
            i.ExpectedReturnAt, i.AssignedUserId, i.WarrantyDays, i.WarrantyKm, i.IsCoveredByWarranty,
            fotos, rowVersion);

    /// <summary>
    /// Totais com o limite de desconto que VALE para quem está olhando: o maior entre o da oficina e
    /// o do nível de quem chama (NIVEIS §3.3). A tela mostra as duas pontas para o número ter
    /// explicação — "limite 15 %" sozinho, numa oficina configurada com 10 %, lê-se como bug.
    /// </summary>
    public static TotaisDoOrcamento Totais(QuoteTotals.Resultado totais, decimal aprovado,
        QuoteService.LimiteDeDesconto limite) =>
        new(totais.MaoDeObra, totais.Pecas, totais.Taxas, totais.Terceiros, totais.Desconto, totais.Total,
            aprovado, totais.Bruto, totais.PercentualDeDesconto, limite.Efetivo,
            QuoteTotals.DescontoAcimaDoLimite(totais, limite.Efetivo),
            limite.DaOficina, limite.DoNivel, limite.Fonte);

    /// <summary>
    /// O desconto sugerido pelo nível do cliente. Fica no mapa (e não no endpoint) porque o RÓTULO da
    /// fonte é texto de tela, e texto de tela mora num lugar só.
    /// </summary>
    public static DescontoDoNivelDto DescontoDoNivel(QuoteService.DescontoDoNivel d) =>
        new(d.Percentual, d.Fonte, d.Fonte switch
        {
            FonteDeBeneficio.Vip => "Cliente+",
            FonteDeBeneficio.Degrau => "nível do cliente",
            _ => null,
        }, d.PercentualAtual, d.PercentualEfetivo, d.JaAtendido);

    // ───────────────────────── público (API §8.1) ─────────────────────────

    /// <summary>
    /// Linha como o CLIENTE a vê. <c>bloqueadoParaDecisao</c> é o que o link usa para mostrar em
    /// leitura o que já foi decidido (ou o que pertence a um round ainda não enviado).
    /// </summary>
    public static ItemPublico Publico(QuoteItem i, int roundEnviado, IReadOnlyList<string> fotos) =>
        new(i.Id, i.Description, i.Explanation, i.Quantity, i.UnitPrice, i.Total,
            i.Urgency, Rotulos.Urgencia(i.Urgency),
            i.ApprovalStatus, Rotulos.SituacaoDeAprovacao(i.ApprovalStatus), i.Round,
            !i.AbertoParaDecisao(roundEnviado), fotos);

    /// <summary>
    /// Dois blocos de TELAS §3.32: "Recomendado agora" (segurança + recomendado) e "Pode esperar"
    /// (opcional). Dentro de cada um, segurança primeiro e maior valor antes — é a ordem em que a
    /// conversa com o cliente acontece.
    /// </summary>
    public static GruposPublicos Grupos(IEnumerable<ItemPublico> itens)
    {
        var lista = itens.ToList();
        return new GruposPublicos(
            lista.Where(i => i.Urgencia != Urgency.Optional)
                 .OrderByDescending(i => i.Urgencia == Urgency.Safety)
                 .ThenByDescending(i => i.Total)
                 .ToList(),
            lista.Where(i => i.Urgencia == Urgency.Optional)
                 .OrderByDescending(i => i.Total)
                 .ToList());
    }

    /// <summary>Chips de motivo de recusa (TELAS §3.32), na ordem em que aparecem na tela.</summary>
    public static IReadOnlyList<MotivoRecusaOpcao> MotivosDeRecusa() =>
    [
        new(QuoteRejectionReason.TooExpensive, Rotulos.MotivoDeRecusa(QuoteRejectionReason.TooExpensive)),
        new(QuoteRejectionReason.WillThink, Rotulos.MotivoDeRecusa(QuoteRejectionReason.WillThink)),
        new(QuoteRejectionReason.Elsewhere, Rotulos.MotivoDeRecusa(QuoteRejectionReason.Elsewhere)),
        new(QuoteRejectionReason.Other, Rotulos.MotivoDeRecusa(QuoteRejectionReason.Other)),
    ];

    /// <summary>
    /// Estado do link (API §8.1): <c>aberto</c>, <c>respondido</c>, <c>expirado</c> ou
    /// <c>cancelado</c>. O que o cliente lê na página sai daqui, não de uma regra duplicada no front.
    /// </summary>
    public static string EstadoPublico(ServiceOrder os, Quote? quote)
    {
        if (os.Status == ServiceOrderStatus.Cancelled) return "cancelado";
        if (quote is null) return "respondido";
        if (quote.Status == QuoteStatus.Expired || quote.Venceu(DateTime.UtcNow)) return "expirado";
        if (quote.Status is QuoteStatus.Rejected or QuoteStatus.Superseded) return "respondido";
        if (quote.Status == QuoteStatus.Draft) return "respondido";
        return "aberto";
    }

    /// <summary>Resultado da decisão em português, para o cliente ler na confirmação.</summary>
    public static string ResultadoRotulo(QuoteStatus resultado) => resultado switch
    {
        QuoteStatus.Approved => "Tudo aprovado",
        QuoteStatus.PartiallyApproved => "Aprovado em parte",
        QuoteStatus.Rejected => "Orçamento recusado",
        _ => Rotulos.StatusDoOrcamento(resultado),
    };
}
