using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.Survey;

/// <summary>NPS e média de um conjunto de respostas (API §19; TELAS §3.23).</summary>
public sealed record EstatisticasDaPesquisa(
    int Respostas,
    int Enviadas,
    decimal? Media,
    int? Nps,
    int Promotores,
    int Neutros,
    int Detratores,
    int RetornosPendentes)
{
    /// <summary>% de quem respondeu entre os convites enviados; <c>null</c> sem convite nenhum.</summary>
    public decimal? TaxaDeResposta => Enviadas == 0 ? null : Math.Round(Respostas * 100m / Enviadas, 1);

    public static readonly EstatisticasDaPesquisa Vazia = new(0, 0, null, null, 0, 0, 0, 0);
}

/// <summary>Resultado de uma resposta pela página pública.</summary>
public sealed record RespostaRegistrada(SatisfactionSurvey Pesquisa, string? LinkAvaliacao);

public interface ISurveyService
{
    /// <summary>
    /// Cria a pesquisa da OS (idempotente por OS: se já existe, devolve a que existe sem tocar nela).
    /// Não grava: quem chama confirma com <see cref="IUnitOfWork.CommitAsync"/> para o evento sair na
    /// mesma transação.
    /// </summary>
    Task<SatisfactionSurvey> CriarParaOsAsync(Guid tenantId, OsEntregueParaPesquisa os, DateTime agoraUtc, CancellationToken ct);

    /// <summary>Resolve o token público (escopo <c>survey</c>, FUN-11); <c>null</c> para qualquer token ruim.</summary>
    Task<SatisfactionSurvey?> PorTokenAsync(string? token, bool rastrear, CancellationToken ct);

    /// <summary>Link público completo da pesquisa (<c>{{pesquisa.link}}</c>).</summary>
    string LinkPublico(SatisfactionSurvey pesquisa);

    /// <summary>
    /// Grava a resposta do cliente, publica <c>survey.answered</c> (e <c>survey.low_score</c> quando
    /// a nota é ≤ 6) e confirma. Devolve o link de avaliação pública quando a nota é ≥ 9 e a oficina
    /// configurou <c>GoogleReviewUrl</c>.
    /// </summary>
    Task<RespostaRegistrada> ResponderAsync(SatisfactionSurvey pesquisa, short nota, string? comentario, string? ip, CancellationToken ct);

    /// <summary>Registra o retorno feito à nota baixa e fecha a tarefa (API §19).</summary>
    Task RegistrarRetornoAsync(SatisfactionSurvey pesquisa, string? notas, Guid? feitoPor, CancellationToken ct);

    /// <summary>Estatísticas de um conjunto de pesquisas (as respondidas entram na média e no NPS).</summary>
    EstatisticasDaPesquisa Resumir(IReadOnlyCollection<SatisfactionSurvey> pesquisas);
}

/// <summary>
/// Regras da pesquisa de satisfação (SAT-01a): criar, responder, calcular média e NPS e destacar a
/// nota baixa. O disparo no tempo é do <c>SurveySendJob</c>; a conta do NPS vive em
/// <see cref="NpsCategorias"/> para o front usar as mesmas faixas.
/// </summary>
public sealed class SurveyService : ISurveyService
{
    private readonly AppDbContext _db;
    private readonly IPublicLinkTokens _tokens;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IPesquisaOsPort _os;
    private readonly IConfiguration _cfg;
    private readonly TimeProvider _relogio;

    public SurveyService(AppDbContext db, IPublicLinkTokens tokens, IUnitOfWork uow, IActivityLogger log,
        IPesquisaOsPort os, IConfiguration cfg, TimeProvider? relogio = null)
    {
        _db = db;
        _tokens = tokens;
        _uow = uow;
        _log = log;
        _os = os;
        _cfg = cfg;
        _relogio = relogio ?? TimeProvider.System;
    }

    public async Task<SatisfactionSurvey> CriarParaOsAsync(Guid tenantId, OsEntregueParaPesquisa os, DateTime agoraUtc, CancellationToken ct)
    {
        var existente = await _db.SatisfactionSurveys.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.ServiceOrderId == os.OsId, ct);
        if (existente is not null) return existente;

        var pesquisa = new SatisfactionSurvey
        {
            TenantId = tenantId,
            ServiceOrderId = os.OsId,
            CustomerId = os.ClienteId,
            MechanicId = os.MecanicoId,
            SentAt = agoraUtc,
        };
        _db.SatisfactionSurveys.Add(pesquisa);

        // Ator "Sistema": quem criou foi o job, não alguém da equipe.
        _log.Log(tenantId, null, ActivityLogger.AtorSistema, nameof(SatisfactionSurvey), pesquisa.Id, "pesquisa.enviada",
            new { osId = os.OsId, osNumero = os.Numero, clienteId = os.ClienteId, entregueEm = os.EntregueEm });

        _db.AddEvent(new SurveySentEvent(pesquisa, LinkPublico(pesquisa), os.Numero, os.Veiculo));
        return pesquisa;
    }

    public async Task<SatisfactionSurvey?> PorTokenAsync(string? token, bool rastrear, CancellationToken ct)
    {
        if (!_tokens.TryReadId(token, out var id)) return null;

        // IgnoreQueryFilters: a rota é anônima, não há tenant nos claims e o recorte vem do token.
        var consulta = _db.SatisfactionSurveys.IgnoreQueryFilters().Where(s => s.Id == id);
        var pesquisa = rastrear
            ? await consulta.FirstOrDefaultAsync(ct)
            : await consulta.AsNoTracking().FirstOrDefaultAsync(ct);

        if (pesquisa is null) return null;

        // Confere a assinatura contra a versão ATUAL: incrementar a versão revoga o link já enviado.
        return _tokens.Validate(token, PublicLinkScopes.Survey, pesquisa.PublicTokenVersion) ? pesquisa : null;
    }

    public string LinkPublico(SatisfactionSurvey pesquisa)
    {
        var baseUrl = (_cfg["App:BaseUrl"] ?? string.Empty).TrimEnd('/');
        return $"{baseUrl}/p/pesquisa/{_tokens.Create(PublicLinkScopes.Survey, pesquisa.Id, pesquisa.PublicTokenVersion)}";
    }

    public async Task<RespostaRegistrada> ResponderAsync(SatisfactionSurvey pesquisa, short nota, string? comentario, string? ip, CancellationToken ct)
    {
        var agora = _relogio.GetUtcNow().UtcDateTime;

        pesquisa.Score = nota;
        pesquisa.Comment = string.IsNullOrWhiteSpace(comentario) ? null : comentario.Trim();
        pesquisa.AnsweredAt = agora;
        pesquisa.UpdatedAt = agora;

        // Sentimento sem IA (IA-04 é P2): a própria nota já diz o bastante para a tela colorir.
        pesquisa.Sentiment = SentimentoPelaNota(nota);

        // Nota ≤ 6 abre tarefa de retorno (SAT-01a).
        pesquisa.FollowUpRequired = NpsCategorias.De(nota) == NpsCategory.Detractor;

        var os = await _os.ObterAsync(pesquisa.TenantId, pesquisa.ServiceOrderId, ct);
        var numero = os?.Numero ?? 0;
        var veiculo = os?.Veiculo ?? "seu veículo";

        var linkAvaliacao = await LinkDeAvaliacaoAsync(pesquisa, nota, agora, ct);

        // Ator "Cliente": a resposta veio do link público.
        _log.Log(pesquisa.TenantId, null, ActivityLogger.AtorCliente, nameof(SatisfactionSurvey), pesquisa.Id, "pesquisa.respondida",
            new { nota, comentario = pesquisa.Comment, retornoNecessario = pesquisa.FollowUpRequired, osId = pesquisa.ServiceOrderId, ip },
            highlight: pesquisa.FollowUpRequired);

        _db.AddEvent(new SurveyAnsweredEvent(pesquisa, numero, veiculo));
        if (pesquisa.FollowUpRequired)
            _db.AddEvent(new SurveyLowScoreEvent(pesquisa, numero, veiculo));

        await _uow.CommitAsync(ct);
        return new RespostaRegistrada(pesquisa, linkAvaliacao);
    }

    public async Task RegistrarRetornoAsync(SatisfactionSurvey pesquisa, string? notas, Guid? feitoPor, CancellationToken ct)
    {
        pesquisa.FollowUpNotes = string.IsNullOrWhiteSpace(notas) ? pesquisa.FollowUpNotes : notas.Trim();
        pesquisa.FollowUpDoneById = feitoPor;
        pesquisa.FollowUpRequired = false;
        pesquisa.UpdatedAt = _relogio.GetUtcNow().UtcDateTime;

        _log.Log(nameof(SatisfactionSurvey), pesquisa.Id, "pesquisa.retorno_registrado",
            new { nota = pesquisa.Score, notas = pesquisa.FollowUpNotes, feitoPor });

        await _uow.CommitAsync(ct);
    }

    public EstatisticasDaPesquisa Resumir(IReadOnlyCollection<SatisfactionSurvey> pesquisas)
    {
        if (pesquisas.Count == 0) return EstatisticasDaPesquisa.Vazia;

        var notas = pesquisas.Where(p => p.Score is not null).Select(p => p.Score!.Value).ToList();
        var promotores = notas.Count(n => NpsCategorias.De(n) == NpsCategory.Promoter);
        var detratores = notas.Count(n => NpsCategorias.De(n) == NpsCategory.Detractor);
        var neutros = notas.Count - promotores - detratores;

        return new EstatisticasDaPesquisa(
            Respostas: notas.Count,
            Enviadas: pesquisas.Count(p => p.SentAt is not null),
            Media: notas.Count == 0 ? null : Math.Round(notas.Sum(n => (decimal)n) / notas.Count, 1),
            Nps: NpsCategorias.Calcular(promotores, neutros, detratores),
            Promotores: promotores,
            Neutros: neutros,
            Detratores: detratores,
            RetornosPendentes: pesquisas.Count(p => p.RetornoPendente));
    }

    /// <summary>Nota ≥ 9 e <c>GoogleReviewUrl</c> configurado: o agradecimento oferece a avaliação pública.</summary>
    private async Task<string?> LinkDeAvaliacaoAsync(SatisfactionSurvey pesquisa, short nota, DateTime agora, CancellationToken ct)
    {
        if (NpsCategorias.De(nota) != NpsCategory.Promoter) return null;

        var url = await _db.TenantSettings.IgnoreQueryFilters()
            .Where(s => s.TenantId == pesquisa.TenantId)
            .Select(s => s.GoogleReviewUrl)
            .FirstOrDefaultAsync(ct);

        if (string.IsNullOrWhiteSpace(url)) return null;

        pesquisa.ReviewLinkShownAt = agora;
        return url;
    }

    /// <summary>Rótulo curto (cabe nos 10 caracteres de <c>Sentiment</c>) até a IA-04 classificar de verdade.</summary>
    public static string SentimentoPelaNota(short nota) => NpsCategorias.De(nota) switch
    {
        NpsCategory.Promoter => "positivo",
        NpsCategory.Detractor => "negativo",
        _ => "neutro",
    };
}
