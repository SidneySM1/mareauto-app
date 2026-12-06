using Serilog;
using Serilog.Events;

namespace MareAuto.API.Hospedagem;

/// <summary>
/// Serilog (FUN-14): logger de arranque (console + <c>logs/mare-auto-.log</c> diário) até o host ler o
/// <c>appsettings</c>; depois <c>ReadFrom.Configuration</c>. O request logging não grava headers nem
/// corpo — <c>token</c>/<c>Authorization</c> e o corpo de <c>/api/integracoes</c> nunca chegam ao log.
/// </summary>
public static class Observabilidade
{
    public static void IniciarLogDeArranque()
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.Console()
            .WriteTo.File("logs/mare-auto-.log", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 30)
            .CreateBootstrapLogger();
    }

    public static void ConfigurarLog(this WebApplicationBuilder builder) =>
        builder.Host.UseSerilog((ctx, services, cfg) => cfg
            .ReadFrom.Configuration(ctx.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext());

    public static void UsarLogDeRequisicoes(this WebApplication app) =>
        app.UseSerilogRequestLogging(o =>
        {
            o.MessageTemplate = "HTTP {RequestMethod} {RequestPath} → {StatusCode} em {Elapsed:0.0} ms";
            o.GetLevel = (ctx, _, ex) =>
                ex is not null || ctx.Response.StatusCode >= 500 ? LogEventLevel.Error
                : ctx.Request.Path.StartsWithSegments("/api/health") ? LogEventLevel.Verbose
                : LogEventLevel.Information;
            o.EnrichDiagnosticContext = (diag, ctx) =>
            {
                diag.Set("TenantId", ctx.User.FindFirst("tenant_id")?.Value);
                diag.Set("UserId", ctx.User.FindFirst("sub")?.Value);
            };
        });
}
