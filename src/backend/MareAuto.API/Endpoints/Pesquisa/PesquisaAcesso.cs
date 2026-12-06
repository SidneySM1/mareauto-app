using MareAuto.API.Common;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Pesquisa;

/// <summary>
/// Guardas que toda rota interna da pesquisa repete: a permissão <c>pesquisa.ver</c> (REQUISITOS §3)
/// e a flag <c>TenantSettings.SurveyEnabled</c> (API §0: módulo desligado → <c>403 modulo_desligado</c>).
/// Fica num lugar só para as duas rotas nunca discordarem.
/// </summary>
internal static class PesquisaAcesso
{
    /// <summary>Nome do módulo como a mensagem de erro e o menu mostram.</summary>
    internal const string NomeDoModulo = "Satisfação";

    /// <summary>
    /// <c>409 pesquisa_respondida</c> (API §24). O código existe no documento, mas não em
    /// <c>Erros.Codigos</c> (arquivo da fundação, que nenhum módulo edita): fica aqui até o
    /// integrador acrescentá-lo lá.
    /// </summary>
    internal const string CodigoPesquisaRespondida = "pesquisa_respondida";

    /// <summary>Permissão + flag numa chamada; <c>null</c> quando pode seguir.</summary>
    internal static async Task<IResult?> ExigirAsync(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Pesquisa.Ver) is { } semPermissao) return semPermissao;
        return await ExigirModuloAsync(db, ct);
    }

    /// <summary>Só a flag — a página pública não exige permissão, mas as internas exigem as duas coisas.</summary>
    internal static async Task<IResult?> ExigirModuloAsync(AppDbContext db, CancellationToken ct)
    {
        var ligado = await db.TenantSettings.AsNoTracking().Select(s => s.SurveyEnabled).FirstOrDefaultAsync(ct);
        return ligado ? null : Erros.ModuloDesligado(NomeDoModulo);
    }
}
