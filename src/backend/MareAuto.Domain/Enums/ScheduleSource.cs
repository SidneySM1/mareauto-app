namespace MareAuto.Domain.Enums;

/// <summary>Origem da tabela de intervalos por modelo (DOMINIO §7; MAN-04, P2).</summary>
public enum ScheduleSource
{
    /// <summary>Tabela montada à mão (manual do fabricante).</summary>
    Table,

    /// <summary>Estimado por IA (IA-05) — exibido com selo "estimado por IA".</summary>
    Ai,
}
