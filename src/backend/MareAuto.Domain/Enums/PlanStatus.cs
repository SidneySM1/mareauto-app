namespace MareAuto.Domain.Enums;

/// <summary>
/// Situação de um item do plano preventivo do veículo (DOMINIO §7; regra em RN-30). É o que o
/// Radar lê para montar os sinais de plano (DOMINIO §5.2) — <c>NoRecord</c> é "não temos registro".
/// </summary>
public enum PlanStatus
{
    /// <summary>Dentro do intervalo, longe do vencimento.</summary>
    Ok,

    /// <summary>Falta ≤ <c>MaintenanceDueSoonKm</c> km ou ≤ <c>MaintenanceDueSoonDays</c> dias.</summary>
    DueSoon,

    /// <summary>Km projetado ≥ <c>NextDueKm</c> ou hoje ≥ <c>NextDueAt</c>.</summary>
    Overdue,

    /// <summary>Nunca houve registro desta manutenção para o veículo (nem OS, nem declarado).</summary>
    NoRecord,
}
