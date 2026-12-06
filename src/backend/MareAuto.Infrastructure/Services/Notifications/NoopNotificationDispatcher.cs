using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Events;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Notifications;

/// <summary>
/// Despachante da Fase 0 (PLANO §3.1): só registra o evento no log. Registrado com
/// <c>TryAddScoped</c>, para o <c>NotificationDispatcher</c> real do módulo <c>mensagens</c>
/// ganhar quando for registrado antes em <c>Program.cs</c>.
/// </summary>
public sealed class NoopNotificationDispatcher : INotificationDispatcher
{
    private readonly ILogger<NoopNotificationDispatcher> _log;

    public NoopNotificationDispatcher(ILogger<NoopNotificationDispatcher> log) => _log = log;

    public Task DispatchAsync(IDomainEvent evento, CancellationToken ct)
    {
        _log.LogInformation("Evento {EventKey} ({EntityType} {EntityId}) do tenant {TenantId} recebido; sem despachante real registrado.",
            evento.EventKey, evento.EntityType, evento.EntityId, evento.TenantId);
        return Task.CompletedTask;
    }
}
