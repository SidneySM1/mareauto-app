namespace MareAuto.Domain.Enums;

/// <summary>
/// Situação do agendamento (DOMINIO §7; AGE-02). NÃO existe <c>Completed</c>: terminado o serviço,
/// quem conta a história é a OS (decisão 16 do PLANO) — o agendamento para em <see cref="Arrived"/>.
/// </summary>
public enum AppointmentStatus
{
    /// <summary>Marcado, sem confirmação do cliente.</summary>
    Scheduled,

    /// <summary>Cliente confirmou (manual, link ou resposta CONFIRMAR).</summary>
    Confirmed,

    /// <summary>Cliente chegou — a partir daqui é a OS que manda.</summary>
    Arrived,

    /// <summary>Não compareceu.</summary>
    NoShow,

    /// <summary>Cancelado pela oficina ou pelo cliente.</summary>
    Cancelled,
}
