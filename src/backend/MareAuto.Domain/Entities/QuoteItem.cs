using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Uma linha do orçamento (DOMINIO §2.7). É a unidade de decisão do cliente: ele aprova, recusa ou
/// adia ITEM POR ITEM (ORC-03), por isso um kit explode em várias linhas em vez de virar uma só
/// (RN-11), e é a unidade de execução do mecânico (<see cref="ExecutionStatus"/>), de garantia
/// (<see cref="WarrantyDays"/>/<see cref="WarrantyKm"/>, RN-27) e de manutenção preventiva
/// (<see cref="MaintenanceTypeId"/>, RN-29).
///
/// Tem <c>xmin</c>: o editor do balcão salva sozinho a cada 600 ms e duas pessoas podem mexer no
/// mesmo item.
///
/// As referências a outros módulos são Guid solto, sem navegação — catálogo
/// (<see cref="ServiceCatalogItemId"/>, <see cref="PartId"/>, <see cref="KitId"/>,
/// <see cref="SupplierId"/>), manutenção (<see cref="MaintenanceTypeId"/>) e equipe
/// (<see cref="AssignedUserId"/>). As FKs entram na migration única do integrador (PLANO §3).
/// </summary>
public class QuoteItem : TenantEntity
{
    public Guid QuoteId { get; set; }
    public Quote? Quote { get; set; }

    /// <summary>1 = orçamento original; 2+ = serviço adicional descoberto na execução (RN-14).</summary>
    public int Round { get; set; } = 1;

    public QuoteItemType Type { get; set; } = QuoteItemType.Labor;
    public QuoteItemSource Source { get; set; } = QuoteItemSource.Manual;

    public Guid? ServiceCatalogItemId { get; set; }
    public Guid? PartId { get; set; }

    /// <summary>Kit de origem — guardado para o relatório, mesmo depois de a linha ser editada (RN-11).</summary>
    public Guid? KitId { get; set; }

    /// <summary>Tipo de manutenção preventiva que este item cumpre (herdado do catálogo; RN-29).</summary>
    public Guid? MaintenanceTypeId { get; set; }

    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Por que o serviço é necessário, nas palavras da oficina ("Pastilha com 2 mm; risco de
    /// danificar o disco"). VISÍVEL AO CLIENTE no link de aprovação — é o que faz o orçamento ser
    /// entendido em vez de só comparado por preço.
    /// </summary>
    public string? Explanation { get; set; }

    public decimal Quantity { get; set; } = 1m;
    public decimal UnitPrice { get; set; }

    /// <summary>Desconto em reais nesta linha (sempre positivo; já abatido do <see cref="Total"/>).</summary>
    public decimal Discount { get; set; }

    /// <summary>
    /// <c>Quantity × UnitPrice − Discount</c> (RN-12); negativo quando o tipo é
    /// <see cref="QuoteItemType.Discount"/>. Gravado para a lista e os relatórios não recalcularem.
    /// </summary>
    public decimal Total { get; set; }

    public int? EstimatedMinutes { get; set; }

    public Urgency Urgency { get; set; } = Urgency.Recommended;

    public ApprovalStatus ApprovalStatus { get; set; } = ApprovalStatus.Pending;
    public DateTime? ApprovalAt { get; set; }

    /// <summary>
    /// Recusa de item <see cref="Urgency.Safety"/> confirmada pelo cliente ("Entendo que este item é
    /// de segurança") — RN-17. Sem isto a transição T15 é bloqueada pela máquina de estados.
    /// </summary>
    public bool SafetyRejectionConfirmed { get; set; }

    public PartSourcing? PartSourcing { get; set; }

    /// <summary>Fornecedor do terceiro ou da compra (<c>Supplier</c> do catálogo — CAT-06).</summary>
    public Guid? SupplierId { get; set; }

    /// <summary>Custo da oficina (terceiro ou peça). NUNCA sai para o mecânico nem para o cliente.</summary>
    public decimal? CostPrice { get; set; }

    /// <summary>Quando o terceiro promete devolver (ORC-06).</summary>
    public DateTime? ExpectedReturnAt { get; set; }

    /// <summary>Executor do item (<c>app_users.id</c>); nulo = o mecânico responsável da OS.</summary>
    public Guid? AssignedUserId { get; set; }

    public ExecutionStatus ExecutionStatus { get; set; } = ExecutionStatus.NotStarted;

    public BlockReason? BlockReason { get; set; }

    /// <summary>Obrigatório quando <see cref="ExecutionStatus"/> é <c>Skipped</c> (RN-24).</summary>
    public string? SkipReason { get; set; }

    public DateTime? CompletedAt { get; set; }

    /// <summary>Garantia do item; nulo = a do catálogo e, na falta, a da oficina (RN-27).</summary>
    public int? WarrantyDays { get; set; }
    public int? WarrantyKm { get; set; }

    /// <summary>Item coberto por garantia anterior (RN-28): nasce com <see cref="UnitPrice"/> 0.</summary>
    public bool IsCoveredByWarranty { get; set; }

    public int SortOrder { get; set; }

    /// <summary>Item que compõe o total aprovado: aprovado e não pulado.</summary>
    public bool ContaNoAprovado =>
        ApprovalStatus == ApprovalStatus.Approved && ExecutionStatus != ExecutionStatus.Skipped;

    /// <summary>Linha de desconto: entra negativa no total (RN-12).</summary>
    public bool EhDesconto => Type == QuoteItemType.Discount;

    /// <summary>
    /// Recalcula <see cref="Total"/> a partir de quantidade, preço e desconto (RN-12). Único lugar
    /// que faz essa conta: serviço, seed e teste chamam daqui para não haver dois arredondamentos.
    /// </summary>
    public decimal RecalcularTotal()
    {
        var bruto = Math.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);
        var desconto = Math.Round(Math.Abs(Discount), 2, MidpointRounding.AwayFromZero);
        Discount = desconto;
        var liquido = Math.Round(bruto - desconto, 2, MidpointRounding.AwayFromZero);
        Total = EhDesconto ? -Math.Abs(liquido) : liquido;
        return Total;
    }

    /// <summary>
    /// Pode ser decidido pelo cliente agora: está <c>Pending</c> e pertence ao round que foi enviado.
    /// Item já aprovado/recusado volta ao link apenas como leitura.
    /// </summary>
    public bool AbertoParaDecisao(int roundEnviado) =>
        ApprovalStatus == ApprovalStatus.Pending && Round <= roundEnviado;
}
