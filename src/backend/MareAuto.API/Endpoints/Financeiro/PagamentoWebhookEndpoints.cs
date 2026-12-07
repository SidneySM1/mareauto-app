using MareAuto.API.Hospedagem;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Finance;
using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.API.Endpoints.Financeiro;

/// <summary>
/// <c>POST /api/webhooks/pagamentos/{provedor}/{tenantKey}</c> (API §18.1; FIN-09) — o aviso do Asaas ou do
/// Stripe de que o PIX caiu. Rota ANÔNIMA, como o webhook da uazapi, e com as mesmas três regras:
///
/// <list type="number">
///   <item><b>Responde 200 sempre.</b> Chave errada, corpo ilegível, falha no meio — tudo 200. Erro
///     faz o provedor reenfileirar e repetir por horas, e um deles desliga o endpoint depois de
///     tantas falhas seguidas.</item>
///   <item><b>Duas camadas de autenticação.</b> A <c>tenantKey</c> da URL (HMAC do slug, derivada com
///     sal PRÓPRIO do PIX — URL de webhook de WhatsApp vazada não dá baixa em pagamento) e, dentro,
///     a assinatura do provedor: token <c>asaas-access-token</c> no Asaas, HMAC-SHA256 do corpo cru
///     no Stripe. Sem as duas, nada é aplicado.</item>
///   <item><b>O corpo é lido CRU e uma vez.</b> A assinatura do Stripe é sobre os bytes exatos:
///     desserializar e reserializar invalida a conferência.</item>
/// </list>
///
/// Não é esta rota que decide se o dinheiro entrou — é o <see cref="PaymentChargeService"/>, que também
/// atende a consulta da tela. Aqui só se resolve "de quem é este webhook".
/// </summary>
public sealed class PagamentoWebhookEndpoints : IEndpointModule
{
    /// <summary>Corpo maior que isto é lixo ou ataque: lemos só o começo.</summary>
    private const int MaxBytes = 256 * 1024;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/webhooks/pagamentos/{provedor}/{tenantKey}", Receber)
            .WithTags("Webhooks")
            .AllowAnonymous()
            .RequireRateLimiting(LimiteDeRequisicoes.Public);
    }

    private static async Task<IResult> Receber(string provedor, string tenantKey, HttpContext ctx,
        AppDbContext db, CurrentTenant tenant, PaymentChargeService cobrancas, PagamentoWebhookTenantKey chaves,
        ILogger<PagamentoWebhookEndpoints> log, CancellationToken ct)
    {
        try
        {
            var qual = provedor.Trim().ToLowerInvariant() switch
            {
                "asaas" => PaymentProvider.Asaas,
                "stripe" => PaymentProvider.Stripe,
                _ => (PaymentProvider?)null,
            };
            if (qual is null) return Results.Ok(new { ok = true });

            var corpo = await LerCorpoAsync(ctx, ct);

            var oficina = await TenantAsync(db, chaves, tenantKey, ct);
            if (oficina is null) return Results.Ok(new { ok = true });

            // Rota anônima: o recorte do AppDbContext é definido na mão, como no webhook da uazapi.
            tenant.Definir(oficina.Value);

            var headers = ctx.Request.Headers
                .ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase);

            await cobrancas.ProcessarWebhookAsync(oficina.Value, qual.Value, corpo, headers, ct);

            return Results.Ok(new { ok = true });
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Falha ao processar o webhook de PIX ({Provedor}).", provedor);
            return Results.Ok(new { ok = true });
        }
    }

    /// <summary>
    /// Acha o tenant pela chave da URL. O slug sai da própria chave (como no webhook da uazapi), e a
    /// assinatura é conferida em tempo fixo contra aquele tenant.
    /// </summary>
    private static async Task<Guid?> TenantAsync(AppDbContext db, PagamentoWebhookTenantKey chaves, string tenantKey,
        CancellationToken ct)
    {
        var slug = WebhookTenantKey.SlugDe(tenantKey);
        if (string.IsNullOrWhiteSpace(slug)) return null;

        var tenant = await db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.Slug == slug)
            .Select(t => new { t.Id, t.Slug, t.PublicTokenVersion, t.IsActive })
            .FirstOrDefaultAsync(ct);

        if (tenant is null || !tenant.IsActive) return null;
        if (!chaves.Conferir(tenantKey, tenant.Slug, tenant.Id, tenant.PublicTokenVersion)) return null;

        return tenant.Id;
    }

    private static async Task<string> LerCorpoAsync(HttpContext ctx, CancellationToken ct)
    {
        using var leitor = new StreamReader(ctx.Request.Body);
        var buffer = new char[MaxBytes];
        var lidos = await leitor.ReadBlockAsync(buffer.AsMemory(), ct);
        return new string(buffer, 0, lidos);
    }
}
