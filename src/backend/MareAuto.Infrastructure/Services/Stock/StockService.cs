using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Execution;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Stock;

/// <summary>
/// <see cref="IStockService"/> — saldo, reserva, baixa e custo médio ponderado (EST-01, EST-02,
/// EST-04, EST-05).
///
/// ── AS TRÊS REGRAS QUE SUSTENTAM O MÓDULO ────────────────────────────────────
///
/// <b>1. Saldo e histórico mudam juntos, sempre.</b> <see cref="AplicarAsync"/> é o único caminho que
/// escreve <c>Part.StockQuantity</c>, <c>Part.ReservedQuantity</c> e <c>Part.AverageCost</c>, e ele
/// grava o <see cref="StockMovement"/> com <c>BalanceAfter</c>/<c>ReservedAfter</c> na mesma
/// operação. Não existe "corrigir o saldo na mão": corrigir é lançar um <c>Adjustment</c>.
///
/// <b>2. O custo médio só se move na ENTRADA com custo</b> (<see cref="CustoMedioPonderado"/>). Baixa,
/// devolução, ajuste e reserva não mexem nele. É a regra mais importante do módulo em termos de
/// dinheiro: custo médio errado contamina preço de peça, comissão e relatório, e ninguém percebe por
/// meses. A devolução em especial volta pelo MESMO custo com que saiu — ponderar de novo contaria a
/// compra duas vezes e subiria o preço de uma peça que nunca foi comprada outra vez.
///
/// <b>3. <c>PartRequest.Status</c> é do módulo <c>execucao</c>.</b> Separar, entregar e cancelar
/// passam pelo <see cref="IPartRequestService.AtualizarAsync"/> — é ele que aplica T25 e publica
/// <c>service_order.parts_received</c>. Aqui só se pendura o id do movimento com
/// <see cref="IPartRequestService.VincularEstoqueAsync"/>, que não muda status nem publica evento.
/// O serviço é resolvido por <see cref="IServiceProvider.GetService"/>: o estoque sobe sem o pátio.
/// </summary>
public sealed class StockService : IStockService
{
    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IServiceProvider _sp;
    private readonly ILogger<StockService> _logger;

    public StockService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IServiceProvider sp,
        ILogger<StockService> logger)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _sp = sp;
        _logger = logger;
    }

    /// <summary>Casas decimais de quantidade (<c>decimal(12,3)</c> em DOMINIO §2.16).</summary>
    public const int CasasDeQuantidade = 3;

    /// <summary>Casas decimais de dinheiro (<c>decimal(12,2)</c>).</summary>
    public const int CasasDeDinheiro = 2;

    /// <summary>Porta opcional do módulo <c>execucao</c>; <c>null</c> quando ele não está na árvore.</summary>
    private IPartRequestService? Pedidos => _sp.GetService<IPartRequestService>();

    // ═════════════════════════ aritmética (pura, testável) ═════════════════════════

    /// <summary>
    /// Custo médio ponderado depois de uma entrada (EST-01).
    ///
    /// <code>
    /// novo = (saldoAntes × custoAntes + quantidade × custoDaEntrada) ÷ (saldoAntes + quantidade)
    /// </code>
    ///
    /// Os quatro casos de borda, todos deliberados:
    /// <list type="number">
    ///   <item><b>Entrada sem custo</b> → custo médio NÃO muda. Entrada de devolução de cliente ou
    ///   de brinde do fornecedor não tem preço; ponderar por zero jogaria o custo da peça para baixo
    ///   e o markup inteiro iria com ele.</item>
    ///   <item><b>Sem saldo anterior</b> (zero ou negativo) → a entrada DEFINE o custo. Não há
    ///   estoque antigo para pesar, e manter o custo de um saldo que acabou é carregar o preço de
    ///   uma compra que já foi toda consumida.</item>
    ///   <item><b>Sem custo médio anterior</b> (peça nova, ou nunca comprada pelo sistema) → idem.</item>
    ///   <item><b>Quantidade zero ou negativa</b> → não é entrada; devolve o custo como estava.</item>
    /// </list>
    /// Arredonda em 2 casas com <c>AwayFromZero</c> (regra comercial brasileira), igual ao resto do
    /// dinheiro do sistema.
    /// </summary>
    public static decimal? CustoMedioPonderado(decimal saldoAntes, decimal? custoAntes, decimal quantidadeEntrada,
        decimal? custoDaEntrada)
    {
        if (custoDaEntrada is not { } entrada || quantidadeEntrada <= 0m) return custoAntes;
        if (entrada < 0m) return custoAntes;

        var saldoDepois = saldoAntes + quantidadeEntrada;
        if (saldoAntes <= 0m || saldoDepois <= 0m) return Dinheiro(entrada);
        if (custoAntes is not { } anterior || anterior <= 0m) return Dinheiro(entrada);

        return Dinheiro((saldoAntes * anterior + quantidadeEntrada * entrada) / saldoDepois);
    }

    public static decimal Dinheiro(decimal valor) => Math.Round(valor, CasasDeDinheiro, MidpointRounding.AwayFromZero);

    public static decimal Quantidade(decimal valor) => Math.Round(valor, CasasDeQuantidade, MidpointRounding.AwayFromZero);

    /// <summary>Sinal do movimento pelo tipo (DOMINIO §2.16: "sinal pelo tipo").</summary>
    public static decimal ComSinal(StockMovementType tipo, decimal quantidade) => tipo switch
    {
        // O ajuste JÁ vem com sinal: é o delta da contagem, e pode ser para cima ou para baixo.
        StockMovementType.Adjustment => Quantidade(quantidade),
        StockMovementType.Out or StockMovementType.ReservationRelease => -Quantidade(Math.Abs(quantidade)),
        _ => Quantidade(Math.Abs(quantidade)),
    };

    /// <summary>Tipos que o endpoint de movimento manual aceita (API §17).</summary>
    public static readonly StockMovementType[] TiposManuais =
        [StockMovementType.In, StockMovementType.Out, StockMovementType.Adjustment, StockMovementType.Return];

    // ═════════════════════════ leitura ═════════════════════════

    public async Task<PaginaDeSaldos> SaldosAsync(Guid tenantId, bool apenasAbaixoDoMinimo, string? busca, int skip,
        int take, CancellationToken ct)
    {
        var consulta = _db.Parts.IgnoreQueryFilters().AsNoTracking().Where(p => p.TenantId == tenantId);

        var termo = Normalizar(busca);
        if (termo.Length > 0) consulta = consulta.Where(p => EF.Functions.Like(p.SearchText, $"%{termo}%"));

        // "Abaixo do mínimo" é sobre o DISPONÍVEL (físico − reservado): peça reservada para o carro
        // do elevador não serve para o próximo cliente.
        if (apenasAbaixoDoMinimo)
            consulta = consulta.Where(p => p.MinStockQuantity != null && p.MinStockQuantity > 0m
                                           && p.StockQuantity - p.ReservedQuantity < p.MinStockQuantity);

        var total = await consulta.CountAsync(ct);

        // Resumo sobre TODAS as peças do tenant (não o recorte filtrado): é o número do topo da tela.
        var resumo = await ResumoAsync(tenantId, ct);

        var pagina = await consulta
            // Abaixo do mínimo primeiro (TELAS §3.19), depois o nome.
            .OrderByDescending(p => p.MinStockQuantity != null && p.MinStockQuantity > 0m
                                    && p.StockQuantity - p.ReservedQuantity < p.MinStockQuantity)
            .ThenBy(p => p.Name)
            .Skip(Math.Max(0, skip))
            .Take(Math.Clamp(take, 1, 200))
            .Select(p => new
            {
                p.Id, p.Sku, p.Name, p.Unit, p.StockQuantity, p.ReservedQuantity, p.MinStockQuantity,
                p.Location, p.AverageCost, p.SalePrice, p.PreferredSupplierId, p.IsActive,
                FornecedorNome = p.PreferredSupplier == null ? null : p.PreferredSupplier.Name,
            })
            .ToListAsync(ct);

        var itens = pagina.Select(p =>
        {
            var disponivel = Quantidade(p.StockQuantity - p.ReservedQuantity);
            var minimo = p.MinStockQuantity;
            var abaixo = minimo is > 0m && disponivel < minimo;
            return new SaldoDePeca(
                p.Id, p.Sku, p.Name, p.Unit,
                Quantidade(p.StockQuantity), Quantidade(p.ReservedQuantity), disponivel,
                minimo, p.Location, p.AverageCost, p.SalePrice,
                abaixo,
                abaixo ? Quantidade(minimo!.Value - disponivel) : 0m,
                p.PreferredSupplierId, p.FornecedorNome, p.IsActive);
        }).ToList();

        return new PaginaDeSaldos(itens, total, resumo);
    }

    private async Task<ResumoDeEstoque> ResumoAsync(Guid tenantId, CancellationToken ct)
    {
        var linhas = await _db.Parts.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive)
            .Select(p => new { p.StockQuantity, p.ReservedQuantity, p.MinStockQuantity, p.AverageCost })
            .ToListAsync(ct);

        var abaixo = linhas.Count(l => l.MinStockQuantity is > 0m
                                       && l.StockQuantity - l.ReservedQuantity < l.MinStockQuantity);

        // Saldo negativo não vale dinheiro: contaria como crédito num relatório de patrimônio.
        var valor = linhas.Sum(l => Math.Max(0m, l.StockQuantity) * (l.AverageCost ?? 0m));

        return new ResumoDeEstoque(linhas.Count, abaixo, Dinheiro(valor),
            Quantidade(linhas.Sum(l => l.ReservedQuantity)));
    }

    public async Task<PaginaDeMovimentos> MovimentosAsync(Guid tenantId, Guid? pecaId, StockMovementType? tipo,
        DateOnly? de, DateOnly? ate, Guid? osId, int skip, int take, CancellationToken ct)
    {
        var consulta = _db.StockMovements.IgnoreQueryFilters().AsNoTracking().Where(m => m.TenantId == tenantId);

        if (pecaId is { } peca) consulta = consulta.Where(m => m.PartId == peca);
        if (tipo is { } t) consulta = consulta.Where(m => m.Type == t);
        if (osId is { } os) consulta = consulta.Where(m => m.ServiceOrderId == os);

        // `de`/`ate` são datas locais da oficina vindas da query; o endpoint já converteu para UTC
        // o que precisava. Aqui o corte é inclusivo nos dois lados — "de 01/12 até 01/12" tem de
        // trazer o dia 1 inteiro, e não nada.
        if (de is { } inicio) { var limite = inicio.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); consulta = consulta.Where(m => m.CreatedAt >= limite); }
        if (ate is { } fim) { var limite = fim.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); consulta = consulta.Where(m => m.CreatedAt < limite); }

        var total = await consulta.CountAsync(ct);

        var movimentos = await consulta
            .OrderByDescending(m => m.CreatedAt)
            .Skip(Math.Max(0, skip))
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(ct);

        if (movimentos.Count == 0) return new PaginaDeMovimentos([], total);

        // Uma consulta por dimensão, não uma por linha.
        var pecaIds = movimentos.Select(m => m.PartId).Distinct().ToList();
        var pecas = await _db.Parts.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == tenantId && pecaIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.Sku, p.Unit })
            .ToDictionaryAsync(p => p.Id, ct);

        var osIds = movimentos.Where(m => m.ServiceOrderId != null).Select(m => m.ServiceOrderId!.Value).Distinct().ToList();
        var ordens = osIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
                .Where(o => o.TenantId == tenantId && osIds.Contains(o.Id))
                .ToDictionaryAsync(o => o.Id, o => o.Number, ct);

        var compraIds = movimentos.Where(m => m.PurchaseOrderId != null).Select(m => m.PurchaseOrderId!.Value).Distinct().ToList();
        var compras = compraIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.PurchaseOrders.IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.TenantId == tenantId && compraIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.Number, ct);

        var atorIds = movimentos.Where(m => m.ActorId != null).Select(m => m.ActorId!.Value).Distinct().ToList();
        var atores = atorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _db.AppUsers.IgnoreQueryFilters().AsNoTracking()
                .Where(u => u.TenantId == tenantId && atorIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        var itens = movimentos.Select(m =>
        {
            var p = pecas.GetValueOrDefault(m.PartId);
            return new MovimentoComContexto(
                m,
                p?.Name ?? "Peça removida",
                p?.Sku ?? "—",
                p?.Unit ?? "UN",
                Numero(ordens, m.ServiceOrderId),
                Numero(compras, m.PurchaseOrderId),
                m.ActorId is { } a ? atores.GetValueOrDefault(a) : null);
        }).ToList();

        return new PaginaDeMovimentos(itens, total);
    }

    public async Task<IReadOnlyList<Part>> AbaixoDoMinimoAsync(Guid tenantId, CancellationToken ct) =>
        await _db.Parts.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive
                        && p.MinStockQuantity != null && p.MinStockQuantity > 0m
                        && p.StockQuantity - p.ReservedQuantity < p.MinStockQuantity)
            .OrderBy(p => p.Name)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<SugestaoDeReposicao>> ReposicaoAsync(Guid tenantId, CancellationToken ct)
    {
        // 1) O que está abaixo do mínimo.
        var abaixo = await _db.Parts.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive
                        && p.MinStockQuantity != null && p.MinStockQuantity > 0m
                        && p.StockQuantity - p.ReservedQuantity < p.MinStockQuantity)
            .Select(p => new { p.Id, p.Sku, p.Name, p.Unit, p.StockQuantity, p.ReservedQuantity, p.MinStockQuantity, p.AverageCost, p.PreferredSupplierId })
            .ToListAsync(ct);

        // 2) Pedidos de peça do pátio em aberto COM peça do catálogo — mesmo que a peça esteja acima
        //    do mínimo, se o pátio pediu e não há disponível, tem de aparecer aqui.
        var pedidos = await _db.PartRequests.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.PartId != null
                        && (r.Status == PartRequestStatus.Requested || r.Status == PartRequestStatus.Picked))
            .Select(r => new { PecaId = r.PartId!.Value, r.Quantity, r.Urgency })
            .ToListAsync(ct);

        var porPeca = pedidos.GroupBy(r => r.PecaId).ToDictionary(
            g => g.Key,
            g => (Qtd: g.Sum(x => x.Quantity), Abertos: g.Count(), Bloqueante: g.Any(x => x.Urgency == PartRequestUrgency.Blocking)));

        // 3) O que já está pedido a fornecedor e não chegou — descontar é o que evita comprar duas vezes.
        var emCompra = await _db.PurchaseOrderItems.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.PartId != null
                        && i.PurchaseOrder != null
                        && (i.PurchaseOrder.Status == PurchaseOrderStatus.Draft
                            || i.PurchaseOrder.Status == PurchaseOrderStatus.Sent
                            || i.PurchaseOrder.Status == PurchaseOrderStatus.PartiallyReceived)
                        && i.Quantity > i.ReceivedQuantity)
            .Select(i => new { PecaId = i.PartId!.Value, Pendente = i.Quantity - i.ReceivedQuantity })
            .ToListAsync(ct);
        var caminho = emCompra.GroupBy(i => i.PecaId).ToDictionary(g => g.Key, g => g.Sum(x => x.Pendente));

        // União das duas origens: peça abaixo do mínimo + peça que o pátio pediu e não está na lista.
        var idsExtra = porPeca.Keys.Except(abaixo.Select(a => a.Id)).ToList();
        var extras = await _db.Parts.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == tenantId && idsExtra.Contains(p.Id))
            .Select(p => new { p.Id, p.Sku, p.Name, p.Unit, p.StockQuantity, p.ReservedQuantity, p.MinStockQuantity, p.AverageCost, p.PreferredSupplierId })
            .ToListAsync(ct);

        var fornecedorIds = abaixo.Concat(extras).Where(p => p.PreferredSupplierId != null)
            .Select(p => p.PreferredSupplierId!.Value).Distinct().ToList();
        var fornecedores = fornecedorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _db.Suppliers.IgnoreQueryFilters().AsNoTracking()
                .Where(f => f.TenantId == tenantId && fornecedorIds.Contains(f.Id))
                .ToDictionaryAsync(f => f.Id, f => f.Name, ct);

        var sugestoes = abaixo.Concat(extras).Select(p =>
        {
            var disponivel = Quantidade(p.StockQuantity - p.ReservedQuantity);
            var minimo = p.MinStockQuantity;
            var pedido = porPeca.GetValueOrDefault(p.Id);
            var aCaminho = Quantidade(caminho.GetValueOrDefault(p.Id));

            // Falta para o mínimo + o que o pátio pediu e não tem como atender, menos o que vem a
            // caminho. Nunca negativo.
            var paraMinimo = minimo is > 0m ? Math.Max(0m, minimo.Value - disponivel) : 0m;
            var paraPedidos = Math.Max(0m, pedido.Qtd - Math.Max(0m, disponivel));
            var sugerido = Quantidade(Math.Max(0m, Math.Max(paraMinimo, paraPedidos) - aCaminho));

            return new SugestaoDeReposicao(
                p.Id, p.Sku, p.Name, p.Unit,
                Quantidade(p.StockQuantity), Quantidade(p.ReservedQuantity), disponivel,
                minimo, sugerido, pedido.Abertos, aCaminho, pedido.Bloqueante,
                p.AverageCost, p.PreferredSupplierId,
                p.PreferredSupplierId is { } f ? fornecedores.GetValueOrDefault(f) : null);
        })
        // Carro parado primeiro, depois quem precisa de mais.
        .OrderByDescending(s => s.TemPedidoBloqueante)
        .ThenByDescending(s => s.PedidosAbertos)
        .ThenByDescending(s => s.Sugerido)
        .ThenBy(s => s.Nome)
        .ToList();

        return sugestoes;
    }

    // ═════════════════════════ o único caminho de escrita do saldo ═════════════════════════

    public async Task<ResultadoDeAplicacao> AplicarAsync(Lancamento lancamento, CancellationToken ct)
    {
        if (lancamento.Quantidade == 0m)
            return ResultadoDeAplicacao.Falha(EstoqueErro.Invalido("Informe uma quantidade diferente de zero."));

        // Peça RASTREADA: é ela que vai ter os três campos de saldo atualizados.
        var peca = await _db.Parts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == lancamento.PecaId && p.TenantId == lancamento.TenantId, ct);
        if (peca is null)
            return ResultadoDeAplicacao.Falha(EstoqueErro.NaoAchou("Peça não encontrada no catálogo."));

        var quantidade = ComSinal(lancamento.Tipo, lancamento.Quantidade);
        if (quantidade == 0m)
            return ResultadoDeAplicacao.Falha(EstoqueErro.Invalido(
                "Quantidade muito pequena: o estoque trabalha com até 3 casas decimais."));

        var saldoAntes = peca.StockQuantity;
        var reservadoAntes = peca.ReservedQuantity;
        var custoAntes = peca.AverageCost;

        var saldoDepois = saldoAntes;
        var reservadoDepois = reservadoAntes;

        if (lancamento.Tipo is StockMovementType.Reservation or StockMovementType.ReservationRelease)
        {
            reservadoDepois = Quantidade(reservadoAntes + quantidade);

            // Reservado negativo é bug de código (liberar duas vezes a mesma reserva): corta em zero
            // em vez de propagar o erro para dentro do saldo disponível de todas as telas.
            if (reservadoDepois < 0m) reservadoDepois = 0m;

            if (lancamento.Tipo == StockMovementType.Reservation && Quantidade(saldoAntes - reservadoDepois) < 0m)
            {
                var disponivel = Quantidade(saldoAntes - reservadoAntes);
                return ResultadoDeAplicacao.Falha(EstoqueErro.Operacao(
                    $"Só há {EstoqueTextos.Quantidade(disponivel, peca.Unit)} disponível de {peca.Name}. " +
                    "Gere um pedido de compra ou lance a entrada da peça antes de reservar."));
            }
        }
        else
        {
            saldoDepois = Quantidade(saldoAntes + quantidade);

            if (saldoDepois < 0m)
            {
                var disponivel = Quantidade(saldoAntes - reservadoAntes);
                return ResultadoDeAplicacao.Falha(EstoqueErro.Operacao(
                    $"Saldo insuficiente de {peca.Name}: há {EstoqueTextos.Quantidade(saldoAntes, peca.Unit)} no estoque " +
                    $"({EstoqueTextos.Quantidade(disponivel, peca.Unit)} disponível). " +
                    "Lance a entrada da peça ou ajuste a contagem antes de dar baixa."));
            }

            // `estoque_com_reservas` (API §24): o saldo físico não pode cair abaixo do que já está
            // prometido a uma OS aberta. A peça está comprometida com um carro que está no pátio.
            if (saldoDepois < reservadoDepois)
            {
                return ResultadoDeAplicacao.Falha(EstoqueErro.ComReservas(
                    $"{peca.Name} tem {EstoqueTextos.Quantidade(reservadoAntes, peca.Unit)} reservado para OS aberta. " +
                    "Libere ou entregue os pedidos de peça antes de baixar o saldo abaixo disso.",
                    Quantidade(reservadoAntes)));
            }
        }

        // ── custo médio: só a ENTRADA com custo mexe nele (regra 2 do resumo da classe) ──
        var custoDepois = custoAntes;
        if (lancamento.Tipo == StockMovementType.In)
            custoDepois = CustoMedioPonderado(saldoAntes, custoAntes, quantidade, lancamento.CustoUnitario);

        peca.StockQuantity = saldoDepois;
        peca.ReservedQuantity = reservadoDepois;
        peca.AverageCost = custoDepois;

        // Na baixa o custo unitário registrado é o custo médio VIGENTE: é quanto a peça valia quando
        // saiu, e é o número que o relatório de custo de serviço precisa.
        var custoDoMovimento = lancamento.CustoUnitario
            ?? (lancamento.Tipo is StockMovementType.Out or StockMovementType.Return ? custoAntes : null);

        var movimento = new StockMovement
        {
            TenantId = lancamento.TenantId,
            PartId = peca.Id,
            Type = lancamento.Tipo,
            Quantity = quantidade,
            UnitCost = custoDoMovimento is { } c ? Dinheiro(c) : null,
            BalanceAfter = saldoDepois,
            ReservedAfter = reservadoDepois,
            ServiceOrderId = lancamento.OsId,
            QuoteItemId = lancamento.QuoteItemId,
            PurchaseOrderId = lancamento.PurchaseOrderId,
            PartRequestId = lancamento.PartRequestId,
            Reason = Corta(lancamento.Motivo, 200),
            ActorId = lancamento.AtorId,
        };
        _db.StockMovements.Add(movimento);

        return new ResultadoDeAplicacao(true, movimento, peca);
    }

    // ═════════════════════════ movimento manual e inventário ═════════════════════════

    public Task<ResultadoDeMovimento> MovimentarAsync(NovoMovimento movimento, CancellationToken ct) =>
        TransacaoDoEstoque.NaTransacaoAsync(_db, () => MovimentarInternoAsync(movimento, ct), r => r.Ok, ct);

    private async Task<ResultadoDeMovimento> MovimentarInternoAsync(NovoMovimento pedido, CancellationToken ct)
    {
        if (!TiposManuais.Contains(pedido.Tipo))
            return ResultadoDeMovimento.Falha(EstoqueErro.Operacao(
                "Reserva e liberação de reserva nascem do pedido de peça do pátio, não de lançamento manual. " +
                "Use Entrada, Baixa, Ajuste ou Devolução."));

        if (string.IsNullOrWhiteSpace(pedido.Motivo))
            return ResultadoDeMovimento.Falha(EstoqueErro.Invalido(
                "Diga o motivo do movimento: é o que explica a diferença na conferência de amanhã."));

        if (pedido.Tipo != StockMovementType.Adjustment && pedido.Quantidade <= 0m)
            return ResultadoDeMovimento.Falha(EstoqueErro.Invalido("Informe uma quantidade maior que zero."));

        if (pedido.CustoUnitario is < 0m)
            return ResultadoDeMovimento.Falha(EstoqueErro.Invalido("O custo unitário não pode ser negativo."));

        if (pedido.Tipo == StockMovementType.In && pedido.CustoUnitario is null or 0m)
        {
            // Não é erro: entrada sem custo acontece (devolução de cliente, brinde). Só avisa no log
            // que o custo médio ficou como estava, porque é a dúvida número um de quem confere depois.
            _logger.LogInformation("Entrada de estoque sem custo unitário na peça {PecaId}: custo médio mantido.", pedido.PecaId);
        }

        var aplicado = await AplicarAsync(new Lancamento(
            pedido.TenantId, pedido.PecaId, pedido.Tipo, pedido.Quantidade, pedido.CustoUnitario,
            pedido.Motivo, pedido.AtorId, pedido.OsId), ct);

        if (!aplicado.Ok) return ResultadoDeMovimento.Falha(aplicado.Erro!);

        var peca = aplicado.Peca!;
        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário",
            EstoqueEventKeys.EntidadeMovimento, aplicado.Movimento!.Id, "estoque.movimento",
            new
            {
                pecaId = peca.Id, peca = peca.Name, sku = peca.Sku, tipo = pedido.Tipo.ToString(),
                quantidade = aplicado.Movimento.Quantity, custoUnitario = aplicado.Movimento.UnitCost,
                saldoDepois = peca.StockQuantity, reservadoDepois = peca.ReservedQuantity,
                custoMedio = peca.AverageCost, motivo = pedido.Motivo, osId = pedido.OsId,
            });

        if (await ConfirmarAsync(ct) is { } conflito) return ResultadoDeMovimento.Falha(conflito);

        return new ResultadoDeMovimento(true, aplicado.Movimento, peca, AbaixoDoMinimo(peca));
    }

    public Task<ResultadoDeInventario> InventariarAsync(Inventario inventario, CancellationToken ct) =>
        TransacaoDoEstoque.NaTransacaoAsync(_db, () => InventariarInternoAsync(inventario, ct), r => r.Ok, ct);

    private async Task<ResultadoDeInventario> InventariarInternoAsync(Inventario inventario, CancellationToken ct)
    {
        if (inventario.Contagens.Count == 0)
            return ResultadoDeInventario.Falha(EstoqueErro.Invalido("Informe pelo menos uma peça contada."));

        if (inventario.Contagens.Any(c => c.Contado < 0m))
            return ResultadoDeInventario.Falha(EstoqueErro.Invalido("Contagem não pode ser negativa."));

        // Peça repetida na mesma contagem é erro de digitação, não dois ajustes.
        if (inventario.Contagens.Select(c => c.PecaId).Distinct().Count() != inventario.Contagens.Count)
            return ResultadoDeInventario.Falha(EstoqueErro.Invalido("A mesma peça aparece duas vezes na contagem."));

        var ids = inventario.Contagens.Select(c => c.PecaId).ToList();
        var pecas = await _db.Parts.IgnoreQueryFilters()
            .Where(p => p.TenantId == inventario.TenantId && ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        var faltando = ids.Where(id => !pecas.ContainsKey(id)).ToList();
        if (faltando.Count > 0)
            return ResultadoDeInventario.Falha(EstoqueErro.NaoAchou(
                $"{faltando.Count} peça(s) da contagem não existe(m) no catálogo desta oficina."));

        var motivo = string.IsNullOrWhiteSpace(inventario.Motivo) ? EstoqueTextos.MotivoDeInventario : inventario.Motivo!;
        var movimentos = new List<StockMovement>();
        var semDiferenca = 0;

        foreach (var contagem in inventario.Contagens)
        {
            var peca = pecas[contagem.PecaId];
            var delta = Quantidade(contagem.Contado - peca.StockQuantity);

            // Sem diferença, sem movimento: inventário que lança zero polui o extrato e esconde o
            // que mudou de verdade.
            if (delta == 0m) { semDiferenca++; continue; }

            var aplicado = await AplicarAsync(new Lancamento(
                inventario.TenantId, peca.Id, StockMovementType.Adjustment, delta,
                Motivo: $"{motivo} (sistema {EstoqueTextos.Quantidade(peca.StockQuantity, peca.Unit)} → contado {EstoqueTextos.Quantidade(contagem.Contado, peca.Unit)})",
                AtorId: inventario.AtorId), ct);

            if (!aplicado.Ok) return ResultadoDeInventario.Falha(aplicado.Erro!);
            movimentos.Add(aplicado.Movimento!);

            _log.Log(inventario.TenantId, inventario.AtorId, inventario.AtorNome ?? "Usuário",
                EstoqueEventKeys.EntidadeMovimento, aplicado.Movimento!.Id, "estoque.inventario.ajuste",
                new
                {
                    pecaId = peca.Id, peca = peca.Name, sku = peca.Sku, delta,
                    contado = contagem.Contado, saldoDepois = peca.StockQuantity,
                });
        }

        if (movimentos.Count == 0) return new ResultadoDeInventario(true, 0, semDiferenca, []);

        if (await ConfirmarAsync(ct) is { } conflito) return ResultadoDeInventario.Falha(conflito);

        return new ResultadoDeInventario(true, movimentos.Count, semDiferenca, movimentos);
    }

    // ═════════════════════════ pedidos de peça do pátio ═════════════════════════

    public Task<ResultadoDePedidoNoEstoque> SepararPedidoAsync(AcaoNoPedido acao, CancellationToken ct) =>
        TransacaoDoEstoque.NaTransacaoAsync(_db, () => SepararInternoAsync(acao, ct), r => r.Ok, ct);

    private async Task<ResultadoDePedidoNoEstoque> SepararInternoAsync(AcaoNoPedido acao, CancellationToken ct)
    {
        var porta = Pedidos;
        if (porta is null) return SemPatio();

        var pedido = await porta.ObterAsync(acao.TenantId, acao.PedidoId, ct);
        if (pedido is null) return ResultadoDePedidoNoEstoque.Falha(EstoqueErro.NaoAchou("Pedido de peça não encontrado."));
        if (pedido.Status != PartRequestStatus.Requested)
            return ResultadoDePedidoNoEstoque.Falha(EstoqueErro.Conflita(
                "Este pedido de peça já foi separado, entregue ou cancelado.", new { status = pedido.Status.ToString() }));

        StockMovement? reserva = null;

        // Peça do catálogo → reserva de verdade. Texto livre ("retentor do câmbio desse Gol") não
        // tem saldo onde reservar: o pedido anda no ciclo do mesmo jeito, só sem movimento.
        if (pedido.PartId is { } pecaId)
        {
            var reservadoAgora = await ReservaLiquidaAsync(acao.TenantId, pedido.Id, ct);
            var falta = Quantidade(pedido.Quantity - reservadoAgora);

            if (falta > 0m)
            {
                var osNumero = await NumeroDaOsAsync(acao.TenantId, pedido.ServiceOrderId, ct);
                var aplicado = await AplicarAsync(new Lancamento(
                    acao.TenantId, pecaId, StockMovementType.Reservation, falta,
                    Motivo: EstoqueTextos.MotivoDeReserva(osNumero),
                    AtorId: acao.AtorId, OsId: pedido.ServiceOrderId,
                    QuoteItemId: pedido.QuoteItemId, PartRequestId: pedido.Id), ct);

                if (!aplicado.Ok) return ResultadoDePedidoNoEstoque.Falha(aplicado.Erro!);
                reserva = aplicado.Movimento;
            }
        }

        // Pendura o movimento no pedido SEM mexer no status (VincularEstoqueAsync não publica evento).
        if (reserva is not null)
            await porta.VincularEstoqueAsync(acao.TenantId, pedido.Id, reserva.Id, null, acao.Previsao, acao.Nota, ct);

        // E só ENTÃO o ciclo do pedido, pela porta do `execucao` (ele é o dono de PartRequest.Status).
        var r = await porta.AtualizarAsync(new AtualizacaoDePedido(
            acao.TenantId, pedido.Id, PartRequestStatus.Picked, acao.AtorId, acao.Papel, acao.AtorNome,
            acao.Nota, acao.Previsao), ct);
        if (!r.Ok) return ResultadoDePedidoNoEstoque.Falha(DoPatio(r.Erro));

        _log.Log(acao.TenantId, acao.AtorId, acao.AtorNome ?? "Usuário",
            EstoqueEventKeys.EntidadeMovimento, reserva?.Id ?? pedido.Id, "estoque.pedido.separado",
            new { pedidoId = pedido.Id, osId = pedido.ServiceOrderId, pecaId = pedido.PartId, quantidade = pedido.Quantity, reservaId = reserva?.Id });

        if (await ConfirmarAsync(ct) is { } conflito) return ResultadoDePedidoNoEstoque.Falha(conflito);

        return new ResultadoDePedidoNoEstoque(true, r.Pedido, reserva, r.Transicao);
    }

    public Task<ResultadoDePedidoNoEstoque> EntregarPedidoAsync(AcaoNoPedido acao, CancellationToken ct) =>
        TransacaoDoEstoque.NaTransacaoAsync(_db, async () =>
        {
            var r = await EntregarPedidoSemCommitAsync(acao, ct);
            if (!r.Ok) return r;
            if (await ConfirmarAsync(ct) is { } conflito) return ResultadoDePedidoNoEstoque.Falha(conflito);
            return r;
        }, r => r.Ok, ct);

    public async Task<ResultadoDePedidoNoEstoque> EntregarPedidoSemCommitAsync(AcaoNoPedido acao, CancellationToken ct)
    {
        var porta = Pedidos;
        if (porta is null) return SemPatio();

        var pedido = await porta.ObterAsync(acao.TenantId, acao.PedidoId, ct);
        if (pedido is null) return ResultadoDePedidoNoEstoque.Falha(EstoqueErro.NaoAchou("Pedido de peça não encontrado."));
        if (pedido.Status is PartRequestStatus.Delivered or PartRequestStatus.Cancelled)
            return ResultadoDePedidoNoEstoque.Falha(EstoqueErro.Conflita(
                "Este pedido de peça já foi encerrado.", new { status = pedido.Status.ToString() }));

        StockMovement? baixa = null;

        if (pedido.PartId is { } pecaId)
        {
            var osNumero = await NumeroDaOsAsync(acao.TenantId, pedido.ServiceOrderId, ct);

            // 1) Libera a reserva ANTES da baixa. Sem isso, o guard de `estoque_com_reservas`
            //    recusaria a própria baixa que a reserva estava protegendo — a peça seria reservada
            //    para sempre e nunca poderia sair.
            var reservado = await ReservaLiquidaAsync(acao.TenantId, pedido.Id, ct);
            if (reservado > 0m)
            {
                var liberado = await AplicarAsync(new Lancamento(
                    acao.TenantId, pecaId, StockMovementType.ReservationRelease, reservado,
                    Motivo: EstoqueTextos.MotivoDeLiberacao(osNumero, cancelado: false),
                    AtorId: acao.AtorId, OsId: pedido.ServiceOrderId, PartRequestId: pedido.Id), ct);
                if (!liberado.Ok) return ResultadoDePedidoNoEstoque.Falha(liberado.Erro!);
            }

            // 2) Baixa pelo custo médio vigente (o AplicarAsync registra o custo sozinho).
            var aplicado = await AplicarAsync(new Lancamento(
                acao.TenantId, pecaId, StockMovementType.Out, pedido.Quantity,
                Motivo: EstoqueTextos.MotivoDeBaixa(osNumero),
                AtorId: acao.AtorId, OsId: pedido.ServiceOrderId,
                QuoteItemId: pedido.QuoteItemId, PartRequestId: pedido.Id), ct);

            if (!aplicado.Ok) return ResultadoDePedidoNoEstoque.Falha(aplicado.Erro!);
            baixa = aplicado.Movimento;

            await porta.VincularEstoqueAsync(acao.TenantId, pedido.Id, baixa!.Id, null, null, acao.Nota, ct);
        }

        // 3) O status, a T25 e o `service_order.parts_received` são do `execucao`.
        var r = await porta.AtualizarAsync(new AtualizacaoDePedido(
            acao.TenantId, pedido.Id, PartRequestStatus.Delivered, acao.AtorId, acao.Papel, acao.AtorNome, acao.Nota), ct);
        if (!r.Ok) return ResultadoDePedidoNoEstoque.Falha(DoPatio(r.Erro));

        _log.Log(acao.TenantId, acao.AtorId, acao.AtorNome ?? "Usuário",
            EstoqueEventKeys.EntidadeMovimento, baixa?.Id ?? pedido.Id, "estoque.pedido.entregue",
            new
            {
                pedidoId = pedido.Id, osId = pedido.ServiceOrderId, pecaId = pedido.PartId,
                quantidade = pedido.Quantity, baixaId = baixa?.Id, transicao = r.Transicao,
            });

        return new ResultadoDePedidoNoEstoque(true, r.Pedido, baixa, r.Transicao);
    }

    public Task<ResultadoDePedidoNoEstoque> CancelarPedidoAsync(AcaoNoPedido acao, CancellationToken ct) =>
        TransacaoDoEstoque.NaTransacaoAsync(_db, () => CancelarInternoAsync(acao, ct), r => r.Ok, ct);

    private async Task<ResultadoDePedidoNoEstoque> CancelarInternoAsync(AcaoNoPedido acao, CancellationToken ct)
    {
        var porta = Pedidos;
        if (porta is null) return SemPatio();

        var pedido = await porta.ObterAsync(acao.TenantId, acao.PedidoId, ct);
        if (pedido is null) return ResultadoDePedidoNoEstoque.Falha(EstoqueErro.NaoAchou("Pedido de peça não encontrado."));
        if (pedido.Status is PartRequestStatus.Delivered or PartRequestStatus.Cancelled)
            return ResultadoDePedidoNoEstoque.Falha(EstoqueErro.Conflita(
                "Este pedido de peça já foi encerrado.", new { status = pedido.Status.ToString() }));

        StockMovement? liberacao = null;

        if (pedido.PartId is { } pecaId)
        {
            var reservado = await ReservaLiquidaAsync(acao.TenantId, pedido.Id, ct);
            if (reservado > 0m)
            {
                var osNumero = await NumeroDaOsAsync(acao.TenantId, pedido.ServiceOrderId, ct);
                var aplicado = await AplicarAsync(new Lancamento(
                    acao.TenantId, pecaId, StockMovementType.ReservationRelease, reservado,
                    Motivo: EstoqueTextos.MotivoDeLiberacao(osNumero, cancelado: true),
                    AtorId: acao.AtorId, OsId: pedido.ServiceOrderId, PartRequestId: pedido.Id), ct);
                if (!aplicado.Ok) return ResultadoDePedidoNoEstoque.Falha(aplicado.Erro!);
                liberacao = aplicado.Movimento;
            }
        }

        var r = await porta.AtualizarAsync(new AtualizacaoDePedido(
            acao.TenantId, pedido.Id, PartRequestStatus.Cancelled, acao.AtorId, acao.Papel, acao.AtorNome, acao.Nota), ct);
        if (!r.Ok) return ResultadoDePedidoNoEstoque.Falha(DoPatio(r.Erro));

        _log.Log(acao.TenantId, acao.AtorId, acao.AtorNome ?? "Usuário",
            EstoqueEventKeys.EntidadeMovimento, liberacao?.Id ?? pedido.Id, "estoque.pedido.cancelado",
            new { pedidoId = pedido.Id, osId = pedido.ServiceOrderId, pecaId = pedido.PartId, liberacaoId = liberacao?.Id, nota = acao.Nota });

        if (await ConfirmarAsync(ct) is { } conflito) return ResultadoDePedidoNoEstoque.Falha(conflito);

        return new ResultadoDePedidoNoEstoque(true, r.Pedido, liberacao, r.Transicao);
    }

    // ═════════════════════════ apoio ═════════════════════════

    /// <summary>
    /// Reserva LÍQUIDA de um pedido de peça: soma das reservas menos as liberações. Líquida, e não
    /// "a última reserva", porque um pedido pode ser reservado em parte, liberado em parte e
    /// completado depois — é o que acontece quando o fornecedor entrega metade.
    /// </summary>
    private async Task<decimal> ReservaLiquidaAsync(Guid tenantId, Guid pedidoId, CancellationToken ct)
    {
        var linhas = await _db.StockMovements.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.PartRequestId == pedidoId
                        && (m.Type == StockMovementType.Reservation || m.Type == StockMovementType.ReservationRelease))
            .Select(m => m.Quantity)
            .ToListAsync(ct);

        // Os movimentos já vêm com sinal: reserva positiva, liberação negativa.
        return Math.Max(0m, Quantidade(linhas.Sum()));
    }

    /// <summary>Número da OS/compra do mapa, ou <c>null</c> quando o registro não existe mais.</summary>
    private static int? Numero(IReadOnlyDictionary<Guid, int> mapa, Guid? id) =>
        id is { } chave && mapa.TryGetValue(chave, out var numero) ? numero : null;

    private Task<int?> NumeroDaOsAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
        _db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.Id == osId)
            .Select(o => (int?)o.Number)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// Confirma a transação e traduz o conflito de <c>xmin</c> de <c>Part</c> (DOMINIO §1) em
    /// <c>409 conflito_edicao</c>: duas pessoas movimentando a mesma peça ao mesmo tempo é comum no
    /// balcão, e um 500 ali não diz a ninguém o que fazer.
    /// </summary>
    private async Task<EstoqueErro?> ConfirmarAsync(CancellationToken ct)
    {
        try
        {
            await _uow.CommitAsync(ct);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return new EstoqueErro(EstoqueErro.Codigos.ConflitoEdicao,
                "Outra pessoa movimentou esta peça agora. Recarregue a tela e confira o saldo antes de repetir.");
        }
    }

    /// <summary>
    /// 503 <c>execucao_nao_disponivel</c> (API §24): o pedido de peça é do módulo <c>execucao</c>, e
    /// sem ele na árvore o estoque não inventa status. 503 e não 400 porque o pedido estava certo —
    /// é a instalação que não tem o módulo, e quem chama precisa poder distinguir os dois casos.
    /// </summary>
    private static ResultadoDePedidoNoEstoque SemPatio() => new(false, null, SemModuloExecucao: true,
        Erro: EstoqueErro.SemModulo(
            "O módulo Pátio não está disponível nesta instalação, então o estoque não pode mudar o status do pedido de peça."));

    /// <summary>Erro do módulo <c>execucao</c> traduzido para o nosso formato, preservando o código.</summary>
    private static EstoqueErro DoPatio(ExecucaoErro? erro) => new(
        erro?.Code ?? EstoqueErro.Codigos.OperacaoInvalida,
        erro?.Mensagem ?? "Não foi possível atualizar o pedido de peça.",
        erro?.Motivos is { Count: > 0 } motivos ? new { motivos } : null,
        NaoEncontrado: erro?.NaoEncontrado ?? false,
        SemPermissao: erro?.SemPermissao ?? false);

    /// <summary>A peça ficou abaixo do mínimo depois do movimento (aviso imediato na tela).</summary>
    public static bool AbaixoDoMinimo(Part peca) =>
        peca.MinStockQuantity is > 0m && peca.SaldoDisponivel < peca.MinStockQuantity;

    private static string Normalizar(string? texto) => Services.Catalog.CatalogText.TermoLike(texto);

    private static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }
}
