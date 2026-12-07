using MareAuto.API.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Niveis;

/// <summary>
/// <c>POST /api/niveis/recalcular</c> (API §25.1) — roda o cálculo dos DOIS lados agora, sem esperar
/// as 02:00.
///
/// Mora num arquivo do INTEGRADOR, e não num dos dois módulos, por um motivo concreto: a rota
/// atravessa os dois. Se o lado cliente e o lado equipe a mapeassem cada um, o
/// <c>MapeamentoDeModulos</c> registraria o mesmo caminho duas vezes e o ASP.NET derruba o arranque
/// com rota ambígua — os dois agentes viram isso e deixaram a rota de fora, cada um mapeando a sua
/// (<c>/cliente/recalcular</c>), o que deixou a do contrato sem dono. É esta.
///
/// Cada serviço comita por dentro (os dois recálculos são longos e independentes; prender os dois na
/// mesma transação só aumentaria a janela de lock sem ganhar atomicidade útil — recálculo é
/// idempotente, e rodar de novo conserta).
///
/// Um lado desligado não é erro: a oficina pode usar só o do cliente. A resposta diz o que rodou,
/// senão o botão "Recalcular agora" ficaria dizendo "pronto" sem ninguém saber do quê.
/// </summary>
public sealed class NiveisRecalculoEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/niveis/recalcular", Recalcular).WithTags("Níveis").RequireAuthorization();
    }

    private static async Task<IResult> Recalcular(
        HttpContext ctx,
        AppDbContext db,
        INiveisClienteService cliente,
        INiveisEquipeService equipe,
        CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Niveis.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var settings = await db.TenantSettings.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);

        // A mesma guarda das rotas dos dois lados, e com o mesmo código (API §24): pedir recálculo
        // com o módulo desligado é pedir para calcular o que ninguém vai ver.
        if (settings is null || !settings.TiersEnabled)
            return Erros.Conflict(
                $"O módulo {CodigosDeNiveis.NomeDoModulo} está desligado. Peça ao dono para ativar em Configurações › Módulos.",
                CodigosDeNiveis.NiveisDesligado);

        var agora = DateTime.UtcNow;
        var fezCliente = false;
        var fezEquipe = false;

        if (settings.CustomerTiersEnabled)
        {
            await cliente.RecalcularAsync(tenantId, agora, ct);
            fezCliente = true;
        }

        if (settings.TeamLevelsEnabled)
        {
            await equipe.RecalcularAsync(tenantId, ct);
            fezEquipe = true;
        }

        return Results.Ok(new RecalculoDeNiveis(fezCliente, fezEquipe, agora));
    }
}

/// <summary>O que de fato rodou — com um lado desligado, o outro roda e a tela precisa saber qual.</summary>
public sealed record RecalculoDeNiveis(bool Cliente, bool Equipe, DateTime Em);
