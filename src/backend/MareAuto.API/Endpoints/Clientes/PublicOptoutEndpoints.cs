using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Customers;
using MareAuto.Infrastructure.Services.Storage;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Clientes;

/// <summary>
/// <c>/api/public/optout/{token}</c> (API §4.1) — AllowAnonymous, política de limite <c>public</c>.
/// Alvo do <c>{{link.optout}}</c> obrigatório em toda mensagem de marketing (RN-33), da palavra SAIR
/// no webhook de entrada e do "Não quero receber mensagens" em <c>/p/os/{token}</c>.
///
/// Token de escopo <c>optout</c> assinado sobre <c>Customer.PublicTokenVersion</c> (FUN-11): nada é
/// persistido e incrementar a versão mata todos os links antigos. Token inválido, de outro escopo ou
/// de versão antiga responde o MESMO <c>404 link_invalido</c> — não se confirma a existência de
/// cliente para quem tem um link qualquer.
///
/// As consultas usam <c>IgnoreQueryFilters</c>: a rota é anônima, não há tenant nos claims e o filtro
/// global está desligado; o recorte vem do próprio token (o id está dentro dele).
/// </summary>
public sealed class PublicOptoutEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/public/optout")
            .WithTags("Público")
            .AllowAnonymous()
            .RequireRateLimiting(LimiteDeRequisicoes.Public);

        g.MapGet("/{token}", Consultar);
        g.MapPost("/{token}", Salvar);
    }

    private static async Task<IResult> Consultar(string token, AppDbContext db, IPublicLinkTokens tokens, CancellationToken ct)
    {
        var cliente = await ResolverAsync(token, db, tokens, ct);
        if (cliente is null) return LinkInvalido();

        var tenant = await db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == cliente.TenantId, ct);
        if (tenant is null || !tenant.IsActive) return LinkInvalido();

        return Results.Ok(new OptOutResposta(
            new OptOutCliente(cliente.PrimeiroNome),
            new OptOutOficina(tenant.NomeExibicao, EnderecoDeArquivo.Estavel(tenant.LogoUrl), tenant.Phone),
            cliente.WhatsAppMarketingAllowed,
            cliente.WhatsAppTransactionalAllowed));
    }

    private static async Task<IResult> Salvar(string token, OptOutRequest req, AppDbContext db, IPublicLinkTokens tokens,
        IConsentService consentimentos, IUnitOfWork uow, IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        var cliente = await ResolverAsync(token, db, tokens, ct, rastrear: true);
        if (cliente is null) return LinkInvalido();

        var tenant = await db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == cliente.TenantId, ct);
        if (tenant is null || !tenant.IsActive) return LinkInvalido();

        var ip = Usuario.Ip(ctx);
        var transacionalPedido = req.Transacional ?? cliente.WhatsAppTransactionalAllowed;
        var mudouMarketing = cliente.WhatsAppMarketingAllowed != req.Marketing;
        var mudouTransacional = cliente.WhatsAppTransactionalAllowed != transacionalPedido;

        if (mudouMarketing)
            consentimentos.Registrar(cliente, ConsentChannel.WhatsApp, ConsentPurpose.Marketing, req.Marketing,
                ConsentSource.PublicLink, "decisão do cliente na página de preferências", usuarioId: null, ip);

        if (mudouTransacional)
            consentimentos.Registrar(cliente, ConsentChannel.WhatsApp, ConsentPurpose.Transactional, transacionalPedido,
                ConsentSource.PublicLink, "decisão do cliente na página de preferências", usuarioId: null, ip);

        if (mudouMarketing || mudouTransacional)
        {
            var saiuDeAlgo = (mudouMarketing && !req.Marketing) || (mudouTransacional && !transacionalPedido);

            // Ator "Cliente": a ação veio do link público, não de alguém da equipe.
            log.Log(cliente.TenantId, null, ActivityLogger.AtorCliente, nameof(Customer), cliente.Id,
                saiuDeAlgo ? "cliente.optout" : "cliente.optin",
                new { marketing = req.Marketing, transacional = transacionalPedido, origem = "PublicLink", ip }, highlight: saiuDeAlgo);

            // A Recepção é avisada in-app só quando o cliente DESLIGA algo (NOTIFICACOES §3).
            if (saiuDeAlgo)
                db.AddEvent(new CustomerOptedOutEvent(cliente, TipoDeOptOut(mudouMarketing && !req.Marketing, mudouTransacional && !transacionalPedido),
                    "link público", actorId: null, reativo: true));

            await uow.CommitAsync(ct);
        }

        return Results.Ok(new OptOutSalvo(true, cliente.WhatsAppMarketingAllowed, cliente.WhatsAppTransactionalAllowed));
    }

    /// <summary>
    /// Lê o id do token, carrega o cliente e só então confere a assinatura contra a versão ATUAL —
    /// é o que faz a rotação de <c>PublicTokenVersion</c> revogar links sem guardar token nenhum.
    /// </summary>
    private static async Task<Customer?> ResolverAsync(string? token, AppDbContext db, IPublicLinkTokens tokens,
        CancellationToken ct, bool rastrear = false)
    {
        if (!tokens.TryReadId(token, out var id)) return null;

        var consulta = db.Customers.IgnoreQueryFilters().Where(c => c.Id == id);
        var cliente = rastrear
            ? await consulta.FirstOrDefaultAsync(ct)
            : await consulta.AsNoTracking().FirstOrDefaultAsync(ct);

        if (cliente is null) return null;
        if (!tokens.Validate(token, PublicLinkScopes.OptOut, cliente.PublicTokenVersion)) return null;
        return cliente;
    }

    private static string TipoDeOptOut(bool marketing, bool transacional) => (marketing, transacional) switch
    {
        (true, true) => "todas as mensagens",
        (true, false) => "as mensagens de novidades e lembretes",
        (false, true) => "os avisos sobre o serviço",
        _ => "mensagens",
    };

    /// <summary>Mensagem genérica (FUN-11): não revela se o cliente existe nem qual oficina é.</summary>
    private static IResult LinkInvalido() =>
        Erros.NotFound("Este link não é válido ou expirou. Peça um novo para a oficina.", Erros.Codigos.LinkInvalido);
}
