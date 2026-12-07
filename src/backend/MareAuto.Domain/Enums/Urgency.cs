namespace MareAuto.Domain.Enums;

/// <summary>
/// Urgência do item como o CLIENTE a lê no link de aprovação (DOMINIO §7; TELAS §3.32): os
/// <c>Safety</c> e <c>Recommended</c> formam o bloco "Recomendado agora" e os <c>Optional</c> o
/// bloco "Pode esperar". Recusar um <c>Safety</c> exige confirmação explícita (RN-17).
/// </summary>
public enum Urgency
{
    /// <summary>Segurança: selo vermelho; a recusa é registrada com confirmação.</summary>
    Safety,

    Recommended,

    /// <summary>Pode esperar.</summary>
    Optional,
}
