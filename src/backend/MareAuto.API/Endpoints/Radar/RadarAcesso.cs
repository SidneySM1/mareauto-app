using MareAuto.API.Common;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Radar;

/// <summary>
/// As duas guardas que TODA rota do Radar repete: a permissão (REQUISITOS §3) e a flag
/// <c>TenantSettings.RadarEnabled</c> — módulo desligado responde <c>403 modulo_desligado</c>
/// (API §0), e não 404, para a tela poder dizer "peça ao dono para ativar" em vez de "não existe".
///
/// Fica num lugar só porque são onze rotas: se cada uma repetisse a dupla, a décima primeira
/// esqueceria a flag e o Radar continuaria respondendo numa oficina que o desligou.
/// </summary>
internal static class RadarAcesso
{
    /// <summary>Nome do módulo como a mensagem de erro e o menu mostram.</summary>
    internal const string NomeDoModulo = "Radar";

    /// <summary>
    /// <c>409 sugestao_invalida</c> (API §14/§24) já existe em <c>Erros.Codigos</c>? Não: a tabela de
    /// API §24 o lista, mas a constante não foi criada na fundação, e nenhum módulo edita
    /// <c>Erros.cs</c>. Fica aqui como string única até o integrador acrescentá-la lá.
    /// </summary>
    internal const string CodigoSugestaoInvalida = "sugestao_invalida";

    /// <summary><c>429 limite_geracao_diaria</c> (API §14 <c>POST /gerar</c>) — mesma situação.</summary>
    internal const string CodigoLimiteDeGeracao = "limite_geracao_diaria";

    /// <summary><c>400 mensagem_longa</c> (API §24, usado pelo Match).</summary>
    internal const string CodigoMensagemLonga = "mensagem_longa";

    /// <summary><c>502 ia_indisponivel</c> (API §24, com <c>fallback:true</c> no corpo).</summary>
    internal const string CodigoIaIndisponivel = "ia_indisponivel";

    /// <summary>Permissão + flag numa chamada; <c>null</c> quando pode seguir.</summary>
    internal static async Task<IResult?> ExigirAsync(HttpContext ctx, AppDbContext db, string permissao,
        CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, permissao) is { } semPermissao) return semPermissao;
        return await ExigirModuloAsync(db, ct);
    }

    /// <summary>Só a flag do módulo.</summary>
    internal static async Task<IResult?> ExigirModuloAsync(AppDbContext db, CancellationToken ct)
    {
        var ligado = await db.TenantSettings.AsNoTracking().Select(s => s.RadarEnabled).FirstOrDefaultAsync(ct);
        return ligado ? null : Erros.ModuloDesligado(NomeDoModulo);
    }

    /// <summary>409 <c>sugestao_invalida</c> com o motivo que a tela traduz em ação.</summary>
    internal static IResult SugestaoInvalida(string mensagem, string motivo, Guid? osId = null, int? osNumero = null) =>
        Results.Json(
            osId is null
                ? new { error = mensagem, code = CodigoSugestaoInvalida, motivo }
                : new { error = mensagem, code = CodigoSugestaoInvalida, motivo, osId, osNumero },
            statusCode: StatusCodes.Status409Conflict);
}
