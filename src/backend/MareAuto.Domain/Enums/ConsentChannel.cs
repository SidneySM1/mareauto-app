namespace MareAuto.Domain.Enums;

/// <summary>Canal do consentimento (DOMINIO §7). A v1 só envia por WhatsApp; e-mail é P2.</summary>
public enum ConsentChannel
{
    WhatsApp,
    Email,
}
