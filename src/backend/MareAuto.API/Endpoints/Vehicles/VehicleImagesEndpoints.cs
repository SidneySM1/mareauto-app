using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using Microsoft.Extensions.Logging;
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
    /// A imagem em si, do cache no armazenamento. A primeira chamada é quem baixa da Wikipedia e
    /// grava; as seguintes saem de lá (e do cache do navegador, por 30 dias).
    /// </summary>
    /// <remarks>
    /// Duas defesas aqui nasceram do mesmo incidente, em 13/12/2026, ao trocar o armazenamento de
    /// disco para S3:
    ///
    /// 1. A CHAVE EM CACHE PODE NÃO EXISTIR MAIS. As linhas de <c>vehicle_model_images</c>
    ///    continuaram apontando para arquivos do volume antigo, e TODO carro que já tinha foto
    ///    ficou sem. O cache agora se cura: quem descobre o arquivo ausente esquece a linha e
    ///    rebusca na fonte, uma vez. Antes, só um DELETE na tabela à mão resolvia.
    ///
    /// 2. CACHE QUE DERRUBA A PÁGINA NÃO É CACHE, É DEPENDÊNCIA. O <c>OpenAsync</c> lança quando o
    ///    armazenamento recusa (foi um 403 do S3, por falta de <c>s3:ListBucket</c>), e isso virava
    ///    500 numa rota que serve FOTO. Uma foto que não carrega é uma silhueta; uma rota que
    ///    estoura é uma tela quebrada. Agora degrada para 204.
    ///
    /// O 204 de falha NÃO é cacheado como o 204 de "este modelo não tem foto": aquele vale 7 dias,
    /// este vale 30 segundos. Cachear uma indisponibilidade por uma semana faria o conserto demorar
    /// uma semana para aparecer no navegador de quem já tinha aberto a tela.
    /// </remarks>
    public static async Task<IResult> Imagem(
        string? brand, string? model, int? year, HttpContext ctx,
        IVehicleImageProvider imagens, IFileStorage storage, ILoggerFactory logs, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(model))
            return Results.NoContent();

        var log = logs.CreateLogger(typeof(VehicleImagesEndpoints));

        var achado = await imagens.GetAsync(brand, model, year, ct);
        if (achado is null) return SemImagem(ctx);

        var conteudo = await AbrirAsync(storage, achado.StorageKey, log, ct);

        // Chave em cache sem arquivo: esquece e tenta de novo UMA vez. Uma só, de propósito — se a
        // segunda também vier vazia, insistir vira laço contra a Wikipedia a cada rolagem da lista.
        if (conteudo is null)
        {
            await imagens.EsquecerAsync(brand, model, ct);
            achado = await imagens.GetAsync(brand, model, year, ct);
            if (achado is null) return SemImagem(ctx);

            conteudo = await AbrirAsync(storage, achado.StorageKey, log, ct);
            if (conteudo is null) return Indisponivel(ctx);
        }

        Cabecalhos(ctx, CachePreviaSegundos);
        return Results.Stream(conteudo.Content, achado.ContentType, enableRangeProcessing: true);
    }

    /// <summary>
    /// Abre o arquivo, devolvendo <c>null</c> tanto para "não existe" quanto para "o armazenamento
    /// recusou". O chamador trata os dois igual — mas o log distingue, porque um é esperado e o
    /// outro é configuração errada que alguém precisa ver.
    /// </summary>
    private static async Task<FileContent?> AbrirAsync(
        IFileStorage storage, string chave, ILogger log, CancellationToken ct)
    {
        try
        {
            return await storage.OpenAsync(chave, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Armazenamento recusou a prévia {Chave}. A tela mostra a silhueta.", chave);
            return null;
        }
    }

    /// <summary>204 de FALHA: cache curto, para o conserto aparecer rápido. Ver o remarks de <see cref="Imagem"/>.</summary>
    public static IResult Indisponivel(HttpContext ctx)
    {
        Cabecalhos(ctx, 30);
        return Results.NoContent();
    }

    /// <summary>
    /// 204 de "este modelo não tem foto", cacheado 7 dias: sem isso, todo card de modelo sem foto
    /// bateria no backend a cada rolagem da lista.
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
