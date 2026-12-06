using MareAuto.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// Outbox de eventos (NOTIFICACOES §7): transação → SaveChanges da mutação → despacho dos
/// <see cref="AppDbContext.PendingEvents"/> no <see cref="INotificationDispatcher"/> (que grava
/// <c>Notification</c>/<c>OutboxMessage</c> no MESMO contexto) → SaveChanges final → commit.
/// Se a mutação falhar, nenhuma mensagem nasce; se o despacho falhar, a mutação volta junto.
/// Reaproveita uma transação já aberta pelo chamador (não abre a segunda).
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly AppDbContext _db;
    private readonly INotificationDispatcher _dispatcher;

    public UnitOfWork(AppDbContext db, INotificationDispatcher dispatcher)
    {
        _db = db;
        _dispatcher = dispatcher;
    }

    public async Task CommitAsync(CancellationToken ct)
    {
        var propria = _db.Database.CurrentTransaction is null;
        var tx = propria ? await _db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            await _db.SaveChangesAsync(ct);

            if (_db.PendingEvents.Count > 0)
            {
                var eventos = _db.PendingEvents.ToArray();
                _db.PendingEvents.Clear();
                foreach (var evento in eventos)
                    await _dispatcher.DispatchAsync(evento, ct);

                await _db.SaveChangesAsync(ct);
            }

            if (tx is not null) await tx.CommitAsync(ct);
        }
        catch
        {
            if (tx is not null) await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            if (tx is not null) await tx.DisposeAsync();
        }
    }
}
