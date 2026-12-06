namespace MareAuto.Domain.Enums;

/// <summary>Como a OS nasceu (DOMINIO §7; OS-01). Gravado como string.</summary>
public enum ServiceOrderOrigin
{
    /// <summary>Chegou na porta (Nova entrada).</summary>
    WalkIn,
    /// <summary>Veio de um agendamento da Agenda.</summary>
    Appointment,
    /// <summary>Veio de um match do Radar.</summary>
    Radar,
    /// <summary>Pedido pelo próprio cliente no portal/link público.</summary>
    Portal,
    /// <summary>Retorno em garantia (RN-28): tem <c>WarrantyOfServiceOrderId</c>.</summary>
    Warranty,
}
