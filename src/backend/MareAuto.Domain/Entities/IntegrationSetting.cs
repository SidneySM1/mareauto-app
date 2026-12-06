using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Configuração de uma integração externa por oficina (DOMINIO §2.15; INTEGRACOES §0).
/// <see cref="ConfigJson"/> é público (vai no GET); <see cref="SecretsEncrypted"/> é um JSON cifrado
/// com <c>IEncryptionService</c> e NUNCA sai da Infrastructure — o que a API devolve são os
/// <see cref="SecretHints"/> (só os 4 últimos caracteres de cada segredo).
/// Índice único <c>(TenantId, Provider)</c>: uma linha por provider por oficina.
/// </summary>
public class IntegrationSetting : TenantEntity
{
    /// <summary>Um de <c>IntegrationProviders</c> (uazapi, kyllm, plate, fipe, images, pix, storage, email, fiscal, webhooks, webpush).</summary>
    public string Provider { get; set; } = string.Empty;

    public bool Enabled { get; set; }

    /// <summary>jsonb com a configuração NÃO secreta (baseUrl, modelos, toggles de uso, delays…).</summary>
    public string ConfigJson { get; set; } = "{}";

    /// <summary>JSON de segredos cifrado (AES-GCM). Vazio = sem segredo gravado.</summary>
    public string? SecretsEncrypted { get; set; }

    /// <summary>jsonb <c>{"token":"a9f3"}</c> — os 4 últimos caracteres, para a tela mostrar sem decifrar.</summary>
    public string? SecretHints { get; set; }

    public IntegrationStatus Status { get; set; } = IntegrationStatus.Unknown;

    /// <summary>Texto curto em pt-BR do último teste/verificação ("Sessão connected · número 5585…").</summary>
    public string? StatusDetail { get; set; }

    public DateTime? LastCheckedAt { get; set; }

    /// <summary>Número pareado na sessão do WhatsApp (só uazapi); só dígitos com DDI.</summary>
    public string? PairedNumber { get; set; }

    /// <summary>KyLLM sem crédito (402) ou acima do teto: não chamar o provedor até esta hora (UTC).</summary>
    public DateTime? UnavailableUntil { get; set; }

    public Guid? UpdatedByUserId { get; set; }

    /// <summary>Último alerta publicado (<c>integration.session_down</c>/<c>ai_unavailable</c>), para o dedupe de 6 h do worker.</summary>
    public DateTime? LastAlertAt { get; set; }

    /// <summary>
    /// Desde quando a sessão não está <c>connected</c> (uazapi). É o que permite a regra
    /// "alerta só depois de 30 min fora" (INTEGRACOES §1) sem inferir nada de <c>UpdatedAt</c>.
    /// <c>null</c> = está no ar.
    /// </summary>
    public DateTime? OfflineSince { get; set; }

    public bool Indisponivel(DateTime agoraUtc) => UnavailableUntil is { } ate && ate > agoraUtc;
}
