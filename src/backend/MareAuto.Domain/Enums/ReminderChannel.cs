namespace MareAuto.Domain.Enums;

/// <summary>
/// Por onde o lembrete fala (DOMINIO §7; §2.12). Gravado como string.
///
/// NÃO é o canal do envio: quem decide canais de verdade é a <c>NotificationRule</c> do evento
/// (NOTIFICACOES §3). Isto é a INTENÇÃO registrada no lembrete e serve a duas coisas:
/// filtrar a fila ("só os que vão por WhatsApp") e marcar o que é tarefa interna
/// (<see cref="InApp"/> — ex.: km não atualizado, que nunca vira mensagem ao cliente).
/// </summary>
public enum ReminderChannel
{
    /// <summary>Mensagem ao cliente no WhatsApp (sujeita a consentimento, janela e teto semanal).</summary>
    WhatsApp,

    /// <summary>Só tarefa da equipe: aparece na fila e no sino, nunca no telefone do cliente.</summary>
    InApp,

    /// <summary>Os dois: mensagem ao cliente e aviso à equipe.</summary>
    Both,
}
