using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Bloqueio de agenda (DOMINIO §2.9; AGE-03): rampa em manutenção, férias do mecânico, feriado da
/// oficina. <see cref="BayId"/> e <see cref="MechanicId"/> nulos = oficina toda.
///
/// <see cref="RecurrenceRule"/> é uma RRULE SIMPLES (<c>FREQ=WEEKLY;BYDAY=SA</c>) interpretada pelo
/// <c>RecurrenceParser</c> deste módulo — não é um motor de iCalendar completo. <see cref="StartAt"/>
/// e <see cref="EndAt"/> são UTC e definem a PRIMEIRA ocorrência; a recorrência repete o mesmo
/// horário local nos dias que a regra casar.
/// </summary>
public class ScheduleBlock : TenantEntity
{
    /// <summary>Baia bloqueada; nulo = não é bloqueio de baia.</summary>
    public Guid? BayId { get; set; }

    /// <summary>Mecânico bloqueado (<c>app_users.id</c>); nulo = não é bloqueio de pessoa.</summary>
    public Guid? MechanicId { get; set; }

    public Guid? BranchId { get; set; }

    public DateTime StartAt { get; set; }

    public DateTime EndAt { get; set; }

    /// <summary>O que aparece na hachura ("Rampa em manutenção").</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>RRULE simples; nulo = bloqueio único.</summary>
    public string? RecurrenceRule { get; set; }

    /// <summary>Bloqueia a oficina inteira (nem baia, nem mecânico).</summary>
    public bool OficinaToda => BayId is null && MechanicId is null;
}
