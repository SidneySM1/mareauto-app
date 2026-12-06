using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo <c>veiculos</c> (CONTEXTO §6; DOMINIO §7). Partial de <c>Rotulos</c>:
/// espelha <c>src/lib/labels/veiculos.ts</c> no front.
/// </summary>
public static partial class Rotulos
{
    public static string Categoria(VehicleCategory categoria) => categoria switch
    {
        VehicleCategory.Car => "Carro",
        VehicleCategory.Pickup => "Picape",
        VehicleCategory.Suv => "SUV",
        VehicleCategory.Motorcycle => "Moto",
        VehicleCategory.LightUtility => "Utilitário leve",
        VehicleCategory.Van => "Van",
        _ => categoria.ToString(),
    };

    public static string FormatoDePlaca(PlateFormat formato) => formato switch
    {
        PlateFormat.Mercosul => "Mercosul",
        PlateFormat.Old => "Antiga",
        PlateFormat.Foreign => "Estrangeira",
        PlateFormat.None => "Sem placa",
        _ => formato.ToString(),
    };

    public static string Combustivel(FuelType combustivel) => combustivel switch
    {
        FuelType.Gasoline => "Gasolina",
        FuelType.Ethanol => "Etanol",
        FuelType.Flex => "Flex",
        FuelType.Diesel => "Diesel",
        FuelType.Cng => "GNV",
        FuelType.Hybrid => "Híbrido",
        FuelType.Electric => "Elétrico",
        FuelType.Other => "Outro",
        _ => combustivel.ToString(),
    };

    public static string Cambio(Transmission cambio) => cambio switch
    {
        Transmission.Manual => "Manual",
        Transmission.Automatic => "Automático",
        Transmission.Cvt => "CVT",
        Transmission.Automated => "Automatizado",
        _ => cambio.ToString(),
    };

    public static string StatusDoVeiculo(VehicleStatus status) => status switch
    {
        VehicleStatus.Active => "Ativo",
        VehicleStatus.Sold => "Vendido",
        VehicleStatus.Wrecked => "Sinistrado",
        VehicleStatus.Inactive => "Inativo",
        _ => status.ToString(),
    };

    public static string OrigemDoKm(MileageSource origem) => origem switch
    {
        MileageSource.CheckIn => "Entrada",
        MileageSource.Delivery => "Entrega",
        MileageSource.Manual => "Manual",
        MileageSource.Customer => "Cliente",
        MileageSource.Import => "Importação",
        MileageSource.Radar => "Radar",
        _ => origem.ToString(),
    };
}
