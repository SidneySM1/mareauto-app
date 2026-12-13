namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Armazenamento de arquivos (INTEGRACOES §8). Chaves são caminhos relativos com segmentos
/// <c>[a-zA-Z0-9._-]</c>: <c>tenants/{tenantId}/{escopo}/…</c> para dado de oficina e
/// <c>vehicle-images/…</c>, <c>brand-logos/…</c> para caches globais sem dado de cliente.
///
/// <para>
/// <b>Arquitetura da chave</b> — dois níveis, e cada um resolve um problema diferente:
/// <list type="number">
///   <item>
///     <c>tenants/{tenantId:N}/</c> isola a OFICINA. É o que permite um bucket só para a
///     plataforma: o prefixo separa, e <see cref="TenantDaChave"/> é o que o download confere
///     antes de servir um arquivo a um usuário autenticado.
///   </item>
///   <item>
///     <c>{escopo}/</c> separa o DOMÍNIO, e sai do catálogo fechado
///     <see cref="EscoposDeArquivo"/> — não de texto que chegou na requisição. Cada escopo declara
///     se é público e se particiona por <c>{yyyy}/{MM}</c>.
///   </item>
/// </list>
/// </para>
///
/// <para>
/// O provedor concreto vem do AMBIENTE (<c>Aws__*</c>): com credencial e bucket, S3; sem,
/// <c>LocalFileStorage</c> em <c>Storage:Root</c>. Não é configuração de oficina.
/// </para>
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

    /// <summary>
    /// Monta chave para arquivo de oficina: <c>tenants/{tenantId}/{escopo}/[{yyyy}/{MM}/]{id}{ext}</c>.
    /// O <c>{yyyy}/{MM}</c> entra só nos escopos que acumulam — ver <see cref="EscopoDeArquivo.PorMes"/>.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="escopo"/> fora de <see cref="EscoposDeArquivo.Todos"/>. É de propósito, e é a
    /// razão de o catálogo existir: antes qualquer texto virava pasta nova no bucket, sem erro
    /// nenhum. Quem chama com escopo do catálogo (constantes de <see cref="EscoposDeArquivo"/>)
    /// nunca vê esta exceção; o upload de <c>/api/arquivos</c> confere antes e responde 400.
    /// </exception>
    static string NovaChave(Guid tenantId, string escopo, string nomeOriginal, Guid? id = null)
    {
        var definicao = EscoposDeArquivo.Obter(escopo)
            ?? throw new ArgumentException(
                $"Escopo de armazenamento desconhecido: '{escopo}'. Use um de: {EscoposDeArquivo.NomesAceitos}.",
                nameof(escopo));

        var ext = Path.GetExtension(nomeOriginal).ToLowerInvariant();
        if (ext.Length > 10 || ext.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '.')) ext = string.Empty;

        var agora = DateTime.UtcNow;
        var particao = definicao.PorMes ? $"{agora:yyyy}/{agora:MM}/" : string.Empty;
        return $"tenants/{tenantId:N}/{definicao.Nome}/{particao}{(id ?? Guid.CreateVersion7()):N}{ext}";
    }

    /// <summary>
    /// Verdadeiro para arquivos servíveis sem autenticação, porque não contêm dado de cliente:
    /// os caches globais de imagem e, por tenant, apenas o LOGO da oficina.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Quem é público é DECLARAÇÃO DO CATÁLOGO (<see cref="EscopoDeArquivo.Publico"/>), não regra
    /// escrita aqui dentro. Antes o logo era um caso especial escondido nesta função, e ninguém que
    /// criasse pasta nova tinha como saber que existia essa porta.
    /// </para>
    /// <para>
    /// O logo entrou porque toda página pública mostra a marca da oficina — aprovação de orçamento,
    /// acompanhamento da OS, pesquisa de satisfação, opt-out —, e a capa da vitrine pelo mesmo
    /// motivo. Um <c>&lt;img src&gt;</c> não manda cabeçalho de autorização, e a URL assinada de 1 h
    /// expira enquanto o link do cliente continua valendo por dias, então a imagem simplesmente não
    /// carregava. São o nome e a fachada de quem está mandando a mensagem: já públicos por
    /// definição, ao contrário de foto de veículo, anexo de OS ou assinatura, que ficam de fora e
    /// seguem exigindo token.
    /// </para>
    /// </remarks>
    static bool EhChavePublica(string key) =>
        EscoposDeArquivo.EhPrefixoGlobalPublico(key) || EscopoDaChave(key)?.Publico == true;

    /// <summary>
    /// O escopo declarado na chave (<c>tenants/{tenantId}/{escopo}/…</c>), ou <c>null</c> para chave
    /// global, malformada ou de escopo fora do catálogo.
    /// </summary>
    /// <remarks>
    /// Lê pela POSIÇÃO, nunca por "contém": sem isso
    /// <c>tenants/{id}/os/logo/contrato.pdf</c> passaria por logo. E aceita chave antiga sem
    /// mudança: o escopo está no mesmo lugar com ou sem <c>{yyyy}/{MM}</c> depois.
    /// </remarks>
    static EscopoDeArquivo? EscopoDaChave(string key)
    {
        if (TenantDaChave(key) is null) return null;
        var inicio = key.IndexOf('/', 8) + 1;      // 8 = "tenants/"; +1 pula a barra do tenant
        if (inicio <= 0) return null;
        var fim = key.IndexOf('/', inicio);
        if (fim < 0) return null;                  // escopo sem arquivo depois: não é chave de arquivo
        return EscoposDeArquivo.Obter(key[inicio..fim]);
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
