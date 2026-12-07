using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.ServiceOrders;

namespace MareAuto.Infrastructure.Services.Quotes;

/// <summary>
/// A ESTIMATIVA sem o carro (ORC-05; RN-19) e a sua conversão em orçamento formal (T09).
///
/// O caso real: o cliente liga, a oficina monta um valor aproximado em OS <c>Contact</c>/
/// <c>Scheduled</c>, manda o link, e o cliente já pré-aprova. Quando o carro chega, a Recepção
/// aperta "Confirmar orçamento": a Quote deixa de ser estimativa, ganha <c>SentAt</c> e
/// <c>DecidedAt</c> de agora, mantém o canal da pré-aprovação, e a OS pula de <c>CheckedIn</c>
/// direto para <c>Approved</c> — a única transição da tabela cujo ator é o SISTEMA (T09).
///
/// A pré-aprovação em si passa pelo <see cref="QuoteApprovalService"/> como qualquer outra decisão;
/// a diferença é que, com <c>IsEstimate</c>, ela NÃO muda o status da OS (RN-19). Aqui mora só a
/// conversão.
/// </summary>
public sealed class EstimateService
{
    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IServiceOrderService _os;
    private readonly QuoteService _quotes;

    public EstimateService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IServiceOrderService os, QuoteService quotes)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _os = os;
        _quotes = quotes;
    }

    /// <summary>Resultado da confirmação (T09).</summary>
    public sealed record ResultadoDaConfirmacao(Quote? Quote, ServiceOrder? Os, decimal TotalAprovado,
        string? Transicao, IReadOnlyList<string> Eventos, OsErro? Erro = null)
    {
        public bool Ok => Erro is null && Quote is not null;
        public static ResultadoDaConfirmacao Falha(OsErro erro) => new(null, null, 0m, null, [], erro);
    }

    /// <summary>
    /// T09 — confirma a estimativa pré-aprovada ao dar entrada no veículo. Pré-condições (DOMINIO §3):
    /// OS em <c>CheckedIn</c>, Quote <c>IsEstimate</c> e ao menos um item já pré-aprovado. O ator da
    /// transição é o SISTEMA (papel nulo), mesmo quando a Recepção aperta o botão — é o que a tabela
    /// manda, e é o que mantém o histórico honesto: a decisão foi do cliente, antes.
    /// </summary>
    public async Task<ResultadoDaConfirmacao> ConfirmarAsync(Guid tenantId, Guid osId,
        Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct)
    {
        var os = await _quotes.OsAsync(tenantId, osId, ct);
        if (os is null) return ResultadoDaConfirmacao.Falha(new OsErro(CodigosDeOrcamento.NaoEncontrado, "OS não encontrada."));

        var quote = await _quotes.VigenteAsync(tenantId, osId, ct);
        if (quote is null) return ResultadoDaConfirmacao.Falha(new OsErro(CodigosDeOrcamento.NaoEncontrado, "Esta OS não tem orçamento."));
        if (rowVersion is not null && _quotes.RowVersion(quote) is { } atual && atual != rowVersion)
            return ResultadoDaConfirmacao.Falha(new OsErro(CodigosDeOrcamento.ConflitoEdicao,
                "Este orçamento foi alterado por outra pessoa. Recarregue a página e tente de novo."));

        if (!quote.IsEstimate)
            return ResultadoDaConfirmacao.Falha(new OsErro(CodigosDeOrcamento.OperacaoInvalida,
                "Este orçamento não é uma estimativa: envie-o normalmente para aprovação."));

        var itens = await _quotes.ItensAsync(tenantId, quote.Id, ct);
        var aprovados = itens
            .Where(i => i.ApprovalStatus == ApprovalStatus.Approved && i.Type != QuoteItemType.Discount)
            .ToList();

        if (aprovados.Count == 0)
            return ResultadoDaConfirmacao.Falha(new OsErro(CodigosDeOrcamento.OrcamentoVazio,
                "A estimativa ainda não foi pré-aprovada pelo cliente: nenhum item aprovado para confirmar."));

        var agora = DateTime.UtcNow;
        var canalDaPreAprovacao = quote.DecisionChannel ?? DecisionChannel.Phone;

        // A estimativa vira orçamento formal (RN-19): mesma versão, sem IsEstimate.
        quote.IsEstimate = false;
        quote.SentAt = agora;
        quote.DecidedAt = agora;
        quote.DecisionChannel = canalDaPreAprovacao;
        quote.Status = QuoteTotals.StatusPorDecisoes(itens, QuoteStatus.Approved);
        if (quote.Status is QuoteStatus.Draft or QuoteStatus.Sent) quote.Status = QuoteStatus.Approved;

        QuoteTotals.Recalcular(quote, itens);
        QuoteTotals.AplicarNaOs(os, itens);
        QuoteService.AtualizarPendencia(os, itens);

        // T09: ator SISTEMA (papel nulo). Os fatos vão prontos porque as decisões ainda não estão
        // gravadas no banco — a ponte do módulo `os` leria o estado anterior.
        var dados = new DadosDaTransicao(
            Papel: null,
            AtorId: atorId,
            AtorNome: atorNome ?? "Sistema",
            FatosExtra: f => f with { EstimativaPreAprovada = true, ItensAprovados = aprovados.Count });

        var r = await _os.AplicarEmAsync(os, ServiceOrderStatus.Approved, dados, ct);
        if (!r.Ok) return ResultadoDaConfirmacao.Falha(r.Erro!);

        _log.Log(tenantId, atorId, atorNome ?? "Sistema", QuoteEventKeys.EntidadeQuote, quote.Id,
            "orcamento.estimativa_confirmada",
            new
            {
                osId = os.Id,
                versao = quote.Version,
                itensAprovados = aprovados.Count,
                totalAprovado = quote.ApprovedTotal,
                canal = canalDaPreAprovacao.ToString(),
                transicao = r.Transicao?.Codigo,
            },
            highlight: true);

        var eventos = new List<string>();
        var contexto = await _os.ContextoAsync(tenantId, osId, ct);
        if (contexto is not null)
        {
            _db.AddEvent(new QuoteApprovedEvent(
                contexto with { UsuarioNome = atorNome },
                _quotes.Contexto(os, quote, itens),
                atorId));
            eventos.Add(QuoteEventKeys.Approved);
        }

        await _uow.CommitAsync(ct);
        return new ResultadoDaConfirmacao(quote, os, quote.ApprovedTotal, r.Transicao?.Codigo, eventos);
    }

    /// <summary>
    /// Há estimativa pré-aprovada pronta para confirmar? É o que a tela da Nova entrada consulta para
    /// mostrar o botão "Confirmar orçamento" (ORC-05).
    /// </summary>
    public async Task<bool> TemEstimativaPreAprovadaAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var quote = await _quotes.VigenteAsync(tenantId, osId, ct, rastrear: false);
        if (quote is null || !quote.IsEstimate) return false;

        var itens = await _quotes.ItensAsync(tenantId, quote.Id, ct, rastrear: false);
        return itens.Any(i => i.ApprovalStatus == ApprovalStatus.Approved && i.Type != QuoteItemType.Discount);
    }
}
