using System.Text.Json.Nodes;
using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Ai;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Payments;
using MareAuto.Infrastructure.Services.Uazapi;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Integracoes;

/// <summary>
/// <c>/api/integracoes</c> (API §16) — tela única de integrações (TELAS §3.28).
/// Fora daqui, por propriedade de módulo: <c>placa/testar</c>, <c>fipe/*</c> e <c>imagens/*</c>
/// são do módulo <c>veiculos</c> (PLANO §3.4), que mapeia essas rotas no mesmo prefixo.
///
/// Invariantes desta tela:
/// <list type="bullet">
/// <item>o valor de um segredo nunca sai numa resposta — só <c>{configurado, final4}</c>;</item>
/// <item>segredo em branco no <c>PUT</c> não apaga o que está salvo; <c>limparSegredos</c> apaga;</item>
/// <item>URL informada pelo usuário passa pelo <see cref="GuardaDeUrl"/> (https + bloqueio de rede interna);</item>
/// <item>após salvar o backend testa <b>sem bloquear</b> o resultado e devolve <c>teste:{ok,detalhe}</c>;</item>
/// <item>o ActivityLog registra os NOMES dos campos tocados, nunca os valores.</item>
/// </list>
///
/// <para>
/// <b>Por que estas rotas pedem UM <see cref="IWhatsAppSender"/> e isso está certo aqui.</b>
/// Existem dois provedores registrados e quem injeta a interface recebe a última — a uazapi (ver a
/// ordem e o motivo em <see cref="IntegracoesModule"/>). Toda pergunta desta tela é sobre a
/// <b>SESSÃO</b>: estado do pareamento (<c>/uazapi/status</c> e os <c>extras</c> do GET), lista de
/// grupos (<c>/uazapi/grupos</c>) e o envio de teste do card da uazapi (<c>/uazapi/testar</c>). A
/// Meta não tem card, não tem sessão, não tem grupo e não tem o que testar aqui — logo a sessão é
/// exatamente o que se quer. A pergunta DIFERENTE, "existe canal para falar com o cliente?", é do
/// banner do Radar, e quem responde é o <c>RoteadorDeWhatsApp</c> (Meta configurada OU sessão
/// conectada); essa NÃO se responde com um <see cref="IWhatsAppSender"/> injetado sozinho.
/// </para>
/// </summary>
public sealed class IntegracoesEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/integracoes")
            .WithTags("Integrações")
            .RequireAuthorization()
            .RequireRateLimiting(LimiteDeRequisicoes.Api);

        g.MapGet("/", Listar);
        g.MapGet("/{provider}", Obter);
        g.MapPut("/{provider}", Salvar);

        // uazapi
        g.MapPost("/uazapi/testar", TestarEnvio).RequireRateLimiting(LimiteDeRequisicoes.IntegracoesTeste);
        g.MapGet("/uazapi/status", StatusDoWhatsApp);
        g.MapPost("/uazapi/grupos", ListarGrupos);
        g.MapPost("/uazapi/webhook/rotacionar", RotacionarWebhook);

        // KyLLM
        g.MapPost("/kyllm/testar", TestarIa).RequireRateLimiting(LimiteDeRequisicoes.IntegracoesTeste);
        g.MapGet("/kyllm/uso", UsoDaIa);

        // Teste genérico de qualquer card (storage, smtp, webhooks, pix…).
        g.MapPost("/{provider}/testar", TestarProvedor).RequireRateLimiting(LimiteDeRequisicoes.IntegracoesTeste);

        // PIX
        g.MapPost("/pix/previa", PreviaPix);
    }

    // ───────────────────────── Lista e detalhe ─────────────────────────

    private static async Task<IResult> Listar(HttpContext ctx, IntegrationSettingsService servico, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var visoes = await servico.ListarAsync(tenantId, ct);
        var lista = visoes.Select(v => new IntegracaoResumoResponse(
            v.Provider, v.Rotulo, v.Enabled, v.Status, v.StatusDetail, v.LastCheckedAt, v.Hint,
            TemSegredo: v.Segredos.Values.Any(s => s.Configurado),
            Disponivel: v.Disponivel ? true : "em_breve")).ToList();

        return Results.Ok(lista);
    }

    private static async Task<IResult> Obter(string provider, HttpContext ctx, IntegrationSettingsService servico,
        IConfiguration cfg, AppDbContext db, IWhatsAppSender whats,
        CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var visao = await servico.ObterAsync(tenantId, provider, ct);
        if (visao is null) return Erros.NotFound("Integração não encontrada.");

        var extras = await MontarExtrasAsync(visao, tenantId, cfg, db, whats, ct);
        return Results.Ok(Detalhe(visao, extras));
    }

    private static async Task<IResult> Salvar(string provider, SalvarIntegracaoRequest req, HttpContext ctx,
        IntegrationSettingsService servico, IntegrationTester testador, IActivityLogger log, IUnitOfWork uow,
        IConfiguration cfg, AppDbContext db, IWhatsAppSender whats,
        CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Editar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var info = ProvedoresDeIntegracao.Buscar(provider);
        if (info is null) return Erros.NotFound("Integração não encontrada.");
        if (!info.Disponivel)
            return Erros.BadRequest($"{info.Rotulo} ainda não está disponível. Este card é informativo.", "em_breve");

        // URLs informadas pelo usuário: https obrigatório e nada apontando para a rede interna.
        foreach (var campo in info.CamposUrl)
        {
            var valor = req.Config?[campo]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(valor)) continue;
            var veredito = await GuardaDeUrl.ValidarComDnsAsync(valor, ct);
            if (!veredito.Ok)
                return Erros.BadRequest(veredito.Mensagem!, veredito.Codigo!, new Dictionary<string, string> { [campo] = veredito.Mensagem! });
        }

        if (ValidarRegrasDoProvedor(info.Provider, req) is { } problema) return problema;

        var pedido = new IntegrationSettingsService.Pedido(req.Enabled, req.Config, req.Segredos, req.LimparSegredos);
        var (linha, mudancas) = await servico.SalvarAsync(tenantId, info.Provider, pedido, Usuario.UserId(ctx), ct);

        log.Log("IntegrationSetting", linha.Id, "integration.updated", new { provider = info.Provider, mudancas }, highlight: true);
        await uow.CommitAsync(ct);
        servico.InvalidarCache(tenantId, info.Provider);

        // Testa sem bloquear: um provedor fora do ar não impede o usuário de salvar a configuração.
        TesteResponse? teste = null;
        if (linha.Enabled)
        {
            var r = await testador.TestarAsync(tenantId, info.Provider, ct);
            await servico.AtualizarStatusAsync(tenantId, info.Provider, r.Status, r.Detalhe, r.NumeroPareado, ct);
            teste = new TesteResponse(r.Ok, r.Detalhe, r.Codigo);
        }

        var visao = await servico.ObterAsync(tenantId, info.Provider, ct);
        var extras = await MontarExtrasAsync(visao!, tenantId, cfg, db, whats, ct);
        return Results.Ok(Detalhe(visao!, extras, teste));
    }

    /// <summary>Regras que o usuário precisa ver antes de salvar (não dependem do provedor externo).</summary>
    private static IResult? ValidarRegrasDoProvedor(string provider, SalvarIntegracaoRequest req)
    {
        var cfg = req.Config;
        if (cfg is null) return null;

        switch (provider)
        {
            case IntegrationProviders.Uazapi:
                var grupo = cfg["grupoJid"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(grupo) && !grupo.EndsWith("@g.us", StringComparison.OrdinalIgnoreCase))
                    return Erros.Validacao(new Dictionary<string, string>
                    {
                        ["grupoJid"] = "Use o identificador do grupo, que termina em @g.us. Clique em \"Listar grupos\".",
                    });
                break;

            case IntegrationProviders.Plate:
                var provedor = cfg["provedor"]?.GetValue<string>();
                if (provedor is not null && provedor is not ("none" or "apiplacas" or "apibrasil"))
                    return Erros.Validacao(new Dictionary<string, string>
                    {
                        ["provedor"] = "Escolha entre Nenhum, API Placas ou API Brasil.",
                    });
                break;

            case IntegrationProviders.Pix:
                var nome = cfg["nomeRecebedor"]?.GetValue<string>();
                if (nome is { Length: > 25 })
                    return Erros.Validacao(new Dictionary<string, string>
                    {
                        ["nomeRecebedor"] = "O nome do recebedor do PIX aceita no máximo 25 caracteres.",
                    });
                var cidade = cfg["cidade"]?.GetValue<string>();
                if (cidade is { Length: > 15 })
                    return Erros.Validacao(new Dictionary<string, string>
                    {
                        ["cidade"] = "A cidade do recebedor do PIX aceita no máximo 15 caracteres.",
                    });
                break;

            case IntegrationProviders.Storage:
                var tipo = cfg["provider"]?.GetValue<string>();
                if (tipo is not null && !tipo.Equals("Local", StringComparison.OrdinalIgnoreCase)
                                     && !tipo.Equals("S3", StringComparison.OrdinalIgnoreCase))
                    return Erros.Validacao(new Dictionary<string, string>
                    {
                        ["provider"] = "Escolha entre Local e S3.",
                    });
                break;
        }

        return null;
    }

    // ───────────────────────── uazapi ─────────────────────────

    private static async Task<IResult> TestarEnvio(TestarEnvioRequest req, HttpContext ctx,
        IWhatsAppSender whats, IActivityLogger log, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Testar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        if (string.IsNullOrWhiteSpace(req.Numero))
            return Erros.BadRequest("Informe o número que vai receber a mensagem de teste.");

        string destino;
        try { destino = UazapiClient.NormalizarDestino(req.Numero); }
        catch (UazapiException)
        {
            return Erros.BadRequest("Número inválido. Use DDD + número, por exemplo (85) 99999-0000.",
                Erros.Codigos.TelefoneInvalido);
        }

        var texto = string.IsNullOrWhiteSpace(req.Texto)
            ? "Teste do Maré Auto: se você recebeu esta mensagem, o WhatsApp da oficina está funcionando."
            : req.Texto.Trim();
        if (texto.Length > 1000) texto = texto[..1000];

        // Direto no sender: sem outbox, sem dedupe, sem janela de envio (API §16).
        var r = await whats.SendTextAsync(tenantId, destino, texto, ct);

        log.Log("IntegrationSetting", tenantId, "integration.tested",
            new { provider = IntegrationProviders.Uazapi, ok = r.Ok, destinoMascarado = Mascarar(destino) });
        await db.SaveChangesAsync(ct);

        return Results.Ok(new TestarEnvioResponse(r.Ok, r.ProviderMessageId, r.Ok ? null : r.Error,
            r.Ok ? null : CodigoDeFalhaDeEnvio(r.StatusCode)));
    }

    /// <summary>
    /// Estado da SESSÃO da uazapi (o card da tela) — <c>whats</c> é o provedor de sessão e é o que
    /// esta rota quer: pareamento e número pareado só existem nela.
    ///
    /// <para>
    /// O banner do Radar <b>não</b> vem daqui: ele pergunta outra coisa ("há canal para o cliente?")
    /// e vem no próprio <c>GET /api/radar/fila</c>, pelo <c>RoteadorDeWhatsApp</c>. Quem vê o Radar
    /// continua podendo ler este estado (API §16) — é o detalhe da sessão que a tela de Integrações
    /// mostra, útil para a recepção reconectar o chip.
    /// </para>
    /// </summary>
    private static async Task<IResult> StatusDoWhatsApp(HttpContext ctx, IWhatsAppSender whats, CancellationToken ct)
    {
        if (!Permissoes.Pode(ctx, Permissoes.Integracoes.Ver) && !Permissoes.Pode(ctx, Permissoes.Radar.Ver))
            return Erros.Forbidden();

        var status = await whats.GetStatusAsync(Usuario.Tenant(ctx), ct);
        return Results.Ok(new StatusWhatsAppResponse(
            status.Configured ? status.State : "unknown",
            status.PairedNumber,
            DateTime.UtcNow,
            IntegrationProviders.Uazapi));
    }

    private static async Task<IResult> ListarGrupos(HttpContext ctx, IWhatsAppSender whats, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Editar) is { } erro) return erro;

        var grupos = await whats.ListGroupsAsync(Usuario.Tenant(ctx), ct);
        return Results.Ok(grupos.Select(g => new GrupoResponse(g.Jid, g.Name)).ToList());
    }

    private static async Task<IResult> RotacionarWebhook(HttpContext ctx, AppDbContext db, IConfiguration cfg,
        IActivityLogger log, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Editar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is null) return Erros.NotFound("Oficina não encontrada.");

        // Incrementar a versão invalida a URL antiga (e todos os links públicos derivados dela).
        tenant.PublicTokenVersion++;
        log.Log("Tenant", tenant.Id, "integration.webhook_rotated",
            new { provider = IntegrationProviders.Uazapi, versao = tenant.PublicTokenVersion }, highlight: true);
        await db.SaveChangesAsync(ct);

        var url = ChaveDeWebhookDoTenant.Url(cfg, tenant.Slug, tenant.Id, tenant.PublicTokenVersion);
        return Results.Ok(new WebhookRotacionadoResponse(url));
    }

    // ───────────────────────── KyLLM ─────────────────────────

    private static async Task<IResult> TestarIa(TestarIaRequest? req, HttpContext ctx, IntegrationTester testador,
        IActivityLogger log, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Testar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var r = await testador.TestarIaAsync(tenantId, req?.Prompt, ct);

        log.Log("IntegrationSetting", tenantId, "integration.tested",
            new { provider = IntegrationProviders.KyLlm, ok = r.Ok, modelo = r.Modelo, r.LatenciaMs });
        await db.SaveChangesAsync(ct);

        return Results.Ok(new TestarIaResponse(r.Ok, r.Modelo, r.LatenciaMs, r.Tokens, r.Resposta,
            r.ChaveDeTeste, r.Detalhe, r.Codigo));
    }

    private static async Task<IResult> UsoDaIa(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var periodo = ctx.Request.Query["periodo"].FirstOrDefault() ?? "7d";
        var dias = periodo switch { "30d" => 30, "90d" => 90, "1d" => 1, _ => 7 };
        var de = DateTime.UtcNow.AddDays(-dias);

        var linhas = await db.AiCallLogs.AsNoTracking()
            .Where(l => l.TenantId == tenantId && l.CreatedAt >= de)
            .Select(l => new { l.UseCase, l.Status, l.TotalTokens, l.DurationMs })
            .ToListAsync(ct);

        var porCaso = linhas
            .GroupBy(l => l.UseCase)
            .Select(gr => new UsoIaPorCasoResponse(
                gr.Key,
                Rotulos.CasoDeIa(gr.Key),
                gr.Count(),
                gr.Sum(x => x.TotalTokens),
                gr.Count(x => x.Status == AiCallStatus.Error),
                gr.Count(x => x.Status == AiCallStatus.Fallback),
                gr.Any() ? (int)gr.Average(x => x.DurationMs) : 0))
            .OrderByDescending(x => x.Chamadas)
            .ToList();

        var tokens = linhas.Sum(l => l.TotalTokens);
        return Results.Ok(new UsoIaResponse(
            periodo, de, DateTime.UtcNow,
            linhas.Count,
            tokens,
            linhas.Count(l => l.Status == AiCallStatus.Error),
            linhas.Count(l => l.Status == AiCallStatus.Fallback),
            CustoEstimado(tokens),
            porCaso));
    }

    /// <summary>
    /// Estimativa grosseira para o card dar noção de ordem de grandeza (não é cobrança):
    /// R$ 0,60 por milhão de tokens, arredondado em centavos.
    /// </summary>
    private static decimal CustoEstimado(int tokens) =>
        Math.Round(tokens / 1_000_000m * 0.60m, 2, MidpointRounding.AwayFromZero);

    // ───────────────────────── Teste genérico e PIX ─────────────────────────

    private static async Task<IResult> TestarProvedor(string provider, HttpContext ctx, IntegrationTester testador,
        IntegrationSettingsService servico, IActivityLogger log, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Testar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var info = ProvedoresDeIntegracao.Buscar(provider);
        if (info is null) return Erros.NotFound("Integração não encontrada.");
        if (!info.Disponivel)
            return Erros.BadRequest($"{info.Rotulo} ainda não está disponível.", "em_breve");

        var r = await testador.TestarAsync(tenantId, info.Provider, ct);
        await servico.AtualizarStatusAsync(tenantId, info.Provider, r.Status, r.Detalhe, r.NumeroPareado, ct);

        log.Log("IntegrationSetting", tenantId, "integration.tested", new { provider = info.Provider, ok = r.Ok });
        await db.SaveChangesAsync(ct);

        return Results.Ok(new TesteResponse(r.Ok, r.Detalhe, r.Codigo));
    }

    private static async Task<IResult> PreviaPix(PixPreviaRequest? req, HttpContext ctx,
        IIntegrationSettingsReader reader, IPixPayloadBuilder pix, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var snap = await reader.GetAsync<PixConfig, SegredosVazios>(tenantId, IntegrationProviders.Pix, ct);
        var dados = new PixDados(snap?.Config.Chave, snap?.Config.NomeRecebedor, snap?.Config.Cidade,
            snap?.Config.GerarComValor ?? true);

        var payload = pix.Montar(dados, req?.Valor);
        return payload is null
            ? Erros.BadRequest("Preencha chave PIX, nome do recebedor e cidade para ver a prévia.", "pix_incompleto")
            : Results.Ok(new PixPreviaResponse(payload.CopiaECola, payload.QrSvg));
    }

    // ───────────────────────── Montagem das respostas ─────────────────────────

    private static IntegracaoDetalheResponse Detalhe(IntegrationSettingsService.Visao v, JsonObject extras,
        TesteResponse? teste = null) =>
        new(v.Provider, v.Rotulo, v.Hint, v.Enabled, v.Config,
            v.Segredos.ToDictionary(kv => kv.Key, kv => new SegredoResponse(kv.Value.Configurado, kv.Value.Final4)),
            v.Status, v.StatusDetail, v.LastCheckedAt, extras,
            v.Disponivel ? true : "em_breve", teste);

    /// <summary>
    /// <c>extras</c> do GET (API §16): o que é somente leitura e não vive no <c>ConfigJson</c> —
    /// sessão e número pareado da uazapi, URL do webhook, janela de indisponibilidade da IA.
    /// </summary>
    private static async Task<JsonObject> MontarExtrasAsync(IntegrationSettingsService.Visao v, Guid tenantId,
        IConfiguration cfg, AppDbContext db, IWhatsAppSender whats,
        CancellationToken ct)
    {
        var extras = new JsonObject();

        switch (v.Provider)
        {
            // Não há `case` para a Meta: a WhatsApp Cloud API é configuração de PLATAFORMA
            // (`ConfiguracaoDaMeta`, lida do ambiente) e saiu do catálogo de provedores — esta tela
            // não a mostra, não a salva e não tem o que lhe perguntar.
            case IntegrationProviders.Uazapi:
            {
                var status = await whats.GetStatusAsync(tenantId, ct);
                extras["sessao"] = status.Configured ? status.State : "unknown";
                extras["sessaoRotulo"] = Rotulos.SessaoWhatsApp(status.Configured ? status.State : null);
                extras["numeroPareado"] = status.PairedNumber ?? v.PairedNumber;

                var tenant = await db.Tenants.AsNoTracking()
                    .Where(t => t.Id == tenantId)
                    .Select(t => new { t.Slug, t.PublicTokenVersion })
                    .FirstOrDefaultAsync(ct);
                if (tenant is not null)
                    extras["webhookUrl"] = ChaveDeWebhookDoTenant.Url(cfg, tenant.Slug, tenantId, tenant.PublicTokenVersion);

                // Aviso fixo da tela (INTEGRACOES §1): o risco é real e precisa estar visível.
                extras["aviso"] = "Use um chip dedicado da oficina; o número pode ser bloqueado pela Meta se receber denúncias.";
                break;
            }

            case IntegrationProviders.KyLlm:
                extras["unavailableUntil"] = v.UnavailableUntil;
                extras["baseUrlPadrao"] = KyLlmConfig.BaseUrlPadrao;
                extras["selo"] = SeloDaChave(v.Segredos.GetValueOrDefault("apiKey"));
                break;

            case IntegrationProviders.Pix:
            {
                // As duas URLs, sempre: a oficina cola no painel do provedor ANTES de o PIX
                // funcionar, e esconder a URL até a chave estar salva faz a configuração precisar de
                // duas idas e voltas. Cada provedor tem a sua rota, e a chave é a mesma dos dois.
                var oficina = await db.Tenants.AsNoTracking()
                    .Where(t => t.Id == tenantId)
                    .Select(t => new { t.Slug, t.PublicTokenVersion })
                    .FirstOrDefaultAsync(ct);

                if (oficina is not null)
                {
                    extras["webhookAsaas"] = ChaveDeWebhookDoTenant.UrlDePagamentos(cfg, "asaas", oficina.Slug, tenantId, oficina.PublicTokenVersion);
                    extras["webhookStripe"] = ChaveDeWebhookDoTenant.UrlDePagamentos(cfg, "stripe", oficina.Slug, tenantId, oficina.PublicTokenVersion);
                }

                extras["aviso"] = "Sem intermediário o sistema não sabe quando o cliente pagou: "
                                  + "a baixa é feita à mão. Com Asaas ou Stripe a baixa é automática e há tarifa por cobrança.";
                break;
            }

            case IntegrationProviders.Storage:
                extras["provedorAtivo"] = cfg["Storage:Provider"] ?? "Local";
                extras["maxUploadMb"] = cfg.GetValue("Storage:MaxUploadMb", 10);
                break;

            case IntegrationProviders.Fiscal:
                extras["explicacao"] = "A emissão integrada não entra nesta versão. Os campos da nota (tipo, número, série e link) "
                                       + "são preenchidos à mão na entrega da OS e saem na impressão.";
                break;
        }

        return extras;
    }

    /// <summary>
    /// Selo "chave de teste"/"produção" sem decifrar: o <c>final4</c> não serve, então a decisão é
    /// pelo que o usuário acabou de digitar. Aqui só informamos se existe chave — o selo exato vem
    /// do resultado do teste (<c>chaveDeTeste</c>).
    /// </summary>
    private static string SeloDaChave(IntegrationSettingsService.SegredoResumo? apiKey) =>
        apiKey is { Configurado: true } ? "configurada" : "ausente";

    private static string Mascarar(string destino) =>
        destino.Length <= 4 ? "****" : string.Concat(new string('*', destino.Length - 4), destino[^4..]);

    private static string CodigoDeFalhaDeEnvio(int? status) => status switch
    {
        401 => "token_invalido",
        429 => Erros.Codigos.MuitasRequisicoes,
        >= 500 or null => Erros.Codigos.ProvedorIndisponivel,
        _ => "envio_recusado",
    };
}
