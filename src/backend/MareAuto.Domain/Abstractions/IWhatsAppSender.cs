namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Envio de WhatsApp independente de provedor (NOTIFICACOES §7; PLANO §6 decisão 55).
/// v1: única implementação <c>UazapiWhatsAppSender</c> (módulo <c>integracoes</c>) sobre
/// <see cref="IUazapiClient"/>. <c>OutboxWorker</c>, <c>IntegrationHealthWorker</c> e os
/// endpoints de teste dependem só desta interface.
/// </summary>
public interface IWhatsAppSender
{
    Task<SendResult> SendTextAsync(Guid tenantId, string destination, string text, CancellationToken ct);
    Task<SendResult> SendMediaAsync(Guid tenantId, string destination, MediaMessage media, CancellationToken ct);
    Task<WhatsAppStatus> GetStatusAsync(Guid tenantId, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppGroup>> ListGroupsAsync(Guid tenantId, CancellationToken ct);
}

/// <summary>
/// Resultado de um envio. <see cref="Retryable"/> segue NOTIFICACOES §7-e: 429/5xx/rede → true;
/// 4xx (≠ 429) → false (Failed imediato).
/// </summary>
public sealed record SendResult(
    bool Ok,
    string? ProviderMessageId,
    int? StatusCode,
    string? Error,
    bool Retryable)
{
    public static SendResult Sucesso(string? providerMessageId, int statusCode = 200) =>
        new(true, providerMessageId, statusCode, null, false);

    public static SendResult Falha(int? statusCode, string erro, bool retryable) =>
        new(false, null, statusCode, erro, retryable);
}

/// <summary>Mídia para <c>POST /send/media</c>: tipo <c>image|document|video|audio</c>.</summary>
public sealed record MediaMessage(
    string Url,
    string Type,
    string? Caption = null,
    string? FileName = null);

/// <summary>
/// Estado da sessão. <see cref="State"/> ∈ <c>connected|connecting|disconnected|hibernated|unknown</c>;
/// <see cref="Configured"/> falso quando o tenant não tem a integração preenchida.
/// </summary>
public sealed record WhatsAppStatus(
    bool Configured,
    string State,
    string? PairedNumber,
    string? Detail)
{
    public bool Connected => Configured && string.Equals(State, "connected", StringComparison.OrdinalIgnoreCase);

    public static readonly WhatsAppStatus NaoConfigurado = new(false, "unknown", null, "Integração de WhatsApp não configurada.");
}

public sealed record WhatsAppGroup(string Jid, string Name);
