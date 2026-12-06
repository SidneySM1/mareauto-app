using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Horário de funcionamento de um dia da semana (DOMINIO §2.9; AGE-03). Uma linha por dia, por
/// filial: a agenda sombreia o que está fora e o <c>AvailabilityService</c> avisa quando o
/// horário escolhido cai fora da abertura ou dentro do almoço.
///
/// Horas são <c>TimeOnly</c> no FUSO DA OFICINA (não têm UTC): "abre às 08:00" é 08:00 para quem
/// está no balcão, independentemente do servidor.
/// </summary>
public class WorkingHours : TenantEntity
{
    public Guid? BranchId { get; set; }

    /// <summary>0 = domingo … 6 = sábado (igual a <see cref="System.DayOfWeek"/>).</summary>
    public int DayOfWeek { get; set; }

    /// <summary>Nulo quando <see cref="IsClosed"/>.</summary>
    public TimeOnly? OpensAt { get; set; }

    public TimeOnly? ClosesAt { get; set; }

    /// <summary>Início do almoço; nulo = sem intervalo.</summary>
    public TimeOnly? BreakStart { get; set; }

    public TimeOnly? BreakEnd { get; set; }

    /// <summary>Fechado no dia (domingo, por padrão).</summary>
    public bool IsClosed { get; set; }

    /// <summary>Minutos abertos no dia, já descontado o almoço — 0 quando fechado.</summary>
    public int MinutosAbertos()
    {
        if (IsClosed || OpensAt is null || ClosesAt is null) return 0;
        var total = (int)(ClosesAt.Value - OpensAt.Value).TotalMinutes;
        if (total <= 0) return 0;
        if (BreakStart is { } ini && BreakEnd is { } fim && fim > ini)
            total -= (int)(fim - ini).TotalMinutes;
        return Math.Max(0, total);
    }
}
