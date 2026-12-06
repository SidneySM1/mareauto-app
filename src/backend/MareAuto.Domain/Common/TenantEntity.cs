namespace MareAuto.Domain.Common;

/// <summary>
/// Entidade de negócio pertencente a uma oficina. O AppDbContext aplica filtro global
/// <c>e.TenantId == tenant atual</c> a toda classe que herda daqui e preenche o TenantId
/// no SaveChanges quando vier vazio. TenantId é Guid solto (sem FK), CONTEXTO §4.2.
/// </summary>
public abstract class TenantEntity : BaseEntity
{
    public Guid TenantId { get; set; }
}
