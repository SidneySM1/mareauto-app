namespace MareAuto.Domain.Enums;

/// <summary>Prioridade da OS no pátio (DOMINIO §7). Ordena a fila junto com <c>CustomerWaiting</c>.</summary>
public enum ServiceOrderPriority
{
    Normal,
    High,
    Urgent,
}
