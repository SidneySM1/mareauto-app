using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using MareAuto.Infrastructure.Services.NiveisEquipe.Jobs;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.NiveisEquipe;

/// <summary>
/// O lado EQUIPE do módulo <c>niveis</c> (NIVEIS §3). O que está travado aqui são as DECISÕES, não a
/// aritmética:
///
/// <list type="number">
///   <item><b>Queda exige confirmação humana</b> (§3.4): o cálculo sugere, o gerente aplica. É o
///   comportamento mais fácil de quebrar numa refatoração e o mais caro de descobrir em produção —
///   alguém rebaixado de madrugada sem ninguém ter decidido.</item>
///   <item><b>Aderência ao tempo padrão é FAIXA, não corrida</b> (§3.2): quem fecha em metade do
///   tempo de catálogo NÃO pontua mais que quem fecha no tempo. Premiar velocidade pura paga serviço
///   mal feito.</item>
///   <item><b>Só o que a pessoa controla</b> (§3.2): peça que atrasou sai do prazo cumprido, e o
///   retorno em garantia conta para quem fez o serviço ORIGINAL.</item>
///   <item><b>Métrica sem dado não zera</b>: cliente que não respondeu a pesquisa não é nota baixa.</item>
///   <item><b>Cada um vê o próprio número</b> (§3.4), e o do outro só com o mural ligado.</item>
/// </list>
/// </summary>
public class NiveisEquipeTests
{
    private const string Auxiliar = NiveisEquipeSeedDefaults.NomeAuxiliar;
    private const string Mecanico = NiveisEquipeSeedDefaults.NomeMecanico;
    private const string Especialista = NiveisEquipeSeedDefaults.NomeEspecialista;

    // ───────────────────────── Escada padrão e primeira classificação ─────────────────────────

    [Fact]
    public async Task Escada_padrao_nasce_com_quatro_degraus_e_so_a_base_sem_requisito()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();

        var niveis = await db.TeamLevels.AsNoTracking().OrderBy(n => n.Order).ToListAsync();

        Assert.Equal(4, niveis.Count);
        Assert.Equal([Auxiliar, Mecanico, NiveisEquipeSeedDefaults.NomeMecanicoII, Especialista],
            niveis.Select(n => n.Name));

        // Degrau base: "todo mundo", sem regra. Os outros três têm requisito.
        Assert.Null(niveis[0].RequirementsJson);
        Assert.All(niveis.Skip(1), n => Assert.False(string.IsNullOrWhiteSpace(n.RequirementsJson)));

        // Nenhum degrau padrão concede COMISSÃO: dinheiro nasce em branco, para o dono preencher.
        Assert.All(niveis, n => Assert.Null(EfeitosDoNivel.Ler(n.EffectsJson).ComissaoPercentual));
    }

    [Fact]
    public async Task Rodar_o_seed_de_novo_nao_duplica_a_escada()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.NovoSemTenant();

        var criados = await NiveisEquipeSeedDefaults.GarantirPadroesAsync(db, banco.TenantId, default);
        await db.SaveChangesAsync();

        Assert.Equal(0, criados);
        Assert.Equal(4, await db.TeamLevels.IgnoreQueryFilters().CountAsync(n => n.TenantId == banco.TenantId));
    }

    [Fact]
    public async Task Primeiro_calculo_classifica_quem_nao_tem_movimento_no_degrau_base()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var resultado = await s.Niveis.RecalcularAsync(banco.TenantId, default);

        // Mecânico, outro mecânico e auxiliar: três. Dono e recepção ficam fora (NIVEIS §3.2 mede
        // execução, e número sem significado é pior que nenhum).
        Assert.True(resultado.Ligado);
        Assert.Equal(3, resultado.Pessoas);
        Assert.Equal(3, resultado.Classificados);
        Assert.Equal(0, resultado.Subiram);

        var perfil = banco.Perfil(db, banco.MecanicoId);
        Assert.NotNull(perfil);
        Assert.Equal(banco.Nivel(db, Auxiliar).Id, perfil!.TeamLevelId);
        Assert.NotNull(perfil.CalculatedAt);
        Assert.False(perfil.TemQuedaPendente);

        // Dono e recepção NÃO ganham perfil.
        Assert.Null(banco.Perfil(db, banco.DonoId));
        Assert.Null(banco.Perfil(db, banco.RecepcaoId));

        // A primeira classificação é histórico, com o "Sistema" como ator.
        var historico = banco.HistoricoDeNivel(db, banco.MecanicoId);
        var linha = Assert.Single(historico);
        Assert.True(linha.Automatic);
        Assert.Null(linha.ActorId);
        Assert.Equal("Sistema", linha.ActorName);
        Assert.Null(linha.FromLevelId);
    }

    [Fact]
    public async Task Modulo_desligado_nao_calcula_nada()
    {
        using var banco = new NiveisEquipeBanco(s => s.TeamLevelsEnabled = false);
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var resultado = await s.Niveis.RecalcularAsync(banco.TenantId, default);

        Assert.False(resultado.Ligado);
        Assert.Equal(0, resultado.Pessoas);
        Assert.Empty(await db.TeamMemberProfiles.IgnoreQueryFilters().ToListAsync());
    }

    // ───────────────────────── Subida automática ─────────────────────────

    [Fact]
    public async Task Quem_cumpre_o_requisito_sobe_sozinho_e_o_motivo_vai_para_o_historico()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        // Requisito de "Mecânico": 15 ordens, checklists ≥ 80% e retorno ≤ 5%.
        QuinzeOrdensComChecklist(banco, db);
        await db.SaveChangesAsync();

        var resultado = await s.Niveis.RecalcularAsync(banco.TenantId, default);

        Assert.Equal(3, resultado.Pessoas);

        var perfil = banco.Perfil(db, banco.MecanicoId);
        Assert.Equal(banco.Nivel(db, Mecanico).Id, perfil!.TeamLevelId);
        Assert.Equal(15, perfil.CompletedOrders);
        Assert.Equal(100m, perfil.ChecklistCompletePercent);
        Assert.Equal(0m, perfil.WarrantyReturnPercent);

        var linha = Assert.Single(banco.HistoricoDeNivel(db, banco.MecanicoId));
        Assert.True(linha.Automatic);
        Assert.True(linha.IsPromotion);
        // O motivo é o requisito EM PORTUGUÊS, não o id do degrau: a régua muda com o tempo.
        Assert.Contains("Ordens concluídas", linha.Reason);
        Assert.Contains("90 dias", linha.Reason);
    }

    [Fact]
    public async Task Ordem_entregue_fora_da_janela_de_90_dias_nao_conta()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        // 15 ordens, mas entregues há 100 dias: a janela é de 90 (NIVEIS §3.2).
        for (var i = 0; i < 15; i++)
        {
            var os = banco.OsEntregue(db, entregueEm: NiveisEquipeBanco.AgoraUtc.AddDays(-100 - i));
            banco.ChecklistCompleto(db, os.Id, NiveisEquipeBanco.AgoraUtc.AddDays(-100 - i));
        }
        await db.SaveChangesAsync();

        await s.Niveis.RecalcularAsync(banco.TenantId, default);

        var perfil = banco.Perfil(db, banco.MecanicoId);
        Assert.Equal(0, perfil!.CompletedOrders);
        Assert.Equal(banco.Nivel(db, Auxiliar).Id, perfil.TeamLevelId);
    }

    [Fact]
    public async Task Movimento_do_tenant_vizinho_nao_entra_na_conta()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.NovoSemTenant();

        // Vinte ordens do VIZINHO com o MESMO mecânico id: se o recorte de tenant falhar, o nível
        // sobe por ordens de outra oficina.
        for (var i = 0; i < 20; i++)
            banco.OsEntregue(db, entregueEm: NiveisEquipeBanco.AgoraUtc.AddDays(-5), tenantId: banco.VizinhoId);
        await db.SaveChangesAsync();

        var s = banco.Montar(db);
        await s.Niveis.RecalcularAsync(banco.TenantId, default);

        Assert.Equal(0, banco.Perfil(db, banco.MecanicoId)!.CompletedOrders);
    }

    [Fact]
    public async Task Degrau_sem_requisito_acima_da_base_nao_promove_ninguem()
    {
        using var banco = new NiveisEquipeBanco(comEscadaPadrao: false);
        using var db = banco.Novo();
        var s = banco.Montar(db);

        db.TeamLevels.Add(new TeamLevel { TenantId = banco.TenantId, Name = "Base", Order = 1, CreatedAt = NiveisEquipeBanco.AgoraUtc });
        db.TeamLevels.Add(new TeamLevel { TenantId = banco.TenantId, Name = "Topo", Order = 2, RequirementsJson = null, CreatedAt = NiveisEquipeBanco.AgoraUtc });
        QuinzeOrdensComChecklist(banco, db);
        await db.SaveChangesAsync();

        await s.Niveis.RecalcularAsync(banco.TenantId, default);

        // Regra vazia NÃO bate (NIVEIS §1.3): o degrau recém-criado não engole a oficina inteira.
        var baseId = db.TeamLevels.AsNoTracking().Single(n => n.Name == "Base").Id;
        Assert.Equal(baseId, banco.Perfil(db, banco.MecanicoId)!.TeamLevelId);
    }

    // ───────────────────────── Queda: sugere, não aplica ─────────────────────────

    [Fact]
    public async Task Queda_nao_e_aplicada_pelo_calculo_vira_pendencia_com_motivo()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.FixarNivel(db, banco.MecanicoId, Especialista);

        await s.Niveis.RecalcularAsync(banco.TenantId, default);

        var perfil = banco.Perfil(db, banco.MecanicoId);

        // O NÍVEL NÃO MUDOU. É a decisão de NIVEIS §3.4.
        Assert.Equal(banco.Nivel(db, Especialista).Id, perfil!.TeamLevelId);
        Assert.True(perfil.TemQuedaPendente);
        Assert.Equal(banco.Nivel(db, Auxiliar).Id, perfil.SuggestedLevelId);
        Assert.Contains("Deixou de cumprir", perfil.SuggestedReason);
        Assert.NotNull(perfil.SuggestedAt);

        // Nenhuma linha de histórico: histórico é mudança de nível, e nada mudou.
        Assert.Empty(banco.HistoricoDeNivel(db, banco.MecanicoId));

        var pendentes = await s.Niveis.PendentesAsync(banco.TenantId, default);
        var pendente = Assert.Single(pendentes);
        Assert.Equal(banco.MecanicoId, pendente.UserId);
        Assert.Equal(Especialista, pendente.De!.Nome);
        Assert.Equal(Auxiliar, pendente.Para.Nome);
    }

    [Fact]
    public async Task Recalcular_duas_vezes_nao_empilha_pendencia_nem_duplica_historico()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.FixarNivel(db, banco.MecanicoId, Especialista);

        await s.Niveis.RecalcularAsync(banco.TenantId, default);
        var primeiraSugestao = banco.Perfil(db, banco.MecanicoId)!.SuggestedAt;

        s.Relogio.Agora = NiveisEquipeBanco.AgoraUtc.AddDays(1);
        await s.Niveis.RecalcularAsync(banco.TenantId, default);

        var perfil = banco.Perfil(db, banco.MecanicoId);
        Assert.True(perfil!.TemQuedaPendente);
        // A data da sugestão NÃO é reescrita: "esperando desde quando" é o que ordena a fila.
        Assert.Equal(primeiraSugestao, perfil.SuggestedAt);
        Assert.Single(await s.Niveis.PendentesAsync(banco.TenantId, default));

        // O auxiliar foi classificado na primeira rodada; a segunda não gera linha nova.
        Assert.Single(banco.HistoricoDeNivel(db, banco.AuxiliarId));
    }

    [Fact]
    public async Task Pessoa_que_volta_a_cumprir_perde_a_pendencia_sem_ninguem_mexer()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.FixarNivel(db, banco.MecanicoId, Mecanico);
        await s.Niveis.RecalcularAsync(banco.TenantId, default);
        Assert.True(banco.Perfil(db, banco.MecanicoId)!.TemQuedaPendente);

        // Agora a pessoa cumpre o requisito de "Mecânico" de novo.
        QuinzeOrdensComChecklist(banco, db);
        await db.SaveChangesAsync();

        await s.Niveis.RecalcularAsync(banco.TenantId, default);

        var perfil = banco.Perfil(db, banco.MecanicoId);
        Assert.False(perfil!.TemQuedaPendente);
        Assert.Equal(banco.Nivel(db, Mecanico).Id, perfil.TeamLevelId);
        Assert.Single(banco.Auditoria(db, "queda_sugerida_cancelada"));
    }

    [Fact]
    public async Task Gerente_confirma_a_queda_e_o_nivel_muda_com_motivo_no_historico()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo(banco.DonoId, UserRole.Owner);
        var s = banco.Montar(db);

        banco.FixarNivel(db, banco.MecanicoId, Especialista);
        await s.Niveis.RecalcularAsync(banco.TenantId, default);

        var auxiliarId = banco.Nivel(db, Auxiliar).Id;
        var erro = await s.Niveis.AplicarNivelAsync(
            banco.TenantId, banco.MecanicoId, auxiliarId,
            "Conversamos: volta para Auxiliar até refazer os checklists.", banco.DonoId, "Sidney (Dono)", default);

        Assert.Null(erro);
        await s.Uow.CommitAsync(default);

        var perfil = banco.Perfil(db, banco.MecanicoId);
        Assert.Equal(auxiliarId, perfil!.TeamLevelId);
        Assert.False(perfil.TemQuedaPendente);

        var linha = Assert.Single(banco.HistoricoDeNivel(db, banco.MecanicoId));
        Assert.False(linha.Automatic);
        Assert.False(linha.IsPromotion);
        Assert.Equal(banco.DonoId, linha.ActorId);
        Assert.Equal("Sidney (Dono)", linha.ActorName);
        Assert.Contains("refazer os checklists", linha.Reason);

        // Toda mudança de nível é auditada, e esta salta na auditoria.
        var auditoria = Assert.Single(banco.Auditoria(db, "nivel_caiu"));
        Assert.True(auditoria.Highlight);
    }

    [Fact]
    public async Task Aplicar_o_nivel_atual_recusa_a_sugestao_e_guarda_quem_decidiu()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo(banco.DonoId, UserRole.Owner);
        var s = banco.Montar(db);

        banco.FixarNivel(db, banco.MecanicoId, Especialista);
        await s.Niveis.RecalcularAsync(banco.TenantId, default);

        var especialistaId = banco.Nivel(db, Especialista).Id;
        var erro = await s.Niveis.AplicarNivelAsync(
            banco.TenantId, banco.MecanicoId, especialistaId,
            "Ficou três semanas cobrindo o turno da noite. Fica onde está.", banco.DonoId, "Sidney (Dono)", default);

        Assert.Null(erro);
        await s.Uow.CommitAsync(default);

        var perfil = banco.Perfil(db, banco.MecanicoId);
        Assert.Equal(especialistaId, perfil!.TeamLevelId);
        Assert.False(perfil.TemQuedaPendente);

        // Nada mudou de nível, então não há linha de histórico — mas a RECUSA fica auditada, senão a
        // pendência sairia da tela sem rastro de quem a tirou.
        Assert.Empty(banco.HistoricoDeNivel(db, banco.MecanicoId));
        Assert.Single(banco.Auditoria(db, "queda_recusada"));
        Assert.Empty(await s.Niveis.PendentesAsync(banco.TenantId, default));
    }

    [Fact]
    public async Task Mudanca_manual_sem_motivo_e_recusada()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var erro = await s.Niveis.AplicarNivelAsync(
            banco.TenantId, banco.MecanicoId, banco.Nivel(db, Especialista).Id, "  ", banco.DonoId, "Sidney", default);

        Assert.NotNull(erro);
        Assert.Equal(NiveisEquipeErro.Codigos.MotivoObrigatorio, erro!.Code);
    }

    [Fact]
    public async Task Aplicar_o_nivel_atual_sem_pendencia_e_recusado()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.FixarNivel(db, banco.MecanicoId, Mecanico);

        var erro = await s.Niveis.AplicarNivelAsync(
            banco.TenantId, banco.MecanicoId, banco.Nivel(db, Mecanico).Id, "Só conferindo.", banco.DonoId, "Sidney", default);

        Assert.NotNull(erro);
        Assert.Equal(NiveisEquipeErro.Codigos.Validacao, erro!.Code);
    }

    // ───────────────────────── Aderência: faixa, não corrida ─────────────────────────

    [Fact]
    public async Task Aderencia_ao_tempo_padrao_e_faixa_quem_corre_nao_pontua_mais()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        // João fecha no tempo do catálogo (60 min de padrão, 60 apontados = 100%).
        var osJoao = banco.OsEntregue(db, banco.MecanicoId);
        banco.ServicoFeito(db, osJoao.Id, minutosDeCatalogo: 60, minutosApontados: 60, responsavelId: banco.MecanicoId);

        // Marcos fecha em metade do tempo (60 de padrão, 30 apontados = 50%).
        var osMarcos = banco.OsEntregue(db, banco.OutroMecanicoId);
        banco.ServicoFeito(db, osMarcos.Id, minutosDeCatalogo: 60, minutosApontados: 30, responsavelId: banco.OutroMecanicoId);

        await db.SaveChangesAsync();

        var metricas = await s.Metricas.CalcularAsync(
            banco.TenantId, [banco.MecanicoId, banco.OutroMecanicoId], NiveisEquipeBanco.AgoraUtc, default);

        var joao = metricas[banco.MecanicoId];
        var marcos = metricas[banco.OutroMecanicoId];

        Assert.Equal(100m, joao.AderenciaTempoPadrao);
        Assert.Equal(50m, marcos.AderenciaTempoPadrao);

        // A DECISÃO: 50% não é "duas vezes melhor". Os pontos de quem corre são MENORES.
        Assert.True(joao.Pontos > marcos.Pontos,
            $"Quem fecha no tempo de catálogo ({joao.Pontos}) tem de pontuar mais que quem fecha na metade ({marcos.Pontos}).");

        // E a tela recebe alvo + faixa, não uma seta de "quanto menor, melhor".
        var linha = MetricasDaEquipe.Linhas(marcos)
            .Single(l => l.Campo == MetricasDaEquipe.Campos.AderenciaTempoPadrao);
        Assert.Equal(100m, linha.Alvo);
        Assert.NotNull(linha.Faixa);
        Assert.Equal(85m, linha.Faixa!.De);
        Assert.Equal(115m, linha.Faixa.Ate);
        Assert.Contains("não é corrida", linha.Conta);
    }

    [Fact]
    public async Task Servico_sem_tempo_de_catalogo_ou_sem_apontamento_fica_fora_da_aderencia()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db);
        // Padrão sem apontamento: não há com o que comparar.
        banco.ServicoFeito(db, os.Id, minutosDeCatalogo: 60, minutosApontados: 0);
        await db.SaveChangesAsync();

        var metricas = await s.Metricas.CalcularAsync(
            banco.TenantId, [banco.MecanicoId], NiveisEquipeBanco.AgoraUtc, default);

        // NULO, não 0%: a pessoa não deixou de fazer nada, o dado é que não existe.
        Assert.Null(metricas[banco.MecanicoId].AderenciaTempoPadrao);
        Assert.Equal(0, metricas[banco.MecanicoId].ItensComparados);
    }

    // ───────────────────────── Só o que a pessoa controla ─────────────────────────

    [Fact]
    public async Task Prazo_cumprido_desconta_o_tempo_aguardando_pecas()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var prazo = NiveisEquipeBanco.AgoraUtc.AddDays(-10);
        var entrega = prazo.AddHours(20);          // 20 h depois do prometido
        var esperaInicio = prazo.AddDays(-2);
        var esperaFim = esperaInicio.AddHours(30); // 30 h parada esperando peça

        // Entregou DEPOIS do prazo, mas a OS passou 30 h em "aguardando peças" — e peça que atrasou
        // não é culpa de quem está com a chave na mão (NIVEIS §3.2).
        var comEspera = banco.OsEntregue(db, prazo: prazo, entregueEm: entrega, criadaEm: esperaInicio.AddDays(-1));
        banco.Historico(db,
            comEspera.Id,
            (ServiceOrderStatus.InProgress, esperaInicio.AddHours(-1)),
            (ServiceOrderStatus.WaitingParts, esperaInicio),
            (ServiceOrderStatus.InProgress, esperaFim),
            (ServiceOrderStatus.Delivered, entrega));
        await db.SaveChangesAsync();

        var metricas = await s.Metricas.CalcularAsync(
            banco.TenantId, [banco.MecanicoId], NiveisEquipeBanco.AgoraUtc, default);
        var m = metricas[banco.MecanicoId];

        Assert.Equal(1, m.OrdensComPrazo);
        Assert.Equal(1, m.OrdensNoPrazo);
        Assert.Equal(100m, m.PrazoCumprido);
        Assert.Equal(30 * 60, m.MinutosEsperandoPeca);

        var linha = MetricasDaEquipe.Linhas(m).Single(l => l.Campo == MetricasDaEquipe.Campos.PrazoCumprido);
        Assert.Contains("aguardando peças", linha.Conta);
    }

    [Fact]
    public async Task Sem_espera_por_peca_o_atraso_conta_como_atraso()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var prazo = NiveisEquipeBanco.AgoraUtc.AddDays(-10);
        var os = banco.OsEntregue(db, prazo: prazo, entregueEm: prazo.AddHours(20));
        banco.Historico(db, os.Id, (ServiceOrderStatus.InProgress, prazo.AddDays(-1)), (ServiceOrderStatus.Delivered, prazo.AddHours(20)));
        await db.SaveChangesAsync();

        var m = (await s.Metricas.CalcularAsync(banco.TenantId, [banco.MecanicoId], NiveisEquipeBanco.AgoraUtc, default))[banco.MecanicoId];

        Assert.Equal(1, m.OrdensComPrazo);
        Assert.Equal(0, m.OrdensNoPrazo);
        Assert.Equal(0m, m.PrazoCumprido);
    }

    [Fact]
    public async Task Retorno_em_garantia_conta_para_quem_fez_o_servico_original()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        // João fez o serviço; o carro voltou e MARCOS pegou o retorno.
        var original = banco.OsEntregue(db, banco.MecanicoId, entregueEm: NiveisEquipeBanco.AgoraUtc.AddDays(-40));
        await db.SaveChangesAsync();

        banco.OsEntregue(db, banco.OutroMecanicoId,
            entregueEm: NiveisEquipeBanco.AgoraUtc.AddDays(-5),
            criadaEm: NiveisEquipeBanco.AgoraUtc.AddDays(-7),
            garantiaDe: original.Id);
        await db.SaveChangesAsync();

        var metricas = await s.Metricas.CalcularAsync(
            banco.TenantId, [banco.MecanicoId, banco.OutroMecanicoId], NiveisEquipeBanco.AgoraUtc, default);

        // A penalidade é de quem fez o serviço que voltou...
        Assert.Equal(1, metricas[banco.MecanicoId].Retornos);
        Assert.Equal(100m, metricas[banco.MecanicoId].RetornoGarantia);

        // ...e NÃO de quem consertou o problema de outra pessoa.
        Assert.Equal(0, metricas[banco.OutroMecanicoId].Retornos);
        Assert.Equal(0m, metricas[banco.OutroMecanicoId].RetornoGarantia);

        var linha = MetricasDaEquipe.Linhas(metricas[banco.MecanicoId])
            .Single(l => l.Campo == MetricasDaEquipe.Campos.RetornoGarantia);
        Assert.Contains("serviço original", linha.Conta);
    }

    [Fact]
    public async Task Checklist_pela_metade_nao_conta_como_completo_e_ordem_sem_checklist_fica_fora()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var completa = banco.OsEntregue(db);
        var metade = banco.OsEntregue(db);
        banco.OsEntregue(db); // sem checklist nenhum: não entra na conta
        await db.SaveChangesAsync();

        banco.ChecklistCompleto(db, completa.Id);
        banco.ChecklistPelaMetade(db, metade.Id);
        await db.SaveChangesAsync();

        var m = (await s.Metricas.CalcularAsync(banco.TenantId, [banco.MecanicoId], NiveisEquipeBanco.AgoraUtc, default))[banco.MecanicoId];

        Assert.Equal(3, m.OrdensConcluidas);
        Assert.Equal(2, m.OrdensComChecklist);
        Assert.Equal(1, m.ChecklistsFechados);
        Assert.Equal(50m, m.ChecklistsCompletos);
    }

    [Fact]
    public async Task Cliente_que_nao_responde_a_pesquisa_nao_vira_nota_baixa()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db);
        await db.SaveChangesAsync();

        var semNota = (await s.Metricas.CalcularAsync(banco.TenantId, [banco.MecanicoId], NiveisEquipeBanco.AgoraUtc, default))[banco.MecanicoId];
        Assert.Null(semNota.NpsMedio);
        Assert.Equal(0, semNota.RespostasDeNps);

        var linha = MetricasDaEquipe.Linhas(semNota).Single(l => l.Campo == MetricasDaEquipe.Campos.NpsMedio);
        Assert.Contains("Sem resposta não é nota baixa", linha.Conta);

        // Mesma pessoa, agora com uma nota RUIM do cliente.
        banco.Avaliacao(db, os.Id, 2);
        await db.SaveChangesAsync();

        var comNotaRuim = (await s.Metricas.CalcularAsync(banco.TenantId, [banco.MecanicoId], NiveisEquipeBanco.AgoraUtc, default))[banco.MecanicoId];
        Assert.Equal(2m, comNotaRuim.NpsMedio);

        // A DECISÃO: o silêncio do cliente NÃO é nota baixa. Nota 2 pontua MENOS que nenhuma nota —
        // se o silêncio valesse zero, os dois cenários empatariam e a pessoa seria punida por algo
        // que não controla.
        Assert.True(comNotaRuim.Pontos < semNota.Pontos,
            $"Nota 2 ({comNotaRuim.Pontos}) tem de pontuar menos que pesquisa sem resposta ({semNota.Pontos}).");
    }

    [Fact]
    public void Metrica_sem_dado_sai_da_conta_e_o_peso_e_redistribuido()
    {
        // Só "ordens concluídas" tem dado, e está no teto da referência. Se as outras cinco valessem
        // zero, a pontuação seria 15 de 100. Como saem da conta, o peso é redistribuído e dá 100.
        var so_ordens = MetricasDaEquipe.MetricasDePessoa.Vazia(Guid.CreateVersion7()) with
        {
            OrdensConcluidas = MetricasDaEquipe.OrdensDeReferencia,
        };

        Assert.Equal(100, MetricasDaEquipe.Pontuar(so_ordens));
    }

    [Fact]
    public void Pessoa_sem_nenhum_dado_pontua_zero_sem_estourar()
    {
        var vazia = MetricasDaEquipe.MetricasDePessoa.Vazia(Guid.CreateVersion7());
        Assert.Equal(0, MetricasDaEquipe.Pontuar(vazia));
        Assert.Equal(6, MetricasDaEquipe.Linhas(vazia).Count);
        Assert.All(MetricasDaEquipe.Linhas(vazia), l => Assert.False(string.IsNullOrWhiteSpace(l.Conta)));
    }

    // ───────────────────────── Régua ─────────────────────────

    [Fact]
    public async Task Escada_sem_degrau_base_e_recusada()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var erro = await s.Niveis.SalvarNiveisAsync(banco.TenantId,
            [new NivelParaSalvar(null, "Topo", 2, "#000000", null, null, true)], default);

        Assert.NotNull(erro);
        Assert.Equal(NiveisEquipeErro.Codigos.DegrauBaseObrigatorio, erro!.Code);
    }

    [Fact]
    public async Task Requisito_com_metrica_que_nao_existe_e_recusado_com_o_motivo()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var erro = await s.Niveis.SalvarNiveisAsync(banco.TenantId,
        [
            new NivelParaSalvar(null, "Base", 1, null, null, null, true),
            new NivelParaSalvar(null, "Topo", 2, null,
                """{"modo":"e","condicoes":[{"campo":"valorGasto12m","op":">=","valor":100}]}""", null, true),
        ], default);

        Assert.NotNull(erro);
        Assert.Equal(NiveisEquipeErro.Codigos.RegraInvalida, erro!.Code);
        // `valorGasto12m` é métrica do lado CLIENTE: o avaliador é o mesmo, o catálogo não.
        Assert.Contains("valorGasto12m", erro.Mensagem);
    }

    [Fact]
    public async Task Nome_de_degrau_repetido_e_recusado_dizendo_qual()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var erro = await s.Niveis.SalvarNiveisAsync(banco.TenantId,
        [
            new NivelParaSalvar(null, "Mecânico", 1, null, null, null, true),
            new NivelParaSalvar(null, "mecânico", 2, null, null, null, true),
        ], default);

        Assert.NotNull(erro);
        Assert.Contains("Mecânico", erro!.Mensagem);
    }

    [Fact]
    public async Task Requisito_escrito_no_degrau_base_e_descartado()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var erro = await s.Niveis.SalvarNiveisAsync(banco.TenantId,
        [
            new NivelParaSalvar(banco.Nivel(db, Auxiliar).Id, Auxiliar, 1, "#667085",
                """{"modo":"e","condicoes":[{"campo":"ordensConcluidas","op":">=","valor":5}]}""", null, true),
            new NivelParaSalvar(banco.Nivel(db, Mecanico).Id, Mecanico, 2, "#175cd3",
                """{"modo":"e","condicoes":[{"campo":"ordensConcluidas","op":">=","valor":10}]}""", null, true),
            new NivelParaSalvar(banco.Nivel(db, NiveisEquipeSeedDefaults.NomeMecanicoII).Id, NiveisEquipeSeedDefaults.NomeMecanicoII, 3, null, null, null, true),
            new NivelParaSalvar(banco.Nivel(db, Especialista).Id, Especialista, 4, null, null, null, true),
        ], default);

        Assert.Null(erro);
        await s.Uow.CommitAsync(default);

        // O degrau base é o "todo mundo" e não passa pelo avaliador: guardar a regra faria o gerente
        // acreditar numa condição que o cálculo ignora.
        Assert.Null(banco.Nivel(db, Auxiliar).RequirementsJson);
        Assert.NotNull(banco.Nivel(db, Mecanico).RequirementsJson);
    }

    [Fact]
    public async Task Apagar_degrau_com_gente_dentro_e_recusado_com_degrau_em_uso()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.FixarNivel(db, banco.MecanicoId, Especialista);

        // Manda a escada SEM o Especialista — ou seja, apagando-o.
        var erro = await s.Niveis.SalvarNiveisAsync(banco.TenantId,
        [
            new NivelParaSalvar(banco.Nivel(db, Auxiliar).Id, Auxiliar, 1, null, null, null, true),
            new NivelParaSalvar(banco.Nivel(db, Mecanico).Id, Mecanico, 2, null, null, null, true),
            new NivelParaSalvar(banco.Nivel(db, NiveisEquipeSeedDefaults.NomeMecanicoII).Id, NiveisEquipeSeedDefaults.NomeMecanicoII, 3, null, null, null, true),
        ], default);

        Assert.NotNull(erro);
        Assert.Equal(NiveisEquipeErro.Codigos.DegrauEmUso, erro!.Code);
        Assert.True(erro.Conflito);
        Assert.Contains("Desative o degrau", erro.Mensagem);
    }

    [Fact]
    public async Task Degrau_desativado_sai_de_alvo_e_a_pessoa_e_reclassificada()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        QuinzeOrdensComChecklist(banco, db);
        await db.SaveChangesAsync();

        await s.Niveis.RecalcularAsync(banco.TenantId, default);
        Assert.Equal(banco.Nivel(db, Mecanico).Id, banco.Perfil(db, banco.MecanicoId)!.TeamLevelId);

        // Desativa o "Mecânico" (é o caminho para esvaziar um degrau sem apagá-lo).
        var mecanico = db.TeamLevels.Single(n => n.Name == Mecanico);
        mecanico.IsActive = false;
        await db.SaveChangesAsync();

        await s.Niveis.RecalcularAsync(banco.TenantId, default);

        // O degrau desativado deixou de existir para o cálculo, então a pessoa foi RECLASSIFICADA
        // (não havia degrau "atual" entre os ativos) — e não ficou pendurada num degrau fantasma.
        var perfil = banco.Perfil(db, banco.MecanicoId);
        Assert.Equal(banco.Nivel(db, Auxiliar).Id, perfil!.TeamLevelId);
    }

    [Fact]
    public async Task Efeito_com_percentual_fora_da_faixa_e_recusado()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var erro = await s.Niveis.SalvarNiveisAsync(banco.TenantId,
        [
            new NivelParaSalvar(null, "Base", 1, null, null, """{"limiteDeDesconto":150}""", true),
        ], default);

        Assert.NotNull(erro);
        Assert.Equal(NiveisEquipeErro.Codigos.Validacao, erro!.Code);
        Assert.Contains("desconto", erro.Mensagem);
    }

    [Fact]
    public async Task Config_entrega_o_catalogo_de_metricas_com_alvo_e_faixa()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var config = await s.Niveis.ConfigAsync(banco.TenantId, default);

        Assert.True(config.Ligado);
        Assert.False(config.RankingPublico);
        Assert.Equal(4, config.Niveis.Count);

        // O catálogo é o contrato do editor de regra (API §25.1) e os pesos somam 100.
        Assert.Equal(6, MetricasDaEquipe.Catalogo.Count);
        Assert.Equal(100, MetricasDaEquipe.Catalogo.Sum(c => c.Peso));
        Assert.All(MetricasDaEquipe.Catalogo, c => Assert.False(string.IsNullOrWhiteSpace(c.Rotulo)));

        var aderencia = MetricasDaEquipe.Catalogo.Single(c => c.Campo == MetricasDaEquipe.Campos.AderenciaTempoPadrao);
        Assert.NotNull(aderencia.Faixa);
        Assert.Equal(100m, aderencia.Alvo);

        var garantia = MetricasDaEquipe.Catalogo.Single(c => c.Campo == MetricasDaEquipe.Campos.RetornoGarantia);
        Assert.True(garantia.Invertido);
    }

    // ───────────────────────── Mural e privacidade ─────────────────────────

    [Fact]
    public async Task Mural_nasce_desligado_e_ligar_fica_na_auditoria()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        Assert.False((await s.Niveis.ConfigAsync(banco.TenantId, default)).RankingPublico);

        Assert.Null(await s.Niveis.SalvarRankingAsync(banco.TenantId, true, default));
        await s.Uow.CommitAsync(default);

        Assert.True((await s.Niveis.ConfigAsync(banco.TenantId, default)).RankingPublico);

        var log = Assert.Single(banco.Auditoria(db, "ranking_equipe"));
        Assert.True(log.Highlight);
    }

    [Fact]
    public async Task Lista_recortada_na_propria_pessoa_devolve_so_a_propria_linha()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        await s.Niveis.RecalcularAsync(banco.TenantId, default);

        var todos = await s.Niveis.ListarAsync(banco.TenantId, soEsteUsuario: null, default);
        Assert.Equal(3, todos.Count);

        var so_eu = await s.Niveis.ListarAsync(banco.TenantId, banco.MecanicoId, default);
        var linha = Assert.Single(so_eu);
        Assert.Equal(banco.MecanicoId, linha.UserId);
        Assert.Equal(Auxiliar, linha.Nivel!.Nome);
    }

    [Fact]
    public async Task Papel_que_nao_executa_servico_recebe_explicacao_em_vez_de_numero()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        await s.Niveis.RecalcularAsync(banco.TenantId, default);

        var (detalhe, erro) = await s.Niveis.VerAsync(banco.TenantId, banco.RecepcaoId, comHistorico: true, default);

        Assert.Null(erro);
        Assert.Null(detalhe!.Nivel);
        Assert.Equal(0, detalhe.Pontos);
        Assert.NotNull(detalhe.Observacao);
        Assert.Contains("Mecânico e Auxiliar", detalhe.Observacao);
        // Mesmo sem número, as seis linhas vêm com a conta explicando — nunca uma tela vazia.
        Assert.Equal(6, detalhe.Metricas.Count);
    }

    [Fact]
    public async Task Detalhe_abre_a_conta_e_diz_o_que_falta_para_o_proximo_degrau()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        // Cinco ordens: longe das 15 que o "Mecânico" pede.
        for (var i = 0; i < 5; i++)
        {
            var os = banco.OsEntregue(db, entregueEm: NiveisEquipeBanco.AgoraUtc.AddDays(-5 - i));
            banco.ChecklistCompleto(db, os.Id, NiveisEquipeBanco.AgoraUtc.AddDays(-5 - i));
        }
        await db.SaveChangesAsync();

        await s.Niveis.RecalcularAsync(banco.TenantId, default);

        var (detalhe, _) = await s.Niveis.VerAsync(banco.TenantId, banco.MecanicoId, comHistorico: true, default);

        Assert.Equal(Auxiliar, detalhe!.Nivel!.Nome);
        Assert.Equal(MetricasDaEquipe.JanelaEmDias, detalhe.JanelaDias);
        Assert.Equal(Mecanico, detalhe.Proximo!.Nome);

        // "Falta" é condição por condição, não "não bate": a pessoa precisa saber o que fazer.
        Assert.Contains(detalhe.Proximo.Faltam, f => f.Contains("Ordens concluídas"));
        Assert.DoesNotContain(detalhe.Proximo.Faltam, f => f.Contains("Checklists completos"));

        var ordens = detalhe.Metricas.Single(m => m.Campo == MetricasDaEquipe.Campos.OrdensConcluidas);
        Assert.Equal(5m, ordens.Valor);
        Assert.Contains("5 ordens entregues", ordens.Conta);

        Assert.Single(detalhe.Historico);
    }

    // ───────────────────────── Porta ITeamLevelReader ─────────────────────────

    [Fact]
    public async Task Porta_devolve_o_selo_e_os_efeitos_do_nivel()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.FixarNivel(db, banco.MecanicoId, Especialista);

        var nivel = await s.Leitor.NivelAsync(banco.TenantId, banco.MecanicoId, default);
        Assert.NotNull(nivel);
        Assert.Equal(Especialista, nivel!.Nome);
        Assert.Equal(4, nivel.Ordem);

        var efeitos = await s.Leitor.EfeitosAsync(banco.TenantId, banco.MecanicoId, default);
        Assert.Equal(15m, efeitos.LimiteDeDesconto);
        Assert.True(efeitos.PodeMarcarProntoSemConferencia);
        Assert.Equal(30, efeitos.PesoNaAtribuicao);
        // Comissão em branco nos padrões: é dinheiro, e dinheiro é decisão do dono.
        Assert.Null(efeitos.ComissaoPercentual);

        var varios = await s.Leitor.NiveisAsync(banco.TenantId, [banco.MecanicoId, banco.AuxiliarId], default);
        Assert.Single(varios);
        Assert.True(varios.ContainsKey(banco.MecanicoId));
    }

    [Fact]
    public async Task Porta_nao_concede_nada_com_a_flag_desligada()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.FixarNivel(db, banco.MecanicoId, Especialista);

        var settings = db.TenantSettings.Single();
        settings.TeamLevelsEnabled = false;
        await db.SaveChangesAsync();

        Assert.Null(await s.Leitor.NivelAsync(banco.TenantId, banco.MecanicoId, default));

        // A porta REAL degrada igual à neutra: o consumidor não precisa conhecer a flag de outro
        // módulo, e basta um esquecer para a oficina ganhar um desconto que ninguém configurou.
        var efeitos = await s.Leitor.EfeitosAsync(banco.TenantId, banco.MecanicoId, default);
        Assert.Equal(EfeitosDoNivel.Neutro, efeitos);
    }

    [Fact]
    public async Task Porta_neutra_degrada_em_silencio()
    {
        ITeamLevelReader neutra = new TeamLevelReaderNeutro();

        Assert.False(neutra.Disponivel);
        Assert.Null(await neutra.NivelAsync(Guid.CreateVersion7(), Guid.CreateVersion7(), default));
        Assert.Empty(await neutra.NiveisAsync(Guid.CreateVersion7(), [Guid.CreateVersion7()], default));
        Assert.Equal(EfeitosDoNivel.Neutro, await neutra.EfeitosAsync(Guid.CreateVersion7(), Guid.CreateVersion7(), default));
        Assert.Empty(await neutra.EfeitosAsync(Guid.CreateVersion7(), (IReadOnlyCollection<Guid>)[Guid.CreateVersion7()], default));
    }

    [Fact]
    public void Efeito_gravado_torto_nunca_derruba_quem_consome()
    {
        Assert.Equal(EfeitosDoNivel.Neutro, EfeitosDoNivel.Ler(null));
        Assert.Equal(EfeitosDoNivel.Neutro, EfeitosDoNivel.Ler("  "));
        Assert.Equal(EfeitosDoNivel.Neutro, EfeitosDoNivel.Ler("isto não é json"));
        Assert.Equal(EfeitosDoNivel.Neutro, EfeitosDoNivel.Ler("{}"));

        var ida = new EfeitosDoNivel(5m, 10m, true, 20);
        Assert.Equal(ida, EfeitosDoNivel.Ler(EfeitosDoNivel.Gravar(ida)));
    }

    // ───────────────────────── Job das 02:00 ─────────────────────────

    [Fact]
    public async Task Job_so_roda_na_janela_das_duas_da_manha()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        // 13:00 local: fora da janela.
        await s.Job.RunAsync(banco.TenantId, NiveisEquipeBanco.AgoraUtc, default);
        Assert.Empty(await db.TeamMemberProfiles.IgnoreQueryFilters().ToListAsync());

        // 02:10 local: dentro.
        var duasDaManha = NiveisEquipeBanco.AgoraUtc.Date.AddHours(2).AddMinutes(10);
        s.Relogio.Agora = duasDaManha;
        await s.Job.RunAsync(banco.TenantId, duasDaManha, default);

        Assert.Equal(3, await db.TeamMemberProfiles.IgnoreQueryFilters().CountAsync(p => p.TenantId == banco.TenantId));
        Assert.Equal("niveis.equipe", s.Job.Key);
    }

    [Fact]
    public async Task Job_nao_repete_o_calculo_no_mesmo_dia()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var duasDaManha = NiveisEquipeBanco.AgoraUtc.Date.AddHours(2);
        s.Relogio.Agora = duasDaManha;
        await s.Job.RunAsync(banco.TenantId, duasDaManha, default);

        var primeiro = banco.Perfil(db, banco.MecanicoId)!.CalculatedAt;

        // Reinício às 02:20: o SchedulerWorker perdeu a memória do que já rodou, e a guarda tem de
        // estar no BANCO (ver NiveisEquipeJob).
        var maisTarde = duasDaManha.AddMinutes(20);
        s.Relogio.Agora = maisTarde;
        await s.Job.RunAsync(banco.TenantId, maisTarde, default);

        Assert.Equal(primeiro, banco.Perfil(db, banco.MecanicoId)!.CalculatedAt);

        // No dia seguinte, roda de novo.
        var amanha = duasDaManha.AddDays(1);
        s.Relogio.Agora = amanha;
        await s.Job.RunAsync(banco.TenantId, amanha, default);
        Assert.Equal(amanha, banco.Perfil(db, banco.MecanicoId)!.CalculatedAt);
    }

    [Fact]
    public async Task Job_nao_toca_em_nada_com_o_modulo_desligado()
    {
        using var banco = new NiveisEquipeBanco(s => s.TiersEnabled = false);
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var duasDaManha = NiveisEquipeBanco.AgoraUtc.Date.AddHours(2);
        s.Relogio.Agora = duasDaManha;
        await s.Job.RunAsync(banco.TenantId, duasDaManha, default);

        Assert.Empty(await db.TeamMemberProfiles.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(TimeSpan.FromMinutes(10), s.Job.Interval);
        Assert.Equal(new TimeOnly(2, 0), NiveisEquipeJob.Horario);
    }

    // ───────────────────────── 1:1 garantido pelo banco ─────────────────────────

    [Fact]
    public async Task Dois_perfis_para_a_mesma_pessoa_sao_recusados_pelo_indice_unico()
    {
        using var banco = new NiveisEquipeBanco();
        using var db = banco.Novo();

        db.TeamMemberProfiles.Add(new TeamMemberProfile
        {
            TenantId = banco.TenantId, UserId = banco.MecanicoId, CreatedAt = NiveisEquipeBanco.AgoraUtc,
        });
        db.TeamMemberProfiles.Add(new TeamMemberProfile
        {
            TenantId = banco.TenantId, UserId = banco.MecanicoId, CreatedAt = NiveisEquipeBanco.AgoraUtc,
        });

        // UX(tenant_id, user_id): dois perfis dariam dois níveis diferentes para a mesma pessoa,
        // dependendo de qual a tela lesse primeiro.
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>Quinze ordens entregues com checklist completo: o requisito padrão do "Mecânico".</summary>
    private static void QuinzeOrdensComChecklist(NiveisEquipeBanco banco, AppDbContext db)
    {
        for (var i = 0; i < 15; i++)
        {
            var quando = NiveisEquipeBanco.AgoraUtc.AddDays(-5 - i);
            var os = banco.OsEntregue(db, entregueEm: quando);
            banco.ChecklistCompleto(db, os.Id, quando);
        }
    }
}
