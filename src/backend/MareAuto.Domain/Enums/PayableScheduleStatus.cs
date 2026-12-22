namespace MareAuto.Domain.Enums;

/// <summary>Situação de uma conta fixa (a regra que fabrica as contas, não a conta).</summary>
public enum PayableScheduleStatus
{
    /// <summary>Gerando as próximas ocorrências normalmente.</summary>
    Active,

    /// <summary>
    /// Parada por enquanto. Retomar NÃO cobra o período pausado: o aluguel de dois meses de pausa
    /// não vira duas contas vencidas quando a regra volta.
    /// </summary>
    Paused,

    /// <summary>
    /// Acabou — por data final, por número de ocorrências ou porque alguém encerrou. As contas já
    /// geradas FICAM: são dívidas reais, e encerrar a regra não paga ninguém.
    /// </summary>
    Ended,
}
