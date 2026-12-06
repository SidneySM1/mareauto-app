namespace MareAuto.Infrastructure.Services.Vehicles.Fipe;

/// <summary>
/// <c>IntegrationSetting(provider="fipe").ConfigJson</c> (INTEGRACOES §4). Nomes em pt-BR porque é o
/// que a tela de Integrações grava; a leitura é case-insensitive.
/// </summary>
public sealed class FipeConfig
{
    public int CacheHoras { get; set; } = 24;
    public int TimeoutSegundos { get; set; } = 12;
}

/// <summary>Segredo opcional: header <c>X-Subscription-Token</c> do Parallelum (plano pago).</summary>
public sealed class FipeSecrets
{
    public string? SubscriptionToken { get; set; }
}
