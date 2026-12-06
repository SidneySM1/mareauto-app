using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Tentativa de falar com o cliente numa OS em <c>Contact</c> ou <c>QuoteSent</c> (DOMINIO §2.6;
/// OS-09). É o que transforma "liguei e não atenderam" em dado: alimenta o <c>radar.no_reply</c> e o
/// cancelamento automático por falta de retorno (T06 pelo sistema).
/// </summary>
public class ContactAttempt : TenantEntity
{
    public Guid ServiceOrderId { get; set; }

    public ContactChannel Channel { get; set; } = ContactChannel.Phone;
    public ContactResult Result { get; set; } = ContactResult.NoAnswer;

    public string? Note { get; set; }

    /// <summary>Quando tentar de novo (vira lembrete <c>ContactFollowUp</c> no módulo <c>lembretes</c>).</summary>
    public DateTime? NextAttemptAt { get; set; }

    public Guid? ActorId { get; set; }
    public string? ActorName { get; set; }

    public ServiceOrder? ServiceOrder { get; set; }
}
