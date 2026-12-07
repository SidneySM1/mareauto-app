namespace MareAuto.Domain.Enums;

/// <summary>
/// Situação de um <c>Reminder</c> (DOMINIO §7; §2.12). Gravada como string.
///
/// <see cref="Pending"/> e <see cref="Sent"/> têm uma diferença que importa para a fila de
/// TELAS §3.22: <see cref="Sent"/> significa que a MENSAGEM nasceu no outbox (o lembrete cumpriu o
/// papel dele), não que o cliente leu. Um lembrete cuja mensagem foi SUPRIMIDA (sem consentimento,
/// teto semanal estourado) continua <see cref="Pending"/> de propósito: a recepção precisa ver que
/// aquele cliente ficou sem aviso e resolver por telefone — o motivo da supressão vem do
/// <c>OutboxMessage</c> apontado por <c>OutboxMessageId</c>.
/// </summary>
public enum ReminderStatus
{
    /// <summary>Na fila: ninguém tratou ainda (ou a mensagem foi suprimida e vale um telefonema).</summary>
    Pending,

    /// <summary>A mensagem foi gerada e entregue ao outbox.</summary>
    Sent,

    /// <summary>Resolvido por uma pessoa ("já falei com o cliente", "já agendou").</summary>
    Done,

    /// <summary>Descartado por uma pessoa (ou pelo sistema, quando o motivo deixou de existir).</summary>
    Cancelled,

    /// <summary>Adiado: <c>DueAt</c> foi empurrado para a frente e volta à fila no novo dia.</summary>
    Snoozed,
}
