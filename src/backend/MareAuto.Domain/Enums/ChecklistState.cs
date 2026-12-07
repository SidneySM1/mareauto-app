namespace MareAuto.Domain.Enums;

/// <summary>
/// Resposta de um item de checklist (DOMINIO §7). <c>NotChecked</c> é o estado de quem ainda não
/// respondeu — é o que o gate de T23 (<c>RequireChecklistOnReady</c>) procura.
/// <c>Attention</c> e <c>Replace</c> habilitam "Adicionar ao orçamento" (RN-25).
/// </summary>
public enum ChecklistState
{
    Ok,
    Attention,
    Replace,
    Missing,
    NotChecked,
}
