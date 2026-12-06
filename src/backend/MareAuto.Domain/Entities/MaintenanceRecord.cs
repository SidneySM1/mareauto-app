using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Registro de que a manutenção FOI FEITA (DOMINIO §2.10; MAN-03). Três origens úteis:
/// a OS entregue (RN-29, <c>Source=ServiceOrder</c> com <c>Mileage=MileageOut</c>), o cliente
/// declarando que fez em outra oficina (<c>Declared</c>, data/km aproximados) e a importação.
/// O histórico da ficha do veículo é a linha do tempo destes registros por km.
/// </summary>
public class MaintenanceRecord : TenantEntity
{
    /// <summary>Guid solto para <c>Vehicle</c> (módulo veiculos).</summary>
    public Guid VehicleId { get; set; }

    public Guid MaintenanceTypeId { get; set; }

    public DateOnly PerformedAt { get; set; }

    /// <summary>Km na execução; nulo quando o cliente não lembra (o plano então vence só por data).</summary>
    public int? Mileage { get; set; }

    /// <summary>OS de origem (módulo os) — Guid solto, sem FK entre módulos.</summary>
    public Guid? ServiceOrderId { get; set; }

    /// <summary>Item do orçamento que gerou o registro (módulo orcamento) — Guid solto.</summary>
    public Guid? QuoteItemId { get; set; }

    public RecordSource Source { get; set; } = RecordSource.Declared;

    public string? Description { get; set; }

    /// <summary>Quem fez, quando foi fora ("Oficina do Zé") — só para <c>Declared</c>/<c>Imported</c>.</summary>
    public string? PerformedBy { get; set; }

    public string? Notes { get; set; }

    /// <summary>Usuário que digitou o registro (nulo para worker/importação).</summary>
    public Guid? RecordedById { get; set; }

    public MaintenanceType? Type { get; set; }
}
