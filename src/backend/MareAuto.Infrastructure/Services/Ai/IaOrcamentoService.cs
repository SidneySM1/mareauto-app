using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Catalog;
using MareAuto.Infrastructure.Services.Integrations;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Ai;

/// <summary>Uma linha sugerida, pronta para a tela MARCAR e inserir.</summary>
/// <param name="Tipo"><c>servico</c> ou <c>peca</c> (<see cref="CatalogKinds"/>).</param>
/// <param name="Descricao">O que fazer/trocar.</param>
/// <param name="CatalogoId">Item do catálogo que casou; <c>null</c> = item livre, a pessoa define o preço.</param>
/// <param name="Codigo">Código do item de catálogo, para a tela mostrar.</param>
/// <param name="Quantidade">Quantidade sugerida.</param>
/// <param name="PrecoUnitario">Preço DO CATÁLOGO; <c>null</c> em item livre — a IA nunca dá preço (IA.md §5).</param>
/// <param name="Minutos">Tempo padrão do serviço, quando o catálogo tem.</param>
/// <param name="Urgencia">Urgência sugerida.</param>
/// <param name="Justificativa">Por que, em uma frase — vai para a <c>Explanation</c> do item.</param>
public sealed record IaItemSugerido(
    string Tipo,
    string Descricao,
    Guid? CatalogoId,
    string? Codigo,
    decimal Quantidade,
    decimal? PrecoUnitario,
    int? Minutos,
    Urgency Urgencia,
    string? Justificativa);

/// <summary>Resultado de IA-02. <paramref name="Fallback"/> = veio da busca no catálogo, não da IA.</summary>
public sealed record IaSugestaoDeItens(
    IReadOnlyList<IaItemSugerido> Itens,
    string? Observacoes,
    bool Fallback,
    string? Motivo);

/// <summary>
/// IA-02 — sugestão de itens de orçamento (IA.md §5).
///
/// O que esta classe garante, e por quê:
/// <list type="bullet">
///   <item><b>Id só do catálogo enviado.</b> O <c>catalogoId</c> da resposta é procurado na MESMA
///   lista que foi ao prompt; id que não está lá é zerado e a linha vira item livre. Id inventado
///   viraria item fantasma no orçamento do cliente — é a mesma validação que o Radar faz com
///   <c>suggestedServiceIds</c>.</item>
///   <item><b>Preço nunca vem da IA.</b> Sai do catálogo quando o id casa; em item livre fica nulo e
///   a pessoa digita. O prompt nem recebe preço (ver <see cref="IaFactsBuilder"/>).</item>
///   <item><b>Nada é gravado.</b> A sugestão volta para a tela, a pessoa marca o que fica e o front
///   insere pelo <c>POST …/itens</c> com <c>origem=Ai</c>. É isso que mantém o <c>Source=Ai</c>
///   verdadeiro e impede a IA de "vender" serviço que ninguém conferiu.</item>
///   <item><b>Sem IA o botão continua útil.</b> O fallback de IA.md §5 é busca textual no catálogo
///   pelas palavras da queixa, com os sinônimos de balcão de <see cref="IaTermos"/>.</item>
/// </list>
/// </summary>
public sealed class IaOrcamentoService
{
    /// <summary>Teto de itens que a IA pode devolver (IA.md §5).</summary>
    public const int MaximoDeItens = 12;

    /// <summary>Teto de linhas do fallback: é sugestão, não lista de compras.</summary>
    public const int MaximoDoFallback = 6;

    /// <summary>Temperatura e timeout de IA-02 (IA.md §1: 0.2 e 25 s).</summary>
    public const double Temperatura = 0.2;

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(25);

    public const int TamanhoDaDescricao = 200;
    public const int TamanhoDaJustificativa = 300;
    public const int TamanhoDasObservacoes = 500;

    private readonly IKyLlmClient _ia;
    private readonly IaDisponibilidade _disponibilidade;
    private readonly IaContextoLoader _contexto;
    private readonly IaFactsBuilder _fatos;
    private readonly ILogger<IaOrcamentoService> _log;

    public IaOrcamentoService(IKyLlmClient ia, IaDisponibilidade disponibilidade, IaContextoLoader contexto,
        IaFactsBuilder fatos, ILogger<IaOrcamentoService> log)
    {
        _ia = ia;
        _disponibilidade = disponibilidade;
        _contexto = contexto;
        _fatos = fatos;
        _log = log;
    }

    /// <summary>
    /// Sugere itens para a OS. Nunca lança e nunca devolve erro: sem IA configurada, sem crédito ou
    /// com JSON inválido, cai no fallback textual e a tela avisa a origem.
    /// </summary>
    public async Task<IaSugestaoDeItens> SugerirAsync(IaContextoDaOs ctx, CancellationToken ct)
    {
        var texto = TextoDeBusca(ctx);
        if (string.IsNullOrWhiteSpace(texto))
            return new IaSugestaoDeItens([], null, true,
                "Escreva a queixa ou o diagnóstico para receber sugestões de itens.");

        var catalogo = await _contexto.CatalogoAsync(ctx.Os.TenantId, texto, ct);

        var (pode, motivo) = await _disponibilidade.PodeUsarAsync(ctx.Os.TenantId, AiUseCase.QuoteSuggest, ct);
        if (!pode) return Fallback(texto, catalogo, motivo);

        var resultado = await _ia.CompleteJsonAsync(
            ctx.Os.TenantId, AiUseCase.QuoteSuggest, IaPrompts.Orcamento,
            _fatos.MontarOrcamento(ctx, catalogo),
            new KyLlmOptions(Temperature: Temperatura, Timeout: Timeout), ct);

        // AiCallLog é do KyLlmClient (ele registra toda chamada). Não registrar aqui de novo.
        return Interpretar(resultado, texto, catalogo);
    }

    /// <summary>
    /// Lê e valida a resposta contra o catálogo ENVIADO. Público porque é O validador — os testes o
    /// exercitam resposta por resposta, sem rede.
    /// </summary>
    public IaSugestaoDeItens Interpretar(KyLlmResult resultado, string textoDaQueixa, IaCatalogo catalogo)
    {
        if (!resultado.Ok || resultado.Json is null)
            return Fallback(textoDaQueixa, catalogo, IntegrationTester.MensagemDeErroDeIa(resultado.ErrorCode));

        var raiz = resultado.Json.RootElement;
        if (raiz.ValueKind != JsonValueKind.Object)
            return Fallback(textoDaQueixa, catalogo, IntegrationTester.MensagemDeErroDeIa("json_invalido"));

        var itens = new List<IaItemSugerido>();

        if (raiz.TryGetProperty("itens", out var lista) && lista.ValueKind == JsonValueKind.Array)
        {
            foreach (var no in lista.EnumerateArray())
            {
                if (itens.Count >= MaximoDeItens) break;

                var item = Linha(no, catalogo);
                if (item is not null) itens.Add(item);
            }
        }

        if (itens.Count == 0)
        {
            _log.LogInformation("IA-02 descartada: resposta sem item utilizável.");
            return Fallback(textoDaQueixa, catalogo,
                "A IA não encontrou itens: estas vieram da busca no catálogo.");
        }

        return new IaSugestaoDeItens(itens, Cortar(Texto(raiz, "observacoes"), TamanhoDasObservacoes), false, null);
    }

    /// <summary>Uma linha da resposta; <c>null</c> quando não dá para aproveitar.</summary>
    private static IaItemSugerido? Linha(JsonElement no, IaCatalogo catalogo)
    {
        if (no.ValueKind != JsonValueKind.Object) return null;

        var descricao = Cortar(Texto(no, "descricao"), TamanhoDaDescricao);
        if (descricao is null) return null;

        var tipo = Texto(no, "tipo")?.Trim().ToLowerInvariant() == CatalogKinds.Peca
            ? CatalogKinds.Peca
            : CatalogKinds.Servico;

        var quantidade = no.TryGetProperty("quantidade", out var qn) && qn.TryGetDecimal(out var q) && q > 0m
            ? decimal.Round(q, 2)
            : 1m;

        // AQUI É A VALIDAÇÃO QUE IMPEDE ITEM FANTASMA: o id tem de estar na lista que foi ao prompt.
        Guid? catalogoId = null;
        string? codigo = null;
        decimal? preco = null;
        int? minutos = null;

        if (Guid.TryParse(Texto(no, "catalogoId"), out var id) && catalogo.Achar(id) is { } achado)
        {
            catalogoId = achado.Item.Id;
            codigo = string.IsNullOrWhiteSpace(achado.Item.Codigo) ? null : achado.Item.Codigo;
            // Preço e tempo saem do CATÁLOGO, nunca da resposta (IA.md §5).
            preco = achado.Item.Preco;
            minutos = achado.Item.Minutos;
            tipo = achado.Tipo;
        }

        return new IaItemSugerido(tipo, descricao, catalogoId, codigo, quantidade, preco, minutos,
            UrgenciaDe(Texto(no, "urgencia")),
            Cortar(Texto(no, "justificativa"), TamanhoDaJustificativa));
    }

    // ───────────────────────── Fallback determinístico ─────────────────────────

    /// <summary>
    /// Fallback de IA.md §5: as palavras da queixa (mais os sinônimos de balcão) contra o
    /// <c>SearchText</c> do catálogo, que já está sem acento. Serviços primeiro, peças depois, no
    /// máximo <see cref="MaximoDoFallback"/> linhas.
    /// </summary>
    public static IaSugestaoDeItens Fallback(string textoDaQueixa, IaCatalogo catalogo, string? motivo)
    {
        var termos = IaTermos.Extrair(textoDaQueixa);
        if (termos.Count == 0) return new IaSugestaoDeItens([], null, true, motivo);

        var achados = new List<IaItemSugerido>();

        foreach (var (tipo, fonte) in new[]
                 {
                     (CatalogKinds.Servico, catalogo.Servicos),
                     (CatalogKinds.Peca, catalogo.Pecas),
                 })
        {
            foreach (var item in fonte)
            {
                if (achados.Count >= MaximoDoFallback) break;
                if (!IaTermos.Casa(item.TextoDeBusca, termos)) continue;
                if (achados.Any(a => a.CatalogoId == item.Id)) continue;

                achados.Add(new IaItemSugerido(tipo, item.Nome, item.Id,
                    string.IsNullOrWhiteSpace(item.Codigo) ? null : item.Codigo,
                    1m, item.Preco, item.Minutos, Urgency.Recommended,
                    "Encontrado no catálogo pelas palavras da queixa."));
            }
        }

        return new IaSugestaoDeItens(achados, null, true, motivo);
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>Queixa + diagnóstico: é o texto que alimenta prompt, recorte do catálogo e fallback.</summary>
    public static string TextoDeBusca(IaContextoDaOs ctx) =>
        string.Join(". ", new[] { ctx.Os.CustomerComplaint, ctx.Os.Diagnosis }
            .Where(t => !string.IsNullOrWhiteSpace(t)));

    private static Urgency UrgenciaDe(string? valor) => valor?.Trim().ToLowerInvariant() switch
    {
        "safety" or "seguranca" or "segurança" => Urgency.Safety,
        "optional" or "opcional" => Urgency.Optional,
        _ => Urgency.Recommended,
    };

    private static string? Texto(JsonElement no, string chave) =>
        no.ValueKind == JsonValueKind.Object && no.TryGetProperty(chave, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static string? Cortar(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max].TrimEnd();
    }
}
