namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Armazenamento de arquivos (INTEGRACOES §8). Chaves são caminhos relativos com segmentos
/// <c>[a-zA-Z0-9._-]</c>: <c>tenants/{tenantId}/{escopo}/…</c> para dado de oficina e
/// <c>vehicle-images/…</c>, <c>brand-logos/…</c> para caches globais sem dado de cliente.
/// Fase 0: <c>LocalFileStorage</c> em <c>Storage:Root</c>; o módulo <c>integracoes</c> adiciona S3.
/// </summary>
public interface IFileStorage
{
    /// <summary><c>Local</c> ou <c>S3</c>.</summary>
    string Provider { get; }

    Task<StoredFile> SaveAsync(string key, string contentType, Stream content, CancellationToken ct);

    /// <summary><c>null</c> quando a chave não existe.</summary>
    Task<FileContent?> OpenAsync(string key, CancellationToken ct);

    Task<bool> ExistsAsync(string key, CancellationToken ct);

    Task DeleteAsync(string key, CancellationToken ct);

    /// <summary>
    /// URL para o cliente/uazapi baixar. Local: <c>/api/arquivos/{key}?t=…</c> com token assinado
    /// (padrão 1 h); S3: URL pré-assinada. <paramref name="ttl"/> nulo = padrão do provedor.
    /// </summary>
    string GetUrl(string key, TimeSpan? ttl = null);

    /// <summary>Valida o <c>t</c> de <see cref="GetUrl"/> (só faz sentido no provedor Local).</summary>
    bool ValidateAccessToken(string key, string? token);

    /// <summary>Monta chave para arquivo de oficina: <c>tenants/{tenantId}/{escopo}/{yyyy}/{MM}/{id}{ext}</c>.</summary>
    static string NovaChave(Guid tenantId, string escopo, string nomeOriginal, Guid? id = null)
    {
        var ext = Path.GetExtension(nomeOriginal).ToLowerInvariant();
        if (ext.Length > 10 || ext.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '.')) ext = string.Empty;
        var agora = DateTime.UtcNow;
        var escopoLimpo = new string(escopo.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_').ToArray());
        if (escopoLimpo.Length == 0) escopoLimpo = "uploads";
        return $"tenants/{tenantId:N}/{escopoLimpo}/{agora:yyyy}/{agora:MM}/{(id ?? Guid.CreateVersion7()):N}{ext}";
    }

    /// <summary>
    /// Verdadeiro para arquivos servíveis sem autenticação, porque não contêm dado de cliente:
    /// os caches globais de imagem e, por tenant, apenas o LOGO da oficina.
    /// </summary>
    /// <remarks>
    /// O logo entrou porque toda página pública mostra a marca da oficina — aprovação de orçamento,
    /// acompanhamento da OS, pesquisa de satisfação, opt-out. Um <c>&lt;img src&gt;</c> não manda
    /// cabeçalho de autorização, e a URL assinada de 1 h expira enquanto o link do cliente continua
    /// valendo por dias, então o logo simplesmente não carregava. É o nome e a marca de quem está
    /// mandando a mensagem: já é público por definição, ao contrário de foto de veículo, anexo de OS
    /// ou assinatura, que ficam de fora e seguem exigindo token.
    /// </remarks>
    static bool EhChavePublica(string key) =>
        key.StartsWith("vehicle-images/", StringComparison.Ordinal) ||
        key.StartsWith("brand-logos/", StringComparison.Ordinal) ||
        EhLogoDeTenant(key);

    /// <summary>`tenants/{id}/logo/…` — o escopo que <see cref="NovaChave"/> gera para o logo.</summary>
    private static bool EhLogoDeTenant(string key)
    {
        if (TenantDaChave(key) is null) return false;
        var depoisDoTenant = key.IndexOf('/', 8);
        return depoisDoTenant > 0 && key.AsSpan(depoisDoTenant + 1).StartsWith("logo/", StringComparison.Ordinal);
    }

    /// <summary>Extrai o tenant de uma chave <c>tenants/{tenantId}/…</c>; <c>null</c> para chaves globais.</summary>
    static Guid? TenantDaChave(string key)
    {
        if (!key.StartsWith("tenants/", StringComparison.Ordinal)) return null;
        var fim = key.IndexOf('/', 8);
        if (fim < 0) return null;
        return Guid.TryParseExact(key[8..fim], "N", out var id) ? id : null;
    }
}

public sealed record StoredFile(string Key, string Url, string ContentType, long SizeBytes);

/// <summary>Conteúdo aberto para leitura; quem abre fecha o <see cref="Content"/>.</summary>
public sealed record FileContent(Stream Content, string ContentType, long Length, string FileName) : IDisposable
{
    public void Dispose() => Content.Dispose();
}
