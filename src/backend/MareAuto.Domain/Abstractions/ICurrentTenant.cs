namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Quem está agindo: lido dos claims do JWT (<c>tenant_id</c>, <c>branch_id</c>, <c>sub</c>, <c>role</c>,
/// <c>name</c>, <c>email</c>) dentro de uma requisição; fora dela (workers) é definido na mão por
/// tenant antes de usar o <c>AppDbContext</c>. É o que alimenta o filtro global de tenant
/// (CONTEXTO §4.3 chama de <c>ITenantProvider</c>; aqui o nome do PLANO §3.1).
/// </summary>
public interface ICurrentTenant
{
    /// <summary><c>null</c> = sem recorte (rota anônima ou worker antes de escolher o tenant): o filtro global fica desligado.</summary>
    Guid? TenantId { get; }
    Guid? BranchId { get; }
    Guid? UserId { get; }
    string? Role { get; }
    string? UserName { get; }
    string? Email { get; }
    bool IsAuthenticated { get; }
}
