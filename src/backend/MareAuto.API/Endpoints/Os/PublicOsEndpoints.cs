using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.ServiceOrders;
using MareAuto.Infrastructure.Services.Storage;
using MareAuto.Infrastructure.Services.Vehicles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace MareAuto.API.Endpoints.Os;

/// <summary>
/// <c>/api/public/os/{token}</c> (API §7.1) — o que o CLIENTE vê, sem login: acompanhamento, foto,
/// atualizar km, assinar o termo de entrega e imprimir. <c>AllowAnonymous</c> + política de limite
/// <c>public</c>.
///
/// O token é opaco e assinado sobre <c>ServiceOrder.PublicTokenVersion</c> (FUN-11), resolvido SEMPRE
/// pelo <see cref="OsLinks"/> — um lugar só, para a rotação do link valer em todas as rotas. Token
/// inválido, de outro escopo ou de versão antiga responde o MESMO <c>404 link_invalido</c>: não se
/// confirma a existência de OS para quem tem um link qualquer.
///
/// Nada aqui expõe telefone de cliente, custo de peça, nota interna nem foto marcada como invisível.
/// </summary>
public sealed class PublicOsEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/public/os")
            .WithTags("Público")
            .AllowAnonymous()
            .RequireRateLimiting(LimiteDeRequisicoes.Public);

        g.MapGet("/{token}", Acompanhar);
        g.MapPost("/{token}/km", AtualizarKm);
        g.MapGet("/{token}/entrega", TermoDeEntrega);
        g.MapPost("/{token}/entrega/aceite", AceitarEntrega);
        g.MapGet("/{token}/imprimir", Imprimir);
        g.MapGet("/{token}/anexos/{anexoId:guid}", BaixarAnexo);
    }

    // ═════════════════════════════ acompanhamento ═════════════════════════════

    private static async Task<IResult> Acompanhar(string token, AppDbContext db, OsLinks links, OsBridge ponte,
        AttachmentService anexos, IPublicLinkTokens tokens, IConfiguration cfg, CancellationToken ct)
    {
        var os = await links.ResolverAsync(token, ct);
        if (os is null) return LinkInvalido();

        var tenant = await db.Tenants.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(t => t.Id == os.TenantId, ct);
        if (tenant is null || !tenant.IsActive) return LinkInvalido();

        var cliente = await db.Customers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == os.CustomerId, ct);
        var veiculo = await db.Vehicles.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);

        var anexosVisiveis = (await anexos.DaOsAsync(os.TenantId, os.Id, ct, somenteVisiveis: true))
            .Where(a => a.Kind is AttachmentKind.Photo or AttachmentKind.Video)
            .ToList();

        var fotos = anexosVisiveis
            .Select(a => new FotoPublica(
                // URL da PRÓPRIA rota pública: o cliente não recebe chave de storage nem token de arquivo.
                $"/api/public/os/{token}/anexos/{a.Id}", a.Caption, a.Stage))
            .ToList();

        // VEI-09: o carro do cliente no topo da página, como ele entrou PARA ESTE serviço, e não um
        // exemplar genérico do modelo. Pela rota por token, igual às outras fotos.
        var retratoDoCarro = anexosVisiveis
            .Where(a => a.Kind == AttachmentKind.Photo && a.Stage == AttachmentStage.CheckIn
                        && FotoDoVeiculo.Elegivel(a.Slot))
            .OrderBy(a => FotoDoVeiculo.Posto(a.Slot))
            .Select(a => $"/api/public/os/{token}/anexos/{a.Id}")
            .FirstOrDefault();

        var itens = await ponte.ItensAsync(os.TenantId, os.Id, ct);
        var aprovados = itens
            .Where(i => i.Aprovacao == "Approved" && i.Tipo != "Discount")
            .Select(i => new ItemAprovadoPublico(i.Descricao, null, i.Total))
            .ToList();

        var quote = await ponte.QuoteVigenteAsync(os.TenantId, os.Id, ct);
        var orcamento = quote is null
            ? null
            : new OrcamentoPublico(quote.Status, quote.Version,
                quote.Status is "Sent" or "PartiallyApproved" ? links.AprovacaoDeOrcamento(os) : null);

        var aceiteEntrega = await db.AcceptanceRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.ServiceOrderId == os.Id && a.Kind == AcceptanceKind.Delivery)
            .OrderByDescending(a => a.AcceptedAt).FirstOrDefaultAsync(ct);
        var aceiteCheckIn = await db.AcceptanceRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.ServiceOrderId == os.Id && a.Kind == AcceptanceKind.CheckIn)
            .OrderByDescending(a => a.AcceptedAt).FirstOrDefaultAsync(ct);

        var garantias = veiculo is null
            ? []
            : (await ponte.GarantiasDoVeiculoAsync(os.TenantId, veiculo.Id, ct)).Select(OsMapas.Garantia).ToList();

        var baseUrl = (cfg["App:BaseUrl"] ?? string.Empty).TrimEnd('/');
        var optout = cliente is null
            ? string.Empty
            : $"{baseUrl}/p/optout/{tokens.Create(PublicLinkScopes.OptOut, cliente.Id, cliente.PublicTokenVersion)}";

        var resposta = new AcompanhamentoPublico(
            new OficinaPublica(tenant.NomeExibicao, tenant.Phone, EnderecoDeArquivo.Estavel(tenant.LogoUrl), Endereco(tenant), "em horário comercial"),
            new OsPublica(os.Number, os.Status, Rotulos.EtapaPublica(os.Status), OsMapas.EtapasPublicas(os.Status),
                os.PromisedAt, os.CustomerComplaint, os.MileageIn),
            OsMapas.Veiculo(veiculo, retratoDoCarro),
            fotos,
            aprovados,
            orcamento,
            aceiteCheckIn is null && aceiteEntrega is null
                ? null
                : new TermoPublico((aceiteEntrega ?? aceiteCheckIn)!.AcceptedAt, null),
            new EntregaPublica(
                AguardandoAssinatura: os.DeliverySignatureRequestedAt is not null && aceiteEntrega is null,
                AssinadoEm: aceiteEntrega?.AcceptedAt),
            garantias,
            Pesquisa: null,
            PodeAtualizarKm: os.Status != ServiceOrderStatus.Cancelled,
            OptoutLink: optout);

        return Results.Ok(resposta);
    }

    // ═════════════════════════════ km informado pelo cliente ═════════════════════════════

    private static async Task<IResult> AtualizarKm(string token, KmPublicoRequest req, AppDbContext db, OsLinks links,
        IUnitOfWork uow, IActivityLogger log, MileageService? km, CancellationToken ct)
    {
        var os = await links.ResolverAsync(token, ct);
        if (os is null) return LinkInvalido();
        if (req.Km <= 0) return Erros.BadRequest("Informe a quilometragem atual do painel.");

        var veiculo = await db.Vehicles.IgnoreQueryFilters().FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);
        if (veiculo is null) return LinkInvalido();

        // Km informado pelo cliente NUNCA é correção silenciosa: se vier menor, só avisa (RN-06).
        if (km is not null)
        {
            var r = await km.RegistrarAsync(veiculo, req.Km, MileageSource.Customer, usuarioId: null, ct: ct);
            if (!r.Gravado)
                return Results.Ok(new KmPublicoResposta(false, r.Aviso, veiculo.CurrentMileage));

            log.Log(os.TenantId, null, ActivityLogger.AtorCliente, nameof(Vehicle), veiculo.Id, "veiculo.km_cliente",
                new { km = req.Km, osId = os.Id, origem = "PublicLink" });
            await uow.CommitAsync(ct);
            return Results.Ok(new KmPublicoResposta(true, null, veiculo.CurrentMileage));
        }

        if (req.Km < veiculo.CurrentMileage)
            return Results.Ok(new KmPublicoResposta(false, MileageService.Aviso(veiculo.CurrentMileage), veiculo.CurrentMileage));

        db.VehicleMileageLogs.Add(new VehicleMileageLog
        {
            TenantId = os.TenantId,
            VehicleId = veiculo.Id,
            Mileage = req.Km,
            RecordedAt = DateTime.UtcNow,
            Source = MileageSource.Customer,
            ServiceOrderId = os.Id,
        });
        veiculo.CurrentMileage = req.Km;
        veiculo.MileageUpdatedAt = DateTime.UtcNow;

        log.Log(os.TenantId, null, ActivityLogger.AtorCliente, nameof(Vehicle), veiculo.Id, "veiculo.km_cliente",
            new { km = req.Km, osId = os.Id, origem = "PublicLink" });
        await uow.CommitAsync(ct);
        return Results.Ok(new KmPublicoResposta(true, null, veiculo.CurrentMileage));
    }

    // ═════════════════════════════ termo de entrega ═════════════════════════════

    private static async Task<IResult> TermoDeEntrega(string token, AppDbContext db, OsLinks links, OsBridge ponte,
        OsTermos termos, CancellationToken ct)
    {
        var os = await links.ResolverAsync(token, ct);
        if (os is null) return LinkInvalido();

        if (os.DeliverySignatureRequestedAt is null)
            return Erros.Conflict("O termo de entrega ainda não está disponível. A oficina avisa quando estiver.",
                CodigosDeErro.EntregaNaoDisponivel);

        var jaAssinado = await db.AcceptanceRecords.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(a => a.ServiceOrderId == os.Id && a.Kind == AcceptanceKind.Delivery, ct);
        if (jaAssinado)
            return Erros.Conflict("Este termo já foi assinado. Obrigado!", CodigosDeErro.EntregaJaAssinada);

        var tenant = await db.Tenants.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(t => t.Id == os.TenantId, ct);
        if (tenant is null || !tenant.IsActive) return LinkInvalido();

        var cliente = await db.Customers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == os.CustomerId, ct);
        var settings = await db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == os.TenantId, ct) ?? new TenantSettings();

        var itens = await ponte.ItensAsync(os.TenantId, os.Id, ct);
        var executados = itens.Where(i => i.Aprovacao == "Approved" && i.Execucao == "Done")
            .Select(i => new ItemAprovadoPublico(i.Descricao, null, i.Total)).ToList();
        var ressalvas = itens.Where(i => i.Aprovacao == "Approved" && i.Execucao == "Skipped")
            .Select(i => $"{i.Descricao}: {i.MotivoDeNaoFeito ?? "não executado"}").ToList();

        var kmSaida = KmDoRascunho(os) ?? os.MileageOut;
        var garantias = itens.Where(i => i.Aprovacao == "Approved" && i.Execucao == "Done"
                                         && i.Tipo is "Labor" or "Part" or "ThirdParty")
            .Select(i => new GarantiaPrevistaDto(i.Id, i.Descricao,
                DateOnly.FromDateTime(DateTime.UtcNow).AddDays(i.WarrantyDays ?? settings.DefaultWarrantyDays),
                (kmSaida ?? 0) + (i.WarrantyKm ?? settings.DefaultWarrantyKm)))
            .ToList();

        var termo = string.IsNullOrWhiteSpace(os.DeliveryTermText)
            ? await termos.TermoDeEntregaAsync(os, ct)
            : os.DeliveryTermText!;

        return Results.Ok(new TermoDeEntregaPublico(
            os.Number, termo, kmSaida, cliente?.Name, executados, ressalvas, garantias,
            new OficinaPublica(tenant.NomeExibicao, tenant.Phone, EnderecoDeArquivo.Estavel(tenant.LogoUrl), Endereco(tenant), "em horário comercial")));
    }

    /// <summary>
    /// O cliente assina o termo no celular. Só grava a PROVA (<c>AcceptanceRecord</c> com
    /// <c>Method=PublicLink</c>, IP, user agent e hash): a entrega é concluída pela tela interna, que
    /// faz polling de <c>GET /api/os/{id}/entrega</c> e manda o <c>aceiteId</c> — assim a oficina
    /// confere o que vai no sistema e o cliente não dispara T26 do bolso dele.
    /// </summary>
    private static async Task<IResult> AceitarEntrega(string token, AceitePublicoRequest req, AppDbContext db,
        OsLinks links, DeliveryService entrega, HttpContext ctx, CancellationToken ct)
    {
        var os = await links.ResolverAsync(token, ct, rastrear: true);
        if (os is null) return LinkInvalido();

        if (string.IsNullOrWhiteSpace(req.Nome))
            return Erros.BadRequest("Informe seu nome para assinar o termo.");
        if (!req.AceiteTermo)
            return Erros.BadRequest("Marque que você leu e aceita o termo de entrega.");

        var (aceite, erro) = await entrega.AceitarPeloLinkAsync(os, req.Nome, req.AssinaturaBase64,
            Usuario.Ip(ctx), ctx.Request.Headers.UserAgent.ToString(), ct);

        if (erro is not null)
            return erro.Code switch
            {
                CodigosDeErro.EntregaJaAssinada => Erros.Conflict("Este termo já foi assinado. Obrigado!", erro.Code),
                CodigosDeErro.EntregaNaoDisponivel => Erros.Conflict(erro.Mensagem, erro.Code),
                _ => Erros.BadRequest(erro.Mensagem, erro.Code),
            };

        return Results.Ok(new AceitePublicoResposta(aceite!.Id, aceite.AcceptedAt));
    }

    // ═════════════════════════════ impressão e anexos ═════════════════════════════

    private static async Task<IResult> Imprimir(string token, OsLinks links, PrintService impressao, CancellationToken ct)
    {
        var os = await links.ResolverAsync(token, ct);
        if (os is null) return LinkInvalido();

        var html = await impressao.HtmlAsync(os.TenantId, os.Id, paraCliente: true, ct);
        if (html is null) return LinkInvalido();
        return Results.Content(html, "text/html; charset=utf-8");
    }

    /// <summary>Serve o arquivo pela rota pública — só anexo <c>VisibleToCustomer</c> e já enviado.</summary>
    private static async Task<IResult> BaixarAnexo(string token, Guid anexoId, AppDbContext db, OsLinks links,
        IFileStorage storage, HttpContext ctx, CancellationToken ct)
    {
        var os = await links.ResolverAsync(token, ct);
        if (os is null) return LinkInvalido();

        var anexo = await db.Attachments.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == anexoId && a.ServiceOrderId == os.Id, ct);
        if (anexo is null || anexo.DeletedAt is not null || !anexo.VisibleToCustomer
            || anexo.UploadStatus != UploadStatus.Uploaded || string.IsNullOrEmpty(anexo.StorageKey))
            return LinkInvalido();

        var conteudo = await storage.OpenAsync(anexo.StorageKey, ct);
        if (conteudo is null) return LinkInvalido();

        ctx.Response.Headers[HeaderNames.CacheControl] = "private, max-age=3600";
        ctx.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        return Results.Stream(conteudo.Content, conteudo.ContentType, enableRangeProcessing: true);
    }

    // ═════════════════════════════ helpers ═════════════════════════════

    /// <summary>Km de saída que a oficina já digitou no rascunho — o cliente vê o número que vai assinar.</summary>
    private static int? KmDoRascunho(ServiceOrder os)
    {
        if (string.IsNullOrWhiteSpace(os.DeliveryDraftJson)) return null;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(os.DeliveryDraftJson);
            return doc.RootElement.TryGetProperty("kmSaida", out var km) && km.ValueKind == System.Text.Json.JsonValueKind.Number
                ? km.GetInt32()
                : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static string? Endereco(Tenant t)
    {
        var partes = new[] { t.Street, t.Number, t.District, t.City, t.State }
            .Where(p => !string.IsNullOrWhiteSpace(p));
        var texto = string.Join(", ", partes);
        return string.IsNullOrWhiteSpace(texto) ? null : texto;
    }

    /// <summary>Resposta única e genérica: não revela se a OS existe nem de qual oficina é (FUN-11).</summary>
    private static IResult LinkInvalido() =>
        Erros.NotFound("Este link não é válido ou expirou. Peça um novo para a oficina.", Erros.Codigos.LinkInvalido);
}
