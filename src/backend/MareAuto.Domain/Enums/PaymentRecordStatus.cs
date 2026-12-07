namespace MareAuto.Domain.Enums;

/// <summary>
/// Situação da LINHA de pagamento (DOMINIO §7). Separada de <see cref="PaymentStatus"/>, que é a
/// situação derivada da OS: um pagamento estornado continua existindo na lista (e no recibo) com
/// <see cref="Refunded"/>, e é o que faz a conciliação manual fechar.
/// </summary>
public enum PaymentRecordStatus
{
    /// <summary>Recebido e válido: soma em <c>ServiceOrder.PaidTotal</c>.</summary>
    Paid,

    /// <summary>Devolvido ao cliente: sai do total pago e deixa o <c>Payment</c> de <c>Refund</c> no lugar.</summary>
    Refunded,

    /// <summary>Lançamento errado, anulado antes de qualquer baixa. Não soma e não gera recibo.</summary>
    Cancelled,
}
