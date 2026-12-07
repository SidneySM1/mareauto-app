using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Execution;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Execucao;

/// <summary>
/// Apontamento de tempo (EXE-02; RN-21/RN-22). O que estes testes protegem:
/// um aberto por usuário, relógio do servidor, e as transições T10/T19 saindo do início do cronômetro.
/// </summary>
public class WorkLogServiceTests
{
    [Fact]
    public async Task Iniciar_em_OS_aprovada_dispara_T19_e_publica_in_progress()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.Approved);
        await banco.CriarOrcamentoAsync(db, os);

        var r = await s.Apontamentos.IniciarAsync(new IniciarApontamento(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico Teste", WorkLogType.Work), default);

        Assert.True(r.Ok);
        Assert.Equal("T19", r.Transicao);
        Assert.Contains(OsEventKeys.InProgress, s.Despachante.Chaves);

        var recarregada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.InProgress, recarregada.Status);
    }

    [Fact]
    public async Task Iniciar_diagnostico_em_OS_recebida_dispara_T10_sem_evento_de_cliente()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.CheckedIn);

        var r = await s.Apontamentos.IniciarAsync(new IniciarApontamento(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico Teste", WorkLogType.Diagnosis), default);

        Assert.True(r.Ok);
        Assert.Equal("T10", r.Transicao);
        // T10 não tem evento no catálogo de NOTIFICACOES §3: o cliente não é avisado de diagnóstico.
        Assert.Empty(s.Despachante.Chaves);

        var recarregada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.Diagnosing, recarregada.Status);
    }

    [Fact]
    public async Task Um_apontamento_aberto_por_usuario_abrir_outro_fecha_o_anterior_com_OtherJob()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var primeira = await banco.CriarOsAsync(db, ServiceOrderStatus.Approved);
        await banco.CriarOrcamentoAsync(db, primeira);
        var segunda = await banco.CriarOsAsync(db, ServiceOrderStatus.Approved, veiculoId: banco.VeiculoId);
        await banco.CriarOrcamentoAsync(db, segunda);

        await s.Apontamentos.IniciarAsync(new IniciarApontamento(
            banco.TenantId, primeira.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico", WorkLogType.Work), default);

        var r = await s.Apontamentos.IniciarAsync(new IniciarApontamento(
            banco.TenantId, segunda.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico", WorkLogType.Work), default);

        Assert.True(r.Ok);
        Assert.NotNull(r.FechadoAntes);
        Assert.Equal(PauseReason.OtherJob, r.FechadoAntes!.PauseReason);
        Assert.Equal(primeira.Number, r.FechadoAntesOsNumero);

        var abertos = await db.WorkLogs.AsNoTracking()
            .Where(w => w.UserId == banco.MecanicoId && w.EndedAt == null).CountAsync();
        Assert.Equal(1, abertos);
    }

    [Fact]
    public async Task Dois_mecanicos_podem_ter_apontamento_aberto_ao_mesmo_tempo()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.Approved);
        await banco.CriarOrcamentoAsync(db, os);

        await s.Apontamentos.IniciarAsync(new IniciarApontamento(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico", WorkLogType.Work), default);
        await s.Apontamentos.IniciarAsync(new IniciarApontamento(
            banco.TenantId, os.Id, banco.OutroMecanicoId, UserRole.Mechanic, "Outro", WorkLogType.Work), default);

        var abertos = await db.WorkLogs.AsNoTracking().Where(w => w.EndedAt == null).CountAsync();
        Assert.Equal(2, abertos);
    }

    [Fact]
    public async Task Toque_duplo_no_mesmo_item_nao_cria_dois_apontamentos()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.Approved);
        var itens = await banco.CriarOrcamentoAsync(db, os);
        var pedido = new IniciarApontamento(banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico",
            WorkLogType.Work, itens[0]);

        var primeiro = await s.Apontamentos.IniciarAsync(pedido, default);
        var segundo = await s.Apontamentos.IniciarAsync(pedido, default);

        Assert.True(segundo.Ok);
        Assert.Equal(primeiro.WorkLog!.Id, segundo.WorkLog!.Id);
        Assert.Null(segundo.FechadoAntes);
        Assert.Equal(1, await db.WorkLogs.AsNoTracking().CountAsync());
    }

    [Fact]
    public async Task Iniciar_marca_o_item_como_em_andamento()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.Approved);
        var itens = await banco.CriarOrcamentoAsync(db, os);

        await s.Apontamentos.IniciarAsync(new IniciarApontamento(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico", WorkLogType.Work, itens[0]), default);

        var item = await s.Ponte.ItemAsync(banco.TenantId, os.Id, itens[0], default);
        Assert.Equal("InProgress", item!.Execucao);
    }

    [Fact]
    public async Task Pausar_por_peca_sugere_parar_a_OS_e_fecha_com_o_motivo()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        await banco.CriarOrcamentoAsync(db, os);
        await s.Apontamentos.IniciarAsync(new IniciarApontamento(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico", WorkLogType.Work), default);

        var r = await s.Apontamentos.PausarAsync(new PausarApontamento(
            banco.TenantId, os.Id, banco.MecanicoId, PauseReason.WaitingPart, "falta o kit"), default);

        Assert.True(r.Ok);
        Assert.Equal("aguardando_pecas", r.Sugestao);
        Assert.Equal(PauseReason.WaitingPart, r.WorkLog!.PauseReason);
        Assert.NotNull(r.WorkLog.EndedAt);

        // Pausar NÃO muda o status: T20/T22 exigem pedido de peça registrado (RN-23).
        var recarregada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.InProgress, recarregada.Status);
    }

    [Fact]
    public async Task Pausar_sem_cronometro_rodando_devolve_erro_que_diz_o_que_fazer()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);

        var r = await s.Apontamentos.PausarAsync(new PausarApontamento(
            banco.TenantId, os.Id, banco.MecanicoId, PauseReason.Break), default);

        Assert.False(r.Ok);
        Assert.Equal(ExecucaoErro.Codigos.OperacaoInvalida, r.Erro!.Code);
        Assert.Contains("Iniciar", r.Erro.Mensagem);
    }

    [Fact]
    public async Task Nao_aponta_em_OS_aguardando_pecas_e_explica_o_caminho()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.WaitingParts);

        var r = await s.Apontamentos.IniciarAsync(new IniciarApontamento(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico", WorkLogType.Work), default);

        Assert.False(r.Ok);
        Assert.Equal(ExecucaoErro.Codigos.TransicaoInvalida, r.Erro!.Code);
        Assert.Contains(r.Erro.Motivos!, m => m.Contains("entregue"));
    }

    [Fact]
    public async Task Lancamento_manual_exige_nota_e_periodo_valido()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var agora = DateTime.UtcNow;

        var semNota = await s.Apontamentos.LancarManualAsync(new ApontamentoManual(
            banco.TenantId, os.Id, banco.MecanicoId, banco.GerenteId, "Gerente", WorkLogType.Work,
            agora.AddHours(-2), agora.AddHours(-1), "  "), default);
        Assert.False(semNota.Ok);

        var invertido = await s.Apontamentos.LancarManualAsync(new ApontamentoManual(
            banco.TenantId, os.Id, banco.MecanicoId, banco.GerenteId, "Gerente", WorkLogType.Work,
            agora.AddHours(-1), agora.AddHours(-2), "esqueci de apontar"), default);
        Assert.False(invertido.Ok);

        var longo = await s.Apontamentos.LancarManualAsync(new ApontamentoManual(
            banco.TenantId, os.Id, banco.MecanicoId, banco.GerenteId, "Gerente", WorkLogType.Work,
            agora.AddHours(-40), agora, "esqueci de apontar"), default);
        Assert.False(longo.Ok);

        var ok = await s.Apontamentos.LancarManualAsync(new ApontamentoManual(
            banco.TenantId, os.Id, banco.MecanicoId, banco.GerenteId, "Gerente", WorkLogType.Work,
            agora.AddHours(-2), agora.AddHours(-1), "esqueci de apontar"), default);

        Assert.True(ok.Ok);
        Assert.Equal(60, ok.WorkLog!.Minutes);
        Assert.Equal(WorkLogSource.Manual, ok.WorkLog.Source);
        // Lançamento manual não é começo de serviço: nenhuma transição.
        Assert.Null(ok.Transicao);
    }

    [Fact]
    public async Task Totais_somam_o_apontamento_aberto_pelo_decorrido()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var itens = await banco.CriarOrcamentoAsync(db, os);

        // Fechado de 30 min, lançado à mão. O instante base é calculado UMA vez: dois `UtcNow`
        // seguidos diferem por microssegundos e o arredondamento para cima viraria 31 min.
        var inicio = DateTime.UtcNow.AddHours(-3);
        await s.Apontamentos.LancarManualAsync(new ApontamentoManual(
            banco.TenantId, os.Id, banco.MecanicoId, banco.GerenteId, "Gerente", WorkLogType.Work,
            inicio, inicio.AddMinutes(30), "apontado depois", itens[0]), default);

        // Aberto, começado há 10 minutos: gravado direto para o teste não depender de espera real.
        db.WorkLogs.Add(new Domain.Entities.WorkLog
        {
            TenantId = banco.TenantId,
            ServiceOrderId = os.Id,
            QuoteItemId = itens[0],
            UserId = banco.MecanicoId,
            Type = WorkLogType.Work,
            StartedAt = DateTime.UtcNow.AddMinutes(-10),
        });
        await db.SaveChangesAsync();

        var totais = await s.Apontamentos.DaOsAsync(banco.TenantId, os.Id, default);

        Assert.Equal(2, totais.Apontamentos.Count);
        // 30 fechados + o decorrido do aberto (10 min, arredondado para cima).
        Assert.InRange(totais.MinutosTotais, 40, 42);
        Assert.InRange(totais.PorItem[itens[0]], 40, 42);
        Assert.InRange(totais.PorUsuario[banco.MecanicoId], 40, 42);
    }

    [Fact]
    public void Relogio_do_servidor_fechar_nunca_grava_minutos_negativos()
    {
        var apontamento = new Domain.Entities.WorkLog { StartedAt = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc) };

        // Servidor ajustado para trás entre o início e o fim: minuto negativo seria pior que zero.
        apontamento.Fechar(new DateTime(2026, 12, 6, 11, 59, 0, DateTimeKind.Utc));

        Assert.Equal(0, apontamento.Minutes);
        Assert.Equal(apontamento.StartedAt, apontamento.EndedAt);
    }

    [Fact]
    public void Fechar_duas_vezes_nao_muda_o_que_ja_foi_gravado()
    {
        var apontamento = new Domain.Entities.WorkLog { StartedAt = DateTime.UtcNow.AddMinutes(-20) };
        apontamento.Fechar(DateTime.UtcNow, PauseReason.Break);
        var minutos = apontamento.Minutes;

        apontamento.Fechar(DateTime.UtcNow.AddHours(5), PauseReason.Other);

        Assert.Equal(minutos, apontamento.Minutes);
        Assert.Equal(PauseReason.Break, apontamento.PauseReason);
    }

    [Theory]
    [InlineData(ServiceOrderStatus.CheckedIn, WorkLogType.Diagnosis, ServiceOrderStatus.Diagnosing)]
    [InlineData(ServiceOrderStatus.Approved, WorkLogType.Work, ServiceOrderStatus.InProgress)]
    [InlineData(ServiceOrderStatus.Ready, WorkLogType.Rework, ServiceOrderStatus.InProgress)]
    public void Alvo_da_transicao_segue_a_tabela_de_DOMINIO_3(ServiceOrderStatus de, WorkLogType tipo, ServiceOrderStatus esperado)
    {
        Assert.Equal(esperado, WorkLogService.AlvoDaTransicao(de, tipo));
    }

    [Theory]
    [InlineData(ServiceOrderStatus.InProgress)]
    [InlineData(ServiceOrderStatus.Diagnosing)]
    public void Status_em_andamento_aponta_sem_transicao(ServiceOrderStatus status)
    {
        Assert.Null(WorkLogService.AlvoDaTransicao(status, WorkLogType.Work));
        Assert.True(WorkLogService.PodeApontarSemTransicao(status));
    }
}
