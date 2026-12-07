namespace MareAuto.Infrastructure.Services.Settings;

/// <summary>
/// Erro de negócio das Configurações no formato que a API publica (<c>{error, code}</c> de API §0).
/// Os serviços devolvem isto em vez de lançar: a Infrastructure não conhece <c>IResult</c>, e o
/// endpoint traduz em 400/403/404/409 (mesmo desenho de <c>ExecucaoErro</c> no módulo execução).
/// </summary>
/// <param name="Code">Código snake_case de API §24.</param>
/// <param name="Mensagem">Texto em português dizendo o que fazer.</param>
/// <param name="Campos">Erros por campo do <c>400 validacao</c> (API §0).</param>
/// <param name="Conflito">Verdadeiro quando o certo é 409 (ex.: estoque com reservas abertas).</param>
/// <param name="NaoEncontrado">Verdadeiro quando o certo é 404.</param>
/// <param name="Detalhes">Lista que acompanha o 409 (as peças com reserva aberta, por exemplo).</param>
public sealed record ConfiguracaoErro(
    string Code,
    string Mensagem,
    IReadOnlyDictionary<string, string>? Campos = null,
    bool Conflito = false,
    bool NaoEncontrado = false,
    IReadOnlyList<string>? Detalhes = null)
{
    /// <summary>Códigos usados pelo módulo; espelham <c>Erros.Codigos</c> da API, que esta camada não referencia.</summary>
    public static class Codigos
    {
        public const string Validacao = "validacao";
        public const string NaoEncontrado = "nao_encontrado";

        /// <summary>API §24 — está no contrato, mas ainda não existe em <c>Erros.Codigos</c> (anotado para o integrador).</summary>
        public const string EstoqueComReservas = "estoque_com_reservas";
    }

    public static ConfiguracaoErro NaoAchou(string mensagem) =>
        new(Codigos.NaoEncontrado, mensagem, NaoEncontrado: true);

    public static ConfiguracaoErro Invalido(string mensagem, IReadOnlyDictionary<string, string>? campos = null) =>
        new(Codigos.Validacao, mensagem, campos);

    public static ConfiguracaoErro Campo(string campo, string mensagem) =>
        new(Codigos.Validacao, mensagem, new Dictionary<string, string>(StringComparer.Ordinal) { [campo] = mensagem });
}
