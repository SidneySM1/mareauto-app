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

    /// <summary>
    /// Esquece a linha de cache de UM modelo, para a próxima chamada rebuscar na fonte.
    /// </summary>
    /// <remarks>
    /// Existe por causa de um defeito real, em 13/12/2026: ao trocar o armazenamento de disco para
    /// S3, as linhas continuaram apontando para chaves que só existiam no volume antigo. O sistema
    /// não tinha como saber que a foto sumiu — ele confia na linha — e TODO carro que já tinha foto
    /// ficou sem, até alguém rodar um DELETE na tabela à mão.
    ///
    /// Quem descobre que o arquivo sumiu é quem tenta ABRIR (o endpoint da imagem), não quem
    /// consulta o cache. Por isso a invalidação é um método público e não uma checagem dentro do
    /// <see cref="GetAsync"/>: conferir a existência do arquivo a cada consulta custaria uma ida ao
    /// armazenamento em toda listagem de veículo, para um caso que acontece uma vez por migração.
    ///
    /// NÃO apaga o arquivo: ele pode não existir (é esse o caso) ou estar sendo servido de outro
    /// lugar. Só esquece o que sabíamos.
    /// </remarks>
    Task EsquecerAsync(string brand, string modelFamily, CancellationToken ct);
}

/// <summary>Imagem já em disco: <see cref="StorageKey"/> abre via <see cref="IFileStorage.OpenAsync"/>.</summary>
public sealed record VehicleImageResult(
    string StorageKey,
    string ContentType,
    string Source,
    string? Title,
    int? Width,
    int? Height);
