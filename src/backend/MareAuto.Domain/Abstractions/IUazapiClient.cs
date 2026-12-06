namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Cliente HTTP da uazapi (INTEGRACOES §1). Header <c>token</c> em todas as chamadas; parser
/// tolerante. Config por tenant em <c>IntegrationSetting(Provider="uazapi")</c>. Nada fora de
/// <c>Services.Uazapi</c> referencia esta interface — o resto do sistema usa <see cref="IWhatsAppSender"/>.
/// </summary>
public interface IUazapiClient
{
    /// <summary>Tem <c>baseUrl</c> e <c>token</c> gravados para o tenant.</summary>
    bool IsConfigured(Guid tenantId);

    /// <summary><c>POST /send/text {number,text}</c>. <paramref name="number"/> só dígitos com DDI ou JID de grupo.</summary>
    Task<UazapiSendResponse> SendTextAsync(Guid tenantId, string number, string text, CancellationToken ct);

    /// <summary><c>POST /send/media {number,type,file,text,docName}</c>.</summary>
    Task<UazapiSendResponse> SendMediaAsync(Guid tenantId, string number, MediaMessage media, CancellationToken ct);

    /// <summary><c>GET /instance/status</c> com a configuração gravada do tenant.</summary>
    Task<UazapiInstanceStatus> GetInstanceStatusAsync(Guid tenantId, CancellationToken ct);

    /// <summary><c>GET /instance/status</c> com valores ainda não gravados (botão Testar / PUT da integração).</summary>
    Task<UazapiInstanceStatus> GetInstanceStatusAsync(string baseUrl, string token, CancellationToken ct);

    /// <summary><c>POST /group/list {limit:200, offset:0, noParticipants:true}</c>.</summary>
    Task<IReadOnlyList<WhatsAppGroup>> ListGroupsAsync(Guid tenantId, CancellationToken ct);
}

/// <summary>Resposta de envio: primeira chave <c>id|messageid|key.id</c> encontrada no JSON.</summary>
public sealed record UazapiSendResponse(string? MessageId, string? Status, int HttpStatus);

/// <summary>
/// Estado da instância: <see cref="State"/> em <c>connected|connecting|disconnected|hibernated|unknown</c>;
/// <see cref="PairedNumber"/> só dígitos (10–15) extraído de <c>owner|jid|wid|phone|number</c>.
/// </summary>
public sealed record UazapiInstanceStatus(string State, string? PairedNumber, string? RawSummary)
{
    public bool Connected => string.Equals(State, "connected", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Falha HTTP da uazapi com status e corpo cortado em 400 chars (INTEGRACOES §1).
/// 401 = token inválido (não é da instância); outros 4xx não repetem; 5xx/rede o worker repete.
/// </summary>
public sealed class UazapiException : Exception
{
    public UazapiException(int? statusCode, string? body, string message, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
        Body = body is { Length: > 400 } ? body[..400] : body;
    }

    public int? StatusCode { get; }
    public string? Body { get; }

    /// <summary>Verdadeiro para 429, 5xx, timeout e falha de rede.</summary>
    public bool Retryable => StatusCode is null || StatusCode == 429 || StatusCode >= 500;
}
