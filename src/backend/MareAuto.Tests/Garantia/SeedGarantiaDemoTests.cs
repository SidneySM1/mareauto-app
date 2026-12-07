using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Garantia;

/// <summary>
/// Seed demo do módulo (PLANO §4.1). O que precisa estar travado: a IDEMPOTÊNCIA (o hook roda a cada
/// arranque com <c>Seed:Demo=true</c> — armadilha conhecida deste repositório) e a existência de
/// garantias EXPIRANDO, que é o que faz a aba Expirando e o lembrete <c>warranty.expiring</c>
/// nascerem com conteúdo no primeiro acesso.
/// </summary>
public class SeedGarantiaDemoTests
{
    [Fact]
    public async Task Semeia_garantias_das_OS_entregues_com_algumas_expirando()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.NovoSemTenant();

        for (var i = 1; i <= 6; i++)
            banco.OsEntregue(db, 9000 + i, DateTime.UtcNow.AddMonths(-i), kmSaida: 100_000 + (i * 1_000));
        await db.SaveChangesAsync();

        await SeedData.SeedGarantiaDemoAsync(db, banco.TenantId, default);

        var garantias = await db.ServiceWarranties.IgnoreQueryFilters()
            .Where(g => g.TenantId == banco.TenantId).ToListAsync();

        Assert.Equal(6, garantias.Count);

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var expirando = garantias.Count(g => g.ExpirandoEm(hoje, 15));
        Assert.Equal(3, expirando);

        // A demonstração também mostra como fica uma garantia anulada, com motivo preenchido.
        var anulada = garantias.FirstOrDefault(g => g.Status == WarrantyStatus.Void);
        Assert.NotNull(anulada);
        Assert.False(string.IsNullOrWhiteSpace(anulada!.VoidReason));

        // Toda garantia aponta para a OS, o veículo e o cliente certos.
        Assert.All(garantias, g =>
        {
            Assert.NotEqual(Guid.Empty, g.ServiceOrderId);
            Assert.Equal(banco.VeiculoId, g.VehicleId);
            Assert.Equal(banco.ClienteId, g.CustomerId);
            Assert.NotEqual(Guid.Empty, g.QuoteItemId);
        });
    }

    [Fact]
    public async Task Rodar_o_seed_de_novo_nao_multiplica_garantias()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.NovoSemTenant();

        banco.OsEntregue(db, 9101, DateTime.UtcNow.AddDays(-30));
        banco.OsEntregue(db, 9102, DateTime.UtcNow.AddDays(-60));
        await db.SaveChangesAsync();

        await SeedData.SeedGarantiaDemoAsync(db, banco.TenantId, default);
        var depoisDaPrimeira = await db.ServiceWarranties.IgnoreQueryFilters().CountAsync();

        await SeedData.SeedGarantiaDemoAsync(db, banco.TenantId, default);
        await SeedData.SeedGarantiaDemoAsync(db, banco.TenantId, default);

        Assert.Equal(depoisDaPrimeira, await db.ServiceWarranties.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task As_garantias_expirando_sobrevivem_ao_job_de_expiracao()
    {
        // O veículo demo roda depois da entrega: se as "expirando" tivessem limite de km, o job as
        // derrubaria por km no primeiro tick e a aba Expirando nasceria vazia.
        using var banco = new GarantiaBanco();
        using var db = banco.NovoSemTenant();

        for (var i = 1; i <= 6; i++)
            banco.OsEntregue(db, 9200 + i, DateTime.UtcNow.AddMonths(-i), kmSaida: 100_000 + (i * 1_000));
        await db.SaveChangesAsync();
        await SeedData.SeedGarantiaDemoAsync(db, banco.TenantId, default);

        using var doTenant = banco.Novo();
        var s = banco.Montar(doTenant);
        await s.Garantias.ExpirarVencidasAsync(banco.TenantId, DateOnly.FromDateTime(DateTime.UtcNow), default);
        await s.Uow.CommitAsync(default);

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var vigentesExpirando = await doTenant.ServiceWarranties.ToListAsync();
        Assert.Equal(3, vigentesExpirando.Count(g => g.ExpirandoEm(hoje, 15)));
    }

    [Fact]
    public async Task Sem_OS_entregue_nao_semeia_nada()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.NovoSemTenant();

        await SeedData.SeedGarantiaDemoAsync(db, banco.TenantId, default);

        Assert.Equal(0, await db.ServiceWarranties.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public void O_hook_demo_so_e_registrado_uma_vez()
    {
        var antes = SeedData.Demo.Count;
        SeedData.RegistrarHooksGarantia();
        SeedData.RegistrarHooksGarantia();
        var depois = SeedData.Demo.Count;

        // Chamar Add<Modulo>() duas vezes (teste, host recarregado) não pode semear duas vezes.
        Assert.True(depois - antes <= 1);
    }
}
