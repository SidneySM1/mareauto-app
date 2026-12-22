namespace MareAuto.Domain.Enums;

/// <summary>
/// De onde a conta a pagar veio. A tela mostra isso porque uma conta que a pessoa NÃO digitou
/// precisa se explicar — ninguém deve descobrir uma dívida em nome da oficina sem saber quem a
/// criou.
/// </summary>
public enum PayableOrigin
{
    /// <summary>Alguém lançou na tela.</summary>
    Manual,

    /// <summary>Nasceu de uma conta fixa (<c>PayableSchedule</c>): aluguel, contador, internet.</summary>
    Recurrence,

    /// <summary>Pedido de compra recebido por inteiro — o fornecedor passou a ter a receber.</summary>
    PurchaseOrder,

    /// <summary>Fechamento de comissão aprovado: o que a oficina deve ao mecânico no período.</summary>
    Commission,

    /// <summary>
    /// Salário ou pró-labore, a partir do valor gravado na ficha da pessoa. É uma conta fixa como
    /// qualquer outra — o sistema REPETE o valor definido, nunca calcula folha.
    /// </summary>
    Payroll,
}
