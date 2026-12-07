using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Stock;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Estoque;

/// <summary>
/// Pedido de compra e, principalmente, o RECEBIMENTO (EST-03): entrada com o custo da NOTA, status do
/// pedido e destrava do <c>PartRequest</c> com T25 — tudo numa transação.
///
/// O caso que dá mais trabalho e é o que mais acontece na oficina: o fornecedor manda metade, com
/// preço diferente do combinado. Três coisas têm de sair certas de uma vez: o custo médio da peça, o
/// status do pedido de compra e o pedido de peça do pátio (que só destrava quando a linha dele
/// chegou inteira).
/// </summary>
public class PurchaseServiceTests
{
    private static DateOnly Daqui(int dias) => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(dias);

    [Fact]
    public async Task Criar_numera_calcula_total_e_nasce_rascunho()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "C-1", custoMedio: 50m);

        var r = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
        [
            new ItemDeCompra(peca.Id, null, 3m, 50.00m),
            new ItemDeCompra(null, "Retentor do câmbio desse Gol", 1m, 29.90m),
        ], Daqui(2), AtorId: banco.EstoquistaId, AtorNome: "Estoquista Teste"), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        var compra = r.Compra!;
        Assert.Equal(1, compra.Number);
        Assert.Equal(PurchaseOrderStatus.Draft, compra.Status);
        Assert.Equal(179.90m, compra.Total);     // 3×50 + 1×29,90
        Assert.Equal(2, compra.Items.Count);
        // Item sem descrição herda o nome da peça do catálogo.
        Assert.Equal(peca.Name, compra.Items.First(i => i.PartId == peca.Id).Description);
    }

    [Fact]
    public async Task Criar_recusa_fornecedor_inexistente_inativo_e_pedido_vazio()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "C-VAL", custoMedio: 10m);

        var semItens = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId, [],
            AtorId: banco.EstoquistaId), default);
        Assert.False(semItens.Ok);

        var semFornecedor = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, Guid.CreateVersion7(),
            [new ItemDeCompra(peca.Id, null, 1m, 10m)], AtorId: banco.EstoquistaId), default);
        Assert.False(semFornecedor.Ok);
        Assert.True(semFornecedor.Erro!.NaoEncontrado);

        // Fornecedor inativo: a mensagem diz o que fazer, em vez de só recusar.
        var fornecedor = await db.Suppliers.IgnoreQueryFilters().FirstAsync(f => f.Id == banco.FornecedorId);
        fornecedor.IsActive = false;
        await db.SaveChangesAsync();

        var inativo = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 1m, 10m)], AtorId: banco.EstoquistaId), default);
        Assert.False(inativo.Ok);
        Assert.Contains("inativo", inativo.Erro!.Mensagem);
    }

    [Fact]
    public async Task Enviar_e_idempotente_e_fecha_a_edicao_de_itens()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "C-ENV", custoMedio: 10m);

        var criada = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 2m, 10m)], Daqui(3), AtorId: banco.EstoquistaId), default);
        var id = criada.Compra!.Id;

        var primeiro = await s.Compras.EnviarAsync(new AcaoNaCompra(banco.TenantId, id, banco.EstoquistaId, UserRole.Stock), default);
        Assert.True(primeiro.Ok, primeiro.Erro?.Mensagem);
        Assert.Equal(PurchaseOrderStatus.Sent, primeiro.Compra!.Status);
        Assert.NotNull(primeiro.Compra.SentAt);

        // Dois toques no botão não viram dois envios.
        var segundo = await s.Compras.EnviarAsync(new AcaoNaCompra(banco.TenantId, id, banco.EstoquistaId, UserRole.Stock), default);
        Assert.True(segundo.Ok);

        // Pedido já com o fornecedor não muda de item sozinho.
        var edicao = await s.Compras.AtualizarAsync(id, new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 99m, 10m)], AtorId: banco.EstoquistaId), default);
        Assert.False(edicao.Ok);
        Assert.NotNull(edicao.Erro!.Conflito);
    }

    [Fact]
    public async Task Receber_tudo_lanca_entrada_recalcula_custo_medio_e_fecha_o_pedido()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        // 10 na prateleira a 20,00; chegam 10 a 30,00 → custo médio 25,00.
        var peca = await banco.CriarPecaAsync(db, "C-REC", saldo: 10m, custoMedio: 20.00m);

        var criada = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 10m, 30.00m)], Daqui(1), AtorId: banco.EstoquistaId), default);
        var compra = criada.Compra!;
        var item = compra.Items[0];

        var r = await s.Compras.ReceberAsync(new Recebimento(banco.TenantId, compra.Id,
            [new ItemRecebido(item.Id, 10m)], banco.EstoquistaId, UserRole.Stock, "Estoquista Teste"), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(PurchaseOrderStatus.Received, r.Compra!.Status);
        Assert.NotNull(r.Compra.ReceivedAt);
        Assert.Equal(100m, PurchaseService.PercentRecebido(r.Compra));

        var gravada = await banco.RecarregarAsync(peca.Id);
        Assert.Equal(20m, gravada.StockQuantity);
        Assert.Equal(25.00m, gravada.AverageCost);

        var movimento = Assert.Single(await banco.MovimentosAsync(peca.Id));
        Assert.Equal(StockMovementType.In, movimento.Type);
        Assert.Equal(30.00m, movimento.UnitCost);
        Assert.Equal(compra.Id, movimento.PurchaseOrderId);
        Assert.Contains($"Compra #{compra.Number}", movimento.Reason);
    }

    [Fact]
    public async Task Recebimento_parcial_deixa_o_pedido_em_recebido_em_parte()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "C-PARC", saldo: 0m, custoMedio: null);

        var criada = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 10m, 15.00m)], Daqui(1), AtorId: banco.EstoquistaId), default);
        var compra = criada.Compra!;
        var item = compra.Items[0];

        var primeira = await s.Compras.ReceberAsync(new Recebimento(banco.TenantId, compra.Id,
            [new ItemRecebido(item.Id, 4m)], banco.EstoquistaId, UserRole.Stock), default);

        Assert.True(primeira.Ok, primeira.Erro?.Mensagem);
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, primeira.Compra!.Status);
        Assert.Null(primeira.Compra.ReceivedAt);
        Assert.Equal(40m, PurchaseService.PercentRecebido(primeira.Compra));
        Assert.Equal(4m, (await banco.RecarregarAsync(peca.Id)).StockQuantity);

        // O resto chega depois, mais caro: o custo médio pondera as duas chegadas.
        var segunda = await s.Compras.ReceberAsync(new Recebimento(banco.TenantId, compra.Id,
            [new ItemRecebido(item.Id, 6m, 20.00m)], banco.EstoquistaId, UserRole.Stock), default);

        Assert.True(segunda.Ok, segunda.Erro?.Mensagem);
        Assert.Equal(PurchaseOrderStatus.Received, segunda.Compra!.Status);

        var gravada = await banco.RecarregarAsync(peca.Id);
        Assert.Equal(10m, gravada.StockQuantity);
        Assert.Equal(18.00m, gravada.AverageCost);   // (4×15 + 6×20) ÷ 10
    }

    [Fact]
    public async Task Custo_da_nota_prevalece_sobre_o_custo_do_pedido()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "C-NOTA", saldo: 0m);

        var criada = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 5m, 100.00m)], Daqui(1), AtorId: banco.EstoquistaId), default);
        var compra = criada.Compra!;

        // O fornecedor cobrou 120: é ESTE número que tem de entrar no custo médio, senão a margem
        // da peça fica mentindo para sempre.
        var r = await s.Compras.ReceberAsync(new Recebimento(banco.TenantId, compra.Id,
            [new ItemRecebido(compra.Items[0].Id, 5m, 120.00m)], banco.EstoquistaId, UserRole.Stock), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(120.00m, (await banco.RecarregarAsync(peca.Id)).AverageCost);
        // E o pedido passa a valer o que foi pago.
        Assert.Equal(600.00m, r.Compra!.Total);
    }

    [Fact]
    public async Task Receber_item_ligado_a_pedido_de_peca_destrava_a_os_com_T25()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "C-T25", saldo: 0m);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);

        // Pedido bloqueante sem saldo: a OS para em WaitingParts e o estoque compra.
        var pedido = await banco.CriarPedidoAsync(s, os, peca, 2m, PartRequestUrgency.Blocking);
        Assert.Equal(ServiceOrderStatus.WaitingParts,
            (await db.ServiceOrders.IgnoreQueryFilters().AsNoTracking().FirstAsync(o => o.Id == os.Id)).Status);

        var criada = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 2m, 80.00m, pedido.Id)], Daqui(1), os.Id,
            AtorId: banco.EstoquistaId), default);
        Assert.True(criada.Ok, criada.Erro?.Mensagem);

        // A previsão do pedido de compra chegou ao pedido de peça (VincularEstoqueAsync).
        await using (var leitura = banco.NovoLeitor())
        {
            var vinculado = await leitura.PartRequests.IgnoreQueryFilters().AsNoTracking().FirstAsync(p => p.Id == pedido.Id);
            Assert.Equal(criada.Compra!.Items[0].Id, vinculado.PurchaseOrderItemId);
            Assert.Equal(Daqui(1), vinculado.ExpectedAt);
            Assert.Equal(PartRequestStatus.Requested, vinculado.Status);   // criar compra NÃO muda status
        }

        await s.Compras.EnviarAsync(new AcaoNaCompra(banco.TenantId, criada.Compra!.Id, banco.EstoquistaId, UserRole.Stock), default);
        s.Despachante.Eventos.Clear();

        var r = await s.Compras.ReceberAsync(new Recebimento(banco.TenantId, criada.Compra.Id,
            [new ItemRecebido(criada.Compra.Items[0].Id, 2m)], banco.EstoquistaId, UserRole.Stock, "Estoquista Teste"), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(1, r.PedidosDestravados);
        Assert.Contains("T25", r.Transicoes);

        // Entrou e saiu: a peça chegou e foi direto para o carro.
        var gravada = await banco.RecarregarAsync(peca.Id);
        Assert.Equal(0m, gravada.StockQuantity);
        Assert.Equal(0m, gravada.ReservedQuantity);
        Assert.Equal(80.00m, gravada.AverageCost);

        var movimentos = await banco.MovimentosAsync(peca.Id);
        Assert.Equal(2, movimentos.Count);
        Assert.Equal(StockMovementType.In, movimentos[0].Type);
        Assert.Equal(StockMovementType.Out, movimentos[1].Type);

        await using var final = banco.NovoLeitor();
        var atualizada = await final.ServiceOrders.IgnoreQueryFilters().AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.InProgress, atualizada.Status);
        var entregue = await final.PartRequests.IgnoreQueryFilters().AsNoTracking().FirstAsync(p => p.Id == pedido.Id);
        Assert.Equal(PartRequestStatus.Delivered, entregue.Status);
        Assert.Contains("service_order.parts_received", s.Despachante.Chaves);
    }

    [Fact]
    public async Task Recebimento_parcial_de_item_ligado_a_pedido_nao_destrava_a_os()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "C-METADE", saldo: 0m);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var pedido = await banco.CriarPedidoAsync(s, os, peca, 4m, PartRequestUrgency.Blocking);

        var criada = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 4m, 25.00m, pedido.Id)], Daqui(1), os.Id,
            AtorId: banco.EstoquistaId), default);

        var r = await s.Compras.ReceberAsync(new Recebimento(banco.TenantId, criada.Compra!.Id,
            [new ItemRecebido(criada.Compra.Items[0].Id, 2m)], banco.EstoquistaId, UserRole.Stock), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        // Metade da peça não executa o serviço: a OS continua parada e o mecânico não é avisado.
        Assert.Equal(0, r.PedidosDestravados);
        Assert.Equal(2m, (await banco.RecarregarAsync(peca.Id)).StockQuantity);

        await using var leitura = banco.NovoLeitor();
        var atualizada = await leitura.ServiceOrders.IgnoreQueryFilters().AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.WaitingParts, atualizada.Status);
    }

    [Fact]
    public async Task Item_sem_peca_do_catalogo_e_recebido_sem_gerar_movimento()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var criada = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(null, "Usinagem do cabeçote", 1m, 450.00m)], Daqui(5), AtorId: banco.EstoquistaId), default);

        var r = await s.Compras.ReceberAsync(new Recebimento(banco.TenantId, criada.Compra!.Id,
            [new ItemRecebido(criada.Compra.Items[0].Id, 1m)], banco.EstoquistaId, UserRole.Stock), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(PurchaseOrderStatus.Received, r.Compra!.Status);
        // Sem peça não há saldo onde lançar: a chegada vale, o movimento não existe.
        Assert.Empty(r.Movimentos);
    }

    [Fact]
    public async Task Receber_nada_e_recusado_e_nao_muda_o_pedido()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "C-ZERO", saldo: 0m);

        var criada = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 2m, 10m)], Daqui(1), AtorId: banco.EstoquistaId), default);

        var r = await s.Compras.ReceberAsync(new Recebimento(banco.TenantId, criada.Compra!.Id,
            [new ItemRecebido(criada.Compra.Items[0].Id, 0m)], banco.EstoquistaId, UserRole.Stock), default);

        Assert.False(r.Ok);
        Assert.Equal(EstoqueErro.Codigos.Validacao, r.Erro!.Code);

        await using var leitura = banco.NovoLeitor();
        var compra = await leitura.PurchaseOrders.IgnoreQueryFilters().AsNoTracking().FirstAsync(c => c.Id == criada.Compra.Id);
        Assert.Equal(PurchaseOrderStatus.Draft, compra.Status);
    }

    [Fact]
    public async Task Cancelar_vale_antes_de_receber_e_nao_depois()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "C-CANC", saldo: 0m);

        var paraCancelar = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 1m, 10m)], Daqui(1), AtorId: banco.EstoquistaId), default);

        var cancelada = await s.Compras.CancelarAsync(new AcaoNaCompra(banco.TenantId, paraCancelar.Compra!.Id,
            banco.EstoquistaId, UserRole.Stock, Motivo: "Achei mais barato em outro"), default);
        Assert.True(cancelada.Ok, cancelada.Erro?.Mensagem);
        Assert.Equal(PurchaseOrderStatus.Cancelled, cancelada.Compra!.Status);
        Assert.Equal("Achei mais barato em outro", cancelada.Compra.CancelReason);

        // Idempotente.
        Assert.True((await s.Compras.CancelarAsync(new AcaoNaCompra(banco.TenantId, paraCancelar.Compra.Id,
            banco.EstoquistaId, UserRole.Stock), default)).Ok);

        // Já recebida em parte: cancelar apagaria uma entrada que existe de verdade.
        var recebida = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 4m, 10m)], Daqui(1), AtorId: banco.EstoquistaId), default);
        await s.Compras.ReceberAsync(new Recebimento(banco.TenantId, recebida.Compra!.Id,
            [new ItemRecebido(recebida.Compra.Items[0].Id, 1m)], banco.EstoquistaId, UserRole.Stock), default);

        var recusada = await s.Compras.CancelarAsync(new AcaoNaCompra(banco.TenantId, recebida.Compra.Id,
            banco.EstoquistaId, UserRole.Stock, Motivo: "Desisti"), default);
        Assert.False(recusada.Ok);
        Assert.NotNull(recusada.Erro!.Conflito);
    }

    [Fact]
    public async Task Receber_em_compra_cancelada_e_recusado()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "C-MORTA", saldo: 0m);

        var criada = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 1m, 10m)], Daqui(1), AtorId: banco.EstoquistaId), default);
        await s.Compras.CancelarAsync(new AcaoNaCompra(banco.TenantId, criada.Compra!.Id, banco.EstoquistaId, UserRole.Stock), default);

        var r = await s.Compras.ReceberAsync(new Recebimento(banco.TenantId, criada.Compra.Id,
            [new ItemRecebido(criada.Compra.Items[0].Id, 1m)], banco.EstoquistaId, UserRole.Stock), default);

        Assert.False(r.Ok);
        Assert.Equal(0m, (await banco.RecarregarAsync(peca.Id)).StockQuantity);
    }

    [Fact]
    public async Task Rascunho_tem_itens_substituidos_na_edicao_e_total_recalculado()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var a = await banco.CriarPecaAsync(db, "C-EDIT-A", custoMedio: 10m);
        var b = await banco.CriarPecaAsync(db, "C-EDIT-B", custoMedio: 20m);

        var criada = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(a.Id, null, 1m, 10m)], Daqui(1), AtorId: banco.EstoquistaId), default);

        var editada = await s.Compras.AtualizarAsync(criada.Compra!.Id, new NovaCompra(banco.TenantId, banco.FornecedorId,
        [
            new ItemDeCompra(a.Id, null, 2m, 11m),
            new ItemDeCompra(b.Id, null, 3m, 21m),
        ], Daqui(4), AtorId: banco.EstoquistaId), default);

        Assert.True(editada.Ok, editada.Erro?.Mensagem);
        Assert.Equal(2, editada.Compra!.Items.Count);
        Assert.Equal(85.00m, editada.Compra.Total);     // 2×11 + 3×21
        Assert.Equal(Daqui(4), editada.Compra.ExpectedAt);

        await using var leitura = banco.NovoLeitor();
        var itens = await leitura.PurchaseOrderItems.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.PurchaseOrderId == criada.Compra.Id).CountAsync();
        Assert.Equal(2, itens);
    }

    [Fact]
    public async Task Listar_resume_abertas_atrasadas_e_total_em_aberto()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "C-LIST", custoMedio: 10m);

        var atrasada = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 1m, 100m)], Daqui(-2), AtorId: banco.EstoquistaId), default);
        await s.Compras.EnviarAsync(new AcaoNaCompra(banco.TenantId, atrasada.Compra!.Id, banco.EstoquistaId, UserRole.Stock), default);

        await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 1m, 50m)], Daqui(3), AtorId: banco.EstoquistaId), default);

        var pagina = await s.Compras.ListarAsync(banco.TenantId, null, null, null, null, 0, 20, default);

        Assert.Equal(2, pagina.Total);
        Assert.Equal(2, pagina.Resumo.Abertas);
        Assert.Equal(1, pagina.Resumo.Atrasadas);
        Assert.Equal(150m, pagina.Resumo.TotalAberto);
        Assert.All(pagina.Itens, i => Assert.Equal("Auto Peças Maré", i.Fornecedor));

        // Filtro por status.
        var enviadas = await s.Compras.ListarAsync(banco.TenantId, PurchaseOrderStatus.Sent, null, null, null, 0, 20, default);
        Assert.Equal(1, enviadas.Total);

        // Busca pelo número do pedido.
        var porNumero = await s.Compras.ListarAsync(banco.TenantId, null, null, null,
            atrasada.Compra.Number.ToString(), 0, 20, default);
        Assert.Equal(1, porNumero.Total);
    }

    [Fact]
    public async Task Sem_o_modulo_patio_o_recebimento_e_so_entrada_de_estoque()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.MontarSemPatio(db);
        var peca = await banco.CriarPecaAsync(db, "C-SOZINHO", saldo: 0m);

        var criada = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 3m, 40.00m, Guid.CreateVersion7())], Daqui(1),
            AtorId: banco.EstoquistaId), default);
        Assert.True(criada.Ok, criada.Erro?.Mensagem);

        var r = await s.Compras.ReceberAsync(new Recebimento(banco.TenantId, criada.Compra!.Id,
            [new ItemRecebido(criada.Compra.Items[0].Id, 3m)], banco.EstoquistaId, UserRole.Stock), default);

        // A entrada acontece; não há pedido de peça para destravar, e isso não é erro.
        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(0, r.PedidosDestravados);
        Assert.Equal(3m, (await banco.RecarregarAsync(peca.Id)).StockQuantity);
        Assert.Equal(40.00m, (await banco.RecarregarAsync(peca.Id)).AverageCost);
    }
}
