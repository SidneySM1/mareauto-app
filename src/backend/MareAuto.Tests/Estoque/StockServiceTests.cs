using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Stock;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Estoque;

/// <summary>
/// Movimento, reserva e baixa (EST-01, EST-04, EST-05) contra o <c>AppDbContext</c> real em SQLite.
///
/// O que estes testes protegem, em ordem de dinheiro perdido: o custo médio gravado na peça, a
/// consistência entre saldo e histórico (<c>BalanceAfter</c>), o guard de <c>estoque_com_reservas</c>
/// e o fato de o estoque NUNCA escrever <c>PartRequest.Status</c> por fora do módulo <c>execucao</c>.
/// </summary>
public class StockServiceTests
{
    private const string Motivo = "Teste";

    [Fact]
    public async Task Entrada_soma_saldo_grava_movimento_e_recalcula_custo_medio()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "OL-5W30", saldo: 10m, custoMedio: 20.00m);

        var r = await s.Estoque.MovimentarAsync(new NovoMovimento(
            banco.TenantId, peca.Id, StockMovementType.In, 10m, Motivo, 30.00m, banco.EstoquistaId), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);

        var gravada = await banco.RecarregarAsync(peca.Id);
        Assert.Equal(20m, gravada.StockQuantity);
        Assert.Equal(25.00m, gravada.AverageCost);   // (10×20 + 10×30) ÷ 20

        var movimentos = await banco.MovimentosAsync(peca.Id);
        var movimento = Assert.Single(movimentos);
        Assert.Equal(StockMovementType.In, movimento.Type);
        Assert.Equal(10m, movimento.Quantity);
        Assert.Equal(30.00m, movimento.UnitCost);
        // BalanceAfter é o saldo NAQUELE instante: é com ele que a conferência acha onde a conta descolou.
        Assert.Equal(20m, movimento.BalanceAfter);
        Assert.Equal(0m, movimento.ReservedAfter);
        Assert.Equal(banco.EstoquistaId, movimento.ActorId);
    }

    [Fact]
    public async Task Baixa_subtrai_saldo_e_nao_mexe_no_custo_medio()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "PF-CIVIC", saldo: 4m, custoMedio: 118.00m);

        var r = await s.Estoque.MovimentarAsync(new NovoMovimento(
            banco.TenantId, peca.Id, StockMovementType.Out, 1m, Motivo, AtorId: banco.EstoquistaId), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);

        var gravada = await banco.RecarregarAsync(peca.Id);
        Assert.Equal(3m, gravada.StockQuantity);
        Assert.Equal(118.00m, gravada.AverageCost);

        // A baixa registra o custo médio VIGENTE: é quanto a peça valia quando saiu.
        var movimento = Assert.Single(await banco.MovimentosAsync(peca.Id));
        Assert.Equal(-1m, movimento.Quantity);
        Assert.Equal(118.00m, movimento.UnitCost);
    }

    [Fact]
    public async Task Devolucao_volta_ao_saldo_sem_ponderar_o_custo_de_novo()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "OL-DEV", saldo: 20m, custoMedio: 25.00m, unidade: "L");

        var baixa = await s.Estoque.MovimentarAsync(new NovoMovimento(
            banco.TenantId, peca.Id, StockMovementType.Out, 4m, Motivo, AtorId: banco.EstoquistaId), default);
        Assert.True(baixa.Ok, baixa.Erro?.Mensagem);

        var devolucao = await s.Estoque.MovimentarAsync(new NovoMovimento(
            banco.TenantId, peca.Id, StockMovementType.Return, 1m, "Sobra devolvida", 99.00m, banco.EstoquistaId), default);
        Assert.True(devolucao.Ok, devolucao.Erro?.Mensagem);

        var gravada = await banco.RecarregarAsync(peca.Id);
        Assert.Equal(17m, gravada.StockQuantity);
        // O 99,00 informado na devolução NÃO entra no custo médio: a peça volta pelo custo com que
        // saiu, senão a compra seria contada duas vezes.
        Assert.Equal(25.00m, gravada.AverageCost);
    }

    [Fact]
    public async Task Baixa_maior_que_o_saldo_e_recusada_com_mensagem_que_diz_o_que_fazer()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "BAT-60", saldo: 1m, custoMedio: 389.00m);

        var r = await s.Estoque.MovimentarAsync(new NovoMovimento(
            banco.TenantId, peca.Id, StockMovementType.Out, 2m, Motivo, AtorId: banco.EstoquistaId), default);

        Assert.False(r.Ok);
        Assert.Equal(EstoqueErro.Codigos.OperacaoInvalida, r.Erro!.Code);
        Assert.Contains("Lance a entrada", r.Erro.Mensagem);

        // E nada foi gravado: o saldo continua o que era.
        Assert.Equal(1m, (await banco.RecarregarAsync(peca.Id)).StockQuantity);
        Assert.Empty(await banco.MovimentosAsync(peca.Id));
    }

    [Fact]
    public async Task Ajuste_que_derruba_o_saldo_abaixo_do_reservado_da_estoque_com_reservas()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        // 5 na prateleira, 3 prometidos a uma OS aberta.
        var peca = await banco.CriarPecaAsync(db, "PF-RESERVA", saldo: 5m, custoMedio: 100m, reservado: 3m);

        var r = await s.Estoque.MovimentarAsync(new NovoMovimento(
            banco.TenantId, peca.Id, StockMovementType.Adjustment, -4m, "Contagem", AtorId: banco.EstoquistaId), default);

        Assert.False(r.Ok);
        Assert.Equal(EstoqueErro.Codigos.EstoqueComReservas, r.Erro!.Code);
        Assert.True(r.Erro.EhConflito);
        Assert.Equal(5m, (await banco.RecarregarAsync(peca.Id)).StockQuantity);
    }

    [Fact]
    public async Task Reserva_e_liberacao_mexem_no_reservado_e_nao_no_saldo_fisico()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "FO-GOL", saldo: 9m, custoMedio: 14.50m);

        var reserva = await s.Estoque.AplicarAsync(new Lancamento(
            banco.TenantId, peca.Id, StockMovementType.Reservation, 2m), default);
        Assert.True(reserva.Ok, reserva.Erro?.Mensagem);

        Assert.Equal(9m, reserva.Peca!.StockQuantity);
        Assert.Equal(2m, reserva.Peca.ReservedQuantity);
        Assert.Equal(7m, reserva.Peca.SaldoDisponivel);
        Assert.Equal(9m, reserva.Movimento!.BalanceAfter);
        Assert.Equal(2m, reserva.Movimento.ReservedAfter);

        var liberacao = await s.Estoque.AplicarAsync(new Lancamento(
            banco.TenantId, peca.Id, StockMovementType.ReservationRelease, 2m), default);
        Assert.True(liberacao.Ok, liberacao.Erro?.Mensagem);
        Assert.Equal(0m, liberacao.Peca!.ReservedQuantity);
        Assert.Equal(9m, liberacao.Peca.StockQuantity);
    }

    [Fact]
    public async Task Reserva_sem_disponivel_e_recusada_e_manda_comprar()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "CORREIA", saldo: 1m, custoMedio: 86m);

        var r = await s.Estoque.AplicarAsync(new Lancamento(
            banco.TenantId, peca.Id, StockMovementType.Reservation, 2m), default);

        Assert.False(r.Ok);
        Assert.Contains("pedido de compra", r.Erro!.Mensagem);
    }

    [Fact]
    public async Task Movimento_manual_exige_motivo_e_recusa_tipo_de_reserva()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "VELA", saldo: 5m, custoMedio: 164m);

        var semMotivo = await s.Estoque.MovimentarAsync(new NovoMovimento(
            banco.TenantId, peca.Id, StockMovementType.In, 1m, "  ", 160m, banco.EstoquistaId), default);
        Assert.False(semMotivo.Ok);
        Assert.Equal(EstoqueErro.Codigos.Validacao, semMotivo.Erro!.Code);

        // Reserva nasce de pedido de peça, nunca de digitação.
        var reservaNaMao = await s.Estoque.MovimentarAsync(new NovoMovimento(
            banco.TenantId, peca.Id, StockMovementType.Reservation, 1m, Motivo, AtorId: banco.EstoquistaId), default);
        Assert.False(reservaNaMao.Ok);
        Assert.Equal(EstoqueErro.Codigos.OperacaoInvalida, reservaNaMao.Erro!.Code);
    }

    [Fact]
    public async Task Movimento_avisa_quando_deixa_a_peca_abaixo_do_minimo()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "FLUIDO", saldo: 5m, custoMedio: 19.90m, minimo: 4m);

        var r = await s.Estoque.MovimentarAsync(new NovoMovimento(
            banco.TenantId, peca.Id, StockMovementType.Out, 2m, Motivo, AtorId: banco.EstoquistaId), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        // A tela avisa na hora; o job de `stock.below_minimum` é a rede de segurança diária.
        Assert.True(r.AbaixoDoMinimo);
    }

    // ───────────────────────── inventário (EST-05) ─────────────────────────

    [Fact]
    public async Task Inventario_lanca_ajuste_so_onde_ha_diferenca()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var certa = await banco.CriarPecaAsync(db, "INV-OK", saldo: 10m, custoMedio: 10m);
        var sobrando = await banco.CriarPecaAsync(db, "INV-MAIS", saldo: 10m, custoMedio: 10m);
        var faltando = await banco.CriarPecaAsync(db, "INV-MENOS", saldo: 10m, custoMedio: 10m);

        var r = await s.Estoque.InventariarAsync(new Inventario(banco.TenantId,
        [
            new ContagemDePeca(certa.Id, 10m),
            new ContagemDePeca(sobrando.Id, 12m),
            new ContagemDePeca(faltando.Id, 7m),
        ], banco.EstoquistaId, "Estoquista Teste"), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(2, r.Ajustadas);
        Assert.Equal(1, r.SemDiferenca);

        Assert.Equal(10m, (await banco.RecarregarAsync(certa.Id)).StockQuantity);
        Assert.Equal(12m, (await banco.RecarregarAsync(sobrando.Id)).StockQuantity);
        Assert.Equal(7m, (await banco.RecarregarAsync(faltando.Id)).StockQuantity);

        // Peça sem diferença NÃO gera movimento: inventário que lança zero esconde o que mudou.
        Assert.Empty(await banco.MovimentosAsync(certa.Id));

        // E o ajuste não toca no custo médio (ninguém sabe a que preço a peça "apareceu").
        Assert.Equal(10m, (await banco.RecarregarAsync(sobrando.Id)).AverageCost);
    }

    [Fact]
    public async Task Inventario_com_peca_repetida_e_recusado_inteiro()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "INV-DUP", saldo: 10m, custoMedio: 10m);

        var r = await s.Estoque.InventariarAsync(new Inventario(banco.TenantId,
            [new ContagemDePeca(peca.Id, 9m), new ContagemDePeca(peca.Id, 8m)],
            banco.EstoquistaId), default);

        Assert.False(r.Ok);
        Assert.Equal(EstoqueErro.Codigos.Validacao, r.Erro!.Code);
        Assert.Equal(10m, (await banco.RecarregarAsync(peca.Id)).StockQuantity);
    }

    // ───────────────────────── pedido de peça do pátio (EST-04) ─────────────────────────

    [Fact]
    public async Task Separar_reserva_a_peca_e_move_o_pedido_para_separada_pelo_patio()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "PF-SEP", saldo: 4m, custoMedio: 118m);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var pedido = await banco.CriarPedidoAsync(s, os, peca, 2m);

        var r = await s.Estoque.SepararPedidoAsync(new AcaoNoPedido(
            banco.TenantId, pedido.Id, banco.EstoquistaId, UserRole.Stock, "Estoquista Teste"), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        // O status foi mudado pelo IPartRequestService, não por nós.
        Assert.Equal(PartRequestStatus.Picked, r.Pedido!.Status);

        var gravada = await banco.RecarregarAsync(peca.Id);
        Assert.Equal(4m, gravada.StockQuantity);    // nada saiu da prateleira ainda
        Assert.Equal(2m, gravada.ReservedQuantity);

        var reserva = Assert.Single(await banco.MovimentosAsync(peca.Id));
        Assert.Equal(StockMovementType.Reservation, reserva.Type);
        Assert.Equal(pedido.Id, reserva.PartRequestId);
        Assert.Equal(os.Id, reserva.ServiceOrderId);

        // E o movimento ficou pendurado no pedido (VincularEstoqueAsync, sem mexer em status).
        await using var leitura = banco.NovoLeitor();
        var recarregado = await leitura.PartRequests.IgnoreQueryFilters().AsNoTracking()
            .FirstAsync(p => p.Id == pedido.Id);
        Assert.Equal(reserva.Id, recarregado.StockMovementId);
    }

    [Fact]
    public async Task Entregar_libera_a_reserva_da_baixa_e_destrava_a_os_com_T25()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "PF-ENT", saldo: 4m, custoMedio: 118m);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);

        // Pedido BLOQUEANTE: leva a OS a WaitingParts (T20/T22) — é o estado que T25 desfaz.
        var pedido = await banco.CriarPedidoAsync(s, os, peca, 1m, PartRequestUrgency.Blocking);
        Assert.Equal(ServiceOrderStatus.WaitingParts,
            (await db.ServiceOrders.IgnoreQueryFilters().AsNoTracking().FirstAsync(o => o.Id == os.Id)).Status);

        var separou = await s.Estoque.SepararPedidoAsync(new AcaoNoPedido(
            banco.TenantId, pedido.Id, banco.EstoquistaId, UserRole.Stock, "Estoquista Teste"), default);
        Assert.True(separou.Ok, separou.Erro?.Mensagem);

        s.Despachante.Eventos.Clear();

        var r = await s.Estoque.EntregarPedidoAsync(new AcaoNoPedido(
            banco.TenantId, pedido.Id, banco.EstoquistaId, UserRole.Stock, "Estoquista Teste"), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(PartRequestStatus.Delivered, r.Pedido!.Status);
        // T25 aplicada pelo módulo `execucao` — o estoque nunca escreve status nem transição.
        Assert.Equal("T25", r.Transicao);

        var gravada = await banco.RecarregarAsync(peca.Id);
        Assert.Equal(3m, gravada.StockQuantity);
        Assert.Equal(0m, gravada.ReservedQuantity);   // a reserva foi liberada ANTES da baixa
        Assert.Equal(118m, gravada.AverageCost);

        var movimentos = await banco.MovimentosAsync(peca.Id);
        Assert.Equal(3, movimentos.Count);
        Assert.Equal(StockMovementType.Reservation, movimentos[0].Type);
        Assert.Equal(StockMovementType.ReservationRelease, movimentos[1].Type);
        Assert.Equal(StockMovementType.Out, movimentos[2].Type);
        Assert.Equal(118m, movimentos[2].UnitCost);

        // A OS voltou a executar e o mecânico foi avisado.
        await using var leitura = banco.NovoLeitor();
        var atualizada = await leitura.ServiceOrders.IgnoreQueryFilters().AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.InProgress, atualizada.Status);
        Assert.Contains("service_order.parts_received", s.Despachante.Chaves);
    }

    [Fact]
    public async Task Entregar_sem_passar_por_separar_tambem_da_baixa()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "FO-DIRETO", saldo: 9m, custoMedio: 14.50m);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var pedido = await banco.CriarPedidoAsync(s, os, peca, 1m);

        var r = await s.Estoque.EntregarPedidoAsync(new AcaoNoPedido(
            banco.TenantId, pedido.Id, banco.EstoquistaId, UserRole.Stock, "Estoquista Teste"), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(8m, (await banco.RecarregarAsync(peca.Id)).StockQuantity);
        var movimento = Assert.Single(await banco.MovimentosAsync(peca.Id));
        Assert.Equal(StockMovementType.Out, movimento.Type);
    }

    [Fact]
    public async Task Cancelar_libera_a_reserva_e_nao_retoma_a_os()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "PF-CANC", saldo: 4m, custoMedio: 118m);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var pedido = await banco.CriarPedidoAsync(s, os, peca, 1m, PartRequestUrgency.Blocking);

        var separou = await s.Estoque.SepararPedidoAsync(new AcaoNoPedido(
            banco.TenantId, pedido.Id, banco.EstoquistaId, UserRole.Stock), default);
        Assert.True(separou.Ok, separou.Erro?.Mensagem);

        var r = await s.Estoque.CancelarPedidoAsync(new AcaoNoPedido(
            banco.TenantId, pedido.Id, banco.EstoquistaId, UserRole.Stock, Nota: "Fornecedor sem a peça"), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(PartRequestStatus.Cancelled, r.Pedido!.Status);

        var gravada = await banco.RecarregarAsync(peca.Id);
        Assert.Equal(4m, gravada.StockQuantity);      // nada saiu
        Assert.Equal(0m, gravada.ReservedQuantity);   // mas a reserva foi devolvida ao disponível

        // "O fornecedor não tem a peça" não é "a peça chegou": a OS continua parada (regra do `execucao`).
        await using var leitura = banco.NovoLeitor();
        var atualizada = await leitura.ServiceOrders.IgnoreQueryFilters().AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.WaitingParts, atualizada.Status);
    }

    [Fact]
    public async Task Pedido_de_texto_livre_anda_no_ciclo_sem_gerar_movimento()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var pedido = await banco.CriarPedidoAsync(s, os, peca: null, descricao: "Retentor do câmbio desse Gol");

        var separou = await s.Estoque.SepararPedidoAsync(new AcaoNoPedido(
            banco.TenantId, pedido.Id, banco.EstoquistaId, UserRole.Stock), default);
        Assert.True(separou.Ok, separou.Erro?.Mensagem);
        Assert.Null(separou.Movimento);

        var entregou = await s.Estoque.EntregarPedidoAsync(new AcaoNoPedido(
            banco.TenantId, pedido.Id, banco.EstoquistaId, UserRole.Stock), default);
        Assert.True(entregou.Ok, entregou.Erro?.Mensagem);
        Assert.Null(entregou.Movimento);
        Assert.Equal(PartRequestStatus.Delivered, entregou.Pedido!.Status);

        await using var leitura = banco.NovoLeitor();
        Assert.Empty(await leitura.StockMovements.IgnoreQueryFilters().AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Separar_duas_vezes_o_mesmo_pedido_nao_reserva_em_dobro()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "PF-IDEM", saldo: 4m, custoMedio: 118m);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        var pedido = await banco.CriarPedidoAsync(s, os, peca, 2m);

        var primeira = await s.Estoque.SepararPedidoAsync(new AcaoNoPedido(
            banco.TenantId, pedido.Id, banco.EstoquistaId, UserRole.Stock), default);
        Assert.True(primeira.Ok, primeira.Erro?.Mensagem);

        var segunda = await s.Estoque.SepararPedidoAsync(new AcaoNoPedido(
            banco.TenantId, pedido.Id, banco.EstoquistaId, UserRole.Stock), default);

        // O pedido já saiu de `Requested`: o ciclo é só para frente (regra do `execucao`).
        Assert.False(segunda.Ok);
        Assert.Equal(2m, (await banco.RecarregarAsync(peca.Id)).ReservedQuantity);
    }

    [Fact]
    public async Task Sem_o_modulo_patio_as_acoes_de_pedido_devolvem_erro_de_negocio()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.MontarSemPatio(db);

        var r = await s.Estoque.SepararPedidoAsync(new AcaoNoPedido(
            banco.TenantId, Guid.CreateVersion7(), banco.EstoquistaId, UserRole.Stock), default);

        // Nunca InvalidOperationException: o estoque sobe sem o `execucao`.
        Assert.False(r.Ok);
        Assert.True(r.SemModuloExecucao);
        // 503 `execucao_nao_disponivel` (API §24): o pedido estava certo, a instalação não tem o módulo.
        Assert.Equal(EstoqueErro.Codigos.ExecucaoNaoDisponivel, r.Erro!.Code);
        Assert.True(r.Erro.Indisponivel);
    }

    // ───────────────────────── leitura ─────────────────────────

    [Fact]
    public async Task Saldos_poem_o_abaixo_do_minimo_na_frente_e_resume_o_valor_em_estoque()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        await banco.CriarPecaAsync(db, "AAA-OK", saldo: 10m, custoMedio: 10m, minimo: 2m);
        await banco.CriarPecaAsync(db, "ZZZ-FALTA", saldo: 1m, custoMedio: 20m, minimo: 5m);

        var pagina = await s.Estoque.SaldosAsync(banco.TenantId, apenasAbaixoDoMinimo: false, null, 0, 20, default);

        Assert.Equal(2, pagina.Total);
        // Mesmo em ordem alfabética invertida, a que falta vem primeiro (TELAS §3.19).
        Assert.Equal("ZZZ-FALTA", pagina.Itens[0].Sku);
        Assert.True(pagina.Itens[0].AbaixoDoMinimo);
        Assert.Equal(4m, pagina.Itens[0].AComprar);
        Assert.False(pagina.Itens[1].AbaixoDoMinimo);

        Assert.Equal(2, pagina.Resumo.Pecas);
        Assert.Equal(1, pagina.Resumo.AbaixoDoMinimo);
        Assert.Equal(120m, pagina.Resumo.ValorEmEstoque);  // 10×10 + 1×20

        var filtrada = await s.Estoque.SaldosAsync(banco.TenantId, apenasAbaixoDoMinimo: true, null, 0, 20, default);
        Assert.Equal(1, filtrada.Total);
        // O resumo é sobre TODAS as peças, não sobre o recorte filtrado.
        Assert.Equal(2, filtrada.Resumo.Pecas);
    }

    [Fact]
    public async Task Reposicao_desconta_o_que_ja_vem_em_compra_aberta()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "REP-1", saldo: 1m, custoMedio: 50m, minimo: 5m);

        var semCompra = await s.Estoque.ReposicaoAsync(banco.TenantId, default);
        var antes = Assert.Single(semCompra);
        Assert.Equal(4m, antes.Sugerido);
        Assert.Equal(0m, antes.EmCompra);
        Assert.Equal(200m, antes.CustoMedio * antes.Sugerido);

        var compra = await s.Compras.CriarAsync(new NovaCompra(banco.TenantId, banco.FornecedorId,
            [new ItemDeCompra(peca.Id, null, 3m, 50m)], DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2),
            AtorId: banco.EstoquistaId), default);
        Assert.True(compra.Ok, compra.Erro?.Mensagem);

        var depois = Assert.Single(await s.Estoque.ReposicaoAsync(banco.TenantId, default));
        Assert.Equal(3m, depois.EmCompra);
        // Comprar de novo o que já está a caminho é o erro mais caro desta tela.
        Assert.Equal(1m, depois.Sugerido);
    }

    [Fact]
    public async Task Reposicao_traz_peca_pedida_pelo_patio_mesmo_acima_do_minimo()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        // Acima do mínimo, mas o pátio pediu 3 e só há 1 disponível.
        var peca = await banco.CriarPecaAsync(db, "REP-PATIO", saldo: 1m, custoMedio: 30m, minimo: null);
        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);
        await banco.CriarPedidoAsync(s, os, peca, 3m, PartRequestUrgency.Blocking);

        var sugestoes = await s.Estoque.ReposicaoAsync(banco.TenantId, default);
        var linha = Assert.Single(sugestoes);
        Assert.Equal(peca.Id, linha.PecaId);
        Assert.Equal(1, linha.PedidosAbertos);
        Assert.True(linha.TemPedidoBloqueante);
        Assert.Equal(2m, linha.Sugerido);
    }

    [Fact]
    public async Task Movimentos_filtram_por_peca_tipo_e_periodo()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var a = await banco.CriarPecaAsync(db, "MOV-A", saldo: 10m, custoMedio: 10m);
        var b = await banco.CriarPecaAsync(db, "MOV-B", saldo: 10m, custoMedio: 10m);

        await s.Estoque.MovimentarAsync(new NovoMovimento(banco.TenantId, a.Id, StockMovementType.In, 5m, Motivo, 12m, banco.EstoquistaId), default);
        await s.Estoque.MovimentarAsync(new NovoMovimento(banco.TenantId, a.Id, StockMovementType.Out, 2m, Motivo, AtorId: banco.EstoquistaId), default);
        await s.Estoque.MovimentarAsync(new NovoMovimento(banco.TenantId, b.Id, StockMovementType.In, 1m, Motivo, 10m, banco.EstoquistaId), default);

        var todos = await s.Estoque.MovimentosAsync(banco.TenantId, null, null, null, null, null, 0, 20, default);
        Assert.Equal(3, todos.Total);

        var daPecaA = await s.Estoque.MovimentosAsync(banco.TenantId, a.Id, null, null, null, null, 0, 20, default);
        Assert.Equal(2, daPecaA.Total);
        Assert.All(daPecaA.Itens, i => Assert.Equal("MOV-A", i.PecaSku));

        var entradas = await s.Estoque.MovimentosAsync(banco.TenantId, null, StockMovementType.In, null, null, null, 0, 20, default);
        Assert.Equal(2, entradas.Total);

        // Corte inclusivo nos dois lados: "de hoje até hoje" traz o dia inteiro.
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var doDia = await s.Estoque.MovimentosAsync(banco.TenantId, null, null, hoje, hoje, null, 0, 20, default);
        Assert.Equal(3, doDia.Total);

        var ontem = await s.Estoque.MovimentosAsync(banco.TenantId, null, null, hoje.AddDays(-2), hoje.AddDays(-1), null, 0, 20, default);
        Assert.Equal(0, ontem.Total);
    }

    [Fact]
    public async Task Peca_de_outro_tenant_nao_e_movimentada()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var r = await s.Estoque.MovimentarAsync(new NovoMovimento(
            banco.TenantId, Guid.CreateVersion7(), StockMovementType.In, 1m, Motivo, 10m, banco.EstoquistaId), default);

        Assert.False(r.Ok);
        Assert.True(r.Erro!.NaoEncontrado);
    }
}
