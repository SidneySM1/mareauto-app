using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Mensagem recebida pelo webhook da uazapi (DOMINIO §2.14; MSG-11). Grava o bruto ANTES de
/// interpretar: se o casamento com cliente/OS falhar, a mensagem não se perde e dá para reprocessar.
/// </summary>
public class InboundMessage : TenantEntity
{
    /// <summary>E.164 sem <c>+</c> (normalizado); vazio quando o payload não trouxe número legível.</summary>
    public string FromNumber { get; set; } = string.Empty;

    public string? Text { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Corpo cru da uazapi (jsonb) — fonte de verdade para reprocessar.</summary>
    public string RawJson { get; set; } = "{}";

    public Guid? CustomerId { get; set; }
    public Guid? MatchedServiceOrderId { get; set; }
    public Guid? MatchedRadarSuggestionId { get; set; }

    /// <summary><c>OptOut</c>, <c>Confirm</c> ou <c>None</c> (string curta: a interpretação cresce na fase 2).</summary>
    public string? Interpretation { get; set; }

    public DateTime? ProcessedAt { get; set; }

    public const string InterpretacaoOptOut = "OptOut";
    public const string InterpretacaoConfirmar = "Confirm";
    public const string InterpretacaoNenhuma = "None";

    /// <summary>ORC-12: APROVO que REALMENTE aprovou o orçamento.</summary>
    public const string InterpretacaoAprovacao = "Approved";

    /// <summary>
    /// ORC-12: o cliente escreveu APROVO, mas não deu para aprovar sozinho (o orçamento mudou
    /// depois do envio, por exemplo). Alguém da recepção precisa olhar — e é por isso que isto
    /// é um estado próprio, e não "nenhuma": o cliente ACHA que autorizou.
    /// </summary>
    public const string InterpretacaoAprovacaoPendente = "ApprovalNeedsCheck";
}
