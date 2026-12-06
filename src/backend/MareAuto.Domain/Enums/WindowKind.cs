namespace MareAuto.Domain.Enums;

/// <summary>
/// Janela de silêncio aplicada à regra (NOTIFICACOES §1, MSG-04): <c>Customer</c> 08–20 (reativa até
/// 22), <c>Team</c> 07–21, <c>None</c> sem janela. Fora da janela a mensagem é AGENDADA (nunca descartada).
/// </summary>
public enum WindowKind
{
    Customer,
    Team,
    None,
}
