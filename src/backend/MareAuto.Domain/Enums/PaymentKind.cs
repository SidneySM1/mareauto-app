namespace MareAuto.Domain.Enums;

/// <summary>
/// Natureza do pagamento (DOMINIO §7; FIN-01). Não confundir com <see cref="PaymentMethod"/>
/// (a FORMA) nem com <see cref="PaymentStatus"/> (a situação derivada da OS).
/// </summary>
public enum PaymentKind
{
    /// <summary>
    /// Sinal cobrado antes da execução (ORC-07): a oficina compra peça com dinheiro do cliente.
    /// O percentual sai de <c>TenantSettings.DepositPercentForParts</c> e o link público do
    /// orçamento já mostra o valor com PIX; a BAIXA do sinal é um <c>Payment</c> deste tipo.
    /// </summary>
    Advance,

    /// <summary>Pagamento do saldo — na entrega ou na quitação de uma parcela.</summary>
    Settlement,

    /// <summary>Devolução ao cliente (cancelamento com sinal pago — T21 — ou estorno com motivo).</summary>
    Refund,
}
