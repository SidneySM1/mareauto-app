using MareAuto.API.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Portfolio;

namespace MareAuto.API.Endpoints.Portfolio;

/// <summary>
/// <c>/api/portfolio</c> — o CRIADOR da vitrine, com login. Quem lê precisa de
/// <c>portfolio.ver</c>; quem escreve, de <c>portfolio.editar</c> (Dono e Gerente; a recepção vê
/// para mandar o link, não para decidir o que a oficina publica na internet).
///
/// O que estas quatro rotas resolvem, e por que elas são tão pequenas:
/// <list type="bullet">
///   <item><b><c>GET</c> cria sob demanda</b>. A vitrine não existe até alguém abrir a tela — e
///   então existe, fora do ar, uma por filial ativa quando a oficina é multifilial. Sem isso a tela
///   abriria vazia com um botão "criar", e o passo a mais não decide nada: toda oficina tem uma
///   vitrine, a pergunta é só se ela está publicada;</item>
///   <item><b>o <c>PUT</c> é parcial</b>. Campo ausente não mexe, porque a tela salva seção por
///   seção (texto, destaques, serviços escondidos) e um salvamento de "Sobre" não pode apagar o
///   horário;</item>
///   <item><b>publicar é rota própria</b>. É a decisão de MOSTRAR a oficina para o mundo: um
///   clique só dela, e uma linha destacada no histórico.</item>
/// </list>
/// </summary>
public sealed class PortfolioEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/portfolio").WithTags("Portfólio").RequireAuthorization();

        g.MapGet("", Listar);
        g.MapGet("/{id:guid}", Ver);
        g.MapPut("/{id:guid}", Salvar);
        g.MapPost("/{id:guid}/publicar", Publicar);
    }

    // ═════════════════════════════ leitura ═════════════════════════════

    /// <summary>
    /// <c>GET /api/portfolio</c> — as vitrines da oficina, criando as que faltam. <c>Servicos</c> é
    /// quanto a página MOSTRA hoje (catálogo ativo menos o que ela esconde), e não o tamanho do
    /// catálogo: é o número que responde "o que o cliente vê se eu publicar agora?".
    /// </summary>
    private static async Task<IResult> Listar(
        HttpContext ctx, PortfolioService servico, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Portfolio.Ver) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var vitrines = await servico.ListarAsync(tenantId, ct);
        var filiais = await servico.NomesDasFiliaisAsync(tenantId, ct);

        // Um catálogo para todas as vitrines: elas são da mesma oficina, e as exclusões é que mudam.
        var catalogo = await servico.CatalogoAtivoAsync(tenantId, ct);

        return Results.Ok(vitrines
            .Select(v => PortfolioMapas.NaLista(
                v,
                NomeDaFilial(v, filiais),
                PortfolioService.Visiveis(v, catalogo).Count,
                servico.UrlPublica(v.Slug)))
            .ToList());
    }

    private static async Task<IResult> Ver(
        Guid id, HttpContext ctx, PortfolioService servico, IFileStorage storage, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Portfolio.Ver) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var vitrine = await servico.PorIdAsync(tenantId, id, rastrear: false, ct);
        if (vitrine is null) return NaoEncontrada();

        return Results.Ok(await EditavelAsync(servico, storage, tenantId, vitrine, ct));
    }

    // ═════════════════════════════ escrita ═════════════════════════════

    private static async Task<IResult> Salvar(
        Guid id, SalvarPortfolioRequest req, HttpContext ctx, PortfolioService servico,
        IFileStorage storage, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Portfolio.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var r = await servico.SalvarAsync(tenantId, id, new EdicaoDoPortfolio(
            req.Slug,
            req.Headline,
            req.Sobre,
            req.MostraPrecos,
            req.Destaques,
            req.Horarios,
            req.Whatsapp,
            req.CategoriasOcultas,
            req.ServicosOcultos), ct);

        if (!r.Ok) return ErroHttp(r);

        // Uma transação só: a vitrine e o ActivityLog.
        await uow.CommitAsync(ct);
        return Results.Ok(await EditavelAsync(servico, storage, tenantId, r.Vitrine!, ct));
    }

    private static async Task<IResult> Publicar(
        Guid id, PublicarPortfolioRequest req, HttpContext ctx, PortfolioService servico,
        IFileStorage storage, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Portfolio.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var r = await servico.PublicarAsync(tenantId, id, req.Publicado, ct);
        if (!r.Ok) return ErroHttp(r);

        await uow.CommitAsync(ct);
        return Results.Ok(await EditavelAsync(servico, storage, tenantId, r.Vitrine!, ct));
    }

    // ═════════════════════════════ apoio ═════════════════════════════

    private static async Task<PortfolioEditavel> EditavelAsync(
        PortfolioService servico, IFileStorage storage, Guid tenantId, PortfolioSettings vitrine,
        CancellationToken ct)
    {
        var filiais = await servico.NomesDasFiliaisAsync(tenantId, ct);
        return PortfolioMapas.Editavel(
            vitrine,
            NomeDaFilial(vitrine, filiais),
            await servico.CatalogoAtivoAsync(tenantId, ct),
            await servico.ValorHoraAsync(tenantId, ct),
            servico.UrlPublica(vitrine.Slug),
            storage);
    }

    private static string? NomeDaFilial(PortfolioSettings vitrine, Dictionary<Guid, string> filiais) =>
        vitrine.BranchId is { } id && filiais.TryGetValue(id, out var nome) ? nome : null;

    private static IResult NaoEncontrada() =>
        Erros.NotFound("Vitrine não encontrada. Recarregue a página.");

    /// <summary>Resultado do serviço → resposta HTTP, no formato único de API §0.</summary>
    internal static IResult ErroHttp(ResultadoDoPortfolio r) => r.Status switch
    {
        StatusCodes.Status404NotFound => NaoEncontrada(),
        // O slug é só da oficina, e o índice único é `(tenant_id, slug)`: colidir é conflito, não
        // erro de digitação — daí o 409 padrão da fundação, com a frase que manda recarregar.
        StatusCodes.Status409Conflict => Erros.ConflitoDeUnicidade(),
        _ => r.Campos.Count > 0
            ? Erros.Validacao(r.Campos, r.Erro)
            : Erros.BadRequest(r.Erro ?? "Não foi possível salvar a vitrine.", r.Codigo ?? Erros.Codigos.Validacao),
    };
}
