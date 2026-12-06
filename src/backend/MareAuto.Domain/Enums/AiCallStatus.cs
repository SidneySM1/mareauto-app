namespace MareAuto.Domain.Enums;

/// <summary>
/// Desfecho de uma chamada de IA (DOMINIO §7). <c>Fallback</c> é o caso em que a IA não respondeu
/// (ou respondeu fora do schema) e quem chamou seguiu pelo caminho determinístico — não é erro
/// para o usuário, mas conta no painel de uso.
/// </summary>
public enum AiCallStatus
{
    Ok,
    Error,
    Fallback,
}
