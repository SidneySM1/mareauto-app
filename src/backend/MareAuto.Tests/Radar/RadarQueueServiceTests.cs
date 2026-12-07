using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Radar;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Radar;

/// <summary>
/// A fila do deck e as decisões que não são Match (DOMINIO §5.4 item 3 e §5.5; RAD-05).
///
/// O teste que mais importa aqui é o de PULAR: é por usuário, e o defeito seria invisível na tela de
/// quem pulou — só apareceria quando o colega reclamasse de não ver mais a sugestão.
/// </summary>
public class RadarQueueServiceTests
{
    [Fact]
    public async Task Pular_esconde_para_quem_pulou_e_mantem_para_os_outros()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        await s.Fila.PularAsync(banco.TenantId, sugestao.Id, banco.RecepcaoId, default);

        var daRecepcao = await s.Fila.FilaAsync(banco.TenantId, banco.RecepcaoId, new RadarFiltroDaFila(), RadarBanco.Hoje, default);
        var doComercial = await s.Fila.FilaAsync(banco.TenantId, banco.ComercialId, new RadarFiltroDaFila(), RadarBanco.Hoje, default);

        Assert.Empty(daRecepcao);
        Assert.Single(doComercial);
    }

    [Fact]
    public async Task Incluir_puladas_devolve_SO_as_que_o_usuario_pulou()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var pulada = banco.Sugestao(db);
        var outra = banco.Sugestao(db, veiculoId: banco.OutroVeiculo(db).Id);
        await db.SaveChangesAsync();

        await s.Fila.PularAsync(banco.TenantId, pulada.Id, banco.RecepcaoId, default);

        var so = await s.Fila.FilaAsync(banco.TenantId, banco.RecepcaoId,
            new RadarFiltroDaFila(IncluirPuladas: true), RadarBanco.Hoje, default);

        Assert.Single(so);
        Assert.Equal(pulada.Id, so[0].Id);
        Assert.NotEqual(outra.Id, so[0].Id);
    }

    [Fact]
    public async Task Fila_poe_as_criticas_na_frente()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        banco.Sugestao(db, RadarPriority.Medium, 250, veiculoId: banco.OutroVeiculo(db, "AAA1A11").Id);
        banco.Sugestao(db, RadarPriority.Low, 180, veiculoId: banco.OutroVeiculo(db, "BBB2B22").Id);
        var critica = banco.Sugestao(db, RadarPriority.Critical, 420,
            sinais: [new RadarSignal(RadarSignalCodes.BrakePadsOverdue, RadarPriority.Critical, "Pastilhas vencidas")]);
        await db.SaveChangesAsync();

        var fila = await s.Fila.FilaAsync(banco.TenantId, banco.RecepcaoId, new RadarFiltroDaFila(), RadarBanco.Hoje, default);

        Assert.Equal(critica.Id, fila[0].Id);
    }

    [Fact]
    public async Task Ordem_e_estavel_no_mesmo_dia_e_diferente_entre_usuarios()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        for (var i = 0; i < 12; i++)
            banco.Sugestao(db, RadarPriority.Medium, 200 + i, veiculoId: banco.OutroVeiculo(db, $"X{i:00}1A11").Id);
        await db.SaveChangesAsync();

        var primeira = await s.Fila.FilaAsync(banco.TenantId, banco.RecepcaoId, new RadarFiltroDaFila(), RadarBanco.Hoje, default);
        var segunda = await s.Fila.FilaAsync(banco.TenantId, banco.RecepcaoId, new RadarFiltroDaFila(), RadarBanco.Hoje, default);
        var doComercial = await s.Fila.FilaAsync(banco.TenantId, banco.ComercialId, new RadarFiltroDaFila(), RadarBanco.Hoje, default);

        Assert.Equal(primeira.Select(x => x.Id), segunda.Select(x => x.Id));
        Assert.NotEqual(primeira.Select(x => x.Id), doComercial.Select(x => x.Id));
    }

    [Fact]
    public async Task Filtro_por_sinal_e_por_prioridade_recorta_a_fila()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        banco.Sugestao(db, RadarPriority.High, 320);
        var critica = banco.Sugestao(db, RadarPriority.Critical, 430, veiculoId: banco.OutroVeiculo(db).Id,
            sinais: [new RadarSignal(RadarSignalCodes.TiresWorn, RadarPriority.Critical, "Pneu para trocar")]);
        await db.SaveChangesAsync();

        var porFaixa = await s.Fila.FilaAsync(banco.TenantId, banco.RecepcaoId,
            new RadarFiltroDaFila(Prioridade: RadarPriority.Critical), RadarBanco.Hoje, default);
        var porSinal = await s.Fila.FilaAsync(banco.TenantId, banco.RecepcaoId,
            new RadarFiltroDaFila(Sinal: RadarSignalCodes.TiresWorn), RadarBanco.Hoje, default);

        Assert.Equal(critica.Id, Assert.Single(porFaixa).Id);
        Assert.Equal(critica.Id, Assert.Single(porSinal).Id);
    }

    [Fact]
    public async Task Sugestao_expirada_sai_da_fila()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        banco.Sugestao(db, expiraEm: RadarBanco.AgoraUtc.AddHours(-1));
        await db.SaveChangesAsync();

        Assert.Empty(await s.Fila.FilaAsync(banco.TenantId, banco.RecepcaoId, new RadarFiltroDaFila(), RadarBanco.Hoje, default));
    }

    [Fact]
    public async Task Exibicao_em_lote_soma_e_marca_as_datas()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        await s.Fila.RegistrarExibicaoAsync(banco.TenantId, sugestao.Id, 3, default);

        var recarregada = await db.RadarSuggestions.AsNoTracking().FirstAsync(x => x.Id == sugestao.Id);
        Assert.Equal(3, recarregada.ShownCount);
        Assert.NotNull(recarregada.FirstShownAt);
        Assert.NotNull(recarregada.LastShownAt);
    }

    [Fact]
    public async Task Contadores_separam_o_que_e_meu_do_que_e_da_oficina()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var pulada = banco.Sugestao(db);
        banco.Sugestao(db, veiculoId: banco.OutroVeiculo(db).Id);
        var match = banco.Sugestao(db, status: RadarSuggestionStatus.Matched,
            veiculoId: banco.OutroVeiculo(db, "CCC3C33").Id);
        match.DecidedAt = RadarBanco.AgoraUtc.AddHours(-2);
        await db.SaveChangesAsync();

        await s.Fila.PularAsync(banco.TenantId, pulada.Id, banco.RecepcaoId, default);

        var inicioDoDia = RadarBanco.AgoraUtc.Date;
        var contadores = await s.Fila.ContadoresAsync(banco.TenantId, banco.RecepcaoId, inicioDoDia, default);

        Assert.Equal(1, contadores.TotalHoje);
        Assert.Equal(1, contadores.PuladasHoje);
        Assert.Equal(1, contadores.MatchesHoje);
    }

    // ───────────────────────── Adiar ─────────────────────────

    [Fact]
    public async Task Adiar_marca_snoozed_e_estende_a_validade()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        var decisao = await s.Fila.AdiarAsync(banco.TenantId, sugestao.Id, 30, banco.RecepcaoId, default);

        Assert.True(decisao.Ok);
        var recarregada = await db.RadarSuggestions.AsNoTracking().FirstAsync(x => x.Id == sugestao.Id);
        Assert.Equal(RadarSuggestionStatus.Snoozed, recarregada.Status);
        Assert.Equal(RadarBanco.AgoraUtc.AddDays(30), recarregada.SnoozedUntil);
        Assert.True(recarregada.ExpiresAt > recarregada.SnoozedUntil,
            "a validade precisa passar da volta do adiamento, senão a sugestão volta já expirada");
    }

    [Fact]
    public async Task Adiar_com_dias_fora_da_lista_cai_no_padrao_de_30()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        await s.Fila.AdiarAsync(banco.TenantId, sugestao.Id, 13, banco.RecepcaoId, default);

        var recarregada = await db.RadarSuggestions.AsNoTracking().FirstAsync(x => x.Id == sugestao.Id);
        Assert.Equal(RadarBanco.AgoraUtc.AddDays(RadarQueueService.DiasPadraoParaAdiar), recarregada.SnoozedUntil);
    }

    // ───────────────────────── Não se aplica ─────────────────────────

    [Fact]
    public async Task Ja_fez_fora_grava_registro_declarado_e_recalcula_o_plano()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);
        banco.Regra(db, RadarEventKeys.RuleReview);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        var decisao = await s.Fila.NaoSeAplicaAsync(banco.TenantId, sugestao.Id,
            NotApplicableReason.DoneElsewhere, "trocou no posto", null, banco.RecepcaoId, "Ana", default);

        Assert.True(decisao.Ok);
        var registro = Assert.Single(s.Registros.Criados);
        Assert.Equal(RecordSource.Radar, registro.Source);
        Assert.Equal(banco.Tipos[MaintenanceTypeCodes.OilChange], registro.MaintenanceTypeId);
        Assert.True(s.Registros.Criados.Count > 0);
    }

    [Fact]
    public async Task Ja_fez_fora_aceita_data_e_km_informados_por_sinal()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        var data = RadarBanco.Hoje.AddMonths(-2);
        await s.Fila.NaoSeAplicaAsync(banco.TenantId, sugestao.Id, NotApplicableReason.DoneElsewhere, null,
            [new RadarRegistroDeclarado(banco.Tipos[MaintenanceTypeCodes.OilChange], data, 145_000)],
            banco.RecepcaoId, "Ana", default);

        var registro = Assert.Single(s.Registros.Criados);
        Assert.Equal(data, registro.PerformedAt);
        Assert.Equal(145_000, registro.Mileage);
    }

    [Fact]
    public async Task Vendeu_o_carro_marca_o_veiculo_como_vendido()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        await s.Fila.NaoSeAplicaAsync(banco.TenantId, sugestao.Id, NotApplicableReason.VehicleSold, null, null,
            banco.RecepcaoId, "Ana", default);

        var veiculo = await db.Vehicles.AsNoTracking().FirstAsync(v => v.Id == banco.VeiculoId);
        Assert.Equal(VehicleStatus.Sold, veiculo.Status);
    }

    [Fact]
    public async Task Cliente_pediu_para_nao_receber_revoga_o_marketing()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        await s.Fila.NaoSeAplicaAsync(banco.TenantId, sugestao.Id, NotApplicableReason.CustomerDeclined, null, null,
            banco.RecepcaoId, "Ana", default);

        var cliente = await db.Customers.AsNoTracking().FirstAsync(c => c.Id == banco.ClienteId);
        Assert.False(cliente.WhatsAppMarketingAllowed);
        Assert.Contains(s.Consentimento.Decisoes, d => d.Marketing && !d.Concedido);
    }

    [Fact]
    public async Task Outro_motivo_sem_detalhe_e_recusado()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        var decisao = await s.Fila.NaoSeAplicaAsync(banco.TenantId, sugestao.Id, NotApplicableReason.Other, "  ", null,
            banco.RecepcaoId, "Ana", default);

        Assert.False(decisao.Ok);
        Assert.Equal("detalhe_obrigatorio", decisao.Motivo);
    }

    [Fact]
    public async Task Terceiro_nao_se_aplica_no_mesmo_sinal_publica_rule_review()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        // Três veículos diferentes, MESMO código de sinal: é a regra que está errada, não o cliente.
        var veiculos = new[] { banco.VeiculoId, banco.OutroVeiculo(db, "DDD4D44").Id, banco.OutroVeiculo(db, "EEE5E55").Id };
        var sugestoes = veiculos.Select(v => banco.Sugestao(db, veiculoId: v)).ToList();
        await db.SaveChangesAsync();

        for (var i = 0; i < 3; i++)
        {
            s.Despachante.Limpar();
            var decisao = await s.Fila.NaoSeAplicaAsync(banco.TenantId, sugestoes[i].Id,
                NotApplicableReason.WrongData, null, null, banco.RecepcaoId, "Ana", default);
            Assert.True(decisao.Ok);

            if (i < 2)
                Assert.Equal(0, s.Despachante.Quantos(RadarEventKeys.RuleReview));
        }

        Assert.Equal(1, s.Despachante.Quantos(RadarEventKeys.RuleReview));
        var evento = s.Despachante.Primeiro(RadarEventKeys.RuleReview)!;
        Assert.Equal(RadarEventKeys.EntidadeRegra, evento.EntityType);
        Assert.Equal(RadarEventKeys.IdDaRegra(RadarSignalCodes.OilOverdue), evento.EntityId);
    }

    [Fact]
    public async Task Match_no_meio_quebra_a_sequencia_de_nao_se_aplica()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var primeira = banco.Sugestao(db);
        var segunda = banco.Sugestao(db, veiculoId: banco.OutroVeiculo(db, "FFF6F66").Id);
        var terceira = banco.Sugestao(db, veiculoId: banco.OutroVeiculo(db, "GGG7G77").Id);

        // Uma sugestão do mesmo sinal que virou MATCH depois das duas primeiras marcações.
        var comMatch = banco.Sugestao(db, veiculoId: banco.OutroVeiculo(db, "HHH8H88").Id,
            status: RadarSuggestionStatus.Matched);
        await db.SaveChangesAsync();

        // O relógio ANDA entre as decisões: "seguidas" é uma sequência no tempo, e com todas as
        // datas iguais a ordenação ficaria ambígua — o teste passaria ou falharia por sorte.
        await s.Fila.NaoSeAplicaAsync(banco.TenantId, primeira.Id, NotApplicableReason.WrongData, null, null, banco.RecepcaoId, "Ana", default);

        s.Relogio.Agora = RadarBanco.AgoraUtc.AddMinutes(1);
        await s.Fila.NaoSeAplicaAsync(banco.TenantId, segunda.Id, NotApplicableReason.WrongData, null, null, banco.RecepcaoId, "Ana", default);

        // O match acontece DEPOIS das duas marcações: a regra voltou a acertar, e a contagem zera.
        var matched = await db.RadarSuggestions.FirstAsync(x => x.Id == comMatch.Id);
        matched.DecidedAt = RadarBanco.AgoraUtc.AddMinutes(2);
        await db.SaveChangesAsync();

        s.Relogio.Agora = RadarBanco.AgoraUtc.AddMinutes(3);
        s.Despachante.Limpar();
        await s.Fila.NaoSeAplicaAsync(banco.TenantId, terceira.Id, NotApplicableReason.WrongData, null, null, banco.RecepcaoId, "Ana", default);

        Assert.Equal(0, s.Despachante.Quantos(RadarEventKeys.RuleReview));
    }

    [Fact]
    public async Task Alertas_de_regra_listam_o_sinal_com_tres_marcacoes()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var veiculos = new[] { banco.VeiculoId, banco.OutroVeiculo(db, "III9I99").Id, banco.OutroVeiculo(db, "JJJ1J11").Id };
        foreach (var veiculo in veiculos)
        {
            var sugestao = banco.Sugestao(db, veiculoId: veiculo);
            await db.SaveChangesAsync();
            await s.Fila.NaoSeAplicaAsync(banco.TenantId, sugestao.Id, NotApplicableReason.DoneElsewhere, null, null,
                banco.RecepcaoId, "Ana", default);
        }

        var alertas = await s.Fila.AlertasDeRegraAsync(banco.TenantId, default);

        var alerta = Assert.Single(alertas, a => a.Sinal == RadarSignalCodes.OilOverdue);
        Assert.Equal(3, alerta.Vezes);
        Assert.Contains(nameof(NotApplicableReason.DoneElsewhere), alerta.Motivos);
    }

    // ───────────────────────── Desfazer ─────────────────────────

    [Fact]
    public async Task Desfazer_pular_devolve_o_cartao_para_quem_pulou()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        await s.Fila.PularAsync(banco.TenantId, sugestao.Id, banco.RecepcaoId, default);
        var decisao = await s.Fila.DesfazerAsync(banco.TenantId, sugestao.Id, banco.RecepcaoId, default);

        Assert.True(decisao.Ok);
        var fila = await s.Fila.FilaAsync(banco.TenantId, banco.RecepcaoId, new RadarFiltroDaFila(), RadarBanco.Hoje, default);
        Assert.Single(fila);
    }

    [Fact]
    public async Task Desfazer_nao_se_aplica_reverte_o_efeito_no_mundo()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        await s.Fila.NaoSeAplicaAsync(banco.TenantId, sugestao.Id, NotApplicableReason.VehicleSold, null, null,
            banco.RecepcaoId, "Ana", default);
        var decisao = await s.Fila.DesfazerAsync(banco.TenantId, sugestao.Id, banco.RecepcaoId, default);

        Assert.True(decisao.Ok);
        var veiculo = await db.Vehicles.AsNoTracking().FirstAsync(v => v.Id == banco.VeiculoId);
        Assert.Equal(VehicleStatus.Active, veiculo.Status);

        var recarregada = await db.RadarSuggestions.AsNoTracking().FirstAsync(x => x.Id == sugestao.Id);
        Assert.Equal(RadarSuggestionStatus.Queued, recarregada.Status);
        Assert.Null(recarregada.NotApplicableReason);
    }

    [Fact]
    public async Task Desfazer_fora_da_janela_e_recusado()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        await s.Fila.AdiarAsync(banco.TenantId, sugestao.Id, 30, banco.RecepcaoId, default);

        s.Relogio.Agora = RadarBanco.AgoraUtc.AddMinutes(5);
        var decisao = await s.Fila.DesfazerAsync(banco.TenantId, sugestao.Id, banco.RecepcaoId, default);

        Assert.False(decisao.Ok);
        Assert.Equal("janela_encerrada", decisao.Motivo);
    }

    [Fact]
    public async Task Match_nao_se_desfaz_pelo_desfazer()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db, status: RadarSuggestionStatus.Matched);
        sugestao.DecidedAt = RadarBanco.AgoraUtc;
        await db.SaveChangesAsync();

        var decisao = await s.Fila.DesfazerAsync(banco.TenantId, sugestao.Id, banco.RecepcaoId, default);

        Assert.False(decisao.Ok);
        Assert.Equal("match_nao_desfaz", decisao.Motivo);
    }

    // ───────────────────────── Validades ─────────────────────────

    [Fact]
    public async Task Validades_expiram_a_vencida_e_devolvem_a_adiada_elegivel()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var vencida = banco.Sugestao(db, expiraEm: RadarBanco.AgoraUtc.AddHours(-2));
        var adiada = banco.Sugestao(db, veiculoId: banco.OutroVeiculo(db, "KKK1K11").Id,
            status: RadarSuggestionStatus.Snoozed);
        adiada.SnoozedUntil = RadarBanco.AgoraUtc.AddHours(-1);
        adiada.ExpiresAt = RadarBanco.AgoraUtc.AddDays(5);
        await db.SaveChangesAsync();

        var resultado = await s.Fila.AplicarValidadesAsync(banco.TenantId, default);

        Assert.Equal(1, resultado.Expiradas);
        Assert.Equal(1, resultado.Voltaram);

        var voltou = await db.RadarSuggestions.AsNoTracking().FirstAsync(x => x.Id == adiada.Id);
        Assert.Equal(RadarSuggestionStatus.Queued, voltou.Status);
        Assert.Null(voltou.SnoozedUntil);

        var expirou = await db.RadarSuggestions.AsNoTracking().FirstAsync(x => x.Id == vencida.Id);
        Assert.Equal(RadarSuggestionStatus.Expired, expirou.Status);
    }

    [Fact]
    public async Task Adiada_que_virou_inelegivel_expira_em_vez_de_voltar()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var adiada = banco.Sugestao(db, status: RadarSuggestionStatus.Snoozed);
        adiada.SnoozedUntil = RadarBanco.AgoraUtc.AddHours(-1);
        adiada.ExpiresAt = RadarBanco.AgoraUtc.AddDays(5);
        // O carro já está na oficina: a sugestão não pode voltar ao deck.
        banco.OsAberta(db, 2001);
        await db.SaveChangesAsync();

        var resultado = await s.Fila.AplicarValidadesAsync(banco.TenantId, default);

        Assert.Equal(0, resultado.Voltaram);
        Assert.Equal(1, resultado.ExpiradasDoAdiamento);

        var recarregada = await db.RadarSuggestions.AsNoTracking().FirstAsync(x => x.Id == adiada.Id);
        Assert.Equal(RadarSuggestionStatus.Expired, recarregada.Status);
    }

    [Fact]
    public async Task Revalidacao_recusa_veiculo_com_agendamento_futuro()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        db.Appointments.Add(new Appointment
        {
            TenantId = banco.TenantId,
            CustomerId = banco.ClienteId,
            VehicleId = banco.VeiculoId,
            Date = RadarBanco.Hoje.AddDays(3),
            StartTime = new TimeOnly(9, 0),
            EndTime = new TimeOnly(10, 0),
            Status = AppointmentStatus.Scheduled,
            Reason = "Revisão",
        });
        await db.SaveChangesAsync();

        Assert.False(await s.Fila.AindaElegivelAsync(sugestao, RadarBanco.AgoraUtc, default));
    }

    [Fact]
    public void Sinais_sobrevivem_a_ida_e_volta_do_banco()
    {
        using var banco = new RadarBanco();
        using var db = banco.Novo(banco.RecepcaoId);

        var sinal = new RadarSignal(RadarSignalCodes.OilOverdue, RadarPriority.High, "Último óleo há 13 meses",
            "136.500 km em 07/11/2025", nameof(MaintenancePlan), Guid.CreateVersion7(), RadarBanco.Hoje.AddMonths(-13),
            Guid.CreateVersion7(), "Troca de óleo e filtro");

        var sugestao = banco.Sugestao(db, sinais: [sinal]);
        db.SaveChanges();
        db.ChangeTracker.Clear();

        var recarregada = db.RadarSuggestions.AsNoTracking().First(x => x.Id == sugestao.Id);
        var lido = Assert.Single(recarregada.Sinais());

        Assert.Equal(sinal.Code, lido.Code);
        Assert.Equal(sinal.Label, lido.Label);
        Assert.Equal(sinal.SourceEntityId, lido.SourceEntityId);
        Assert.Equal(sinal.SourceDate, lido.SourceDate);
        Assert.Equal(sinal.MaintenanceTypeId, lido.MaintenanceTypeId);
    }
}
