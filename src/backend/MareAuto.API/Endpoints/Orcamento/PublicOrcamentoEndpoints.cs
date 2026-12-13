using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Vehicles;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Payments;
using MareAuto.Infrastructure.Services.Quotes;
using MareAuto.Infrastructure.Services.ServiceOrders;
using MareAuto.Infrastructure.Services.Storage;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Orcamento;

/// <summary>
/// <c>/api/public/os/{token}/orcamento</c> (API §8.1) — a página em que o CLIENTE aprova item por
/// item, sem login, no celular, muitas vezes dentro do WebView do WhatsApp.
///
/// Três cuidados que definem estas rotas:
/// <list type="bullet">
///   <item><b>o token é a autorização</b>: opaco, assinado sobre <c>ServiceOrder.PublicTokenVersion</c>
///   (FUN-11) e resolvido SEMPRE pelo <c>OsLinks</c>. Token inválido, de outro escopo ou de versão
///   antiga responde o MESMO <c>404 link_invalido</c> — não se confirma a existência de OS para quem
///   tem um link qualquer;</item>
///   <item><b>nada sensível sai</b>: sem custo, sem fornecedor, sem executor, sem nota interna, sem
///   telefone de outro cliente. As fotos vêm pela rota pública da OS, não por chave de storage;</item>
///   <item><b>a prova é guardada</b>: nome digitado, IP, user-agent e hash dos itens decididos vão
///   para o <c>AcceptanceRecord</c> (ORC-03) — inclusive a confirmação de recusa de item de
///   segurança (RN-17).</item>
/// </list>
/// </summary>
public sealed class PublicOrcamentoEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/public/os/{token}/orcamento")
            .WithTags("Público")
            .AllowAnonymous()
            .RequireRateLimiting(LimiteDeRequisicoes.Public);

        g.MapGet("", Obter);
        g.MapPost("/decidir", Decidir);
        g.MapPost("/pedir-atualizacao", PedirAtualizacao);
    }

    // ═════════════════════════════ ver ═════════════════════════════

    private static async Task<IResult> Obter(string token, AppDbContext db, QuoteService quotes,
        QuoteApprovalService aprovacao, IIntegrationSettingsReader? integracoes, IPixPayloadBuilder? pix,
        CancellationToken ct)
    {
        var os = await aprovacao.PorTokenAsync(token, ct);
        if (os is null) return LinkInvalido();

        var tenant = await aprovacao.TenantAsync(os.TenantId, ct);
        if (tenant is null || !tenant.IsActive) return LinkInvalido();

        var veiculo = await db.Vehicles.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);
        var cliente = await db.Customers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == os.CustomerId, ct);

        var quote = await quotes.VigenteAsync(os.TenantId, os.Id, ct, rastrear: false);
        var itens = quote is null ? [] : await quotes.ItensAsync(os.TenantId, quote.Id, ct, rastrear: false);
        var settings = await quotes.SettingsAsync(os.TenantId, ct);

        var estado = OrcamentoMapas.EstadoPublico(os, quote);
        var fotosPorItem = await FotosPorItemAsync(db, os.TenantId, token, itens, ct);

        QuotePublica? publica = null;
        if (quote is not null)
        {
            var visiveis = itens
                .Where(i => i.Type != QuoteItemType.Discount)
                // Round ainda não enviado ao cliente não aparece: ele veria preço que ninguém combinou.
                .Where(i => i.Round <= quote.CurrentRound)
                .Select(i => OrcamentoMapas.Publico(i, quote.CurrentRound,
                    fotosPorItem.GetValueOrDefault(i.Id, [])))
                .ToList();

            var selecionavel = itens
                .Where(i => i.Type != QuoteItemType.Discount && i.AbertoParaDecisao(quote.CurrentRound))
                .Sum(i => i.Total);

            publica = new QuotePublica(
                quote.Version, quote.Status, Rotulos.StatusDoOrcamento(quote.Status), quote.ValidUntil,
                quote.IsEstimate, quote.CurrentRound, OrcamentoMapas.Grupos(visiveis),
                new TotaisPublicos(quote.Total, quote.ApprovedTotal, QuoteTotals.Centavos(selecionavel),
                    quote.DiscountTotal));
        }

        var sinal = await SinalAsync(os, quote, settings, integracoes, pix, ct);

        var anexosPublicos = await db.Attachments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.ServiceOrderId == os.Id && a.DeletedAt == null && a.VisibleToCustomer
                        && a.UploadStatus == UploadStatus.Uploaded
                        && (a.Kind == AttachmentKind.Photo || a.Kind == AttachmentKind.Video)
                        && (a.Stage == AttachmentStage.Diagnosis || a.Stage == AttachmentStage.CheckIn))
            .OrderBy(a => a.CreatedAt)
            .Select(a => new { a.Id, a.Caption, a.Kind, a.Stage, a.Slot })
            .ToListAsync(ct);

        var fotosDaOs = anexosPublicos
            .Select(a => new FotoPublicaOrcamento($"/api/public/os/{token}/anexos/{a.Id}", a.Caption))
            .ToList();

        // O retrato do carro NESTA OS (VEI-09): o melhor ângulo entre as fotos de entrada desta
        // ordem. Antes aqui vinha a foto do modelo — um exemplar genérico, outra cor, às vezes outra
        // geração — enquanto as fotos do carro do próprio cliente estavam logo abaixo, na mesma
        // página. Sai pela rota pública por token, que é a que já serve as outras fotos: foto de
        // carro é dado de cliente e não vira URL aberta.
        var retratoDoCarro = anexosPublicos
            .Where(a => a.Kind == AttachmentKind.Photo && a.Stage == AttachmentStage.CheckIn
                        && FotoDoVeiculo.Elegivel(a.Slot))
            .OrderBy(a => FotoDoVeiculo.Posto(a.Slot))
            .Select(a => $"/api/public/os/{token}/anexos/{a.Id}")
            .FirstOrDefault();

        return Results.Ok(new OrcamentoPublicoResposta(
            estado,
            new OficinaPublicaOrcamento(tenant.NomeExibicao, tenant.Phone, EnderecoDeArquivo.Estavel(tenant.LogoUrl), Endereco(tenant)),
            veiculo is null
                ? null
                : new VeiculoPublicoOrcamento(veiculo.Brand, veiculo.ModelFamily, veiculo.Model, veiculo.ModelYear,
                    veiculo.PlacaFormatada, retratoDoCarro ?? ImagemDoModelo(veiculo), LogoDaMarca(veiculo.Brand)),
            os.Number,
            publica,
            fotosDaOs,
            sinal,
            PrimeiroNome(cliente?.NomeExibicao),
            QuoteApprovalService.TextoDeConsentimento,
            QuoteApprovalService.TextoDeConfirmacaoDeSeguranca,
            OrcamentoMapas.MotivosDeRecusa(),
            PodePedirAtualizacao: estado == "expirado",
            tenant.Phone,
            quote?.DecidedAt));
    }

    // ═════════════════════════════ decidir ═════════════════════════════

    private static async Task<IResult> Decidir(string token, DecidirPublicoRequest req, AppDbContext db,
        QuoteService quotes, QuoteApprovalService aprovacao, HttpContext ctx, CancellationToken ct)
    {
        var os = await aprovacao.PorTokenAsync(token, ct);
        if (os is null) return LinkInvalido();

        var tenant = await aprovacao.TenantAsync(os.TenantId, ct);
        if (tenant is null || !tenant.IsActive) return LinkInvalido();

        if (os.Status == ServiceOrderStatus.Cancelled)
            return Erros.Conflict("Este serviço foi cancelado. Fale com a oficina.", CodigosDeOrcamento.OperacaoInvalida);

        if (string.IsNullOrWhiteSpace(req.Nome))
            return Erros.BadRequest("Escreva seu nome para confirmar a autorização.");

        var confirmados = req.ConfirmacaoSegurancaItens is null ? [] : new HashSet<Guid>(req.ConfirmacaoSegurancaItens);
        var decisoes = (req.Decisoes ?? [])
            .Select(d => new QuoteApprovalService.Decisao(d.ItemId, d.Status,
                (d.ConfirmacaoSeguranca ?? false) || confirmados.Contains(d.ItemId)))
            .ToList();

        var r = await aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            TenantId: os.TenantId,
            OsId: os.Id,
            Decisoes: decisoes,
            NomeAprovador: req.Nome!,
            Canal: DecisionChannel.PublicLink,
            Metodo: AcceptanceMethod.PublicLink,
            Ip: Usuario.Ip(ctx),
            UserAgent: ctx.Request.Headers.UserAgent.FirstOrDefault(),
            MotivoRecusa: req.MotivoRecusaTotal,
            ObservacaoRecusa: req.ObservacaoRecusa,
            AceiteTermo: req.AceiteTermo ?? false,
            // Ator SISTEMA/cliente: sem papel, a máquina de estados usa a coluna "Pub" de T15.
            Papel: null,
            AtorId: null,
            AtorNome: null), ct);

        if (!r.Ok) return ErroPublico(r.Erro!, tenant);

        var previsao = r.Os?.PromisedAt?.ToLocalTime().ToString("dd/MM 'às' HH'h'mm",
            System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

        return Results.Ok(new DecidirPublicoResposta(
            r.Resultado.ToString(),
            OrcamentoMapas.ResultadoRotulo(r.Resultado),
            r.TotalAprovado,
            previsao,
            $"/p/os/{token}"));
    }

    private static async Task<IResult> PedirAtualizacao(string token, QuoteApprovalService aprovacao,
        HttpContext ctx, CancellationToken ct)
    {
        var os = await aprovacao.PorTokenAsync(token, ct);
        if (os is null) return LinkInvalido();

        var (ok, erro) = await aprovacao.PedirAtualizacaoAsync(os.TenantId, os.Id, Usuario.Ip(ctx), ct);
        if (!ok) return OrcamentoEndpoints.ErroHttp(erro!);

        return Results.Ok(new PedirAtualizacaoResposta(true,
            "Pedido enviado! A oficina vai preparar um orçamento atualizado e falar com você."));
    }

    // ═════════════════════════════ apoio ═════════════════════════════

    /// <summary>
    /// Mesma resposta para token inválido, de outro escopo, de versão antiga ou de OS inexistente
    /// (FUN-11): quem tem um link qualquer não descobre se a OS existe.
    /// </summary>
    private static IResult LinkInvalido() =>
        Erros.NotFound("Não encontramos este orçamento. Confira o link que você recebeu ou fale com a oficina.",
            Erros.Codigos.LinkInvalido);

    /// <summary>
    /// Erro de negócio na rota pública: o 410 do orçamento vencido leva <c>podePedirAtualizacao</c> e
    /// o telefone da oficina, para a página oferecer a saída em vez de só dizer "não deu" (API §8.1).
    /// </summary>
    private static IResult ErroPublico(OsErro erro, Tenant tenant) => erro.Code switch
    {
        CodigosDeOrcamento.OrcamentoExpirado => Results.Json(
            new { error = erro.Mensagem, code = erro.Code, podePedirAtualizacao = true, oficina = tenant.NomeExibicao, telefone = tenant.Phone },
            statusCode: StatusCodes.Status410Gone),
        CodigosDeOrcamento.OrcamentoJaRespondido => Results.Json(
            new { error = erro.Mensagem, code = erro.Code, oficina = tenant.NomeExibicao, telefone = tenant.Phone },
            statusCode: StatusCodes.Status409Conflict),
        CodigosDeOrcamento.NaoEncontrado => LinkInvalido(),
        _ => OrcamentoEndpoints.ErroHttp(erro),
    };

    /// <summary>
    /// ORC-07 — sinal exigido no link: percentual de <c>DepositPercentForParts</c> sobre o total, com
    /// PIX copia-e-cola e QR em SVG do <see cref="IPixPayloadBuilder"/>. Sem Financeiro ligado, sem
    /// percentual configurado ou sem PIX na oficina, devolve <c>null</c> e a seção não aparece.
    /// </summary>
    private static async Task<SinalPublico?> SinalAsync(ServiceOrder os, Quote? quote, TenantSettings settings,
        IIntegrationSettingsReader? integracoes, IPixPayloadBuilder? pix, CancellationToken ct)
    {
        if (quote is null || !settings.FinanceEnabled || settings.DepositPercentForParts <= 0m) return null;

        var valor = QuoteTotals.Sinal(quote.ApprovedTotal, quote.Total, settings.DepositPercentForParts);
        if (valor <= 0m) return null;

        if (integracoes is null || pix is null)
            return new SinalPublico(settings.DepositPercentForParts, valor, null, null);

        var snap = await integracoes.GetAsync<PixConfig, SegredosVazios>(os.TenantId, IntegrationProviders.Pix, ct);
        if (snap is null || !snap.Enabled) return new SinalPublico(settings.DepositPercentForParts, valor, null, null);

        var payload = pix.Montar(
            new PixDados(snap.Config.Chave, snap.Config.NomeRecebedor, snap.Config.Cidade, snap.Config.GerarComValor),
            valor, $"OS{os.Number}");

        return new SinalPublico(settings.DepositPercentForParts, valor, payload?.CopiaECola, payload?.QrSvg);
    }

    /// <summary>
    /// Fotos de cada item, servidas pela rota pública da OS (o cliente nunca recebe chave de storage).
    /// </summary>
    private static async Task<Dictionary<Guid, IReadOnlyList<string>>> FotosPorItemAsync(AppDbContext db,
        Guid tenantId, string token, IReadOnlyList<QuoteItem> itens, CancellationToken ct)
    {
        if (itens.Count == 0) return [];
        var ids = itens.Select(i => i.Id).ToList();

        var anexos = await db.Attachments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.QuoteItemId != null && ids.Contains(a.QuoteItemId!.Value)
                        && a.DeletedAt == null && a.VisibleToCustomer && a.UploadStatus == UploadStatus.Uploaded)
            .OrderBy(a => a.CreatedAt)
            .Select(a => new { ItemId = a.QuoteItemId!.Value, a.Id })
            .ToListAsync(ct);

        return anexos
            .GroupBy(a => a.ItemId)
            .ToDictionary(g => g.Key,
                g => (IReadOnlyList<string>)g.Select(a => $"/api/public/os/{token}/anexos/{a.Id}").ToList());
    }

    private static string? Endereco(Tenant tenant)
    {
        var partes = new[] { tenant.Street, tenant.Number, tenant.District, tenant.City, tenant.State }
            .Where(p => !string.IsNullOrWhiteSpace(p));
        var texto = string.Join(", ", partes);
        return string.IsNullOrWhiteSpace(texto) ? null : texto;
    }

    private static string? PrimeiroNome(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome)) return null;
        return nome.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
    }

    /// <summary>Prévia do modelo servida pelo próprio backend (CONTEXTO §4.6: nunca CDN de terceiro).</summary>
    private static string? ImagemDoModelo(Vehicle v) =>
        string.IsNullOrWhiteSpace(v.Brand) || string.IsNullOrWhiteSpace(v.ModelFamily)
            ? null
            : $"/api/vehicles/preview/imagem?brand={Uri.EscapeDataString(v.Brand)}" +
              $"&model={Uri.EscapeDataString(v.ModelFamily)}" +
              (v.ModelYear is null ? string.Empty : $"&year={v.ModelYear}");

    private static string? LogoDaMarca(string? marca) =>
        string.IsNullOrWhiteSpace(marca) ? null : $"/api/vehicles/brands/{Uri.EscapeDataString(marca)}/logo";
}
