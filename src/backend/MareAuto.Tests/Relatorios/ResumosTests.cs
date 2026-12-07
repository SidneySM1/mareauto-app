using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Reports;
using MareAuto.Infrastructure.Services.Reports.Jobs;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Relatorios;

/// <summary>
/// Resumos agendados (REL-03, P2; NOTIFICACOES §6). O que não pode acontecer, nesta ordem de
/// gravidade:
/// <list type="number">
///   <item>o resumo sair DUAS vezes no mesmo dia (grupo do WhatsApp da oficina inteira);</item>
///   <item>sair com variável faltando no meio da frase (o template é fixo e semeado);</item>
///   <item>dizer "R$ 0,00" quando o módulo financeiro está desligado.</item>
/// </list>
/// </summary>
public class ResumosTests
{
    /// <summary>Chaves que o template semeado em <c>MessagingSeedDefaults</c> exige do resumo diário.</summary>
    private static readonly string[] ChavesDoDiario =
    [
        "resumo.data", "resumo.recebido", "resumo.aReceber", "resumo.abertas", "resumo.entregues",
        "resumo.orcEnviados", "resumo.orcAprovados", "resumo.taxa", "resumo.patio", "resumo.patioParado",
        "resumo.agendaAmanha", "resumo.matches", "resumo.avaliacoes",
    ];

    /// <summary>Chaves do template semanal.</summary>
    private static readonly string[] ChavesDoSemanal =
    [
        "resumo.periodo", "resumo.faturamento", "resumo.variacao", "resumo.ticket", "resumo.porMecanico",
        "resumo.topServicos", "resumo.recusados", "resumo.inativos", "resumo.radarConversao",
    ];

    [Fact]
    public async Task Resumo_diario_publica_o_evento_com_TODAS_as_variaveis_do_template()
    {
        using var banco = new RelatoriosBanco(s => s.FinanceEnabled = true);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: RelatoriosBanco.AgoraUtc.AddHours(-3), total: 900m);
        banco.Os(db, ServiceOrderStatus.InProgress);
        await db.SaveChangesAsync();
        banco.Pagamento(db, os.Id, 900m, RelatoriosBanco.AgoraUtc.AddHours(-2));
        banco.Agendamento(db, RelatoriosBanco.Hoje.AddDays(1), new TimeOnly(9, 0));
        await db.SaveChangesAsync();

        var resultado = await s.Resumos.EnviarDiarioAsync(banco.TenantId, RelatoriosBanco.Hoje, manual: false, CancellationToken.None);

        Assert.True(resultado.Enviado);
        var evento = s.Despachante.Primeiro(RelatoriosEventKeys.DailyOwner);
        Assert.NotNull(evento);

        foreach (var chave in ChavesDoDiario)
            Assert.True(evento!.Variables.ContainsKey(chave), $"Falta a variável {chave} no resumo do dia.");

        Assert.Equal(1, evento!.Variables["resumo.entregues"]);
        Assert.Equal(1, evento.Variables["resumo.agendaAmanha"]);
        Assert.Equal("R$ 900,00", evento.Variables["resumo.recebido"]);
    }

    [Fact]
    public async Task Sem_financeiro_o_recebido_sai_como_travessao_e_nao_como_zero()
    {
        using var banco = new RelatoriosBanco(s => s.FinanceEnabled = false);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: RelatoriosBanco.AgoraUtc.AddHours(-3), total: 900m);
        await db.SaveChangesAsync();

        await s.Resumos.EnviarDiarioAsync(banco.TenantId, RelatoriosBanco.Hoje, manual: false, CancellationToken.None);
        var evento = s.Despachante.Primeiro(RelatoriosEventKeys.DailyOwner)!;

        Assert.Equal("—", evento.Variables["resumo.recebido"]);
        Assert.Equal("—", evento.Variables["resumo.aReceber"]);
        // O faturamento das OS entregues continua existindo: ele não depende do módulo financeiro.
        Assert.Equal("R$ 900,00", evento.Variables["resumo.faturamento"]);
    }

    [Fact]
    public async Task Dia_sem_movimento_avisa_que_nao_houve_movimento()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await s.Resumos.EnviarDiarioAsync(banco.TenantId, RelatoriosBanco.Hoje, manual: false, CancellationToken.None);
        var evento = s.Despachante.Primeiro(RelatoriosEventKeys.DailyOwner)!;

        Assert.Equal(SummaryService.SemMovimento, evento.Variables["resumo.semMovimento"]);
        Assert.Contains("sem movimento", evento.Variables[DomainEventKeys.TituloPronto]!.ToString()!);
    }

    [Fact]
    public async Task O_mesmo_dia_nao_sai_duas_vezes()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var primeira = await s.Resumos.EnviarDiarioAsync(banco.TenantId, RelatoriosBanco.Hoje, manual: false, CancellationToken.None);
        var segunda = await s.Resumos.EnviarDiarioAsync(banco.TenantId, RelatoriosBanco.Hoje, manual: false, CancellationToken.None);

        Assert.True(primeira.Enviado);
        Assert.False(segunda.Enviado);
        Assert.Contains("já foi enviado", segunda.Motivo);
        Assert.Equal(1, s.Despachante.Quantos(RelatoriosEventKeys.DailyOwner));

        var linhas = await db.ScheduledReportRuns.AsNoTracking()
            .CountAsync(r => r.ReportKey == ChavesDeRelatorio.ResumoDiario && r.RunDate == RelatoriosBanco.Hoje);
        Assert.Equal(1, linhas);
    }

    [Fact]
    public async Task Enviar_agora_reenvia_e_pede_para_ignorar_o_dedupe()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await s.Resumos.EnviarDiarioAsync(banco.TenantId, RelatoriosBanco.Hoje, manual: false, CancellationToken.None);
        var manual = await s.Resumos.EnviarDiarioAsync(banco.TenantId, RelatoriosBanco.Hoje, manual: true, CancellationToken.None);

        Assert.True(manual.Enviado);
        Assert.Equal("Resumo reenviado.", manual.Motivo);
        Assert.Equal(2, s.Despachante.Quantos(RelatoriosEventKeys.DailyOwner));

        // Sem `IgnorarDedupe` o despachante suprimiria o segundo e o botão não faria nada visível.
        var ultimo = s.Despachante.Eventos.Last(e => e.EventKey == RelatoriosEventKeys.DailyOwner);
        Assert.True(ultimo.Variables.ContainsKey(DomainEventKeys.IgnorarDedupe));

        // E a linha do dia continua sendo UMA, só com o SentAt atualizado.
        Assert.Equal(1, await db.ScheduledReportRuns.AsNoTracking().CountAsync());
    }

    [Fact]
    public async Task Resumo_desligado_nas_configuracoes_nao_sai_sozinho_mas_sai_na_mao()
    {
        using var banco = new RelatoriosBanco(s => s.DailySummaryEnabled = false);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var automatico = await s.Resumos.EnviarDiarioAsync(banco.TenantId, RelatoriosBanco.Hoje, manual: false, CancellationToken.None);
        Assert.False(automatico.Enviado);
        Assert.Contains("desligado", automatico.Motivo);
        Assert.Equal(0, s.Despachante.Quantos(RelatoriosEventKeys.DailyOwner));

        var manual = await s.Resumos.EnviarDiarioAsync(banco.TenantId, RelatoriosBanco.Hoje, manual: true, CancellationToken.None);
        Assert.True(manual.Enviado);
    }

    [Fact]
    public async Task Resumo_semanal_compara_com_a_semana_anterior()
    {
        using var banco = new RelatoriosBanco(s => s.WeeklySummaryEnabled = true);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        // Hoje é segunda, 07/12/2026. A semana fechada é 30/11 a 06/12; a anterior, 23/11 a 29/11.
        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc), total: 1200m);
        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc), total: 1000m);
        await db.SaveChangesAsync();

        var resultado = await s.Resumos.EnviarSemanalAsync(banco.TenantId, RelatoriosBanco.Hoje, manual: false, CancellationToken.None);

        Assert.True(resultado.Enviado);
        var evento = s.Despachante.Primeiro(RelatoriosEventKeys.Weekly)!;

        foreach (var chave in ChavesDoSemanal)
            Assert.True(evento.Variables.ContainsKey(chave), $"Falta a variável {chave} no resumo da semana.");

        Assert.Equal("30/11 a 06/12", evento.Variables["resumo.periodo"]);
        Assert.Equal("R$ 1.200,00", evento.Variables["resumo.faturamento"]);
        Assert.Equal("+20%", evento.Variables["resumo.variacao"]);
    }

    [Fact]
    public void Variacao_fala_portugues_em_todos_os_casos()
    {
        Assert.Equal("+20%", SummaryService.Variacao(1200m, 1000m));
        Assert.Equal("−25%", SummaryService.Variacao(750m, 1000m));
        Assert.Equal("igual", SummaryService.Variacao(1000m, 1000m));
        Assert.Equal("igual", SummaryService.Variacao(0m, 0m));
        // Sem base de comparação não se inventa "+100%": a semana anterior foi zero.
        Assert.Equal("sem base", SummaryService.Variacao(500m, 0m));
    }

    [Fact]
    public void Dinheiro_nulo_e_travessao_e_dinheiro_zero_e_zero()
    {
        Assert.Equal("—", SummaryService.Dinheiro(null));
        Assert.Equal("R$ 0,00", SummaryService.Dinheiro(0m));
        Assert.Equal("R$ 1.234,56", SummaryService.Dinheiro(1234.56m));
    }

    [Fact]
    public async Task Historico_lista_o_que_saiu_do_mais_recente_para_o_mais_antigo()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await s.Resumos.EnviarDiarioAsync(banco.TenantId, RelatoriosBanco.Hoje.AddDays(-1), manual: false, CancellationToken.None);
        s.Relogio.Agora = RelatoriosBanco.AgoraUtc.AddMinutes(5);
        await s.Resumos.EnviarDiarioAsync(banco.TenantId, RelatoriosBanco.Hoje, manual: false, CancellationToken.None);

        var historico = await s.Resumos.HistoricoAsync(banco.TenantId, 10, CancellationToken.None);

        Assert.Equal(2, historico.Count);
        Assert.Equal(RelatoriosBanco.Hoje, historico[0].Dia);
        Assert.Equal("Resumo do dia", historico[0].Rotulo);
        Assert.False(string.IsNullOrWhiteSpace(historico[0].Destino));
    }

    // ───────────────────────── Jobs ─────────────────────────

    [Fact]
    public async Task Job_diario_so_dispara_na_janela_da_hora_configurada()
    {
        using var banco = new RelatoriosBanco(s => s.DailySummaryHour = 19);
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var job = new DailySummaryJob(db, s.Resumos);

        var dia = RelatoriosBanco.Hoje.ToDateTime(TimeOnly.MinValue);

        await job.RunAsync(banco.TenantId, dia.AddHours(18).AddMinutes(59), CancellationToken.None);
        Assert.Equal(0, s.Despachante.Quantos(RelatoriosEventKeys.DailyOwner));

        await job.RunAsync(banco.TenantId, dia.AddHours(20).AddMinutes(1), CancellationToken.None);
        Assert.Equal(0, s.Despachante.Quantos(RelatoriosEventKeys.DailyOwner));

        await job.RunAsync(banco.TenantId, dia.AddHours(19).AddMinutes(5), CancellationToken.None);
        Assert.Equal(1, s.Despachante.Quantos(RelatoriosEventKeys.DailyOwner));

        // Segundo tick dentro da MESMA janela (reinício da API às 19:10): a tabela segura.
        await job.RunAsync(banco.TenantId, dia.AddHours(19).AddMinutes(10), CancellationToken.None);
        Assert.Equal(1, s.Despachante.Quantos(RelatoriosEventKeys.DailyOwner));
    }

    [Fact]
    public async Task Job_semanal_so_dispara_na_segunda_e_so_com_a_flag_ligada()
    {
        using var banco = new RelatoriosBanco(s => s.WeeklySummaryEnabled = true);
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var job = new WeeklySummaryJob(db, s.Resumos);

        var terca = new DateTime(2026, 12, 8, 8, 10, 0);
        await job.RunAsync(banco.TenantId, terca, CancellationToken.None);
        Assert.Equal(0, s.Despachante.Quantos(RelatoriosEventKeys.Weekly));

        var segunda = new DateTime(2026, 12, 7, 8, 10, 0);
        await job.RunAsync(banco.TenantId, segunda, CancellationToken.None);
        Assert.Equal(1, s.Despachante.Quantos(RelatoriosEventKeys.Weekly));
    }

    [Fact]
    public async Task Job_semanal_desligado_por_padrao_nao_manda_nada()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var job = new WeeklySummaryJob(db, s.Resumos);

        await job.RunAsync(banco.TenantId, new DateTime(2026, 12, 7, 8, 10, 0), CancellationToken.None);

        Assert.Equal(0, s.Despachante.Quantos(RelatoriosEventKeys.Weekly));
    }

    // ───────────────────────── Seed ─────────────────────────

    [Fact]
    public async Task Seed_demo_cria_historico_e_e_idempotente()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.NovoSemTenant();

        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: RelatoriosBanco.AgoraUtc.AddDays(-2), total: 500m);
        await db.SaveChangesAsync();

        await SeedData.SeedRelatoriosDemoAsync(db, banco.TenantId, CancellationToken.None);
        var primeira = await db.ScheduledReportRuns.IgnoreQueryFilters()
            .CountAsync(r => r.TenantId == banco.TenantId);

        // Roda de novo (todo arranque com Seed:Demo=true roda os hooks): não duplica nada.
        await SeedData.SeedRelatoriosDemoAsync(db, banco.TenantId, CancellationToken.None);
        var segunda = await db.ScheduledReportRuns.IgnoreQueryFilters()
            .CountAsync(r => r.TenantId == banco.TenantId);

        Assert.Equal(SeedData.DiasDeResumoDemo + 1, primeira); // + o semanal
        Assert.Equal(primeira, segunda);
    }
}
