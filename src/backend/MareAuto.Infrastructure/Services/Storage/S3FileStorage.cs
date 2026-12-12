using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using MareAuto.Domain.Abstractions;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.Storage;

/// <summary>
/// <see cref="IFileStorage"/> em bucket compatível com S3 (INTEGRACOES §8): MinIO, Cloudflare R2,
/// Backblaze B2, AWS. Assinatura SigV4 feita à mão com <c>HttpClient</c> — de propósito: o AWS SDK
/// traria dezenas de pacotes para quatro operações (PUT, GET, HEAD, DELETE) e uma URL pré-assinada.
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
    private const string CorpoVazioSha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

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

    /// <summary>Monta a partir da configuração (<c>Storage:*</c>) ou devolve <c>null</c> quando falta algo.</summary>
    public static S3FileStorage? DaConfiguracao(IConfiguration cfg, IHttpClientFactory http)
    {
        if (!"S3".Equals(cfg["Storage:Provider"], StringComparison.OrdinalIgnoreCase)) return null;

        var endpoint = cfg["Storage:Endpoint"];
        var bucket = cfg["Storage:Bucket"];
        var access = cfg["Storage:AccessKey"];
        var secret = cfg["Storage:SecretKey"];
        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(bucket)
            || string.IsNullOrWhiteSpace(access) || string.IsNullOrWhiteSpace(secret)) return null;

        return new S3FileStorage(http, endpoint, bucket, cfg["Storage:Region"] ?? "us-east-1", access, secret);
    }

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
        Assinar(req, Sha256Hex(bytes));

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
            resp.Dispose();
            throw new InvalidOperationException($"O armazenamento S3 recusou a leitura ({(int)resp.StatusCode}).");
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
        var carimbo = agora.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);
        var dia = agora.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var escopo = $"{dia}/{_region}/{ServicoS3}/aws4_request";

        var uri = new Uri(Url(key));
        var query = string.Join('&',
            $"X-Amz-Algorithm=AWS4-HMAC-SHA256",
            $"X-Amz-Credential={Uri.EscapeDataString($"{_accessKey}/{escopo}")}",
            $"X-Amz-Date={carimbo}",
            $"X-Amz-Expires={(int)validade.TotalSeconds}",
            $"X-Amz-SignedHeaders=host");

        var canonica = string.Join('\n',
            "GET",
            CaminhoCanonico(uri),
            query,
            $"host:{uri.Host}{(uri.IsDefaultPort ? string.Empty : ":" + uri.Port)}\n",
            "host",
            "UNSIGNED-PAYLOAD");

        var paraAssinar = string.Join('\n', "AWS4-HMAC-SHA256", carimbo, escopo, Sha256Hex(Encoding.UTF8.GetBytes(canonica)));
        var assinatura = Hex(Hmac(ChaveDeAssinatura(dia), paraAssinar));

        return $"{uri.AbsoluteUri}?{query}&X-Amz-Signature={assinatura}";
    }

    /// <summary>No S3 a credencial da URL é a própria assinatura: não existe token local para validar.</summary>
    public bool ValidateAccessToken(string key, string? token) => false;

    // ───────────────────────── SigV4 (header) ─────────────────────────

    private void Assinar(HttpRequestMessage req, string corpoSha256)
    {
        var uri = req.RequestUri!;
        var agora = DateTime.UtcNow;
        var carimbo = agora.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);
        var dia = agora.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var escopo = $"{dia}/{_region}/{ServicoS3}/aws4_request";
        var host = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";

        req.Headers.TryAddWithoutValidation("x-amz-content-sha256", corpoSha256);
        req.Headers.TryAddWithoutValidation("x-amz-date", carimbo);
        req.Headers.Host = host;

        const string assinados = "host;x-amz-content-sha256;x-amz-date";
        var canonica = string.Join('\n',
            req.Method.Method,
            CaminhoCanonico(uri),
            string.Empty,
            $"host:{host}",
            $"x-amz-content-sha256:{corpoSha256}",
            $"x-amz-date:{carimbo}",
            string.Empty,
            assinados,
            corpoSha256);

        var paraAssinar = string.Join('\n', "AWS4-HMAC-SHA256", carimbo, escopo, Sha256Hex(Encoding.UTF8.GetBytes(canonica)));
        var assinatura = Hex(Hmac(ChaveDeAssinatura(dia), paraAssinar));

        req.Headers.TryAddWithoutValidation("Authorization",
            $"AWS4-HMAC-SHA256 Credential={_accessKey}/{escopo}, SignedHeaders={assinados}, Signature={assinatura}");
    }

    private byte[] ChaveDeAssinatura(string dia)
    {
        var k = Hmac(Encoding.UTF8.GetBytes("AWS4" + _secretKey), dia);
        k = Hmac(k, _region);
        k = Hmac(k, ServicoS3);
        return Hmac(k, "aws4_request");
    }

    /// <summary>Cada segmento do caminho codificado individualmente (a barra não é escapada).</summary>
    private static string CaminhoCanonico(Uri uri) =>
        "/" + string.Join('/', uri.AbsolutePath.TrimStart('/').Split('/').Select(Uri.EscapeDataString));

    private string Url(string key) => $"{_endpoint}/{_bucket}/{key}";

    private static void Validar(string key)
    {
        if (!LocalFileStorage.ChaveValida(key))
            throw new ArgumentException("Chave de arquivo inválida.", nameof(key));
    }

    private static string TipoValido(string? contentType) =>
        string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType;

    private static byte[] Hmac(byte[] chave, string dados) =>
        HMACSHA256.HashData(chave, Encoding.UTF8.GetBytes(dados));

    private static string Sha256Hex(byte[] dados) => Hex(SHA256.HashData(dados));

    private static string Hex(byte[] dados) => Convert.ToHexStringLower(dados);
}
