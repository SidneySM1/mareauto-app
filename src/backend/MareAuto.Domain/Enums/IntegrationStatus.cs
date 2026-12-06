namespace MareAuto.Domain.Enums;

/// <summary>Saúde de uma integração (DOMINIO §7). Da fundação porque <c>IIntegrationSettingsReader</c> o expõe.</summary>
public enum IntegrationStatus
{
    Unknown,
    Ok,
    Error,
}
