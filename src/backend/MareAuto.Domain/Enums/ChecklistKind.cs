namespace MareAuto.Domain.Enums;

/// <summary>Para que serve o modelo de checklist (DOMINIO §7; EXE-05).</summary>
public enum ChecklistKind
{
    /// <summary>Entrada do veículo: roda junto com o check-in da recepção.</summary>
    CheckIn,

    /// <summary>Inspeção técnica (revisão geral, freios, suspensão) feita pelo mecânico.</summary>
    Inspection,
}
