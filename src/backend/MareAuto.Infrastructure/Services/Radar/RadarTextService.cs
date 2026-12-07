using System.Globalization;
using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Ai;
using MareAuto.Infrastructure.Services.Integrations;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Radar;

/// <summary>
/// O texto da sugestão (IA-R1, IA.md §2) e a regeneração da mensagem no Match (IA-R2, §3).
///
/// A regra que manda aqui: <b>a IA só REDIGE</b>. Faixa, elegibilidade, pontuação e evidência já
/// estão decididas pelas regras quando esta classe é chamada; se o KyLLM responder qualquer coisa
/// fora do contrato, o texto cai no <see cref="RadarFallbackTexts"/> e a sugestão segue viva com
/// <c>AiFallback=true</c> (RAD-02).
///
/// Validações de IA.md §2, todas motivadas por algo que dá errado de verdade numa oficina:
/// <list type="bullet">
///   <item><b>sem URL</b> — link em mensagem de marketing cheira a golpe e derruba a reputação do número;</item>
///   <item><b>sem "R$"</b> — preço fechado sem o carro na rampa é promessa que a oficina não pode cumprir;</item>
///   <item><b>no máximo 2 emojis</b> — a oficina é simpática, não é uma marca de refrigerante;</item>
///   <item><b>≤ 400 caracteres</b> e com o primeiro nome do cliente — mensagem longa e impessoal não é lida;</item>
///   <item><b>ids só da lista enviada</b> — id inventado viraria item fantasma no orçamento.</item>
/// </list>
/// </summary>
public sealed class RadarTextService
{
    /// <summary>Teto da headline pedido à IA (IA.md §2) — a coluna aceita 120.</summary>
    public const int TamanhoDaHeadline = 90;

    /// <summary>
    /// Emojis permitidos na mensagem ao cliente. Dois: um no começo e um no fim deixam o recado com
    /// cara de gente, e o terceiro já é promoção de refrigerante — o cliente não pediu essa mensagem.
    /// </summary>
    public const int MaximoDeEmojis = 2;

    /// <summary>Teto do corpo técnico.</summary>
    public const int TamanhoDoBody = 600;

    /// <summary>Tons aceitos pelo IA-R2 (API §14 <c>/regenerar</c>).</summary>
    public static readonly string[] Tons = ["curto", "caloroso", "direto"];

    /// <summary>Timeout do lote em segundo plano (IA.md §0).</summary>
    public static readonly TimeSpan TimeoutDoLote = TimeSpan.FromSeconds(30);

    /// <summary>Timeout dos usos interativos (o Match espera uma pessoa olhando a tela).</summary>
    public static readonly TimeSpan TimeoutInterativo = TimeSpan.FromSeconds(20);

    /// <summary>Intervalo entre chamadas do lote (IA.md §0: em série, 1 s — limite do workspace).</summary>
    public static readonly TimeSpan IntervaloDoLote = TimeSpan.FromSeconds(1);

    private readonly IKyLlmClient _ia;
    private readonly RadarFactsBuilder _fatos;
    private readonly IIntegrationSettingsReader _config;
    private readonly ILogger<RadarTextService> _logger;

    public RadarTextService(IKyLlmClient ia, RadarFactsBuilder fatos, IIntegrationSettingsReader config,
        ILogger<RadarTextService> logger)
    {
        _ia = ia;
        _fatos = fatos;
        _config = config;
        _logger = logger;
    }

    /// <summary>A IA está disponível para este tenant (chave gravada e fora de <c>UnavailableUntil</c>)?</summary>
    public bool IaDisponivel(Guid tenantId) => _ia.IsConfigured(tenantId);

    /// <summary>
    /// Modelo configurado no tenant, só para gravar em <c>RadarSuggestion.AiModel</c>.
    /// <c>KyLlmResult</c> não devolve o modelo (o cliente já o conhece e já o registra em
    /// <c>AiCallLog</c>), então quem quer mostrar "escrito pelo kyllm-rapido" no cartão lê daqui.
    /// </summary>
    public async Task<string?> ModeloAsync(Guid tenantId, CancellationToken ct)
    {
        var snap = await _config.GetAsync<KyLlmConfig, KyLlmSecrets>(tenantId, IntegrationProviders.KyLlm, ct);
        return snap is null ? null : KyLlmClient.Modelo(snap.Config, new KyLlmOptions());
    }

    /// <summary>
    /// Prompt de sistema LITERAL de IA.md §2, com o nome da oficina interpolado. Fica aqui como
    /// constante de código (e não no banco) porque é contrato: mudar o prompt muda o formato da
    /// resposta, e o validador abaixo é escrito contra ESTE texto.
    /// </summary>
    public static string PromptDeSistema(string nomeDaOficina) =>
        $"""
        Você é o assistente de uma oficina mecânica brasileira chamada {nomeDaOficina}. Você recebe FATOS já verificados sobre UM veículo de um cliente e sinais detectados pelo sistema. Sua tarefa é só REDIGIR, em português do Brasil:
        1) "headline": até 90 caracteres, no formato "<modelo> <ano> de <primeiro nome>: <o que está na hora, em poucas palavras>". Exemplo: "Civic 2008 de Sidney: hora do óleo e sem registro da correia de acessórios".
        2) "body": 2 a 3 frases técnicas para o mecânico, citando os fatos (datas, km) e o que inspecionar. Se o km for estimado, escreva "cerca de".
        3) "messagePreview": mensagem de WhatsApp para o cliente, até 400 caracteres, cordial e direta, primeira pessoa do plural, começando com "Oi <primeiro nome>, aqui é da <oficina>.", citando o veículo e no máximo 2 pontos em linguagem simples, terminando com uma pergunta curta para agendar. Tom caloroso e simpático, de quem conhece o cliente, com UM ou DOIS emojis bem colocados (nunca mais que isso). Sem preço, sem link, sem jargão sem explicação.
        4) "suggestedServiceIds": ids escolhidos SOMENTE da lista "servicosDisponiveis" (pode ser vazia).
        Regras: use apenas os fatos recebidos; nunca invente serviço, data, km, defeito ou preço; se algo está como "sem registro", diga exatamente "não temos registro de ..."; não cite prioridade nem urgência médica; não mencione o nome do sistema. Responda APENAS com um objeto JSON válido com as chaves headline, body, messagePreview, suggestedServiceIds.
        """;

    /// <summary>
    /// Texto da sugestão. Cai no fallback — sem erro para quem chamou — quando a IA está desligada,
    /// indisponível, o cliente não é "enviável" (não se gasta IA nem se manda dado de quem não vai
    /// receber mensagem) ou a resposta não passa na validação.
    /// </summary>
    public async Task<RadarTexto> GerarAsync(RadarCandidato candidato, Guid tenantId, string nomeDaOficina,
        bool usarIa, CancellationToken ct)
    {
        var fallback = Fallback(candidato, nomeDaOficina);

        if (!usarIa || !candidato.Contexto.Enviavel || !_ia.IsConfigured(tenantId))
            return fallback;

        var user = _fatos.Montar(candidato, nomeDaOficina);
        var resultado = await _ia.CompleteJsonAsync(
            tenantId, AiUseCase.Radar, PromptDeSistema(nomeDaOficina), user,
            new KyLlmOptions(Timeout: TimeoutDoLote), ct);

        // O AiCallLog NÃO é gravado aqui: o KyLlmClient já registra toda chamada (sucesso, erro e
        // fallback), com modelo, tokens e duração. Registrar de novo dobraria a estatística de uso.
        return Interpretar(resultado, candidato, nomeDaOficina, fallback);
    }

    /// <summary>
    /// IA-R2: reescreve SÓ a mensagem do cliente, com outro tom. Falha mantém o texto atual — a
    /// tela mostra "Não deu para regenerar agora" e a pessoa segue com o que já tinha, em vez de
    /// perder a edição.
    /// </summary>
    public async Task<RadarRegeneracao> RegenerarAsync(RadarCandidato candidato, Guid tenantId, string nomeDaOficina,
        string tom, string mensagemAtual, Guid? sugestaoId, CancellationToken ct)
    {
        if (!_ia.IsConfigured(tenantId))
            return new RadarRegeneracao(false, mensagemAtual, "ia_indisponivel");

        var tomValido = Tons.Contains(tom, StringComparer.OrdinalIgnoreCase) ? tom.ToLowerInvariant() : Tons[0];
        var user = _fatos.MontarRegeneracao(candidato, nomeDaOficina, tomValido, mensagemAtual);

        var resultado = await _ia.CompleteJsonAsync(
            tenantId, AiUseCase.RadarRegenerate, PromptDeSistema(nomeDaOficina), user,
            new KyLlmOptions(Timeout: TimeoutInterativo), ct);

        var nova = resultado.Ok && resultado.Json is not null
            ? Texto(resultado.Json.RootElement, "messagePreview")
            : null;

        var valido = nova is not null
            && MensagemValida(nova, RadarFormato.PrimeiroNome(candidato.Contexto.Cliente.Name), out _);

        if (!valido)
        {
            _logger.LogInformation("IA-R2 descartada para a sugestão {Sugestao}: {Erro}", sugestaoId, resultado.ErrorCode ?? "resposta_invalida");
            return new RadarRegeneracao(false, mensagemAtual, resultado.ErrorCode ?? "resposta_invalida");
        }

        return new RadarRegeneracao(true, nova!.Trim(), null);
    }

    /// <summary>Texto determinístico, sempre disponível (<c>AiFallback=true</c>).</summary>
    public static RadarTexto Fallback(RadarCandidato candidato, string nomeDaOficina) =>
        new(
            RadarFallbackTexts.Headline(candidato.Contexto, candidato.Sinais),
            RadarFallbackTexts.Body(candidato.Contexto, candidato.Sinais),
            RadarFallbackTexts.MessagePreview(candidato.Contexto, candidato.Sinais, nomeDaOficina),
            // Sem IA, os serviços sugeridos são os que as REGRAS já ligaram aos tipos dos sinais.
            candidato.ServicosSugeridos.Select(s => s.Id).ToArray(),
            Fallback: true,
            Modelo: null,
            Tokens: null);

    /// <summary>
    /// Lê e valida a resposta; qualquer violação devolve o fallback recebido. Público porque é O
    /// validador — a parte que os testes de IA.md §10 exercitam resposta por resposta, sem rede.
    /// </summary>
    public RadarTexto Interpretar(KyLlmResult resultado, RadarCandidato candidato, string nomeDaOficina,
        RadarTexto fallback)
    {
        if (!resultado.Ok || resultado.Json is null) return fallback;

        var raiz = resultado.Json.RootElement;
        var headline = Texto(raiz, "headline");
        var body = Texto(raiz, "body");
        var mensagem = Texto(raiz, "messagePreview");
        var primeiroNome = RadarFormato.PrimeiroNome(candidato.Contexto.Cliente.Name);

        if (string.IsNullOrWhiteSpace(headline) || headline.Length > TamanhoDaHeadline)
        {
            _logger.LogInformation("IA-R1 descartada: headline inválida ({Tamanho} caracteres).", headline?.Length ?? 0);
            return fallback;
        }

        if (!MensagemValida(mensagem, primeiroNome, out var motivo))
        {
            _logger.LogInformation("IA-R1 descartada: mensagem inválida ({Motivo}).", motivo);
            return fallback;
        }

        // Corpo fraco não invalida o texto: a headline e a mensagem são o que a tela mostra
        // primeiro, e o corpo do fallback já é bom o bastante para o mecânico.
        var corpo = string.IsNullOrWhiteSpace(body) ? fallback.Body : body;
        if (corpo.Length > TamanhoDoBody) corpo = corpo[..TamanhoDoBody].TrimEnd();

        // "cerca de" obrigatório quando o km é projeção (IA.md §2, pós-processamento): se o modelo
        // esqueceu, o sistema acrescenta em vez de descartar um texto bom.
        if (candidato.Contexto.KmEstimado && candidato.Contexto.KmProjetado is { } km
            && !corpo.Contains("cerca de", StringComparison.OrdinalIgnoreCase))
            corpo = $"{corpo} Km projetado: cerca de {RadarFormato.KmAproximado(km)}.";

        // Ids fora da lista são REMOVIDOS, não invalidam o texto (IA.md §2).
        var permitidos = candidato.ServicosSugeridos.Select(s => s.Id).ToHashSet();
        var ids = Ids(raiz, "suggestedServiceIds").Where(permitidos.Contains).Distinct().ToArray();
        if (ids.Length == 0) ids = fallback.ServicoIds;

        return new RadarTexto(
            headline.Trim(),
            corpo.Trim(),
            mensagem!.Trim(),
            ids,
            Fallback: false,
            // O modelo não vem na resposta (o KyLlmClient o conhece e já o gravou em AiCallLog):
            // quem persiste a sugestão preenche AiModel com RadarTextService.ModeloAsync.
            Modelo: null,
            Tokens: resultado.PromptTokens + resultado.CompletionTokens);
    }

    /// <summary>
    /// Validação da mensagem ao cliente (IA.md §2): tamanho, sem URL, sem "R$", no máximo 2 emojis
    /// e com o primeiro nome do cliente.
    /// </summary>
    public static bool MensagemValida(string? mensagem, string primeiroNome, out string motivo)
    {
        motivo = string.Empty;
        if (string.IsNullOrWhiteSpace(mensagem)) { motivo = "vazia"; return false; }

        var texto = mensagem.Trim();

        if (texto.Length > RadarSuggestion.TamanhoMessagePreview) { motivo = "comprimento"; return false; }
        if (TemUrl(texto)) { motivo = "url"; return false; }
        if (TemPreco(texto)) { motivo = "preco"; return false; }
        if (ContarEmojis(texto) > MaximoDeEmojis) { motivo = "emoji"; return false; }

        if (!string.IsNullOrWhiteSpace(primeiroNome) && primeiroNome != "você"
            && !texto.Contains(primeiroNome, StringComparison.OrdinalIgnoreCase))
        {
            motivo = "sem_nome";
            return false;
        }

        return true;
    }

    /// <summary>"http", "www." ou domínio escrito à mão (<c>oficina.com.br</c>, <c>bit.ly/x</c>).</summary>
    public static bool TemUrl(string texto) =>
        texto.Contains("http", StringComparison.OrdinalIgnoreCase)
        || texto.Contains("www.", StringComparison.OrdinalIgnoreCase)
        || System.Text.RegularExpressions.Regex.IsMatch(
            texto, @"\b[a-z0-9-]+\.(com|br|net|org|io|me|ly|app|site)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase,
            TimeSpan.FromMilliseconds(200));

    /// <summary>"R$", "reais" ou número com vírgula de centavos — preço não vai em sugestão.</summary>
    public static bool TemPreco(string texto) =>
        texto.Contains("R$", StringComparison.OrdinalIgnoreCase)
        || texto.Contains(" reais", StringComparison.OrdinalIgnoreCase)
        || System.Text.RegularExpressions.Regex.IsMatch(
            texto, @"\d+,\d{2}\b", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromMilliseconds(200));

    /// <summary>
    /// Conta emojis de verdade: pictogramas, emoticons, transporte, símbolos e bandeiras — e NÃO
    /// conta acento, "ç" nem pontuação (que em pt-BR aparecem em toda frase e invalidariam tudo).
    /// </summary>
    public static int ContarEmojis(string texto)
    {
        var total = 0;
        foreach (var rune in texto.EnumerateRunes())
        {
            var v = rune.Value;
            var emoji =
                (v >= 0x1F300 && v <= 0x1FAFF) ||   // pictogramas, emoticons estendidos, símbolos
                (v >= 0x1F000 && v <= 0x1F2FF) ||   // mahjong, cartas, letras cercadas
                (v >= 0x2600 && v <= 0x27BF) ||     // símbolos diversos e dingbats (☀ ✅ ➡)
                v == 0x2B50 || v == 0x2B55 ||       // ⭐ ⭕
                (v >= 0x1F1E6 && v <= 0x1F1FF);     // bandeiras

            // Modificadores (tom de pele, variação, ZWJ) não contam como um emoji a mais: "👍🏽" é um.
            var modificador = v == 0xFE0F || v == 0x200D || (v >= 0x1F3FB && v <= 0x1F3FF);

            if (emoji && !modificador) total++;
        }
        return total;
    }

    private static string? Texto(JsonElement raiz, string chave) =>
        raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty(chave, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static IEnumerable<Guid> Ids(JsonElement raiz, string chave)
    {
        if (raiz.ValueKind != JsonValueKind.Object || !raiz.TryGetProperty(chave, out var array) || array.ValueKind != JsonValueKind.Array)
            yield break;

        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && Guid.TryParse(item.GetString(), CultureInfo.InvariantCulture, out var id))
                yield return id;
        }
    }
}

/// <summary>Texto pronto de uma sugestão (da IA ou do fallback).</summary>
/// <param name="Headline">Título do cartão.</param>
/// <param name="Body">2–3 frases para o mecânico.</param>
/// <param name="MessagePreview">Mensagem ao cliente, sem o rodapé de opt-out.</param>
/// <param name="ServicoIds">Serviços do catálogo propostos (só ids da lista enviada).</param>
/// <param name="Fallback">Verdadeiro quando não houve IA válida (chip "Sugestão automática").</param>
/// <param name="Modelo">Modelo do KyLLM que respondeu.</param>
/// <param name="Tokens">Tokens gastos (prompt + resposta).</param>
public sealed record RadarTexto(
    string Headline,
    string Body,
    string MessagePreview,
    Guid[] ServicoIds,
    bool Fallback,
    string? Modelo,
    int? Tokens);

/// <summary>Resultado do IA-R2: <paramref name="Ok"/> falso mantém o texto anterior.</summary>
public sealed record RadarRegeneracao(bool Ok, string Mensagem, string? ErrorCode);
