using MareAuto.API.Common;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Finance;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Financeiro;

/// <summary>
/// Guardas que toda rota do financeiro repete: a permissão de REQUISITOS §3 e a flag
/// <c>TenantSettings.FinanceEnabled</c> (API §0: módulo desligado → <c>403 modulo_desligado</c>).
/// Fica num lugar só para onze rotas nunca discordarem.
///
/// A ORDEM é flag primeiro, permissão depois: com o módulo desligado, mesmo o Dono recebe
/// <c>modulo_desligado</c>, que é a informação útil ("ligue em Configurações"), e não
/// <c>sem_permissao</c>, que mandaria procurar o erro no lugar errado.
/// </summary>
internal static class FinanceiroAcesso
{
    internal const string NomeDoModulo = CodigosDoFinanceiro.NomeDoModulo;

    /// <summary>Flag do módulo; <c>null</c> quando pode seguir.</summary>
    internal static async Task<IResult?> ExigirModuloAsync(AppDbContext db, CancellationToken ct)
    {
        var ligado = await db.TenantSettings.AsNoTracking().Select(s => s.FinanceEnabled).FirstOrDefaultAsync(ct);
        return ligado ? null : Erros.ModuloDesligado(NomeDoModulo);
    }

    /// <summary>Flag + permissão numa chamada.</summary>
    internal static async Task<IResult?> ExigirAsync(HttpContext ctx, AppDbContext db, string permissao, CancellationToken ct)
    {
        if (await ExigirModuloAsync(db, ct) is { } desligado) return desligado;
        return Permissoes.Exigir(ctx, permissao);
    }

    /// <summary>
    /// A aba Financeiro da OS e o passo Pagamento da entrega: <c>financeiro.ver</c> OU
    /// <c>os.entregar</c> (API §18). É o que deixa a RECEPÇÃO mostrar o QR do PIX no balcão sem ter
    /// acesso ao painel financeiro inteiro.
    /// </summary>
    internal static async Task<IResult?> ExigirVerOuEntregarAsync(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (await ExigirModuloAsync(db, ct) is { } desligado) return desligado;

        return Permissoes.Pode(ctx, Permissoes.Financeiro.Ver) || Permissoes.Pode(ctx, Permissoes.Os.Entregar)
            ? null
            : Erros.Forbidden();
    }

    /// <summary>
    /// Papéis que podem autorizar "pagar depois" e estornar: Gerente, Dono e Financeiro (RN-26;
    /// API §18). A matriz já restringe <c>financeiro.pagar_depois</c> a esses três — esta função
    /// existe para o ESTORNO, que compartilha <c>financeiro.receber</c> com a Recepção (que recebe na
    /// entrega) mas não pode devolver dinheiro.
    /// </summary>
    internal static bool PodeAutorizar(HttpContext ctx) =>
        Usuario.Papel(ctx) is UserRole.Owner or UserRole.Manager or UserRole.Finance;

    /// <summary>403 com o motivo certo quando o papel não pode autorizar.</summary>
    internal static IResult? ExigirAutorizador(HttpContext ctx, string acao) =>
        PodeAutorizar(ctx)
            ? null
            : Erros.Forbidden($"{acao} só pode ser feito por Gerente, Dono ou Financeiro.");

    /// <summary>
    /// Mecânico vê SÓ as próprias comissões (REQUISITOS §3, marcador <c>p</c> em
    /// <c>financeiro.comissoes</c>): devolve o id a forçar no filtro, ou <c>null</c> para ver todas.
    /// </summary>
    internal static Guid? RecorteDeComissoes(HttpContext ctx)
    {
        var modo = Permissoes.ModoDe(Usuario.Role(ctx), Permissoes.Financeiro.Comissoes);
        return modo == Permissoes.Modo.Proprio ? Usuario.UserId(ctx) : null;
    }

    /// <summary>Traduz o erro do serviço para a resposta HTTP de API §0/§24.</summary>
    internal static IResult ErroHttp(FinanceErro erro) => erro switch
    {
        { SemPermissao: true } => Erros.Forbidden(erro.Mensagem),
        { Code: CodigosDoFinanceiro.NaoEncontrado } => Erros.NotFound(erro.Mensagem),
        { Code: CodigosDoFinanceiro.ConflitoEdicao } => Erros.ConflitoEdicao(),
        { Code: CodigosDoFinanceiro.OperacaoInvalida } => Erros.Conflict(erro.Mensagem, Erros.Codigos.OperacaoInvalida),
        { Code: CodigosDoFinanceiro.PagamentoPendente, Saldo: { } saldo } =>
            Results.Json(new { error = erro.Mensagem, code = Erros.Codigos.PagamentoPendente, saldo },
                statusCode: StatusCodes.Status400BadRequest),
        _ => Erros.BadRequest(erro.Mensagem, erro.Code),
    };
}
