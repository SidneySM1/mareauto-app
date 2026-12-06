namespace MareAuto.Infrastructure.Services.Vehicles.PlateLookup;

/// <summary>
/// <c>IntegrationSetting(provider="plate").ConfigJson</c> (INTEGRACOES §3). <c>provedor</c> escolhe qual
/// <c>IPlateLookupProvider</c> atende o tenant; <c>none</c> é o padrão e faz o front cair no FIPE manual.
/// </summary>
public sealed class PlateConfig
{
    public string Provedor { get; set; } = PlateProviders.None;
    public int? QuotaMensal { get; set; }
    public int TimeoutSegundos { get; set; } = 12;
}

/// <summary>Segredos: apiplacas usa <c>Token</c>; apibrasil usa <c>BearerToken</c> + <c>DeviceToken</c>.</summary>
public sealed class PlateSecrets
{
    public string? Token { get; set; }
    public string? BearerToken { get; set; }
    public string? DeviceToken { get; set; }
}

/// <summary>Nomes dos provedores, para ninguém digitar a string solta.</summary>
public static class PlateProviders
{
    public const string None = "none";
    public const string ApiPlacas = "apiplacas";
    public const string ApiBrasil = "apibrasil";
}
