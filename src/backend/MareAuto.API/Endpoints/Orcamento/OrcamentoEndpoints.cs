using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Quotes;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Orcamento;

/// <summary>
/// <c>/api/os/{osId}/orcamento</c> (API §8). O orçamento vive DENTRO da OS: não há rota
/// <c>/api/orcamentos</c>, porque não existe orçamento sem ordem de serviço.
///
/// Regras que valem em todas as rotas:
/// <list type="number">
///   <item>permissão por chave de <see cref="Permissoes"/> (REQUISITOS §3) e, no modo
///   <c>Proprio</c> (mecânico), só na OS atribuída a ele — <see cref="PodeMexerNestaOs"/>;</item>
///   <item>o status da OS muda SÓ pela máquina de estados, dentro dos serviços
///   (T09/T11/T13/T15/T16);</item>
///   <item><c>rowVersion</c> opcional no corpo; divergência → 409 <c>conflito_edicao</c> (API §0).</item>
/// </list>
///
/// O custo da peça e do terceiro só sai para quem tem <c>catalogo.ver_custo_peca</c> (RN-10): o
/// mecânico vê preço, nunca margem.
/// </summary>
public sealed class OrcamentoEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/os/{osId:guid}/orcamento")
            .WithTags("Orçamento")
            .RequireAuthorization()
            .RequireRateLimiting(LimiteDeRequisicoes.Api);

        g.MapGet("", Obter);
        g.MapGet("/versoes/{versao:int}", ObterVersao);
        g.MapGet("/pdf", Pdf);
        g.MapPost("", Criar);

        g.MapPost("/itens", AdicionarItem);
        g.MapPut("/itens/{itemId:guid}", EditarItem);
        g.MapDelete("/itens/{itemId:guid}", RemoverItem);
        g.MapPost("/itens/{itemId:guid}/terceiro/retornou", TerceiroRetornou);

        g.MapPut("/desconto", AplicarDesconto);
        // NIVEIS §1.4 — aplica o desconto que o NÍVEL DO CLIENTE sugere, com o maior-vence: se o
        // desconto manual já é maior, a rota não reduz nada e devolve o aviso.
        g.MapPut("/desconto/do-nivel", AplicarDescontoDoNivel);

        g.MapPost("/enviar", Enviar);
        g.MapPost("/round/enviar", EnviarRound);
        g.MapPost("/nova-versao", NovaVersao);
        g.MapPost("/renovar-validade", RenovarValidade);

        g.MapPost("/aprovacao-manual", AprovacaoManual);
        g.MapPost("/aprovar-no-balcao", AprovarNoBalcao);
        g.MapPost("/estimativa/confirmar", ConfirmarEstimativa);
    }

    // ═════════════════════════════ leitura ═════════════════════════════

    private static async Task<IResult> Obter(Guid osId, AppDbContext db, QuoteService quotes,
        IServiceOrderService servico, OsLinks links, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();

        var quote = await quotes.VigenteAsync(tenantId, osId, ct, rastrear: false);
        var versoes = await quotes.VersoesAsync(tenantId, osId, ct);
        var itens = quote is null ? [] : await quotes.ItensAsync(tenantId, quote.Id, ct, rastrear: false);
        var settings = await quotes.SettingsAsync(tenantId, ct);
        var limite = await quotes.LimiteDeDescontoAsync(tenantId, Usuario.UserId(ctx), ct, settings);

        var totais = QuoteTotals.Somar(itens);
        var verCusto = Permissoes.Pode(ctx, Permissoes.Catalogo.VerCustoPeca);
        var fotos = await FotosPorItemAsync(db, tenantId, itens, ct);
        var fornecedores = await FornecedoresAsync(db, tenantId, itens, ct);
        // "Round pendente" é item esperando o cliente num round acima do original (RN-14).
        var roundPendente = itens.Any(i => i.Round > 1 && i.Type != QuoteItemType.Discount
                                           && i.ApprovalStatus == ApprovalStatus.Pending);

        var link = quote is not null && quote.Status is QuoteStatus.Sent or QuoteStatus.PartiallyApproved
                                                      or QuoteStatus.Approved or QuoteStatus.Expired
            ? links.AprovacaoDeOrcamento(os)
            : null;

        var resposta = new OrcamentoResposta(
            quote is null ? null : OrcamentoMapas.Quote(quote, link, roundPendente),
            versoes.Select(v => OrcamentoMapas.Quote(v, null, false)).ToList(),
            itens.Select(i => OrcamentoMapas.Item(i, verCusto,
                fotos.GetValueOrDefault(i.Id, 0),
                i.SupplierId is { } f ? fornecedores.GetValueOrDefault(f) : null)).ToList(),
            OrcamentoMapas.Totais(totais, quote?.ApprovedTotal ?? 0m, limite),
            os.Status,
            Rotulos.Status(os.Status),
            PodeEditar(quote, os, ctx),
            Permissoes.Pode(ctx, Permissoes.Orcamento.Enviar),
            os.HasPendingQuote,
            settings.QuoteValidityDays,
            QuoteService.ValidadesSugeridas,
            settings.DepositPercentForParts,
            (servico as ServiceOrderService)?.RowVersion(os),
            // NIVEIS §1.4 — SUGESTÃO. Vem no GET para o cartão de desconto poder dizer de onde sai o
            // percentual antes de alguém clicar; aplicar é ação separada (`PUT …/desconto/do-nivel`).
            OrcamentoMapas.DescontoDoNivel(
                await quotes.DescontoDoNivelAsync(tenantId, osId, ct, totais.PercentualDeDesconto)));

        return Results.Ok(resposta);
    }

    private static async Task<IResult> ObterVersao(Guid osId, int versao, AppDbContext db, QuoteService quotes,
        HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();

        var quote = await quotes.VersaoAsync(tenantId, osId, versao, ct);
        if (quote is null) return Erros.NotFound("Versão de orçamento não encontrada.");

        var itens = await quotes.ItensAsync(tenantId, quote.Id, ct, rastrear: false);
        var settings = await quotes.SettingsAsync(tenantId, ct);
        var limite = await quotes.LimiteDeDescontoAsync(tenantId, Usuario.UserId(ctx), ct, settings);
        var verCusto = Permissoes.Pode(ctx, Permissoes.Catalogo.VerCustoPeca);
        var fotos = await FotosPorItemAsync(db, tenantId, itens, ct);
        var fornecedores = await FornecedoresAsync(db, tenantId, itens, ct);

        return Results.Ok(new OrcamentoResposta(
            OrcamentoMapas.Quote(quote, null, false),
            [],
            itens.Select(i => OrcamentoMapas.Item(i, verCusto, fotos.GetValueOrDefault(i.Id, 0),
                i.SupplierId is { } f ? fornecedores.GetValueOrDefault(f) : null)).ToList(),
            OrcamentoMapas.Totais(QuoteTotals.Somar(itens), quote.ApprovedTotal, limite),
            os.Status, Rotulos.Status(os.Status),
            PodeEditar: false, PodeEnviar: false, TemRoundPendente: false,
            settings.QuoteValidityDays, QuoteService.ValidadesSugeridas, settings.DepositPercentForParts, null));
    }

    // ═════════════════════════════ criar e editar ═════════════════════════════

    private static async Task<IResult> Criar(Guid osId, CriarOrcamentoRequest? req, AppDbContext db,
        QuoteService quotes, OsLinks links, HttpContext ctx, CancellationToken ct)
    {
        if (await ExigirEdicaoAsync(db, osId, ctx, ct) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var (quote, criada, falha) = await quotes.CriarAsync(new QuoteService.CriarOrcamento(
            tenantId, osId, req?.Estimativa ?? false, Usuario.UserId(ctx), Usuario.Nome(ctx)), ct);
        if (falha is not null) return ErroHttp(falha);

        var dto = OrcamentoMapas.Quote(quote!, null, false, quotes.RowVersion(quote!));
        return criada ? Results.Created($"/api/os/{osId}/orcamento", dto) : Results.Ok(dto);
    }

    private static async Task<IResult> AdicionarItem(Guid osId, NovoItemRequest req, AppDbContext db,
        QuoteService quotes, HttpContext ctx, CancellationToken ct)
    {
        if (await ExigirEdicaoAsync(db, osId, ctx, ct) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var pedido = new QuoteService.NovoItem(
            Tipo: req.Tipo ?? (req.PecaId is not null ? QuoteItemType.Part : QuoteItemType.Labor),
            ServicoId: req.ServicoId,
            PecaId: req.PecaId,
            KitId: req.KitId,
            Descricao: req.Descricao,
            Quantidade: req.Quantidade ?? 1m,
            PrecoUnitario: req.PrecoUnitario,
            Minutos: req.Minutos,
            Urgencia: req.Urgencia ?? Urgency.Recommended,
            Explicacao: req.Explicacao,
            OrigemPeca: req.OrigemPeca,
            FornecedorId: req.FornecedorId,
            Custo: req.Custo,
            PrevisaoRetorno: req.PrevisaoRetorno,
            SalvarNoCatalogo: req.SalvarNoCatalogo ?? false,
            Origem: req.Origem ?? QuoteItemSource.Manual,
            CobertoPorGarantia: req.CobertoPorGarantia ?? false);

        var r = await quotes.AdicionarItensAsync(tenantId, osId, pedido, Usuario.UserId(ctx), Usuario.Nome(ctx),
            req.RowVersion, ct);
        if (!r.Ok) return ErroHttp(r.Erro!);

        var limite = await quotes.LimiteDeDescontoAsync(tenantId, Usuario.UserId(ctx), ct);
        var verCusto = Permissoes.Pode(ctx, Permissoes.Catalogo.VerCustoPeca);
        var fornecedores = await FornecedoresAsync(db, tenantId, r.Itens, ct);

        return Results.Created($"/api/os/{osId}/orcamento", new ItensCriadosResposta(
            r.Itens.Select(i => OrcamentoMapas.Item(i, verCusto, 0,
                i.SupplierId is { } f ? fornecedores.GetValueOrDefault(f) : null, quotes.RowVersion(i))).ToList(),
            OrcamentoMapas.Totais(r.Totais, r.Quote!.ApprovedTotal, limite),
            quotes.RowVersion(r.Quote!)));
    }

    private static async Task<IResult> EditarItem(Guid osId, Guid itemId, EditarItemRequest req, AppDbContext db,
        QuoteService quotes, HttpContext ctx, CancellationToken ct)
    {
        if (await ExigirEdicaoAsync(db, osId, ctx, ct) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var edicao = new QuoteService.EdicaoDeItem(
            req.Quantidade, req.PrecoUnitario, req.Desconto, req.Urgencia, req.Explicacao, req.Descricao,
            req.Minutos, req.OrigemPeca, req.FornecedorId, req.Custo, req.PrevisaoRetorno, req.ExecutorId,
            req.GarantiaDias, req.GarantiaKm);

        var (item, quote, totais, falha) = await quotes.AtualizarItemAsync(tenantId, osId, itemId, edicao,
            podeEditarAprovado: Permissoes.Pode(ctx, Permissoes.Orcamento.DescontoAcimaLimite),
            podeDescontoAcimaDoLimite: Permissoes.Pode(ctx, Permissoes.Orcamento.DescontoAcimaLimite),
            Usuario.UserId(ctx), Usuario.Nome(ctx), req.RowVersion, ct);
        if (falha is not null) return ErroHttp(falha);

        var limite = await quotes.LimiteDeDescontoAsync(tenantId, Usuario.UserId(ctx), ct);
        var verCusto = Permissoes.Pode(ctx, Permissoes.Catalogo.VerCustoPeca);
        var fornecedores = await FornecedoresAsync(db, tenantId, [item!], ct);

        return Results.Ok(new ItensCriadosResposta(
            [OrcamentoMapas.Item(item!, verCusto, 0,
                item!.SupplierId is { } f ? fornecedores.GetValueOrDefault(f) : null, quotes.RowVersion(item))],
            OrcamentoMapas.Totais(totais, quote!.ApprovedTotal, limite),
            quotes.RowVersion(quote)));
    }

    private static async Task<IResult> RemoverItem(Guid osId, Guid itemId, AppDbContext db, QuoteService quotes,
        HttpContext ctx, CancellationToken ct)
    {
        if (await ExigirEdicaoAsync(db, osId, ctx, ct) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var rowVersion = LerRowVersion(ctx);
        var (quote, totais, falha) = await quotes.RemoverItemAsync(tenantId, osId, itemId,
            Usuario.UserId(ctx), Usuario.Nome(ctx), rowVersion, ct);
        if (falha is not null) return ErroHttp(falha);

        var limite = await quotes.LimiteDeDescontoAsync(tenantId, Usuario.UserId(ctx), ct);
        return Results.Ok(new ItensCriadosResposta([],
            OrcamentoMapas.Totais(totais, quote!.ApprovedTotal, limite),
            quotes.RowVersion(quote)));
    }

    private static async Task<IResult> AplicarDesconto(Guid osId, DescontoRequest req, AppDbContext db,
        QuoteService quotes, HttpContext ctx, CancellationToken ct)
    {
        if (await ExigirEdicaoAsync(db, osId, ctx, ct) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var percentual = !string.Equals(req.Tipo, "valor", StringComparison.OrdinalIgnoreCase);
        var (quote, _, totais, falha) = await quotes.AplicarDescontoAsync(tenantId, osId, percentual, req.Valor,
            Permissoes.Pode(ctx, Permissoes.Orcamento.DescontoAcimaLimite),
            Usuario.UserId(ctx), Usuario.Nome(ctx), req.RowVersion, ct);
        if (falha is not null) return ErroHttp(falha);

        var limite = await quotes.LimiteDeDescontoAsync(tenantId, Usuario.UserId(ctx), ct);
        return Results.Ok(new ItensCriadosResposta([],
            OrcamentoMapas.Totais(totais, quote!.ApprovedTotal, limite),
            quotes.RowVersion(quote),
            OrcamentoMapas.DescontoDoNivel(
                await quotes.DescontoDoNivelAsync(tenantId, osId, ct, totais.PercentualDeDesconto))));
    }

    /// <summary>
    /// <c>PUT /api/os/{osId}/orcamento/desconto/do-nivel</c> — aplica o percentual que o nível do
    /// cliente sugere (NIVEIS §1.4). Regra que é contrato: <b>o maior vence</b> — com desconto manual
    /// maior, nada muda e a resposta volta com <c>aviso</c> em vez de erro, porque não foi erro de
    /// ninguém: foi a regra funcionando.
    /// </summary>
    private static async Task<IResult> AplicarDescontoDoNivel(Guid osId, DescontoDoNivelRequest? req, AppDbContext db,
        QuoteService quotes, HttpContext ctx, CancellationToken ct)
    {
        if (await ExigirEdicaoAsync(db, osId, ctx, ct) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var (quote, _, totais, nivel, falha) = await quotes.AplicarDescontoDoNivelAsync(tenantId, osId,
            Permissoes.Pode(ctx, Permissoes.Orcamento.DescontoAcimaLimite),
            Usuario.UserId(ctx), Usuario.Nome(ctx), req?.RowVersion, ct);
        if (falha is not null) return ErroHttp(falha);

        var limite = await quotes.LimiteDeDescontoAsync(tenantId, Usuario.UserId(ctx), ct);
        var atualizado = await quotes.DescontoDoNivelAsync(tenantId, osId, ct, totais.PercentualDeDesconto);

        return Results.Ok(new ItensCriadosResposta([],
            OrcamentoMapas.Totais(totais, quote?.ApprovedTotal ?? 0m, limite),
            quote is null ? null : quotes.RowVersion(quote),
            OrcamentoMapas.DescontoDoNivel(atualizado),
            nivel.JaAtendido
                ? $"O desconto já aplicado ({nivel.PercentualAtual:0.##} %) é maior que o do nível " +
                  $"({nivel.Percentual:0.##} %). O maior vence: nada foi alterado."
                : null));
    }

    private static async Task<IResult> TerceiroRetornou(Guid osId, Guid itemId, AppDbContext db, QuoteService quotes,
        HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Execucao.Apontar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();

        var (item, falha) = await quotes.TerceiroRetornouAsync(tenantId, osId, itemId,
            Usuario.UserId(ctx), Usuario.Nome(ctx), ct);
        if (falha is not null) return ErroHttp(falha);

        return Results.Ok(OrcamentoMapas.Item(item!, Permissoes.Pode(ctx, Permissoes.Catalogo.VerCustoPeca),
            rowVersion: quotes.RowVersion(item!)));
    }

    // ═════════════════════════════ envio ═════════════════════════════

    private static async Task<IResult> Enviar(Guid osId, EnviarRequest? req, AppDbContext db, QuoteService quotes,
        HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Orcamento.Enviar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();

        var telefone = await TelefoneDeDestinoAsync(db, tenantId, os, req?.Destinatario, ct);

        var r = await quotes.EnviarAsync(tenantId, osId, new QuoteService.PedidoDeEnvio(
            ValidadeDias: req?.ValidadeDias,
            Telefone: telefone,
            ContatoId: req?.Destinatario?.ContatoId,
            Mensagem: req?.Mensagem,
            Papel: Usuario.Papel(ctx),
            AtorId: Usuario.UserId(ctx),
            AtorNome: Usuario.Nome(ctx),
            RowVersion: req?.RowVersion,
            IdempotencyKey: ctx.Request.Headers["Idempotency-Key"].FirstOrDefault(),
            DocumentoDoCliente: req?.DocumentoDoCliente), ct);
        if (!r.Ok) return ErroHttp(r.Erro!);

        return Results.Ok(new EnvioResposta(
            OrcamentoMapas.Quote(r.Quote!, r.Link, r.Os!.HasPendingQuote, quotes.RowVersion(r.Quote!)),
            r.Link,
            new MensagemEnfileirada(r.OutboxId, r.OutboxId is null ? "NaoEnfileirada" : "Pending"),
            r.TransicaoAplicada, r.Os!.Status, Rotulos.Status(r.Os!.Status)));
    }

    private static async Task<IResult> EnviarRound(Guid osId, EnviarRequest? req, AppDbContext db,
        QuoteService quotes, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Orcamento.Enviar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();

        var telefone = await TelefoneDeDestinoAsync(db, tenantId, os, req?.Destinatario, ct);

        var r = await quotes.EnviarRoundAsync(tenantId, osId, new QuoteService.PedidoDeEnvio(
            Telefone: telefone,
            ContatoId: req?.Destinatario?.ContatoId,
            Mensagem: req?.Mensagem,
            Papel: Usuario.Papel(ctx),
            AtorId: Usuario.UserId(ctx),
            AtorNome: Usuario.Nome(ctx),
            RowVersion: req?.RowVersion,
            IdempotencyKey: ctx.Request.Headers["Idempotency-Key"].FirstOrDefault()), ct);
        if (!r.Ok) return ErroHttp(r.Erro!);

        return Results.Ok(new EnvioResposta(
            OrcamentoMapas.Quote(r.Quote!, r.Link, true, quotes.RowVersion(r.Quote!)),
            r.Link,
            new MensagemEnfileirada(r.OutboxId, r.OutboxId is null ? "NaoEnfileirada" : "Pending"),
            null, r.Os!.Status, Rotulos.Status(r.Os!.Status)));
    }

    private static async Task<IResult> NovaVersao(Guid osId, NovaVersaoRequest? req, AppDbContext db,
        QuoteService quotes, HttpContext ctx, CancellationToken ct)
    {
        if (await ExigirEdicaoAsync(db, osId, ctx, ct) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var (quote, falha) = await quotes.NovaVersaoAsync(tenantId, osId, Usuario.UserId(ctx), Usuario.Nome(ctx),
            req?.RowVersion, ct);
        if (falha is not null) return ErroHttp(falha);

        return Results.Created($"/api/os/{osId}/orcamento",
            OrcamentoMapas.Quote(quote!, null, false, quotes.RowVersion(quote!)));
    }

    private static async Task<IResult> RenovarValidade(Guid osId, RenovarValidadeRequest? req, AppDbContext db,
        QuoteService quotes, OsLinks links, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Orcamento.Enviar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();

        var (quote, falha) = await quotes.RenovarValidadeAsync(tenantId, osId, req?.Dias ?? 0,
            Usuario.UserId(ctx), Usuario.Nome(ctx), req?.RowVersion, ct);
        if (falha is not null) return ErroHttp(falha);

        return Results.Ok(OrcamentoMapas.Quote(quote!, links.AprovacaoDeOrcamento(os), os.HasPendingQuote,
            quotes.RowVersion(quote!)));
    }

    /// <summary>
    /// ORC-13 — <c>GET /api/os/{id}/orcamento/pdf</c>. O documento que o cliente arquiva e
    /// encaminha; a tela baixa e a recepção reenvia por onde quiser.
    ///
    /// Devolve o arquivo em linha (<c>inline</c>), e não como download forçado: no celular, abrir
    /// é o que a pessoa quer fazer primeiro.
    /// </summary>
    private static async Task<IResult> Pdf(Guid osId, HttpContext ctx, AppDbContext db,
        OrcamentoPdfService pdfs, OsLinks links, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();

        var link = links.AprovacaoDeOrcamento(os);
        var arquivo = await pdfs.GerarAsync(tenantId, osId,
            $"Para aprovar tudo, responda APROVO no WhatsApp. Para escolher item por item: {link}", ct);
        if (arquivo is null) return Erros.NotFound("Esta OS não tem orçamento.");

        var conteudo = await ctx.RequestServices.GetRequiredService<IFileStorage>().OpenAsync(arquivo.Chave, ct);
        if (conteudo is null) return Erros.NotFound("Arquivo não encontrado.");

        ctx.Response.Headers.ContentDisposition = $"inline; filename=\"{arquivo.Nome}\"";
        return Results.Stream(conteudo.Content, "application/pdf");
    }

    // ═════════════════════════════ decisões internas ═════════════════════════════

    private static async Task<IResult> AprovacaoManual(Guid osId, AprovacaoManualRequest req, AppDbContext db,
        QuoteService quotes, QuoteApprovalService aprovacao, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Orcamento.AprovarManual) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();

        if (string.IsNullOrWhiteSpace(req.NomeAprovador))
            return Erros.Validacao(new Dictionary<string, string> { ["nomeAprovador"] = "Informe quem autorizou." });

        var canal = req.Canal ?? DecisionChannel.WhatsApp;
        var pedido = new QuoteApprovalService.PedidoDeDecisao(
            TenantId: tenantId,
            OsId: osId,
            Decisoes: Decisoes(req.Decisoes, null),
            NomeAprovador: req.NomeAprovador!,
            Canal: canal,
            // Com print/áudio anexado a prova é ManualEvidence; sem anexo, a palavra de quem registrou.
            Metodo: req.EvidenciaAnexoId is null ? AcceptanceMethod.ScreenSignature : AcceptanceMethod.ManualEvidence,
            Ip: Usuario.Ip(ctx),
            UserAgent: ctx.Request.Headers.UserAgent.FirstOrDefault(),
            EvidenciaAnexoId: req.EvidenciaAnexoId,
            MotivoRecusa: req.MotivoRecusa,
            ObservacaoRecusa: req.ObservacaoRecusa,
            AceiteTermo: true,
            Papel: Usuario.Papel(ctx),
            AtorId: Usuario.UserId(ctx),
            AtorNome: Usuario.Nome(ctx),
            RowVersion: req.RowVersion);

        var r = await aprovacao.DecidirAsync(pedido, ct);
        return r.Ok ? Results.Ok(await DecisaoAsync(r, db, quotes, ctx, ct)) : ErroHttp(r.Erro!);
    }

    private static async Task<IResult> AprovarNoBalcao(Guid osId, AprovacaoNoBalcaoRequest req, AppDbContext db,
        QuoteService quotes, QuoteApprovalService aprovacao, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Orcamento.AprovarManual) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();

        if (string.IsNullOrWhiteSpace(req.Nome))
            return Erros.Validacao(new Dictionary<string, string> { ["nome"] = "Informe o nome de quem está assinando." });

        var pedido = new QuoteApprovalService.PedidoDeDecisao(
            TenantId: tenantId,
            OsId: osId,
            Decisoes: Decisoes(req.Decisoes, req.ConfirmacaoSegurancaItens),
            NomeAprovador: req.Nome!,
            Canal: DecisionChannel.Counter,
            Metodo: AcceptanceMethod.ScreenSignature,
            Ip: Usuario.Ip(ctx),
            UserAgent: ctx.Request.Headers.UserAgent.FirstOrDefault(),
            AssinaturaBase64: req.AssinaturaBase64,
            MotivoRecusa: req.MotivoRecusaTotal,
            ObservacaoRecusa: req.ObservacaoRecusa,
            AceiteTermo: req.AceiteTermo ?? true,
            Papel: Usuario.Papel(ctx),
            AtorId: Usuario.UserId(ctx),
            AtorNome: Usuario.Nome(ctx),
            RowVersion: req.RowVersion);

        var r = await aprovacao.DecidirAsync(pedido, ct);
        return r.Ok ? Results.Ok(await DecisaoAsync(r, db, quotes, ctx, ct)) : ErroHttp(r.Erro!);
    }

    private static async Task<IResult> ConfirmarEstimativa(Guid osId, ConfirmarEstimativaRequest? req, AppDbContext db,
        QuoteService quotes, EstimateService estimativas, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Orcamento.Enviar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();

        var r = await estimativas.ConfirmarAsync(tenantId, osId, Usuario.UserId(ctx), Usuario.Nome(ctx),
            req?.RowVersion, ct);
        if (!r.Ok) return ErroHttp(r.Erro!);

        var itens = await quotes.ItensAsync(tenantId, r.Quote!.Id, ct, rastrear: false);
        var limite = await quotes.LimiteDeDescontoAsync(tenantId, Usuario.UserId(ctx), ct);
        var verCusto = Permissoes.Pode(ctx, Permissoes.Catalogo.VerCustoPeca);

        return Results.Ok(new DecisaoResposta(
            r.Quote!.Status, OrcamentoMapas.ResultadoRotulo(r.Quote!.Status), r.TotalAprovado,
            OrcamentoMapas.Quote(r.Quote!, null, r.Os!.HasPendingQuote, quotes.RowVersion(r.Quote!)),
            itens.Select(i => OrcamentoMapas.Item(i, verCusto)).ToList(),
            OrcamentoMapas.Totais(QuoteTotals.Somar(itens), r.Quote!.ApprovedTotal, limite),
            r.Os!.Status, Rotulos.Status(r.Os!.Status), r.Transicao, r.Quote!.AcceptanceRecordId, null, r.Eventos));
    }

    // ═════════════════════════════ apoio ═════════════════════════════

    /// <summary>Converte o erro de negócio no código HTTP de API §0/§24.</summary>
    internal static IResult ErroHttp(OsErro erro) => erro.Code switch
    {
        CodigosDeOrcamento.NaoEncontrado => Erros.NotFound(erro.Mensagem),
        CodigosDeOrcamento.SemPermissao => Erros.Forbidden(erro.Mensagem),
        CodigosDeOrcamento.ConflitoEdicao => Erros.Conflict(erro.Mensagem, Erros.Codigos.ConflitoEdicao),
        CodigosDeOrcamento.OrcamentoJaRespondido => Erros.Conflict(erro.Mensagem, erro.Code),
        CodigosDeOrcamento.OrcamentoExpirado => Erros.Gone(erro.Mensagem, erro.Code),
        CodigosDeOrcamento.TransicaoInvalida => erro.Motivos is { Count: > 0 } motivos
            ? Results.Json(new { error = erro.Mensagem, code = erro.Code, motivos },
                statusCode: StatusCodes.Status409Conflict)
            : Erros.Conflict(erro.Mensagem, erro.Code),
        CodigosDeOrcamento.OperacaoInvalida => Erros.Conflict(erro.Mensagem, erro.Code),
        _ => Erros.BadRequest(erro.Mensagem, erro.Code),
    };

    /// <summary>
    /// Mecânico tem <c>os.ver</c> no modo "próprio" (REQUISITOS §3): só vê a OS atribuída a ele.
    /// Mesma regra do módulo <c>os</c> — o orçamento não pode ser uma porta lateral para o resto do pátio.
    /// </summary>
    private static bool PodeVerEstaOs(ServiceOrder os, HttpContext ctx)
    {
        var papel = Usuario.Papel(ctx);
        if (papel is null) return false;
        if (Permissoes.ModoDe(papel.Value, Permissoes.Os.Ver) != Permissoes.Modo.Proprio) return true;

        var usuarioId = Usuario.UserId(ctx);
        return usuarioId is not null && (os.LeadMechanicId == usuarioId || os.AssignedAgentId == usuarioId);
    }

    /// <summary>
    /// <c>orcamento.editar</c> no modo "próprio" (mecânico) vale só na OS dele. Devolve o 403/404
    /// pronto, ou <c>null</c> quando pode seguir.
    /// </summary>
    private static async Task<IResult?> ExigirEdicaoAsync(AppDbContext db, Guid osId, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Orcamento.Editar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        return PodeMexerNestaOs(os, ctx) ? null : Erros.Forbidden();
    }

    private static bool PodeMexerNestaOs(ServiceOrder os, HttpContext ctx)
    {
        var papel = Usuario.Papel(ctx);
        if (papel is null) return false;
        if (Permissoes.ModoDe(papel.Value, Permissoes.Orcamento.Editar) != Permissoes.Modo.Proprio) return true;

        var usuarioId = Usuario.UserId(ctx);
        return usuarioId is not null && (os.LeadMechanicId == usuarioId || os.AssignedAgentId == usuarioId);
    }

    /// <summary>
    /// O orçamento desta OS aceita edição — e <b>não ter orçamento ainda é um SIM</b>.
    ///
    /// <para>
    /// Isto esteve errado desde a fundação e só apareceu em 13/12/2026, quando alguém abriu
    /// "Orçar agora" numa OS recém-criada: a condição era <c>quote is not null &amp;&amp;
    /// quote.Editavel</c>, então numa OS SEM orçamento a resposta vinha <c>podeEditar: false</c>,
    /// o front escondia a busca do catálogo, "Item avulso", "Serviço de terceiro" e "Sugerir
    /// itens" — e a tela ficava zerada, sem nenhum caminho para começar. O recurso inteiro era
    /// inalcançável exatamente na hora em que se precisa dele: a primeira.
    /// </para>
    ///
    /// <para>
    /// O servidor nunca exigiu orçamento antes do primeiro item: <c>QuoteService.GarantirAsync</c>
    /// cria a versão 1 ao adicionar o item, e é por isso que o defeito era SÓ de resposta — a
    /// chamada que o front não oferecia teria funcionado.
    /// </para>
    ///
    /// <para>Público para ter teste: <c>MareAuto.Tests</c> não tem <c>InternalsVisibleTo</c>.</para>
    /// </summary>
    public static bool AceitaEdicao(Quote? quote) => quote is null || quote.Editavel;

    /// <remarks>
    /// Espelha <see cref="ExigirEdicaoAsync"/>: mesma permissão e mesma regra de "esta OS é minha".
    /// Faltava a segunda — um mecânico com alcance <c>Proprio</c> via o editor numa OS de outro e
    /// tomava 403 em cada clique, que é a pior forma de dizer não.
    /// </remarks>
    private static bool PodeEditar(Quote? quote, ServiceOrder os, HttpContext ctx) =>
        AceitaEdicao(quote) && Permissoes.Pode(ctx, Permissoes.Orcamento.Editar) && PodeMexerNestaOs(os, ctx);

    /// <summary>
    /// Decisões do corpo + a lista separada <c>confirmacaoSegurancaItens</c> (que é como o link
    /// público e o balcão mandam a confirmação de RN-17).
    /// </summary>
    private static List<QuoteApprovalService.Decisao> Decisoes(
        IReadOnlyList<DecisaoItemRequest>? decisoes, IReadOnlyList<Guid>? confirmados)
    {
        var confirmadosSet = confirmados is null ? [] : new HashSet<Guid>(confirmados);
        return (decisoes ?? [])
            .Select(d => new QuoteApprovalService.Decisao(d.ItemId, d.Status,
                (d.ConfirmacaoSeguranca ?? false) || confirmadosSet.Contains(d.ItemId)))
            .ToList();
    }

    /// <summary>Monta a resposta das decisões internas (manual e balcão).</summary>
    private static async Task<DecisaoResposta> DecisaoAsync(QuoteApprovalService.ResultadoDaDecisao r,
        AppDbContext db, QuoteService quotes, HttpContext ctx, CancellationToken ct)
    {
        var tenantId = Usuario.Tenant(ctx);
        var limite = await quotes.LimiteDeDescontoAsync(tenantId, Usuario.UserId(ctx), ct);
        var verCusto = Permissoes.Pode(ctx, Permissoes.Catalogo.VerCustoPeca);
        var fotos = await FotosPorItemAsync(db, tenantId, r.Itens, ct);
        var fornecedores = await FornecedoresAsync(db, tenantId, r.Itens, ct);

        return new DecisaoResposta(
            r.Resultado, OrcamentoMapas.ResultadoRotulo(r.Resultado), r.TotalAprovado,
            OrcamentoMapas.Quote(r.Quote!, null, r.Os!.HasPendingQuote, quotes.RowVersion(r.Quote!)),
            r.Itens.Select(i => OrcamentoMapas.Item(i, verCusto, fotos.GetValueOrDefault(i.Id, 0),
                i.SupplierId is { } f ? fornecedores.GetValueOrDefault(f) : null)).ToList(),
            OrcamentoMapas.Totais(QuoteTotals.Somar(r.Itens), r.Quote!.ApprovedTotal,
                limite),
            r.Os!.Status, Rotulos.Status(r.Os!.Status), r.Transicao, r.Aceite?.Id, r.Aceite?.DocumentHash, r.Eventos);
    }

    /// <summary>Quantas fotos cada item tem (o ícone com contador da QuoteTable).</summary>
    internal static async Task<Dictionary<Guid, int>> FotosPorItemAsync(AppDbContext db, Guid tenantId,
        IReadOnlyList<QuoteItem> itens, CancellationToken ct)
    {
        if (itens.Count == 0) return [];
        var ids = itens.Select(i => i.Id).ToList();
        return await db.Attachments.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.QuoteItemId != null && ids.Contains(a.QuoteItemId!.Value)
                        && a.DeletedAt == null)
            .GroupBy(a => a.QuoteItemId!.Value)
            .Select(g => new { g.Key, Qtd = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Qtd, ct);
    }

    /// <summary>Nome do fornecedor dos itens de terceiro/compra (CAT-06).</summary>
    internal static async Task<Dictionary<Guid, string>> FornecedoresAsync(AppDbContext db, Guid tenantId,
        IReadOnlyList<QuoteItem> itens, CancellationToken ct)
    {
        var ids = itens.Where(i => i.SupplierId is not null).Select(i => i.SupplierId!.Value).Distinct().ToList();
        if (ids.Count == 0) return [];
        return await db.Suppliers.AsNoTracking()
            .Where(f => f.TenantId == tenantId && ids.Contains(f.Id))
            .ToDictionaryAsync(f => f.Id, f => f.Name, ct);
    }

    /// <summary>
    /// Telefone de destino do orçamento: o informado na tela, ou o do contato de PJ escolhido, ou
    /// <c>null</c> para o despachante resolver pelo cadastro do cliente (NOTIFICACOES §7, passo 2).
    /// </summary>
    private static async Task<string?> TelefoneDeDestinoAsync(AppDbContext db, Guid tenantId, ServiceOrder os,
        DestinatarioRequest? destinatario, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(destinatario?.Telefone)) return destinatario!.Telefone;
        if (destinatario?.ContatoId is not { } contatoId) return null;

        return await db.CustomerContacts.AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.Id == contatoId && c.CustomerId == os.CustomerId)
            .Select(c => c.Phone)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// <c>rowVersion</c> do DELETE, que não tem corpo: vem na query (<c>?rowVersion=5</c>) ou no
    /// header <c>If-Match</c>.
    /// </summary>
    private static uint? LerRowVersion(HttpContext ctx)
    {
        if (uint.TryParse(ctx.Request.Query["rowVersion"].FirstOrDefault(), out var daQuery)) return daQuery;
        var ifMatch = ctx.Request.Headers.IfMatch.FirstOrDefault()?.Trim('"');
        return uint.TryParse(ifMatch, out var doHeader) ? doHeader : null;
    }
}
