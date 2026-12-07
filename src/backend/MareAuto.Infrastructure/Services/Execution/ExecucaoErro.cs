namespace MareAuto.Infrastructure.Services.Execution;

/// <summary>
/// Erro de negócio do pátio no formato que a API publica (<c>{error, code}</c> de API §0). Os
/// serviços devolvem isto em vez de lançar: o endpoint traduz em 400/403/404/409 com
/// <c>MareAuto.API.Common.Erros</c> — a Infrastructure não conhece <c>IResult</c>.
/// </summary>
/// <param name="Code">Código snake_case de API §24 (<c>Erros.Codigos.*</c>).</param>
/// <param name="Mensagem">Texto em português dizendo o que fazer.</param>
/// <param name="Motivos">Pré-condições abertas (corpo do 409 <c>transicao_invalida</c>).</param>
/// <param name="SemPermissao">Verdadeiro quando o certo é 403, não 409.</param>
/// <param name="NaoEncontrado">Verdadeiro quando o certo é 404.</param>
public sealed record ExecucaoErro(
    string Code,
    string Mensagem,
    IReadOnlyList<string>? Motivos = null,
    bool SemPermissao = false,
    bool NaoEncontrado = false)
{
    /// <summary>Códigos usados pelo módulo. Espelham <c>Erros.Codigos</c> da API, que a Infrastructure não referencia.</summary>
    public static class Codigos
    {
        public const string Validacao = "validacao";
        public const string NaoEncontrado = "nao_encontrado";
        public const string SemPermissao = "sem_permissao";
        public const string OperacaoInvalida = "operacao_invalida";
        public const string TransicaoInvalida = "transicao_invalida";
        public const string ConflitoEdicao = "conflito_edicao";
    }

    public static ExecucaoErro NaoAchou(string mensagem) =>
        new(Codigos.NaoEncontrado, mensagem, NaoEncontrado: true);

    public static ExecucaoErro Invalido(string mensagem) =>
        new(Codigos.Validacao, mensagem);

    public static ExecucaoErro Operacao(string mensagem) =>
        new(Codigos.OperacaoInvalida, mensagem);

    public static ExecucaoErro Proibido(string mensagem) =>
        new(Codigos.SemPermissao, mensagem, SemPermissao: true);

    /// <summary>
    /// 409 com os motivos em português — o mesmo corpo que o módulo <c>os</c> devolve quando a
    /// máquina de estados recusa (API §9: "409 <c>transicao_invalida</c> com motivos").
    /// </summary>
    public static ExecucaoErro Transicao(string mensagem, IReadOnlyList<string>? motivos = null) =>
        new(Codigos.TransicaoInvalida, mensagem, motivos);

    /// <summary>Sem o módulo <c>orcamento</c> na árvore não há item para apontar/concluir.</summary>
    public static ExecucaoErro SemOrcamento() =>
        Operacao("Esta OS ainda não tem orçamento aprovado com itens. Monte o orçamento antes de apontar o serviço.");
}
