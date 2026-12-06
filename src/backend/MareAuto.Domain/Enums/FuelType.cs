namespace MareAuto.Domain.Enums;

/// <summary>Combustível (DOMINIO §7). Da fundação porque <c>VehicleLookupResult</c>/<c>FipeVehicle</c> o usam.</summary>
public enum FuelType
{
    Gasoline,
    Ethanol,
    Flex,
    Diesel,
    Cng,
    Hybrid,
    Electric,
    Other,
}
