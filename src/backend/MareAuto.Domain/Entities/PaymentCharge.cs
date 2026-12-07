using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Uma cobrança PIX emitida num provedor (DOMINIO §2.17b; FIN-09). Guarda o que a tela precisa
/// mostrar (copia-e-cola, QR, validade) e o que a baixa precisa conferir (id no provedor, valor).
///
/// <b>Por que isto é entidade e não um campo em <see cref="Payment"/>:</b> a cobrança existe ANTES
/// do pagamento e pode nunca virar um. Guardar o QR num <c>Payment</c> obrigaria a criar pagamento
/// "pendente", e pagamento pendente soma errado no caixa do dia no primeiro relatório que alguém
/// abrir. Aqui a conta só é creditada quando o provedor confirma.
///
/// <b>Por que o QR é gravado:</b> o provedor devolve o BR Code uma vez. Se a recepção fechar a tela
/// e abrir de novo, pedir outro QR criaria DUAS cobranças para o mesmo saldo — e o cliente poderia
/// pagar as duas. Então a cobrança viva é reaproveitada (índice único parcial na migration).
/// </summary>
public class PaymentCharge : TenantEntity
{
    public Guid ServiceOrderId { get; set; }

    /// <summary>Cliente que vai pagar (denormalizado, como em <see cref="Payment"/>).</summary>
    public Guid CustomerId { get; set; }

    /// <summary>Parcela que esta cobrança quita, quando nasceu de "pagar depois".</summary>
    public Guid? ReceivableId { get; set; }

    public PixProvider Provider { get; set; } = PixProvider.Static;

    public PaymentChargeStatus Status { get; set; } = PaymentChargeStatus.Pending;

    /// <summary>Valor cobrado.</summary>
    public decimal Amount { get; set; }

    /// <summary>Id da cobrança no provedor (<c>pay_000…</c> no Asaas, <c>pi_…</c> no Stripe).</summary>
    public string? ProviderChargeId { get; set; }

    /// <summary>Último status cru do provedor, para investigar sem abrir o painel dele.</summary>
    public string? ProviderStatus { get; set; }

    /// <summary>
    /// txid/identificador que aparece no extrato. É por ele que a conciliação manual casa o
    /// lançamento quando o webhook não chega (provedor fora do ar, URL errada).
    /// </summary>
    public string? TxId { get; set; }

    /// <summary>BR Code copia-e-cola.</summary>
    public string? CopyPaste { get; set; }

    /// <summary>QR em PNG base64, quando o provedor devolve imagem em vez de só o BR Code.</summary>
    public string? QrImageBase64 { get; set; }

    /// <summary>Validade informada pelo provedor; nulo quando ele não dá prazo.</summary>
    public DateTime? ExpiresAt { get; set; }

    public DateTime? PaidAt { get; set; }

    /// <summary>Recebimento gerado pela confirmação; nulo enquanto não pagou.</summary>
    public Guid? PaymentId { get; set; }

    /// <summary>Quem pediu a cobrança (<c>app_users.id</c>); nulo quando saiu de um job.</summary>
    public Guid? CreatedById { get; set; }

    /// <summary>Está esperando pagamento (e, portanto, pode ser reaproveitada na tela).</summary>
    public bool EstaViva(DateTime agora) =>
        Status == PaymentChargeStatus.Pending && (ExpiresAt is null || ExpiresAt > agora);
}
