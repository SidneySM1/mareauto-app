using System.Security.Cryptography;
using System.Text;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace MareAuto.Infrastructure.Services.Storage;

/// <summary>
/// <see cref="IFileStorage"/> em disco (INTEGRACOES §8, provedor <c>Local</c>): raiz <c>Storage:Root</c>
/// (padrão <c>storage/</c>, relativo ao ContentRoot; volume no Docker), subpastas por tenant em
/// <c>tenants/{tenantId}/…</c>. A URL servida é <c>GET /api/arquivos/{key}?t=</c> com token HMAC
/// de 1 h (<c>exp.assinatura</c>), para a uazapi e o navegador baixarem sem Authorization.
/// O módulo <c>integracoes</c> adiciona <c>S3FileStorage</c> e escolhe pelo <c>IntegrationSetting(storage)</c>.
/// </summary>
public sealed class LocalFileStorage : IFileStorage
{
    public const string RotaBase = "/api/arquivos/";

    private readonly string _raiz;
    private readonly string _urlBase;
    private readonly byte[] _chaveAssinatura;
    private readonly TimeSpan _ttlPadrao = TimeSpan.FromHours(1);

    public LocalFileStorage(IConfiguration cfg, IHostEnvironment? env = null)
    {
        var raiz = cfg["Storage:Root"];
        if (string.IsNullOrWhiteSpace(raiz)) raiz = "storage";
        _raiz = Path.IsPathRooted(raiz) ? raiz : Path.GetFullPath(raiz, env?.ContentRootPath ?? Directory.GetCurrentDirectory());
        _urlBase = (cfg["Storage:PublicBaseUrl"] ?? string.Empty).TrimEnd('/');

        // Vazio conta como ausente (ver PublicLinkTokens): `??` sozinho deixaria passar string vazia.
        var segredo = Primeiro(cfg["Storage:UrlSecret"], cfg["Encryption:Key"], cfg["Jwt:Secret"])
            ?? throw new InvalidOperationException("Defina Encryption:Key (ou Storage:UrlSecret) para assinar URLs de arquivo.");
        _chaveAssinatura = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(segredo), 32,
            salt: "mare-auto-storage-url"u8.ToArray(), info: "hmac"u8.ToArray());
    }

    /// <summary>O primeiro valor realmente preenchido; vazio conta como ausente.</summary>
    private static string? Primeiro(params string?[] valores) =>
        valores.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    public string Provider => "Local";

    public string Raiz => _raiz;

    public async Task<StoredFile> SaveAsync(string key, string contentType, Stream content, CancellationToken ct)
    {
        var caminho = CaminhoDe(key);
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);

        var temporario = caminho + ".tmp";
        long tamanho;
        await using (var fs = new FileStream(temporario, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true))
        {
            await content.CopyToAsync(fs, ct);
            tamanho = fs.Length;
        }
        File.Move(temporario, caminho, overwrite: true);
        await File.WriteAllTextAsync(caminho + ".meta", contentType, ct);

        return new StoredFile(key, GetUrl(key), contentType, tamanho);
    }

    public Task<FileContent?> OpenAsync(string key, CancellationToken ct)
    {
        var caminho = CaminhoDe(key);
        if (!File.Exists(caminho)) return Task.FromResult<FileContent?>(null);

        var meta = caminho + ".meta";
        var contentType = File.Exists(meta) ? File.ReadAllText(meta).Trim() : TipoPelaExtensao(caminho);
        var fs = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        return Task.FromResult<FileContent?>(new FileContent(fs, contentType, fs.Length, Path.GetFileName(caminho)));
    }

    public Task<bool> ExistsAsync(string key, CancellationToken ct) =>
        Task.FromResult(File.Exists(CaminhoDe(key)));

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        var caminho = CaminhoDe(key);
        if (File.Exists(caminho)) File.Delete(caminho);
        if (File.Exists(caminho + ".meta")) File.Delete(caminho + ".meta");
        return Task.CompletedTask;
    }

    public string GetUrl(string key, TimeSpan? ttl = null)
    {
        ValidarChave(key);
        var exp = DateTimeOffset.UtcNow.Add(ttl ?? _ttlPadrao).ToUnixTimeSeconds();
        return $"{_urlBase}{RotaBase}{key}?t={exp}.{Assinar(key, exp)}";
    }

    public bool ValidateAccessToken(string key, string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || !ChaveValida(key)) return false;
        var ponto = token.IndexOf('.');
        if (ponto <= 0) return false;
        if (!long.TryParse(token.AsSpan(0, ponto), out var exp)) return false;
        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > exp) return false;

        var esperado = Encoding.ASCII.GetBytes(Assinar(key, exp));
        var recebido = Encoding.ASCII.GetBytes(token[(ponto + 1)..]);
        return esperado.Length == recebido.Length && CryptographicOperations.FixedTimeEquals(esperado, recebido);
    }

    private string Assinar(string key, long exp) =>
        Base64Url.Encode(HMACSHA256.HashData(_chaveAssinatura, Encoding.UTF8.GetBytes($"{key}|{exp}")).AsSpan(0, 20));

    private string CaminhoDe(string key)
    {
        ValidarChave(key);
        var completo = Path.GetFullPath(Path.Combine(_raiz, key.Replace('/', Path.DirectorySeparatorChar)));
        if (!completo.StartsWith(_raiz, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Chave de arquivo fora da raiz de armazenamento.", nameof(key));
        return completo;
    }

    /// <summary>Segmentos <c>[A-Za-z0-9._-]</c> separados por <c>/</c>, sem <c>..</c>, sem começar com <c>/</c>.</summary>
    public static bool ChaveValida(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 300) return false;
        if (key.StartsWith('/') || key.EndsWith('/')) return false;
        foreach (var seg in key.Split('/'))
        {
            if (seg.Length == 0 || seg is "." or "..") return false;
            if (seg.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) || seg.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) return false;
            foreach (var c in seg)
                if (!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-')) return false;
        }
        return true;
    }

    private static void ValidarChave(string key)
    {
        if (!ChaveValida(key)) throw new ArgumentException("Chave de arquivo inválida.", nameof(key));
    }

    public static string TipoPelaExtensao(string nome) => Path.GetExtension(nome).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".svg" => "image/svg+xml",
        ".pdf" => "application/pdf",
        ".csv" => "text/csv",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".mp4" => "video/mp4",
        ".json" => "application/json",
        ".txt" => "text/plain",
        _ => "application/octet-stream",
    };
}
