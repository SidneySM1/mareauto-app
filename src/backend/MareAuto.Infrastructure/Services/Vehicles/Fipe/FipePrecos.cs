using System.Globalization;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Vehicles.Fipe;

/// <summary>
/// Conversões do formato da FIPE para o modelo interno. Estão fora do cliente HTTP para os testes
/// medirem a regra sem rede (APIS-EXTERNAS §1).
/// </summary>
public static class FipePrecos
{
    /// <summary>
    /// "R$ 66.084,00" → 66084.00. Tolera espaço fino, "R$" ausente e valor já em formato invariante.
    /// Texto sem dígito nenhum → <c>null</c> (a FIPE devolve "" em alguns registros antigos).
    /// </summary>
    public static decimal? Converter(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;

        var so = new string(texto.Where(c => char.IsAsciiDigit(c) || c is '.' or ',').ToArray());
        if (so.Length == 0) return null;

        // pt-BR: '.' é milhar e ',' é decimal. Sem vírgula, o ponto pode ser milhar ("66.084") ou
        // decimal ("66084.00"): decide pelo tamanho do último grupo (3 dígitos = milhar).
        if (so.Contains(','))
        {
            so = so.Replace(".", string.Empty).Replace(',', '.');
        }
        else if (so.Contains('.'))
        {
            var ultimoGrupo = so[(so.LastIndexOf('.') + 1)..];
            // "66.084" (grupo de 3) → milhar; "66084.00" → decimal, fica como está para o parse invariante.
            if (ultimoGrupo.Length == 3) so = so.Replace(".", string.Empty);
        }

        return decimal.TryParse(so, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    /// <summary>
    /// Combustível da FIPE ("Gasolina", "Álcool", "Diesel", "Flex") ou do provedor de placa
    /// ("ALCOOL/GASOLINA") → <see cref="FuelType"/>. Desconhecido → <c>null</c> (quem chama decide o padrão).
    /// </summary>
    public static FuelType? Combustivel(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = ModelFamily.SemAcento(texto);

        // Bicombustível aparece de várias formas; "flex" vem antes para "flex fuel" não cair em gasolina.
        if (t.Contains("flex") || (t.Contains("alcool") && t.Contains("gasolina")) || t.Contains("bicombust")) return FuelType.Flex;
        if (t.Contains("hibrid") || t.Contains("hybrid")) return FuelType.Hybrid;
        if (t.Contains("eletric") || t.Contains("electric")) return FuelType.Electric;
        if (t.Contains("diesel")) return FuelType.Diesel;
        if (t.Contains("gnv") || t.Contains("gas natural")) return FuelType.Cng;
        if (t.Contains("alcool") || t.Contains("etanol") || t.Contains("ethanol")) return FuelType.Ethanol;
        if (t.Contains("gasolina") || t.Contains("gasoline")) return FuelType.Gasoline;
        return FuelType.Other;
    }

    /// <summary>Tipo de tabela da FIPE pela categoria: moto → <c>motorcycles</c>, resto → <c>cars</c> (VEI-04).</summary>
    public static string Tipo(VehicleCategory categoria) =>
        categoria == VehicleCategory.Motorcycle ? "motorcycles" : "cars";

    /// <summary>Ano do <c>code</c> da FIPE ("2013-1" → 2013; "32000-1" = zero km → o ano corrente).</summary>
    public static int? AnoDoCodigo(string? yearCode)
    {
        if (string.IsNullOrWhiteSpace(yearCode)) return null;
        var parte = yearCode.Split('-')[0];
        if (!int.TryParse(parte, out var ano)) return null;
        return ano >= 32000 ? DateTime.UtcNow.Year : ano;
    }
}
