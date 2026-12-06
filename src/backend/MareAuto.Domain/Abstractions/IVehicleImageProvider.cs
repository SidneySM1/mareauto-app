namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Prévia do modelo via Wikipedia <c>pageimages</c> (INTEGRACOES §5). Cache OBRIGATÓRIO em disco
/// (<c>vehicle-images/{brand}/{family}.jpg</c> via <see cref="IFileStorage"/>, 30 dias; cache negativo
/// 7 dias). A URL da Wikimedia nunca sai do backend — a imagem é servida por
/// <c>GET /api/vehicles/preview/imagem</c>.
/// </summary>
public interface IVehicleImageProvider
{
    bool IsConfigured(Guid tenantId);

    /// <summary><c>null</c> = sem imagem (endpoint responde 204 e o front usa a silhueta por categoria).</summary>
    Task<VehicleImageResult?> GetAsync(string brand, string modelFamily, int? year, CancellationToken ct);

    /// <summary>Apaga linhas de <c>VehicleModelImage</c> e arquivos (<c>POST /api/integracoes/imagens/limpar-cache</c>).</summary>
    Task<int> ClearCacheAsync(CancellationToken ct);
}

/// <summary>Imagem já em disco: <see cref="StorageKey"/> abre via <see cref="IFileStorage.OpenAsync"/>.</summary>
public sealed record VehicleImageResult(
    string StorageKey,
    string ContentType,
    string Source,
    string? Title,
    int? Width,
    int? Height);
