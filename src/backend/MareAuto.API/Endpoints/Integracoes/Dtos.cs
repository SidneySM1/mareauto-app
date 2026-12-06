using System.Text.Json.Nodes;
using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Integracoes;

// DTOs do contrato de API §16. `camelCase` sai do System.Text.Json; enums como string.

/// <summary>Linha da lista de cards (<c>GET /api/integracoes</c>).</summary>
public sealed record IntegracaoResumoResponse(
    string Provider,
    string Rotulo,
    bool Enabled,
    IntegrationStatus Status,
    string? StatusDetail,
    DateTime? LastCheckedAt,
    string Hint,
    bool TemSegredo,
    // Disponivel: `true` ou a string "em_breve" (API §16).
    object Disponivel);

/// <summary>Detalhe de um provedor (<c>GET/PUT /api/integracoes/{provider}</c>).</summary>
public sealed record IntegracaoDetalheResponse(
    string Provider,
    string Rotulo,
    string Hint,
    bool Enabled,
    JsonObject Config,
    IReadOnlyDictionary<string, SegredoResponse> Segredos,
    IntegrationStatus Status,
    string? StatusDetail,
    DateTime? LastCheckedAt,
    JsonObject Extras,
    object Disponivel,
    TesteResponse? Teste = null);

/// <summary>O valor do segredo NUNCA sai: só se está configurado e os 4 últimos caracteres.</summary>
public sealed record SegredoResponse(bool Configurado, string? Final4);

public sealed record TesteResponse(bool Ok, string? Detalhe, string? Codigo);

/// <summary>
/// Corpo do <c>PUT</c>. <c>config</c> mescla campo a campo; <c>segredos</c> em branco NÃO apaga
/// (use <c>limparSegredos</c>). Campo ausente = não mexe.
/// </summary>
public sealed record SalvarIntegracaoRequest(
    bool? Enabled,
    JsonObject? Config,
    Dictionary<string, string?>? Segredos,
    List<string>? LimparSegredos);

public sealed record TestarEnvioRequest(string? Numero, string? Texto);

public sealed record TestarEnvioResponse(bool Ok, string? ProviderMessageId, string? Erro, string? Codigo);

public sealed record StatusWhatsAppResponse(string Estado, string? Numero, DateTime VerificadoEm, string Provedor);

public sealed record GrupoResponse(string Id, string Label);

public sealed record TestarIaRequest(string? Prompt);

public sealed record TestarIaResponse(
    bool Ok,
    string Modelo,
    int LatenciaMs,
    int Tokens,
    string? Resposta,
    bool ChaveDeTeste,
    string? Detalhe,
    string? Codigo);

/// <summary>Agregado de <c>AiCallLog</c> por caso de uso (<c>GET /api/integracoes/kyllm/uso</c>).</summary>
public sealed record UsoIaResponse(
    string Periodo,
    DateTime De,
    DateTime Ate,
    int Chamadas,
    int Tokens,
    int Erros,
    int Fallbacks,
    decimal CustoEstimado,
    IReadOnlyList<UsoIaPorCasoResponse> PorCaso);

public sealed record UsoIaPorCasoResponse(
    AiUseCase Caso,
    string Rotulo,
    int Chamadas,
    int Tokens,
    int Erros,
    int Fallbacks,
    int LatenciaMediaMs);

public sealed record WebhookRotacionadoResponse(string WebhookUrl);

public sealed record PixPreviaRequest(decimal? Valor);

public sealed record PixPreviaResponse(string CopiaECola, string QrSvg);
