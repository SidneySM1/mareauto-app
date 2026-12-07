using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Execution;
using MareAuto.Infrastructure.Services.Stock;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Estoque;

/// <summary>
/// <c>/api/estoque</c> — saldos, movimentos, inventário, fila de pedidos de peça e reposição
/// (API §17; EST-01, EST-02, EST-04, EST-05). As compras ficam em <see cref="ComprasEndpoints"/> e os
/// fornecedores em <see cref="FornecedoresDoEstoqueEndpoints"/> (atalho para o catálogo).
///
/// MÓDULO OPCIONAL: a PRIMEIRA linha de toda rota é <c>EstoqueAcesso.ExigirAsync</c>, que checa a
/// flag <c>StockEnabled</c> antes da permissão — módulo desligado responde <c>403 modulo_desligado</c>
/// até para o Dono, porque é essa a informação útil.
///
/// A fila de pedidos de peça é a aba que abre primeiro no celular (TELAS §3.19: "390: pedidos
/// primeiro, estoquista andando"), e as AÇÕES dela não escrevem <c>PartRequest.Status</c>: chamam o
/// <c>IStockService</c>, que chama o <c>IPartRequestService</c> do módulo <c>execucao</c> — é ele
/// quem aplica T25 e publica <c>service_order.parts_received</c>.
/// </summary>
public sealed class EstoqueEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/estoque").WithTags("Estoque").RequireAuthorization();

        g.MapGet("/saldos", Saldos);
        g.MapGet("/movimentos", Movimentos);
        g.MapPost("/movimentos", Movimentar);
        g.MapPost("/inventario", Inventariar);
        g.MapGet("/reposicao", Reposicao);

        // Fila do estoquista (EST-04). A leitura e as três ações do balcão.
        g.MapGet("/pedidos-peca", FilaDePedidos);
        g.MapPost("/pedidos-peca/{id:guid}/separar", SepararPedido);
        g.MapPost("/pedidos-peca/{id:guid}/entregar", EntregarPedido);
        g.MapPost("/pedidos-peca/{id:guid}/cancelar", CancelarPedido);
    }

    // ═════════════════════════ saldos ═════════════════════════

    private static async Task<IResult> Saldos(HttpContext ctx, AppDbContext db, IStockService estoque,
        CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Ver, ct) is { } erro) return erro;

        var p = Paginacao.Ler(ctx.Request);
        var abaixo = EstoqueAcesso.LerBool(ctx.Request.Query["abaixoDoMinimo"].FirstOrDefault()) ?? false;

        var pagina = await estoque.SaldosAsync(Usuario.Tenant(ctx), abaixo, p.Q, p.Skip, p.PageSize, ct);

        return Results.Ok(new SaldosResponse(
            pagina.Itens.Select(EstoqueMapas.Saldo).ToList(),
            pagina.Total, p.Page, p.PageSize,
            EstoqueMapas.Resumo(pagina.Resumo)));
    }

    // ═════════════════════════ movimentos ═════════════════════════

    private static async Task<IResult> Movimentos(HttpContext ctx, AppDbContext db, IStockService estoque,
        CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Ver, ct) is { } erro) return erro;

        var query = ctx.Request.Query;
        var tipoTexto = query["tipo"].FirstOrDefault();
        var tipo = EstoqueAcesso.Enum<StockMovementType>(tipoTexto);
        if (!string.IsNullOrWhiteSpace(tipoTexto) && tipo is null)
            return Erros.BadRequest($"Tipo de movimento inválido. Use: {EstoqueAcesso.Valores<StockMovementType>()}.");

        var p = Paginacao.Ler(ctx.Request);
        var pagina = await estoque.MovimentosAsync(
            Usuario.Tenant(ctx),
            EstoqueAcesso.LerGuid(query["pecaId"].FirstOrDefault()),
            tipo,
            EstoqueAcesso.LerData(query["de"].FirstOrDefault()),
            EstoqueAcesso.LerData(query["ate"].FirstOrDefault()),
            EstoqueAcesso.LerGuid(query["osId"].FirstOrDefault()),
            p.Skip, p.PageSize, ct);

        return Results.Ok(Paginacao.Montar(pagina.Itens.Select(EstoqueMapas.Movimento).ToList(), pagina.Total, p));
    }

    private static async Task<IResult> Movimentar(NovoMovimentoBody? body, HttpContext ctx, AppDbContext db,
        IStockService estoque, CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Movimentar, ct) is { } erro) return erro;

        if (body?.PecaId is not { } pecaId || pecaId == Guid.Empty)
            return Erros.BadRequest("Escolha a peça do movimento.");

        var tipo = EstoqueAcesso.Enum<StockMovementType>(body.Tipo);
        if (tipo is null)
            return Erros.BadRequest($"Tipo de movimento inválido. Use: {string.Join(", ", StockService.TiposManuais)}.");

        var r = await estoque.MovimentarAsync(new NovoMovimento(
            Usuario.Tenant(ctx), pecaId, tipo.Value, body.Quantidade ?? 0m, body.Motivo,
            body.CustoUnitario, Usuario.UserId(ctx), Usuario.Nome(ctx), body.OsId), ct);

        if (!r.Ok) return EstoqueAcesso.ErroHttp(r.Erro!);

        var peca = r.Peca!;
        var osNumero = await NumeroDaOsAsync(db, body.OsId, ct);

        return Results.Created($"/api/estoque/movimentos?pecaId={peca.Id}", new MovimentoCriadoResponse(
            EstoqueMapas.Movimento(r.Movimento!, peca, osNumero, atorNome: Usuario.Nome(ctx)),
            EstoqueMapas.Saldo(peca),
            r.AbaixoDoMinimo));
    }

    // ═════════════════════════ inventário (EST-05) ═════════════════════════

    private static async Task<IResult> Inventariar(InventarioBody? body, HttpContext ctx, AppDbContext db,
        IStockService estoque, CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Movimentar, ct) is { } erro) return erro;

        if (body?.Contagens is not { Count: > 0 } contagens)
            return Erros.BadRequest("Informe as peças contadas.");

        var r = await estoque.InventariarAsync(new Inventario(
            Usuario.Tenant(ctx),
            contagens.Select(c => new ContagemDePeca(c.PecaId, c.Contado)).ToList(),
            Usuario.UserId(ctx), Usuario.Nome(ctx), body.Motivo), ct);

        if (!r.Ok) return EstoqueAcesso.ErroHttp(r.Erro!);

        // Os nomes das peças dos ajustes, numa consulta, para a tela listar o que mudou.
        var pecaIds = r.Movimentos.Select(m => m.PartId).Distinct().ToList();
        var pecas = await db.Parts.AsNoTracking().Where(p => pecaIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);

        return Results.Ok(new InventarioResponse(
            r.Ajustadas, r.SemDiferenca,
            r.Movimentos
                .Where(m => pecas.ContainsKey(m.PartId))
                .Select(m => EstoqueMapas.Movimento(m, pecas[m.PartId], atorNome: Usuario.Nome(ctx)))
                .ToList()));
    }

    // ═════════════════════════ reposição ═════════════════════════

    private static async Task<IResult> Reposicao(HttpContext ctx, AppDbContext db, IStockService estoque,
        CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Ver, ct) is { } erro) return erro;

        var sugestoes = await estoque.ReposicaoAsync(Usuario.Tenant(ctx), ct);
        return Results.Ok(sugestoes.Select(EstoqueMapas.Reposicao).ToList());
    }

    // ═════════════════════════ fila de pedidos de peça (EST-04) ═════════════════════════

    private static async Task<IResult> FilaDePedidos(HttpContext ctx, AppDbContext db, IServiceProvider sp,
        CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirFilaAsync(ctx, db, ct) is { } erro) return erro;

        // O pedido de peça é do módulo `execucao`: sem ele na árvore a fila é vazia, não é erro.
        var pedidos = sp.GetService<IPartRequestService>();
        var p = Paginacao.Ler(ctx.Request);
        if (pedidos is null) return Results.Ok(Paginacao.Montar<PedidoDeEstoqueResponse>([], 0, p));

        var statusTexto = ctx.Request.Query["status"].FirstOrDefault();
        var status = EstoqueAcesso.Enum<PartRequestStatus>(statusTexto);
        if (!string.IsNullOrWhiteSpace(statusTexto) && status is null)
            return Erros.BadRequest($"Status inválido. Use: {EstoqueAcesso.Valores<PartRequestStatus>()}.");

        var tenantId = Usuario.Tenant(ctx);
        var osId = EstoqueAcesso.LerGuid(ctx.Request.Query["osId"].FirstOrDefault());

        var lista = await pedidos.FilaAsync(tenantId, status, osId, p.PageSize, ct);
        if (lista.Count == 0) return Results.Ok(Paginacao.Montar<PedidoDeEstoqueResponse>([], 0, p));

        var itens = await MontarPedidosAsync(db, tenantId, lista, ct);
        return Results.Ok(Paginacao.Montar(itens, itens.Count, p));
    }

    private static Task<IResult> SepararPedido(Guid id, AcaoNoPedidoBody? body, HttpContext ctx, AppDbContext db,
        IStockService estoque, CancellationToken ct) =>
        AgirNoPedidoAsync(id, body, ctx, db, ct, (acao, c) => estoque.SepararPedidoAsync(acao, c));

    private static Task<IResult> EntregarPedido(Guid id, AcaoNoPedidoBody? body, HttpContext ctx, AppDbContext db,
        IStockService estoque, CancellationToken ct) =>
        AgirNoPedidoAsync(id, body, ctx, db, ct, (acao, c) => estoque.EntregarPedidoAsync(acao, c));

    private static Task<IResult> CancelarPedido(Guid id, AcaoNoPedidoBody? body, HttpContext ctx, AppDbContext db,
        IStockService estoque, CancellationToken ct) =>
        AgirNoPedidoAsync(id, body, ctx, db, ct, (acao, c) => estoque.CancelarPedidoAsync(acao, c));

    /// <summary>
    /// As três ações só diferem na chamada do serviço: guarda, montagem do comando e montagem da
    /// resposta são as mesmas. Repetir isso três vezes é onde nasce a divergência de contrato.
    /// </summary>
    private static async Task<IResult> AgirNoPedidoAsync(Guid id, AcaoNoPedidoBody? body, HttpContext ctx,
        AppDbContext db, CancellationToken ct,
        Func<AcaoNoPedido, CancellationToken, Task<ResultadoDePedidoNoEstoque>> acao)
    {
        // `execucao.separar_peca` e não `estoque.movimentar`: é a permissão que a matriz dá a quem
        // separa peça (Recepção inclusive), e a fila é a mesma de API §9.
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Execucao.SepararPeca, ct) is { } erro) return erro;

        var atorId = Usuario.UserId(ctx);
        if (atorId is null) return Erros.Unauthorized();

        var r = await acao(new AcaoNoPedido(Usuario.Tenant(ctx), id, atorId.Value, Usuario.Papel(ctx),
            Usuario.Nome(ctx), body?.Nota, body?.Previsao), ct);

        if (!r.Ok) return EstoqueAcesso.ErroHttp(r.Erro!);

        var tenantId = Usuario.Tenant(ctx);
        var montados = await MontarPedidosAsync(db, tenantId, [r.Pedido!], ct);

        MovimentoResponse? movimento = null;
        if (r.Movimento is { } m)
        {
            var peca = await db.Parts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == m.PartId, ct);
            if (peca is not null)
                movimento = EstoqueMapas.Movimento(m, peca, montados[0].OsNumero, atorNome: Usuario.Nome(ctx));
        }

        return Results.Ok(new PedidoDeEstoqueAcaoResponse(montados[0], movimento, r.Transicao));
    }

    // ═════════════════════════ apoio ═════════════════════════

    /// <summary>
    /// Monta as linhas da fila resolvendo peça, OS, veículo, cliente e solicitante em UMA consulta
    /// por dimensão. Uma consulta por linha deixaria a fila do estoquista (que é a tela mais aberta
    /// do módulo) lenta com 20 pedidos.
    /// </summary>
    private static async Task<List<PedidoDeEstoqueResponse>> MontarPedidosAsync(AppDbContext db, Guid tenantId,
        IReadOnlyList<PartRequest> pedidos, CancellationToken ct)
    {
        var pecaIds = pedidos.Where(p => p.PartId != null).Select(p => p.PartId!.Value).Distinct().ToList();
        var pecas = pecaIds.Count == 0
            ? new Dictionary<Guid, Part>()
            : await db.Parts.AsNoTracking().Where(p => pecaIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);

        var osIds = pedidos.Select(p => p.ServiceOrderId).Distinct().ToList();
        var ordens = await db.ServiceOrders.AsNoTracking()
            .Where(o => osIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Number, o.VehicleId, o.CustomerId })
            .ToListAsync(ct);

        var veiculoIds = ordens.Select(o => o.VehicleId).Distinct().ToList();
        var veiculos = await db.Vehicles.AsNoTracking()
            .Where(v => veiculoIds.Contains(v.Id))
            .Select(v => new { v.Id, v.Brand, v.ModelFamily, v.Plate })
            .ToDictionaryAsync(v => v.Id, ct);

        var clienteIds = ordens.Select(o => o.CustomerId).Distinct().ToList();
        var clientes = await db.Customers.AsNoTracking()
            .Where(c => clienteIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name, c.TradeName })
            .ToDictionaryAsync(c => c.Id, ct);

        var atorIds = pedidos.Select(p => p.RequestedById).Where(x => x != Guid.Empty).Distinct().ToList();
        var atores = atorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.AppUsers.AsNoTracking()
                .Where(u => atorIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        // Reserva líquida por pedido, numa consulta só (reserva − liberação; os movimentos já têm sinal).
        var ids = pedidos.Select(p => p.Id).ToList();
        var reservas = await db.StockMovements.AsNoTracking()
            .Where(m => m.PartRequestId != null && ids.Contains(m.PartRequestId!.Value)
                        && (m.Type == StockMovementType.Reservation || m.Type == StockMovementType.ReservationRelease))
            .GroupBy(m => m.PartRequestId!.Value)
            .Select(grupo => new { Id = grupo.Key, Qtd = grupo.Sum(x => x.Quantity) })
            .ToDictionaryAsync(x => x.Id, x => x.Qtd, ct);

        return pedidos.Select(p =>
        {
            var os = ordens.FirstOrDefault(o => o.Id == p.ServiceOrderId);
            var veiculo = os is null ? null : veiculos.GetValueOrDefault(os.VehicleId);
            var cliente = os is null ? null : clientes.GetValueOrDefault(os.CustomerId);

            return EstoqueMapas.Pedido(
                p,
                os?.Number,
                p.PartId is { } id ? pecas.GetValueOrDefault(id) : null,
                Math.Max(0m, reservas.GetValueOrDefault(p.Id)),
                p.RequestedById == Guid.Empty ? null : atores.GetValueOrDefault(p.RequestedById),
                veiculo is null ? null : $"{veiculo.Brand} {veiculo.ModelFamily}".Trim(),
                veiculo is null ? null : Domain.Common.Placa.Formatar(veiculo.Plate),
                cliente is null ? null : string.IsNullOrWhiteSpace(cliente.TradeName) ? cliente.Name : cliente.TradeName);
        }).ToList();
    }

    internal static Task<int?> NumeroDaOsAsync(AppDbContext db, Guid? osId, CancellationToken ct) =>
        osId is { } id
            ? db.ServiceOrders.AsNoTracking().Where(o => o.Id == id).Select(o => (int?)o.Number).FirstOrDefaultAsync(ct)
            : Task.FromResult<int?>(null);
}
