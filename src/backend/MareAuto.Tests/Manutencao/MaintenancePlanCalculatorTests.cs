using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Maintenance;

namespace MareAuto.Tests.Manutencao;

/// <summary>
/// Núcleo do plano preventivo: projeção de km (RN-06) e status do item (RN-30). São as duas regras
/// de onde saem os sinais do Radar ("está na hora do óleo", "não temos registro da correia"), então
/// cada caso aqui é um sinal que pode nascer ou deixar de nascer.
/// </summary>
public sealed class MaintenancePlanCalculatorTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 6);
    private const int KmDiarioPadrao = 40;   // TenantSettings.DefaultDailyKm
    private const int DueSoonKm = 1000;      // TenantSettings.MaintenanceDueSoonKm
    private const int DueSoonDias = 30;      // TenantSettings.MaintenanceDueSoonDays

    private static VehicleMaintenanceSnapshot Veiculo(int kmAtual, DateTime? kmEm = null, params LeituraDeKm[] leituras) =>
        new(Guid.CreateVersion7(), kmAtual, kmEm, null, FuelType.Flex, leituras);

    private static MaintenanceType Tipo(int? km = 10_000, int? meses = 12, bool correia = false, string[]? combustiveis = null) => new()
    {
        Code = MaintenanceTypeCodes.OilChange,
        Name = "Troca de óleo do motor",
        DefaultIntervalKm = km,
        DefaultIntervalMonths = meses,
        Criticality = MaintenanceCriticality.Engine,
        RequiresTimingBelt = correia,
        AppliesToFuel = combustiveis,
        IsActive = true,
    };

    private static MaintenancePlan Plano(DateOnly? ultimaEm = null, int? ultimaKm = null, int? intervaloKm = null, int? intervaloMeses = null) => new()
    {
        LastDoneAt = ultimaEm,
        LastDoneKm = ultimaKm,
        IntervalKm = intervaloKm,
        IntervalMonths = intervaloMeses,
    };

    private static ProjecaoDeKm Projecao(int kmProjetado) => new(kmProjetado, KmDiarioPadrao, true, kmProjetado, Hoje);

    // ───────────────────────── Projeção de km (RN-06) ─────────────────────────

    [Fact]
    public void Sem_historico_a_media_cai_no_padrao_do_tenant()
    {
        // Um registro só (ou nenhum): 40 km/dia, como manda o DefaultDailyKm.
        var veiculo = Veiculo(100_000, new DateTime(2026, 11, 6, 12, 0, 0, DateTimeKind.Utc),
            new LeituraDeKm(100_000, new DateOnly(2026, 11, 6), false));

        var p = MaintenancePlanCalculator.Projetar(veiculo, Hoje, KmDiarioPadrao);

        Assert.True(p.MediaEstimada);
        Assert.Equal(40m, p.MediaDiariaKm);
        Assert.Equal(100_000, p.KmBase);
        Assert.Equal(new DateOnly(2026, 11, 6), p.BaseEm);
        Assert.Equal(100_000 + 30 * 40, p.KmProjetado);   // 30 dias desde a leitura
    }

    [Fact]
    public void Sem_leitura_nenhuma_projeta_do_km_atual_sem_avancar()
    {
        var p = MaintenancePlanCalculator.Projetar(Veiculo(80_000), Hoje, KmDiarioPadrao);

        Assert.True(p.MediaEstimada);
        Assert.Equal(80_000, p.KmProjetado);
        Assert.Null(p.BaseEm);
    }

    [Fact]
    public void Com_duas_leituras_a_mais_de_30_dias_usa_a_media_medida()
    {
        // 6.000 km em 100 dias = 60 km/dia; base 6/10/2026, 61 dias até hoje.
        var veiculo = Veiculo(106_000, null,
            new LeituraDeKm(106_000, new DateOnly(2026, 10, 6), false),
            new LeituraDeKm(100_000, new DateOnly(2026, 6, 28), false));

        var p = MaintenancePlanCalculator.Projetar(veiculo, Hoje, KmDiarioPadrao);

        Assert.False(p.MediaEstimada);
        Assert.Equal(60m, p.MediaDiariaKm);
        Assert.Equal(106_000 + 61 * 60, p.KmProjetado);
    }

    [Fact]
    public void Leituras_proximas_demais_nao_valem_como_media()
    {
        // Duas leituras a 10 dias: amostra curta demais (RN-06 pede ≥ 30 dias) → volta ao padrão.
        var veiculo = Veiculo(100_500, null,
            new LeituraDeKm(100_500, new DateOnly(2026, 12, 1), false),
            new LeituraDeKm(100_000, new DateOnly(2026, 11, 21), false));

        var p = MaintenancePlanCalculator.Projetar(veiculo, Hoje, KmDiarioPadrao);

        Assert.True(p.MediaEstimada);
        Assert.Equal(40m, p.MediaDiariaKm);
    }

    [Fact]
    public void Correcoes_de_km_ficam_fora_da_media_e_da_base()
    {
        // A correção (km digitado errado e consertado) está no meio do histórico e tem o km mais alto:
        // se entrasse na conta, a média estouraria e o item vencia sem motivo.
        var veiculo = Veiculo(106_000, null,
            new LeituraDeKm(999_000, new DateOnly(2026, 12, 5), true),    // correção: ignorada
            new LeituraDeKm(106_000, new DateOnly(2026, 10, 6), false),
            new LeituraDeKm(900_000, new DateOnly(2026, 8, 20), true),    // correção: ignorada
            new LeituraDeKm(100_000, new DateOnly(2026, 6, 28), false));

        var p = MaintenancePlanCalculator.Projetar(veiculo, Hoje, KmDiarioPadrao);

        Assert.False(p.MediaEstimada);
        Assert.Equal(60m, p.MediaDiariaKm);
        Assert.Equal(106_000, p.KmBase);                       // base é a leitura real, não a correção
        Assert.Equal(new DateOnly(2026, 10, 6), p.BaseEm);
    }

    [Fact]
    public void Historico_inconsistente_nao_gera_media_negativa()
    {
        var veiculo = Veiculo(100_000, null,
            new LeituraDeKm(100_000, new DateOnly(2026, 10, 6), false),
            new LeituraDeKm(120_000, new DateOnly(2026, 6, 28), false));

        var p = MaintenancePlanCalculator.Projetar(veiculo, Hoje, KmDiarioPadrao);

        Assert.True(p.MediaEstimada);
        Assert.Equal(40m, p.MediaDiariaKm);
        Assert.True(p.KmProjetado >= 100_000);
    }

    [Fact]
    public void O_km_projetado_nunca_fica_abaixo_do_km_atual_do_veiculo()
    {
        // Km atual novo (vindo de um check-in) com leitura antiga no log.
        var veiculo = Veiculo(150_000, null, new LeituraDeKm(100_000, new DateOnly(2026, 12, 5), false));

        var p = MaintenancePlanCalculator.Projetar(veiculo, Hoje, KmDiarioPadrao);

        Assert.Equal(150_000, p.KmProjetado);
    }

    // ───────────────────────── Status do item (RN-30) ─────────────────────────

    [Fact]
    public void Sem_ultima_execucao_o_item_fica_NoRecord_e_sem_previsao()
    {
        // É este estado que vira "não temos registro de troca da correia" no Radar.
        var r = MaintenancePlanCalculator.Calcular(Plano(), Tipo(), Projecao(120_000), Hoje, DueSoonKm, DueSoonDias);

        Assert.Equal(PlanStatus.NoRecord, r.Status);
        Assert.Null(r.NextDueKm);
        Assert.Null(r.NextDueAt);
    }

    [Fact]
    public void Proximo_vencimento_e_ultima_execucao_mais_o_intervalo()
    {
        var plano = Plano(new DateOnly(2026, 3, 10), 100_000);

        var r = MaintenancePlanCalculator.Calcular(plano, Tipo(10_000, 12), Projecao(101_000), Hoje, DueSoonKm, DueSoonDias);

        Assert.Equal(110_000, r.NextDueKm);
        Assert.Equal(new DateOnly(2027, 3, 10), r.NextDueAt);
        Assert.Equal(PlanStatus.Ok, r.Status);
    }

    [Fact]
    public void Vence_por_km_quando_o_km_projetado_alcanca_o_proximo()
    {
        var plano = Plano(new DateOnly(2026, 11, 1), 100_000);

        var r = MaintenancePlanCalculator.Calcular(plano, Tipo(10_000, 12), Projecao(110_000), Hoje, DueSoonKm, DueSoonDias);

        Assert.Equal(PlanStatus.Overdue, r.Status);
    }

    [Fact]
    public void Vence_por_data_mesmo_com_km_baixo()
    {
        // Carro que roda pouco: 2.000 km em um ano, mas o óleo venceu pelo tempo.
        var plano = Plano(new DateOnly(2025, 11, 1), 100_000);

        var r = MaintenancePlanCalculator.Calcular(plano, Tipo(10_000, 12), Projecao(102_000), Hoje, DueSoonKm, DueSoonDias);

        Assert.Equal(PlanStatus.Overdue, r.Status);
        Assert.Equal(new DateOnly(2026, 11, 1), r.NextDueAt);
    }

    [Fact]
    public void DueSoon_quando_falta_pouco_km()
    {
        var plano = Plano(new DateOnly(2026, 11, 1), 100_000);

        // Falta 800 km (≤ MaintenanceDueSoonKm 1000) e ainda falta quase um ano de prazo.
        var r = MaintenancePlanCalculator.Calcular(plano, Tipo(10_000, 12), Projecao(109_200), Hoje, DueSoonKm, DueSoonDias);

        Assert.Equal(PlanStatus.DueSoon, r.Status);
    }

    [Fact]
    public void DueSoon_quando_falta_pouco_tempo()
    {
        // Vence em 20/12/2026: 14 dias (≤ MaintenanceDueSoonDays 30), e o km está longe.
        var plano = Plano(new DateOnly(2025, 12, 20), 100_000);

        var r = MaintenancePlanCalculator.Calcular(plano, Tipo(100_000, 12), Projecao(101_000), Hoje, DueSoonKm, DueSoonDias);

        Assert.Equal(PlanStatus.DueSoon, r.Status);
        Assert.Equal(new DateOnly(2026, 12, 20), r.NextDueAt);
    }

    [Fact]
    public void Item_que_so_vence_por_km_ignora_a_data()
    {
        // Pastilhas de freio: 30.000 km e nenhum prazo (DOMINIO §6).
        var plano = Plano(new DateOnly(2020, 1, 1), 100_000);
        var tipo = Tipo(30_000, null);

        var r = MaintenancePlanCalculator.Calcular(plano, tipo, Projecao(105_000), Hoje, DueSoonKm, DueSoonDias);

        Assert.Null(r.NextDueAt);
        Assert.Equal(130_000, r.NextDueKm);
        Assert.Equal(PlanStatus.Ok, r.Status);
    }

    [Fact]
    public void Item_que_so_vence_por_tempo_ignora_o_km()
    {
        // Fluido de freio: 24 meses e nenhum km (DOMINIO §6).
        var plano = Plano(new DateOnly(2024, 1, 1), 50_000);
        var tipo = Tipo(null, 24);

        var r = MaintenancePlanCalculator.Calcular(plano, tipo, Projecao(400_000), Hoje, DueSoonKm, DueSoonDias);

        Assert.Null(r.NextDueKm);
        Assert.Equal(new DateOnly(2026, 1, 1), r.NextDueAt);
        Assert.Equal(PlanStatus.Overdue, r.Status);
    }

    [Fact]
    public void Sem_km_na_ultima_execucao_o_item_vence_so_por_data()
    {
        // Registro declarado onde o cliente não lembrava o km.
        var plano = Plano(new DateOnly(2026, 11, 20), null);

        var r = MaintenancePlanCalculator.Calcular(plano, Tipo(10_000, 12), Projecao(500_000), Hoje, DueSoonKm, DueSoonDias);

        Assert.Null(r.NextDueKm);
        Assert.Equal(new DateOnly(2027, 11, 20), r.NextDueAt);
        Assert.Equal(PlanStatus.Ok, r.Status);
    }

    [Fact]
    public void Override_do_veiculo_vence_o_intervalo_do_tipo()
    {
        // MAN-02: a oficina encurtou o intervalo deste carro (uso severo).
        var plano = Plano(new DateOnly(2026, 11, 1), 100_000, intervaloKm: 5_000, intervaloMeses: 6);

        var r = MaintenancePlanCalculator.Calcular(plano, Tipo(10_000, 12), Projecao(105_000), Hoje, DueSoonKm, DueSoonDias);

        Assert.Equal(105_000, r.NextDueKm);
        Assert.Equal(new DateOnly(2027, 5, 1), r.NextDueAt);
        Assert.Equal(PlanStatus.Overdue, r.Status);
    }

    [Fact]
    public void Item_adiado_nao_escala_enquanto_o_adiamento_vale()
    {
        var plano = Plano(new DateOnly(2026, 1, 1), 100_000);
        plano.SnoozedUntil = Hoje.AddDays(20);

        var r = MaintenancePlanCalculator.Calcular(plano, Tipo(10_000, 12), Projecao(120_000), Hoje, DueSoonKm, DueSoonDias);

        Assert.Equal(PlanStatus.Ok, r.Status);
        Assert.Equal(110_000, r.NextDueKm);   // o previsto continua visível na tela
    }

    [Fact]
    public void Adiamento_vencido_nao_segura_mais_o_item()
    {
        var plano = Plano(new DateOnly(2026, 1, 1), 100_000);
        plano.SnoozedUntil = Hoje.AddDays(-1);

        var r = MaintenancePlanCalculator.Calcular(plano, Tipo(10_000, 12), Projecao(120_000), Hoje, DueSoonKm, DueSoonDias);

        Assert.Equal(PlanStatus.Overdue, r.Status);
    }

    // ───────────────────────── Aplicabilidade (RN-30) ─────────────────────────

    [Fact]
    public void Tipo_que_exige_correia_dentada_nao_se_aplica_a_quem_nao_tem()
    {
        var correia = Tipo(60_000, 60, correia: true);

        Assert.False(correia.AplicaAoVeiculo(temCorreiaDentada: false, FuelType.Flex));
        Assert.True(correia.AplicaAoVeiculo(temCorreiaDentada: true, FuelType.Flex));
        // Desconhecido (null) entra: é justamente o caso de "não temos registro da correia".
        Assert.True(correia.AplicaAoVeiculo(temCorreiaDentada: null, FuelType.Flex));
    }

    [Fact]
    public void AppliesToFuel_filtra_por_combustivel()
    {
        var velas = Tipo(40_000, 48, combustiveis: MaintenanceSeedDefaults.ComVelas);

        Assert.True(velas.AplicaAoVeiculo(null, FuelType.Flex));
        Assert.False(velas.AplicaAoVeiculo(null, FuelType.Diesel));
        Assert.False(velas.AplicaAoVeiculo(null, FuelType.Electric));
        // Combustível desconhecido não exclui o item.
        Assert.True(velas.AplicaAoVeiculo(null, null));
        // Lista nula = todos.
        Assert.True(Tipo(10_000, 12).AplicaAoVeiculo(null, FuelType.Electric));
    }

    [Fact]
    public void Tipo_inativo_nao_se_aplica_a_ninguem()
    {
        var tipo = Tipo();
        tipo.IsActive = false;

        Assert.False(tipo.AplicaAoVeiculo(null, FuelType.Flex));
    }
}
