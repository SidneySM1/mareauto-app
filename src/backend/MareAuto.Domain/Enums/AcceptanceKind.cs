namespace MareAuto.Domain.Enums;

/// <summary>O que o cliente aceitou (DOMINIO §2.6/§7). Um <c>AcceptanceRecord</c> serve os três momentos.</summary>
public enum AcceptanceKind
{
    /// <summary>Termo de check-in (+ consentimento de marketing).</summary>
    CheckIn,
    /// <summary>Aprovação do orçamento (link público, balcão ou registro manual).</summary>
    QuoteApproval,
    /// <summary>Termo de entrega.</summary>
    Delivery,
}
