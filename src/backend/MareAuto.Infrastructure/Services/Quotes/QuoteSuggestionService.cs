using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Ai;
using MareAuto.Infrastructure.Services.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Quotes;

/// <summary>
/// IA-02 (IA.md §5) — "Sugerir itens": a partir da queixa, do diagnóstico e do veículo, devolve as
/// linhas prováveis do orçamento. A IA NÃO informa preço: o preço sai do catálogo quando o
/// <c>catalogoId</c> casa, e o usuário escolhe o que fica (ORC-08).
///
/// A sugestão NÃO é gravada aqui. Ela volta para a tela, o usuário marca o que quer e o front insere
/// pelo <c>POST …/itens</c> com <c>origem=Ai</c> — assim nada entra no orçamento do cliente sem
/// alguém ter olhado, e o <c>Source=Ai</c> dos itens continua verdadeiro.
///
/// <b>Sem IA o botão continua útil</b>: o fallback de IA.md §5 é busca textual no catálogo pelas
/// palavras da queixa (com sinônimos de oficina). É o mesmo princípio dos outros clientes de IA do
/// sistema — toda falha vira caminho determinístico, nunca erro na cara do usuário.
/// </summary>
public sealed class QuoteSuggestionService
{
    /// <summary>Teto de itens que a IA pode devolver (IA.md §5).</summary>
    public const int MaximoDeItens = 12;

    /// <summary>Serviços mandados no contexto (os mais usados da oficina).</summary>
    public const int ServicosNoContexto = 120;

    /// <summary>Peças mandadas no contexto.</summary>
    public const int PecasNoContexto = 80;

    private const string PromptDeSistema =
        "Você monta orçamentos para uma oficina mecânica brasileira. Com base na queixa, no diagnóstico e no " +
        "veículo, liste os itens de serviço e peça prováveis. Use PREFERENCIALMENTE itens do catálogo fornecido, " +
        "devolvendo \"catalogoId\" quando usar; só crie item livre (catalogoId null) se não houver equivalente. " +
        "Não informe preços. Responda SOMENTE JSON: {\"itens\": [{\"tipo\": \"servico\"|\"peca\", " +
        "\"descricao\": string, \"catalogoId\": string|null, \"quantidade\": number, \"justificativa\": string curta, " +
        "\"urgencia\": \"Safety\"|\"Recommended\"|\"Optional\"}], \"observacoes\": string}. Máximo 12 itens.";

    /// <summary>
    /// Sinônimos de balcão → palavras do catálogo. É o que faz o fallback achar "pastilha" quando o
    /// cliente disse "barulho ao frear". Lista curta de propósito: cobre as queixas que aparecem
    /// todo dia, sem virar um dicionário que ninguém mantém.
    /// </summary>
    private static readonly (string[] Pistas, string[] Termos)[] Sinonimos =
    [
        (["frea", "frei", "freio", "pastilha", "disco", "range", "chiado"], ["pastilha", "disco", "freio"]),
        (["oleo", "óleo", "lubrifica", "revisao", "revisão", "troca de oleo"], ["oleo", "filtro"]),
        (["agua", "água", "aquec", "esquenta", "radiador", "ferve"], ["arrefecimento", "radiador", "aditivo"]),
        (["falha", "falhando", "engasga", "perda de forca", "perda de força", "injecao", "injeção"], ["vela", "bico", "filtro combustivel"]),
        (["suspensao", "suspensão", "barulho", "lombada", "amortecedor", "batendo"], ["amortecedor", "bandeja", "pivo"]),
        (["ar condicionado", "ar-condicionado", "nao gela", "não gela", "ar quente"], ["ar condicionado", "filtro cabine", "gas"]),
        (["direcao", "direção", "volante", "puxando", "alinha", "pneu"], ["alinhamento", "balanceamento", "pneu"]),
        (["bateria", "nao pega", "não pega", "arranque", "descarreg"], ["bateria", "alternador", "motor de partida"]),
        (["embreagem", "pesada", "patina", "cambio", "câmbio", "marcha"], ["embreagem", "cabo", "fluido"]),
        (["correia", "dentada", "tensor"], ["correia", "tensor", "bomba"]),
        (["luz", "lampada", "lâmpada", "farol", "painel acend"], ["lampada", "farol", "scanner"]),
        (["limpador", "palheta", "para-brisa", "parabrisa"], ["palheta", "limpador"]),
    ];

    private readonly AppDbContext _db;
    private readonly IKyLlmClient? _ia;
    private readonly IAiCallLogger? _aiLog;
    private readonly ILogger<QuoteSuggestionService> _logger;

    public QuoteSuggestionService(AppDbContext db, ILogger<QuoteSuggestionService> logger,
        IKyLlmClient? ia = null, IAiCallLogger? aiLog = null)
    {
        _db = db;
        _logger = logger;
        _ia = ia;
        _aiLog = aiLog;
    }

    /// <summary>Uma linha sugerida, pronta para a tela marcar e inserir.</summary>
    /// <param name="Tipo">`servico` ou `peca`.</param>
    /// <param name="Descricao">O que fazer/trocar.</param>
    /// <param name="CatalogoId">Item do catálogo que casou (serviço ou peça); nulo = item livre.</param>
    /// <param name="Codigo">Código do item de catálogo.</param>
    /// <param name="Quantidade">Quantidade sugerida.</param>
    /// <param name="PrecoUnitario">Preço do catálogo; nulo quando é item livre (a IA não dá preço).</param>
    /// <param name="Minutos">Tempo padrão do serviço.</param>
    /// <param name="Urgencia">Urgência sugerida.</param>
    /// <param name="Justificativa">Por que, em uma frase — vai para a <c>Explanation</c> do item.</param>
    public sealed record ItemSugerido(
        string Tipo,
        string Descricao,
        Guid? CatalogoId,
        string? Codigo,
        decimal Quantidade,
        decimal? PrecoUnitario,
        int? Minutos,
        Urgency Urgencia,
        string? Justificativa);

    /// <summary>Resultado da sugestão. <paramref name="Fallback"/> = veio da busca no catálogo, não da IA.</summary>
    public sealed record Sugestao(IReadOnlyList<ItemSugerido> Itens, string? Observacoes, bool Fallback, string? Motivo = null);

    /// <summary>
    /// Sugere itens para a OS. Nunca lança e nunca devolve erro: sem IA configurada, sem crédito ou
    /// com JSON inválido, cai no fallback textual (<c>Fallback = true</c>) e a tela avisa a origem.
    /// </summary>
    public async Task<Sugestao> SugerirAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return new Sugestao([], null, true, "OS não encontrada.");

        var veiculo = await _db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);
        var texto = string.Join(". ", new[] { os.CustomerComplaint, os.Diagnosis }
            .Where(t => !string.IsNullOrWhiteSpace(t)));

        var servicos = await _db.ServiceCatalogItems.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.IsActive)
            .OrderByDescending(s => s.UsageCount).ThenBy(s => s.SortOrder)
            .Take(ServicosNoContexto)
            .Select(s => new { s.Id, s.Code, s.Name, s.Category, s.StandardMinutes, s.Price, s.SearchText })
            .ToListAsync(ct);

        var pecas = await _db.Parts.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive)
            .OrderByDescending(p => p.UsageCount).ThenBy(p => p.Name)
            .Take(PecasNoContexto)
            .Select(p => new { p.Id, Code = p.Sku, p.Name, Application = p.Application ?? string.Empty, p.SalePrice, p.SearchText })
            .ToListAsync(ct);

        if (string.IsNullOrWhiteSpace(texto))
            return new Sugestao([], "Escreva a queixa ou o diagnóstico para receber sugestões.", true);

        if (_ia is null || !_ia.IsConfigured(tenantId))
            return FallbackPorTexto(texto, servicos.Select(s => (s.Id, s.Code, s.Name, (int?)s.StandardMinutes, s.Price, s.SearchText)),
                pecas.Select(p => (p.Id, p.Code, p.Name, (int?)null, p.SalePrice, p.SearchText)),
                "A IA não está configurada: estas vieram da busca no catálogo.");

        var fatos = JsonSerializer.Serialize(new
        {
            queixa = os.CustomerComplaint,
            diagnostico = os.Diagnosis,
            diagnosticoJson = os.DiagnosisJson,
            dtc = os.DtcCodes,
            veiculo = new
            {
                marca = veiculo?.Brand,
                modelo = veiculo?.ModelFamily,
                versao = veiculo?.Model,
                ano = veiculo?.ModelYear,
                km = veiculo?.CurrentMileage,
                combustivel = veiculo?.FuelType.ToString(),
            },
            catalogo = new
            {
                servicos = servicos.Select(s => new { id = s.Id, nome = s.Name, categoria = s.Category }),
                pecas = pecas.Select(p => new { id = p.Id, nome = p.Name, aplicacao = p.Application }),
            },
        });

        var inicio = DateTime.UtcNow;
        var resposta = await _ia.CompleteJsonAsync(tenantId, AiUseCase.QuoteSuggest, PromptDeSistema, fatos,
            new KyLlmOptions(Temperature: 0.3), ct);

        await RegistrarChamadaAsync(tenantId, resposta, inicio, ct);

        if (!resposta.Ok || resposta.Json is null)
            return FallbackPorTexto(texto, servicos.Select(s => (s.Id, s.Code, s.Name, (int?)s.StandardMinutes, s.Price, s.SearchText)),
                pecas.Select(p => (p.Id, p.Code, p.Name, (int?)null, p.SalePrice, p.SearchText)),
                "A IA não respondeu agora: estas vieram da busca no catálogo.");

        try
        {
            var raiz = resposta.Json.RootElement;
            var itens = new List<ItemSugerido>();

            if (raiz.TryGetProperty("itens", out var lista) && lista.ValueKind == JsonValueKind.Array)
            {
                foreach (var no in lista.EnumerateArray().Take(MaximoDeItens))
                {
                    var descricao = Texto(no, "descricao");
                    if (string.IsNullOrWhiteSpace(descricao)) continue;

                    var tipo = Texto(no, "tipo")?.Trim().ToLowerInvariant() == "peca" ? CatalogKinds.Peca : CatalogKinds.Servico;
                    var catalogoId = Guid.TryParse(Texto(no, "catalogoId"), out var id) ? id : (Guid?)null;
                    var quantidade = no.TryGetProperty("quantidade", out var qn) && qn.TryGetDecimal(out var q) && q > 0m ? q : 1m;

                    // Preço NUNCA vem da IA (IA.md §5): sai do catálogo quando o id casa.
                    decimal? preco = null;
                    int? minutos = null;
                    string? codigo = null;
                    if (catalogoId is { } cid)
                    {
                        var servico = servicos.FirstOrDefault(s => s.Id == cid);
                        if (servico is not null) { preco = servico.Price; minutos = servico.StandardMinutes; codigo = servico.Code; tipo = CatalogKinds.Servico; }
                        else
                        {
                            var peca = pecas.FirstOrDefault(p => p.Id == cid);
                            if (peca is not null) { preco = peca.SalePrice; codigo = peca.Code; tipo = CatalogKinds.Peca; }
                            else catalogoId = null;
                        }
                    }

                    itens.Add(new ItemSugerido(tipo, Limitar(descricao, 200)!, catalogoId, codigo, quantidade, preco, minutos,
                        UrgenciaDe(Texto(no, "urgencia")), Limitar(Texto(no, "justificativa"), 300)));
                }
            }

            if (itens.Count == 0)
                return FallbackPorTexto(texto, servicos.Select(s => (s.Id, s.Code, s.Name, (int?)s.StandardMinutes, s.Price, s.SearchText)),
                    pecas.Select(p => (p.Id, p.Code, p.Name, (int?)null, p.SalePrice, p.SearchText)),
                    "A IA não encontrou itens: estas vieram da busca no catálogo.");

            return new Sugestao(itens, Limitar(Texto(raiz, "observacoes"), 500), false);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            _logger.LogDebug(ex, "JSON da IA-02 fora do formato; caindo no fallback do catálogo.");
            return FallbackPorTexto(texto, servicos.Select(s => (s.Id, s.Code, s.Name, (int?)s.StandardMinutes, s.Price, s.SearchText)),
                pecas.Select(p => (p.Id, p.Code, p.Name, (int?)null, p.SalePrice, p.SearchText)),
                "A resposta da IA veio fora do formato: estas vieram da busca no catálogo.");
        }
    }

    /// <summary>
    /// Fallback de IA.md §5: palavras da queixa (mais os sinônimos de oficina) contra o
    /// <c>SearchText</c> do catálogo, que já está sem acento. Devolve no máximo 6 linhas — é
    /// sugestão, não lista de compras.
    /// </summary>
    private static Sugestao FallbackPorTexto(string texto,
        IEnumerable<(Guid Id, string Codigo, string Nome, int? Minutos, decimal Preco, string SearchText)> servicos,
        IEnumerable<(Guid Id, string Codigo, string Nome, int? Minutos, decimal Preco, string SearchText)> pecas,
        string motivo)
    {
        var normalizado = CatalogText.Normalizar(texto);
        var palavras = normalizado.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length >= 4)
            .Distinct()
            .ToList();

        foreach (var (pistas, termos) in Sinonimos)
            if (pistas.Any(p => normalizado.Contains(CatalogText.Normalizar(p), StringComparison.Ordinal)))
                palavras.AddRange(termos.Select(CatalogText.Normalizar));

        if (palavras.Count == 0) return new Sugestao([], motivo, true, motivo);

        var achados = new List<ItemSugerido>();
        foreach (var (tipo, fonte) in new[] { (CatalogKinds.Servico, servicos), (CatalogKinds.Peca, pecas) })
        {
            foreach (var item in fonte)
            {
                if (achados.Count >= 6) break;
                if (!palavras.Any(p => item.SearchText.Contains(p, StringComparison.Ordinal))) continue;
                if (achados.Any(a => a.CatalogoId == item.Id)) continue;

                achados.Add(new ItemSugerido(tipo, item.Nome, item.Id, item.Codigo, 1m, item.Preco, item.Minutos,
                    Urgency.Recommended, "Encontrado no catálogo pelas palavras da queixa."));
            }
        }

        return new Sugestao(achados, motivo, true, motivo);
    }

    private async Task RegistrarChamadaAsync(Guid tenantId, KyLlmResult resposta, DateTime inicio, CancellationToken ct)
    {
        if (_aiLog is null) return;
        try
        {
            var status = resposta.Ok ? AiCallStatus.Ok : resposta.Fallback ? AiCallStatus.Fallback : AiCallStatus.Error;
            await _aiLog.RegistrarAsync(tenantId, AiUseCase.QuoteSuggest, "kyllm", status,
                resposta.PromptTokens, resposta.CompletionTokens,
                resposta.DurationMs > 0 ? resposta.DurationMs : (int)(DateTime.UtcNow - inicio).TotalMilliseconds,
                resposta.ErrorCode, ct: ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Registro de uso de IA é observabilidade: não derruba a sugestão.
            _logger.LogDebug(ex, "Não deu para registrar a chamada da IA-02.");
        }
    }

    private static string? Texto(JsonElement no, string chave) =>
        no.ValueKind == JsonValueKind.Object && no.TryGetProperty(chave, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static Urgency UrgenciaDe(string? valor) => valor?.Trim().ToLowerInvariant() switch
    {
        "safety" or "seguranca" or "segurança" => Urgency.Safety,
        "optional" or "opcional" => Urgency.Optional,
        _ => Urgency.Recommended,
    };

    private static string? Limitar(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }
}
