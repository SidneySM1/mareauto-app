using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Pesquisa;

/// <summary>
/// Regras de SAT-01a no caminho completo contra o banco: criar a pesquisa (uma por OS), responder
/// pelo link público (eventos, nota baixa, link de avaliação) e registrar o retorno.
/// </summary>
public sealed class SurveyServiceTests : PesquisaTestBase
{
    // ───────────────────────── Criação ─────────────────────────

    [Fact]
    public async Task Criar_grava_a_pesquisa_e_dispara_survey_sent_com_o_link()
    {
        var (db, servico) = Servico();
        var os = OsEntregue(1234, AgoraUtc.AddHours(-25));

        var pesquisa = await servico.CriarParaOsAsync(TenantId, os, AgoraUtc, default);
        await new UnitOfWork(db, Dispatcher).CommitAsync(default);

        Assert.Equal(os.OsId, pesquisa.ServiceOrderId);
        Assert.Equal(ClienteId, pesquisa.CustomerId);
        Assert.Equal(MecanicoId, pesquisa.MechanicId);
        Assert.Equal(AgoraUtc, pesquisa.SentAt);
        Assert.Null(pesquisa.Score);

        var evento = Dispatcher.Primeiro(SurveySentEvent.Key);
        Assert.NotNull(evento);
        Assert.Equal(ClienteId, evento!.CustomerId);
        Assert.Equal(1234, evento.Variables["os.numero"]);
        Assert.Equal("Honda Civic 2008", evento.Variables["veiculo.modelo"]);

        // O link do template é o /p/pesquisa com o token de escopo survey (FUN-11).
        var link = Assert.IsType<string>(evento.Variables["pesquisa.link"]);
        Assert.StartsWith("https://app.mareauto.local/p/pesquisa/", link);
        var token = link.Split('/').Last();
        Assert.True(Tokens.Validate(token, PublicLinkScopes.Survey, pesquisa.PublicTokenVersion));
    }

    [Fact]
    public async Task Criar_duas_vezes_para_a_mesma_os_devolve_a_mesma_pesquisa()
    {
        var os = OsEntregue(7, AgoraUtc.AddHours(-30));

        var (db1, servico1) = Servico();
        var primeira = await servico1.CriarParaOsAsync(TenantId, os, AgoraUtc, default);
        await new UnitOfWork(db1, Dispatcher).CommitAsync(default);

        var (db2, servico2) = Servico();
        var segunda = await servico2.CriarParaOsAsync(TenantId, os, AgoraUtc.AddHours(1), default);
        await new UnitOfWork(db2, Dispatcher).CommitAsync(default);

        Assert.Equal(primeira.Id, segunda.Id);
        Assert.Equal(1, await db2.SatisfactionSurveys.IgnoreQueryFilters().CountAsync(s => s.ServiceOrderId == os.OsId));
        Assert.Equal(1, Dispatcher.Quantos(SurveySentEvent.Key));
    }

    // ───────────────────────── Token público ─────────────────────────

    [Fact]
    public async Task Token_de_outro_escopo_ou_de_versao_antiga_nao_abre_a_pesquisa()
    {
        var (db, servico) = Servico();
        var pesquisa = PesquisaRespondida(10);
        pesquisa.PublicTokenVersion = 2;
        db.SatisfactionSurveys.Add(pesquisa);
        await db.SaveChangesAsync();

        var certo = Tokens.Create(PublicLinkScopes.Survey, pesquisa.Id, 2);
        var escopoErrado = Tokens.Create(PublicLinkScopes.OptOut, pesquisa.Id, 2);
        var versaoAntiga = Tokens.Create(PublicLinkScopes.Survey, pesquisa.Id, 1);

        Assert.NotNull(await servico.PorTokenAsync(certo, rastrear: false, default));
        Assert.Null(await servico.PorTokenAsync(escopoErrado, rastrear: false, default));
        Assert.Null(await servico.PorTokenAsync(versaoAntiga, rastrear: false, default));
        Assert.Null(await servico.PorTokenAsync("nada-disso", rastrear: false, default));
        Assert.Null(await servico.PorTokenAsync(null, rastrear: false, default));
    }

    [Fact]
    public async Task Token_de_pesquisa_de_outro_tenant_abre_pelo_token_mas_fica_no_tenant_dela()
    {
        // A rota pública não tem tenant nos claims: o recorte vem do token, e a pesquisa precisa
        // trazer o próprio TenantId para o resto do fluxo (oficina, settings, eventos).
        var (db, servico) = Servico();
        var deOutro = PesquisaRespondida(9);
        deOutro.TenantId = OutroTenantId;
        deOutro.AnsweredAt = null;
        deOutro.Score = null;

        // O AppDbContext barra gravar linha de outro tenant dentro do tenant atual: aqui o recorte
        // muda só para semear, como o provisionamento faz.
        Tenant.TenantId = OutroTenantId;
        db.SatisfactionSurveys.Add(deOutro);
        await db.SaveChangesAsync();
        Tenant.TenantId = TenantId;

        var achada = await servico.PorTokenAsync(Tokens.Create(PublicLinkScopes.Survey, deOutro.Id, 1), rastrear: false, default);

        Assert.NotNull(achada);
        Assert.Equal(OutroTenantId, achada!.TenantId);
    }

    // ───────────────────────── Resposta ─────────────────────────

    [Fact]
    public async Task Responder_com_nota_alta_dispara_so_survey_answered_e_oferece_o_google()
    {
        var (db, servico) = Servico();
        var settings = await db.TenantSettings.FirstAsync();
        settings.GoogleReviewUrl = "https://g.page/mare/review";

        var os = OsEntregue(321, AgoraUtc.AddDays(-2));
        Os.Entregues.Add(os);
        var pesquisa = await servico.CriarParaOsAsync(TenantId, os, AgoraUtc.AddDays(-1), default);
        await db.SaveChangesAsync();
        Dispatcher.Eventos.Clear();

        var resultado = await servico.ResponderAsync(pesquisa, 10, "  Atendimento excelente.  ", "1.2.3.4", default);

        Assert.Equal((short)10, pesquisa.Score);
        Assert.Equal("Atendimento excelente.", pesquisa.Comment);
        Assert.Equal(AgoraUtc, pesquisa.AnsweredAt);
        Assert.False(pesquisa.FollowUpRequired);
        Assert.Equal(NpsCategory.Promoter, pesquisa.Categoria);
        Assert.Equal("positivo", pesquisa.Sentiment);

        Assert.Equal("https://g.page/mare/review", resultado.LinkAvaliacao);
        Assert.Equal(AgoraUtc, pesquisa.ReviewLinkShownAt);

        Assert.Equal(1, Dispatcher.Quantos(SurveyAnsweredEvent.Key));
        Assert.Equal(0, Dispatcher.Quantos(SurveyLowScoreEvent.Key));

        var evento = Dispatcher.Primeiro(SurveyAnsweredEvent.Key)!;
        Assert.Equal((short)10, evento.Variables["pesquisa.nota"]);
        Assert.Equal(321, evento.Variables["os.numero"]);
        Assert.True(evento.IsReactive);
        // O mecânico da OS entra como destinatário extra (NOTIFICACOES §3).
        Assert.Equal(MecanicoId, evento.Variables[DomainEventKeys.DestinatariosUsuarios]);
    }

    [Theory]
    [InlineData((short)0)]
    [InlineData((short)6)]
    public async Task Nota_baixa_abre_retorno_e_dispara_survey_low_score(short nota)
    {
        var (db, servico) = Servico();
        var os = OsEntregue(99, AgoraUtc.AddDays(-2));
        Os.Entregues.Add(os);
        var pesquisa = await servico.CriarParaOsAsync(TenantId, os, AgoraUtc.AddDays(-1), default);
        await db.SaveChangesAsync();
        Dispatcher.Eventos.Clear();

        var resultado = await servico.ResponderAsync(pesquisa, nota, null, null, default);

        Assert.True(pesquisa.FollowUpRequired);
        Assert.True(pesquisa.RetornoPendente);
        Assert.Equal(NpsCategory.Detractor, pesquisa.Categoria);
        Assert.Equal("negativo", pesquisa.Sentiment);
        Assert.Null(resultado.LinkAvaliacao);

        Assert.Equal(1, Dispatcher.Quantos(SurveyAnsweredEvent.Key));
        Assert.Equal(1, Dispatcher.Quantos(SurveyLowScoreEvent.Key));

        // Sem comentário o template não pode terminar em dois pontos no vazio.
        Assert.Equal("sem comentário", Dispatcher.Primeiro(SurveyLowScoreEvent.Key)!.Variables["pesquisa.comentario"]);
    }

    [Fact]
    public async Task Nota_alta_sem_google_configurado_nao_oferece_link()
    {
        var (db, servico) = Servico();
        var os = OsEntregue(5, AgoraUtc.AddDays(-2));
        Os.Entregues.Add(os);
        var pesquisa = await servico.CriarParaOsAsync(TenantId, os, AgoraUtc.AddDays(-1), default);
        await db.SaveChangesAsync();

        var resultado = await servico.ResponderAsync(pesquisa, 9, null, null, default);

        Assert.Null(resultado.LinkAvaliacao);
        Assert.Null(pesquisa.ReviewLinkShownAt);
    }

    [Fact]
    public async Task Responder_grava_activity_log_com_ator_cliente()
    {
        var (db, servico) = Servico();
        var os = OsEntregue(42, AgoraUtc.AddDays(-2));
        Os.Entregues.Add(os);
        var pesquisa = await servico.CriarParaOsAsync(TenantId, os, AgoraUtc.AddDays(-1), default);
        await db.SaveChangesAsync();

        await servico.ResponderAsync(pesquisa, 3, "Ruim", "9.9.9.9", default);

        var logs = await db.ActivityLogs.IgnoreQueryFilters()
            .Where(l => l.EntityId == pesquisa.Id)
            .ToListAsync();

        var resposta = Assert.Single(logs, l => l.Action == "pesquisa.respondida");
        Assert.Equal("Cliente", resposta.ActorName);
        Assert.Null(resposta.ActorId);
        Assert.True(resposta.Highlight);
    }

    // ───────────────────────── Retorno ─────────────────────────

    [Fact]
    public async Task Registrar_retorno_fecha_a_tarefa_da_nota_baixa()
    {
        var (db, servico) = Servico();
        var pesquisa = PesquisaRespondida(4);
        db.SatisfactionSurveys.Add(pesquisa);
        await db.SaveChangesAsync();

        var usuario = MecanicoId;
        await servico.RegistrarRetornoAsync(pesquisa, "  Liguei; cliente voltou para revisão.  ", usuario, default);

        Assert.False(pesquisa.FollowUpRequired);
        Assert.False(pesquisa.RetornoPendente);
        Assert.True(pesquisa.RetornoFeito);
        Assert.Equal("Liguei; cliente voltou para revisão.", pesquisa.FollowUpNotes);
        Assert.Equal(usuario, pesquisa.FollowUpDoneById);

        var log = await db.ActivityLogs.IgnoreQueryFilters().SingleAsync(l => l.Action == "pesquisa.retorno_registrado");
        Assert.Equal(pesquisa.Id, log.EntityId);
    }

    // ───────────────────────── Resumo ─────────────────────────

    [Fact]
    public void Resumir_calcula_media_nps_e_retornos_pendentes()
    {
        var (_, servico) = Servico();

        // 10, 9 (promotores), 8 (neutro), 6, 2 (detratores) → (2 − 2) / 5 = 0
        var pesquisas = new List<SatisfactionSurvey>
        {
            PesquisaRespondida(10), PesquisaRespondida(9), PesquisaRespondida(8),
            PesquisaRespondida(6), PesquisaRespondida(2),
        };

        // Um convite enviado e não respondido: entra na taxa de resposta, fora da média.
        pesquisas.Add(new SatisfactionSurvey { TenantId = TenantId, ServiceOrderId = Guid.CreateVersion7(), CustomerId = ClienteId, SentAt = AgoraUtc });

        var resumo = servico.Resumir(pesquisas);

        Assert.Equal(5, resumo.Respostas);
        Assert.Equal(6, resumo.Enviadas);
        Assert.Equal(7.0m, resumo.Media);
        Assert.Equal(0, resumo.Nps);
        Assert.Equal(2, resumo.Promotores);
        Assert.Equal(1, resumo.Neutros);
        Assert.Equal(2, resumo.Detratores);
        Assert.Equal(2, resumo.RetornosPendentes);
        Assert.Equal(83.3m, resumo.TaxaDeResposta);
    }

    [Fact]
    public void Resumir_sem_resposta_nao_inventa_nps_zero()
    {
        var (_, servico) = Servico();

        var resumo = servico.Resumir([]);

        Assert.Null(resumo.Nps);
        Assert.Null(resumo.Media);
        Assert.Null(resumo.TaxaDeResposta);
    }
}
