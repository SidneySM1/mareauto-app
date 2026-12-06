namespace MareAuto.Domain.Enums;

/// <summary>Resultado da tentativa de contato (DOMINIO §7; OS-09).</summary>
public enum ContactResult
{
    NoAnswer,
    WillThink,
    /// <summary>Quer agendar: a resposta sugere abrir a agenda (T04).</summary>
    WantsSchedule,
    NotInterested,
    Other,
}
