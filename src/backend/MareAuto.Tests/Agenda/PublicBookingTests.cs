using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Schedule;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Agenda;

/// <summary>
/// Link público de agendamento (AGE-06): configuração, disponibilidade pública e chegada do pedido.
///
/// O que estes testes travam, em ordem de importância:
/// <list type="number">
/// <item><b>Conflito.</b> Duas pessoas no mesmo encaixe: a segunda recebe <c>horario_ocupado</c>, e
///   mesmo que as duas passem pela recontagem ao mesmo tempo, o ÍNDICE ÚNICO de assento recusa a
///   segunda gravação. O teste grava duas vezes a mesma chave para provar que o índice existe.</item>
/// <item><b>Cliente.</b> Pedido não cadastra ninguém; telefone que já é de cliente VINCULA.</item>
/// <item><b>Hostilidade.</b> Serviço fora da lista, tipo de veículo recusado, horário fora da grade,
///   antecedência mínima e teto por telefone — tudo conferido no servidor.</item>
/// <item><b>Confirmação.</b> No modo manual o cliente NÃO recebe "Agendado ✅" na hora; recebe
///   quando a recepção confirma.</item>
/// </list>
/// </summary>
public sealed class PublicBookingTests
{
    // ───────────────────────── Configuração ─────────────────────────

    [Fact]
    public async Task A_configuracao_nasce_desligada_com_os_tipos_marcados_e_sem_servico()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();

        var config = await banco.LinkPublico(db).ObterAsync(banco.TenantId, rastrear: false, default);

        Assert.False(config.Enabled);
        Assert.Empty(config.AllowedServiceIds);
        Assert.Equal(PublicBookingSeedDefaults.Categorias.Count, config.Categorias.Count);
        Assert.Contains(UserRole.Receptionist, config.Papeis);
        Assert.False(config.PodeLigar);
    }

    [Fact]
    public async Task Nao_liga_o_link_sem_servico_escolhido()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();

        var r = await banco.LinkPublico(db).SalvarAsync(banco.TenantId, new EdicaoDoLinkPublico(Ligado: true), default);

        Assert.False(r.Ok);
        Assert.Contains("servicoIds", r.Campos.Keys);
    }

    [Fact]
    public async Task Nao_liga_o_link_sem_destino_de_aviso()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var servicoId = banco.CriarServico(db);

        var r = await banco.LinkPublico(db).SalvarAsync(banco.TenantId, new EdicaoDoLinkPublico(
            Ligado: true, ServicoIds: [servicoId], AvisarGrupo: false, AvisarPapeis: []), default);

        Assert.False(r.Ok);
        Assert.Contains("avisarPapeis", r.Campos.Keys);
    }

    [Fact]
    public async Task Salvar_traduz_os_destinos_para_a_regra_de_notificacao()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var servicoId = banco.CriarServico(db);

        var r = await banco.LinkPublico(db).SalvarAsync(banco.TenantId, new EdicaoDoLinkPublico(
            Ligado: true,
            ServicoIds: [servicoId],
            AvisarGrupo: false,
            AvisarPapeis: [nameof(UserRole.Receptionist), nameof(UserRole.Sales)],
            AvisarNumero: "(85) 98888-7777"), default);
        Assert.True(r.Ok, r.Erro);
        await db.SaveChangesAsync();

        var regra = await db.NotificationRules.IgnoreQueryFilters()
            .FirstAsync(x => x.EventKey == AgendaEventKeys.AppointmentPublicRequested);

        Assert.True(regra.Enabled);
        Assert.Contains(NotificationChannel.InApp, regra.Canais);
        Assert.Contains(NotificationChannel.WhatsAppTeam, regra.Canais);
        // Grupo DESLIGADO na tela do link tem de sair da regra: senão o grupo recebe de qualquer jeito.
        Assert.DoesNotContain(NotificationChannel.WhatsAppGroup, regra.Canais);
        Assert.Equal([UserRole.Receptionist, UserRole.Sales], regra.Papeis);
        Assert.False(regra.IsSystemDefault);
        Assert.Equal("5585988887777", r.Config!.NotifyPhone);
    }

    [Fact]
    public async Task Numero_de_aviso_invalido_e_recusado_e_nada_e_salvo()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();

        var r = await banco.LinkPublico(db).SalvarAsync(banco.TenantId,
            new EdicaoDoLinkPublico(AvisarNumero: "123", JanelaMaximaDias: 15), default);

        Assert.False(r.Ok);
        Assert.Contains("avisarNumero", r.Campos.Keys);

        var config = await banco.LinkPublico(db).ObterAsync(banco.TenantId, rastrear: false, default);
        Assert.Equal(30, config.MaxLeadDays);
    }

    [Fact]
    public async Task O_link_tem_o_token_assinado_e_gerar_outro_mata_o_anterior()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var servico = banco.LinkPublico(db);

        var config = await servico.ObterAsync(banco.TenantId, rastrear: false, default);
        var link = servico.Link(config);
        var token = link.Split("/p/agendar/")[^1];

        Assert.StartsWith("https://app.mare.local/p/agendar/", link);
        Assert.NotNull(await servico.PorTokenAsync(token, default));

        await servico.RotacionarAsync(banco.TenantId, default);
        await db.SaveChangesAsync();

        Assert.Null(await servico.PorTokenAsync(token, default));
        Assert.NotNull(await servico.PorTokenAsync(
            servico.Link(await servico.ObterAsync(banco.TenantId, rastrear: false, default)).Split("/p/agendar/")[^1],
            default));
    }

    [Fact]
    public async Task Token_de_outro_escopo_nao_abre_o_link()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var servico = banco.LinkPublico(db);
        var config = await servico.ObterAsync(banco.TenantId, rastrear: false, default);

        // Mesmo id e mesma versão, escopo diferente: a assinatura não casa (FUN-11).
        var token = banco.Tokens.Create("survey", config.Id, config.PublicTokenVersion);

        Assert.Null(await servico.PorTokenAsync(token, default));
        Assert.Null(await servico.PorTokenAsync("lixo", default));
        Assert.Null(await servico.PorTokenAsync(null, default));
    }

    // ───────────────────────── Disponibilidade pública ─────────────────────────

    [Fact]
    public async Task Os_dias_respeitam_horario_de_funcionamento_e_a_janela()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, _) = await banco.LigarLinkAsync(db);
        config.MaxLeadDays = 7;
        await db.SaveChangesAsync();

        var dias = await banco.Booking(db).DiasAsync(config, 60, default);

        Assert.Equal(8, dias.Count); // hoje + 7
        var domingo = dias.FirstOrDefault(d => d.Data.DayOfWeek == DayOfWeek.Sunday);
        Assert.NotNull(domingo);
        Assert.True(domingo.Fechado);
        Assert.Empty(domingo.Horarios);

        // Terça: 08:00–18:00 com almoço 12:00–13:00 e encaixe de 60 min → 9 faixas.
        // "Hoje" é o PRIMEIRO dia da janela, e não `DateTime.UtcNow`: a janela nasce da data
        // LOCAL da oficina. Entre 21h e meia-noite em São Paulo o UTC já virou e os dois
        // discordam — e numa segunda à noite isso tirava a única terça da lista e quebrava o
        // teste sem nada ter mudado no código.
        var hoje = dias[0].Data;
        var terca = dias.First(d => d.Data.DayOfWeek == DayOfWeek.Tuesday && d.Data > hoje);
        Assert.Equal(9, terca.Horarios.Count);
        Assert.Contains(new TimeOnly(8, 0), terca.Horarios);
        Assert.DoesNotContain(new TimeOnly(12, 0), terca.Horarios);
        Assert.Contains(new TimeOnly(17, 0), terca.Horarios);
    }

    [Fact]
    public async Task A_faixa_cheia_desaparece_da_lista_e_a_de_capacidade_dois_fica()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, _) = await banco.LigarLinkAsync(db);
        var dia = AgendaBanco.ProximaTerca();

        db.Appointments.Add(new Appointment
        {
            TenantId = banco.TenantId,
            ContactName = "Quem chegou antes",
            ContactPhone = "5585999991111",
            Date = dia,
            StartTime = new TimeOnly(9, 0),
            EndTime = new TimeOnly(10, 0),
            EstimatedMinutes = 60,
            Status = AppointmentStatus.Scheduled,
            Reason = "Interno",
            Source = AppointmentSource.Phone,
        });
        await db.SaveChangesAsync();

        var comUm = (await banco.Booking(db).DiasAsync(config, 60, default)).First(d => d.Data == dia);
        Assert.DoesNotContain(new TimeOnly(9, 0), comUm.Horarios);

        config.SlotCapacity = 2;
        await db.SaveChangesAsync();

        var comDois = (await banco.Booking(db).DiasAsync(config, 60, default)).First(d => d.Data == dia);
        Assert.Contains(new TimeOnly(9, 0), comDois.Horarios);
    }

    [Fact]
    public async Task Bloqueio_da_oficina_toda_fecha_a_faixa_e_bloqueio_de_baia_nao()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, _) = await banco.LigarLinkAsync(db);
        var dia = AgendaBanco.ProximaTerca();
        var fuso = await banco.Disponibilidade(db).FusoAsync(banco.TenantId, default);

        DateTime Utc(int hora) => TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(dia.ToDateTime(new TimeOnly(hora, 0)), DateTimeKind.Unspecified), fuso);

        db.ScheduleBlocks.Add(new ScheduleBlock
        {
            TenantId = banco.TenantId,
            StartAt = Utc(14),
            EndAt = Utc(16),
            Reason = "Feriado da oficina",
        });
        db.ScheduleBlocks.Add(new ScheduleBlock
        {
            TenantId = banco.TenantId,
            BayId = banco.PrimeiraBaia(db),
            StartAt = Utc(9),
            EndAt = Utc(10),
            Reason = "Rampa em manutenção",
        });
        await db.SaveChangesAsync();

        var terca = (await banco.Booking(db).DiasAsync(config, 60, default)).First(d => d.Data == dia);

        Assert.DoesNotContain(new TimeOnly(14, 0), terca.Horarios);
        Assert.DoesNotContain(new TimeOnly(15, 0), terca.Horarios);
        Assert.Contains(new TimeOnly(9, 0), terca.Horarios);
    }

    [Fact]
    public async Task A_antecedencia_minima_tira_os_horarios_de_hoje()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, _) = await banco.LigarLinkAsync(db, antecedenciaHoras: 48);
        await db.SaveChangesAsync();

        var hoje = DateOnly.FromDateTime(await banco.Booking(db).AgoraLocalAsync(banco.TenantId, default));
        var dias = await banco.Booking(db).DiasAsync(config, 60, default);

        // 48 h de antecedência: hoje e amanhã não têm horário nenhum, custe o que custar.
        Assert.Empty(dias.First(d => d.Data == hoje).Horarios);
        Assert.Empty(dias.First(d => d.Data == hoje.AddDays(1)).Horarios);
        Assert.Contains(dias, d => d.Horarios.Count > 0);
    }

    [Fact]
    public async Task A_duracao_sai_da_soma_dos_servicos_arredondada_para_o_encaixe()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db, minutosDoServico: 45, capacidadeMinutos: 60);
        var outro = banco.CriarServico(db, "Alinhamento", 30);
        config.AllowedServiceIds = [servicoId, outro];
        await db.SaveChangesAsync();

        var booking = banco.Booking(db);

        Assert.Equal(60, await booking.MinutosAsync(config, null, default));
        Assert.Equal(60, await booking.MinutosAsync(config, [servicoId], default));
        Assert.Equal(120, await booking.MinutosAsync(config, [servicoId, outro], default));
        // Serviço que não está na lista permitida não estica o encaixe.
        Assert.Equal(60, await booking.MinutosAsync(config, [banco.CriarServico(db, "Retífica", 480)], default));
    }

    // ───────────────────────── Chegada do pedido ─────────────────────────

    [Fact]
    public async Task O_pedido_nasce_como_agendamento_do_portal_a_confirmar()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db);
        var uow = new UnitOfWorkFake(db);
        var log = new LogFake();

        var r = await banco.Booking(db, log).SolicitarAsync(config, Pedido(servicoId), default);
        Assert.True(r.Ok, r.Erro);
        await uow.CommitAsync(default);

        var a = await db.Appointments.FirstAsync(x => x.Source == AppointmentSource.Portal);
        Assert.Equal(AppointmentStatus.Scheduled, a.Status);
        Assert.True(a.PedidoPublicoPendente);
        Assert.Null(a.ConfirmedAt);
        Assert.Equal("Sidney do Link", a.ContactName);
        Assert.Equal("5585977776666", a.ContactPhone);
        Assert.Equal(VehicleCategory.Car, a.ContactVehicleCategory);
        Assert.Equal("Honda Civic 2008", a.ContactVehicleDescription);
        Assert.Equal("ABC1D23", a.ContactVehiclePlate);
        Assert.Equal("Troca de óleo", a.Reason);
        Assert.Equal([servicoId], a.ServiceCatalogItemIds);
        Assert.NotNull(a.PublicBookingSlotKey);
        Assert.Equal(6, r.Protocolo!.Length);
        Assert.Contains(("Appointment", a.Id, "agenda.agendamento.pedido_publico"), log.Acoes);

        // Avisa a OFICINA; não promete nada ao cliente ainda.
        Assert.Single(uow.Eventos);
        Assert.Equal(AgendaEventKeys.AppointmentPublicRequested, uow.Eventos[0].EventKey);
        Assert.Equal("aguardando confirmação", uow.Eventos[0].Variables["agendamento.confirmacao"]);
        Assert.Equal("Sidney do Link", uow.Eventos[0].Variables["agendamento.contato"]);
    }

    [Fact]
    public async Task Com_confirmacao_automatica_o_pedido_ja_nasce_confirmado_e_o_cliente_e_avisado()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db, automatica: true);
        var uow = new UnitOfWorkFake(db);

        var r = await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId), default);
        Assert.True(r.Ok, r.Erro);
        await uow.CommitAsync(default);

        Assert.Equal(AppointmentStatus.Confirmed, r.Agendamento!.Status);
        Assert.NotNull(r.Agendamento.ConfirmedAt);
        Assert.Equal(
            [AgendaEventKeys.AppointmentPublicRequested, AgendaEventKeys.AppointmentCreated],
            uow.Eventos.Select(e => e.EventKey));
    }

    [Fact]
    public async Task Confirmar_um_pedido_do_link_avisa_o_cliente_so_agora()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db);
        var uow = new UnitOfWorkFake(db);

        var pedido = await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId), default);
        await uow.CommitAsync(default);
        uow.Eventos.Clear();

        var confirmado = await banco.Servico(db).ConfirmarAsync(banco.TenantId, pedido.Agendamento!.Id, banco.UsuarioId, default);
        Assert.True(confirmado.Ok, confirmado.Erro);
        await uow.CommitAsync(default);

        // `appointment.created` é o "Agendado ✅" do cliente: não saiu na chegada, sai aqui.
        Assert.Equal(
            [AgendaEventKeys.AppointmentCreated, AgendaEventKeys.AppointmentConfirmed],
            uow.Eventos.Select(e => e.EventKey));
    }

    [Fact]
    public async Task O_pedido_nao_cadastra_cliente_mas_casa_pelo_telefone_normalizado()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db);
        var uow = new UnitOfWorkFake(db);

        var r = await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId), default);
        await uow.CommitAsync(default);

        // Ninguém novo no cadastro: o cliente nasce na entrada, não no clique de um curioso.
        Assert.Equal(0, await db.Customers.CountAsync());
        Assert.Null(r.Agendamento!.CustomerId);

        // Agora o telefone é de um cliente que já existe (digitado com máscara).
        var cliente = new Customer
        {
            TenantId = banco.TenantId,
            Name = "Rita Albuquerque",
            Phone = "5585912345678",
            PhoneIsWhatsApp = true,
        };
        db.Customers.Add(cliente);
        await db.SaveChangesAsync();

        var segundo = await banco.Booking(db).SolicitarAsync(
            config, Pedido(servicoId, telefone: "(85) 91234-5678", hora: 10), default);
        Assert.True(segundo.Ok, segundo.Erro);
        await uow.CommitAsync(default);

        Assert.Equal(cliente.Id, segundo.Agendamento!.CustomerId);
        Assert.Equal(1, await db.Customers.CountAsync());
        // O nome digitado continua no card: pode ser outra pessoa usando o mesmo número.
        Assert.Equal("Sidney do Link", segundo.Agendamento.ContactName);
    }

    [Fact]
    public async Task Servico_fora_da_lista_e_tipo_de_veiculo_recusado_nao_passam()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db);
        var outro = banco.CriarServico(db, "Funilaria", 240);
        config.DefinirCategorias([VehicleCategory.Car]);
        await db.SaveChangesAsync();
        var booking = banco.Booking(db);

        var comServicoDeFora = await booking.SolicitarAsync(config, Pedido(outro), default);
        Assert.False(comServicoDeFora.Ok);
        Assert.Contains("servicoIds", comServicoDeFora.Campos.Keys);

        var comMoto = await booking.SolicitarAsync(config, Pedido(servicoId, categoria: nameof(VehicleCategory.Motorcycle)), default);
        Assert.False(comMoto.Ok);
        Assert.Contains("categoriaDeVeiculo", comMoto.Campos.Keys);
    }

    [Fact]
    public async Task Horario_fora_da_grade_ou_no_almoco_e_recusado()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db);
        var booking = banco.Booking(db);

        // 09:17 não existe na grade de encaixes de 60 min (a página só oferece horas cheias).
        var fora = await booking.SolicitarAsync(config, Pedido(servicoId) with { Inicio = new TimeOnly(9, 17) }, default);
        Assert.False(fora.Ok);
        Assert.Equal(CodigosDoLinkPublico.HorarioOcupado, fora.Codigo);

        var almoco = await booking.SolicitarAsync(config, Pedido(servicoId, hora: 12), default);
        Assert.False(almoco.Ok);
        Assert.Equal(CodigosDoLinkPublico.HorarioOcupado, almoco.Codigo);

        var domingo = await booking.SolicitarAsync(config, Pedido(servicoId) with { Data = ProximoDomingo() }, default);
        Assert.False(domingo.Ok);
        Assert.Equal(CodigosDoLinkPublico.HorarioOcupado, domingo.Codigo);
    }

    [Fact]
    public async Task O_link_nao_aceita_pedido_com_a_antecedencia_minima_estourada()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db, antecedenciaHoras: 720);
        await db.SaveChangesAsync();

        var r = await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId), default);

        Assert.False(r.Ok);
        Assert.Contains("inicio", r.Campos.Keys);
    }

    [Fact]
    public async Task O_segundo_cliente_no_mesmo_encaixe_ouve_que_o_horario_acabou_de_ser_preenchido()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db, porFaixa: 1);
        var uow = new UnitOfWorkFake(db);

        var primeiro = await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId), default);
        Assert.True(primeiro.Ok, primeiro.Erro);
        await uow.CommitAsync(default);

        var segundo = await banco.Booking(db).SolicitarAsync(
            config, Pedido(servicoId, telefone: "(85) 91111-2222"), default);

        Assert.False(segundo.Ok);
        Assert.Equal(CodigosDoLinkPublico.HorarioOcupado, segundo.Codigo);
        Assert.Equal("Esse horário acabou de ser preenchido. Escolha outro, por favor.", segundo.Erro);
    }

    [Fact]
    public async Task Com_duas_vagas_por_faixa_o_segundo_pega_o_outro_assento()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db, porFaixa: 2);
        var uow = new UnitOfWorkFake(db);

        var primeiro = await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId), default);
        await uow.CommitAsync(default);
        var segundo = await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId, telefone: "(85) 91111-2222"), default);
        Assert.True(segundo.Ok, segundo.Erro);
        await uow.CommitAsync(default);

        Assert.EndsWith("-0", primeiro.Agendamento!.PublicBookingSlotKey);
        Assert.EndsWith("-1", segundo.Agendamento!.PublicBookingSlotKey);

        var terceiro = await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId, telefone: "(85) 93333-4444"), default);
        Assert.False(terceiro.Ok);
        Assert.Equal(CodigosDoLinkPublico.HorarioOcupado, terceiro.Codigo);
    }

    /// <summary>
    /// A garantia de ÚLTIMA instância do conflito: se as duas requisições passarem pela recontagem
    /// no mesmo instante (nada salvo ainda, nenhuma vê a outra), a gravação do segundo assento igual
    /// bate no índice único <c>UX(tenant_id, public_booking_slot_key)</c> e o banco recusa. Sem o
    /// índice, este teste passa calado e a oficina descobre no balcão.
    /// </summary>
    [Fact]
    public async Task Dois_agendamentos_com_o_mesmo_assento_batem_no_indice_unico()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var dia = AgendaBanco.ProximaTerca();
        var chave = Appointment.ChaveDeAssento(dia, new TimeOnly(9, 0), 0);

        db.Appointments.Add(Avulso(banco.TenantId, dia, chave));
        await db.SaveChangesAsync();

        db.Appointments.Add(Avulso(banco.TenantId, dia, chave));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Agendamento_interno_sem_assento_nao_colide_com_outro_sem_assento()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var dia = AgendaBanco.ProximaTerca();

        // A coluna é nula em TODO agendamento interno, e NULL não colide com NULL: a recepção
        // continua podendo sobre-reservar o mesmo horário (`agenda.sobre_reservar`).
        db.Appointments.Add(Avulso(banco.TenantId, dia, null));
        db.Appointments.Add(Avulso(banco.TenantId, dia, null));

        await db.SaveChangesAsync();

        Assert.Equal(2, await db.Appointments.CountAsync());
    }

    [Fact]
    public async Task Cancelar_o_pedido_devolve_o_assento_para_o_link()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db, porFaixa: 1);
        var uow = new UnitOfWorkFake(db);

        var primeiro = await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId), default);
        await uow.CommitAsync(default);

        await banco.Servico(db).CancelarAsync(banco.TenantId, primeiro.Agendamento!.Id, "cliente_desistiu", banco.UsuarioId, default);
        await uow.CommitAsync(default);

        Assert.Null(primeiro.Agendamento.PublicBookingSlotKey);

        var dia = (await banco.Booking(db).DiasAsync(config, 60, default)).First(d => d.Data == primeiro.Agendamento.Date);
        Assert.Contains(primeiro.Agendamento.StartTime, dia.Horarios);

        var segundo = await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId, telefone: "(85) 91111-2222"), default);
        Assert.True(segundo.Ok, segundo.Erro);
    }

    [Fact]
    public async Task O_teto_por_telefone_segura_quem_marca_demais()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db, porFaixa: 3);
        config.MaxOpenRequestsPerPhone = 1;
        await db.SaveChangesAsync();
        var uow = new UnitOfWorkFake(db);

        var primeiro = await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId), default);
        Assert.True(primeiro.Ok, primeiro.Erro);
        await uow.CommitAsync(default);

        var segundo = await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId, hora: 10), default);

        Assert.False(segundo.Ok);
        Assert.Equal(CodigosDoLinkPublico.MuitosPedidos, segundo.Codigo);
        Assert.Equal(429, segundo.Status);
    }

    [Fact]
    public async Task O_teto_por_ip_segura_o_mesmo_aparelho()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db, porFaixa: 3);
        config.MaxRequestsPerIpPerDay = 1;
        await db.SaveChangesAsync();
        var uow = new UnitOfWorkFake(db);

        await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId), default);
        await uow.CommitAsync(default);

        var segundo = await banco.Booking(db).SolicitarAsync(
            config, Pedido(servicoId, telefone: "(85) 91111-2222", hora: 10), default);

        Assert.False(segundo.Ok);
        Assert.Equal(CodigosDoLinkPublico.MuitosPedidos, segundo.Codigo);
    }

    [Fact]
    public async Task O_numero_escolhido_recebe_uma_mensagem_na_fila()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db);
        config.NotifyPhone = "5585988887777";
        await db.SaveChangesAsync();
        var uow = new UnitOfWorkFake(db);

        await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId), default);
        await uow.CommitAsync(default);

        var mensagem = await db.OutboxMessages.FirstAsync();
        Assert.Equal("5585988887777", mensagem.Destination);
        Assert.Equal(AgendaEventKeys.AppointmentPublicRequested, mensagem.EventKey);
        Assert.Equal(OutboxStatus.Pending, mensagem.Status);
        Assert.Contains("Pedido de agendamento pelo link", mensagem.Body);
        Assert.Contains("Sidney do Link", mensagem.Body);
    }

    [Fact]
    public async Task Link_desligado_nao_aceita_pedido()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db);
        config.Enabled = false;
        await db.SaveChangesAsync();

        var r = await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId), default);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDoLinkPublico.AgendamentoDesligado, r.Codigo);
    }

    [Fact]
    public async Task Placa_obrigatoria_e_cobrada_e_placa_invalida_e_recusada()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db);
        config.RequirePlate = true;
        await db.SaveChangesAsync();
        var booking = banco.Booking(db);

        var sem = await booking.SolicitarAsync(config, Pedido(servicoId) with { Placa = null }, default);
        Assert.False(sem.Ok);
        Assert.Contains("placa", sem.Campos.Keys);

        var ruim = await booking.SolicitarAsync(config, Pedido(servicoId) with { Placa = "XX" }, default);
        Assert.False(ruim.Ok);
        Assert.Contains("placa", ruim.Campos.Keys);
    }

    [Fact]
    public async Task Nome_curto_e_telefone_invalido_sao_recusados_juntos()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db);

        var r = await banco.Booking(db).SolicitarAsync(
            config, Pedido(servicoId) with { Nome = "A", Telefone = "99" }, default);

        Assert.False(r.Ok);
        Assert.Contains("nome", r.Campos.Keys);
        Assert.Contains("telefone", r.Campos.Keys);
    }

    [Fact]
    public async Task O_pedido_de_outra_oficina_nao_entra_na_minha_agenda()
    {
        using var banco = new AgendaBanco();
        await using var db = banco.Novo();
        var (config, servicoId) = await banco.LigarLinkAsync(db);
        var uow = new UnitOfWorkFake(db);

        await banco.Booking(db).SolicitarAsync(config, Pedido(servicoId), default);
        await uow.CommitAsync(default);

        await using var outro = banco.Novo(banco.OutroTenantId);
        Assert.Equal(0, await outro.Appointments.CountAsync());
    }

    // ───────────────────────── Apoio ─────────────────────────

    private static PedidoDoLinkPublico Pedido(
        Guid servicoId, string telefone = "(85) 97777-6666", int hora = 9,
        string categoria = nameof(VehicleCategory.Car)) =>
        new(
            [servicoId],
            categoria,
            "Sidney do Link",
            telefone,
            AgendaBanco.ProximaTerca(),
            new TimeOnly(hora, 0),
            Placa: "ABC-1D23",
            VeiculoDescricao: "Honda Civic 2008",
            Observacao: "Barulho na frente",
            Ip: "203.0.113.7");

    private static Appointment Avulso(Guid tenantId, DateOnly dia, string? assento) => new()
    {
        TenantId = tenantId,
        ContactName = "Contato",
        ContactPhone = "5585999990000",
        Date = dia,
        StartTime = new TimeOnly(9, 0),
        EndTime = new TimeOnly(10, 0),
        EstimatedMinutes = 60,
        Status = AppointmentStatus.Scheduled,
        Reason = "Teste",
        Source = AppointmentSource.Portal,
        PublicRequestedAt = DateTime.UtcNow,
        PublicBookingSlotKey = assento,
    };

    private static DateOnly ProximoDomingo()
    {
        var d = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
        while (d.DayOfWeek != DayOfWeek.Sunday) d = d.AddDays(1);
        return d;
    }

    // ───────────── Sem tenant nos claims (como a rota anônima de verdade) ─────────────
    //
    // Estes dois testes existem porque a FALHA REAL passou por todos os outros: a rota pública é
    // anônima, então `ICurrentTenant.TenantId` é NULO e o filtro global do AppDbContext zera toda
    // consulta que não usa `IgnoreQueryFilters`. No teste tudo passava porque o banco de teste era
    // montado COM tenant (`banco.Novo()`), mais amigável que a produção. No ar, o resultado foi:
    // oficina "fechada" todos os dias (horário de funcionamento filtrado) e bloqueios vazios — ou
    // seja, cliente marcando em feriado. Daqui para frente, página pública se testa sem tenant.

    [Fact]
    public async Task Sem_tenant_nos_claims_a_pagina_publica_ainda_ve_o_horario_da_oficina()
    {
        using var banco = new AgendaBanco();
        PublicBookingSettings config;
        await using (var comTenant = banco.Novo())
        {
            (config, _) = await banco.LigarLinkAsync(comTenant);
            config.MaxLeadDays = 7;
            await comTenant.SaveChangesAsync();
        }

        // É ASSIM que a rota /api/public/agendar/{token} chega ao serviço: sem claim de tenant.
        await using var db = banco.NovoSemTenant();
        var dias = await banco.Booking(db).DiasAsync(config, 60, default);

        Assert.Equal(8, dias.Count);
        Assert.Contains(dias, d => !d.Fechado && d.Horarios.Count > 0);

        // "Hoje" é o PRIMEIRO dia da janela, e não `DateTime.UtcNow`: a janela nasce da data
        // LOCAL da oficina. Entre 21h e meia-noite em São Paulo o UTC já virou e os dois
        // discordam — e numa segunda à noite isso tirava a única terça da lista e quebrava o
        // teste sem nada ter mudado no código.
        var hoje = dias[0].Data;
        var terca = dias.First(d => d.Data.DayOfWeek == DayOfWeek.Tuesday && d.Data > hoje);
        Assert.Equal(9, terca.Horarios.Count);

        var domingo = dias.First(d => d.Data.DayOfWeek == DayOfWeek.Sunday);
        Assert.True(domingo.Fechado);
        Assert.Empty(domingo.Horarios);
    }

    [Fact]
    public async Task Sem_tenant_nos_claims_o_bloqueio_da_oficina_continua_valendo()
    {
        using var banco = new AgendaBanco();
        PublicBookingSettings config;
        var dia = AgendaBanco.ProximaTerca();

        await using (var comTenant = banco.Novo())
        {
            (config, _) = await banco.LigarLinkAsync(comTenant);
            var fuso = await banco.Disponibilidade(comTenant).FusoAsync(banco.TenantId, default);

            DateTime Utc(int hora) => TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(dia.ToDateTime(new TimeOnly(hora, 0)), DateTimeKind.Unspecified), fuso);

            // Oficina fechada o dia inteiro: feriado, férias, confraternização.
            comTenant.ScheduleBlocks.Add(new ScheduleBlock
            {
                TenantId = banco.TenantId,
                StartAt = Utc(8),
                EndAt = Utc(18),
                Reason = "Feriado da oficina",
            });
            await comTenant.SaveChangesAsync();
        }

        await using var db = banco.NovoSemTenant();
        var dias = await banco.Booking(db).DiasAsync(config, 60, default);

        Assert.Empty(dias.First(d => d.Data == dia).Horarios);
    }
}
