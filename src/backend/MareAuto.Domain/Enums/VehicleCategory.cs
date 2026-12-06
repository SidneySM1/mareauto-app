namespace MareAuto.Domain.Enums;

/// <summary>
/// Categoria do veículo (DOMINIO §7). Da fundação porque <c>IFipeClient</c> escolhe a tabela
/// FIPE por categoria (<c>cars</c> para tudo menos <c>Motorcycle</c> → <c>motorcycles</c>).
/// </summary>
public enum VehicleCategory
{
    Car,
    Pickup,
    Suv,
    Motorcycle,
    LightUtility,
    Van,
}
