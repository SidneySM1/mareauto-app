using System.Globalization;
using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo garantia (DOMINIO §7), espelhados em <c>src/lib/labels/garantia.ts</c>.
/// Partial de <c>Rotulos</c> — o arquivo base é da fundação.
/// </summary>
public static partial class Rotulos
{
    private static readonly CultureInfo PtBrGarantia = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// "Vigente", "Vencida", "Acionada", "Anulada". De propósito NÃO é a tradução literal do enum:
    /// na boca da oficina a garantia "vence", não "expira", e o cliente "aciona" a garantia.
    /// </summary>
    public static string StatusDaGarantia(WarrantyStatus status) => status switch
    {
        WarrantyStatus.Active => "Vigente",
        WarrantyStatus.Expired => "Vencida",
        WarrantyStatus.Claimed => "Acionada",
        WarrantyStatus.Void => "Anulada",
        _ => status.ToString(),
    };

    /// <summary>
    /// Validade em uma linha: "até 06/03/2027 ou 152.010 km" — as duas condições, porque expira na
    /// primeira que chegar (RN-27). Sem limite nenhum devolve "sem limite".
    /// </summary>
    public static string ValidadeDaGarantia(DateOnly? ate, int? ateKm)
    {
        var data = ate is { } d ? $"até {d.ToString("dd/MM/yyyy", PtBrGarantia)}" : null;
        var km = ateKm is { } k ? $"{k.ToString("N0", PtBrGarantia)} km" : null;

        return (data, km) switch
        {
            (not null, not null) => $"{data} ou {km}",
            (not null, null) => data!,
            (null, not null) => $"até {km}",
            _ => "sem limite",
        };
    }

    /// <summary>Texto curto do vencimento para a lista ("vence em 9 dias", "venceu há 3 dias", "vence hoje").</summary>
    public static string VencimentoDaGarantia(int? diasParaVencer) => diasParaVencer switch
    {
        null => "sem prazo",
        0 => "vence hoje",
        1 => "vence amanhã",
        > 1 => $"vence em {diasParaVencer} dias",
        -1 => "venceu ontem",
        _ => $"venceu há {-diasParaVencer} dias",
    };
}
