namespace MareAuto.Domain.Enums;

/// <summary>
/// Situação de uma cobrança PIX criada num provedor (DOMINIO §2.17b; FIN-09).
///
/// Não confundir com <see cref="PaymentRecordStatus"/>: aquele é do RECEBIMENTO já registrado, este é
/// da COBRANÇA emitida. Uma cobrança <see cref="Paid"/> gera um <c>Payment</c>; o inverso não vale,
/// porque pagamento no balcão (dinheiro, cartão, externo) nunca passa por cobrança.
/// </summary>
public enum PaymentChargeStatus
{
    /// <summary>Emitida e esperando o cliente pagar.</summary>
    Pending,

    /// <summary>Provedor confirmou o crédito; já existe o <c>Payment</c> correspondente.</summary>
    Paid,

    /// <summary>Passou da validade sem pagamento. O QR não serve mais; emite-se outra.</summary>
    Expired,

    /// <summary>Cancelada na oficina (cliente desistiu do PIX e pagou de outra forma).</summary>
    Cancelled,

    /// <summary>O provedor recusou ou estornou. O motivo fica em <c>ProviderStatus</c>.</summary>
    Failed,
}
