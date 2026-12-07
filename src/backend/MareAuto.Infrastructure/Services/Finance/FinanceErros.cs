namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// Erro de negócio do financeiro no formato que a API publica (<c>{error, code}</c> de API §0).
/// É um record próprio e não o <c>OsErro</c> do módulo <c>os</c>: aquele carrega campos de transição
/// (motivos, osNumero) que não dizem nada aqui, e este carrega o <see cref="Saldo"/>, que é o que a
/// tela de entrega precisa mostrar no 400 <c>pagamento_pendente</c>.
/// </summary>
/// <param name="Code">Código snake_case de API §24.</param>
/// <param name="Mensagem">Texto em português dizendo o que fazer.</param>
/// <param name="Saldo">Saldo em aberto, quando o erro é de pagamento.</param>
/// <param name="SemPermissao">Verdadeiro quando o certo é 403, não 400/409.</param>
public sealed record FinanceErro(string Code, string Mensagem, decimal? Saldo = null, bool SemPermissao = false);

/// <summary>
/// Códigos e textos do módulo. Os códigos vêm de <c>MareAuto.API.Common.Erros.Codigos</c> (API §24) —
/// repetidos aqui como constante porque a Infrastructure não referencia o projeto da API. São as
/// MESMAS strings: trocar por referência é mecânico, se um dia o integrador mover as constantes.
/// </summary>
public static class CodigosDoFinanceiro
{
    public const string Validacao = "validacao";
    public const string NaoEncontrado = "nao_encontrado";
    public const string OperacaoInvalida = "operacao_invalida";
    public const string PagamentoPendente = "pagamento_pendente";
    public const string ConflitoEdicao = "conflito_edicao";
    public const string SemPermissao = "sem_permissao";
    public const string ModuloDesligado = "modulo_desligado";

    /// <summary>Cobrança PIX que o intermediário não emitiu (chave errada, provedor fora, CPF ausente).</summary>
    public const string CobrancaNaoEmitida = "cobranca_nao_emitida";

    /// <summary>Nome do módulo como a mensagem de erro e o menu mostram.</summary>
    public const string NomeDoModulo = "Financeiro";
}
