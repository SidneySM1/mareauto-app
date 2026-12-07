using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Warranties.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Garantia;

/// <summary>
/// Os dois <c>IScheduledJob</c> do módulo. O <c>WarrantyGenerationJob</c> é a REDE DE SEGURANÇA dos
/// dois gatilhos que moram em arquivos do módulo <c>os</c> (a entrega e a Nova entrada em garantia):
/// estes testes garantem que a garantia nasce e o <c>warranty.claimed</c> sai mesmo que ninguém chame
/// o serviço na hora — e, o mais importante, que o job PARA de reprocessar depois de resolver.
/// </summary>
public class WarrantyJobsTests
{
    [Fact]
    public async Task Job_gera_garantia_de_OS_entregue_sem_garantia()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 3001, DateTime.UtcNow.AddHours(-2), kmSaida: 150_000);
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [GarantiaBanco.Item("Pastilhas", dias: 90, km: 10_000)];

        var job = new WarrantyGenerationJob(db, s.Uow, s.Garantias, NullLogger<WarrantyGenerationJob>.Instance);
        await job.RunAsync(banco.TenantId, DateTime.Now, default);

        Assert.Equal(1, await db.ServiceWarranties.CountAsync());
    }

    [Fact]
    public async Task Job_nao_duplica_na_segunda_rodada()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 3002, DateTime.UtcNow.AddHours(-1));
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [GarantiaBanco.Item("Pastilhas", dias: 90, km: 10_000)];

        var job = new WarrantyGenerationJob(db, s.Uow, s.Garantias, NullLogger<WarrantyGenerationJob>.Instance);
        await job.RunAsync(banco.TenantId, DateTime.Now, default);
        await job.RunAsync(banco.TenantId, DateTime.Now, default);

        Assert.Equal(1, await db.ServiceWarranties.CountAsync());
    }

    [Fact]
    public async Task Job_ignora_entrega_antiga_fora_da_janela()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 3003, DateTime.UtcNow.AddDays(-(WarrantyGenerationJob.JanelaDeDias + 1)));
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [GarantiaBanco.Item("Pastilhas", dias: 90, km: 10_000)];

        var job = new WarrantyGenerationJob(db, s.Uow, s.Garantias, NullLogger<WarrantyGenerationJob>.Instance);
        await job.RunAsync(banco.TenantId, DateTime.Now, default);

        Assert.Equal(0, await db.ServiceWarranties.CountAsync());
    }

    [Fact]
    public async Task Job_registra_o_retorno_em_garantia_e_publica_o_aviso_uma_vez()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var original = banco.OsEntregue(db, 3004, DateTime.UtcNow.AddDays(-3), kmSaida: 150_000);
        await db.SaveChangesAsync();
        s.Porta.Itens[original.Id] = [GarantiaBanco.Item("Pastilhas", dias: 90, km: 10_000)];

        var retorno = banco.OsDeRetorno(db, 3005, original.Id);
        await db.SaveChangesAsync();

        var job = new WarrantyGenerationJob(db, s.Uow, s.Garantias, NullLogger<WarrantyGenerationJob>.Instance);

        // Primeira rodada: gera a garantia da OS original (a do retorno ainda não foi entregue).
        await job.RunAsync(banco.TenantId, DateTime.Now, default);
        // Segunda: agora existe garantia vigente, e o retorno é registrado.
        await job.RunAsync(banco.TenantId, DateTime.Now, default);
        // Terceira: nada a fazer — é isto que impede o aviso de sair a cada 5 minutos.
        await job.RunAsync(banco.TenantId, DateTime.Now, default);

        var garantia = await db.ServiceWarranties.SingleAsync(g => g.ServiceOrderId == original.Id);
        Assert.Equal(retorno.Id, garantia.ClaimedInServiceOrderId);
        Assert.Equal(1, s.Despachante.Chaves.Count(k => k == GarantiaEventKeys.Claimed));
    }

    [Fact]
    public async Task Job_de_expiracao_derruba_vencidas_e_fecha_acionamentos()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        // Uma garantia vencida por data…
        var original = banco.OsEntregue(db, 3006, DateTime.UtcNow.AddDays(-200), kmSaida: 100_000);
        await db.SaveChangesAsync();
        s.Porta.Itens[original.Id] = [GarantiaBanco.Item("Pastilhas antigas", dias: 30, km: 900_000)];
        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, original.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        // …e um retorno já entregue, apontado por outra garantia vigente.
        var outra = banco.OsEntregue(db, 3007, DateTime.UtcNow.AddDays(-5), kmSaida: 100_100);
        await db.SaveChangesAsync();
        s.Porta.Itens[outra.Id] = [GarantiaBanco.Item("Correia", dias: 365, km: 900_000)];
        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, outra.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        var retorno = banco.OsEntregue(db, 3008, DateTime.UtcNow, kmSaida: 100_200, garantiaDeOsId: outra.Id);
        await db.SaveChangesAsync();

        var daOutra = await db.ServiceWarranties.FirstAsync(g => g.ServiceOrderId == outra.Id);
        daOutra.ClaimedInServiceOrderId = retorno.Id;
        await db.SaveChangesAsync();

        var job = new WarrantyExpirationJob(s.Uow, s.Garantias, NullLogger<WarrantyExpirationJob>.Instance);
        await job.RunAsync(banco.TenantId, hoje.ToDateTime(TimeOnly.MinValue), default);

        Assert.Equal(WarrantyStatus.Expired, (await db.ServiceWarranties.FirstAsync(g => g.ServiceOrderId == original.Id)).Status);
        Assert.Equal(WarrantyStatus.Claimed, (await db.ServiceWarranties.FirstAsync(g => g.ServiceOrderId == outra.Id)).Status);
    }

    [Fact]
    public void Os_jobs_tem_chave_e_intervalo_estaveis()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var geracao = new WarrantyGenerationJob(db, s.Uow, s.Garantias, NullLogger<WarrantyGenerationJob>.Instance);
        var expiracao = new WarrantyExpirationJob(s.Uow, s.Garantias, NullLogger<WarrantyExpirationJob>.Instance);

        // A chave é o que o SchedulerWorker usa para guardar a última execução por tenant: mudar
        // significa rodar tudo de novo no deploy seguinte.
        Assert.Equal("warranty.generation", geracao.Key);
        Assert.Equal("warranty.expiration", expiracao.Key);
        Assert.Equal(TimeSpan.FromMinutes(5), geracao.Interval);
        Assert.Equal(TimeSpan.FromHours(6), expiracao.Interval);
    }
}
