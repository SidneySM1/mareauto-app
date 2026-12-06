using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Ai;

/// <summary>
/// <see cref="IKyLlmClient"/> real (IA.md §0; INTEGRACOES §2; APIS-VERIFICADAS §7).
/// <c>POST {BaseUrl}/chat/completions</c> com <c>Authorization: Bearer</c>, corpo OpenAI.
///
/// Regras que vêm do contrato medido e não podem ser "melhoradas":
/// <list type="bullet">
/// <item><c>max_tokens</c> ausente por padrão; quando enviado, nunca abaixo de 2000 (o raciocínio conta);</item>
/// <item>retry SÓ em <c>429 limite_gateway</c> (2/4/8 s, até 3) e 5xx — 400/401/404 não se repetem;</item>
/// <item><c>402 creditos_esgotados</c> → <c>UnavailableUntil = +30 min</c> + <c>integration.ai_unavailable</c>;</item>
/// <item><c>429 teto_diario</c> → indisponível até a meia-noite de Brasília;</item>
/// <item>chave <c>kyllm_test_…</c> devolve resposta fixa sem sair da máquina (botão Testar sem gastar crédito);</item>
/// <item><c>finish_reason=length</c> com conteúdo vazio → repete 1× dobrando o teto (ou 4000 se estava ausente).</item>
/// </list>
/// Toda falha vira <see cref="KyLlmResult.Fallback"/>: quem chama sempre tem caminho sem IA.
/// </summary>
public sealed class KyLlmClient : IKyLlmClient
{
    public const string HttpClientName = "kyllm";
    public const string PrefixoChaveDeTeste = "kyllm_test_";
    public static readonly TimeSpan TimeoutPadrao = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan JanelaSemCredito = TimeSpan.FromMinutes(30);

    /// <summary>Esperas do retry em <c>429 limite_gateway</c> e 5xx (IA.md §0).</summary>
    public static readonly TimeSpan[] EsperasDeRetry =
        [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8)];

    private readonly IHttpClientFactory _http;
    private readonly IIntegrationSettingsReader _config;
    private readonly IAiCallLogger _logUso;
    private readonly AppDbContext _db;
    private readonly ILogger<KyLlmClient> _log;
    private readonly TimeProvider _tempo;

    public KyLlmClient(IHttpClientFactory http, IIntegrationSettingsReader config, IAiCallLogger logUso,
        AppDbContext db, ILogger<KyLlmClient> log, TimeProvider? tempo = null)
    {
        _http = http;
        _config = config;
        _logUso = logUso;
        _db = db;
        _log = log;
        _tempo = tempo ?? TimeProvider.System;
    }

    public bool IsConfigured(Guid tenantId) => _config.IsConfigured(tenantId, IntegrationProviders.KyLlm);

    public async Task<KyLlmResult> CompleteJsonAsync(Guid tenantId, AiUseCase useCase, string system, string user,
        KyLlmOptions opts, CancellationToken ct)
    {
        var relogio = Stopwatch.StartNew();

        var snap = await _config.GetAsync<KyLlmConfig, KyLlmSecrets>(tenantId, IntegrationProviders.KyLlm, ct);
        if (snap is null || !snap.Enabled || string.IsNullOrWhiteSpace(snap.Secrets.ApiKey))
            return await FalharAsync(tenantId, useCase, opts.Model ?? "kyllm-rapido", "chave_ausente", relogio, ct);

        if (snap.UnavailableUntil is { } ate && ate > _tempo.GetUtcNow().UtcDateTime)
            return await FalharAsync(tenantId, useCase, Modelo(snap.Config, opts), "indisponivel", relogio, ct);

        if (!UsoLigado(snap.Config.Usos, useCase))
            return await FalharAsync(tenantId, useCase, Modelo(snap.Config, opts), "uso_desligado", relogio, ct);

        var modelo = Modelo(snap.Config, opts);

        // Chave de teste: resposta fixa, sem rede e sem crédito (APIS-VERIFICADAS §7).
        if (snap.Secrets.EhChaveDeTeste)
        {
            var fixa = RespostaDeTeste(useCase);
            await _logUso.RegistrarAsync(tenantId, useCase, modelo, AiCallStatus.Ok, 20, 100,
                (int)relogio.ElapsedMilliseconds, ct: ct);
            return new KyLlmResult(true, fixa, null, 20, 100, (int)relogio.ElapsedMilliseconds, Fallback: false);
        }

        var guarda = GuardaDeUrl.Validar(snap.Config.BaseUrlEfetiva);
        if (!guarda.Ok)
            return await FalharAsync(tenantId, useCase, modelo, "url_invalida", relogio, ct);

        return await ChamarComRetryAsync(tenantId, useCase, snap, modelo, system, user, opts, relogio, ct);
    }

    // ───────────────────────── Chamada ─────────────────────────

    private async Task<KyLlmResult> ChamarComRetryAsync(Guid tenantId, AiUseCase useCase,
        IntegrationSnapshot<KyLlmConfig, KyLlmSecrets> snap, string modelo,
        string system, string user, KyLlmOptions opts, Stopwatch relogio, CancellationToken ct)
    {
        var maxTokens = NormalizarMaxTokens(opts.MaxTokens);
        var dobrouUmaVez = false;

        for (var tentativa = 0; ; tentativa++)
        {
            var r = await UmaChamadaAsync(snap, modelo, system, user, opts, maxTokens, ct);

            if (r.Ok)
            {
                // finish_reason=length com conteúdo vazio: repete 1× com o dobro (ou 4000).
                if (r.CortadoSemConteudo && !dobrouUmaVez)
                {
                    dobrouUmaVez = true;
                    maxTokens = maxTokens is null ? 4000 : Math.Max(2000, maxTokens.Value * 2);
                    continue;
                }

                if (r.Json is null)
                {
                    await RegistrarAsync(tenantId, useCase, modelo, AiCallStatus.Fallback, r, relogio, "json_invalido", ct);
                    return new KyLlmResult(false, null, "json_invalido", r.PromptTokens, r.CompletionTokens,
                        (int)relogio.ElapsedMilliseconds, Fallback: true);
                }

                await RegistrarAsync(tenantId, useCase, modelo, AiCallStatus.Ok, r, relogio, null, ct);
                return new KyLlmResult(true, r.Json, null, r.PromptTokens, r.CompletionTokens,
                    (int)relogio.ElapsedMilliseconds, Fallback: false);
            }

            // Falhas que mudam o estado da integração.
            await TratarFalhaDeEstadoAsync(tenantId, r.StatusCode, r.ErrorCode, ct);

            var podeRepetir = Repetivel(r.StatusCode, r.ErrorCode) && tentativa < EsperasDeRetry.Length - 1;
            if (!podeRepetir)
            {
                await RegistrarAsync(tenantId, useCase, modelo, AiCallStatus.Error, r, relogio, r.ErrorCode, ct);
                return new KyLlmResult(false, null, r.ErrorCode, r.PromptTokens, r.CompletionTokens,
                    (int)relogio.ElapsedMilliseconds, Fallback: true);
            }

            try { await Task.Delay(EsperasDeRetry[tentativa], _tempo, ct); }
            catch (OperationCanceledException) { throw; }
        }
    }

    /// <summary>Resultado cru de UMA chamada HTTP, antes das decisões de retry. Público para os testes do parser.</summary>
    public sealed record Resposta(
        bool Ok,
        JsonDocument? Json,
        string? ErrorCode,
        int? StatusCode,
        int PromptTokens,
        int CompletionTokens,
        bool CortadoSemConteudo);

    private async Task<Resposta> UmaChamadaAsync(IntegrationSnapshot<KyLlmConfig, KyLlmSecrets> snap, string modelo,
        string system, string user, KyLlmOptions opts, int? maxTokens, CancellationToken ct)
    {
        var baseUrl = snap.Config.BaseUrlEfetiva.TrimEnd('/');
        var corpo = new Dictionary<string, object?>
        {
            ["model"] = modelo,
            ["messages"] = new object[]
            {
                new { role = "system", content = system },
                new { role = "user", content = user },
            },
            ["temperature"] = opts.Temperature,
            ["response_format"] = new { type = "json_object" },
        };
        if (maxTokens is not null) corpo["max_tokens"] = maxTokens.Value;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(opts.Timeout ?? TimeoutPadrao);

        var cliente = _http.CreateClient(HttpClientName);
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/chat/completions")
        {
            Content = JsonContent.Create(corpo),
        };
        req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {snap.Secrets.ApiKey!.Trim()}");

        string texto;
        int status;
        try
        {
            using var resp = await cliente.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token);
            status = (int)resp.StatusCode;
            texto = await resp.Content.ReadAsStringAsync(cts.Token);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new Resposta(false, null, "timeout", null, 0, 0, false);
        }
        catch (HttpRequestException ex)
        {
            _log.LogWarning(ex, "Falha de rede ao chamar o KyLLM.");
            return new Resposta(false, null, "rede", null, 0, 0, false);
        }

        if (status is < 200 or >= 300)
            return new Resposta(false, null, CodigoDeErro(texto, status), status, 0, 0, false);

        return LerResposta(texto);
    }

    /// <summary>
    /// Lê <c>choices[0].message.content</c> (string com JSON quando <c>response_format</c> é json_object),
    /// tolerando cercas ```json. <c>usage</c> alimenta o painel; nada do conteúdo é logado.
    /// </summary>
    public static Resposta LerResposta(string texto)
    {
        JsonDocument envelope;
        try { envelope = JsonDocument.Parse(texto); }
        catch (JsonException) { return new Resposta(false, null, "json_invalido", 200, 0, 0, false); }

        using (envelope)
        {
            var raiz = envelope.RootElement;
            var (prompt, completion) = LerUso(raiz);

            if (!raiz.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
                return new Resposta(false, null, "resposta_vazia", 200, prompt, completion, false);

            var escolha = choices[0];
            var finish = escolha.TryGetProperty("finish_reason", out var f) ? f.GetString() : null;
            var conteudo = escolha.TryGetProperty("message", out var msg) && msg.TryGetProperty("content", out var c)
                ? c.GetString()
                : null;

            var vazio = string.IsNullOrWhiteSpace(conteudo);
            if (vazio && string.Equals(finish, "length", StringComparison.OrdinalIgnoreCase))
                return new Resposta(true, null, null, 200, prompt, completion, CortadoSemConteudo: true);

            if (vazio) return new Resposta(false, null, "resposta_vazia", 200, prompt, completion, false);

            var json = TentarJson(conteudo!);
            return new Resposta(true, json, json is null ? "json_invalido" : null, 200, prompt, completion, false);
        }
    }

    /// <summary>Remove cercas de markdown e tenta parsear; <c>null</c> quando o modelo não devolveu JSON.</summary>
    public static JsonDocument? TentarJson(string conteudo)
    {
        var limpo = conteudo.Trim();
        if (limpo.StartsWith("```", StringComparison.Ordinal))
        {
            var primeiraQuebra = limpo.IndexOf('\n');
            if (primeiraQuebra > 0) limpo = limpo[(primeiraQuebra + 1)..];
            var fim = limpo.LastIndexOf("```", StringComparison.Ordinal);
            if (fim >= 0) limpo = limpo[..fim];
            limpo = limpo.Trim();
        }

        try { return JsonDocument.Parse(limpo); }
        catch (JsonException) { return null; }
    }

    private static (int Prompt, int Completion) LerUso(JsonElement raiz)
    {
        if (!raiz.TryGetProperty("usage", out var uso) || uso.ValueKind != JsonValueKind.Object) return (0, 0);
        var p = uso.TryGetProperty("prompt_tokens", out var a) && a.TryGetInt32(out var pv) ? pv : 0;
        var c = uso.TryGetProperty("completion_tokens", out var b) && b.TryGetInt32(out var cv) ? cv : 0;
        return (p, c);
    }

    /// <summary><c>{"error":{"code":"creditos_esgotados"}}</c>; sem código, deriva do HTTP.</summary>
    public static string CodigoDeErro(string? corpo, int status)
    {
        if (!string.IsNullOrWhiteSpace(corpo))
        {
            try
            {
                using var doc = JsonDocument.Parse(corpo);
                if (doc.RootElement.TryGetProperty("error", out var erro))
                {
                    var code = erro.ValueKind == JsonValueKind.Object && erro.TryGetProperty("code", out var c)
                        ? c.GetString()
                        : null;
                    if (!string.IsNullOrWhiteSpace(code)) return code!;
                }
            }
            catch (JsonException) { /* corpo não-JSON: cai no mapa por status */ }
        }

        return status switch
        {
            400 => "requisicao_recusada",
            401 => "chave_invalida",
            402 => "creditos_esgotados",
            404 => "rota_inexistente",
            429 => "limite_gateway",
            >= 500 => "provedor_indisponivel",
            _ => "erro_desconhecido",
        };
    }

    /// <summary>Retry só em <c>429 limite_gateway</c> e 5xx (IA.md §0). <c>teto_diario</c> não se repete.</summary>
    public static bool Repetivel(int? status, string? errorCode)
    {
        if (string.Equals(errorCode, "teto_diario", StringComparison.Ordinal)) return false;
        if (errorCode is "rede" or "timeout") return true;
        if (status is null) return false;
        if (status == 429) return string.Equals(errorCode, "limite_gateway", StringComparison.Ordinal);
        return status >= 500;
    }

    /// <summary>Teto mínimo de 2000 quando informado (IA.md §0); <c>null</c> continua ausente do corpo.</summary>
    public static int? NormalizarMaxTokens(int? pedido) =>
        pedido is null ? null : Math.Max(2000, pedido.Value);

    public static string Modelo(KyLlmConfig cfg, KyLlmOptions opts) =>
        !string.IsNullOrWhiteSpace(opts.Model) ? opts.Model!
        : !string.IsNullOrWhiteSpace(cfg.ModeloPadrao) ? cfg.ModeloPadrao
        : "kyllm-rapido";

    /// <summary>Toggle por caso de uso (IA.md §0): desligado = fallback direto, sem chamada.</summary>
    public static bool UsoLigado(KyLlmUsos usos, AiUseCase uso) => uso switch
    {
        AiUseCase.Radar or AiUseCase.RadarRegenerate => usos.Radar,
        AiUseCase.Diagnosis => usos.Diagnostico,
        AiUseCase.QuoteSuggest => usos.Orcamento,
        AiUseCase.MessageDraft => usos.Mensagens,
        AiUseCase.SurveyClassify => usos.Pesquisa,
        AiUseCase.MaintenanceSchedule => usos.Plano,
        AiUseCase.Test => true,
        _ => true,
    };

    /// <summary>Resposta fixa da chave de teste: JSON mínimo que serve ao botão Testar e aos testes.</summary>
    public static JsonDocument RespostaDeTeste(AiUseCase useCase) =>
        JsonDocument.Parse($$"""
            {"ok":true,"chaveDeTeste":true,"uso":"{{useCase}}","mensagem":"Resposta fixa da chave de teste (nenhum crédito consumido)."}
            """);

    // ───────────────────────── Estado da integração ─────────────────────────

    /// <summary>
    /// 402 → indisponível por 30 min; 429 <c>teto_diario</c> → até a meia-noite de Brasília;
    /// 401 → <c>Status=Error</c> ("chave inválida"). Em todos publica <c>integration.ai_unavailable</c>
    /// respeitando o dedupe de 6 h gravado em <c>LastAlertAt</c> (NOTIFICACOES §3).
    /// </summary>
    private async Task TratarFalhaDeEstadoAsync(Guid tenantId, int? status, string? errorCode, CancellationToken ct)
    {
        var agora = _tempo.GetUtcNow().UtcDateTime;
        DateTime? indisponivelAte = null;
        string? motivo = null;

        if (errorCode == "creditos_esgotados" || status == 402)
        {
            indisponivelAte = agora.Add(JanelaSemCredito);
            motivo = "Créditos de IA esgotados.";
        }
        else if (errorCode == "teto_diario")
        {
            indisponivelAte = ProximaMeiaNoiteDeBrasilia(agora);
            motivo = "Teto diário de uso de IA atingido.";
        }
        else if (errorCode == "chave_invalida" || status == 401)
        {
            motivo = "Chave de IA inválida. Gere outra e salve de novo.";
        }
        else if (errorCode == "rota_inexistente" || status == 404)
        {
            motivo = "A URL base da IA está errada (rota inexistente).";
        }

        if (motivo is null) return;

        var linha = await _db.IntegrationSettings.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Provider == IntegrationProviders.KyLlm, ct);
        if (linha is null) return;

        linha.Status = IntegrationStatus.Error;
        linha.StatusDetail = motivo;
        linha.LastCheckedAt = agora;
        if (indisponivelAte is not null) linha.UnavailableUntil = indisponivelAte;

        // Dedupe de 6 h: um lote do Radar com 20 falhas não gera 20 avisos.
        var podeAvisar = linha.LastAlertAt is null || agora - linha.LastAlertAt.Value >= TimeSpan.FromHours(6);
        if (podeAvisar)
        {
            linha.LastAlertAt = agora;
            _db.AddEvent(new IntegrationAiUnavailableEvent(tenantId, linha.Id, motivo, indisponivelAte));
        }

        await _db.SaveChangesAsync(ct);
        _config.Invalidate(tenantId, IntegrationProviders.KyLlm);
    }

    /// <summary>Meia-noite seguinte no fuso de Brasília, em UTC (IA.md §0, <c>429 teto_diario</c>).</summary>
    public static DateTime ProximaMeiaNoiteDeBrasilia(DateTime agoraUtc)
    {
        var fuso = Common.FusoHorario.Obter("America/Sao_Paulo");
        var local = TimeZoneInfo.ConvertTimeFromUtc(agoraUtc, fuso);
        var meiaNoite = local.Date.AddDays(1);
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(meiaNoite, DateTimeKind.Unspecified), fuso);
    }

    // ───────────────────────── Log de uso ─────────────────────────

    private async Task<KyLlmResult> FalharAsync(Guid tenantId, AiUseCase useCase, string modelo, string codigo,
        Stopwatch relogio, CancellationToken ct)
    {
        await _logUso.RegistrarAsync(tenantId, useCase, modelo, AiCallStatus.Fallback, 0, 0,
            (int)relogio.ElapsedMilliseconds, codigo, ct: ct);
        return KyLlmResult.Indisponivel(codigo, (int)relogio.ElapsedMilliseconds);
    }

    private Task RegistrarAsync(Guid tenantId, AiUseCase useCase, string modelo, AiCallStatus status,
        Resposta r, Stopwatch relogio, string? codigo, CancellationToken ct) =>
        _logUso.RegistrarAsync(tenantId, useCase, modelo, status, r.PromptTokens, r.CompletionTokens,
            (int)relogio.ElapsedMilliseconds, codigo, ct: ct);
}
