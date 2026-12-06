using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Common;

namespace MareAuto.Infrastructure.Services.Messaging;

/// <summary>
/// Janela de silêncio (MSG-04; NOTIFICACOES §1). Devolve QUANDO a mensagem pode sair — fora da
/// janela ela é AGENDADA para a próxima abertura, nunca descartada.
/// </summary>
public interface ISendWindowCalculator
{
    DateTime NextAllowed(DateTime utcNow, WindowKind kind, bool reactive, TenantSettings s, string? timezone);

    /// <summary>
    /// Mesma decisão a partir do canal: in-app e e-mail saem sempre; cliente usa
    /// <see cref="WindowKind.Customer"/>; equipe, <see cref="WindowKind.Team"/>; grupo é livre em dia
    /// útil e respeita a janela do cliente no fim de semana.
    /// </summary>
    DateTime NextAllowedForChannel(DateTime utcNow, NotificationChannel canal, WindowKind kind, bool reactive,
        TenantSettings s, string? timezone);
}

/// <inheritdoc cref="ISendWindowCalculator"/>
public sealed class SendWindowCalculator : ISendWindowCalculator
{
    /// <summary>Uma ação do cliente só abre a janela reativa por 10 min (NOTIFICACOES §1).</summary>
    public static readonly TimeSpan ValidadeDaReatividade = TimeSpan.FromMinutes(10);

    public DateTime NextAllowed(DateTime utcNow, WindowKind kind, bool reactive, TenantSettings s, string? timezone)
    {
        if (kind == WindowKind.None) return utcNow;

        var (inicio, fim) = kind switch
        {
            WindowKind.Team => (s.TeamWindowStart, s.TeamWindowEnd),
            // Reativa: o cliente acabou de agir, então respondemos até ReactiveWindowEnd (22h).
            _ => (s.SendWindowStart, reactive ? Maior(s.SendWindowEnd, s.ReactiveWindowEnd) : s.SendWindowEnd),
        };

        return ProximaAbertura(utcNow, inicio, fim, timezone);
    }

    public DateTime NextAllowedForChannel(DateTime utcNow, NotificationChannel canal, WindowKind kind, bool reactive,
        TenantSettings s, string? timezone) => canal switch
        {
            NotificationChannel.InApp or NotificationChannel.Email => utcNow,
            NotificationChannel.WhatsAppTeam => NextAllowed(utcNow, WindowKind.Team, reactive, s, timezone),
            NotificationChannel.WhatsAppGroup => EhFimDeSemana(utcNow, timezone)
                ? NextAllowed(utcNow, WindowKind.Customer, reactive: false, s, timezone)
                : utcNow,
            // Cliente: a janela da regra manda; regra sem janela (None) continua sem janela.
            _ => NextAllowed(utcNow, kind == WindowKind.None ? WindowKind.None : WindowKind.Customer, reactive, s, timezone),
        };

    /// <summary>Dentro da janela → agora; antes → hoje na abertura; depois → amanhã na abertura (fuso do tenant).</summary>
    public static DateTime ProximaAbertura(DateTime utcNow, TimeOnly inicio, TimeOnly fim, string? timezone)
    {
        var fuso = FusoHorario.Obter(timezone);
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), fuso);
        var hora = TimeOnly.FromDateTime(local);

        // Janela invertida (ex.: 22h–06h) não existe no produto; se alguém configurar, trata como sem janela.
        if (inicio >= fim) return utcNow;

        if (hora >= inicio && hora < fim) return utcNow;

        var dia = hora < inicio ? local.Date : local.Date.AddDays(1);
        var abertura = dia.Add(inicio.ToTimeSpan());
        return FusoHorario.ParaUtc(abertura, timezone);
    }

    public static bool EhFimDeSemana(DateTime utcNow, string? timezone)
    {
        var local = FusoHorario.ParaLocal(utcNow, timezone);
        return local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
    }

    private static TimeOnly Maior(TimeOnly a, TimeOnly b) => a > b ? a : b;
}
