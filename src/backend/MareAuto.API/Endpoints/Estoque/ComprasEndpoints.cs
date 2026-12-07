using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Stock;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Estoque;

/// <summary>
/// <c>/api/estoque/compras</c> (API §17; EST-03). Arquivo próprio porque são sete rotas com a mesma
/// montagem de resposta, e misturá-las com saldos e movimentos tornaria
/// <see cref="EstoqueEndpoints"/> ilegível.
///
/// O RECEBER é a rota que faz mais coisa de uma vez — entrada no estoque com o custo da nota (que
/// recalcula o custo médio ponderado), status do pedido e destrava do <c>PartRequest</c> com T25 —, e
/// toda essa coreografia vive no <c>IPurchaseService</c>, numa transação. O endpoint só valida o
/// corpo e traduz o erro.
/// </summary>
public sealed class ComprasEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/estoque/compras").WithTags("Estoque").RequireAuthorization();

        g.MapGet("/", Listar);
        g.MapGet("/{id:guid}", Obter);
        g.MapPost("/", Criar);
        g.MapPut("/{id:guid}", Atualizar);
        g.MapPost("/{id:guid}/enviar", Enviar);
        g.MapPost("/{id:guid}/cancelar", Cancelar);
        g.MapPost("/{id:guid}/receber", Receber);
    }

    private static async Task<IResult> Listar(HttpContext ctx, AppDbContext db, IPurchaseService compras,
        CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Comprar, ct) is { } erro) return erro;

        var statusTexto = ctx.Request.Query["status"].FirstOrDefault();
        var status = EstoqueAcesso.Enum<PurchaseOrderStatus>(statusTexto);
        if (!string.IsNullOrWhiteSpace(statusTexto) && status is null)
            return Erros.BadRequest($"Status inválido. Use: {EstoqueAcesso.Valores<PurchaseOrderStatus>()}.");

        var p = Paginacao.Ler(ctx.Request);
        var tenantId = Usuario.Tenant(ctx);

        var pagina = await compras.ListarAsync(tenantId, status,
            EstoqueAcesso.LerGuid(ctx.Request.Query["fornecedorId"].FirstOrDefault()),
            EstoqueAcesso.LerGuid(ctx.Request.Query["osId"].FirstOrDefault()),
            p.Q, p.Skip, p.PageSize, ct);

        var pecas = await UnidadesAsync(db, pagina.Itens.Select(i => i.Compra), ct);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        return Results.Ok(new ComprasResponse(
            pagina.Itens
                .Select(i => EstoqueMapas.Compra(i.Compra, i.Fornecedor, i.OsNumero, pecas, hoje, i.Telefone, i.TemWhatsApp))
                .ToList(),
            pagina.Total, p.Page, p.PageSize,
            EstoqueMapas.Resumo(pagina.Resumo)));
    }

    private static async Task<IResult> Obter(Guid id, HttpContext ctx, AppDbContext db, IPurchaseService compras,
        CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Comprar, ct) is { } erro) return erro;

        var compra = await compras.ObterAsync(Usuario.Tenant(ctx), id, ct);
        if (compra is null) return Erros.NotFound("Pedido de compra não encontrado.");

        return Results.Ok(await ResponderAsync(db, compra, ct));
    }

    private static async Task<IResult> Criar(CompraBody? body, HttpContext ctx, AppDbContext db,
        IPurchaseService compras, CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Comprar, ct) is { } erro) return erro;
        if (Ler(body, ctx, out var comando, out var invalido) is false) return invalido!;

        var r = await compras.CriarAsync(comando!, ct);
        if (!r.Ok) return EstoqueAcesso.ErroHttp(r.Erro!);

        var resposta = await ResponderAsync(db, r.Compra!, ct);
        return Results.Created($"/api/estoque/compras/{r.Compra!.Id}", resposta);
    }

    private static async Task<IResult> Atualizar(Guid id, CompraBody? body, HttpContext ctx, AppDbContext db,
        IPurchaseService compras, CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Comprar, ct) is { } erro) return erro;
        if (Ler(body, ctx, out var comando, out var invalido) is false) return invalido!;

        var r = await compras.AtualizarAsync(id, comando!, ct);
        if (!r.Ok) return EstoqueAcesso.ErroHttp(r.Erro!);

        return Results.Ok(await ResponderAsync(db, r.Compra!, ct));
    }

    private static async Task<IResult> Enviar(Guid id, HttpContext ctx, AppDbContext db, IPurchaseService compras,
        CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Comprar, ct) is { } erro) return erro;

        var r = await compras.EnviarAsync(Acao(id, ctx), ct);
        if (!r.Ok) return EstoqueAcesso.ErroHttp(r.Erro!);

        return Results.Ok(await ResponderAsync(db, r.Compra!, ct));
    }

    private static async Task<IResult> Cancelar(Guid id, MotivoBody? body, HttpContext ctx, AppDbContext db,
        IPurchaseService compras, CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Comprar, ct) is { } erro) return erro;

        var r = await compras.CancelarAsync(Acao(id, ctx, body?.Motivo), ct);
        if (!r.Ok) return EstoqueAcesso.ErroHttp(r.Erro!);

        return Results.Ok(await ResponderAsync(db, r.Compra!, ct));
    }

    private static async Task<IResult> Receber(Guid id, RecebimentoBody? body, HttpContext ctx, AppDbContext db,
        IPurchaseService compras, CancellationToken ct)
    {
        // Receber MOVIMENTA estoque, então a permissão é `estoque.movimentar` e não `estoque.comprar`
        // (API §17). Na matriz as duas são do Dono, Gerente e Estoquista — a diferença existe para o
        // dia em que alguém separar os papéis.
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Movimentar, ct) is { } erro) return erro;

        if (body?.Itens is not { Count: > 0 } itens)
            return Erros.BadRequest("Informe o que chegou: preencha a quantidade recebida de ao menos um item.");

        var r = await compras.ReceberAsync(new Recebimento(
            Usuario.Tenant(ctx), id,
            itens.Select(i => new ItemRecebido(i.ItemId, i.QuantidadeRecebida ?? 0m, i.CustoUnitario)).ToList(),
            Usuario.UserId(ctx), Usuario.Papel(ctx), Usuario.Nome(ctx), body.Nota), ct);

        if (!r.Ok) return EstoqueAcesso.ErroHttp(r.Erro!);

        var compra = r.Compra!;
        var pecas = await db.Parts.AsNoTracking()
            .Where(p => r.Movimentos.Select(m => m.PartId).Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        return Results.Ok(new RecebimentoResponse(
            await ResponderAsync(db, compra, ct),
            r.Movimentos
                .Where(m => pecas.ContainsKey(m.PartId))
                .Select(m => EstoqueMapas.Movimento(m, pecas[m.PartId], compraNumero: compra.Number,
                    atorNome: Usuario.Nome(ctx)))
                .ToList(),
            r.PedidosDestravados,
            r.Transicoes));
    }

    // ═════════════════════════ apoio ═════════════════════════

    /// <summary>Valida o corpo e monta o comando; <c>false</c> devolve o 400 pronto em <paramref name="invalido"/>.</summary>
    private static bool Ler(CompraBody? body, HttpContext ctx, out NovaCompra? comando, out IResult? invalido)
    {
        comando = null;
        invalido = null;

        if (body?.FornecedorId is not { } fornecedorId || fornecedorId == Guid.Empty)
        {
            invalido = Erros.BadRequest("Escolha o fornecedor do pedido.");
            return false;
        }

        if (body.Itens is not { Count: > 0 } itens)
        {
            invalido = Erros.BadRequest("Inclua pelo menos um item no pedido de compra.");
            return false;
        }

        comando = new NovaCompra(
            Usuario.Tenant(ctx), fornecedorId,
            itens.Select(i => new ItemDeCompra(
                i.PecaId, i.Descricao, i.Quantidade ?? 0m, i.CustoUnitario ?? 0m, i.PartRequestId)).ToList(),
            body.Previsao, body.OsId, body.Observacoes,
            Usuario.UserId(ctx), Usuario.Nome(ctx));
        return true;
    }

    private static AcaoNaCompra Acao(Guid id, HttpContext ctx, string? motivo = null) =>
        new(Usuario.Tenant(ctx), id, Usuario.UserId(ctx), Usuario.Papel(ctx), Usuario.Nome(ctx), motivo);

    /// <summary>Resposta completa de uma compra (fornecedor, número da OS e unidades das peças).</summary>
    private static async Task<CompraResponse> ResponderAsync(AppDbContext db, PurchaseOrder compra, CancellationToken ct)
    {
        // Nome E telefone do fornecedor numa consulta: o `ContactActions` da linha precisa dos dois.
        var dados = compra.Supplier is { } carregado
            ? new { carregado.Name, carregado.Phone }
            : await db.Suppliers.AsNoTracking().Where(f => f.Id == compra.SupplierId)
                .Select(f => new { f.Name, f.Phone })
                .FirstOrDefaultAsync(ct);

        var osNumero = await EstoqueEndpoints.NumeroDaOsAsync(db, compra.ServiceOrderId, ct);
        var pecas = await UnidadesAsync(db, [compra], ct);

        return EstoqueMapas.Compra(compra, dados?.Name ?? "Fornecedor removido", osNumero, pecas,
            DateOnly.FromDateTime(DateTime.UtcNow), dados?.Phone, Domain.Common.Telefone.EhCelular(dados?.Phone));
    }

    /// <summary>Unidade e SKU das peças dos itens, numa consulta para a lista inteira.</summary>
    private static async Task<IReadOnlyDictionary<Guid, (string Unidade, string Sku)>> UnidadesAsync(AppDbContext db,
        IEnumerable<PurchaseOrder> compras, CancellationToken ct)
    {
        var ids = compras.SelectMany(c => c.Items).Where(i => i.PartId != null)
            .Select(i => i.PartId!.Value).Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, (string, string)>();

        var linhas = await db.Parts.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Unit, p.Sku })
            .ToListAsync(ct);

        return linhas.ToDictionary(p => p.Id, p => (p.Unit, p.Sku));
    }
}
