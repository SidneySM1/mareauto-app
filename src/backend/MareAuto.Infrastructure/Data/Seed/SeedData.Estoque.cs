using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Catalog;
using MareAuto.Infrastructure.Services.Stock;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo <c>estoque</c> (PLANO §4.1). <b>Só no tenant demo</b>: uma oficina nova nasce com
/// estoque vazio, e é isso que está certo — peça em prateleira é consequência de compra.
///
/// NÃO LIGA A FLAG <c>StockEnabled</c>, de propósito. O roteiro de smoke test (PLANO §4.2, passo 10)
/// pede o contrário: "ligar Estoque → colunas aparecem, pedido de peça gera reserva; desligar →
/// toggle informativo". Quem liga o módulo é Configurações › Módulos. O que este hook faz é deixar
/// os dados PRONTOS para que, no instante em que alguém liga a flag, as cinco abas abram com
/// conteúdo — saldos, movimentos, compras, reposição — em vez de cinco estados vazios que não
/// ensinam nada.
///
/// ── POR QUE ESTE HOOK CRIA PEÇAS, QUE SÃO DO CATÁLOGO ───────────────────────
/// O catálogo semeia ~40 serviços, 2 kits e 3 fornecedores, e NENHUMA peça (ver
/// <c>CatalogSeedDefaults</c>): preço de peça varia por cidade e por fornecedor, e inventar uma
/// tabela de preços seria pior que não ter. Só que sem peça o estoque inteiro é uma tela vazia —
/// saldo, movimento, compra e reposição todos falam de peça. Então as peças de demonstração nascem
/// aqui, junto com o saldo e os movimentos que EXPLICAM esse saldo; a entidade <c>Part</c> continua
/// sendo do catálogo e não é tocada por este módulo em nenhum outro lugar.
///
/// IDEMPOTENTE (o hook <c>Demo</c> roda a CADA arranque com <c>Seed:Demo=true</c>): se o tenant já
/// tem qualquer <c>StockMovement</c>, sai sem tocar em nada.
/// </summary>
public static partial class SeedData
{
    /// <summary>Marca o que o hook demo criou — é o que o torna idempotente e identificável.</summary>
    public const string MarcadorEstoqueDemo = "Dados de demonstração do estoque.";

    private static bool _hooksEstoqueRegistrados;

    /// <summary>Registrado em <c>AddEstoque()</c>; guarda contra registro duplicado (testes, host recarregado).</summary>
    public static void RegistrarHooksEstoque()
    {
        if (_hooksEstoqueRegistrados) return;
        _hooksEstoqueRegistrados = true;
        Demo.Add(SeedEstoqueDemoAsync);
    }

    /// <summary>
    /// Peças de demonstração. Nomes, unidades e faixas de preço de oficina de bairro brasileira.
    /// As duas últimas nascem ABAIXO DO MÍNIMO: é o que faz o <c>stock.below_minimum</c> e a aba
    /// Reposição terem conteúdo no primeiro acesso, em vez de a pessoa ter de criar o problema para
    /// ver a solução.
    /// </summary>
    /// <param name="Sku">Código interno.</param>
    /// <param name="Nome">Nome da peça.</param>
    /// <param name="Unidade">UN, L, PAR, JG…</param>
    /// <param name="Custo">Custo de compra (vira também o custo médio da entrada inicial).</param>
    /// <param name="Venda">Preço de venda.</param>
    /// <param name="Saldo">Saldo físico inicial.</param>
    /// <param name="Minimo">Mínimo cadastrado.</param>
    /// <param name="Local">Prateleira/gaveta.</param>
    /// <param name="Aplicacao">Em que carros serve (entra na busca).</param>
    private sealed record PecaDemo(
        string Sku, string Nome, string Unidade, decimal Custo, decimal Venda,
        decimal Saldo, decimal? Minimo, string Local, string? Aplicacao, string? Fabricante = null);

    private static readonly PecaDemo[] PecasDemo =
    [
        new("OL-5W30-1L", "Óleo motor 5W-30 sintético", "L", 28.90m, 54.90m, 24m, 12m, "A1", "Carros flex em geral", "Mobil"),
        new("FO-GOL-G5", "Filtro de óleo Gol/Voyage 1.0", "UN", 14.50m, 34.90m, 9m, 4m, "A2", "Gol G5/G6, Voyage, Saveiro", "Tecfil"),
        new("FA-ONIX", "Filtro de ar Onix/Prisma 1.0", "UN", 22.00m, 52.00m, 6m, 3m, "A2", "Onix, Prisma, Spin", "Tecfil"),
        new("PF-DIANT-CIVIC", "Pastilha de freio dianteira Civic", "JG", 118.00m, 249.00m, 4m, 2m, "B1", "Civic 2007–2016", "Cobreq"),
        new("PF-DIANT-HB20", "Pastilha de freio dianteira HB20", "JG", 96.00m, 209.00m, 3m, 2m, "B1", "HB20 1.0/1.6", "Cobreq"),
        new("VELA-IRID-4", "Vela de ignição iridium (jogo 4)", "JG", 164.00m, 329.00m, 5m, 2m, "C1", "Corolla, Civic, Onix", "NGK"),
        new("FLUIDO-DOT4", "Fluido de freio DOT 4 500 ml", "UN", 19.90m, 44.90m, 8m, 4m, "B2", "Uso geral", "Bosch"),
        new("PALHETA-16", "Palheta limpador 16\"", "PAR", 31.00m, 69.00m, 7m, 3m, "D1", "Uso geral", "Dyna"),
        new("CORREIA-DENT-GOL", "Correia dentada Gol 1.0 8v", "UN", 86.00m, 189.00m, 1m, 3m, "C2", "Gol, Voyage, Fox 1.0", "Gates"),
        new("BAT-60AH", "Bateria 60 Ah", "UN", 389.00m, 629.00m, 0m, 2m, "E1", "Carros de passeio", "Moura"),
    ];

    public static async Task SeedEstoqueDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var jaTem = await db.StockMovements.IgnoreQueryFilters().AnyAsync(m => m.TenantId == tenantId, ct);
        if (jaTem) return;

        var agora = DateTime.UtcNow;
        var hoje = DateOnly.FromDateTime(agora);

        // Fornecedor preferido: o primeiro ativo do catálogo ("Auto Peças Maré"). Sem fornecedor
        // nenhum, as peças nascem sem preferido e a compra demo não é criada — o catálogo pode não
        // ter rodado nesta instalação.
        var fornecedores = await db.Suppliers.IgnoreQueryFilters().AsNoTracking()
            .Where(f => f.TenantId == tenantId && f.IsActive)
            .OrderBy(f => f.Name)
            .Select(f => new { f.Id, f.Name })
            .ToListAsync(ct);
        var fornecedorPreferido = fornecedores.Count > 0 ? fornecedores[0] : null;

        var estoquista = await db.AppUsers.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.Role == UserRole.Stock)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(ct);

        // ── 1. Peças (do catálogo) com saldo e os movimentos que explicam esse saldo ──
        //
        // O saldo não é escrito "no ar": cada peça ganha uma entrada de compra com o custo de
        // aquisição, e é dessa entrada que sai o custo médio. Assim a aba Movimentos abre com
        // histórico coerente e a conferência de inventário tem com o que comparar.
        var skus = PecasDemo.Select(p => p.Sku).ToList();
        var existentes = await db.Parts.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == tenantId && skus.Contains(p.Sku))
            .Select(p => p.Sku)
            .ToListAsync(ct);

        var pecas = new List<Part>();
        foreach (var modelo in PecasDemo)
        {
            if (existentes.Contains(modelo.Sku, StringComparer.OrdinalIgnoreCase)) continue;

            var peca = new Part
            {
                TenantId = tenantId,
                Sku = modelo.Sku,
                Name = modelo.Nome,
                Unit = modelo.Unidade,
                Manufacturer = modelo.Fabricante,
                Application = modelo.Aplicacao,
                CostPrice = modelo.Custo,
                SalePrice = modelo.Venda,
                StockQuantity = modelo.Saldo,
                ReservedQuantity = 0m,
                // Custo médio = custo da entrada inicial. Único lugar do sistema em que estes três
                // campos são escritos fora do StockService, e é porque a peça está NASCENDO aqui.
                AverageCost = modelo.Saldo > 0m ? modelo.Custo : null,
                MinStockQuantity = modelo.Minimo,
                Location = modelo.Local,
                PreferredSupplierId = fornecedorPreferido?.Id,
                WarrantyDays = 90,
                IsActive = true,
                Description = MarcadorEstoqueDemo,
                CreatedAt = agora.AddMonths(-6),
            };
            CatalogText.Atualizar(peca);
            db.Parts.Add(peca);
            pecas.Add(peca);

            if (modelo.Saldo > 0m)
            {
                db.StockMovements.Add(new StockMovement
                {
                    TenantId = tenantId,
                    PartId = peca.Id,
                    Type = StockMovementType.In,
                    Quantity = modelo.Saldo,
                    UnitCost = modelo.Custo,
                    BalanceAfter = modelo.Saldo,
                    ReservedAfter = 0m,
                    Reason = "Entrada inicial do estoque",
                    ActorId = estoquista,
                    CreatedAt = agora.AddMonths(-6),
                });
            }
        }

        if (pecas.Count == 0) return;

        // Movimentos de uso para o extrato não ser só uma coluna de entradas: duas baixas e uma
        // devolução, na peça de maior giro (o óleo).
        var oleo = pecas.FirstOrDefault(p => p.Sku == "OL-5W30-1L");
        if (oleo is not null)
        {
            // 4 L saíram em serviço (saldo 24 → 20) e 1 L voltou para a prateleira (20 → 21); depois
            // a contagem achou 20 e o ajuste fechou a conta.
            //
            // CADA MOVIMENTO EM UM INSTANTE PRÓPRIO, e não todos na mesma hora: o extrato é ordenado
            // por data, e dois movimentos empatados saem em ordem indefinida — a tela mostraria a
            // devolução ANTES da baixa, com a coluna "saldo depois" lendo 24 → 21 → 20, que é
            // exatamente o sintoma de livro-caixa torto que essa coluna existe para denunciar.
            //
            // A devolução volta pelo MESMO custo médio com que saiu: ponderar de novo contaria a
            // compra duas vezes (é a regra do StockMovementType.Return).
            var usoDoOleo = agora.AddDays(-9);
            db.StockMovements.Add(NovoMovimentoDemo(tenantId, oleo, StockMovementType.Out, -4m, 20m, oleo.CostPrice,
                "Troca de óleo em serviço", estoquista, usoDoOleo));
            db.StockMovements.Add(NovoMovimentoDemo(tenantId, oleo, StockMovementType.Return, 1m, 21m, oleo.CostPrice,
                "Sobra devolvida à prateleira", estoquista, usoDoOleo.AddHours(2)));
            db.StockMovements.Add(NovoMovimentoDemo(tenantId, oleo, StockMovementType.Adjustment, -1m, 20m, null,
                EstoqueTextos.MotivoDeInventario + " (sistema 21 L → contado 20 L)", estoquista, agora.AddDays(-2)));
            oleo.StockQuantity = 20m;
        }

        // ── 2. Compras: uma a caminho (com atraso de um dia, que é o que rende telefonema) e uma já recebida ──
        if (fornecedorPreferido is not null)
        {
            var proximoNumero = await db.PurchaseOrders.IgnoreQueryFilters()
                .Where(c => c.TenantId == tenantId)
                .Select(c => (int?)c.Number)
                .MaxAsync(ct) ?? 0;

            var aCaminho = NovaCompraDemo(tenantId, fornecedorPreferido.Id, ++proximoNumero,
                PurchaseOrderStatus.Sent, hoje.AddDays(-1), agora.AddDays(-4), estoquista);
            db.PurchaseOrders.Add(aCaminho);
            AdicionarItemDemo(db, aCaminho, pecas, "CORREIA-DENT-GOL", 4m, 0m, 86.00m);
            AdicionarItemDemo(db, aCaminho, pecas, "BAT-60AH", 2m, 0m, 389.00m);
            aCaminho.Total = StockService.Dinheiro(aCaminho.Items.Sum(i => i.Quantity * i.UnitCost));

            var recebida = NovaCompraDemo(tenantId, fornecedorPreferido.Id, ++proximoNumero,
                PurchaseOrderStatus.Received, hoje.AddDays(-20), agora.AddMonths(-1), estoquista);
            recebida.ReceivedAt = agora.AddMonths(-1).AddDays(2);
            db.PurchaseOrders.Add(recebida);
            AdicionarItemDemo(db, recebida, pecas, "PF-DIANT-CIVIC", 4m, 4m, 118.00m);
            AdicionarItemDemo(db, recebida, pecas, "FLUIDO-DOT4", 8m, 8m, 19.90m);
            recebida.Total = StockService.Dinheiro(recebida.Items.Sum(i => i.Quantity * i.UnitCost));
        }

        await db.SaveChangesAsync(ct);
    }

    private static StockMovement NovoMovimentoDemo(Guid tenantId, Part peca, StockMovementType tipo,
        decimal quantidadeComSinal, decimal saldoDepois, decimal? custo, string motivo, Guid? ator, DateTime quando) =>
        new()
        {
            TenantId = tenantId,
            PartId = peca.Id,
            Type = tipo,
            Quantity = quantidadeComSinal,
            UnitCost = custo,
            BalanceAfter = saldoDepois,
            ReservedAfter = 0m,
            Reason = motivo,
            ActorId = ator,
            CreatedAt = quando,
        };

    private static PurchaseOrder NovaCompraDemo(Guid tenantId, Guid fornecedorId, int numero,
        PurchaseOrderStatus status, DateOnly previsao, DateTime criadaEm, Guid? ator) =>
        new()
        {
            TenantId = tenantId,
            Number = numero,
            SupplierId = fornecedorId,
            Status = status,
            ExpectedAt = previsao,
            Notes = MarcadorEstoqueDemo,
            SentAt = status == PurchaseOrderStatus.Draft ? null : criadaEm,
            CreatedById = ator,
            CreatedAt = criadaEm,
        };

    private static void AdicionarItemDemo(AppDbContext db, PurchaseOrder compra, List<Part> pecas, string sku,
        decimal quantidade, decimal recebida, decimal custo)
    {
        var peca = pecas.FirstOrDefault(p => p.Sku == sku);
        if (peca is null) return;

        var item = new PurchaseOrderItem
        {
            TenantId = compra.TenantId,
            PurchaseOrderId = compra.Id,
            PartId = peca.Id,
            Description = peca.Name,
            Quantity = quantidade,
            ReceivedQuantity = recebida,
            UnitCost = custo,
            SortOrder = (compra.Items.Count + 1) * 10,
            CreatedAt = compra.CreatedAt,
        };
        compra.Items.Add(item);
        db.PurchaseOrderItems.Add(item);
    }
}
