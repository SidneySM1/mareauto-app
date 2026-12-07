using MareAuto.API.Common;
using MareAuto.API.Endpoints.Catalogo;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Catalog;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Estoque;

/// <summary>
/// <c>/api/estoque/fornecedores</c> — <b>ATALHO</b> para <c>/api/catalogo/fornecedores</c> (API §17:
/// "delega a §6; a entidade <c>Supplier</c> é do catálogo").
///
/// POR QUE A ROTA EXISTE SE A ENTIDADE É DE OUTRO MÓDULO: fornecedor é do CATÁLOGO (CAT-06, decisão
/// 56 do PLANO) porque o orçamento precisa de <c>QuoteItem.SupplierId</c> já na Onda 1, com o Estoque
/// desligado. Mas quem passa o dia em <c>/estoque/compras</c> é o estoquista, e a permissão dele é
/// <c>estoque.comprar</c> — não <c>catalogo.editar</c>, que a matriz dá para serviços e kits também.
/// Esta rota deixa o estoquista cadastrar o fornecedor novo na hora de montar a compra sem receber a
/// chave do catálogo inteiro.
///
/// DELEGAÇÃO DE VERDADE, e não "quase igual": reutiliza o <c>SupplierService</c> (normalização e
/// validação de CPF/CNPJ e telefone), o <c>FornecedorRequest</c> e o <c>CatalogoMapas.Fornecedor</c>
/// do módulo <c>catalogo</c>. Repetir a montagem aqui daria duas formas de ler a mesma linha, e o
/// front teria de tratar dois contratos.
///
/// <b>No FRONT esta rota não é usada</b>: a aba Fornecedores de <c>/estoque</c> é um atalho de
/// NAVEGAÇÃO para <c>/catalogo?aba=fornecedores</c> (TELAS §3.19), que é a tela completa. A rota fica
/// para o contrato de API §17 e para integração externa.
/// </summary>
public sealed class FornecedoresDoEstoqueEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/estoque/fornecedores").WithTags("Estoque").RequireAuthorization();

        g.MapGet("/", Listar);
        g.MapGet("/{id:guid}", Obter);
        g.MapPost("/", Criar);
        g.MapPut("/{id:guid}", Atualizar);
    }

    private static async Task<IResult> Listar(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Comprar, ct) is { } erro) return erro;

        var p = Paginacao.Ler(ctx.Request);
        var ativo = EstoqueAcesso.LerBool(ctx.Request.Query["ativo"].FirstOrDefault());
        var termo = CatalogText.TermoLike(p.Q);

        var query = db.Suppliers.AsQueryable();
        if (termo.Length > 0) query = query.Where(f => EF.Functions.Like(f.SearchText, $"%{termo}%"));
        if (ativo is not null) query = query.Where(f => f.IsActive == ativo);

        var total = await query.CountAsync(ct);
        var fornecedores = await query.OrderBy(f => f.Name).Aplicar(p).ToListAsync(ct);

        var vinculos = await VinculosAsync(db, fornecedores.Select(f => f.Id).ToArray(), ct);
        var dtos = fornecedores.Select(f => CatalogoMapas.Fornecedor(f, vinculos.GetValueOrDefault(f.Id))).ToList();

        return Results.Ok(Paginacao.Montar(dtos, total, p));
    }

    private static async Task<IResult> Obter(Guid id, HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Comprar, ct) is { } erro) return erro;

        var fornecedor = await db.Suppliers.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (fornecedor is null) return Erros.NotFound("Fornecedor não encontrado.");

        var vinculos = await db.Parts.CountAsync(p => p.PreferredSupplierId == id, ct);
        return Results.Ok(CatalogoMapas.Fornecedor(fornecedor, vinculos));
    }

    private static async Task<IResult> Criar(FornecedorRequest req, HttpContext ctx, AppDbContext db,
        SupplierService servico, IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Comprar, ct) is { } erro) return erro;

        var fornecedor = new Supplier { TenantId = Usuario.Tenant(ctx) };
        var validacao = await servico.AplicarAsync(fornecedor, Dados(req), ct);
        if (!validacao.Ok) return Erros.Validacao(validacao.Fields);

        db.Suppliers.Add(fornecedor);

        // Mesma entidade e mesma ação do catálogo (`catalogo.fornecedor.criado`): a auditoria do
        // fornecedor é uma só, não importa por qual tela a pessoa entrou. A origem fica no changes.
        log.Log("Supplier", fornecedor.Id, "catalogo.fornecedor.criado",
            new { nome = fornecedor.Name, documento = fornecedor.Document, telefone = fornecedor.Phone, origem = "estoque" });
        await uow.CommitAsync(ct);

        return Results.Created($"/api/catalogo/fornecedores/{fornecedor.Id}", CatalogoMapas.Fornecedor(fornecedor, 0));
    }

    private static async Task<IResult> Atualizar(Guid id, FornecedorRequest req, HttpContext ctx, AppDbContext db,
        SupplierService servico, IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (await EstoqueAcesso.ExigirAsync(ctx, db, Permissoes.Estoque.Comprar, ct) is { } erro) return erro;

        var fornecedor = await db.Suppliers.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (fornecedor is null) return Erros.NotFound("Fornecedor não encontrado.");

        var antes = new { fornecedor.Name, fornecedor.Document, fornecedor.Phone, fornecedor.IsActive };
        var validacao = await servico.AplicarAsync(fornecedor, Dados(req), ct);
        if (!validacao.Ok) return Erros.Validacao(validacao.Fields);

        log.Log("Supplier", fornecedor.Id, "catalogo.fornecedor.editado",
            new { antes, depois = new { fornecedor.Name, fornecedor.Document, fornecedor.Phone, fornecedor.IsActive }, origem = "estoque" });
        await uow.CommitAsync(ct);

        var vinculos = await db.Parts.CountAsync(p => p.PreferredSupplierId == id, ct);
        return Results.Ok(CatalogoMapas.Fornecedor(fornecedor, vinculos));
    }

    private static async Task<Dictionary<Guid, int>> VinculosAsync(AppDbContext db, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        return await db.Parts
            .Where(p => p.PreferredSupplierId != null && ids.Contains(p.PreferredSupplierId!.Value))
            .GroupBy(p => p.PreferredSupplierId!.Value)
            .Select(grupo => new { Id = grupo.Key, Qtd = grupo.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Qtd, ct);
    }

    private static SupplierService.DadosFornecedor Dados(FornecedorRequest req) => new(
        req.Nome, req.Documento, req.Telefone, req.Email, req.Contato, req.PrazoEntregaDias, req.Observacoes, req.Ativo);
}
