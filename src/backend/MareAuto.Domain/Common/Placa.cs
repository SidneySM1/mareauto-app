using System.Text.RegularExpressions;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Common;

/// <summary>
/// Placa veicular brasileira: antiga <c>AAA9999</c> e Mercosul <c>AAA9A99</c>.
/// Normaliza (maiúsculas, sem hífen/espaço), identifica o formato, formata para exibição
/// (<c>ABC-1D23</c>) e converte entre os dois padrões (a 2ª posição numérica da antiga vira
/// letra: 0→A, 1→B … 9→J), o que permite casar o mesmo carro em qualquer grafia.
/// </summary>
public static partial class Placa
{
    [GeneratedRegex("^[A-Z]{3}[0-9]{4}$")]
    private static partial Regex RegexAntiga();

    [GeneratedRegex("^[A-Z]{3}[0-9][A-Z][0-9]{2}$")]
    private static partial Regex RegexMercosul();

    private const string LetrasMercosul = "ABCDEFGHIJ";

    /// <summary>
    /// Só letras e dígitos em maiúsculas (ex.: <c>"abc-1d23"</c> → <c>"ABC1D23"</c>), ou
    /// <c>null</c> quando não casa com nenhum dos dois formatos.
    /// </summary>
    public static string? Normalizar(string? entrada)
    {
        if (string.IsNullOrWhiteSpace(entrada)) return null;
        var s = new string(entrada.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return Formato(s) == PlateFormat.None ? null : s;
    }

    public static bool TryNormalizar(string? entrada, out string normalizada)
    {
        var r = Normalizar(entrada);
        normalizada = r ?? string.Empty;
        return r is not null;
    }

    public static bool EhValida(string? entrada) => Normalizar(entrada) is not null;

    /// <summary>Formato de uma placa já normalizada (ou de qualquer texto; não normaliza antes).</summary>
    public static PlateFormat Formato(string? normalizada)
    {
        if (string.IsNullOrEmpty(normalizada)) return PlateFormat.None;
        if (RegexMercosul().IsMatch(normalizada)) return PlateFormat.Mercosul;
        if (RegexAntiga().IsMatch(normalizada)) return PlateFormat.Old;
        return PlateFormat.None;
    }

    /// <summary>Exibição: <c>ABC-1D23</c> / <c>ABC-1234</c>. Entrada inválida volta como veio.</summary>
    public static string Formatar(string? entrada)
    {
        var n = Normalizar(entrada);
        return n is null ? entrada ?? string.Empty : $"{n[..3]}-{n[3..]}";
    }

    /// <summary>Converte antiga → Mercosul (<c>ABC1234</c> → <c>ABC1C34</c>); Mercosul volta igual.</summary>
    public static string? ParaMercosul(string? entrada)
    {
        var n = Normalizar(entrada);
        if (n is null) return null;
        if (Formato(n) == PlateFormat.Mercosul) return n;
        return n[..4] + LetrasMercosul[n[4] - '0'] + n[5..];
    }

    /// <summary>
    /// Converte Mercosul → antiga (<c>ABC1C34</c> → <c>ABC1234</c>). Só é possível quando a letra
    /// da 5ª posição está em A–J; fora disso devolve <c>null</c> (placa que nunca existiu no padrão antigo).
    /// </summary>
    public static string? ParaAntiga(string? entrada)
    {
        var n = Normalizar(entrada);
        if (n is null) return null;
        if (Formato(n) == PlateFormat.Old) return n;
        var idx = LetrasMercosul.IndexOf(n[4]);
        return idx < 0 ? null : n[..4] + (char)('0' + idx) + n[5..];
    }

    /// <summary>Verdadeiro quando as duas placas identificam o mesmo veículo em qualquer dos formatos.</summary>
    public static bool Equivalentes(string? a, string? b)
    {
        var ma = ParaMercosul(a);
        var mb = ParaMercosul(b);
        return ma is not null && ma == mb;
    }
}
