namespace MareAuto.Domain.Enums;

/// <summary>De onde sai a peça do item (DOMINIO §7): estoque, compra ou trazida pelo cliente.</summary>
public enum PartSourcing
{
    Stock,
    Purchase,

    /// <summary>Peça do cliente: a oficina cobra só a mão de obra e não dá garantia da peça.</summary>
    CustomerSupplied,
}
