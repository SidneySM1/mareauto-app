namespace MareAuto.Domain.Enums;

/// <summary>
/// Por onde veio a decisão do cliente (DOMINIO §7): aprovação de orçamento e aceites.
/// Declarado aqui pelo módulo <c>os</c> porque <c>AcceptanceRecord</c> (DOMINIO §2.6) já o usa;
/// o módulo <c>orcamento</c> reaproveita o mesmo enum em <c>Quote.DecisionChannel</c>.
/// </summary>
public enum DecisionChannel
{
    PublicLink,
    Counter,
    WhatsApp,
    Phone,
    InPerson,
}
