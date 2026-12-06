using System.Text.Json;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Cliente do KyLLM (IA.md §0; INTEGRACOES §2). <c>POST {BaseUrl}/chat/completions</c> com
/// <c>response_format {type:"json_object"}</c>; <c>max_tokens</c> ausente ou ≥ 2000; retry só em
/// <c>429 limite_gateway</c> e 5xx; 402 → <c>UnavailableUntil=+30 min</c>. Toda falha vira
/// <see cref="KyLlmResult.Fallback"/> — quem chama tem caminho determinístico (IA.md §1).
/// </summary>
public interface IKyLlmClient
{
    /// <summary>Chave gravada e não está em <c>UnavailableUntil</c>. Síncrono (IA.md): lê o cache de configuração.</summary>
    bool IsConfigured(Guid tenantId);

    Task<KyLlmResult> CompleteJsonAsync(
        Guid tenantId,
        AiUseCase useCase,
        string system,
        string user,
        KyLlmOptions opts,
        CancellationToken ct);

    /// <summary>Forma empacotada da mesma chamada, para quem monta a requisição em outro lugar.</summary>
    Task<KyLlmResult> CompleteJsonAsync(Guid tenantId, KyLlmRequest request, CancellationToken ct) =>
        CompleteJsonAsync(tenantId, request.UseCase, request.System, request.User, request.Options, ct);
}

/// <summary>Opções por chamada. <c>Model</c> nulo = <c>modeloPadrao</c> da configuração (kyllm-rapido).</summary>
public sealed record KyLlmOptions(
    string? Model = null,
    double Temperature = 0.4,
    int? MaxTokens = null,
    TimeSpan? Timeout = null);

/// <summary>Requisição completa: caso de uso + prompt de sistema + conteúdo do usuário (JSON de fatos) + opções.</summary>
public sealed record KyLlmRequest(
    AiUseCase UseCase,
    string System,
    string User,
    KyLlmOptions Options);

/// <summary>
/// Resultado. <see cref="Ok"/> com <see cref="Json"/> válido; senão <see cref="ErrorCode"/>
/// (<c>creditos_esgotados</c>, <c>chave_invalida</c>, <c>timeout</c>, <c>json_invalido</c>…) e
/// <see cref="Fallback"/>=true para o chamador usar o caminho sem IA.
/// </summary>
public sealed record KyLlmResult(
    bool Ok,
    JsonDocument? Json,
    string? ErrorCode,
    int PromptTokens,
    int CompletionTokens,
    int DurationMs,
    bool Fallback)
{
    public static KyLlmResult Indisponivel(string errorCode, int durationMs = 0) =>
        new(false, null, errorCode, 0, 0, durationMs, Fallback: true);
}
