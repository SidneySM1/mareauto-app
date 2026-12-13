using System.Net;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Aws;

namespace MareAuto.Infrastructure.Services.Storage;

/// <summary>
/// <see cref="IFileStorage"/> em bucket compatível com S3 (INTEGRACOES §8): MinIO, Cloudflare R2,
/// Backblaze B2, AWS. Assinatura SigV4 feita à mão com <c>HttpClient</c> — de propósito: o AWS SDK
/// traria dezenas de pacotes para quatro operações (PUT, GET, HEAD, DELETE) e uma URL pré-assinada.
/// A mecânica da assinatura mora em <see cref="AssinaturaSigV4"/>, compartilhada com o SES.
///
/// Caminho de acesso: estilo path (<c>{endpoint}/{bucket}/{key}</c>), que é o que MinIO e R2 aceitam
/// sempre. <see cref="GetUrl"/> devolve URL pré-assinada (padrão 1 h; a mídia que vai para a uazapi
/// pede 7 dias, o máximo do SigV4).
/// </summary>
public sealed class S3FileStorage : IFileStorage
{
    public const string HttpClientName = "s3";
    public static readonly TimeSpan TtlPadrao = TimeSpan.FromHours(1);
    public static readonly TimeSpan TtlMaximo = TimeSpan.FromDays(7);

    private const string ServicoS3 = "s3";
    private const string CorpoVazioSha256 = AssinaturaSigV4.CorpoVazioSha256;

    private readonly IHttpClientFactory _http;
    private readonly string _endpoint;
    private readonly string _bucket;
    private readonly string _region;
    private readonly string _accessKey;
    private readonly string _secretKey;

    public S3FileStorage(IHttpClientFactory http, string endpoint, string bucket, string region, string accessKey, string secretKey)
    {
        if (string.IsNullOrWhiteSpace(endpoint)) throw new ArgumentException("Endpoint do S3 obrigatório.", nameof(endpoint));
        if (string.IsNullOrWhiteSpace(bucket)) throw new ArgumentException("Bucket do S3 obrigatório.", nameof(bucket));

        _http = http;
        _endpoint = endpoint.TrimEnd('/');
        _bucket = bucket.Trim();
        _region = string.IsNullOrWhiteSpace(region) ? "us-east-1" : region.Trim();
        _accessKey = accessKey;
        _secretKey = secretKey;
    }

    // Não existe mais um `DaConfiguracao(IConfiguration)` aqui: quem monta este objeto é o
    // `ArmazenamentoDoAmbiente`, a partir da `ConfiguracaoDaAws` (`Aws__*`). Havia uma fábrica que
    // lia `Storage:Provider`/`Storage:Bucket`/`Storage:AccessKey`, e com ela o bucket tinha duas
    // fontes de verdade — a do ambiente e a do card de Integrações, que gravava no banco.

    public string Provider => "S3";

    public async Task<StoredFile> SaveAsync(string key, string contentType, Stream content, CancellationToken ct)
    {
        Validar(key);

        // Buffer em memória: o SigV4 exige o SHA-256 do corpo, que precisa do conteúdo inteiro.
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();

        using var req = new HttpRequestMessage(HttpMethod.Put, Url(key))
        {
            Content = new ByteArrayContent(bytes),
        };
        req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(TipoValido(contentType));
        Assinar(req, AssinaturaSigV4.Sha256Hex(bytes));

        using var resp = await _http.CreateClient(HttpClientName).SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"O armazenamento S3 recusou o upload ({(int)resp.StatusCode}).");

        return new StoredFile(key, GetUrl(key), contentType, bytes.Length);
    }

    public async Task<FileContent?> OpenAsync(string key, CancellationToken ct)
    {
        Validar(key);
        using var req = new HttpRequestMessage(HttpMethod.Get, Url(key));
        Assinar(req, CorpoVazioSha256);

        var resp = await _http.CreateClient(HttpClientName).SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (resp.StatusCode == HttpStatusCode.NotFound) { resp.Dispose(); return null; }
        if (!resp.IsSuccessStatusCode)
        {
            var status = resp.StatusCode;
            resp.Dispose();

            // O 403 em LEITURA quase nunca é o que parece, e custou meia hora em 13/12/2026: quando a
            // política NÃO tem `s3:ListBucket`, o S3 responde 403 — e não 404 — para objeto que não
            // existe. É deliberado, para não revelar se a chave existe. O efeito é que todo "não tenho
            // esse arquivo" vira exceção, e quem lê o log vai conferir a permissão de LEITURA, que
            // está lá e está certa.
            //
            // `s3:ListBucket` é no ARN DO BUCKET (`arn:aws:s3:::bucket`), sem `/*`: é permissão sobre
            // o bucket, não sobre o objeto, e é por isso que escapa de quem monta a política pensando
            // só em ler e gravar arquivo.
            var dica = status == HttpStatusCode.Forbidden
                ? " Se a chave simplesmente não existe, este 403 é sintoma de `s3:ListBucket` faltando"
                  + " na política — o S3 esconde o 404 de quem não pode listar o bucket."
                : string.Empty;

            throw new InvalidOperationException(
                $"O armazenamento S3 recusou a leitura de '{key}' ({(int)status}).{dica}");
        }

        var stream = await resp.Content.ReadAsStreamAsync(ct);
        var tipo = resp.Content.Headers.ContentType?.ToString() ?? LocalFileStorage.TipoPelaExtensao(key);
        var tamanho = resp.Content.Headers.ContentLength ?? 0;
        return new FileContent(stream, tipo, tamanho, Path.GetFileName(key));
    }

    public async Task<bool> ExistsAsync(string key, CancellationToken ct)
    {
        Validar(key);
        using var req = new HttpRequestMessage(HttpMethod.Head, Url(key));
        Assinar(req, CorpoVazioSha256);
        using var resp = await _http.CreateClient(HttpClientName).SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task DeleteAsync(string key, CancellationToken ct)
    {
        Validar(key);
        using var req = new HttpRequestMessage(HttpMethod.Delete, Url(key));
        Assinar(req, CorpoVazioSha256);
        using var resp = await _http.CreateClient(HttpClientName).SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode && resp.StatusCode != HttpStatusCode.NotFound)
            throw new InvalidOperationException($"O armazenamento S3 recusou a exclusão ({(int)resp.StatusCode}).");
    }

    /// <summary>URL pré-assinada (SigV4 por query string). Sem estado: dá para gerar em lote.</summary>
    public string GetUrl(string key, TimeSpan? ttl = null)
    {
        Validar(key);
        var validade = ttl ?? TtlPadrao;
        if (validade > TtlMaximo) validade = TtlMaximo;

        var agora = DateTime.UtcNow;
        var carimbo = AssinaturaSigV4.Carimbo(agora);
        var dia = AssinaturaSigV4.Dia(agora);
        var escopo = AssinaturaSigV4.Escopo(dia, _region, ServicoS3);

        var uri = new Uri(Url(key));
        var query = string.Join('&',
            $"X-Amz-Algorithm=AWS4-HMAC-SHA256",
            $"X-Amz-Credential={Uri.EscapeDataString($"{_accessKey}/{escopo}")}",
            $"X-Amz-Date={carimbo}",
            $"X-Amz-Expires={(int)validade.TotalSeconds}",
            $"X-Amz-SignedHeaders=host");

        var canonica = string.Join('\n',
            "GET",
            AssinaturaSigV4.CaminhoCanonico(uri),
            query,
            $"host:{uri.Host}{(uri.IsDefaultPort ? string.Empty : ":" + uri.Port)}\n",
            "host",
            "UNSIGNED-PAYLOAD");

        var assinatura = AssinaturaSigV4.Assinar(canonica, carimbo, escopo, dia, _region, ServicoS3, _secretKey);

        return $"{uri.AbsoluteUri}?{query}&X-Amz-Signature={assinatura}";
    }

    /// <summary>No S3 a credencial da URL é a própria assinatura: não existe token local para validar.</summary>
    public bool ValidateAccessToken(string key, string? token) => false;

    // ───────────────────────── SigV4 (header) ─────────────────────────

    private void Assinar(HttpRequestMessage req, string corpoSha256) =>
        AssinaturaSigV4.AssinarComCabecalho(req, corpoSha256, ServicoS3, _region, _accessKey, _secretKey);

    private string Url(string key) => $"{_endpoint}/{_bucket}/{key}";

    private static void Validar(string key)
    {
        if (!LocalFileStorage.ChaveValida(key))
            throw new ArgumentException("Chave de arquivo inválida.", nameof(key));
    }

    private static string TipoValido(string? contentType) =>
        string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType;
}
