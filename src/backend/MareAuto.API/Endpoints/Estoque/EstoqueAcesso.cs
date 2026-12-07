using MareAuto.API.Common;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Stock;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Estoque;

/// <summary>
/// Guardas que TODA rota do estoque repete: a flag <c>TenantSettings.StockEnabled</c> (módulo
/// opcional — API §0: desligado → <c>403 modulo_desligado</c>) e a permissão de REQUISITOS §3.
/// Num lugar só para quinze rotas nunca discordarem.
///
/// A ORDEM é flag primeiro, permissão depois: com o módulo desligado, mesmo o Dono recebe
/// <c>modulo_desligado</c>, que é a informação ÚTIL ("ligue em Configurações › Módulos"), e não
/// <c>sem_permissao</c>, que mandaria procurar o erro no lugar errado. Mesma escolha que o módulo
/// <c>financeiro</c> fez com <c>FinanceEnabled</c>.
/// </summary>
internal static class EstoqueAcesso
{
    internal const string NomeDoModulo = "Estoque";

    /// <summary>Flag do módulo; <c>null</c> quando pode seguir.</summary>
    internal static async Task<IResult?> ExigirModuloAsync(AppDbContext db, CancellationToken ct)
    {
        var ligado = await db.TenantSettings.AsNoTracking().Select(s => s.StockEnabled).FirstOrDefaultAsync(ct);
        return ligado ? null : Erros.ModuloDesligado(NomeDoModulo);
    }

    /// <summary>Flag + permissão numa chamada. É isto que cada rota chama na primeira linha.</summary>
    internal static async Task<IResult?> ExigirAsync(HttpContext ctx, AppDbContext db, string permissao,
        CancellationToken ct)
    {
        if (await ExigirModuloAsync(db, ct) is { } desligado) return desligado;
        return Permissoes.Exigir(ctx, permissao);
    }

    /// <summary>
    /// Fila de pedidos de peça: <c>estoque.ver</c> OU <c>execucao.separar_peca</c>. A Recepção não
    /// tem <c>estoque.ver</c> plena na matriz, mas é ela que separa peça quando não há estoquista no
    /// turno (REQUISITOS §3: <c>execucao.separar_peca</c> = X para Recepção).
    /// </summary>
    internal static async Task<IResult?> ExigirFilaAsync(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (await ExigirModuloAsync(db, ct) is { } desligado) return desligado;

        return Permissoes.Pode(ctx, Permissoes.Estoque.Ver) || Permissoes.Pode(ctx, Permissoes.Execucao.SepararPeca)
            ? null
            : Erros.Forbidden();
    }

    /// <summary>
    /// Traduz o erro do serviço para a resposta HTTP de API §0/§24. <c>operacao_invalida</c> sai 400
    /// por padrão e 409 quando o corpo diz COM O QUE conflita (API §24, acréscimo da Onda 2b).
    /// </summary>
    internal static IResult ErroHttp(EstoqueErro erro) => erro switch
    {
        { SemPermissao: true } => Erros.Forbidden(erro.Mensagem),
        // 503 e não 400: o módulo de que a rota depende não está no ar (API §24, irmão de
        // `os_nao_disponivel`). Quem chama distingue "não dá agora" de "você mandou errado".
        { Indisponivel: true } => Results.Json(new { error = erro.Mensagem, code = Erros.Codigos.ExecucaoNaoDisponivel },
            statusCode: StatusCodes.Status503ServiceUnavailable),
        { NaoEncontrado: true } => Erros.NotFound(erro.Mensagem),
        { Code: EstoqueErro.Codigos.ConflitoEdicao } => Erros.ConflitoEdicao(),
        { Code: EstoqueErro.Codigos.EstoqueComReservas, Conflito: { } reservas } =>
            Results.Json(new { error = erro.Mensagem, code = erro.Code, conflito = reservas },
                statusCode: StatusCodes.Status409Conflict),
        { Code: EstoqueErro.Codigos.EstoqueComReservas } => Erros.Conflict(erro.Mensagem, erro.Code),
        { Conflito: { } conflito } =>
            Results.Json(new { error = erro.Mensagem, code = erro.Code, conflito },
                statusCode: StatusCodes.Status409Conflict),
        _ => Erros.BadRequest(erro.Mensagem, erro.Code),
    };

    /// <summary>Lê um enum da query/corpo aceitando o nome exato (sem diferenciar maiúsculas); <c>null</c> se não casar.</summary>
    internal static TEnum? Enum<TEnum>(string? valor) where TEnum : struct, Enum =>
        string.IsNullOrWhiteSpace(valor) ? null
        : System.Enum.TryParse<TEnum>(valor.Trim(), ignoreCase: true, out var v) ? v : null;

    /// <summary>Valores aceitos de um enum, para a mensagem de erro dizer o que usar.</summary>
    internal static string Valores<TEnum>() where TEnum : struct, Enum =>
        string.Join(", ", System.Enum.GetNames<TEnum>());

    /// <summary><c>true</c>/<c>false</c>/<c>1</c>/<c>0</c> da query; <c>null</c> quando ausente.</summary>
    internal static bool? LerBool(string? valor) => valor?.Trim().ToLowerInvariant() switch
    {
        null or "" => null,
        "true" or "1" or "sim" => true,
        "false" or "0" or "nao" or "não" => false,
        _ => null,
    };

    /// <summary><c>YYYY-MM-DD</c> da query; <c>null</c> quando ausente ou inválida.</summary>
    internal static DateOnly? LerData(string? valor) =>
        DateOnly.TryParse(valor, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;

    internal static Guid? LerGuid(string? valor) => Guid.TryParse(valor, out var g) ? g : null;
}
