namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Grava <c>ActivityLog</c> (FUN-05): entidade, id, ação, ator, <c>changesJson</c> (antes/depois),
/// IP e data. Os métodos só ENFILEIRAM no <c>AppDbContext</c>; a linha é persistida no
/// <c>SaveChanges</c>/<c>CommitAsync</c> da própria mutação, na mesma transação. Segredos nunca
/// entram em <paramref name="changes"/>.
/// </summary>
public interface IActivityLogger
{
    /// <summary>Ator e tenant vêm do <see cref="ICurrentTenant"/> (requisição autenticada).</summary>
    void Log(string entityType, Guid entityId, string action, object? changes = null, bool highlight = false);

    /// <summary>Ator explícito — workers, rotas públicas (ator "Cliente") e provisionamento (ator "Sistema").</summary>
    void Log(Guid tenantId, Guid? actorId, string actorName, string entityType, Guid entityId, string action,
        object? changes = null, bool highlight = false);
}
