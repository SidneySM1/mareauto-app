using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo lembretes (DOMINIO §7), espelhados em <c>src/lib/labels/lembretes.ts</c>.
/// Partial de <c>Rotulos</c> — o arquivo base é da fundação.
///
/// Os nomes têm o sufixo <c>DoLembrete</c>/<c>DeLembrete</c> de propósito: <c>Rotulos</c> é um tipo
/// só, partial entre 16 módulos, e nomes genéricos como <c>Tipo</c> ou <c>Status</c> já estão
/// tomados. <c>MotivoDeSupressao</c> NÃO é redefinido aqui — é do módulo <c>mensagens</c> e serve.
/// </summary>
public static partial class Rotulos
{
    /// <summary>
    /// "Manutenção preventiva", "Retorno pós-entrega"… O texto é o MOTIVO na boca da recepção, não a
    /// tradução do enum: ninguém no balcão diz "post delivery follow up".
    /// </summary>
    public static string TipoDeLembrete(ReminderType tipo) => tipo switch
    {
        ReminderType.MaintenanceDue => "Manutenção preventiva",
        ReminderType.PostDeliveryFollowUp => "Retorno pós-entrega",
        ReminderType.QuoteFollowUp => "Orçamento sem resposta",
        ReminderType.WarrantyExpiring => "Garantia vencendo",
        ReminderType.Birthday => "Aniversário",
        ReminderType.AppointmentReminder => "Agendamento amanhã",
        ReminderType.ReadyNotCollected => "Pronto e não retirado",
        ReminderType.MileageUpdate => "Km sem atualização",
        ReminderType.ContactFollowUp => "Contato sem resposta",
        ReminderType.Custom => "Lembrete manual",
        _ => tipo.ToString(),
    };

    /// <summary>Canal como a tela explica a escolha, não como o enum se chama.</summary>
    public static string CanalDoLembrete(ReminderChannel canal) => canal switch
    {
        ReminderChannel.WhatsApp => "WhatsApp do cliente",
        ReminderChannel.InApp => "Só tarefa interna",
        ReminderChannel.Both => "WhatsApp e tarefa interna",
        _ => canal.ToString(),
    };

    /// <summary>
    /// "Na fila", "Enviado", "Concluído", "Cancelado", "Adiado". <c>Sent</c> é "Enviado" porque a
    /// mensagem foi gerada — não promete leitura, e a fila mostra o horário agendado ao lado.
    /// </summary>
    public static string StatusDoLembrete(ReminderStatus status) => status switch
    {
        ReminderStatus.Pending => "Na fila",
        ReminderStatus.Sent => "Enviado",
        ReminderStatus.Done => "Concluído",
        ReminderStatus.Cancelled => "Cancelado",
        ReminderStatus.Snoozed => "Adiado",
        _ => status.ToString(),
    };

    /// <summary>
    /// Vencimento em uma frase curta para o card: "hoje", "amanhã", "atrasado 3 dias", "em 5 dias".
    /// A comparação é por DIA no fuso da oficina — "em 2 horas" ainda é "hoje" para quem atende.
    /// </summary>
    public static string VencimentoDoLembrete(int diasAteVencer) => diasAteVencer switch
    {
        0 => "hoje",
        1 => "amanhã",
        > 1 => $"em {diasAteVencer} dias",
        -1 => "atrasado 1 dia",
        _ => $"atrasado {-diasAteVencer} dias",
    };
}
