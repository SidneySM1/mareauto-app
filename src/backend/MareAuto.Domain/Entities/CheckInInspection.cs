using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Recepção do veículo (DOMINIO §2.6; OS-03/OS-04). Nasce PARCIAL na Nova entrada (km, combustível,
/// fotos) e é completada em <c>/os/:id/checkin</c>; <see cref="CompletedAt"/> preenchido = check-in
/// completo (e <c>ServiceOrder.CheckInIncomplete=false</c>).
///
/// O checklist de entrada vive em <c>ChecklistResult</c> (módulo <c>execucao</c>), as avarias em
/// <see cref="VehicleDamage"/> e as fotos em <see cref="Attachment"/> com <c>Stage=CheckIn</c>.
/// </summary>
public class CheckInInspection : TenantEntity
{
    /// <summary>Uma inspeção por OS (<c>UX(TenantId, ServiceOrderId)</c>).</summary>
    public Guid ServiceOrderId { get; set; }

    public int Mileage { get; set; }

    /// <summary>Nível do tanque em oitavos: 0 (vazio) a 8 (cheio).</summary>
    public short FuelLevel { get; set; }

    public string? GeneralNotes { get; set; }

    public Guid? PerformedById { get; set; }

    public DateTime PerformedAt { get; set; } = DateTime.UtcNow;

    /// <summary>O cliente estava presente na recepção do veículo (muda o termo e a assinatura).</summary>
    public bool CustomerPresent { get; set; } = true;

    /// <summary><c>null</c> enquanto o check-in não foi concluído.</summary>
    public DateTime? CompletedAt { get; set; }

    public ServiceOrder? ServiceOrder { get; set; }
    public ICollection<VehicleDamage> Damages { get; set; } = new List<VehicleDamage>();
}
