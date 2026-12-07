using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Execution;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Execucao;

/// <summary>
/// Checklists (EXE-05; RN-25): seed idempotente dos quatro modelos padrão, resposta por item (UPSERT),
/// gate de "pronto" e o achado que vira item de orçamento.
/// </summary>
public class ChecklistServiceTests
{
    [Fact]
    public async Task Seed_cria_os_quatro_modelos_padrao_e_e_idempotente()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.NovoSemTenant();

        var primeira = await banco.SemearChecklistsAsync(db);
        var segunda = await banco.SemearChecklistsAsync(db);

        Assert.True(primeira > 0);
        // Rodar de novo (todo arranque com Seed:Demo=true) não cria nada.
        Assert.Equal(0, segunda);

        var modelos = await db.ChecklistTemplates.IgnoreQueryFilters()
            .Where(t => t.TenantId == banco.TenantId).Select(t => t.Name).ToListAsync();

        Assert.Equal(4, modelos.Count);
        Assert.Contains(ChecklistSeedDefaults.NomeEntrada, modelos);
        Assert.Contains(ChecklistSeedDefaults.NomeRevisaoGeral, modelos);
        Assert.Contains(ChecklistSeedDefaults.NomeFreios, modelos);
        Assert.Contains(ChecklistSeedDefaults.NomeSuspensao, modelos);
    }

    [Fact]
    public async Task Seed_liga_o_item_ao_tipo_de_manutencao_pelo_codigo()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.NovoSemTenant();

        var tipoPastilhas = await banco.CriarTipoDeManutencaoAsync(db, MaintenanceTypeCodes.BrakePads, MaintenanceCriticality.Safety);
        await banco.SemearChecklistsAsync(db);

        var itensLigados = await db.ChecklistItems.IgnoreQueryFilters()
            .Where(i => i.TenantId == banco.TenantId && i.MaintenanceTypeId == tipoPastilhas)
            .CountAsync();

        // "Pastilhas de freio" aparece na Revisão geral e no checklist de Freios.
        Assert.True(itensLigados >= 2);
    }

    [Fact]
    public async Task Seed_recria_item_padrao_que_a_oficina_apagou()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.NovoSemTenant();
        await banco.SemearChecklistsAsync(db);

        var modelo = await db.ChecklistTemplates.IgnoreQueryFilters().Include(t => t.Items)
            .FirstAsync(t => t.TenantId == banco.TenantId && t.Name == ChecklistSeedDefaults.NomeFreios);
        var alvo = modelo.Items.First();
        db.ChecklistItems.Remove(alvo);
        await db.SaveChangesAsync();

        var criados = await banco.SemearChecklistsAsync(db);

        Assert.Equal(1, criados);
        var rotulos = await db.ChecklistItems.IgnoreQueryFilters()
            .Where(i => i.TemplateId == modelo.Id).Select(i => i.Label).ToListAsync();
        Assert.Contains(alvo.Label, rotulos);
    }

    [Fact]
    public async Task Responder_e_UPSERT_por_item_e_nao_cria_historico()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await banco.SemearChecklistsAsync(db);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var modelo = await db.ChecklistTemplates.Include(t => t.Items).FirstAsync(t => t.Kind == ChecklistKind.CheckIn);
        var item = modelo.Items.OrderBy(i => i.SortOrder).First();

        await s.Checklists.ResponderAsync(new RespostaDeChecklist(
            banco.TenantId, os.Id, modelo.Id, item.Id, ChecklistState.Ok, banco.MecanicoId), default);
        var segunda = await s.Checklists.ResponderAsync(new RespostaDeChecklist(
            banco.TenantId, os.Id, modelo.Id, item.Id, ChecklistState.Replace, banco.MecanicoId, Nota: "no limite"), default);

        Assert.True(segunda.Ok);
        Assert.Equal(1, await db.ChecklistResults.CountAsync(r => r.ServiceOrderId == os.Id && r.ChecklistItemId == item.Id));
        var resultado = await db.ChecklistResults.AsNoTracking().FirstAsync(r => r.ChecklistItemId == item.Id);
        Assert.Equal(ChecklistState.Replace, resultado.State);
        Assert.Equal("no limite", resultado.Note);
    }

    [Fact]
    public async Task Pressao_fora_da_faixa_e_recusada()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await banco.SemearChecklistsAsync(db);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var modelo = await db.ChecklistTemplates.Include(t => t.Items).FirstAsync(t => t.Kind == ChecklistKind.CheckIn);
        var pneu = modelo.Items.First(i => i.TirePosition != null);

        var r = await s.Checklists.ResponderAsync(new RespostaDeChecklist(
            banco.TenantId, os.Id, modelo.Id, pneu.Id, ChecklistState.Ok, banco.MecanicoId, PressaoPsi: 999), default);

        Assert.False(r.Ok);
        Assert.Equal(ExecucaoErro.Codigos.Validacao, r.Erro!.Code);
    }

    [Fact]
    public async Task Obrigatorio_incompleto_lista_o_item_que_falta_pelo_nome()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await banco.SemearChecklistsAsync(db);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);

        var freios = await db.ChecklistTemplates.Include(t => t.Items)
            .FirstAsync(t => t.Name == ChecklistSeedDefaults.NomeFreios);
        freios.IsRequiredOnReady = true;
        await db.SaveChangesAsync();

        var pendencias = await s.Checklists.PendenciasObrigatoriasAsync(banco.TenantId, os.Id, default);

        Assert.False(await s.Checklists.ObrigatoriosCompletosAsync(banco.TenantId, os.Id, default));
        Assert.Equal(freios.Items.Count, pendencias.Count);
        Assert.All(pendencias, p => Assert.Contains(ChecklistSeedDefaults.NomeFreios, p));

        // Responder tudo zera a pendência.
        foreach (var item in freios.Items)
            await s.Checklists.ResponderAsync(new RespostaDeChecklist(
                banco.TenantId, os.Id, freios.Id, item.Id, ChecklistState.Ok, banco.MecanicoId), default);

        Assert.True(await s.Checklists.ObrigatoriosCompletosAsync(banco.TenantId, os.Id, default));
    }

    [Fact]
    public async Task Sem_modelo_obrigatorio_o_gate_nao_inventa_pendencia()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await banco.SemearChecklistsAsync(db);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);

        Assert.True(await s.Checklists.ObrigatoriosCompletosAsync(banco.TenantId, os.Id, default));
        Assert.Empty(await s.Checklists.PendenciasObrigatoriasAsync(banco.TenantId, os.Id, default));
    }

    [Fact]
    public async Task Progresso_conta_so_o_que_foi_respondido()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await banco.SemearChecklistsAsync(db);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var modelo = await db.ChecklistTemplates.Include(t => t.Items).FirstAsync(t => t.Kind == ChecklistKind.CheckIn);

        await s.Checklists.ResponderAsync(new RespostaDeChecklist(
            banco.TenantId, os.Id, modelo.Id, modelo.Items.First().Id, ChecklistState.Ok, banco.MecanicoId), default);

        var lista = await s.Checklists.DaOsAsync(banco.TenantId, os.Id, default);
        var daEntrada = lista.First(c => c.Template.Id == modelo.Id);

        Assert.Equal(1, daEntrada.Respondidos);
        Assert.Equal(modelo.Items.Count, daEntrada.Total);
        Assert.Equal($"1/{modelo.Items.Count}", daEntrada.Progresso);
        Assert.False(daEntrada.Completo);
    }

    [Fact]
    public async Task Achado_de_seguranca_vira_item_de_orcamento_com_urgencia_Safety()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await banco.CriarTipoDeManutencaoAsync(db, MaintenanceTypeCodes.BrakePads, MaintenanceCriticality.Safety);
        await banco.SemearChecklistsAsync(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        await banco.CriarOrcamentoAsync(db, os);

        var modelo = await db.ChecklistTemplates.Include(t => t.Items)
            .FirstAsync(t => t.Name == ChecklistSeedDefaults.NomeFreios);
        var item = modelo.Items.First(i => i.MaintenanceTypeId != null);

        var resposta = await s.Checklists.ResponderAsync(new RespostaDeChecklist(
            banco.TenantId, os.Id, modelo.Id, item.Id, ChecklistState.Replace, banco.MecanicoId, Nota: "2 mm"), default);

        Assert.True(resposta.PodeAdicionarAoOrcamento);

        var r = await s.Checklists.AdicionarAoOrcamentoAsync(new AdicionarAoOrcamento(
            banco.TenantId, os.Id, resposta.Resultado!.Id, banco.MecanicoId, "Mecânico"), default);

        Assert.True(r.Ok);
        Assert.NotNull(r.QuoteItemId);

        var itens = await s.Ponte.ItensAsync(banco.TenantId, os.Id, default);
        var novo = itens.First(i => i.Id == r.QuoteItemId);
        Assert.Equal("Checklist", novo.Origem);
        Assert.Equal("Safety", novo.Urgencia);
        Assert.Equal("Pending", novo.Aprovacao);
        // Durante a execução o adicional entra no round seguinte e marca a OS (RN-14).
        Assert.Equal(2, novo.Round);
        Assert.True((await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id)).HasPendingQuote);

        // E não oferece duas vezes o mesmo achado.
        var repetido = await s.Checklists.AdicionarAoOrcamentoAsync(new AdicionarAoOrcamento(
            banco.TenantId, os.Id, resposta.Resultado.Id, banco.MecanicoId), default);
        Assert.False(repetido.Ok);
    }

    [Fact]
    public async Task Item_OK_nao_vira_orcamento()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await banco.SemearChecklistsAsync(db);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        await banco.CriarOrcamentoAsync(db, os);

        var modelo = await db.ChecklistTemplates.Include(t => t.Items).FirstAsync(t => t.Kind == ChecklistKind.CheckIn);
        var resposta = await s.Checklists.ResponderAsync(new RespostaDeChecklist(
            banco.TenantId, os.Id, modelo.Id, modelo.Items.First().Id, ChecklistState.Ok, banco.MecanicoId), default);

        var r = await s.Checklists.AdicionarAoOrcamentoAsync(new AdicionarAoOrcamento(
            banco.TenantId, os.Id, resposta.Resultado!.Id, banco.MecanicoId), default);

        Assert.False(r.Ok);
        Assert.Equal(ExecucaoErro.Codigos.OperacaoInvalida, r.Erro!.Code);
    }

    [Fact]
    public async Task Salvar_modelo_valida_nome_unico_itens_e_posicao_de_pneu()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var semItem = await s.Checklists.SalvarTemplateAsync(new TemplateParaSalvar(
            banco.TenantId, null, "Ar-condicionado", ChecklistKind.Inspection, false, false, true, 50, []), default);
        Assert.False(semItem.Ok);

        var ok = await s.Checklists.SalvarTemplateAsync(new TemplateParaSalvar(
            banco.TenantId, null, "Ar-condicionado", ChecklistKind.Inspection, false, false, true, 50,
            [new ItemParaSalvar(null, "Gás do sistema", "Conforto", 10)]), default);
        Assert.True(ok.Ok);

        var duplicado = await s.Checklists.SalvarTemplateAsync(new TemplateParaSalvar(
            banco.TenantId, null, "ar-condicionado", ChecklistKind.Inspection, false, false, true, 60,
            [new ItemParaSalvar(null, "Outro", null, 10)]), default);
        Assert.False(duplicado.Ok);

        var pneuInvalido = await s.Checklists.SalvarTemplateAsync(new TemplateParaSalvar(
            banco.TenantId, null, "Pneus", ChecklistKind.Inspection, false, false, true, 70,
            [new ItemParaSalvar(null, "Pneu X", null, 10, PosicaoDePneu: "XX")]), default);
        Assert.False(pneuInvalido.Ok);
        Assert.Contains("FL, FR, RL, RR", pneuInvalido.Erro!.Mensagem);
    }

    [Fact]
    public async Task Modelo_ja_usado_e_arquivado_e_nao_excluido()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await banco.SemearChecklistsAsync(db);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var modelo = await db.ChecklistTemplates.Include(t => t.Items).FirstAsync(t => t.Kind == ChecklistKind.CheckIn);

        await s.Checklists.ResponderAsync(new RespostaDeChecklist(
            banco.TenantId, os.Id, modelo.Id, modelo.Items.First().Id, ChecklistState.Ok, banco.MecanicoId), default);

        var r = await s.Checklists.ArquivarTemplateAsync(banco.TenantId, modelo.Id, banco.GerenteId, "Gerente", default);

        Assert.True(r.Ok);
        Assert.NotEmpty(r.Avisos);
        var atual = await db.ChecklistTemplates.AsNoTracking().FirstAsync(t => t.Id == modelo.Id);
        Assert.False(atual.IsActive);

        // Modelo nunca usado sai de vez.
        var novo = await s.Checklists.SalvarTemplateAsync(new TemplateParaSalvar(
            banco.TenantId, null, "Teste", ChecklistKind.Inspection, false, false, true, 90,
            [new ItemParaSalvar(null, "Item", null, 10)]), default);
        var excluido = await s.Checklists.ArquivarTemplateAsync(banco.TenantId, novo.Template!.Id, banco.GerenteId, "Gerente", default);

        Assert.True(excluido.Ok);
        Assert.False(await db.ChecklistTemplates.AnyAsync(t => t.Id == novo.Template.Id));
    }

    [Fact]
    public void Preco_do_servico_por_hora_usa_a_taxa_da_oficina_RN09()
    {
        var settings = new Domain.Entities.TenantSettings { DefaultHourlyRate = 120m };

        var fixo = new Domain.Entities.ServiceCatalogItem { PriceType = PriceType.Fixed, Price = 199.90m, StandardMinutes = 90 };
        Assert.Equal(199.90m, ChecklistService.PrecoDoServico(fixo, settings));

        var porHora = new Domain.Entities.ServiceCatalogItem { PriceType = PriceType.Hourly, StandardMinutes = 90 };
        Assert.Equal(180m, ChecklistService.PrecoDoServico(porHora, settings));

        var comTaxaPropria = new Domain.Entities.ServiceCatalogItem { PriceType = PriceType.Hourly, HourlyRate = 200m, StandardMinutes = 30 };
        Assert.Equal(100m, ChecklistService.PrecoDoServico(comTaxaPropria, settings));

        // Sem serviço do catálogo o item entra com preço zero: quem precifica é o orçamento.
        Assert.Equal(0m, ChecklistService.PrecoDoServico(null, settings));
    }
}
