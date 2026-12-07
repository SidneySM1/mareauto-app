using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Pedido de peça do mecânico (DOMINIO §2.8; EXE-04). <b>Existe sempre</b>, com ou sem o módulo
/// Estoque: é a conversa "preciso desta peça" entre o pátio e o balcão. O que muda com o Estoque
/// ligado é o que acontece DEPOIS (reserva, baixa, item de compra), e isso é do módulo <c>estoque</c>,
/// que lê e atualiza estas linhas pelo <c>IPartRequestService</c> — nunca escrevendo aqui direto.
///
/// Peça do catálogo (<see cref="PartId"/>) ou texto livre (<see cref="Description"/>): na hora do
/// serviço o mecânico muitas vezes não sabe o código, e exigir cadastro antes do pedido pararia o
/// carro. <see cref="Description"/> é obrigatória nos dois casos — é o que o estoquista lê na fila.
///
/// <see cref="PartRequestUrgency.Blocking"/> é a urgência que MEXE NA OS: leva a <c>WaitingParts</c>
/// (T20/T22) e pausa o apontamento de quem pediu; a entrega do último pedido bloqueante retoma a OS
/// (T25). Quem aplica as transições é o <c>IServiceOrderService</c> (RN-23).
/// </summary>
public class PartRequest : TenantEntity
{
    public Guid ServiceOrderId { get; set; }

    /// <summary>Item do orçamento que precisa da peça (<c>quote_items.id</c>); Guid solto (PLANO §3).</summary>
    public Guid? QuoteItemId { get; set; }

    /// <summary>Peça do catálogo, quando identificada (<c>parts.id</c>).</summary>
    public Guid? PartId { get; set; }

    /// <summary>O que o mecânico pediu, em texto — sempre preenchido (nome do catálogo ou texto livre).</summary>
    public string Description { get; set; } = string.Empty;

    public decimal Quantity { get; set; } = 1m;

    public PartRequestUrgency Urgency { get; set; } = PartRequestUrgency.Normal;

    public PartRequestStatus Status { get; set; } = PartRequestStatus.Requested;

    /// <summary>Previsão informada pelo estoque/compras (data, sem hora).</summary>
    public DateOnly? ExpectedAt { get; set; }

    /// <summary>Recado do balcão para o pátio ("chega amanhã 10h", "fornecedor sem estoque").</summary>
    public string? SupplierNote { get; set; }

    /// <summary>Quem pediu (<c>app_users.id</c>).</summary>
    public Guid RequestedById { get; set; }

    /// <summary>Quem separou/entregou/cancelou.</summary>
    public Guid? HandledById { get; set; }

    public DateTime? HandledAt { get; set; }

    /// <summary>Item de compra gerado pelo módulo <c>estoque</c> (<c>purchase_order_items.id</c>).</summary>
    public Guid? PurchaseOrderItemId { get; set; }

    /// <summary>Movimento de estoque (reserva ou baixa) vinculado pelo módulo <c>estoque</c>.</summary>
    public Guid? StockMovementId { get; set; }

    /// <summary>Ainda esperando: <c>Requested</c> ou <c>Picked</c>. É o que trava e destrava a OS.</summary>
    public bool EstaAberto => Status is PartRequestStatus.Requested or PartRequestStatus.Picked;

    /// <summary>Pedido bloqueante ainda em aberto (pré-condição de T20/T22 e de T25).</summary>
    public bool BloqueiaAOs => EstaAberto && Urgency == PartRequestUrgency.Blocking;
}
