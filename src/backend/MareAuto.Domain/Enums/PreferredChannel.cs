namespace MareAuto.Domain.Enums;

/// <summary>
/// Canal preferido do cliente (DOMINIO §7). Padrão <see cref="WhatsApp"/>: é o canal da v1.
/// <see cref="None"/> significa "não quer ser contatado" e vale como opt-out de conveniência —
/// o consentimento continua sendo a fonte da decisão de envio (RN-33).
/// </summary>
public enum PreferredChannel
{
    WhatsApp,
    Phone,
    Email,
    None,
}
