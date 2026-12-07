namespace MareAuto.Domain.Enums;

/// <summary>
/// Situação da comissão no fechamento mensal (DOMINIO §7; FIN-04). O caminho é só para frente:
/// <see cref="Pending"/> → <see cref="Approved"/> → <see cref="Paid"/>.
/// </summary>
public enum CommissionStatus
{
    /// <summary>Calculada na entrega e ainda não conferida.</summary>
    Pending,

    /// <summary>Conferida no fechamento do período (Gerente, Dono ou Financeiro).</summary>
    Approved,

    /// <summary>Paga ao mecânico.</summary>
    Paid,
}
