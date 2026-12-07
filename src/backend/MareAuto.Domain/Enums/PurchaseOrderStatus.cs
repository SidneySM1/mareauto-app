namespace MareAuto.Domain.Enums;

/// <summary>
/// Ciclo do pedido de compra (DOMINIO §7; EST-03): <c>Draft</c> (sendo montado no balcão) →
/// <c>Sent</c> (mandado ao fornecedor) → <c>PartiallyReceived</c> (chegou parte) → <c>Received</c>
/// (chegou tudo). <c>Cancelled</c> é desistência, e só vale antes de qualquer recebimento — peça
/// recebida já entrou no estoque e cancelar apagaria uma entrada que existe de verdade.
/// </summary>
public enum PurchaseOrderStatus
{
    Draft,
    Sent,
    PartiallyReceived,
    Received,
    Cancelled,
}
