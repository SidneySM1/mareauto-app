using MareAuto.API.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Tecnico;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Tecnico;

/// <summary>
/// <c>/api/tecnico</c> — a biblioteca técnica (API §26; APIS-EXTERNAS-VERIFICADAS §8). O mecânico
/// precisa do diagrama elétrico, da vista explodida, do manual, da tabela de torque; esse conteúdo é
/// licenciado e não existe API aberta, então o módulo <b>nunca hospeda nada</b>: ele leva ao lugar
/// certo e guarda o endereço.
///
/// Duas rotas de leitura e três de escrita, e cada decisão de permissão tem motivo:
/// <list type="bullet">
///   <item><c>GET /buscas</c> e <c>GET /links</c> exigem <c>tecnico.ver</c> — todo mundo na oficina
///   consulta, inclusive o auxiliar;</item>
///   <item><c>POST</c>/<c>PUT</c>/<c>DELETE</c> exigem <c>tecnico.editar</c> — o acervo é curado;</item>
///   <item><c>POST /links/{id}/usei</c> exige só <c>tecnico.ver</c>, e isto é o ponto: quem usa é o
///   mecânico, que não edita o acervo. Se o uso exigisse permissão de edição, a contagem que ordena
///   a lista registraria só o que o gerente abre — e a ordem "mais usados primeiro" passaria a
///   refletir a pessoa errada.</item>
/// </list>
///
/// <c>DELETE</c> inativa em vez de apagar: o link pode estar citado numa OS antiga.
/// </summary>
public sealed class TecnicoEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/tecnico").WithTags("Tecnico").RequireAuthorization();

        g.MapGet("/buscas", Buscas);
        g.MapGet("/links", Listar);
        g.MapPost("/links", Criar);
        g.MapPut("/links/{id:guid}", Atualizar);
        g.MapDelete("/links/{id:guid}", Remover);
        g.MapPost("/links/{id:guid}/usei", Usei);
    }

    /// <summary>Teto de linhas lidas para montar as marcas e os sistemas dos filtros da tela.</summary>
    private const int TetoDasOpcoes = 2000;

    // ───────────────────────── Buscas prontas ─────────────────────────

    /// <summary>
    /// <c>GET /api/tecnico/buscas?veiculoId=&amp;sistema=&amp;buscador=</c> — monta a URL de busca a
    /// partir do veículo que já está na tela.
    ///
    /// Sem <c>veiculoId</c> aceita <c>marca</c>/<c>familia</c>/<c>ano</c>/<c>categoria</c> soltos: a
    /// gaveta também abre na entrada de um veículo que ainda não foi cadastrado, e é justamente
    /// nessa hora (carro novo no balcão) que ninguém quer digitar a busca à mão.
    ///
    /// Veículo sem nenhum dado devolve <c>buscas: []</c>. É contrato, e vale repetir o motivo: um
    /// botão "Diagrama elétrico" que leva a uma busca sem dizer de qual carro devolve lixo, e um
    /// botão que devolve lixo uma vez não é tocado de novo.
    /// </summary>
    private static async Task<IResult> Buscas(
        HttpContext ctx, ITechnicalLinkService servico, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Tecnico.Ver) is { } erro) return erro;

        var q = ctx.Request.Query;
        var veiculo = await VeiculoDaConsultaAsync(servico, q, ct);
        var sistema = Texto(q["sistema"]);
        var buscador = Buscador(q["buscador"]);

        var buscas = BuscasProntas.Para(veiculo, sistema, buscador);

        return Results.Ok(new BuscasResponse(
            TecnicoMapas.Veiculo(veiculo),
            BuscasProntas.Sistemas,
            [.. buscas.Select(TecnicoMapas.Busca)],
            buscador.ToString(),
            [.. Enum.GetValues<BuscasProntas.Buscador>().Select(b => new OpcaoRotulada(b.ToString(), RotuloDoBuscador(b)))]));
    }

    // ───────────────────────── Acervo ─────────────────────────

    /// <summary>
    /// <c>GET /api/tecnico/links?veiculoId=&amp;marca=&amp;familia=&amp;ano=&amp;sistema=&amp;tipo=&amp;q=</c>
    /// — os links que <b>servem para aquele veículo</b>, mais usados primeiro.
    ///
    /// A regra do módulo está em <c>TechnicalLinkService.Consulta</c>: campo nulo no LINK quer dizer
    /// "serve para qualquer um". Link sem marca aparece para todo carro; com marca e sem família
    /// aparece para a marca inteira; <c>anoDe</c>/<c>anoAte</c> nulos são intervalo aberto.
    /// </summary>
    private static async Task<IResult> Listar(
        HttpContext ctx, AppDbContext db, ITechnicalLinkService servico, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Tecnico.Ver) is { } erro) return erro;

        var q = ctx.Request.Query;
        var pagina = Paginacao.Ler(ctx.Request);

        // Com veiculoId o recorte vem do cadastro; sem ele, dos parâmetros soltos. A tela de gestão
        // não manda nenhum dos dois e recebe o acervo inteiro, que é o que ela quer mostrar.
        var veiculoId = Guid.TryParse(q["veiculoId"], out var vid) ? vid : (Guid?)null;
        var doVeiculo = veiculoId is { } id ? await servico.VeiculoAsync(id, ct) : null;

        var filtro = new FiltroDeLinks(
            doVeiculo?.Marca ?? Texto(q["marca"]),
            doVeiculo?.Familia ?? Texto(q["familia"]),
            doVeiculo?.Ano ?? (int.TryParse(q["ano"], out var ano) ? ano : null),
            doVeiculo?.Categoria ?? Categoria(q["categoria"]),
            Texto(q["sistema"]),
            TiposDeLink.Lista(q["tipo"]),
            pagina.Q,
            IncluirInativos: q["incluirInativos"] == "true");

        var (itens, total) = await servico.ListarAsync(filtro, pagina.Skip, pagina.PageSize, ct);

        // As marcas e os sistemas que REALMENTE existem no acervo desta oficina. Vão na mesma
        // resposta porque a alternativa é a tela de gestão abrir com dois `GET` a mais só para
        // montar dois Selects — e no celular da recepção isso é meio segundo de tela cinza.
        var presentes = await db.TechnicalLinks.AsNoTracking()
            .Where(l => l.IsActive)
            .OrderByDescending(l => l.UsageCount)
            .Take(TetoDasOpcoes)
            .Select(l => new { l.Brand, l.System })
            .ToListAsync(ct);

        return Results.Ok(new AcervoResponse(
            [.. itens.Select(TecnicoMapas.Link)],
            total,
            pagina.Page,
            pagina.PageSize,
            TiposDeLink.Opcoes,
            [.. presentes.Select(p => p.System).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!).Distinct().Order(StringComparer.OrdinalIgnoreCase)],
            [.. presentes.Select(p => p.Brand).Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m!).Distinct().Order(StringComparer.OrdinalIgnoreCase)]));
    }

    /// <summary><c>POST /api/tecnico/links</c> — salva o que a oficina achou.</summary>
    private static async Task<IResult> Criar(
        LinkRequest req, HttpContext ctx, ITechnicalLinkService servico, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Tecnico.Editar) is { } erro) return erro;
        if (!TiposDeLink.TryParse(req.Tipo, out var tipo)) return TipoDesconhecido();

        var resultado = await servico.CriarAsync(Edicao(req, tipo), Usuario.UserId(ctx), ct);
        if (!resultado.Ok) return Falha(resultado);

        await uow.CommitAsync(ct);
        return Results.Ok(TecnicoMapas.Link(resultado.Link!));
    }

    /// <summary><c>PUT /api/tecnico/links/{id}</c> — mesmos campos; <c>ativo:true</c> devolve ao acervo.</summary>
    private static async Task<IResult> Atualizar(
        Guid id, LinkRequest req, HttpContext ctx, ITechnicalLinkService servico, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Tecnico.Editar) is { } erro) return erro;
        if (!TiposDeLink.TryParse(req.Tipo, out var tipo)) return TipoDesconhecido();

        var resultado = await servico.AtualizarAsync(id, Edicao(req, tipo), ct);
        if (!resultado.Ok) return Falha(resultado);

        await uow.CommitAsync(ct);
        return Results.Ok(TecnicoMapas.Link(resultado.Link!));
    }

    /// <summary>
    /// <c>DELETE /api/tecnico/links/{id}</c> — <b>inativa</b>. Responde com o link, e não
    /// <c>204</c>, porque a tela precisa saber que ele continua existindo (é o que permite oferecer
    /// "desfazer" no toast em vez de uma linha que desapareceu para sempre).
    /// </summary>
    private static async Task<IResult> Remover(
        Guid id, HttpContext ctx, ITechnicalLinkService servico, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Tecnico.Editar) is { } erro) return erro;

        var resultado = await servico.InativarAsync(id, ct);
        if (!resultado.Ok) return Falha(resultado);

        await uow.CommitAsync(ct);
        return Results.Ok(TecnicoMapas.Link(resultado.Link!));
    }

    /// <summary>
    /// <c>POST /api/tecnico/links/{id}/usei</c> — conta um uso e marca a data. Só
    /// <c>tecnico.ver</c>: quem usa é o mecânico, que não edita o acervo.
    /// </summary>
    private static async Task<IResult> Usei(
        Guid id, HttpContext ctx, ITechnicalLinkService servico, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Tecnico.Ver) is { } erro) return erro;

        var resultado = await servico.RegistrarUsoAsync(id, ct);
        if (!resultado.Ok) return Falha(resultado);

        await uow.CommitAsync(ct);
        return Results.Ok(TecnicoMapas.Link(resultado.Link!));
    }

    // ───────────────────────── Apoio ─────────────────────────

    private static EdicaoDeLink Edicao(LinkRequest req, TechnicalLinkKind tipo) => new(
        req.Titulo,
        req.Url,
        tipo,
        req.Marca,
        req.Familia,
        req.AnoDe,
        req.AnoAte,
        Categoria(req.Categoria),
        req.Sistema,
        req.Observacao,
        req.Ativo);

    /// <summary>
    /// Veículo da consulta: do cadastro quando vem <c>veiculoId</c>, dos parâmetros soltos quando
    /// não. Id que não existe mais cai nos parâmetros soltos em vez de <c>404</c>: a gaveta é aberta
    /// de uma tela que já está montada, e derrubá-la por causa de um id velho tiraria as buscas
    /// prontas de quem ainda podia usá-las com marca e ano na mão.
    /// </summary>
    private static async Task<BuscasProntas.Veiculo> VeiculoDaConsultaAsync(
        ITechnicalLinkService servico, IQueryCollection q, CancellationToken ct)
    {
        if (Guid.TryParse(q["veiculoId"], out var id)
            && await servico.VeiculoAsync(id, ct) is { } doCadastro)
            return doCadastro;

        return new BuscasProntas.Veiculo(
            Texto(q["marca"]),
            Texto(q["familia"]),
            Texto(q["modelo"]),
            int.TryParse(q["ano"], out var ano) ? ano : null,
            Categoria(q["categoria"]));
    }

    private static BuscasProntas.Buscador Buscador(string? bruto) =>
        Enum.TryParse<BuscasProntas.Buscador>(bruto, ignoreCase: true, out var b) ? b : BuscasProntas.Buscador.DuckDuckGo;

    /// <summary>
    /// Por que o DuckDuckGo é o padrão (BuscasProntas): não pede aceite de cookie no caminho. Num
    /// celular de oficina isso é um toque a menos com a mão suja.
    /// </summary>
    private static string RotuloDoBuscador(BuscasProntas.Buscador b) => b switch
    {
        BuscasProntas.Buscador.Google => "Google",
        BuscasProntas.Buscador.Bing => "Bing",
        _ => "DuckDuckGo",
    };

    private static VehicleCategory? Categoria(string? bruto) =>
        Enum.TryParse<VehicleCategory>(bruto, ignoreCase: true, out var c) ? c : null;

    private static string? Texto(string? bruto) =>
        string.IsNullOrWhiteSpace(bruto) ? null : bruto.Trim();

    private static IResult TipoDesconhecido() => Erros.BadRequest(
        "Escolha o tipo do link: manual, diagrama, vista_explodida, torque, boletim, procedimento_proprio, video ou outro.",
        Erros.Codigos.Validacao,
        new Dictionary<string, string> { ["tipo"] = "Tipo desconhecido." });

    /// <summary>
    /// Traduz o resultado do serviço no erro da API (§0/§24). O duplicado vai com o link existente no
    /// corpo: a tela consegue oferecer "abrir o que já existe" em vez de só dizer não.
    /// </summary>
    private static IResult Falha(ResultadoDeLink resultado)
    {
        if (resultado.Duplicado is { } existente)
            return Results.Json(
                new { error = resultado.Erro, code = resultado.Codigo, link = TecnicoMapas.Link(existente) },
                statusCode: resultado.Status);

        if (resultado.Status == StatusCodes.Status404NotFound)
            return Erros.NotFound(resultado.Erro!);

        return resultado.Codigo == TechnicalLinkService.CodigoUrlInvalida
            ? Erros.BadRequest(resultado.Erro!, TechnicalLinkService.CodigoUrlInvalida, resultado.Campos)
            : Erros.Validacao(resultado.Campos, resultado.Erro);
    }
}
