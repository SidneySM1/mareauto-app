using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Execution;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Execucao;

/// <summary>
/// "Marcar pronto" (EXE-06; T23) e o pátio (EXE-01) — inclusive a reatribuição em lote de EQP-04.
/// </summary>
public class ReadyServiceTests
{
    [Fact]
    public async Task Item_aprovado_em_aberto_impede_o_pronto_e_diz_qual()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        await banco.CriarOrcamentoAsync(db, os,
            ("Troca de pastilhas", ApprovalStatus.Approved),
            ("Troca de discos", ApprovalStatus.Approved));

        var conferencia = await s.Pronto.ConferirAsync(banco.TenantId, os.Id, UserRole.Mechanic, default);

        Assert.False(conferencia.PodeMarcar);
        Assert.Equal(2, conferencia.ItensAprovados);
        Assert.Contains("Troca de pastilhas", conferencia.ItensEmAberto);

        var r = await s.Pronto.MarcarProntoAsync(new PedidoDePronto(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico"), default);

        Assert.False(r.Ok);
        Assert.Equal(ExecucaoErro.Codigos.TransicaoInvalida, r.Erro!.Code);
        Assert.NotEmpty(r.Erro.Motivos!);
        Assert.Equal(ServiceOrderStatus.InProgress,
            (await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id)).Status);
    }

    [Fact]
    public async Task Marcar_todos_como_executados_conclui_os_itens_e_aplica_T23()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var itens = await banco.CriarOrcamentoAsync(db, os,
            ("Troca de pastilhas", ApprovalStatus.Approved),
            ("Troca de discos", ApprovalStatus.Approved),
            ("Alinhamento", ApprovalStatus.Rejected));

        await s.Apontamentos.IniciarAsync(new IniciarApontamento(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico", WorkLogType.Work, itens[0]), default);

        var r = await s.Pronto.MarcarProntoAsync(new PedidoDePronto(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico",
            MarcarTodosComoExecutados: true), default);

        Assert.True(r.Ok);
        Assert.Equal(2, r.ItensConcluidos);
        Assert.Equal(1, r.CronometrosFechados);
        Assert.Contains(OsEventKeys.Ready, s.Despachante.Chaves);

        var recarregada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.Ready, recarregada.Status);
        Assert.NotNull(recarregada.ReadyAt);

        // O item recusado NÃO é marcado como feito.
        var todos = await s.Ponte.ItensAsync(banco.TenantId, os.Id, default);
        Assert.Equal("NotStarted", todos.First(i => i.Descricao == "Alinhamento").Execucao);
        Assert.All(todos.Where(i => i.Aprovado), i => Assert.Equal("Done", i.Execucao));

        // Nenhum cronômetro fica rodando numa OS pronta.
        Assert.False(await db.WorkLogs.AnyAsync(w => w.ServiceOrderId == os.Id && w.EndedAt == null));
    }

    [Fact]
    public async Task Item_pulado_com_motivo_tambem_libera_o_pronto_RN24()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var itens = await banco.CriarOrcamentoAsync(db, os, ("Troca de pastilhas", ApprovalStatus.Approved));

        var semMotivo = await s.Patio.AtualizarExecucaoDeItemAsync(banco.TenantId, os.Id, itens[0], "Skipped",
            null, null, null, banco.MecanicoId, "Mecânico", default);
        Assert.False(semMotivo.Ok);

        var comMotivo = await s.Patio.AtualizarExecucaoDeItemAsync(banco.TenantId, os.Id, itens[0], "Skipped",
            null, "cliente pediu para não fazer agora", null, banco.MecanicoId, "Mecânico", default);
        Assert.True(comMotivo.Ok);
        Assert.Equal("Skipped", comMotivo.Item!.Execucao);

        var r = await s.Pronto.MarcarProntoAsync(new PedidoDePronto(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico"), default);

        Assert.True(r.Ok);
        Assert.Equal(0, r.ItensConcluidos);
    }

    [Fact]
    public async Task Checklist_obrigatorio_incompleto_bloqueia_o_pronto_quando_a_flag_esta_ligada()
    {
        using var banco = new ExecucaoBanco(s => s.RequireChecklistOnReady = true);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await banco.SemearChecklistsAsync(db);
        var freios = await db.ChecklistTemplates.Include(t => t.Items)
            .FirstAsync(t => t.Name == ChecklistSeedDefaults.NomeFreios);
        freios.IsRequiredOnReady = true;
        await db.SaveChangesAsync();

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        await banco.CriarOrcamentoAsync(db, os, ("Troca de pastilhas", ApprovalStatus.Approved));

        var r = await s.Pronto.MarcarProntoAsync(new PedidoDePronto(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico",
            MarcarTodosComoExecutados: true), default);

        Assert.False(r.Ok);
        Assert.Contains(r.Erro!.Motivos!, m => m.Contains(ChecklistSeedDefaults.NomeFreios));

        // Responder o checklist libera.
        foreach (var item in freios.Items)
            await s.Checklists.ResponderAsync(new RespostaDeChecklist(
                banco.TenantId, os.Id, freios.Id, item.Id, ChecklistState.Ok, banco.MecanicoId), default);

        var segunda = await s.Pronto.MarcarProntoAsync(new PedidoDePronto(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico",
            MarcarTodosComoExecutados: true), default);

        Assert.True(segunda.Ok);
    }

    [Fact]
    public async Task OS_aguardando_pecas_nao_pode_ir_para_pronto()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.WaitingParts);

        var conferencia = await s.Pronto.ConferirAsync(banco.TenantId, os.Id, UserRole.Mechanic, default);

        Assert.False(conferencia.PodeMarcar);
        Assert.Contains(conferencia.Motivos, m => m.Contains("aguardando peças"));
    }

    [Fact]
    public async Task Auxiliar_nao_marca_pronto()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        await banco.CriarOrcamentoAsync(db, os, ("Troca de pastilhas", ApprovalStatus.Approved));

        var r = await s.Pronto.MarcarProntoAsync(new PedidoDePronto(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.MechanicAssistant, "Auxiliar",
            MarcarTodosComoExecutados: true), default);

        Assert.False(r.Ok);
        Assert.True(r.Erro!.SemPermissao);
    }

    // ───────────────────────── pátio ─────────────────────────

    [Fact]
    public async Task Patio_ordena_em_execucao_depois_cliente_aguardando_depois_prazo()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var veiculos = await db.Vehicles.AsNoTracking().Select(v => v.Id).ToListAsync();

        var aguardando = await banco.CriarOsAsync(db, ServiceOrderStatus.CheckedIn, veiculoId: veiculos[0]);
        aguardando.CustomerWaiting = true;
        aguardando.PromisedAt = DateTime.UtcNow.AddHours(6);

        var emExecucao = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress, veiculoId: veiculos[0]);
        emExecucao.PromisedAt = DateTime.UtcNow.AddHours(8);

        var comum = await banco.CriarOsAsync(db, ServiceOrderStatus.Approved, veiculoId: veiculos[0]);
        comum.PromisedAt = DateTime.UtcNow.AddHours(2);
        await db.SaveChangesAsync();

        var patio = await s.Patio.CardsAsync(banco.TenantId, PatioService.Filtro.Todas, null, banco.MecanicoId,
            apenasDoUsuario: true, default);

        Assert.Equal(3, patio.Cards.Count);
        Assert.Equal(emExecucao.Id, patio.Cards[0].Os.Id);
        Assert.Equal(aguardando.Id, patio.Cards[1].Os.Id);
        Assert.Equal(comum.Id, patio.Cards[2].Os.Id);
    }

    [Fact]
    public async Task Patio_do_mecanico_so_mostra_as_OS_dele()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var minha = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress, banco.MecanicoId);
        await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress, banco.OutroMecanicoId);

        var meu = await s.Patio.CardsAsync(banco.TenantId, PatioService.Filtro.Todas, null, banco.MecanicoId,
            apenasDoUsuario: true, default);
        var geral = await s.Patio.CardsAsync(banco.TenantId, PatioService.Filtro.Todas, null, banco.GerenteId,
            apenasDoUsuario: false, default);

        Assert.Single(meu.Cards);
        Assert.Equal(minha.Id, meu.Cards[0].Os.Id);
        Assert.Equal(2, geral.Cards.Count);
        Assert.NotEmpty(geral.Cargas);
    }

    [Fact]
    public async Task Filtro_aguardando_pecas_traz_so_as_paradas()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var parada = await banco.CriarOsAsync(db, ServiceOrderStatus.WaitingParts);

        var patio = await s.Patio.CardsAsync(banco.TenantId, PatioService.Filtro.AguardandoPecas, null,
            banco.MecanicoId, apenasDoUsuario: true, default);

        Assert.Single(patio.Cards);
        Assert.Equal(parada.Id, patio.Cards[0].Os.Id);
    }

    [Theory]
    [InlineData(ServiceOrderStatus.Approved, false, 0, 0, "iniciar")]
    [InlineData(ServiceOrderStatus.InProgress, true, 2, 1, "pausar")]
    [InlineData(ServiceOrderStatus.InProgress, false, 2, 2, "marcar_pronto")]
    [InlineData(ServiceOrderStatus.InProgress, false, 2, 1, "retomar")]
    [InlineData(ServiceOrderStatus.WaitingParts, false, 2, 0, "ver")]
    [InlineData(ServiceOrderStatus.Ready, false, 2, 2, "ver")]
    public void Acao_primaria_do_card_e_sempre_a_proxima_certa(ServiceOrderStatus status, bool cronometro,
        int aprovados, int concluidos, string esperada)
    {
        var os = new Domain.Entities.ServiceOrder { Status = status };
        Assert.Equal(esperada, PatioService.AcaoPrimaria(os, cronometro, aprovados, concluidos));
    }

    [Fact]
    public async Task Reatribuicao_em_lote_move_as_OS_abertas_e_publica_assigned()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var veiculos = await db.Vehicles.AsNoTracking().Select(v => v.Id).ToListAsync();
        await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress, banco.MecanicoId, veiculos[0]);
        await banco.CriarOsAsync(db, ServiceOrderStatus.Approved, banco.MecanicoId, veiculos[0]);
        var entregue = await banco.CriarOsAsync(db, ServiceOrderStatus.Delivered, banco.MecanicoId, veiculos[0]);

        var r = await s.Patio.ReatribuirEmLoteAsync(banco.TenantId, banco.MecanicoId, banco.OutroMecanicoId, null,
            banco.GerenteId, "Gerente", default);

        Assert.True(r.Ok);
        Assert.Equal(2, r.Reatribuidas);
        Assert.Contains(OsEventKeys.Assigned, s.Despachante.Chaves);

        // OS fechada não é movida.
        var fechada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == entregue.Id);
        Assert.Equal(banco.MecanicoId, fechada.LeadMechanicId);
    }

    [Fact]
    public async Task Reatribuicao_recusa_destino_invalido()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var mesma = await s.Patio.ReatribuirEmLoteAsync(banco.TenantId, banco.MecanicoId, banco.MecanicoId, null,
            banco.GerenteId, "Gerente", default);
        Assert.False(mesma.Ok);

        // Estoquista não recebe OS do pátio.
        var papelErrado = await s.Patio.ReatribuirEmLoteAsync(banco.TenantId, banco.MecanicoId, banco.EstoquistaId, null,
            banco.GerenteId, "Gerente", default);
        Assert.False(papelErrado.Ok);

        var inexistente = await s.Patio.ReatribuirEmLoteAsync(banco.TenantId, banco.MecanicoId, Guid.CreateVersion7(), null,
            banco.GerenteId, "Gerente", default);
        Assert.False(inexistente.Ok);
        Assert.True(inexistente.Erro!.NaoEncontrado);
    }

    [Fact]
    public async Task Item_bloqueado_exige_o_motivo_do_bloqueio()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var itens = await banco.CriarOrcamentoAsync(db, os);

        var sem = await s.Patio.AtualizarExecucaoDeItemAsync(banco.TenantId, os.Id, itens[0], "Blocked",
            null, null, null, banco.MecanicoId, "Mecânico", default);
        Assert.False(sem.Ok);

        var com = await s.Patio.AtualizarExecucaoDeItemAsync(banco.TenantId, os.Id, itens[0], "Blocked",
            "ThirdParty", null, null, banco.MecanicoId, "Mecânico", default);
        Assert.True(com.Ok);
        Assert.Equal("ThirdParty", com.Item!.MotivoBloqueio);

        var statusInvalido = await s.Patio.AtualizarExecucaoDeItemAsync(banco.TenantId, os.Id, itens[0], "Terminado",
            null, null, null, banco.MecanicoId, "Mecânico", default);
        Assert.False(statusInvalido.Ok);
    }
}
