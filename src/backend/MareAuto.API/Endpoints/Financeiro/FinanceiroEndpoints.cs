using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Finance;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Financeiro;

/// <summary>
/// <c>/api/financeiro</c> (API §18; TELAS §3.20 e o passo 2 de §3.9) — o dinheiro da oficina.
///
/// MÓDULO OPCIONAL: toda rota passa por <see cref="FinanceiroAcesso"/>, que checa
/// <c>TenantSettings.FinanceEnabled</c> antes da permissão e responde <c>403 modulo_desligado</c>
/// quando desligada. Com o módulo desligado o sistema inteiro continua funcionando: a entrega mostra
/// o toggle informativo e a OS fica em <c>PaymentStatus=NotApplicable</c> (RN-26).
///
/// Quatro perguntas são respondidas aqui, na ordem em que a oficina faz:
/// <list type="number">
///   <item>"quanto entrou hoje, e quanto está em aberto?" → <see cref="Resumo"/>;</item>
///   <item>"quanto falta nesta OS, e como o cliente paga agora?" → <see cref="DaOs"/>, com o QR do
///   PIX do SALDO — é esta rota que a Recepção abre no balcão, com <c>os.entregar</c> e sem
///   <c>integracoes.ver</c>;</item>
///   <item>"quem me deve?" → <see cref="Receber"/>, <see cref="Quitar"/>, <see cref="Cobrar"/>;</item>
///   <item>"quanto a equipe ganhou no mês?" → <see cref="Comissoes"/>, <see cref="FecharComissoes"/>.</item>
/// </list>
/// </summary>
public sealed class FinanceiroEndpoints : IEndpointModule
{
    /// <summary>Teto de parcelas lidas para os totais do painel (do recorte, não da página).</summary>
    private const int TetoDeTotais = 5000;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/financeiro")
            .WithTags("Financeiro")
            .RequireAuthorization();

        g.MapGet("/resumo", Resumo);
        g.MapGet("/os/{osId:guid}", DaOs);
        g.MapPost("/os/{osId:guid}/pagamentos", RegistrarPagamento);
        g.MapPost("/os/{osId:guid}/cobranca", CriarCobranca);
        g.MapGet("/cobrancas/{id:guid}", VerCobranca);
        g.MapPost("/cobrancas/{id:guid}/cancelar", CancelarCobranca);
        g.MapPost("/pagamentos/{id:guid}/estornar", Estornar);
        g.MapPost("/os/{osId:guid}/pagar-depois", PagarDepois);
        g.MapGet("/receber", Receber);
        g.MapPost("/receber/{id:guid}/quitar", Quitar);
        g.MapPost("/receber/{id:guid}/cobrar", Cobrar);
        g.MapPost("/receber/{id:guid}/cancelar", CancelarParcela);
        g.MapGet("/comissoes", Comissoes);
        g.MapPost("/comissoes/fechar", FecharComissoes);
        g.MapGet("/recibo/{pagamentoId:guid}", Recibo);
    }

    // ───────────────────────── resumo do dia ─────────────────────────

    /// <summary>
    /// <c>GET /api/financeiro/resumo?data=2026-12-06</c> — recebido no dia por forma, a receber,
    /// vencidos, OS prontas sem pagamento e comissões pendentes do mês. Sem <c>data</c> usa HOJE no
    /// fuso da oficina (e não UTC: às 21h de Fortaleza o "hoje" do servidor já virou).
    /// </summary>
    private static async Task<IResult> Resumo(HttpContext ctx, AppDbContext db, IPaymentService pagamentos,
        CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Ver, ct) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var dia = await DiaPedidoAsync(ctx, db, tenantId, ct);

        var resumo = await pagamentos.ResumoAsync(tenantId, dia, ct);
        return Results.Ok(FinanceiroMapas.Resumo(resumo));
    }

    // ───────────────────────── financeiro da OS ─────────────────────────

    /// <summary>
    /// <c>GET /api/financeiro/os/{osId}</c> — total, pago, saldo, pagamentos, parcelas e o PIX do
    /// SALDO (<c>pixCopiaECola</c> + <c>pixQrSvg</c>, gerados pelo <c>IPixPayloadBuilder</c> do módulo
    /// <c>integracoes</c>).
    ///
    /// Aceita <c>financeiro.ver</c> OU <c>os.entregar</c> (API §18): é a rota que a aba Financeiro e o
    /// passo Pagamento da entrega consomem, e a Recepção precisa mostrar o QR sem ter o painel.
    /// </summary>
    private static async Task<IResult> DaOs(Guid osId, HttpContext ctx, AppDbContext db,
        IPaymentService pagamentos, FinancePix pix, PaymentChargeService cobrancas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirVerOuEntregarAsync(ctx, db, ct) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var saldo = await pagamentos.SaldoAsync(tenantId, osId, ct);
        if (saldo is null) return Erros.NotFound("OS não encontrada.");

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        // O QR é do SALDO; quando não há saldo (OS quitada) não há QR — e é isso que faz a tela
        // esconder a seção em vez de mostrar um código de R$ 0,00.
        var payload = await pix.MontarAsync(tenantId, saldo.Saldo, saldo.Os.Number, ct);

        var nomes = await NomesDeUsuarioAsync(db, tenantId,
            saldo.Pagamentos.Select(p => p.ReceivedById)
                .Concat(saldo.Parcelas.Select(r => r.AuthorizedById))
                .Where(id => id is not null).Select(id => id!.Value).Distinct().ToList(), ct);

        var cliente = await db.Customers.AsNoTracking()
            .Where(c => c.Id == saldo.Os.CustomerId)
            .Select(c => new { c.Name, c.Phone })
            .FirstOrDefaultAsync(ct);

        var telefoneCompleto = Permissoes.Pode(ctx, Permissoes.Clientes.TelefoneCompleto);

        // Comissões só aparecem para quem pode vê-las; e só a SOMA, nunca o detalhe de outro mecânico.
        var comissoes = Permissoes.Pode(ctx, Permissoes.Financeiro.Comissoes)
            ? await db.Commissions.AsNoTracking()
                .Where(c => c.TenantId == tenantId && c.ServiceOrderId == osId)
                .SumAsync(c => (decimal?)c.Amount, ct) ?? 0m
            : 0m;

        return Results.Ok(new FinanceiroDaOsResposta(
            saldo.Os.Id,
            saldo.Os.Number,
            saldo.Os.Status,
            saldo.Os.Total,
            saldo.Pago,
            saldo.Saldo,
            saldo.Situacao,
            Rotulos.SituacaoDePagamento(saldo.Situacao),
            saldo.Pagamentos.Select(p => FinanceiroMapas.Pagamento(p, Nome(nomes, p.ReceivedById))).ToList(),
            saldo.Parcelas.Select(r => FinanceiroMapas.Parcela(r, hoje, cliente?.Name ?? "Cliente", cliente?.Phone,
                telefoneCompleto, saldo.Os.Number, Nome(nomes, r.AuthorizedById), rowVersion: null)).ToList(),
            saldo.SinalPercent,
            saldo.SinalValor,
            payload?.CopiaECola,
            payload?.QrSvg,
            PodePagarDepois: Permissoes.Pode(ctx, Permissoes.Financeiro.PagarDepois) && FinanceiroAcesso.PodeAutorizar(ctx),
            PodeReceber: Permissoes.Pode(ctx, Permissoes.Financeiro.Receber),
            FinanceiroMapas.MaxParcelasCartao,
            comissoes,
            await cobrancas.ProvedorAsync(tenantId, ct),
            await cobrancas.TemCobrancaAutomaticaAsync(tenantId, ct),
            FinanceiroMapas.Cobranca(await cobrancas.VivaDaOsAsync(tenantId, osId, ct)),
            await cobrancas.MeiosAsync(tenantId, ct),
            await cobrancas.MaxParcelasAsync(tenantId, ct),
            await cobrancas.PermiteClienteEscolherAsync(tenantId, ct)));
    }

    // ───────────────────────── cobrança (Asaas / Stripe) ─────────────────────────

    /// <summary>
    /// <c>POST /api/financeiro/os/{osId}/cobranca</c> — emite a cobrança no intermediário
    /// configurado: <b>PIX</b> (QR na tela), <b>cartão</b> (com parcelas), <b>boleto</b> (linha
    /// digitável) ou <b>link aberto</b> para o cliente escolher. Mesma permissão de receber: é o ato
    /// de cobrar no balcão.
    ///
    /// Reaproveita a cobrança aberta de mesmo valor, meio e parcelas em vez de emitir outra (FIN-09)
    /// — duas cobranças do mesmo saldo é um cliente pagando duas vezes.
    /// </summary>
    private static async Task<IResult> CriarCobranca(Guid osId, CobrancaRequest req, HttpContext ctx,
        AppDbContext db, PaymentChargeService cobrancas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Receber, ct) is { } erro) return erro;

        var (cobranca, falha) = await cobrancas.CriarAsync(
            Usuario.Tenant(ctx), osId, req.Valor, Usuario.UserId(ctx), ct, req.Metodo, req.Parcelas);

        if (falha is not null)
            return Erros.BadRequest(falha, Erros.Codigos.CobrancaNaoEmitida);

        return Results.Created($"/api/financeiro/cobrancas/{cobranca!.Id}", FinanceiroMapas.Cobranca(cobranca));
    }

    /// <summary>
    /// <c>GET /api/financeiro/cobrancas/{id}</c> — situação agora, consultando o provedor quando ainda
    /// está pendente. É o que a tela chama de poucos em poucos segundos com o cliente no balcão, para
    /// não depender de o webhook chegar primeiro.
    /// </summary>
    private static async Task<IResult> VerCobranca(Guid id, HttpContext ctx, AppDbContext db,
        PaymentChargeService cobrancas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirVerOuEntregarAsync(ctx, db, ct) is { } erro) return erro;

        var cobranca = await cobrancas.AtualizarAsync(Usuario.Tenant(ctx), id, ct);
        return cobranca is null
            ? Erros.NotFound("Cobrança não encontrada.")
            : Results.Ok(FinanceiroMapas.Cobranca(cobranca));
    }

    /// <summary>
    /// <c>POST /api/financeiro/cobrancas/{id}/cancelar</c> — o cliente pagou de outra forma. Fecha a
    /// cobrança aqui; se o PIX cair depois, o webhook ainda a encontra e o crédito não se perde.
    /// </summary>
    private static async Task<IResult> CancelarCobranca(Guid id, HttpContext ctx, AppDbContext db,
        PaymentChargeService cobrancas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Receber, ct) is { } erro) return erro;

        var ok = await cobrancas.CancelarAsync(Usuario.Tenant(ctx), id, ct);
        return ok
            ? Results.NoContent()
            : Erros.Conflict("Esta cobrança não está mais aberta.", Erros.Codigos.CobrancaNaoEmitida);
    }

    // ───────────────────────── pagamentos ─────────────────────────

    /// <summary>
    /// <c>POST /api/financeiro/os/{osId}/pagamentos</c> — registra o recebimento e publica
    /// <c>payment.received</c>. É a rota do balcão, do passo Pagamento e da baixa do sinal.
    /// </summary>
    private static async Task<IResult> RegistrarPagamento(Guid osId, PagamentoRequest req, HttpContext ctx,
        AppDbContext db, IPaymentService pagamentos, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Receber, ct) is { } erro) return erro;

        var (pagamento, falha) = await pagamentos.RegistrarAsync(new PedidoDePagamento(
            TenantId: Usuario.Tenant(ctx),
            OsId: osId,
            Kind: req.Tipo,
            Method: req.Metodo,
            Valor: req.Valor,
            Parcelas: req.Parcelas ?? 1,
            TaxaPercent: req.TaxaPercent,
            Referencia: req.Referencia,
            Troco: req.Troco,
            Observacao: req.Observacao,
            AtorId: Usuario.UserId(ctx),
            AtorNome: Usuario.Nome(ctx),
            ComprovanteChave: req.ComprovanteChave), ct);

        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        var nome = Usuario.Nome(ctx);
        return Results.Created($"/api/financeiro/os/{osId}", FinanceiroMapas.Pagamento(pagamento!, nome));
    }

    /// <summary>
    /// <c>POST /api/financeiro/pagamentos/{id}/estornar</c> — Gerente, Dono ou Financeiro (API §18).
    /// A Recepção tem <c>financeiro.receber</c> para receber na entrega, mas não para devolver
    /// dinheiro: a restrição de papel é explícita aqui.
    /// </summary>
    private static async Task<IResult> Estornar(Guid id, EstornoRequest req, HttpContext ctx, AppDbContext db,
        IPaymentService pagamentos, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Receber, ct) is { } erro) return erro;
        if (FinanceiroAcesso.ExigirAutorizador(ctx, "O estorno de pagamento") is { } semPapel) return semPapel;

        var (estorno, falha) = await pagamentos.EstornarAsync(Usuario.Tenant(ctx), id, req.Motivo,
            Usuario.UserId(ctx), Usuario.Nome(ctx), ct);

        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);
        return Results.Ok(FinanceiroMapas.Pagamento(estorno!, Usuario.Nome(ctx)));
    }

    // ───────────────────────── pagar depois ─────────────────────────

    /// <summary>
    /// <c>POST /api/financeiro/os/{osId}/pagar-depois</c> — cria as parcelas, deixa a OS em
    /// <c>PaymentStatus=Later</c> (o que libera T26 em RN-26) e publica <c>payment.pending</c>.
    ///
    /// CONTRATO: é esta rota que o passo Pagamento chama ANTES de concluir a entrega, e não o campo
    /// <c>pagarDepois</c> do corpo de <c>POST /api/os/{id}/entrega</c> — ver as notas do integrador.
    /// Idempotente: repetir devolve o acordo existente.
    /// </summary>
    private static async Task<IResult> PagarDepois(Guid osId, PagarDepoisRequest req, HttpContext ctx,
        AppDbContext db, IReceivableService parcelas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.PagarDepois, ct) is { } erro) return erro;
        if (FinanceiroAcesso.ExigirAutorizador(ctx, "O \"pagar depois\"") is { } semPapel) return semPapel;

        var tenantId = Usuario.Tenant(ctx);

        var (criadas, falha) = await parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            TenantId: tenantId,
            OsId: osId,
            Parcelas: req.Parcelas?.Select(p => new ParcelaPedida(p.Vencimento, p.Valor)).ToList(),
            Quantidade: req.Quantidade,
            PrimeiroVencimento: req.PrimeiroVencimento,
            Observacao: req.Observacao,
            AtorId: Usuario.UserId(ctx),
            AtorNome: Usuario.Nome(ctx)), ct);

        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        var dtos = await ParcelasEmDtoAsync(db, tenantId, criadas, ctx, ct);
        return Results.Created($"/api/financeiro/os/{osId}", dtos);
    }

    // ───────────────────────── a receber ─────────────────────────

    /// <summary>
    /// <c>GET /api/financeiro/receber?status=&amp;vencidasAte=</c> — paginado, com os totais do
    /// recorte inteiro (não da página): o painel de inadimplência precisa do total, senão o número
    /// muda ao virar a página.
    /// </summary>
    private static async Task<IResult> Receber(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Ver, ct) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var pagina = Paginacao.Ler(ctx.Request);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var consulta = db.Receivables.AsNoTracking().AsQueryable();

        var status = LerStatus(ctx.Request.Query["status"]);
        if (status.Count > 0) consulta = consulta.Where(r => status.Contains(r.Status));

        if (DateOnly.TryParse(ctx.Request.Query["vencidasAte"], out var ate))
            consulta = consulta.Where(r => r.DueDate <= ate);

        if (Guid.TryParse(ctx.Request.Query["clienteId"], out var clienteId))
            consulta = consulta.Where(r => r.CustomerId == clienteId);

        if (Guid.TryParse(ctx.Request.Query["osId"], out var osId))
            consulta = consulta.Where(r => r.ServiceOrderId == osId);

        // Busca livre pelo NOME do cliente: resolve os clientes primeiro e filtra por id. Uma consulta
        // a mais, mas evita um JOIN que este módulo não pode declarar (Customer é de outro dono).
        if (!string.IsNullOrWhiteSpace(pagina.Q))
        {
            var alvo = Customer.NormalizarBusca(pagina.Q);
            var clienteIds = await db.Customers.AsNoTracking()
                .Where(c => c.SearchText.Contains(alvo))
                .Take(200)
                .Select(c => c.Id)
                .ToListAsync(ct);
            consulta = consulta.Where(r => clienteIds.Contains(r.CustomerId));
        }

        var total = await consulta.CountAsync(ct);

        // Totais do recorte: lidos com teto, porque é soma e não página.
        var abertas = await consulta
            .Where(r => r.Status == ReceivableStatus.Pending || r.Status == ReceivableStatus.Overdue)
            .Take(TetoDeTotais)
            .Select(r => new { r.Amount, r.PaidAmount, r.DueDate })
            .ToListAsync(ct);

        var emAberto = Arredondar(abertas.Sum(r => Math.Max(0m, r.Amount - r.PaidAmount)));
        var vencidas = abertas.Where(r => r.DueDate < hoje).ToList();

        var itens = await consulta
            .OrderBy(r => r.Status == ReceivableStatus.Paid || r.Status == ReceivableStatus.Cancelled)
            .ThenBy(r => r.DueDate)
            .ThenBy(r => r.InstallmentNumber)
            .Aplicar(pagina)
            .ToListAsync(ct);

        var dtos = await ParcelasEmDtoAsync(db, tenantId, itens, ctx, ct);

        return Results.Ok(new ReceberResposta(dtos, total, pagina.Page, pagina.PageSize,
            emAberto, Arredondar(vencidas.Sum(r => Math.Max(0m, r.Amount - r.PaidAmount))), vencidas.Count));
    }

    /// <summary><c>POST /api/financeiro/receber/{id}/quitar</c> — baixa a parcela registrando o pagamento.</summary>
    private static async Task<IResult> Quitar(Guid id, QuitarRequest req, HttpContext ctx, AppDbContext db,
        IReceivableService parcelas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Receber, ct) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var (parcela, _, falha) = await parcelas.QuitarAsync(new PedidoDeQuitacao(
            TenantId: tenantId,
            ParcelaId: id,
            Metodo: req.Metodo,
            Valor: req.Valor,
            Referencia: req.Referencia,
            AtorId: Usuario.UserId(ctx),
            AtorNome: Usuario.Nome(ctx),
            RowVersion: req.RowVersion), ct);

        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        var dtos = await ParcelasEmDtoAsync(db, tenantId, [parcela!], ctx, ct);
        return Results.Ok(dtos[0]);
    }

    /// <summary>
    /// <c>POST /api/financeiro/receber/{id}/cobrar</c> — cobrança amigável no WhatsApp
    /// (<c>receivable.overdue</c>), ignorando o dedupe: alguém pediu de propósito.
    /// </summary>
    private static async Task<IResult> Cobrar(Guid id, HttpContext ctx, AppDbContext db,
        IReceivableService parcelas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Receber, ct) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var (parcela, falha) = await parcelas.CobrarAsync(tenantId, id, Usuario.UserId(ctx), Usuario.Nome(ctx), ct);
        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        var dtos = await ParcelasEmDtoAsync(db, tenantId, [parcela!], ctx, ct);
        return Results.Ok(dtos[0]);
    }

    /// <summary>
    /// <c>POST /api/financeiro/receber/{id}/cancelar</c> — ACRÉSCIMO a API §18 (anotado no relatório):
    /// sem ele um acordo errado fica para sempre no painel e a OS nunca sai de <c>Later</c>.
    /// Restrito a G/O/F, como o "pagar depois" que o criou.
    /// </summary>
    private static async Task<IResult> CancelarParcela(Guid id, CancelarParcelaRequest req, HttpContext ctx,
        AppDbContext db, IReceivableService parcelas, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.PagarDepois, ct) is { } erro) return erro;
        if (FinanceiroAcesso.ExigirAutorizador(ctx, "O cancelamento de parcela") is { } semPapel) return semPapel;

        var tenantId = Usuario.Tenant(ctx);
        var (parcela, falha) = await parcelas.CancelarAsync(tenantId, id, req.Motivo,
            Usuario.UserId(ctx), Usuario.Nome(ctx), ct);
        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        var dtos = await ParcelasEmDtoAsync(db, tenantId, [parcela!], ctx, ct);
        return Results.Ok(dtos[0]);
    }

    // ───────────────────────── comissões ─────────────────────────

    /// <summary>
    /// <c>GET /api/financeiro/comissoes?periodo=2026-12&amp;usuarioId=</c> — por mecânico, com os
    /// totais por situação. O MECÂNICO vê só as próprias (REQUISITOS §3, marcador <c>p</c>): o
    /// recorte é forçado no servidor, não escondido na tela.
    /// </summary>
    private static async Task<IResult> Comissoes(HttpContext ctx, AppDbContext db, ICommissionService comissoes,
        CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Comissoes, ct) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var periodo = ctx.Request.Query["periodo"].FirstOrDefault();
        Guid.TryParse(ctx.Request.Query["usuarioId"], out var pedido);

        var forcado = FinanceiroAcesso.RecorteDeComissoes(ctx);
        var usuarioId = forcado ?? (pedido == Guid.Empty ? null : pedido);

        var resultado = await comissoes.ConsultarAsync(tenantId, periodo ?? string.Empty, usuarioId, ct);

        return Results.Ok(new ComissoesResposta(
            resultado.Periodo,
            resultado.PeriodoRotulo,
            resultado.Linhas.Select(FinanceiroMapas.Comissao).ToList(),
            resultado.PorMecanico.Select(FinanceiroMapas.PorMecanico).ToList(),
            resultado.Total,
            resultado.Pendente,
            resultado.Aprovado,
            resultado.Pago,
            resultado.ComissaoLigada,
            SomenteProprias: forcado is not null,
            PodeFechar: FinanceiroAcesso.PodeAutorizar(ctx)));
    }

    /// <summary><c>POST /api/financeiro/comissoes/fechar</c> — Gerente, Dono ou Financeiro (API §18).</summary>
    private static async Task<IResult> FecharComissoes(FecharComissoesRequest req, HttpContext ctx, AppDbContext db,
        ICommissionService comissoes, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Comissoes, ct) is { } erro) return erro;
        if (FinanceiroAcesso.ExigirAutorizador(ctx, "O fechamento de comissões") is { } semPapel) return semPapel;

        var (afetadas, falha) = await comissoes.FecharAsync(Usuario.Tenant(ctx), req.Periodo, req.UsuarioId,
            req.Status, Usuario.UserId(ctx), Usuario.Nome(ctx), ct);

        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);
        return Results.Ok(new FechamentoResposta(req.Periodo, req.Status, Rotulos.SituacaoDaComissao(req.Status), afetadas));
    }

    // ───────────────────────── recibo ─────────────────────────

    /// <summary>
    /// <c>GET /api/financeiro/recibo/{pagamentoId}</c> — HTML de impressão (API §18). HTML e não PDF,
    /// igual à impressão da OS: o navegador imprime e salva em PDF sem dependência nova.
    /// </summary>
    private static async Task<IResult> Recibo(Guid pagamentoId, HttpContext ctx, AppDbContext db,
        CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Ver, ct) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var pagamento = await db.Payments.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == pagamentoId && p.TenantId == tenantId, ct);
        if (pagamento is null) return Erros.NotFound("Pagamento não encontrado.");

        var html = await ReciboHtml.MontarAsync(db, pagamento, ct);
        return Results.Content(html, "text/html; charset=utf-8");
    }

    // ───────────────────────── apoio ─────────────────────────

    /// <summary>Dia pedido em <c>?data=</c>; sem ele, hoje no FUSO DA OFICINA (FUN-07).</summary>
    private static async Task<DateOnly> DiaPedidoAsync(HttpContext ctx, AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        if (DateOnly.TryParse(ctx.Request.Query["data"], out var pedido)) return pedido;

        var fuso = await db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.Id == tenantId).Select(t => t.Timezone).FirstOrDefaultAsync(ct);

        return DateOnly.FromDateTime(Infrastructure.Services.Common.FusoHorario.AgoraLocal(fuso));
    }

    /// <summary><c>?status=Pending,Overdue</c> → lista; vazio = todas.</summary>
    private static List<ReceivableStatus> LerStatus(Microsoft.Extensions.Primitives.StringValues valores)
    {
        var lista = new List<ReceivableStatus>();
        foreach (var bruto in valores.SelectMany(v => (v ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries)))
            if (Enum.TryParse<ReceivableStatus>(bruto.Trim(), ignoreCase: true, out var s) && !lista.Contains(s))
                lista.Add(s);
        return lista;
    }

    /// <summary>
    /// Parcelas → DTO resolvendo cliente, número da OS e autorizador EM LOTE (uma consulta por
    /// coisa), nunca uma por linha: o painel abre com 20 parcelas de 20 clientes diferentes.
    /// </summary>
    private static async Task<List<ParcelaDto>> ParcelasEmDtoAsync(AppDbContext db, Guid tenantId,
        IReadOnlyList<Receivable> parcelas, HttpContext ctx, CancellationToken ct)
    {
        if (parcelas.Count == 0) return [];

        var clienteIds = parcelas.Select(r => r.CustomerId).Distinct().ToList();
        var clientes = await db.Customers.AsNoTracking()
            .Where(c => clienteIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name, c.Phone })
            .ToDictionaryAsync(c => c.Id, c => (c.Name, c.Phone), ct);

        var osIds = parcelas.Select(r => r.ServiceOrderId).Distinct().ToList();
        var numeros = await db.ServiceOrders.AsNoTracking()
            .Where(o => osIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Number })
            .ToDictionaryAsync(o => o.Id, o => o.Number, ct);

        var nomes = await NomesDeUsuarioAsync(db, tenantId,
            parcelas.Select(r => r.AuthorizedById).Where(id => id is not null).Select(id => id!.Value).Distinct().ToList(), ct);

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var telefoneCompleto = Permissoes.Pode(ctx, Permissoes.Clientes.TelefoneCompleto);

        return parcelas.Select(r =>
        {
            var cliente = clientes.TryGetValue(r.CustomerId, out var c) ? c : ("Cliente", (string?)null);
            return FinanceiroMapas.Parcela(r, hoje, cliente.Item1, cliente.Item2, telefoneCompleto,
                numeros.TryGetValue(r.ServiceOrderId, out var numero) ? numero : 0,
                Nome(nomes, r.AuthorizedById),
                RowVersionDe(db, r));
        }).ToList();
    }

    private static async Task<Dictionary<Guid, string>> NomesDeUsuarioAsync(AppDbContext db, Guid tenantId,
        List<Guid> ids, CancellationToken ct) =>
        ids.Count == 0
            ? []
            : await db.AppUsers.AsNoTracking()
                .Where(u => u.TenantId == tenantId && ids.Contains(u.Id))
                .Select(u => new { u.Id, u.Name })
                .ToDictionaryAsync(u => u.Id, u => u.Name, ct);

    private static string? Nome(Dictionary<Guid, string> nomes, Guid? id) =>
        id is { } valor && nomes.TryGetValue(valor, out var nome) ? nome : null;

    /// <summary><c>xmin</c> da parcela quando ela está rastreada; nulo em consulta <c>AsNoTracking</c> e no SQLite.</summary>
    private static uint? RowVersionDe(AppDbContext db, Receivable parcela)
    {
        var entry = db.Entry(parcela);
        if (entry.State == EntityState.Detached) return null;
        return entry.Metadata.FindProperty("xmin") is null ? null : entry.Property<uint>("xmin").CurrentValue;
    }

    private static decimal Arredondar(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);
}
