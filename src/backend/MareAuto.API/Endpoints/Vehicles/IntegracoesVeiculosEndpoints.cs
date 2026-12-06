using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Infrastructure.Services.Vehicles;
using MareAuto.Infrastructure.Services.Vehicles.Fipe;
using MareAuto.Infrastructure.Services.Vehicles.PlateLookup;

namespace MareAuto.API.Endpoints.Vehicles;

/// <summary>
/// Botões de teste da tela de Integrações para placa, FIPE e imagens (API §16). As ROTAS ficam sob
/// <c>/api/integracoes/*</c> porque é o que a tela chama, mas a implementação pertence ao módulo
/// <c>veiculos</c> (PLANO §3.4 e §3.15): são os serviços deste módulo que estão sendo testados.
/// Tudo exige <c>integracoes.*</c> e passa pela política de limite <c>integracoes-teste</c>.
/// </summary>
public sealed class IntegracoesVeiculosEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/integracoes").WithTags("Integracoes").RequireAuthorization();

        g.MapPost("/placa/testar", TestarPlaca).RequireRateLimiting(LimiteDeRequisicoes.LookupPlaca);
        g.MapGet("/fipe/status", StatusFipe);
        g.MapPost("/fipe/limpar-cache", LimparCacheFipe).RequireRateLimiting(LimiteDeRequisicoes.IntegracoesTeste);
        g.MapPost("/imagens/testar", TestarImagens).RequireRateLimiting(LimiteDeRequisicoes.IntegracoesTeste);
        g.MapPost("/imagens/limpar-cache", LimparCacheImagens).RequireRateLimiting(LimiteDeRequisicoes.IntegracoesTeste);
    }

    /// <summary>
    /// Consulta de verdade no provedor, ignorando o cache (é um teste de configuração), e devolve o
    /// normalizado + o cru recortado para a tela mostrar o que o provedor manda.
    /// </summary>
    private static async Task<IResult> TestarPlaca(
        TestarPlacaRequest req, HttpContext ctx, PlateLookupService servico, IActivityLogger log,
        Infrastructure.Data.AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Testar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var placa = Placa.Normalizar(req.Placa);
        if (placa is null)
            return Erros.Validacao(new Dictionary<string, string> { ["placa"] = "Placa inválida. Use AAA-9999 ou AAA9A99." });

        var provedor = await servico.ProvedorAtivoAsync(tenantId, ct);
        var r = await servico.ConsultarAsync(tenantId, placa, ignorarCache: true, ct);

        log.Log("IntegrationSetting", Guid.Empty, "integracao.placa_testada", new { provedor, status = r.Status.ToString() });
        await db.SaveChangesAsync(ct);

        var mensagem = r.Status switch
        {
            PlateLookupStatus.Found => null,
            PlateLookupStatus.NotConfigured => "Nenhum provedor de consulta de placa configurado. O cadastro segue pela FIPE.",
            PlateLookupStatus.NotFound => "O provedor respondeu, mas não achou esta placa.",
            _ => r.Erro ?? "O provedor não respondeu.",
        };

        return Results.Ok(new TestarPlacaResponse(
            r.Valor is null ? null : LookupResponse.De(r.Valor, r.DoCache),
            provedor,
            mensagem,
            PlateLookupService.MascararRaw(r.Valor?.RawJson)));
    }

    private static async Task<IResult> StatusFipe(HttpContext ctx, IFipeClient fipe, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Ver) is { } erro) return erro;

        var (mes, itens) = fipe is FipeClient concreto ? await concreto.StatusAsync(ct) : (null, 0);
        return Results.Ok(new FipeStatusResponse("parallelum", mes, new CacheFipe(itens, 0), "brasilapi"));
    }

    private static async Task<IResult> LimparCacheFipe(
        HttpContext ctx, IFipeClient fipe, IActivityLogger log, Infrastructure.Data.AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Editar) is { } erro) return erro;

        var removidos = fipe is FipeClient concreto ? concreto.LimparCache() : 0;
        log.Log("IntegrationSetting", Guid.Empty, "integracao.fipe_cache_limpo", new { removidos });
        await db.SaveChangesAsync(ct);

        return Results.Ok(new LimparCacheResponse(removidos));
    }

    /// <summary>
    /// Testa prévia + bandeira de uma marca/modelo e devolve as ROTAS do backend (nunca a URL da
    /// Wikimedia), do jeito que o front vai usar.
    /// </summary>
    private static async Task<IResult> TestarImagens(
        TestarImagensRequest req, HttpContext ctx, IVehicleImageProvider imagens, IBrandLogoProvider logos, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Testar) is { } erro) return erro;

        if (string.IsNullOrWhiteSpace(req.Marca) || string.IsNullOrWhiteSpace(req.Modelo))
            return Erros.BadRequest("Informe a marca e o modelo para testar.");

        // Família, não o nome FIPE completo: é assim que a busca na Wikipedia funciona (RN-05).
        var familia = ModelFamily.Derivar(req.Modelo);
        var previa = await imagens.GetAsync(req.Marca, familia, req.Ano, ct);
        var logo = await logos.GetAsync(req.Marca, ct);

        var fontes = new List<string>();
        if (previa is not null) fontes.Add($"imagem: {previa.Source}{(previa.Title is null ? "" : $" ({previa.Title})")}");
        else fontes.Add("imagem: sem resultado — a tela usa a silhueta da categoria");
        fontes.Add($"logo: {logo.Source}");

        return Results.Ok(new TestarImagensResponse(
            previa is null ? null : Rotas.Previa(req.Marca, familia, req.Ano),
            Rotas.Logo(req.Marca),
            fontes));
    }

    private static async Task<IResult> LimparCacheImagens(
        HttpContext ctx, IVehicleImageProvider imagens, IActivityLogger log, Infrastructure.Data.AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Integracoes.Editar) is { } erro) return erro;

        var removidos = await imagens.ClearCacheAsync(ct);
        log.Log("IntegrationSetting", Guid.Empty, "integracao.imagens_cache_limpo", new { removidos });
        await db.SaveChangesAsync(ct);

        return Results.Ok(new LimparCacheResponse(removidos));
    }
}
