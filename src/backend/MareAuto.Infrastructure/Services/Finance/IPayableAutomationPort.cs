using MareAuto.Domain.Entities;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// AS CONTAS QUE NASCEM SOZINHAS (FIN-05).
///
/// <para>
/// Porta para os outros módulos chamarem sem conhecer o financeiro. É resolvida de forma OPCIONAL
/// (<c>IServiceProvider.GetService</c>, nunca injeção obrigatória): sem <c>AddFinanceiro()</c> ela
/// não existe, e o recebimento de peça tem de funcionar idêntico. Dois testes cobrem isso de
/// propósito — port nulo e flag do módulo desligada.
/// </para>
///
/// <para>
/// Nenhum método aqui commita: quem commita é a transação do módulo que chamou, e é isso que faz a
/// conta nascer no MESMO instante do fato que a originou. Se commitasse por conta própria,
/// existiria uma janela em que a peça foi recebida e a dívida não existe (ou o contrário).
/// </para>
/// </summary>
public interface IPayableAutomationPort
{
    /// <summary>
    /// Pedido de compra recebido POR INTEIRO vira conta a pagar do fornecedor.
    ///
    /// <para>
    /// Só no recebimento total, e isso é decisão: no parcial o <c>Total</c> ainda vai mudar, e duas
    /// entregas gerariam duas contas do mesmo pedido.
    /// </para>
    ///
    /// <para>
    /// Idempotente por <c>SourceKey = purchase_order|{id}</c> com índice único: conferir o mesmo
    /// pedido em duas abas não cria duas dívidas.
    /// </para>
    /// </summary>
    /// <returns>A conta criada, ou <c>null</c> quando já existia ou o módulo está desligado.</returns>
    Task<Payable?> DoPedidoDeCompraAsync(PurchaseOrder compra, Guid? atorId, CancellationToken ct);

    /// <summary>
    /// Fechamento de comissão APROVADO vira uma conta por mecânico do período.
    ///
    /// <para>
    /// Em "aprovada" e não em "paga": conta que nasce paga não serve para nada — o valor do módulo
    /// é ver a despesa ANTES de o dinheiro sair.
    /// </para>
    ///
    /// <para>
    /// O fluxo é de MÃO ÚNICA: fechar como paga liquida a conta; pagar a conta na tela de contas a
    /// pagar NÃO mexe na comissão. Fechar o ciclo entre os dois serviços é onde nasceria o
    /// pagamento em dobro.
    /// </para>
    /// </summary>
    Task<IReadOnlyList<Payable>> DaComissaoAsync(Guid tenantId, string periodo,
        IReadOnlyDictionary<Guid, decimal> porMecanico, Guid? atorId, CancellationToken ct);

    /// <summary>Liquida a conta da comissão quando o período é fechado como PAGO.</summary>
    Task<int> LiquidarComissaoAsync(Guid tenantId, string periodo, IReadOnlyCollection<Guid> mecanicos,
        Guid? atorId, CancellationToken ct);
}
