using System.Globalization;
using System.Text;

namespace MareAuto.Infrastructure.Services.Vehicles;

/// <summary>
/// Nome curto do modelo (RN-05 / VEI-03): primeira palavra do nome FIPE; se tiver ≤ 3 caracteres ou for
/// numérica, junta a segunda palavra. É o que aparece em cards, headline do Radar, título da busca na
/// Wikipedia e em <c>{{veiculo.modelo}}</c> — por isso a segunda palavra só entra quando AJUDA a
/// identificar o carro: cilindrada ("1.0"), válvulas ("16V"), carroceria ("Sed.") e câmbio ("Aut.") são
/// ruído e ficam de fora, senão "Gol 1.0 Flex" viraria a família "Gol 1.0" e a busca de imagem falharia.
/// </summary>
public static class ModelFamily
{
    public const int TamanhoMaximo = 40;

    private static readonly HashSet<string> Ruido = new(StringComparer.OrdinalIgnoreCase)
    {
        "SED", "SEDAN", "HATCH", "HB", "CP", "COUPE", "CABRIO", "CONV", "PERUA", "SW", "PICKUP", "CAB",
        "AUT", "AUTOMATICO", "MEC", "MANUAL", "CVT", "FLEX", "GASOLINA", "ALCOOL", "DIESEL", "TURBO",
        "TB", "TDI", "TSI", "GDI", "MPI", "MPFI", "EFI", "V", "P", "PORTAS", "VALV", "VALVULAS",
        "4X4", "4X2", "AWD", "4WD", "2WD", "DIESEL", "ELETRICO", "HYBRID", "HIBRIDO", "GNV",
    };

    /// <summary>
    /// Deriva a família de um nome de modelo. Devolve string vazia só quando a entrada é vazia.
    /// Ex.: "Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut." → "Civic"; "C3 Picasso GLX 1.6" → "C3 Picasso";
    /// "Gol 1.0 Flex 8V 4p" → "Gol".
    /// </summary>
    public static string Derivar(string? nomeDoModelo)
    {
        var palavras = Palavras(nomeDoModelo);
        if (palavras.Count == 0) return string.Empty;

        var primeira = palavras[0];
        if (!PrecisaDeSegunda(primeira) || palavras.Count == 1) return Cortar(primeira);

        var segunda = palavras[1];
        if (EhRuido(segunda)) return Cortar(primeira);
        return Cortar($"{primeira} {segunda}");
    }

    /// <summary>
    /// Primeira palavra sozinha — última tentativa da busca de imagem quando a família composta
    /// ("208 Griffe") não acha página na Wikipedia.
    /// </summary>
    public static string PrimeiraPalavra(string? nomeDoModelo)
    {
        var palavras = Palavras(nomeDoModelo);
        return palavras.Count == 0 ? string.Empty : Cortar(palavras[0]);
    }

    /// <summary>Usa a família informada pelo usuário quando houver; senão deriva do modelo.</summary>
    public static string OuDerivar(string? familiaInformada, string? nomeDoModelo) =>
        string.IsNullOrWhiteSpace(familiaInformada) ? Derivar(nomeDoModelo) : Cortar(familiaInformada.Trim());

    private static bool PrecisaDeSegunda(string palavra) =>
        palavra.Length <= 3 || palavra.All(char.IsAsciiDigit);

    private static bool EhRuido(string palavra)
    {
        if (Ruido.Contains(palavra)) return true;
        if (!char.IsAsciiDigit(palavra[0])) return false;

        // Número PURO é parte do nome ("CG 160", "Biz 125", "208"); número misturado com outro
        // caractere é especificação técnica ("1.0", "16V", "4p", "4x4") e não entra na família.
        return palavra.All(char.IsAsciiDigit) ? palavra.Length < 2 : true;
    }

    /// <summary>Palavras significativas: separa por espaço e pontuação, mantendo "1.8" e "C3" inteiros.</summary>
    private static List<string> Palavras(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return [];

        var sb = new StringBuilder();
        var palavras = new List<string>();
        void Fechar()
        {
            if (sb.Length > 0) { palavras.Add(sb.ToString()); sb.Clear(); }
        }

        var anterior = '\0';
        foreach (var bruto in texto.Trim())
        {
            var c = bruto;
            if (char.IsAsciiLetterOrDigit(c) || c == '-')
            {
                sb.Append(c);
            }
            else if ((c is '.' or ',') && sb.Length > 0 && char.IsAsciiDigit(anterior))
            {
                // "1.8" continua uma palavra; "Sed." fecha.
                sb.Append('.');
            }
            else
            {
                Fechar();
            }
            anterior = c;
        }
        Fechar();

        return palavras.Where(p => p.Length > 0).ToList();
    }

    private static string Cortar(string valor)
    {
        var limpo = valor.Trim().TrimEnd('.', '-', ',');
        if (limpo.Length == 0) limpo = valor.Trim();
        return limpo.Length <= TamanhoMaximo ? limpo : limpo[..TamanhoMaximo].TrimEnd();
    }

    /// <summary>
    /// Conserta nome de modelo que vem TODO EM MAIÚSCULAS do provedor de placa ("CIVIC" → "Civic"),
    /// sem estragar as siglas de catálogo, que têm dígito ou são curtas ("HB20", "CG", "T-Cross"):
    /// a família aparece em cards, headline do Radar e <c>{{veiculo.modelo}}</c>.
    /// </summary>
    public static string NormalizarCaixa(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;

        var partes = texto.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var saida = partes.Select(p =>
            p.Length >= 4 && p.All(c => !char.IsAsciiDigit(c)) && p.Where(char.IsLetter).All(char.IsUpper)
                ? char.ToUpperInvariant(p[0]) + p[1..].ToLowerInvariant()
                : p);
        return string.Join(' ', saida);
    }

    /// <summary>Minúsculas sem acento, para comparar nomes de marca/modelo da FIPE com texto digitado.</summary>
    public static string SemAcento(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
        var decomposto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }
}
