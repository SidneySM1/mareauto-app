namespace MareAuto.Domain.Enums;

/// <summary>
/// Por que o cliente recusou o orçamento todo (DOMINIO §2.7; T18). Preenchido em T18, na decisão
/// pública sem nenhum item aprovado e na aprovação manual com todos os itens <c>Rejected</c> —
/// é o que alimenta o relatório de perda e os sinais do Radar.
/// </summary>
public enum QuoteRejectionReason
{
    /// <summary>"Achei caro".</summary>
    TooExpensive,

    /// <summary>"Vou pensar".</summary>
    WillThink,

    /// <summary>"Vou fazer em outro lugar".</summary>
    Elsewhere,

    Other,
}
