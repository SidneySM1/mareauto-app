using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Vehicles;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Veiculos;

/// <summary>
/// Quilometragem (VEI-06 / RN-06; decisão PLANO §6.33). O ponto que mais importa: km menor que o
/// último NÃO bloqueia. Primeiro avisa e não grava; confirmado, grava como correção auditada e fora
/// da média — que é o número usado para projetar km no plano preventivo e no Radar.
/// </summary>
public sealed class QuilometragemTests : IDisposable
{
    private sealed class TenantFake : ICurrentTenant
    {
        public Guid? TenantId { get; set; }
        public Guid? BranchId => null;
        public Guid? UserId => null;
        public string? Role => null;
        public string? UserName => null;
        public string? Email => null;
        public bool IsAuthenticated => false;
    }

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();
    private readonly Guid _tenantId = Guid.CreateVersion7();

    public QuilometragemTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        using var db = NovoDb();
        db.Database.EnsureCreated();
        _tenant.TenantId = _tenantId;
    }

    private AppDbContext NovoDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options, _tenant);

    private async Task<Vehicle> NovoVeiculoAsync(AppDbContext db, int km = 100_000)
    {
        var v = new Vehicle
        {
            TenantId = _tenantId,
            CustomerId = Guid.CreateVersion7(),
            Plate = "ABC1D23",
            PlateFormat = PlateFormat.Mercosul,
            Brand = "Honda",
            Model = "Civic Sed. LXL 1.8 Flex",
            ModelFamily = "Civic",
            CurrentMileage = km,
        };
        v.AtualizarSearchText();
        db.Vehicles.Add(v);
        await db.SaveChangesAsync();
        return v;
    }

    [Fact]
    public async Task Km_maior_grava_e_atualiza_o_veiculo()
    {
        using var db = NovoDb();
        var v = await NovoVeiculoAsync(db);
        var servico = new MileageService(db);

        var r = await servico.RegistrarAsync(v, 112_000, MileageSource.Manual, null);
        await db.SaveChangesAsync();

        Assert.True(r.Gravado);
        Assert.Null(r.Aviso);
        Assert.Equal(112_000, v.CurrentMileage);
        Assert.NotNull(v.MileageUpdatedAt);
        Assert.False(r.Log!.IsCorrection);
    }

    [Fact]
    public async Task Km_menor_apenas_avisa_e_nao_grava_nada()
    {
        using var db = NovoDb();
        var v = await NovoVeiculoAsync(db);
        var servico = new MileageService(db);

        var r = await servico.RegistrarAsync(v, 90_000, MileageSource.Manual, null);

        Assert.False(r.Gravado);
        Assert.Equal("Km menor que o último registrado (100.000).", r.Aviso);
        Assert.Null(r.Log);
        Assert.Equal(100_000, v.CurrentMileage);
        Assert.Empty(db.VehicleMileageLogs.Local);
    }

    [Fact]
    public async Task Km_menor_confirmado_grava_como_correcao_auditada()
    {
        using var db = NovoDb();
        var v = await NovoVeiculoAsync(db);
        var servico = new MileageService(db);

        var r = await servico.RegistrarAsync(v, 90_000, MileageSource.Manual, null,
            correcao: true, motivoCorrecao: "Odômetro trocado");
        await db.SaveChangesAsync();

        Assert.True(r.Gravado);
        Assert.True(r.Log!.IsCorrection);
        Assert.Equal("Odômetro trocado", r.Log.CorrectionReason);
        // Mesmo na correção o km do veículo passa a ser o da leitura mais recente.
        Assert.Equal(90_000, v.CurrentMileage);
    }

    [Fact]
    public async Task Km_igual_ao_ultimo_nao_e_correcao()
    {
        using var db = NovoDb();
        var v = await NovoVeiculoAsync(db);
        var servico = new MileageService(db);

        var r = await servico.RegistrarAsync(v, 100_000, MileageSource.CheckIn, null);
        await db.SaveChangesAsync();

        Assert.True(r.Gravado);
        Assert.False(r.Log!.IsCorrection);
    }

    [Fact]
    public async Task Aviso_compara_com_a_ultima_leitura_e_nao_com_o_campo_do_veiculo()
    {
        using var db = NovoDb();
        var v = await NovoVeiculoAsync(db, km: 100_000);
        db.VehicleMileageLogs.Add(new VehicleMileageLog
        {
            TenantId = _tenantId,
            VehicleId = v.Id,
            Mileage = 120_000,
            RecordedAt = DateTime.UtcNow,
            Source = MileageSource.Delivery,
        });
        await db.SaveChangesAsync();
        var servico = new MileageService(db);

        var r = await servico.RegistrarAsync(v, 110_000, MileageSource.Manual, null);

        Assert.False(r.Gravado);
        Assert.Contains("120.000", r.Aviso!);
    }

    // ───────────────────────── Média diária (RN-06) ─────────────────────────

    [Fact]
    public void Media_diaria_usa_dois_registros_com_pelo_menos_30_dias_de_distancia()
    {
        var agora = DateTime.UtcNow;
        var leituras = new[]
        {
            new MileageService.LeituraSimples(103_000, agora),
            new MileageService.LeituraSimples(100_000, agora.AddDays(-100)),
        };

        // 3.000 km em 100 dias = 30 km/dia.
        Assert.Equal(30.0m, MileageService.Media(leituras));
    }

    [Fact]
    public void Registros_muito_proximos_nao_geram_media()
    {
        var agora = DateTime.UtcNow;
        var leituras = new[]
        {
            new MileageService.LeituraSimples(100_500, agora),
            new MileageService.LeituraSimples(100_000, agora.AddDays(-5)),
        };

        // 5 dias não dizem nada sobre o uso do carro: sem média, o cálculo cai no DefaultDailyKm.
        Assert.Null(MileageService.Media(leituras));
    }

    [Fact]
    public void Media_pula_o_registro_proximo_e_usa_o_mais_antigo_valido()
    {
        var agora = DateTime.UtcNow;
        var leituras = new[]
        {
            new MileageService.LeituraSimples(106_000, agora),
            new MileageService.LeituraSimples(105_800, agora.AddDays(-3)),
            new MileageService.LeituraSimples(100_000, agora.AddDays(-200)),
        };

        // 6.000 km em 200 dias = 30 km/dia.
        Assert.Equal(30.0m, MileageService.Media(leituras));
    }

    [Fact]
    public void Um_registro_so_nao_gera_media()
    {
        Assert.Null(MileageService.Media([new MileageService.LeituraSimples(100_000, DateTime.UtcNow)]));
        Assert.Null(MileageService.Media([]));
    }

    [Fact]
    public async Task Correcao_fica_fora_da_media()
    {
        using var db = NovoDb();
        var v = await NovoVeiculoAsync(db, km: 100_000);
        var agora = DateTime.UtcNow;

        db.VehicleMileageLogs.Add(new VehicleMileageLog
        {
            TenantId = _tenantId, VehicleId = v.Id, Mileage = 100_000,
            RecordedAt = agora.AddDays(-100), Source = MileageSource.CheckIn,
        });
        db.VehicleMileageLogs.Add(new VehicleMileageLog
        {
            TenantId = _tenantId, VehicleId = v.Id, Mileage = 1_000,
            RecordedAt = agora.AddDays(-50), Source = MileageSource.Manual,
            IsCorrection = true, CorrectionReason = "Erro de digitação",
        });
        db.VehicleMileageLogs.Add(new VehicleMileageLog
        {
            TenantId = _tenantId, VehicleId = v.Id, Mileage = 103_000,
            RecordedAt = agora, Source = MileageSource.Manual,
        });
        await db.SaveChangesAsync();

        var media = await new MileageService(db).RecalcularMediaAsync(v.Id, null, CancellationToken.None);

        // Se a correção de 1.000 km entrasse, a média viraria um número absurdo.
        Assert.Equal(30.0m, media);
    }

    public void Dispose() => _conn.Dispose();
}
