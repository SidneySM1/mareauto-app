using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Execution;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MareAuto.Infrastructure.Services.Stock;

/// <summary>
/// <see cref="IPurchaseService"/> — pedido de compra e, principalmente, o RECEBIMENTO (EST-03).
///
/// ── O RECEBIMENTO, PASSO A PASSO (e por que nesta ordem) ─────────────────────
/// <list type="number">
///   <item><b>Entrada no estoque</b> (<c>In</c>) com o custo da NOTA, não do pedido: o fornecedor
///   cobra o que cobra, e é esse número que tem de entrar no custo médio ponderado. Custo de pedido
///   no lugar do custo real é o jeito silencioso de contaminar preço de peça e comissão.</item>
///   <item><b>Baixa + <c>Delivered</c></b> para cada linha ligada a pedido de peça do pátio. Primeiro
///   a entrada, depois a baixa: ao contrário, a baixa esbarraria em "saldo insuficiente" da peça que
///   acabou de chegar. A chamada passa pelo <c>IStockService</c>, que passa pelo
///   <c>IPartRequestService</c> — é ele quem aplica T25 e publica
///   <c>service_order.parts_received</c>.</item>
///   <item><b>Status do pedido</b> por último, já sabendo o que de fato entrou:
///   <c>PartiallyReceived</c> enquanto falta linha, <c>Received</c> quando tudo chegou.</item>
/// </list>
/// Tudo na MESMA transação (<see cref="TransacaoDoEstoque"/>): receber metade e deixar a OS parada em
/// "aguardando peças" é pior que não receber.
/// </summary>
public sealed class PurchaseService : IPurchaseService
{
    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IStockService _estoque;
    private readonly INumberSequence _numeros;
    private readonly IServiceProvider _sp;

    public PurchaseService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IStockService estoque,
        INumberSequence numeros, IServiceProvider sp)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _estoque = estoque;
        _numeros = numeros;
        _sp = sp;
    }

    /// <summary>Teto de linhas por pedido: acima disso é planilha, não pedido de balcão.</summary>
    public const int MaxItens = 100;

    private IPartRequestService? Pedidos => _sp.GetService<IPartRequestService>();

    // ═════════════════════════ leitura ═════════════════════════

    public Task<PurchaseOrder?> ObterAsync(Guid tenantId, Guid id, CancellationToken ct) =>
        _db.PurchaseOrders.IgnoreQueryFilters()
            .Include(c => c.Items.OrderBy(i => i.SortOrder))
            .Include(c => c.Supplier)
            .FirstOrDefaultAsync(c => c.Id == id && c.TenantId == tenantId, ct);

    public async Task<PaginaDeCompras> ListarAsync(Guid tenantId, PurchaseOrderStatus? status, Guid? fornecedorId,
        Guid? osId, string? busca, int skip, int take, CancellationToken ct)
    {
        var consulta = _db.PurchaseOrders.IgnoreQueryFilters().AsNoTracking()
            .Include(c => c.Items)
            .Include(c => c.Supplier)
            .Where(c => c.TenantId == tenantId);

        if (status is { } s) consulta = consulta.Where(c => c.Status == s);
        if (fornecedorId is { } f) consulta = consulta.Where(c => c.SupplierId == f);
        if (osId is { } o) consulta = consulta.Where(c => c.ServiceOrderId == o);

        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = busca.Trim();
            // Número do pedido ("12") ou nome do fornecedor / descrição de item.
            var comoNumero = int.TryParse(termo, out var n) ? n : (int?)null;
            var like = Services.Catalog.CatalogText.TermoLike(termo);
            consulta = consulta.Where(c =>
                (comoNumero != null && c.Number == comoNumero)
                || (c.Supplier != null && EF.Functions.Like(c.Supplier.SearchText, $"%{like}%"))
                || c.Items.Any(i => EF.Functions.Like(i.Description, $"%{termo}%")));
        }

        var total = await consulta.CountAsync(ct);

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var abertasQuery = _db.PurchaseOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.TenantId == tenantId
                        && (c.Status == PurchaseOrderStatus.Draft || c.Status == PurchaseOrderStatus.Sent
                            || c.Status == PurchaseOrderStatus.PartiallyReceived));

        var resumo = new ResumoDeCompras(
            await abertasQuery.CountAsync(ct),
            await abertasQuery.CountAsync(c => c.ExpectedAt != null && c.ExpectedAt < hoje, ct),
            await abertasQuery.SumAsync(c => (decimal?)c.Total, ct) ?? 0m);

        var compras = await consulta
            // Abertas primeiro (é onde há algo a fazer), depois a mais recente.
            .OrderByDescending(c => c.Status == PurchaseOrderStatus.Draft || c.Status == PurchaseOrderStatus.Sent
                                    || c.Status == PurchaseOrderStatus.PartiallyReceived)
            .ThenByDescending(c => c.CreatedAt)
            .Skip(Math.Max(0, skip))
            .Take(Math.Clamp(take, 1, 100))
            .ToListAsync(ct);

        var osIds = compras.Where(c => c.ServiceOrderId != null).Select(c => c.ServiceOrderId!.Value).Distinct().ToList();
        var ordens = osIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
                .Where(o => o.TenantId == tenantId && osIds.Contains(o.Id))
                .ToDictionaryAsync(o => o.Id, o => o.Number, ct);

        var itens = compras.Select(c => new CompraComContexto(
            c,
            c.Supplier?.Name ?? "Fornecedor removido",
            c.ServiceOrderId is { } id && ordens.TryGetValue(id, out var numero) ? numero : null,
            PercentRecebido(c),
            c.Supplier?.Phone,
            Domain.Common.Telefone.EhCelular(c.Supplier?.Phone))).ToList();

        return new PaginaDeCompras(itens, total, resumo);
    }

    /// <summary>Quanto do pedido já chegou, em %, pela QUANTIDADE (não pelo valor): é o que a barra mostra.</summary>
    public static decimal PercentRecebido(PurchaseOrder compra)
    {
        var pedido = compra.Items.Sum(i => i.Quantity);
        if (pedido <= 0m) return 0m;
        var recebido = compra.Items.Sum(i => Math.Min(i.ReceivedQuantity, i.Quantity));
        return Math.Round(recebido / pedido * 100m, 1, MidpointRounding.AwayFromZero);
    }

    // ═════════════════════════ criação e edição ═════════════════════════

    public Task<ResultadoDeCompra> CriarAsync(NovaCompra compra, CancellationToken ct) =>
        TransacaoDoEstoque.NaTransacaoAsync(_db, () => CriarInternoAsync(compra, ct), r => r.Ok, ct);

    private async Task<ResultadoDeCompra> CriarInternoAsync(NovaCompra pedido, CancellationToken ct)
    {
        if (await ValidarAsync(pedido, ct) is { } erro) return ResultadoDeCompra.Falha(erro);

        var compra = new PurchaseOrder
        {
            TenantId = pedido.TenantId,
            Number = await _numeros.NextAsync(pedido.TenantId, NumberSequenceKeys.PurchaseOrder, ct),
            SupplierId = pedido.FornecedorId,
            Status = PurchaseOrderStatus.Draft,
            ExpectedAt = pedido.Previsao,
            ServiceOrderId = pedido.OsId,
            Notes = Corta(pedido.Observacoes, 2000),
            CreatedById = pedido.AtorId,
        };
        _db.PurchaseOrders.Add(compra);

        if (await MontarItensAsync(compra, pedido, ct) is { } erroItens) return ResultadoDeCompra.Falha(erroItens);

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário",
            EstoqueEventKeys.EntidadeCompra, compra.Id, "estoque.compra.criada",
            new { numero = compra.Number, fornecedorId = compra.SupplierId, itens = compra.Items.Count, total = compra.Total, osId = compra.ServiceOrderId });

        await _uow.CommitAsync(ct);
        return new ResultadoDeCompra(true, compra);
    }

    public Task<ResultadoDeCompra> AtualizarAsync(Guid id, NovaCompra compra, CancellationToken ct) =>
        TransacaoDoEstoque.NaTransacaoAsync(_db, () => AtualizarInternoAsync(id, compra, ct), r => r.Ok, ct);

    private async Task<ResultadoDeCompra> AtualizarInternoAsync(Guid id, NovaCompra pedido, CancellationToken ct)
    {
        var compra = await _db.PurchaseOrders.IgnoreQueryFilters()
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.Id == id && c.TenantId == pedido.TenantId, ct);
        if (compra is null) return ResultadoDeCompra.Falha(EstoqueErro.NaoAchou("Pedido de compra não encontrado."));

        if (!compra.PodeEditarItens)
            return ResultadoDeCompra.Falha(EstoqueErro.Conflita(
                $"Este pedido está {EstoqueTextos.StatusDeCompra(compra.Status).ToLowerInvariant()} e não pode mais ser editado. " +
                "Crie outro pedido ou receba o que chegou.",
                new { status = compra.Status.ToString() }));

        if (await ValidarAsync(pedido, ct) is { } erro) return ResultadoDeCompra.Falha(erro);

        var antes = new { compra.SupplierId, compra.ExpectedAt, itens = compra.Items.Count, compra.Total };

        compra.SupplierId = pedido.FornecedorId;
        compra.ExpectedAt = pedido.Previsao;
        compra.ServiceOrderId = pedido.OsId;
        compra.Notes = Corta(pedido.Observacoes, 2000);

        // Rascunho: os itens são substituídos por inteiro. Casar linha a linha daria a ilusão de
        // histórico num pedido que ninguém viu ainda.
        _db.PurchaseOrderItems.RemoveRange(compra.Items);
        compra.Items.Clear();
        if (await MontarItensAsync(compra, pedido, ct) is { } erroItens) return ResultadoDeCompra.Falha(erroItens);

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário",
            EstoqueEventKeys.EntidadeCompra, compra.Id, "estoque.compra.editada",
            new { numero = compra.Number, antes, depois = new { compra.SupplierId, compra.ExpectedAt, itens = compra.Items.Count, compra.Total } });

        await _uow.CommitAsync(ct);
        return new ResultadoDeCompra(true, compra);
    }

    private async Task<EstoqueErro?> ValidarAsync(NovaCompra pedido, CancellationToken ct)
    {
        if (pedido.Itens.Count == 0)
            return EstoqueErro.Invalido("Inclua pelo menos um item no pedido de compra.");
        if (pedido.Itens.Count > MaxItens)
            return EstoqueErro.Invalido($"Pedido com muitos itens (máximo {MaxItens}). Divida em dois pedidos.");

        var fornecedor = await _db.Suppliers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == pedido.FornecedorId && f.TenantId == pedido.TenantId, ct);
        if (fornecedor is null)
            return EstoqueErro.NaoAchou("Fornecedor não encontrado. Cadastre-o em Catálogo › Fornecedores.");
        if (!fornecedor.IsActive)
            return EstoqueErro.Invalido($"O fornecedor {fornecedor.Name} está inativo. Reative-o no catálogo ou escolha outro.");

        foreach (var item in pedido.Itens)
        {
            if (item.Quantidade <= 0m)
                return EstoqueErro.Invalido("Informe uma quantidade maior que zero em cada item.");
            if (item.CustoUnitario < 0m)
                return EstoqueErro.Invalido("O custo unitário não pode ser negativo.");
            if (item.PecaId is null && string.IsNullOrWhiteSpace(item.Descricao))
                return EstoqueErro.Invalido("Cada item precisa de uma peça do catálogo ou de uma descrição.");
        }

        var pecaIds = pedido.Itens.Where(i => i.PecaId != null).Select(i => i.PecaId!.Value).Distinct().ToList();
        if (pecaIds.Count > 0)
        {
            var existentes = await _db.Parts.IgnoreQueryFilters().AsNoTracking()
                .Where(p => p.TenantId == pedido.TenantId && pecaIds.Contains(p.Id))
                .CountAsync(ct);
            if (existentes != pecaIds.Count)
                return EstoqueErro.NaoAchou("Uma das peças do pedido não existe no catálogo desta oficina.");
        }

        return null;
    }

    /// <summary>Monta as linhas (resolvendo o nome da peça quando a descrição vier vazia) e recalcula o total.</summary>
    private async Task<EstoqueErro?> MontarItensAsync(PurchaseOrder compra, NovaCompra pedido, CancellationToken ct)
    {
        var pecaIds = pedido.Itens.Where(i => i.PecaId != null).Select(i => i.PecaId!.Value).Distinct().ToList();
        var nomes = pecaIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _db.Parts.IgnoreQueryFilters().AsNoTracking()
                .Where(p => p.TenantId == pedido.TenantId && pecaIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.Name, ct);

        var ordem = 10;
        foreach (var origem in pedido.Itens)
        {
            var descricao = origem.Descricao?.Trim();
            if (string.IsNullOrWhiteSpace(descricao) && origem.PecaId is { } id)
                descricao = nomes.GetValueOrDefault(id);
            if (string.IsNullOrWhiteSpace(descricao))
                return EstoqueErro.Invalido("Cada item precisa de uma peça do catálogo ou de uma descrição.");

            var item = new PurchaseOrderItem
            {
                TenantId = pedido.TenantId,
                PurchaseOrderId = compra.Id,
                PartId = origem.PecaId,
                Description = Corta(descricao, 200)!,
                Quantity = StockService.Quantidade(origem.Quantidade),
                UnitCost = StockService.Dinheiro(origem.CustoUnitario),
                PartRequestId = origem.PartRequestId,
                SortOrder = ordem,
            };
            compra.Items.Add(item);
            _db.PurchaseOrderItems.Add(item);
            ordem += 10;
        }

        compra.Total = StockService.Dinheiro(compra.Items.Sum(i => i.Quantity * i.UnitCost));

        // Pendura o item de compra no pedido de peça do pátio e repassa a previsão: é o que o
        // mecânico vê como "chega dia 09". VincularEstoqueAsync não muda status nem publica evento.
        if (Pedidos is { } porta)
        {
            foreach (var item in compra.Items.Where(i => i.PartRequestId != null))
                await porta.VincularEstoqueAsync(pedido.TenantId, item.PartRequestId!.Value, null, item.Id,
                    pedido.Previsao, null, ct);
        }

        return null;
    }

    // ═════════════════════════ enviar e cancelar ═════════════════════════

    public Task<ResultadoDeCompra> EnviarAsync(AcaoNaCompra acao, CancellationToken ct) =>
        TransacaoDoEstoque.NaTransacaoAsync(_db, () => EnviarInternoAsync(acao, ct), r => r.Ok, ct);

    private async Task<ResultadoDeCompra> EnviarInternoAsync(AcaoNaCompra acao, CancellationToken ct)
    {
        var compra = await _db.PurchaseOrders.IgnoreQueryFilters()
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.Id == acao.CompraId && c.TenantId == acao.TenantId, ct);
        if (compra is null) return ResultadoDeCompra.Falha(EstoqueErro.NaoAchou("Pedido de compra não encontrado."));

        // Idempotente: dois toques no botão não viram dois envios.
        if (compra.Status == PurchaseOrderStatus.Sent) return new ResultadoDeCompra(true, compra);

        if (compra.Status != PurchaseOrderStatus.Draft)
            return ResultadoDeCompra.Falha(EstoqueErro.Conflita(
                $"Este pedido está {EstoqueTextos.StatusDeCompra(compra.Status).ToLowerInvariant()} e não pode ser enviado de novo.",
                new { status = compra.Status.ToString() }));

        if (compra.Items.Count == 0)
            return ResultadoDeCompra.Falha(EstoqueErro.Invalido("Inclua ao menos um item antes de enviar o pedido."));

        compra.Status = PurchaseOrderStatus.Sent;
        compra.SentAt = DateTime.UtcNow;

        _log.Log(acao.TenantId, acao.AtorId, acao.AtorNome ?? "Usuário",
            EstoqueEventKeys.EntidadeCompra, compra.Id, "estoque.compra.enviada",
            new { numero = compra.Number, fornecedorId = compra.SupplierId, total = compra.Total, previsao = compra.ExpectedAt });

        await _uow.CommitAsync(ct);
        return new ResultadoDeCompra(true, compra);
    }

    public Task<ResultadoDeCompra> CancelarAsync(AcaoNaCompra acao, CancellationToken ct) =>
        TransacaoDoEstoque.NaTransacaoAsync(_db, () => CancelarInternoAsync(acao, ct), r => r.Ok, ct);

    private async Task<ResultadoDeCompra> CancelarInternoAsync(AcaoNaCompra acao, CancellationToken ct)
    {
        var compra = await _db.PurchaseOrders.IgnoreQueryFilters()
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.Id == acao.CompraId && c.TenantId == acao.TenantId, ct);
        if (compra is null) return ResultadoDeCompra.Falha(EstoqueErro.NaoAchou("Pedido de compra não encontrado."));

        if (compra.Status == PurchaseOrderStatus.Cancelled) return new ResultadoDeCompra(true, compra);

        if (!compra.PodeCancelar)
            return ResultadoDeCompra.Falha(EstoqueErro.Conflita(
                "Este pedido já teve peça recebida: cancelar apagaria uma entrada que existe de verdade. " +
                "Receba o que falta ou deixe como recebido em parte.",
                new { status = compra.Status.ToString(), recebido = PercentRecebido(compra) }));

        compra.Status = PurchaseOrderStatus.Cancelled;
        compra.CancelledAt = DateTime.UtcNow;
        compra.CancelReason = Corta(acao.Motivo, 200);

        _log.Log(acao.TenantId, acao.AtorId, acao.AtorNome ?? "Usuário",
            EstoqueEventKeys.EntidadeCompra, compra.Id, "estoque.compra.cancelada",
            new { numero = compra.Number, motivo = compra.CancelReason });

        await _uow.CommitAsync(ct);
        return new ResultadoDeCompra(true, compra);
    }

    // ═════════════════════════ recebimento ═════════════════════════

    public Task<ResultadoDeRecebimento> ReceberAsync(Recebimento recebimento, CancellationToken ct) =>
        TransacaoDoEstoque.NaTransacaoAsync(_db, () => ReceberInternoAsync(recebimento, ct), r => r.Ok, ct);

    private async Task<ResultadoDeRecebimento> ReceberInternoAsync(Recebimento recebimento, CancellationToken ct)
    {
        var compra = await _db.PurchaseOrders.IgnoreQueryFilters()
            .Include(c => c.Items)
            .Include(c => c.Supplier)
            .FirstOrDefaultAsync(c => c.Id == recebimento.CompraId && c.TenantId == recebimento.TenantId, ct);
        if (compra is null) return ResultadoDeRecebimento.Falha(EstoqueErro.NaoAchou("Pedido de compra não encontrado."));

        if (compra.Status is PurchaseOrderStatus.Cancelled)
            return ResultadoDeRecebimento.Falha(EstoqueErro.Conflita(
                "Este pedido foi cancelado. Crie outro pedido para registrar a chegada.",
                new { status = compra.Status.ToString() }));

        if (recebimento.Itens.Count == 0)
            return ResultadoDeRecebimento.Falha(EstoqueErro.Invalido("Informe o que chegou em pelo menos um item."));

        if (recebimento.Itens.Select(i => i.ItemId).Distinct().Count() != recebimento.Itens.Count)
            return ResultadoDeRecebimento.Falha(EstoqueErro.Invalido("O mesmo item aparece duas vezes na conferência."));

        var motivo = EstoqueTextos.MotivoDeEntradaDeCompra(compra.Number, compra.Supplier?.Name ?? "fornecedor");
        var movimentos = new List<StockMovement>();
        var transicoes = new List<string>();
        var destravados = 0;
        var linhasRecebidas = 0;

        foreach (var conferencia in recebimento.Itens)
        {
            var item = compra.Items.FirstOrDefault(i => i.Id == conferencia.ItemId);
            if (item is null)
                return ResultadoDeRecebimento.Falha(EstoqueErro.NaoAchou("Um dos itens da conferência não é deste pedido."));

            if (conferencia.QuantidadeRecebida < 0m)
                return ResultadoDeRecebimento.Falha(EstoqueErro.Invalido("Quantidade recebida não pode ser negativa."));
            if (conferencia.CustoUnitario is < 0m)
                return ResultadoDeRecebimento.Falha(EstoqueErro.Invalido("O custo unitário não pode ser negativo."));

            var quantidade = StockService.Quantidade(conferencia.QuantidadeRecebida);
            if (quantidade == 0m) continue;

            // Custo da NOTA quando informado; o do pedido como fallback.
            var custo = StockService.Dinheiro(conferencia.CustoUnitario ?? item.UnitCost);

            // 1) Entrada no estoque (só com peça do catálogo: sem peça não há saldo onde lançar).
            if (item.PartId is { } pecaId)
            {
                var aplicado = await _estoque.AplicarAsync(new Lancamento(
                    recebimento.TenantId, pecaId, StockMovementType.In, quantidade, custo,
                    Motivo: motivo, AtorId: recebimento.AtorId, OsId: compra.ServiceOrderId,
                    PurchaseOrderId: compra.Id, PartRequestId: item.PartRequestId), ct);

                if (!aplicado.Ok) return ResultadoDeRecebimento.Falha(aplicado.Erro!);
                movimentos.Add(aplicado.Movimento!);
            }

            item.ReceivedQuantity = StockService.Quantidade(item.ReceivedQuantity + quantidade);

            // O custo real da nota passa a valer no item: é o que o histórico de compras tem de mostrar.
            if (conferencia.CustoUnitario is not null) item.UnitCost = custo;

            linhasRecebidas++;

            // 2) A peça chegou para um pedido do pátio → baixa e `Delivered` (T25), pela porta do
            //    `execucao`. É isto que tira a OS de "aguardando peças" (API §17; EST-03).
            if (item.PartRequestId is { } pedidoId && item.Recebido)
            {
                var entrega = await _estoque.EntregarPedidoSemCommitAsync(new AcaoNoPedido(
                    recebimento.TenantId, pedidoId, recebimento.AtorId ?? Guid.Empty, recebimento.Papel,
                    recebimento.AtorNome, recebimento.Nota), ct);

                if (entrega.Ok)
                {
                    destravados++;
                    if (entrega.Movimento is not null) movimentos.Add(entrega.Movimento);
                    if (entrega.Transicao is { } t) transicoes.Add(t);
                }
                else if (entrega.SemModuloExecucao)
                {
                    // Sem o módulo Pátio na instalação o recebimento é só entrada de estoque, e isso
                    // está certo: não há pedido de peça para destravar.
                }
                else if (entrega.Pedido is null && entrega.Erro is { NaoEncontrado: true })
                {
                    // Pedido apagado entre a criação da compra e a chegada: a entrada vale, o resto não.
                }
                else
                {
                    return ResultadoDeRecebimento.Falha(entrega.Erro!);
                }
            }
        }

        if (linhasRecebidas == 0)
            return ResultadoDeRecebimento.Falha(EstoqueErro.Invalido(
                "Nada foi informado como recebido. Preencha a quantidade de ao menos um item."));

        // 3) Status do pedido, já sabendo o que de fato entrou.
        var tudo = compra.Items.All(i => i.Recebido);
        compra.Status = tudo ? PurchaseOrderStatus.Received : PurchaseOrderStatus.PartiallyReceived;
        compra.ReceivedAt = tudo ? DateTime.UtcNow : null;
        compra.Total = StockService.Dinheiro(compra.Items.Sum(i => i.Quantity * i.UnitCost));

        _log.Log(recebimento.TenantId, recebimento.AtorId, recebimento.AtorNome ?? "Usuário",
            EstoqueEventKeys.EntidadeCompra, compra.Id, "estoque.compra.recebida",
            new
            {
                numero = compra.Number, status = compra.Status.ToString(), linhas = linhasRecebidas,
                movimentos = movimentos.Count, pedidosDestravados = destravados, transicoes,
                recebidoPercent = PercentRecebido(compra),
            });

        // 4) A conta a pagar do fornecedor (FIN-05), NA MESMA TRANSAÇÃO do recebimento.
        //
        // A porta é OPCIONAL de propósito (`GetService`, não injeção): numa instalação com estoque
        // e sem financeiro ela não existe, e o recebimento tem de funcionar idêntico. Só no
        // recebimento TOTAL — no parcial o `Total` ainda vai mudar, e duas entregas gerariam duas
        // contas do mesmo pedido.
        if (tudo && _sp.GetService<Finance.IPayableAutomationPort>() is { } contas)
        {
            await contas.DoPedidoDeCompraAsync(compra, recebimento.AtorId, ct);
        }

        try
        {
            await _uow.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ResultadoDeRecebimento.Falha(new EstoqueErro(EstoqueErro.Codigos.ConflitoEdicao,
                "Outra pessoa movimentou uma destas peças agora. Recarregue a conferência e confira o saldo."));
        }

        return new ResultadoDeRecebimento(true, compra, movimentos, destravados, transicoes);
    }

    private static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }
}
