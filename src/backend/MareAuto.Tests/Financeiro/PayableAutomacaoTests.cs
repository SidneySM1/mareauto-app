using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Finance;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// AS CONTAS QUE NASCEM SOZINHAS (FIN-05).
///
/// <para>
/// O que se prova aqui é o que separa automação útil de armadilha: a mesma origem nunca gera duas
/// dívidas, o recebimento parcial não gera nenhuma, e um tenant com estoque e SEM financeiro
/// continua recebendo peça como antes.
/// </para>
/// </summary>
public sealed class PayableAutomacaoTests
{
    private static PayableAutomation Montar(FinanceiroBanco banco, AppDbContext db) =>
        new(db, new NumberSequenceService(db), new ActivityLogger(db, new FinanceiroBanco.TenantAtualDe(banco.TenantId)));

    private static PurchaseOrder Pedido(FinanceiroBanco banco, AppDbContext db, Guid fornecedorId,
        decimal total, PurchaseOrderStatus status = PurchaseOrderStatus.Received, int numero = 7)
    {
        var compra = new PurchaseOrder
        {
            TenantId = banco.TenantId,
            Number = numero,
            SupplierId = fornecedorId,
            Status = status,
            Total = total,
            ReceivedAt = status == PurchaseOrderStatus.Received ? DateTime.UtcNow : null,
        };
        db.PurchaseOrders.Add(compra);
        return compra;
    }

    private static async Task<Guid> FornecedorAsync(FinanceiroBanco banco, AppDbContext db, string nome = "Auto Peças Maré")
    {
        var f = new Supplier { TenantId = banco.TenantId, Name = nome, IsActive = true, SearchText = nome.ToLowerInvariant() };
        db.Suppliers.Add(f);
        await db.SaveChangesAsync();
        return f.Id;
    }

    [Fact]
    public async Task Pedido_recebido_por_inteiro_vira_conta_do_fornecedor_com_o_prazo_padrao()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        await banco.CategoriaAsync(db, ExpenseCategoryCodes.Parts);
        var fornecedor = await FornecedorAsync(banco, db);
        var compra = Pedido(banco, db, fornecedor, 1_250m);
        await db.SaveChangesAsync();

        var conta = await Montar(banco, db).DoPedidoDeCompraAsync(compra, banco.GerenteId, default);
        await s.Uow.CommitAsync(default);

        Assert.NotNull(conta);
        Assert.Equal(PayableOrigin.PurchaseOrder, conta!.Origin);
        Assert.Equal(1_250m, conta.Amount);
        Assert.Equal(fornecedor, conta.SupplierId);
        Assert.Equal(compra.Id, conta.SourceId);
        Assert.Equal("Pedido de compra #7", conta.Description);

        // 28 dias é o padrão do `TenantSettings`, contados do RECEBIMENTO.
        Assert.Equal(DateOnly.FromDateTime(compra.ReceivedAt!.Value).AddDays(28), conta.DueDate);
    }

    [Fact]
    public async Task O_prazo_sai_do_parametro_da_oficina_e_nao_de_um_numero_cravado()
    {
        using var banco = new FinanceiroBanco(cfg => cfg.PayableDefaultTermDays = 45);
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        await banco.CategoriaAsync(db, ExpenseCategoryCodes.Parts);
        var fornecedor = await FornecedorAsync(banco, db);
        var compra = Pedido(banco, db, fornecedor, 800m);
        await db.SaveChangesAsync();

        var conta = await Montar(banco, db).DoPedidoDeCompraAsync(compra, banco.GerenteId, default);
        await s.Uow.CommitAsync(default);

        Assert.Equal(DateOnly.FromDateTime(compra.ReceivedAt!.Value).AddDays(45), conta!.DueDate);
    }

    [Fact]
    public async Task Recebimento_PARCIAL_nao_cria_conta()
    {
        // No parcial o Total ainda vai mudar: duas entregas gerariam duas dívidas do mesmo pedido.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        await banco.CategoriaAsync(db, ExpenseCategoryCodes.Parts);
        var fornecedor = await FornecedorAsync(banco, db);
        var compra = Pedido(banco, db, fornecedor, 500m, PurchaseOrderStatus.PartiallyReceived);
        await db.SaveChangesAsync();

        var conta = await Montar(banco, db).DoPedidoDeCompraAsync(compra, banco.GerenteId, default);

        Assert.Null(conta);
    }

    [Fact]
    public async Task Receber_o_mesmo_pedido_duas_vezes_nao_cria_duas_contas()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        await banco.CategoriaAsync(db, ExpenseCategoryCodes.Parts);
        var fornecedor = await FornecedorAsync(banco, db);
        var compra = Pedido(banco, db, fornecedor, 900m);
        await db.SaveChangesAsync();

        var automacao = Montar(banco, db);
        var primeira = await automacao.DoPedidoDeCompraAsync(compra, banco.GerenteId, default);
        await s.Uow.CommitAsync(default);
        var segunda = await automacao.DoPedidoDeCompraAsync(compra, banco.GerenteId, default);
        await s.Uow.CommitAsync(default);

        Assert.NotNull(primeira);
        Assert.Null(segunda);
        Assert.Equal(1, await db.Payables.IgnoreQueryFilters().CountAsync(c => c.SourceId == compra.Id));
    }

    [Fact]
    public async Task Com_o_modulo_financeiro_DESLIGADO_o_recebimento_nao_cria_conta()
    {
        using var banco = new FinanceiroBanco(cfg => cfg.FinanceEnabled = false);
        using var db = banco.Novo(banco.GerenteId);
        await banco.CategoriaAsync(db, ExpenseCategoryCodes.Parts);
        var fornecedor = await FornecedorAsync(banco, db);
        var compra = Pedido(banco, db, fornecedor, 700m);
        await db.SaveChangesAsync();

        var conta = await Montar(banco, db).DoPedidoDeCompraAsync(compra, banco.GerenteId, default);

        Assert.Null(conta);
    }

    [Fact]
    public async Task Sem_categoria_de_pecas_a_conta_cai_em_Outras_em_vez_de_nao_nascer()
    {
        // A dívida existe de qualquer jeito; classificar é o menor problema. Não criar a conta
        // porque falta uma categoria seria perder o fato por causa do rótulo.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        await banco.CategoriaAsync(db, ExpenseCategoryCodes.Other);

        // Desativa a de peças, deixando só as outras.
        var pecas = await db.ExpenseCategories.IgnoreQueryFilters()
            .FirstAsync(c => c.TenantId == banco.TenantId && c.Code == ExpenseCategoryCodes.Parts);
        pecas.IsActive = false;
        await db.SaveChangesAsync();

        var fornecedor = await FornecedorAsync(banco, db);
        var compra = Pedido(banco, db, fornecedor, 300m);
        await db.SaveChangesAsync();

        var conta = await Montar(banco, db).DoPedidoDeCompraAsync(compra, banco.GerenteId, default);
        await s.Uow.CommitAsync(default);

        Assert.NotNull(conta);
        var categoria = await db.ExpenseCategories.IgnoreQueryFilters().FirstAsync(c => c.Id == conta!.ExpenseCategoryId);
        Assert.Equal(ExpenseCategoryCodes.Other, categoria.Code);
    }

    [Fact]
    public async Task O_aviso_da_conta_automatica_nunca_tem_cliente()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        await banco.CategoriaAsync(db, ExpenseCategoryCodes.Parts);
        var fornecedor = await FornecedorAsync(banco, db);
        var compra = Pedido(banco, db, fornecedor, 400m);
        await db.SaveChangesAsync();

        await Montar(banco, db).DoPedidoDeCompraAsync(compra, banco.GerenteId, default);
        await s.Uow.CommitAsync(default);

        var evento = s.Despachante.Ultimo("payable.created_automatically");
        Assert.NotNull(evento);
        Assert.Null(evento!.CustomerId);
    }

    // ───────────────────────────── comissão ─────────────────────────────

    [Fact]
    public async Task Fechar_comissao_como_aprovada_cria_uma_conta_por_mecanico()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        await banco.CategoriaAsync(db, ExpenseCategoryCodes.Commissions);

        var contas = await Montar(banco, db).DaComissaoAsync(banco.TenantId, "2026-12",
            new Dictionary<Guid, decimal> { [banco.MecanicoId] = 480m }, banco.GerenteId, default);
        await s.Uow.CommitAsync(default);

        Assert.Single(contas);
        Assert.Equal(PayableOrigin.Commission, contas[0].Origin);
        Assert.Equal(480m, contas[0].Amount);
        Assert.Equal("2026-12", contas[0].Competence);
        Assert.Equal("Mecânico Teste", contas[0].PayeeName);
    }

    [Fact]
    public async Task Fechar_o_mesmo_periodo_duas_vezes_nao_duplica_a_conta_da_comissao()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        await banco.CategoriaAsync(db, ExpenseCategoryCodes.Commissions);
        var automacao = Montar(banco, db);
        var valores = new Dictionary<Guid, decimal> { [banco.MecanicoId] = 480m };

        await automacao.DaComissaoAsync(banco.TenantId, "2026-12", valores, banco.GerenteId, default);
        await s.Uow.CommitAsync(default);
        var segunda = await automacao.DaComissaoAsync(banco.TenantId, "2026-12", valores, banco.GerenteId, default);
        await s.Uow.CommitAsync(default);

        Assert.Empty(segunda);
        Assert.Equal(1, await db.Payables.IgnoreQueryFilters()
            .CountAsync(c => c.Origin == PayableOrigin.Commission));
    }

    [Fact]
    public async Task Comissao_de_valor_zero_nao_vira_conta()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        await banco.CategoriaAsync(db, ExpenseCategoryCodes.Commissions);

        var contas = await Montar(banco, db).DaComissaoAsync(banco.TenantId, "2026-12",
            new Dictionary<Guid, decimal> { [banco.MecanicoId] = 0m }, banco.GerenteId, default);

        Assert.Empty(contas);
    }

    [Fact]
    public async Task Fechar_como_PAGO_liquida_a_conta_da_comissao()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        await banco.CategoriaAsync(db, ExpenseCategoryCodes.Commissions);
        var automacao = Montar(banco, db);

        await automacao.DaComissaoAsync(banco.TenantId, "2026-12",
            new Dictionary<Guid, decimal> { [banco.MecanicoId] = 480m }, banco.GerenteId, default);
        await s.Uow.CommitAsync(default);

        var liquidadas = await automacao.LiquidarComissaoAsync(
            banco.TenantId, "2026-12", [banco.MecanicoId], banco.GerenteId, default);
        await s.Uow.CommitAsync(default);

        Assert.Equal(1, liquidadas);
        var conta = await db.Payables.IgnoreQueryFilters().FirstAsync(c => c.Origin == PayableOrigin.Commission);
        Assert.Equal(PayableStatus.Paid, conta.Status);
        Assert.Equal(0m, conta.Saldo);
    }

    [Fact]
    public async Task Pagar_a_conta_da_comissao_na_tela_NAO_mexe_na_comissao()
    {
        // O fluxo é de mão única de propósito: fechar o ciclo entre os dois serviços é onde
        // nasceria o pagamento em dobro. Este teste é a decisão escrita em código.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        await banco.CategoriaAsync(db, ExpenseCategoryCodes.Commissions);

        var contas = await Montar(banco, db).DaComissaoAsync(banco.TenantId, "2026-12",
            new Dictionary<Guid, decimal> { [banco.MecanicoId] = 480m }, banco.GerenteId, default);
        await s.Uow.CommitAsync(default);

        var comissao = new Commission
        {
            TenantId = banco.TenantId,
            UserId = banco.MecanicoId,
            Period = "2026-12",
            Amount = 480m,
            Status = CommissionStatus.Approved,
        };
        db.Commissions.Add(comissao);
        await db.SaveChangesAsync();

        await s.Contas.PagarAsync(new PedidoDeBaixa(banco.TenantId, contas[0].Id, PaymentMethod.Transfer), default);

        Assert.Equal(CommissionStatus.Approved, comissao.Status);
        Assert.Null(comissao.PaidAt);
    }
}
