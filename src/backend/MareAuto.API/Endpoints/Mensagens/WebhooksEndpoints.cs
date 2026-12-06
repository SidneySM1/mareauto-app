using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.Extensions.Logging;

namespace MareAuto.API.Endpoints.Mensagens;

/// <summary>
/// <c>POST /api/webhooks/uazapi/{tenantKey}</c> (API §15.4; MSG-11) — a ÚNICA rota anônima deste
/// módulo, e uma das exceções nominais de CONTEXTO §4.4.
///
/// Responde <c>200 {ok:true}</c> SEMPRE: com <c>tenantKey</c> inválido (para não revelar quais
/// oficinas existem), com payload que não é JSON e mesmo quando o processamento falha — um webhook
/// que responde erro faz o provedor reenfileirar e repetir para sempre.
/// </summary>
public sealed class WebhooksEndpoints : IEndpointModule
{
    /// <summary>Corpo maior que isto é lixo ou ataque: lemos só o começo.</summary>
    private const int MaxBytes = 256 * 1024;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/webhooks/uazapi/{tenantKey}", Receber)
            .WithTags("Webhooks")
            .AllowAnonymous()
            .RequireRateLimiting(LimiteDeRequisicoes.Public);
    }

    private static async Task<IResult> Receber(string tenantKey, HttpContext ctx, InboundWebhookService servico,
        CurrentTenant tenant, IUnitOfWork uow, ILogger<WebhooksEndpoints> log, CancellationToken ct)
    {
        try
        {
            var corpo = await LerCorpoAsync(ctx, ct);

            // Rota anônima: o tenant do webhook define o recorte do AppDbContext na mão.
            var oficina = await servico.TenantAsync(tenantKey, ct);
            if (oficina is null) return Results.Ok(new { ok = true });
            tenant.Definir(oficina.Id);

            var resultado = await servico.ProcessarAsync(tenantKey, corpo, ct);
            if (resultado.Aceito) await uow.CommitAsync(ct);

            return Results.Ok(new { ok = true });
        }
        catch (Exception ex)
        {
            // Nunca devolve erro: o provedor repetiria em laço. O log é o rastro para investigar.
            log.LogError(ex, "Falha ao processar o webhook da uazapi.");
            return Results.Ok(new { ok = true });
        }
    }

    private static async Task<string> LerCorpoAsync(HttpContext ctx, CancellationToken ct)
    {
        using var leitor = new StreamReader(ctx.Request.Body);
        var buffer = new char[MaxBytes];
        var lidos = await leitor.ReadBlockAsync(buffer.AsMemory(), ct);
        return new string(buffer, 0, lidos);
    }
}
