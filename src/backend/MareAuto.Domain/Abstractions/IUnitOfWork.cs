namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Confirma uma mutação: abre transação, <c>SaveChanges</c>, despacha <c>AppDbContext.PendingEvents</c>
/// no <see cref="INotificationDispatcher"/>, <c>SaveChanges</c> final e commit — tudo na mesma
/// transação (NOTIFICACOES §7, outbox pattern). Endpoints que publicam eventos usam isto em vez
/// de <c>SaveChangesAsync</c> direto.
/// </summary>
public interface IUnitOfWork
{
    Task CommitAsync(CancellationToken ct);
}
