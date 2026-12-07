using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Reports;

namespace MareAuto.Tests.Relatorios;

/// <summary>
/// Relatórios gerenciais (REL-02; API §20). O que estes testes protegem:
/// <list type="bullet">
///   <item>o balde do gráfico é o DIA LOCAL da oficina, não o dia UTC da coluna;</item>
///   <item>dia sem venda aparece como zero no gráfico, e não desaparece do eixo;</item>
///   <item>a soma nunca atravessa tenant;</item>
///   <item>módulo opcional ausente devolve "indisponível", e não zero.</item>
/// </list>
/// </summary>
public class ReportsServiceTests
{
    [Fact]
    public async Task Faturamento_separa_mao_de_obra_de_pecas_e_fecha_o_total()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: RelatoriosBanco.AgoraUtc.AddDays(-1), total: 1000m);
        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: RelatoriosBanco.AgoraUtc.AddDays(-1), total: 500m);
        await db.SaveChangesAsync();

        var r = await s.Relatorios.FaturamentoAsync(banco.TenantId,
            RelatoriosBanco.Periodo(RelatoriosBanco.Hoje.AddDays(-6), RelatoriosBanco.Hoje), CancellationToken.None);

        Assert.Equal(1500m, r.Totais.Total);
        Assert.Equal(900m, r.Totais.MaoDeObra);
        Assert.Equal(600m, r.Totais.Pecas);
        Assert.Equal(2, r.Totais.OsEntregues);
        Assert.Equal(750m, r.TicketMedio);
    }

    [Fact]
    public async Task Dia_sem_venda_aparece_como_zero_no_grafico()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: RelatoriosBanco.AgoraUtc.AddDays(-2), total: 300m);
        await db.SaveChangesAsync();

        var r = await s.Relatorios.FaturamentoAsync(banco.TenantId,
            RelatoriosBanco.Periodo(RelatoriosBanco.Hoje.AddDays(-4), RelatoriosBanco.Hoje), CancellationToken.None);

        // Cinco dias pedidos, cinco pontos devolvidos — o gráfico não pula o dia parado.
        Assert.Equal(5, r.Baldes.Count);
        Assert.Equal(1, r.Baldes.Count(b => b.Total > 0m));
        Assert.Equal(4, r.Baldes.Count(b => b.Total == 0m));
    }

    [Fact]
    public async Task Balde_usa_o_dia_LOCAL_da_oficina_e_nao_o_dia_utc()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        // 07/12 às 02:00 UTC = 06/12 às 23:00 em Fortaleza (UTC-3). O faturamento é do dia 06.
        var madrugadaUtc = new DateTime(2026, 12, 7, 2, 0, 0, DateTimeKind.Utc);
        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: madrugadaUtc, total: 400m);
        await db.SaveChangesAsync();

        var fortaleza = new PeriodoDeRelatorio(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 7),
            AgrupamentoDeRelatorio.Dia, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));

        var r = await s.Relatorios.FaturamentoAsync(banco.TenantId, fortaleza, CancellationToken.None);
        var seis = r.Baldes.Single(b => b.Chave == "2026-12-06");
        var sete = r.Baldes.Single(b => b.Chave == "2026-12-07");

        Assert.Equal(400m, seis.Total);
        Assert.Equal(0m, sete.Total);
    }

    [Fact]
    public async Task Agrupamento_por_mes_junta_os_dias_num_balde_so()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: new DateTime(2026, 11, 3, 12, 0, 0, DateTimeKind.Utc), total: 100m);
        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc), total: 200m);
        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc), total: 50m);
        await db.SaveChangesAsync();

        var r = await s.Relatorios.FaturamentoAsync(banco.TenantId,
            RelatoriosBanco.Periodo(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 31), AgrupamentoDeRelatorio.Mes),
            CancellationToken.None);

        Assert.Equal(2, r.Baldes.Count);
        Assert.Equal(300m, r.Baldes.Single(b => b.Chave == "2026-11").Total);
        Assert.Equal(50m, r.Baldes.Single(b => b.Chave == "2026-12").Total);
    }

    [Fact]
    public async Task Faturamento_nao_soma_a_oficina_vizinha()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: RelatoriosBanco.AgoraUtc.AddHours(-2), total: 100m);
        await db.SaveChangesAsync();

        await using (var semTenant = banco.NovoSemTenant())
        {
            banco.Os(semTenant, ServiceOrderStatus.Delivered, entregueEm: RelatoriosBanco.AgoraUtc.AddHours(-2),
                total: 9999m, tenantId: banco.VizinhoId);
            await semTenant.SaveChangesAsync();
        }

        var r = await s.Relatorios.FaturamentoAsync(banco.TenantId, RelatoriosBanco.Dia(RelatoriosBanco.Hoje), CancellationToken.None);

        Assert.Equal(100m, r.Totais.Total);
    }

    [Fact]
    public async Task Taxa_de_aprovacao_conta_por_orcamento_e_por_item()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var ontem = RelatoriosBanco.AgoraUtc.AddDays(-1);
        var os1 = banco.Os(db, ServiceOrderStatus.Approved);
        var os2 = banco.Os(db, ServiceOrderStatus.QuoteSent);
        await db.SaveChangesAsync();

        var aprovado = banco.Orcamento(db, os1.Id, QuoteStatus.Approved, ontem);
        var recusado = banco.Orcamento(db, os2.Id, QuoteStatus.Rejected, ontem);
        await db.SaveChangesAsync();

        banco.Item(db, aprovado.Id, QuoteItemType.Labor, ApprovalStatus.Approved);
        banco.Item(db, aprovado.Id, QuoteItemType.Part, ApprovalStatus.Approved);
        banco.Item(db, aprovado.Id, QuoteItemType.Labor, ApprovalStatus.Rejected, "Alinhamento");
        banco.Item(db, recusado.Id, QuoteItemType.Labor, ApprovalStatus.Rejected, "Correia");
        // Desconto não é item de venda e não entra na taxa.
        banco.Item(db, aprovado.Id, QuoteItemType.Discount, ApprovalStatus.Approved, "Desconto", -50m);
        await db.SaveChangesAsync();

        var r = await s.Relatorios.OsAsync(banco.TenantId,
            RelatoriosBanco.Periodo(RelatoriosBanco.Hoje.AddDays(-3), RelatoriosBanco.Hoje), CancellationToken.None);

        Assert.Equal(2, r.Aprovacao.Enviados);
        Assert.Equal(1, r.Aprovacao.Aprovados);
        Assert.Equal(1, r.Aprovacao.Recusados);
        Assert.Equal(50m, r.Aprovacao.TaxaPorOrcamento);
        Assert.Equal(4, r.Aprovacao.ItensEnviados);
        Assert.Equal(2, r.Aprovacao.ItensAprovados);
        Assert.Equal(50m, r.Aprovacao.TaxaPorItem);
    }

    [Fact]
    public async Task Os_por_origem_mostra_quantas_vieram_do_radar()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Os(db, ServiceOrderStatus.Contact, criadaEm: RelatoriosBanco.AgoraUtc.AddDays(-1), origem: ServiceOrderOrigin.Radar);
        banco.Os(db, ServiceOrderStatus.Contact, criadaEm: RelatoriosBanco.AgoraUtc.AddDays(-1), origem: ServiceOrderOrigin.Radar);
        banco.Os(db, ServiceOrderStatus.CheckedIn, criadaEm: RelatoriosBanco.AgoraUtc.AddDays(-1));
        await db.SaveChangesAsync();

        var r = await s.Relatorios.OsAsync(banco.TenantId,
            RelatoriosBanco.Periodo(RelatoriosBanco.Hoje.AddDays(-3), RelatoriosBanco.Hoje), CancellationToken.None);

        Assert.Equal(3, r.Criadas);
        Assert.Equal(2, r.PorOrigem[ServiceOrderOrigin.Radar]);
        Assert.Equal(1, r.PorOrigem[ServiceOrderOrigin.WalkIn]);
    }

    [Fact]
    public async Task Produtividade_soma_horas_apontadas_vendidas_e_nps_por_mecanico()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var ontem = RelatoriosBanco.AgoraUtc.AddDays(-1);
        var os = banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: ontem, total: 600m, mecanicoId: banco.MecanicoId);
        await db.SaveChangesAsync();

        banco.Apontamento(db, os.Id, banco.MecanicoId, 120, ontem);
        banco.Apontamento(db, os.Id, banco.MecanicoId, 60, ontem.AddHours(3), WorkLogType.Rework);
        var orcamento = banco.Orcamento(db, os.Id, QuoteStatus.Approved, ontem);
        await db.SaveChangesAsync();

        banco.Item(db, orcamento.Id, QuoteItemType.Labor, ApprovalStatus.Approved,
            responsavelId: banco.MecanicoId, execucao: ExecutionStatus.Done, minutos: 240, concluidoEm: ontem);
        banco.Avaliacao(db, os.Id, nota: 10, respondidaEm: ontem, mecanicoId: banco.MecanicoId);
        await db.SaveChangesAsync();

        var linhas = await s.Relatorios.MecanicosAsync(banco.TenantId,
            RelatoriosBanco.Periodo(RelatoriosBanco.Hoje.AddDays(-3), RelatoriosBanco.Hoje), CancellationToken.None);

        var joao = linhas.Single(l => l.UsuarioId == banco.MecanicoId);
        Assert.Equal(3d, joao.HorasApontadas);      // 120 + 60 min
        Assert.Equal(4d, joao.HorasVendidas);       // 240 min estimados
        Assert.Equal(1d, joao.HorasDeRetrabalho);
        Assert.Equal(1, joao.OsConcluidas);
        Assert.Equal(600m, joao.TicketMedio);
        Assert.Equal(100, joao.Nps);

        // Auxiliar sem movimento aparece na lista com zeros — a folha mostra a equipe inteira.
        var pedro = linhas.Single(l => l.UsuarioId == banco.AuxiliarId);
        Assert.Equal(0, pedro.OsConcluidas);
        Assert.Null(pedro.Nps); // sem avaliação não existe NPS, e não é zero
    }

    [Fact]
    public async Task Clientes_separa_novos_de_recorrentes_e_conta_sem_retorno()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        // O cliente padrão (criado 2 anos atrás) com duas entregas no período: recorrente.
        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: RelatoriosBanco.AgoraUtc.AddDays(-2), total: 200m);
        banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: RelatoriosBanco.AgoraUtc.AddDays(-1), total: 400m);
        await db.SaveChangesAsync();

        var r = await s.Relatorios.ClientesAsync(banco.TenantId,
            RelatoriosBanco.Periodo(RelatoriosBanco.Hoje.AddDays(-30), RelatoriosBanco.Hoje), CancellationToken.None);

        Assert.Equal(1, r.ClientesAtendidos);
        Assert.Equal(1, r.Recorrentes);
        Assert.Equal(0, r.Novos); // cadastrado há dois anos
        Assert.Equal(300m, r.TicketMedio);
        Assert.Equal(0, r.SemRetorno6Meses);
        Assert.Equal(2m, r.RecorrenciaMedia12m);
    }

    [Fact]
    public async Task Catalogo_agrupa_item_escrito_a_mao_pela_descricao()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var ontem = RelatoriosBanco.AgoraUtc.AddDays(-1);
        var os = banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: ontem, total: 600m);
        await db.SaveChangesAsync();
        var orcamento = banco.Orcamento(db, os.Id, QuoteStatus.Approved, ontem);
        await db.SaveChangesAsync();

        banco.Item(db, orcamento.Id, QuoteItemType.Labor, ApprovalStatus.Approved, "Troca de óleo");
        banco.Item(db, orcamento.Id, QuoteItemType.Labor, ApprovalStatus.Approved, "troca de óleo");
        banco.Item(db, orcamento.Id, QuoteItemType.Labor, ApprovalStatus.Rejected, "Correia dentada", 900m);
        await db.SaveChangesAsync();

        var r = await s.Relatorios.CatalogoAsync(banco.TenantId,
            RelatoriosBanco.Periodo(RelatoriosBanco.Hoje.AddDays(-3), RelatoriosBanco.Hoje), CancellationToken.None);

        // "Troca de óleo" e "troca de óleo" são o MESMO serviço na cabeça de quem lê o relatório.
        var oleo = Assert.Single(r.TopServicos);
        Assert.Equal(2, oleo.Vezes);
        var recusado = Assert.Single(r.MaisRecusados);
        Assert.Equal("Correia dentada", recusado.Descricao);
    }

    [Fact]
    public async Task Financeiro_agrupa_por_forma_e_desconta_estorno()
    {
        using var banco = new RelatoriosBanco(s => s.FinanceEnabled = true);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var ontem = RelatoriosBanco.AgoraUtc.AddDays(-1);
        var os = banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: ontem, total: 1000m);
        await db.SaveChangesAsync();

        banco.Pagamento(db, os.Id, 600m, ontem, PaymentMethod.Pix);
        banco.Pagamento(db, os.Id, 400m, ontem, PaymentMethod.Credit);
        banco.Pagamento(db, os.Id, 100m, ontem, PaymentMethod.Pix, PaymentKind.Refund);
        banco.Parcela(db, os.Id, 300m, RelatoriosBanco.Hoje.AddDays(-10), ReceivableStatus.Overdue);
        await db.SaveChangesAsync();

        var r = await s.Relatorios.FinanceiroAsync(banco.TenantId,
            RelatoriosBanco.Periodo(RelatoriosBanco.Hoje.AddDays(-3), RelatoriosBanco.Hoje), CancellationToken.None);

        Assert.Equal(1000m, r.Recebido); // estorno não entra no recebido
        Assert.Equal(100m, r.Estornado);
        Assert.Equal(600m, r.PorForma.Single(f => f.Forma == PaymentMethod.Pix).Total);
        Assert.Equal(300m, r.Vencido);
        Assert.Equal(1, r.ParcelasVencidas);
    }

    [Fact]
    public async Task Estoque_lista_abaixo_do_minimo_a_partir_do_catalogo()
    {
        using var banco = new RelatoriosBanco(s => s.StockEnabled = true);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Peca(db, "FO-001", saldo: 1m, minimo: 5m, custo: 20m);
        banco.Peca(db, "FO-002", saldo: 30m, minimo: 5m, custo: 10m);
        banco.Peca(db, "FO-003", saldo: 2m, minimo: null);
        await db.SaveChangesAsync();

        var r = await s.Relatorios.EstoqueAsync(banco.TenantId,
            RelatoriosBanco.Periodo(RelatoriosBanco.Hoje.AddDays(-30), RelatoriosBanco.Hoje), CancellationToken.None);

        // A PEÇA e o MÍNIMO são do CATÁLOGO, que sempre existe: esta lista vale com ou sem o módulo
        // de estoque ligado. Peça sem mínimo definido não entra (não há régua para comparar).
        var abaixo = Assert.Single(r.AbaixoDoMinimo);
        Assert.Equal("FO-001", abaixo.Sku);
        Assert.Equal(3, r.TotalDePecas);
        Assert.Equal(20m + 300m + 100m, r.ValorTotalEmEstoque);
    }

    [Fact]
    public async Task Peca_recem_cadastrada_nao_conta_como_estoque_parado()
    {
        using var banco = new RelatoriosBanco(s => s.StockEnabled = true);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        // Nenhuma das duas tem movimento de saída; a diferença é desde QUANDO está no catálogo.
        var nova = banco.Peca(db, "FO-NOVA", saldo: 10m, minimo: null);
        nova.CreatedAt = RelatoriosBanco.AgoraUtc.AddDays(-10);
        var velha = banco.Peca(db, "FO-VELHA", saldo: 4m, minimo: null);
        velha.CreatedAt = RelatoriosBanco.AgoraUtc.AddDays(-400);
        await db.SaveChangesAsync();

        var r = await s.Relatorios.EstoqueAsync(banco.TenantId,
            RelatoriosBanco.Periodo(RelatoriosBanco.Hoje.AddDays(-30), RelatoriosBanco.Hoje), CancellationToken.None);

        if (r.MovimentosDisponiveis)
        {
            // Um filtro comprado há 10 dias não é estoque morto de 180 só porque ainda não saiu.
            var parada = Assert.Single(r.Parados);
            Assert.Equal("FO-VELHA", parada.Sku);
            Assert.True(parada.DiasParado >= ReportsService.DiasParaPecaParada);
        }
        else
        {
            // Sem o módulo `estoque` na árvore não existe "parado": a lista vem vazia e a tela
            // explica, em vez de acusar o catálogo inteiro de estoque morto.
            Assert.Empty(r.Parados);
        }
    }

    [Fact]
    public async Task Funil_do_radar_sem_sugestao_no_periodo_vem_zerado_mas_disponivel()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var funil = await s.Relatorios.FunilDoRadarAsync(banco.TenantId,
            RelatoriosBanco.Periodo(RelatoriosBanco.Hoje.AddDays(-7), RelatoriosBanco.Hoje), CancellationToken.None);

        // A tabela do Radar existe neste banco de teste (o módulo está na árvore), então o funil é
        // "disponível e vazio" — que é diferente de "indisponível". Se o módulo sair da árvore, este
        // teste passa a provar o outro caminho pelo `Disponivel` do mesmo contrato.
        Assert.Equal(s.Radar.Disponivel, funil.Disponivel);
        Assert.Equal(0, funil.Matches);
        Assert.Equal(0m, funil.Receita);
        Assert.Empty(funil.PorUsuario);
    }

    [Fact]
    public void Periodo_invertido_e_trocado_e_periodo_gigante_e_cortado()
    {
        var invertido = PeriodoDeRelatorio.Ler("2026-12-31", "2026-12-01", null, RelatoriosBanco.Fuso);
        Assert.Equal(new DateOnly(2026, 12, 1), invertido.De);
        Assert.Equal(new DateOnly(2026, 12, 31), invertido.Ate);

        var gigante = PeriodoDeRelatorio.Ler("2000-01-01", "2026-12-31", null, RelatoriosBanco.Fuso);
        Assert.Equal(PeriodoDeRelatorio.DiasMaximos, gigante.Dias);

        var padrao = PeriodoDeRelatorio.Ler(null, null, null, RelatoriosBanco.Fuso);
        Assert.Equal(PeriodoDeRelatorio.DiasPadrao, padrao.Dias);

        Assert.Equal(AgrupamentoDeRelatorio.Semana,
            PeriodoDeRelatorio.Ler(null, null, "semana", RelatoriosBanco.Fuso).Agrupamento);
        Assert.Equal(AgrupamentoDeRelatorio.Mes,
            PeriodoDeRelatorio.Ler(null, null, "mes", RelatoriosBanco.Fuso).Agrupamento);
    }

    [Fact]
    public void Periodo_anterior_tem_o_mesmo_tamanho_e_termina_antes()
    {
        var semana = RelatoriosBanco.Periodo(new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 6));
        var anterior = semana.Anterior();

        Assert.Equal(semana.Dias, anterior.Dias);
        Assert.Equal(new DateOnly(2026, 11, 23), anterior.De);
        Assert.Equal(new DateOnly(2026, 11, 29), anterior.Ate);
    }
}
