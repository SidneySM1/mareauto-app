using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Storage;
using MareAuto.Infrastructure.Services.Survey;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Pesquisa;

/// <summary>
/// <c>/api/public/pesquisa/{token}</c> (API §19) — AllowAnonymous, política de limite <c>public</c>.
/// É o destino do <c>{{pesquisa.link}}</c> que o <c>survey.sent</c> manda no WhatsApp, aberto no
/// celular do cliente (TELAS §3.32).
///
/// Token de escopo <c>survey</c> assinado sobre <c>SatisfactionSurvey.PublicTokenVersion</c>
/// (FUN-11): nada persistido, e incrementar a versão mata o link. Token inválido, de outro escopo ou
/// de versão antiga responde o MESMO <c>404 link_invalido</c> — não se confirma a existência de
/// pesquisa, cliente ou oficina para quem tem um link qualquer.
///
/// A FLAG do módulo NÃO é conferida aqui de propósito: o convite só sai com <c>SurveyEnabled</c>
/// ligada, e desligar o módulo depois não deve transformar o link que o cliente já recebeu num erro.
/// </summary>
public sealed class PublicPesquisaEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/public/pesquisa")
            .WithTags("Público")
            .AllowAnonymous()
            .RequireRateLimiting(LimiteDeRequisicoes.Public);

        g.MapGet("/{token}", Consultar);
        g.MapPost("/{token}", Responder);
    }

    private static async Task<IResult> Consultar(string token, AppDbContext db, ISurveyService servico, IPesquisaOsPort osPort,
        CancellationToken ct)
    {
        var pesquisa = await servico.PorTokenAsync(token, rastrear: false, ct);
        if (pesquisa is null) return LinkInvalido();

        var tenant = await TenantAsync(db, pesquisa.TenantId, ct);
        if (tenant is null) return LinkInvalido();

        var os = await osPort.ObterAsync(pesquisa.TenantId, pesquisa.ServiceOrderId, ct);
        var linkAvaliacao = pesquisa.Respondida ? await LinkDeAvaliacaoAsync(db, pesquisa, ct) : null;

        return Results.Ok(new PesquisaPublica(
            new OficinaDaPesquisa(tenant.NomeExibicao, EnderecoDeArquivo.Estavel(tenant.LogoUrl), tenant.Phone),
            os?.Veiculo ?? "seu veículo",
            os?.Placa,
            os?.Numero,
            pesquisa.Respondida,
            Pergunta(tenant.NomeExibicao),
            pesquisa.Score,
            pesquisa.Comment,
            pesquisa.AnsweredAt,
            linkAvaliacao));
    }

    private static async Task<IResult> Responder(string token, ResponderPesquisaRequest req, AppDbContext db, ISurveyService servico,
        HttpContext ctx, CancellationToken ct)
    {
        var pesquisa = await servico.PorTokenAsync(token, rastrear: true, ct);
        if (pesquisa is null) return LinkInvalido();

        var tenant = await TenantAsync(db, pesquisa.TenantId, ct);
        if (tenant is null) return LinkInvalido();

        if (req.Nota is not { } nota || !NpsCategorias.NotaValida(nota))
            return Erros.Validacao(new Dictionary<string, string>
            {
                ["nota"] = "Escolha uma nota de 0 a 10.",
            });

        // Uma resposta por pesquisa (API §19): a segunda tentativa é leitura, não sobrescrita.
        if (pesquisa.Respondida)
            return Erros.Conflict("Esta pesquisa já foi respondida. Obrigado!", PesquisaAcesso.CodigoPesquisaRespondida);

        var registrada = await servico.ResponderAsync(pesquisa, nota, req.Comentario, Usuario.Ip(ctx), ct);

        return Results.Ok(new PesquisaRespondida(
            Agradecimento(nota, tenant.NomeExibicao),
            registrada.LinkAvaliacao,
            nota));
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>
    /// Oficina do token. <c>IgnoreQueryFilters</c>: a rota é anônima, não há tenant nos claims e o
    /// recorte vem do próprio token. Oficina inativa responde link inválido.
    /// </summary>
    private static async Task<Tenant?> TenantAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var tenant = await db.Tenants.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        return tenant is { IsActive: true } ? tenant : null;
    }

    private static async Task<string?> LinkDeAvaliacaoAsync(AppDbContext db, SatisfactionSurvey pesquisa, CancellationToken ct)
    {
        if (pesquisa.Score is not { } nota || NpsCategorias.De(nota) != NpsCategory.Promoter) return null;

        var url = await db.TenantSettings.IgnoreQueryFilters()
            .Where(s => s.TenantId == pesquisa.TenantId)
            .Select(s => s.GoogleReviewUrl)
            .FirstOrDefaultAsync(ct);

        return string.IsNullOrWhiteSpace(url) ? null : url;
    }

    /// <summary>A pergunta do NPS como TELAS §3.32 e o template de <c>survey.sent</c> a escrevem.</summary>
    public static string Pergunta(string oficina) =>
        $"De 0 a 10, quanto você recomendaria a {oficina} para um amigo?";

    /// <summary>
    /// Agradecimento conforme a nota: promotor recebe convite para avaliar em público, detrator
    /// recebe o compromisso de contato (é o que a oficina vai fazer de verdade — <c>survey.low_score</c>).
    /// </summary>
    public static string Agradecimento(short nota, string oficina) => NpsCategorias.De(nota) switch
    {
        NpsCategory.Promoter => $"Que bom saber! Obrigado por confiar na {oficina}.",
        NpsCategory.Detractor => "Obrigado pela sinceridade. A oficina vai entrar em contato para resolver isso.",
        _ => $"Obrigado! Sua resposta ajuda a {oficina} a melhorar.",
    };

    /// <summary>Mensagem genérica (FUN-11): não revela se a pesquisa existe nem qual oficina é.</summary>
    private static IResult LinkInvalido() =>
        Erros.NotFound("Este link não é válido ou expirou. Peça um novo para a oficina.", Erros.Codigos.LinkInvalido);
}
