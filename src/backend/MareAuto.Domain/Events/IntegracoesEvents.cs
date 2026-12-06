namespace MareAuto.Domain.Events;

/// <summary>
/// Eventos do módulo <c>integracoes</c> (NOTIFICACOES §3, linhas <c>integration.session_down</c> e
/// <c>integration.ai_unavailable</c>): in-app + e-mail para Dono e Gerente, dedupe 360 min, críticos.
/// Nunca saem pelo WhatsApp — justamente o canal que pode estar fora.
/// As chaves de variável seguem NOTIFICACOES §2 (<c>integracao.*</c>, <c>fila.*</c>).
/// </summary>
public sealed record IntegrationSessionDownEvent : DomainEvent
{
    public const string Key = "integration.session_down";

    public IntegrationSessionDownEvent(Guid tenantId, Guid integrationSettingId, string estado,
        int pendentes, string? numeroPareado = null)
        : base(Key, tenantId, "IntegrationSetting", integrationSettingId)
    {
        Variables = new Dictionary<string, object?>
        {
            ["integracao.nome"] = "WhatsApp (uazapi)",
            ["integracao.provider"] = "uazapi",
            ["integracao.erro"] = estado,
            ["integracao.numero"] = numeroPareado,
            ["fila.pendentes"] = pendentes,
        };
    }
}

/// <summary>
/// IA fora do ar: 402 <c>creditos_esgotados</c>, 401 <c>chave_invalida</c> ou 429 <c>teto_diario</c>.
/// Todos os usos caem no fallback determinístico (IA.md §1); o evento só avisa o dono.
/// </summary>
public sealed record IntegrationAiUnavailableEvent : DomainEvent
{
    public const string Key = "integration.ai_unavailable";

    public IntegrationAiUnavailableEvent(Guid tenantId, Guid integrationSettingId, string motivo,
        DateTime? indisponivelAte = null)
        : base(Key, tenantId, "IntegrationSetting", integrationSettingId)
    {
        Variables = new Dictionary<string, object?>
        {
            ["integracao.nome"] = "IA (KyLLM)",
            ["integracao.provider"] = "kyllm",
            ["integracao.erro"] = motivo,
            ["integracao.indisponivelAte"] = indisponivelAte,
        };
    }
}
