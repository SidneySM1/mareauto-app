namespace MareAuto.Domain.Enums;

/// <summary>
/// Andamento da execução do item aprovado (DOMINIO §7). Quem move é o módulo <c>execucao</c>
/// (apontamento) e a conferência da entrega; o orçamento só o declara e o exibe.
/// <c>Skipped</c> exige <c>SkipReason</c> e zera a participação do item no total (RN-24).
/// </summary>
public enum ExecutionStatus
{
    NotStarted,
    InProgress,

    /// <summary>Parado por peça, terceiro ou falta de aprovação (ver <see cref="BlockReason"/>).</summary>
    Blocked,

    Done,

    /// <summary>Não foi feito, com motivo registrado.</summary>
    Skipped,
}
