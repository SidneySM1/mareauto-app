namespace MareAuto.Domain.Enums;

/// <summary>
/// Por que o apontamento foi encerrado antes do serviço terminar (DOMINIO §7; chips da folha de pausa).
/// <see cref="OtherJob"/> é o motivo que o SISTEMA grava ao fechar o apontamento anterior quando o
/// mecânico começa outro serviço (RN-21).
/// </summary>
public enum PauseReason
{
    WaitingPart,
    WaitingApproval,
    Break,
    OtherJob,
    Other,
}
