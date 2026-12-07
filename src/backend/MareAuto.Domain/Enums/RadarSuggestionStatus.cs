namespace MareAuto.Domain.Enums;

/// <summary>
/// Situação de uma sugestão do Radar (DOMINIO §2.13 e §5.5).
///
/// <c>Queued</c> é o único estado que aparece no deck. "Pular" NÃO é um estado: é por usuário e vive
/// em <c>RadarSuggestion.SkippedByUserIds</c>, porque a mesma sugestão continua valendo para os
/// outros atendentes da oficina.
/// </summary>
public enum RadarSuggestionStatus
{
    /// <summary>Na fila, dentro da validade (<c>ExpiresAt</c>).</summary>
    Queued,

    /// <summary>Alguém deu Match: existe OS em <c>Contact</c> (e mensagem na fila, quando enviável).</summary>
    Matched,

    /// <summary>Adiada 7/30/90 dias; volta a <c>Queued</c> no vencimento se ainda for elegível.</summary>
    Snoozed,

    /// <summary>"Não se aplica", com motivo obrigatório que corrige o dado de origem.</summary>
    NotApplicable,

    /// <summary>Venceu sem decisão; o veículo volta a concorrer após <c>RadarReentryAfterExpireDays</c>.</summary>
    Expired,
}
