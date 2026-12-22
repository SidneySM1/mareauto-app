namespace MareAuto.Domain.Enums;

/// <summary>
/// Situação da conta a pagar (FIN-05). São os MESMOS quatro valores de
/// <see cref="ReceivableStatus"/>, de propósito: quem lê os dois módulos não reaprende nada, e a
/// tela reaproveita o mesmo desenho de badge.
///
/// <para>
/// NÃO existe <c>PartiallyPaid</c>. Pagamento parcial é <see cref="Pending"/> com
/// <c>PaidAmount &gt; 0</c>, exatamente como na parcela a receber. Um quinto valor criaria uma
/// segunda verdade sobre a situação — e aí tela, job e baixa podem discordar, que é o defeito que
/// <c>RecalcularStatus</c> existe para impedir.
/// </para>
///
/// <para>
/// "Aprovada para pagamento" também não é estado: é o par
/// <c>Payable.ApprovedAt</c>/<c>ApprovedById</c>, do mesmo jeito que o "pagar depois" guarda quem
/// autorizou em vez de inventar um status.
/// </para>
/// </summary>
public enum PayableStatus
{
    /// <summary>Em aberto e dentro do vencimento.</summary>
    Pending,

    /// <summary>Quitada (<c>PaidAmount &gt;= Amount</c>).</summary>
    Paid,

    /// <summary>
    /// Venceu e segue em aberto. Quem vira a chave é o <c>PayableDueJob</c>, não a tela — o painel
    /// e o aviso <c>payable.overdue</c> precisam enxergar exatamente o mesmo recorte.
    /// </summary>
    Overdue,

    /// <summary>Cancelada: lançamento errado, nota devolvida, acordo desfeito.</summary>
    Cancelled,
}
