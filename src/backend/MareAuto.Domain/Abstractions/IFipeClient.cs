using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Tabela FIPE via Parallelum v2 (INTEGRACOES §4), BrasilAPI só como reserva de marcas.
/// Cache em memória 24 h por rota. Categoria → tipo: <c>Motorcycle</c> → <c>motorcycles</c>,
/// o resto → <c>cars</c> (<c>trucks</c> fora da v1). Nunca lança por "não encontrado": listas vazias / <c>null</c>.
/// </summary>
public interface IFipeClient
{
    /// <summary><c>enabled</c> na configuração do tenant (não tem chave obrigatória).</summary>
    bool IsConfigured(Guid tenantId);

    Task<IReadOnlyList<FipeBrand>> GetBrandsAsync(VehicleCategory category, CancellationToken ct);
    Task<IReadOnlyList<FipeModel>> GetModelsAsync(VehicleCategory category, string brandCode, CancellationToken ct);
    Task<IReadOnlyList<FipeYear>> GetYearsAsync(VehicleCategory category, string brandCode, string modelCode, CancellationToken ct);
    Task<FipeVehicle?> GetVehicleAsync(VehicleCategory category, string brandCode, string modelCode, string yearCode, CancellationToken ct);

    /// <summary>
    /// Casamento por nome (placa sem código FIPE): marca exata, modelo por Jaro-Winkler ≥ 0,85 sobre
    /// os 2 primeiros tokens, ano por <paramref name="modelYear"/>. <c>null</c> quando não casa.
    /// </summary>
    Task<FipeVehicle?> MatchByNameAsync(VehicleCategory category, string brand, string model, int? modelYear, CancellationToken ct);
}

public sealed record FipeBrand(string Code, string Name);
public sealed record FipeModel(string Code, string Name);

/// <summary><c>Code</c> ex.: <c>2013-1</c> (sufixo 1 gasolina, 2 álcool, 3 diesel; <c>32000-1</c> zero km).</summary>
public sealed record FipeYear(string Code, string Name);

/// <summary>Veículo normalizado da FIPE (INTEGRACOES §4). <c>Price</c> de "R$ 66.084,00" → 66084.00.</summary>
public sealed record FipeVehicle(
    string BrandCode,
    string BrandName,
    string ModelCode,
    string ModelName,
    string ModelFamily,
    string YearCode,
    int? ModelYear,
    FuelType? Fuel,
    string? FuelAcronym,
    decimal? Price,
    string? CodeFipe,
    string? ReferenceMonth);
