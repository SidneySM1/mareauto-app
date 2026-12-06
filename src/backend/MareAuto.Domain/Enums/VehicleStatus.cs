namespace MareAuto.Domain.Enums;

/// <summary>
/// Situação do veículo (DOMINIO §7; VEI-07). Só <see cref="Active"/> entra no Radar, em lembretes
/// e no índice único parcial de placa.
/// </summary>
public enum VehicleStatus
{
    Active,
    Sold,
    Wrecked,
    Inactive,
}
