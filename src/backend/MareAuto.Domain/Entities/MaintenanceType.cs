using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Tipo de manutenção preventiva da oficina (DOMINIO §2.10; MAN-01). Semeado por tenant com os 23
/// itens de DOMINIO §6 e editável (intervalos e ativo). O <see cref="Code"/> é a CHAVE ESTÁVEL que
/// o Radar (DOMINIO §5.2), o catálogo (<c>ServiceCatalogItem.MaintenanceTypeId</c>) e os checklists
/// usam para falar deste item — por isso nunca muda depois de semeado.
/// </summary>
public class MaintenanceType : TenantEntity
{
    /// <summary>Código estável, ex.: <c>OilChange</c> (ver <see cref="MaintenanceTypeCodes"/>). <c>UX(TenantId, Code)</c>.</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>Intervalo padrão em km; nulo quando o item só vence por tempo (ex.: fluido de freio).</summary>
    public int? DefaultIntervalKm { get; set; }

    /// <summary>Intervalo padrão em meses; nulo quando o item só vence por km (ex.: pastilhas).</summary>
    public int? DefaultIntervalMonths { get; set; }

    public MaintenanceCriticality Criticality { get; set; } = MaintenanceCriticality.Engine;

    /// <summary>
    /// Combustíveis a que o item se aplica (nomes de <see cref="FuelType"/>); <c>null</c> ou vazio = todos.
    /// Guardado como <c>text[]</c> no PostgreSQL (JSON nos testes) — mesma convenção de <c>AppUser.Specialties</c>.
    /// </summary>
    public string[]? AppliesToFuel { get; set; }

    /// <summary>Só vale para veículo com correia dentada (<c>Vehicle.HasTimingBelt != false</c>) — RN-30.</summary>
    public bool RequiresTimingBelt { get; set; }

    /// <summary>Veio do seed de DOMINIO §6 (então "Restaurar padrão" o recria se faltar).</summary>
    public bool IsSystemDefault { get; set; }

    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }

    /// <summary>Intervalo em km/meses; usado quando o plano do veículo não sobrescreve.</summary>
    public bool TemAlgumIntervalo => DefaultIntervalKm is > 0 || DefaultIntervalMonths is > 0;

    /// <summary>RN-30: <c>AppliesToFuel</c> filtra por combustível; nulo/vazio aceita qualquer um.</summary>
    public bool AplicaAoCombustivel(FuelType? combustivel)
    {
        if (AppliesToFuel is null || AppliesToFuel.Length == 0) return true;
        if (combustivel is null) return true;   // combustível desconhecido não exclui o item
        var nome = combustivel.Value.ToString();
        return AppliesToFuel.Any(f => string.Equals(f, nome, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// RN-30: tipos com <see cref="RequiresTimingBelt"/> só se aplicam a <c>HasTimingBelt != false</c>
    /// (nulo = desconhecido, entra), e <see cref="AppliesToFuel"/> filtra por combustível.
    /// </summary>
    public bool AplicaAoVeiculo(bool? temCorreiaDentada, FuelType? combustivel)
    {
        if (!IsActive) return false;
        if (RequiresTimingBelt && temCorreiaDentada == false) return false;
        return AplicaAoCombustivel(combustivel);
    }
}

/// <summary>
/// Códigos dos 23 tipos padrão (DOMINIO §6). Outros módulos referenciam por AQUI em vez de
/// digitar a string: o Radar casa sinais por código (DOMINIO §5.2) e o catálogo liga cada serviço
/// ao seu tipo. Acrescentar um código novo aqui não quebra tenant nenhum; renomear, sim.
/// </summary>
public static class MaintenanceTypeCodes
{
    public const string OilChange = "OilChange";
    public const string OilFilter = "OilFilter";
    public const string AirFilter = "AirFilter";
    public const string FuelFilter = "FuelFilter";
    public const string CabinFilter = "CabinFilter";
    public const string SparkPlugs = "SparkPlugs";
    public const string TimingBelt = "TimingBelt";
    public const string AccessoryBelt = "AccessoryBelt";
    public const string BrakePads = "BrakePads";
    public const string BrakeDiscs = "BrakeDiscs";
    public const string BrakeFluid = "BrakeFluid";
    public const string Coolant = "Coolant";
    public const string TransmissionFluid = "TransmissionFluid";
    public const string Battery = "Battery";
    public const string Alignment = "Alignment";
    public const string Balancing = "Balancing";
    public const string TireRotation = "TireRotation";
    public const string Tires = "Tires";
    public const string Shocks = "Shocks";
    public const string Wipers = "Wipers";
    public const string AcService = "AcService";
    public const string CngInspection = "CngInspection";
    public const string GeneralInspection = "GeneralInspection";

    /// <summary>Os 23 códigos na ordem de DOMINIO §6 (= <c>SortOrder</c> do seed).</summary>
    public static readonly IReadOnlyList<string> Todos =
    [
        OilChange, OilFilter, AirFilter, FuelFilter, CabinFilter, SparkPlugs, TimingBelt, AccessoryBelt,
        BrakePads, BrakeDiscs, BrakeFluid, Coolant, TransmissionFluid, Battery, Alignment, Balancing,
        TireRotation, Tires, Shocks, Wipers, AcService, CngInspection, GeneralInspection,
    ];
}
