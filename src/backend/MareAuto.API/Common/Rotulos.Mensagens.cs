using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo <c>mensagens</c> (CONTEXTO §6; DOMINIO §7). Espelhados em
/// <c>src/lib/labels/mensagens.ts</c>. "Mensagens" é a fila/modelos; "Notificações" é o sino.
/// </summary>
public static partial class Rotulos
{
    public static string CanalDeNotificacao(NotificationChannel canal) => canal switch
    {
        NotificationChannel.InApp => "Sino",
        NotificationChannel.WhatsAppCustomer => "WhatsApp do cliente",
        NotificationChannel.WhatsAppTeam => "WhatsApp da equipe",
        NotificationChannel.WhatsAppGroup => "Grupo da oficina",
        NotificationChannel.Email => "E-mail",
        _ => canal.ToString(),
    };

    public static string Janela(WindowKind janela) => janela switch
    {
        WindowKind.Customer => "Janela do cliente (08h–20h)",
        WindowKind.Team => "Janela da equipe (07h–21h)",
        WindowKind.None => "Sem janela",
        _ => janela.ToString(),
    };

    public static string Severidade(NotificationSeverity sev) => sev switch
    {
        NotificationSeverity.Info => "Informação",
        NotificationSeverity.Warning => "Atenção",
        NotificationSeverity.Critical => "Crítico",
        _ => sev.ToString(),
    };

    public static string CanalDeModelo(TemplateChannel canal) => canal switch
    {
        TemplateChannel.WhatsApp => "WhatsApp",
        TemplateChannel.InApp => "Sino",
        TemplateChannel.Email => "E-mail",
        _ => canal.ToString(),
    };

    public static string Audiencia(Audience audiencia) => audiencia switch
    {
        Audience.Customer => "Cliente",
        Audience.Team => "Equipe",
        _ => audiencia.ToString(),
    };

    public static string CanalDaFila(OutboxChannel canal) => canal switch
    {
        OutboxChannel.WhatsAppText => "WhatsApp (texto)",
        OutboxChannel.WhatsAppMedia => "WhatsApp (mídia)",
        OutboxChannel.Email => "E-mail",
        _ => canal.ToString(),
    };

    public static string StatusDaFila(OutboxStatus status) => status switch
    {
        OutboxStatus.Pending => "Aguardando",
        OutboxStatus.Sending => "Enviando",
        OutboxStatus.Sent => "Enviada",
        OutboxStatus.Retry => "Vai tentar de novo",
        OutboxStatus.Failed => "Falhou",
        OutboxStatus.Cancelled => "Cancelada",
        OutboxStatus.Suppressed => "Não enviada",
        _ => status.ToString(),
    };

    public static string MotivoDeSupressao(SuppressedReason motivo) => motivo switch
    {
        SuppressedReason.OptOut => "Cliente pediu para não receber",
        SuppressedReason.NoConsent => "Sem consentimento",
        SuppressedReason.Dedupe => "Repetida (já avisamos)",
        SuppressedReason.Limit => "Limite semanal de marketing",
        SuppressedReason.Coalesced => "Juntada com uma mensagem mais nova",
        SuppressedReason.Cancelled => "Cancelada por alguém da equipe",
        _ => motivo.ToString(),
    };

    public static string MotivoDeSupressao(SuppressedReason? motivo) =>
        motivo is null ? string.Empty : MotivoDeSupressao(motivo.Value);
}
