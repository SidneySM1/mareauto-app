using MareAuto.Domain.Entities;

namespace MareAuto.Domain.Events;

/// <summary>
/// Chaves dos cinco eventos que o módulo <c>lembretes</c> PUBLICA (NOTIFICACOES §3 e §7). Três
/// records já vivem no módulo dono do dado e são reaproveitados aqui — este arquivo não os duplica:
/// <list type="bullet">
///   <item><c>maintenance.due</c> → <see cref="MaintenanceDueEvent"/> (<c>ManutencaoEvents.cs</c>);</item>
///   <item><c>warranty.expiring</c> → <see cref="WarrantyExpiringEvent"/> (<c>GarantiaEvents.cs</c>);</item>
///   <item><c>customer.birthday</c> → <see cref="CustomerBirthdayEvent"/> (<c>ClientesEvents.cs</c>).</item>
/// </list>
/// Faltavam dois: o de 24 h da agenda (que a agenda deixou só como chave, porque quem lê
/// <c>Appointment.ReminderSentAt</c> é este módulo) e o pós-entrega, que não tinha record em lugar
/// nenhum. Estão abaixo.
///
/// Errar uma letra numa chave significa evento SEM regra: o despachante loga um aviso e não manda
/// nada. Por isso as constantes, e por isso elas apontam para as mesmas strings de
/// <c>MessagingSeedDefaults</c>.
/// </summary>
public static class LembretesEventKeys
{
    /// <summary><c>FollowUpDelayDays</c> após a entrega: "tudo certo com o carro?".</summary>
    public const string PostDeliveryFollowUp = "post_delivery.follow_up";

    /// <summary>Plano preventivo vencendo/vencido (record em <c>ManutencaoEvents.cs</c>).</summary>
    public const string MaintenanceDue = ManutencaoEventKeys.MaintenanceDue;

    /// <summary>Garantia vigente vencendo em ≤ 15 dias (record em <c>GarantiaEvents.cs</c>).</summary>
    public const string WarrantyExpiring = GarantiaEventKeys.Expiring;

    /// <summary>Aniversário do cliente (record em <c>ClientesEvents.cs</c>).</summary>
    public const string CustomerBirthday = "customer.birthday";

    /// <summary>24 h antes do horário marcado.</summary>
    public const string AppointmentReminder24h = AgendaEventKeys.AppointmentReminder24h;

    /// <summary>Tipo de entidade do lembrete no <c>ActivityLog</c>.</summary>
    public const string EntidadeLembrete = nameof(Reminder);

    /// <summary>Deep link do sino para a fila do dia (TELAS §3.22).</summary>
    public const string LinkDaTela = "/lembretes";
}

/// <summary>
/// <c>appointment.reminder_24h</c>: 24 h antes do horário, só WhatsApp ao cliente, janela do cliente,
/// dedupe 1×/agendamento (NOTIFICACOES §3–4).
///
/// O record vive aqui, e não em <c>AgendaEvents.cs</c>, pelo motivo que a própria agenda documenta:
/// quem dispara é o <c>AppointmentReminderJob</c> deste módulo, que é também quem marca
/// <c>Appointment.ReminderSentAt</c> para não repetir. A agenda expõe as variáveis
/// (<see cref="AgendaVariaveis"/>) e nada mais — assim o texto do lembrete e o do "agendamento
/// criado" falam a mesma língua sem import cruzado.
/// </summary>
public sealed record AppointmentReminder24hEvent : DomainEvent
{
    public const string Key = LembretesEventKeys.AppointmentReminder24h;

    /// <param name="tenantId">Oficina.</param>
    /// <param name="appointmentId">Agendamento — é a entidade do dedupe (1×/agendamento).</param>
    /// <param name="customerId">Cliente cadastrado; sem ele não há a quem mandar.</param>
    /// <param name="vars">Data, hora, serviço e veículo montados pela agenda.</param>
    public AppointmentReminder24hEvent(Guid tenantId, Guid appointmentId, Guid customerId, AgendaVariaveis vars)
        : base(Key, tenantId, nameof(Appointment), appointmentId)
    {
        CustomerId = customerId;
        var variaveis = vars.Montar();
        variaveis[DomainEventKeys.Link] = "/agenda";
        Variables = variaveis;
    }
}

/// <summary>
/// <c>post_delivery.follow_up</c>: <c>FollowUpDelayDays</c> (3) depois da entrega, só WhatsApp ao
/// cliente ("tudo certo com o {{veiculo.modelo}} depois do serviço?"). Transacional — é a última
/// etapa do atendimento, não marketing —, então NÃO conta no teto semanal e não leva opt-out.
/// Dedupe 1×/OS: a entidade do evento é a <c>ServiceOrder</c>, e o <c>Reminder.DedupeKey</c>
/// (<c>post_delivery|{osId}|-</c>) é a guarda que vem antes.
/// </summary>
public sealed record PostDeliveryFollowUpEvent : DomainEvent
{
    public const string Key = LembretesEventKeys.PostDeliveryFollowUp;

    /// <param name="tenantId">Oficina.</param>
    /// <param name="osId">OS entregue.</param>
    /// <param name="customerId">Cliente que recebeu o carro.</param>
    /// <param name="osNumero">Número da OS, para o sino e o histórico.</param>
    /// <param name="veiculo">Família do modelo ("Civic") — é o que o cliente chama de "meu carro".</param>
    /// <param name="placa">Placa normalizada, para a fila da recepção.</param>
    /// <param name="linkDaOs">
    /// Link público de acompanhamento — o do BOTÃO do template, não o do sino.
    ///
    /// <para>
    /// Chegou em 15/12/2026. O template ganhou botão de URL em 14/12 e este evento publicava só o
    /// deep link interno (<c>/os/{id}</c>), que é da equipe: <c>ParametrosDaMeta.TokenDoBotao</c>
    /// não achava nenhuma das variáveis de link, a Meta recusava o template inteiro e a mensagem
    /// caía na uazapi — marcada como "Enviada", sem botão e saindo do número errado. Silencioso.
    /// </para>
    /// </param>
    public PostDeliveryFollowUpEvent(Guid tenantId, Guid osId, Guid customerId, int osNumero,
        string veiculo, string? placa, string? linkDaOs = null)
        : base(Key, tenantId, nameof(ServiceOrder), osId)
    {
        CustomerId = customerId;
        var vars = new Dictionary<string, object?>
        {
            ["os.numero"] = osNumero,
            ["veiculo.modelo"] = veiculo,
            ["veiculo.placa"] = placa,
            [DomainEventKeys.Link] = $"/os/{osId}",
        };
        // Só entra quando existe: chave presente e vazia esconderia a falta de quem a procura.
        if (!string.IsNullOrWhiteSpace(linkDaOs)) vars["os.link"] = linkDaOs;
        Variables = vars;
    }
}
