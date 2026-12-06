using MareAuto.API.Common;
using MareAuto.Infrastructure.Services.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace MareAuto.API.Hospedagem;

/// <summary>
/// JWT Bearer (CONTEXTO §4.3): <c>MapInboundClaims=false</c> (os claims ficam com os nomes curtos —
/// <c>sub</c>, <c>tenant_id</c>, <c>role</c>…), ClockSkew zero, parâmetros compartilhados com o
/// <see cref="JwtService"/>. 401/403 saem no formato <c>{error, code}</c> da API em vez do corpo vazio.
/// </summary>
public static class Autenticacao
{
    public static void ConfigurarAutenticacao(this WebApplicationBuilder builder)
    {
        builder.Services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = JwtService.ParametrosDeValidacao(builder.Configuration);
                o.Events = new JwtBearerEvents
                {
                    OnChallenge = async ctx =>
                    {
                        ctx.HandleResponse();
                        if (ctx.Response.HasStarted) return;
                        var expirado = ctx.AuthenticateFailure is SecurityTokenExpiredException;
                        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        ctx.Response.ContentType = "application/json; charset=utf-8";
                        await ctx.Response.WriteAsJsonAsync(expirado
                            ? new { error = "Sua sessão expirou. Entre de novo.", code = Erros.Codigos.TokenExpirado }
                            : new { error = "Entre para continuar.", code = Erros.Codigos.NaoAutenticado });
                    },
                    OnForbidden = async ctx =>
                    {
                        if (ctx.Response.HasStarted) return;
                        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                        ctx.Response.ContentType = "application/json; charset=utf-8";
                        await ctx.Response.WriteAsJsonAsync(new { error = "Você não tem permissão para esta ação.", code = Erros.Codigos.SemPermissao });
                    },
                };
            });

        builder.Services.AddAuthorization();
    }
}
