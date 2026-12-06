using MareAuto.Domain.Events;

namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Recebe um evento de domínio e aplica o pipeline de NOTIFICACOES §7 (regra → destinatários →
/// consentimento → template → janela → dedupe → grava <c>Notification</c> e <c>OutboxMessage</c>).
/// Chamado por <see cref="IUnitOfWork.CommitAsync"/> dentro da mesma transação da mutação.
/// Fase 0 entrega <c>NoopNotificationDispatcher</c> (só loga); o módulo <c>mensagens</c> substitui.
/// </summary>
public interface INotificationDispatcher
{
    Task DispatchAsync(IDomainEvent evento, CancellationToken ct);
}
