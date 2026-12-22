using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// A BAIXA de uma conta a pagar: o dinheiro que saiu.
///
/// <para>
/// <b>Por que não é um <see cref="Payment"/>.</b> Pesou a favor do reúso que <c>Payment</c> já tem
/// forma, referência, comprovante e estorno-como-outra-linha. Perdeu por três razões concretas:
/// </para>
/// <list type="number">
/// <item><c>Payment.ServiceOrderId</c> é <c>Guid</c> não-anulável e o módulo inteiro gira nele
/// (saldo, resumo, recálculo, recibo). Conta a pagar não tem OS; gravar <c>Guid.Empty</c> tornaria
/// "a OS 00000000-…" um caminho real.</item>
/// <item>Acrescentar um tipo em <c>PaymentKind</c> mudaria em SILÊNCIO todo filtro
/// <c>Kind != Refund</c> espalhado pelo módulo — e esquecer um só faz "entrou R$ 2.000 hoje"
/// incluir o aluguel.</item>
/// <item><c>PaymentService.RegistrarAsync</c> publica <c>payment.received</c>, cujo texto é
/// "Pagamento confirmado! ✅ Recebemos…". Pagar o contador dispararia um recibo.</item>
/// </list>
///
/// <para>
/// A resposta contábil clássica — uma tabela só com <c>Direction (In|Out)</c> — daria fluxo de
/// caixa de graça, e fica registrada aqui como o movimento certo SE um dia existir caixa de
/// verdade. Não é para a primeira entrega: é refatorar um módulo vivo e coberto de testes, e o
/// fluxo de caixa sai de um <c>UNION</c> no relatório.
/// </para>
/// </summary>
public class PayablePayment : TenantEntity
{
    public Guid PayableId { get; set; }
    public Payable? Payable { get; set; }

    /// <summary>Principal abatido. É só isto que entra em <c>Payable.PaidAmount</c>.</summary>
    public decimal Amount { get; set; }

    /// <summary>Juros e multa pagos. NÃO aumentam o principal — senão o saldo nunca fecharia.</summary>
    public decimal? LateFee { get; set; }

    /// <summary>Desconto obtido (antecipação, negociação).</summary>
    public decimal? Discount { get; set; }

    /// <summary>
    /// O que de fato saiu do caixa: principal + juros − desconto. Derivado por
    /// <see cref="RecalcularDesembolso"/>, único lugar que faz a conta — como
    /// <c>Payment.RecalcularLiquido</c> é o único que faz a dele.
    /// </summary>
    public decimal CashOut { get; set; }

    public PaymentMethod Method { get; set; } = PaymentMethod.Pix;

    /// <summary>
    /// O DIA que o extrato bancário mostra. <c>DateOnly</c> e não instante: quem concilia compara
    /// com o extrato, e <c>CreatedAt</c> já guarda quando isto foi digitado no sistema.
    /// </summary>
    public DateOnly PaidOn { get; set; }

    /// <summary>Autenticação bancária, NSU, número do cheque.</summary>
    public string? Reference { get; set; }

    /// <summary>Quem registrou. Guid solto (outro módulo).</summary>
    public Guid? PaidById { get; set; }

    /// <summary>Comprovante: chave de <c>POST /api/arquivos</c>, convenção de <c>Payment.ReceiptFileKey</c>.</summary>
    public string? ReceiptFileKey { get; set; }

    /// <summary>Reaproveita o enum do recebimento: as situações da LINHA são as mesmas.</summary>
    public PaymentRecordStatus Status { get; set; } = PaymentRecordStatus.Paid;

    /// <summary>Quando esta linha é o estorno de outra. Estorno é linha nova, nunca exclusão.</summary>
    public Guid? ReversalOfId { get; set; }

    public string? Notes { get; set; }

    /// <summary>Soma o desembolso. Chamar sempre depois de mexer em valor, juros ou desconto.</summary>
    public decimal RecalcularDesembolso()
    {
        CashOut = Math.Round(Amount + (LateFee ?? 0m) - (Discount ?? 0m), 2, MidpointRounding.AwayFromZero);
        return CashOut;
    }
}
