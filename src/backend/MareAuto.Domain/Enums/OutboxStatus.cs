namespace MareAuto.Domain.Enums;

/// <summary>
/// Estado de uma linha da fila (DOMINIO §2.14; NOTIFICACOES §7). <c>Pending</c>/<c>Retry</c> são os
/// estados que o <c>OutboxWorker</c> pesca; <c>Sending</c> é a reserva (lock); <c>Suppressed</c> guarda
/// o motivo em <c>SuppressedReason</c> para a tela da Fila explicar por que não saiu.
/// </summary>
public enum OutboxStatus
{
    Pending,
    Sending,
    Sent,
    Retry,
    Failed,
    Cancelled,
    Suppressed,
}
