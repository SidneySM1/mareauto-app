using MareAuto.API.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using BadHttpRequestException = Microsoft.AspNetCore.Http.BadHttpRequestException;

namespace MareAuto.API.Middleware;

/// <summary>
/// Primeiro middleware do pipeline: o que ele não envolver sai como 500 cru do Kestrel, sem traceId e
/// sem linha no Serilog. Traduz <see cref="DbUpdateConcurrencyException"/> em
/// <c>409 conflito_edicao</c> (FUN-12), corpo grande demais em <c>413 arquivo_grande</c> e o resto em
/// <c>500 application/problem+json</c> com <c>traceId</c> para rastrear no log.
/// </summary>
public sealed class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _log;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> log)
    {
        _next = next;
        _log = log;
    }

    public async Task Invoke(HttpContext ctx)
    {
        try
        {
            await _next(ctx);
        }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
        {
            // Cliente desistiu: nada a responder, nada a registrar como erro.
            _log.LogDebug("Requisição cancelada pelo cliente | Path={Path}", ctx.Request.Path);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _log.LogWarning(ex, "Conflito de edição | Path={Path} TraceId={TraceId}", ctx.Request.Path, ctx.TraceIdentifier);
            if (!ctx.Response.HasStarted)
            {
                ctx.Response.Clear();
                await Erros.ConflitoEdicao().ExecuteAsync(ctx);
            }
        }
        // ÍNDICE ÚNICO DO BANCO, e não defeito do servidor.
        //
        // Aconteceu de verdade em 12/12/2026: dois cliques em "Gerar mais" com segundos de
        // diferença. Cada pedido leva ~13 s (a geração de texto é serializada), então o segundo
        // calculou quem estava livre ANTES de o primeiro gravar, e os dois escolheram os mesmos
        // carros. O índice `ux_radar_viva_por_veiculo` barrou — que é exatamente o trabalho dele,
        // porque o duplicado significaria DUAS mensagens sobre o mesmo carro para o mesmo cliente.
        //
        // O que estava errado era a resposta: "Erro interno no servidor. Informe o código abaixo
        // ao suporte." para quem só clicou duas vezes. 409 com texto que diz o que houve.
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            _log.LogWarning(ex, "Conflito de unicidade | Path={Path} TraceId={TraceId} Constraint={Constraint}",
                ctx.Request.Path, ctx.TraceIdentifier, (ex.InnerException as PostgresException)?.ConstraintName);
            if (!ctx.Response.HasStarted)
            {
                ctx.Response.Clear();
                await Erros.ConflitoDeUnicidade().ExecuteAsync(ctx);
            }
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            if (!ctx.Response.HasStarted)
            {
                ctx.Response.Clear();
                var maxMb = ctx.RequestServices.GetRequiredService<IConfiguration>().GetValue("Storage:MaxUploadMb", 10);
                await Erros.ArquivoGrande(maxMb).ExecuteAsync(ctx);
            }
        }
        catch (BadHttpRequestException ex)
        {
            _log.LogWarning(ex, "Requisição malformada | Path={Path} TraceId={TraceId}", ctx.Request.Path, ctx.TraceIdentifier);
            if (!ctx.Response.HasStarted)
            {
                ctx.Response.Clear();
                ctx.Response.StatusCode = ex.StatusCode;
                await ctx.Response.WriteAsJsonAsync(new { error = "Requisição inválida. Confira os dados enviados.", code = Erros.Codigos.Validacao });
            }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Erro não tratado | Path={Path} Method={Method} TraceId={TraceId}",
                ctx.Request.Path, ctx.Request.Method, ctx.TraceIdentifier);

            if (ctx.Response.HasStarted) return;

            ctx.Response.Clear();
            ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
            ctx.Response.ContentType = "application/problem+json";
            await ctx.Response.WriteAsJsonAsync(new
            {
                title = "Internal Server Error",
                status = 500,
                // `error` além de `title`: é o campo que o client.ts lê.
                // "o código", e não "o código abaixo": o front mostra o `traceId` ENTRE PARÊNTESES
                // na própria frase. Enquanto dizia "abaixo", mandava o usuário procurar na tela um
                // código que nenhuma tela desenhava.
                error = "Erro interno no servidor. Informe o código ao suporte.",
                code = Erros.Codigos.ErroInterno,
                traceId = ctx.TraceIdentifier,
            });
        }
    }
}
