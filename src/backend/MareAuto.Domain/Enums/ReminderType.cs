namespace MareAuto.Domain.Enums;

/// <summary>
/// Motivo de um <c>Reminder</c> (DOMINIO §7; §2.12; LEM-01). Gravado como string.
///
/// Os dez valores não são do mesmo dono. O módulo <c>lembretes</c> GERA seis deles por job
/// (<see cref="MaintenanceDue"/>, <see cref="PostDeliveryFollowUp"/>, <see cref="WarrantyExpiring"/>,
/// <see cref="Birthday"/>, <see cref="AppointmentReminder"/>, <see cref="MileageUpdate"/>) e aceita
/// <see cref="Custom"/> pela mão da recepção (LEM-02). Os outros três existem para que a FILA do dia
/// mostre tudo que precisa de contato no mesmo lugar, mas o disparo é de quem é dono do dado:
/// <see cref="QuoteFollowUp"/> é do <c>orcamento</c> (<c>quote.reminder</c>),
/// <see cref="ReadyNotCollected"/> é do <c>os</c> (<c>service_order.ready_not_collected</c>) e
/// <see cref="ContactFollowUp"/> é do <c>radar</c> (<c>radar.no_reply</c>).
/// </summary>
public enum ReminderType
{
    /// <summary>Item do plano preventivo <c>DueSoon</c>/<c>Overdue</c> → <c>maintenance.due</c> (marketing).</summary>
    MaintenanceDue,

    /// <summary><c>FollowUpDelayDays</c> após a entrega: "tudo certo?" → <c>post_delivery.follow_up</c>.</summary>
    PostDeliveryFollowUp,

    /// <summary>Orçamento sem resposta (dono: <c>orcamento</c>).</summary>
    QuoteFollowUp,

    /// <summary>Garantia vigente vencendo em ≤ 15 dias → <c>warranty.expiring</c> (marketing).</summary>
    WarrantyExpiring,

    /// <summary>Aniversário do cliente, 10:00 → <c>customer.birthday</c> (marketing, desligado por padrão).</summary>
    Birthday,

    /// <summary>24 h antes do horário marcado → <c>appointment.reminder_24h</c>.</summary>
    AppointmentReminder,

    /// <summary>Pronto e não retirado (dono: <c>os</c>).</summary>
    ReadyNotCollected,

    /// <summary>
    /// Odômetro sem atualização há muito tempo: tarefa INTERNA (sem mensagem ao cliente), porque sem km
    /// o plano preventivo e o Radar trabalham com projeção.
    /// </summary>
    MileageUpdate,

    /// <summary>OS em Contato sem resposta do cliente (dono: <c>radar</c>).</summary>
    ContactFollowUp,

    /// <summary>Lembrete livre criado por uma pessoa, com data, canal e texto próprios (LEM-02).</summary>
    Custom,
}
