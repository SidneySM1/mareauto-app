using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Vehicles.Images;

/// <summary>
/// Prévia do modelo pela API <c>pageimages</c> da Wikipedia (contrato medido em APIS-EXTERNAS §3).
/// É o coração do pedido do dono: ao escolher o modelo, aparecer a FOTO do carro.
///
/// Busca em cascata, sempre por <c>{Marca} {Família}</c> (nunca o nome FIPE completo, que não existe
/// como página):
/// 1. pt: <c>action=query&amp;prop=pageimages&amp;piprop=thumbnail|original&amp;pithumbsize=800&amp;titles=…&amp;redirects=1</c>
/// 2. en por busca (<c>generator=search</c>) com marca + família + ano — acha a geração certa
/// 3. en por busca só com marca + família, e por fim só a primeira palavra do modelo
///
/// O thumbnail é BAIXADO para <c>vehicle-images/{marca}/{familia}.jpg</c> via <see cref="IFileStorage"/>
/// e a URL da Wikimedia nunca sai do backend (CONTEXTO §4.6: o front não fala com CDN de terceiro).
/// Cache de 30 dias em <see cref="VehicleModelImage"/> (global, sem tenant) e cache NEGATIVO de 7 dias
/// quando não há imagem — assim um modelo sem página não vira uma chamada por clique.
/// </summary>
public sealed class WikipediaImageProvider : IVehicleImageProvider
{
    public const string UserAgentPadrao = "MareAuto/1.0 (contato@mareauto.local)";
    public const string HttpClientName = "wikipedia";
    public const string PrefixoStorage = "vehicle-images";

    private const int MaxBytes = 3 * 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Uma busca por modelo de cada vez no processo: evita baixar a mesma foto N vezes.</summary>
    private static readonly SemaphoreSlim Porta = new(1, 1);

    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _http;
    private readonly IFileStorage _storage;
    private readonly ILogger<WikipediaImageProvider> _log;

    public WikipediaImageProvider(AppDbContext db, IHttpClientFactory http, IFileStorage storage, ILogger<WikipediaImageProvider> log)
    {
        _db = db;
        _http = http;
        _storage = storage;
        _log = log;
    }

    /// <summary>Sem chave: sempre disponível (INTEGRACOES §5).</summary>
    public bool IsConfigured(Guid tenantId) => true;

    public async Task<VehicleImageResult?> GetAsync(string brand, string modelFamily, int? year, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(modelFamily)) return null;

        var marca = brand.Trim();
        var familia = modelFamily.Trim();

        var linha = await BuscarLinhaAsync(marca, familia, ct);
        if (linha is not null && !linha.Expirado(DateTime.UtcNow))
            return Converter(linha);

        await Porta.WaitAsync(ct);
        try
        {
            // Outra requisição pode ter resolvido enquanto esperávamos.
            linha = await BuscarLinhaAsync(marca, familia, ct);
            if (linha is not null && !linha.Expirado(DateTime.UtcNow))
                return Converter(linha);

            var achado = await ProcurarNaWikipediaAsync(marca, familia, year, ct);
            var agora = DateTime.UtcNow;

            string? chave = null;
            string? contentType = null;
            if (achado is not null)
            {
                var baixado = await BaixarAsync(achado.Url, marca, familia, ct);
                chave = baixado?.Chave;
                contentType = baixado?.ContentType;
            }

            linha ??= new VehicleModelImage { Brand = marca, ModelFamily = familia };
            if (_db.Entry(linha).State == EntityState.Detached) _db.VehicleModelImages.Add(linha);

            linha.SourceUrl = achado?.Url;
            linha.Title = achado?.Title;
            linha.Source = "wikipedia";
            linha.StorageKey = chave;
            linha.ContentType = contentType;
            linha.Width = achado?.Width;
            linha.Height = achado?.Height;
            linha.FetchedAt = agora;
            linha.ExpiresAt = agora.Add(chave is null ? VehicleModelImage.ValidadeNegativa : VehicleModelImage.Validade);

            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                _log.LogDebug(ex, "Cache de prévia não gravado para {Marca} {Familia}.", marca, familia);
            }

            return Converter(linha);
        }
        finally
        {
            Porta.Release();
        }
    }

    /// <summary>
    /// Esquece a linha de UM modelo. Ver o porquê em <see cref="IVehicleImageProvider.EsquecerAsync"/>.
    /// </summary>
    public async Task EsquecerAsync(string brand, string modelFamily, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(modelFamily)) return;

        // MESMA normalização do `GetAsync` — `Trim()`, nada mais. Normalizar diferente aqui faria o
        // `BuscarLinhaAsync` não achar a linha, e o esquecimento viraria silêncio.
        var marca = brand.Trim();
        var familia = modelFamily.Trim();

        var linha = await BuscarLinhaAsync(marca, familia, ct);
        if (linha is null) return;

        _db.VehicleModelImages.Remove(linha);
        try
        {
            await _db.SaveChangesAsync(ct);
            _log.LogInformation(
                "Prévia de {Marca} {Familia} esquecida: o arquivo {Chave} não está mais no armazenamento. " +
                "A próxima consulta rebusca na fonte.", marca, familia, linha.StorageKey);
        }
        catch (DbUpdateException ex)
        {
            // Duas requisições podem esquecer a mesma linha ao mesmo tempo — a segunda não tem o que
            // fazer, e isso não é erro: o objetivo (a linha não existir) foi alcançado.
            _log.LogDebug(ex, "Linha de prévia de {Marca} {Familia} já havia sido removida.", marca, familia);
        }
    }

    public async Task<int> ClearCacheAsync(CancellationToken ct)
    {
        var linhas = await _db.VehicleModelImages.ToListAsync(ct);
        foreach (var l in linhas)
        {
            if (l.StorageKey is not null)
            {
                try { await _storage.DeleteAsync(l.StorageKey, ct); }
                catch (Exception ex) { _log.LogDebug(ex, "Arquivo de prévia {Chave} não apagado.", l.StorageKey); }
            }
        }
        _db.VehicleModelImages.RemoveRange(linhas);
        await _db.SaveChangesAsync(ct);
        return linhas.Count;
    }

    /// <summary>A linha de cache, se existir (tabela global: sem recorte por tenant).</summary>
    private Task<VehicleModelImage?> BuscarLinhaAsync(string marca, string familia, CancellationToken ct) =>
        _db.VehicleModelImages.FirstOrDefaultAsync(i => i.Brand == marca && i.ModelFamily == familia, ct);

    private static VehicleImageResult? Converter(VehicleModelImage l) =>
        l.StorageKey is null
            ? null
            : new VehicleImageResult(l.StorageKey, l.ContentType ?? "image/jpeg", l.Source, l.Title, l.Width, l.Height);

    // ───────────────────────── Wikipedia ─────────────────────────

    internal sealed record Achado(string Url, string? Title, int? Width, int? Height);

    private async Task<Achado?> ProcurarNaWikipediaAsync(string marca, string familia, int? ano, CancellationToken ct)
    {
        var titulo = $"{marca} {familia}";
        var primeira = ModelFamily.PrimeiraPalavra(familia);

        // 1) pt pelo título exato (com redirects: "Honda Civic" resolve sozinho).
        var achado = await TituloAsync("pt", titulo, ct);
        if (achado is not null) return achado;

        // 2) en por busca com o ano: encontra a geração ("Honda Civic (eighth generation)").
        if (ano is not null)
        {
            achado = await BuscaAsync("en", $"{titulo} {ano}", marca, familia, ct);
            if (achado is not null) return achado;
        }

        // 3) en por busca sem ano e, por fim, só a primeira palavra do modelo
        //    (família composta como "208 Griffe" não tem página; "Peugeot 208" tem).
        achado = await BuscaAsync("en", titulo, marca, familia, ct);
        if (achado is not null) return achado;

        if (!string.Equals(primeira, familia, StringComparison.OrdinalIgnoreCase) && primeira.Length > 0)
        {
            achado = await TituloAsync("pt", $"{marca} {primeira}", ct)
                     ?? await BuscaAsync("en", $"{marca} {primeira}", marca, primeira, ct);
            if (achado is not null) return achado;
        }

        _log.LogInformation("Sem prévia na Wikipedia para {Marca} {Familia}.", marca, familia);
        return null;
    }

    private async Task<Achado?> TituloAsync(string idioma, string titulo, CancellationToken ct)
    {
        var url = $"https://{idioma}.wikipedia.org/w/api.php?action=query&prop=pageimages&piprop=thumbnail%7Coriginal" +
                  $"&pithumbsize=800&titles={Uri.EscapeDataString(titulo)}&format=json&redirects=1";
        var paginas = await PaginasAsync(url, ct);
        return paginas.Select(Primeiro).FirstOrDefault(a => a is not null);
    }

    private async Task<Achado?> BuscaAsync(string idioma, string busca, string marca, string familia, CancellationToken ct)
    {
        var url = $"https://{idioma}.wikipedia.org/w/api.php?action=query&generator=search" +
                  $"&gsrsearch={Uri.EscapeDataString(busca)}&gsrlimit=3&prop=pageimages&piprop=thumbnail" +
                  $"&pithumbsize=800&format=json";
        var paginas = await PaginasAsync(url, ct);

        // Só aceita página cujo título fale do carro: a busca livre devolve coisas como
        // "Honda" (a empresa) ou um piloto de F1 com o mesmo nome.
        var marcaN = ModelFamily.SemAcento(marca);
        var familiaN = ModelFamily.SemAcento(familia);
        foreach (var pagina in paginas)
        {
            var achado = Primeiro(pagina);
            if (achado is null) continue;
            var t = ModelFamily.SemAcento(achado.Title);
            if (t.Contains(familiaN, StringComparison.Ordinal) || t.Contains(marcaN, StringComparison.Ordinal))
                return achado;
        }
        return null;
    }

    private async Task<List<Pagina>> PaginasAsync(string url, CancellationToken ct)
    {
        try
        {
            var cliente = _http.CreateClient(HttpClientName);
            using var resposta = await cliente.GetAsync(url, ct);
            if (!resposta.IsSuccessStatusCode)
            {
                _log.LogWarning("Wikipedia respondeu {Status}.", (int)resposta.StatusCode);
                return [];
            }

            var corpo = await resposta.Content.ReadAsStringAsync(ct);
            var resultado = JsonSerializer.Deserialize<RespostaWiki>(corpo, Json);
            var paginas = resultado?.Query?.Pages;
            if (paginas is null) return [];

            // "pages" é um objeto cujas chaves são ids; quando a página não existe o id é negativo.
            return paginas.Where(p => !p.Key.StartsWith('-')).Select(p => p.Value).ToList();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Consulta à Wikipedia falhou.");
            return [];
        }
    }

    private static Achado? Primeiro(Pagina p)
    {
        var fonte = p.Thumbnail?.Source ?? p.Original?.Source;
        if (string.IsNullOrWhiteSpace(fonte)) return null;
        return new Achado(fonte, p.Title, p.Thumbnail?.Width, p.Thumbnail?.Height);
    }

    // ───────────────────────── download + disco ─────────────────────────

    private async Task<(string Chave, string ContentType)?> BaixarAsync(string url, string marca, string familia, CancellationToken ct)
    {
        try
        {
            var cliente = _http.CreateClient(HttpClientName);
            using var resposta = await cliente.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resposta.IsSuccessStatusCode) return null;

            var tipo = resposta.Content.Headers.ContentType?.MediaType ?? "image/jpeg";
            if (!tipo.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) return null;
            if (resposta.Content.Headers.ContentLength is > MaxBytes) return null;

            await using var origem = await resposta.Content.ReadAsStreamAsync(ct);
            using var memoria = new MemoryStream();
            await origem.CopyToAsync(memoria, ct);
            if (memoria.Length == 0 || memoria.Length > MaxBytes) return null;
            memoria.Position = 0;

            var chave = ChaveDe(marca, familia, Extensao(tipo));
            await _storage.SaveAsync(chave, tipo, memoria, ct);
            return (chave, tipo);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Download da prévia de {Marca} {Familia} falhou.", marca, familia);
            return null;
        }
    }

    /// <summary>
    /// <c>vehicle-images/{marca}/{familia}.jpg</c> — segmentos só com <c>[A-Za-z0-9._-]</c>, como exige
    /// o <see cref="IFileStorage"/>, e marcados como cache público (<c>IFileStorage.EhChavePublica</c>).
    /// </summary>
    public static string ChaveDe(string marca, string familia, string extensao = ".jpg") =>
        $"{PrefixoStorage}/{Slug(marca)}/{Slug(familia)}{extensao}";

    internal static string Slug(string texto)
    {
        var limpo = ModelFamily.SemAcento(texto);
        var sb = new System.Text.StringBuilder(limpo.Length);
        var hifen = false;
        foreach (var c in limpo)
        {
            if (char.IsAsciiLetterOrDigit(c)) { sb.Append(c); hifen = false; }
            else if (!hifen && sb.Length > 0) { sb.Append('-'); hifen = true; }
        }
        var s = sb.ToString().Trim('-');
        if (s.Length == 0) s = "modelo";
        return s.Length <= 60 ? s : s[..60].Trim('-');
    }

    private static string Extensao(string contentType) => contentType.ToLowerInvariant() switch
    {
        "image/png" => ".png",
        "image/webp" => ".webp",
        "image/gif" => ".gif",
        "image/svg+xml" => ".svg",
        _ => ".jpg",
    };

    private sealed record RespostaWiki(QueryWiki? Query);
    private sealed record QueryWiki(Dictionary<string, Pagina>? Pages);
    private sealed record Pagina(string? Title, Miniatura? Thumbnail, Miniatura? Original);
    private sealed record Miniatura(string? Source, int? Width, int? Height);
}
