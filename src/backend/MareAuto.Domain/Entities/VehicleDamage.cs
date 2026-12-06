using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Avaria marcada no mapa do veículo no check-in (DOMINIO §2.6; OS-04). <see cref="PreExisting"/>
/// nasce <c>true</c>: o normal é documentar o que JÁ ESTAVA no carro — é a proteção da oficina.
/// </summary>
public class VehicleDamage : TenantEntity
{
    public Guid InspectionId { get; set; }

    /// <summary>Código de uma das 18 zonas de <see cref="Zonas"/>.</summary>
    public string Zone { get; set; } = string.Empty;

    public DamageType DamageType { get; set; } = DamageType.Scratch;
    public DamageSeverity Severity { get; set; } = DamageSeverity.Light;

    public string? Description { get; set; }

    /// <summary>Avaria que já existia na entrada (padrão) ou que surgiu na oficina (<c>false</c>).</summary>
    public bool PreExisting { get; set; } = true;

    /// <summary>Foto da avaria (<see cref="Attachment"/> com <c>Slot=Damage</c>).</summary>
    public Guid? AttachmentId { get; set; }

    public CheckInInspection? Inspection { get; set; }

    /// <summary>As 18 zonas do mapa (DOMINIO §2.6) — a mesma lista do <c>damage-map</c> do front.</summary>
    public static readonly IReadOnlyList<string> Zonas =
    [
        "front_bumper", "hood", "windshield", "roof",
        "door_fl", "door_fr", "door_rl", "door_rr",
        "fender_fl", "fender_fr", "quarter_rl", "quarter_rr",
        "trunk", "rear_bumper", "glass_left", "glass_right",
        "mirrors", "wheels",
    ];

    public static bool ZonaValida(string? zona) =>
        zona is not null && Zonas.Contains(zona, StringComparer.Ordinal);
}
