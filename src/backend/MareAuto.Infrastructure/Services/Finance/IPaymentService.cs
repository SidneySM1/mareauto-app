using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// Recebimentos da OS (FIN-01) e a derivação de <c>ServiceOrder.PaymentStatus</c> (RN-26) —
/// a porta do módulo <c>financeiro</c> para quem precisa saber se a OS está paga.
/// </summary>
public interface IPaymentService
{
    /// <summary>
    /// Registra um pagamento (balcão, sinal ou quitação de parcela), recalcula
    /// <c>PaidTotal</c>/<c>PaymentStatus</c> da OS e publica <c>payment.received</c>. Commita.
    /// </summary>
    Task<(Payment? Pagamento, FinanceErro? Erro)> RegistrarAsync(PedidoDePagamento pedido, CancellationToken ct);

    /// <summary>
    /// Estorna um pagamento: marca o original <c>Refunded</c> e grava uma linha <c>Refund</c> com o
    /// motivo (nada é apagado — o recibo e a conciliação precisam das duas). Commita.
    /// </summary>
    Task<(Payment? Estorno, FinanceErro? Erro)> EstornarAsync(Guid tenantId, Guid pagamentoId, string motivo,
        Guid? atorId, string? atorNome, CancellationToken ct);

    /// <summary>
    /// Recalcula <c>PaidTotal</c> e <c>PaymentStatus</c> da OS a partir dos pagamentos válidos e das
    /// parcelas em aberto. NÃO commita: serve para compor a transação de quem chamou.
    /// </summary>
    Task<PaymentStatus> RecalcularAsync(Guid tenantId, Guid osId, CancellationToken ct);

    /// <summary>
    /// Total, pago, saldo, pagamentos e parcelas de uma OS — o corpo de
    /// <c>GET /api/financeiro/os/{osId}</c> antes do PIX. <c>null</c> quando a OS não existe.
    /// </summary>
    Task<SaldoDaOs?> SaldoAsync(Guid tenantId, Guid osId, CancellationToken ct);

    /// <summary>Resumo do dia (API §18): recebido por forma, a receber, vencidos e OS prontas sem pagamento.</summary>
    Task<ResumoDoDia> ResumoAsync(Guid tenantId, DateOnly dia, CancellationToken ct);
}

/// <summary>Pedido de registro de pagamento (<c>POST /api/financeiro/os/{osId}/pagamentos</c>).</summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="OsId">OS que está sendo paga.</param>
/// <param name="Kind">`Advance` (sinal) ou `Settlement` (saldo/parcela). `Refund` só por estorno.</param>
/// <param name="Method">Forma de pagamento.</param>
/// <param name="Valor">Valor bruto recebido.</param>
/// <param name="Parcelas">Parcelas do cartão (1–12).</param>
/// <param name="TaxaPercent">Taxa da máquina em %, para o líquido do resumo do dia.</param>
/// <param name="Referencia">txid/NSU/número do cheque.</param>
/// <param name="Troco">Troco devolvido (dinheiro).</param>
/// <param name="Observacao">Observação do balcão.</param>
/// <param name="ReceivableId">Parcela que este pagamento quita, quando vem de <c>/receber/{id}/quitar</c>.</param>
/// <param name="AtorId">Quem recebeu.</param>
/// <param name="AtorNome">Nome de quem recebeu (ActivityLog e sino).</param>
/// <param name="PagoEm">Data/hora do recebimento; nulo = agora.</param>
/// <param name="PaymentChargeId">Cobrança PIX que este recebimento quita (baixa automática).</param>
/// <param name="ComprovanteChave">Chave do comprovante anexado (<c>IFileStorage</c>); opcional.</param>
public sealed record PedidoDePagamento(
    Guid TenantId,
    Guid OsId,
    PaymentKind Kind,
    PaymentMethod Method,
    decimal Valor,
    int Parcelas = 1,
    decimal? TaxaPercent = null,
    string? Referencia = null,
    decimal? Troco = null,
    string? Observacao = null,
    Guid? ReceivableId = null,
    Guid? AtorId = null,
    string? AtorNome = null,
    DateTime? PagoEm = null,
    Guid? PaymentChargeId = null,
    string? ComprovanteChave = null);

/// <summary>Situação financeira de uma OS (sem o PIX, que o endpoint acrescenta).</summary>
/// <param name="Os">A OS, para o endpoint ler número, status e cliente sem recarregar.</param>
/// <param name="Pago">Soma dos pagamentos válidos.</param>
/// <param name="Saldo">`Total − Pago`, nunca negativo.</param>
/// <param name="Situacao">`PaymentStatus` derivado agora (pode divergir do gravado por um instante).</param>
/// <param name="Pagamentos">Do mais novo para o mais antigo, inclusive estornados.</param>
/// <param name="Parcelas">Parcelas do "pagar depois", na ordem de vencimento.</param>
/// <param name="SinalPercent">`DepositPercentForParts` do tenant (0 = não exige sinal).</param>
/// <param name="SinalValor">Valor do sinal sobre o total; 0 quando não se aplica ou já foi pago.</param>
public sealed record SaldoDaOs(
    ServiceOrder Os,
    decimal Pago,
    decimal Saldo,
    PaymentStatus Situacao,
    IReadOnlyList<Payment> Pagamentos,
    IReadOnlyList<Receivable> Parcelas,
    decimal SinalPercent,
    decimal SinalValor);

/// <summary>Uma forma de pagamento no resumo do dia.</summary>
public sealed record RecebidoPorForma(PaymentMethod Metodo, decimal Bruto, decimal Liquido, int Quantidade);

/// <summary>OS pronta e não paga — a lista "cobrar antes de entregar" do resumo.</summary>
public sealed record OsProntaSemPagamento(Guid OsId, int Numero, string Cliente, decimal Total, decimal Saldo, DateTime? ProntaEm);

/// <summary>Resumo do dia (API §18; TELAS §3.20).</summary>
/// <param name="Dia">Dia consultado, no fuso do tenant.</param>
/// <param name="RecebidoBruto">Soma recebida no dia.</param>
/// <param name="RecebidoLiquido">Descontadas as taxas de cartão.</param>
/// <param name="Estornado">Soma dos estornos do dia (sai do bruto).</param>
/// <param name="PorForma">Quebra por forma de pagamento.</param>
/// <param name="AReceber">Soma das parcelas em aberto (vencidas ou não).</param>
/// <param name="Vencido">Soma das parcelas vencidas.</param>
/// <param name="ParcelasVencidas">Quantas parcelas estão vencidas.</param>
/// <param name="ProntasSemPagamento">OS em <c>Ready</c> com saldo.</param>
/// <param name="ComissoesPendentes">Comissões <c>Pending</c> do mês do <paramref name="Dia"/>.</param>
public sealed record ResumoDoDia(
    DateOnly Dia,
    decimal RecebidoBruto,
    decimal RecebidoLiquido,
    decimal Estornado,
    IReadOnlyList<RecebidoPorForma> PorForma,
    decimal AReceber,
    decimal Vencido,
    int ParcelasVencidas,
    IReadOnlyList<OsProntaSemPagamento> ProntasSemPagamento,
    decimal ComissoesPendentes);
