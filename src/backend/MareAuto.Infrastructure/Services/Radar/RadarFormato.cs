using System.Globalization;

namespace MareAuto.Infrastructure.Services.Radar;

/// <summary>
/// Formatação pt-BR compartilhada pelo Radar: km com ponto de milhar, datas <c>dd/MM/yyyy</c> e
/// "há N meses" como a recepção fala. Fica num lugar só porque três partes escrevem texto para
/// humanos — o rótulo do sinal (chip), o corpo do fallback e os fatos que vão ao prompt da IA — e
/// elas precisam dizer o mesmo número da mesma forma.
/// </summary>
public static class RadarFormato
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>"137.800" (sem a unidade, para quem quer compor a frase).</summary>
    public static string Numero(int valor) => valor.ToString("N0", PtBr);

    /// <summary>"137.800 km".</summary>
    public static string Km(int valor) => $"{Numero(valor)} km";

    /// <summary>"cerca de 148 mil km" — é como se fala de km projetado, sem fingir precisão.</summary>
    public static string KmAproximado(int valor)
    {
        if (valor < 1_000) return Km(valor);
        var mil = (int)Math.Round(valor / 1_000d);
        return $"{Numero(mil)} mil km";
    }

    public static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", PtBr);

    public static string? Data(DateOnly? data) => data is { } d ? Data(d) : null;

    /// <summary>Meses cheios entre duas datas (14/03 → 14/05 = 2; 13/05 = 1).</summary>
    public static int MesesEntre(DateOnly de, DateOnly ate)
    {
        var meses = ((ate.Year - de.Year) * 12) + ate.Month - de.Month;
        if (ate.Day < de.Day) meses--;
        return Math.Max(meses, 0);
    }

    /// <summary>"há 11 meses", "há 1 ano e 2 meses", "há 18 dias" — texto curto para o chip.</summary>
    public static string TempoDesde(DateOnly de, DateOnly hoje)
    {
        var meses = MesesEntre(de, hoje);
        if (meses == 0)
        {
            var dias = hoje.DayNumber - de.DayNumber;
            return dias <= 1 ? "hoje" : $"há {dias} dias";
        }
        if (meses < 12) return $"há {meses} {(meses == 1 ? "mês" : "meses")}";

        var anos = meses / 12;
        var resto = meses % 12;
        var parteAnos = $"{anos} {(anos == 1 ? "ano" : "anos")}";
        return resto == 0 ? $"há {parteAnos}" : $"há {parteAnos} e {resto} {(resto == 1 ? "mês" : "meses")}";
    }

    /// <summary>"em 12 dias", "amanhã", "hoje", "vencida há 3 dias".</summary>
    public static string Prazo(DateOnly data, DateOnly hoje)
    {
        var dias = data.DayNumber - hoje.DayNumber;
        return dias switch
        {
            < 0 => $"vencida há {-dias} {(-dias == 1 ? "dia" : "dias")}",
            0 => "hoje",
            1 => "amanhã",
            _ => $"em {dias} dias",
        };
    }

    /// <summary>Primeiro nome, como o cliente é chamado no WhatsApp ("Sidney Mota" → "Sidney").</summary>
    public static string PrimeiroNome(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome)) return "você";
        var partes = nome.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return partes.Length == 0 ? "você" : partes[0];
    }

    /// <summary>
    /// Placa parcial para o prompt da IA (<c>ABC-1*23</c>): LGPD de IA.md §0 — a placa inteira
    /// identifica o veículo, e o modelo não precisa dela para escrever a mensagem.
    /// </summary>
    public static string? PlacaParcial(string? placa)
    {
        if (string.IsNullOrWhiteSpace(placa)) return null;
        var limpa = placa.Replace("-", string.Empty).Trim().ToUpperInvariant();
        if (limpa.Length < 7) return limpa.Length <= 3 ? limpa : $"{limpa[..3]}-{new string('*', limpa.Length - 3)}";
        return $"{limpa[..3]}-{limpa[3]}*{limpa[5..]}";
    }

    /// <summary>Minúscula só da primeira letra, para juntar rótulos numa frase ("Hora do óleo" → "hora do óleo").</summary>
    public static string ComecaMinusculo(string texto) =>
        string.IsNullOrEmpty(texto) || char.IsLower(texto[0]) ? texto : char.ToLowerInvariant(texto[0]) + texto[1..];

    /// <summary>"a e b", "a, b e c" — junção pt-BR, sem vírgula antes do "e".</summary>
    public static string Juntar(IEnumerable<string> partes)
    {
        var lista = partes.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        return lista.Count switch
        {
            0 => string.Empty,
            1 => lista[0],
            2 => $"{lista[0]} e {lista[1]}",
            _ => $"{string.Join(", ", lista.Take(lista.Count - 1))} e {lista[^1]}",
        };
    }
}
