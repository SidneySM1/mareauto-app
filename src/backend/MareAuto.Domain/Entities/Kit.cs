using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Conjunto pronto de serviços e peças (DOMINIO §2.5; CAT-03), ex.: "Troca de óleo completa",
/// "Revisão 10 mil". No orçamento entra em um clique e EXPLODE em itens independentes — o kit não
/// vira um item só, para o cliente aprovar e recusar parte dele.
/// </summary>
public class Kit : TenantEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    /// <summary>Nome + código, sem acento (mesma busca dos serviços e peças).</summary>
    public string SearchText { get; set; } = string.Empty;

    public List<KitItem> Items { get; set; } = [];
}
