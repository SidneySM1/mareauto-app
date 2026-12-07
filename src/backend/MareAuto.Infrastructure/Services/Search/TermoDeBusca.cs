using MareAuto.Domain.Entities;
using PlacaHelper = MareAuto.Domain.Common.Placa;
using TelefoneHelper = MareAuto.Domain.Common.Telefone;

namespace MareAuto.Infrastructure.Services.Search;

/// <summary>
/// O que o texto digitado "parece ser" (API §22: <c>tipoDetectado</c>). Não restringe a busca — todos
/// os grupos são consultados sempre; só decide QUAL grupo a tela mostra primeiro, porque quem digita
/// uma placa quer ver o carro e quem digita um telefone quer ver a pessoa.
/// </summary>
public enum TipoDetectado
{
    Texto,
    Placa,
    Telefone,
    Numero,
}

/// <summary>
/// Leitura do termo digitado: detecta o tipo e já deixa prontas as formas normalizadas que cada
/// consulta precisa (placa sem hífen, só dígitos, texto sem acento). É <b>puro</b> — sem banco — de
/// propósito: a detecção é a regra mais fácil de quebrar sem ninguém notar, e assim ela tem teste
/// próprio e roda em milissegundos.
///
/// Regras (BUS-01):
/// <list type="bullet">
/// <item>placa válida nos dois formatos (<c>ABC1D23</c>, <c>ABC-1234</c>) → <see cref="TipoDetectado.Placa"/>;</item>
/// <item>só dígitos, 8 ou mais → <see cref="TipoDetectado.Telefone"/> (DDD + número; CPF/CNPJ cai aqui
/// também, e está certo: os dois levam ao cliente);</item>
/// <item>só dígitos, até 7, ou começando com <c>#</c> → <see cref="TipoDetectado.Numero"/> (nº da OS);</item>
/// <item>o resto → <see cref="TipoDetectado.Texto"/> (nome, modelo, família).</item>
/// </list>
/// </summary>
/// <param name="Original">Termo como foi digitado, só sem espaços nas pontas.</param>
/// <param name="Tipo">Tipo detectado (ordena os grupos na tela).</param>
/// <param name="Placa">Placa normalizada quando <paramref name="Tipo"/> é <c>Placa</c>; nula fora disso.</param>
/// <param name="Telefone">Telefone em E.164 quando os dígitos formam um número válido; nulo quando não normaliza.</param>
/// <param name="Numero">Número da OS quando <paramref name="Tipo"/> é <c>Numero</c>.</param>
/// <param name="Texto">Minúsculas, sem acento e sem pontuação — casa com as colunas <c>SearchText</c>.</param>
/// <param name="Digitos">Só os dígitos do termo (telefone e documento são gravados sem máscara).</param>
/// <param name="TextoColado">
/// O mesmo texto sem os espaços. Existe por causa de quem digita a placa separada ("ABC 1D23"): a
/// <c>SearchText</c> guarda <c>abc1d23</c>, então sem isto a busca não acharia o carro.
/// </param>
public sealed record TermoDeBusca(
    string Original,
    TipoDetectado Tipo,
    string? Placa,
    string? Telefone,
    int? Numero,
    string Texto,
    string Digitos,
    string TextoColado)
{
    /// <summary>Mínimo de caracteres aceito pela busca global (API §22, TELAS §2).</summary>
    public const int MinimoDeCaracteres = 2;

    public bool Curto => Original.Length < MinimoDeCaracteres;

    /// <summary>Verdadeiro quando colar os espaços muda o termo — aí vale tentar as duas formas.</summary>
    public bool TemEspaco => !string.Equals(Texto, TextoColado, StringComparison.Ordinal);

    public static TermoDeBusca Ler(string? entrada)
    {
        var original = (entrada ?? string.Empty).Trim();
        var digitos = TelefoneHelper.SoDigitos(original);
        var texto = Vehicle.NormalizarBusca(original);
        var colado = texto.Replace(" ", string.Empty);
        var telefone = TelefoneHelper.Normalizar(original);

        TermoDeBusca Monte(TipoDetectado tipo, string? placa = null, int? numero = null) =>
            new(original, tipo, placa, telefone, numero, texto, digitos, colado);

        // Placa primeiro — tem letra e dígito, então nenhuma outra regra a alcança. Exige UM token:
        // "GOL 2015" também casa com o padrão antigo depois de tirar o espaço, e tratar isso como
        // placa faria a busca por "gol 2015" não achar nenhum Gol 2015 e oferecer "Nova entrada com
        // a placa GOL-2015". Placa separada por espaço ainda é achada pelo `TextoColado`.
        if (!original.Any(char.IsWhiteSpace) && PlacaHelper.Normalizar(original) is { } placa)
            return Monte(TipoDetectado.Placa, placa);

        var soDigitos = digitos.Length > 0 && !original.Any(char.IsLetter);
        var comCerquilha = original.StartsWith('#');

        if (soDigitos && (comCerquilha || digitos.Length <= 7))
        {
            if (int.TryParse(digitos, out var n))
                return Monte(TipoDetectado.Numero, numero: n);

            // "#99999999999999" não cabe em int. Quem digitou `#` quis dizer número de OS, então
            // chamar isso de telefone seria mentir: vira texto e a SearchText ainda tenta.
            if (comCerquilha)
                return Monte(TipoDetectado.Texto);
        }

        if (soDigitos && digitos.Length >= 8)
            return Monte(TipoDetectado.Telefone);

        return Monte(TipoDetectado.Texto);
    }

    /// <summary>Chave do <c>tipoDetectado</c> no JSON (API §22): <c>placa|telefone|numero|texto</c>.</summary>
    public static string Chave(TipoDetectado tipo) => tipo switch
    {
        TipoDetectado.Placa => "placa",
        TipoDetectado.Telefone => "telefone",
        TipoDetectado.Numero => "numero",
        _ => "texto",
    };
}
