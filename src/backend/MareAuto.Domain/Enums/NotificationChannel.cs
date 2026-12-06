namespace MareAuto.Domain.Enums;

/// <summary>
/// Canal de uma <c>NotificationRule</c> (DOMINIO §7; NOTIFICACOES §1). Gravado como string.
/// <c>InApp</c> = sino; <c>WhatsAppCustomer</c> = telefone do cliente; <c>WhatsAppTeam</c> = telefone
/// do usuário com <c>NotifyByWhatsApp</c>; <c>WhatsAppGroup</c> = JID do grupo da oficina;
/// <c>Email</c> = P2 (sem SMTP, cai no link na tela).
/// </summary>
public enum NotificationChannel
{
    InApp,
    WhatsAppCustomer,
    WhatsAppTeam,
    WhatsAppGroup,
    Email,
}

/// <summary>Conjuntos usados pelo despachante — evita repetir a lista de canais de WhatsApp.</summary>
public static class NotificationChannels
{
    public static readonly IReadOnlyList<NotificationChannel> Todos =
    [
        NotificationChannel.InApp, NotificationChannel.WhatsAppCustomer,
        NotificationChannel.WhatsAppTeam, NotificationChannel.WhatsAppGroup, NotificationChannel.Email,
    ];

    public static bool EhWhatsApp(NotificationChannel canal) =>
        canal is NotificationChannel.WhatsAppCustomer or NotificationChannel.WhatsAppTeam or NotificationChannel.WhatsAppGroup;

    public static bool TryParse(string? valor, out NotificationChannel canal) =>
        Enum.TryParse(valor, ignoreCase: true, out canal) && Enum.IsDefined(canal);
}
