using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Radar;

namespace MareAuto.Tests.Radar;

/// <summary>
/// Os 23 sinais de DOMINIO §5.2, um por um (TST-02). É o teste mais importante do módulo: o Radar
/// inteiro é consequência destas regras, e cada uma delas decide se a oficina liga para um cliente.
///
/// O avaliador é função pura, então aqui não há banco: o cenário é montado em memória com
/// <see cref="Cenario"/>, o que deixa cada teste com três linhas e uma afirmação.
/// </summary>
public class RadarSignalEvaluatorTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 7);
    private readonly RadarSignalEvaluator _avaliador = new();

    // ───────────────────────── Crítica ─────────────────────────

    [Fact]
    public void Pastilha_vencida_no_plano_vira_sinal_critico()
    {
        var ctx = new Cenario()
            .ComPlano(MaintenanceTypeCodes.BrakePads, PlanStatus.Overdue, MaintenanceCriticality.Safety)
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.BrakePadsOverdue);
        Assert.Equal(RadarPriority.Critical, sinal.Priority);
        Assert.Equal(nameof(MaintenancePlan), sinal.SourceEntityType);
        Assert.NotNull(sinal.SourceEntityId);
    }

    [Fact]
    public void Pastilha_com_checklist_de_atencao_vira_sinal_mesmo_sem_plano_vencido()
    {
        var ctx = new Cenario()
            .ComPlano(MaintenanceTypeCodes.BrakePads, PlanStatus.Ok, MaintenanceCriticality.Safety)
            .ComChecklist(MaintenanceTypeCodes.BrakePads, ChecklistState.Attention, MaintenanceCriticality.Safety,
                "Pastilhas dianteiras", 1180, Hoje.AddMonths(-2), "Ana")
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.BrakePadsOverdue);
        Assert.Equal(nameof(ChecklistResult), sinal.SourceEntityType);
        Assert.Contains("OS #1180", sinal.Detail);
        Assert.Contains("Ana", sinal.Detail);
    }

    [Fact]
    public void Checklist_de_pastilha_coberto_por_registro_posterior_nao_vira_sinal()
    {
        var ctx = new Cenario()
            .ComPlano(MaintenanceTypeCodes.BrakePads, PlanStatus.Ok, MaintenanceCriticality.Safety)
            .ComChecklist(MaintenanceTypeCodes.BrakePads, ChecklistState.Replace, MaintenanceCriticality.Safety,
                "Pastilhas dianteiras", 1180, Hoje.AddMonths(-4))
            .ComRegistro(MaintenanceTypeCodes.BrakePads, Hoje.AddMonths(-1))
            .Montar();

        Assert.DoesNotContain(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.BrakePadsOverdue);
    }

    [Fact]
    public void Correia_dentada_sem_registro_com_km_alto_vira_sinal_critico()
    {
        var ctx = new Cenario()
            .ComKm(148_000)
            .ComPlano(MaintenanceTypeCodes.TimingBelt, PlanStatus.NoRecord, MaintenanceCriticality.Safety)
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.TimingBeltOverdue);
        Assert.Equal(RadarPriority.Critical, sinal.Priority);
        Assert.Contains("sem registro", sinal.Detail);
    }

    [Fact]
    public void Veiculo_sem_correia_dentada_nao_recebe_o_sinal()
    {
        var ctx = new Cenario()
            .ComKm(148_000)
            .SemCorreiaDentada()
            .ComPlano(MaintenanceTypeCodes.TimingBelt, PlanStatus.Overdue, MaintenanceCriticality.Safety)
            .Montar();

        Assert.DoesNotContain(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.TimingBeltOverdue);
    }

    [Fact]
    public void Fluido_de_freio_sem_registro_exige_duas_os_entregues()
    {
        var comHistorico = new Cenario()
            .ComPlano(MaintenanceTypeCodes.BrakeFluid, PlanStatus.NoRecord, MaintenanceCriticality.Safety)
            .ComOsEntregue(1180, Hoje.AddMonths(-10))
            .ComOsEntregue(1150, Hoje.AddMonths(-20))
            .Montar();

        var semHistorico = new Cenario()
            .ComPlano(MaintenanceTypeCodes.BrakeFluid, PlanStatus.NoRecord, MaintenanceCriticality.Safety)
            .Montar();

        Assert.Contains(_avaliador.Avaliar(comHistorico), s => s.Code == RadarSignalCodes.BrakeFluidOverdue);
        Assert.DoesNotContain(_avaliador.Avaliar(semHistorico), s => s.Code == RadarSignalCodes.BrakeFluidOverdue);
    }

    [Fact]
    public void Pneu_com_twi_no_limite_vira_sinal_critico_mesmo_sem_estado_replace()
    {
        var ctx = new Cenario()
            .ComChecklist(MaintenanceTypeCodes.Tires, ChecklistState.Attention, MaintenanceCriticality.Safety,
                "Pneu dianteiro esquerdo", 1180, Hoje.AddMonths(-1), twiOk: false)
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.TiresWorn);
        Assert.Equal(RadarPriority.Critical, sinal.Priority);
        Assert.Contains("TWI", sinal.Label);
    }

    [Fact]
    public void Item_de_seguranca_recusado_ha_mais_de_30_dias_vira_sinal_critico()
    {
        var ctx = new Cenario()
            .ComRecusa(Urgency.Safety, "Pastilhas dianteiras", Hoje.AddDays(-45), MaintenanceTypeCodes.BrakePads)
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.SafetyItemRejected);
        Assert.Equal(RadarPriority.Critical, sinal.Priority);
        Assert.Equal(nameof(QuoteItem), sinal.SourceEntityType);
    }

    [Fact]
    public void Recusa_de_menos_de_30_dias_ainda_nao_vira_sinal()
    {
        var ctx = new Cenario()
            .ComRecusa(Urgency.Safety, "Pastilhas dianteiras", Hoje.AddDays(-10), MaintenanceTypeCodes.BrakePads)
            .Montar();

        Assert.DoesNotContain(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.SafetyItemRejected);
    }

    [Fact]
    public void Recusa_coberta_por_servico_posterior_nao_vira_sinal()
    {
        var ctx = new Cenario()
            .ComRecusa(Urgency.Safety, "Pastilhas dianteiras", Hoje.AddDays(-60), MaintenanceTypeCodes.BrakePads)
            .ComRegistro(MaintenanceTypeCodes.BrakePads, Hoje.AddDays(-20))
            .Montar();

        Assert.DoesNotContain(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.SafetyItemRejected);
    }

    [Fact]
    public void Checklist_de_seguranca_para_trocar_vira_sinal_proprio()
    {
        var ctx = new Cenario()
            .ComChecklist(MaintenanceTypeCodes.Shocks, ChecklistState.Replace, MaintenanceCriticality.Safety,
                "Amortecedor traseiro", 1190, Hoje.AddMonths(-1))
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.SafetyChecklistReplace);
        Assert.Equal(RadarPriority.Critical, sinal.Priority);
        Assert.Contains("Amortecedor", sinal.Label);
    }

    // ───────────────────────── Alta ─────────────────────────

    [Fact]
    public void Oleo_vencido_vira_sinal_alto_com_a_data_no_rotulo()
    {
        var ctx = new Cenario()
            .ComPlano(MaintenanceTypeCodes.OilChange, PlanStatus.Overdue, MaintenanceCriticality.Engine,
                ultimaEm: Hoje.AddMonths(-13), ultimoKm: 136_500)
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.OilOverdue);
        Assert.Equal(RadarPriority.High, sinal.Priority);
        Assert.Contains("Último óleo", sinal.Label);
        Assert.True(sinal.Label.Length <= RadarSignal.TamanhoDoRotulo);
    }

    [Fact]
    public void Filtros_vencidos_juntam_num_sinal_so()
    {
        var ctx = new Cenario()
            .ComPlano(MaintenanceTypeCodes.AirFilter, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .ComPlano(MaintenanceTypeCodes.FuelFilter, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.FiltersOverdue);
        Assert.Contains("2 filtros", sinal.Label);
    }

    [Fact]
    public void Velas_nao_viram_sinal_em_veiculo_diesel()
    {
        var flex = new Cenario()
            .ComPlano(MaintenanceTypeCodes.SparkPlugs, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .Montar();

        var diesel = new Cenario()
            .ComCombustivel(FuelType.Diesel)
            .ComPlano(MaintenanceTypeCodes.SparkPlugs, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .Montar();

        Assert.Contains(_avaliador.Avaliar(flex), s => s.Code == RadarSignalCodes.SparkPlugsOverdue);
        Assert.DoesNotContain(_avaliador.Avaliar(diesel), s => s.Code == RadarSignalCodes.SparkPlugsOverdue);
    }

    [Fact]
    public void Bateria_com_mais_de_36_meses_vira_sinal()
    {
        var ctx = new Cenario()
            .ComPlano(MaintenanceTypeCodes.Battery, PlanStatus.Ok, MaintenanceCriticality.Engine,
                ultimaEm: Hoje.AddMonths(-40))
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.BatteryAging);
        Assert.Equal(RadarPriority.High, sinal.Priority);
        Assert.Contains("40 meses", sinal.Label);
    }

    [Fact]
    public void Revisao_geral_vencida_nao_vira_sinal_se_houve_os_no_intervalo()
    {
        var semOs = new Cenario()
            .ComPlano(MaintenanceTypeCodes.GeneralInspection, PlanStatus.Overdue, MaintenanceCriticality.Engine,
                ultimaEm: Hoje.AddMonths(-20))
            .Montar();

        var comOsRecente = new Cenario()
            .ComPlano(MaintenanceTypeCodes.GeneralInspection, PlanStatus.Overdue, MaintenanceCriticality.Engine,
                ultimaEm: Hoje.AddMonths(-20))
            .ComOsEntregue(1200, Hoje.AddMonths(-2))
            .Montar();

        Assert.Contains(_avaliador.Avaliar(semOs), s => s.Code == RadarSignalCodes.GeneralInspectionOverdue);
        Assert.DoesNotContain(_avaliador.Avaliar(comOsRecente), s => s.Code == RadarSignalCodes.GeneralInspectionOverdue);
    }

    [Fact]
    public void Item_recomendado_recusado_vira_sinal_alto()
    {
        var ctx = new Cenario()
            .ComRecusa(Urgency.Recommended, "Troca de velas", Hoje.AddDays(-40), MaintenanceTypeCodes.SparkPlugs)
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.RecommendedItemRejected);
        Assert.Equal(RadarPriority.High, sinal.Priority);
    }

    [Fact]
    public void Cliente_com_duas_os_e_sem_visita_ha_mais_de_um_ano_vira_reativacao()
    {
        var ctx = new Cenario()
            .ComOsEntregue(1100, Hoje.AddMonths(-14))
            .ComOsEntregue(1050, Hoje.AddMonths(-26))
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.CustomerReactivation);
        Assert.Equal(RadarPriority.High, sinal.Priority);
        Assert.Contains("Sem visita", sinal.Label);
    }

    // ───────────────────────── Média ─────────────────────────

    [Fact]
    public void Plano_perto_de_vencer_vira_sinal_medio()
    {
        var ctx = new Cenario()
            .ComPlano(MaintenanceTypeCodes.OilChange, PlanStatus.DueSoon, MaintenanceCriticality.Engine)
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.PlanDueSoon);
        Assert.Equal(RadarPriority.Medium, sinal.Priority);
    }

    [Fact]
    public void Alinhamento_balanceamento_ou_rodizio_vencidos_viram_um_sinal()
    {
        var ctx = new Cenario()
            .ComPlano(MaintenanceTypeCodes.Balancing, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .Montar();

        Assert.Contains(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.AlignmentOverdue);
    }

    [Fact]
    public void Arrefecimento_vencido_vira_sinal_medio()
    {
        var ctx = new Cenario()
            .ComPlano(MaintenanceTypeCodes.Coolant, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .Montar();

        Assert.Contains(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.CoolantOverdue);
    }

    [Fact]
    public void Cambio_vencido_so_vale_para_automatico_ou_cvt()
    {
        var automatico = new Cenario()
            .ComCambio(Transmission.Automatic)
            .ComPlano(MaintenanceTypeCodes.TransmissionFluid, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .Montar();

        var manual = new Cenario()
            .ComCambio(Transmission.Manual)
            .ComPlano(MaintenanceTypeCodes.TransmissionFluid, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .Montar();

        Assert.Contains(_avaliador.Avaliar(automatico), s => s.Code == RadarSignalCodes.TransmissionFluidOverdue);
        Assert.DoesNotContain(_avaliador.Avaliar(manual), s => s.Code == RadarSignalCodes.TransmissionFluidOverdue);
    }

    [Fact]
    public void Sem_registro_com_km_dobrado_vira_sinal_limitado_a_dois()
    {
        var ctx = new Cenario()
            .ComKm(148_000)
            .ComPlano(MaintenanceTypeCodes.AccessoryBelt, PlanStatus.NoRecord, MaintenanceCriticality.Engine, intervaloKm: 60_000)
            .ComPlano(MaintenanceTypeCodes.SparkPlugs, PlanStatus.NoRecord, MaintenanceCriticality.Engine, intervaloKm: 40_000)
            .ComPlano(MaintenanceTypeCodes.CabinFilter, PlanStatus.NoRecord, MaintenanceCriticality.Comfort, intervaloKm: 10_000)
            .Montar();

        var sinais = _avaliador.Avaliar(ctx).Where(s => s.Code == RadarSignalCodes.NoRecordHighKm).ToList();
        Assert.Equal(RadarSignalEvaluator.MaximoSemRegistroAltoKm, sinais.Count);
        Assert.All(sinais, s => Assert.StartsWith("Sem registro de", s.Label));
    }

    [Fact]
    public void Garantia_vencendo_em_menos_de_15_dias_vira_sinal()
    {
        var ctx = new Cenario()
            .ComGarantia("Troca das pastilhas", 12)
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.WarrantyExpiring);
        Assert.Contains("12 dias", sinal.Label);
        Assert.Equal(nameof(ServiceWarranty), sinal.SourceEntityType);
    }

    [Fact]
    public void Sazonal_de_chuva_vale_em_dezembro_para_palhetas()
    {
        var ctx = new Cenario()
            .ComPlano(MaintenanceTypeCodes.Wipers, PlanStatus.Ok, MaintenanceCriticality.Comfort,
                ultimaEm: Hoje.AddMonths(-14))
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.Seasonal);
        Assert.Contains("Palhetas", sinal.Label);
    }

    [Fact]
    public void Sazonal_de_gnv_cobra_inspecao_anual_do_cilindro()
    {
        var ctx = new Cenario()
            .ComCombustivel(FuelType.Cng)
            .ComPlano(MaintenanceTypeCodes.CngInspection, PlanStatus.Ok, MaintenanceCriticality.Safety,
                ultimaEm: Hoje.AddMonths(-18))
            .Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.Seasonal);
        Assert.Contains("GNV", sinal.Label);
    }

    // ───────────────────────── Baixa ─────────────────────────

    [Fact]
    public void Toque_de_relacionamento_so_aparece_quando_nao_ha_nenhum_outro_sinal()
    {
        var soRelacionamento = new Cenario()
            .ComUltimoContato(Hoje.AddMonths(-9))
            .SemKmParado()
            .Montar();

        var comOleoVencido = new Cenario()
            .ComUltimoContato(Hoje.AddMonths(-9))
            .SemKmParado()
            .ComPlano(MaintenanceTypeCodes.OilChange, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .Montar();

        Assert.Contains(_avaliador.Avaliar(soRelacionamento), s => s.Code == RadarSignalCodes.RelationshipTouch);
        Assert.DoesNotContain(_avaliador.Avaliar(comOleoVencido), s => s.Code == RadarSignalCodes.RelationshipTouch);
    }

    [Fact]
    public void Km_parado_ha_mais_de_seis_meses_vira_sinal_baixo()
    {
        var ctx = new Cenario().ComKmAtualizadoEm(Hoje.AddMonths(-8)).Montar();

        var sinal = Assert.Single(_avaliador.Avaliar(ctx), s => s.Code == RadarSignalCodes.MileageStale);
        Assert.Equal(RadarPriority.Low, sinal.Priority);
        Assert.Equal(nameof(Vehicle), sinal.SourceEntityType);
    }

    [Fact]
    public void Pedido_de_avaliacao_exige_nota_alta_e_google_configurado()
    {
        var comGoogle = new Cenario().ComNps(10, pendente: true, google: true).SemKmParado().Montar();
        var semGoogle = new Cenario().ComNps(10, pendente: true, google: false).SemKmParado().Montar();

        Assert.Contains(_avaliador.Avaliar(comGoogle), s => s.Code == RadarSignalCodes.ReviewRequest);
        Assert.DoesNotContain(_avaliador.Avaliar(semGoogle), s => s.Code == RadarSignalCodes.ReviewRequest);
    }

    // ───────────────────────── Regras gerais ─────────────────────────

    [Fact]
    public void Veiculo_sem_nenhum_sinal_devolve_lista_vazia()
    {
        var ctx = new Cenario().SemKmParado().Montar();
        Assert.Empty(_avaliador.Avaliar(ctx));
    }

    [Fact]
    public void Sinal_descartado_por_nao_se_aplica_nao_volta_mas_os_outros_ficam()
    {
        var ctx = new Cenario()
            .ComPlano(MaintenanceTypeCodes.OilChange, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .ComPlano(MaintenanceTypeCodes.Coolant, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .ComSinalDescartado(RadarSignalCodes.OilOverdue)
            .Montar();

        var sinais = _avaliador.Avaliar(ctx);
        Assert.DoesNotContain(sinais, s => s.Code == RadarSignalCodes.OilOverdue);
        Assert.Contains(sinais, s => s.Code == RadarSignalCodes.CoolantOverdue);
    }

    [Fact]
    public void Sinais_saem_ordenados_por_faixa_e_limitados_ao_teto()
    {
        var ctx = new Cenario()
            .ComKm(148_000)
            .ComPlano(MaintenanceTypeCodes.OilChange, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .ComPlano(MaintenanceTypeCodes.Coolant, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .ComPlano(MaintenanceTypeCodes.BrakePads, PlanStatus.Overdue, MaintenanceCriticality.Safety)
            .ComPlano(MaintenanceTypeCodes.AirFilter, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .ComPlano(MaintenanceTypeCodes.Alignment, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .ComPlano(MaintenanceTypeCodes.Battery, PlanStatus.Ok, MaintenanceCriticality.Engine, ultimaEm: Hoje.AddMonths(-48))
            .ComPlano(MaintenanceTypeCodes.GeneralInspection, PlanStatus.Overdue, MaintenanceCriticality.Engine, ultimaEm: Hoje.AddMonths(-30))
            .ComGarantia("Freios", 10)
            .Montar();

        var sinais = _avaliador.Avaliar(ctx);

        Assert.True(sinais.Count <= RadarSignalEvaluator.MaximoDeSinais);
        Assert.Equal(RadarPriority.Critical, sinais[0].Priority);
        // A faixa nunca retrocede ao longo da lista.
        for (var i = 1; i < sinais.Count; i++)
            Assert.True(sinais[i].Priority >= sinais[i - 1].Priority);
    }

    [Fact]
    public void Faixa_da_sugestao_e_a_maior_entre_os_sinais()
    {
        var ctx = new Cenario()
            .ComPlano(MaintenanceTypeCodes.OilChange, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .ComPlano(MaintenanceTypeCodes.BrakePads, PlanStatus.Overdue, MaintenanceCriticality.Safety)
            .Montar();

        Assert.Equal(RadarPriority.Critical, RadarSignal.MaiorFaixa(_avaliador.Avaliar(ctx)));
    }

    [Fact]
    public void Todo_sinal_tem_rotulo_curto_e_origem()
    {
        var ctx = new Cenario()
            .ComKm(160_000)
            .ComPlano(MaintenanceTypeCodes.OilChange, PlanStatus.Overdue, MaintenanceCriticality.Engine)
            .ComPlano(MaintenanceTypeCodes.BrakePads, PlanStatus.Overdue, MaintenanceCriticality.Safety)
            .ComGarantia("Freios", 5)
            .Montar();

        foreach (var sinal in _avaliador.Avaliar(ctx))
        {
            Assert.False(string.IsNullOrWhiteSpace(sinal.Label));
            Assert.True(sinal.Label.Length <= RadarSignal.TamanhoDoRotulo, $"{sinal.Code}: rótulo com {sinal.Label.Length} caracteres");
            Assert.False(string.IsNullOrWhiteSpace(sinal.SourceEntityType));
        }
    }

    /// <summary>
    /// Montador de cenário: um veículo, um cliente e só os fatos que o teste precisa. O padrão é um
    /// carro "limpo" (nada vencido, km recente), então cada teste acrescenta UM fato e afirma UM sinal.
    /// </summary>
    private sealed class Cenario
    {
        private readonly List<RadarPlanoDoVeiculo> _planos = [];
        private readonly List<RadarChecklistDoVeiculo> _checklists = [];
        private readonly List<RadarItemRecusado> _recusados = [];
        private readonly List<RadarGarantiaDoVeiculo> _garantias = [];
        private readonly List<RadarRegistroDeManutencao> _registros = [];
        private readonly List<RadarOsEntregue> _ordens = [];
        private readonly HashSet<string> _descartados = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Guid> _tipos = new(StringComparer.Ordinal);

        private int _km = 146_900;
        private DateOnly? _kmAtualizadoEm = Hoje.AddDays(-10);
        private FuelType _combustivel = FuelType.Flex;
        private Transmission? _cambio = Transmission.Automatic;
        private bool? _correiaDentada;
        private DateOnly? _ultimoContato = Hoje.AddDays(-20);
        private short? _nps;
        private bool _avaliacaoPendente;
        private bool _google;

        private Guid TipoDe(string codigo) =>
            _tipos.TryGetValue(codigo, out var id) ? id : _tipos[codigo] = Guid.CreateVersion7();

        public Cenario ComKm(int km) { _km = km; return this; }

        public Cenario ComKmAtualizadoEm(DateOnly data) { _kmAtualizadoEm = data; return this; }

        public Cenario SemKmParado() { _kmAtualizadoEm = Hoje.AddDays(-5); return this; }

        public Cenario ComCombustivel(FuelType combustivel) { _combustivel = combustivel; return this; }

        public Cenario ComCambio(Transmission cambio) { _cambio = cambio; return this; }

        public Cenario SemCorreiaDentada() { _correiaDentada = false; return this; }

        public Cenario ComUltimoContato(DateOnly data) { _ultimoContato = data; return this; }

        public Cenario ComNps(short nota, bool pendente, bool google)
        {
            _nps = nota;
            _avaliacaoPendente = pendente;
            _google = google;
            return this;
        }

        public Cenario ComSinalDescartado(string codigo) { _descartados.Add(codigo); return this; }

        public Cenario ComPlano(string codigo, PlanStatus status, MaintenanceCriticality criticidade,
            DateOnly? ultimaEm = null, int? ultimoKm = null, int? intervaloKm = 10_000)
        {
            DateOnly? ultima = status == PlanStatus.NoRecord ? null : ultimaEm ?? Hoje.AddMonths(-13);
            int? km = status == PlanStatus.NoRecord ? null : ultimoKm ?? 136_500;

            _planos.Add(new RadarPlanoDoVeiculo(Guid.CreateVersion7(), TipoDe(codigo), codigo,
                NomeDoTipo(codigo), criticidade, status, ultima, km,
                km is null ? null : km + intervaloKm, ultima?.AddMonths(12), intervaloKm, 12));
            return this;
        }

        public Cenario ComChecklist(string codigo, ChecklistState estado, MaintenanceCriticality criticidade,
            string rotulo, int osNumero, DateOnly data, string? autor = null, bool? twiOk = null)
        {
            _checklists.Add(new RadarChecklistDoVeiculo(Guid.CreateVersion7(), TipoDe(codigo), codigo, criticidade,
                rotulo, estado, twiOk, Guid.CreateVersion7(), osNumero, data, autor));
            return this;
        }

        public Cenario ComRecusa(Urgency urgencia, string descricao, DateOnly data, string codigoDoTipo)
        {
            _recusados.Add(new RadarItemRecusado(Guid.CreateVersion7(), TipoDe(codigoDoTipo), descricao, urgencia,
                ApprovalStatus.Rejected, Guid.CreateVersion7(), 1180, data, null));
            return this;
        }

        public Cenario ComGarantia(string descricao, int diasParaVencer)
        {
            _garantias.Add(new RadarGarantiaDoVeiculo(Guid.CreateVersion7(), descricao,
                Hoje.AddDays(diasParaVencer), diasParaVencer));
            return this;
        }

        public Cenario ComRegistro(string codigo, DateOnly data)
        {
            _registros.Add(new RadarRegistroDeManutencao(TipoDe(codigo), data, _km));
            return this;
        }

        public Cenario ComOsEntregue(int numero, DateOnly data)
        {
            _ordens.Add(new RadarOsEntregue(Guid.CreateVersion7(), numero, data, _km));
            return this;
        }

        public RadarVeiculoContexto Montar()
        {
            var veiculo = new Vehicle
            {
                Id = Guid.CreateVersion7(),
                CustomerId = Guid.CreateVersion7(),
                Brand = "Honda",
                Model = "Civic Sed. LXL 1.8 Flex",
                ModelFamily = "Civic",
                ModelYear = 2008,
                FuelType = _combustivel,
                Transmission = _cambio,
                HasTimingBelt = _correiaDentada,
                CurrentMileage = _km,
                MileageUpdatedAt = _kmAtualizadoEm?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                Status = VehicleStatus.Active,
                Plate = "ABC1D23",
                PlateFormat = PlateFormat.Mercosul,
            };

            var cliente = new Customer
            {
                Id = veiculo.CustomerId,
                Name = "Sidney Mota",
                Phone = "5585988887777",
                PhoneIsWhatsApp = true,
                WhatsAppMarketingAllowed = true,
                IsActive = true,
            };

            return new RadarVeiculoContexto(veiculo, cliente, Hoje, _km, KmEstimado: false,
                _planos, _checklists, _recusados, _garantias, _registros, _ordens,
                _ultimoContato, _nps, _avaliacaoPendente, _google, 0, _descartados,
                new TenantSettings { GoogleReviewUrl = _google ? "https://g.page/mare" : null });
        }

        private static string NomeDoTipo(string codigo) => codigo switch
        {
            MaintenanceTypeCodes.OilChange => "Troca de óleo e filtro",
            MaintenanceTypeCodes.BrakePads => "Pastilhas de freio",
            MaintenanceTypeCodes.TimingBelt => "Correia dentada",
            MaintenanceTypeCodes.BrakeFluid => "Fluido de freio",
            MaintenanceTypeCodes.AirFilter => "Filtro de ar",
            MaintenanceTypeCodes.FuelFilter => "Filtro de combustível",
            MaintenanceTypeCodes.CabinFilter => "Filtro da cabine",
            MaintenanceTypeCodes.SparkPlugs => "Velas de ignição",
            MaintenanceTypeCodes.Battery => "Bateria",
            MaintenanceTypeCodes.GeneralInspection => "Revisão geral",
            MaintenanceTypeCodes.Alignment => "Alinhamento",
            MaintenanceTypeCodes.Balancing => "Balanceamento",
            MaintenanceTypeCodes.Coolant => "Fluido de arrefecimento",
            MaintenanceTypeCodes.TransmissionFluid => "Óleo do câmbio",
            MaintenanceTypeCodes.AccessoryBelt => "Correia de acessórios",
            MaintenanceTypeCodes.Wipers => "Palhetas do limpador",
            MaintenanceTypeCodes.AcService => "Revisão do ar-condicionado",
            MaintenanceTypeCodes.CngInspection => "Inspeção do cilindro de GNV",
            MaintenanceTypeCodes.Tires => "Pneus",
            MaintenanceTypeCodes.Shocks => "Amortecedores",
            _ => codigo,
        };
    }
}
