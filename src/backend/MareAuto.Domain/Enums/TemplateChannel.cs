namespace MareAuto.Domain.Enums;

/// <summary>
/// Canal de um <c>MessageTemplate</c> (DOMINIO §2.14). Mais grosso que
/// <see cref="NotificationChannel"/> de propósito: um só texto de WhatsApp serve cliente, equipe e
/// grupo — quem separa é <see cref="Audience"/> (e o grupo usa o texto de equipe com dados minimizados).
/// </summary>
public enum TemplateChannel
{
    WhatsApp,
    InApp,
    Email,
}
