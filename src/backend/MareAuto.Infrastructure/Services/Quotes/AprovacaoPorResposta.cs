using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Quotes;

/// <summary>
/// "Responda APROVO" (ORC-12): o cliente autoriza o orçamento pela própria conversa, sem abrir o
/// link.
///
/// Por que existe: abrir uma página para dizer "pode fazer" é atrito, e atrito em aprovação é
/// orçamento parado. A mensagem já mostra os itens (ORC-11), então a palavra tem o que aprovar.
///
/// <b>O que NUNCA se faz aqui</b>, e é o que separa isto de um atalho perigoso:
/// <list type="bullet">
/// <item>aprovar conteúdo que o cliente não leu — o hash do envio é conferido antes;</item>
/// <item>aprovar parcialmente — uma palavra não sabe dizer "o 1 e o 3 sim, o 2 não". Parcial é
///   pelo link, e é por isso que a mensagem leva os dois caminhos;</item>
/// <item>inventar prova — o aceite nasce com <see cref="AcceptanceMethod.WhatsAppReply"/>, o texto
///   exato que o cliente mandou e o id da mensagem recebida, que guarda o payload cru.</item>
/// </list>
///
/// Quando não dá para aprovar, não é erro: é informação para a recepção. Quem chama decide o que
/// fazer com o motivo.
/// </summary>
public sealed class AprovacaoPorResposta : IAprovacaoPorResposta
{
    private readonly AppDbContext _db;
    private readonly QuoteService _quotes;
    private readonly QuoteApprovalService _aprovacao;

    public AprovacaoPorResposta(AppDbContext db, QuoteService quotes, QuoteApprovalService aprovacao)
    {
        _db = db;
        _quotes = quotes;
        _aprovacao = aprovacao;
    }

    public async Task<ResultadoDaAprovacaoPorResposta> TentarAprovarAsync(
        PedidoDeAprovacaoPorResposta pedido, CancellationToken ct = default)
    {
        var quote = await _quotes.VigenteAsync(pedido.TenantId, pedido.OsId, ct);
        if (quote is null || !quote.AceitaDecisao)
            return ResultadoDaAprovacaoPorResposta.Nao(MotivoDaAprovacaoPorResposta.SemOrcamentoAguardando);

        var itens = await _db.QuoteItems
            .Where(i => i.QuoteId == quote.Id && i.TenantId == pedido.TenantId)
            .ToListAsync(ct);

        var pendentes = itens
            .Where(i => i.Type != QuoteItemType.Discount && i.ApprovalStatus == ApprovalStatus.Pending)
            .ToList();
        if (pendentes.Count == 0)
            return ResultadoDaAprovacaoPorResposta.Nao(MotivoDaAprovacaoPorResposta.NadaPendente);

        // Orçamento enviado antes de ORC-12 existir não tem carimbo. Sem ele não há como saber o
        // que o cliente leu, e aprovar no escuro é exatamente o que esta trava evita.
        if (string.IsNullOrEmpty(quote.SentContentHash))
            return ResultadoDaAprovacaoPorResposta.Nao(MotivoDaAprovacaoPorResposta.SemCarimboDeEnvio);

        if (!string.Equals(quote.SentContentHash, ConteudoDoOrcamento.Hash(quote, itens), StringComparison.Ordinal))
            return ResultadoDaAprovacaoPorResposta.Nao(MotivoDaAprovacaoPorResposta.ConteudoMudouDepoisDoEnvio);

        var decisao = await _aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            TenantId: pedido.TenantId,
            OsId: pedido.OsId,
            Decisoes: [.. pendentes.Select(i => new QuoteApprovalService.Decisao(i.Id, ApprovalStatus.Approved))],
            NomeAprovador: pedido.NomeAprovador,
            Canal: DecisionChannel.WhatsApp,
            Metodo: AcceptanceMethod.WhatsAppReply,
            // Sem IP nem user-agent de propósito: a resposta chegou por WhatsApp, não por navegador.
            // Inventar esses campos com o IP do webhook seria registrar prova falsa.
            Ip: null,
            UserAgent: null,
            AceiteTermo: true,
            AtorNome: pedido.NomeAprovador), ct);

        if (decisao.Erro is not null || decisao.Quote is null)
            return ResultadoDaAprovacaoPorResposta.Nao(MotivoDaAprovacaoPorResposta.Recusada);

        AmarrarAProva(decisao.Aceite, pedido);

        return new ResultadoDaAprovacaoPorResposta(
            MotivoDaAprovacaoPorResposta.Aprovado, pendentes.Count, decisao.Quote.ApprovedTotal);
    }

    /// <summary>
    /// Guarda no aceite O QUE o cliente escreveu e DE ONDE veio. O <c>TermTextSnapshot</c> do aceite
    /// já tem o termo; aqui some-se a frase da aprovação, que é o que alguém vai querer ler quando
    /// a conversa voltar seis meses depois.
    /// </summary>
    private static void AmarrarAProva(AcceptanceRecord? aceite, PedidoDeAprovacaoPorResposta pedido)
    {
        if (aceite is null) return;

        var resposta = pedido.TextoDaResposta.Trim();
        var de = string.IsNullOrWhiteSpace(pedido.Telefone) ? "WhatsApp" : $"WhatsApp {pedido.Telefone}";
        var prova = $"Resposta do cliente por {de}: \"{resposta}\" (mensagem {pedido.MensagemRecebidaId}).";

        aceite.TermTextSnapshot = string.IsNullOrWhiteSpace(aceite.TermTextSnapshot)
            ? prova
            : $"{aceite.TermTextSnapshot}\n\n{prova}";
    }
}
