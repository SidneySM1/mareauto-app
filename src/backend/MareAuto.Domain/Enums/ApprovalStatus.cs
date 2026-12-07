namespace MareAuto.Domain.Enums;

/// <summary>
/// Decisão do cliente sobre o item (DOMINIO §7; RN-16). A soma das decisões define o
/// <see cref="QuoteStatus"/>: todos <c>Approved</c> → <c>Approved</c>; algum aprovado com
/// recusado/adiado → <c>PartiallyApproved</c>; nenhum aprovado → <c>Rejected</c>.
/// </summary>
public enum ApprovalStatus
{
    Pending,
    Approved,
    Rejected,

    /// <summary>Adiado ("faço na próxima") — vira sinal do Radar.</summary>
    Deferred,
}
