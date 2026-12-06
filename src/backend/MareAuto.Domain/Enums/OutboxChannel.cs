namespace MareAuto.Domain.Enums;

/// <summary>Como a linha da fila sai (DOMINIO §2.14): texto, mídia (<c>/send/media</c>) ou e-mail (P2).</summary>
public enum OutboxChannel
{
    WhatsAppText,
    WhatsAppMedia,
    Email,
}
