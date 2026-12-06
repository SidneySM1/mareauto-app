using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Cache GLOBAL da prévia de um modelo (DOMINIO §2.4 e §1): herda só <see cref="BaseEntity"/>, não tem
/// <c>TenantId</c> e fica FORA do filtro global de tenant — é uma foto de carro da Wikipedia, nunca
/// dado de cliente, e repetir o download por oficina seria desperdício e risco de bloqueio na Wikimedia.
///
/// A imagem é baixada para <c>vehicle-images/{marca}/{familia}.jpg</c> (<c>IFileStorage</c>) e servida por
/// <c>GET /api/vehicles/preview/imagem</c>: a URL da Wikimedia nunca sai do backend (CONTEXTO §4.6).
/// <see cref="StorageKey"/> nulo = cache NEGATIVO (não achamos imagem) com validade menor.
/// </summary>
public class VehicleModelImage : BaseEntity
{
    public string Brand { get; set; } = string.Empty;

    /// <summary>Família curta do modelo ("Civic"), nunca o nome FIPE completo.</summary>
    public string ModelFamily { get; set; } = string.Empty;

    /// <summary>URL de origem na Wikimedia — só para auditoria; nunca exposta ao front.</summary>
    public string? SourceUrl { get; set; }

    /// <summary><c>wikipedia</c> (hoje a única fonte).</summary>
    public string Source { get; set; } = "wikipedia";

    /// <summary>Título da página usada (ex.: "Honda Civic (eighth generation)").</summary>
    public string? Title { get; set; }

    /// <summary>Chave no <c>IFileStorage</c>; nulo = sem imagem (cache negativo).</summary>
    public string? StorageKey { get; set; }

    public string? ContentType { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }

    public DateTime FetchedAt { get; set; } = DateTime.UtcNow;

    /// <summary>+30 dias com imagem; +7 dias no cache negativo (INTEGRACOES §5).</summary>
    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow.AddDays(30);

    public static readonly TimeSpan Validade = TimeSpan.FromDays(30);
    public static readonly TimeSpan ValidadeNegativa = TimeSpan.FromDays(7);

    public bool Expirado(DateTime agora) => ExpiresAt <= agora;
}
