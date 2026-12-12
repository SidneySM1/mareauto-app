using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Meta;
using Microsoft.Extensions.Logging;

namespace MareAuto.API.Endpoints.Integracoes;

/// <summary>
/// Webhook de entrada da <b>WhatsApp Cloud API</b> (Meta), em duas rotas na mesma URL —
/// <c>/api/webhooks/meta/{tenantKey}</c>:
///
/// <list type="bullet">
///   <item><b>GET</b> — verificação da URL. A Meta chama
///     <c>?hub.mode=subscribe&amp;hub.verify_token=…&amp;hub.challenge=…</c> e espera o challenge de
///     volta em TEXTO PURO. Token que não casa recebe <c>403</c>, nunca o challenge.</item>
///   <item><b>POST</b> — as mensagens e os status. O corpo é conferido contra
///     <c>X-Hub-Signature-256</c> ANTES de qualquer leitura; sem isso a rota seria uma porta aberta
///     para aprovar orçamento de cliente alheio (o fluxo "responda APROVO", ORC-12, aprova de
///     verdade e registra evidência).</item>
/// </list>
///
/// Rota anônima, como <c>POST /api/webhooks/uazapi/{tenantKey}</c> e
/// <c>POST /api/webhooks/pagamentos/…</c> — mais uma exceção nominal de CONTEXTO §4.4, com a mesma
/// defesa em duas camadas: a <c>tenantKey</c> assinada na URL diz DE QUEM é o webhook, e a
/// assinatura do corpo diz que foi a META quem mandou.
///
/// <b>Códigos de resposta, e por quê:</b> assinatura que não casa recebe <c>401</c>, porque não é a
/// Meta falando e não há nada a reenfileirar. Todo o resto — <c>tenantKey</c> inválida (não se
/// revela quais oficinas existem), corpo ilegível, falha no meio do processamento — recebe
/// <c>200</c>, senão a Meta repete o mesmo POST por horas e chega a desativar a inscrição.
///
/// <b>Escopo: <c>statuses</c> é lido, mas não dá baixa na fila.</b> O corpo da Meta também traz
/// entrega/leitura/falha das mensagens que a oficina mandou, casáveis com
/// <c>OutboxMessage.ProviderMessageId</c>. A baixa NÃO é feita aqui de propósito: quem escreve
/// estado de envio na fila é o <c>OutboxWorker</c> (de outro agente, em mudança agora), "entregue"
/// e "lido" não existem em <c>OutboxStatus</c> e inventá-los pede campo novo e migração. Os status
/// ficam no log, e a baixa entra junto com o dono da fila.
/// </summary>
public sealed class MetaWebhookEndpoints : IEndpointModule
{
    /// <summary>Corpo maior que isto é lixo ou ataque: lemos só o começo (e a assinatura não vai casar).</summary>
    private const int MaxBytes = 256 * 1024;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/webhooks/meta/{tenantKey}", Verificar)
            .WithTags("Webhooks")
            .AllowAnonymous()
            .RequireRateLimiting(LimiteDeRequisicoes.Public);

        app.MapPost("/api/webhooks/meta/{tenantKey}", Receber)
            .WithTags("Webhooks")
            .AllowAnonymous()
            .RequireRateLimiting(LimiteDeRequisicoes.Public);
    }

    /// <summary>GET de verificação: devolve o <c>hub.challenge</c> em texto puro, ou 403.</summary>
    private static async Task<IResult> Verificar(string tenantKey, HttpContext ctx, InboundWebhookService servico,
        IIntegrationSettingsReader integracoes, ILogger<MetaWebhookEndpoints> log, CancellationToken ct)
    {
        try
        {
            var oficina = await servico.TenantAsync(tenantKey, ct);
            if (oficina is null) return Results.StatusCode(StatusCodes.Status403Forbidden);

            var (credenciais, _) = await WebhookDaMeta.CredenciaisAsync(integracoes, oficina.Id, ct);

            var q = ctx.Request.Query;
            var desafio = WebhookDaMeta.DesafioDaVerificacao(
                q["hub.mode"], q["hub.verify_token"], q["hub.challenge"], credenciais.TokenDeVerificacao);

            if (desafio is null)
            {
                log.LogWarning("Verificação do webhook da Meta recusada (modo ou verify token não casam).");
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            // Texto puro: a Meta compara byte a byte e rejeita JSON.
            return Results.Text(desafio, "text/plain");
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Falha na verificação do webhook da Meta.");
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }
    }

    private static async Task<IResult> Receber(string tenantKey, HttpContext ctx, InboundWebhookService servico,
        IIntegrationSettingsReader integracoes, CurrentTenant tenant, IUnitOfWork uow,
        ILogger<MetaWebhookEndpoints> log, CancellationToken ct)
    {
        try
        {
            // Os BYTES exatos, antes de qualquer desserialização: a assinatura é sobre eles.
            var corpo = await LerCorpoAsync(ctx, ct);

            var oficina = await servico.TenantAsync(tenantKey, ct);
            if (oficina is null) return Results.Ok(new { ok = true });

            // Rota anônima: o tenant do webhook define o recorte do AppDbContext na mão.
            tenant.Definir(oficina.Id);

            var (credenciais, _) = await WebhookDaMeta.CredenciaisAsync(integracoes, oficina.Id, ct);

            var r = await RecepcaoDaMeta.ReceberAsync(servico, oficina,
                ctx.Request.Headers[WebhookDaMeta.HeaderDaAssinatura], corpo, credenciais.AppSecret, log, ct);

            // Assinatura errada = nada foi lido e nada foi gravado. 401 e ponto: não é a Meta.
            if (!r.AssinaturaOk) return Results.StatusCode(StatusCodes.Status401Unauthorized);

            if (r.Processadas.Any(p => p.Aceito)) await uow.CommitAsync(ct);

            return Results.Ok(new { ok = true });
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Falha ao processar o webhook da Meta.");
            return Results.Ok(new { ok = true });
        }
    }

    private static async Task<byte[]> LerCorpoAsync(HttpContext ctx, CancellationToken ct)
    {
        using var memoria = new MemoryStream();
        var buffer = new byte[8 * 1024];
        int lidos;
        while (memoria.Length < MaxBytes && (lidos = await ctx.Request.Body.ReadAsync(buffer, ct)) > 0)
            memoria.Write(buffer, 0, lidos);
        return memoria.ToArray();
    }
}
