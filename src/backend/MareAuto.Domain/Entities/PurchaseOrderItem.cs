using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Linha do pedido de compra (DOMINIO §2.16; EST-03).
///
/// <see cref="PartId"/> é OPCIONAL pelo mesmo motivo do <see cref="PartRequest"/>: no balcão se
/// compra "o retentor do câmbio desse Gol" sem que a peça exista no catálogo. Sem peça cadastrada o
/// recebimento registra a chegada e o valor, mas NÃO gera movimento de estoque — não há saldo onde
/// lançar. <see cref="Description"/> é sempre obrigatória: é o que o fornecedor lê no pedido e o que
/// o estoquista confere na caixa.
///
/// <see cref="PartRequestId"/> amarra a linha ao pedido do pátio (<c>part_requests.id</c>): é por ele
/// que o recebimento destrava a OS (T25) e avisa o mecânico que a peça chegou.
/// </summary>
public class PurchaseOrderItem : TenantEntity
{
    public Guid PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }

    /// <summary>Peça do catálogo (<c>parts.id</c>), quando identificada.</summary>
    public Guid? PartId { get; set; }

    /// <summary>O que foi pedido, em texto — sempre preenchido.</summary>
    public string Description { get; set; } = string.Empty;

    public decimal Quantity { get; set; } = 1m;

    /// <summary>Quanto já chegou. Recebimento parcial é a regra, não a exceção.</summary>
    public decimal ReceivedQuantity { get; set; }

    public decimal UnitCost { get; set; }

    /// <summary>Pedido de peça do pátio que esta linha atende (<c>part_requests.id</c>).</summary>
    public Guid? PartRequestId { get; set; }

    /// <summary>Ordem de exibição dentro do pedido.</summary>
    public int SortOrder { get; set; }

    public decimal Total => Math.Round(Quantity * UnitCost, 2, MidpointRounding.AwayFromZero);

    /// <summary>Quanto falta chegar (nunca negativo: receber mais que o pedido é recebimento a mais, não saldo negativo).</summary>
    public decimal Pendente => Math.Max(0m, Quantity - ReceivedQuantity);

    public bool Recebido => ReceivedQuantity >= Quantity;
}
