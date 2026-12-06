using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Linha de um <see cref="Kit"/> (DOMINIO §2.5): EXATAMENTE um de
/// <see cref="ServiceCatalogItemId"/> ou <see cref="PartId"/> preenchido, com a quantidade
/// (2 litros de óleo, 1 filtro, 1 mão de obra).
/// </summary>
public class KitItem : TenantEntity
{
    public Guid KitId { get; set; }
    public Kit? Kit { get; set; }

    public Guid? ServiceCatalogItemId { get; set; }
    public ServiceCatalogItem? ServiceCatalogItem { get; set; }

    public Guid? PartId { get; set; }
    public Part? Part { get; set; }

    public decimal Quantity { get; set; } = 1m;
    public int SortOrder { get; set; }

    /// <summary>Regra de integridade da linha (validada no endpoint e no seed).</summary>
    public bool ReferenciaValida =>
        (ServiceCatalogItemId is not null) ^ (PartId is not null);
}
