using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Estoque;

/// <summary>
/// Seed demo do estoque (PLANO §4.1). Três coisas que este teste protege e que, se quebrarem, não
/// aparecem em nenhum outro lugar:
///
/// <list type="number">
///   <item><b>IDEMPOTÊNCIA.</b> O hook <c>Demo</c> roda a CADA arranque com <c>Seed:Demo=true</c>.
///   Sem a guarda, cada reinício do processo dobraria as peças e os movimentos, e o "valor em
///   estoque" da tela cresceria sozinho até alguém notar meses depois.</item>
///   <item><b>Não ligar a flag.</b> O roteiro de smoke test (PLANO §4.2, passo 10) manda LIGAR o
///   Estoque na tela de Configurações para ver as colunas aparecerem. Um seed que liga a flag
///   apagaria o passo e esconderia o comportamento de módulo desligado.</item>
///   <item><b>Saldo coerente com o histórico.</b> O seed escreve os três campos de saldo direto (é o
///   único lugar fora do <c>StockService</c>, e é porque a peça está nascendo), então os
///   <c>BalanceAfter</c> dos movimentos têm de contar a mesma história — senão a aba Movimentos
///   nasce denunciando um erro que não existe.</item>
/// </list>
/// </summary>
public class SeedEstoqueDemoTests
{
    [Fact]
    public async Task Cria_pecas_movimentos_e_compras_e_nao_liga_a_flag()
    {
        // Módulo DESLIGADO de propósito: é o estado de uma oficina nova.
        using var banco = new EstoqueBanco(s => s.StockEnabled = false);
        await using var db = banco.NovoLeitor();

        await SeedData.SeedEstoqueDemoAsync(db, banco.TenantId, default);

        var pecas = await db.Parts.IgnoreQueryFilters().AsNoTracking().Where(p => p.TenantId == banco.TenantId).ToListAsync();
        Assert.Equal(10, pecas.Count);
        Assert.All(pecas, p => Assert.True(p.IsActive));

        // Duas peças nascem ABAIXO DO MÍNIMO: é o que faz `stock.below_minimum` e a aba Reposição
        // terem conteúdo no primeiro acesso, em vez de a pessoa ter de criar o problema para ver a
        // solução.
        var faltando = pecas.Count(p => p.MinStockQuantity is > 0m && p.SaldoDisponivel < p.MinStockQuantity);
        Assert.Equal(2, faltando);

        // Quem tem saldo tem custo médio (foi a entrada inicial que o definiu); quem nasceu zerado não.
        Assert.All(pecas.Where(p => p.StockQuantity > 0m), p => Assert.NotNull(p.AverageCost));
        Assert.All(pecas.Where(p => p.StockQuantity == 0m), p => Assert.Null(p.AverageCost));

        var movimentos = await db.StockMovements.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.TenantId == banco.TenantId).ToListAsync();
        // Uma entrada inicial por peça que nasce com saldo (a bateria nasce zerada, e por isso não
        // tem entrada) + os três movimentos de uso do óleo: baixa, devolução e ajuste de contagem.
        var comEntradaInicial = movimentos.Count(m => m.Reason == "Entrada inicial do estoque");
        Assert.Equal(9, comEntradaInicial);
        Assert.Equal(comEntradaInicial + 3, movimentos.Count);

        // O óleo é a peça de maior giro: é nela que o extrato nasce com história de verdade.
        var oleo = pecas.First(p => p.Sku == "OL-5W30-1L");
        var doOleo = movimentos.Where(m => m.PartId == oleo.Id).OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).ToList();
        Assert.Equal(
            [StockMovementType.In, StockMovementType.Out, StockMovementType.Return, StockMovementType.Adjustment],
            doOleo.Select(m => m.Type).ToArray());
        // A devolução volta pelo MESMO custo com que saiu: o custo médio não se move.
        Assert.Equal(oleo.CostPrice, oleo.AverageCost);

        var compras = await db.PurchaseOrders.IgnoreQueryFilters().AsNoTracking()
            .Include(c => c.Items)
            .Where(c => c.TenantId == banco.TenantId)
            .OrderBy(c => c.Number)
            .ToListAsync();
        Assert.Equal(2, compras.Count);
        // Uma a caminho (com atraso de um dia, que é o que rende telefonema) e uma já recebida.
        Assert.Equal(PurchaseOrderStatus.Sent, compras[0].Status);
        Assert.Equal(PurchaseOrderStatus.Received, compras[1].Status);
        Assert.All(compras, c => Assert.NotEmpty(c.Items));
        Assert.All(compras, c => Assert.True(c.Total > 0m));
        Assert.All(compras[1].Items, i => Assert.True(i.Recebido));

        // Números sequenciais e únicos por oficina.
        Assert.Equal([1, 2], compras.Select(c => c.Number).ToArray());

        // A FLAG CONTINUA DESLIGADA: quem liga o módulo é Configurações › Módulos.
        var settings = await db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstAsync(s => s.TenantId == banco.TenantId);
        Assert.False(settings.StockEnabled);
    }

    [Fact]
    public async Task Rodar_de_novo_nao_duplica_nada()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.NovoLeitor();

        await SeedData.SeedEstoqueDemoAsync(db, banco.TenantId, default);
        var pecas = await db.Parts.IgnoreQueryFilters().CountAsync(p => p.TenantId == banco.TenantId);
        var movimentos = await db.StockMovements.IgnoreQueryFilters().CountAsync(m => m.TenantId == banco.TenantId);
        var compras = await db.PurchaseOrders.IgnoreQueryFilters().CountAsync(c => c.TenantId == banco.TenantId);

        // Dois arranques a mais, como num dia de deploy.
        await SeedData.SeedEstoqueDemoAsync(db, banco.TenantId, default);
        await SeedData.SeedEstoqueDemoAsync(db, banco.TenantId, default);

        Assert.Equal(pecas, await db.Parts.IgnoreQueryFilters().CountAsync(p => p.TenantId == banco.TenantId));
        Assert.Equal(movimentos, await db.StockMovements.IgnoreQueryFilters().CountAsync(m => m.TenantId == banco.TenantId));
        Assert.Equal(compras, await db.PurchaseOrders.IgnoreQueryFilters().CountAsync(c => c.TenantId == banco.TenantId));
    }

    [Fact]
    public async Task O_saldo_de_cada_peca_bate_com_a_soma_dos_movimentos()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.NovoLeitor();

        await SeedData.SeedEstoqueDemoAsync(db, banco.TenantId, default);

        var pecas = await db.Parts.IgnoreQueryFilters().AsNoTracking().Where(p => p.TenantId == banco.TenantId).ToListAsync();
        var movimentos = await db.StockMovements.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.TenantId == banco.TenantId).ToListAsync();

        foreach (var peca in pecas)
        {
            var doHistorico = movimentos
                .Where(m => m.PartId == peca.Id && m.Type != StockMovementType.Reservation
                            && m.Type != StockMovementType.ReservationRelease)
                .Sum(m => m.Quantity);

            Assert.Equal(peca.StockQuantity, doHistorico);
        }

        // E o último movimento de cada peça fecha com o saldo gravado (é a coluna que a conferência lê).
        foreach (var grupo in movimentos.GroupBy(m => m.PartId))
        {
            var ultimo = grupo.OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).Last();
            var peca = pecas.First(p => p.Id == grupo.Key);
            Assert.Equal(peca.StockQuantity, ultimo.BalanceAfter);
        }
    }

    [Fact]
    public async Task Sem_fornecedor_no_catalogo_semeia_as_pecas_e_nenhuma_compra()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.NovoLeitor();

        // Instalação sem o módulo `catalogo` registrado: não há fornecedor de exemplo.
        db.Suppliers.RemoveRange(await db.Suppliers.IgnoreQueryFilters().Where(f => f.TenantId == banco.TenantId).ToListAsync());
        await db.SaveChangesAsync();

        await SeedData.SeedEstoqueDemoAsync(db, banco.TenantId, default);

        // Peça não depende de fornecedor; compra depende. Nada estoura.
        Assert.Equal(10, await db.Parts.IgnoreQueryFilters().CountAsync(p => p.TenantId == banco.TenantId));
        Assert.Equal(0, await db.PurchaseOrders.IgnoreQueryFilters().CountAsync(c => c.TenantId == banco.TenantId));

        var pecas = await db.Parts.IgnoreQueryFilters().AsNoTracking().Where(p => p.TenantId == banco.TenantId).ToListAsync();
        Assert.All(pecas, p => Assert.Null(p.PreferredSupplierId));
    }

    [Fact]
    public async Task As_pecas_semeadas_aparecem_nas_telas_do_modulo()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        await using (var leitor = banco.NovoLeitor())
            await SeedData.SeedEstoqueDemoAsync(leitor, banco.TenantId, default);

        // Saldos: as 10 peças, com as 2 que faltam na frente.
        var saldos = await s.Estoque.SaldosAsync(banco.TenantId, apenasAbaixoDoMinimo: false, null, 0, 20, default);
        Assert.Equal(10, saldos.Total);
        Assert.True(saldos.Itens[0].AbaixoDoMinimo);
        Assert.Equal(2, saldos.Resumo.AbaixoDoMinimo);
        Assert.True(saldos.Resumo.ValorEmEstoque > 0m);

        // Reposição: as duas peças abaixo do mínimo, já descontando o que vem na compra enviada.
        var reposicao = await s.Estoque.ReposicaoAsync(banco.TenantId, default);
        Assert.Equal(2, reposicao.Count);
        Assert.All(reposicao, r => Assert.True(r.EmCompra > 0m));

        // Compras: as duas, com a enviada atrasada.
        var compras = await s.Compras.ListarAsync(banco.TenantId, null, null, null, null, 0, 20, default);
        Assert.Equal(2, compras.Total);
        Assert.Equal(1, compras.Resumo.Abertas);
        Assert.Equal(1, compras.Resumo.Atrasadas);

        // Movimentos: o extrato não nasce vazio.
        var movimentos = await s.Estoque.MovimentosAsync(banco.TenantId, null, null, null, null, null, 0, 50, default);
        Assert.True(movimentos.Total >= 10);
        Assert.All(movimentos.Itens, m => Assert.NotEqual("Peça removida", m.PecaNome));
    }
}
