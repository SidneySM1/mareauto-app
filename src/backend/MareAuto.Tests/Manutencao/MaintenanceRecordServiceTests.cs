using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Maintenance;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Manutencao;

/// <summary>
/// Caminho completo contra o banco (SQLite em memória): registro declarado e entrega de OS criam
/// <c>MaintenanceRecord</c>, o plano nasce/atualiza com a última execução e o status sai certo
/// (MAN-02, MAN-03, RN-29, RN-30). O <c>Vehicle</c> é de outro módulo, então entra pela porta
/// <see cref="IVehicleMaintenanceData"/> — aqui com um dublê.
/// </summary>
public sealed class MaintenanceRecordServiceTests : IDisposable
{
    private sealed class TenantFake : ICurrentTenant
    {
        public Guid? TenantId { get; set; }
        public Guid? BranchId { get; set; }
        public Guid? UserId { get; set; }
        public string? Role { get; set; }
        public string? UserName { get; set; }
        public string? Email { get; set; }
        public bool IsAuthenticated => UserId is not null;
    }

    /// <summary>Dublê da porta do módulo veiculos: km atual, correia, combustível e leituras.</summary>
    private sealed class VeiculosFake : IVehicleMaintenanceData
    {
        public Dictionary<Guid, VehicleMaintenanceSnapshot> Veiculos { get; } = new();

        public Task<VehicleMaintenanceSnapshot?> ObterAsync(Guid tenantId, Guid vehicleId, CancellationToken ct) =>
            Task.FromResult(Veiculos.TryGetValue(vehicleId, out var v) ? v : null);

        public Task<IReadOnlyList<Guid>> ListarAtivosAsync(Guid tenantId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>(Veiculos.Keys.ToList());

        public Task<IReadOnlyDictionary<Guid, VehicleMaintenanceResumo>> ResumosAsync(
            Guid tenantId, IReadOnlyCollection<Guid> vehicleIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, VehicleMaintenanceResumo>>(
                Veiculos.Where(kv => vehicleIds.Contains(kv.Key))
                    .ToDictionary(kv => kv.Key, kv => new VehicleMaintenanceResumo(kv.Key, "ABC1D23", "Honda", "Civic", 2012, kv.Value.CurrentMileage)));
    }

    /// <summary>Relógio fixo: o status depende de "hoje".</summary>
    private sealed class RelogioFixo(DateTime agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(agora, TimeSpan.Zero);
    }

    private static readonly DateTime AgoraUtc = new(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Hoje = DateOnly.FromDateTime(AgoraUtc);

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();
    private readonly VeiculosFake _veiculos = new();
    private readonly Guid _tenantId = Guid.CreateVersion7();
    private readonly Guid _outroTenant = Guid.CreateVersion7();
    private readonly Guid _veiculoId = Guid.CreateVersion7();

    public MaintenanceRecordServiceTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();

        using var db = Novo();
        db.Database.EnsureCreated();

        db.Tenants.Add(new Tenant { Id = _tenantId, Name = "Oficina do Zé", Slug = "ze" });
        db.Tenants.Add(new Tenant { Id = _outroTenant, Name = "Outra", Slug = "outra" });
        db.TenantSettings.Add(new TenantSettings { TenantId = _tenantId });
        db.MaintenanceTypes.AddRange(MaintenanceSeedDefaults.Faltantes(_tenantId, []));
        db.MaintenanceTypes.AddRange(MaintenanceSeedDefaults.Faltantes(_outroTenant, []));
        db.SaveChanges();

        // Carro flex, com correia dentada, 100.000 km, uma leitura só (projeção cai nos 40 km/dia).
        _veiculos.Veiculos[_veiculoId] = new VehicleMaintenanceSnapshot(
            _veiculoId, 100_000, AgoraUtc.AddDays(-10), true, FuelType.Flex,
            [new LeituraDeKm(100_000, Hoje.AddDays(-10), false)]);
    }

    private AppDbContext Novo()
    {
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options;
        return new AppDbContext(opt, _tenant);
    }

    private (AppDbContext Db, MaintenancePlanCalculator Calculadora, MaintenanceRecordService Registros) Servicos()
    {
        _tenant.TenantId = _tenantId;
        var db = Novo();
        var calculadora = new MaintenancePlanCalculator(db, _veiculos, new RelogioFixo(AgoraUtc));
        return (db, calculadora, new MaintenanceRecordService(db, calculadora));
    }

    private static Guid TipoId(AppDbContext db, Guid tenantId, string codigo) =>
        db.MaintenanceTypes.IgnoreQueryFilters().Single(t => t.TenantId == tenantId && t.Code == codigo).Id;

    // ───────────────────────── Registro declarado ─────────────────────────

    [Fact]
    public async Task Registro_declarado_cria_o_plano_com_a_ultima_execucao()
    {
        var (db, _, registros) = Servicos();
        var oleo = TipoId(db, _tenantId, MaintenanceTypeCodes.OilChange);

        await registros.RegistrarAsync(_tenantId, _veiculoId, oleo, Hoje.AddMonths(-2), 96_000,
            RecordSource.Declared, realizadoPor: "Oficina do vizinho");

        var plano = db.MaintenancePlans.IgnoreQueryFilters()
            .Single(p => p.VehicleId == _veiculoId && p.MaintenanceTypeId == oleo);

        Assert.Equal(Hoje.AddMonths(-2), plano.LastDoneAt);
        Assert.Equal(96_000, plano.LastDoneKm);
        Assert.Equal(LastSource.Declared, plano.LastSource);
        Assert.Equal(106_000, plano.NextDueKm);                       // 96.000 + 10.000
        Assert.Equal(Hoje.AddMonths(-2).AddMonths(12), plano.NextDueAt);
        Assert.Equal(PlanStatus.Ok, plano.Status);                    // projetado 100.400, falta 5.600 km
    }

    [Fact]
    public async Task Registro_antigo_deixa_o_item_vencido()
    {
        var (db, _, registros) = Servicos();
        var oleo = TipoId(db, _tenantId, MaintenanceTypeCodes.OilChange);

        await registros.RegistrarAsync(_tenantId, _veiculoId, oleo, Hoje.AddMonths(-14), 88_000);

        var plano = db.MaintenancePlans.IgnoreQueryFilters().Single(p => p.MaintenanceTypeId == oleo);

        // Venceu nas duas dimensões: 98.000 km (projetado 100.400) e 12 meses.
        Assert.Equal(PlanStatus.Overdue, plano.Status);
    }

    [Fact]
    public async Task Varios_tipos_de_uma_vez_viram_um_registro_cada()
    {
        var (db, _, registros) = Servicos();
        var oleo = TipoId(db, _tenantId, MaintenanceTypeCodes.OilChange);
        var filtro = TipoId(db, _tenantId, MaintenanceTypeCodes.OilFilter);

        var criados = await registros.RegistrarVariosAsync(_tenantId, _veiculoId, [oleo, filtro, oleo],
            Hoje.AddDays(-5), 99_800);

        Assert.Equal(2, criados.Count);
        Assert.Equal(2, db.MaintenanceRecords.IgnoreQueryFilters().Count(r => r.VehicleId == _veiculoId));
    }

    [Fact]
    public async Task Tipo_de_outro_tenant_e_ignorado()
    {
        var (db, _, registros) = Servicos();
        var oleoDoOutro = TipoId(db, _outroTenant, MaintenanceTypeCodes.OilChange);

        var criados = await registros.RegistrarVariosAsync(_tenantId, _veiculoId, [oleoDoOutro],
            Hoje, 100_000);

        Assert.Empty(criados);
    }

    // ───────────────────────── Entrega da OS (RN-29) ─────────────────────────

    [Fact]
    public async Task Entrega_de_OS_registra_cada_item_executado_e_atualiza_o_plano()
    {
        var (db, _, registros) = Servicos();
        var oleo = TipoId(db, _tenantId, MaintenanceTypeCodes.OilChange);
        var filtro = TipoId(db, _tenantId, MaintenanceTypeCodes.OilFilter);
        var osId = Guid.CreateVersion7();

        var criados = await registros.RegistrarEntregaDeOsAsync(
            _tenantId, _veiculoId, osId, Hoje, kmDeSaida: 100_400,
            [new ItemDeManutencaoExecutado(oleo, Guid.CreateVersion7(), "Troca de óleo 5W30"),
             new ItemDeManutencaoExecutado(filtro, Guid.CreateVersion7(), "Filtro de óleo")]);

        Assert.Equal(2, criados.Count);
        Assert.All(criados, r =>
        {
            Assert.Equal(RecordSource.ServiceOrder, r.Source);
            Assert.Equal(osId, r.ServiceOrderId);
            Assert.Equal(100_400, r.Mileage);
        });

        var plano = db.MaintenancePlans.IgnoreQueryFilters().Single(p => p.MaintenanceTypeId == oleo);
        Assert.Equal(LastSource.ServiceOrder, plano.LastSource);
        Assert.Equal(100_400, plano.LastDoneKm);
        Assert.Equal(110_400, plano.NextDueKm);
        Assert.Equal(PlanStatus.Ok, plano.Status);
    }

    [Fact]
    public async Task Reprocessar_a_mesma_entrega_nao_duplica_registro()
    {
        var (db, _, registros) = Servicos();
        var oleo = TipoId(db, _tenantId, MaintenanceTypeCodes.OilChange);
        var osId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        var itens = new[] { new ItemDeManutencaoExecutado(oleo, itemId, "Troca de óleo") };

        await registros.RegistrarEntregaDeOsAsync(_tenantId, _veiculoId, osId, Hoje, 100_400, itens);
        var segunda = await registros.RegistrarEntregaDeOsAsync(_tenantId, _veiculoId, osId, Hoje, 100_400, itens);

        Assert.Empty(segunda);
        Assert.Equal(1, db.MaintenanceRecords.IgnoreQueryFilters().Count(r => r.ServiceOrderId == osId));
    }

    // ───────────────────────── Recálculo do plano ─────────────────────────

    [Fact]
    public async Task Recalculo_cria_um_plano_por_tipo_aplicavel_e_marca_os_sem_registro()
    {
        var (db, calculadora, _) = Servicos();

        var r = await calculadora.RecalcularVeiculoAsync(_tenantId, _veiculoId);

        var planos = db.MaintenancePlans.IgnoreQueryFilters().Where(p => p.VehicleId == _veiculoId).ToList();
        Assert.Equal(r.Criados, planos.Count);
        Assert.All(planos, p => Assert.Equal(PlanStatus.NoRecord, p.Status));

        // Carro flex: o cilindro de GNV não entra; a correia dentada entra (HasTimingBelt=true).
        var tipoIds = planos.Select(p => p.MaintenanceTypeId).ToList();
        var codigos = db.MaintenanceTypes.IgnoreQueryFilters().Where(t => tipoIds.Contains(t.Id)).Select(t => t.Code).ToList();
        Assert.Contains(MaintenanceTypeCodes.TimingBelt, codigos);
        Assert.DoesNotContain(MaintenanceTypeCodes.CngInspection, codigos);
    }

    [Fact]
    public async Task Veiculo_sem_correia_dentada_nao_recebe_plano_de_correia()
    {
        var semCorreia = Guid.CreateVersion7();
        _veiculos.Veiculos[semCorreia] = new VehicleMaintenanceSnapshot(
            semCorreia, 50_000, AgoraUtc, false, FuelType.Diesel, []);

        var (db, calculadora, _) = Servicos();
        await calculadora.RecalcularVeiculoAsync(_tenantId, semCorreia);

        var tipoIds = db.MaintenancePlans.IgnoreQueryFilters().Where(p => p.VehicleId == semCorreia).Select(p => p.MaintenanceTypeId).ToList();
        var codigos = db.MaintenanceTypes.IgnoreQueryFilters().Where(t => tipoIds.Contains(t.Id)).Select(t => t.Code).ToList();

        Assert.DoesNotContain(MaintenanceTypeCodes.TimingBelt, codigos);
        Assert.DoesNotContain(MaintenanceTypeCodes.SparkPlugs, codigos);   // Diesel não tem vela
        Assert.Contains(MaintenanceTypeCodes.OilChange, codigos);
    }

    [Fact]
    public async Task Recalcular_e_idempotente()
    {
        var (db, calculadora, _) = Servicos();

        var primeira = await calculadora.RecalcularVeiculoAsync(_tenantId, _veiculoId);
        var segunda = await calculadora.RecalcularVeiculoAsync(_tenantId, _veiculoId);

        Assert.Equal(0, segunda.Criados);
        Assert.Equal(primeira.Criados, segunda.Atualizados);
        Assert.Equal(primeira.Criados, db.MaintenancePlans.IgnoreQueryFilters().Count(p => p.VehicleId == _veiculoId));
    }

    [Fact]
    public async Task Sem_o_modulo_veiculos_o_plano_segue_pelos_registros()
    {
        // Porta devolve null (tabela auto.vehicles ainda não existe): nada quebra e o item vence por data.
        var desconhecido = Guid.CreateVersion7();
        var (db, _, registros) = Servicos();
        var fluido = TipoId(db, _tenantId, MaintenanceTypeCodes.BrakeFluid);

        await registros.RegistrarAsync(_tenantId, desconhecido, fluido, Hoje.AddMonths(-30), null);

        var plano = db.MaintenancePlans.IgnoreQueryFilters().Single(p => p.VehicleId == desconhecido && p.MaintenanceTypeId == fluido);
        Assert.Equal(PlanStatus.Overdue, plano.Status);                    // 24 meses de intervalo
        Assert.Equal(Hoje.AddMonths(-30).AddMonths(24), plano.NextDueAt);
    }

    [Fact]
    public async Task Recalculo_do_tenant_passa_por_todos_os_veiculos()
    {
        var outro = Guid.CreateVersion7();
        _veiculos.Veiculos[outro] = new VehicleMaintenanceSnapshot(outro, 20_000, AgoraUtc, null, FuelType.Gasoline, []);

        var (db, calculadora, _) = Servicos();
        var veiculos = await calculadora.RecalcularTenantAsync(_tenantId);

        Assert.Equal(2, veiculos);
        Assert.True(db.MaintenancePlans.IgnoreQueryFilters().Count(p => p.VehicleId == outro) > 0);
    }

    [Fact]
    public async Task O_plano_de_um_tenant_nao_aparece_no_outro()
    {
        var (db, _, registros) = Servicos();
        var oleo = TipoId(db, _tenantId, MaintenanceTypeCodes.OilChange);
        await registros.RegistrarAsync(_tenantId, _veiculoId, oleo, Hoje, 100_000);

        _tenant.TenantId = _outroTenant;
        using var doOutro = Novo();
        Assert.Empty(doOutro.MaintenancePlans);
        Assert.Empty(doOutro.MaintenanceRecords);
    }

    public void Dispose() => _conn.Dispose();
}
