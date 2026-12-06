using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using Microsoft.Net.Http.Headers;

namespace MareAuto.API.Endpoints.Vehicles;

/// <summary>
/// Prévia do modelo e bandeira da marca — a feature que o dono pediu: ao cadastrar o veículo, ver a
/// FOTO do modelo e o LOGO da marca.
///
/// Três rotas (API §5):
/// • <c>GET /api/vehicles/preview</c> — AUTENTICADA, devolve <c>{imagemUrl, source, title}</c>; é só
///   para o wizard mostrar a fonte/título. Nunca devolve URL da Wikimedia.
/// • <c>GET /api/vehicles/preview/imagem</c> — ANÔNIMA (exceção nominal de CONTEXTO §4.4) com
///   <c>Cache-Control: public, max-age=2592000</c>. É o que vai no <c>&lt;img src&gt;</c> do app, do
///   Radar e das páginas públicas <c>/p/*</c>, onde não há token. Não devolve dado de cliente: só uma
///   foto de catálogo indexada por marca + família + ano. <c>204</c> quando não há imagem — o front
///   desenha a silhueta da categoria com a bandeira.
/// • <c>GET /api/vehicles/brands/{brand}/logo</c> — ANÔNIMA, <c>max-age=604800</c>, NUNCA 404 (o
///   último degrau da cadeia é um SVG de iniciais gerado localmente).
/// </summary>
public sealed class VehicleImagesEndpoints : IEndpointModule
{
    /// <summary>30 dias, como manda API §5 para a imagem do modelo.</summary>
    public const int CachePreviaSegundos = 2592000;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Rotas.Base).WithTags("Veiculos");

        g.MapGet("/preview", Previa).RequireAuthorization();

        g.MapGet("/preview/imagem", Imagem)
            .AllowAnonymous()
            .RequireRateLimiting(LimiteDeRequisicoes.Public);

        g.MapGet("/brands/{brand}/logo", Logo)
            .AllowAnonymous()
            .RequireRateLimiting(LimiteDeRequisicoes.Public);
    }

    /// <summary>
    /// Metadados da prévia para o wizard ("Foto: Wikipedia · Honda Civic"). <c>model</c> é a FAMÍLIA
    /// (RN-05), nunca o nome FIPE completo — "Civic Sed. LXL 1.8 Flex" não é título de página.
    /// </summary>
    public static async Task<IResult> Previa(
        string? brand, string? model, int? year, HttpContext ctx, IVehicleImageProvider imagens, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Veiculos.Ver) is { } erro) return erro;
        if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(model))
            return Erros.BadRequest("Informe a marca e o modelo para buscar a prévia.");

        var achado = await imagens.GetAsync(brand, model, year, ct);
        if (achado is null) return Results.NoContent();

        return Results.Ok(new PreviaDoModelo(Rotas.Previa(brand, model, year)!, achado.Source, achado.Title));
    }

    /// <summary>
    /// A imagem em si, do cache em disco. A primeira chamada é quem baixa da Wikipedia e grava; as
    /// seguintes saem do disco (e do cache do navegador, por 30 dias).
    /// </summary>
    public static async Task<IResult> Imagem(
        string? brand, string? model, int? year, HttpContext ctx,
        IVehicleImageProvider imagens, IFileStorage storage, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(model))
            return Results.NoContent();

        var achado = await imagens.GetAsync(brand, model, year, ct);
        if (achado is null) return SemImagem(ctx);

        var conteudo = await storage.OpenAsync(achado.StorageKey, ct);
        if (conteudo is null) return SemImagem(ctx);

        Cabecalhos(ctx, CachePreviaSegundos);
        return Results.Stream(conteudo.Content, achado.ContentType, enableRangeProcessing: true);
    }

    /// <summary>
    /// 204 também é cacheado (7 dias): sem isso, todo card de um modelo sem foto bateria no backend em
    /// cada rolagem da lista.
    /// </summary>
    public static IResult SemImagem(HttpContext ctx)
    {
        Cabecalhos(ctx, 604800);
        return Results.NoContent();
    }

    public static async Task<IResult> Logo(string brand, HttpContext ctx, IBrandLogoProvider logos, CancellationToken ct)
    {
        var logo = await logos.GetAsync(brand, ct);
        Cabecalhos(ctx, 604800);
        // Sem 404 possível: a cadeia termina num SVG de iniciais gerado aqui mesmo.
        return Results.File(logo.Content, logo.ContentType);
    }

    public static void Cabecalhos(HttpContext ctx, int maxAgeSegundos)
    {
        var h = ctx.Response.Headers;
        h[HeaderNames.CacheControl] = $"public, max-age={maxAgeSegundos}";
        h[HeaderNames.XContentTypeOptions] = "nosniff";
        // Mesma imagem para qualquer usuário: varia só pela query string, que já está na URL.
        h[HeaderNames.Vary] = "Accept-Encoding";
    }
}
