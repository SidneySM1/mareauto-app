using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Integrations;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Uazapi;

/// <summary>
/// Única implementação de <see cref="IWhatsAppSender"/> na v1 (PLANO §6 decisão 55; INTEGRACOES §1).
/// Traduz o <see cref="IUazapiClient"/> para o contrato neutro que o <c>OutboxWorker</c>, o
/// <c>IntegrationHealthWorker</c>, o Radar e os endpoints de teste conhecem — por isso a uazapi
/// não aparece em nenhum outro lugar do sistema, e trocar de provedor é escrever outra classe
/// com outro <c>IntegrationSetting.Provider</c>.
///
/// Mapa de erro (NOTIFICACOES §7-e): 2xx → Sent; 429/5xx/rede/timeout → <see cref="SendResult.Retryable"/>;
/// 4xx (≠ 429) → falha definitiva, sem repetir. O estado da sessão tem cache de 60 s porque o
/// worker consulta antes de cada lote.
/// </summary>
public sealed class UazapiWhatsAppSender : IWhatsAppSender
{
    public static readonly TimeSpan ValidadeDoStatus = TimeSpan.FromSeconds(60);

    private readonly IUazapiClient _uazapi;
    private readonly IMemoryCache _cache;
    private readonly ILogger<UazapiWhatsAppSender> _log;

    public UazapiWhatsAppSender(IUazapiClient uazapi, IMemoryCache cache, ILogger<UazapiWhatsAppSender> log)
    {
        _uazapi = uazapi;
        _cache = cache;
        _log = log;
    }

    public string Provedor => IntegrationProviders.Uazapi;

    /// <summary>
    /// A uazapi FALA COM GRUPO, e é por isso que ela continua no sistema depois da Meta entrar:
    /// a Cloud API não tem envio para grupo, nem vai ter. O aviso da equipe no grupo da oficina
    /// depende daqui.
    /// </summary>
    public bool AtendeGrupo => true;

    public Task<SendResult> SendTextAsync(Guid tenantId, string destination, string text, CancellationToken ct) =>
        ExecutarAsync(tenantId, () => _uazapi.SendTextAsync(tenantId, destination, text, ct));

    /// <summary>
    /// Sessão não conhece template: manda o corpo já renderizado, que é exatamente o que este
    /// provedor sempre fez. Com mídia, manda a mídia com o corpo de legenda.
    /// </summary>
    public Task<SendResult> SendTemplateAsync(Guid tenantId, string destination, PedidoDeTemplate pedido, CancellationToken ct) =>
        pedido.Midia is { } midia
            ? SendMediaAsync(tenantId, destination, midia with { Caption = midia.Caption ?? pedido.CorpoRenderizado }, ct)
            : SendTextAsync(tenantId, destination, pedido.CorpoRenderizado, ct);

    public Task<SendResult> SendMediaAsync(Guid tenantId, string destination, MediaMessage media, CancellationToken ct) =>
        ExecutarAsync(tenantId, () => _uazapi.SendMediaAsync(tenantId, destination, media, ct));

    public async Task<WhatsAppStatus> GetStatusAsync(Guid tenantId, CancellationToken ct)
    {
        if (!_uazapi.IsConfigured(tenantId)) return WhatsAppStatus.NaoConfigurado;

        var chave = $"uazapi:status:{tenantId:N}";
        if (_cache.TryGetValue<WhatsAppStatus>(chave, out var emCache) && emCache is not null) return emCache;

        WhatsAppStatus status;
        try
        {
            var bruto = await _uazapi.GetInstanceStatusAsync(tenantId, ct);
            status = new WhatsAppStatus(true, bruto.State, bruto.PairedNumber, Detalhe(bruto.State, bruto.PairedNumber));
        }
        catch (UazapiException ex)
        {
            _log.LogWarning("Status da uazapi indisponível para o tenant {TenantId}: {Erro}", tenantId, ex.Message);
            status = new WhatsAppStatus(true, "unknown", null, ex.Message);
        }

        _cache.Set(chave, status, ValidadeDoStatus);
        return status;
    }

    public async Task<IReadOnlyList<WhatsAppGroup>> ListGroupsAsync(Guid tenantId, CancellationToken ct)
    {
        if (!_uazapi.IsConfigured(tenantId)) return [];
        try { return await _uazapi.ListGroupsAsync(tenantId, ct); }
        catch (UazapiException ex)
        {
            _log.LogWarning("Não foi possível listar grupos do WhatsApp: {Erro}", ex.Message);
            return [];
        }
    }

    /// <summary>Invalida o cache do status — usado pelo botão "Atualizar" e depois do <c>PUT</c>.</summary>
    public void InvalidarStatus(Guid tenantId) => _cache.Remove($"uazapi:status:{tenantId:N}");

    /// <summary>Texto curto em pt-BR do estado da sessão, para o card e o <c>StatusDetail</c>.</summary>
    public static string Detalhe(string estado, string? numero) => estado.ToLowerInvariant() switch
    {
        "connected" => numero is null ? "Sessão conectada." : $"Sessão conectada · número {numero}",
        "connecting" => "Sessão conectando. Se demorar, leia o QR Code na uazapi de novo.",
        "disconnected" => "Sessão desconectada. Pareie o número lendo o QR Code na uazapi.",
        "hibernated" => "Sessão hibernada pela uazapi. Abra a instância para reativar.",
        _ => "Não foi possível ler o estado da sessão.",
    };

    private async Task<SendResult> ExecutarAsync(Guid tenantId, Func<Task<UazapiSendResponse>> envio)
    {
        if (!_uazapi.IsConfigured(tenantId))
            return SendResult.Falha(null, "WhatsApp não configurado nesta oficina.", retryable: false);

        try
        {
            var r = await envio();
            return SendResult.Sucesso(r.MessageId, r.HttpStatus);
        }
        catch (UazapiException ex)
        {
            return SendResult.Falha(ex.StatusCode, ex.Message, ex.Retryable);
        }
    }
}
