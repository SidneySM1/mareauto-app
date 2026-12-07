using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Pedido de compra (DOMINIO §2.16; EST-03). O fornecedor (<see cref="Supplier"/>) é do CATÁLOGO
/// (CAT-06, decisão 56 do PLANO): aqui só se referencia, porque o orçamento já precisava de
/// fornecedor na Onda 1 com o módulo Estoque desligado.
///
/// <see cref="ServiceOrderId"/> existe porque a compra mais comum da oficina de bairro não é
/// reposição de prateleira: é "comprar a peça DESTE carro". Com a OS no pedido, o recebimento sabe
/// qual pedido de peça destravar (T25) e a conta aparece no histórico do veículo.
/// </summary>
public class PurchaseOrder : TenantEntity
{
    /// <summary>Número sequencial por oficina (<c>NumberSequence(Key="PO")</c>, FUN-06). Exibido como <c>#12</c>.</summary>
    public int Number { get; set; }

    /// <summary>Fornecedor do catálogo (<c>suppliers.id</c>).</summary>
    public Guid SupplierId { get; set; }
    public Supplier? Supplier { get; set; }

    public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.Draft;

    /// <summary>Previsão de entrega (data, sem hora) — alimenta a previsão do pedido de peça do pátio.</summary>
    public DateOnly? ExpectedAt { get; set; }

    /// <summary>OS que motivou a compra (<c>service_orders.id</c>); Guid solto (PLANO §3).</summary>
    public Guid? ServiceOrderId { get; set; }

    /// <summary>Soma de <c>Quantity × UnitCost</c> dos itens, recalculada a cada edição.</summary>
    public decimal Total { get; set; }

    public string? Notes { get; set; }

    public DateTime? SentAt { get; set; }

    /// <summary>Quando o pedido ficou integralmente recebido.</summary>
    public DateTime? ReceivedAt { get; set; }

    public DateTime? CancelledAt { get; set; }

    /// <summary>Motivo do cancelamento, para o histórico não ficar com um pedido morto sem explicação.</summary>
    public string? CancelReason { get; set; }

    /// <summary>Quem criou (<c>app_users.id</c>).</summary>
    public Guid? CreatedById { get; set; }

    public List<PurchaseOrderItem> Items { get; set; } = [];

    /// <summary>Ainda em jogo: dá para editar, enviar, receber ou cancelar.</summary>
    public bool EstaAberto => Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Sent
        or PurchaseOrderStatus.PartiallyReceived;

    /// <summary>
    /// Só o rascunho aceita trocar itens. Depois de enviado ao fornecedor, mudar o pedido no sistema
    /// sem avisar quem vai entregar é a receita para receber o que não se espera.
    /// </summary>
    public bool PodeEditarItens => Status == PurchaseOrderStatus.Draft;

    /// <summary>Nada recebido ainda: é o que permite cancelar sem apagar entrada que existe de verdade.</summary>
    public bool PodeCancelar => Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Sent;
}
