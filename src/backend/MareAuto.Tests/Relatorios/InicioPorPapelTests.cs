using System.Security.Claims;
using MareAuto.API.Endpoints.Relatorios;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Reports;
using Microsoft.AspNetCore.Http;

namespace MareAuto.Tests.Relatorios;

/// <summary>
/// O Início POR PAPEL (REL-01; TELAS §3.2 e §1.3). É a primeira tela do sistema, e o que o mecânico
/// vê não é o que o dono vê — estes testes são a tabela de papéis virando asserção.
///
/// Duas metades: a tradução PERMISSÃO → PERFIL (<see cref="InicioEndpoints.PerfilDe"/>, com um
/// <c>HttpContext</c> de verdade e a matriz de REQUISITOS §3) e o CONTEÚDO que cada perfil recebe
/// do <see cref="IDashboardService"/> contra um banco com movimento.
/// </summary>
public class InicioPorPapelTests
{
    // ───────────────────────── Permissão → perfil ─────────────────────────

    [Fact]
    public void Dono_e_gerente_veem_tudo()
    {
        foreach (var papel in new[] { UserRole.Owner, UserRole.Manager })
        {
            var p = InicioEndpoints.PerfilDe(Contexto(papel));

            Assert.True(p.VeOs);
            Assert.False(p.SoAsProprias);
            Assert.True(p.VeAgenda);
            Assert.True(p.VeDinheiro);
            Assert.True(p.VeRadar);
            Assert.True(p.VeFilaDeMensagens);
            Assert.True(p.VePesquisa);
            Assert.True(p.VeIntegracoes);
            Assert.True(p.VeGerencial);
            Assert.True(p.VeEquipe);
            Assert.True(p.VeConfiguracoes);
        }
    }

    [Fact]
    public void Mecanico_e_auxiliar_so_veem_as_proprias_e_nunca_dinheiro()
    {
        foreach (var papel in new[] { UserRole.Mechanic, UserRole.MechanicAssistant })
        {
            var p = InicioEndpoints.PerfilDe(Contexto(papel));

            Assert.True(p.VeOs);
            // `os.ver` em modo `p`: é o que recorta TODA consulta do painel por responsável.
            Assert.True(p.SoAsProprias);
            Assert.True(p.VeAgenda);
            Assert.False(p.VeDinheiro);
            Assert.False(p.VeFilaDeMensagens);
            Assert.False(p.VeGerencial);
            Assert.False(p.VeIntegracoes);
            Assert.False(p.VeConfiguracoes);
            Assert.False(p.VeEquipe);
        }
    }

    [Fact]
    public void Recepcao_ve_o_patio_inteiro_mas_nao_dinheiro_nem_configuracao()
    {
        var p = InicioEndpoints.PerfilDe(Contexto(UserRole.Receptionist));

        Assert.True(p.VeOs);
        Assert.False(p.SoAsProprias);
        Assert.True(p.VeAgenda);
        Assert.True(p.VeFilaDeMensagens);
        Assert.True(p.VePesquisa);
        Assert.True(p.VePedidosDePeca);
        Assert.False(p.VeDinheiro);
        Assert.False(p.VeConfiguracoes);
        Assert.False(p.VeIntegracoes);
    }

    [Fact]
    public void Comercial_ve_radar_e_gerencial_mas_nao_patio_de_pecas_nem_dinheiro()
    {
        var p = InicioEndpoints.PerfilDe(Contexto(UserRole.Sales));

        Assert.True(p.VeRadar);
        Assert.True(p.VeGerencial);
        Assert.True(p.VeAgenda);
        Assert.False(p.VeDinheiro);
        Assert.False(p.VePedidosDePeca);
        Assert.False(p.VeConfiguracoes);
    }

    [Fact]
    public void Financeiro_ve_dinheiro_e_nao_ve_agenda()
    {
        var p = InicioEndpoints.PerfilDe(Contexto(UserRole.Finance));

        Assert.True(p.VeDinheiro);
        Assert.True(p.VeGerencial);
        // REQUISITOS §3: `agenda.ver` é "—" para Financeiro (e TELAS §1.3 troca o item da barra).
        Assert.False(p.VeAgenda);
        Assert.False(p.VeRadar);
    }

    [Fact]
    public void Estoquista_ve_pedidos_de_peca_e_nao_ve_radar_nem_dinheiro()
    {
        var p = InicioEndpoints.PerfilDe(Contexto(UserRole.Stock));

        Assert.True(p.VePedidosDePeca);
        Assert.False(p.VeRadar);
        Assert.False(p.VeDinheiro);
        Assert.False(p.VeAgenda);
        Assert.False(p.VeGerencial);
    }

    // ───────────────────────── Conteúdo por perfil ─────────────────────────

    [Fact]
    public async Task Dono_com_financeiro_ligado_recebe_faturamento_do_dia()
    {
        using var banco = new RelatoriosBanco(s => s.FinanceEnabled = true);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: RelatoriosBanco.AgoraUtc.AddHours(-2), total: 800m);
        await db.SaveChangesAsync();
        banco.Pagamento(db, os.Id, 800m, RelatoriosBanco.AgoraUtc.AddHours(-1));
        await db.SaveChangesAsync();

        var inicio = await s.Painel.MontarAsync(banco.TenantId, Dono(), CancellationToken.None);

        Assert.NotNull(inicio.Kpis);
        Assert.Equal(800m, inicio.Kpis!.FaturamentoDoDia);
        Assert.Equal("oficina", inicio.Kpis.Escopo);
    }

    [Fact]
    public async Task Com_financeiro_desligado_o_kpi_de_dinheiro_e_nulo_e_nao_zero()
    {
        using var banco = new RelatoriosBanco(s => s.FinanceEnabled = false);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: RelatoriosBanco.AgoraUtc.AddHours(-2), total: 800m);
        await db.SaveChangesAsync();
        banco.Pagamento(db, os.Id, 800m, RelatoriosBanco.AgoraUtc.AddHours(-1));
        await db.SaveChangesAsync();

        var inicio = await s.Painel.MontarAsync(banco.TenantId, Dono(), CancellationToken.None);

        // NULO, não 0: zero seria "hoje não entrou nada", e o cartão mostraria um fato falso.
        Assert.Null(inicio.Kpis!.FaturamentoDoDia);
        Assert.Null(inicio.Kpis.AReceber);
    }

    [Fact]
    public async Task Mecanico_ve_so_as_os_dele_no_kpi_e_no_meu_dia()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Os(db, ServiceOrderStatus.InProgress, mecanicoId: banco.MecanicoId);
        banco.Os(db, ServiceOrderStatus.InProgress, mecanicoId: banco.MecanicoId, clienteAguardando: true);
        banco.Os(db, ServiceOrderStatus.InProgress, mecanicoId: banco.AuxiliarId);
        banco.Os(db, ServiceOrderStatus.Diagnosing);
        await db.SaveChangesAsync();

        var inicio = await s.Painel.MontarAsync(banco.TenantId, Mecanico(banco.MecanicoId), CancellationToken.None);

        Assert.Equal("proprio", inicio.Kpis!.Escopo);
        Assert.Equal(2, inicio.Kpis.NoPatio);
        Assert.NotNull(inicio.MeuDia);
        Assert.Equal(2, inicio.MeuDia!.Count);
        // Em execução primeiro e, dentro disso, cliente esperando na frente (TELAS §3.3).
        Assert.True(inicio.MeuDia[0].ClienteAguardando);
        Assert.Null(inicio.Kpis.FaturamentoDoDia);
        Assert.Null(inicio.FunilRadar);
        Assert.Null(inicio.OsEmContato);
        Assert.Null(inicio.FirstRun);
        Assert.Null(inicio.IntegracoesComErro);
    }

    [Fact]
    public async Task Mecanico_nao_recebe_item_de_atencao_de_oficina()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var minha = banco.Os(db, ServiceOrderStatus.InProgress, mecanicoId: banco.MecanicoId,
            prazo: RelatoriosBanco.AgoraUtc.AddHours(-3));
        banco.Os(db, ServiceOrderStatus.Ready, prontaEm: RelatoriosBanco.AgoraUtc.AddDays(-5));
        banco.MensagemFalhada(db);
        await db.SaveChangesAsync();
        banco.Orcamento(db, minha.Id, QuoteStatus.Sent, enviadoEm: RelatoriosBanco.AgoraUtc.AddDays(-3));
        await db.SaveChangesAsync();

        var inicio = await s.Painel.MontarAsync(banco.TenantId, Mecanico(banco.MecanicoId), CancellationToken.None);
        var tipos = inicio.Atencao.Select(a => a.Tipo).ToList();

        Assert.Contains("overdue", tipos);
        Assert.DoesNotContain("messages_failed", tipos);
        Assert.DoesNotContain("quotes_waiting", tipos);
        Assert.DoesNotContain("ready_not_collected", tipos);
    }

    [Fact]
    public async Task Recepcao_ve_a_fila_de_atencao_da_oficina_com_o_critico_primeiro()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.Os(db, ServiceOrderStatus.QuoteSent);
        banco.Os(db, ServiceOrderStatus.Ready, prontaEm: RelatoriosBanco.AgoraUtc.AddDays(-4));
        banco.MensagemFalhada(db);
        await db.SaveChangesAsync();
        banco.Orcamento(db, os.Id, QuoteStatus.Sent, enviadoEm: RelatoriosBanco.AgoraUtc.AddDays(-2));
        await db.SaveChangesAsync();

        var inicio = await s.Painel.MontarAsync(banco.TenantId, Recepcao(), CancellationToken.None);
        var tipos = inicio.Atencao.Select(a => a.Tipo).ToList();

        Assert.Contains("messages_failed", tipos);
        Assert.Contains("quotes_waiting", tipos);
        Assert.Contains("ready_not_collected", tipos);
        // Crítico no topo: é a ordem em que se age.
        Assert.Equal(NotificationSeverity.Critical, inicio.Atencao[0].Severidade);
        Assert.All(inicio.Atencao, a => Assert.False(string.IsNullOrWhiteSpace(a.Link)));
        Assert.All(inicio.Atencao, a => Assert.True(a.Quantidade > 0));
    }

    [Fact]
    public async Task Comercial_recebe_funil_do_radar_e_as_os_em_contato_dele()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Os(db, ServiceOrderStatus.Contact, agenteId: banco.ComercialId, origem: ServiceOrderOrigin.Radar);
        banco.Os(db, ServiceOrderStatus.Contact, fila: UserRole.Sales);
        banco.Os(db, ServiceOrderStatus.Contact, agenteId: banco.RecepcaoId);
        await db.SaveChangesAsync();

        var inicio = await s.Painel.MontarAsync(banco.TenantId, Comercial(banco.ComercialId), CancellationToken.None);

        Assert.NotNull(inicio.OsEmContato);
        // A dele + a da fila do Comercial sem dono; a da recepção fica fora.
        Assert.Equal(2, inicio.OsEmContato!.Count);
        Assert.NotNull(inicio.FunilRadar);
    }

    [Fact]
    public async Task Estoquista_ve_pedido_de_peca_aberto_e_nao_ve_radar()
    {
        using var banco = new RelatoriosBanco(s => s.StockEnabled = true);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.Os(db, ServiceOrderStatus.WaitingParts);
        await db.SaveChangesAsync();
        banco.PedidoDePeca(db, os.Id, urgencia: PartRequestUrgency.Blocking);
        banco.Peca(db, "FO-001", saldo: 1m, minimo: 5m);
        await db.SaveChangesAsync();

        var inicio = await s.Painel.MontarAsync(banco.TenantId, Estoquista(), CancellationToken.None);
        var pedidos = inicio.Atencao.Single(a => a.Tipo == "part_requests_open");

        Assert.Equal(1, pedidos.Quantidade);
        // Pedido bloqueante é crítico: tem carro parado esperando.
        Assert.Equal(NotificationSeverity.Critical, pedidos.Severidade);
        Assert.Contains(inicio.Atencao, a => a.Tipo == "below_minimum");
        Assert.Null(inicio.Radar);
    }

    [Fact]
    public async Task Agenda_de_hoje_do_mecanico_traz_so_os_agendamentos_dele()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Agendamento(db, RelatoriosBanco.Hoje, new TimeOnly(8, 0), banco.MecanicoId);
        banco.Agendamento(db, RelatoriosBanco.Hoje, new TimeOnly(9, 0), banco.AuxiliarId);
        banco.Agendamento(db, RelatoriosBanco.Hoje, new TimeOnly(10, 0));
        banco.Agendamento(db, RelatoriosBanco.Hoje.AddDays(1), new TimeOnly(8, 0), banco.MecanicoId);
        await db.SaveChangesAsync();

        var doMecanico = await s.Painel.MontarAsync(banco.TenantId, Mecanico(banco.MecanicoId), CancellationToken.None);
        var daRecepcao = await s.Painel.MontarAsync(banco.TenantId, Recepcao(), CancellationToken.None);

        Assert.Single(doMecanico.AgendaHoje!);
        Assert.Equal("08:00", doMecanico.AgendaHoje![0].Hora);
        Assert.Equal(3, daRecepcao.AgendaHoje!.Count);
        Assert.Equal(3, daRecepcao.TotalDaAgendaHoje);
    }

    [Fact]
    public async Task Financeiro_nao_recebe_agenda_nem_funil()
    {
        using var banco = new RelatoriosBanco(s => s.FinanceEnabled = true);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Agendamento(db, RelatoriosBanco.Hoje, new TimeOnly(8, 0));
        await db.SaveChangesAsync();

        var perfil = new PerfilDoInicio(Guid.CreateVersion7(), UserRole.Finance,
            VeOs: true, VeDinheiro: true, VeGerencial: true);
        var inicio = await s.Painel.MontarAsync(banco.TenantId, perfil, CancellationToken.None);

        Assert.Null(inicio.AgendaHoje);
        Assert.Null(inicio.FunilRadar);
        Assert.NotNull(inicio.Kpis);
    }

    [Fact]
    public async Task Soma_do_patio_nao_inclui_a_oficina_vizinha()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Os(db, ServiceOrderStatus.InProgress);
        await db.SaveChangesAsync();

        await using (var semTenant = banco.NovoSemTenant())
        {
            banco.Os(semTenant, ServiceOrderStatus.InProgress, tenantId: banco.VizinhoId);
            banco.Os(semTenant, ServiceOrderStatus.Ready, tenantId: banco.VizinhoId);
            await semTenant.SaveChangesAsync();
        }

        var inicio = await s.Painel.MontarAsync(banco.TenantId, Dono(), CancellationToken.None);

        Assert.Equal(1, inicio.Kpis!.NoPatio);
        Assert.Equal(0, inicio.Kpis.Prontos);
    }

    // ───────────────────────── Perfis de teste ─────────────────────────

    private static PerfilDoInicio Dono() => InicioEndpoints.PerfilDe(Contexto(UserRole.Owner));

    private static PerfilDoInicio Recepcao() => InicioEndpoints.PerfilDe(Contexto(UserRole.Receptionist));

    private static PerfilDoInicio Estoquista() => InicioEndpoints.PerfilDe(Contexto(UserRole.Stock));

    private static PerfilDoInicio Mecanico(Guid usuarioId) =>
        InicioEndpoints.PerfilDe(Contexto(UserRole.Mechanic, usuarioId));

    private static PerfilDoInicio Comercial(Guid usuarioId) =>
        InicioEndpoints.PerfilDe(Contexto(UserRole.Sales, usuarioId));

    /// <summary>
    /// <c>HttpContext</c> com os claims reais (<c>sub</c>, <c>tenant_id</c>, <c>role</c>): o perfil
    /// sai da MATRIZ de verdade, não de um dublê — se REQUISITOS §3 mudar, estes testes mudam.
    /// </summary>
    private static HttpContext Contexto(UserRole papel, Guid? usuarioId = null)
    {
        var ctx = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", (usuarioId ?? Guid.CreateVersion7()).ToString()),
                new Claim("tenant_id", Guid.CreateVersion7().ToString()),
                new Claim("role", papel.ToString()),
                new Claim("name", papel.ToString()),
            ], "Test")),
        };
        return ctx;
    }
}
