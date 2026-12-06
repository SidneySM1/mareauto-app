using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo agenda (DOMINIO §7), espelhados em <c>src/lib/labels/agenda.ts</c>.
/// Partial de <c>Rotulos</c> — o arquivo base é da fundação.
/// </summary>
public static partial class Rotulos
{
    public static string StatusDoAgendamento(AppointmentStatus status) => status switch
    {
        AppointmentStatus.Scheduled => "Marcado",
        AppointmentStatus.Confirmed => "Confirmado",
        AppointmentStatus.Arrived => "Chegou",
        AppointmentStatus.NoShow => "Não compareceu",
        AppointmentStatus.Cancelled => "Cancelado",
        _ => status.ToString(),
    };

    public static string OrigemDoAgendamento(AppointmentSource origem) => origem switch
    {
        AppointmentSource.Phone => "Telefone",
        AppointmentSource.WhatsApp => "WhatsApp",
        AppointmentSource.WalkIn => "Balcão",
        AppointmentSource.Radar => "Radar",
        AppointmentSource.Portal => "Portal do cliente",
        _ => origem.ToString(),
    };

    public static string TipoDeBaia(BayType tipo) => tipo switch
    {
        BayType.Lift => "Rampa",
        BayType.Pit => "Vala",
        BayType.Alignment => "Alinhamento",
        BayType.Floor => "Chão",
        BayType.Outdoor => "Pátio",
        BayType.Bodyshop => "Funilaria",
        _ => tipo.ToString(),
    };

    /// <summary>0 = domingo … 6 = sábado (como <c>WorkingHours.DayOfWeek</c>).</summary>
    public static string DiaDaSemana(int dia) => dia switch
    {
        0 => "Domingo",
        1 => "Segunda",
        2 => "Terça",
        3 => "Quarta",
        4 => "Quinta",
        5 => "Sexta",
        6 => "Sábado",
        _ => $"Dia {dia}",
    };

    /// <summary>Motivos de cancelamento/no-show de T08 (DOMINIO §3).</summary>
    public static string MotivoDeCancelamentoDoAgendamento(string? motivo) => (motivo ?? string.Empty) switch
    {
        "no_show" => "Não compareceu",
        "cliente_desistiu" => "Cliente desistiu",
        "outro" => "Outro",
        var m when m.Length == 0 => "Sem motivo",
        var m => m,
    };
}
