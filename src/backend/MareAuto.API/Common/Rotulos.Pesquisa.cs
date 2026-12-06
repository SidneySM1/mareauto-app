using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo pesquisa, espelhados em <c>src/lib/labels/pesquisa.ts</c>.
/// Partial de <c>Rotulos</c> — o arquivo base é da fundação.
/// </summary>
public static partial class Rotulos
{
    public static string CategoriaNps(NpsCategory categoria) => categoria switch
    {
        NpsCategory.Promoter => "Promotor",
        NpsCategory.Passive => "Neutro",
        NpsCategory.Detractor => "Detrator",
        _ => categoria.ToString(),
    };

    /// <summary>Como a equipe lê a nota numa frase ("Nota 9 — promotor").</summary>
    public static string FaixaDaNota(short nota) => CategoriaNps(NpsCategorias.De(nota));

    /// <summary>Sentimento do comentário (IA-04; até lá derivado da nota em <c>SurveyService</c>).</summary>
    public static string Sentimento(string? sentimento) => sentimento switch
    {
        "positivo" => "Positivo",
        "negativo" => "Negativo",
        "neutro" => "Neutro",
        null or "" => "—",
        _ => sentimento,
    };
}
