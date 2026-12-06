namespace MareAuto.Infrastructure.Services.Common;

/// <summary>
/// Fuso do tenant (FUN-07): a API fala UTC; "hoje", janelas e lotes usam <c>Tenant.Timezone</c>
/// (IANA). Em Windows o .NET resolve IANA via ICU; se não resolver, cai em <c>America/Sao_Paulo</c>
/// e por fim em UTC — nunca lança.
/// </summary>
public static class FusoHorario
{
    public const string Padrao = "America/Sao_Paulo";

    public static TimeZoneInfo Obter(string? id)
    {
        if (TryObter(id, out var tz)) return tz;
        if (TryObter(Padrao, out tz)) return tz;
        return TimeZoneInfo.Utc;
    }

    public static bool EhValido(string? id) => TryObter(id, out _);

    public static DateTime AgoraLocal(string? timezone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Obter(timezone));

    public static DateTime ParaLocal(DateTime utc, string? timezone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Obter(timezone));

    public static DateTime ParaUtc(DateTime local, string? timezone) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Obter(timezone));

    private static bool TryObter(string? id, out TimeZoneInfo tz)
    {
        tz = TimeZoneInfo.Utc;
        if (string.IsNullOrWhiteSpace(id)) return false;
        try
        {
            tz = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (TimeZoneNotFoundException) { return false; }
        catch (InvalidTimeZoneException) { return false; }
    }
}
