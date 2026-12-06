using MareAuto.API.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Catalog;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Catalogo;

/// <summary>
/// <c>/api/catalogo</c> (API §6): busca unificada, serviços, peças, kits, reajuste em lote e
/// "Restaurar catálogo padrão". Fornecedores ficam em <see cref="FornecedoresEndpoints"/> (mesmo
/// prefixo, dono igual — CAT-06). Toda mutação grava <c>ActivityLog</c> e confirma pelo
/// <c>IUnitOfWork</c>, para o log e a mudança entrarem na mesma transação.
/// </summary>
public sealed class CatalogoEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/catalogo").WithTags("Catálogo").RequireAuthorization();

        g.MapGet("/opcoes", Opcoes);
        g.MapGet("/busca", Buscar);

        g.MapGet("/servicos", ListarServicos);
        g.MapGet("/servicos/{id:guid}", ObterServico);
        g.MapPost("/servicos", CriarServico);
        g.MapPut("/servicos/{id:guid}", AtualizarServico);
        g.MapPatch("/servicos/{id:guid}/ativo", AtivarServico);

        g.MapGet("/pecas", ListarPecas);
        g.MapGet("/pecas/{id:guid}", ObterPeca);
        g.MapPost("/pecas", CriarPeca);
        g.MapPut("/pecas/{id:guid}", AtualizarPeca);
        g.MapPatch("/pecas/{id:guid}/ativo", AtivarPeca);

        g.MapGet("/kits", ListarKits);
        g.MapGet("/kits/{id:guid}", ObterKit);
        g.MapPost("/kits", CriarKit);
        g.MapPut("/kits/{id:guid}", AtualizarKit);
        g.MapPatch("/kits/{id:guid}/ativo", AtivarKit);

        g.MapPost("/reajuste", Reajustar);
        g.MapPost("/restaurar-padrao", RestaurarPadrao);
    }

    // ───────────────────────── Opções e busca ─────────────────────────

    private static async Task<IResult> Opcoes(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Catalogo.Ver) is { } erro) return erro;

        var contexto = await CatalogoAcesso.ContextoAsync(db, ct);

        // Categorias e fabricantes já usados pela oficina + os padrões, para o select não nascer vazio.
        var categorias = await db.ServiceCatalogItems.Select(s => s.Category).Distinct().ToListAsync(ct);
        var fabricantes = await db.Parts.Where(p => p.Manufacturer != null)
            .Select(p => p.Manufacturer!).Distinct().OrderBy(m => m).ToListAsync(ct);

        return Results.Ok(new CatalogoOpcoesResponse(
            Categorias: CatalogSeedDefaults.Categorias.Concat(categorias).Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase).ToList(),
            Unidades: Unidades,
            Fabricantes: fabricantes,
            ValorHoraPadrao: contexto.ValorHoraPadrao,
            EstoqueLigado: contexto.EstoqueLigado,
            PodeVerCusto: CatalogoAcesso.PodeVerCusto(ctx),
            PodeEditarServicos: CatalogoAcesso.PodeEditar(ctx, pecas: false),
            PodeEditarPecas: CatalogoAcesso.PodeEditar(ctx, pecas: true),
            PodeReajustar: Permissoes.Pode(ctx, Permissoes.Catalogo.Reajustar)));
    }

    private static readonly string[] Unidades = ["UN", "L", "ML", "KG", "G", "M", "PAR", "JG", "CX", "KIT"];

    private static async Task<IResult> Buscar(HttpContext ctx, AppDbContext db, ICatalogSearchService busca, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Catalogo.Ver) is { } erro) return erro;

        var q = ctx.Request.Query["q"].FirstOrDefault();
        var tipos = (ctx.Request.Query["tipos"].FirstOrDefault() ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.ToLowerInvariant())
            .Where(CatalogKinds.Todos.Contains)
            .ToArray();
        var limite = int.TryParse(ctx.Request.Query["limite"], out var l) ? l : CatalogSearchService.LimitePadrao;
        var incluirInativos = ctx.Request.Query["incluirInativos"] == "true";

        var contexto = await CatalogoAcesso.ContextoAsync(db, ct);
        var hits = await busca.BuscarAsync(q, tipos, limite, apenasAtivos: !incluirInativos, ct);
        var verCusto = CatalogoAcesso.PodeVerCusto(ctx);

        return Results.Ok(hits.Select(h => CatalogoMapas.Busca(h, verCusto, contexto.EstoqueLigado)).ToList());
    }

    // ───────────────────────── Serviços ─────────────────────────

    private static async Task<IResult> ListarServicos(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Catalogo.Ver) is { } erro) return erro;

        var p = Paginacao.Ler(ctx.Request);
        var contexto = await CatalogoAcesso.ContextoAsync(db, ct);
        var categoria = ctx.Request.Query["categoria"].FirstOrDefault();
        var ativo = LerBool(ctx.Request.Query["ativo"].FirstOrDefault());
        var termo = CatalogText.TermoLike(p.Q);

        var query = db.ServiceCatalogItems.AsQueryable();
        if (termo.Length > 0) query = query.Where(s => EF.Functions.Like(s.SearchText, $"%{termo}%"));
        if (!string.IsNullOrWhiteSpace(categoria)) query = query.Where(s => s.Category == categoria);
        if (ativo is not null) query = query.Where(s => s.IsActive == ativo);

        var total = await query.CountAsync(ct);
        query = p.CampoOrdenacao switch
        {
            "nome" => p.Descendente ? query.OrderByDescending(s => s.Name) : query.OrderBy(s => s.Name),
            "preco" => p.Descendente ? query.OrderByDescending(s => s.Price) : query.OrderBy(s => s.Price),
            "uso" => p.Descendente ? query.OrderByDescending(s => s.UsageCount) : query.OrderBy(s => s.UsageCount),
            "categoria" => p.Descendente ? query.OrderByDescending(s => s.Category) : query.OrderBy(s => s.Category),
            _ => query.OrderBy(s => s.Category).ThenBy(s => s.SortOrder).ThenBy(s => s.Name),
        };

        var itens = await query.Aplicar(p).ToListAsync(ct);
        return Results.Ok(Paginacao.Montar(itens.Select(s => CatalogoMapas.Servico(s, contexto.ValorHoraPadrao)).ToList(), total, p));
    }

    private static async Task<IResult> ObterServico(Guid id, HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Catalogo.Ver) is { } erro) return erro;

        var servico = await db.ServiceCatalogItems.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (servico is null) return Erros.NotFound("Serviço não encontrado no catálogo.");

        var contexto = await CatalogoAcesso.ContextoAsync(db, ct);
        return Results.Ok(CatalogoMapas.Servico(servico, contexto.ValorHoraPadrao));
    }

    private static async Task<IResult> CriarServico(ServicoRequest req, HttpContext ctx, AppDbContext db,
        IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (CatalogoAcesso.ExigirEdicao(ctx, pecas: false) is { } erro) return erro;

        var contexto = await CatalogoAcesso.ContextoAsync(db, ct);
        var servico = new ServiceCatalogItem { TenantId = Usuario.Tenant(ctx) };

        if (await AplicarServicoAsync(servico, req, db, novo: true, ct) is { } invalido) return invalido;
        CatalogPricing.AtualizarPreco(servico, contexto.ValorHoraPadrao);
        CatalogText.Atualizar(servico);

        db.ServiceCatalogItems.Add(servico);
        log.Log("ServiceCatalogItem", servico.Id, "catalogo.servico.criado",
            new { codigo = servico.Code, nome = servico.Name, preco = servico.Price, tipoPreco = servico.PriceType.ToString() });
        await uow.CommitAsync(ct);

        return Results.Created($"/api/catalogo/servicos/{servico.Id}", CatalogoMapas.Servico(servico, contexto.ValorHoraPadrao));
    }

    private static async Task<IResult> AtualizarServico(Guid id, ServicoRequest req, HttpContext ctx, AppDbContext db,
        IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (CatalogoAcesso.ExigirEdicao(ctx, pecas: false) is { } erro) return erro;

        var servico = await db.ServiceCatalogItems.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (servico is null) return Erros.NotFound("Serviço não encontrado no catálogo.");

        var contexto = await CatalogoAcesso.ContextoAsync(db, ct);
        var antes = new { servico.Code, servico.Name, servico.Price, servico.StandardMinutes, servico.IsActive };

        if (await AplicarServicoAsync(servico, req, db, novo: false, ct) is { } invalido) return invalido;
        CatalogPricing.AtualizarPreco(servico, contexto.ValorHoraPadrao);
        CatalogText.Atualizar(servico);

        log.Log("ServiceCatalogItem", servico.Id, "catalogo.servico.editado",
            new { antes, depois = new { servico.Code, servico.Name, servico.Price, servico.StandardMinutes, servico.IsActive } });
        await uow.CommitAsync(ct);

        return Results.Ok(CatalogoMapas.Servico(servico, contexto.ValorHoraPadrao));
    }

    private static async Task<IResult> AtivarServico(Guid id, AtivoRequest req, HttpContext ctx, AppDbContext db,
        IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (CatalogoAcesso.ExigirEdicao(ctx, pecas: false) is { } erro) return erro;

        var servico = await db.ServiceCatalogItems.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (servico is null) return Erros.NotFound("Serviço não encontrado no catálogo.");

        servico.IsActive = req.Ativo;
        log.Log("ServiceCatalogItem", servico.Id, req.Ativo ? "catalogo.servico.ativado" : "catalogo.servico.desativado",
            new { codigo = servico.Code });
        await uow.CommitAsync(ct);

        var contexto = await CatalogoAcesso.ContextoAsync(db, ct);
        return Results.Ok(CatalogoMapas.Servico(servico, contexto.ValorHoraPadrao));
    }

    /// <summary>Valida e aplica o request no serviço; devolve o 400 pronto quando algo está errado.</summary>
    private static async Task<IResult?> AplicarServicoAsync(ServiceCatalogItem servico, ServicoRequest req, AppDbContext db, bool novo, CancellationToken ct)
    {
        var fields = new Dictionary<string, string>();

        var codigo = req.Codigo?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(codigo)) fields["codigo"] = "Informe um código curto, ex.: OLEO-MOTOR.";
        else if (codigo.Length > 20) fields["codigo"] = "Código com no máximo 20 caracteres.";

        var nome = req.Nome?.Trim();
        if (string.IsNullOrWhiteSpace(nome) || nome.Length < 2) fields["nome"] = "Informe o nome do serviço.";
        else if (nome.Length > 160) fields["nome"] = "Nome com no máximo 160 caracteres.";

        var categoria = string.IsNullOrWhiteSpace(req.Categoria) ? CatalogSeedDefaults.CategoriaGeral : req.Categoria.Trim();
        if (categoria.Length > 60) fields["categoria"] = "Categoria com no máximo 60 caracteres.";

        var tipoPreco = req.TipoPreco ?? PriceType.Fixed;
        var minutos = req.MinutosPadrao ?? 0;
        if (minutos is < 0 or > 1440) fields["minutosPadrao"] = "Tempo padrão entre 0 e 1440 minutos (24 h).";
        if (tipoPreco == PriceType.Hourly && minutos <= 0)
            fields["minutosPadrao"] = "Serviço cobrado por hora precisa de tempo padrão maior que zero.";

        if (tipoPreco == PriceType.Fixed)
        {
            if (req.Preco is null) fields["preco"] = "Informe o preço do serviço.";
            else if (req.Preco is < 0m or > 999_999m) fields["preco"] = "Preço entre 0 e 999.999.";
        }
        if (req.ValorHora is not null && (req.ValorHora <= 0m || req.ValorHora > 99_999m))
            fields["valorHora"] = "Valor-hora maior que zero (deixe em branco para usar o da oficina).";

        if (req.GarantiaDias is < 0 or > 3650) fields["garantiaDias"] = "Garantia entre 0 e 3650 dias.";
        if (req.GarantiaKm is < 0 or > 500_000) fields["garantiaKm"] = "Garantia entre 0 e 500.000 km.";
        if (req.ComissaoPercent is < 0m or > 100m) fields["comissaoPercent"] = "Comissão entre 0% e 100%.";

        if (fields.Count == 0)
        {
            var duplicado = await db.ServiceCatalogItems.AnyAsync(s => s.Id != servico.Id && s.Code == codigo, ct);
            if (duplicado) fields["codigo"] = "Já existe um serviço com este código.";
        }

        if (fields.Count > 0) return Erros.Validacao(fields);

        servico.Code = codigo!;
        servico.Name = nome!;
        servico.Synonyms = Sinonimos(req.Sinonimos);
        servico.Description = Texto(req.Descricao, 2000);
        servico.Category = categoria;
        servico.StandardMinutes = minutos;
        servico.PriceType = tipoPreco;
        servico.Price = tipoPreco == PriceType.Fixed ? CatalogPricing.Centavos(req.Preco ?? 0m) : servico.Price;
        servico.HourlyRate = tipoPreco == PriceType.Hourly ? req.ValorHora : null;
        servico.WarrantyDays = req.GarantiaDias;
        servico.WarrantyKm = req.GarantiaKm;
        servico.MaintenanceTypeId = req.MaintenanceTypeId;
        servico.CommissionPercent = req.ComissaoPercent;
        if (req.Ativo is not null) servico.IsActive = req.Ativo.Value;
        if (req.Ordem is not null) servico.SortOrder = req.Ordem.Value;
        else if (novo) servico.SortOrder = 1000;

        return null;
    }

    // ───────────────────────── Peças ─────────────────────────

    private static async Task<IResult> ListarPecas(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Catalogo.Ver) is { } erro) return erro;

        var p = Paginacao.Ler(ctx.Request);
        var contexto = await CatalogoAcesso.ContextoAsync(db, ct);
        var verCusto = CatalogoAcesso.PodeVerCusto(ctx);
        var fabricante = ctx.Request.Query["fabricante"].FirstOrDefault();
        var ativo = LerBool(ctx.Request.Query["ativo"].FirstOrDefault());
        var abaixoDoMinimo = ctx.Request.Query["abaixoDoMinimo"] == "true";
        var termo = CatalogText.TermoLike(p.Q);

        var query = db.Parts.Include(x => x.PreferredSupplier).AsQueryable();
        if (termo.Length > 0) query = query.Where(x => EF.Functions.Like(x.SearchText, $"%{termo}%"));
        if (!string.IsNullOrWhiteSpace(fabricante)) query = query.Where(x => x.Manufacturer == fabricante);
        if (ativo is not null) query = query.Where(x => x.IsActive == ativo);
        // Só faz sentido com Estoque ligado (o saldo é mantido por ele).
        if (abaixoDoMinimo && contexto.EstoqueLigado)
            query = query.Where(x => x.MinStockQuantity != null && x.StockQuantity <= x.MinStockQuantity);

        var total = await query.CountAsync(ct);
        query = p.CampoOrdenacao switch
        {
            "nome" => p.Descendente ? query.OrderByDescending(x => x.Name) : query.OrderBy(x => x.Name),
            "preco" => p.Descendente ? query.OrderByDescending(x => x.SalePrice) : query.OrderBy(x => x.SalePrice),
            "saldo" => p.Descendente ? query.OrderByDescending(x => x.StockQuantity) : query.OrderBy(x => x.StockQuantity),
            "uso" => p.Descendente ? query.OrderByDescending(x => x.UsageCount) : query.OrderBy(x => x.UsageCount),
            _ => query.OrderBy(x => x.Name),
        };

        var itens = await query.Aplicar(p).ToListAsync(ct);
        var dtos = itens.Select(x => CatalogoMapas.Peca(db, x, verCusto, contexto.EstoqueLigado, x.PreferredSupplier?.Name)).ToList();
        return Results.Ok(Paginacao.Montar(dtos, total, p));
    }

    private static async Task<IResult> ObterPeca(Guid id, HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Catalogo.Ver) is { } erro) return erro;

        var peca = await db.Parts.Include(p => p.PreferredSupplier).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (peca is null) return Erros.NotFound("Peça não encontrada no catálogo.");

        var contexto = await CatalogoAcesso.ContextoAsync(db, ct);
        return Results.Ok(CatalogoMapas.Peca(db, peca, CatalogoAcesso.PodeVerCusto(ctx), contexto.EstoqueLigado, peca.PreferredSupplier?.Name));
    }

    private static async Task<IResult> CriarPeca(PecaRequest req, HttpContext ctx, AppDbContext db,
        IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (CatalogoAcesso.ExigirEdicao(ctx, pecas: true) is { } erro) return erro;

        var contexto = await CatalogoAcesso.ContextoAsync(db, ct);
        var peca = new Part { TenantId = Usuario.Tenant(ctx) };

        if (await AplicarPecaAsync(peca, req, db, contexto.EstoqueLigado, ct) is { } invalido) return invalido;

        db.Parts.Add(peca);
        log.Log("Part", peca.Id, "catalogo.peca.criada", new { sku = peca.Sku, nome = peca.Name, precoVenda = peca.SalePrice });
        await uow.CommitAsync(ct);

        var fornecedor = peca.PreferredSupplierId is null ? null
            : await db.Suppliers.Where(f => f.Id == peca.PreferredSupplierId).Select(f => f.Name).FirstOrDefaultAsync(ct);

        return Results.Created($"/api/catalogo/pecas/{peca.Id}",
            CatalogoMapas.Peca(db, peca, CatalogoAcesso.PodeVerCusto(ctx), contexto.EstoqueLigado, fornecedor));
    }

    private static async Task<IResult> AtualizarPeca(Guid id, PecaRequest req, HttpContext ctx, AppDbContext db,
        IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (CatalogoAcesso.ExigirEdicao(ctx, pecas: true) is { } erro) return erro;

        var peca = await db.Parts.Include(p => p.PreferredSupplier).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (peca is null) return Erros.NotFound("Peça não encontrada no catálogo.");

        // `xmin` (API §0): duas pessoas no mesmo cadastro → 409 em vez de uma sobrescrever a outra.
        if (CatalogoAcesso.ConflitoDeEdicao(db, peca, req.RowVersion)) return Erros.ConflitoEdicao();

        var contexto = await CatalogoAcesso.ContextoAsync(db, ct);
        var antes = new { peca.Sku, peca.Name, peca.SalePrice, peca.CostPrice, peca.IsActive };

        if (await AplicarPecaAsync(peca, req, db, contexto.EstoqueLigado, ct) is { } invalido) return invalido;

        log.Log("Part", peca.Id, "catalogo.peca.editada",
            new { antes, depois = new { peca.Sku, peca.Name, peca.SalePrice, peca.CostPrice, peca.IsActive } });

        try
        {
            await uow.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Erros.ConflitoEdicao();
        }

        var fornecedor = peca.PreferredSupplierId is null ? null
            : await db.Suppliers.Where(f => f.Id == peca.PreferredSupplierId).Select(f => f.Name).FirstOrDefaultAsync(ct);

        return Results.Ok(CatalogoMapas.Peca(db, peca, CatalogoAcesso.PodeVerCusto(ctx), contexto.EstoqueLigado, fornecedor));
    }

    private static async Task<IResult> AtivarPeca(Guid id, AtivoRequest req, HttpContext ctx, AppDbContext db,
        IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (CatalogoAcesso.ExigirEdicao(ctx, pecas: true) is { } erro) return erro;

        var peca = await db.Parts.Include(p => p.PreferredSupplier).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (peca is null) return Erros.NotFound("Peça não encontrada no catálogo.");

        peca.IsActive = req.Ativo;
        log.Log("Part", peca.Id, req.Ativo ? "catalogo.peca.ativada" : "catalogo.peca.desativada", new { sku = peca.Sku });
        await uow.CommitAsync(ct);

        var contexto = await CatalogoAcesso.ContextoAsync(db, ct);
        return Results.Ok(CatalogoMapas.Peca(db, peca, CatalogoAcesso.PodeVerCusto(ctx), contexto.EstoqueLigado, peca.PreferredSupplier?.Name));
    }

    private static async Task<IResult?> AplicarPecaAsync(Part peca, PecaRequest req, AppDbContext db, bool estoqueLigado, CancellationToken ct)
    {
        var fields = new Dictionary<string, string>();

        var sku = req.Sku?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(sku)) fields["sku"] = "Informe o código (SKU) da peça.";
        else if (sku.Length > 40) fields["sku"] = "Código com no máximo 40 caracteres.";

        var nome = req.Nome?.Trim();
        if (string.IsNullOrWhiteSpace(nome) || nome.Length < 2) fields["nome"] = "Informe o nome da peça.";
        else if (nome.Length > 160) fields["nome"] = "Nome com no máximo 160 caracteres.";

        var unidade = string.IsNullOrWhiteSpace(req.Unidade) ? "UN" : req.Unidade.Trim().ToUpperInvariant();
        if (unidade.Length > 10) fields["unidade"] = "Unidade com no máximo 10 caracteres.";

        var markupManda = req.MarkupPercent is not null && req.Custo is > 0m;
        if (!markupManda && req.PrecoVenda is null) fields["precoVenda"] = "Informe o preço de venda (ou custo + markup).";
        if (req.PrecoVenda is < 0m or > 999_999m) fields["precoVenda"] = "Preço entre 0 e 999.999.";
        if (req.Custo is < 0m or > 999_999m) fields["custo"] = "Custo entre 0 e 999.999.";
        if (req.MarkupPercent is < -100m or > 1000m) fields["markupPercent"] = "Markup entre -100% e 1000%.";
        if (req.GarantiaDias is < 0 or > 3650) fields["garantiaDias"] = "Garantia entre 0 e 3650 dias.";
        if (req.EstoqueMinimo is < 0m or > 999_999m) fields["estoqueMinimo"] = "Estoque mínimo entre 0 e 999.999.";
        if (!string.IsNullOrWhiteSpace(req.CodigoBarras) && req.CodigoBarras.Trim().Length > 20)
            fields["codigoBarras"] = "Código de barras com no máximo 20 caracteres.";

        if (fields.Count == 0)
        {
            var duplicado = await db.Parts.AnyAsync(p => p.Id != peca.Id && p.Sku == sku, ct);
            if (duplicado) fields["sku"] = "Já existe uma peça com este código (SKU).";
        }

        if (req.FornecedorId is { } fornecedorId && fornecedorId != Guid.Empty)
        {
            var existe = await db.Suppliers.AnyAsync(f => f.Id == fornecedorId, ct);
            if (!existe) fields["fornecedorId"] = "Fornecedor não encontrado. Recarregue a lista e escolha de novo.";
        }

        if (fields.Count > 0) return Erros.Validacao(fields);

        peca.Sku = sku!;
        peca.Name = nome!;
        peca.Synonyms = Sinonimos(req.Sinonimos);
        peca.Description = Texto(req.Descricao, 2000);
        peca.Manufacturer = Texto(req.Fabricante, 80);
        peca.ManufacturerCode = Texto(req.CodigoFabricante, 60);
        peca.Barcode = Texto(req.CodigoBarras, 20);
        peca.Unit = unidade;
        peca.CostPrice = req.Custo;
        peca.SalePrice = req.PrecoVenda ?? peca.SalePrice;
        peca.MarkupPercent = req.MarkupPercent;
        peca.Application = Texto(req.Aplicacao, 1000);
        peca.WarrantyDays = req.GarantiaDias;
        peca.PreferredSupplierId = req.FornecedorId == Guid.Empty ? null : req.FornecedorId;
        if (req.Ativo is not null) peca.IsActive = req.Ativo.Value;

        // Saldo, reservado e custo médio são do módulo estoque: o catálogo só aceita o mínimo e a
        // localização, e só quando o módulo está ligado (API §6).
        if (estoqueLigado)
        {
            peca.MinStockQuantity = req.EstoqueMinimo;
            peca.Location = Texto(req.Localizacao, 40);
        }

        CatalogPricing.Conciliar(peca, markupManda);
        CatalogText.Atualizar(peca);
        return null;
    }

    // ───────────────────────── Kits ─────────────────────────

    private static async Task<IResult> ListarKits(HttpContext ctx, AppDbContext db, ICatalogSearchService busca, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Catalogo.Ver) is { } erro) return erro;

        var p = Paginacao.Ler(ctx.Request);
        var ativo = LerBool(ctx.Request.Query["ativo"].FirstOrDefault());
        var termo = CatalogText.TermoLike(p.Q);

        var query = db.Kits.AsQueryable();
        if (termo.Length > 0) query = query.Where(k => EF.Functions.Like(k.SearchText, $"%{termo}%"));
        if (ativo is not null) query = query.Where(k => k.IsActive == ativo);

        var total = await query.CountAsync(ct);
        var kits = await query.OrderBy(k => k.SortOrder).ThenBy(k => k.Name).Aplicar(p).ToListAsync(ct);

        var dtos = new List<KitResponse>(kits.Count);
        foreach (var kit in kits)
        {
            var expandido = await busca.ExpandirKitAsync(kit.Id, ct);
            if (expandido is not null) dtos.Add(CatalogoMapas.Kit(expandido, kit.SortOrder));
        }

        return Results.Ok(Paginacao.Montar(dtos, total, p));
    }

    private static async Task<IResult> ObterKit(Guid id, HttpContext ctx, AppDbContext db, ICatalogSearchService busca, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Catalogo.Ver) is { } erro) return erro;

        var ordem = await db.Kits.Where(k => k.Id == id).Select(k => (int?)k.SortOrder).FirstOrDefaultAsync(ct);
        if (ordem is null) return Erros.NotFound("Kit não encontrado no catálogo.");

        var expandido = await busca.ExpandirKitAsync(id, ct);
        if (expandido is null) return Erros.NotFound("Kit não encontrado no catálogo.");

        return Results.Ok(CatalogoMapas.Kit(expandido, ordem.Value));
    }

    private static async Task<IResult> CriarKit(KitRequest req, HttpContext ctx, AppDbContext db, ICatalogSearchService busca,
        IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (CatalogoAcesso.ExigirEdicao(ctx, pecas: false) is { } erro) return erro;

        var kit = new Kit { TenantId = Usuario.Tenant(ctx) };
        if (await AplicarKitAsync(kit, req, db, novo: true, ct) is { } invalido) return invalido;

        db.Kits.Add(kit);
        log.Log("Kit", kit.Id, "catalogo.kit.criado", new { codigo = kit.Code, nome = kit.Name, itens = kit.Items.Count });
        await uow.CommitAsync(ct);

        var expandido = await busca.ExpandirKitAsync(kit.Id, ct);
        return Results.Created($"/api/catalogo/kits/{kit.Id}", expandido is null ? null : CatalogoMapas.Kit(expandido, kit.SortOrder));
    }

    private static async Task<IResult> AtualizarKit(Guid id, KitRequest req, HttpContext ctx, AppDbContext db, ICatalogSearchService busca,
        IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (CatalogoAcesso.ExigirEdicao(ctx, pecas: false) is { } erro) return erro;

        var kit = await db.Kits.Include(k => k.Items).FirstOrDefaultAsync(k => k.Id == id, ct);
        if (kit is null) return Erros.NotFound("Kit não encontrado no catálogo.");

        var antes = new { kit.Code, kit.Name, itens = kit.Items.Count };
        if (await AplicarKitAsync(kit, req, db, novo: false, ct) is { } invalido) return invalido;

        log.Log("Kit", kit.Id, "catalogo.kit.editado", new { antes, depois = new { kit.Code, kit.Name, itens = kit.Items.Count } });
        await uow.CommitAsync(ct);

        var expandido = await busca.ExpandirKitAsync(kit.Id, ct);
        return expandido is null ? Erros.NotFound("Kit não encontrado no catálogo.") : Results.Ok(CatalogoMapas.Kit(expandido, kit.SortOrder));
    }

    private static async Task<IResult> AtivarKit(Guid id, AtivoRequest req, HttpContext ctx, AppDbContext db, ICatalogSearchService busca,
        IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (CatalogoAcesso.ExigirEdicao(ctx, pecas: false) is { } erro) return erro;

        var kit = await db.Kits.FirstOrDefaultAsync(k => k.Id == id, ct);
        if (kit is null) return Erros.NotFound("Kit não encontrado no catálogo.");

        kit.IsActive = req.Ativo;
        log.Log("Kit", kit.Id, req.Ativo ? "catalogo.kit.ativado" : "catalogo.kit.desativado", new { codigo = kit.Code });
        await uow.CommitAsync(ct);

        var expandido = await busca.ExpandirKitAsync(kit.Id, ct);
        return expandido is null ? Erros.NotFound("Kit não encontrado no catálogo.") : Results.Ok(CatalogoMapas.Kit(expandido, kit.SortOrder));
    }

    private static async Task<IResult?> AplicarKitAsync(Kit kit, KitRequest req, AppDbContext db, bool novo, CancellationToken ct)
    {
        var fields = new Dictionary<string, string>();

        var codigo = req.Codigo?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(codigo)) fields["codigo"] = "Informe um código curto para o kit, ex.: KIT-OLEO.";
        else if (codigo.Length > 20) fields["codigo"] = "Código com no máximo 20 caracteres.";

        var nome = req.Nome?.Trim();
        if (string.IsNullOrWhiteSpace(nome) || nome.Length < 2) fields["nome"] = "Informe o nome do kit.";
        else if (nome.Length > 160) fields["nome"] = "Nome com no máximo 160 caracteres.";

        var itens = req.Itens ?? [];
        if (itens.Length == 0) fields["itens"] = "Adicione ao menos um serviço ou peça ao kit.";
        if (itens.Length > 50) fields["itens"] = "Kit com no máximo 50 itens.";

        for (var i = 0; i < itens.Length; i++)
        {
            var item = itens[i];
            var temServico = item.ServicoId is { } s && s != Guid.Empty;
            var temPeca = item.PecaId is { } p && p != Guid.Empty;
            if (temServico == temPeca)
                fields[$"itens[{i}]"] = "Cada linha do kit é um serviço OU uma peça.";
            else if (item.Quantidade is null or <= 0m or > 9999m)
                fields[$"itens[{i}].quantidade"] = "Quantidade maior que zero.";
        }

        if (fields.Count == 0)
        {
            var duplicado = await db.Kits.AnyAsync(k => k.Id != kit.Id && k.Code == codigo, ct);
            if (duplicado) fields["codigo"] = "Já existe um kit com este código.";

            var servicoIds = itens.Where(i => i.ServicoId is not null).Select(i => i.ServicoId!.Value).Distinct().ToArray();
            var pecaIds = itens.Where(i => i.PecaId is not null).Select(i => i.PecaId!.Value).Distinct().ToArray();

            var servicosOk = await db.ServiceCatalogItems.CountAsync(s => servicoIds.Contains(s.Id), ct);
            if (servicosOk != servicoIds.Length) fields["itens"] = "Um dos serviços do kit não existe mais. Recarregue e monte o kit de novo.";

            var pecasOk = await db.Parts.CountAsync(p => pecaIds.Contains(p.Id), ct);
            if (pecasOk != pecaIds.Length) fields["itens"] = "Uma das peças do kit não existe mais. Recarregue e monte o kit de novo.";
        }

        if (fields.Count > 0) return Erros.Validacao(fields);

        kit.Code = codigo!;
        kit.Name = nome!;
        kit.Description = Texto(req.Descricao, 2000);
        if (req.Ativo is not null) kit.IsActive = req.Ativo.Value;
        if (req.Ordem is not null) kit.SortOrder = req.Ordem.Value;
        else if (novo) kit.SortOrder = 1000;
        CatalogText.Atualizar(kit);

        // Linhas são substituídas por inteiro: é como a tela edita (lista completa no PUT).
        if (kit.Items.Count > 0) db.KitItems.RemoveRange(kit.Items);
        kit.Items.Clear();

        var ordem = 0;
        foreach (var item in itens)
        {
            ordem += 10;
            kit.Items.Add(new KitItem
            {
                TenantId = kit.TenantId,
                KitId = kit.Id,
                ServiceCatalogItemId = item.ServicoId == Guid.Empty ? null : item.ServicoId,
                PartId = item.PecaId == Guid.Empty ? null : item.PecaId,
                Quantity = item.Quantidade ?? 1m,
                SortOrder = ordem,
            });
        }

        return null;
    }

    // ───────────────────────── Reajuste e restauração ─────────────────────────

    private static async Task<IResult> Reajustar(ReajusteRequest req, HttpContext ctx, AppDbContext db,
        PriceAdjustService servico, IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        // Só Dono e Gerente (REQUISITOS §3, `catalogo.reajustar`).
        if (Permissoes.ExigirTotal(ctx, Permissoes.Catalogo.Reajustar) is { } erro) return erro;

        var fields = new Dictionary<string, string>();
        var alvo = req.Alvo?.Trim().ToLowerInvariant();
        if (alvo != PriceAdjustTargets.Servicos && alvo != PriceAdjustTargets.Pecas)
            fields["alvo"] = "Escolha reajustar serviços ou peças.";

        if (req.Percentual is null) fields["percentual"] = "Informe o percentual do reajuste.";
        else if (!PriceAdjustService.PercentualValido(req.Percentual.Value))
            fields["percentual"] = $"Percentual entre {PriceAdjustService.PercentualMinimo}% e {PriceAdjustService.PercentualMaximo}%, diferente de zero.";

        if (fields.Count > 0) return Erros.Validacao(fields);

        var previa = req.Previa ?? true;
        var categoria = string.IsNullOrWhiteSpace(req.Categoria) ? null : req.Categoria.Trim();
        var resultado = await servico.ReajustarAsync(alvo!, req.Percentual!.Value, categoria, previa, req.ApenasAtivos ?? true, ct);

        if (!previa)
        {
            // Highlight: reajuste em lote é o tipo de mudança que a auditoria precisa achar rápido (CAT-05).
            log.Log(alvo == PriceAdjustTargets.Servicos ? "ServiceCatalogItem" : "Part", Guid.Empty, "catalogo.reajuste",
                new
                {
                    alvo,
                    percentual = req.Percentual,
                    categoria,
                    itens = resultado.Total,
                    somaAntes = resultado.SomaAntes,
                    somaDepois = resultado.SomaDepois,
                },
                highlight: true);
            await uow.CommitAsync(ct);
        }

        return Results.Ok(new ReajusteResponse(
            resultado.Alvo,
            resultado.Percentual,
            resultado.Previa,
            resultado.Total,
            resultado.SomaAntes,
            resultado.SomaDepois,
            resultado.Itens.Select(i => new ReajusteItemResponse(i.Tipo, i.Id, i.Codigo, i.Nome, i.Categoria, i.PrecoAntes, i.PrecoDepois)).ToList()));
    }

    private static async Task<IResult> RestaurarPadrao(HttpContext ctx, AppDbContext db, IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (CatalogoAcesso.ExigirEdicao(ctx, pecas: false) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var r = await CatalogSeedDefaults.AplicarAsync(db, tenantId, incluirFornecedores: false, ct);

        log.Log("ServiceCatalogItem", Guid.Empty, "catalogo.restaurar_padrao",
            new { servicosCriados = r.ServicosCriados, kitsCriados = r.KitsCriados, vinculos = r.VinculosDeManutencao }, highlight: true);
        await uow.CommitAsync(ct);

        return Results.Ok(new RestaurarPadraoResponse(r.ServicosCriados, r.KitsCriados, r.FornecedoresCriados, r.VinculosDeManutencao));
    }

    // ───────────────────────── Utilidades ─────────────────────────

    /// <summary>Sinônimos: apara, tira vazios e repetidos, limita a 10 (chips da tela).</summary>
    internal static string[] Sinonimos(string[]? valores) =>
        (valores ?? [])
            .Select(v => v?.Trim() ?? string.Empty)
            .Where(v => v.Length is > 0 and <= 80)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Take(10)
            .ToArray();

    internal static string? Texto(string? valor, int max)
    {
        var texto = valor?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;
        return texto.Length <= max ? texto : texto[..max];
    }

    /// <summary>Query <c>?ativo=true|false</c>; ausente/inválido = sem filtro.</summary>
    internal static bool? LerBool(string? valor) => valor switch
    {
        "true" or "1" => true,
        "false" or "0" => false,
        _ => null,
    };
}
