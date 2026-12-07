using MareAuto.Domain.Entities;

namespace MareAuto.Domain.Events;

/// <summary>
/// Chaves dos eventos da agenda (NOTIFICACOES §3). <c>appointment.reminder_24h</c> está aqui como
/// contrato, mas quem publica é o <c>AppointmentReminderJob</c> do módulo <c>lembretes</c> (ele lê
/// <c>Appointment.ReminderSentAt</c> para não repetir) — a agenda só expõe as variáveis.
/// </summary>
public static class AgendaEventKeys
{
    public const string AppointmentCreated = "appointment.created";
    public const string AppointmentPublicRequested = "appointment.public_requested";
    public const string AppointmentReminder24h = "appointment.reminder_24h";
    public const string AppointmentConfirmed = "appointment.confirmed";
    public const string AppointmentRescheduledOrCancelled = "appointment.rescheduled_or_cancelled";
    public const string AppointmentNoShow = "appointment.no_show";
    public const string TeamDailyAgenda = "team.daily_agenda";
}

/// <summary>
/// Variáveis de template do agendamento (NOTIFICACOES §2 e §4). Montadas num lugar só para os cinco
/// eventos falarem a mesma língua: <c>{{agendamento.data}}</c>, <c>{{agendamento.hora}}</c>,
/// <c>{{agendamento.servico}}</c>, <c>{{agendamento.acao}}</c> e os <c>{{veiculo.*}}</c>.
/// O dispatcher completa <c>{{cliente.*}}</c> e <c>{{oficina.*}}</c> sozinho.
/// </summary>
public sealed record AgendaVariaveis(
    DateOnly Data,
    TimeOnly Hora,
    string Servico,
    string? VeiculoModelo = null,
    string? VeiculoPlaca = null,
    Guid? VeiculoId = null,
    string? Acao = null,
    int? OsNumero = null,
    string? ContatoNome = null,
    string? ContatoTelefone = null)
{
    public Dictionary<string, object?> Montar()
    {
        var vars = new Dictionary<string, object?>
        {
            ["agendamento.data"] = Data.ToString("dd/MM/yyyy"),
            ["agendamento.hora"] = Hora.ToString("HH\\:mm"),
            ["agendamento.servico"] = Servico,
        };
        if (Acao is not null) vars["agendamento.acao"] = Acao;
        // Agendamento SEM cliente cadastrado (contato avulso e pedido do link público): o nome e o
        // telefone digitados viajam como variável. Também entram como `cliente.*` porque é assim que
        // os textos de NOTIFICACOES §4 chamam a pessoa — sem isto o sino da Recepção mostra
        // "{{cliente.primeiroNome}}" vazio, que foi o que acontecia no agendamento avulso.
        // O dispatcher sobrepõe as variáveis do evento às dele, então quem manda aqui é quem publica.
        if (ContatoNome is not null)
        {
            vars["agendamento.contato"] = ContatoNome;
            vars["cliente.nome"] = ContatoNome;
            vars["cliente.primeiroNome"] = PrimeiroNome(ContatoNome);
        }
        if (ContatoTelefone is not null) vars["agendamento.telefone"] = ContatoTelefone;
        if (VeiculoId is not null) vars["veiculo.id"] = VeiculoId;
        if (VeiculoModelo is not null) vars["veiculo.modelo"] = VeiculoModelo;
        if (VeiculoPlaca is not null) vars["veiculo.placa"] = VeiculoPlaca;
        if (OsNumero is not null) vars["os.numero"] = OsNumero;
        return vars;
    }

    /// <summary>Primeiro nome de quem se apresentou ("Sidney Mota" → "Sidney").</summary>
    private static string PrimeiroNome(string nome)
    {
        var limpo = nome.Trim();
        var espaco = limpo.IndexOf(' ');
        return espaco > 0 ? limpo[..espaco] : limpo;
    }
}

/// <summary>
/// <c>appointment.created</c>: horário marcado (T02 e T04). Vai ao cliente por WhatsApp e à Recepção
/// no sino. Dedupe 1×/agendamento, então a entidade de origem é o próprio <c>Appointment</c>.
/// Publicado SEMPRE pela agenda — o módulo <c>os</c> não republica ao criar a OS <c>Scheduled</c>.
/// </summary>
public sealed record AppointmentCreatedEvent : DomainEvent
{
    public const string Key = AgendaEventKeys.AppointmentCreated;

    public AppointmentCreatedEvent(Guid tenantId, Guid appointmentId, Guid? customerId, Guid? actorId, AgendaVariaveis vars)
        : base(Key, tenantId, nameof(Appointment), appointmentId)
    {
        CustomerId = customerId;
        ActorId = actorId;
        Variables = vars.Montar();
    }
}

/// <summary>
/// <c>appointment.public_requested</c>: alguém agendou SOZINHO pelo link público (AGE-06). É o aviso
/// para a OFICINA — sino dos papéis escolhidos, WhatsApp da equipe e grupo —, nunca para o cliente:
/// quem fala com o cliente é <c>appointment.created</c>, que sai na hora quando a confirmação é
/// automática e só na confirmação da recepção quando é manual.
///
/// A entidade de origem é o próprio <c>Appointment</c>, então o dedupe de 1×/entidade do catálogo
/// garante um aviso por pedido mesmo que alguém reenvie o formulário.
///
/// <c>{{agendamento.contato}}</c> e <c>{{agendamento.telefone}}</c> existem porque quem pediu quase
/// nunca é cliente cadastrado — sem eles a recepção leria "Sem nome" no sino.
/// </summary>
public sealed record AppointmentPublicRequestedEvent : DomainEvent
{
    public const string Key = AgendaEventKeys.AppointmentPublicRequested;

    /// <summary>Valores de <c>{{agendamento.confirmacao}}</c> no texto do aviso.</summary>
    public const string ConfirmacaoAutomatica = "confirmado automaticamente";
    public const string ConfirmacaoPendente = "aguardando confirmação";

    public AppointmentPublicRequestedEvent(
        Guid tenantId, Guid appointmentId, Guid? customerId, AgendaVariaveis vars, bool confirmadoAutomaticamente)
        : base(Key, tenantId, nameof(Appointment), appointmentId)
    {
        // CustomerId SÓ quando o telefone casou com um cliente que já existe; o pedido do link não
        // cadastra ninguém. Sem ator: não foi gente da oficina que marcou.
        CustomerId = customerId;

        // Reativo: o cliente está do outro lado esperando. A janela de equipe não deve segurar um
        // pedido que chegou às 20:05 para as 07:00 do dia seguinte.
        IsReactive = true;

        var variaveis = vars.Montar();
        variaveis["agendamento.confirmacao"] = confirmadoAutomaticamente ? ConfirmacaoAutomatica : ConfirmacaoPendente;
        variaveis["agendamento.pendente"] = !confirmadoAutomaticamente;
        // Deep link do sino: abre a agenda no DIA do pedido, não a lista de hoje.
        variaveis[DomainEventKeys.Link] = $"/agenda?de={vars.Data:yyyy-MM-dd}";
        Variables = variaveis;
    }
}

/// <summary>
/// <c>appointment.confirmed</c>: o cliente confirmou (botão da recepção, ou resposta CONFIRMAR pelo
/// webhook de entrada). Só in-app, para a Recepção (NOTIFICACOES §3).
/// </summary>
public sealed record AppointmentConfirmedEvent : DomainEvent
{
    public const string Key = AgendaEventKeys.AppointmentConfirmed;

    public AppointmentConfirmedEvent(Guid tenantId, Guid appointmentId, Guid? customerId, Guid? actorId, AgendaVariaveis vars)
        : base(Key, tenantId, nameof(Appointment), appointmentId)
    {
        CustomerId = customerId;
        ActorId = actorId;
        // Confirmação é resposta do cliente: pode usar a janela reativa.
        IsReactive = true;
        Variables = vars.Montar();
    }
}

/// <summary>
/// <c>appointment.rescheduled_or_cancelled</c>: remarcado ou cancelado (T08 inclusive).
/// <c>{{agendamento.acao}}</c> decide a frase — "remarcado" ou "cancelado".
/// </summary>
public sealed record AppointmentRescheduledOrCancelledEvent : DomainEvent
{
    public const string Key = AgendaEventKeys.AppointmentRescheduledOrCancelled;

    public const string AcaoRemarcado = "remarcado";
    public const string AcaoCancelado = "cancelado";

    public AppointmentRescheduledOrCancelledEvent(
        Guid tenantId, Guid appointmentId, Guid? customerId, Guid? actorId, AgendaVariaveis vars)
        : base(Key, tenantId, nameof(Appointment), appointmentId)
    {
        CustomerId = customerId;
        ActorId = actorId;
        Variables = vars.Montar();
    }
}

/// <summary>
/// <c>appointment.no_show</c>: o cliente não veio (T08 com motivo <c>no_show</c>). Só in-app, à
/// Recepção, com severidade Aviso; o lembrete de reagendar é do módulo <c>lembretes</c>.
/// </summary>
public sealed record AppointmentNoShowEvent : DomainEvent
{
    public const string Key = AgendaEventKeys.AppointmentNoShow;

    public AppointmentNoShowEvent(Guid tenantId, Guid appointmentId, Guid? customerId, Guid? actorId, AgendaVariaveis vars)
        : base(Key, tenantId, nameof(Appointment), appointmentId)
    {
        CustomerId = customerId;
        ActorId = actorId;
        Variables = vars.Montar();
    }
}

/// <summary>
/// <c>team.daily_agenda</c>: às 07:30 do fuso da oficina, a agenda do dia para a equipe (in-app e
/// grupo do WhatsApp) — NOTIFICACOES §6, P1. Publicado pelo <c>DailyAgendaJob</c>.
/// A entidade de origem é o <c>Tenant</c> (o resumo é da oficina, não de um agendamento), e o dedupe
/// de 1 dia do catálogo garante uma mensagem por dia mesmo se o processo reiniciar.
/// </summary>
public sealed record TeamDailyAgendaEvent : DomainEvent
{
    public const string Key = AgendaEventKeys.TeamDailyAgenda;

    public TeamDailyAgendaEvent(Guid tenantId, DateOnly data, string agendaLista, string patio, int quantidade)
        : base(Key, tenantId, nameof(Tenant), tenantId)
    {
        Variables = new Dictionary<string, object?>
        {
            ["agendamento.data"] = data.ToString("dd/MM/yyyy"),
            ["resumo.agendaLista"] = agendaLista,
            ["resumo.patio"] = patio,
            ["resumo.agendaQtd"] = quantidade,
        };
    }
}
