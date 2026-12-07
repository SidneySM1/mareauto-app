namespace MareAuto.Domain.Enums;

/// <summary>Situação da parcela a receber (DOMINIO §7; FIN-03).</summary>
public enum ReceivableStatus
{
    /// <summary>Em aberto e dentro do vencimento.</summary>
    Pending,

    /// <summary>Quitada (<c>PaidAmount >= Amount</c>).</summary>
    Paid,

    /// <summary>
    /// Venceu e segue em aberto. Quem vira a chave é o <c>ReceivableOverdueJob</c>, não a tela:
    /// o painel de inadimplência precisa do mesmo recorte que o aviso <c>receivable.overdue</c>.
    /// </summary>
    Overdue,

    /// <summary>Cancelada (acordo, erro de lançamento, OS cancelada).</summary>
    Cancelled,
}
