namespace MareAuto.Infrastructure.Services.Vehicles.Images;

/// <summary>
/// <c>IntegrationSetting(provider="images").ConfigJson</c> (INTEGRACOES §5). O <c>userAgent</c> é
/// OBRIGATÓRIO pela Wikimedia: sem um User-Agent identificável a API recusa a chamada.
/// </summary>
public sealed class ImagesConfig
{
    public string[] Idiomas { get; set; } = ["pt", "en"];
    public int ThumbSize { get; set; } = 800;
    public int CacheDias { get; set; } = 30;
    public string UserAgent { get; set; } = WikipediaImageProvider.UserAgentPadrao;
}

/// <summary>A Wikipedia não tem chave.</summary>
public sealed class ImagesSecrets
{
}
