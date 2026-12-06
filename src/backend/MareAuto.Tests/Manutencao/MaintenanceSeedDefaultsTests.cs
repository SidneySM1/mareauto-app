using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Maintenance;

namespace MareAuto.Tests.Manutencao;

/// <summary>
/// O seed dos tipos de manutenção (MAN-01): a tabela de DOMINIO §6 tem de chegar inteira ao tenant,
/// com os intervalos de lá. Se alguém mexer num número do documento sem mexer no código (ou o
/// contrário), estes testes avisam.
/// </summary>
public sealed class MaintenanceSeedDefaultsTests
{
    [Fact]
    public void Sao_23_tipos_padrao()
    {
        Assert.Equal(23, MaintenanceSeedDefaults.QuantidadeEsperada);
        Assert.Equal(MaintenanceSeedDefaults.QuantidadeEsperada, MaintenanceSeedDefaults.Tipos.Count);
        Assert.Equal(MaintenanceSeedDefaults.Tipos.Count, MaintenanceTypeCodes.Todos.Count);
    }

    [Fact]
    public void Os_codigos_sao_unicos_e_batem_com_as_constantes()
    {
        var codigos = MaintenanceSeedDefaults.Tipos.Select(t => t.Code).ToList();

        Assert.Equal(codigos.Count, codigos.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(MaintenanceTypeCodes.Todos, codigos);
    }

    [Fact]
    public void Todo_tipo_tem_nome_em_portugues_e_pelo_menos_um_intervalo()
    {
        foreach (var tipo in MaintenanceSeedDefaults.Tipos)
        {
            Assert.False(string.IsNullOrWhiteSpace(tipo.Name));
            Assert.True(tipo.Name.Length <= 120, $"Nome longo demais em {tipo.Code}.");
            Assert.True(tipo.IntervalKm is > 0 || tipo.IntervalMonths is > 0, $"{tipo.Code} sem intervalo nenhum.");
        }
    }

    [Theory]
    // Código, km, meses, criticidade — exatamente a tabela de DOMINIO §6.
    [InlineData(MaintenanceTypeCodes.OilChange, 10_000, 12, MaintenanceCriticality.Engine)]
    [InlineData(MaintenanceTypeCodes.OilFilter, 10_000, 12, MaintenanceCriticality.Engine)]
    [InlineData(MaintenanceTypeCodes.AirFilter, 20_000, 24, MaintenanceCriticality.Engine)]
    [InlineData(MaintenanceTypeCodes.FuelFilter, 20_000, 24, MaintenanceCriticality.Engine)]
    [InlineData(MaintenanceTypeCodes.CabinFilter, 15_000, 12, MaintenanceCriticality.Comfort)]
    [InlineData(MaintenanceTypeCodes.SparkPlugs, 40_000, 48, MaintenanceCriticality.Engine)]
    [InlineData(MaintenanceTypeCodes.TimingBelt, 60_000, 60, MaintenanceCriticality.Safety)]
    [InlineData(MaintenanceTypeCodes.AccessoryBelt, 60_000, 60, MaintenanceCriticality.Engine)]
    [InlineData(MaintenanceTypeCodes.BrakePads, 30_000, null, MaintenanceCriticality.Safety)]
    [InlineData(MaintenanceTypeCodes.BrakeDiscs, 60_000, null, MaintenanceCriticality.Safety)]
    [InlineData(MaintenanceTypeCodes.BrakeFluid, null, 24, MaintenanceCriticality.Safety)]
    [InlineData(MaintenanceTypeCodes.Coolant, 40_000, 24, MaintenanceCriticality.Engine)]
    [InlineData(MaintenanceTypeCodes.TransmissionFluid, 60_000, 48, MaintenanceCriticality.Engine)]
    [InlineData(MaintenanceTypeCodes.Battery, null, 36, MaintenanceCriticality.Engine)]
    [InlineData(MaintenanceTypeCodes.Alignment, 10_000, 12, MaintenanceCriticality.Safety)]
    [InlineData(MaintenanceTypeCodes.Balancing, 10_000, null, MaintenanceCriticality.Comfort)]
    [InlineData(MaintenanceTypeCodes.TireRotation, 10_000, null, MaintenanceCriticality.Comfort)]
    [InlineData(MaintenanceTypeCodes.Tires, 50_000, 60, MaintenanceCriticality.Safety)]
    [InlineData(MaintenanceTypeCodes.Shocks, 60_000, null, MaintenanceCriticality.Safety)]
    [InlineData(MaintenanceTypeCodes.Wipers, null, 12, MaintenanceCriticality.Safety)]
    [InlineData(MaintenanceTypeCodes.AcService, null, 12, MaintenanceCriticality.Comfort)]
    [InlineData(MaintenanceTypeCodes.CngInspection, null, 12, MaintenanceCriticality.Safety)]
    [InlineData(MaintenanceTypeCodes.GeneralInspection, 10_000, 12, MaintenanceCriticality.Engine)]
    public void Intervalos_e_criticidade_batem_com_DOMINIO_6(string codigo, int? km, int? meses, MaintenanceCriticality criticidade)
    {
        var tipo = MaintenanceSeedDefaults.PorCodigo(codigo);

        Assert.NotNull(tipo);
        Assert.Equal(km, tipo!.IntervalKm);
        Assert.Equal(meses, tipo.IntervalMonths);
        Assert.Equal(criticidade, tipo.Criticality);
    }

    [Fact]
    public void So_a_correia_dentada_exige_correia_dentada()
    {
        var exigem = MaintenanceSeedDefaults.Tipos.Where(t => t.RequiresTimingBelt).Select(t => t.Code).ToList();

        Assert.Equal([MaintenanceTypeCodes.TimingBelt], exigem);
    }

    [Fact]
    public void Filtros_de_combustivel_seguem_a_coluna_da_tabela()
    {
        // Elétrico não troca óleo nem vela; Diesel não tem vela; GNV só o cilindro.
        var oleo = MaintenanceSeedDefaults.PorCodigo(MaintenanceTypeCodes.OilChange)!;
        Assert.DoesNotContain(nameof(FuelType.Electric), oleo.AppliesToFuel!);

        var velas = MaintenanceSeedDefaults.PorCodigo(MaintenanceTypeCodes.SparkPlugs)!;
        Assert.DoesNotContain(nameof(FuelType.Diesel), velas.AppliesToFuel!);
        Assert.DoesNotContain(nameof(FuelType.Electric), velas.AppliesToFuel!);

        var gnv = MaintenanceSeedDefaults.PorCodigo(MaintenanceTypeCodes.CngInspection)!;
        Assert.Equal([nameof(FuelType.Cng)], gnv.AppliesToFuel!);

        // "todos" na tabela = lista nula (pastilhas, pneus, bateria…).
        Assert.Null(MaintenanceSeedDefaults.PorCodigo(MaintenanceTypeCodes.BrakePads)!.AppliesToFuel);
    }

    [Fact]
    public void Faltantes_cria_os_23_num_tenant_novo_marcados_como_padrao()
    {
        var tenantId = Guid.CreateVersion7();

        var novos = MaintenanceSeedDefaults.Faltantes(tenantId, []);

        Assert.Equal(23, novos.Count);
        Assert.All(novos, t =>
        {
            Assert.Equal(tenantId, t.TenantId);
            Assert.True(t.IsSystemDefault);
            Assert.True(t.IsActive);
            Assert.True(t.SortOrder > 0);
        });
        // A ordem de exibição segue a tabela do documento.
        Assert.Equal(MaintenanceTypeCodes.Todos, novos.OrderBy(t => t.SortOrder).Select(t => t.Code).ToList());
    }

    [Fact]
    public void Restaurar_padrao_so_recria_o_que_falta()
    {
        var tenantId = Guid.CreateVersion7();
        var jaExistem = MaintenanceTypeCodes.Todos.Take(20).ToList();

        var novos = MaintenanceSeedDefaults.Faltantes(tenantId, jaExistem);

        Assert.Equal(3, novos.Count);
        Assert.DoesNotContain(MaintenanceTypeCodes.OilChange, novos.Select(n => n.Code));
        Assert.Contains(MaintenanceTypeCodes.GeneralInspection, novos.Select(n => n.Code));
    }

    [Fact]
    public void Faltantes_ignora_diferenca_de_caixa_no_codigo()
    {
        var novos = MaintenanceSeedDefaults.Faltantes(Guid.CreateVersion7(), ["oilchange", "OILFILTER"]);

        Assert.Equal(21, novos.Count);
    }
}
