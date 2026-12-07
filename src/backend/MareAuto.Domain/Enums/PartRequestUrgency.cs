namespace MareAuto.Domain.Enums;

/// <summary>Urgência do pedido de peça (DOMINIO §7; EXE-04).</summary>
public enum PartRequestUrgency
{
    /// <summary>Dá para seguir trabalhando: só avisa o estoquista.</summary>
    Normal,

    /// <summary>Para o serviço: leva a OS a <c>WaitingParts</c> (T20/T22) e pausa o cronômetro (RN-23).</summary>
    Blocking,
}
