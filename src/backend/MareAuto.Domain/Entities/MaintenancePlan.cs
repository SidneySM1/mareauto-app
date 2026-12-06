using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Plano preventivo de UM veículo para UM tipo de manutenção (DOMINIO §2.10; MAN-02).
/// É a tabela que o Radar consulta (DOMINIO §5.2): dela saem "está na hora de trocar o óleo"
/// (<see cref="Status"/> <c>Overdue</c>/<c>DueSoon</c>) e "não temos registro da correia"
/// (<c>NoRecord</c>). <c>UX(TenantId, VehicleId, MaintenanceTypeId)</c>.
///
/// Os campos de "próximo" e <see cref="Status"/> são DERIVADOS (RN-30) — quem os escreve é o
/// <c>MaintenancePlanCalculator</c>, ao gravar km, entregar OS, registrar declarado ou no
/// <c>MaintenanceWorker</c> das 02:00. Ninguém mais os edita na mão.
/// </summary>
public class MaintenancePlan : TenantEntity
{
    /// <summary>Guid solto para <c>Vehicle</c> (módulo veiculos) — sem navegação entre módulos.</summary>
    public Guid VehicleId { get; set; }

    public Guid MaintenanceTypeId { get; set; }

    /// <summary>Override da oficina para ESTE veículo; nulo herda <c>MaintenanceType.DefaultIntervalKm</c> (MAN-02).</summary>
    public int? IntervalKm { get; set; }

    /// <summary>Override da oficina para ESTE veículo; nulo herda <c>MaintenanceType.DefaultIntervalMonths</c>.</summary>
    public int? IntervalMonths { get; set; }

    public DateOnly? LastDoneAt { get; set; }

    public int? LastDoneKm { get; set; }

    public LastSource LastSource { get; set; } = LastSource.Unknown;

    /// <summary>Derivado: <c>LastDoneKm + IntervalKm</c> (RN-30).</summary>
    public int? NextDueKm { get; set; }

    /// <summary>Derivado: <c>LastDoneAt + IntervalMonths</c> (RN-30).</summary>
    public DateOnly? NextDueAt { get; set; }

    public PlanStatus Status { get; set; } = PlanStatus.NoRecord;

    public DateTime StatusComputedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Adiado pela oficina: enquanto não vencer, o item não escala para <c>DueSoon</c>/<c>Overdue</c>
    /// (fica <c>Ok</c>), para o Radar não insistir. O "próximo previsto" continua visível na tela.
    /// </summary>
    public DateOnly? SnoozedUntil { get; set; }

    public string? Notes { get; set; }

    /// <summary>Navegação dentro do próprio módulo (o tipo é do manutencao).</summary>
    public MaintenanceType? Type { get; set; }

    /// <summary>Intervalo efetivo em km: override do veículo, senão o padrão do tipo.</summary>
    public int? IntervaloKmEfetivo(MaintenanceType? tipo) => IntervalKm ?? tipo?.DefaultIntervalKm;

    /// <summary>Intervalo efetivo em meses: override do veículo, senão o padrão do tipo.</summary>
    public int? IntervaloMesesEfetivo(MaintenanceType? tipo) => IntervalMonths ?? tipo?.DefaultIntervalMonths;

    /// <summary>Tem alguma execução conhecida (por km ou por data)?</summary>
    public bool TemRegistro => LastDoneAt is not null || LastDoneKm is not null;
}
