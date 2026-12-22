using System.Text;
using MareAuto.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Vehicles.Logos;

/// <summary>
/// Bandeira (logo) da marca — INTEGRACOES §6 e APIS-EXTERNAS §4. Cadeia de três degraus, nesta ordem:
/// 1. SimpleIcons (<c>https://cdn.simpleicons.org/{slug}</c>) — só para os 40 slugs CONFIRMADOS;
/// 2. arquivo do Wikimedia Commons mapeado à mão (Mercedes-Benz, Chery, Land Rover, JAC, Troller);
/// 3. SVG gerado com as iniciais da marca.
///
/// Clearbit foi removido: não respondeu nos testes (APIS-EXTERNAS §4.4). O degrau 3 é local, então
/// este provedor NUNCA falha nem devolve 404 — a tela sempre tem uma bandeira para mostrar.
/// Cache em disco <c>brand-logos/</c> por 90 dias via <see cref="IFileStorage"/>.
/// </summary>
public sealed class BrandLogoProvider : IBrandLogoProvider
{
    public const string SimpleIconsUrl = "https://cdn.simpleicons.org";
    public const string HttpClientName = "logo";
    /// <summary>
    /// <c>v2</c> desde 15/12/2026, e a versão no caminho é o conserto, não enfeite.
    ///
    /// <para>
    /// Até aqui o cache guardava o resultado de QUALQUER degrau da cadeia — inclusive o SVG de
    /// iniciais do degrau 3. Uma falha momentânea de rede gravava "HY" num arquivo e, como o cache
    /// é o PRIMEIRO degrau, a fonte real nunca mais era tentada: 90 dias de validade, sem retentar.
    /// Medido no ar neste dia: Volkswagen, Fiat, Toyota e Chevrolet vinham com o SVG de verdade;
    /// Hyundai e Honda vinham com as iniciais — embora o SimpleIcons respondesse 200 para as duas.
    /// </para>
    ///
    /// <para>
    /// Trocar o prefixo descarta os arquivos ruins sem ninguém precisar limpar bucket na mão.
    /// Junto com isso, o degrau 3 deixou de ser gravado (ver <c>GetAsync</c>).
    /// </para>
    /// </summary>
    public const string PrefixoStorage = "brand-logos/v2";

    private static readonly TimeSpan Validade = TimeSpan.FromDays(90);
    private const int MaxBytes = 512 * 1024;

    private readonly IHttpClientFactory _http;
    private readonly IFileStorage _storage;
    private readonly ILogger<BrandLogoProvider> _log;

    public BrandLogoProvider(IHttpClientFactory http, IFileStorage storage, ILogger<BrandLogoProvider> log)
    {
        _http = http;
        _storage = storage;
        _log = log;
    }

    public async Task<BrandLogo> GetAsync(string brand, CancellationToken ct)
    {
        var nome = string.IsNullOrWhiteSpace(brand) ? "Marca" : brand.Trim();
        var slugArquivo = WikipediaSlug(nome);

        // 1) Cache em disco (o arquivo guarda o resultado de QUALQUER degrau da cadeia).
        var doDisco = await DoDiscoAsync(slugArquivo, ct);
        if (doDisco is not null) return doDisco;

        // 2) SimpleIcons — só slug confirmado, para não gastar uma ida à rede com 404 garantido.
        var slug = BrandSlugs.Slug(nome);
        if (slug is not null)
        {
            var baixado = await BaixarAsync($"{SimpleIconsUrl}/{slug}", "simpleicons", ct);
            if (baixado is not null) return await GuardarAsync(slugArquivo, baixado, ct);
        }

        // 3) Mapa manual do Wikimedia Commons.
        var urlWiki = BrandSlugs.UrlWikimedia(nome);
        if (urlWiki is not null)
        {
            var baixado = await BaixarAsync(urlWiki, "wikimedia", ct);
            if (baixado is not null) return await GuardarAsync(slugArquivo, baixado, ct);
        }

        // 4) SVG de iniciais: sempre funciona, nunca 404 — e NÃO é guardado.
        //
        // Guardar aqui transformava um tropeço de rede em cache negativo de 90 dias: na próxima
        // vez o degrau 1 servia "HY" e a cadeia nem chegava ao SimpleIcons. Gerar custa uma
        // interpolação de string, e a rota já é cacheada 7 dias no HTTP — então reter isso em
        // disco só comprava o direito de errar por três meses.
        //
        // O custo de não guardar é uma ida à rede por marca sem logo, e só para marca que TEM
        // slug ou arquivo mapeado (os dois degraus acima são guardados por `is not null`). Quem
        // não tem nenhum dos dois nunca toca a rede.
        return new BrandLogo(Encoding.UTF8.GetBytes(SvgDeIniciais(nome)), "image/svg+xml", "generated");
    }

    /// <summary>SVG com as iniciais da marca em círculo (APIS-EXTERNAS §4.3).</summary>
    public static string SvgDeIniciais(string marca, string cor = BrandSlugs.CorPadrao)
    {
        var iniciais = BrandSlugs.Iniciais(marca);
        // Fonte menor quando são 3 letras, para não estourar o círculo.
        var tamanho = iniciais.Length >= 3 ? 18 : 24;
        var titulo = Escapar(marca);
        return $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" role="img" aria-label="{titulo}"><title>{titulo}</title><circle cx="32" cy="32" r="32" fill="{cor}"/><text x="32" y="32" text-anchor="middle" dominant-baseline="central" font-size="{tamanho}" font-family="system-ui, -apple-system, Segoe UI, sans-serif" font-weight="600" fill="#ffffff">{Escapar(iniciais)}</text></svg>
            """;
    }

    private static string Escapar(string texto) =>
        texto.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    /// <summary>Nome de arquivo estável para a marca: <c>brand-logos/mercedes-benz.svg</c>.</summary>
    public static string ChaveDe(string marca, string extensao) =>
        $"{PrefixoStorage}/{WikipediaSlug(marca)}{extensao}";

    private static string WikipediaSlug(string marca)
    {
        var nome = BrandSlugs.Normalizar(marca).Replace(' ', '-');
        if (nome.Length == 0) nome = "marca";
        return nome.Length <= 60 ? nome : nome[..60].Trim('-');
    }

    private async Task<BrandLogo?> DoDiscoAsync(string slugArquivo, CancellationToken ct)
    {
        foreach (var (ext, tipo) in new[] { (".svg", "image/svg+xml"), (".png", "image/png") })
        {
            var chave = $"{PrefixoStorage}/{slugArquivo}{ext}";
            try
            {
                using var conteudo = await _storage.OpenAsync(chave, ct);
                if (conteudo is null) continue;

                using var memoria = new MemoryStream();
                await conteudo.Content.CopyToAsync(memoria, ct);
                return new BrandLogo(memoria.ToArray(), conteudo.ContentType ?? tipo, "cache");
            }
            catch (Exception ex)
            {
                _log.LogDebug(ex, "Logo em cache {Chave} não pôde ser lido.", chave);
            }
        }
        return null;
    }

    private async Task<BrandLogo> GuardarAsync(string slugArquivo, BrandLogo logo, CancellationToken ct)
    {
        var ext = logo.ContentType.Contains("svg", StringComparison.OrdinalIgnoreCase) ? ".svg" : ".png";
        try
        {
            using var memoria = new MemoryStream(logo.Content, writable: false);
            await _storage.SaveAsync($"{PrefixoStorage}/{slugArquivo}{ext}", logo.ContentType, memoria, ct);
        }
        catch (Exception ex)
        {
            // Cache é otimização: se o disco falhar, a bandeira ainda vai para a tela.
            _log.LogWarning(ex, "Logo de {Slug} não foi guardado em disco.", slugArquivo);
        }
        return logo;
    }

    private async Task<BrandLogo?> BaixarAsync(string url, string fonte, CancellationToken ct)
    {
        try
        {
            var cliente = _http.CreateClient(HttpClientName);
            using var resposta = await cliente.GetAsync(url, ct);
            if (!resposta.IsSuccessStatusCode) return null;

            var tipo = resposta.Content.Headers.ContentType?.MediaType ?? "image/svg+xml";
            if (!tipo.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) return null;
            if (resposta.Content.Headers.ContentLength is > MaxBytes) return null;

            var bytes = await resposta.Content.ReadAsByteArrayAsync(ct);
            if (bytes.Length == 0 || bytes.Length > MaxBytes) return null;

            return new BrandLogo(bytes, tipo, fonte);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "Logo não baixado de {Fonte}.", fonte);
            return null;
        }
    }

    /// <summary>Validade do cache público do endpoint (<c>max-age</c> de 7 dias; o disco guarda 90).</summary>
    public static int SegundosDeCachePublico => (int)TimeSpan.FromDays(7).TotalSeconds;

    /// <summary>Quanto tempo o arquivo em disco é considerado bom (para a limpeza de cache).</summary>
    public static TimeSpan ValidadeEmDisco => Validade;
}
