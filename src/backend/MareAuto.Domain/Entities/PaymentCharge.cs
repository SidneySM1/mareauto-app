using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Uma cobrança emitida num intermediário (DOMINIO §2.17b; FIN-09). Guarda o que a tela precisa
/// mostrar (copia-e-cola, QR, link, validade) e o que a baixa precisa conferir (id no provedor, valor).
///
/// <b>PIX, cartão ou boleto</b> — o meio está em <see cref="Method"/>, e <c>null</c> ali significa
/// "o cliente escolhe na página do provedor". É a mesma entidade para os três porque o ciclo de vida
/// é idêntico (emitir → esperar → confirmar ou vencer); o que muda é o artefato que o cliente usa.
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

    public PaymentProvider Provider { get; set; } = PaymentProvider.Static;

    public PaymentChargeStatus Status { get; set; } = PaymentChargeStatus.Pending;

    /// <summary>
    /// Meio PEDIDO: <c>Pix</c>, <c>Credit</c> ou <c>Boleto</c>. <c>null</c> = "o cliente escolhe na
    /// página do provedor". Quando o pagamento é confirmado, passa a valer o meio REAL que o
    /// provedor informou — é dele que sai o <c>Payment</c>, e a taxa do resumo do dia depende disso.
    /// </summary>
    public PaymentMethod? Method { get; set; }

    /// <summary>Parcelas pedidas no cartão (1–12); 1 nos outros meios.</summary>
    public int Installments { get; set; } = 1;

    /// <summary>Valor cobrado.</summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// O que o provedor diz que vai cair na conta da oficina (bruto − tarifa dele), quando informa.
    /// Nulo não significa sem tarifa: significa que não sabemos ainda.
    /// </summary>
    public decimal? NetAmount { get; set; }

    /// <summary>Id da cobrança no provedor (<c>pay_000…</c> no Asaas, <c>pi_…</c> no Stripe).</summary>
    public string? ProviderChargeId { get; set; }

    /// <summary>Último status cru do provedor, para investigar sem abrir o painel dele.</summary>
    public string? ProviderStatus { get; set; }

    /// <summary>
    /// txid/identificador que aparece no extrato. É por ele que a conciliação manual casa o
    /// lançamento quando o webhook não chega (provedor fora do ar, URL errada).
    /// </summary>
    public string? TxId { get; set; }

    /// <summary>
    /// O que se cola no aplicativo do banco: BR Code do PIX ou linha digitável do boleto. Um campo
    /// para os dois porque o uso é idêntico (copiar e colar) e a tela já sabe o meio pelo
    /// <see cref="Method"/> — duas colunas dariam dois caminhos para o mesmo botão.
    /// </summary>
    public string? CopyPaste { get; set; }

    /// <summary>QR em PNG base64, quando o provedor devolve imagem em vez de só o BR Code.</summary>
    public string? QrImageBase64 { get; set; }

    /// <summary>
    /// Página do PROVEDOR onde o cliente paga — é o link que vai por WhatsApp e o ÚNICO lugar onde
    /// número de cartão é digitado. Nem o nosso backend nem o nosso front tocam em dado de cartão.
    /// </summary>
    public string? CheckoutUrl { get; set; }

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
