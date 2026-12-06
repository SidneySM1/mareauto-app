using System.Threading.RateLimiting;
using MareAuto.API.Common;
using Microsoft.AspNetCore.RateLimiting;

namespace MareAuto.API.Hospedagem;

/// <summary>
/// Políticas de rate limit (FUN-10; API §0). <c>api</c> é o limitador GLOBAL (300/min por <c>sub</c>
/// ou IP) e vale para toda rota; as nomeadas somam-se a ele via <c>RequireRateLimiting(nome)</c>:
/// <c>auth</c> 10/min/IP · <c>public</c> 60/min/IP · <c>upload</c> 60/min/usuário ·
/// <c>integracoes-teste</c> 5/min/usuário · <c>ia</c> 30/min/tenant · <c>lookup-placa</c> 20/min/tenant.
/// Rejeição: 429 <c>{error, code:"muitas_requisicoes", retryAfter}</c>. Valores sobrescrevíveis em <c>RateLimit:*</c>.
/// Precisa vir DEPOIS de <c>UseAuthentication</c> no pipeline, senão a partição por usuário é código morto.
/// </summary>
public static class LimiteDeRequisicoes
{
    public const string Api = "api";
    public const string Auth = "auth";
    public const string Public = "public";
    public const string Upload = "upload";
    public const string IntegracoesTeste = "integracoes-teste";
    public const string Ia = "ia";
    public const string LookupPlaca = "lookup-placa";

    public static void ConfigurarLimiteDeRequisicoes(this WebApplicationBuilder builder)
    {
        var cfg = builder.Configuration;
        var api = cfg.GetValue("RateLimit:ApiPerMinute", 300);
        var auth = cfg.GetValue("RateLimit:AuthPerMinute", 10);
        var pub = cfg.GetValue("RateLimit:PublicPerMinute", 60);
        var upload = cfg.GetValue("RateLimit:UploadPerMinute", 60);
        var teste = cfg.GetValue("RateLimit:IntegracoesTestePerMinute", 5);
        var ia = cfg.GetValue("RateLimit:IaPerMinute", 30);
        var placa = cfg.GetValue("RateLimit:LookupPlacaPerMinute", 20);

        builder.Services.AddRateLimiter(opt =>
        {
            opt.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            opt.OnRejected = async (ctx, ct) =>
            {
                var retry = ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var ra) ? (int)Math.Ceiling(ra.TotalSeconds) : 60;
                ctx.HttpContext.Response.Headers.RetryAfter = retry.ToString();
                await Erros.MuitasRequisicoes(retry).ExecuteAsync(ctx.HttpContext);
            };

            opt.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => Janela(ChaveUsuarioOuIp(ctx), api));

            // A POLÍTICA `api` EXISTE MESMO HAVENDO O LIMITADOR GLOBAL ACIMA, e não é redundância
            // inútil: a constante `Api` é pública, então todo módulo escreve
            // `.RequireRateLimiting(LimiteDeRequisicoes.Api)` no seu grupo — e um nome exposto sem
            // política registrada derruba a rota com 500 em tempo de execução, não no build.
            // Aconteceu na integração dos módulos (06/12/2026): auditoria e integrações respondiam
            // 500 "requires a rate limiting policy with name api".
            //
            // O teto não aperta: mesma chave de partição e mesmo número do global, então os dois
            // baldes esvaziam juntos e o limite efetivo continua sendo `api` por minuto.
            opt.AddPolicy(Api, ctx => Janela("api:" + ChaveUsuarioOuIp(ctx), api));

            opt.AddPolicy(Auth, ctx => Janela("auth:" + Usuario.Ip(ctx), auth));
            opt.AddPolicy(Public, ctx => Janela("pub:" + Usuario.Ip(ctx), pub));
            opt.AddPolicy(Upload, ctx => Janela("up:" + ChaveUsuarioOuIp(ctx), upload));
            opt.AddPolicy(IntegracoesTeste, ctx => Janela("it:" + ChaveUsuarioOuIp(ctx), teste));
            opt.AddPolicy(Ia, ctx => Janela("ia:" + ChaveTenantOuIp(ctx), ia));
            opt.AddPolicy(LookupPlaca, ctx => Janela("placa:" + ChaveTenantOuIp(ctx), placa));
        });
    }

    private static string ChaveUsuarioOuIp(HttpContext ctx) =>
        ctx.User.FindFirst("sub")?.Value is { Length: > 0 } sub ? "u:" + sub : "ip:" + Usuario.Ip(ctx);

    private static string ChaveTenantOuIp(HttpContext ctx) =>
        ctx.User.FindFirst("tenant_id")?.Value is { Length: > 0 } t ? "t:" + t : "ip:" + Usuario.Ip(ctx);

    private static RateLimitPartition<string> Janela(string chave, int permissoes) =>
        RateLimitPartition.GetFixedWindowLimiter(chave, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, permissoes),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        });
}
