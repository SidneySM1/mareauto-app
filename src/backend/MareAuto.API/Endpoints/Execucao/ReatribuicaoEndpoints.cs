using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Infrastructure.Services.Execution;

namespace MareAuto.API.Endpoints.Execucao;

/// <summary>
/// <c>POST /api/equipe/{id}/reatribuir-os</c> (API §2) — a rota mora no grupo da Equipe mas é DESTE
/// módulo: ela mexe em <c>ServiceOrder</c> e usa <c>execucao.reatribuir_lote</c> (EQP-04).
///
/// Foi deixada em aberto na integração da Onda 1 justamente por isso: o módulo <c>equipe</c> não
/// pode tocar na OS, e o front já chama (<c>features/equipe/reassign-modal.tsx</c>) mostrando o aviso
/// "entra com o módulo Pátio" enquanto a rota não existir. O contrato é o do documento:
/// <c>{paraUsuarioId, data?}</c> → <c>{reatribuidas: 4}</c>, e cada OS movida publica
/// <c>service_order.assigned</c> pelo <c>IServiceOrderService</c>.
///
/// Arquivo separado do <see cref="ExecucaoEndpoints"/> porque o grupo é outro (<c>/api/equipe</c>):
/// misturar os dois no mesmo <c>MapGroup</c> daria rota errada.
/// </summary>
public sealed class ReatribuicaoEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/equipe").WithTags("Equipe").RequireAuthorization()
            .RequireRateLimiting(LimiteDeRequisicoes.Api);

        g.MapPost("/{id:guid}/reatribuir-os", ReatribuirOs);
    }

    private static async Task<IResult> ReatribuirOs(Guid id, ReatribuirOsBody? body, PatioService patio,
        HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Execucao.ReatribuirLote) is { } erro) return erro;

        if (body?.ParaUsuarioId is not { } para)
            return Erros.BadRequest("Escolha quem vai receber as OS.");

        var r = await patio.ReatribuirEmLoteAsync(Usuario.Tenant(ctx), id, para, body.Data,
            Usuario.UserId(ctx), Usuario.Nome(ctx), ct);

        if (!r.Ok)
        {
            var e = r.Erro!;
            if (e.NaoEncontrado) return Erros.NotFound(e.Mensagem, e.Code);
            if (e.SemPermissao) return Erros.Forbidden(e.Mensagem, e.Code);
            return Erros.BadRequest(e.Mensagem, e.Code);
        }

        return Results.Ok(new ReatribuirOsResposta(r.Reatribuidas));
    }
}
