using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Leitura de quilometragem (DOMINIO §2.4; VEI-06). Km menor que o último registro NÃO bloqueia:
/// avisa e, confirmado, grava <see cref="IsCorrection"/> com motivo (RN-06, decisão PLANO §6.33).
/// Correções são auditadas e ficam FORA do cálculo da média diária e das projeções do Radar.
/// </summary>
public class VehicleMileageLog : TenantEntity
{
    public Guid VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }

    public int Mileage { get; set; }

    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;

    public MileageSource Source { get; set; } = MileageSource.Manual;

    /// <summary>OS que originou a leitura (check-in/entrega), quando houver.</summary>
    public Guid? ServiceOrderId { get; set; }

    public Guid? RecordedById { get; set; }

    /// <summary>Leitura menor que a anterior, confirmada pelo usuário: não entra na média (RN-06).</summary>
    public bool IsCorrection { get; set; }

    /// <summary>Obrigatório quando <see cref="IsCorrection"/>: odômetro trocado, erro anterior, digitação.</summary>
    public string? CorrectionReason { get; set; }
}
