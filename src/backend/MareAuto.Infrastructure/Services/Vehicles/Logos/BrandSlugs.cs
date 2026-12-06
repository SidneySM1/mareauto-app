namespace MareAuto.Infrastructure.Services.Vehicles.Logos;

/// <summary>
/// Marca (como vem da FIPE) → slug do SimpleIcons e → arquivo do Wikimedia Commons, conforme o que foi
/// MEDIDO em APIS-EXTERNAS §4. Só entram slugs confirmados com HTTP 200: pedir um slug inexistente
/// gastaria uma ida à rede para receber 404 em toda prévia.
///
/// A FIPE escreve nomes como "VW - VolksWagen", "GM - Chevrolet", "Citroën", "Kia Motors": a
/// normalização tira acento, caixa e a parte antes do " - ".
/// </summary>
public static class BrandSlugs
{
    /// <summary>40 slugs confirmados em APIS-EXTERNAS §4.1 (HTTP 200 no cdn.simpleicons.org).</summary>
    public static readonly IReadOnlySet<string> SlugsConfirmados = new HashSet<string>(StringComparer.Ordinal)
    {
        "honda", "toyota", "volkswagen", "fiat", "chevrolet", "ford", "hyundai", "renault", "nissan",
        "jeep", "bmw", "audi", "peugeot", "citroen", "kia", "mitsubishi", "suzuki", "subaru", "volvo",
        "porsche", "mini", "tesla", "ram", "chrysler", "ferrari", "lamborghini", "maserati", "mclaren",
        "astonmartin", "bentley", "rollsroyce", "mg", "iveco", "scania", "smart", "seat", "skoda",
        "opel", "mahindra", "polestar",
    };

    /// <summary>Nome normalizado da marca → slug do SimpleIcons.</summary>
    private static readonly Dictionary<string, string> PorNome = new(StringComparer.Ordinal)
    {
        ["honda"] = "honda",
        ["toyota"] = "toyota",
        ["volkswagen"] = "volkswagen",
        ["vw"] = "volkswagen",
        ["fiat"] = "fiat",
        ["chevrolet"] = "chevrolet",
        ["gm"] = "chevrolet",
        ["ford"] = "ford",
        ["hyundai"] = "hyundai",
        ["renault"] = "renault",
        ["nissan"] = "nissan",
        ["jeep"] = "jeep",
        ["bmw"] = "bmw",
        ["audi"] = "audi",
        ["peugeot"] = "peugeot",
        ["citroen"] = "citroen",
        ["kia"] = "kia",
        ["kia motors"] = "kia",
        ["mitsubishi"] = "mitsubishi",
        ["suzuki"] = "suzuki",
        ["subaru"] = "subaru",
        ["volvo"] = "volvo",
        ["porsche"] = "porsche",
        ["mini"] = "mini",
        ["tesla"] = "tesla",
        ["ram"] = "ram",
        ["chrysler"] = "chrysler",
        ["ferrari"] = "ferrari",
        ["lamborghini"] = "lamborghini",
        ["maserati"] = "maserati",
        ["mclaren"] = "mclaren",
        ["aston martin"] = "astonmartin",
        ["bentley"] = "bentley",
        ["rolls royce"] = "rollsroyce",
        ["rolls-royce"] = "rollsroyce",
        ["mg"] = "mg",
        ["iveco"] = "iveco",
        ["scania"] = "scania",
        ["smart"] = "smart",
        ["seat"] = "seat",
        ["skoda"] = "skoda",
        ["opel"] = "opel",
        ["mahindra"] = "mahindra",
        ["polestar"] = "polestar",
        // Motos que a FIPE lista com sufixo (os slugs são os mesmos das marcas de carro).
        ["honda motos"] = "honda",
        ["suzuki motos"] = "suzuki",
        ["bmw motos"] = "bmw",
    };

    /// <summary>
    /// Marcas SEM slug no SimpleIcons (404 medido) → arquivo do Wikimedia Commons verificado em
    /// APIS-EXTERNAS §4.2. A thumbnail da página da marca na Wikipedia NÃO serve (devolve foto de
    /// prédio/carro), por isso só estes arquivos entram.
    /// </summary>
    private static readonly Dictionary<string, string> Wikimedia = new(StringComparer.Ordinal)
    {
        ["mercedes benz"] = "https://upload.wikimedia.org/wikipedia/commons/9/98/Mercedes-Benz_Star_%281969-1986%2C_2025-%29.svg",
        ["mercedes"] = "https://upload.wikimedia.org/wikipedia/commons/9/98/Mercedes-Benz_Star_%281969-1986%2C_2025-%29.svg",
        ["chery"] = "https://upload.wikimedia.org/wikipedia/commons/b/b6/Chery_logo.svg",
        ["caoa chery"] = "https://upload.wikimedia.org/wikipedia/commons/b/b6/Chery_logo.svg",
        ["land rover"] = "https://upload.wikimedia.org/wikipedia/en/9/9f/Land_Rover_logo_black.svg",
        ["jac"] = "https://upload.wikimedia.org/wikipedia/commons/d/de/New_Jac_motors_logo.png",
        ["troller"] = "https://upload.wikimedia.org/wikipedia/commons/b/bd/Troller_logo.png",
    };

    /// <summary>Cor de marca para o SVG de iniciais; padrão = brand do tema.</summary>
    public const string CorPadrao = "#0e7490";

    /// <summary>
    /// Normaliza o nome da marca: sem acento, minúsculas, sem a parte antes do " - " ("VW - VolksWagen"
    /// → "volkswagen") e com pontuação virando espaço ("Mercedes-Benz" → "mercedes benz").
    /// </summary>
    public static string Normalizar(string? marca)
    {
        if (string.IsNullOrWhiteSpace(marca)) return string.Empty;

        var s = ModelFamily.SemAcento(marca).Trim();
        var hifenEspacado = s.IndexOf(" - ", StringComparison.Ordinal);
        if (hifenEspacado >= 0) s = s[(hifenEspacado + 3)..];

        var sb = new System.Text.StringBuilder(s.Length);
        var espaco = false;
        foreach (var c in s)
        {
            if (char.IsAsciiLetterOrDigit(c)) { sb.Append(c); espaco = false; }
            else if (!espaco && sb.Length > 0) { sb.Append(' '); espaco = true; }
        }
        return sb.ToString().Trim();
    }

    /// <summary>Slug do SimpleIcons, ou <c>null</c> quando a marca não tem (não tenta a rede à toa).</summary>
    public static string? Slug(string? marca)
    {
        var nome = Normalizar(marca);
        if (nome.Length == 0) return null;

        if (PorNome.TryGetValue(nome, out var slug) && SlugsConfirmados.Contains(slug)) return slug;

        // "Honda CG 160" / "Volkswagen Caminhões": casa pelo primeiro termo conhecido.
        var primeira = nome.Split(' ')[0];
        if (PorNome.TryGetValue(primeira, out slug) && SlugsConfirmados.Contains(slug)) return slug;

        var semEspaco = nome.Replace(" ", string.Empty);
        return SlugsConfirmados.Contains(semEspaco) ? semEspaco : null;
    }

    /// <summary>Arquivo do Wikimedia Commons mapeado à mão, ou <c>null</c>.</summary>
    public static string? UrlWikimedia(string? marca)
    {
        var nome = Normalizar(marca);
        if (nome.Length == 0) return null;
        if (Wikimedia.TryGetValue(nome, out var url)) return url;
        var primeira = nome.Split(' ')[0];
        return Wikimedia.TryGetValue(primeira, out url) ? url : null;
    }

    /// <summary>Até 3 letras para o SVG gerado: "BYD" → "BYD", "Mercedes-Benz" → "MB", "Fiat" → "FI".</summary>
    public static string Iniciais(string? marca)
    {
        var nome = Normalizar(marca).ToUpperInvariant();
        if (nome.Length == 0) return "??";

        var palavras = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (palavras.Length >= 2)
            return new string(palavras.Take(3).Select(p => p[0]).ToArray());

        var unica = palavras[0];
        // Sigla curta inteira (BYD, DS, JAC); nome comprido vira as 2 primeiras letras.
        return unica.Length <= 3 ? unica : unica[..2];
    }
}
