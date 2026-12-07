using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Um recebimento da OS (DOMINIO §2.17; FIN-01). Vários por OS: sinal antes da execução, parcial no
/// balcão, saldo na entrega — e o estorno, que é outra linha (<see cref="PaymentKind.Refund"/>) e não
/// a exclusão da primeira. É assim porque o recibo e a conciliação manual precisam do histórico
/// inteiro: "entrou 300 no PIX e voltaram 300" não é a mesma coisa que "nunca entrou nada".
///
/// Os vínculos para fora do módulo são Guid solto, sem navegação (<see cref="ServiceOrderId"/>,
/// <see cref="CustomerId"/>, <see cref="ReceivedById"/>): é o que deixa cada módulo compilar isolado
/// (PLANO §3). As FKs entram na migration única do integrador.
///
/// Quem mantém <c>ServiceOrder.PaidTotal</c> e <c>ServiceOrder.PaymentStatus</c> é o
/// <c>PaymentService</c>, pela porta <c>IServiceOrderService.AtualizarPagamentoAsync</c> — este
/// módulo nunca escreve no agregado da OS.
/// </summary>
public class Payment : TenantEntity
{
    public Guid ServiceOrderId { get; set; }

    /// <summary>Cliente que pagou (denormalizado para o painel não precisar da OS a cada linha).</summary>
    public Guid CustomerId { get; set; }

    /// <summary>Parcela que este pagamento quitou (<c>POST /receber/{id}/quitar</c>); nulo no balcão.</summary>
    public Guid? ReceivableId { get; set; }

    /// <summary>Pagamento original, quando esta linha é o estorno dele (<see cref="PaymentKind.Refund"/>).</summary>
    public Guid? RefundOfPaymentId { get; set; }

    public PaymentKind Kind { get; set; } = PaymentKind.Settlement;
    public PaymentMethod Method { get; set; } = PaymentMethod.Pix;

    /// <summary>Valor bruto recebido (sempre positivo, inclusive no estorno).</summary>
    public decimal Amount { get; set; }

    /// <summary>Parcelas do cartão (1–12); 1 em qualquer outra forma.</summary>
    public int Installments { get; set; } = 1;

    /// <summary>Taxa da máquina em % sobre o bruto; nulo = sem taxa.</summary>
    public decimal? FeePercent { get; set; }

    /// <summary>Taxa em reais, derivada de <see cref="FeePercent"/> (gravada para o relatório não recalcular).</summary>
    public decimal? FeeAmount { get; set; }

    /// <summary>
    /// O que de fato entra na conta da oficina (<c>Amount − FeeAmount</c>). O cliente quitou o bruto:
    /// o líquido NÃO abate menos do saldo da OS, só aparece no resumo do dia.
    /// </summary>
    public decimal NetAmount { get; set; }

    /// <summary>Troco devolvido em dinheiro (<see cref="PaymentMethod.Cash"/>); não altera o valor pago.</summary>
    public decimal? ChangeGiven { get; set; }

    public DateTime PaidAt { get; set; } = DateTime.UtcNow;

    /// <summary>txid do PIX, NSU do cartão, número do cheque — a chave da conciliação manual.</summary>
    public string? Reference { get; set; }

    public PaymentRecordStatus Status { get; set; } = PaymentRecordStatus.Paid;

    /// <summary>Quem registrou (<c>app_users.id</c>); nulo quando a baixa veio de um job.</summary>
    public Guid? ReceivedById { get; set; }

    /// <summary>Observação do balcão e, no estorno, o motivo obrigatório.</summary>
    public string? Notes { get; set; }

    /// <summary>
    /// Cobrança PIX que gerou este recebimento (<c>payment_charges.id</c>); nulo no balcão.
    /// </summary>
    public Guid? PaymentChargeId { get; set; }

    /// <summary>
    /// Comprovante anexado pela recepção (chave em <c>IFileStorage</c>), OPCIONAL — é o "pagamento
    /// externo" do pedido do dono: o dinheiro entrou por fora do sistema (PIX na mão, maquininha,
    /// depósito) e fica registrado, com ou sem o papel.
    /// </summary>
    public string? ReceiptFileKey { get; set; }

    /// <summary>Linha que soma no total pago da OS: recebida e não estornada nem anulada.</summary>
    public bool ContaNoPago => Status == PaymentRecordStatus.Paid && Kind != PaymentKind.Refund;

    /// <summary>
    /// Recalcula taxa e líquido a partir de <see cref="Amount"/> e <see cref="FeePercent"/>. Único
    /// lugar que faz essa conta — serviço, seed e teste chamam daqui para não haver dois
    /// arredondamentos (a mesma decisão de <c>QuoteItem.RecalcularTotal</c>).
    /// </summary>
    public decimal RecalcularLiquido()
    {
        Amount = Math.Round(Math.Abs(Amount), 2, MidpointRounding.AwayFromZero);

        FeeAmount = FeePercent is > 0m
            ? Math.Round(Amount * FeePercent.Value / 100m, 2, MidpointRounding.AwayFromZero)
            : null;

        NetAmount = Math.Round(Amount - (FeeAmount ?? 0m), 2, MidpointRounding.AwayFromZero);
        return NetAmount;
    }
}
