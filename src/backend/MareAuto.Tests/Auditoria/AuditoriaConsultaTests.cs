using MareAuto.API.Common;
using MareAuto.API.Endpoints.Auditoria;

namespace MareAuto.Tests.Auditoria;

/// <summary>
/// Filtros combinados, paginação e isolamento por oficina (REQUISITOS §2.20; API §21). A consulta é
/// exercitada pelo mesmo caminho do endpoint (<see cref="AuditoriaConsulta.PaginarAsync"/>).
/// </summary>
public sealed class AuditoriaConsultaTests : AuditoriaTesteBase
{
    private static ParametrosDePagina Pagina(int page = 1, int pageSize = 20, string? sort = null) => new(page, pageSize, sort, null);

    [Fact]
    public async Task Lista_sem_filtro_traz_so_a_oficina_do_token_mais_recente_primeiro()
    {
        using var db = ComoOficinaA();

        var pagina = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(), Pagina());

        Assert.Equal(5, pagina.Total);
        Assert.Equal(5, pagina.Items.Count);
        Assert.Equal("usuario.login", pagina.Items[0].Acao);
        Assert.True(pagina.Items.Select(i => i.At).SequenceEqual(pagina.Items.Select(i => i.At).OrderByDescending(a => a)));
    }

    [Fact]
    public async Task Nunca_devolve_registro_de_outra_oficina()
    {
        // A oficina B tem um registro com destaque e um "customer.updated"; nenhum filtro da A pode alcançá-los.
        using var db = ComoOficinaA();

        var todos = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(), Pagina(pageSize: 100));
        Assert.DoesNotContain(todos.Items, i => i.Ator.Nome is "Carla Dias" or "Sistema");

        var destaques = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(Destaque: true), Pagina());
        Assert.Single(destaques.Items);
        Assert.Equal("Ana Souza", destaques.Items[0].Ator.Nome);

        var busca = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(Busca: "carla"), Pagina());
        Assert.Equal(0, busca.Total);
        Assert.Empty(busca.Items);

        // E a oficina B, pelo seu próprio token, vê só os dois dela.
        Tenant.TenantId = OficinaB;
        using var dbB = Novo();
        var daB = await AuditoriaConsulta.PaginarAsync(dbB.ActivityLogs, new AuditoriaConsulta.Filtro(), Pagina());
        Assert.Equal(2, daB.Total);
        Assert.All(daB.Items, i => Assert.DoesNotContain(i.Ator.Nome, new[] { "Ana Souza", "Bruno Lima" }));
    }

    [Fact]
    public async Task Filtra_por_entidade_aceitando_as_duas_grafias()
    {
        using var db = ComoOficinaA();

        var pascal = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(Entidade: "ServiceOrder"), Pagina());
        var snake = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(Entidade: "service_order"), Pagina());

        Assert.Equal(2, pascal.Total);
        Assert.Equal(2, snake.Total);
        Assert.All(pascal.Items, i => Assert.Equal("Ordem de serviço", i.EntidadeRotulo));
    }

    [Fact]
    public async Task Filtra_por_entidade_especifica()
    {
        using var db = ComoOficinaA();

        var pagina = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(EntidadeId: OsId), Pagina());

        Assert.Equal(2, pagina.Total);
        Assert.All(pagina.Items, i => Assert.Equal(OsId, i.EntidadeId));
    }

    [Fact]
    public async Task Filtra_por_acao_completa_e_por_verbo()
    {
        using var db = ComoOficinaA();

        var completa = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(Acao: "service_order.created"), Pagina());
        Assert.Equal(1, completa.Total);

        // "created" sem ponto vale como verbo e casa com qualquer entidade.
        var verbo = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(Acao: "created"), Pagina());
        Assert.Equal(1, verbo.Total);
        Assert.Equal("criou", verbo.Items[0].AcaoRotulo);

        var inexistente = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(Acao: "exported"), Pagina());
        Assert.Equal(0, inexistente.Total);
    }

    [Fact]
    public async Task Filtra_por_periodo_inclusive_nas_pontas()
    {
        using var db = ComoOficinaA();

        var ultimaSemana = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs,
            new AuditoriaConsulta.Filtro(De: Base.AddDays(-7), Ate: Base), Pagina());
        Assert.Equal(3, ultimaSemana.Total);   // -5, -1 e 0

        var soOPrimeiroDia = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs,
            new AuditoriaConsulta.Filtro(De: Base.AddDays(-30), Ate: Base.AddDays(-30)), Pagina());
        Assert.Equal(1, soOPrimeiroDia.Total);
    }

    [Fact]
    public async Task Filtros_combinados_se_somam()
    {
        using var db = ComoOficinaA();

        // Ator + entidade + período + destaque: sobra exatamente o service_order.updated da Ana.
        var pagina = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(
            Entidade: "service_order",
            AtorId: Ana,
            De: Base.AddDays(-20),
            Ate: Base,
            Destaque: true), Pagina());

        Assert.Equal(1, pagina.Total);
        var item = Assert.Single(pagina.Items);
        Assert.Equal("service_order.updated", item.Acao);
        Assert.Equal("alterou", item.AcaoRotulo);
        Assert.True(item.Destaque);

        // Mesmo recorte com o outro ator não sobra nada (prova que o AND é real, não um OR).
        var doBruno = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(
            Entidade: "service_order", AtorId: Bruno, Destaque: true), Pagina());
        Assert.Equal(0, doBruno.Total);
    }

    [Fact]
    public async Task Busca_livre_procura_no_ator_na_acao_e_no_diff()
    {
        using var db = ComoOficinaA();

        Assert.Equal(2, (await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(Busca: "bruno"), Pagina())).Total);
        Assert.Equal(1, (await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(Busca: "InProgress"), Pagina())).Total);
        Assert.Equal(1, (await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(Busca: "LOGIN"), Pagina())).Total);
    }

    [Fact]
    public async Task Pagina_mantendo_o_total_e_sem_repetir_item()
    {
        using var db = ComoOficinaA();
        var filtro = new AuditoriaConsulta.Filtro();

        var p1 = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, filtro, Pagina(page: 1, pageSize: 2));
        var p2 = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, filtro, Pagina(page: 2, pageSize: 2));
        var p3 = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, filtro, Pagina(page: 3, pageSize: 2));
        var p4 = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, filtro, Pagina(page: 4, pageSize: 2));

        Assert.All([p1, p2, p3, p4], p => Assert.Equal(5, p.Total));
        Assert.Equal(2, p1.Items.Count);
        Assert.Equal(2, p2.Items.Count);
        Assert.Single(p3.Items);
        Assert.Empty(p4.Items);

        var ids = p1.Items.Concat(p2.Items).Concat(p3.Items).Select(i => i.Id).ToList();
        Assert.Equal(5, ids.Distinct().Count());

        Assert.Equal(1, p1.Number);
        Assert.Equal(2, p1.PageSize);
    }

    [Fact]
    public async Task Pagina_vazia_devolve_total_zero_com_os_parametros_pedidos()
    {
        using var db = ComoOficinaA();

        var pagina = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(Busca: "nada-disso"), Pagina(page: 3, pageSize: 50));

        Assert.Equal(0, pagina.Total);
        Assert.Empty(pagina.Items);
        Assert.Equal(3, pagina.Number);
        Assert.Equal(50, pagina.PageSize);
    }

    [Fact]
    public async Task Ordenacao_por_campo_respeita_o_sinal_do_sort()
    {
        using var db = ComoOficinaA();

        var asc = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(), Pagina(sort: "ator"));
        var desc = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(), Pagina(sort: "-ator"));

        Assert.Equal("Ana Souza", asc.Items[0].Ator.Nome);
        Assert.Equal("Bruno Lima", desc.Items[0].Ator.Nome);

        var maisAntigoPrimeiro = await AuditoriaConsulta.PaginarAsync(db.ActivityLogs, new AuditoriaConsulta.Filtro(), Pagina(sort: "at"));
        Assert.Equal("service_order.created", maisAntigoPrimeiro.Items[0].Acao);
    }

    [Fact]
    public void Data_sem_hora_vira_o_dia_inteiro_no_fuso_da_oficina()
    {
        // America/Sao_Paulo = UTC-3: 06/12 00:00 local é 06/12 03:00Z; o fim do dia é 07/12 02:59:59Z.
        var de = AuditoriaConsulta.LerInstante("2026-12-06", "America/Sao_Paulo", fimDoDia: false);
        var ate = AuditoriaConsulta.LerInstante("2026-12-06", "America/Sao_Paulo", fimDoDia: true);

        Assert.Equal(new DateTime(2026, 12, 6, 3, 0, 0, DateTimeKind.Utc), de!.Value.ToUniversalTime());
        Assert.True(ate!.Value.ToUniversalTime() > de.Value.ToUniversalTime().AddHours(23));
        Assert.True(ate.Value.ToUniversalTime() < de.Value.ToUniversalTime().AddHours(24));

        // Com hora explícita, vale o instante informado.
        Assert.Equal(new DateTime(2026, 12, 6, 14, 3, 0, DateTimeKind.Utc),
            AuditoriaConsulta.LerInstante("2026-12-06T14:03:00Z", "America/Sao_Paulo", fimDoDia: true)!.Value.ToUniversalTime());

        Assert.Null(AuditoriaConsulta.LerInstante(null, null, false));
        Assert.Null(AuditoriaConsulta.LerInstante("ontem", null, false));
    }

    [Fact]
    public void Iniciais_do_ator_cobrem_nome_simples_e_composto()
    {
        Assert.Equal("AS", AuditoriaConsulta.Iniciais("Ana Souza"));
        Assert.Equal("AS", AuditoriaConsulta.Iniciais("Ana Maria Souza"));
        Assert.Equal("S", AuditoriaConsulta.Iniciais("Sistema"));
        Assert.Equal("?", AuditoriaConsulta.Iniciais("   "));
    }
}
