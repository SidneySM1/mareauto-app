using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Maintenance;

/// <summary>
/// Os 23 tipos de manutenção padrão da tabela de DOMINIO §6 (MAN-01) — a fonte única do seed por
/// tenant (PLANO §4.1) e do "Restaurar padrão", que só RECRIA os que faltam (nunca sobrescreve o
/// intervalo que a oficina ajustou). <c>IsSystemDefault=true</c> em todos; <c>SortOrder</c> segue a
/// ordem da tabela do documento, que é a ordem de exibição na tela.
/// </summary>
public static class MaintenanceSeedDefaults
{
    /// <summary>Um tipo padrão: o que está escrito na tabela de DOMINIO §6, linha a linha.</summary>
    public sealed record TipoPadrao(
        string Code,
        string Name,
        int? IntervalKm,
        int? IntervalMonths,
        MaintenanceCriticality Criticality,
        string[]? AppliesToFuel,
        bool RequiresTimingBelt)
    {
        public MaintenanceType Criar(Guid tenantId, int sortOrder) => new()
        {
            TenantId = tenantId,
            Code = Code,
            Name = Name,
            DefaultIntervalKm = IntervalKm,
            DefaultIntervalMonths = IntervalMonths,
            Criticality = Criticality,
            AppliesToFuel = AppliesToFuel?.ToArray(),
            RequiresTimingBelt = RequiresTimingBelt,
            IsSystemDefault = true,
            IsActive = true,
            SortOrder = sortOrder,
        };
    }

    private static string Nome(FuelType f) => f.ToString();

    /// <summary>"todos exceto Electric" da tabela (motor a combustão).</summary>
    public static readonly string[] CombustaoInterna =
    [
        Nome(FuelType.Gasoline), Nome(FuelType.Ethanol), Nome(FuelType.Flex),
        Nome(FuelType.Diesel), Nome(FuelType.Cng), Nome(FuelType.Hybrid), Nome(FuelType.Other),
    ];

    /// <summary>Filtro de combustível: só quem tem tanque/linha de combustível.</summary>
    public static readonly string[] ComCombustivelLiquidoOuGas =
    [
        Nome(FuelType.Gasoline), Nome(FuelType.Ethanol), Nome(FuelType.Flex), Nome(FuelType.Diesel), Nome(FuelType.Cng),
    ];

    /// <summary>Velas: ciclo Otto (Diesel e Elétrico não usam velas).</summary>
    public static readonly string[] ComVelas =
    [
        Nome(FuelType.Gasoline), Nome(FuelType.Ethanol), Nome(FuelType.Flex), Nome(FuelType.Cng), Nome(FuelType.Hybrid),
    ];

    public static readonly string[] SomenteGnv = [Nome(FuelType.Cng)];

    /// <summary>
    /// Tabela de DOMINIO §6 na ordem do documento. <c>null</c> em combustíveis = todos;
    /// <c>null</c> em km ou meses = o item não vence por aquela dimensão.
    /// </summary>
    public static readonly IReadOnlyList<TipoPadrao> Tipos =
    [
        new(MaintenanceTypeCodes.OilChange,         "Troca de óleo do motor",                      10_000, 12,   MaintenanceCriticality.Engine,  CombustaoInterna, false),
        new(MaintenanceTypeCodes.OilFilter,         "Filtro de óleo",                              10_000, 12,   MaintenanceCriticality.Engine,  CombustaoInterna, false),
        new(MaintenanceTypeCodes.AirFilter,         "Filtro de ar do motor",                       20_000, 24,   MaintenanceCriticality.Engine,  CombustaoInterna, false),
        new(MaintenanceTypeCodes.FuelFilter,        "Filtro de combustível",                       20_000, 24,   MaintenanceCriticality.Engine,  ComCombustivelLiquidoOuGas, false),
        new(MaintenanceTypeCodes.CabinFilter,       "Filtro de cabine (ar-condicionado)",          15_000, 12,   MaintenanceCriticality.Comfort, null, false),
        new(MaintenanceTypeCodes.SparkPlugs,        "Velas de ignição",                            40_000, 48,   MaintenanceCriticality.Engine,  ComVelas, false),
        new(MaintenanceTypeCodes.TimingBelt,        "Correia dentada",                             60_000, 60,   MaintenanceCriticality.Safety,  CombustaoInterna, true),
        new(MaintenanceTypeCodes.AccessoryBelt,     "Correia de acessórios (alternador)",          60_000, 60,   MaintenanceCriticality.Engine,  CombustaoInterna, false),
        new(MaintenanceTypeCodes.BrakePads,         "Pastilhas de freio (inspeção a cada 10.000)", 30_000, null, MaintenanceCriticality.Safety,  null, false),
        new(MaintenanceTypeCodes.BrakeDiscs,        "Discos de freio",                             60_000, null, MaintenanceCriticality.Safety,  null, false),
        new(MaintenanceTypeCodes.BrakeFluid,        "Fluido de freio",                             null,   24,   MaintenanceCriticality.Safety,  null, false),
        new(MaintenanceTypeCodes.Coolant,           "Líquido de arrefecimento",                    40_000, 24,   MaintenanceCriticality.Engine,  CombustaoInterna, false),
        new(MaintenanceTypeCodes.TransmissionFluid, "Óleo do câmbio automático/CVT",               60_000, 48,   MaintenanceCriticality.Engine,  null, false),
        new(MaintenanceTypeCodes.Battery,           "Bateria",                                     null,   36,   MaintenanceCriticality.Engine,  null, false),
        new(MaintenanceTypeCodes.Alignment,         "Alinhamento",                                 10_000, 12,   MaintenanceCriticality.Safety,  null, false),
        new(MaintenanceTypeCodes.Balancing,         "Balanceamento",                               10_000, null, MaintenanceCriticality.Comfort, null, false),
        new(MaintenanceTypeCodes.TireRotation,      "Rodízio de pneus",                            10_000, null, MaintenanceCriticality.Comfort, null, false),
        new(MaintenanceTypeCodes.Tires,             "Pneus",                                       50_000, 60,   MaintenanceCriticality.Safety,  null, false),
        new(MaintenanceTypeCodes.Shocks,            "Amortecedores",                               60_000, null, MaintenanceCriticality.Safety,  null, false),
        new(MaintenanceTypeCodes.Wipers,            "Palhetas do limpador",                        null,   12,   MaintenanceCriticality.Safety,  null, false),
        new(MaintenanceTypeCodes.AcService,         "Higienização/revisão do ar-condicionado",     null,   12,   MaintenanceCriticality.Comfort, null, false),
        new(MaintenanceTypeCodes.CngInspection,     "Inspeção do cilindro GNV",                    null,   12,   MaintenanceCriticality.Safety,  SomenteGnv, false),
        new(MaintenanceTypeCodes.GeneralInspection, "Revisão geral",                               10_000, 12,   MaintenanceCriticality.Engine,  null, false),
    ];

    /// <summary>Quantidade esperada pelo seed (PLANO §4.1 diz 23 — o teste trava este número).</summary>
    public const int QuantidadeEsperada = 23;

    /// <summary>Tipo padrão pelo código, ou <c>null</c> se o código não é de sistema.</summary>
    public static TipoPadrao? PorCodigo(string code) =>
        Tipos.FirstOrDefault(t => string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Monta as entidades que FALTAM para o tenant, dada a lista de códigos que já existem.
    /// Usado pelo seed por tenant e por <c>POST /api/manutencao/tipos/restaurar-padrao</c>.
    /// </summary>
    public static List<MaintenanceType> Faltantes(Guid tenantId, IEnumerable<string> codigosExistentes)
    {
        var existentes = new HashSet<string>(codigosExistentes, StringComparer.OrdinalIgnoreCase);
        var novos = new List<MaintenanceType>();
        for (var i = 0; i < Tipos.Count; i++)
        {
            var padrao = Tipos[i];
            if (existentes.Contains(padrao.Code)) continue;
            novos.Add(padrao.Criar(tenantId, (i + 1) * 10));
        }
        return novos;
    }
}
