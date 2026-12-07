using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Schedule;
using MareAuto.Infrastructure.Services.Settings;

namespace MareAuto.Tests.Configuracoes;

/// <summary>
/// Aba "Baias e horários" (API §3; TELAS §3.29). As entidades são do módulo <c>agenda</c>, e o
/// "restaurar padrão" reaproveita <c>AgendaSeedDefaults</c> — o teste prova que é a MESMA lista do
/// provisionamento, e não uma segunda cópia que sairia do ar na primeira mudança.
/// </summary>
public sealed class BaiasEHorariosServiceTests
{
    [Fact]
    public async Task Lista_vem_do_seed_do_modulo_agenda_na_ordem_da_agenda()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var baias = await ConfiguracoesBanco.Agenda(db).ListarBaiasAsync(banco.TenantId, false, CancellationToken.None);

        Assert.Equal(AgendaSeedDefaults.Baias.Count, baias.Count);
        Assert.Equal(AgendaSeedDefaults.Baias.Select(b => b.Nome), baias.Select(b => b.Name));
    }

    [Fact]
    public async Task Baia_nova_entra_no_fim_da_fila()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Agenda(db);

        var r = await servico.CriarBaiaAsync(banco.TenantId, new BaiaParaSalvar { Nome = "Rampa 3", Tipo = "Lift" },
            CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        var baias = await servico.ListarBaiasAsync(banco.TenantId, false, CancellationToken.None);
        Assert.Equal("Rampa 3", baias[^1].Name);
        Assert.Equal(BayType.Lift, baias[^1].Type);
        Assert.True(baias[^1].IsActive);
    }

    [Fact]
    public async Task Baia_com_nome_repetido_e_recusada_sem_diferenciar_maiusculas()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var r = await ConfiguracoesBanco.Agenda(db)
            .CriarBaiaAsync(banco.TenantId, new BaiaParaSalvar { Nome = "rampa 1" }, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.True(r.Erro!.Campos!.ContainsKey("nome"));
    }

    [Fact]
    public async Task Baia_sem_nome_e_recusada()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var r = await ConfiguracoesBanco.Agenda(db)
            .CriarBaiaAsync(banco.TenantId, new BaiaParaSalvar { Nome = "   " }, CancellationToken.None);

        Assert.False(r.Ok);
    }

    [Fact]
    public async Task Tipo_de_baia_desconhecido_e_recusado_dizendo_quais_existem()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var r = await ConfiguracoesBanco.Agenda(db)
            .CriarBaiaAsync(banco.TenantId, new BaiaParaSalvar { Nome = "Box novo", Tipo = "Guincho" }, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Contains("Lift", r.Erro!.Campos!["tipo"]);
    }

    [Fact]
    public async Task Desativar_baia_com_agendamento_futuro_avisa_sem_bloquear()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Agenda(db);
        var baiaId = banco.PrimeiraBaia(db);
        banco.CriarAgendamento(db, baiaId);

        var r = await servico.AtualizarBaiaAsync(banco.TenantId, baiaId, new BaiaParaSalvar { Ativa = false },
            CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        Assert.False(r.Baia!.IsActive);
        Assert.Contains(r.Avisos!, a => a.Contains("agendamento"));
    }

    [Fact]
    public async Task Remover_baia_usada_desativa_em_vez_de_excluir()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Agenda(db);
        var baiaId = banco.PrimeiraBaia(db);
        banco.CriarAgendamento(db, baiaId);

        var r = await servico.RemoverBaiaAsync(banco.TenantId, baiaId, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        Assert.False(r.Baia!.IsActive);
        Assert.Contains(r.Avisos!, a => a.Contains("histórico"));
        // A linha continua existindo: a agenda de meses atrás mostra o nome da baia.
        Assert.Equal(AgendaSeedDefaults.Baias.Count,
            (await servico.ListarBaiasAsync(banco.TenantId, false, CancellationToken.None)).Count);
    }

    [Fact]
    public async Task Remover_baia_nunca_usada_exclui_de_fato()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Agenda(db);

        var criada = await servico.CriarBaiaAsync(banco.TenantId, new BaiaParaSalvar { Nome = "Box extra" }, CancellationToken.None);
        await db.SaveChangesAsync();

        var r = await servico.RemoverBaiaAsync(banco.TenantId, criada.Baia!.Id, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        var baias = await servico.ListarBaiasAsync(banco.TenantId, false, CancellationToken.None);
        Assert.DoesNotContain("Box extra", baias.Select(b => b.Name));
    }

    [Fact]
    public async Task Baia_de_outro_tenant_nao_e_encontrada()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Agenda(db);
        var baiaId = banco.PrimeiraBaia(db);

        var r = await servico.AtualizarBaiaAsync(banco.OutroTenantId, baiaId, new BaiaParaSalvar { Nome = "Invadida" },
            CancellationToken.None);

        Assert.False(r.Ok);
        Assert.True(r.Erro!.NaoEncontrado);
    }

    // ───────────────────────── Horários ─────────────────────────

    [Fact]
    public async Task Os_sete_dias_existem_e_domingo_vem_fechado()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var dias = (await ConfiguracoesBanco.Agenda(db).ListarHorariosAsync(banco.TenantId, null, CancellationToken.None)).Dias;

        Assert.Equal(7, dias.Count);
        Assert.Equal(Enumerable.Range(0, 7), dias.Select(d => d.DayOfWeek));
        Assert.True(dias[0].IsClosed);
        Assert.Equal(new TimeOnly(8, 0), dias[1].OpensAt);
    }

    [Fact]
    public async Task Horario_salvo_fecha_sabado_e_zera_as_horas()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Agenda(db);

        var r = await servico.SalvarHorariosAsync(banco.TenantId, null,
            [new HorarioParaSalvar { DiaSemana = 6, Fechado = true }], CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        var dias = (await servico.ListarHorariosAsync(banco.TenantId, null, CancellationToken.None)).Dias;
        var sabado = dias.Single(d => d.DayOfWeek == 6);
        Assert.True(sabado.IsClosed);
        Assert.Null(sabado.OpensAt);
        Assert.Equal(0, sabado.MinutosAbertos());
        Assert.Contains("dia6", r.Mudancas.Keys);
    }

    [Fact]
    public async Task Fechar_depois_de_abrir_e_obrigatorio()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var r = await ConfiguracoesBanco.Agenda(db).SalvarHorariosAsync(banco.TenantId, null,
            [new HorarioParaSalvar { DiaSemana = 2, Abre = "18:00", Fecha = "08:00" }], CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Contains("dias[2].fecha", r.Erro!.Campos!.Keys);
    }

    [Fact]
    public async Task Almoco_fora_do_horario_de_funcionamento_e_recusado()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var r = await ConfiguracoesBanco.Agenda(db).SalvarHorariosAsync(banco.TenantId, null,
            [new HorarioParaSalvar { DiaSemana = 2, Abre = "08:00", Fecha = "18:00", AlmocoInicio = "19:00", AlmocoFim = "20:00" }],
            CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Contains("dias[2].almoco", r.Erro!.Campos!.Keys);
    }

    [Fact]
    public async Task Almoco_pela_metade_e_recusado()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var r = await ConfiguracoesBanco.Agenda(db).SalvarHorariosAsync(banco.TenantId, null,
            [new HorarioParaSalvar { DiaSemana = 3, Abre = "08:00", Fecha = "18:00", AlmocoInicio = "12:00" }],
            CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Contains("dias[3].almoco", r.Erro!.Campos!.Keys);
    }

    [Fact]
    public async Task Dia_fora_de_zero_a_seis_e_recusado()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var r = await ConfiguracoesBanco.Agenda(db).SalvarHorariosAsync(banco.TenantId, null,
            [new HorarioParaSalvar { DiaSemana = 9, Fechado = true }], CancellationToken.None);

        Assert.False(r.Ok);
    }

    [Fact]
    public async Task Fechar_a_semana_inteira_avisa_que_a_agenda_fica_sem_horario()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var todos = Enumerable.Range(0, 7).Select(d => new HorarioParaSalvar { DiaSemana = d, Fechado = true }).ToList();
        var r = await ConfiguracoesBanco.Agenda(db).SalvarHorariosAsync(banco.TenantId, null, todos, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        Assert.Contains(r.Avisos, a => a.Contains("nenhum horário"));
    }

    [Fact]
    public async Task Lista_de_dias_vazia_e_recusada()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        Assert.False((await ConfiguracoesBanco.Agenda(db).SalvarHorariosAsync(banco.TenantId, null, [], CancellationToken.None)).Ok);
        Assert.False((await ConfiguracoesBanco.Agenda(db).SalvarHorariosAsync(banco.TenantId, null, null, CancellationToken.None)).Ok);
    }

    // ───────────────────────── Restaurar padrão ─────────────────────────

    [Fact]
    public async Task Restaurar_padrao_recria_so_o_que_falta_e_nao_mexe_no_ajustado()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Agenda(db);

        // A oficina renomeou uma baia e apagou outra; e mudou o horário da terça.
        var baias = await servico.ListarBaiasAsync(banco.TenantId, false, CancellationToken.None);
        var alinhamento = baias.Single(b => b.Name == "Alinhamento");
        db.Bays.Remove(db.Bays.Single(b => b.Id == alinhamento.Id));
        await servico.SalvarHorariosAsync(banco.TenantId, null,
            [new HorarioParaSalvar { DiaSemana = 2, Abre = "09:00", Fecha = "17:00" }], CancellationToken.None);
        await db.SaveChangesAsync();

        var (baiasCriadas, diasCriados) = await servico.RestaurarPadraoAsync(banco.TenantId, null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.Equal(1, baiasCriadas);
        Assert.Equal(0, diasCriados);
        var depois = (await servico.ListarHorariosAsync(banco.TenantId, null, CancellationToken.None)).Dias;
        Assert.Equal(new TimeOnly(9, 0), depois.Single(d => d.DayOfWeek == 2).OpensAt);   // o ajuste ficou
    }

    [Fact]
    public async Task Restaurar_padrao_e_idempotente()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Agenda(db);

        var primeira = await servico.RestaurarPadraoAsync(banco.TenantId, null, CancellationToken.None);
        await db.SaveChangesAsync();
        var segunda = await servico.RestaurarPadraoAsync(banco.TenantId, null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.Equal((0, 0), primeira);
        Assert.Equal((0, 0), segunda);
        Assert.Equal(AgendaSeedDefaults.Baias.Count,
            (await servico.ListarBaiasAsync(banco.TenantId, false, CancellationToken.None)).Count);
    }
}
