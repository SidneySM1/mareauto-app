using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Consulta de placa (INTEGRACOES §3). Provedores plugáveis: <c>none</c>, <c>apiplacas</c>, <c>apibrasil</c>.
/// Sem chave → <see cref="PlateLookupStatus.NotConfigured"/> e o front cai no FIPE manual.
/// Nunca lança por dado ausente; falha de rede/5xx → <see cref="PlateLookupStatus.Unavailable"/> (502 no endpoint).
/// </summary>
public interface IPlateLookupProvider
{
    /// <summary><c>none|apiplacas|apibrasil</c> — valor de <c>IntegrationSetting.ConfigJson.provedor</c> que ativa este provedor.</summary>
    string Provider { get; }

    bool IsConfigured(Guid tenantId);

    Task<PlateLookupOutcome> LookupAsync(Guid tenantId, string plate, CancellationToken ct);
}

public enum PlateLookupStatus
{
    Found,
    NotFound,
    NotConfigured,
    Unavailable,
}

public enum LookupConfidence
{
    /// <summary>Veio <c>codigo_fipe</c> do provedor.</summary>
    High,
    /// <summary>Só marca/modelo casados por nome na FIPE.</summary>
    Medium,
    /// <summary>Só marca.</summary>
    Low,
}

public sealed record PlateLookupOutcome(PlateLookupStatus Status, VehicleLookupResult? Result, string? Error)
{
    public static PlateLookupOutcome NaoConfigurado() => new(PlateLookupStatus.NotConfigured, null, null);
    public static PlateLookupOutcome NaoEncontrado() => new(PlateLookupStatus.NotFound, null, null);
    public static PlateLookupOutcome Indisponivel(string erro) => new(PlateLookupStatus.Unavailable, null, erro);
    public static PlateLookupOutcome Encontrado(VehicleLookupResult r) => new(PlateLookupStatus.Found, r, null);
}

/// <summary>
/// Resultado normalizado (INTEGRACOES §3). Campos ausentes = <c>null</c>. <see cref="RawJson"/> íntegro
/// para reprocessar quando o provedor mudar (cache 30 dias em <c>VehicleLookupCache</c>).
/// </summary>
public sealed record VehicleLookupResult(
    string Plate,
    string? Brand,
    string? Model,
    string? ModelFamily,
    string? Version,
    int? ModelYear,
    int? ManufactureYear,
    string? Color,
    FuelType? Fuel,
    string? Chassis,
    string? Renavam,
    string? City,
    string? State,
    string? FipeCode,
    string? FipeModelName,
    decimal? FipePrice,
    string? FipeReferenceMonth,
    string Source,
    LookupConfidence Confidence,
    DateTime FetchedAt,
    string RawJson);
