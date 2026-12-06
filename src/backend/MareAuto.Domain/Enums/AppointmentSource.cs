namespace MareAuto.Domain.Enums;

/// <summary>Por onde o horário foi marcado (DOMINIO §7).</summary>
public enum AppointmentSource
{
    /// <summary>Ligação.</summary>
    Phone,

    /// <summary>Conversa no WhatsApp.</summary>
    WhatsApp,

    /// <summary>Marcou no balcão.</summary>
    WalkIn,

    /// <summary>Veio de um match do Radar ("Agendar já").</summary>
    Radar,

    /// <summary>Cliente marcou sozinho por link público (P2).</summary>
    Portal,
}
