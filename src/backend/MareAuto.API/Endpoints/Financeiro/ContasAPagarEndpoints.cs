using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Finance;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Financeiro;

/// <summary>
/// Contas a pagar (FIN-05) — API §18.1.
///
/// <para>
/// Arquivo próprio, mesmo <c>MapGroup("/api/financeiro")</c>: a guarda
/// <see cref="FinanceiroAcesso.ExigirAsync"/> (flag do módulo antes da permissão) continua valendo
/// igual, e <c>FinanceiroEndpoints.cs</c> não cresce para 800 linhas.
/// </para>
///
/// <para>
/// <c>financeiro.pagar</c> já é exatamente Dono, Gerente e Financeiro, então NÃO se chama
/// <c>ExigirAutorizador</c> nas rotas de pagar e cancelar — seria redundante. Isto está escrito
/// para ninguém "consertar" acrescentando a chamada depois.
/// </para>
/// </summary>
public sealed class ContasAPagarEndpoints : IEndpointModule
{
    /// <summary>Teto de contas lidas para os totais do recorte. Mesmo número do painel a receber.</summary>
    private const int TetoDeTotais = 5000;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/financeiro")
            .WithTags("Contas a pagar")
            .RequireAuthorization();

        g.MapGet("/a-pagar", Listar);
        g.MapGet("/a-pagar/resumo", Resumo);
        g.MapGet("/a-pagar/{id:guid}", Detalhe);
        g.MapPost("/a-pagar", Criar);
        g.MapPut("/a-pagar/{id:guid}", Atualizar);
        g.MapPost("/a-pagar/{id:guid}/pagar", Pagar);
        g.MapPost("/a-pagar/{id:guid}/cancelar", Cancelar);
        g.MapPost("/a-pagar/{id:guid}/adiar", Adiar);
        g.MapPost("/a-pagar/pagamentos/{id:guid}/estornar", Estornar);

        g.MapGet("/contas-fixas", ListarFixas);
        g.MapPost("/contas-fixas", CriarFixa);
        g.MapPut("/contas-fixas/{id:guid}", AtualizarFixa);
        g.MapPost("/contas-fixas/{id:guid}/pausar", PausarFixa);
        g.MapPost("/contas-fixas/{id:guid}/retomar", RetomarFixa);
        g.MapPost("/contas-fixas/{id:guid}/encerrar", EncerrarFixa);

        g.MapGet("/categorias", ListarCategorias);
        g.MapPost("/categorias", CriarCategoria);
        g.MapPut("/categorias/{id:guid}", AtualizarCategoria);
        g.MapPost("/categorias/restaurar-padrao", RestaurarCategorias);
    }

    // ───────────────────────────── painel ─────────────────────────────

    /// <summary>
    /// <c>GET /api/financeiro/a-pagar?status=&amp;categoriaId=&amp;venceAte=&amp;q=&amp;page=</c>
    ///
    /// <para>
    /// Os totais são do RECORTE inteiro, não da página: quem paga conta soma antes de decidir, e
    /// um total que muda ao virar a página não serve para nada.
    /// </para>
    /// </summary>
    private static async Task<IResult> Listar(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Ver, ct) is { } erro) return erro;

        var p = Paginacao.Ler(ctx.Request);
        var hoje = await HojeAsync(db, ct);
        var query = Filtrar(db.Payables.AsNoTracking(), ctx.Request, hoje);

        var total = await query.CountAsync(ct);

        // Abertas primeiro, depois por vencimento — a ordem em que se paga.
        var itens = await query
            .OrderBy(c => c.Status == PayableStatus.Paid || c.Status == PayableStatus.Cancelled)
            .ThenBy(c => c.DueDate)
            .ThenBy(c => c.Number)
            .Aplicar(p)
            .ToListAsync(ct);

        var doRecorte = await query.Take(TetoDeTotais)
            .Select(c => new { c.Status, c.DueDate, Saldo = c.Amount - c.PaidAmount })
            .ToListAsync(ct);

        var abertas = doRecorte.Where(c => c.Status is PayableStatus.Pending or PayableStatus.Overdue).ToList();
        var seteDias = hoje.AddDays(7);

        return Results.Ok(new APagarResposta(
            await EmDtoAsync(db, itens, hoje, ct),
            total, p.Page, p.PageSize,
            TotalEmAberto: abertas.Sum(c => c.Saldo),
            TotalVencido: abertas.Where(c => c.DueDate < hoje).Sum(c => c.Saldo),
            Vencidas: abertas.Count(c => c.DueDate < hoje),
            TotalVenceHoje: abertas.Where(c => c.DueDate == hoje).Sum(c => c.Saldo),
            VenceHoje: abertas.Count(c => c.DueDate == hoje),
            TotalProximos7: abertas.Where(c => c.DueDate > hoje && c.DueDate <= seteDias).Sum(c => c.Saldo)));
    }

    /// <summary><c>GET /api/financeiro/a-pagar/resumo</c> — os cartões do topo.</summary>
    private static async Task<IResult> Resumo(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Ver, ct) is { } erro) return erro;

        var hoje = await HojeAsync(db, ct);
        var seteDias = hoje.AddDays(7);
        var inicioDoMes = new DateOnly(hoje.Year, hoje.Month, 1);

        var abertas = await db.Payables.AsNoTracking()
            .Where(c => c.Status == PayableStatus.Pending || c.Status == PayableStatus.Overdue)
            .Select(c => new { c.DueDate, Saldo = c.Amount - c.PaidAmount })
            .ToListAsync(ct);

        // O desembolso do mês vem das BAIXAS (pela data do extrato), não das contas: conta de
        // janeiro paga em fevereiro saiu do caixa em fevereiro.
        var pagoNoMes = await db.PayablePayments.AsNoTracking()
            .Where(b => b.Status == PaymentRecordStatus.Paid && b.PaidOn >= inicioDoMes && b.PaidOn <= hoje)
            .SumAsync(b => (decimal?)b.CashOut, ct) ?? 0m;

        return Results.Ok(new ResumoAPagarResposta(
            VenceHoje: abertas.Where(c => c.DueDate == hoje).Sum(c => c.Saldo),
            QtdVenceHoje: abertas.Count(c => c.DueDate == hoje),
            Vencido: abertas.Where(c => c.DueDate < hoje).Sum(c => c.Saldo),
            QtdVencidas: abertas.Count(c => c.DueDate < hoje),
            Proximos7: abertas.Where(c => c.DueDate > hoje && c.DueDate <= seteDias).Sum(c => c.Saldo),
            PagoNoMes: pagoNoMes));
    }

    private static async Task<IResult> Detalhe(Guid id, HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Ver, ct) is { } erro) return erro;

        var conta = await db.Payables.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (conta is null) return Erros.NotFound("Conta não encontrada.");

        var hoje = await HojeAsync(db, ct);
        var baixas = await db.PayablePayments.AsNoTracking()
            .Where(b => b.PayableId == id)
            .OrderBy(b => b.PaidOn).ThenBy(b => b.CreatedAt)
            .ToListAsync(ct);

        var autores = await NomesAsync(db, baixas.Select(b => b.PaidById), ct);
        var dto = (await EmDtoAsync(db, [conta], hoje, ct))[0];

        return Results.Ok(new ContaDetalheResposta(dto, baixas.Select(b => new BaixaDto(
            b.Id, b.Amount, b.LateFee, b.Discount, b.CashOut, b.Method, Rotulos.FormaDePagamento(b.Method),
            b.PaidOn, b.Reference,
            b.ReceiptFileKey is null ? null : $"/api/arquivos/{b.ReceiptFileKey}",
            b.PaidById is { } a && autores.TryGetValue(a, out var nome) ? nome : null,
            b.Status, b.ReversalOfId is not null)).ToList()));
    }

    // ───────────────────────────── escrita ─────────────────────────────

    private static async Task<IResult> Criar(ContaRequest req, HttpContext ctx, AppDbContext db,
        IPayableService contas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Pagar, ct) is { } erro) return erro;

        var (conta, falha) = await contas.CriarAsync(Pedido(req, ctx), ct);
        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        var hoje = await HojeAsync(db, ct);
        return Results.Ok((await EmDtoAsync(db, [conta!], hoje, ct))[0]);
    }

    private static async Task<IResult> Atualizar(Guid id, ContaRequest req, HttpContext ctx, AppDbContext db,
        IPayableService contas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Pagar, ct) is { } erro) return erro;

        var (conta, falha) = await contas.AtualizarAsync(Pedido(req, ctx) with { Id = id }, ct);
        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        var hoje = await HojeAsync(db, ct);
        return Results.Ok((await EmDtoAsync(db, [conta!], hoje, ct))[0]);
    }

    private static async Task<IResult> Pagar(Guid id, PagarContaRequest req, HttpContext ctx, AppDbContext db,
        IPayableService contas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Pagar, ct) is { } erro) return erro;

        var (conta, _, falha) = await contas.PagarAsync(new PedidoDeBaixa(
            Usuario.Tenant(ctx), id, req.Metodo, req.Valor, req.PagoEm, req.Juros, req.Desconto,
            req.Referencia, req.ComprovanteChave, req.Observacao, Usuario.UserId(ctx), req.RowVersion), ct);

        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        var hoje = await HojeAsync(db, ct);
        return Results.Ok((await EmDtoAsync(db, [conta!], hoje, ct))[0]);
    }

    private static async Task<IResult> Cancelar(Guid id, MotivoRequest req, HttpContext ctx, AppDbContext db,
        IPayableService contas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Pagar, ct) is { } erro) return erro;

        var (conta, falha) = await contas.CancelarAsync(
            Usuario.Tenant(ctx), id, req.Motivo, Usuario.UserId(ctx), req.RowVersion, ct);
        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        var hoje = await HojeAsync(db, ct);
        return Results.Ok((await EmDtoAsync(db, [conta!], hoje, ct))[0]);
    }

    private static async Task<IResult> Adiar(Guid id, AdiarContaRequest req, HttpContext ctx, AppDbContext db,
        IPayableService contas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Pagar, ct) is { } erro) return erro;

        var (conta, falha) = await contas.AdiarAsync(
            Usuario.Tenant(ctx), id, req.Vencimento, Usuario.UserId(ctx), req.RowVersion, ct);
        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        var hoje = await HojeAsync(db, ct);
        return Results.Ok((await EmDtoAsync(db, [conta!], hoje, ct))[0]);
    }

    private static async Task<IResult> Estornar(Guid id, MotivoRequest req, HttpContext ctx, AppDbContext db,
        IPayableService contas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Pagar, ct) is { } erro) return erro;

        var (conta, _, falha) = await contas.EstornarBaixaAsync(
            Usuario.Tenant(ctx), id, req.Motivo, Usuario.UserId(ctx), ct);
        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        var hoje = await HojeAsync(db, ct);
        return Results.Ok((await EmDtoAsync(db, [conta!], hoje, ct))[0]);
    }

    // ───────────────────────────── contas fixas ─────────────────────────────

    private static async Task<IResult> ListarFixas(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Ver, ct) is { } erro) return erro;

        var regras = await db.PayableSchedules.AsNoTracking()
            .OrderBy(r => r.Status)
            .ThenBy(r => r.NextDueDate)
            .ToListAsync(ct);

        return Results.Ok(await FixasEmDtoAsync(db, regras, ct));
    }

    private static async Task<IResult> CriarFixa(ContaFixaRequest req, HttpContext ctx, AppDbContext db,
        IPayableScheduleService fixas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Pagar, ct) is { } erro) return erro;

        var (regra, geradas, falha) = await fixas.CriarAsync(PedidoFixa(req, ctx), ct);
        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        var hoje = await HojeAsync(db, ct);
        return Results.Ok(new ContaFixaCriadaResposta(
            (await FixasEmDtoAsync(db, [regra!], ct))[0],
            await EmDtoAsync(db, geradas, hoje, ct)));
    }

    private static async Task<IResult> AtualizarFixa(Guid id, ContaFixaRequest req, HttpContext ctx,
        AppDbContext db, IPayableScheduleService fixas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Pagar, ct) is { } erro) return erro;

        var (regra, atualizadas, regeradas, falha) = await fixas.AtualizarAsync(
            PedidoFixa(req, ctx) with { Id = id }, ct);
        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        return Results.Ok(new ContaFixaEditadaResposta(
            (await FixasEmDtoAsync(db, [regra!], ct))[0], atualizadas, regeradas));
    }

    private static async Task<IResult> PausarFixa(Guid id, MotivoRequest? req, HttpContext ctx, AppDbContext db,
        IPayableScheduleService fixas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Pagar, ct) is { } erro) return erro;

        var (regra, falha) = await fixas.PausarAsync(
            Usuario.Tenant(ctx), id, req?.Motivo, Usuario.UserId(ctx), ct);
        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        return Results.Ok((await FixasEmDtoAsync(db, [regra!], ct))[0]);
    }

    private static async Task<IResult> RetomarFixa(Guid id, HttpContext ctx, AppDbContext db,
        IPayableScheduleService fixas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Pagar, ct) is { } erro) return erro;

        var (regra, falha) = await fixas.RetomarAsync(
            Usuario.Tenant(ctx), id, await HojeAsync(db, ct), Usuario.UserId(ctx), ct);
        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        return Results.Ok((await FixasEmDtoAsync(db, [regra!], ct))[0]);
    }

    private static async Task<IResult> EncerrarFixa(Guid id, HttpContext ctx, AppDbContext db,
        IPayableScheduleService fixas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Pagar, ct) is { } erro) return erro;

        var cancelar = ctx.Request.Query["cancelarFuturas"].ToString() is "true" or "1";
        var (regra, canceladas, falha) = await fixas.EncerrarAsync(
            Usuario.Tenant(ctx), id, cancelar, await HojeAsync(db, ct), Usuario.UserId(ctx), ct);
        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        return Results.Ok(new ContaFixaEditadaResposta(
            (await FixasEmDtoAsync(db, [regra!], ct))[0], 0, canceladas));
    }

    // ───────────────────────────── categorias ─────────────────────────────

    private static async Task<IResult> ListarCategorias(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Ver, ct) is { } erro) return erro;

        var categorias = await db.ExpenseCategories.AsNoTracking()
            .OrderBy(c => !c.IsActive).ThenBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync(ct);

        return Results.Ok(categorias.Select(EmDto).ToList());
    }

    private static async Task<IResult> CriarCategoria(CategoriaRequest req, HttpContext ctx, AppDbContext db,
        CancellationToken ct)
    {
        // Categoria é ajuste de sistema, como os tipos de manutenção: quem mexe é quem mexe em
        // Configurações, e não quem lança conta.
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Configuracoes.Editar, ct) is { } erro) return erro;

        if (string.IsNullOrWhiteSpace(req.Nome))
            return Erros.Validacao(new Dictionary<string, string> { ["nome"] = "Dê um nome à categoria." });

        var codigo = CodigoDe(req.Nome);
        if (await db.ExpenseCategories.AnyAsync(c => c.Code == codigo, ct))
            return Erros.Conflict("Já existe uma categoria com este nome.", Erros.Codigos.OperacaoInvalida);

        var categoria = new ExpenseCategory
        {
            TenantId = Usuario.Tenant(ctx),
            Code = codigo,
            Name = req.Nome.Trim(),
            Kind = req.Natureza,
            IsActive = req.Ativa,
            SortOrder = req.Ordem,
        };
        db.ExpenseCategories.Add(categoria);
        await db.SaveChangesAsync(ct);

        return Results.Ok(EmDto(categoria));
    }

    private static async Task<IResult> AtualizarCategoria(Guid id, CategoriaRequest req, HttpContext ctx,
        AppDbContext db, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Configuracoes.Editar, ct) is { } erro) return erro;

        var categoria = await db.ExpenseCategories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (categoria is null) return Erros.NotFound("Categoria não encontrada.");

        if (!string.IsNullOrWhiteSpace(req.Nome)) categoria.Name = req.Nome.Trim();
        categoria.Kind = req.Natureza;
        categoria.IsActive = req.Ativa;
        categoria.SortOrder = req.Ordem;

        // `Code` NÃO muda: é por ele que as contas automáticas acham a categoria certa, e trocá-lo
        // faria a conta do pedido de compra cair em "Outras" sem aviso.
        await db.SaveChangesAsync(ct);
        return Results.Ok(EmDto(categoria));
    }

    private static async Task<IResult> RestaurarCategorias(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Configuracoes.Editar, ct) is { } erro) return erro;

        // Mesma rotina do provisionamento: só RECRIA o que falta, nunca sobrescreve nome editado.
        await Infrastructure.Data.Seed.SeedData.SeedCategoriasDeDespesaAsync(db, Usuario.Tenant(ctx), ct);
        return await ListarCategorias(ctx, db, ct);
    }

    // ───────────────────────────── bastidores ─────────────────────────────

    /// <summary>
    /// "Hoje" no fuso da OFICINA, não do servidor: às 21h de Fortaleza o dia do servidor já virou,
    /// e uma conta apareceria vencida um dia antes.
    /// </summary>
    private static async Task<DateOnly> HojeAsync(AppDbContext db, CancellationToken ct)
    {
        var fuso = await db.Tenants.AsNoTracking().Select(t => t.Timezone).FirstOrDefaultAsync(ct);
        return DateOnly.FromDateTime(Infrastructure.Services.Common.FusoHorario.AgoraLocal(fuso));
    }

    private static IQueryable<Payable> Filtrar(IQueryable<Payable> query, HttpRequest req, DateOnly hoje)
    {
        var status = LerStatus(req.Query["status"].ToString());
        if (status.Count > 0) query = query.Where(c => status.Contains(c.Status));

        if (Guid.TryParse(req.Query["categoriaId"], out var categoria) && categoria != Guid.Empty)
            query = query.Where(c => c.ExpenseCategoryId == categoria);

        if (Guid.TryParse(req.Query["fornecedorId"], out var fornecedor) && fornecedor != Guid.Empty)
            query = query.Where(c => c.SupplierId == fornecedor);

        if (Guid.TryParse(req.Query["contaFixaId"], out var regra) && regra != Guid.Empty)
            query = query.Where(c => c.PayableScheduleId == regra);

        if (DateOnly.TryParse(req.Query["venceAte"], out var ate))
            query = query.Where(c => c.DueDate <= ate);

        if (DateOnly.TryParse(req.Query["venceDe"], out var de))
            query = query.Where(c => c.DueDate >= de);

        var q = req.Query["q"].ToString().Trim();
        if (q.Length >= 2)
            query = query.Where(c => EF.Functions.ILike(c.Description, $"%{q}%")
                || (c.PayeeName != null && EF.Functions.ILike(c.PayeeName, $"%{q}%")));

        return query;
    }

    /// <summary>CSV de situações, como <c>GET /receber</c>. Valor desconhecido é ignorado, não é erro.</summary>
    private static List<PayableStatus> LerStatus(string bruto)
    {
        var lista = new List<PayableStatus>();
        foreach (var parte in bruto.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (Enum.TryParse<PayableStatus>(parte, ignoreCase: true, out var s) && !lista.Contains(s))
                lista.Add(s);
        return lista;
    }

    /// <summary>
    /// Resolve categoria, fornecedor e conta fixa EM LOTE — uma consulta por coisa, nunca uma por
    /// linha. Numa página de 20 contas, o ingênuo daria 60 idas ao banco.
    /// </summary>
    private static async Task<IReadOnlyList<ContaDto>> EmDtoAsync(AppDbContext db, IReadOnlyList<Payable> contas,
        DateOnly hoje, CancellationToken ct)
    {
        if (contas.Count == 0) return [];

        var categorias = await db.ExpenseCategories.AsNoTracking()
            .Where(c => contas.Select(x => x.ExpenseCategoryId).Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var fornecedoresIds = contas.Where(c => c.SupplierId != null).Select(c => c.SupplierId!.Value).Distinct().ToList();
        var fornecedores = fornecedoresIds.Count == 0
            ? []
            : await db.Suppliers.AsNoTracking()
                .Where(f => fornecedoresIds.Contains(f.Id))
                .ToDictionaryAsync(f => f.Id, f => f.Name, ct);

        var regrasIds = contas.Where(c => c.PayableScheduleId != null).Select(c => c.PayableScheduleId!.Value).Distinct().ToList();
        var regras = regrasIds.Count == 0
            ? []
            : await db.PayableSchedules.AsNoTracking()
                .Where(r => regrasIds.Contains(r.Id))
                .ToDictionaryAsync(r => r.Id, r => new { r.Frequency, r.Interval }, ct);

        // Os pedidos de compra que originaram contas: é daqui que sai "Pedido #7" e o link.
        var pedidosIds = contas.Where(c => c.Origin == PayableOrigin.PurchaseOrder && c.SourceId != null)
            .Select(c => c.SourceId!.Value).Distinct().ToList();
        var pedidos = pedidosIds.Count == 0
            ? []
            : await db.PurchaseOrders.AsNoTracking()
                .Where(o => pedidosIds.Contains(o.Id))
                .ToDictionaryAsync(o => o.Id, o => o.Number, ct);

        return contas.Select(c =>
        {
            var atraso = c.DiasDeAtraso(hoje);
            var favorecido = c.SupplierId is { } f && fornecedores.TryGetValue(f, out var nome) ? nome : c.PayeeName;

            string? origemDescricao = null;
            string? origemLink = null;
            if (c.Origin == PayableOrigin.PurchaseOrder && c.SourceId is { } pid && pedidos.TryGetValue(pid, out var num))
            {
                origemDescricao = $"Pedido #{num}";
                origemLink = "/estoque/compras";
            }
            else if (c.Origin == PayableOrigin.Commission)
            {
                origemDescricao = c.Competence is { } comp ? $"Comissão de {Rotulos.PeriodoDeComissao(comp)}" : "Comissão";
                origemLink = "/financeiro/comissoes";
            }

            string? recorrencia = null;
            if (c.PayableScheduleId is { } rid && regras.TryGetValue(rid, out var r))
                recorrencia = Rotulos.Periodicidade(r.Frequency, r.Interval).ToLowerInvariant();

            return new ContaDto(
                c.Id, c.Number, c.Description, favorecido, c.SupplierId,
                c.ExpenseCategoryId,
                categorias.TryGetValue(c.ExpenseCategoryId, out var cat) ? cat : "Outras despesas",
                c.DueDate, Rotulos.VencimentoDaParcela(atraso), atraso,
                c.Amount, c.PaidAmount, c.Saldo,
                c.Status, Rotulos.SituacaoDaConta(c.Status),
                c.Origin, Rotulos.OrigemDaConta(c.Origin), origemDescricao, origemLink,
                c.PayableScheduleId, recorrencia, c.Rotulo,
                c.IssueDate, c.Competence, c.BarcodeLine,
                c.DocumentFileKey is null ? null : $"/api/arquivos/{c.DocumentFileKey}",
                c.Notes, c.PaidAt,
                PodeEditar: c.Status != PayableStatus.Cancelled,
                PodeCancelar: c.Status != PayableStatus.Cancelled && c.PaidAmount == 0m,
                RowVersion: RowVersionDe(db, c));
        }).ToList();
    }

    private static async Task<IReadOnlyList<ContaFixaDto>> FixasEmDtoAsync(AppDbContext db,
        IReadOnlyList<PayableSchedule> regras, CancellationToken ct)
    {
        if (regras.Count == 0) return [];

        var categorias = await db.ExpenseCategories.AsNoTracking()
            .Where(c => regras.Select(r => r.ExpenseCategoryId).Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var fornecedoresIds = regras.Where(r => r.SupplierId != null).Select(r => r.SupplierId!.Value).Distinct().ToList();
        var fornecedores = fornecedoresIds.Count == 0
            ? []
            : await db.Suppliers.AsNoTracking()
                .Where(f => fornecedoresIds.Contains(f.Id))
                .ToDictionaryAsync(f => f.Id, f => f.Name, ct);

        return regras.Select(r => new ContaFixaDto(
            r.Id, r.Description,
            r.SupplierId is { } f && fornecedores.TryGetValue(f, out var nome) ? nome : r.PayeeName,
            r.SupplierId,
            r.ExpenseCategoryId,
            categorias.TryGetValue(r.ExpenseCategoryId, out var cat) ? cat : "Outras despesas",
            r.Amount,
            r.Frequency, Rotulos.Periodicidade(r.Frequency, r.Interval), r.Interval,
            r.DayOfMonth, r.UseLastDayOfMonth,
            r.WeekendRule, Rotulos.RegraDeFimDeSemana(r.WeekendRule),
            r.StartDate, r.EndDate, r.MaxOccurrences, r.GeneratedCount, r.NextDueDate,
            r.Status, Rotulos.SituacaoDaContaFixa(r.Status),
            Rotulos.ResumoDaContaFixa(r.Frequency, r.Interval, r.DayOfMonth, r.UseLastDayOfMonth, r.WeekendRule),
            RowVersionDe(db, r))).ToList();
    }

    private static CategoriaDeDespesaDto EmDto(ExpenseCategory c) => new(
        c.Id, c.Code, c.Name, c.Kind, Rotulos.NaturezaDaDespesa(c.Kind), c.IsActive, c.IsSystemDefault, c.SortOrder);

    private static async Task<Dictionary<Guid, string>> NomesAsync(AppDbContext db, IEnumerable<Guid?> ids,
        CancellationToken ct)
    {
        var lista = ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        if (lista.Count == 0) return [];

        return await db.AppUsers.AsNoTracking()
            .Where(u => lista.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Name, ct);
    }

    /// <summary>
    /// <c>xmin</c> quando a entidade está RASTREADA; nulo em consulta <c>AsNoTracking</c> e no SQLite.
    ///
    /// <para>
    /// A guarda de <c>Detached</c> não é zelo: sem ela, <c>db.Entry()</c> numa entidade vinda de
    /// <c>AsNoTracking</c> devolve uma entrada nova com <c>xmin = 0</c>, o DTO publica esse zero, e
    /// a próxima edição compara 0 com o valor real — <b>todo</b> pagamento feito a partir da lista
    /// batia em "alguém mexeu nesta conta". Encontrado tentando pagar a primeira conta no
    /// navegador; os testes não pegam porque o SQLite não tem <c>xmin</c>.
    /// </para>
    /// </summary>
    private static uint? RowVersionDe<T>(AppDbContext db, T entidade) where T : class
    {
        var entry = db.Entry(entidade);
        if (entry.State == Microsoft.EntityFrameworkCore.EntityState.Detached) return null;
        return entry.Metadata.FindProperty("xmin") is null ? null : entry.Property<uint>("xmin").CurrentValue;
    }

    private static PedidoDeConta Pedido(ContaRequest req, HttpContext ctx) => new(
        Usuario.Tenant(ctx), req.CategoriaId, req.Descricao ?? string.Empty, req.Vencimento, req.Valor,
        FornecedorId: req.FornecedorId, Favorecido: req.Favorecido, Emissao: req.Emissao,
        Competencia: req.Competencia, LinhaDigitavel: req.LinhaDigitavel, DocumentoChave: req.DocumentoChave,
        Observacao: req.Observacao, AtorId: Usuario.UserId(ctx), RowVersion: req.RowVersion);

    private static PedidoDeContaFixa PedidoFixa(ContaFixaRequest req, HttpContext ctx) => new(
        Usuario.Tenant(ctx), req.CategoriaId, req.Descricao ?? string.Empty, req.Valor, req.Periodicidade,
        req.Inicio, Intervalo: req.Intervalo, DiaDoMes: req.DiaDoMes, UltimoDiaDoMes: req.UltimoDiaDoMes,
        AjusteDeVencimento: req.RegraFimDeSemana, Fim: req.Fim, Ocorrencias: req.Ocorrencias,
        FornecedorId: req.FornecedorId, Favorecido: req.Favorecido, Observacao: req.Observacao,
        AtorId: Usuario.UserId(ctx), RowVersion: req.RowVersion);

    /// <summary>Código estável a partir do nome, para categoria criada à mão não colidir com as do seed.</summary>
    private static string CodigoDe(string nome)
    {
        var limpo = new string(nome.Trim().Where(char.IsLetterOrDigit).ToArray());
        var prefixo = limpo.Length == 0 ? "Custom" : limpo[..Math.Min(20, limpo.Length)];
        return $"{prefixo}{Guid.CreateVersion7().ToString("N")[..6]}";
    }
}
