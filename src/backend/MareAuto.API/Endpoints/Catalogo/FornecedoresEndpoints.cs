using MareAuto.API.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Catalog;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Catalogo;

/// <summary>
/// <c>/api/catalogo/fornecedores</c> (API §6; CAT-06; decisão 56 do PLANO). Fornecedor é do CATÁLOGO
/// e está SEMPRE disponível, mesmo com o módulo Estoque desligado: o orçamento precisa de
/// <c>QuoteItem.SupplierId</c> no item terceirizado já na Onda 1. O estoque só delega para cá
/// (<c>/api/estoque/fornecedores</c>) e a aba de <c>/estoque</c> é atalho para <c>/catalogo</c>.
/// </summary>
public sealed class FornecedoresEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/catalogo/fornecedores").WithTags("Catálogo").RequireAuthorization();

        g.MapGet("/", Listar);
        g.MapGet("/{id:guid}", Obter);
        g.MapPost("/", Criar);
        g.MapPut("/{id:guid}", Atualizar);
        g.MapPatch("/{id:guid}/ativo", Ativar);
    }

    private static async Task<IResult> Listar(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Catalogo.Ver) is { } erro) return erro;

        var p = Paginacao.Ler(ctx.Request);
        var ativo = CatalogoEndpoints.LerBool(ctx.Request.Query["ativo"].FirstOrDefault());
        var termo = CatalogText.TermoLike(p.Q);

        var query = db.Suppliers.AsQueryable();
        if (termo.Length > 0) query = query.Where(f => EF.Functions.Like(f.SearchText, $"%{termo}%"));
        if (ativo is not null) query = query.Where(f => f.IsActive == ativo);

        var total = await query.CountAsync(ct);
        query = p.CampoOrdenacao switch
        {
            "prazo" => p.Descendente ? query.OrderByDescending(f => f.LeadTimeDays) : query.OrderBy(f => f.LeadTimeDays),
            _ => p.Descendente ? query.OrderByDescending(f => f.Name) : query.OrderBy(f => f.Name),
        };

        var fornecedores = await query.Aplicar(p).ToListAsync(ct);
        var ids = fornecedores.Select(f => f.Id).ToArray();

        // Quantas peças apontam para cada fornecedor — a tela avisa antes de desativar.
        var vinculos = await db.Parts
            .Where(x => x.PreferredSupplierId != null && ids.Contains(x.PreferredSupplierId!.Value))
            .GroupBy(x => x.PreferredSupplierId!.Value)
            .Select(grupo => new { Id = grupo.Key, Qtd = grupo.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Qtd, ct);

        var dtos = fornecedores.Select(f => CatalogoMapas.Fornecedor(f, vinculos.GetValueOrDefault(f.Id))).ToList();
        return Results.Ok(Paginacao.Montar(dtos, total, p));
    }

    private static async Task<IResult> Obter(Guid id, HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Catalogo.Ver) is { } erro) return erro;

        var fornecedor = await db.Suppliers.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (fornecedor is null) return Erros.NotFound("Fornecedor não encontrado.");

        var vinculos = await db.Parts.CountAsync(p => p.PreferredSupplierId == id, ct);
        return Results.Ok(CatalogoMapas.Fornecedor(fornecedor, vinculos));
    }

    private static async Task<IResult> Criar(FornecedorRequest req, HttpContext ctx, AppDbContext db, SupplierService servico,
        IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (CatalogoAcesso.ExigirEdicao(ctx, pecas: false) is { } erro) return erro;

        var fornecedor = new Supplier { TenantId = Usuario.Tenant(ctx) };
        var validacao = await servico.AplicarAsync(fornecedor, Dados(req), ct);
        if (!validacao.Ok) return Erros.Validacao(validacao.Fields);

        db.Suppliers.Add(fornecedor);
        log.Log("Supplier", fornecedor.Id, "catalogo.fornecedor.criado",
            new { nome = fornecedor.Name, documento = fornecedor.Document, telefone = fornecedor.Phone });
        await uow.CommitAsync(ct);

        return Results.Created($"/api/catalogo/fornecedores/{fornecedor.Id}", CatalogoMapas.Fornecedor(fornecedor, 0));
    }

    private static async Task<IResult> Atualizar(Guid id, FornecedorRequest req, HttpContext ctx, AppDbContext db, SupplierService servico,
        IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (CatalogoAcesso.ExigirEdicao(ctx, pecas: false) is { } erro) return erro;

        var fornecedor = await db.Suppliers.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (fornecedor is null) return Erros.NotFound("Fornecedor não encontrado.");

        var antes = new { fornecedor.Name, fornecedor.Document, fornecedor.Phone, fornecedor.IsActive };
        var validacao = await servico.AplicarAsync(fornecedor, Dados(req), ct);
        if (!validacao.Ok) return Erros.Validacao(validacao.Fields);

        log.Log("Supplier", fornecedor.Id, "catalogo.fornecedor.editado",
            new { antes, depois = new { fornecedor.Name, fornecedor.Document, fornecedor.Phone, fornecedor.IsActive } });
        await uow.CommitAsync(ct);

        var vinculos = await db.Parts.CountAsync(p => p.PreferredSupplierId == id, ct);
        return Results.Ok(CatalogoMapas.Fornecedor(fornecedor, vinculos));
    }

    private static async Task<IResult> Ativar(Guid id, AtivoRequest req, HttpContext ctx, AppDbContext db,
        IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (CatalogoAcesso.ExigirEdicao(ctx, pecas: false) is { } erro) return erro;

        var fornecedor = await db.Suppliers.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (fornecedor is null) return Erros.NotFound("Fornecedor não encontrado.");

        fornecedor.IsActive = req.Ativo;
        log.Log("Supplier", fornecedor.Id, req.Ativo ? "catalogo.fornecedor.ativado" : "catalogo.fornecedor.desativado",
            new { nome = fornecedor.Name });
        await uow.CommitAsync(ct);

        var vinculos = await db.Parts.CountAsync(p => p.PreferredSupplierId == id, ct);
        return Results.Ok(CatalogoMapas.Fornecedor(fornecedor, vinculos));
    }

    private static SupplierService.DadosFornecedor Dados(FornecedorRequest req) => new(
        req.Nome, req.Documento, req.Telefone, req.Email, req.Contato, req.PrazoEntregaDias, req.Observacoes, req.Ativo);
}
