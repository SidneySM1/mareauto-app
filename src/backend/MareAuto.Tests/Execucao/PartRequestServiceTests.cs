using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Execution;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Execucao;

/// <summary>
/// Pedido de peça (EXE-04) e o encadeamento de RN-23: <c>Blocking</c> → T20/T22 + pausa; último
/// <c>Delivered</c> bloqueante → T25 + itens desbloqueados.
/// </summary>
public class PartRequestServiceTests
{
    [Fact]
    public async Task Pedido_bloqueante_leva_a_OS_para_WaitingParts_e_pausa_o_cronometro()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.Approved);
        var itens = await banco.CriarOrcamentoAsync(db, os);

        await s.Apontamentos.IniciarAsync(new IniciarApontamento(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico", WorkLogType.Work, itens[0]), default);

        var r = await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico",
            Descricao: "Kit de pastilhas", Quantidade: 1m, Urgencia: PartRequestUrgency.Blocking,
            QuoteItemId: itens[0]), default);

        Assert.True(r.Ok);
        Assert.Equal("T22", r.Transicao);
        Assert.True(r.ApontamentoPausado);
        Assert.Contains(OsEventKeys.PartsRequested, s.Despachante.Chaves);
        Assert.Contains(OsEventKeys.WaitingParts, s.Despachante.Chaves);

        var recarregada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.WaitingParts, recarregada.Status);

        // Efeito documentado de T20/T22: item Blocked com BlockReason=Part.
        var item = await s.Ponte.ItemAsync(banco.TenantId, os.Id, itens[0], default);
        Assert.Equal("Blocked", item!.Execucao);
        Assert.Equal("Part", item.MotivoBloqueio);

        // O cronômetro de quem pediu foi fechado com WaitingPart (RN-23).
        var apontamento = await db.WorkLogs.AsNoTracking().FirstAsync(w => w.ServiceOrderId == os.Id);
        Assert.NotNull(apontamento.EndedAt);
        Assert.Equal(PauseReason.WaitingPart, apontamento.PauseReason);
    }

    [Fact]
    public async Task Pedido_bloqueante_em_OS_aprovada_usa_T20()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.Approved);
        await banco.CriarOrcamentoAsync(db, os);

        var r = await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico",
            Descricao: "Disco de freio", Urgencia: PartRequestUrgency.Blocking), default);

        Assert.True(r.Ok);
        Assert.Equal("T20", r.Transicao);
    }

    [Fact]
    public async Task Pedido_normal_nao_para_a_OS_e_avisa_o_estoque()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        await banco.CriarOrcamentoAsync(db, os);

        var r = await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico",
            Descricao: "Fluido de freio"), default);

        Assert.True(r.Ok);
        Assert.Null(r.Transicao);
        Assert.Contains(OsEventKeys.PartsRequested, s.Despachante.Chaves);
        Assert.DoesNotContain(OsEventKeys.WaitingParts, s.Despachante.Chaves);

        var recarregada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.InProgress, recarregada.Status);
    }

    [Fact]
    public async Task Ultimo_bloqueante_entregue_dispara_T25_e_desbloqueia_os_itens()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var itens = await banco.CriarOrcamentoAsync(db, os);

        var primeiro = await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico",
            Descricao: "Pastilha", Urgencia: PartRequestUrgency.Blocking, QuoteItemId: itens[0]), default);
        var segundo = await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico",
            Descricao: "Disco", Urgencia: PartRequestUrgency.Blocking), default);

        // Entregar o primeiro NÃO retoma: ainda falta o outro bloqueante.
        var parcial = await s.Pedidos.AtualizarAsync(new AtualizacaoDePedido(
            banco.TenantId, primeiro.Pedido!.Id, PartRequestStatus.Delivered, banco.EstoquistaId, UserRole.Stock), default);
        Assert.True(parcial.Ok);
        Assert.Null(parcial.Transicao);
        Assert.Equal(ServiceOrderStatus.WaitingParts,
            (await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id)).Status);

        var final = await s.Pedidos.AtualizarAsync(new AtualizacaoDePedido(
            banco.TenantId, segundo.Pedido!.Id, PartRequestStatus.Delivered, banco.EstoquistaId, UserRole.Stock), default);

        Assert.True(final.Ok);
        Assert.Equal("T25", final.Transicao);
        Assert.Contains(OsEventKeys.PartsReceived, s.Despachante.Chaves);
        Assert.Equal(ServiceOrderStatus.InProgress,
            (await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id)).Status);

        var item = await s.Ponte.ItemAsync(banco.TenantId, os.Id, itens[0], default);
        Assert.Equal("InProgress", item!.Execucao);
    }

    [Fact]
    public async Task Cancelar_pedido_nao_retoma_a_OS()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        await banco.CriarOrcamentoAsync(db, os);

        var pedido = await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico",
            Descricao: "Peça rara", Urgencia: PartRequestUrgency.Blocking), default);

        var r = await s.Pedidos.AtualizarAsync(new AtualizacaoDePedido(
            banco.TenantId, pedido.Pedido!.Id, PartRequestStatus.Cancelled, banco.EstoquistaId, UserRole.Stock,
            Nota: "fornecedor sem estoque"), default);

        Assert.True(r.Ok);
        Assert.Null(r.Transicao);
        // "O fornecedor não tem a peça" não é "a peça chegou": alguém decide o que fazer.
        Assert.Equal(ServiceOrderStatus.WaitingParts,
            (await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id)).Status);
    }

    [Fact]
    public async Task Pedido_sem_descricao_e_sem_peca_e_recusado()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);

        var r = await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico"), default);

        Assert.False(r.Ok);
        Assert.Equal(ExecucaoErro.Codigos.Validacao, r.Erro!.Code);
    }

    [Fact]
    public async Task Peca_do_catalogo_da_o_nome_do_pedido()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var peca = new Domain.Entities.Part
        {
            TenantId = banco.TenantId,
            Sku = "PAST-001",
            Name = "Pastilha de freio dianteira",
            SalePrice = 189.90m,
        };
        db.Parts.Add(peca);
        await db.SaveChangesAsync();

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);

        var r = await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico", PecaId: peca.Id), default);

        Assert.True(r.Ok);
        Assert.Equal("Pastilha de freio dianteira", r.Pedido!.Description);
        Assert.Equal(peca.Id, r.Pedido.PartId);
    }

    [Fact]
    public async Task Repetir_o_mesmo_status_e_idempotente_e_atualiza_so_a_nota()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var pedido = await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico", Descricao: "Filtro"), default);

        var r = await s.Pedidos.AtualizarAsync(new AtualizacaoDePedido(
            banco.TenantId, pedido.Pedido!.Id, PartRequestStatus.Requested, banco.EstoquistaId, UserRole.Stock,
            Nota: "chega amanhã"), default);

        Assert.True(r.Ok);
        Assert.Equal("chega amanhã", r.Pedido!.SupplierNote);
        Assert.Equal(PartRequestStatus.Requested, r.Pedido.Status);
    }

    [Theory]
    [InlineData(PartRequestStatus.Requested, PartRequestStatus.Picked, true)]
    [InlineData(PartRequestStatus.Requested, PartRequestStatus.Delivered, true)]
    [InlineData(PartRequestStatus.Picked, PartRequestStatus.Delivered, true)]
    [InlineData(PartRequestStatus.Delivered, PartRequestStatus.Picked, false)]
    [InlineData(PartRequestStatus.Cancelled, PartRequestStatus.Requested, false)]
    [InlineData(PartRequestStatus.Picked, PartRequestStatus.Requested, false)]
    public void Ciclo_do_pedido_so_anda_para_frente(PartRequestStatus de, PartRequestStatus para, bool permitido)
    {
        Assert.Equal(permitido, PartRequestService.PodeIr(de, para));
    }

    [Fact]
    public async Task Fila_do_estoquista_traz_bloqueantes_primeiro()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico", Descricao: "Normal 1"), default);
        await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico",
            Descricao: "Carro parado", Urgencia: PartRequestUrgency.Blocking), default);

        var fila = await s.Pedidos.FilaAsync(banco.TenantId, null, null, 50, default);

        Assert.Equal(2, fila.Count);
        Assert.Equal("Carro parado", fila[0].Description);
    }

    [Fact]
    public async Task Resumo_por_OS_conta_abertos_e_bloqueantes()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var normal = await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico", Descricao: "Normal"), default);
        await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico",
            Descricao: "Bloqueante", Urgencia: PartRequestUrgency.Blocking), default);
        await s.Pedidos.AtualizarAsync(new AtualizacaoDePedido(
            banco.TenantId, normal.Pedido!.Id, PartRequestStatus.Delivered, banco.EstoquistaId, UserRole.Stock), default);

        var resumo = await s.Pedidos.ResumoPorOsAsync(banco.TenantId, [os.Id], default);

        Assert.Equal(1, resumo[os.Id].Abertos);
        Assert.Equal(1, resumo[os.Id].Bloqueantes);
        Assert.Equal(2, resumo[os.Id].Total);
    }

    [Fact]
    public async Task Estoque_pendura_os_proprios_ids_sem_escrever_na_entidade()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var pedido = await s.Pedidos.CriarAsync(new NovoPedidoDePeca(
            banco.TenantId, os.Id, banco.MecanicoId, UserRole.Mechanic, "Mecânico", Descricao: "Correia"), default);

        var movimento = Guid.CreateVersion7();
        var ok = await s.Pedidos.VincularEstoqueAsync(banco.TenantId, pedido.Pedido!.Id, movimento, null,
            new DateOnly(2026, 12, 10), "reservado", default);

        Assert.True(ok);
        var atual = await s.Pedidos.ObterAsync(banco.TenantId, pedido.Pedido.Id, default);
        Assert.Equal(movimento, atual!.StockMovementId);
        Assert.Equal(new DateOnly(2026, 12, 10), atual.ExpectedAt);
        Assert.Equal("reservado", atual.SupplierNote);
        // Vincular não muda status nem dispara evento.
        Assert.Equal(PartRequestStatus.Requested, atual.Status);
    }
}
