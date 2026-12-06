namespace MareAuto.Domain.Enums;

/// <summary>
/// Tipo de baia/posição de trabalho da oficina (DOMINIO §7). Serve para a agenda mostrar a coluna
/// certa e para a recepção não marcar alinhamento numa rampa comum.
/// </summary>
public enum BayType
{
    /// <summary>Rampa/elevador.</summary>
    Lift,

    /// <summary>Vala.</summary>
    Pit,

    /// <summary>Alinhamento e balanceamento.</summary>
    Alignment,

    /// <summary>Chão (serviço rápido sem elevar).</summary>
    Floor,

    /// <summary>Pátio externo.</summary>
    Outdoor,

    /// <summary>Funilaria/pintura.</summary>
    Bodyshop,
}
