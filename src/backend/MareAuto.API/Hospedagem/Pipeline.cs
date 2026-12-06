using MareAuto.API.Middleware;

namespace MareAuto.API.Hospedagem;

/// <summary>
/// Ordem fixa do pipeline (CONTEXTO §4.7): <c>GlobalExceptionMiddleware</c> → Serilog request logging →
/// CORS → <c>UseAuthentication</c> → <c>UseRateLimiter</c> → <c>UseAuthorization</c> → endpoints.
/// O limitador fica DEPOIS da autenticação de propósito: antes dela <c>ctx.User</c> está vazio e a
/// partição por usuário nunca se aplica — sem erro, sem log, sem teste vermelho.
/// </summary>
public static class Pipeline
{
    public static void UsarPipelinePadrao(this WebApplication app, bool isDev)
    {
        app.UseMiddleware<GlobalExceptionMiddleware>();
        app.UsarLogDeRequisicoes();

        // Dev: front no Vite em outra porta. Prod: nginx na mesma origem; política inofensiva se aplicada.
        if (isDev || app.Configuration.GetSection("Cors:Origins").Exists())
            app.UseCors(PoliticaDeCors.Nome);

        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();
    }

    /// <summary><c>GET /api/health</c> anônimo (exceção nominal de CONTEXTO §4.4).</summary>
    public static void MapearSaude(this WebApplication app) =>
        app.MapGet("/api/health", () => Results.Ok(new
            {
                status = "ok",
                timestamp = DateTime.UtcNow,
                versao = typeof(Pipeline).Assembly.GetName().Version?.ToString(3) ?? "dev",
            }))
            .AllowAnonymous()
            .WithTags("Saúde")
            .WithName("Health");
}
