using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Os;

/// <summary>
/// Seed demo do módulo <c>os</c>. O ponto crítico é a IDEMPOTÊNCIA: o hook <c>Demo</c> roda a cada
/// arranque com <c>Seed:Demo=true</c>, então rodar duas vezes não pode dobrar a oficina de
/// demonstração — foi a armadilha 4 das notas da Onda 1.
/// </summary>
public class SeedOsDemoTests : IDisposable
{
    private readonly OsBanco _banco = new();

    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task Seed_cria_as_90_entregues_e_as_3_abertas()
    {
        using var db = _banco.NovoSemTenant();
        await SeedData.SeedOsDemoAsync(db, _banco.TenantId, default);

        var todas = await db.ServiceOrders.IgnoreQueryFilters()
            .Where(o => o.TenantId == _banco.TenantId).ToListAsync();

        Assert.Equal(SeedData.OsEntreguesDemo + 3, todas.Count);
        Assert.Equal(SeedData.OsEntreguesDemo, todas.Count(o => o.Status == ServiceOrderStatus.Delivered));

        var abertas = todas.Where(o => o.Status != ServiceOrderStatus.Delivered).ToList();
        Assert.Equal(3, abertas.Count);
        Assert.Equal(3, abertas.Select(o => o.Status).Distinct().Count());
    }

    [Fact]
    public async Task Rodar_duas_vezes_não_duplica_nada()
    {
        using var db = _banco.NovoSemTenant();
        await SeedData.SeedOsDemoAsync(db, _banco.TenantId, default);

        var depoisDaPrimeira = await db.ServiceOrders.IgnoreQueryFilters().CountAsync();
        var inspecoes = await db.CheckInInspections.IgnoreQueryFilters().CountAsync();
        var aceites = await db.AcceptanceRecords.IgnoreQueryFilters().CountAsync();
        var registros = await db.MaintenanceRecords.IgnoreQueryFilters().CountAsync();

        await SeedData.SeedOsDemoAsync(db, _banco.TenantId, default);
        await SeedData.SeedOsDemoAsync(db, _banco.TenantId, default);

        Assert.Equal(depoisDaPrimeira, await db.ServiceOrders.IgnoreQueryFilters().CountAsync());
        Assert.Equal(inspecoes, await db.CheckInInspections.IgnoreQueryFilters().CountAsync());
        Assert.Equal(aceites, await db.AcceptanceRecords.IgnoreQueryFilters().CountAsync());
        Assert.Equal(registros, await db.MaintenanceRecords.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task Sem_veiculo_no_tenant_o_hook_não_faz_nada()
    {
        using var db = _banco.NovoSemTenant();
        // O OutroTenantId não tem cliente nem veículo semeado.
        await SeedData.SeedOsDemoAsync(db, _banco.OutroTenantId, default);

        Assert.Equal(0, await db.ServiceOrders.IgnoreQueryFilters().CountAsync(o => o.TenantId == _banco.OutroTenantId));
    }

    [Fact]
    public async Task Numeros_são_unicos_e_a_sequencia_continua_depois_da_ultima()
    {
        using var db = _banco.NovoSemTenant();
        await SeedData.SeedOsDemoAsync(db, _banco.TenantId, default);

        var numeros = await db.ServiceOrders.IgnoreQueryFilters()
            .Where(o => o.TenantId == _banco.TenantId).Select(o => o.Number).ToListAsync();

        Assert.Equal(numeros.Count, numeros.Distinct().Count());

        var sequencia = await db.NumberSequences.IgnoreQueryFilters()
            .FirstAsync(s => s.TenantId == _banco.TenantId && s.Key == "OS");
        Assert.True(sequencia.NextValue > numeros.Max(),
            "A próxima OS real tem de receber um número acima do último semeado.");
    }

    [Fact]
    public async Task Historico_entregas_e_km_são_coerentes()
    {
        using var db = _banco.NovoSemTenant();
        await SeedData.SeedOsDemoAsync(db, _banco.TenantId, default);

        var entregues = await db.ServiceOrders.IgnoreQueryFilters()
            .Where(o => o.TenantId == _banco.TenantId && o.Status == ServiceOrderStatus.Delivered)
            .ToListAsync();

        Assert.All(entregues, os =>
        {
            Assert.NotNull(os.DeliveredAt);
            Assert.NotNull(os.ReadyAt);
            Assert.NotNull(os.CheckedInAt);
            Assert.True(os.CheckedInAt < os.DeliveredAt);
            Assert.True(os.MileageOut >= os.MileageIn, "Km de saída nunca é menor que o de entrada.");
            Assert.True(os.Total > 0, "OS entregue tem valor.");
            Assert.False(os.CheckInIncomplete);
        });

        // 24 meses de histórico: a mais antiga e a mais recente ficam longe uma da outra.
        var maisAntiga = entregues.Min(o => o.DeliveredAt)!.Value;
        var maisRecente = entregues.Max(o => o.DeliveredAt)!.Value;
        Assert.True((maisRecente - maisAntiga).TotalDays > 600,
            "As entregas precisam cobrir cerca de 24 meses.");

        // Todas as entregues têm o caminho completo no histórico de status.
        var historico = await db.ServiceOrderStatusHistory.IgnoreQueryFilters()
            .Where(h => h.TenantId == _banco.TenantId).ToListAsync();
        var daPrimeira = historico.Where(h => h.ServiceOrderId == entregues[0].Id).ToList();
        Assert.Contains(daPrimeira, h => h.FromStatus == null && h.ToStatus == ServiceOrderStatus.CheckedIn);
        Assert.Contains(daPrimeira, h => h.ToStatus == ServiceOrderStatus.Delivered);
    }

    [Fact]
    public async Task Os_abertas_incluem_uma_com_check_in_incompleto()
    {
        using var db = _banco.NovoSemTenant();
        await SeedData.SeedOsDemoAsync(db, _banco.TenantId, default);

        var abertas = await db.ServiceOrders.IgnoreQueryFilters()
            .Where(o => o.TenantId == _banco.TenantId && o.Status != ServiceOrderStatus.Delivered)
            .ToListAsync();

        Assert.Contains(abertas, o => o.CheckInIncomplete);
        Assert.Contains(abertas, o => o.CustomerWaiting);
        // Nenhuma OS aberta repete veículo (a regra "uma OS aberta por veículo" vale na demo também).
        Assert.Equal(abertas.Count, abertas.Select(o => o.VehicleId).Distinct().Count());
    }

    [Fact]
    public async Task Entregas_geram_registro_de_manutencao_quando_há_tipos_semeados()
    {
        using var db = _banco.NovoSemTenant();

        // Dois tipos de manutenção, como o hook PorTenant da `manutencao` deixaria.
        db.MaintenanceTypes.Add(new MaintenanceType
        {
            TenantId = _banco.TenantId, Code = MaintenanceTypeCodes.OilChange, Name = "Óleo e filtro",
            DefaultIntervalKm = 10_000, DefaultIntervalMonths = 12, IsSystemDefault = true,
        });
        db.MaintenanceTypes.Add(new MaintenanceType
        {
            TenantId = _banco.TenantId, Code = MaintenanceTypeCodes.BrakePads, Name = "Pastilhas de freio",
            DefaultIntervalKm = 30_000, IsSystemDefault = true,
        });
        await db.SaveChangesAsync();

        await SeedData.SeedOsDemoAsync(db, _banco.TenantId, default);

        var registros = await db.MaintenanceRecords.IgnoreQueryFilters()
            .Where(r => r.TenantId == _banco.TenantId).ToListAsync();

        Assert.NotEmpty(registros);
        Assert.All(registros, r =>
        {
            Assert.Equal(RecordSource.ServiceOrder, r.Source);
            Assert.NotNull(r.ServiceOrderId);
            Assert.NotNull(r.Mileage);
        });
    }
}
