namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Aprovação do orçamento pela RESPOSTA do cliente no WhatsApp (ORC-12).
///
/// Porta entre dois módulos: quem recebe a resposta é <c>mensagens</c> (webhook de entrada), quem
/// sabe aprovar é <c>orcamento</c>. O webhook depende desta abstração, e não do serviço de
/// aprovação — e aceita que ela não exista (parâmetro opcional no construtor), porque uma oficina
/// pode rodar sem o módulo e o webhook não pode cair por isso.
/// </summary>
public interface IAprovacaoPorResposta
{
    /// <summary>
    /// Tenta aprovar TUDO o que está pendente na OS. Não lança: devolve o motivo, e quem chama
    /// decide o que fazer com ele (avisar a recepção, por exemplo).
    /// </summary>
    Task<ResultadoDaAprovacaoPorResposta> TentarAprovarAsync(PedidoDeAprovacaoPorResposta pedido,
        CancellationToken ct = default);
}

/// <param name="NomeAprovador">Nome do cliente: é ele que vai no aceite como quem autorizou.</param>
/// <param name="TextoDaResposta">A palavra que o cliente mandou, guardada no aceite como prova.</param>
/// <param name="MensagemRecebidaId">Linha de <c>InboundMessage</c> com o payload cru da resposta.</param>
public readonly record struct PedidoDeAprovacaoPorResposta(
    Guid TenantId,
    Guid OsId,
    Guid ClienteId,
    string NomeAprovador,
    string TextoDaResposta,
    Guid MensagemRecebidaId,
    string? Telefone);

/// <param name="Motivo">O que aconteceu — <see cref="MotivoDaAprovacaoPorResposta.Aprovado"/> ou por que não.</param>
/// <param name="ItensAprovados">Quantos itens foram aprovados (0 quando não aprovou).</param>
/// <param name="Total">Total aprovado (0 quando não aprovou).</param>
public readonly record struct ResultadoDaAprovacaoPorResposta(
    MotivoDaAprovacaoPorResposta Motivo,
    int ItensAprovados,
    decimal Total)
{
    public bool Aprovou => Motivo == MotivoDaAprovacaoPorResposta.Aprovado;

    public static ResultadoDaAprovacaoPorResposta Nao(MotivoDaAprovacaoPorResposta motivo) => new(motivo, 0, 0m);
}

public enum MotivoDaAprovacaoPorResposta
{
    Aprovado,

    /// <summary>Não há orçamento aguardando decisão nesta OS: a palavra não significa aprovação.</summary>
    SemOrcamentoAguardando,

    /// <summary>Nada pendente — o cliente já tinha decidido tudo.</summary>
    NadaPendente,

    /// <summary>
    /// O conteúdo mudou DEPOIS do envio. A palavra se refere ao que ele leu, e o que está na tela
    /// hoje é outra coisa: não aprova, e alguém precisa falar com o cliente.
    /// </summary>
    ConteudoMudouDepoisDoEnvio,

    /// <summary>Orçamento sem carimbo de envio (enviado antes de ORC-12 existir).</summary>
    SemCarimboDeEnvio,

    /// <summary>A aprovação foi tentada e o serviço recusou (validade vencida, concorrência…).</summary>
    Recusada,
}
