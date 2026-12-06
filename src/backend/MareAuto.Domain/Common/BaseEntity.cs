namespace MareAuto.Domain.Common;

/// <summary>
/// Raiz de toda entidade persistida (CONTEXTO §4.2). Id Guid v7 (ordenável no tempo),
/// CreatedAt em UTC e UpdatedAt preenchido pelo AppDbContext a cada SaveChanges.
/// Só <c>Tenant</c>, <c>VehicleModelImage</c> e <c>MaintenanceSchedule</c> herdam
/// diretamente daqui (lista fechada em DOMINIO §1); o resto herda <see cref="TenantEntity"/>.
/// </summary>
public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}
