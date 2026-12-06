namespace MareAuto.Domain.Enums;

/// <summary>Motivo da supressão (MSG-05): o que a Fila mostra como "não saiu porque…".</summary>
public enum SuppressedReason
{
    OptOut,
    NoConsent,
    Dedupe,
    Limit,
    Coalesced,
    Cancelled,
}
