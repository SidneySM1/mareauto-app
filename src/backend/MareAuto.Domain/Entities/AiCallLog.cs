using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Registro de uma chamada ao KyLLM (DOMINIO §2.15; NF-03) — **sem prompt e sem resposta**.
/// Só o bastante para o painel de uso e para investigar erro: caso de uso, modelo, tokens,
/// duração, status e a entidade que motivou a chamada.
/// </summary>
public class AiCallLog : TenantEntity
{
    public AiUseCase UseCase { get; set; }

    public string Model { get; set; } = string.Empty;

    public int PromptTokens { get; set; }
    public int CompletionTokens { get; set; }
    public int TotalTokens { get; set; }
    public int DurationMs { get; set; }

    public AiCallStatus Status { get; set; } = AiCallStatus.Ok;

    /// <summary>Código do erro do provedor (<c>creditos_esgotados</c>, <c>chave_invalida</c>, <c>timeout</c>…).</summary>
    public string? ErrorCode { get; set; }

    /// <summary>Entidade de origem (<c>RadarSuggestion</c>, <c>ServiceOrder</c>…), quando houver.</summary>
    public string? EntityType { get; set; }
    public Guid? EntityId { get; set; }

    /// <summary>Quem disparou (nulo em lote/worker).</summary>
    public Guid? UserId { get; set; }
}
