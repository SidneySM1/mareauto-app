using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Schedule;

namespace MareAuto.Tests.Agenda;

/// <summary>
/// Regras de AGE-02 e da decisão 16 do PLANO: quem cria OS, quem não cria, o que "Chegou" faz, e o
/// <c>osId</c> que vincula a OS existente em vez de abrir uma segunda.
/// </summary>
public class AppointmentServiceTests : IDisposable
{
    private readonly AgendaBanco _banco = new();

    public void Dispose() => _banco.Dispose();

    private static NovoAgendamento Pedido(
        Guid tenantId, Guid? clienteId = null, Guid? veiculoId = null, Guid? osId = null,
        string? contatoNome = null, string? contatoTelefone = null, int hora = 9, int minutos = 60,
        Guid? baiaId = null, Guid? mecanicoId = null, bool forcar = false, bool podeSobreReservar = false,
        IReadOnlyList<Guid>? servicoIds = null) =>
        new(tenantId,
            AgendaBanco.ProximaTerca(),
            new TimeOnly(hora, 0),
            minutos,
            OsId: osId,
            ClienteId: clienteId,
            VeiculoId: veiculoId,
            ContatoNome: contatoNome,
            ContatoTelefone: contatoTelefone,
            ServicoIds: servicoIds,
            BaiaId: baiaId,
            MecanicoId: mecanicoId,
            Motivo: "Revisão de 10 mil km",
            Origem: AppointmentSource.Phone,
            Forcar: forcar,
            PodeSobreReservar: podeSobreReservar);

    // ───────────────────────── T02 e o agendamento avulso ─────────────────────────

    [Fact]
    public async Task Cliente_e_veiculo_criam_uma_OS_agendada()
    {
        using var db = _banco.Novo();
        var (clienteId, veiculoId) = _banco.CriarClienteComVeiculo(db);
        var porta = new PortaFake();
        var uow = new UnitOfWorkFake(db);
        var servico = _banco.Servico(db, porta);

        var r = await servico.CriarAsync(Pedido(_banco.TenantId, clienteId, veiculoId), _banco.UsuarioId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal(1, porta.OsCriadas);
        Assert.Equal(0, porta.T04Aplicados);
        Assert.NotNull(r.Agendamento!.ServiceOrderId);
        Assert.Equal(AppointmentStatus.Scheduled, r.Agendamento.Status);
        Assert.Single(uow.Eventos, e => e.EventKey == AgendaEventKeys.AppointmentCreated);
    }

    [Fact]
    public async Task So_nome_e_telefone_nao_cria_OS()
    {
        using var db = _banco.Novo();
        var porta = new PortaFake();
        var servico = _banco.Servico(db, porta);

        var r = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Rita Albuquerque", contatoTelefone: "(85) 97777-6666"),
            _banco.UsuarioId, CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal(0, porta.OsCriadas);
        Assert.Null(r.Agendamento!.ServiceOrderId);
        Assert.Equal("5585977776666", r.Agendamento.ContactPhone);
    }

    [Fact]
    public async Task Agendamento_avulso_funciona_sem_o_modulo_os_ligado()
    {
        using var db = _banco.Novo();
        // Porta padrão (módulo `os` não ligado): o avulso tem de continuar funcionando.
        var servico = _banco.Servico(db, new AgendaServiceOrderPortIndisponivel());

        var r = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Rita", contatoTelefone: "5585977776666"),
            _banco.UsuarioId, CancellationToken.None);

        Assert.True(r.Ok);
    }

    [Fact]
    public async Task Sem_o_modulo_os_o_agendamento_com_cadastro_recusa_com_erro_claro()
    {
        using var db = _banco.Novo();
        var (clienteId, veiculoId) = _banco.CriarClienteComVeiculo(db);
        var servico = _banco.Servico(db, new AgendaServiceOrderPortIndisponivel());

        var r = await servico.CriarAsync(
            Pedido(_banco.TenantId, clienteId, veiculoId), _banco.UsuarioId, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Equal(AgendaServiceOrderPortIndisponivel.Codigo, r.Codigo);
        Assert.Contains("ordens de serviço ainda não está ligado", r.Erro);
    }

    [Fact]
    public async Task Veiculo_de_outro_cliente_e_recusado()
    {
        using var db = _banco.Novo();
        var (clienteId, _) = _banco.CriarClienteComVeiculo(db, "Sidney");
        var (_, veiculoDeOutro) = _banco.CriarClienteComVeiculo(db, "Ana");
        var servico = _banco.Servico(db);

        var r = await servico.CriarAsync(
            Pedido(_banco.TenantId, clienteId, veiculoDeOutro), _banco.UsuarioId, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Contains("veiculoId", r.Campos.Keys);
    }

    [Fact]
    public async Task Sem_identificacao_nenhuma_e_validacao()
    {
        using var db = _banco.Novo();
        var servico = _banco.Servico(db);

        var r = await servico.CriarAsync(Pedido(_banco.TenantId), _banco.UsuarioId, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Equal("validacao", r.Codigo);
    }

    [Fact]
    public async Task Duracao_vem_da_soma_dos_servicos_arredondada_para_a_grade()
    {
        using var db = _banco.Novo();
        var oleo = _banco.CriarServico(db, "Troca de óleo", 45);
        var alinhamento = _banco.CriarServico(db, "Alinhamento", 30);
        var servico = _banco.Servico(db);

        // 45 + 30 = 75 min → sobe para 90 (grade de 30 min).
        var r = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Rita", contatoTelefone: "5585977776666", minutos: 0,
                servicoIds: [oleo, alinhamento]),
            _banco.UsuarioId, CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal(90, r.Agendamento!.EstimatedMinutes);
        Assert.Equal(new TimeOnly(10, 30), r.Agendamento.EndTime);
    }

    // ───────────────────────── osId: T04 sem segunda OS ─────────────────────────

    [Fact]
    public async Task OsId_aplica_T04_na_OS_existente_e_nao_cria_outra()
    {
        using var db = _banco.Novo();
        var (clienteId, veiculoId) = _banco.CriarClienteComVeiculo(db);
        var osEmContato = Guid.CreateVersion7();
        var porta = new PortaFake
        {
            // Com osId, a agenda NÃO consulta "OS aberta para o veículo": a OS em Contato é o destino.
            OsAberta = new AgendaOsAberta(osEmContato, 1240, ServiceOrderStatus.Contact),
        };
        var servico = _banco.Servico(db, porta);

        var r = await servico.CriarAsync(
            Pedido(_banco.TenantId, clienteId, veiculoId, osId: osEmContato), _banco.UsuarioId, CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal(0, porta.OsCriadas);          // nenhuma OS nova
        Assert.Equal(1, porta.T04Aplicados);       // Contact → Scheduled na existente
        Assert.Equal(osEmContato, r.Agendamento!.ServiceOrderId);
        Assert.Equal(osEmContato, r.OsId);
    }

    [Fact]
    public async Task OsId_sem_cliente_e_veiculo_e_validacao()
    {
        using var db = _banco.Novo();
        var servico = _banco.Servico(db);

        var r = await servico.CriarAsync(
            Pedido(_banco.TenantId, osId: Guid.CreateVersion7(), contatoNome: "Rita", contatoTelefone: "5585977776666"),
            _banco.UsuarioId, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Equal("validacao", r.Codigo);
    }

    // ───────────────────────── os_aberta_para_veiculo ─────────────────────────

    [Fact]
    public async Task Veiculo_com_OS_aberta_devolve_os_aberta_para_veiculo_com_a_OS()
    {
        using var db = _banco.Novo();
        var (clienteId, veiculoId) = _banco.CriarClienteComVeiculo(db);
        var osAberta = Guid.CreateVersion7();
        var porta = new PortaFake { OsAberta = new AgendaOsAberta(osAberta, 1240, ServiceOrderStatus.InProgress) };
        var servico = _banco.Servico(db, porta);

        var r = await servico.CriarAsync(Pedido(_banco.TenantId, clienteId, veiculoId), _banco.UsuarioId, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDaAgenda.OsAbertaParaVeiculo, r.Codigo);
        Assert.Equal(409, r.Status);
        Assert.Equal(osAberta, r.OsId);
        Assert.Equal(1240, r.OsNumero);
        Assert.Equal(0, porta.OsCriadas);
    }

    // ───────────────────────── Conflito e sobre-reserva ─────────────────────────

    [Fact]
    public async Task Conflito_sem_permissao_e_sem_forcar_devolve_conflito_agenda()
    {
        using var db = _banco.Novo();
        var baia = _banco.PrimeiraBaia(db);
        var servico = _banco.Servico(db);
        var primeiro = Pedido(_banco.TenantId, contatoNome: "Rita", contatoTelefone: "5585977776666", baiaId: baia);

        var r1 = await servico.CriarAsync(primeiro, _banco.UsuarioId, CancellationToken.None);
        Assert.True(r1.Ok);
        await db.SaveChangesAsync();

        var r2 = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Marcos", contatoTelefone: "5585988887777", baiaId: baia),
            _banco.UsuarioId, CancellationToken.None);

        Assert.False(r2.Ok);
        Assert.Equal(CodigosDaAgenda.ConflitoAgenda, r2.Codigo);
        Assert.Equal(409, r2.Status);
        Assert.NotEmpty(r2.Avisos);
    }

    [Fact]
    public async Task Conflito_com_sobre_reserva_passa_com_avisos()
    {
        using var db = _banco.Novo();
        var baia = _banco.PrimeiraBaia(db);
        var servico = _banco.Servico(db);

        await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Rita", contatoTelefone: "5585977776666", baiaId: baia),
            _banco.UsuarioId, CancellationToken.None);
        await db.SaveChangesAsync();

        var r = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Marcos", contatoTelefone: "5585988887777", baiaId: baia,
                podeSobreReservar: true),
            _banco.UsuarioId, CancellationToken.None);

        Assert.True(r.Ok);
        Assert.NotEmpty(r.Avisos);
    }

    [Fact]
    public async Task Conflito_com_forcar_passa_mesmo_sem_a_permissao()
    {
        using var db = _banco.Novo();
        var baia = _banco.PrimeiraBaia(db);
        var servico = _banco.Servico(db);

        await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Rita", contatoTelefone: "5585977776666", baiaId: baia),
            _banco.UsuarioId, CancellationToken.None);
        await db.SaveChangesAsync();

        var r = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Marcos", contatoTelefone: "5585988887777", baiaId: baia, forcar: true),
            _banco.UsuarioId, CancellationToken.None);

        Assert.True(r.Ok);
        Assert.NotEmpty(r.Avisos);
    }

    // ───────────────────────── Chegou (T07 / wizard) ─────────────────────────

    [Fact]
    public async Task Chegou_com_OS_aplica_T07_e_nao_cria_OS()
    {
        using var db = _banco.Novo();
        var (clienteId, veiculoId) = _banco.CriarClienteComVeiculo(db);
        var porta = new PortaFake();
        var servico = _banco.Servico(db, porta);

        var criado = await servico.CriarAsync(Pedido(_banco.TenantId, clienteId, veiculoId), _banco.UsuarioId, CancellationToken.None);
        await db.SaveChangesAsync();

        var r = await servico.ChegouAsync(_banco.TenantId, criado.Agendamento!.Id, _banco.UsuarioId, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        Assert.Equal(1, porta.T07Aplicados);
        Assert.Equal(1, porta.OsCriadas);                 // segue sendo a OS do agendamento
        Assert.Equal(AppointmentStatus.Arrived, r.Agendamento!.Status);
        Assert.NotNull(r.Agendamento.ArrivedAt);
        Assert.Null(r.WizardUrl);
        Assert.Equal(1240, r.OsNumero);
    }

    [Fact]
    public async Task Chegou_sem_OS_leva_ao_wizard_de_entrada()
    {
        using var db = _banco.Novo();
        var porta = new PortaFake();
        var servico = _banco.Servico(db, porta);

        var criado = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Rita", contatoTelefone: "5585977776666"),
            _banco.UsuarioId, CancellationToken.None);
        await db.SaveChangesAsync();

        var r = await servico.ChegouAsync(_banco.TenantId, criado.Agendamento!.Id, _banco.UsuarioId, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        Assert.Equal(0, porta.T07Aplicados);
        Assert.Equal($"/os/nova?agendamento={criado.Agendamento.Id}", r.WizardUrl);
        Assert.Equal(AppointmentStatus.Arrived, r.Agendamento!.Status);
    }

    [Fact]
    public async Task Chegou_em_agendamento_cancelado_e_transicao_invalida()
    {
        using var db = _banco.Novo();
        var servico = _banco.Servico(db);
        var criado = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Rita", contatoTelefone: "5585977776666"),
            _banco.UsuarioId, CancellationToken.None);
        await db.SaveChangesAsync();

        await servico.CancelarAsync(_banco.TenantId, criado.Agendamento!.Id, "cliente_desistiu", _banco.UsuarioId, CancellationToken.None);
        await db.SaveChangesAsync();

        var r = await servico.ChegouAsync(_banco.TenantId, criado.Agendamento.Id, _banco.UsuarioId, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Equal("transicao_invalida", r.Codigo);
        Assert.Equal(409, r.Status);
    }

    // ───────────────────────── Confirmar, remarcar, cancelar, no-show ─────────────────────────

    [Fact]
    public async Task Confirmar_marca_confirmado_e_publica_o_evento()
    {
        using var db = _banco.Novo();
        var uow = new UnitOfWorkFake(db);
        var servico = _banco.Servico(db);
        var criado = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Rita", contatoTelefone: "5585977776666"),
            _banco.UsuarioId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        var r = await servico.ConfirmarAsync(_banco.TenantId, criado.Agendamento!.Id, _banco.UsuarioId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal(AppointmentStatus.Confirmed, r.Agendamento!.Status);
        Assert.NotNull(r.Agendamento.ConfirmedAt);
        Assert.Contains(uow.Eventos, e => e.EventKey == AgendaEventKeys.AppointmentConfirmed);
    }

    [Fact]
    public async Task Remarcar_derruba_a_confirmacao_e_avisa_o_cliente()
    {
        using var db = _banco.Novo();
        var uow = new UnitOfWorkFake(db);
        var servico = _banco.Servico(db);
        var criado = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Rita", contatoTelefone: "5585977776666", hora: 9),
            _banco.UsuarioId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);
        await servico.ConfirmarAsync(_banco.TenantId, criado.Agendamento!.Id, _banco.UsuarioId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);
        uow.Eventos.Clear();

        var r = await servico.AtualizarAsync(_banco.TenantId, criado.Agendamento.Id,
            new EdicaoDeAgendamento(Inicio: new TimeOnly(15, 0)), _banco.UsuarioId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal(new TimeOnly(15, 0), r.Agendamento!.StartTime);
        Assert.Equal(new TimeOnly(16, 0), r.Agendamento.EndTime);
        Assert.Equal(AppointmentStatus.Scheduled, r.Agendamento.Status);
        Assert.Null(r.Agendamento.ConfirmedAt);

        var evento = Assert.Single(uow.Eventos, e => e.EventKey == AgendaEventKeys.AppointmentRescheduledOrCancelled);
        Assert.Equal("remarcado", evento.Variables["agendamento.acao"]);
    }

    [Fact]
    public async Task Editar_so_a_baia_nao_avisa_o_cliente()
    {
        using var db = _banco.Novo();
        var uow = new UnitOfWorkFake(db);
        var servico = _banco.Servico(db);
        var criado = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Rita", contatoTelefone: "5585977776666"),
            _banco.UsuarioId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);
        uow.Eventos.Clear();

        var r = await servico.AtualizarAsync(_banco.TenantId, criado.Agendamento!.Id,
            new EdicaoDeAgendamento(BaiaId: _banco.SegundaBaia(db)), _banco.UsuarioId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Empty(uow.Eventos);
    }

    [Fact]
    public async Task Nao_compareceu_cancela_a_OS_vinculada_e_publica_no_show()
    {
        using var db = _banco.Novo();
        var (clienteId, veiculoId) = _banco.CriarClienteComVeiculo(db);
        var uow = new UnitOfWorkFake(db);
        var porta = new PortaFake();
        var servico = _banco.Servico(db, porta);

        var criado = await servico.CriarAsync(Pedido(_banco.TenantId, clienteId, veiculoId), _banco.UsuarioId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);
        uow.Eventos.Clear();

        var r = await servico.NaoCompareceuAsync(_banco.TenantId, criado.Agendamento!.Id, _banco.UsuarioId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal(AppointmentStatus.NoShow, r.Agendamento!.Status);
        Assert.Equal("no_show", r.Agendamento.CancelReason);
        Assert.Equal(1, porta.CancelamentosDeOs);
        Assert.Contains(uow.Eventos, e => e.EventKey == AgendaEventKeys.AppointmentNoShow);
    }

    [Fact]
    public async Task Cancelar_publica_remarcado_ou_cancelado_com_acao_cancelado()
    {
        using var db = _banco.Novo();
        var uow = new UnitOfWorkFake(db);
        var servico = _banco.Servico(db);
        var criado = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Rita", contatoTelefone: "5585977776666"),
            _banco.UsuarioId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);
        uow.Eventos.Clear();

        var r = await servico.CancelarAsync(_banco.TenantId, criado.Agendamento!.Id, "cliente_desistiu", _banco.UsuarioId, CancellationToken.None);
        await uow.CommitAsync(CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Equal(AppointmentStatus.Cancelled, r.Agendamento!.Status);
        var evento = Assert.Single(uow.Eventos, e => e.EventKey == AgendaEventKeys.AppointmentRescheduledOrCancelled);
        Assert.Equal("cancelado", evento.Variables["agendamento.acao"]);
    }

    [Fact]
    public async Task Cancelar_depois_de_chegar_e_recusado()
    {
        using var db = _banco.Novo();
        var servico = _banco.Servico(db);
        var criado = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Rita", contatoTelefone: "5585977776666"),
            _banco.UsuarioId, CancellationToken.None);
        await db.SaveChangesAsync();
        await servico.ChegouAsync(_banco.TenantId, criado.Agendamento!.Id, _banco.UsuarioId, CancellationToken.None);
        await db.SaveChangesAsync();

        var r = await servico.CancelarAsync(_banco.TenantId, criado.Agendamento.Id, "outro", _banco.UsuarioId, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Equal("transicao_invalida", r.Codigo);
    }

    [Fact]
    public async Task Toda_mutacao_grava_activity_log()
    {
        using var db = _banco.Novo();
        var log = new LogFake();
        var servico = _banco.Servico(db, log: log);

        var criado = await servico.CriarAsync(
            Pedido(_banco.TenantId, contatoNome: "Rita", contatoTelefone: "5585977776666"),
            _banco.UsuarioId, CancellationToken.None);
        await db.SaveChangesAsync();
        await servico.ConfirmarAsync(_banco.TenantId, criado.Agendamento!.Id, _banco.UsuarioId, CancellationToken.None);
        await db.SaveChangesAsync();
        await servico.CancelarAsync(_banco.TenantId, criado.Agendamento.Id, "outro", _banco.UsuarioId, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.Contains(log.Acoes, a => a.Action == "agenda.agendamento.criado");
        Assert.Contains(log.Acoes, a => a.Action == "agenda.agendamento.confirmado");
        Assert.Contains(log.Acoes, a => a.Action == "agenda.agendamento.cancelado");
    }
}
