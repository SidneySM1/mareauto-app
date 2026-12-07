namespace MareAuto.Domain.Enums;

/// <summary>
/// Ciclo do pedido de peça (DOMINIO §7; EXE-04): <c>Requested</c> → <c>Picked</c> (separada) →
/// <c>Delivered</c> (na mão do mecânico). O último <c>Blocking</c> entregue dispara T25 (RN-23).
/// </summary>
public enum PartRequestStatus
{
    Requested,
    Picked,
    Delivered,
    Cancelled,
}
