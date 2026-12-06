using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace MareAuto.API.Endpoints.Auditoria;

/// <summary>
/// <c>/api/auditoria</c> (API §21; AUD-01). Módulo SÓ DE LEITURA sobre o <c>ActivityLog</c> que a
/// fundação grava: lista paginada com filtros, detalhe com o diff e exportação CSV. Toda rota exige
/// <c>auditoria.ver</c> (Dono e Gerente — REQUISITOS §3).
///
/// Nenhuma consulta usa <c>IgnoreQueryFilters</c>: o recorte por oficina é o filtro global do
/// <c>AppDbContext</c>, então não há caminho em que o log de outro tenant apareça (coberto por teste).
/// </summary>
public sealed class AuditoriaEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auditoria")
            .WithTags("Auditoria")
            .RequireAuthorization()
            .RequireRateLimiting(LimiteDeRequisicoes.Api);

        g.MapGet("/", Listar);
        g.MapGet("/filtros", Filtros);
        g.MapGet("/csv", ExportarCsv);
        g.MapGet("/{id:guid}", Detalhe);
    }

    /// <summary>
    /// <c>GET /api/auditoria?entidade=&amp;entidadeId=&amp;acao=&amp;atorId=&amp;de=&amp;ate=&amp;destaque=&amp;q=</c>
    /// — paginado (API §0), mais recente primeiro.
    /// </summary>
    private static async Task<IResult> Listar(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (!Permissoes.Pode(ctx, Permissoes.Auditoria.Ver)) return Erros.Forbidden();

        var timezone = await TimezoneAsync(ctx, db, ct);
        var filtro = AuditoriaConsulta.LerFiltro(ctx.Request, timezone);
        var pagina = Paginacao.Ler(ctx.Request);

        return Results.Ok(await AuditoriaConsulta.PaginarAsync(db.ActivityLogs.AsNoTracking(), filtro, pagina, ct));
    }

    /// <summary>
    /// <c>GET /api/auditoria/{id}</c> — <c>changesJson</c> completo e o diff pronto. 404 também quando o
    /// registro é de outra oficina (o filtro global o esconde, e a mensagem não revela que ele existe).
    /// </summary>
    private static async Task<IResult> Detalhe(Guid id, HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (!Permissoes.Pode(ctx, Permissoes.Auditoria.Ver)) return Erros.Forbidden();

        var log = await db.ActivityLogs.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        if (log is null) return Erros.NotFound("Registro de auditoria não encontrado.");

        return Results.Ok(AuditoriaConsulta.ParaDetalhe(log));
    }

    /// <summary>
    /// <c>GET /api/auditoria/filtros</c> — opções da barra de filtro (autores, tipos de entidade e ações)
    /// com a contagem de cada uma, já recortadas pelos MESMOS filtros da lista. Existe para a tela não
    /// precisar do módulo <c>equipe</c> só para montar o Select de autor, e para não oferecer opção que
    /// não devolveria nada.
    /// </summary>
    private static async Task<IResult> Filtros(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (!Permissoes.Pode(ctx, Permissoes.Auditoria.Ver)) return Erros.Forbidden();

        var timezone = await TimezoneAsync(ctx, db, ct);
        // O filtro de dimensão não limita a própria dimensão: com um autor escolhido, a lista de autores
        // continua inteira (senão o usuário fica preso no filtro que acabou de aplicar).
        var filtro = AuditoriaConsulta.LerFiltro(ctx.Request, timezone);
        var basePeriodo = AuditoriaConsulta.Filtrar(db.ActivityLogs.AsNoTracking(),
            new AuditoriaConsulta.Filtro(De: filtro.De, Ate: filtro.Ate, Busca: filtro.Busca));

        var atores = await basePeriodo
            .GroupBy(e => new { e.ActorId, e.ActorName })
            .Select(grupo => new { grupo.Key.ActorId, grupo.Key.ActorName, Total = grupo.Count() })
            .ToListAsync(ct);

        var entidades = await basePeriodo
            .GroupBy(e => e.EntityType)
            .Select(grupo => new { Tipo = grupo.Key, Total = grupo.Count() })
            .ToListAsync(ct);

        var acoes = await basePeriodo
            .GroupBy(e => e.Action)
            .Select(grupo => new { Acao = grupo.Key, Total = grupo.Count() })
            .ToListAsync(ct);

        return Results.Ok(new AuditoriaOpcoes(
            Atores: atores
                // Mesmo ator com nomes diferentes (renomeado depois) soma numa só opção.
                .GroupBy(a => a.ActorId?.ToString() ?? a.ActorName)
                .Select(grupo => new OpcaoFiltro(grupo.Key, grupo.OrderByDescending(a => a.Total).First().ActorName, grupo.Sum(a => a.Total)))
                .OrderBy(o => o.Label, StringComparer.CurrentCulture)
                .ToList(),
            Entidades: entidades
                .Select(e => new OpcaoFiltro(e.Tipo, Rotulos.Entidade(e.Tipo), e.Total))
                .OrderBy(o => o.Label, StringComparer.CurrentCulture)
                .ToList(),
            Acoes: acoes
                .Select(a => new OpcaoFiltro(a.Acao, Rotulos.Acao(a.Acao), a.Total))
                .OrderBy(o => o.Label, StringComparer.CurrentCulture)
                .ToList()));
    }

    /// <summary>
    /// <c>GET /api/auditoria/csv</c> — mesmos filtros da lista, até
    /// <see cref="AuditoriaConsulta.MaxLinhasCsv"/> linhas, data/hora no fuso da oficina.
    /// </summary>
    private static async Task<IResult> ExportarCsv(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (!Permissoes.Pode(ctx, Permissoes.Auditoria.Ver)) return Erros.Forbidden();

        var timezone = await TimezoneAsync(ctx, db, ct);
        var filtro = AuditoriaConsulta.LerFiltro(ctx.Request, timezone);

        var logs = await AuditoriaConsulta
            .Ordenar(AuditoriaConsulta.Filtrar(db.ActivityLogs.AsNoTracking(), filtro), new ParametrosDePagina(1, 1, "-at", null))
            .Take(AuditoriaConsulta.MaxLinhasCsv)
            .ToListAsync(ct);

        var csv = AuditoriaConsulta.MontarCsv(logs, timezone);
        ctx.Response.Headers[HeaderNames.ContentDisposition] =
            $"attachment; filename=\"{AuditoriaConsulta.NomeArquivoCsv(timezone)}\"";

        return Results.Text(csv, "text/csv", System.Text.Encoding.UTF8);
    }

    /// <summary>
    /// Fuso da oficina (<c>Tenant.Timezone</c>, padrão <c>America/Sao_Paulo</c>) — usado para resolver
    /// <c>de</c>/<c>ate</c> sem hora e para a data/hora do CSV. <c>Tenant</c> está fora do filtro global
    /// (DOMINIO §1), por isso a busca é pelo id do token.
    /// </summary>
    private static async Task<string?> TimezoneAsync(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return null;
        return await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.Timezone).FirstOrDefaultAsync(ct);
    }
}
