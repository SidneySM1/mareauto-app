namespace MareAuto.Domain.Enums;

/// <summary>
/// Situação do orçamento (DOMINIO §7; ORC-01). Gravado como string.
/// <list type="bullet">
///   <item><c>Draft</c> — sendo montado no balcão; só a equipe vê;</item>
///   <item><c>Sent</c> — enviado ao cliente, com <c>ValidUntil</c> correndo (T11/T13/T16);</item>
///   <item><c>PartiallyApproved</c> / <c>Approved</c> — decidido pelo cliente (RN-16);</item>
///   <item><c>Rejected</c> — nenhum item aprovado, com <c>RejectionReason</c>;</item>
///   <item><c>Expired</c> — passou da validade sem resposta (RN-18, job diário);</item>
///   <item><c>Superseded</c> — substituído por uma versão nova (RN-15). É o ÚNICO status que a
///   ponte do módulo <c>os</c> exclui ao procurar a Quote vigente.</item>
/// </list>
/// </summary>
public enum QuoteStatus
{
    Draft,
    Sent,
    PartiallyApproved,
    Approved,
    Rejected,
    Expired,
    Superseded,
}
