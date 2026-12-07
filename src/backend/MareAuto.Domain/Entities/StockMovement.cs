using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Movimento de estoque (DOMINIO §2.16; EST-01) — <b>IMUTÁVEL</b>. É o livro-caixa das peças: nasce,
/// nunca é editado nem apagado. Errou? Entra um <see cref="StockMovementType.Adjustment"/> ou um
/// <see cref="StockMovementType.Return"/> que conserta, e o histórico continua contando a verdade.
///
/// Por que guardar <see cref="BalanceAfter"/> e <see cref="ReservedAfter"/> em vez de recalcular:
/// a conferência de inventário precisa saber qual era o saldo NAQUELE instante. Recalcular pela soma
/// dos movimentos dá o mesmo número só enquanto ninguém mexe no saldo por fora — e o dia em que der
/// diferença, é esta coluna que mostra onde a conta descolou.
///
/// <see cref="Quantity"/> já vem COM SINAL (DOMINIO §2.16: "sinal pelo tipo"): entrada e devolução
/// positivas, baixa negativa, ajuste com o sinal do delta da contagem, reserva positiva e liberação
/// negativa (estas duas sobre o reservado, não sobre o físico).
/// </summary>
public class StockMovement : TenantEntity
{
    /// <summary>Peça do catálogo (<c>parts.id</c>). O estoque não movimenta texto livre.</summary>
    public Guid PartId { get; set; }

    public StockMovementType Type { get; set; }

    /// <summary>Quantidade COM SINAL (ver resumo da classe). Nunca zero.</summary>
    public decimal Quantity { get; set; }

    /// <summary>
    /// Custo unitário do movimento. Obrigatório na prática só na entrada de compra — é o número que
    /// alimenta o custo médio ponderado. Na baixa guarda o custo médio vigente, para o histórico
    /// dizer quanto a peça valia quando saiu.
    /// </summary>
    public decimal? UnitCost { get; set; }

    /// <summary>Saldo FÍSICO da peça depois deste movimento.</summary>
    public decimal BalanceAfter { get; set; }

    /// <summary>Quantidade RESERVADA da peça depois deste movimento.</summary>
    public decimal ReservedAfter { get; set; }

    /// <summary>OS que motivou o movimento (<c>service_orders.id</c>); Guid solto (PLANO §3).</summary>
    public Guid? ServiceOrderId { get; set; }

    /// <summary>Item do orçamento (<c>quote_items.id</c>) que consumiu a peça.</summary>
    public Guid? QuoteItemId { get; set; }

    /// <summary>Pedido de compra que originou a entrada (<c>purchase_orders.id</c>).</summary>
    public Guid? PurchaseOrderId { get; set; }

    /// <summary>Pedido de peça do pátio (<c>part_requests.id</c>) que gerou a reserva/baixa.</summary>
    public Guid? PartRequestId { get; set; }

    /// <summary>Por que o movimento existe, em português: "Contagem de inventário", "Perda".</summary>
    public string? Reason { get; set; }

    /// <summary>Quem lançou (<c>app_users.id</c>); nulo quando foi o worker.</summary>
    public Guid? ActorId { get; set; }

    /// <summary>Quantidade sem sinal, para exibir ("3 un." em vez de "-3 un.").</summary>
    public decimal QuantidadeAbsoluta => Math.Abs(Quantity);

    /// <summary>Movimentos que mexem no saldo FÍSICO (os outros dois mexem no reservado).</summary>
    public bool AfetaSaldoFisico => Type is StockMovementType.In or StockMovementType.Out
        or StockMovementType.Adjustment or StockMovementType.Return;

    /// <summary>Movimentos que mexem na RESERVA.</summary>
    public bool AfetaReserva => Type is StockMovementType.Reservation or StockMovementType.ReservationRelease;

    /// <summary>Valor financeiro do movimento (quantidade × custo), para o extrato.</summary>
    public decimal? Valor => UnitCost is { } custo ? Math.Round(QuantidadeAbsoluta * custo, 2, MidpointRounding.AwayFromZero) : null;
}
