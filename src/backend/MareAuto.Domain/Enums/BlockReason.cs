namespace MareAuto.Domain.Enums;

/// <summary>
/// Por que o item aprovado está <see cref="ExecutionStatus.Blocked"/> (DOMINIO §7). É o motivo que
/// aparece no card do pátio quando a OS vai a <c>WaitingParts</c> (T20/T22).
/// </summary>
public enum BlockReason
{
    /// <summary>Esperando peça (pedido de peça em aberto).</summary>
    Part,

    /// <summary>Esperando o terceiro devolver (ORC-06).</summary>
    ThirdParty,

    /// <summary>Esperando o cliente decidir o item (round pendente).</summary>
    Approval,
}
