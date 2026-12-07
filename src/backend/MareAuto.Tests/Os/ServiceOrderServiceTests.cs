using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Os;

/// <summary>
/// Criação da OS e aplicação de transições com os EFEITOS de DOMINIO §3: numeração, histórico,
/// <c>ActivityLog</c>, eventos publicados e os campos de data que cada transição preenche.
/// </summary>
public class ServiceOrderServiceTests : IDisposable
{
    private readonly OsBanco _banco = new();

    public void Dispose() => _banco.Dispose();

    // ───────────────────────── criação ─────────────────────────

    [Fact]
    public async Task Nova_entrada_cria_os_em_recebido_com_check_in_parcial()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);

        var r = await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default);

        Assert.True(r.Ok);
        var os = r.Os!;
        Assert.Equal(ServiceOrderStatus.CheckedIn, os.Status);
        Assert.Equal(1, os.Number);
        Assert.True(os.CheckInIncomplete);
        Assert.NotNull(os.CheckedInAt);
        Assert.Equal(146_950, os.MileageIn);

        var inspecao = await db.CheckInInspections.FirstAsync(i => i.ServiceOrderId == os.Id);
        Assert.Null(inspecao.CompletedAt);
        Assert.Equal(146_950, inspecao.Mileage);

        var historico = await db.ServiceOrderStatusHistory.Where(h => h.ServiceOrderId == os.Id).ToListAsync();
        var criacao = Assert.Single(historico);
        Assert.Null(criacao.FromStatus);
        Assert.Equal(ServiceOrderStatus.CheckedIn, criacao.ToStatus);

        Assert.Contains(OsEventKeys.CheckedIn, s.Despachante.Chaves);
        Assert.Contains("os.criada", await db.ActivityLogs.Select(a => a.Action).ToListAsync());
    }

    [Fact]
    public async Task Nova_entrada_com_mecanico_tambem_publica_assigned()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);

        var r = await s.Os.CriarPelaNovaEntradaAsync(Entrada() with { MecanicoId = _banco.MecanicoId }, default);

        Assert.True(r.Ok);
        Assert.Contains(OsEventKeys.CheckedIn, s.Despachante.Chaves);
        Assert.Contains(OsEventKeys.Assigned, s.Despachante.Chaves);
    }

    [Fact]
    public async Task Numeracao_é_sequencial_por_oficina()
    {
        for (var i = 1; i <= 3; i++)
        {
            using var db = _banco.Novo();
            var s = _banco.Montar(db);
            var r = await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default);
            Assert.True(r.Ok);
            Assert.Equal(i, r.Os!.Number);

            // Libera o veículo para a próxima entrada do teste.
            var os = await db.ServiceOrders.FirstAsync(o => o.Id == r.Os.Id);
            os.Status = ServiceOrderStatus.Delivered;
            os.DeliveredAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Veiculo_com_os_aberta_devolve_conflito_e_aceita_criar_mesmo_assim()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);

        var primeira = await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default);
        Assert.True(primeira.Ok);

        var segunda = await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default);
        Assert.False(segunda.Ok);
        Assert.Equal(CodigosDeErro.OsAbertaParaVeiculo, segunda.Erro!.Code);
        Assert.Equal(primeira.Os!.Number, segunda.Erro.OsNumero);

        var forcada = await s.Os.CriarPelaNovaEntradaAsync(Entrada() with { CriarMesmoAssim = true }, default);
        Assert.True(forcada.Ok);
    }

    [Fact]
    public async Task Contato_do_radar_nasce_com_fila_e_publica_contact_opened()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);

        var r = await s.Os.CriarEmContatoAsync(new NovaOsEmContato(
            TenantId: _banco.TenantId,
            CustomerId: _banco.ClienteId,
            VehicleId: _banco.VeiculoId,
            Queixa: "Revisão de 40 mil vencida",
            Origem: ServiceOrderOrigin.Radar,
            RadarSuggestionId: Guid.CreateVersion7(),
            AtorId: _banco.RecepcaoId,
            AtorNome: "Recepção Teste",
            AtorPapel: UserRole.Receptionist), default);

        Assert.True(r.Ok);
        Assert.Equal(ServiceOrderStatus.Contact, r.Os!.Status);
        Assert.Equal(ServiceOrderOrigin.Radar, r.Os.Origin);
        Assert.Equal(UserRole.Receptionist, r.Os.QueueRole);
        Assert.NotNull(r.Os.RadarSuggestionId);

        // A equipe é avisada; o cliente NÃO (o `radar.matched` é do módulo radar).
        Assert.Contains(OsEventKeys.ContactOpened, s.Despachante.Chaves);
        Assert.DoesNotContain("radar.matched", s.Despachante.Chaves);
    }

    [Fact]
    public async Task Mecanico_nao_abre_atendimento_em_contato()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);

        var r = await s.Os.CriarEmContatoAsync(new NovaOsEmContato(
            _banco.TenantId, _banco.ClienteId, _banco.VeiculoId, "teste",
            AtorPapel: UserRole.Mechanic), default);

        Assert.False(r.Ok);
        Assert.True(r.Erro!.SemPermissao);
    }

    // ───────────────────────── agenda: T02 e T04 ─────────────────────────

    [Fact]
    public async Task Agenda_cria_os_agendada_quando_não_há_os()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var agendamentoId = Guid.CreateVersion7();

        var r = await s.Os.GarantirOsAgendadaAsync(new OsDeAgendamento(
            TenantId: _banco.TenantId,
            AppointmentId: agendamentoId,
            CustomerId: _banco.ClienteId,
            VehicleId: _banco.VeiculoId,
            Queixa: "Revisão dos 50 mil",
            AtorPapel: UserRole.Receptionist), default);

        Assert.True(r.Ok);
        Assert.True(r.Criada);
        Assert.Equal("T02", r.Transicao);
        Assert.Equal(ServiceOrderStatus.Scheduled, r.Os!.Status);
        Assert.Equal(agendamentoId, r.Os.AppointmentId);

        // `appointment.created` é do módulo agenda: a OS não publica.
        Assert.DoesNotContain("appointment.created", s.Despachante.Chaves);
    }

    [Fact]
    public async Task Agenda_com_osId_aplica_T04_sem_criar_segunda_os()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);

        var contato = await s.Os.CriarEmContatoAsync(new NovaOsEmContato(
            _banco.TenantId, _banco.ClienteId, _banco.VeiculoId, "Radar: correia vencida",
            Origem: ServiceOrderOrigin.Radar, AtorPapel: UserRole.Receptionist), default);
        Assert.True(contato.Ok);

        var agendamentoId = Guid.CreateVersion7();
        var r = await s.Os.GarantirOsAgendadaAsync(new OsDeAgendamento(
            TenantId: _banco.TenantId,
            AppointmentId: agendamentoId,
            CustomerId: _banco.ClienteId,
            VehicleId: _banco.VeiculoId,
            OsId: contato.Os!.Id,
            AtorPapel: UserRole.Receptionist), default);

        Assert.True(r.Ok);
        Assert.False(r.Criada);
        Assert.Equal("T04", r.Transicao);
        Assert.Equal(contato.Os.Id, r.Os!.Id);
        Assert.Equal(ServiceOrderStatus.Scheduled, r.Os.Status);
        Assert.Equal(agendamentoId, r.Os.AppointmentId);
        // A origem Radar é preservada (DOMINIO §3, T04).
        Assert.Equal(ServiceOrderOrigin.Radar, r.Os.Origin);

        var quantas = await db.ServiceOrders.CountAsync(o => o.VehicleId == _banco.VeiculoId);
        Assert.Equal(1, quantas);
    }

    [Fact]
    public async Task Chegou_no_agendamento_aplica_T07_na_mesma_os()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);

        var agendada = await s.Os.GarantirOsAgendadaAsync(new OsDeAgendamento(
            _banco.TenantId, Guid.CreateVersion7(), _banco.ClienteId, _banco.VeiculoId,
            Queixa: "Revisão", AtorPapel: UserRole.Receptionist), default);
        Assert.True(agendada.Ok);

        var r = await s.Os.CriarPelaNovaEntradaAsync(Entrada() with
        {
            OsAgendadaId = agendada.Os!.Id,
            AgendamentoId = agendada.Os.AppointmentId,
        }, default);

        Assert.True(r.Ok);
        Assert.Equal(agendada.Os.Id, r.Os!.Id);
        Assert.Equal(ServiceOrderStatus.CheckedIn, r.Os.Status);
        Assert.Equal(1, await db.ServiceOrders.CountAsync());
    }

    // ───────────────────────── transições e efeitos ─────────────────────────

    [Fact]
    public async Task Cancelamento_grava_motivo_data_e_evento()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = (await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default)).Os!;

        var r = await s.Os.AplicarTransicaoAsync(new PedidoDeTransicao(
            _banco.TenantId, os.Id, ServiceOrderStatus.Cancelled,
            new DadosDaTransicao(UserRole.Receptionist, _banco.RecepcaoId, "Recepção Teste",
                Motivo: "cliente_desistiu", Justificativa: "Vai fazer na concessionária")), default);

        Assert.True(r.Ok);
        Assert.Equal("T12", r.Transicao!.Codigo);
        Assert.Equal(ServiceOrderStatus.Cancelled, r.Os!.Status);
        Assert.NotNull(r.Os.CancelledAt);
        Assert.Equal("Vai fazer na concessionária", r.Os.CancelReason);
        Assert.Contains(OsEventKeys.Cancelled, r.Eventos);

        var cancelado = s.Despachante.Eventos.OfType<ServiceOrderCancelledEvent>().Single();
        // Já tinha check-in: o cliente é avisado.
        Assert.Equal(os.CustomerId, cancelado.CustomerId);
    }

    [Fact]
    public async Task Cancelamento_em_contato_não_avisa_o_cliente()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = (await s.Os.CriarEmContatoAsync(new NovaOsEmContato(
            _banco.TenantId, _banco.ClienteId, _banco.VeiculoId, "Radar",
            AtorPapel: UserRole.Receptionist), default)).Os!;

        var r = await s.Os.AplicarTransicaoAsync(new PedidoDeTransicao(
            _banco.TenantId, os.Id, ServiceOrderStatus.Cancelled,
            new DadosDaTransicao(UserRole.Receptionist, Motivo: "sem_retorno")), default);

        Assert.True(r.Ok);
        var cancelado = s.Despachante.Eventos.OfType<ServiceOrderCancelledEvent>().Single();
        Assert.Null(cancelado.CustomerId);
    }

    [Fact]
    public async Task Transicao_invalida_não_muda_a_os()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = (await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default)).Os!;

        var r = await s.Os.AplicarTransicaoAsync(new PedidoDeTransicao(
            _banco.TenantId, os.Id, ServiceOrderStatus.Delivered,
            new DadosDaTransicao(UserRole.Owner)), default);

        Assert.False(r.Ok);
        var recarregada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.CheckedIn, recarregada.Status);
    }

    [Fact]
    public async Task Pronto_preenche_ReadyAt_e_publica_ready()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await OsEmAsync(db, s, ServiceOrderStatus.InProgress);

        var r = await s.Os.AplicarTransicaoAsync(new PedidoDeTransicao(
            _banco.TenantId, os.Id, ServiceOrderStatus.Ready,
            new DadosDaTransicao(UserRole.Mechanic, _banco.MecanicoId, "Mecânico Teste")), default);

        Assert.True(r.Ok);
        Assert.NotNull(r.Os!.ReadyAt);
        Assert.Contains(OsEventKeys.Ready, r.Eventos);
    }

    [Fact]
    public async Task Aguardando_pecas_e_retomada_publicam_os_eventos_certos()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await OsEmAsync(db, s, ServiceOrderStatus.InProgress);

        // T20 exige PEDIDO DE PEÇA EM ABERTO (DOMINIO §3: "Registre o pedido de peça antes de parar
        // a OS") e T25 exige que ele esteja resolvido. Antes este teste passava sem pedido nenhum,
        // porque a tabela `part_requests` não existia e a OsBridge degradava em silêncio, deixando
        // os dois fatos no padrão permissivo. Com o módulo `execucao` na árvore a regra vale, e a
        // pré-condição é certa: parar uma OS por peça sem registrar a peça deixa o pátio sem saber
        // o que está esperando. Em produção quem cria o pedido é o IPartRequestService; aqui a
        // entidade basta, porque o que está sob teste são os eventos da transição.
        var pedidoDePeca = new PartRequest
        {
            TenantId = _banco.TenantId,
            ServiceOrderId = os.Id,
            Description = "pastilha dianteira",
            Quantity = 1m,
            Urgency = PartRequestUrgency.Blocking,
            Status = PartRequestStatus.Requested,
            RequestedById = _banco.MecanicoId,
        };
        db.PartRequests.Add(pedidoDePeca);
        await db.SaveChangesAsync();

        var parou = await s.Os.AplicarTransicaoAsync(new PedidoDeTransicao(
            _banco.TenantId, os.Id, ServiceOrderStatus.WaitingParts,
            new DadosDaTransicao(UserRole.Mechanic, PecaNome: "pastilha dianteira")), default);
        Assert.True(parou.Ok, $"T20 falhou: {parou.Erro?.Mensagem}");
        Assert.Contains(OsEventKeys.WaitingParts, parou.Eventos);

        // A peça chegou: sem isso T25 responde "Marque a peça como entregue para retomar".
        pedidoDePeca.Status = PartRequestStatus.Delivered;
        pedidoDePeca.HandledAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var retomou = await s.Os.AplicarTransicaoAsync(new PedidoDeTransicao(
            _banco.TenantId, os.Id, ServiceOrderStatus.InProgress,
            new DadosDaTransicao(UserRole.Stock)), default);
        Assert.True(retomou.Ok, $"T25 falhou: {retomou.Erro?.Mensagem}");
        Assert.Contains(OsEventKeys.PartsReceived, retomou.Eventos);
    }

    [Fact]
    public async Task Reabertura_restaura_o_fluxo_e_marca_ActivityLog_em_destaque()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await OsEmAsync(db, s, ServiceOrderStatus.Delivered, entregueEm: DateTime.UtcNow.AddDays(-2));

        var r = await s.Os.AplicarTransicaoAsync(new PedidoDeTransicao(
            _banco.TenantId, os.Id, ServiceOrderStatus.InProgress,
            new DadosDaTransicao(UserRole.Manager, _banco.GerenteId, "Gerente Teste",
                Justificativa: "Cliente voltou com o mesmo ruído")), default);

        Assert.True(r.Ok);
        Assert.Equal(ServiceOrderStatus.InProgress, r.Os!.Status);
        // A data de entrega fica no histórico, não é apagada do agregado.
        Assert.NotNull(r.Os.DeliveredAt);
        Assert.Contains(OsEventKeys.Reopened, r.Eventos);

        var log = await db.ActivityLogs.Where(a => a.Action == "os.transicao").OrderBy(a => a.At).LastAsync();
        Assert.True(log.Highlight);
    }

    [Fact]
    public async Task Desfazer_cancelamento_volta_ao_status_anterior()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = (await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default)).Os!;

        await s.Os.AplicarTransicaoAsync(new PedidoDeTransicao(
            _banco.TenantId, os.Id, ServiceOrderStatus.Cancelled,
            new DadosDaTransicao(UserRole.Receptionist, Motivo: "outro")), default);

        var r = await s.Os.AplicarTransicaoAsync(new PedidoDeTransicao(
            _banco.TenantId, os.Id, ServiceOrderStatus.CheckedIn,
            new DadosDaTransicao(UserRole.Owner, Justificativa: "Cancelei por engano")), default);

        Assert.True(r.Ok);
        Assert.Equal("T29", r.Transicao!.Codigo);
        Assert.Equal(ServiceOrderStatus.CheckedIn, r.Os!.Status);
        Assert.Null(r.Os.CancelledAt);
        Assert.Null(r.Os.CancelReason);
    }

    // ───────────────────────── atribuição e prazo ─────────────────────────

    [Fact]
    public async Task Atribuir_mecanico_publica_assigned_uma_vez()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = (await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default)).Os!;

        var r = await s.Os.AtribuirAsync(_banco.TenantId, os.Id, _banco.MecanicoId, null,
            _banco.RecepcaoId, "Recepção Teste", null, default);
        Assert.True(r.Ok);
        Assert.Contains(OsEventKeys.Assigned, r.Eventos);

        // Mesmo mecânico de novo: nada é publicado.
        var denovo = await s.Os.AtribuirAsync(_banco.TenantId, os.Id, _banco.MecanicoId, null,
            _banco.RecepcaoId, "Recepção Teste", null, default);
        Assert.True(denovo.Ok);
        Assert.Empty(denovo.Eventos);
    }

    [Fact]
    public async Task Alterar_prazo_exige_motivo_e_publica_eta_changed()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = (await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default)).Os!;

        var semMotivo = await s.Os.AlterarPrazoAsync(_banco.TenantId, os.Id, DateTime.UtcNow.AddDays(1), "  ",
            _banco.RecepcaoId, "Recepção", null, default);
        Assert.False(semMotivo.Ok);

        var comMotivo = await s.Os.AlterarPrazoAsync(_banco.TenantId, os.Id, DateTime.UtcNow.AddDays(1),
            "peça em falta no fornecedor", _banco.RecepcaoId, "Recepção", null, default);
        Assert.True(comMotivo.Ok);
        Assert.Contains(OsEventKeys.EtaChanged, comMotivo.Eventos);
    }

    // ───────────────────────── tenant ─────────────────────────

    [Fact]
    public async Task Os_de_outra_oficina_não_é_encontrada()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = (await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default)).Os!;

        var r = await s.Os.AplicarTransicaoAsync(new PedidoDeTransicao(
            _banco.OutroTenantId, os.Id, ServiceOrderStatus.Cancelled,
            new DadosDaTransicao(UserRole.Owner, Motivo: "outro")), default);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeErro.NaoEncontrado, r.Erro!.Code);
    }

    [Fact]
    public async Task Contexto_de_evento_traz_as_variaveis_dos_templates()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = (await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default)).Os!;

        var contexto = await s.Os.ContextoAsync(_banco.TenantId, os.Id, default);

        Assert.NotNull(contexto);
        var vars = contexto!.Variaveis();
        Assert.Equal("Sidney Mota", vars["cliente.nome"]);
        Assert.Equal("Sidney", vars["cliente.primeiroNome"]);
        Assert.Equal("Civic", vars["veiculo.modelo"]);
        Assert.Equal("ABC-1D23", vars["veiculo.placa"]);
        Assert.Equal(os.Number, vars["os.numero"]);
        Assert.StartsWith("https://app.mareauto.local/p/os/", (string)vars["os.link"]!);
        // Placa parcial, para o grupo da oficina.
        Assert.Equal("ABC-1*23", vars["veiculo.placaParcial"]);
    }

    // ───────────────────────── apoio ─────────────────────────

    private NovaEntrada Entrada() => new(
        TenantId: _banco.TenantId,
        CustomerId: _banco.ClienteId,
        VehicleId: _banco.VeiculoId,
        Queixa: "Barulho na frente ao frear",
        Km: 146_950,
        Combustivel: 4,
        AtorId: _banco.RecepcaoId,
        AtorNome: "Recepção Teste",
        AtorPapel: UserRole.Receptionist);

    /// <summary>
    /// Leva uma OS nova até o status pedido pelo CAMINHO DA MÁQUINA DE ESTADOS (nada de UPDATE na
    /// mão), com os fatos que as pré-condições exigem.
    /// </summary>
    private async Task<ServiceOrder> OsEmAsync(Infrastructure.Data.AppDbContext db, OsBanco.Servicos s,
        ServiceOrderStatus destino, DateTime? entregueEm = null)
    {
        var os = (await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default)).Os!;
        return await Caminho.AvancarAsync(s, os, destino, _banco, entregueEm);
    }

    /// <summary>Caminhos prontos para os testes não repetirem a escada de transições.</summary>
    internal static class Caminho
    {
        public static async Task<ServiceOrder> AvancarAsync(OsBanco.Servicos s, ServiceOrder os,
            ServiceOrderStatus destino, OsBanco banco, DateTime? entregueEm)
        {
            // CheckedIn → QuoteSent → Approved → InProgress → Ready → Delivered, parando no destino.
            if (destino == ServiceOrderStatus.CheckedIn) return os;

            // Daqui para frente as pré-condições exigem orçamento de verdade (ver o comentário em
            // OsBanco.DarOrcamentoAprovadoAsync).
            await banco.DarOrcamentoAprovadoAsync(s.Db, os.Id);

            await Aplicar(s, os, ServiceOrderStatus.QuoteSent, UserRole.Receptionist, banco);
            if (destino == ServiceOrderStatus.QuoteSent) return os;

            await Aplicar(s, os, ServiceOrderStatus.Approved, UserRole.Receptionist, banco);
            if (destino == ServiceOrderStatus.Approved) return os;

            await Aplicar(s, os, ServiceOrderStatus.InProgress, UserRole.Mechanic, banco);
            if (destino == ServiceOrderStatus.InProgress) return os;

            await Aplicar(s, os, ServiceOrderStatus.Ready, UserRole.Mechanic, banco);
            if (destino == ServiceOrderStatus.Ready) return os;

            if (destino == ServiceOrderStatus.Delivered)
            {
                // A entrega de verdade tem teste próprio; aqui basta o estado final para exercitar T28.
                var entidade = await s.Db.ServiceOrders.FirstAsync(o => o.Id == os.Id);
                entidade.Status = ServiceOrderStatus.Delivered;
                entidade.DeliveredAt = entregueEm ?? DateTime.UtcNow;
                entidade.MileageOut = (entidade.MileageIn ?? 0) + 10;
                entidade.LastStatusChangeAt = entidade.DeliveredAt.Value;
                s.Db.ServiceOrderStatusHistory.Add(new ServiceOrderStatusHistory
                {
                    TenantId = entidade.TenantId,
                    ServiceOrderId = entidade.Id,
                    FromStatus = ServiceOrderStatus.Ready,
                    ToStatus = ServiceOrderStatus.Delivered,
                    ActorName = "Teste",
                    At = entidade.DeliveredAt.Value,
                });
                await s.Db.SaveChangesAsync();
                return entidade;
            }

            return os;
        }

        private static async Task Aplicar(OsBanco.Servicos s, ServiceOrder os, ServiceOrderStatus para,
            UserRole papel, OsBanco banco)
        {
            var r = await s.Os.AplicarTransicaoAsync(new PedidoDeTransicao(
                banco.TenantId, os.Id, para,
                new DadosDaTransicao(papel, Motivo: "teste", Justificativa: "teste")), default);
            Assert.True(r.Ok, $"Transição para {para} falhou: {r.Erro?.Mensagem}");
        }
    }
}
