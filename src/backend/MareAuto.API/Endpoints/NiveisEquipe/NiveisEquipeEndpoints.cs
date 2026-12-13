using MareAuto.API.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using MareAuto.Infrastructure.Services.Storage;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.NiveisEquipe;

/// <summary>
/// <c>/api/niveis/equipe</c> — o nível da EQUIPE (API §25.3 e as linhas de equipe da §25.1;
/// NIVEIS §3).
///
/// <para>
/// <b>Três regras valem em TODA rota daqui:</b>
/// <list type="number">
///   <item><b>Módulo desligado é 409 <c>niveis_desligado</c></b> (API §25), e a conferência vem ANTES
///   da permissão: com os níveis desligados, até o Dono precisa ler "ligue em Configurações" e não
///   "sem permissão", que mandaria procurar o erro no lugar errado. São duas flags —
///   <c>TiersEnabled</c> (o módulo) e <c>TeamLevelsEnabled</c> (este lado) — e a mensagem diz qual
///   está desligada.</item>
///   <item><b>Cada um sempre vê o próprio número, com a conta aberta</b> (NIVEIS §3.4).
///   <c>niveis.equipe_ver</c> está no modo <c>p</c> para todo papel que não é Dono ou Gerente: o
///   recorte é no SERVIDOR (<c>soEsteUsuario</c>), nunca na tela.</item>
///   <item><b>O número do OUTRO só com <c>TeamRankingPublic</c> ligado</b> (opt-in, desligado por
///   padrão) ou sendo Dono/Gerente. O <b>histórico</b> de mudanças de nível é mais restrito ainda:
///   fica com Dono, Gerente e a própria pessoa mesmo com o mural ligado — o mural expõe o NÚMERO de
///   hoje, não a lista de quando cada um subiu e caiu, que é auditoria de pessoal.</item>
/// </list>
/// </para>
///
/// <para>
/// <b>O que NÃO está aqui: <c>POST /api/niveis/recalcular</c></b> (API §25.1). Aquela rota roda os
/// DOIS lados do módulo e mapeá-la aqui colidiria com o lado cliente — rota duplicada derruba o
/// arranque no <c>MapeamentoDeModulos</c>. O integrador a mapeia uma vez e chama
/// <c>INiveisEquipeService.RecalcularAsync</c> (que comita por dentro) junto do lado cliente.
/// </para>
/// </summary>
public sealed class NiveisEquipeEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/niveis/equipe")
            .WithTags("Níveis")
            .RequireAuthorization();

        // Literais antes do {userId:guid}: a restrição de guid já as protegeria, mas a ordem
        // explícita poupa a próxima pessoa de precisar conferir isso.
        g.MapGet("/config", Config);
        g.MapGet("/pendentes", Pendentes);
        g.MapPut("/niveis", SalvarNiveis);
        g.MapPut("/ranking", SalvarRanking);

        g.MapGet("", Listar);
        g.MapGet("/{userId:guid}", Ver);
        g.MapPost("/{userId:guid}/nivel", AplicarNivel);
    }

    // ───────────────────────── Régua (API §25.1) ─────────────────────────

    /// <summary>
    /// <c>GET /api/niveis/equipe/config</c> — a escada, o estado do mural e o CATÁLOGO de métricas
    /// que o editor de regra usa para se montar (API §25.1: sem lista fixa no front).
    /// </summary>
    private static async Task<IResult> Config(
        HttpContext ctx, AppDbContext db, INiveisEquipeService niveis, CancellationToken ct)
    {
        if (await ExigirAsync(ctx, db, Permissoes.Niveis.Editar, ct) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        return Results.Ok(MapasDaEquipe.Config(await niveis.ConfigAsync(tenantId, ct)));
    }

    /// <summary>
    /// <c>PUT /api/niveis/equipe/niveis</c> — a escada INTEIRA de uma vez. Vem como bloco porque
    /// renomear, reordenar e mexer no requisito é uma edição só (API §25.1).
    /// </summary>
    private static async Task<IResult> SalvarNiveis(
        SalvarNiveisDaEquipeRequest req, HttpContext ctx, AppDbContext db,
        INiveisEquipeService niveis, IUnitOfWork uow, CancellationToken ct)
    {
        if (await ExigirAsync(ctx, db, Permissoes.Niveis.Editar, ct) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        if (req.Niveis is null || req.Niveis.Count == 0)
            return Erros.BadRequest("Mande a escada inteira: pelo menos o degrau base (ordem 1).");

        var pedido = req.Niveis
            .Select(n => new NivelParaSalvar(
                n.Id,
                n.Nome ?? string.Empty,
                n.Ordem,
                n.Cor,
                JsonBruto.Texto(n.Requisitos),
                JsonBruto.Texto(n.Efeitos),
                n.Ativo ?? true))
            .ToList();

        if (await niveis.SalvarNiveisAsync(tenantId, pedido, ct) is { } falha) return ErroHttp(falha);

        // Comita e SÓ DEPOIS relê: consulta ao banco não vê o que o ChangeTracker ainda não gravou,
        // então reler antes devolveria a escada antiga e a tela piscaria de volta ao estado anterior.
        await uow.CommitAsync(ct);

        return Results.Ok(MapasDaEquipe.Config(await niveis.ConfigAsync(tenantId, ct)));
    }

    /// <summary>
    /// <c>PUT /api/niveis/equipe/ranking</c> — liga/desliga o mural visível a todos (NIVEIS §3.4).
    /// Nasce desligado, e isso é decisão: ranking exposto costuma render mais atrito do que melhoria.
    /// </summary>
    private static async Task<IResult> SalvarRanking(
        RankingDaEquipeRequest req, HttpContext ctx, AppDbContext db,
        INiveisEquipeService niveis, IUnitOfWork uow, CancellationToken ct)
    {
        if (await ExigirAsync(ctx, db, Permissoes.Niveis.Editar, ct) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        if (req.Publico is not { } publico)
            return Erros.BadRequest("Informe se o mural fica visível a todos (`publico`: true ou false).");

        if (await niveis.SalvarRankingAsync(tenantId, publico, ct) is { } falha) return ErroHttp(falha);

        await uow.CommitAsync(ct);

        return Results.Ok(new RankingDaEquipeResponse(publico));
    }

    // ───────────────────────── Lista e detalhe (API §25.3) ─────────────────────────

    /// <summary>
    /// <c>GET /api/niveis/equipe</c> — a lista. Papel sem <c>Total</c> (modo <c>p</c>) recebe só a
    /// própria linha, a não ser que o mural esteja ligado (API §25.3).
    /// </summary>
    private static async Task<IResult> Listar(
        HttpContext ctx, AppDbContext db, INiveisEquipeService niveis, IFileStorage storage, CancellationToken ct)
    {
        if (await ExigirAsync(ctx, db, Permissoes.Niveis.EquipeVer, ct) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (Usuario.UserId(ctx) is not { } eu) return Erros.Unauthorized();

        var mural = await MuralLigadoAsync(db, ct);
        var vejoTodos = VeOsOutros(ctx, mural);

        var linhas = await niveis.ListarAsync(tenantId, vejoTodos ? null : eu, ct);

        var items = linhas.Select(l => new LinhaDaEquipeResponse(
            l.UserId, l.Nome, l.Papel.ToString(), Rotulos.Papel(l.Papel), FotoDePerfil.Url(storage, l.AvatarUrl),
            MapasDaEquipe.Selo(l.Nivel), l.Pontos, l.NivelDesde, l.CalculadoEm,
            l.TemQuedaPendente, l.UserId == eu)).ToList();

        return Results.Ok(new ListaDaEquipeResponse(items, items.Count, mural, vejoTodos));
    }

    /// <summary>
    /// <c>GET /api/niveis/equipe/{userId}</c> — o número de uma pessoa com a CONTA ABERTA de como
    /// saiu (NIVEIS §3.4). Cada um sempre vê a sua, inclusive quando é ruim: número sem explicação
    /// não melhora comportamento, só gera desconfiança.
    /// </summary>
    private static async Task<IResult> Ver(
        Guid userId, HttpContext ctx, AppDbContext db, INiveisEquipeService niveis, IFileStorage storage, CancellationToken ct)
    {
        if (await ExigirAsync(ctx, db, Permissoes.Niveis.EquipeVer, ct) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (Usuario.UserId(ctx) is not { } eu) return Erros.Unauthorized();

        var souEu = eu == userId;
        var mural = await MuralLigadoAsync(db, ct);
        var total = PodeVerTodos(ctx);

        if (!souEu && !total && !mural)
            return Erros.Forbidden(
                "Você vê o seu próprio nível. O de outra pessoa é do Dono e do Gerente, " +
                "a não ser que a oficina ligue o mural da equipe.");

        // Histórico: Dono, Gerente ou a própria pessoa — nem com o mural ligado. O mural mostra o
        // NÚMERO de hoje; a lista de quando cada um subiu e caiu é auditoria de pessoal.
        var comHistorico = souEu || total;

        var (detalhe, falha) = await niveis.VerAsync(tenantId, userId, comHistorico, ct);
        if (falha is not null) return ErroHttp(falha);

        return Results.Ok(Mapear(detalhe!, souEu, storage));
    }

    /// <summary>
    /// <c>GET /api/niveis/equipe/pendentes</c> — as quedas que o cálculo SUGERIU e que esperam
    /// confirmação humana (NIVEIS §3.4: o worker sugere, o gerente aplica).
    /// </summary>
    private static async Task<IResult> Pendentes(
        HttpContext ctx, AppDbContext db, INiveisEquipeService niveis, CancellationToken ct)
    {
        if (await ExigirAsync(ctx, db, Permissoes.Niveis.Editar, ct) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var pendentes = await niveis.PendentesAsync(tenantId, ct);

        var items = pendentes.Select(p => new PendenteDaEquipeResponse(
            p.UserId, p.Nome, p.Papel.ToString(), Rotulos.Papel(p.Papel),
            MapasDaEquipe.Selo(p.De), MapasDaEquipe.Queda(p.Para), p.Pontos)).ToList();

        return Results.Ok(new PendentesDaEquipeResponse(items, items.Count));
    }

    /// <summary>
    /// <c>POST /api/niveis/equipe/{userId}/nivel</c> — aplica a subida ou CONFIRMA a queda. Motivo
    /// obrigatório, sempre auditado (NIVEIS §3.4).
    ///
    /// <para>
    /// Mandar o nível que a pessoa JÁ TEM, quando há queda pendente, é a forma de RECUSAR a
    /// sugestão: a pendência sai da fila e a recusa fica na auditoria com o motivo e o nome de quem
    /// decidiu. Sem isso, a única saída do gerente que discorda do cálculo seria ignorar a
    /// pendência para sempre.
    /// </para>
    /// </summary>
    private static async Task<IResult> AplicarNivel(
        Guid userId, AplicarNivelRequest req, HttpContext ctx, AppDbContext db,
        INiveisEquipeService niveis, IUnitOfWork uow, IFileStorage storage, CancellationToken ct)
    {
        if (await ExigirAsync(ctx, db, Permissoes.Niveis.Editar, ct) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        if (req.NivelId is not { } nivelId || nivelId == Guid.Empty)
            return Erros.BadRequest("Informe o degrau que a pessoa vai ocupar.");

        if (string.IsNullOrWhiteSpace(req.Motivo))
            return Erros.BadRequest(
                "Diga por que o nível está mudando. O motivo fica no histórico da pessoa, e é o que explica a decisão seis meses depois.",
                CodigosDeNiveis.MotivoObrigatorio);

        var falha = await niveis.AplicarNivelAsync(
            tenantId, userId, nivelId, req.Motivo, Usuario.UserId(ctx), Usuario.Nome(ctx), ct);
        if (falha is not null) return ErroHttp(falha);

        await uow.CommitAsync(ct);

        var (detalhe, erroDeLeitura) = await niveis.VerAsync(tenantId, userId, comHistorico: true, ct);
        if (erroDeLeitura is not null) return ErroHttp(erroDeLeitura);

        return Results.Ok(Mapear(detalhe!, Usuario.UserId(ctx) == userId, storage));
    }

    // ───────────────────────── Guardas ─────────────────────────

    /// <summary>
    /// As duas flags de NIVEIS §4. Devolve <c>409 niveis_desligado</c> (API §24) com a mensagem
    /// dizendo QUAL chave está desligada — "está desligado" sem dizer onde ligar manda o dono caçar
    /// a configuração.
    /// </summary>
    private static async Task<IResult?> ExigirModuloAsync(AppDbContext db, CancellationToken ct)
    {
        var flags = await db.TenantSettings.AsNoTracking()
            .Select(s => new { s.TiersEnabled, s.TeamLevelsEnabled })
            .FirstOrDefaultAsync(ct);

        if (flags is null || !flags.TiersEnabled)
            return Erros.Conflict(
                "O módulo de níveis está desligado. Ligue em Configurações › Módulos para usar níveis de cliente e de equipe.",
                CodigosDeNiveis.NiveisDesligado);

        if (!flags.TeamLevelsEnabled)
            return Erros.Conflict(
                "Os níveis da equipe estão desligados. Ligue em Configurações › Níveis, na aba Equipe.",
                CodigosDeNiveis.NiveisDesligado);

        return null;
    }

    /// <summary>Flag primeiro, permissão depois — ver o resumo da classe.</summary>
    private static async Task<IResult?> ExigirAsync(
        HttpContext ctx, AppDbContext db, string permissao, CancellationToken ct)
    {
        if (await ExigirModuloAsync(db, ct) is { } desligado) return desligado;
        return Permissoes.Exigir(ctx, permissao);
    }

    /// <summary>Dono e Gerente: <c>niveis.equipe_ver</c> no modo <c>Total</c> (REQUISITOS §3).</summary>
    private static bool PodeVerTodos(HttpContext ctx) =>
        Permissoes.ModoDe(Usuario.Role(ctx), Permissoes.Niveis.EquipeVer) == Permissoes.Modo.Total;

    private static bool VeOsOutros(HttpContext ctx, bool muralLigado) => PodeVerTodos(ctx) || muralLigado;

    private static async Task<bool> MuralLigadoAsync(AppDbContext db, CancellationToken ct) =>
        await db.TenantSettings.AsNoTracking().Select(s => s.TeamRankingPublic).FirstOrDefaultAsync(ct);

    // ───────────────────────── Mapa e erro ─────────────────────────

    private static DetalheDaEquipeResponse Mapear(DetalheDaPessoa d, bool souEu, IFileStorage storage) =>
        new(d.UserId,
            d.Nome,
            d.Papel.ToString(),
            Rotulos.Papel(d.Papel),
            FotoDePerfil.Url(storage, d.AvatarUrl),
            MapasDaEquipe.Selo(d.Nivel),
            d.Pontos,
            d.NivelDesde,
            d.CalculadoEm,
            d.JanelaDias,
            d.Proximo is null
                ? null
                : new ProximoNivelResponse(d.Proximo.Id, d.Proximo.Nome, d.Proximo.Cor, d.Proximo.Ordem,
                    d.Proximo.Requisito, d.Proximo.Faltam),
            d.Pendente is null ? null : MapasDaEquipe.Queda(d.Pendente),
            d.Metricas.Select(MapasDaEquipe.Metrica).ToList(),
            d.Historico.Select(h => new ItemDoHistoricoResponse(h.De, h.Para, h.Motivo, h.Automatico, h.Por, h.Em)).ToList(),
            d.Observacao,
            souEu);

    /// <summary>Traduz o erro do serviço para a resposta de API §0/§24.</summary>
    private static IResult ErroHttp(NiveisEquipeErro erro) => erro switch
    {
        { NaoEncontrado: true } => Erros.NotFound(erro.Mensagem),
        { Conflito: true } => Erros.Conflict(erro.Mensagem, erro.Code),
        _ => Erros.BadRequest(erro.Mensagem, erro.Code),
    };
}
