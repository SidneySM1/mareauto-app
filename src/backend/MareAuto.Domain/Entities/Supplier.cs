using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Fornecedor (DOMINIO §2.5; CAT-06; decisão 56 do PLANO). Vive no CATÁLOGO, não no estoque: o
/// orçamento precisa de <c>QuoteItem.SupplierId</c> no item terceirizado (ORC-06) já na Onda 1, com o
/// módulo estoque desligado. Também é usado por <see cref="Part.PreferredSupplierId"/> e, quando o
/// estoque está ligado, por <c>PurchaseOrder.SupplierId</c>.
/// </summary>
public class Supplier : TenantEntity
{
    public string Name { get; set; } = string.Empty;

    /// <summary>CPF (11) ou CNPJ (14), só dígitos.</summary>
    public string? Document { get; set; }

    /// <summary>E.164 sem "+" (ex.: <c>5585999990000</c>).</summary>
    public string? Phone { get; set; }

    public string? Email { get; set; }

    /// <summary>Pessoa de contato no fornecedor.</summary>
    public string? ContactName { get; set; }

    /// <summary>Prazo médio de entrega, em dias — alimenta a previsão do pedido de peça.</summary>
    public int? LeadTimeDays { get; set; }

    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Nome + documento + contato, sem acento.</summary>
    public string SearchText { get; set; } = string.Empty;
}
