using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Survey.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Pesquisa;

/// <summary>
/// <c>SurveySendJob</c> (SAT-01a): dispara a pesquisa <c>SurveyDelayHours</c> depois da entrega,
/// uma por OS, respeitando a flag do módulo e o consentimento do cliente. Idempotência é obrigatória:
/// o <c>SchedulerWorker</c> roda o job a cada 15 min e a cada arranque.
/// </summary>
public sealed class SurveySendJobTests : PesquisaTestBase
{
    private (AppDbContext Db, SurveySendJob Job) Criar(DateTime? agora = null)
    {
        var (db, servico) = Servico(agora);
        var relogio = new RelogioFixo(agora ?? AgoraUtc);
        var job = new SurveySendJob(db, servico, Os, new UnitOfWork(db, Dispatcher), NullLogger<SurveySendJob>.Instance, relogio);
        return (db, job);
    }

    [Fact]
    public async Task Entrega_de_ontem_vira_pesquisa_com_survey_sent()
    {
        var (db, job) = Criar();
        Os.Entregues.Add(OsEntregue(100, AgoraUtc.AddHours(-25)));

        await job.RunAsync(TenantId, AgoraUtc, default);

        var pesquisa = Assert.Single(await db.SatisfactionSurveys.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(AgoraUtc, pesquisa.SentAt);
        Assert.Null(pesquisa.AnsweredAt);
        Assert.Equal(1, Dispatcher.Quantos(SurveySentEvent.Key));
    }

    [Fact]
    public async Task Entrega_recente_ainda_nao_completou_o_atraso()
    {
        var (db, job) = Criar();
        // SurveyDelayHours = 24: entregue há 3 h ainda não entra.
        Os.Entregues.Add(OsEntregue(101, AgoraUtc.AddHours(-3)));

        await job.RunAsync(TenantId, AgoraUtc, default);

        Assert.Empty(await db.SatisfactionSurveys.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(0, Dispatcher.Quantos(SurveySentEvent.Key));
    }

    [Fact]
    public async Task Entrega_antiga_fora_da_janela_de_recuperacao_nao_volta_a_ser_pesquisada()
    {
        var (db, job) = Criar();
        Os.Entregues.Add(OsEntregue(102, AgoraUtc.AddDays(-30)));

        await job.RunAsync(TenantId, AgoraUtc, default);

        Assert.Empty(await db.SatisfactionSurveys.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task Rodar_duas_vezes_nao_duplica_a_pesquisa()
    {
        Os.Entregues.Add(OsEntregue(103, AgoraUtc.AddHours(-26)));

        var (_, primeira) = Criar();
        await primeira.RunAsync(TenantId, AgoraUtc, default);

        // Segundo tick com contexto novo, como no worker.
        var (db, segunda) = Criar(AgoraUtc.AddMinutes(20));
        await segunda.RunAsync(TenantId, AgoraUtc.AddMinutes(20), default);

        Assert.Single(await db.SatisfactionSurveys.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(1, Dispatcher.Quantos(SurveySentEvent.Key));
    }

    [Fact]
    public async Task Modulo_desligado_nao_cria_nem_envia_nada()
    {
        var (db, job) = Criar();
        var settings = await db.TenantSettings.FirstAsync();
        settings.SurveyEnabled = false;
        await db.SaveChangesAsync();
        Os.Entregues.Add(OsEntregue(104, AgoraUtc.AddHours(-26)));

        await job.RunAsync(TenantId, AgoraUtc, default);

        Assert.Empty(await db.SatisfactionSurveys.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(0, Dispatcher.Quantos(SurveySentEvent.Key));
    }

    [Fact]
    public async Task Cliente_sem_consentimento_transacional_nao_recebe_a_pesquisa()
    {
        var (db, job) = Criar();
        Os.Entregues.Add(OsEntregue(105, AgoraUtc.AddHours(-26), consentimento: false));

        await job.RunAsync(TenantId, AgoraUtc, default);

        Assert.Empty(await db.SatisfactionSurveys.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task Cliente_sem_whatsapp_nao_recebe_a_pesquisa()
    {
        var (db, job) = Criar();
        Os.Entregues.Add(OsEntregue(106, AgoraUtc.AddHours(-26), whatsApp: false));

        await job.RunAsync(TenantId, AgoraUtc, default);

        Assert.Empty(await db.SatisfactionSurveys.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task Varias_entregas_na_janela_viram_uma_pesquisa_cada()
    {
        var (db, job) = Criar();
        Os.Entregues.Add(OsEntregue(107, AgoraUtc.AddHours(-26)));
        Os.Entregues.Add(OsEntregue(108, AgoraUtc.AddHours(-48)));
        Os.Entregues.Add(OsEntregue(109, AgoraUtc.AddDays(-5)));

        await job.RunAsync(TenantId, AgoraUtc, default);

        Assert.Equal(3, await db.SatisfactionSurveys.IgnoreQueryFilters().CountAsync());
        Assert.Equal(3, Dispatcher.Quantos(SurveySentEvent.Key));
    }

    [Fact]
    public async Task Sem_tenant_settings_o_job_nao_quebra()
    {
        var (db, job) = Criar();

        // Tenant sem linha de settings (provisionamento incompleto): não dá para saber a flag.
        await job.RunAsync(OutroTenantId, AgoraUtc, default);

        Assert.Empty(await db.SatisfactionSurveys.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public void Chave_e_intervalo_do_job_sao_estaveis()
    {
        var (_, job) = Criar();

        Assert.Equal("survey.send", job.Key);
        Assert.Equal(TimeSpan.FromMinutes(15), job.Interval);
    }
}
