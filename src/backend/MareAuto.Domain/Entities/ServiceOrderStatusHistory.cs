using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Uma linha por transição de status (DOMINIO §2.6 e §3, regra geral 2): quem mudou, de onde para
/// onde e quando. Gravada SEMPRE pela máquina de estados — inclusive nas reversões auditadas
/// (T28/T29), que não apagam nada: acrescentam a volta.
/// <see cref="ActorName"/> é desnormalizado de propósito, para a timeline não depender de o usuário
/// ainda existir.
/// </summary>
public class ServiceOrderStatusHistory : TenantEntity
{
    public Guid ServiceOrderId { get; set; }

    /// <summary><c>null</c> na criação da OS (T01, T02, T03).</summary>
    public ServiceOrderStatus? FromStatus { get; set; }

    public ServiceOrderStatus ToStatus { get; set; }

    /// <summary><c>null</c> quando foi o sistema (job, worker, webhook).</summary>
    public Guid? ActorId { get; set; }

    public string ActorName { get; set; } = string.Empty;

    /// <summary>Motivo/justificativa em texto (cancelamento, reabertura, liberação sem serviço).</summary>
    public string? Note { get; set; }

    public DateTime At { get; set; } = DateTime.UtcNow;

    public ServiceOrder? ServiceOrder { get; set; }
}
