namespace MareAuto.Infrastructure.Services.Stock;

/// <summary>
/// Erro de negócio do estoque no formato que a API publica (<c>{error, code}</c> de API §0). Os
/// serviços DEVOLVEM isto em vez de lançar: o endpoint traduz em 400/403/404/409 com
/// <c>MareAuto.API.Common.Erros</c> — a Infrastructure não conhece <c>IResult</c>. Mesmo desenho do
/// <c>ExecucaoErro</c> do módulo <c>execucao</c>, de propósito: quem já leu um lê o outro.
/// </summary>
/// <param name="Code">Código snake_case de API §24 (espelha <c>Erros.Codigos.*</c>).</param>
/// <param name="Mensagem">Texto em português dizendo o que fazer.</param>
/// <param name="Conflito">Com o que o estado atual conflita (corpo do 409).</param>
/// <param name="NaoEncontrado">Verdadeiro quando o certo é 404.</param>
/// <param name="SemPermissao">Verdadeiro quando o certo é 403.</param>
/// <param name="Indisponivel">Verdadeiro quando o certo é 503 (módulo de que a rota depende fora do ar).</param>
public sealed record EstoqueErro(
    string Code,
    string Mensagem,
    object? Conflito = null,
    bool NaoEncontrado = false,
    bool SemPermissao = false,
    bool Indisponivel = false)
{
    /// <summary>
    /// Códigos usados pelo módulo. Espelham <c>MareAuto.API.Common.Erros.Codigos</c>, que a
    /// Infrastructure não referencia (e por isso as strings são repetidas aqui, não importadas).
    /// Todos existem em API §24 e, desde a integração da Onda 2d, também como constante em
    /// <c>Erros.Codigos</c> — inclusive <see cref="EstoqueComReservas"/>, que a tabela já trazia
    /// como 409 e que até então não tinha dono.
    /// </summary>
    public static class Codigos
    {
        public const string Validacao = "validacao";
        public const string NaoEncontrado = "nao_encontrado";
        public const string SemPermissao = "sem_permissao";
        public const string OperacaoInvalida = "operacao_invalida";
        public const string ConflitoEdicao = "conflito_edicao";

        /// <summary>
        /// 409 de API §24. A baixa/ajuste deixaria o saldo FÍSICO abaixo do que já está reservado
        /// para OS aberta: a peça está comprometida com um carro que está no pátio. Zerar o saldo
        /// "no sistema" com a peça prometida é como vender duas vezes o mesmo jogo de pastilhas.
        /// </summary>
        public const string EstoqueComReservas = "estoque_com_reservas";

        /// <summary>
        /// 503 de API §24. A rota depende do módulo <c>execucao</c> (dono de <c>PartRequest</c>) e
        /// ele não está nesta instalação. Irmão de <c>os_nao_disponivel</c> e 503 pelo mesmo motivo:
        /// quem chama precisa distinguir "não dá para fazer agora" de "você mandou errado".
        /// </summary>
        public const string ExecucaoNaoDisponivel = "execucao_nao_disponivel";
    }

    public static EstoqueErro NaoAchou(string mensagem) =>
        new(Codigos.NaoEncontrado, mensagem, NaoEncontrado: true);

    public static EstoqueErro Invalido(string mensagem) =>
        new(Codigos.Validacao, mensagem);

    /// <summary>400 por padrão (API §24: <c>operacao_invalida</c> é 400 salvo conflito com outro registro).</summary>
    public static EstoqueErro Operacao(string mensagem) =>
        new(Codigos.OperacaoInvalida, mensagem);

    /// <summary>409 <c>operacao_invalida</c>: o conflito é com OUTRO registro, e o corpo diz com qual.</summary>
    public static EstoqueErro Conflita(string mensagem, object conflito) =>
        new(Codigos.OperacaoInvalida, mensagem, conflito);

    public static EstoqueErro Proibido(string mensagem) =>
        new(Codigos.SemPermissao, mensagem, SemPermissao: true);

    /// <summary>409 <c>estoque_com_reservas</c> com o quanto está reservado, para a tela explicar.</summary>
    public static EstoqueErro ComReservas(string mensagem, decimal reservado) =>
        new(Codigos.EstoqueComReservas, mensagem, new { reservado });

    /// <summary>503: o módulo de que a rota depende não está no ar.</summary>
    public static EstoqueErro SemModulo(string mensagem) =>
        new(Codigos.ExecucaoNaoDisponivel, mensagem, Indisponivel: true);

    /// <summary>Verdadeiro quando o endpoint deve responder 409 em vez de 400.</summary>
    public bool EhConflito => Code is Codigos.EstoqueComReservas or Codigos.ConflitoEdicao || Conflito is not null;
}
