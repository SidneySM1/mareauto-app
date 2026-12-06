namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Logo da marca (INTEGRACOES §6): SimpleIcons → mapa manual Wikimedia Commons → SVG gerado com
/// iniciais. Nunca falha: o último degrau é sempre gerado localmente. Cache em disco <c>brand-logos/</c>.
/// Servido por <c>GET /api/vehicles/brands/{brand}/logo</c> (anônimo, <c>Cache-Control: public, max-age=604800</c>).
/// </summary>
public interface IBrandLogoProvider
{
    Task<BrandLogo> GetAsync(string brand, CancellationToken ct);
}

/// <summary><see cref="Source"/> ∈ <c>simpleicons|wikimedia|generated</c>.</summary>
public sealed record BrandLogo(byte[] Content, string ContentType, string Source);
