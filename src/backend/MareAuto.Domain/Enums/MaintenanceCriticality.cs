namespace MareAuto.Domain.Enums;

/// <summary>
/// Criticidade de um tipo de manutenção (DOMINIO §7). O Radar usa <see cref="Safety"/> para
/// classificar sinais como Crítica e o orçamento deriva <c>Urgency.Safety</c> daqui (RN-25).
/// </summary>
public enum MaintenanceCriticality
{
    /// <summary>Segurança: freio, correia dentada, pneu, amortecedor, palheta, GNV.</summary>
    Safety,

    /// <summary>Motor/mecânica: óleo, filtros, velas, arrefecimento, câmbio, bateria.</summary>
    Engine,

    /// <summary>Conforto: filtro de cabine, balanceamento, rodízio, ar-condicionado.</summary>
    Comfort,
}
