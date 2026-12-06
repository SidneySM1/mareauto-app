using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Mensagens;

/// <summary>
/// <c>/api/notificacoes</c> (API §15.3; MSG-07): o sino. Sempre do usuário LOGADO — não existe rota
/// para ler a notificação de outra pessoa, nem com permissão de gerente.
/// </summary>
public sealed class NotificacoesEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/notificacoes").WithTags("Notificações").RequireAuthorization();

        g.MapGet("/", Listar);
        g.MapGet("/contador", Contador);
        g.MapPost("/{id:guid}/lida", MarcarLida);
        g.MapPost("/lidas", MarcarTodasLidas);
    }

    private static async Task<IResult> Listar(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Notificacoes.Proprias) is { } erro) return erro;
        if (Usuario.UserId(ctx) is not Guid userId) return Erros.Unauthorized();
        var tenantId = Usuario.Tenant(ctx);

        var p = Paginacao.Ler(ctx.Request);
        var minhas = db.Notifications.AsNoTracking().Where(n => n.TenantId == tenantId && n.UserId == userId);

        var q = minhas;
        if (ctx.Request.Query["naoLidas"].FirstOrDefault() is "true" or "1")
            q = q.Where(n => n.ReadAt == null);

        var eventKey = ctx.Request.Query["eventKey"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(eventKey)) q = q.Where(n => n.EventKey == eventKey);

        var total = await q.CountAsync(ct);
        var itens = await q
            // Não lidas primeiro e, dentro disso, as mais novas (TELAS §3.27).
            .OrderBy(n => n.ReadAt == null ? 0 : 1)
            .ThenByDescending(n => n.CreatedAt)
            .Aplicar(p)
            .ToListAsync(ct);

        var naoLidas = await minhas.CountAsync(n => n.ReadAt == null, ct);

        var tipos = await minhas
            .GroupBy(n => n.EventKey)
            .Select(grupo => new { EventKey = grupo.Key, Total = grupo.Count() })
            .ToListAsync(ct);

        return Results.Ok(new NotificacoesResponse(
            itens.Select(Mapear).ToList(),
            total, p.Page, p.PageSize, naoLidas,
            tipos.Select(t => new TipoDeNotificacaoDto(
                    t.EventKey,
                    MessagingSeedDefaults.Buscar(t.EventKey)?.Rotulo ?? t.EventKey,
                    t.Total))
                .OrderByDescending(t => t.Total)
                .ToList()));
    }

    /// <summary>Badge do sino: resposta mínima, chamada a cada 30 s pelo front.</summary>
    private static async Task<IResult> Contador(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Usuario.UserId(ctx) is not Guid userId) return Erros.Unauthorized();
        var tenantId = Usuario.Tenant(ctx);

        var naoLidas = await db.Notifications.AsNoTracking()
            .CountAsync(n => n.TenantId == tenantId && n.UserId == userId && n.ReadAt == null, ct);
        return Results.Ok(new ContadorResponse(naoLidas));
    }

    private static async Task<IResult> MarcarLida(Guid id, HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Usuario.UserId(ctx) is not Guid userId) return Erros.Unauthorized();
        var tenantId = Usuario.Tenant(ctx);

        var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId && x.UserId == userId, ct);
        if (n is null) return Erros.NotFound("Notificação não encontrada.");

        // Sem ActivityLog: ler o próprio sino não é mutação de negócio e encheria a auditoria.
        n.ReadAt ??= DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.Ok(Mapear(n));
    }

    private static async Task<IResult> MarcarTodasLidas(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Usuario.UserId(ctx) is not Guid userId) return Erros.Unauthorized();
        var tenantId = Usuario.Tenant(ctx);
        var agora = DateTime.UtcNow;

        var marcadas = await db.Notifications
            .Where(n => n.TenantId == tenantId && n.UserId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, agora), ct);

        return Results.Ok(new { marcadas, naoLidas = 0 });
    }

    private static NotificacaoDto Mapear(Notification n) => new(
        n.Id, n.EventKey, n.Title, n.Body, n.Severity.ToString(), n.Link,
        n.EntityType, n.EntityId, n.CreatedAt, n.ReadAt);
}
